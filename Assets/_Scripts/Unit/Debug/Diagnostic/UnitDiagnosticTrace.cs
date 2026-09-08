using UnityEngine;

/// <summary>
/// Per-unit DecisionId / EngagementId. Added by the action-log binder. Does not change AI.
/// </summary>
[DisallowMultipleComponent]
public sealed class UnitDiagnosticTrace : MonoBehaviour
{
	#region Constants
	public const string EmptyDecision = "D000000";
	public const string EmptyEngagement = "E0000";
	#endregion

	#region Private Fields
	private string m_DecisionId = EmptyDecision;
	private string m_EngagementId = EmptyEngagement;
	private string m_SearchId = string.Empty;
	private Transform m_EngagementTarget;
	private int m_TargetVersion;
	private float m_TargetAcquiredTime = -1f;
	private float m_SearchEnterTime = -1f;
	private float m_NavDestSetTime = -1f;
	private string m_LastNavKey = string.Empty;
	private string m_LastPositionKey = string.Empty;
	private string m_LastPositionDecisionKey = string.Empty;
	private string m_LastCoverDestinationKey = string.Empty;
	private string m_LastCoverQueryKey = string.Empty;
	private string m_LastZoneUsabilitySummaryKey = string.Empty;
	private bool m_ZoneChecksEmitted;
	private string m_LastMoveRequestKey = string.Empty;
	private string m_LastNavTransitionKey = string.Empty;
	private string m_LastNavInvalidCompletionKey = string.Empty;
	private DiagnosticNavPathState m_LastNavPathState;
	private DiagnosticNavArrivalState m_LastNavArrivalState;
	private bool m_AcquireReachedCounted;
	private string m_LastSpatialKey = string.Empty;
	private DiagnosticPositionLifecycle m_LastPositionLifecycle;
	private DiagnosticPositionState m_LastPositionState;
	private string m_LastPositionStateKey = string.Empty;
	private bool m_FirstFireRecorded;
	private int m_FirstOpeningId;
	private bool m_HasFirstOpening;
	private bool m_InsideOpening;
	private float m_NextPassageSampleTime = -1f;
	private float m_NextPassageStallTime = -1f;
	private int m_LastPassageCornerIndex = -1;
	private int m_CombatRangeMask;
	private string m_LastCommand = string.Empty;
	private string m_LastTargetSlot = string.Empty;
	private Vector3 m_LastMoveDestination;
	private bool m_HasLastMoveDestination;
	#endregion

	#region Public Properties
	public string DecisionId => m_DecisionId;
	public string EngagementId => m_EngagementId;
	public string SearchId => m_SearchId;
	public int TargetVersion => m_TargetVersion;
	public Transform EngagementTarget => m_EngagementTarget;
	public bool HasLiveDecision => m_DecisionId != EmptyDecision;
	public bool FirstFireRecorded => m_FirstFireRecorded;
	public bool HasFirstOpening => m_HasFirstOpening;
	public int FirstOpeningId => m_FirstOpeningId;
	public bool InsideOpening => m_InsideOpening;
	#endregion

	#region Public Methods
	public static UnitDiagnosticTrace Get(Component _actor)
	{
		if (_actor == null)
			return null;
		Transform root = UnitActionLogIdentity.ResolveUnitRoot(_actor.transform);
		if (root == null)
			return null;
		if (!root.TryGetComponent(out UnitDiagnosticTrace trace))
			trace = root.gameObject.AddComponent<UnitDiagnosticTrace>();
		return trace;
	}

	public string BeginDecision()
	{
		m_DecisionId = UnitDiagnosticIdFactory.NextDecision();
		return m_DecisionId;
	}

	public string CurrentOrBeginDecision()
	{
		if (!HasLiveDecision)
			return BeginDecision();
		return m_DecisionId;
	}

	public string OpenEngagement()
	{
		m_EngagementId = UnitDiagnosticIdFactory.NextEngagement();
		return m_EngagementId;
	}

	public void NoteSelectedTarget(Transform _newTarget, bool _changed)
	{
		if (!_changed)
			return;

		BeginDecision();
		if (_newTarget != null && m_EngagementTarget == null)
			OpenEngagement();

		if (_newTarget != m_EngagementTarget)
		{
			if (m_TargetAcquiredTime >= 0f && m_EngagementTarget != null)
			{
				float hold = Time.time - m_TargetAcquiredTime;
				if (hold >= 0f)
					UnitDiagnosticCounters.AddSample(UnitDiagnosticCounters.TargetHoldTime, hold);
			}

			m_EngagementTarget = _newTarget;
			m_TargetVersion++;
			m_TargetAcquiredTime = _newTarget != null ? Time.time : -1f;
		}
	}

	public string BeginSearch()
	{
		m_SearchId = UnitDiagnosticIdFactory.NextSearch();
		m_SearchEnterTime = Time.time;
		return m_SearchId;
	}

	public void EndSearch()
	{
		if (m_SearchEnterTime >= 0f)
		{
			float duration = Time.time - m_SearchEnterTime;
			if (duration >= 0f)
				UnitDiagnosticCounters.AddSample(UnitDiagnosticCounters.SearchDuration, duration);
		}

		m_SearchEnterTime = -1f;
	}

	public void NoteNavDestinationSet()
	{
		m_NavDestSetTime = Time.time;
	}

	public void NoteNavReached()
	{
		if (m_NavDestSetTime < 0f)
			return;
		float latency = Time.time - m_NavDestSetTime;
		if (latency >= 0f)
			UnitDiagnosticCounters.AddSample(UnitDiagnosticCounters.NavigationCompletionLatency, latency);
		m_NavDestSetTime = -1f;
	}

	public void NoteAcquireReached()
	{
		m_AcquireReachedCounted = true;
		NoteNavReached();
	}

