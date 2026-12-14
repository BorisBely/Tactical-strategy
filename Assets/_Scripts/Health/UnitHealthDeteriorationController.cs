using UnityEngine;

/// <summary>
/// Секундный тик ухудшения: кэшированные pressure rates, фактический dt,
/// проверка отложенного нокаута и отключение для здоровых/мёртвых юнитов.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(63)]
public sealed class UnitHealthDeteriorationController : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private UnitHealth m_Health;
	[SerializeField] private UnitConsciousness m_Consciousness;
	[SerializeField] private UnitConsciousnessRules m_ConsciousnessRules;
	[SerializeField] private UnitSelfStabilizationController m_SelfStabilizationController;
	[SerializeField] private UnitClickToMove m_ClickToMove;
	[SerializeField] private UnitNavLocomotionDriver m_LocomotionDriver;
	[SerializeField, Min(0.1f)] private float m_TickSeconds = 1f;
	[SerializeField, Min(1f)] private float m_LethalPressureThreshold = InjuryDeteriorationTable.LethalPressureThreshold;

	[Header("Debug")]
	[SerializeField] private float m_DebugNextTickTime;
	[SerializeField] private float m_DebugTotalLethalPressure;
	#endregion

	#region Private Fields
	private float m_LastTickTime;
	private bool m_Subscribed;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		ResolveReferences();
		Subscribe();
		UpdateEnabledState();
	}

	private void OnEnable()
	{
		ResolveReferences();
		m_LastTickTime = Time.time;
		float tick = Mathf.Max(0.1f, m_TickSeconds);
		int bucket = m_Health != null ? m_Health.GetEntityId().GetHashCode() & 0x7fffffff : 0;
		float offset = (bucket % 4) * (tick * 0.25f);
		m_DebugNextTickTime = Time.time + offset;
	}

	private void OnDisable()
	{
		m_LastTickTime = 0f;
	}

	private void OnDestroy()
	{
		Unsubscribe();
	}

	private void Update()
	{
		if (m_Health == null)
		{
			enabled = false;
			return;
		}

		if (m_Health.IsDead || !m_Health.HasInjuries)
		{
			enabled = false;
			return;
		}

		float now = Time.time;
		if (now < m_DebugNextTickTime)
			return;

		float dt = m_LastTickTime > 0f ? Mathf.Max(0f, now - m_LastTickTime) : Mathf.Max(0.1f, m_TickSeconds);
		m_LastTickTime = now;
		m_DebugNextTickTime = now + Mathf.Max(0.1f, m_TickSeconds);
		if (dt <= 0f)
			return;

		PerfDiagCpu.Begin(PerfDiagBucket.HealthTick);
		try
		{
			TickDeterioration(dt, now);
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}
	#endregion

	#region Private Methods
	private void ResolveReferences()
	{
		if (m_Health == null)
			m_Health = GetComponent<UnitHealth>();
		if (m_Consciousness == null)
			m_Consciousness = GetComponent<UnitConsciousness>();
		if (m_ConsciousnessRules == null)
			m_ConsciousnessRules = GetComponent<UnitConsciousnessRules>();
		if (m_SelfStabilizationController == null)
			m_SelfStabilizationController = GetComponent<UnitSelfStabilizationController>();
		if (m_ClickToMove == null)
			m_ClickToMove = GetComponent<UnitClickToMove>();
		if (m_LocomotionDriver == null)
			m_LocomotionDriver = GetComponent<UnitNavLocomotionDriver>();
	}

	private void Subscribe()
	{
		if (m_Subscribed || m_Health == null)
			return;

		m_Health.Changed += HandleHealthChanged;
		m_Subscribed = true;
	}

	private void Unsubscribe()
	{
		if (!m_Subscribed || m_Health == null)
			return;

		m_Health.Changed -= HandleHealthChanged;
		m_Subscribed = false;
	}

	private void HandleHealthChanged()
	{
		UpdateEnabledState();
	}

	private void UpdateEnabledState()
	{
		if (m_Health == null)
			return;

		bool shouldRun = !m_Health.IsDead && m_Health.HasInjuries;
		if (enabled != shouldRun)
			enabled = shouldRun;
	}

	private void TickDeterioration(float _deltaSeconds, float _now)
	{
		if (m_Health == null)
			ResolveReferences();
		if (m_Health == null)
			return;

		for (int i = 0; i < m_Health.InjuryCount; i++)
		{
			float pressurePerSecond = m_Health.GetPressurePerSecond(i);
			if (pressurePerSecond <= 0f)
				continue;

			float pressure = pressurePerSecond * _deltaSeconds;
			m_Health.AddLethalPressure(i, pressure);
		}

		m_DebugTotalLethalPressure = m_Health.TotalLethalPressure;
		if (m_DebugTotalLethalPressure >= m_LethalPressureThreshold)
		{
			EnterDeadState();
			return;
		}

		m_ConsciousnessRules?.TickDelayedKnockout(_now);
		m_Health.NotifyVitalsChanged();
	}

	private void EnterDeadState()
	{
		m_SelfStabilizationController?.StopSelfStabilizationWithoutUserCancel();
		m_ClickToMove?.HardStop();
		m_LocomotionDriver?.HardStop();
		m_Health.EnterDead();
		if (m_Consciousness != null && m_Consciousness.IsConscious)
			m_Consciousness.EnterUnconscious();
	}
	#endregion
}
