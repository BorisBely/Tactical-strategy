using UnityEngine;

/// <summary>
/// Gameplay recoil: accumulated RecoilOffset in degrees.
/// Does not write bones or weapon local TRS. Does not widen the hitscan cone.
/// Visual recoil (UnitWeaponRecoil) subscribes to ShotFired directly.
/// Pause A: StopFiring does not clear RecoilOffset; recovery continues at full rate.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(58)]
public sealed class UnitWeaponRecoilController : MonoBehaviour, IUnitWeaponCombatTick
{
	[Tooltip("Runtime оружия, где хранится RecoilOffset.")]
	[SerializeField] private UnitWeaponRuntime m_WeaponRuntime;
	[Tooltip("Источник события успешного выстрела.")]
	[SerializeField] private UnitWeaponFireController m_FireController;
	[Tooltip("Проверка ready для логики восстановления отдачи.")]
	[SerializeField] private UnitWeaponReadyHandsLayer m_ReadyHands;
	[SerializeField] private UnitCombatStats m_CombatStats;
	[SerializeField] private UnitIndividualTraits m_IndividualTraits;
	[SerializeField] private UnitCombatCondition m_CombatCondition;
	[SerializeField] private UnitStanceCombatModifiers m_StanceCombatModifiers;
	[SerializeField] private UnitEquipment m_Equipment;

	[Header("Recovery")]
	[Tooltip("Страховочный потолок |RecoilOffset| в градусах.")]
	[SerializeField, Min(0.1f)] private float m_MaxRecoilOffsetDegrees = WeaponRecoilMath.DefaultMaxOffsetDegrees;
	[Tooltip("Множитель восстановления отдачи, пока удерживается огонь.")]
	[SerializeField, Min(0f)] private float m_RecoveryWhileFiringMultiplier = 0.7f;
	[Tooltip("Множитель восстановления отдачи, если оружие сейчас не на ready.")]
	[SerializeField, Min(0f)] private float m_RecoveryWhenNotReadyMultiplier = 1.2f;

	[Header("Debug")]
	[SerializeField] private Vector2 m_DebugLastKick;
	[SerializeField, Min(0f)] private float m_DebugLastRecoveryPerSecond;
	[SerializeField, Min(0.01f)] private float m_DebugSkillRecoilAddedMultiplier = 1f;
	[SerializeField, Min(0.01f)] private float m_DebugConditionRecoilAddedMultiplier = 1f;
	[SerializeField, Min(0.01f)] private float m_DebugSkillRecoveryMultiplier = 1f;
	[SerializeField, Min(0.01f)] private float m_DebugConditionRecoveryMultiplier = 1f;

	#region Recovery Cache (Phase 3: skip mode resolution + attachment loops on the recovery tick)
	private static readonly ArmFatigueEffects s_NeutralFatigueEffects =
		ArmFatigueMath.Evaluate(0f, ArmFatigueProfile.PlayPrototype());

	private ReadinessController m_CachedRecoveryReadiness;
	private WeaponAttachmentDefinition[] m_CachedRecoveryAttachments;
	private float m_CachedAttachmentRecoveryProduct = 1f;
	#endregion

	public float MaxRecoilOffsetDegrees => m_MaxRecoilOffsetDegrees;
	public int RecoilShotIndex =>
		m_WeaponRuntime != null && m_WeaponRuntime.TransientState != null
			? m_WeaponRuntime.TransientState.RecoilShotIndex
			: 0;

	public Vector2 RecoilOffset =>
		m_WeaponRuntime != null && m_WeaponRuntime.TransientState != null
			? m_WeaponRuntime.TransientState.RecoilOffset
			: Vector2.zero;
	public float RecoilOffsetMagnitude => RecoilOffset.magnitude;
	public float Stability01 => 1f - Mathf.Clamp01(RecoilOffsetMagnitude / Mathf.Max(0.01f, m_MaxRecoilOffsetDegrees));
	public float RecoveryWhileFiringMultiplier => m_RecoveryWhileFiringMultiplier;
	public bool IsRecoveringWhileFiring =>
		m_FireController != null && m_FireController.IsFiringCommandActive;
	public Vector2 LastKick { get; private set; }
	public float LastVisualImpulse { get; private set; }

	private void Awake()
	{
		if (m_WeaponRuntime == null)
			m_WeaponRuntime = GetComponent<UnitWeaponRuntime>();
		if (m_FireController == null)
			m_FireController = GetComponent<UnitWeaponFireController>();
		if (m_ReadyHands == null)
			m_ReadyHands = GetComponent<UnitWeaponReadyHandsLayer>();
		if (m_CombatStats == null)
			m_CombatStats = GetComponent<UnitCombatStats>();
		if (m_IndividualTraits == null)
			m_IndividualTraits = GetComponent<UnitIndividualTraits>();
		if (m_CombatCondition == null)
			m_CombatCondition = GetComponent<UnitCombatCondition>();
		if (m_StanceCombatModifiers == null)
			m_StanceCombatModifiers = GetComponent<UnitStanceCombatModifiers>();
		if (m_Equipment == null)
			m_Equipment = GetComponent<UnitEquipment>();
		ResolveCachedRecoveryReadiness();
	}

