using UnityEngine;

/// <summary>
/// Боевая модель: мгновенный нокаут зависит от травмы, тяжести и источника.
/// Две ноги и накопленные раны выводят из боя без обязательной потери сознания.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(UnitConsciousness))]
[RequireComponent(typeof(UnitHealth))]
public sealed class UnitConsciousnessRules : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private UnitConsciousness m_Consciousness;
	[SerializeField] private UnitHealth m_UnitHealth;

	[Header("Delayed Knockout")]
	[SerializeField, Min(2)] private int m_SeriousInjuryCountForKnockout = 2;
	[SerializeField, Min(2)] private int m_TotalInjuryCountForKnockout = 3;
	[SerializeField, Min(0f)] private float m_DelayedKnockoutMinSeconds = 8f;
	[SerializeField, Min(0f)] private float m_DelayedKnockoutMaxSeconds = 20f;

	[Header("Fall Impulse")]
	[SerializeField, Min(0f)] private float m_HitImpulse = 1.2f;
	[SerializeField, Min(0f)] private float m_HitUpImpulse = 0f;

	[Header("Debug")]
	[SerializeField] private bool m_LogConsciousness = false;
	#endregion

	#region Private Fields
	private bool m_HasDelayedKnockout;
	private float m_DelayedKnockoutAt;
	private DamageHitInfo m_DelayedHitInfo;
	private UnitRagdollController.RagdollFallProfile m_DelayedFallProfile;
	private bool m_Subscribed;
	#endregion

	#region Public Properties
	public bool HasScheduledDelayedKnockout => m_HasDelayedKnockout;
	public float DelayedKnockoutAt => m_DelayedKnockoutAt;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		ResolveReferences();
		Subscribe();
	}

	private void OnDisable()
	{
		CancelDelayedKnockout();
	}

	private void OnDestroy()
	{
		Unsubscribe();
	}
	#endregion

	#region Public Methods
	/// <summary>Совместимость: ручная оценка после попадания вне пакета.</summary>
	public void EvaluateAfterInjury(DamageHitInfo _hitInfo, InjuryUiEntry _newInjury)
	{
		ResolveReferences();
		if (m_UnitHealth == null)
			return;

		EvaluateCurrentState(_hitInfo);
	}

	/// <summary>Проверяется на секундном тике здоровья; корутины нет.</summary>
	public void TickDelayedKnockout(float _now)
	{
		if (!m_HasDelayedKnockout)
			return;

		ResolveReferences();

		if (m_UnitHealth == null || m_UnitHealth.IsDead ||
		    m_Consciousness == null || !m_Consciousness.CanAct)
		{
			CancelDelayedKnockout();
			return;
		}

		if (_now < m_DelayedKnockoutAt)
			return;

		m_HasDelayedKnockout = false;
		Log("отложенное выбывание из боя выполнено");
		m_Consciousness.EnterCombatIncapacitated(m_DelayedHitInfo, m_DelayedFallProfile);
	}

	public void CancelDelayedKnockout()
	{
		if (!m_HasDelayedKnockout)
			return;

		m_HasDelayedKnockout = false;
		Log("отложенное падение отменено");
	}
	#endregion

	#region Private Methods
	private void Subscribe()
	{
		if (m_Subscribed || m_UnitHealth == null)
			return;

		m_UnitHealth.Changed += HandleHealthChanged;
		m_UnitHealth.InjuriesCleared += HandleInjuriesCleared;
		m_Subscribed = true;
	}

	private void Unsubscribe()
	{
		if (!m_Subscribed || m_UnitHealth == null)
			return;

		m_UnitHealth.Changed -= HandleHealthChanged;
		m_UnitHealth.InjuriesCleared -= HandleInjuriesCleared;
		m_Subscribed = false;
	}

	private void ResolveReferences()
	{
		if (m_Consciousness == null)
			m_Consciousness = GetComponent<UnitConsciousness>();
		if (m_UnitHealth == null)
			m_UnitHealth = GetComponent<UnitHealth>();
	}

	private void HandleHealthChanged()
	{
		ResolveReferences();
		if (m_UnitHealth == null || m_Consciousness == null)
			return;
		if (m_UnitHealth.IsDead)
		{
			CancelDelayedKnockout();
			return;
		}
		if (!m_UnitHealth.HasInjuries)
		{
			CancelDelayedKnockout();
			m_Consciousness.ClearCombatIncapacitation();
			return;
		}

		EvaluateCurrentState(m_UnitHealth.LastDamageContext);
	}

	private void HandleInjuriesCleared()
	{
		CancelDelayedKnockout();
		m_Consciousness?.ClearCombatIncapacitation();
	}

	private void EvaluateCurrentState(DamageHitInfo _hitInfo)
	{
		if (m_Consciousness == null || m_UnitHealth == null)
			return;
		if (!m_Consciousness.CanAct || m_UnitHealth.IsDead)
			return;

		// Явный нокаут проверяется до правила двух ног: взрывная травма лёгких
		// не должна превращаться в простое выбывание только из-за переломов ног.
		if (TryFindInstantUnconsciousInjury(out InjuryUiEntry instantInjury))
		{
			BodyPartType bodyPart = instantInjury.BodyPart != BodyPartType.Unknown
				? instantInjury.BodyPart
				: _hitInfo.BodyPart;
			UnitRagdollController.RagdollFallProfile profile =
				ResolveFallProfile(bodyPart, instantInjury, _hitInfo.IncomingDirection);
			Log($"мгновенное падение | травма={instantInjury.StatusLocalizationKey} | profile={profile}");
			KnockoutNow(_hitInfo, profile);
			return;
		}

		if (m_UnitHealth.HasTwoIncapacitatingLegInjuries)
		{
			Log("выбывание из боя: обе ноги incapacitating, сознание сохранено");
			CancelDelayedKnockout();
			m_Consciousness.EnterCombatIncapacitated(
				_hitInfo,
				UnitRagdollController.RagdollFallProfile.LegBuckle);
			return;
		}

		if (!ShouldScheduleDelayedKnockout())
		{
			Log(
				$"без падения | serious={m_UnitHealth.SeriousInjuryCount}/{m_SeriousInjuryCountForKnockout} | " +
				$"total={m_UnitHealth.NormalPlusInjuryCount}/{m_TotalInjuryCountForKnockout}");
			return;
		}

		ScheduleDelayedKnockout(_hitInfo);
	}

	private bool TryFindInstantUnconsciousInjury(out InjuryUiEntry _injury)
	{
		_injury = default;
		for (int i = 0; i < m_UnitHealth.InjuryCount; i++)
		{
			if (!m_UnitHealth.TryGetInjury(i, out InjuryUiEntry injury))
				continue;
			if (injury.IsStabilized)
				continue;

			InjuryDefinition definition = injury.Definition;
			if (definition == null && !injury.TryResolveDefinition(out definition))
				continue;

			if (definition.CanCauseInstantUnconscious(injury.Severity, injury.Source))
			{
				_injury = injury;
				return true;
			}
		}

		return false;
	}

	private bool ShouldScheduleDelayedKnockout()
	{
		if (m_UnitHealth.NormalPlusInjuryCount >= m_TotalInjuryCountForKnockout)
			return true;

		return m_UnitHealth.SeriousInjuryCount >= m_SeriousInjuryCountForKnockout;
	}

	private void ScheduleDelayedKnockout(DamageHitInfo _hitInfo)
	{
		if (m_HasDelayedKnockout)
			return;

		float minDelay = Mathf.Min(m_DelayedKnockoutMinSeconds, m_DelayedKnockoutMaxSeconds);
		float maxDelay = Mathf.Max(m_DelayedKnockoutMinSeconds, m_DelayedKnockoutMaxSeconds);
		float delay = maxDelay <= minDelay ? minDelay : Random.Range(minDelay, maxDelay);

		m_HasDelayedKnockout = true;
		m_DelayedKnockoutAt = Time.time + delay;
		m_DelayedHitInfo = _hitInfo;
		m_DelayedFallProfile = ResolveFallProfile(
			_hitInfo.BodyPart,
			m_UnitHealth.LastAppliedInjury,
			_hitInfo.IncomingDirection);
		Log(
			$"отложенное падение через {delay:F1}с | serious={m_UnitHealth.SeriousInjuryCount} | " +
			$"total={m_UnitHealth.NormalPlusInjuryCount}");
	}

	private void KnockoutNow(DamageHitInfo _hitInfo, UnitRagdollController.RagdollFallProfile _profile)
	{
		CancelDelayedKnockout();
		EnterUnconscious(_hitInfo, _profile);
	}

	private void EnterUnconscious(DamageHitInfo _hitInfo, UnitRagdollController.RagdollFallProfile _profile)
	{
		if (m_Consciousness == null || !m_Consciousness.IsConscious)
			return;

		m_Consciousness.EnterUnconscious(_hitInfo, _profile);
	}

	private UnitRagdollController.RagdollFallProfile ResolveFallProfile(
		BodyPartType _bodyPart,
		InjuryUiEntry _injury,
		Vector3 _hitDirection)
	{
		float forwardness = _hitDirection.sqrMagnitude > 0.0001f
			? Vector3.Dot(_hitDirection.normalized, transform.forward)
			: 0f;

		if (m_LogConsciousness)
		{
			Debug.Log(
				$"[Сознание] {name} | выбор профиля: bodyPart={_bodyPart} | " +
				$"hitDir={_hitDirection.normalized:F2} | forwardness={forwardness:F2} | " +
				$"injury={_injury.StatusLocalizationKey}",
				this);
		}

		if (_bodyPart == BodyPartType.LeftLeg || _bodyPart == BodyPartType.RightLeg)
			return UnitRagdollController.RagdollFallProfile.LegBuckle;

		if (_bodyPart == BodyPartType.Head || _bodyPart == BodyPartType.Neck)
		{
			if (forwardness > 0.3f)
				return UnitRagdollController.RagdollFallProfile.BackwardKnockback;
			if (forwardness < -0.3f)
				return UnitRagdollController.RagdollFallProfile.ForwardCollapse;
			return Mathf.Abs(forwardness) < 0.3f
				? UnitRagdollController.RagdollFallProfile.SideSpin
				: UnitRagdollController.RagdollFallProfile.HeavyDrop;
		}

		if (Mathf.Abs(forwardness) < 0.3f)
			return UnitRagdollController.RagdollFallProfile.SideSpin;

		if (forwardness > 0f)
			return UnitRagdollController.RagdollFallProfile.BackwardKnockback;

		return UnitRagdollController.RagdollFallProfile.ForwardCollapse;
	}

	private void Log(string _message)
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		if (!m_LogConsciousness)
			return;

		Debug.Log($"[Сознание] {name} | {_message}", this);
#endif
	}
	#endregion
}

