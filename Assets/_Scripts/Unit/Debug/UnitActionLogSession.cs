using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Owns one Play-session folder under <c>&lt;ProjectRoot&gt;/Logs/Runtime/Infantry_*</c>
/// (outside Assets, git-ignored — Stage 0.1).
/// File-only. Closed on Play exit / domain reload.
/// </summary>
public static class UnitActionLogSession
{
	#region Constants
	private const int c_FlushBatch = 32;
	private const float c_ContinuousMoveEpsilon = 0.75f;
	#endregion

	#region Private Fields
	private static bool s_Enabled;
	private static string s_Folder;
	private static string s_SessionId;
	private static StreamWriter s_IndexWriter;
	private static StreamWriter s_TimelineWriter;
	private static readonly Dictionary<EntityId, StreamWriter> s_Writers = new Dictionary<EntityId, StreamWriter>(32);
	private static readonly Dictionary<EntityId, List<string>> s_PendingLines = new Dictionary<EntityId, List<string>>(32);
	private static readonly Dictionary<EntityId, string> s_RelativeFiles = new Dictionary<EntityId, string>(32);
	private static readonly Dictionary<EntityId, Vector3> s_LastMoveDest = new Dictionary<EntityId, Vector3>(32);
	private static readonly HashSet<EntityId> s_Registered = new HashSet<EntityId>();
	private static readonly List<SpawnTelemetry> s_Spawns = new List<SpawnTelemetry>(64);
	private static readonly HashSet<EntityId> s_Indexed = new HashSet<EntityId>();
	private static int s_LinesSinceFlush;
	private static GameObject s_Host;
	private static bool s_Closing;
	#endregion

	#region Public Properties
	public static bool IsEnabled => s_Enabled && !string.IsNullOrEmpty(s_Folder);
	public static string Folder => s_Folder;
	public static string SessionId => s_SessionId;
	#endregion