	public bool AcquireReachedCounted => m_AcquireReachedCounted;

	public bool NoteNavKey(string _key)
	{
		if (_key == m_LastNavKey)
			return false;
		m_LastNavKey = _key;
		return true;
	}

	public bool NotePositionLifecycle(DiagnosticPositionLifecycle _lifecycle, string _key)
	{
		if (_key == m_LastPositionKey && _lifecycle == m_LastPositionLifecycle)
			return false;
		m_LastPositionKey = _key;
		m_LastPositionLifecycle = _lifecycle;
		return true;
	}

	public bool NotePositionDecisionKey(string _key)
	{
		if (_key == m_LastPositionDecisionKey)
			return false;
		m_LastPositionDecisionKey = _key;
		return true;
	}

	public bool NoteCoverDestinationKey(string _key)
	{
		if (_key == m_LastCoverDestinationKey)
			return false;
		m_LastCoverDestinationKey = _key;
		return true;
	}

	public bool NoteCoverQueryKey(string _key)
	{
		if (_key == m_LastCoverQueryKey)
			return false;
		m_LastCoverQueryKey = _key;
		return true;
	}

	public bool NoteZoneUsabilitySummaryKey(string _key)
	{
		if (_key == m_LastZoneUsabilitySummaryKey)
			return false;
		m_LastZoneUsabilitySummaryKey = _key;
		return true;
	}

	public bool TryBeginZoneUsabilityChecks()
	{
		if (m_ZoneChecksEmitted)
			return false;
		m_ZoneChecksEmitted = true;
		return true;
	}

	public bool NoteNavTransitionKey(string _key)
	{
		if (_key == m_LastNavTransitionKey)
			return false;
		m_LastNavTransitionKey = _key;
		return true;
	}

	public bool NoteNavInvalidCompletionKey(string _key)
	{
		if (_key == m_LastNavInvalidCompletionKey)
			return false;
		m_LastNavInvalidCompletionKey = _key;
		return true;
	}

	public void NoteNavPathState(DiagnosticNavPathState _state)
	{
		m_LastNavPathState = _state;
	}

	public void NoteNavArrivalState(DiagnosticNavArrivalState _state)
	{
		m_LastNavArrivalState = _state;
	}

	public DiagnosticNavPathState LastNavPathState => m_LastNavPathState;

	public DiagnosticNavArrivalState LastNavArrivalState => m_LastNavArrivalState;

	public bool NoteMoveRequestKey(string _key)
	{
		if (_key == m_LastMoveRequestKey)
			return false;
		m_LastMoveRequestKey = _key;
		return true;
	}

	public bool NoteSpatialKey(string _key)
	{
		if (_key == m_LastSpatialKey)
			return false;
		m_LastSpatialKey = _key;
		return true;
	}

	public bool NotePositionState(DiagnosticPositionState _state, string _key)
	{
		if (_state == m_LastPositionState && _key == m_LastPositionStateKey)
			return false;
		m_LastPositionState = _state;
		m_LastPositionStateKey = _key;
		return true;
	}

	public DiagnosticPositionState LastPositionState => m_LastPositionState;

	public bool NoteCombatRangeFirst(DiagnosticCombatRangeKind _kind)
	{
		int bit = 1 << (int)_kind;
		if ((m_CombatRangeMask & bit) != 0)
			return false;
		m_CombatRangeMask |= bit;
		return true;
	}

	public bool NoteCommandChanged(string _command)
	{
		string command = _command ?? string.Empty;
		if (command == m_LastCommand)
			return false;
		m_LastCommand = command;
		return true;
	}

	public bool NoteTargetChanged(string _target)
	{
		string target = _target ?? string.Empty;
		if (target == m_LastTargetSlot)
			return false;
		m_LastTargetSlot = target;
		return true;
	}

	public bool NoteDestinationChanged(Vector3 _destination)
	{
		if (m_HasLastMoveDestination &&
		    UnitDiagnosticCoverIdentity.PlanarDistance(m_LastMoveDestination, _destination) <= 0.25f)
			return false;
		m_LastMoveDestination = _destination;
		m_HasLastMoveDestination = true;
		return true;
	}

	public void NoteFirstFire()
	{
		if (m_FirstFireRecorded)
			return;
		m_FirstFireRecorded = true;
		UnitDiagnosticCounters.AddSample(UnitDiagnosticCounters.TimeToFirstFire, Time.time);
	}

	public void NoteFirstOpening(int _zoneId)
	{
		if (m_HasFirstOpening)
			return;
		m_HasFirstOpening = true;
		m_FirstOpeningId = _zoneId;
	}

	public void NoteInsideOpening(bool _inside)
	{
		m_InsideOpening = _inside;
	}

	public bool AllowPassageSample(float _now, float _intervalSeconds)
	{
		if (_now < m_NextPassageSampleTime)
			return false;
		m_NextPassageSampleTime = _now + Mathf.Max(0.05f, _intervalSeconds);
		return true;
	}

	public bool AllowPassageStall(float _now, float _intervalSeconds)
	{
		if (_now < m_NextPassageStallTime)
			return false;
		m_NextPassageStallTime = _now + Mathf.Max(0.05f, _intervalSeconds);
		return true;
	}

	public bool NotePassageCorner(int _cornerIndex)
	{
		if (_cornerIndex < 0 || _cornerIndex == m_LastPassageCornerIndex)
			return false;
		m_LastPassageCornerIndex = _cornerIndex;
		return true;
	}

	public string FormatPrefix()
	{
		return "sid=" + UnitDiagnosticIdFactory.SessionId +
		       " uid=" + UnitActionLog.Slot(this) +
		       " d=" + m_DecisionId +
		       " e=" + m_EngagementId +
		       " ";
	}
	#endregion
}
