using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Command-layer fire: start / stop / single-shot attempt and barrel/LOS gate.
/// Does not write weapon local TRS, Hand_R, or animator IK — pose / recoil / IK own those.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(56)]
public sealed class UnitWeaponFireController : MonoBehaviour
{
	#region Events
	public event Action<AmmoDefinition> ShotFired;
	public event Action FiringCommandStarted;
	public event Action FiringCommandStopped;
	#endregion

	#region Serialized Fields
	[Tooltip("Runtime оружия, привязанный к экипированному предмету.")]
	[SerializeField] private UnitWeaponRuntime m_WeaponRuntime;
	[Tooltip("Источник визуально экипированного оружия для проверки наведения ствола.")]
	[SerializeField] private UnitEquipment m_Equipment;
	[Tooltip("Проверка, что оружие действительно находится в состоянии ready.")]
	[SerializeField] private UnitWeaponReadyHandsLayer m_ReadyHands;
	[Tooltip("Selected/engageable combat target (TargetSelector).")]
	[SerializeField] private TargetSelector m_TargetSelector;
	[Tooltip("G6 named intent. Shots require Fire; contact-without-aim uses Aim.")]
	[SerializeField] private EngagementDecisionController m_EngagementDecision;
	[Tooltip("Detection scan API only (LoF suppress rescan).")]
	[SerializeField] private UnitVision m_Vision;
	[Tooltip("Во время reload-команд выстрелы блокируются.")]
	[SerializeField] private UnitBusyState m_BusyState;
	[Tooltip("После последнего патрона в магазине — запуск перезарядки (внутри свои проверки на сумку и т.д.).")]
	[SerializeField] private UnitWeaponReloadController m_ReloadController;
	[SerializeField] private UnitVehicleTurretReloadEvents m_TurretReloadEvents;
	[Tooltip("Hitscan по сцене; вызывается до ShotFired (разброс без отдачи текущего выстрела).")]
	[SerializeField] private UnitWeaponHitscanShooting m_HitscanShooting;
	[SerializeField] private UnitWeaponAimProgressController m_AimProgressController;
	[SerializeField] private UnitWeaponFireDisciplineController m_FireDisciplineController;
	[SerializeField] private UnitWeaponRecoilController m_RecoilController;
	[SerializeField] private UnitWeaponRecoil m_WeaponRecoil;
	[SerializeField] private UnitConsciousness m_Consciousness;
	[SerializeField] private UnitAnimatorStance m_Stance;
	[SerializeField] private UnitTeam m_Team;

	private FireDecisionContext m_LastFireDecisionContext;

	[Header("Fire Conditions")]
	[Tooltip("Запрещать выстрел, если оружие не на ready.")]
	[SerializeField] private bool m_RequireReady = true;
	[Tooltip("Запрещать выстрел, если сейчас нет видимой цели.")]
	[SerializeField] private bool m_RequireVisibleTarget = true;
	[Tooltip("При удержании курка: FullAuto стреляет каждый кадр (лимит по RPM), Burst ведёт очереди с паузой.")]
	[SerializeField] private bool m_EnableAutomaticFireLoop = true;
	[Tooltip("Если выстрел невозможен из‑за пустого магазина или отсутствия магазина в оружии — периодически вызывать TryStartReload (не каждый кадр, см. интервал).")]
	[SerializeField] private bool m_TryReloadWhenOutOfAmmo = true;
	[SerializeField, Min(0.05f)] private float m_OutOfAmmoReloadRetrySeconds = 0.35f;

	[Header("Line of Fire Safety")]
	[Tooltip("Радиус SphereCast для проверки союзников/нейтралов на линии огня.")]
	[SerializeField, Range(0.05f, 1f)] private float m_LineOfFireSafetyRadius = 0.35f;
	[Tooltip("Интервал кэширования результата проверки линии огня при блокировке. Предотвращает повторные SphereCast каждый кадр.")]
	[SerializeField, Range(0.05f, 1f)] private float m_LineOfFireBlockedRetrySeconds = 0.15f;
	[Tooltip("Слои для проверки линии огня. Должны включать слои дружественных/нейтральных юнитов.")]
	[SerializeField] private LayerMask m_LineOfFireLayers = ~0;

	[Header("Aiming Gate")]
	[Tooltip("Запрещать выстрел, пока не достигнут порог выбранного режима прицеливания. Для Burst/FullAuto — только 1-й выстрел серии или очереди.")]
	[SerializeField] private bool m_RequireFullAimToFire = true;
	[Tooltip("Запрещать выстрел, пока визуальный ствол ещё не вернулся к точке цели после kick.")]
	[SerializeField] private bool m_RequireBarrelAlignedToFire = true;
	[Tooltip("Максимальный остаточный визуальный pitch-импульс перед следующим выстрелом, градусы. Не включает sustained RecoilOffset.")]
	[SerializeField, Min(0f)] private float m_MaxVisualPunchPitchToFireDegrees = 0.35f;
	[Tooltip("Допуск угла ствола (градусы) при стоянии на месте без активного перемещения. Aiming idle.")]
	[SerializeField, Range(0f, 30f)] private float m_MaxBarrelAimErrorDegrees = 3f;
	[Tooltip("Допуск угла ствола (градусы) в приседе/лёжа без хода. Aiming crouch idle.")]
	[SerializeField, Range(0f, 30f)] private float m_MaxBarrelAimErrorDegreesCrouch = 9f;
	[Tooltip("Допуск угла ствола (градусы) Aiming crouch walk.")]
	[SerializeField, Range(0f, 30f)] private float m_MaxBarrelAimErrorDegreesCrouchMoving = 9f;
	[Tooltip("Допуск угла ствола (градусы) Aiming walk.")]
	[SerializeField, Range(0f, 30f)] private float m_MaxBarrelAimErrorDegreesMoving = 8f;

	[Header("Aiming Gate — HipFire")]
	[SerializeField, Range(0f, 30f)] private float m_MaxBarrelAimErrorDegreesHipFire = 12f;
	[SerializeField, Range(0f, 30f)] private float m_MaxBarrelAimErrorDegreesHipFireMoving = 16f;
	[SerializeField, Range(0f, 30f)] private float m_MaxBarrelAimErrorDegreesHipFireCrouch = 14f;
	[SerializeField, Range(0f, 30f)] private float m_MaxBarrelAimErrorDegreesHipFireCrouchMoving = 18f;

	[Header("Debug")]
	[SerializeField] private bool m_IsFiringCommandActive;
	[SerializeField] private WeaponShotAttemptResult m_LastShotAttemptResult = WeaponShotAttemptResult.NoWeapon;
	[SerializeField] private AmmoDefinition m_LastFiredAmmoDefinition;
	[SerializeField] private int m_DebugSuccessfulShotCount;
	[SerializeField] private int m_DebugBurstShotsRemaining;
	[SerializeField] private float m_DebugNextBurstWaveTime;
	[SerializeField] private WeaponFireMode m_DebugSelectedFireMode = WeaponFireMode.SemiAuto;
	[SerializeField] private WeaponFireMode m_DebugEffectiveFireMode = WeaponFireMode.SemiAuto;
	[SerializeField, Range(0f, 1f)] private float m_DebugCurrentAimProgress;
	[SerializeField, Min(0f)] private float m_DebugLastBarrelAimErrorDegrees;
	[SerializeField, Min(0f)] private float m_DebugLastMaxBarrelAimErrorDegrees;
	[SerializeField] private string m_DebugLastAimGateFail = "ok";
	#endregion

	#region Private Fields
	private UnitClickToMove m_ClickToMove;
	private UnitNavLocomotionDriver m_LocomotionDriver;
	private UnitFallenDragController m_FallenDragController;
	private DetectionProcessor m_DetectionProcessor;
	private UnitAIController m_AIController;
	private int m_BurstShotsRemainingInWave;
	private float m_NextBurstWaveTime;
	private float m_NextOutOfAmmoReloadAttemptTime;
	private bool m_SemiShotConsumedForCurrentTrigger;
	private Transform m_LastVisibleTargetForFire;
	private bool m_HasDisciplineBurstOverride;
	private int m_DisciplineBurstRoundsOverride = 3;
	private float m_DisciplineBurstPauseOverrideSeconds;
	private RaycastHit[] m_LineOfFireHits;
	private const int c_LofHitBufferSize = 16;
	private readonly HashSet<Transform> m_LineOfFireSeenRoots = new HashSet<Transform>();
	private float m_NextLineOfFireCheckTime;
	private bool m_LastLineOfFireBlocked;
	private Transform m_LastLineOfFireBlockerRoot;
	private float m_LastLineOfFireBlockerDistance = -1f;
	private bool m_LastLineOfFireBlockerFriendly;
	private UnitAllyFireStepController m_AllyFireStep;
	private WeaponShotAttemptResult m_LastLoggedGate = (WeaponShotAttemptResult)(-1);
	private float m_LastSuccessfulShotTime = -1f;
	private bool m_LoggedRpmWaitThisTrigger;
	private bool m_HasLastShotCadence;
	private bool m_HasAttemptedShot;
	private float m_LastShotAttemptTime = -1f;
	#endregion