	private void ResolveCachedRecoveryReadiness()
	{
		if (m_CachedRecoveryReadiness != null)
			return;
		UnitAIController ai;
		if (TryGetComponent(out ai) && ai != null)
			m_CachedRecoveryReadiness = ai.Readiness;
	}

	private void OnEnable()
	{
		if (m_FireController != null)
			m_FireController.ShotFired += HandleShotFired;
	}

	private void OnDisable()
	{
		UnitWeaponCombatTickScheduler.Deactivate(this);
		if (m_FireController != null)
			m_FireController.ShotFired -= HandleShotFired;
	}

	public void RunWeaponCombatTick(float _deltaTime)
	{
		if (m_WeaponRuntime == null || m_WeaponRuntime.TransientState == null ||
		    m_WeaponRuntime.CurrentWeaponDefinition == null)
		{
			UnitWeaponCombatTickScheduler.Deactivate(this);
			return;
		}
		if (!UnitWeaponCombatActivity.ShouldTickRecoil(m_WeaponRuntime))
		{
			m_DebugLastRecoveryPerSecond = 0f;
			UnitWeaponCombatTickScheduler.Deactivate(this);
			return;
		}

		Vector2 current = m_WeaponRuntime.TransientState.RecoilOffset;
		if (current.sqrMagnitude <= 1e-10f)
		{
			m_DebugLastRecoveryPerSecond = 0f;
			UnitWeaponCombatTickScheduler.Deactivate(this);
			return;
		}

		float recoveryPerSecond = CalculateCurrentRecoveryPerSecond();
		m_DebugLastRecoveryPerSecond = recoveryPerSecond;
		Vector2 next = WeaponRecoilMath.Recover(current, recoveryPerSecond, _deltaTime);
		if (next != current)
			m_WeaponRuntime.SetRecoilOffset(next);
	}

	public float GetCurrentRecoveryPerSecond()
	{
		return CalculateCurrentRecoveryPerSecond();
	}

	/// <summary>#14B.7: RecoilControl after ArmFatigue. Existing skill curve.</summary>
	public float SampleEffectiveRecoilControl()
	{
		return ResolveFatigueRecoilControl();
	}

	/// <summary>#14B.7: skill recovery multiplier on the closed RecoilOffset path.</summary>
	public float SampleSkillRecoveryMultiplier()
	{
		UnitCombatStats stats = ResolveCombatStats();
		if (stats == null)
			return 1f;
		return stats.GetRecoilRecoveryMultiplier(ResolveFatigueRecoilControl());
	}

	public float ComputeVisualImpulsePerShot(AmmoDefinition _ammoDefinition)
	{
		WeaponRecoilKick kick = CalculateKick(_ammoDefinition);
		return kick.VisualImpulse;
	}

	public Vector2 PredictOffsetAfterShots(int _shotCount)
	{
		WeaponRecoilContext context = BuildContext(null);
		return WeaponRecoilMath.PredictOffsetAfterShots(in context, _shotCount);
	}

	public Vector2 PredictOffsetAfterBurstAndPause(int _burstShotCount, float _pauseSeconds)
	{
		WeaponRecoilContext context = BuildContext(null);
		return WeaponRecoilMath.PredictOffsetAfterBurstAndPause(in context, _burstShotCount, _pauseSeconds);
	}

	public void ResetRecoilOffset()
	{
		if (m_WeaponRuntime == null)
			return;

		m_WeaponRuntime.SetRecoilOffset(Vector2.zero, 0f, 0);
		LastKick = Vector2.zero;
		LastVisualImpulse = 0f;
		m_DebugLastKick = Vector2.zero;
		m_DebugLastRecoveryPerSecond = 0f;
	}

	private void HandleShotFired(AmmoDefinition _ammoDefinition)
	{
		if (m_WeaponRuntime == null || m_WeaponRuntime.TransientState == null ||
		    m_WeaponRuntime.CurrentWeaponDefinition == null)
			return;

		EquippedWeaponTransientState transient = m_WeaponRuntime.TransientState;
		WeaponRecoilKick kick = CalculateKick(_ammoDefinition, transient);
		Vector2 nextOffset = WeaponRecoilMath.ApplyKick(
			transient.RecoilOffset,
			kick.Delta,
			m_MaxRecoilOffsetDegrees);
		m_WeaponRuntime.SetRecoilOffset(nextOffset, kick.PatternValue, transient.RecoilShotIndex + 1);
		LastKick = kick.Delta;
		LastVisualImpulse = kick.VisualImpulse;
		m_DebugLastKick = kick.Delta;
		UnitWeaponCombatTickScheduler.Activate(this);
	}

