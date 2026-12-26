using UnityEngine;

/// <summary>
/// Периодически проверяет наличие союзников/нейтралов впереди юнита.
/// Считает только коллайдеры с <see cref="UnitBodyHitZone"/> (хитбоксы частей тела).
/// Корневая капсула, SelectionBounds и зона инвентаря игнорируются.
/// При обнаружении — блокирует стрельбу через BusyState.ProximityRelax и ставит HighReady
/// (ствол вверх, не в спину союзнику). LowReady здесь не используется.
/// При освобождении зоны — автоматически снимает блокировку.
/// Проверка ленивая: регистрируется в общем <see cref="UnitCombatLifecycleScheduler"/>
/// только пока оружие поднято/готово или блок активен; собственного Update нет.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-10)]
public sealed class UnitProximityReadyController : MonoBehaviour
{
	#region Serialized Fields
	[Header("Proximity")]
	[SerializeField, Range(0.1f, 5f)] private float m_CheckRadius = 0.5f;
	[SerializeField, Range(0.1f, 1f)] private float m_CheckInterval = 0.35f;
	[SerializeField, Range(0.5f, 5f)] private float m_RetryDistance = 1f;
	[SerializeField, Range(0f, 1f)] private float m_DebounceSeconds = 0.3f;
	[Tooltip("Полу-угол конуса проверки вперёд (градусы). Только союзники в этом конусе считаются помехой.")]
	[SerializeField, Range(1f, 90f)] private float m_CheckHalfAngleDegrees = 10f;
	[Tooltip("Радиус и угол для ВЫХОДА из блокировки (шире чем вход — гистерезис).")]
	[SerializeField, Range(0.5f, 10f)] private float m_HysteresisRadius = 3f;
	[SerializeField, Range(1f, 90f)] private float m_HysteresisHalfAngleDegrees = 20f;
	[Tooltip("Минимальное время блокировки перед разблокировкой.")]
	[SerializeField, Range(0f, 2f)] private float m_MinBlockSeconds = 0.5f;
	[SerializeField] private LayerMask m_CheckLayers = ~0;
	[SerializeField] private QueryTriggerInteraction m_TriggerInteraction = QueryTriggerInteraction.Ignore;

	[Header("Debug")]
	[SerializeField] private bool m_LogProximity;

	[Header("References")]
	[SerializeField] private UnitBusyState m_BusyState;
	[SerializeField] private UnitTeam m_Team;
	[SerializeField] private UnitWeaponReadyHandsLayer m_ReadyHands;
	#endregion

	#region Private Fields
	private const int c_HitBufferSize = 64;
	private const float c_BodyQueryHeight = 1.82f;

	private Collider[] m_ProximityHits;
	private float m_NextCheckTime;
	private bool m_IsBlocked;
	private Vector3 m_BlockedPosition;
	private float m_LastUnblockTime;
	private float m_BlockedTime;
	private Transform m_BlockedFriendlyRoot;
	private bool m_MonitoringRegistered;
	private bool m_Disabling;
	private UnitAllyFireStepController m_AllyFireStep;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		m_ProximityHits = new Collider[c_HitBufferSize];

