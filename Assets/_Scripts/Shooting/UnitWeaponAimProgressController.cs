using UnityEngine;

/// <summary>
/// Накапливает AimProgress до полного прицеливания (1.0). Время берётся только из оружия, модулей и дистанции до цели.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(57)]
public sealed class UnitWeaponAimProgressController : MonoBehaviour, IUnitWeaponCombatTick
{
	#region Serialized Fields
	[Tooltip("Runtime оружия, где хранится transient aim progress.")]
	[SerializeField] private UnitWeaponRuntime m_WeaponRuntime;
	[Tooltip("Состояние ready: без него боевое прицеливание не накапливается.")]
	[SerializeField] private UnitWeaponReadyHandsLayer m_ReadyHands;
	[Tooltip("Selected/engageable combat target (TargetSelector).")]
	[SerializeField] private TargetSelector m_TargetSelector;
	[Tooltip("Detection scan defer after losing engageable aim (selection stays while knowledge lasts).")]
	[SerializeField] private UnitVision m_Vision;
	[SerializeField] private UnitBusyState m_BusyState;
	[SerializeField] private UnitWeaponReloadController m_ReloadController;
	[SerializeField] private UnitMagazineLoadingController m_MagazineLoadingController;
	[SerializeField] private UnitWeaponFireController m_FireController;
	[SerializeField] private UnitCombatStats m_CombatStats;
	[SerializeField] private UnitIndividualTraits m_IndividualTraits;
	[SerializeField] private UnitCombatCondition m_CombatCondition;
	[SerializeField] private UnitStanceCombatModifiers m_StanceCombatModifiers;
	[SerializeField] private UnitClickToMove m_ClickToMove;
	[SerializeField] private UnitNavLocomotionDriver m_LocomotionDriver;
	[SerializeField] private UnitFallenDragController m_FallenDragController;
	[SerializeField] private EngagementDecisionController m_EngagementDecision;

	[Header("Aim Conditions")]
	[Tooltip("Если true, AimProgress растёт только когда оружие в ready.")]
	[SerializeField] private bool m_RequireReady = true;
	[Tooltip("Если true, AimProgress растёт только при наличии видимой цели.")]
	[SerializeField] private bool m_RequireVisibleTarget = true;
	[Tooltip("Если стойка сейчас в переходе, прицеливание не растёт и плавно теряется.")]
	[SerializeField] private bool m_BlockDuringStanceTransition = true;
	[Tooltip("Не накапливать AimProgress во время перезарядки и передёргивания затвора (UnitWeaponReloadController.IsReloadBusy).")]
	[SerializeField] private bool m_BlockDuringReloadOrBoltCycle = true;

	[Header("Aim Loss")]
	[Tooltip("Насколько быстрее AimProgress теряется, чем набирается, когда условия прицеливания сорваны.")]
	[SerializeField, Min(0.01f)] private float m_AimLossSpeedMultiplier = 1.65f;

	[Header("Post Shot Re-Aim")]
	[Tooltip("После успешного выстрела сбрасывает прицел — следующий выстрел ждёт полного повторного наведения.")]
	[SerializeField] private bool m_ResetAimProgressAfterShot = true;

	[Header("Target Switch Aim Carryover")]
	[Tooltip("При смене цели — доля сохранения прицела при угле 0° между старой и новой точкой прицеливания.")]
	[SerializeField, Range(0f, 1f)] private float m_AimCarryoverMax = 0.8f;
	[Tooltip("При каком угле между старой и новой целью carryover падает до 0 (градусы).")]
	[SerializeField, Range(1f, 90f)] private float m_AimCarryoverHalfAngleDegrees = 25f;

	[Header("Debug")]
	[SerializeField, Min(0.01f)] private float m_DebugCurrentAimTimeSeconds = 0.25f;
	[SerializeField] private bool m_DebugCanAccumulateAim;
	[SerializeField] private Transform m_DebugCurrentTarget;
	#endregion