	private WeaponRecoilKick CalculateKick(AmmoDefinition _ammoDefinition)
	{
		EquippedWeaponTransientState transient = m_WeaponRuntime != null ? m_WeaponRuntime.TransientState : null;
		return CalculateKick(_ammoDefinition, transient);
	}

	private WeaponRecoilKick CalculateKick(
		AmmoDefinition _ammoDefinition,
		EquippedWeaponTransientState _transient)
	{
		WeaponRecoilContext context = BuildContext(_ammoDefinition);
		if (context.WeaponDefinition == null)
			return new WeaponRecoilKick(Vector2.zero, 0f, 0f);

		int shotIndex = (_transient != null ? _transient.RecoilShotIndex : 0) + 1;
		float previousPattern = _transient != null ? _transient.RecoilPatternValue : 0f;
		return WeaponRecoilMath.ComputeKick(in context, shotIndex, previousPattern);
	}

	private float CalculateCurrentRecoveryPerSecond()
	{
		WeaponDefinition weaponDefinition = m_WeaponRuntime != null
			? m_WeaponRuntime.CurrentWeaponDefinition
			: null;
		if (weaponDefinition == null)
			return 0f;

		// Recovery needs no fire-mode resolution, kick products, entity hash or ammo:
		// compose a light context from cached + cheap live scalars.
		WeaponRuntimeState runtimeState = m_WeaponRuntime != null ? m_WeaponRuntime.RuntimeState : null;
		WeaponAttachmentDefinition[] attachments = runtimeState != null ? runtimeState.EquippedAttachments : null;
		if (attachments != m_CachedRecoveryAttachments)
		{
			m_CachedRecoveryAttachments = attachments;
			m_CachedAttachmentRecoveryProduct = runtimeState != null
				? runtimeState.GetAttachmentRecoilRecoveryProduct()
				: 1f;
		}

		float skillRecovery = ResolveSkillRecoveryMultiplierCached();
		float traitsRecovery = m_IndividualTraits != null ? m_IndividualTraits.GetRecoilRecoveryMultiplier() : 1f;
		float conditionRecovery = m_CombatCondition != null ? m_CombatCondition.GetRecoilRecoveryMultiplier() : 1f;
		float stanceRecovery = 1f;
		float poseRecovery = 1f;
		bool turret = m_Equipment != null && m_Equipment.IsOperatingVehicleTurret;
		if (!turret)
		{
			if (m_StanceCombatModifiers != null)
				stanceRecovery = m_StanceCombatModifiers.GetRecoilRecoveryMultiplier();
			WeaponPoseState pose = m_ReadyHands != null
				? m_ReadyHands.EffectivePoseState
				: WeaponPoseState.Aiming;
			poseRecovery = WeaponPoseCombatModifiers.GetRecoveryMultiplier(pose);
		}

		m_DebugSkillRecoveryMultiplier = skillRecovery;
		m_DebugConditionRecoveryMultiplier = conditionRecovery;

		WeaponRecoilContext context = WeaponRecoilContext.CreateBaseline(weaponDefinition, WeaponFireMode.SemiAuto);
		context.RecoveryWhileFiringMultiplier = m_RecoveryWhileFiringMultiplier;
		context.RecoveryWhenNotReadyMultiplier = m_RecoveryWhenNotReadyMultiplier;
		context.SkillRecoveryMultiplier = skillRecovery;
		context.TraitsRecoveryMultiplier = traitsRecovery;
		context.ConditionRecoveryMultiplier = conditionRecovery;
		context.StanceRecoveryMultiplier = stanceRecovery;
		context.PoseRecoveryMultiplier = poseRecovery;
		context.AttachmentRecoveryProduct = m_CachedAttachmentRecoveryProduct;

		bool isFiring = m_FireController != null && m_FireController.IsFiringCommandActive;
		bool isReady = m_ReadyHands == null || m_ReadyHands.IsWeaponEquippedAndReady();
		return WeaponRecoilMath.ComposeRecoveryPerSecond(in context, isFiring, isReady);
	}

	private float ResolveSkillRecoveryMultiplierCached()
	{
		UnitCombatStats stats = ResolveCombatStats();
		float recoilControl = stats != null ? stats.RecoilControl : 1f;
		if (m_CachedRecoveryReadiness == null)
			ResolveCachedRecoveryReadiness();
		ArmFatigueEffects effects = m_CachedRecoveryReadiness != null
			? m_CachedRecoveryReadiness.FatigueEffects
			: s_NeutralFatigueEffects;
		return stats != null
			? stats.GetRecoilRecoveryMultiplier(effects.EffectiveRecoilControl(recoilControl))
			: 1f;
	}

