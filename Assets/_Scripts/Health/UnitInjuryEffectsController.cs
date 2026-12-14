using UnityEngine;

/// <summary>
/// Пересчитывает эффекты травм только по UnitHealth.Changed и раздаёт готовый snapshot.
/// Собственного Update нет; здоровый юнит не выполняет периодическую работу.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(UnitHealth))]
public sealed class UnitInjuryEffectsController : MonoBehaviour
{
	#region Constants
	private const float c_TwoArmsDispersionMultiplier = 1.25f;
	private const float c_TwoArmsAimTimeMultiplier = 1.20f;
	private const float c_TwoArmsRecoilAddedMultiplier = 1.15f;
	private const float c_TwoArmsRecoilRecoveryMultiplier = 0.90f;
	#endregion

	#region Private Fields
	private UnitHealth m_Health;
	private UnitCombatCondition m_CombatCondition;
	private UnitStamina m_Stamina;
	private UnitNavLocomotionDriver m_NavDriver;
	private UnitClickToMove m_ClickToMove;

	private UnitInjuryEffects m_Current;
	private bool m_HasSnapshot;
	private bool m_Subscribed;
	#endregion

	#region Public Properties
	public UnitInjuryEffects CurrentEffects => m_HasSnapshot ? m_Current : UnitInjuryEffects.Neutral();
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		ResolveReferences();
	}

	private void OnEnable()
	{
		Subscribe();
		Rebuild();
	}

	private void OnDisable()
	{
		Unsubscribe();
	}
	#endregion

	#region Public Methods
	public void RefreshNow()
	{
		ResolveReferences();
		Rebuild();
	}
	#endregion

	#region Private Methods
	private void ResolveReferences()
	{
		if (m_Health == null)
			m_Health = GetComponent<UnitHealth>();
		if (m_CombatCondition == null)
			m_CombatCondition = GetComponent<UnitCombatCondition>();
		if (m_Stamina == null)
			m_Stamina = GetComponent<UnitStamina>();
		if (m_NavDriver == null)
			m_NavDriver = GetComponent<UnitNavLocomotionDriver>();
		if (m_ClickToMove == null)
			m_ClickToMove = GetComponent<UnitClickToMove>();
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
		Rebuild();
	}

	private void Rebuild()
	{
		using (InfantryProfilerMarkers.InjuryEffectsRebuild.Auto())
		{
			ResolveReferences();
			if (m_Health == null)
				return;

			UnitInjuryEffects effects = BuildEffects(m_Health);
			if (m_HasSnapshot && m_Current.Equals(effects))
				return;

			m_Current = effects;
			m_HasSnapshot = true;
			Apply(effects);
		}
	}

	private static UnitInjuryEffects BuildEffects(UnitHealth _health)
	{
		UnitInjuryEffects effects = UnitInjuryEffects.Neutral();
		bool leftArm = false;
		bool rightArm = false;

		for (int i = 0; i < _health.InjuryCount; i++)
		{
			if (!_health.TryGetInjury(i, out InjuryUiEntry injury))
				continue;

			InjuryDefinition definition = injury.Definition;
			if (definition == null && !injury.TryResolveDefinition(out definition))
				continue;

			if (!InjurySeverityTable.IsIncapacitating(injury.Severity))
				continue;

			bool stabilized = injury.IsStabilized;
			effects.HeavyPain |= definition.HeavyPain;
			effects.NoSprint |= stabilized ? definition.StabilizedNoSprint : definition.NoSprint;
			effects.MovementSpeedMultiplier = Mathf.Min(
				effects.MovementSpeedMultiplier,
				GetMovementMultiplier(definition, stabilized));
			effects.AimTimeMultiplier = Mathf.Max(
				effects.AimTimeMultiplier,
				definition.GetAimTimeMultiplier(stabilized));
			effects.DispersionMultiplier = Mathf.Max(
				effects.DispersionMultiplier,
				definition.GetDispersionMultiplier(stabilized));
			effects.ReloadSpeedMultiplier = Mathf.Max(
				effects.ReloadSpeedMultiplier,
				definition.GetReloadSpeedMultiplier(stabilized));
			effects.RecoilAddedMultiplier = Mathf.Max(
				effects.RecoilAddedMultiplier,
				definition.GetRecoilAddedMultiplier(stabilized));
			effects.RecoilRecoveryMultiplier = Mathf.Min(
				effects.RecoilRecoveryMultiplier,
				definition.GetRecoilRecoveryMultiplier(stabilized));
			effects.StaminaCapacityMultiplier = Mathf.Min(
				effects.StaminaCapacityMultiplier,
				definition.GetStaminaCapacityMultiplier(stabilized));
			effects.StaminaDrainMultiplier = Mathf.Max(
				effects.StaminaDrainMultiplier,
				definition.GetStaminaDrainMultiplier(stabilized));
			effects.StaminaRecoveryMultiplier = Mathf.Min(
				effects.StaminaRecoveryMultiplier,
				definition.GetStaminaRecoveryMultiplier(stabilized));

			if (injury.BodyPart == BodyPartType.LeftArm)
				leftArm = true;
			else if (injury.BodyPart == BodyPartType.RightArm)
				rightArm = true;

			if (BodyPartTypeUtility.IsLeg(injury.BodyPart))
				effects.LegsWounded = true;
		}

		effects.ArmsWounded = leftArm || rightArm;
		if (leftArm && rightArm)
		{
			effects.DispersionMultiplier *= c_TwoArmsDispersionMultiplier;
			effects.AimTimeMultiplier *= c_TwoArmsAimTimeMultiplier;
			effects.RecoilAddedMultiplier *= c_TwoArmsRecoilAddedMultiplier;
			effects.RecoilRecoveryMultiplier *= c_TwoArmsRecoilRecoveryMultiplier;
		}

		return effects;
	}

	private static float GetMovementMultiplier(InjuryDefinition _definition, bool _stabilized)
	{
		return _stabilized
			? _definition.GetStabilizedMovementSpeedMultiplier()
			: Mathf.Max(0.01f, _definition.MovementSpeedMultiplier);
	}

	private void Apply(in UnitInjuryEffects _effects)
	{
		m_CombatCondition?.ApplyInjuryEffects(_effects);
		m_Stamina?.SetInjuryModifiers(
			_effects.StaminaCapacityMultiplier,
			_effects.StaminaDrainMultiplier,
			_effects.StaminaRecoveryMultiplier);

		if (m_NavDriver != null)
			m_NavDriver.SetInjuryMovement(_effects.NoSprint, _effects.MovementSpeedMultiplier);
		else if (m_ClickToMove != null)
			m_ClickToMove.SetInjuryMovement(_effects.NoSprint);
	}
	#endregion
}

