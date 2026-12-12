using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Верхнеуровневый сценарий противника. Не воспринимает мир и не двигает юнита сам:
/// выдаёт приказы общему <see cref="UnitAIController"/>. У игрока этот компонент отключён.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(30)]
public sealed class UnitEnemyScenarioController : MonoBehaviour
{
	public enum ScenarioKind
	{
		/// <summary>Удерживать точку спавна; атаковать видимую цель и искать её после потери.</summary>
		HoldPosition = 0
	}

	[SerializeField] private ScenarioKind m_Scenario = ScenarioKind.HoldPosition;
	[SerializeField] private bool m_FleeOnCriticalWound = true;
	[SerializeField, Min(1f)] private float m_FleeDistance = 12f;
	[SerializeField, Min(0.5f)] private float m_NavMeshSampleRadius = 4f;

	private UnitAIController m_AI;
	private UnitHealth m_Health;
	private ImmediateThreatSource m_Threat;
	private bool m_Configured;
	private bool m_ScenarioActive;
	private bool m_InitialOrderIssued;

	public ScenarioKind Scenario => m_Scenario;
	public bool IsScenarioActive => m_ScenarioActive;
	public bool FleeOnCriticalWound => m_FleeOnCriticalWound;
	public float FleeDistance => m_FleeDistance;

	private void Awake()
	{
		CacheComponents();
	}

	private void OnEnable()
	{
		if (m_Configured)
			ActivateScenario(false);
	}

	private void OnDisable()
	{
		m_ScenarioActive = false;
		UnsubscribeHealth();
	}

	private void OnDestroy()
	{
		UnsubscribeHealth();
	}

	/// <summary>Вызывается после настройки роли и включения тактического AI.</summary>
	public void BeginScenario()
	{
		CacheComponents();
		m_Configured = true;
		ActivateScenario(true);
	}

	public void StopScenario()
	{
		m_Configured = false;
		m_ScenarioActive = false;
		m_InitialOrderIssued = false;
		UnsubscribeHealth();
		enabled = false;
	}

	/// <summary>Проверка для детерминированных тестов и внешних событий ранения.</summary>
	public void EvaluateSurvival()
	{
		if (!m_ScenarioActive || !m_FleeOnCriticalWound || m_AI == null || m_Health == null)
			return;
		if (!m_AI.IsAutonomousEnemy || !m_Health.IsCriticallyWounded || m_Health.IsDead)
			return;
		if (!UnitLifeStateMath.AllowsTactical(UnitLifeStateMath.Resolve(this)))
			return;
		if (m_AI.CurrentState == UnitAIState.Flee)
			return;
		if (!UnitAIControlPolicy.AllowsAutonomousEscape(m_AI.ControlMode))
			return;

		Vector3 threatPosition = default;
		bool hasThreat = TryGetThreatPosition(out threatPosition);
		Vector3 destination = UnitEnemyEscapeMath.ResolveDestination(
			transform.position,
			hasThreat,
			threatPosition,
			transform.forward,
			m_FleeDistance);

		if (NavMesh.SamplePosition(destination, out NavMeshHit hit, m_NavMeshSampleRadius, NavMesh.AllAreas))
			destination = hit.position;

		m_AI.SetFlee(destination);
	}

	private void ActivateScenario(bool _issueInitialOrder)
	{
		m_ScenarioActive = m_AI != null && m_AI.IsAutonomousEnemy;
		if (!m_ScenarioActive)
			return;

		m_AI.EnsureStarted();
		UnsubscribeHealth();
		if (m_Health != null)
			m_Health.Changed += HandleHealthChanged;

		if (!_issueInitialOrder || m_InitialOrderIssued)
			return;

		m_InitialOrderIssued = true;
		if (m_Scenario == ScenarioKind.HoldPosition && m_AI.CurrentState == UnitAIState.Idle)
			m_AI.SetDefense(transform.position);
	}

	private bool TryGetThreatPosition(out Vector3 _position)
	{
		_position = default;
		if (m_Threat != null && m_Threat.LastAttacker != null)
		{
			_position = m_Threat.LastAttacker.position;
			return true;
		}

		if (m_AI.CurrentEngageTarget != null)
		{
			_position = m_AI.CurrentEngageTarget.position;
			return true;
		}

		Transform orderedTarget = m_AI.CurrentContext.TargetEntity;
		if (orderedTarget != null)
		{
			_position = orderedTarget.position;
			return true;
		}

		return false;
	}

	private void CacheComponents()
	{
		if (m_AI == null)
			TryGetComponent(out m_AI);
		if (m_Health == null)
			TryGetComponent(out m_Health);
		if (m_Threat == null)
			TryGetComponent(out m_Threat);
	}

	private void HandleHealthChanged()
	{
		EvaluateSurvival();
	}

	private void UnsubscribeHealth()
	{
		if (m_Health != null)
			m_Health.Changed -= HandleHealthChanged;
	}
}
