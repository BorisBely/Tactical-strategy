using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Stage 17: one Publish, ally + distance² fan-out to registered <see cref="DetectionProcessor"/>.
/// No FindObjects, no per-frame scan, no raycast, no contact copy.
/// </summary>
public static class WorldAllyReportHub
{
	#region Private Fields
	private static readonly List<DetectionProcessor> s_Listeners = new List<DetectionProcessor>(64);

	/// <summary>
	/// Phase 2: per-listener UnitTeam/UnitHealth resolved once at Register,
	/// so Publish doesn't GetComponent per listener per report. Component refs stay
	/// live (values read fresh), only the lookups are cached — no staleness.
	/// </summary>
	private sealed class ListenerEntry
	{
		public UnitTeam Team;
		public UnitHealth Health;
	}

	private static readonly Dictionary<DetectionProcessor, ListenerEntry> s_Entries =
		new Dictionary<DetectionProcessor, ListenerEntry>();

	private const float c_MinReportIntervalSeconds = 0.5f;
	private const int c_MaxDeliveriesPerFrame = 64;
	private static readonly Dictionary<(Transform reporter, Transform subject), float> s_LastReportTime =
		new Dictionary<(Transform reporter, Transform subject), float>(64);
	private static int s_BudgetFrame = -1;
	private static int s_DeliveriesThisFrame;
	#endregion

	#region Public Properties
	public static int ListenerCount => s_Listeners.Count;
	public static int LastPublishDeliveryCount { get; private set; }
	#endregion

	#region Public Methods
	public static void Register(DetectionProcessor _processor)
	{
		if (_processor == null || s_Listeners.Contains(_processor))
			return;
		s_Listeners.Add(_processor);
		ListenerEntry entry = new ListenerEntry();
		_processor.TryGetComponent(out entry.Team);
		_processor.TryGetComponent(out entry.Health);
		s_Entries[_processor] = entry;
	}

	public static void Unregister(DetectionProcessor _processor)
	{
		if (_processor == null)
			return;
		s_Listeners.Remove(_processor);
		s_Entries.Remove(_processor);
	}

	public static void ResetForTests()
	{
		s_Listeners.Clear();
		s_Entries.Clear();
		s_LastReportTime.Clear();
		LastPublishDeliveryCount = 0;
		s_BudgetFrame = -1;
		s_DeliveriesThisFrame = 0;
	}

	public static bool AreAllies(DetectionProcessor _a, DetectionProcessor _b)
	{
		if (_a == null || _b == null || _a == _b)
			return false;
		if (!_a.TryGetComponent(out UnitTeam teamA) || !_b.TryGetComponent(out UnitTeam teamB))
			return false;
		if (teamA.Team == UnitTeamId.Neutral || teamB.Team == UnitTeamId.Neutral)
			return false;
		return teamA.Team == teamB.Team;
	}

	public static void Publish(in WorldAllyReportEvent _evt)
	{
		LastPublishDeliveryCount = 0;
		if (_evt.Reporter == null || _evt.Subject == null)
			return;

		if (s_LastReportTime.Count > 512)
			s_LastReportTime.Clear();

		var reportKey = (_evt.Reporter, _evt.Subject);
		float now = Time.time;
		if (s_LastReportTime.TryGetValue(reportKey, out float lastReport) &&
		    now - lastReport < c_MinReportIntervalSeconds)
			return;
		s_LastReportTime[reportKey] = now;

		float range = _evt.RangeMeters > 0f ? _evt.RangeMeters : AllyReportEvidenceMath.DefaultRangeMeters;
		float rangeSq = range * range;
		float confidence = Mathf.Clamp01(_evt.Confidence);
		if (confidence <= 0f)
			return;

		Vector3 origin = _evt.Reporter.position;
		// Perf: resolve the reporter side once — not per listener.
		DetectionProcessor reporterProcessor = ResolveReporterProcessor(_evt.Reporter);
		UnitTeamId reporterTeam = UnitTeamId.Neutral;
		bool reporterHasTeam = false;
		if (reporterProcessor != null && reporterProcessor.TryGetComponent(out UnitTeam reporterTeamComp))
		{
			reporterTeam = reporterTeamComp.Team;
			reporterHasTeam = reporterTeam != UnitTeamId.Neutral;
		}

		for (int i = s_Listeners.Count - 1; i >= 0; i--)
		{
			DetectionProcessor listener = s_Listeners[i];
			if (listener == null)
			{
				s_Listeners.RemoveAt(i);
				continue;
			}

			// Cheap cached checks first: team (no GetComponent), then range (no sqrt),
			// then dead flag; the hierarchy walk (IsSelf) runs last, only for in-range allies.
			ListenerEntry entry;
			if (!s_Entries.TryGetValue(listener, out entry) || entry == null)
			{
				entry = new ListenerEntry();
				listener.TryGetComponent(out entry.Team);
				listener.TryGetComponent(out entry.Health);
				s_Entries[listener] = entry;
			}

			if (!reporterHasTeam || entry.Team == null ||
			    entry.Team.Team == UnitTeamId.Neutral || entry.Team.Team != reporterTeam)
				continue;

			Vector3 listenerPos = listener.transform.position;
			float dx = listenerPos.x - origin.x;
			float dy = listenerPos.y - origin.y;
			float dz = listenerPos.z - origin.z;
			if (!AllyReportEvidenceMath.IsInRange(dx * dx + dy * dy + dz * dz, rangeSq))
				continue;

			if (entry.Health != null && entry.Health.IsDead)
				continue;
			if (IsSelf(_evt.Reporter, listener.transform))
				continue;
			if (!listener.WouldDeliverWorldAllyReport(in _evt))
				continue;
			if (!TryConsumeDeliveryBudget())
				return;

			LastPublishDeliveryCount++;
			listener.ReceiveWorldAllyReport(in _evt, confidence);
		}
	}
	#endregion

	#region Private Methods
	private static bool TryConsumeDeliveryBudget()
	{
		int frame = Time.frameCount;
		if (frame != s_BudgetFrame)
		{
			s_BudgetFrame = frame;
			s_DeliveriesThisFrame = 0;
		}

		if (s_DeliveriesThisFrame >= c_MaxDeliveriesPerFrame)
		{
			PerfDiagWork.AllyReportBudgetSkipped++;
			return false;
		}

		s_DeliveriesThisFrame++;
		return true;
	}

	private static bool IsSelf(Transform _reporter, Transform _listener)
	{
		if (_reporter == null || _listener == null)
			return true;
		if (_reporter == _listener)
			return true;
		return _reporter.IsChildOf(_listener) || _listener.IsChildOf(_reporter);
	}

	private static DetectionProcessor ResolveReporterProcessor(Transform _reporter)
	{
		if (_reporter == null)
			return null;
		if (_reporter.TryGetComponent(out DetectionProcessor processor))
			return processor;
		return _reporter.GetComponentInParent<DetectionProcessor>();
	}
	#endregion
}