	private WeaponRecoilContext BuildContext(AmmoDefinition _ammoDefinition)
	{
		WeaponDefinition weaponDefinition = m_WeaponRuntime != null
			? m_WeaponRuntime.CurrentWeaponDefinition
			: null;
		WeaponFireMode fireMode = m_FireController != null
			? m_FireController.ResolveEffectiveFireMode()
			: WeaponFireMode.SemiAuto;
		WeaponRecoilContext context = WeaponRecoilContext.CreateBaseline(weaponDefinition, fireMode);
		context.AmmoDefinition = _ammoDefinition;
		context.MaxOffsetDegrees = m_MaxRecoilOffsetDegrees;
		context.InstanceHash = GetEntityId().GetHashCode();
		context.RecoveryWhileFiringMultiplier = m_RecoveryWhileFiringMultiplier;
		context.RecoveryWhenNotReadyMultiplier = m_RecoveryWhenNotReadyMultiplier;

		WeaponRuntimeState runtimeState = m_WeaponRuntime != null ? m_WeaponRuntime.RuntimeState : null;
		if (runtimeState != null)
		{
			context.AttachmentKickProduct = runtimeState.GetAttachmentRecoilProduct(fireMode);
			context.AttachmentVerticalProduct = runtimeState.GetAttachmentRecoilVerticalProduct();
			context.AttachmentHorizontalProduct = runtimeState.GetAttachmentRecoilHorizontalProduct();
			context.AttachmentRecoveryProduct = runtimeState.GetAttachmentRecoilRecoveryProduct();
		}

		UnitCombatStats combatStats = ResolveCombatStats();
		float skillKick = combatStats != null
			? combatStats.GetRecoilAddedMultiplier(ResolveFatigueRecoilControl())
			: 1f;
		float traitsKick = m_IndividualTraits != null ? m_IndividualTraits.GetRecoilAddedMultiplier() : 1f;
		float conditionKick = m_CombatCondition != null ? m_CombatCondition.GetRecoilAddedMultiplier() : 1f;
		context.SkillKickMultiplier = skillKick;
		context.TraitsKickMultiplier = traitsKick;
		context.ConditionKickMultiplier = conditionKick;
		m_DebugSkillRecoilAddedMultiplier = skillKick * traitsKick;
		m_DebugConditionRecoilAddedMultiplier = conditionKick;

		float skillRecovery = combatStats != null
			? combatStats.GetRecoilRecoveryMultiplier(ResolveFatigueRecoilControl())
			: 1f;
		float traitsRecovery = m_IndividualTraits != null ? m_IndividualTraits.GetRecoilRecoveryMultiplier() : 1f;
		float conditionRecovery = m_CombatCondition != null ? m_CombatCondition.GetRecoilRecoveryMultiplier() : 1f;
		context.SkillRecoveryMultiplier = skillRecovery;
		context.TraitsRecoveryMultiplier = traitsRecovery;
		context.ConditionRecoveryMultiplier = conditionRecovery;
		m_DebugSkillRecoveryMultiplier = skillRecovery * traitsRecovery;
		m_DebugConditionRecoveryMultiplier = conditionRecovery;

		bool turret = m_Equipment != null && m_Equipment.IsOperatingVehicleTurret;
		if (!turret)
		{
			if (m_StanceCombatModifiers != null)
			{
				context.StanceKickMultiplier = m_StanceCombatModifiers.GetRecoilAddedMultiplier();
				context.StanceRecoveryMultiplier = m_StanceCombatModifiers.GetRecoilRecoveryMultiplier();
			}

			WeaponPoseState pose = m_ReadyHands != null
				? m_ReadyHands.EffectivePoseState
				: WeaponPoseState.Aiming;
			context.PoseKickMultiplier = WeaponPoseCombatModifiers.GetKickMultiplier(pose);
			context.PoseRecoveryMultiplier = WeaponPoseCombatModifiers.GetRecoveryMultiplier(pose);
		}

		return context;
	}

	private UnitCombatStats ResolveCombatStats()
	{
		if (m_CombatStats == null)
			TryGetComponent(out m_CombatStats);
		return m_CombatStats;
	}

	private float ResolveFatigueRecoilControl()
	{
		UnitCombatStats stats = ResolveCombatStats();
		float recoilControl = stats != null ? stats.RecoilControl : 1f;
		return ArmFatigueBinding.EffectsOrNeutral(this).EffectiveRecoilControl(recoilControl);
	}
}