		if (m_BusyState == null)
			m_BusyState = GetComponent<UnitBusyState>();
		if (m_Team == null)
			m_Team = GetComponent<UnitTeam>();
		if (m_ReadyHands == null)
			m_ReadyHands = GetComponent<UnitWeaponReadyHandsLayer>();
	}

	private void OnEnable()
	{
		m_Disabling = false;
		m_IsBlocked = false;
		m_BlockedFriendlyRoot = null;
		m_NextCheckTime = Time.time + Random.Range(0f, Mathf.Max(0.01f, m_CheckInterval));
		m_LastUnblockTime = 0f;
		m_MonitoringRegistered = false;
		RefreshMonitoringRegistration();
	}

	private void OnDisable()
	{
		m_Disabling = true;
		if (m_MonitoringRegistered)
		{
			m_MonitoringRegistered = false;
			UnitCombatLifecycleScheduler.UnregisterProximityMonitor(this);
		}

		if (m_IsBlocked)
			ClearBlockedState();
		m_BlockedFriendlyRoot = null;
		m_Disabling = false;
	}
	#endregion

	#region Public Methods
	/// <summary>Call from pose changes so the lazy scheduler tracks only ready/raised/blocked units.</summary>
	public void NotifyWeaponStateChanged()
	{
		RefreshMonitoringRegistration();
	}

	/// <summary>One lazy cadence call from the shared scheduler (registered only while needed).</summary>
	public void RunProximityMaintenance(float _now)
	{
		if (!m_MonitoringRegistered)
			return;
		if (m_BusyState == null || m_Team == null)
			return;

		if (!ShouldMonitorProximity())
		{
			RefreshMonitoringRegistration();
			return;
		}

		bool forceCheck = false;
		if (m_IsBlocked)
		{
			Vector3 delta = transform.position - m_BlockedPosition;
			delta.y = 0f;
			if (delta.sqrMagnitude >= m_RetryDistance * m_RetryDistance)
				forceCheck = true;
		}

		if (!forceCheck && _now < m_NextCheckTime)
			return;

		m_NextCheckTime = _now + Mathf.Max(0.01f, m_CheckInterval);

		bool foundFriendly = HasFriendlyOrNeutralNearby(out Transform friendlyRoot);
		m_BlockedFriendlyRoot = friendlyRoot;
		if (foundFriendly)
		{
			if (m_LogProximity)
				Debug.Log($"[Prox] {name}: FOUND '{friendlyRoot?.root.name}' — blocking", this);
			SetBlocked();
		}
		else if (m_IsBlocked)
		{
			SetUnblockedIfDebounced();
		}
	}

	public bool IsProximityMonitorRegistered => m_MonitoringRegistered;

	/// <summary>Same cone/radius predicate evaluated at a hypothetical position/facing (step candidate).</summary>
	public bool WouldBlockFrom(Vector3 _origin, Vector3 _forward)
	{
		if (m_Team == null)
			return false;
		return HasFriendlyOrNeutralInCone(
			_origin,
			_forward,
			m_CheckRadius,
			m_CheckHalfAngleDegrees,
			out _,
			out _);
	}
	#endregion

	#region Private Methods
	private void RefreshMonitoringRegistration()
	{
		if (m_Disabling || !isActiveAndEnabled)
			return;

		bool shouldMonitor = ShouldMonitorProximity();
		if (shouldMonitor == m_MonitoringRegistered)
			return;

		m_MonitoringRegistered = shouldMonitor;
		if (shouldMonitor)
			UnitCombatLifecycleScheduler.RegisterProximityMonitor(this);
		else
			UnitCombatLifecycleScheduler.UnregisterProximityMonitor(this);
	}

	private bool ShouldMonitorProximity()
	{
		if (m_IsBlocked)
			return true;
		if (m_ReadyHands == null)
			return false;
		if (m_ReadyHands.IsWeaponReadyToFire())
			return true;

		WeaponPoseState pose = m_ReadyHands.EffectivePoseState;
		return pose == WeaponPoseState.LowReady || pose.IsWeaponRaised();
	}

	private bool HasFriendlyOrNeutralNearby(out Transform _friendlyRoot)
	{
		float radius = m_IsBlocked ? m_HysteresisRadius : m_CheckRadius;
		float halfAngle = m_IsBlocked ? m_HysteresisHalfAngleDegrees : m_CheckHalfAngleDegrees;
		return HasFriendlyOrNeutralInCone(
			transform.position,
			transform.forward,
			radius,
			halfAngle,
			out _friendlyRoot,
			out _);
	}

	private bool HasFriendlyOrNeutralInCone(
		Vector3 _origin,
		Vector3 _forward,
		float _radius,
		float _halfAngle,
		out Transform _friendlyRoot,
		out Transform _firstRoot)
	{
		_friendlyRoot = null;
		_firstRoot = null;

		int hitCount = Physics.OverlapCapsuleNonAlloc(
			_origin,
			_origin + Vector3.up * c_BodyQueryHeight,
			_radius,
			m_ProximityHits,
			m_CheckLayers,
			m_TriggerInteraction);

		if (hitCount >= c_HitBufferSize && m_LogProximity)
			Debug.LogWarning($"[Prox] {name}: buffer FULL ({c_HitBufferSize})", this);

		Vector3 forward = _forward;
		forward.y = 0f;
		if (forward.sqrMagnitude < 0.0001f)
			forward = Vector3.forward;

		UnitTeamId myTeam = m_Team.Team;
		bool foundAny = false;
		for (int i = 0; i < hitCount; i++)
		{
			Collider col = m_ProximityHits[i];
			if (col == null)
				continue;

			if (!col.TryGetComponent(out UnitBodyHitZone _))
				continue;

			Transform colTransform = col.transform;
			if (colTransform == transform || colTransform.IsChildOf(transform))
				continue;

			UnitTeam colTeam = col.GetComponentInParent<UnitTeam>();
			if (colTeam == null)
				continue;

			bool isFriendly = colTeam.Team == myTeam;
			bool isNeutral = colTeam.Team == UnitTeamId.Neutral;
			if (!isFriendly && !isNeutral)
				continue;

			if (colTransform.GetComponentInParent<UnitVision>() == null)
				continue;

			Vector3 toTarget = colTransform.position - _origin;
			toTarget.y = 0f;
			float angle = Vector3.Angle(forward, toTarget);
			if (angle > _halfAngle)
				continue;

			if (!foundAny)
			{
				foundAny = true;
				_firstRoot = colTransform.root;
			}

			if (isFriendly)
			{
				_friendlyRoot = colTeam.transform;
				break;
			}
		}

		return foundAny;
	}

	private void SetBlocked()
	{
		if (m_IsBlocked)
		{
			m_BlockedPosition = transform.position;
			m_BlockedTime = Time.time;
			return;
		}

		if (m_LogProximity)
			Debug.Log($"[Prox] {name}: BLOCK", this);

		m_IsBlocked = true;
		m_BlockedPosition = transform.position;
		m_BlockedTime = Time.time;

		m_BusyState?.SetReasonActive(UnitBusyState.BusyReason.ProximityRelax, true);
		m_ReadyHands?.SetProximityReadyBlock(true);
		RefreshMonitoringRegistration();

		Transform friendlyRoot = m_BlockedFriendlyRoot;
		if (friendlyRoot != null)
		{
			if (m_AllyFireStep == null)
			{
				if (!TryGetComponent(out m_AllyFireStep))
					m_AllyFireStep = gameObject.AddComponent<UnitAllyFireStepController>();
			}

			if (m_AllyFireStep != null)
				m_AllyFireStep.TryRequestFromProximity(friendlyRoot);
		}
	}

	private void SetUnblockedIfDebounced()
	{
		if (Time.time - m_BlockedTime < m_MinBlockSeconds)
		{
			if (m_LogProximity)
				Debug.Log($"[Prox] {name}: unblock pending — min block {(m_MinBlockSeconds - (Time.time - m_BlockedTime)):F2}s remaining", this);
			return;
		}

		if (Time.time - m_LastUnblockTime < m_DebounceSeconds)
		{
			if (m_LogProximity)
				Debug.Log($"[Prox] {name}: unblock pending — debounce {m_DebounceSeconds - (Time.time - m_LastUnblockTime):F2}s", this);
			return;
		}

		if (m_LogProximity)
			Debug.Log($"[Prox] {name}: UNBLOCK", this);

		m_IsBlocked = false;
		m_BlockedFriendlyRoot = null;
		m_LastUnblockTime = Time.time;

		m_BusyState?.SetReasonActive(UnitBusyState.BusyReason.ProximityRelax, false);
		m_ReadyHands?.SetProximityReadyBlock(false);
		RefreshMonitoringRegistration();
	}

	private void ClearBlockedState()
	{
		m_IsBlocked = false;
		m_BlockedFriendlyRoot = null;
		m_BusyState?.SetReasonActive(UnitBusyState.BusyReason.ProximityRelax, false);
		m_ReadyHands?.SetProximityReadyBlock(false);
	}
	#endregion

#if UNITY_EDITOR
	private void OnDrawGizmosSelected()
	{
		Gizmos.color = m_IsBlocked ? new Color(1f, 0.3f, 0.1f, 0.4f) : new Color(0.3f, 1f, 0.3f, 0.2f);
		Gizmos.DrawWireSphere(transform.position, m_CheckRadius);
	}
#endif
}