	#region Unity Hooks
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		Close();
		s_Enabled = false;
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	private static void BeforeSceneLoad()
	{
		if (!Application.isPlaying)
			return;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		s_Enabled = !PerformanceIsolation.DisableActionLog;
		if (s_Enabled)
		{
			EnsureFolder();
			EnsureHost();
		}
#else
		s_Enabled = false;
#endif
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void AfterSceneLoad()
	{
		if (!s_Enabled || !Application.isPlaying)
			return;

		BindExistingUnits();
	}
	#endregion

	#region Public Methods
	public static UnitActionLogBinder EnsureBinder(GameObject _unitRoot)
	{
		if (!s_Enabled || _unitRoot == null)
			return null;
		if (!_unitRoot.TryGetComponent(out UnitActionLogBinder binder))
			binder = _unitRoot.AddComponent<UnitActionLogBinder>();
		return binder;
	}

	public static void RegisterUnit(Component _unit)
	{
		if (!s_Enabled || _unit == null)
			return;
		EnsureFolder();
		Transform root = UnitActionLogIdentity.ResolveUnitRoot(_unit.transform);
		if (root == null)
			return;
		EntityId id = root.GetEntityId();
		if (s_Registered.Contains(id))
			return;
		s_Registered.Add(id);
	}

	public static void NoteSpawn(Transform _unitRoot, in SpawnTelemetry _row)
	{
		if (!s_Enabled || _unitRoot == null)
			return;
		EnsureFolder();
		s_Spawns.Add(_row);
		EntityId id = _unitRoot.GetEntityId();
		if (!s_Indexed.Add(id))
			return;

		string slot = UnitActionLogIdentity.Slot(_unitRoot);
		string rawCallsign = UnitActionLogIdentity.Callsign(_unitRoot);
		string callsign = SpawnTelemetryContract.ResolveCallsign(rawCallsign, _row.SpawnMarker);
		string relative = SpawnTelemetryContract.CanonicalRelativeFile(
			_row.Team,
			rawCallsign,
			slot,
			_row.SpawnMarker);
		bool hasAi = _unitRoot.GetComponent<UnitAIController>() != null;
		OpenCanonicalWriter(_unitRoot, id, slot, callsign, relative);
		FlushPending(id);
		AppendIndex(
			SpawnTelemetryContract.FormatIndexLine(
				in _row,
				callsign,
				id.ToString(),
				_unitRoot.name,
				relative,
				hasAi ? "UnitAIController" : "none"));
	}

	public static void WriteActor(Component _actor, string _channel, string _payload)
	{
		if (!s_Enabled || _actor == null)
			return;
		EnsureFolder();
		Transform root = UnitActionLogIdentity.ResolveUnitRoot(_actor.transform);
		if (root == null)
			return;
		EntityId id = root.GetEntityId();
		if (s_Writers.TryGetValue(id, out StreamWriter existing) && existing != null)
		{
			WriteLine(existing, FormatLine(_channel, _payload));
			if (IsImmediateChannel(_channel))
				FlushAll();
			return;
		}

		if (!s_PendingLines.TryGetValue(id, out List<string> pending))
		{
			pending = new List<string>(32);
			s_PendingLines[id] = pending;
		}

		pending.Add(FormatLine(_channel, _payload));
	}

	public static void WriteTimeline(string _channel, string _payload)
	{
		if (!s_Enabled)
			return;
		if (!UnitDiagnosticTimeline.ShouldWrite(_channel))
			return;
		EnsureFolder();
		if (s_TimelineWriter == null)
			return;
		WriteLine(s_TimelineWriter, FormatLine(_channel, _payload));
		if (IsImmediateChannel(_channel))
			FlushAll();
	}

	public static void FlushAll()
	{
		try
		{
			foreach (KeyValuePair<EntityId, StreamWriter> pair in s_Writers)
			{
				if (pair.Value != null)
					pair.Value.Flush();
			}

			if (s_TimelineWriter != null)
				s_TimelineWriter.Flush();
			if (s_IndexWriter != null)
				s_IndexWriter.Flush();
			s_LinesSinceFlush = 0;
		}
		catch
		{
			// ignore IO during teardown
		}
	}

	public static bool ShouldLogMove(Component _actor, Vector3 _dest, bool _continuous)
	{
		if (!s_Enabled || _actor == null)
			return false;
		Transform root = UnitActionLogIdentity.ResolveUnitRoot(_actor.transform);
		if (root == null)
			return true;
		EntityId id = root.GetEntityId();
		if (!_continuous)
		{
			s_LastMoveDest[id] = _dest;
			return true;
		}

		if (!s_LastMoveDest.TryGetValue(id, out Vector3 last) ||
		    (last - _dest).sqrMagnitude >= c_ContinuousMoveEpsilon * c_ContinuousMoveEpsilon)
		{
			s_LastMoveDest[id] = _dest;
			return true;
		}

		return false;
	}

	public static void Close()
	{
		if (s_Closing)
			return;
		s_Closing = true;
		CoverCacheDiagnosticAggregator.Flush();
		FlushOrphanPending();
		if (s_IndexWriter != null)
		{
			try
			{
				if (s_Spawns.Count > 0)
				{
					SpawnSessionSummary summary = SpawnTelemetryContract.Summarize(s_Spawns.ToArray());
					s_IndexWriter.WriteLine("SPAWN_SUMMARY " + SpawnTelemetryContract.FormatSummary(in summary));
				}

				s_IndexWriter.Write(UnitDiagnosticCounters.FormatIndexBlock());
				s_IndexWriter.Flush();
			}
			catch
			{
				// ignore IO during teardown
			}
		}

		foreach (KeyValuePair<EntityId, StreamWriter> pair in s_Writers)
			CloseWriter(pair.Value);
		s_Writers.Clear();
		s_PendingLines.Clear();
		s_RelativeFiles.Clear();
		CloseWriter(s_IndexWriter);
		s_IndexWriter = null;
		CloseWriter(s_TimelineWriter);
		s_TimelineWriter = null;
		s_LastMoveDest.Clear();
		s_Registered.Clear();
		s_Spawns.Clear();
		s_Indexed.Clear();
		s_Folder = null;
		s_SessionId = null;
		s_LinesSinceFlush = 0;
		s_Enabled = false;
		UnitDiagnosticCounters.Reset();
		UnitActionLogIdentity.ResetStatics();
		if (s_Host != null)
		{
			GameObject host = s_Host;
			s_Host = null;
			UnityEngine.Object.Destroy(host);
		}
		s_Closing = false;
	}

	public static void AppendIndex(string _line)
	{
		if (s_IndexWriter == null)
			return;
		WriteLine(s_IndexWriter, _line);
		try
		{
			s_IndexWriter.Flush();
		}
		catch
		{
			// ignore
		}
	}
	#endregion

	#region Private Methods
	/// <summary>Stage 0.1: session logs live outside Assets so Play sessions never dirty git.</summary>
	private static string GetProjectLogsRoot()
	{
		try
		{
			string projectRoot = Directory.GetParent(Application.dataPath)?.FullName;
			if (!string.IsNullOrEmpty(projectRoot))
			{
				string logs = Path.Combine(projectRoot, "Logs");
				Directory.CreateDirectory(logs);
				return logs;
			}
		}
		catch
		{
			// fall through to persistentDataPath
		}

		string fallback = Path.Combine(Application.persistentDataPath, "Logs");
		Directory.CreateDirectory(fallback);
		return fallback;
	}

	private static void EnsureFolder()
	{
		if (!string.IsNullOrEmpty(s_Folder))
			return;

		try
		{
			string runtime = Path.Combine(GetProjectLogsRoot(), "Runtime");
			Directory.CreateDirectory(runtime);
			string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
			s_Folder = Path.Combine(runtime, "Infantry_" + stamp);
			s_SessionId = "Infantry_" + stamp;
			UnitDiagnosticIdFactory.SetSessionId(s_SessionId);
			UnitDiagnosticCounters.Reset();
			UnitDiagnosticCounters.NoteSessionStart(Time.time);
			Directory.CreateDirectory(s_Folder);
			Directory.CreateDirectory(Path.Combine(s_Folder, "Player"));
			Directory.CreateDirectory(Path.Combine(s_Folder, "Enemy"));
			Directory.CreateDirectory(Path.Combine(s_Folder, "Neutral"));
			Directory.CreateDirectory(Path.Combine(s_Folder, "Other"));

			s_IndexWriter = new StreamWriter(Path.Combine(s_Folder, "_index.txt"), false, Encoding.UTF8)
			{
				AutoFlush = false
			};
			s_IndexWriter.WriteLine("# Infantry action log session " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
			s_IndexWriter.WriteLine("# folder=" + s_Folder);
			s_IndexWriter.WriteLine("# sid=" + s_SessionId);
			s_IndexWriter.WriteLine("# columns: slot team look callsign iid go file ai");
			s_IndexWriter.Flush();

			s_TimelineWriter = new StreamWriter(Path.Combine(s_Folder, "_timeline.log"), false, Encoding.UTF8)
			{
				AutoFlush = false
			};
			s_TimelineWriter.WriteLine("# Cross-unit timeline. Per-unit files have the full chain.");
			s_TimelineWriter.Flush();
		}
		catch
		{
		s_Enabled = false;
		s_Folder = null;
		s_SessionId = null;
		}
	}

	private static void EnsureHost()
	{
		if (s_Host != null)
			return;
		s_Host = new GameObject("UnitActionLogSessionHost");
		UnityEngine.Object.DontDestroyOnLoad(s_Host);
		s_Host.hideFlags = HideFlags.HideAndDontSave;
		s_Host.AddComponent<UnitActionLogSessionHost>();
	}

	private static void BindExistingUnits()
	{
#if UNITY_2023_1_OR_NEWER
		UnitVision[] visions = UnityEngine.Object.FindObjectsByType<UnitVision>(FindObjectsInactive.Exclude);
#else
		UnitVision[] visions = UnityEngine.Object.FindObjectsOfType<UnitVision>();
#endif
		for (int i = 0; i < visions.Length; i++)
		{
			if (visions[i] != null)
				EnsureBinder(visions[i].gameObject);
		}
	}

	private static void OpenCanonicalWriter(
		Transform _unitRoot,
		EntityId _id,
		string _slot,
		string _callsign,
		string _relative)
	{
		if (s_Writers.TryGetValue(_id, out StreamWriter existing) && existing != null)
			return;
		try
		{
			s_RelativeFiles[_id] = _relative;
			string path = Path.Combine(s_Folder, _relative.Replace('/', Path.DirectorySeparatorChar));
			string directory = Path.GetDirectoryName(path);
			if (!string.IsNullOrEmpty(directory))
				Directory.CreateDirectory(directory);
			var writer = new StreamWriter(path, false, Encoding.UTF8) { AutoFlush = false };
			string resolved = _callsign;
			writer.WriteLine("# Infantry unit log " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
			writer.WriteLine(
				"# slot=" + _slot +
				" iid=" + _id +
				" go=" + _unitRoot.name +
				" callsign=" + resolved +
				" file=" + _relative);
			s_Writers[_id] = writer;
			s_Registered.Add(_id);
		}
		catch
		{
			// ignore IO during spawn
		}
	}

	private static void FlushPending(EntityId _id)
	{
		if (!s_PendingLines.TryGetValue(_id, out List<string> pending) || pending == null)
			return;
		s_PendingLines.Remove(_id);
		if (!s_Writers.TryGetValue(_id, out StreamWriter writer) || writer == null)
			return;
		for (int i = 0; i < pending.Count; i++)
			WriteLine(writer, pending[i]);
	}

	private static void FlushOrphanPending()
	{
		if (s_PendingLines.Count == 0 || string.IsNullOrEmpty(s_Folder))
			return;
		List<EntityId> ids = new List<EntityId>(s_PendingLines.Keys);
		for (int i = 0; i < ids.Count; i++)
		{
			EntityId id = ids[i];
			if (s_Writers.ContainsKey(id))
			{
				FlushPending(id);
				continue;
			}

			string slot = "U" + (i + 1).ToString("00");
			string relative = "Other/" + slot + ".log";
			try
			{
				string path = Path.Combine(s_Folder, relative.Replace('/', Path.DirectorySeparatorChar));
				Directory.CreateDirectory(Path.GetDirectoryName(path) ?? s_Folder);
				var writer = new StreamWriter(path, false, Encoding.UTF8) { AutoFlush = false };
				writer.WriteLine("# Infantry unit log orphan (no SPAWN)");
				writer.WriteLine("# iid=" + id + " file=" + relative);
				s_Writers[id] = writer;
				FlushPending(id);
			}
			catch
			{
				s_PendingLines.Remove(id);
			}
		}
	}

	private static bool IsImmediateChannel(string _channel)
	{
		return _channel == UnitActionLog.Threat ||
		       _channel == UnitActionLog.ShotAttempt ||
		       _channel == UnitActionLog.ShotResult;
	}

	private static string FormatLine(string _channel, string _payload)
	{
		string channel = string.IsNullOrEmpty(_channel) ? "?" : _channel;
		if (channel.Length < 6)
			channel = channel.PadRight(6);
		return UnitActionLog.TimeNow() + "  " + channel + "  " + (_payload ?? string.Empty);
	}

	private static void WriteLine(StreamWriter _writer, string _line)
	{
		if (_writer == null)
			return;
		try
		{
			_writer.WriteLine(_line);
			s_LinesSinceFlush++;
			if (s_LinesSinceFlush < c_FlushBatch)
				return;
			s_LinesSinceFlush = 0;
			_writer.Flush();
		}
		catch
		{
			// ignore IO during teardown
		}
	}

	private static void CloseWriter(StreamWriter _writer)
	{
		if (_writer == null)
			return;
		try
		{
			_writer.Flush();
			_writer.Close();
		}
		catch
		{
			// ignore
		}
	}
	#endregion
}

[DisallowMultipleComponent]
internal sealed class UnitActionLogSessionHost : MonoBehaviour
{
	private void Update()
	{
		CoverCacheDiagnosticAggregator.Tick(Time.time);
	}

	private void OnApplicationQuit()
	{
		UnitActionLogSession.Close();
	}

	private void OnDestroy()
	{
		UnitActionLogSession.Close();
	}
}
