using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #13.2G.2 explicit PathOwner per destination request: None / Zone / Legacy.
/// Observation and assertion only — no silent repair, no legacy deletion.
/// Zone-owned request must not reach Emergency / legacy destination without explicit allow.
/// </summary>
public enum LegacyBoundaryOwner
{
	None = 0,
	Zone = 1,
	Legacy = 2
}

/// <summary>
/// #13.2G.2 boundary guard. Zone-owned Attack/Defense → Emergency/Legacy forbidden
/// without explicit allow; zone failure → owner None; violations are loud, never repaired.
/// </summary>
public static class LegacyBoundaryGuard
{
	#region Constants
	public const string CompileMarker = "G4-V1";
	#endregion

	#region Nested
	private struct Record
	{
		public LegacyBoundaryOwner Owner;
		public string Command;
		public int RequestId;
	}
	#endregion

	#region Private Fields
	private static readonly Dictionary<int, Record> s_Records = new Dictionary<int, Record>(64);
	private static readonly HashSet<int> s_EmergencyExplicitAllow = new HashSet<int>(8);
	private static readonly HashSet<int> s_EmergencyActive = new HashSet<int>(8);
	private static int s_RequestCounter;
	#endregion

	#region Public Methods
	public static void Reset()
	{
		s_Records.Clear();
		s_EmergencyExplicitAllow.Clear();
		s_EmergencyActive.Clear();
		s_RequestCounter = 0;
	}

	public static void Rebind(Component _actor, UnitAIState _state)
	{
		if (_actor == null)
			return;
		CoverPathKind kind = CoverPathKind.None;
		if (CoverPathOwnership.TryGet(CoverPathOwnership.DestinationConsumer(_state), out CoverPathConsumerRecord row))
			kind = row.DestinationKind;
		Set(_actor, ToOwner(kind), _state.ToString(), "CommandRebind", string.Empty);
	}

	public static void BeginZone(Component _actor, UnitAIState _state)
	{
		if (_actor == null)
			return;
		Set(_actor, LegacyBoundaryOwner.Zone, _state.ToString(), "ZoneRequest", string.Empty);
	}

	public static void NoteZoneFailure(Component _actor, string _reason)
	{
		if (_actor == null)
			return;
		Set(_actor, LegacyBoundaryOwner.None, "ZoneFailure", "ZoneFailure", "reason=" + _reason);
		UnitDiagnosticCounters.AddZone("LegacyBoundaryOwnerNone");
	}

	public static void Release(Component _actor)
	{
		if (_actor == null)
			return;
		Set(_actor, LegacyBoundaryOwner.None, "Release", "Release", string.Empty);
	}

	public static LegacyBoundaryOwner Owner(Component _actor)
	{
		if (_actor == null)
			return LegacyBoundaryOwner.None;
		return s_Records.TryGetValue(Id(_actor), out Record record)
			? record.Owner
			: LegacyBoundaryOwner.None;
	}

	public static bool IsZoneOwned(Component _actor)
	{
		return Owner(_actor) == LegacyBoundaryOwner.Zone;
	}

	public static bool IsEmergencyExplicitlyAllowed(Component _actor)
	{
		return _actor != null && s_EmergencyExplicitAllow.Contains(Id(_actor));
	}

	public static void SetEmergencyExplicitAllow(Component _actor, bool _value)
	{
		if (_actor == null)
			return;
		int id = Id(_actor);
		if (_value)
			s_EmergencyExplicitAllow.Add(id);
		else
			s_EmergencyExplicitAllow.Remove(id);
		s_EmergencyActive.Remove(id);
	}

	public static void NoteZoneDestination(Component _actor)
	{
		if (_actor == null)
			return;
		UnitDiagnosticCounters.AddZone("LegacyBoundaryZoneDest");
		UnitDiagnosticCounters.NoteArenaLegacyBoundaryActual();
	}

	public static void NoteEmergencySuppressed(Component _actor)
	{
		if (_actor == null)
			return;
		int id = Id(_actor);
		if (s_EmergencyActive.Add(id))
		{
			UnitDiagnosticCounters.AddZone("LegacyBoundaryEmergencySuppressed");
			Emit(_actor, "EmergencyCoverDestination", "ZoneOwnedEmergencyForbidden", "allowed=0");
		}
	}

	public static void NoteEmergencyExplicitAllow(Component _actor)
	{
		if (_actor == null)
			return;
		int id = Id(_actor);
		if (s_EmergencyActive.Add(id))
		{
			UnitDiagnosticCounters.AddZone("LegacyBoundaryEmergencyExplicitAllow");
			Emit(_actor, "EmergencyCoverDestination", "ExplicitAllow", "allowed=1");
		}
	}

	public static void ClearEmergencyActive(Component _actor)
	{
		if (_actor == null)
			return;
		s_EmergencyActive.Remove(Id(_actor));
	}

	public static void NoteMoveRequestViolation(
		Component _actor,
		DiagnosticDestinationSource _source,
		string _command)
	{
		if (_actor == null)
			return;
		UnitDiagnosticCounters.AddZone("LegacyBoundaryViolation");
		Emit(_actor, _source.ToString(), "ZoneOwnerMoveSourceMismatch", "allowed=0");
		Debug.LogError(
			"[LegacyBoundary] LEGACY_COVER_BOUNDARY_VIOLATION command=" + _command +
			" source=" + _source +
			" pathOwner=" + Owner(_actor),
			_actor);
	}
	#endregion

	#region Private Methods
	private static int Id(Component _actor)
	{
		return _actor.GetEntityId().GetHashCode();
	}

	private static LegacyBoundaryOwner ToOwner(CoverPathKind _kind)
	{
		if (_kind == CoverPathKind.Zone)
			return LegacyBoundaryOwner.Zone;
		if (_kind == CoverPathKind.Legacy)
			return LegacyBoundaryOwner.Legacy;
		return LegacyBoundaryOwner.None;
	}

	private static void Set(
		Component _actor,
		LegacyBoundaryOwner _owner,
		string _command,
		string _caller,
		string _detail)
	{
		int id = Id(_actor);
		bool existed = s_Records.TryGetValue(id, out Record record);
		int requestId = existed ? record.RequestId : ++s_RequestCounter;
		bool changed = !existed || record.Owner != _owner || record.Command != _command;
		if (existed && record.Owner != _owner)
			requestId = ++s_RequestCounter;
		s_Records[id] = new Record { Owner = _owner, Command = _command, RequestId = requestId };
		if (changed)
			Emit(_actor, "none", _caller, _detail);
	}

	private static void Emit(Component _actor, string _consumer, string _caller, string _detail)
	{
		string command = "none";
		LegacyBoundaryOwner owner = LegacyBoundaryOwner.None;
		int requestId = 0;
		if (s_Records.TryGetValue(Id(_actor), out Record record))
		{
			command = record.Command;
			owner = record.Owner;
			requestId = record.RequestId;
		}

		string payload =
			"request=" + requestId +
			" command=" + command +
			" pathOwner=" + owner +
			" source=LegacyBoundaryGuard" +
			" consumer=" + _consumer +
			" caller=" + _caller +
			" " + _detail;
		if (UnitActionLog.Enabled || UnitDiagnosticLog.IsCapturing)
			UnitDiagnosticLog.Write(_actor, UnitActionLog.LegacyBoundary, payload);
	}
	#endregion
}
