using UnityEngine;

/// <summary>
/// Per-unit ImmediateThreat window. Written by <see cref="ImmediateThreatSignal"/>
/// (including Gunshot/Hit mapped from <see cref="CombatEventHub"/>).
/// Does not read ThreatLevel, TargetSelector, or UseOfForceEvaluator.
/// Does not call Fire.
/// ARCH.2.9.3: TTL via <see cref="ImmediateThreatMaintenanceScheduler"/>; AI reads flag on dirty edge.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(24)]
public sealed class ImmediateThreatSource : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField, Min(0.05f)] private float m_DurationSeconds = 4f;
	#endregion

	#region Private Fields
	private UnitAIController m_Ai;
	private bool m_WindowActive;
	private float m_ExpiresAtTime;
	private Transform m_LastAttacker;
	private ImmediateThreatCause m_LastCause;
	private float m_AgeSeconds;
	private float m_WindowOpenedAt;
	private bool m_HasSimulatedClock;
	private float m_SimulatedNow;
	#endregion

	#region Public Properties
	public float DurationSeconds
	{
		get => m_DurationSeconds;
		set => m_DurationSeconds = Mathf.Max(0.05f, value);
	}

	public bool WindowActive => m_WindowActive;
	public Transform LastAttacker => m_LastAttacker;
	public ImmediateThreatCause LastCause => m_LastCause;
	public float RemainingSeconds =>
		m_WindowActive ? Mathf.Max(0f, m_ExpiresAtTime - Now()) : 0f;
	public float AgeSeconds => m_WindowActive ? m_AgeSeconds : 0f;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		TryGetComponent(out m_Ai);
	}

	private void OnDisable()
	{
		ImmediateThreatMaintenanceScheduler.Unregister(this);
	}
	#endregion

	#region Public Methods
	public void NotifyHostileAttack(Component _attacker, ImmediateThreatCause _cause)
	{
		if (_attacker == null)
			return;
		if (!UnitTeam.AreHostile(_attacker, this))
			return;
		if (!AllowsThreatOnHost())
			return;

		bool wasActive = m_WindowActive;
		float now = Now();
		m_WindowActive = true;
		m_ExpiresAtTime = now + m_DurationSeconds;
		m_LastAttacker = _attacker.transform;
		m_LastCause = _cause;
		if (!wasActive)
		{
			m_AgeSeconds = 0f;
			m_WindowOpenedAt = now;
		}

		BindAi();
		if (m_Ai != null)
			m_Ai.SetImmediateThreatFlag(true);
		ImmediateThreatMaintenanceScheduler.Register(this);

		if (!wasActive)
		{
			LogChange(true, "set");
			NotifyAiDirtyEdge();
		}
	}

	/// <summary>Legacy/test entry. Not called from <see cref="UnitAIController"/> tick.</summary>
	public void Tick(float _dt)
	{
		if (m_HasSimulatedClock)
		{
			if (_dt < 0f)
				_dt = 0f;
			m_SimulatedNow += _dt;
			TryExpireAt(m_SimulatedNow);
			return;
		}

		TryExpireAt(Time.time);
	}

	public void SetSimulatedTime(float _nowSeconds)
	{
		m_HasSimulatedClock = true;
		m_SimulatedNow = _nowSeconds;
	}

	public void ClearSimulatedTime()
	{
		m_HasSimulatedClock = false;
		m_SimulatedNow = 0f;
	}

	public bool TryExpireAt(float _nowTime)
	{
		if (!m_WindowActive)
			return false;
		m_AgeSeconds = Mathf.Max(0f, _nowTime - m_WindowOpenedAt);
		if (_nowTime < m_ExpiresAtTime)
			return false;
		Expire("Expired");
		return true;
	}

	public void ClearWindow()
	{
		if (!m_WindowActive)
			return;
		Expire("Cleared");
	}
	#endregion

	#region Private Methods
	private float Now() => m_HasSimulatedClock ? m_SimulatedNow : Time.time;

	private bool AllowsThreatOnHost()
	{
		return UnitLifeStateMath.AllowsTactical(UnitLifeStateMath.Resolve(this));
	}

	private void BindAi()
	{
		if (m_Ai == null)
			TryGetComponent(out m_Ai);
	}

	private void NotifyAiDirtyEdge()
	{
		BindAi();
		if (m_Ai == null)
			return;
		m_Ai.NotifyImmediateThreatDirty();
	}

	private void Expire(string _reason)
	{
		m_WindowActive = false;
		m_ExpiresAtTime = 0f;
		ImmediateThreatMaintenanceScheduler.Unregister(this);
		BindAi();
		if (m_Ai != null)
			m_Ai.SetImmediateThreatFlag(false);
		LogChange(false, _reason);
		NotifyAiDirtyEdge();
	}

	private void LogChange(bool _immediate, string _reason)
	{
		if (!UnitActionLog.Enabled)
			return;

		string source = m_LastAttacker != null ? UnitActionLog.Slot(m_LastAttacker) : "none";
		if (_immediate)
		{
			float expires = Now() + RemainingSeconds;
			UnitActionLog.Write(
				this,
				UnitActionLog.Threat,
				"source=" + source +
				" type=" + m_LastCause +
				" immediate=1 expires=" + expires.ToString("0.000"));
			UnitActionLog.Timeline(
				UnitActionLog.Threat,
				"actor=" + UnitActionLog.Slot(this) +
				" source=" + source +
				" type=" + m_LastCause +
				" immediate=1");
			return;
		}

		UnitActionLog.Write(
			this,
			UnitActionLog.Threat,
			"source=" + source + " immediate=0 reason=" + _reason);
		UnitActionLog.Timeline(
			UnitActionLog.Threat,
			"actor=" + UnitActionLog.Slot(this) +
			" source=" + source +
			" immediate=0 reason=" + _reason);
	}
	#endregion
}