	#region Public Properties
	public bool IsFiringCommandActive => m_IsFiringCommandActive;
	public WeaponShotAttemptResult LastShotAttemptResult => m_LastShotAttemptResult;
	public bool HasAttemptedShot => m_HasAttemptedShot;
	public float LastShotAttemptTime => m_LastShotAttemptTime;
	public bool IsReloadBusy => IsWeaponReloadBusy();
	public bool RequireReady
	{
		get => m_RequireReady;
		set => m_RequireReady = value;
	}

	public bool RequireVisibleTarget
	{
		get => m_RequireVisibleTarget;
		set => m_RequireVisibleTarget = value;
	}

	public bool TryReloadWhenOutOfAmmo
	{
		get => m_TryReloadWhenOutOfAmmo;
		set => m_TryReloadWhenOutOfAmmo = value;
	}

	/// <summary>
	/// StopFiring normally lets visual punch decay during the discipline pause.
	/// Gameplay RecoilOffset is never cleared by this flag.
	/// </summary>
	public bool ResetRecoilOnStopFiring { get; set; }

	public float DebugLastBarrelAimErrorDegrees => m_DebugLastBarrelAimErrorDegrees;
	public float DebugLastMaxBarrelAimErrorDegrees => m_DebugLastMaxBarrelAimErrorDegrees;
	public string DebugLastAimGateFail => m_DebugLastAimGateFail;
	public float LastShotDtSeconds { get; private set; }
	public float LastShotExpectedIntervalSeconds { get; private set; }
	public WeaponFireMode LastShotFireMode { get; private set; }
	public bool HasLastShotCadence => m_HasLastShotCadence;

	/// <summary>
	/// Play baseline N8: same barrel gate as fire, without consuming a shot.
	/// Compares muzzle forward to aim+RecoilOffset, not the raw target point.
	/// </summary>
	public bool DebugIsBarrelAlignedEnoughToFire() => IsBarrelAlignedEnoughToFire();

	/// <summary>Диагностика MK19 / турели в Console.</summary>
	public int DebugSuccessfulShotCountForDiagnostics => m_DebugSuccessfulShotCount;

	/// <summary>Диагностика MK19 / турели в Console.</summary>
	public AmmoDefinition LastFiredAmmoDefinitionForDiagnostics => m_LastFiredAmmoDefinition;

	/// <summary>Текущий прогресс прицеливания 0..1. HUD читает, боевой контур не меняется.</summary>
	public float CurrentAimProgress01
	{
		get
		{
			EquippedWeaponTransientState transientState = m_WeaponRuntime != null
				? m_WeaponRuntime.TransientState
				: null;
			return transientState != null ? transientState.AimProgress01 : 0f;
		}
	}