	#region Public Properties
	/// <summary>Полное время прицеливания: оружие × модули × дистанция до цели.</summary>
	public float CurrentAimTimeSeconds => m_DebugCurrentAimTimeSeconds;
	#endregion

	#region Private Fields
	private Transform m_LastVisibleTarget;
	private Vector3 m_LastValidAimPointWorld;

	#region Aim Time Cache (Phase 3: recompute only when inputs change)
	private static readonly ArmFatigueEffects s_NeutralFatigueEffects =
		ArmFatigueMath.Evaluate(0f, ArmFatigueProfile.PlayPrototype());

	private ReadinessController m_CachedReadiness;
	private bool m_CachedAimValid;
	private WeaponDefinition m_CachedAimWeapon;
	private WeaponAttachmentDefinition[] m_CachedAimAttachments;
	private bool m_CachedAimIncludeOptics;
	private WeaponPoseState m_CachedAimPose;
	private int m_CachedAimDistanceBand;
	private float m_CachedAimUnitMultiplier;
	private float m_CachedAimIndividualMultiplier;
	private float m_CachedAimConditionMultiplier;
	private float m_CachedAimPostureMultiplier;
	private float m_CachedAimBaseSeconds;
	#endregion
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (m_WeaponRuntime == null)
			m_WeaponRuntime = GetComponent<UnitWeaponRuntime>();
		if (m_ReadyHands == null)
			m_ReadyHands = GetComponent<UnitWeaponReadyHandsLayer>();
		if (m_TargetSelector == null)
			m_TargetSelector = GetComponent<TargetSelector>();
		if (m_Vision == null)
			m_Vision = GetComponent<UnitVision>();
		if (m_BusyState == null)
			m_BusyState = GetComponent<UnitBusyState>();
		if (m_ReloadController == null)
			m_ReloadController = GetComponent<UnitWeaponReloadController>();
		if (m_MagazineLoadingController == null)
			m_MagazineLoadingController = GetComponent<UnitMagazineLoadingController>();
		if (m_FireController == null)
			m_FireController = GetComponent<UnitWeaponFireController>();
		if (m_CombatStats == null)
			m_CombatStats = GetComponent<UnitCombatStats>();
		if (m_IndividualTraits == null)
			m_IndividualTraits = GetComponent<UnitIndividualTraits>();
		if (m_CombatCondition == null)
			m_CombatCondition = GetComponent<UnitCombatCondition>();
		if (m_StanceCombatModifiers == null)
			m_StanceCombatModifiers = GetComponent<UnitStanceCombatModifiers>();
		if (m_ClickToMove == null)
			m_ClickToMove = GetComponent<UnitClickToMove>();
		if (m_LocomotionDriver == null)
			m_LocomotionDriver = GetComponent<UnitNavLocomotionDriver>();
		if (m_FallenDragController == null)
			m_FallenDragController = GetComponent<UnitFallenDragController>();
		if (m_EngagementDecision == null)
			m_EngagementDecision = GetComponent<EngagementDecisionController>();
		ResolveCachedReadiness();
	}

	private void ResolveCachedReadiness()
	{
		if (m_CachedReadiness != null)
			return;
		UnitAIController ai;
		if (TryGetComponent(out ai) && ai != null)
			m_CachedReadiness = ai.Readiness;
	}

	private void OnEnable()
	{
		if (m_TargetSelector != null)
			m_TargetSelector.SelectedTargetChanged += HandleSelectedTargetChanged;
		if (m_FireController != null)
			m_FireController.ShotFired += HandleShotFired;
		if (m_ReloadController != null)
			m_ReloadController.ReloadSequenceCompleted += HandleReloadSequenceCompleted;
		if (m_EngagementDecision != null)
			m_EngagementDecision.DecisionChanged += HandleEngagementDecisionChanged;

		m_LastVisibleTarget = m_TargetSelector != null ? m_TargetSelector.GetEngageableSelectedTarget() : null;
		m_LastValidAimPointWorld = m_LastVisibleTarget != null && m_TargetSelector != null
			? m_TargetSelector.GetEngageableAimPointWorld()
			: Vector3.zero;
		RefreshAimTickActivity();
	}

	private void OnDisable()
	{
		UnitWeaponCombatTickScheduler.Deactivate(this);
		if (m_TargetSelector != null)
			m_TargetSelector.SelectedTargetChanged -= HandleSelectedTargetChanged;
		if (m_FireController != null)
			m_FireController.ShotFired -= HandleShotFired;
		if (m_ReloadController != null)
			m_ReloadController.ReloadSequenceCompleted -= HandleReloadSequenceCompleted;
		if (m_EngagementDecision != null)
			m_EngagementDecision.DecisionChanged -= HandleEngagementDecisionChanged;
	}

	public void RunWeaponCombatTick(float _deltaTime)
	{
		if (PerformanceIsolation.DisableCombatStack)
		{
			RefreshAimTickActivity();
			return;
		}
		TrySyncEngagementTarget();

		if (m_WeaponRuntime == null || m_WeaponRuntime.CurrentWeaponDefinition == null)
		{
			RefreshAimTickActivity();
			return;
		}

		bool canAccumulateAim = CanAccumulateAim();
		if (!UnitWeaponCombatActivity.ShouldTickAimProgress(m_WeaponRuntime, canAccumulateAim))
		{
			RefreshAimTickActivity();
			return;
		}

		float currentProgress = m_WeaponRuntime.TransientState.AimProgress01;
		float aimTimeSeconds = CalculateCurrentAimTimeSeconds();
		float nextProgress;

		if (canAccumulateAim)
		{
			nextProgress = Mathf.MoveTowards(currentProgress, EquippedWeaponTransientState.FullAimProgress01, _deltaTime / aimTimeSeconds);
			if (nextProgress >= EquippedWeaponTransientState.FullAimProgress01)
				nextProgress = EquippedWeaponTransientState.FullAimProgress01;
		}
		else
			nextProgress = Mathf.MoveTowards(currentProgress, 0f, (_deltaTime / aimTimeSeconds) * m_AimLossSpeedMultiplier);

		m_WeaponRuntime.SetAimProgress(nextProgress);
		m_DebugCurrentAimTimeSeconds = aimTimeSeconds;
		m_DebugCanAccumulateAim = canAccumulateAim;
		m_DebugCurrentTarget = m_TargetSelector != null ? m_TargetSelector.SelectedTarget : null;
		RefreshAimTickActivity();
	}
	#endregion

	/// <summary>#14B.7: same AimTime path as Update, including ArmFatigue.</summary>
	public float SampleAimTimeSeconds()
	{
		return CalculateCurrentAimTimeSeconds();
	}

	#region Private Methods
	private bool CanAccumulateAim()
	{
		if (m_WeaponRuntime == null || m_WeaponRuntime.CurrentWeaponDefinition == null)
			return false;

		if (m_RequireReady)
		{
			if (m_ReadyHands == null)
				return false;
			if (!m_ReadyHands.EffectivePoseState.CanAccumulateAimFromPose() &&
			    !m_ReadyHands.IsWeaponEquippedAndReady())
				return false;
		}

		if (m_RequireVisibleTarget)
		{
			if (m_TargetSelector == null)
				return false;
			if (m_TargetSelector.GetEngageableSelectedTarget() == null)
				return false;
		}

		if (m_BlockDuringStanceTransition &&
		    m_BusyState != null &&
		    m_BusyState.IsBusy &&
		    (m_BusyState.Reasons & UnitBusyState.BusyReason.StanceTransition) != 0)
			return false;

		if (m_BlockDuringReloadOrBoltCycle &&
		    m_ReloadController != null &&
		    m_ReloadController.IsReloadBusy)
			return false;

		if (m_MagazineLoadingController != null && m_MagazineLoadingController.IsLoadingMagazine)
			return false;

		return true;
	}

	private float CalculateCurrentAimTimeSeconds()
	{
		float baseSeconds = CalculateAimBaseSecondsCached();
		return Mathf.Max(0.01f, ApplyFatigueAimTime(baseSeconds));
	}

	/// <summary>
	/// Phase 3: aim time w/o fatigue. Recomputed only when an input changes
	/// (weapon, attachments, optics flag, pose, 10m distance band, stat multipliers).
	/// Fatigue stays per-tick (it evolves continuously) but reads a cached controller.
	/// </summary>
	private float CalculateAimBaseSecondsCached()
	{
		WeaponDefinition weaponDefinition = m_WeaponRuntime != null ? m_WeaponRuntime.CurrentWeaponDefinition : null;
		WeaponRuntimeState weaponState = m_WeaponRuntime != null ? m_WeaponRuntime.RuntimeState : null;
		float distance = EstimateTargetDistanceMeters();

		WeaponPoseState pose = m_ReadyHands != null
			? m_ReadyHands.EffectivePoseState
			: WeaponPoseState.Aiming;
		bool includeOptics = pose == WeaponPoseState.Aiming;
		WeaponAttachmentDefinition[] attachments = weaponState != null ? weaponState.EquippedAttachments : null;
		int distanceBand = distance > 0f ? (int)(distance * 0.1f) : 0;

		float unitMultiplier = m_CombatStats != null ? m_CombatStats.GetAimTimeMultiplier() : 1f;
		float individualMultiplier = m_IndividualTraits != null ? m_IndividualTraits.GetAimTimeMultiplier() : 1f;
		float conditionMultiplier = m_CombatCondition != null
			? m_CombatCondition.GetAimTimeMultiplier(IsMoving())
			: 1f;
		float postureMult = m_StanceCombatModifiers != null
			? m_StanceCombatModifiers.GetAimTimeMultiplier()
			: 1f;

		if (m_CachedAimValid &&
		    weaponDefinition == m_CachedAimWeapon &&
		    attachments == m_CachedAimAttachments &&
		    includeOptics == m_CachedAimIncludeOptics &&
		    pose == m_CachedAimPose &&
		    distanceBand == m_CachedAimDistanceBand &&
		    unitMultiplier == m_CachedAimUnitMultiplier &&
		    individualMultiplier == m_CachedAimIndividualMultiplier &&
		    conditionMultiplier == m_CachedAimConditionMultiplier &&
		    postureMult == m_CachedAimPostureMultiplier)
		{
			return m_CachedAimBaseSeconds;
		}

		float poseDistanceAimMult = WeaponPoseDistanceCurves.GetAimTimeMultiplier(pose, distance);

		float seconds;
		// Prefer baked pose aim mult (includes unit+flat attach+pose factor) — avoid double-counting skills.
		if (m_ReadyHands != null && m_ReadyHands.PoseCapabilityCache.IsValid)
		{
			float bakedPoseAim = m_ReadyHands.PoseCapabilityCache.GetAimTimeMult(pose);
			float weaponDistOnly = weaponDefinition != null
				? Mathf.Max(0.01f, weaponDefinition.GetDistanceAimTimeMultiplier(distance))
				: 1f;
			float baseAim = weaponDefinition != null ? weaponDefinition.AimTimeSeconds : 0.28f;
			float postureMultiplier = m_StanceCombatModifiers != null
				? m_StanceCombatModifiers.GetAimTimeMultiplier()
				: 1f;
			seconds = baseAim * weaponDistOnly * bakedPoseAim * poseDistanceAimMult * postureMultiplier;
			seconds = ApplyLaserAimTime(seconds, pose, attachments, distance, _cacheIncludesAimingLaser: true);
		}
		else
		{
			// Fallback only: the baked path above must not filter attachments or evaluate
			// unused curves (filtering can allocate when optics are excluded from HipFire).
			WeaponAttachmentDefinition[] filtered =
				WeaponPoseAutoCapabilityBaker.FilterAttachments(attachments, includeOptics);
			float weaponAimTimeSeconds = WeaponDistanceAimEvaluator.GetRequiredAimTimeSeconds(
				weaponDefinition,
				filtered,
				distance);
			float poseScale = pose.IsHipFireHold() ? 0.55f : 1f;
			seconds = weaponAimTimeSeconds * unitMultiplier * individualMultiplier * conditionMultiplier * postureMult * poseScale * poseDistanceAimMult;
			seconds = ApplyLaserAimTime(seconds, pose, attachments, distance, _cacheIncludesAimingLaser: false);
		}

		m_CachedAimWeapon = weaponDefinition;
		m_CachedAimAttachments = attachments;
		m_CachedAimIncludeOptics = includeOptics;
		m_CachedAimPose = pose;
		m_CachedAimDistanceBand = distanceBand;
		m_CachedAimUnitMultiplier = unitMultiplier;
		m_CachedAimIndividualMultiplier = individualMultiplier;
		m_CachedAimConditionMultiplier = conditionMultiplier;
		m_CachedAimPostureMultiplier = postureMult;
		m_CachedAimBaseSeconds = Mathf.Max(0.01f, seconds);
		m_CachedAimValid = true;
		return m_CachedAimBaseSeconds;
	}

	private float ApplyFatigueAimTime(float _seconds)
	{
		if (m_CachedReadiness == null)
			ResolveCachedReadiness();
		ArmFatigueEffects effects = m_CachedReadiness != null
			? m_CachedReadiness.FatigueEffects
			: s_NeutralFatigueEffects;
		return _seconds * effects.AimTimeMultiplier;
	}

	private static float ApplyLaserAimTime(
		float _seconds,
		WeaponPoseState _pose,
		WeaponAttachmentDefinition[] _attachments,
		float _distanceMeters,
		bool _cacheIncludesAimingLaser)
	{
		if (_pose == WeaponPoseState.HipFire)
			return _seconds * WeaponLaserModifiers.GetPointAimAimTimeProduct(_attachments, _distanceMeters);
		if (_pose == WeaponPoseState.Aiming && !_cacheIncludesAimingLaser)
			return _seconds * WeaponLaserModifiers.GetAimingAimTimeProduct(_attachments);
		return _seconds;
	}

	private bool IsMoving()
	{
		if (m_FallenDragController != null && m_FallenDragController.IsDragging)
			return false;

		if (m_LocomotionDriver != null && m_LocomotionDriver.enabled)
			return m_LocomotionDriver.HasMoveIntent;
		return m_ClickToMove != null && m_ClickToMove.enabled && m_ClickToMove.HasMoveIntent;
	}

	private float EstimateTargetDistanceMeters()
	{
		Transform target = m_TargetSelector != null ? m_TargetSelector.GetEngageableSelectedTarget() : null;
		if (target == null)
			return 0f;

		Vector3 targetPoint = m_TargetSelector.GetEngageableAimPointWorld();
		if (targetPoint == Vector3.zero)
			targetPoint = target.position;

		return Vector3.Distance(transform.position, targetPoint);
	}

	private void HandleShotFired(AmmoDefinition _ammoDefinition)
	{
		if (!m_ResetAimProgressAfterShot || m_WeaponRuntime == null)
			return;

		if (m_FireController != null && m_FireController.IsCurrentEffectiveFireModeAutomatic())
			return;

		m_WeaponRuntime.SetAimProgress(0f);
		if (UnitActionLog.Enabled)
		{
			UnitActionLog.Write(
				this,
				UnitActionLog.Cadence,
				"event=aimReset source=semiShot aimTime=" +
				UnitActionLog.F3(m_DebugCurrentAimTimeSeconds));
		}
	}

	private void HandleSelectedTargetChanged(Transform _newSelectedTarget)
	{
		TrySyncEngagementTarget();
		RefreshAimTickActivity();
	}

	private void HandleReloadSequenceCompleted()
	{
		RefreshAimTickActivity();
	}

	private void HandleEngagementDecisionChanged()
	{
		RefreshAimTickActivity();
	}

	private void RefreshAimTickActivity()
	{
		if (m_WeaponRuntime == null || m_WeaponRuntime.CurrentWeaponDefinition == null)
		{
			UnitWeaponCombatTickScheduler.Deactivate(this);
			return;
		}

		bool hasSelectedTarget = m_TargetSelector != null && m_TargetSelector.SelectedTarget != null;
		if (UnitWeaponCombatActivity.ShouldTickAimProgress(m_WeaponRuntime, CanAccumulateAim()) ||
		    hasSelectedTarget)
			UnitWeaponCombatTickScheduler.Activate(this);
		else
			UnitWeaponCombatTickScheduler.Deactivate(this);
	}

	private void TrySyncEngagementTarget()
	{
		Transform engageableTarget = m_TargetSelector != null ? m_TargetSelector.GetEngageableSelectedTarget() : null;

		Vector3 oldAimPoint = m_LastValidAimPointWorld;
		if (engageableTarget != null)
		{
			Vector3 currentAimPoint = m_TargetSelector.GetEngageableAimPointWorld();
			if (currentAimPoint != Vector3.zero)
				m_LastValidAimPointWorld = currentAimPoint;
		}

		if (engageableTarget == m_LastVisibleTarget)
			return;

		// Lost LOS/aim: AimProgress decays (CanAccumulateAim is false). G5 keeps the selected
		// contact as Track while knowledge lasts. Only drop selection if the world target is gone.
		if (m_LastVisibleTarget != null && engageableTarget == null)
		{
			m_LastVisibleTarget = null;
			m_LastValidAimPointWorld = Vector3.zero;
			if (m_TargetSelector != null &&
			    m_TargetSelector.SelectedTarget != null &&
			    !TargetEngageability.IsEngageable(m_TargetSelector.SelectedTarget))
			{
				m_TargetSelector.ClearSelectionAndNotifyIfHadTarget();
			}

			m_Vision?.DeferNextScan();
			return;
		}

		Transform previousTarget = m_LastVisibleTarget;
		m_LastVisibleTarget = engageableTarget;

		if (m_TargetSelector != null &&
			m_TargetSelector.ShouldReacquireAimAfterSwitch(previousTarget, engageableTarget) &&
			m_WeaponRuntime != null)
		{
			bool isFullAuto = m_FireController != null && m_FireController.IsCurrentEffectiveFireModeAutomatic()
				&& m_FireController.ResolveEffectiveFireMode() == WeaponFireMode.FullAuto;
			if (isFullAuto)
			{
				m_WeaponRuntime.SetAimProgress(0f);
			}
			else
			{
				float carryover = CalculateAimCarryover(oldAimPoint);
				float currentAim = m_WeaponRuntime.TransientState.AimProgress01;
				m_WeaponRuntime.SetAimProgress(currentAim * carryover);
			}
		}
	}

	private float CalculateAimCarryover(Vector3 _oldAimPointWorld)
	{
		if (m_TargetSelector == null || _oldAimPointWorld == Vector3.zero)
			return 0f;

		Vector3 newAimPoint = m_TargetSelector.GetEngageableAimPointWorld();
		if (newAimPoint == Vector3.zero)
			return 0f;

		Vector3 origin = transform.position;
		Vector3 oldDir = (_oldAimPointWorld - origin).normalized;
		Vector3 newDir = (newAimPoint - origin).normalized;

		float angle = Vector3.Angle(oldDir, newDir);
		float factor = 1f - Mathf.Clamp01(angle / m_AimCarryoverHalfAngleDegrees);
		return Mathf.Clamp01(factor * m_AimCarryoverMax);
	}
	#endregion
}