	/// <summary>Порог AimProgress, с которого разрешён выстрел (поза + дисциплина).</summary>
	public float FireGateAimProgress01 => GetRequiredAimProgress01();
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (m_WeaponRuntime == null)
			m_WeaponRuntime = GetComponent<UnitWeaponRuntime>();
		if (m_Equipment == null)
			m_Equipment = GetComponent<UnitEquipment>();
		if (m_ReadyHands == null)
			m_ReadyHands = GetComponent<UnitWeaponReadyHandsLayer>();
		if (m_TargetSelector == null)
			m_TargetSelector = GetComponent<TargetSelector>();
		if (m_EngagementDecision == null)
			m_EngagementDecision = GetComponent<EngagementDecisionController>();
		if (m_Vision == null)
			m_Vision = GetComponent<UnitVision>();
		if (m_BusyState == null)
			m_BusyState = GetComponent<UnitBusyState>();
		if (m_HitscanShooting == null)
			m_HitscanShooting = GetComponent<UnitWeaponHitscanShooting>();
		if (m_AimProgressController == null)
			m_AimProgressController = GetComponent<UnitWeaponAimProgressController>();
		if (m_FireDisciplineController == null)
			m_FireDisciplineController = GetComponent<UnitWeaponFireDisciplineController>();
		if (m_ReloadController == null)
			m_ReloadController = GetComponent<UnitWeaponReloadController>();
		if (m_TurretReloadEvents == null)
			m_TurretReloadEvents = GetComponent<UnitVehicleTurretReloadEvents>();
		if (m_RecoilController == null)
			m_RecoilController = GetComponent<UnitWeaponRecoilController>();
		if (m_WeaponRecoil == null)
			m_WeaponRecoil = GetComponent<UnitWeaponRecoil>();
		if (m_Consciousness == null)
			m_Consciousness = GetComponent<UnitConsciousness>();
		if (m_Stance == null)
			m_Stance = GetComponent<UnitAnimatorStance>();
		if (m_Team == null)
			m_Team = GetComponent<UnitTeam>();
		if (m_ClickToMove == null)
			m_ClickToMove = GetComponent<UnitClickToMove>();
		if (m_LocomotionDriver == null)
			m_LocomotionDriver = GetComponent<UnitNavLocomotionDriver>();
		if (m_FallenDragController == null)
			m_FallenDragController = GetComponent<UnitFallenDragController>();
		if (m_DetectionProcessor == null)
			m_DetectionProcessor = GetComponent<DetectionProcessor>();
		if (m_AIController == null)
			m_AIController = GetComponent<UnitAIController>();
		if (GetComponent<UnitStanceCombatModifiers>() == null)
			gameObject.AddComponent<UnitStanceCombatModifiers>();
		m_LineOfFireHits = new RaycastHit[c_LofHitBufferSize];
	}

	private void OnEnable()
	{
		if (m_TargetSelector != null)
			m_TargetSelector.SelectedTargetChanged += HandleSelectedTargetChanged;

		m_LastVisibleTargetForFire = m_TargetSelector != null ? m_TargetSelector.GetEngageableSelectedTarget() : null;
	}

	private void OnDisable()
	{
		if (m_TargetSelector != null)
			m_TargetSelector.SelectedTargetChanged -= HandleSelectedTargetChanged;
	}

	private void Update()
	{
		PerfDiagCpu.Begin(PerfDiagBucket.FireControl);
		try
		{
			UpdateUnguarded();
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	private void UpdateUnguarded()
	{
		if (PerformanceIsolation.DisableCombatStack)
			return;
		// Target changes while idle are handled by SelectedTargetChanged.
		if (!m_IsFiringCommandActive)
			return;

		TrySyncEngagementTarget();
		TryReleaseSemiTriggerForReAim();

		if (!m_EnableAutomaticFireLoop)
			return;

		if (IsFireBlockedByBusyState())
		{
			StopFiring();
			return;
		}

		if (m_WeaponRuntime == null || m_WeaponRuntime.RuntimeState == null)
			return;

		WeaponFireMode mode = ResolveEffectiveFireMode();
		if (mode == WeaponFireMode.FullAuto)
		{
			TryFireSingleShot();
			return;
		}

		if (mode == WeaponFireMode.Burst)
			UpdateBurstFire(Time.time);
	}
	#endregion

	#region Public Methods
	public void StartFiring()
	{
		if (!IsConscious())
			return;

		if (IsFireBlockedByBusyState())
		{
			StopFiring();
			return;
		}

		bool wasActive = m_IsFiringCommandActive;
		m_IsFiringCommandActive = true;
		if (!wasActive)
		{
			// New trigger pull: a completed series must not keep the previous semi-auto shot latched.
			m_SemiShotConsumedForCurrentTrigger = false;
			FiringCommandStarted?.Invoke();
		}
		m_LoggedRpmWaitThisTrigger = false;

		WeaponFireMode fireMode = ResolveEffectiveFireMode();

		if (fireMode == WeaponFireMode.FullAuto || fireMode == WeaponFireMode.Burst)
			return;

		if (m_SemiShotConsumedForCurrentTrigger)
			return;

		WeaponShotAttemptResult result = TryFireSingleShot();
		if (result == WeaponShotAttemptResult.Success)
			m_SemiShotConsumedForCurrentTrigger = true;
	}

	public bool ShouldHoldVirtualTrigger()
	{
		if (!ShouldHoldVirtualTriggerIgnoringAim())
			return false;

		EquippedWeaponTransientState transientState = m_WeaponRuntime.TransientState;
		m_DebugCurrentAimProgress = transientState != null ? transientState.AimProgress01 : 0f;
		return IsAimedEnoughToFire();
	}

	/// <summary>
	/// Базовые условия для вступления в огневой контакт без проверки порога прицела.
	/// Используется огневой дисциплиной, чтобы копить AimProgress между сериями.
	/// G6: Aim or Fire counts as contact; Fire-only is the shot gate.
	/// </summary>
	public bool ShouldHoldVirtualTriggerIgnoringAim()
	{
		if (!EvaluateWeaponCanFireEventually())
			return false;

		if (m_RequireVisibleTarget && !HasFireContactIntent())
			return false;

		EquippedWeaponTransientState transientState = m_WeaponRuntime != null ? m_WeaponRuntime.TransientState : null;
		m_DebugCurrentAimProgress = transientState != null ? transientState.AimProgress01 : 0f;
		return true;
	}

	/// <summary>
	/// Weapon / pose / ammo / busy gates only. Does not read target or EngagementDecision.
	/// </summary>
	public bool EvaluateWeaponCanFireEventually()
	{
		if (m_WeaponRuntime == null || m_WeaponRuntime.RuntimeState == null)
			return false;

		if (!IsConscious())
			return false;

		if (m_WeaponRuntime.CurrentWeaponDefinition == null)
			return false;

		WeaponRuntimeState rs = m_WeaponRuntime.RuntimeState;
		bool canEventuallyFire = rs.HasRoundInChamber || (rs.HasMagazine && rs.HasAmmoInMagazine);
		if (!canEventuallyFire)
			return false;

		if (!IsFireAllowedByWeaponPose())
			return false;

		if (!IsCurrentPoseRangeAllowedForFire(out _))
			return false;

		if (m_RequireReady && (m_ReadyHands == null || !m_ReadyHands.IsWeaponReadyToFire()))
			return false;

		if (IsFireBlockedByBusyState())
			return false;

		if (IsWeaponReloadBusy())
			return false;

		return true;
	}

	/// <summary>AimProgress gate only. Barrel alignment remains a shot-execution check.</summary>
	public bool EvaluateAimReadyToFire()
	{
		return HasRequiredAimProgressForFire();
	}

	public void ConfigureDisciplineBurstOverride(int _burstRounds, float _burstPauseSeconds)
	{
		m_HasDisciplineBurstOverride = true;
		m_DisciplineBurstRoundsOverride = Mathf.Max(2, _burstRounds);
		m_DisciplineBurstPauseOverrideSeconds = Mathf.Max(0f, _burstPauseSeconds);
	}

	public void ClearDisciplineBurstOverride()
	{
		m_HasDisciplineBurstOverride = false;
		m_DisciplineBurstRoundsOverride = 3;
		m_DisciplineBurstPauseOverrideSeconds = 0f;
	}

	public WeaponFireMode ResolveEffectiveFireMode()
	{
		WeaponFireMode selectedMode = m_WeaponRuntime != null && m_WeaponRuntime.RuntimeState != null
			? m_WeaponRuntime.RuntimeState.SelectedFireMode
			: WeaponFireMode.SemiAuto;

		WeaponFireMode effectiveMode;
		if (m_FireDisciplineController != null &&
		    m_FireDisciplineController.TryGetEffectiveFireModeOverride(out WeaponFireMode disciplineFireMode))
		{
			effectiveMode = disciplineFireMode;
		}
		else if (m_HitscanShooting != null &&
			m_HitscanShooting.TrySelectAutoModes(out WeaponAutoModeSelectionResult selection))
		{
			effectiveMode = selection.EffectiveFireMode;
		}
		else
		{
			effectiveMode = m_WeaponRuntime != null
				? m_WeaponRuntime.ResolveEffectiveFireMode(EstimateTargetDistanceMeters())
				: WeaponFireMode.SemiAuto;
		}

		m_DebugSelectedFireMode = selectedMode;
		m_DebugEffectiveFireMode = effectiveMode;
		return effectiveMode;
	}

	public WeaponFireMode GetSelectedFireMode()
	{
		return m_WeaponRuntime != null && m_WeaponRuntime.RuntimeState != null
			? m_WeaponRuntime.RuntimeState.SelectedFireMode
			: WeaponFireMode.SemiAuto;
	}

	public bool IsCurrentEffectiveFireModeAutomatic()
	{
		return WeaponFireModeUtility.IsAutomaticEffectiveMode(ResolveEffectiveFireMode());
	}

	public void ResetSemiTriggerState()
	{
		m_SemiShotConsumedForCurrentTrigger = false;
	}

	/// <summary>
	/// Повторный одиночный выстрел при уже удержанном курке после повторного набора прицела.
	/// </summary>
	public WeaponShotAttemptResult TryContinueHeldSemiFire()
	{
		if (!m_IsFiringCommandActive)
			return WeaponShotAttemptResult.Busy;

		if (WeaponFireModeUtility.IsAutomaticEffectiveMode(ResolveEffectiveFireMode()))
			return WeaponShotAttemptResult.Busy;

		if (m_SemiShotConsumedForCurrentTrigger)
			return WeaponShotAttemptResult.Busy;

		WeaponShotAttemptResult result = TryFireSingleShot();
		if (result == WeaponShotAttemptResult.Success)
			m_SemiShotConsumedForCurrentTrigger = true;
		return result;
	}

	public WeaponShotAttemptResult TryFireSingleShot()
	{
		AICommandOwnershipGuard.NoteWeaponFireFromCallStack();
		AmmoDefinition firedAmmoDefinition;
		WeaponShotAttemptResult result = TryFireSingleShotInternal(Time.time, out firedAmmoDefinition);
		m_LastShotAttemptResult = result;
		m_LastFiredAmmoDefinition = firedAmmoDefinition;
		m_HasAttemptedShot = true;
		m_LastShotAttemptTime = Time.time;
		LogGate(result);

		if (result == WeaponShotAttemptResult.Success)
		{
			m_DebugSuccessfulShotCount++;
			if (m_HitscanShooting != null && m_HitscanShooting.enabled)
				m_HitscanShooting.ProcessSuccessfulShot(firedAmmoDefinition);
			RegisterBurstSpreadShotIfNeeded();
			ShotFired?.Invoke(firedAmmoDefinition);

			if (m_TryReloadWhenOutOfAmmo && m_WeaponRuntime != null)
			{
				// Manual bolt actions must cycle now, while the shot is still being presented.
				// Waiting for the next trigger attempt leaves the unit idle during discipline pauses.
				if (!m_WeaponRuntime.HasRoundInChamber && m_WeaponRuntime.HasAmmoInMagazine)
					m_ReloadController?.TryStartBoltCycleOnly();
				else if (!m_WeaponRuntime.HasRoundInChamber && !m_WeaponRuntime.HasAmmoInMagazine)
					TryStartReloadWhenOutOfAmmo();
			}
		}
		else if (m_TryReloadWhenOutOfAmmo &&
			(result == WeaponShotAttemptResult.EmptyMagazine ||
			 result == WeaponShotAttemptResult.NoMagazine ||
			 result == WeaponShotAttemptResult.NeedsBoltCycle))
		{
			TryAutoReloadOrBoltCycle(result);
		}

		return result;
	}

	/// <summary>
	/// Stage 12: projectile launch permit. Does not consume hitscan ammo or fire a bullet.
	/// LastKnown is never an AimPoint.
	/// </summary>
	public bool TryAuthorizeProjectileLaunch(Vector3 _origin, out ProjectileLaunchDeny _reason)
	{
		Vector3 aimPoint = m_TargetSelector != null
			? m_TargetSelector.GetEngageableAimPointWorld()
			: Vector3.zero;
		bool hasAim = m_TargetSelector != null &&
		              m_TargetSelector.GetEngageableSelectedTarget() != null &&
		              aimPoint != Vector3.zero;
		bool hasG6 = m_EngagementDecision != null;
		bool g6IsFire = hasG6 && m_EngagementDecision.CurrentDecision == EngagementDecision.Fire;
		float vision = m_Vision != null
			? m_Vision.ResolvedMaxRange
			: UnitVisionProfile.BaseRangeMeters;
		bool lineBlocked = IsLineOfFireBlocked();
		return ProjectileLaunchPermit.TryAuthorize(
			hasAim,
			_origin,
			aimPoint,
			vision,
			hasG6,
			g6IsFire,
			lineBlocked,
			out _reason);
	}

	/// <summary>
	/// Авторизация выстрела по явной точке маршрута/приказа без обязательного TargetSelector.
	/// </summary>
	public bool TryAuthorizeProjectileLaunchAtPoint(
		Vector3 _origin,
		Vector3 _aimPoint,
		bool _lineOfFireBlocked,
		float _minRangeMeters,
		out ProjectileLaunchDeny _reason)
	{
		float vision = m_Vision != null
			? m_Vision.ResolvedMaxRange
			: UnitVisionProfile.BaseRangeMeters;
		return ProjectileLaunchPermit.TryAuthorizeAtPoint(
			true,
			_origin,
			_aimPoint,
			vision,
			_minRangeMeters,
			_lineOfFireBlocked,
			out _reason);
	}

	/// <summary>
	/// Проверка только мировой геометрии по явной точке: персонажи и машины не считаются стеной.
	/// </summary>
	public bool IsWorldLineOfFireBlocked(Vector3 _origin, Vector3 _aimPoint)
	{
		if (m_LineOfFireHits == null)
			m_LineOfFireHits = new RaycastHit[c_LofHitBufferSize];

		Vector3 delta = _aimPoint - _origin;
		float distance = delta.magnitude;
		if (distance < 0.05f)
			return false;

		int hitCount = Physics.RaycastNonAlloc(
			_origin,
			delta / distance,
			m_LineOfFireHits,
			distance,
			m_LineOfFireLayers,
			QueryTriggerInteraction.Ignore);

		for (int i = 0; i < hitCount; i++)
		{
			Collider collider = m_LineOfFireHits[i].collider;
			if (collider == null || collider.isTrigger)
				continue;
			if (collider.transform == transform || collider.transform.IsChildOf(transform))
				continue;
			if (PhysicsCoverGeometrySource.IsCharacterOrVehicle(collider))
				continue;
			if (collider.GetComponentInParent<DamageableTarget>() != null ||
			    collider.GetComponentInParent<VehicleHealth>() != null)
				continue;
			return true;
		}

		return false;
	}
	#endregion

	#region Private Methods
	private void LogGate(WeaponShotAttemptResult _result)
	{
		if (!UnitActionLog.Enabled)
			return;

		bool success = _result == WeaponShotAttemptResult.Success;
		if (_result == WeaponShotAttemptResult.FireRateLimited)
		{
			LogRpmWaitOnce();
			return;
		}

		if (!success && _result == m_LastLoggedGate)
			return;
		m_LastLoggedGate = _result;

		if (success)
			CaptureShotCadence();

		string payload = BuildGatePayload(_result);
		UnitDiagnosticLog.Write(this, UnitActionLog.Gate, payload);
		if (success)
		{
			LogCadenceShot();
		}

		LogShotAttemptDiagnostic(_result);
	}

	private string BuildGatePayload(WeaponShotAttemptResult _result)
	{
		string tgt = !TargetSelectionResultMath.IsNone(m_LastFireDecisionContext.TargetId)
			? m_LastFireDecisionContext.TargetId
			: (m_TargetSelector != null && m_TargetSelector.SelectedTarget != null
				? UnitActionLog.Slot(m_TargetSelector.SelectedTarget)
				: "none");
		string pose = m_ReadyHands != null ? m_ReadyHands.EffectivePoseState.ToString() : "?";
		string g6 = m_EngagementDecision != null ? m_EngagementDecision.CurrentDecision.ToString() : "n/a";
		float aim = m_WeaponRuntime != null && m_WeaponRuntime.TransientState != null
			? m_WeaponRuntime.TransientState.AimProgress01
			: 0f;
		WeaponFireMode mode = ResolveEffectiveFireMode();
		float rpm = m_WeaponRuntime != null ? m_WeaponRuntime.GetFireRateRpm(mode) : 0f;
		float expect = m_WeaponRuntime != null ? m_WeaponRuntime.GetSecondsPerShot(mode) : 0f;
		float needAim = GetRequiredAimProgress01();
		float dist = EstimateTargetDistanceMeters();
		string range = m_ReadyHands != null
			? $"obs={m_ReadyHands.IsObservationActive} hipRange={(m_ReadyHands.IsCurrentFirePoseRangeValid ? 1 : 0)} " +
			  $"phase={m_ReadyHands.CurrentEngagementPhase} reason={m_ReadyHands.CurrentPoseDecisionReason} " +
			  $"enterHip={UnitActionLog.F2(Mathf.Sqrt(m_ReadyHands.CurrentEnterHipSquared))} " +
			  $"exitHip={UnitActionLog.F2(Mathf.Sqrt(m_ReadyHands.CurrentExitHipSquared))}"
			: "obs=n/a hipRange=n/a";
		string payload =
			"result=" + _result +
			" tgt=" + tgt +
			" g6=" + g6 +
			" pose=" + pose +
			" aimProg=" + UnitActionLog.F2(aim) +
			" needAim=" + UnitActionLog.F2(needAim) +
			" fail=" + m_DebugLastAimGateFail +
			" barrel=" + UnitActionLog.F1(m_DebugLastBarrelAimErrorDegrees) +
			"/" + UnitActionLog.F1(m_DebugLastMaxBarrelAimErrorDegrees) +
			" dist=" + UnitActionLog.F1(dist) +
			" " + range +
			" mode=" + mode +
			" rpm=" + rpm.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
		if (_result == WeaponShotAttemptResult.Success && m_HasLastShotCadence)
		{
			payload +=
				" dt=" + (LastShotDtSeconds >= 0f ? UnitActionLog.F3(LastShotDtSeconds) : "-") +
				" expect=" + UnitActionLog.F3(expect);
		}

		return payload;
	}

	private void LogShotAttemptDiagnostic(WeaponShotAttemptResult _result)
	{
		FireDecisionContext ctx = m_LastFireDecisionContext;
		if (TargetSelectionResultMath.IsNone(ctx.DecisionId) && TargetSelectionResultMath.IsNone(ctx.TargetId))
			ctx = BuildFireDecisionContext();

		ReadinessState readiness = ReadinessState.Patrol;
		if (TryGetComponent(out UnitAIController ai) && ai.Readiness != null)
			readiness = ai.Readiness.CurrentState;

		bool friendlyBlock = _result == WeaponShotAttemptResult.LineOfFireBlocked || m_LastLineOfFireBlocked;
		DiagnosticShotGateResult gate = UnitDiagnosticShotAttempt.MapWeaponResult(_result, in ctx);
		if (_result == WeaponShotAttemptResult.Success)
			gate = DiagnosticShotGateResult.Fire;
		else if (friendlyBlock)
			gate = DiagnosticShotGateResult.FriendlyBlock;
		else if (m_EngagementDecision != null &&
		         m_EngagementDecision.ForceGateApplied &&
		         !m_EngagementDecision.LastForcePermission.Allowed)
		{
			ForcePermissionReason roe = m_EngagementDecision.LastForcePermission.Reason;
			if (roe == ForcePermissionReason.UnknownNotAllowed)
				gate = DiagnosticShotGateResult.UnknownNotAllowed;
			else if (roe == ForcePermissionReason.NoContact &&
			         !FireContactConsistencyMath.IsNoContactForbidden(in ctx))
				gate = DiagnosticShotGateResult.NoContact;
		}
		else if (readiness == ReadinessState.HighReady ||
		         (m_ReadyHands != null && m_ReadyHands.EffectivePoseState == WeaponPoseState.HighReady))
			gate = DiagnosticShotGateResult.HighReady;

		if (FireContactConsistencyMath.IsNoContactForbidden(in ctx) &&
		    _result == WeaponShotAttemptResult.NoVisibleTarget &&
		    (gate == DiagnosticShotGateResult.NoContact ||
		     gate == DiagnosticShotGateResult.NoVisibleTarget))
			gate = DiagnosticShotGateResult.NotAimed;

		if (_result == WeaponShotAttemptResult.NoWeapon)
			UnitDiagnosticCounters.AddGate("NoWeapon");

		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(this);
		var context = new DiagnosticShotAttemptContext
		{
			Target = TargetSelectionResultMath.IsNone(ctx.TargetId) ? "none" : ctx.TargetId,
			TargetVersion = trace != null ? trace.TargetVersion : 0,
			Identity = ctx.Identity,
			Relationship = ctx.Relationship,
			VisibleNow = ctx.VisibleNow,
			AimPointValid = ctx.AimPointValid,
			AimPointAge = ctx.AimPointAge,
			Los = ctx.Los,
			Lof = !friendlyBlock,
			FriendlyBlock = friendlyBlock,
			Distance = EstimateTargetDistanceMeters(),
			Weapon = m_WeaponRuntime != null && m_WeaponRuntime.CurrentWeaponDefinition != null
				? m_WeaponRuntime.CurrentWeaponDefinition.name
				: "none",
			WeaponClass = m_WeaponRuntime != null && m_WeaponRuntime.CurrentWeaponDefinition != null
				? m_WeaponRuntime.CurrentWeaponDefinition.name
				: "none",
			ResolvedRange = m_Vision != null ? m_Vision.ResolvedMaxRange : 0f,
			WorkingRange = m_Vision != null ? m_Vision.ResolvedMaxRange : 0f,
			Readiness = readiness,
			WeaponPose = m_ReadyHands != null ? m_ReadyHands.EffectivePoseState.ToString() : "?",
			AimProgress = m_WeaponRuntime != null && m_WeaponRuntime.TransientState != null
				? m_WeaponRuntime.TransientState.AimProgress01
				: 0f,
			DisciplineNeedAim = GetRequiredAimProgress01(),
			G6State = m_EngagementDecision != null ? m_EngagementDecision.CurrentDecision : EngagementDecision.Ignore,
			BarrelAngle = m_DebugLastBarrelAimErrorDegrees,
			BarrelTolerance = m_DebugLastMaxBarrelAimErrorDegrees,
			GateResult = gate,
			GateReason = _result.ToString(),
			Result = _result.ToString(),
			HasContact = ctx.TargetValid && !TargetSelectionResultMath.IsNone(ctx.TargetId)
		};
		UnitDiagnosticShotAttempt.Emit(this, in context);
	}

	private void CaptureShotCadence()
	{
		WeaponFireMode mode = ResolveEffectiveFireMode();
		float now = Time.time;
		LastShotFireMode = mode;
		LastShotExpectedIntervalSeconds = m_WeaponRuntime != null
			? m_WeaponRuntime.GetSecondsPerShot(mode)
			: 0.1f;
		if (m_LastSuccessfulShotTime >= 0f)
			LastShotDtSeconds = now - m_LastSuccessfulShotTime;
		else
			LastShotDtSeconds = -1f;
		m_LastSuccessfulShotTime = now;
		m_HasLastShotCadence = true;
	}

	private void LogCadenceShot()
	{
		if (!UnitActionLog.Enabled || !m_HasLastShotCadence)
			return;

		float rpm = m_WeaponRuntime != null ? m_WeaponRuntime.GetFireRateRpm(LastShotFireMode) : 0f;
		string rpmActText = LastShotDtSeconds > 0.001f
			? (60f / LastShotDtSeconds).ToString("0", System.Globalization.CultureInfo.InvariantCulture)
			: "-";
		string dtText = LastShotDtSeconds >= 0f ? UnitActionLog.F3(LastShotDtSeconds) : "-";
		float aimTime = m_AimProgressController != null
			? m_AimProgressController.CurrentAimTimeSeconds
			: 0f;
		int series = 0;
		int fired = 0;
		float pause = 0f;
		string band = "-";
		string disc = "-";
		if (m_FireDisciplineController != null && m_FireDisciplineController.HasActivePlan)
		{
			WeaponFireDisciplinePlan plan = m_FireDisciplineController.CurrentPlan;
			series = plan.SeriesShotCount;
			fired = m_FireDisciplineController.DebugShotsFiredInSeries + 1;
			pause = plan.SeriesPauseSeconds;
			band = plan.DistanceBand.ToString();
			disc = plan.EffectiveDiscipline.ToString();
		}

		string payload =
			"event=shot" +
			" mode=" + LastShotFireMode +
			" rpm=" + rpm.ToString("0", System.Globalization.CultureInfo.InvariantCulture) +
			" rpmAct=" + rpmActText +
			" dt=" + dtText +
			" expect=" + UnitActionLog.F3(LastShotExpectedIntervalSeconds) +
			" series=" + fired + "/" + series +
			" pause=" + UnitActionLog.F2(pause) +
			" band=" + band +
			" disc=" + disc +
			" dist=" + UnitActionLog.F1(EstimateTargetDistanceMeters()) +
			" aim=" + UnitActionLog.F2(m_DebugCurrentAimProgress) +
			" needAim=" + UnitActionLog.F2(GetRequiredAimProgress01()) +
			" aimTime=" + UnitActionLog.F3(aimTime) +
			" barrel=" + UnitActionLog.F1(m_DebugLastBarrelAimErrorDegrees) +
			"/" + UnitActionLog.F1(m_DebugLastMaxBarrelAimErrorDegrees) +
			" g6=" + (m_EngagementDecision != null ? m_EngagementDecision.CurrentDecision.ToString() : "n/a");
		UnitActionLog.Write(this, UnitActionLog.Cadence, payload);
		UnitActionLog.Timeline(UnitActionLog.Cadence, "actor=" + UnitActionLog.Slot(this) + " " + payload);
	}

	private void LogRpmWaitOnce()
	{
		if (m_LoggedRpmWaitThisTrigger || !UnitActionLog.Enabled)
			return;
		m_LoggedRpmWaitThisTrigger = true;
		float now = Time.time;
		float next = m_WeaponRuntime != null && m_WeaponRuntime.TransientState != null
			? m_WeaponRuntime.TransientState.NextAllowedShotTime
			: now;
		WeaponFireMode mode = ResolveEffectiveFireMode();
		float expect = m_WeaponRuntime != null ? m_WeaponRuntime.GetSecondsPerShot(mode) : 0f;
		string payload =
			"event=rpmWait" +
			" mode=" + mode +
			" wait=" + UnitActionLog.F3(Mathf.Max(0f, next - now)) +
			" expect=" + UnitActionLog.F3(expect) +
			" dt=" + (m_LastSuccessfulShotTime >= 0f ? UnitActionLog.F3(now - m_LastSuccessfulShotTime) : "-");
		UnitActionLog.Write(this, UnitActionLog.Cadence, payload);
	}

	public bool TryGetCannotEngageReason(out string _reason)
	{
		if (!EvaluateWeaponCanFireEventually())
		{
			_reason = DescribeWeaponCannotFireReason();
			return true;
		}

		if (m_RequireVisibleTarget && !HasFireContactIntent())
		{
			_reason = m_EngagementDecision != null
				? "g6=" + m_EngagementDecision.CurrentDecision
				: "noTarget";
			return true;
		}

		_reason = null;
		return false;
	}

	private string DescribeWeaponCannotFireReason()
	{
		if (m_WeaponRuntime == null || m_WeaponRuntime.RuntimeState == null)
			return "noRuntime";
		if (!IsConscious())
			return "unconscious";
		if (m_WeaponRuntime.CurrentWeaponDefinition == null)
			return "noWeapon";

		WeaponRuntimeState runtimeState = m_WeaponRuntime.RuntimeState;
		if (!(runtimeState.HasRoundInChamber || (runtimeState.HasMagazine && runtimeState.HasAmmoInMagazine)))
			return "noAmmo";
		if (!IsFireAllowedByWeaponPose())
			return "pose=" + (m_ReadyHands != null ? m_ReadyHands.EffectivePoseState.ToString() : "?");
		if (!IsCurrentPoseRangeAllowedForFire(out string rangeDenyReason))
			return rangeDenyReason;
		if (m_RequireReady && (m_ReadyHands == null || !m_ReadyHands.IsWeaponReadyToFire()))
			return "notReady";
		if (IsFireBlockedByBusyState())
			return "busy";
		if (IsWeaponReloadBusy())
			return "reload";
		return "cannotFire";
	}

	private WeaponShotAttemptResult TryFireSingleShotInternal(float _currentTime, out AmmoDefinition _firedAmmoDefinition)
	{
		_firedAmmoDefinition = null;

		if (m_WeaponRuntime == null)
			return WeaponShotAttemptResult.NoWeapon;

		if (!IsConscious())
			return WeaponShotAttemptResult.Busy;

		if (!IsFireAllowedByWeaponPose())
			return WeaponShotAttemptResult.NotReady;

		if (!IsCurrentPoseRangeAllowedForFire(out string rangeDenyReason))
		{
			m_DebugLastAimGateFail = rangeDenyReason;
			return WeaponShotAttemptResult.NotReady;
		}

		if (m_RequireReady && (m_ReadyHands == null || !m_ReadyHands.IsWeaponReadyToFire()))
			return WeaponShotAttemptResult.NotReady;

		if (IsFireBlockedByBusyState())
			return WeaponShotAttemptResult.Busy;

		if (IsWeaponReloadBusy())
			return WeaponShotAttemptResult.Busy;

		if (m_RequireVisibleTarget && !HasEngageableVisibleTarget())
			return WeaponShotAttemptResult.NoVisibleTarget;

		if (!HasRequiredAimProgressForFire())
		{
			m_DebugLastAimGateFail = "progress";
			return WeaponShotAttemptResult.NotAimedProgress;
		}

		if (!IsVisualPunchRecoveredEnoughToFire())
		{
			m_DebugLastAimGateFail = "recoilRecovery";
			return WeaponShotAttemptResult.NotAimed;
		}

		if (!IsBarrelAlignedEnoughToFire())
		{
			m_DebugLastAimGateFail = "barrel";
			return WeaponShotAttemptResult.NotAimed;
		}

		m_DebugLastAimGateFail = "ok";

		if (IsLineOfFireBlocked())
		{
			TryRequestAllyFireStepFromLineOfFire();
			if (m_TargetSelector != null)
			{
				m_TargetSelector.SuppressCurrentTargetForLineOfFire(m_LineOfFireBlockedRetrySeconds);
				m_Vision?.RequestImmediateScan();
			}
			return WeaponShotAttemptResult.LineOfFireBlocked;
		}

		WeaponFireMode fireMode = ResolveEffectiveFireMode();
		return m_WeaponRuntime.TryConsumeShot(_currentTime, fireMode, out _firedAmmoDefinition);
	}

	public void StopFiring()
	{
		bool wasActive = m_IsFiringCommandActive;
		m_IsFiringCommandActive = false;
		if (wasActive)
			FiringCommandStopped?.Invoke();
		m_BurstShotsRemainingInWave = 0;
		m_NextBurstWaveTime = 0f;
		m_SemiShotConsumedForCurrentTrigger = false;
		ResetBurstSpreadCounter();
		if (ResetRecoilOnStopFiring)
			ResetRecoilAfterStopFiring();
	}

	private void ResetRecoilAfterStopFiring()
	{
		m_WeaponRecoil?.ResetVisualKick();
	}

	/// <summary>
	/// Сброс очереди burst при смене режима огня. Не трогает <see cref="IsFiringCommandActive"/> —
	/// иначе в том же кадре <see cref="UnitWeaponAutoFireWhenAimed"/> снова вызовет <see cref="StartFiring"/>,
	/// и для полуавтомата повторится <see cref="TryFireSingleShot"/> (лишний выстрел/отдача).
	/// </summary>
	public void ResetBurstStateForFireModeChange()
	{
		m_BurstShotsRemainingInWave = 0;
		m_NextBurstWaveTime = 0f;
		m_SemiShotConsumedForCurrentTrigger = false;
		m_DebugBurstShotsRemaining = 0;
		m_DebugNextBurstWaveTime = 0f;
		ClearDisciplineBurstOverride();
		ResetBurstSpreadCounter();
		m_FireDisciplineController?.InvalidateCurrentSeries();
	}

	/// <summary>
	/// Final O(1) infantry distance gate from the ready layer. Turrets keep their own rules.
	/// Observation always denies fire even though its visual pose is Aiming.
	/// </summary>
	private bool IsCurrentPoseRangeAllowedForFire(out string _denyReason)
	{
		_denyReason = null;
		if (m_Equipment != null && m_Equipment.IsOperatingVehicleTurret)
			return true;
		if (m_ReadyHands == null)
			return true;

		if (m_ReadyHands.IsObservationActive)
		{
			_denyReason = "observationOnly";
			return false;
		}

		if (!m_ReadyHands.IsCurrentFirePoseRangeValid)
		{
			_denyReason = "hipFireRange";
			return false;
		}

		return true;
	}

	/// <summary>
	/// Огонь только из Aiming / HipFire / PointAim (и турель). PreAim запрещён.
	/// Не зависит от <see cref="m_RequireReady"/>.
	/// </summary>
	private bool IsFireAllowedByWeaponPose()
	{
		if (m_Equipment != null && m_Equipment.IsOperatingVehicleTurret)
			return true;
		if (m_ReadyHands != null)
			return m_ReadyHands.CanFireFromSettledCombatPose();
		return false;
	}

	/// <summary>
	/// Жёсткий запрет выстрелов экипированного оружия: смена стойки, reload / throw / rocket / stabilize / proximity.
	/// </summary>
	private bool IsFireBlockedByBusyState()
	{
		if (m_BusyState == null)
			return false;

		return m_BusyState.HasReason(UnitBusyState.BusyReason.StanceTransition) ||
		       m_BusyState.HasReason(UnitBusyState.BusyReason.Reload) ||
		       m_BusyState.HasReason(UnitBusyState.BusyReason.Throw) ||
		       m_BusyState.HasReason(UnitBusyState.BusyReason.RocketLauncher) ||
		       m_BusyState.HasReason(UnitBusyState.BusyReason.SelfStabilization) ||
		       m_BusyState.HasReason(UnitBusyState.BusyReason.StabilizeOther) ||
		       m_BusyState.HasReason(UnitBusyState.BusyReason.ProximityRelax);
	}

	public bool RequireBarrelAlignedToFire
	{
		get => m_RequireBarrelAlignedToFire;
		set => m_RequireBarrelAlignedToFire = value;
	}

	/// <summary>Tests only: 0 = no line-of-fire hits.</summary>
	public void SetLineOfFireLayerMaskForDiagnostics(LayerMask _mask)
	{
		m_LineOfFireLayers = _mask;
		m_NextLineOfFireCheckTime = 0f;
		m_LastLineOfFireBlocked = false;
		m_LastLineOfFireBlockerRoot = null;
		m_LastLineOfFireBlockerDistance = -1f;
		m_LastLineOfFireBlockerFriendly = false;
	}

	private bool IsAimedEnoughToFire() =>
		HasRequiredAimProgressForFire() && IsBarrelAlignedEnoughToFire();

	private bool HasRequiredAimProgressForFire()
	{
		EquippedWeaponTransientState transientState = m_WeaponRuntime != null ? m_WeaponRuntime.TransientState : null;
		m_DebugCurrentAimProgress = transientState != null ? transientState.AimProgress01 : 0f;
		if (!ShouldRequireAimProgressForNextShot())
			return true;
		return HasRequiredAimProgress(transientState);
	}

	private bool IsVisualPunchRecoveredEnoughToFire()
	{
		return m_WeaponRecoil == null ||
		       m_WeaponRecoil.VisualPunchPitchDegrees <= m_MaxVisualPunchPitchToFireDegrees;
	}

	private bool IsBarrelAlignedEnoughToFire()
	{
		if (!m_RequireBarrelAlignedToFire)
			return true;

		// The shot gate has already built and validated the full fire context. Reuse the
		// selected engageable target here instead of rebuilding that context a second time.
		Transform target = m_TargetSelector != null
			? m_TargetSelector.GetEngageableSelectedTarget()
			: null;
		if (target == null)
			return true;

		if (ShouldSkipBarrelAlignmentForBoltCycle())
			return true;

		EquippedWeapon weapon = m_Equipment != null ? m_Equipment.EquippedWeapon : null;
		Transform fireOrigin = weapon != null ? weapon.FireOriginTransform : null;
		if (fireOrigin == null)
			return false;

		Vector3 targetPoint = m_TargetSelector.GetEngageableAimPointWorld();
		if (targetPoint == Vector3.zero)
			targetPoint = target.position;

		Vector3 toTarget = targetPoint - fireOrigin.position;
		if (toTarget.sqrMagnitude < 1e-6f)
		{
			m_DebugLastBarrelAimErrorDegrees = 0f;
			return true;
		}

		Vector3 toTargetDir = toTarget.normalized;
		Vector2 recoilOffset = m_RecoilController != null ? m_RecoilController.RecoilOffset : Vector2.zero;
		const float barrelAlignmentOffsetWeight = 1f;
		Vector3 expectedAim = WeaponRecoilMath.ApplyOffsetToDirection(
			toTargetDir,
			recoilOffset * barrelAlignmentOffsetWeight);
		m_DebugLastBarrelAimErrorDegrees = Vector3.Angle(weapon.AimForward, expectedAim);
		m_DebugLastMaxBarrelAimErrorDegrees = ResolveMaxBarrelAimErrorDegrees();
		return m_DebugLastBarrelAimErrorDegrees <= m_DebugLastMaxBarrelAimErrorDegrees;
	}

	private bool IsLineOfFireBlocked()
	{
		using (InfantryProfilerMarkers.LineOfFire.Auto())
		{
			PerfDiagWork.LineOfFireChecks++;
			return IsLineOfFireBlockedUnguarded();
		}
	}

	private bool IsLineOfFireBlockedUnguarded()
	{
		if (m_WeaponRuntime == null || m_TargetSelector == null || m_Equipment == null)
			return false;

		EquippedWeapon weapon = m_Equipment.EquippedWeapon;
		if (weapon == null)
			return false;

		Transform fireOrigin = weapon.FireOriginTransform;
		if (fireOrigin == null)
			return false;

		Vector3 aimPoint = m_TargetSelector.GetEngageableAimPointWorld();
		if (aimPoint == Vector3.zero)
			return false;

		EquippedWeaponTransientState transientState = m_WeaponRuntime.TransientState;
		if (transientState != null && transientState.NextAllowedShotTime > Time.time && !m_LastLineOfFireBlocked && m_NextLineOfFireCheckTime > Time.time)
			return false;

		if (Time.time < m_NextLineOfFireCheckTime)
			return m_LastLineOfFireBlocked;

		Vector3 dir = aimPoint - fireOrigin.position;
		float dist = dir.magnitude;
		if (dist < 0.05f)
			return false;

		dir /= dist;

		int hitCount = Physics.SphereCastNonAlloc(
			fireOrigin.position,
			m_LineOfFireSafetyRadius,
			dir,
			m_LineOfFireHits,
			dist,
			m_LineOfFireLayers,
			QueryTriggerInteraction.Ignore);

		UnitTeamId myTeam = m_Team != null ? m_Team.Team : UnitTeamId.Player;

		bool blocked = false;
		m_LastLineOfFireBlockerRoot = null;
		m_LastLineOfFireBlockerDistance = -1f;
		m_LastLineOfFireBlockerFriendly = false;
		m_LineOfFireSeenRoots.Clear();
		for (int h = 0; h < hitCount; h++)
		{
			RaycastHit hit = m_LineOfFireHits[h];
			Collider hc = hit.collider;
			if (hc == null)
				continue;

			Transform hitTransform = hc.transform;
			if (hitTransform == transform || hitTransform.IsChildOf(transform))
				continue;

			if (hc.GetComponent<UnitBodyHitZone>() == null && hc.GetComponentInParent<UnitBodyHitZone>() == null)
				continue;

			UnitVision hitVision = hitTransform.GetComponentInParent<UnitVision>();
			if (hitVision != null && !m_LineOfFireSeenRoots.Add(hitVision.transform))
				continue;

			UnitTeam hitTeam = hc.GetComponentInParent<UnitTeam>();
			if (hitTeam == null)
				continue;

			if (hitTeam.Team == myTeam || hitTeam.Team == UnitTeamId.Neutral)
			{
				if (hitTransform.GetComponentInParent<UnitVision>() == null)
					continue;

				blocked = true;
				m_LastLineOfFireBlockerRoot = hitTeam.transform;
				m_LastLineOfFireBlockerDistance = hit.distance;
				m_LastLineOfFireBlockerFriendly = hitTeam.Team == myTeam;
				break;
			}
		}

		m_NextLineOfFireCheckTime = Time.time + m_LineOfFireBlockedRetrySeconds;
		m_LastLineOfFireBlocked = blocked;

		return blocked;
	}

	private void TryRequestAllyFireStepFromLineOfFire()
	{
		if (!m_LastLineOfFireBlockerFriendly || m_LastLineOfFireBlockerRoot == null)
			return;
		if (!UnitAllyFireStepPolicy.IsBlockerClose(m_LastLineOfFireBlockerDistance))
			return;

		if (m_AllyFireStep == null)
		{
			if (!TryGetComponent(out m_AllyFireStep))
				m_AllyFireStep = gameObject.AddComponent<UnitAllyFireStepController>();
		}

		if (m_AllyFireStep != null)
			m_AllyFireStep.TryRequestFromLineOfFire(m_LastLineOfFireBlockerRoot, m_LastLineOfFireBlockerDistance);
	}

	/// <summary>
	/// Candidate-step LoF check: no friendly/neutral body and no world geometry
	/// on the ray from a hypothetical shifted fire origin to the aim point.
	/// </summary>
	public bool IsLineOfFireClearAt(Vector3 _origin, Vector3 _aimPoint, float _extraSafetyMargin = 0f)
	{
		if (m_LineOfFireHits == null)
			m_LineOfFireHits = new RaycastHit[c_LofHitBufferSize];

		if (IsWorldLineOfFireBlocked(_origin, _aimPoint))
			return false;

		Vector3 delta = _aimPoint - _origin;
		float distance = delta.magnitude;
		if (distance < 0.05f)
			return true;
		if (m_LineOfFireLayers.value == 0)
			return true;

		int hitCount = Physics.SphereCastNonAlloc(
			_origin,
			m_LineOfFireSafetyRadius + Mathf.Max(0f, _extraSafetyMargin),
			delta / distance,
			m_LineOfFireHits,
			distance,
			m_LineOfFireLayers,
			QueryTriggerInteraction.Ignore);
		UnitTeamId myTeam = m_Team != null ? m_Team.Team : UnitTeamId.Player;
		for (int h = 0; h < hitCount; h++)
		{
			RaycastHit hit = m_LineOfFireHits[h];
			Collider hc = hit.collider;
			if (hc == null)
				continue;

			Transform hitTransform = hc.transform;
			if (hitTransform == transform || hitTransform.IsChildOf(transform))
				continue;
			if (hc.GetComponent<UnitBodyHitZone>() == null && hc.GetComponentInParent<UnitBodyHitZone>() == null)
				continue;
			if (hitTransform.GetComponentInParent<UnitVision>() == null)
				continue;

			UnitTeam hitTeam = hc.GetComponentInParent<UnitTeam>();
			if (hitTeam == null)
				continue;
			if (hitTeam.Team == myTeam || hitTeam.Team == UnitTeamId.Neutral)
				return false;
		}

		return true;
	}

	private float ResolveMaxBarrelAimErrorDegrees()
	{
		bool moving = IsMovingForBarrelAimGate();
		LocomotionStance stance = m_Stance != null ? m_Stance.CurrentStance : LocomotionStance.Standing;
		bool crouch = stance == LocomotionStance.Crouch || stance == LocomotionStance.Prone;
		WeaponPoseState pose = m_ReadyHands != null
			? m_ReadyHands.EffectivePoseState
			: WeaponPoseState.Aiming;

		if (pose.IsHipFireHold())
		{
			if (crouch)
				return moving ? m_MaxBarrelAimErrorDegreesHipFireCrouchMoving : m_MaxBarrelAimErrorDegreesHipFireCrouch;
			return moving ? m_MaxBarrelAimErrorDegreesHipFireMoving : m_MaxBarrelAimErrorDegreesHipFire;
		}

		if (crouch)
			return moving ? m_MaxBarrelAimErrorDegreesCrouchMoving : m_MaxBarrelAimErrorDegreesCrouch;
		return moving ? m_MaxBarrelAimErrorDegreesMoving : m_MaxBarrelAimErrorDegrees;
	}

	/// <summary>
	/// Selects the moving column of the pose×stance×move barrel table. Does not skip the barrel check.
	/// </summary>
	private bool IsMovingForBarrelAimGate()
	{
		if (m_FallenDragController != null && m_FallenDragController.IsDragging)
			return false;

		if (m_LocomotionDriver != null && m_LocomotionDriver.enabled)
			return m_LocomotionDriver.HasMoveIntent;
		return m_ClickToMove != null && m_ClickToMove.enabled && m_ClickToMove.HasMoveIntent;
	}

	private bool ShouldSkipBarrelAlignmentForBoltCycle()
	{
		WeaponRuntimeState runtimeState = m_WeaponRuntime != null ? m_WeaponRuntime.RuntimeState : null;
		if (runtimeState == null)
			return false;

		return !runtimeState.HasRoundInChamber &&
		       runtimeState.HasMagazine &&
		       runtimeState.HasAmmoInMagazine;
	}

	/// <summary>
	/// После одиночного выстрела при удержании «курка» сбрасывает блок повторного выстрела,
	/// когда прицел снова набран (AimProgressController сбрасывает прогресс после выстрела).
	/// </summary>
	private void TryReleaseSemiTriggerForReAim()
	{
		if (!m_SemiShotConsumedForCurrentTrigger || m_WeaponRuntime == null)
			return;

		if (WeaponFireModeUtility.IsAutomaticEffectiveMode(ResolveEffectiveFireMode()))
			return;

		EquippedWeaponTransientState transientState = m_WeaponRuntime.TransientState;
		if (transientState == null || !HasRequiredAimProgress(transientState))
			m_SemiShotConsumedForCurrentTrigger = false;
	}

	private bool HasRequiredAimProgress(EquippedWeaponTransientState _transientState)
	{
		if (_transientState == null || m_WeaponRuntime == null)
			return false;

		return _transientState.AimProgress01 >= GetRequiredAimProgress01();
	}

	private float GetRequiredAimProgress01()
	{
		WeaponPoseState pose = m_ReadyHands != null
			? m_ReadyHands.EffectivePoseState
			: WeaponPoseState.Aiming;
		float requiredProgress = WeaponPoseFireThresholds.GetPoseFireThreshold01(pose);
		if (m_FireDisciplineController != null &&
		    m_FireDisciplineController.TryGetAimGateOverride(out float disciplineRequiredProgress, out _))
			requiredProgress = Mathf.Max(requiredProgress, disciplineRequiredProgress);

		return requiredProgress;
	}

	private float EstimateFullAimTimeSeconds()
	{
		if (m_AimProgressController != null)
			return Mathf.Max(0.01f, m_AimProgressController.CurrentAimTimeSeconds);

		if (m_WeaponRuntime == null || m_WeaponRuntime.CurrentWeaponDefinition == null)
			return 0.25f;

		return Mathf.Max(0.01f, WeaponDistanceAimEvaluator.GetRequiredAimTimeSeconds(
			m_WeaponRuntime.CurrentWeaponDefinition,
			m_WeaponRuntime.RuntimeState != null ? m_WeaponRuntime.RuntimeState.EquippedAttachments : null,
			EstimateTargetDistanceMeters()));
	}

	/// <summary>Burst/FullAuto: порог прицела только перед 1-м выстрелом серии; SemiAuto — каждый выстрел.</summary>
	private bool ShouldRequireAimProgressForNextShot()
	{
		if (!m_RequireFullAimToFire)
			return false;

		if (!WeaponFireModeUtility.IsAutomaticEffectiveMode(ResolveEffectiveFireMode()))
			return true;

		if (m_WeaponRuntime == null)
			return true;

		EquippedWeaponTransientState transientState = m_WeaponRuntime.TransientState;
		return transientState == null || transientState.GetNextBurstShotIndex() <= 1;
	}

	private float EstimateTargetDistanceMeters()
	{
		Transform target = m_TargetSelector != null ? m_TargetSelector.GetEngageableSelectedTarget() : null;
		if (target == null)
			return 0f;

		EquippedWeapon weapon = m_Equipment != null ? m_Equipment.EquippedWeapon : null;
		Transform fireOrigin = weapon != null ? weapon.FireOriginTransform : transform;
		Vector3 targetPoint = m_TargetSelector.GetEngageableAimPointWorld();
		if (targetPoint == Vector3.zero)
			targetPoint = target.position;

		return Vector3.Distance(fireOrigin.position, targetPoint);
	}

	private void UpdateBurstFire(float _time)
	{
		WeaponDefinition weaponDefinition = m_WeaponRuntime != null ? m_WeaponRuntime.CurrentWeaponDefinition : null;
		if (weaponDefinition == null)
			return;

		int burstSize = m_HasDisciplineBurstOverride
			? Mathf.Max(2, m_DisciplineBurstRoundsOverride)
			: Mathf.Max(2, weaponDefinition.BurstRounds);
		float pause = m_HasDisciplineBurstOverride
			? Mathf.Max(0f, m_DisciplineBurstPauseOverrideSeconds)
			: Mathf.Max(0f, weaponDefinition.BurstPauseSeconds);

		if (m_BurstShotsRemainingInWave <= 0)
		{
			if (_time < m_NextBurstWaveTime)
			{
				m_DebugBurstShotsRemaining = 0;
				m_DebugNextBurstWaveTime = m_NextBurstWaveTime;
				return;
			}

			m_BurstShotsRemainingInWave = burstSize;
			ResetBurstSpreadCounter();
		}

		WeaponShotAttemptResult result = TryFireSingleShot();

		switch (result)
		{
			case WeaponShotAttemptResult.Success:
				m_BurstShotsRemainingInWave--;
				if (m_BurstShotsRemainingInWave <= 0)
				{
					m_NextBurstWaveTime = _time + pause;
					m_WeaponRuntime?.SetAimProgress(0f);
					if (UnitActionLog.Enabled)
					{
						UnitActionLog.Write(
							this,
							UnitActionLog.Cadence,
							"event=aimReset source=burstWave pause=" + UnitActionLog.F2(pause));
					}
				}
				break;
			case WeaponShotAttemptResult.FireRateLimited:
			case WeaponShotAttemptResult.Busy:
			case WeaponShotAttemptResult.NeedsBoltCycle:
			case WeaponShotAttemptResult.NotAimed:
			case WeaponShotAttemptResult.NotAimedProgress:
			case WeaponShotAttemptResult.LineOfFireBlocked:
				break;
			default:
				m_BurstShotsRemainingInWave = 0;
				m_NextBurstWaveTime = _time + pause;
				m_WeaponRuntime?.SetAimProgress(0f);
				if (UnitActionLog.Enabled)
				{
					UnitActionLog.Write(
						this,
						UnitActionLog.Cadence,
						"event=aimReset source=burstAbort result=" + result +
						" pause=" + UnitActionLog.F2(pause));
				}
				break;
		}

		m_DebugBurstShotsRemaining = m_BurstShotsRemainingInWave;
		m_DebugNextBurstWaveTime = m_NextBurstWaveTime;
	}

	/// <summary>
	/// Повторные попытки перезарядки или снаряжения затвора с интервалом.
	/// </summary>
	private void TryAutoReloadOrBoltCycle(WeaponShotAttemptResult _result)
	{
		if (IsWeaponReloadBusy())
			return;

		float t = Time.time;
		if (t < m_NextOutOfAmmoReloadAttemptTime)
			return;

		m_NextOutOfAmmoReloadAttemptTime = t + m_OutOfAmmoReloadRetrySeconds;

		if (_result == WeaponShotAttemptResult.NeedsBoltCycle)
		{
			if (m_ReloadController != null)
				m_ReloadController.TryStartBoltCycleOnly();
			return;
		}

		TryStartReloadWhenOutOfAmmo();
	}

	private bool IsWeaponReloadBusy()
	{
		// Турель: огонь только после последнего кадра перезарядки (не блокируем post-reload aim/pitch).
		if (m_TurretReloadEvents != null && m_TurretReloadEvents.IsReloadAnimationActive)
			return true;
		return m_ReloadController != null && m_ReloadController.IsReloadBusy;
	}

	private void TryStartReloadWhenOutOfAmmo()
	{
		if (TryStartTurretReloadFromGunner())
			return;

		if (m_Equipment != null && m_Equipment.IsOperatingVehicleTurret)
			return;

		m_ReloadController?.TryStartReload();
	}

	private bool TryStartTurretReloadFromGunner()
	{
		if (m_TurretReloadEvents == null)
			TryGetComponent(out m_TurretReloadEvents);
		return m_TurretReloadEvents != null && m_TurretReloadEvents.TryStartReloadFromGunner();
	}

	private void RegisterBurstSpreadShotIfNeeded()
	{
		if (m_WeaponRuntime == null || m_WeaponRuntime.RuntimeState == null)
			return;

		WeaponFireMode mode = ResolveEffectiveFireMode();
		if (!WeaponFireModeUtility.IsAutomaticEffectiveMode(mode))
			return;

		m_WeaponRuntime.TransientState.RegisterBurstShotFired();
	}

	private void ResetBurstSpreadCounter()
	{
		m_WeaponRuntime?.TransientState.ResetBurstShotCounter();
	}

	private void HandleSelectedTargetChanged(Transform _newSelectedTarget)
	{
		TrySyncEngagementTarget();
	}

	private bool HasEngageableVisibleTarget()
	{
		m_LastFireDecisionContext = BuildFireDecisionContext();
		return FireContactConsistencyMath.ClassifyPresence(in m_LastFireDecisionContext) ==
		       FireContactReject.None;
	}

	private FireDecisionContext BuildFireDecisionContext()
	{
		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(this);
		Transform selected = m_TargetSelector != null ? m_TargetSelector.SelectedTarget : null;
		TargetSelectionResult selection = m_TargetSelector != null
			? m_TargetSelector.LastSelectionResult
			: default;
		PerceivedContact contact = null;
		if (selected != null && m_DetectionProcessor != null)
			m_DetectionProcessor.TryGetContact(selected, out contact);

		string liveId = selected != null ? UnitActionLog.Slot(selected) : null;
		string targetId = liveId;
		if (!TargetSelectionResultMath.IsNone(selection.SelectedTarget) &&
		    (TargetSelectionResultMath.IsNone(liveId) || selection.SelectedTarget == liveId))
			targetId = selection.SelectedTarget;

		string decisionId = selection.DecisionId;
		if (string.IsNullOrEmpty(decisionId) ||
		    (!TargetSelectionResultMath.IsNone(liveId) &&
		     !TargetSelectionResultMath.IsNone(selection.SelectedTarget) &&
		     selection.SelectedTarget != liveId))
			decisionId = trace != null ? trace.CurrentOrBeginDecision() : UnitDiagnosticTrace.EmptyDecision;
		if (string.IsNullOrEmpty(decisionId))
			decisionId = UnitDiagnosticTrace.EmptyDecision;

		bool aimValid = m_TargetSelector != null && m_TargetSelector.HasSelectedAimPoint;
		float aimAge = 0f;
		if (m_TargetSelector != null && aimValid)
			aimAge = Mathf.Max(0f, Time.time - m_TargetSelector.LastAimPointUpdateTime);

		bool immediate = m_AIController != null && m_AIController.ImmediateThreat;

		return new FireDecisionContext
		{
			DecisionId = decisionId,
			EngagementId = trace != null ? trace.EngagementId : UnitDiagnosticTrace.EmptyEngagement,
			TargetId = targetId,
			VisibleNow = contact != null && contact.ObservationState == ObservationState.Observed,
			AimPointValid = aimValid,
			Los = aimValid,
			Identity = contact != null ? contact.Identity : PerceivedIdentity.Unknown,
			Relationship = contact != null ? contact.Relationship : PerceivedRelationship.Unknown,
			ImmediateThreat = immediate,
			AimPoint = aimValid && m_TargetSelector != null
				? m_TargetSelector.SelectedAimPointWorld
				: Vector3.zero,
			AimPointAge = aimAge,
			TargetValid = selected != null && TargetEngageability.IsEngageable(selected),
			ReadyToFire = false,
			Aimed = false,
			PolicyAllowsUnknown = false
		};
	}

	private bool HasFireContactIntent()
	{
		if (m_EngagementDecision != null)
			return m_EngagementDecision.IsFireContact;
		return m_TargetSelector != null && m_TargetSelector.GetEngageableSelectedTarget() != null;
	}

	private bool IsConscious()
	{
		return m_Consciousness == null || m_Consciousness.CanAct;
	}

	private void TrySyncEngagementTarget()
	{
		Transform engageableTarget = m_TargetSelector != null ? m_TargetSelector.GetEngageableSelectedTarget() : null;
		if (engageableTarget == m_LastVisibleTargetForFire)
			return;

		m_NextLineOfFireCheckTime = 0f;
		m_LastLineOfFireBlocked = false;
		m_LastLineOfFireBlockerRoot = null;
		m_LastLineOfFireBlockerDistance = -1f;
		m_LastLineOfFireBlockerFriendly = false;
		Transform previousTarget = m_LastVisibleTargetForFire;
		m_LastVisibleTargetForFire = engageableTarget;

		if (m_TargetSelector != null && m_TargetSelector.ShouldReacquireAimAfterSwitch(previousTarget, engageableTarget))
			StopFiring();
	}
	#endregion
}
