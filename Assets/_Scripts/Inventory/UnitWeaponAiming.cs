using UnityEngine;

/// <summary>
/// Aim solver: desired aim direction, animator <c>AimPitch</c> / layers <c>Aim_Point_U90-D90</c>,
/// measured barrel feedback and bounded wrist residual for Aiming/HipFire.
/// Animation supplies pose/grip only; <c>weaponRoot.localRotation</c> stays authored on screen
/// (offscreen fallback only when renderers are invisible and the Animator is culling).
/// Horizontal body aim follows the measured barrel via <see cref="UnitSpineHorizontalAim"/> (±35°).
/// <c>AimPitchTorso</c> is disabled for infantry Aiming/HipFire.
/// Does not write equipped weapon local TRS in gameplay — BASE is <see cref="UnitEquippedWeaponPose"/>.
/// AimQuality is visual alignment, not <c>AimProgress</c> (fire readiness).
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(65)]
public sealed class UnitWeaponAiming : MonoBehaviour
{
	public enum AimSaturation
	{
		None = 0,
		ArmYaw = 1,
		ArmPitch = 2,
		Spine = 3,
		BodyRecenterRequired = 4,
	}
	#region Constants
	private const string c_ParamAimPitch = "AimPitch";
	private const string c_AimLayerName = "Aim_Point_U90-D90";
	private const string c_ObsoleteAimCrouchLayerName = "Crouch_Aim_Point_U90-D90";
	private const float c_PitchDegreesMax = 90f;
	private static readonly int s_Stance = Animator.StringToHash(UnitAnimatorWeaponMode.ParamStance);
	private static readonly int s_NavSpeed = Animator.StringToHash(UnitClickToMove.ParamNavSpeed);
	/// <summary>Порог движения аниматора (idle &lt; 0.05, шаг &gt; 0.055) — как в <see cref="UnitAnimatorWeaponMode"/>.</summary>
	private const float c_MoveNavSpeedAnimatorThreshold = 0.055f;
	private const float c_WeaponVisualAimWriteThresholdDegrees = 0.05f;
	#endregion

	#region Serialized Fields
	[SerializeField] private UnitEquipment m_UnitEquipment;
	[SerializeField] private TargetSelector m_TargetSelector;
	[Tooltip("Forward — направление юнита (корень, бёдра).")]
	[SerializeField] private Transform m_UnitForwardSource;

	[SerializeField] private Animator m_Animator;
	[SerializeField] private UnitWeaponReadyHandsLayer m_ReadyHands;
	[SerializeField] private UnitEquippedWeaponPose m_EquippedWeaponPose;
	[SerializeField] private UnitBusyState m_BusyState;
	[SerializeField] private UnitWeaponReloadController m_ReloadController;
	[SerializeField] private UnitMagazineLoadingController m_MagazineLoadingController;
	[SerializeField] private UnitWeaponFireController m_FireController;
	[SerializeField] private UnitRagdollController m_RagdollController;
	private bool m_SpineHorizontalAimResolved;
	[SerializeField] private UnitGrenadeThrowController m_GrenadeThrowController;
	[SerializeField] private UnitRocketLauncherOrderController m_RocketLauncherOrder;
	[SerializeField] private UnitClickToMove m_ClickToMove;
	[SerializeField] private UnitNavLocomotionDriver m_LocomotionDriver;
	[SerializeField] private RtsUnitMember m_RtsMember;
	[SerializeField] private UnitSpineLean m_SpineLean;
	[SerializeField] private UnitSpineHorizontalAim m_SpineHorizontalAim;
	[SerializeField] private UnitAnimatorWeaponMode m_AnimatorWeaponMode;
	[Tooltip("Не выравнивать ствол на корпус, пока активен spine lean (иначе lean съедается).")]
	[SerializeField, Range(0.01f, 0.5f)] private float m_SkipBodyAlignWhenLeanAbove = 0.05f;

	[Header("Условия прицела")]
	[Tooltip("Only in high ready with a visible target; otherwise AimPitch and the layer go to zero.")]
	[SerializeField] private bool m_RequireReadyAndTarget = true;
	[Tooltip("Учитывать выбранную цель из TargetSelector для боевого прицела.")]
	[SerializeField] private bool m_AimAtVisibleTarget = true;

	[Header("Вертикаль (Animator)")]
	[SerializeField, Min(0f)] private float m_PitchSmoothTime = 0.08f;
	[Tooltip("При активной команде огня увеличить сглаживание AimPitch (меньше дёрганья от коллизий/анимации цели).")]
	[SerializeField] private bool m_SofterAimPitchWhileFiring = true;
	[SerializeField, Min(0f)] private float m_PitchSmoothTimeWhileFiring = 0.2f;
	[Tooltip("Aiming walk: add to DesiredAimPitch before AimPitch = x/90. Negative lowers Aim_Point to cancel walk-clip barrel lift. Zero on idle, pose blend, reload, run/sprint, HipFire.")]
	[SerializeField, Range(-20f, 20f)] private float m_WalkPitchCompensationStandDegrees = -4.5f;
	[SerializeField, Range(-20f, 20f)] private float m_WalkPitchCompensationCrouchDegrees = -8.5f;
	[SerializeField, Min(0f)] private float m_LayerWeightSmoothSeconds = 0.08f;

	[Tooltip("Не наводить по вертикали во время смены стойки (UnitBusyState + StanceTransition).")]
	[SerializeField] private bool m_BlockAimDuringStanceTransition = true;
	[Tooltip("Не вести AimPitch на цель во время перезарядки и передёргивания затвора. Вес слоя Aim_Point_U90-D90 при этом не обнуляется — нужно для клипов перезарядки/затвора на этом слое.")]
	[SerializeField] private bool m_BlockCombatAimDuringReload = true;
	[Tooltip("После конца перезарядки/затвора не включать полноценный aim solver, пока Aim_Point кроссфейдится в pitch-blend.")]
	[SerializeField, Min(0.05f)] private float m_ReloadExitAimSettleSeconds = 0.22f;

	[Header("Aim solver")]
	[Tooltip("Сглаживание desired aim yaw (сек). Те же цифры, что у старой model-correction.")]
	[SerializeField, Min(0f)] private float m_AimYawSmoothTime = 0.04f;
	[Tooltip("Ориентир бюджета остаточного yaw рук. Residual выше — AimQuality < 1, не weapon local.")]
	[SerializeField, Min(0.5f)] private float m_MaxArmAimYawDegrees = 5f;
	[Tooltip("Ориентир бюджета остаточного pitch рук. Residual выше — AimQuality < 1, не weapon local.")]
	[SerializeField, Min(0.5f)] private float m_MaxArmAimPitchDegrees = 5f;

	[Header("Раздельный торс-прицел (спина + U90/D90)")]
	[Tooltip("Aiming: малые углы ведёт процедурная спина, большие — только деревья наклона торса U90/D90.")]
	[SerializeField] private bool m_UseSplitTorsoAim = true;
	[Tooltip("Имя отдельного слоя, куда вынесены только деревья наклона U90/D90 (маска Body+Head).")]
	[SerializeField] private string m_AimTorsoLayerName = "AimPitchTorso";
	[Tooltip("До этого угла вертикаль ведёт процедурная спина.")]
	[SerializeField, Range(5f, 75f)] private float m_SpineAimMaxDegrees = 45f;
	[Tooltip("Доля остаточной ошибки ствола, добавляемая к желаемому углу за кадр.")]
	[SerializeField, Range(0f, 1f)] private float m_AimTrimGain = 0.6f;
	[SerializeField, Min(0f)] private float m_AimTrimPitchMaxDegrees = 10f;
	[SerializeField, Min(0f)] private float m_AimTrimYawMaxDegrees = 6f;
	[SerializeField, Min(0.01f)] private float m_AimTrimSmoothTime = 0.12f;

	[Header("Weapon visual aim (Aiming / HipFire)")]
	[Tooltip("В Aiming и HipFire вести наведение по замеренному стволу (корпус/спина) и ограниченно доворачивать кисть на остаточную ошибку.")]
	[SerializeField] private bool m_ApplyWeaponVisualAim = true;
	[Tooltip("В HipFire использовать тот же measured-путь, как в Aiming. Выключено — только Aiming.")]
	[SerializeField] private bool m_ApplyWeaponVisualAimInHipFire = true;
	[SerializeField] private string m_WeaponVisualChildName = "Visual";
	[SerializeField, Min(0f)] private float m_WeaponVisualAimSmoothTime = 0.05f;
	[Header("Ограниченный остаточный доворот кисти")]
	[Tooltip("Жёсткий лимит остаточной доводки кисти (Hand_R) в градусах; 0 — выключить.")]
	[SerializeField, Range(0f, 12f)] private float m_WristResidualMaxDegrees = 10f;
	[Tooltip("Порог включения остаточной доводки кисти, градусы.")]
	[SerializeField, Min(0f)] private float m_WristResidualMinDegrees = 2f;

	[Header("Лимиты остаточной диагностики (spin-лог)")]
	[Tooltip("Порог spin-лога по горизонту (yaw), в градусах.")]
	[SerializeField, Min(0f)] private float m_WeaponModelYawLimitDegrees = 5f;
	[Tooltip("Максимальный локальный подъём модели оружия вверх (pitch up), в градусах.")]
	[SerializeField, Min(0f)] private float m_WeaponModelPitchUpLimitDegrees = 18f;
	[Tooltip("Максимальный локальный увод модели оружия вниз (pitch down), в градусах.")]
	[SerializeField, Min(0f)] private float m_WeaponModelPitchDownLimitDegrees = 10f;
	[Tooltip("При стрельбе — не ниже этого smooth time для сглаживания desired yaw (гасит мелкие колебания).")]
	[SerializeField] private bool m_SofterWeaponModelCorrectionWhileFiring = true;
	[SerializeField, Min(0f)] private float m_WeaponModelCorrectionSmoothTimeWhileFiring = 0.12f;
	[Tooltip("После остановки шага aim-решения включаются не сразу, а за это время.")]
	[SerializeField, Min(0.05f)] private float m_FireRaiseAimCorrectionEaseSeconds = 0.22f;
	[Tooltip("Логировать в Console состояние body-align (сила бленда, ошибка yaw до/после).")]
	[SerializeField] private bool m_LogReadyBodyAlign;
	[SerializeField, Min(0.05f)] private float m_LogReadyBodyAlignIntervalSeconds = 0.25f;
	[Tooltip("Консоль: START/BLEND/END перехода позы и режим доворота ствола. Выкл. — facing смотри [Facing].")]
	[SerializeField] private bool m_LogPoseAimTransitions;
	[SerializeField, Min(0.05f)] private float m_LogPoseAimTransitionIntervalSeconds = 0.2f;
	[Tooltip("Консоль [ReloadAim]: перезарядка любой позы и несколько секунд после.")]
	[SerializeField] private bool m_LogReloadAimMix;
	[SerializeField, Min(0.05f)] private float m_LogReloadAimIntervalSeconds = 0.12f;
	[SerializeField, Min(0.2f)] private float m_LogReloadAimAfterSeconds = 2.5f;
	[Tooltip("Консоль [HipFireAim]: переход в/из HipFire и перезарядка от бедра. Фильтр: HipFireAim.")]
	[SerializeField] private bool m_LogHipFireAimMix;
	[SerializeField, Min(0.05f)] private float m_LogHipFireAimIntervalSeconds = 0.12f;
	[SerializeField, Min(0.2f)] private float m_LogHipFireAimAfterSeconds = 2.5f;
	[Tooltip("Консоль [WeaponSpin]: desired/residual/aimQuality/saturation. owner=base в Aiming+fire. SPIN-COMPOSE в settled Aiming/HipFire — ошибка ownership. Фильтр: WeaponSpin. Отключено: нужен ещё глобальный master-выключатель (см. свойство LogWeaponSpinMasterEnabled).")]
	[SerializeField] private bool m_LogWeaponSpin = false;
	[SerializeField, Min(0.05f)] private float m_LogWeaponSpinIntervalSeconds = 0.1f;
	[SerializeField, Min(0.2f)] private float m_LogWeaponSpinAfterSeconds = 3f;
	[Tooltip("SPIN, если локальный поворот оружия за кадр больше этого, а кисть повернулась заметно меньше.")]
	[SerializeField, Min(1f)] private float m_WeaponSpinLocalJumpDegrees = 4f;
	[Tooltip("SPIN, если мировой ствол за кадр повернулся больше этого без такого же поворота кисти.")]
	[SerializeField, Min(1f)] private float m_WeaponSpinBarrelJumpDegrees = 10f;
	[Tooltip("TURN, если корень за кадр повернулся больше этого.")]
	[SerializeField, Min(0.5f)] private float m_WeaponSpinRootTurnDegrees = 2.5f;

	[Header("Инспектор (только отображение)")]
	[Tooltip("Сейчас реально активен боевой vertical aim: есть оружие, включён ready, есть видимая цель и стойка не заблокирована переходом.")]
	[SerializeField] private bool m_DebugCombatAimActive;
	[Tooltip("Текущая стойка на Animator: 0 = Standing, 1 = Crouch, 2 = Prone.")]
	[SerializeField] private int m_DebugCurrentStance;
	[Tooltip("Мировая точка, в которую сейчас целится vertical aim.")]
	[SerializeField] private Vector3 m_DebugAimPointWorld;
	[Tooltip("Сырые градусы pitch до сглаживания Animator.")]
	[SerializeField] private float m_DebugRawPitchDegrees;
	[Tooltip("Сырая горизонтальная ошибка (yaw) между Barrel.forward и направлением на цель.")]
	[SerializeField] private float m_DebugWeaponYawErrorDegrees;
	[Tooltip("Сырая вертикальная ошибка (pitch) между Barrel.forward и направлением на цель.")]
	[SerializeField] private float m_DebugWeaponPitchErrorDegrees;
	[Tooltip("Сколько градусов yaw-коррекции сейчас реально приложено к модели оружия.")]
	[SerializeField] private float m_DebugWeaponYawAppliedDegrees;
	[Tooltip("Сколько градусов pitch-коррекции сейчас реально приложено к модели оружия.")]
	[SerializeField] private float m_DebugWeaponPitchAppliedDegrees;
	[Tooltip("Сглаженный desired aim yaw (мир).")]
	[SerializeField] private float m_DebugDesiredAimYawDegrees;
	[Tooltip("Сглаженный desired aim pitch (горизонт/корень юнита, не грудь).")]
	[SerializeField] private float m_DebugDesiredAimPitchDegrees;
	[Tooltip("Остаточный yaw ствол↔цель после root/spine/AimPitch.")]
	[SerializeField] private float m_DebugResidualYawDegrees;
	[Tooltip("Остаточный pitch ствол↔цель после AimPitch.")]
	[SerializeField] private float m_DebugResidualPitchDegrees;
	[SerializeField, Range(0f, 1f)] private float m_DebugAimQuality01 = 1f;
	[SerializeField] private AimSaturation m_DebugAimSaturation;
	[Tooltip("Итоговое сглаженное значение AimPitch, которое уходит в Animator.")]
	[SerializeField] private float m_DebugSmoothedPitch01;
	[Tooltip("WalkPitchCompensation, добавленный к DesiredAimPitch в этом кадре (градусы).")]
	[SerializeField] private float m_DebugWalkPitchCompensationDegrees;
	[Tooltip("Текущий вес активного слоя прицела (стоя или присед).")]
	[SerializeField, Range(0f, 1f)] private float m_DebugAimLayerWeight;
	[Tooltip("Доводка визуала ствола реально применена в этом кадре (Aiming/HipFire).")]
	[SerializeField] private bool m_DebugWeaponVisualAimActive;
	[Tooltip("Угол применённой ограниченной доводки кисти в этом кадре (градусы).")]
	[SerializeField] private float m_DebugWeaponVisualAimAngleDegrees;
	[Tooltip("Натуральная остаточная ошибка ствола до ограниченной доводки кисти (yaw, градусы).")]
	[SerializeField] private float m_DebugNaturalResidualYawDegrees;
	[Tooltip("Натуральная остаточная ошибка ствола до ограниченной доводки кисти (pitch, градусы).")]
	[SerializeField] private float m_DebugNaturalResidualPitchDegrees;

	[Header("Инспектор раздельного торс-прицела")]
	[Tooltip("Pitch от дула/плеча до точки прицела (градусы).")]
	[SerializeField] private float m_DebugWeaponAimPitchDegrees;
	[Tooltip("Pitch, который получает процедурная спина в этом кадре.")]
	[SerializeField] private float m_DebugSpineAimTargetDegrees;
	[Tooltip("Текущая замкнутая коррекция pitch (градусы).")]
	[SerializeField] private float m_DebugAimTrimPitchDegrees;
	[Tooltip("Текущая замкнутая коррекция yaw (градусы).")]
	[SerializeField] private float m_DebugAimTrimYawDegrees;
	[Tooltip("Вход торс-деревьев U90/D90 (-1..1).")]
	[SerializeField, Range(-1f, 1f)] private float m_DebugAimTorsoPitch01;
	[Tooltip("Вес отдельного слоя наклона торса.")]
	[SerializeField, Range(0f, 1f)] private float m_DebugAimTorsoLayerWeight;

	[Header("Отладка лучей")]
	[Tooltip("Scene Gizmos + Game view: куда смотрит ствол оружия (Barrel.forward).")]
	[SerializeField] private bool m_DrawBarrelForwardRay;
	[SerializeField, Min(0.1f)] private float m_BarrelForwardRayLength = 4f;
	[SerializeField] private Color m_BarrelForwardRayColor = new Color(1f, 0.85f, 0f, 0.95f);

	#endregion

	#region Private Fields
	private static readonly int s_AimPitch = Animator.StringToHash(c_ParamAimPitch);
	private static readonly int s_AimTorsoPitch = Animator.StringToHash("AimTorsoPitch");

	private ItemDefinition m_LastEquippedDefinition;
	private Transform m_BarrelTransform;

	private Transform m_LastValidAimPointTarget;
	private Vector3 m_LastValidAimPointWorld;
	private bool m_HasLastValidAimPoint;

	private int m_AimLayerIndex = -1;
	private int m_ObsoleteAimCrouchLayerIndex = -1;
	private int m_AimTorsoLayerIndex = -1;
	private float m_AimTrimPitchDegrees;
	private float m_AimTrimYawDegrees;
	private float m_AimTorsoPitch01;
	private float m_AimTorsoLayerWeight;
	private Transform m_WeaponVisualTransform;
	private Transform m_WeaponAimRoot;
	private Quaternion m_WeaponAimRootAuthoredLocal = Quaternion.identity;
	private Quaternion m_WeaponVisualLocalToRoot = Quaternion.identity;
	private bool m_OffscreenFallbackApplied;
	private Renderer[] m_VisibilityRenderers;
	private bool m_VisibilityResolved;
	private int m_VisibilityFrame = -1;
	private bool m_VisibilityCached;
	private int m_MeasuredRefreshFrame = -1;
	private int m_MeasuredPointFrame = -1;
	private bool m_MeasuredAimActive;
	private Transform m_MeasuredAimTarget;
	private Vector3 m_MeasuredAimPointWorld;
	private bool m_MeasuredAimBodyForward;
	private float m_SmoothedWristAngleDegrees;
	private Quaternion m_WristBaseHandWorld = Quaternion.identity;
	private Quaternion m_WristAppliedWorld = Quaternion.identity;
	private int m_WristAppliedFrame = -1;
	private int m_WristAssistFrame = -1;
	private float m_NaturalResidualYawDegrees;
	private float m_NaturalResidualPitchDegrees;
	private float m_SmoothedPitch01;
	private float m_SmoothedLayerWeight;
	private float m_DesiredAimYawDegrees;
	private float m_DesiredAimPitchDegrees;
	private bool m_HasDesiredAim;
	private float m_ResidualYawDegrees;
	private float m_ResidualPitchDegrees;
	private float m_AimQuality01 = 1f;
	private AimSaturation m_AimSaturation = AimSaturation.None;
	private float m_BodyYawErrorDegrees;
	private float m_SmoothedWeaponYawDegrees;
	private float m_SmoothedWeaponPitchDegrees;
	private float m_WeaponYawVelocity;
	private float m_SmoothedPointAimDegrees;
	private Vector3 m_PointAimAxisWorld = Vector3.up;
	private float m_NextReadyBodyAlignLogTime;
	private float m_ModelAimGate01 = 1f;
	private bool m_WasLocomotionMovingForAim;
	private bool m_HasPoseAimLogBaseline;
	private WeaponPoseState m_LoggedPoseFrom;
	private WeaponPoseState m_LoggedPoseTo;
	private bool m_LoggedPoseBlending;
	private float m_NextPoseAimTransitionLogTime;
	private int m_PoseAimTransitionLogId;
	private bool m_LoggedReloadBusy;
	private float m_ReloadAimLogUntilTime = -1f;
	private float m_NextReloadAimLogTime;
	private int m_ReloadAimLogId;
	private bool m_WasReloadPresentationBusy;
	private float m_HoldWeaponModelAimUntil = -1f;
	private float m_HoldModelAimAfterFireUntil = -1f;
	private Quaternion m_LastAimHandWorld = Quaternion.identity;
	private bool m_HasLastAimHandWorld;
	private int m_LastLeanAimSign;
	private Quaternion m_LastLeanAimLocal = Quaternion.identity;
	private bool m_HasLastLeanAimLocal;
	private bool m_HasHipFirePoseLogBaseline;
	private WeaponPoseState m_HipFireLoggedFrom;
	private WeaponPoseState m_HipFireLoggedTo;
	private bool m_HipFireLoggedBlending;
	private bool m_LoggedHipFireReloadBusy;
	private bool m_HipFireReloadSession;
	private float m_HipFireAimLogUntilTime = -1f;
	private float m_NextHipFireAimLogTime;
	private int m_HipFireAimLogId;
	private bool m_HasWeaponSpinBaseline;
	private WeaponPoseState m_SpinLoggedFrom;
	private WeaponPoseState m_SpinLoggedTo;
	private bool m_SpinLoggedBlending;
	private bool m_SpinLoggedReloadBusy;
	private bool m_SpinLoggedMoving;
	private bool m_SpinLoggedFiring;
	private float m_SpinLogUntilTime = -1f;
	private float m_NextWeaponSpinLogTime;
	private int m_WeaponSpinLogId;
	private float m_SpinLastRootYaw;
	private Quaternion m_SpinLastWeaponLocal = Quaternion.identity;
	private Quaternion m_SpinLastHandWorld = Quaternion.identity;
	private Vector3 m_SpinLastBarrelFwd = Vector3.forward;
	private Vector3 m_SpinLastComposeEuler;
	private float m_SpinLastPitchErr;
	private float m_SpinLastYawErr;
	private bool m_HasSpinLastWeaponLocal;
	private bool m_HasSpinLastHandWorld;
	private bool m_HasSpinLastBarrelFwd;
	private UnitWeaponRecoil m_WeaponRecoil;
	private WeaponVisualRecoilApplicator m_VisualRecoilApplicator;
	private AnimatorHandIk m_HandIk;
	private WeaponGripResolver m_GripResolver;
	private UnitPresentationHub m_PresentationHub;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (m_UnitEquipment == null)
			m_UnitEquipment = GetComponent<UnitEquipment>();
		if (m_TargetSelector == null)
			m_TargetSelector = GetComponent<TargetSelector>();
		if (m_UnitForwardSource == null)
			m_UnitForwardSource = transform;
		if (m_Animator == null)
			m_Animator = GetComponentInChildren<Animator>();
		if (m_ReadyHands == null)
			m_ReadyHands = GetComponent<UnitWeaponReadyHandsLayer>();
		if (m_EquippedWeaponPose == null)
			m_EquippedWeaponPose = GetComponent<UnitEquippedWeaponPose>();
		if (m_EquippedWeaponPose == null)
			m_EquippedWeaponPose = GetComponentInParent<UnitEquippedWeaponPose>();
		if (m_BusyState == null)
			m_BusyState = GetComponent<UnitBusyState>();
		if (m_ReloadController == null)
			m_ReloadController = GetComponent<UnitWeaponReloadController>();
		if (m_ReloadController == null)
			m_ReloadController = GetComponentInParent<UnitWeaponReloadController>();
		if (m_MagazineLoadingController == null)
			m_MagazineLoadingController = GetComponent<UnitMagazineLoadingController>();
		if (m_FireController == null)
			m_FireController = GetComponent<UnitWeaponFireController>();
		if (m_RagdollController == null)
			m_RagdollController = GetComponent<UnitRagdollController>();
		if (m_GrenadeThrowController == null)
			m_GrenadeThrowController = GetComponent<UnitGrenadeThrowController>();
		if (m_RocketLauncherOrder == null)
			m_RocketLauncherOrder = GetComponent<UnitRocketLauncherOrderController>();
		if (m_ClickToMove == null)
			m_ClickToMove = GetComponent<UnitClickToMove>();
		if (m_LocomotionDriver == null)
			m_LocomotionDriver = GetComponent<UnitNavLocomotionDriver>();
		if (m_RtsMember == null)
			m_RtsMember = GetComponent<RtsUnitMember>();
		if (m_SpineLean == null)
			m_SpineLean = GetComponent<UnitSpineLean>();
		if (m_SpineHorizontalAim == null)
			m_SpineHorizontalAim = GetComponent<UnitSpineHorizontalAim>();
		if (m_AnimatorWeaponMode == null)
			m_AnimatorWeaponMode = GetComponent<UnitAnimatorWeaponMode>();

		ResolveAimLayerIndices();
	}

	private void OnEnable()
	{
		if (m_ReloadController == null)
			m_ReloadController = GetComponent<UnitWeaponReloadController>();
		if (m_ReloadController == null)
			m_ReloadController = GetComponentInParent<UnitWeaponReloadController>();

		ResolveAimLayerIndices();
		m_SmoothedPitch01 = 0f;
		m_SmoothedLayerWeight = 0f;
		m_SmoothedWeaponYawDegrees = 0f;
		m_SmoothedWeaponPitchDegrees = 0f;
		m_WeaponYawVelocity = 0f;
		m_SmoothedPointAimDegrees = 0f;
		m_PointAimAxisWorld = Vector3.up;
		m_DesiredAimYawDegrees = 0f;
		m_DesiredAimPitchDegrees = 0f;
		m_HasDesiredAim = false;
		m_ResidualYawDegrees = 0f;
		m_ResidualPitchDegrees = 0f;
		m_AimQuality01 = 1f;
		m_AimSaturation = AimSaturation.None;
		m_AimTrimPitchDegrees = 0f;
		m_AimTrimYawDegrees = 0f;
		m_AimTorsoPitch01 = 0f;
		m_AimTorsoLayerWeight = 0f;
		m_MeasuredAimActive = false;
		m_MeasuredAimTarget = null;
		m_MeasuredAimPointWorld = Vector3.zero;
		m_MeasuredAimBodyForward = false;
		m_SmoothedWristAngleDegrees = 0f;
		m_WristAppliedFrame = -1;
		m_WristAppliedWorld = Quaternion.identity;
		m_WristAssistFrame = -1;
		m_NaturalResidualYawDegrees = 0f;
		m_NaturalResidualPitchDegrees = 0f;
		m_DebugWeaponVisualAimActive = false;
		m_DebugWeaponVisualAimAngleDegrees = 0f;
		m_DebugNaturalResidualYawDegrees = 0f;
		m_DebugNaturalResidualPitchDegrees = 0f;
		RestoreWristAssist();
		m_WeaponVisualTransform = null;
		m_BodyYawErrorDegrees = 0f;
		m_WasReloadPresentationBusy = false;
		m_HoldWeaponModelAimUntil = -1f;
		m_HoldModelAimAfterFireUntil = -1f;
		m_HasLastAimHandWorld = false;
		m_WasLocomotionMovingForAim = false;
		m_ModelAimGate01 = 1f;
		m_LastLeanAimSign = 0;
		m_HasLastLeanAimLocal = false;
		m_HasPoseAimLogBaseline = false;
		m_HasHipFirePoseLogBaseline = false;
		m_LoggedHipFireReloadBusy = false;
		m_HipFireReloadSession = false;
		m_HipFireAimLogUntilTime = -1f;
		m_HasWeaponSpinBaseline = false;
		m_SpinLoggedReloadBusy = false;
		m_SpinLoggedMoving = false;
		m_SpinLoggedFiring = false;
		m_SpinLogUntilTime = -1f;
		m_HasSpinLastWeaponLocal = false;
		m_HasSpinLastHandWorld = false;
		m_HasSpinLastBarrelFwd = false;
		m_BarrelTransform = null;
		m_LastEquippedDefinition = null;
		ClearLastValidAimPoint();
		if (m_Animator != null)
		{
			m_Animator.SetFloat(s_AimPitch, 0f);
			SetAimLayerWeights(0f);
			if (m_AimTorsoLayerIndex >= 0)
			{
				m_Animator.SetFloat(s_AimTorsoPitch, 0f);
				m_Animator.SetLayerWeight(m_AimTorsoLayerIndex, 0f);
			}
		}
	}

	private void OnDisable()
	{
		ClearLastValidAimPoint();
		m_MeasuredAimActive = false;
		m_DebugWeaponVisualAimActive = false;
		if (m_RagdollController == null)
			m_RagdollController = GetComponent<UnitRagdollController>();
		if (IsBlockedByRagdoll())
			ResetAimStateForRagdoll();
		RestoreWeaponVisualAim();
		RestoreWristAssist();
	}

	private void Update()
	{
		PerfDiagCpu.Begin(PerfDiagBucket.WeaponAim);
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
		if (PerformanceIsolation.DisableAnimationIk)
			return;
		m_MeasuredRefreshFrame = -1;
		FadeStationaryAimOverlay();
		if (m_PresentationHub == null)
			m_PresentationHub = UnitPresentationHub.Ensure(gameObject);
		UnitPresentationHub hub = m_PresentationHub;
		// Rocket launcher orders are gameplay-critical and short; do not let a presentation
		// LOD gate leave the launcher at the clip's base pose (weapon not raised/aimed).
		bool rocketOrderNeedsAim = ShouldHoldAimLayerForRocketLauncher();
		if (hub != null && !hub.TryBeginAim() && !rocketOrderNeedsAim)
			return;
		if (IsBlockedByRagdoll())
		{
			ResetAimStateForRagdoll();
			return;
		}
		if (IsCoverPoseSuppressed())
		{
			m_MeasuredAimActive = false;
			ResetAimAnimatorParameters(ShouldHoldAimLayerForAction());
			return;
		}

		try
		{
			TickModelAimGate();
			TickReloadExitAimSettle();

		if (m_Animator != null)
		{
			bool rocketLauncherNeedsAimLayer = ShouldHoldAimLayerForRocketLauncher();
			if (m_UnitEquipment != null || rocketLauncherNeedsAimLayer)
			{
				Transform weaponRoot = m_UnitEquipment != null ? m_UnitEquipment.MainWeaponRoot : null;
				ItemDefinition def = m_UnitEquipment != null ? m_UnitEquipment.EquippedDefinition : null;
				if (rocketLauncherNeedsAimLayer || (weaponRoot != null && def != null))
				{
					if (rocketLauncherNeedsAimLayer || TrySyncWeaponDefinition(weaponRoot, def))
						ApplyAnimatorAimParameters();
				}
				else
					ResetAimAnimatorParameters();
			}
		}

		if (m_UnitEquipment == null || m_UnitForwardSource == null)
			return;

		if (m_UnitEquipment.IsWeaponHeldForBoltCycle)
		{
			m_MeasuredAimActive = false;
			return;
		}

		Transform aimWeaponRoot = m_UnitEquipment.MainWeaponRoot;
		ItemDefinition aimDef = m_UnitEquipment.EquippedDefinition;
		if (aimWeaponRoot == null || aimDef == null)
			return;

		if (!TrySyncWeaponDefinition(aimWeaponRoot, aimDef) || m_BarrelTransform == null)
		{
			m_MeasuredAimActive = false;
			return;
		}

		m_HasLastLeanAimLocal = false;
		m_HasLastAimHandWorld = false;
		ResetWeaponModelCorrectionDebug();

		if (m_DrawBarrelForwardRay)
			Debug.DrawRay(m_BarrelTransform.position, m_BarrelTransform.forward * m_BarrelForwardRayLength, m_BarrelForwardRayColor);
		}
		finally
		{
		}
	}

	/// <summary>
	/// HighReady/LowReady keep the aim overlay only while moving. The presentation hub may
	/// stop evaluating aim at idle, so fade the legacy weight here even when TryBeginAim skips.
	/// Reload/bolt/throw/rocket keep the layer for their authored aim-layer clips.
	/// </summary>
	private void FadeStationaryAimOverlay()
	{
		if (m_Animator == null)
			return;
		if (ShouldHoldAimLayerForAction())
			return;

		// Run/Sprint fast-lock (NotReady) owns the body: the aim layer weight must fade out on every
		// presentation LOD, including VeryFar where TryBeginAim() never opens. Otherwise a unit that
		// enters Run/Sprint from Aiming/HipFire can keep the Aim layer over the run clip.
		bool forceOff = ShouldForceAimLayerOff();
		if (!forceOff)
		{
			if (IsMovingForAimOverlay())
				return;
			if (PoseUsesAimPitch(ResolveAimPointPose()))
				return;
			if (m_EquippedWeaponPose != null && m_EquippedWeaponPose.IsPoseBlendAnimating)
				return;
		}

		if (m_SmoothedLayerWeight <= 0.0001f && m_AimTorsoLayerWeight <= 0.0001f)
			return;

		if (m_AimLayerIndex < 0)
			ResolveAimLayerIndices();

		float step = Time.deltaTime / Mathf.Max(0.0001f, m_LayerWeightSmoothSeconds);
		m_SmoothedLayerWeight = Mathf.MoveTowards(m_SmoothedLayerWeight, 0f, step);
		if (m_SmoothedLayerWeight < 0.0001f)
			m_SmoothedLayerWeight = 0f;
		m_DebugAimLayerWeight = m_SmoothedLayerWeight;
		SetAimLayerWeights(m_SmoothedLayerWeight);

		if (m_AimTorsoLayerIndex >= 0 && m_AimTorsoLayerWeight > 0.0001f)
		{
			m_AimTorsoLayerWeight = Mathf.MoveTowards(m_AimTorsoLayerWeight, 0f, step);
			if (m_AimTorsoLayerWeight < 0.0001f)
				m_AimTorsoLayerWeight = 0f;
			m_DebugAimTorsoLayerWeight = m_AimTorsoLayerWeight;
			m_Animator.SetLayerWeight(m_AimTorsoLayerIndex, m_AimTorsoLayerWeight);
		}
	}

	private bool ShouldForceAimLayerOff()
	{
		if (m_ReadyHands != null &&
		    (m_ReadyHands.IsFastMoveReadyLocked || IsRunOrSprintMoveNow()))
			return true;
		return ResolveAimPointPose() == WeaponPoseState.NotReady;
	}

	private bool ShouldHoldAimLayerForAction()
	{
		if (m_ReloadController != null && m_ReloadController.IsReloadBusy)
			return true;
		if (m_GrenadeThrowController != null && m_GrenadeThrowController.IsThrowAnimPlaying)
			return true;
		return ShouldHoldAimLayerForRocketLauncher();
	}

	private void LateUpdate()
	{
		PerfDiagCpu.Begin(PerfDiagBucket.WeaponAim);
		try
		{
			LateUpdateUnguarded();
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	private void LateUpdateUnguarded()
	{
		if (PerformanceIsolation.DisableAnimationIk)
			return;
		if (IsBlockedByRagdoll())
		{
			ResetAimStateForRagdoll();
			return;
		}
		if (IsCoverPoseSuppressed())
		{
			ClearMeasuredAimState();
			RestoreOffscreenFallback();
			RestoreWristAssist();
			return;
		}
		try
		{
			RefreshMeasuredAimState();
			TickNaturalResidualForTrim();
			UpdateAimTrim();
			if (ShouldUseOffscreenFallback())
			{
				ApplyOffscreenFallback();
				RestoreWristAssist();
			}
			else
			{
				RestoreOffscreenFallback();
				ApplyWristResidualAssist(false);
			}
			TickAimResidualAfterBody();

			if (m_SpineLean == null)
				m_SpineLean = GetComponent<UnitSpineLean>();
			m_SpineLean?.TickDiagnosticsAfterAim();

			if (m_DrawBarrelForwardRay && m_BarrelTransform != null)
				Debug.DrawRay(m_BarrelTransform.position, m_BarrelTransform.forward * m_BarrelForwardRayLength, m_BarrelForwardRayColor);
		}
		finally
		{
			TickWeaponSpinLog();
		}
	}

	public float DesiredAimYawDegrees => m_DesiredAimYawDegrees;
	public float DesiredAimPitchDegrees => m_DesiredAimPitchDegrees;
	public float ResidualYawDegrees => m_ResidualYawDegrees;
	public float ResidualPitchDegrees => m_ResidualPitchDegrees;
	public float NaturalResidualYawDegrees => m_NaturalResidualYawDegrees;
	public float NaturalResidualPitchDegrees => m_NaturalResidualPitchDegrees;
	public float AimQuality01 => m_AimQuality01;
	public AimSaturation CurrentAimSaturation => m_AimSaturation;
	public float WalkPitchCompensationDegrees => m_DebugWalkPitchCompensationDegrees;
	public float AimTorsoPitch01 => m_AimTorsoPitch01;
	public float AimTorsoLayerWeight => m_AimTorsoLayerWeight;
	public float SpineAimTargetDegrees => m_DebugSpineAimTargetDegrees;
	public float AimTrimPitchDegrees => m_AimTrimPitchDegrees;
	public float AimTrimYawDegrees => m_AimTrimYawDegrees;
	public float WeaponAimPitchDegrees => m_DebugWeaponAimPitchDegrees;
	public bool DebugWeaponVisualAimActive => m_DebugWeaponVisualAimActive;
	public float DebugWeaponVisualAimAngleDegrees => m_DebugWeaponVisualAimAngleDegrees;

	/// <summary>#14B.7: yaw smooth after ArmFatigue. Not a new turn solver.</summary>
	public float SampleAimYawSmoothTime()
	{
		return Mathf.Max(
			0.0001f,
			m_AimYawSmoothTime * ArmFatigueBinding.EffectsOrNeutral(this).TurnTimeMultiplier);
	}

	public bool LogWeaponSpin
	{
		get => m_LogWeaponSpin;
		set => m_LogWeaponSpin = value;
	}

	/// <summary>
	/// Глобальный master-выключатель консоли [WeaponSpin] для всех юнитов.
	/// По умолчанию false — логи выключены (калибровка отдачи завершена, консоль занята [HeadSweep]).
	/// Лог печатается только при (m_LogWeaponSpin &amp;&amp; LogWeaponSpinMasterEnabled).
	/// Включить для разовой диагностики: UnitWeaponAiming.LogWeaponSpinMasterEnabled = true;
	/// </summary>
	public static bool LogWeaponSpinMasterEnabled { get; set; }

	/// <summary>
	/// Bore after visual recoil overlay. Call after WaitForEndOfFrame so applicator 200 has run.
	/// </summary>
	public void MeasureVisualBarrel(
		out float barrelPitchDegrees,
		out float yawErrorDegrees,
		out float residualPitchDegrees)
	{
		MeasureBarrelPitchAndTargetError(out barrelPitchDegrees, out yawErrorDegrees, out residualPitchDegrees);
	}

	/// <summary>One-line weapon-aim snapshot for <see cref="UnitFacingDebugLog"/>.</summary>
	public string FormatFacingDebugLine()
	{
		return $"weapon corr=authored " +
		       $"combatAim={(m_DebugCombatAimActive ? 1 : 0)} fireBlend={GetFireCapableAimBlend01():F2} " +
		       $"desiredYaw={m_DesiredAimYawDegrees:F1}° desiredPitch={m_DesiredAimPitchDegrees:F1}° " +
		       $"residualYaw={m_ResidualYawDegrees:F1}° residualPitch={m_ResidualPitchDegrees:F1}° " +
		       $"aimQuality={m_AimQuality01:F2} sat={m_AimSaturation} " +
		       $"yawErr={m_DebugWeaponYawErrorDegrees:F1}° appliedYaw={m_DebugWeaponYawAppliedDegrees:F1}° " +
		       $"pitchErr={m_DebugWeaponPitchErrorDegrees:F1}° appliedPitch={m_DebugWeaponPitchAppliedDegrees:F1}°";
	}

	private void OnDrawGizmos()
	{
		if (!m_DrawBarrelForwardRay || !TryGetBarrelGizmoRay(out Vector3 origin, out Vector3 direction))
			return;

		GizmoDirectionDrawUtility.DrawArrow(origin, direction, m_BarrelForwardRayLength, m_BarrelForwardRayColor, 0.1f);
	}
	#endregion

	#region Private Methods
	private bool TryGetBarrelGizmoRay(out Vector3 _origin, out Vector3 _direction)
	{
		_origin = Vector3.zero;
		_direction = Vector3.forward;

		if (m_UnitEquipment == null)
			m_UnitEquipment = GetComponent<UnitEquipment>();

		Transform weaponRoot = m_UnitEquipment != null ? m_UnitEquipment.MainWeaponRoot : null;
		if (weaponRoot == null)
			return false;

		Transform barrel = m_BarrelTransform;
		if (barrel == null)
		{
			EquippedWeapon equippedWeapon = m_UnitEquipment.EquippedWeapon;
			barrel = equippedWeapon != null ? equippedWeapon.BarrelTransform : weaponRoot;
		}

		if (barrel == null)
			return false;

		_origin = barrel.position;
		_direction = barrel.forward;
		return _direction.sqrMagnitude > 1e-8f;
	}

	private bool IsBlockedByRagdoll()
	{
		return m_RagdollController != null && m_RagdollController.ShouldBlockWeaponPoseScripts;
	}

	private bool IsCoverPoseSuppressed()
	{
		if (m_EquippedWeaponPose == null)
			m_EquippedWeaponPose = GetComponent<UnitEquippedWeaponPose>();
		return m_EquippedWeaponPose != null &&
		       (m_EquippedWeaponPose.IsCoverHidden || m_EquippedWeaponPose.IsCoverOverhead);
	}

	private void ResetAimStateForRagdoll()
	{
		ClearMeasuredAimState();
		if (!m_SpineHorizontalAimResolved)
		{
			if (m_SpineHorizontalAim == null)
				m_SpineHorizontalAim = GetComponent<UnitSpineHorizontalAim>();
			m_SpineHorizontalAimResolved = true;
		}
		m_SpineHorizontalAim?.SetCombatAimPitch(0f, false, 0f);
		m_AimTrimPitchDegrees = 0f;
		m_AimTrimYawDegrees = 0f;
		m_DesiredAimYawDegrees = 0f;
		m_DesiredAimPitchDegrees = 0f;
		m_HasDesiredAim = false;
		m_ResidualYawDegrees = 0f;
		m_ResidualPitchDegrees = 0f;
		m_BodyYawErrorDegrees = 0f;
		m_NaturalResidualYawDegrees = 0f;
		m_NaturalResidualPitchDegrees = 0f;
		m_SmoothedLayerWeight = 0f;
		m_SmoothedPitch01 = 0f;
		m_AimTorsoPitch01 = 0f;
		m_AimTorsoLayerWeight = 0f;
		m_DebugWeaponVisualAimActive = false;
		RestoreOffscreenFallback();
		RestoreWristAssist();
	}

	/// <summary>
	/// Гранатомёт держит клипы aim/fire/reload на Aim_Point_U90-D90 — слой не должен гаситься боевым прицелом.
	/// </summary>
	private bool ShouldHoldAimLayerForRocketLauncher()
	{
		if (m_RocketLauncherOrder == null)
			m_RocketLauncherOrder = GetComponent<UnitRocketLauncherOrderController>();
		return m_RocketLauncherOrder != null && m_RocketLauncherOrder.ShouldHoldAimLayerVisible;
	}

	private bool TryResolveAimPitchOrigin(out Vector3 _origin)
	{
		_origin = Vector3.zero;

		if (m_RocketLauncherOrder == null)
			m_RocketLauncherOrder = GetComponent<UnitRocketLauncherOrderController>();

		if (m_RocketLauncherOrder != null &&
		    m_RocketLauncherOrder.ShouldHoldAimLayerVisible &&
		    m_RocketLauncherOrder.TryGetAimPitchOrigin(out _origin, out _))
			return true;

		if (TryGetBodyAimFrame(out _, out _origin))
			return true;

		return false;
	}

	private bool TryGetBodyAimFrame(out Transform _frame, out Vector3 _origin)
	{
		_frame = null;
		_origin = Vector3.zero;

		if (m_Animator != null)
		{
			// Weapon aim pivot: right shoulder, not the head. The head stays a sensor.
			Transform shoulder = m_Animator.GetBoneTransform(HumanBodyBones.RightShoulder);
			if (shoulder == null)
				shoulder = m_Animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
			Transform chest = m_Animator.GetBoneTransform(HumanBodyBones.Chest);
			if (chest == null)
				chest = m_Animator.GetBoneTransform(HumanBodyBones.Spine);

			if (shoulder != null)
			{
				_origin = shoulder.position;
				_frame = chest != null ? chest : shoulder;
				return true;
			}

			if (chest != null)
			{
				_origin = chest.position;
				_frame = chest;
				return true;
			}
		}

		if (m_UnitForwardSource != null)
		{
			_frame = m_UnitForwardSource;
			_origin = m_UnitForwardSource.position + Vector3.up * 1.4f;
			return true;
		}

		_frame = transform;
		_origin = transform.position + Vector3.up * 1.4f;
		return true;
	}

	private void TickDesiredAim(Vector3 _aimPointWorld, Vector3 _origin, bool _firing)
	{
		Vector3 dir = _aimPointWorld - _origin;
		if (dir.sqrMagnitude < 1e-6f)
			return;

		// Origin = right shoulder (weapon aim pivot), pitch frame = unit root.
		// The head is only the vision sensor; it must not drive the weapon pitch.
		Transform pitchFrame = m_UnitForwardSource != null ? m_UnitForwardSource : transform;
		Vector3 local = pitchFrame.InverseTransformDirection(dir);
		float localHoriz = Mathf.Sqrt(local.x * local.x + local.z * local.z);
		float rawPitch = Mathf.Atan2(local.y, Mathf.Max(1e-6f, localHoriz)) * Mathf.Rad2Deg;
		bool rocketAim = m_RocketLauncherOrder != null && m_RocketLauncherOrder.ShouldHoldAimLayerVisible;
		if (rocketAim)
		{
			float worldHoriz = Mathf.Sqrt(dir.x * dir.x + dir.z * dir.z);
			rawPitch = Mathf.Atan2(dir.y, Mathf.Max(1e-6f, worldHoriz)) * Mathf.Rad2Deg;
		}

		rawPitch = Mathf.Clamp(rawPitch, -c_PitchDegreesMax, c_PitchDegreesMax);

		Vector3 xz = dir;
		xz.y = 0f;
		float rawYaw = xz.sqrMagnitude > 1e-6f
			? Mathf.Atan2(xz.x, xz.z) * Mathf.Rad2Deg
			: m_DesiredAimYawDegrees;

		float yawSmooth = Mathf.Max(
			0.0001f,
			m_AimYawSmoothTime * ArmFatigueBinding.EffectsOrNeutral(this).TurnTimeMultiplier);
		float pitchSmooth = Mathf.Max(0.0001f, m_PitchSmoothTime);
		if (_firing)
		{
			yawSmooth = Mathf.Max(yawSmooth, m_WeaponModelCorrectionSmoothTimeWhileFiring);
			if (m_SofterAimPitchWhileFiring)
				pitchSmooth = Mathf.Max(pitchSmooth, m_PitchSmoothTimeWhileFiring);
		}

		if (!m_HasDesiredAim)
		{
			m_DesiredAimYawDegrees = rawYaw;
			m_DesiredAimPitchDegrees = rawPitch;
			m_HasDesiredAim = true;
		}
		else
		{
			m_DesiredAimYawDegrees = SmoothExpAngle(m_DesiredAimYawDegrees, rawYaw, yawSmooth);
			m_DesiredAimPitchDegrees = SmoothExp(m_DesiredAimPitchDegrees, rawPitch, pitchSmooth);
		}

		m_DebugRawPitchDegrees = rawPitch;
		m_DebugDesiredAimYawDegrees = m_DesiredAimYawDegrees;
		m_DebugDesiredAimPitchDegrees = m_DesiredAimPitchDegrees;
	}

	private void TickDesiredAimIdle(float _pitchSmooth)
	{
		m_DesiredAimPitchDegrees = SmoothExp(m_DesiredAimPitchDegrees, 0f, Mathf.Max(0.0001f, _pitchSmooth));
		m_DebugDesiredAimPitchDegrees = m_DesiredAimPitchDegrees;
		m_DebugRawPitchDegrees = 0f;
		m_DebugAimPointWorld = Vector3.zero;
	}

	/// <summary>
	/// Естественная ошибка ствола до ограниченного доворота кисти. Она ведёт замкнутый trim
	/// и не маскируется визуальной поправкой (в отличие от Residual после доводки).
	/// </summary>
	private void TickNaturalResidualForTrim()
	{
		m_NaturalResidualYawDegrees = 0f;
		m_NaturalResidualPitchDegrees = 0f;

		bool hasTarget = m_TargetSelector != null &&
		                 m_TargetSelector.SelectedTarget != null &&
		                 m_AimAtVisibleTarget;
		if (!hasTarget || m_BarrelTransform == null ||
		    !TryGetAimPointWorld(m_TargetSelector.SelectedTarget, out Vector3 aimPoint))
		{
			m_DebugNaturalResidualYawDegrees = 0f;
			m_DebugNaturalResidualPitchDegrees = 0f;
			return;
		}

		Vector3 barrelFwd = GetAimBarrelForward();
		Vector3 toTarget = aimPoint - m_BarrelTransform.position;
		if (toTarget.sqrMagnitude < 1e-6f || barrelFwd.sqrMagnitude < 1e-6f)
		{
			m_DebugNaturalResidualYawDegrees = 0f;
			m_DebugNaturalResidualPitchDegrees = 0f;
			return;
		}

		Vector3 barrelXZ = barrelFwd;
		barrelXZ.y = 0f;
		Vector3 toTargetXZ = toTarget;
		toTargetXZ.y = 0f;
		if (barrelXZ.sqrMagnitude > 1e-6f && toTargetXZ.sqrMagnitude > 1e-6f)
			m_NaturalResidualYawDegrees = Vector3.SignedAngle(barrelXZ.normalized, toTargetXZ.normalized, Vector3.up);

		float barrelHoriz = Mathf.Sqrt(barrelFwd.x * barrelFwd.x + barrelFwd.z * barrelFwd.z);
		float barrelPitch = Mathf.Atan2(barrelFwd.y, Mathf.Max(1e-6f, barrelHoriz)) * Mathf.Rad2Deg;
		float targetHoriz = Mathf.Sqrt(toTarget.x * toTarget.x + toTarget.z * toTarget.z);
		float targetPitch = Mathf.Atan2(toTarget.y, Mathf.Max(1e-6f, targetHoriz)) * Mathf.Rad2Deg;
		m_NaturalResidualPitchDegrees = barrelPitch - targetPitch;

		m_DebugNaturalResidualYawDegrees = m_NaturalResidualYawDegrees;
		m_DebugNaturalResidualPitchDegrees = m_NaturalResidualPitchDegrees;
	}

	private void TickAimResidualAfterBody()
	{
		m_ResidualYawDegrees = 0f;
		m_ResidualPitchDegrees = 0f;
		m_BodyYawErrorDegrees = 0f;
		m_AimQuality01 = 1f;
		m_AimSaturation = AimSaturation.None;

		bool hasTarget = m_TargetSelector != null &&
		                 m_TargetSelector.SelectedTarget != null &&
		                 m_AimAtVisibleTarget;
		if (!hasTarget || m_BarrelTransform == null ||
		    !TryGetAimPointWorld(m_TargetSelector.SelectedTarget, out Vector3 aimPoint))
		{
			PublishAimSolverDebug();
			return;
		}

		Vector3 barrelFwd = GetAimBarrelForward();
		Vector3 toTarget = aimPoint - m_BarrelTransform.position;
		if (toTarget.sqrMagnitude < 1e-6f || barrelFwd.sqrMagnitude < 1e-6f)
		{
			PublishAimSolverDebug();
			return;
		}

		Vector3 barrelXZ = barrelFwd;
		barrelXZ.y = 0f;
		Vector3 toTargetXZ = toTarget;
		toTargetXZ.y = 0f;
		if (barrelXZ.sqrMagnitude > 1e-6f && toTargetXZ.sqrMagnitude > 1e-6f)
			m_ResidualYawDegrees = Vector3.SignedAngle(barrelXZ.normalized, toTargetXZ.normalized, Vector3.up);

		Transform body = m_UnitForwardSource != null ? m_UnitForwardSource : transform;
		Vector3 bodyXZ = body.forward;
		bodyXZ.y = 0f;
		if (bodyXZ.sqrMagnitude > 1e-6f && toTargetXZ.sqrMagnitude > 1e-6f)
			m_BodyYawErrorDegrees = Vector3.SignedAngle(bodyXZ.normalized, toTargetXZ.normalized, Vector3.up);

		float barrelHoriz = Mathf.Sqrt(barrelFwd.x * barrelFwd.x + barrelFwd.z * barrelFwd.z);
		float barrelPitch = Mathf.Atan2(barrelFwd.y, Mathf.Max(1e-6f, barrelHoriz)) * Mathf.Rad2Deg;
		float targetHoriz = Mathf.Sqrt(toTarget.x * toTarget.x + toTarget.z * toTarget.z);
		float targetPitch = Mathf.Atan2(toTarget.y, Mathf.Max(1e-6f, targetHoriz)) * Mathf.Rad2Deg;
		m_ResidualPitchDegrees = barrelPitch - targetPitch;

		float yawBudget = Mathf.Max(0.5f, m_MaxArmAimYawDegrees);
		float pitchBudget = Mathf.Max(0.5f, m_MaxArmAimPitchDegrees);
		float yaw01 = Mathf.Clamp01(Mathf.Abs(m_ResidualYawDegrees) / yawBudget);
		float pitch01 = Mathf.Clamp01(Mathf.Abs(m_ResidualPitchDegrees) / pitchBudget);
		m_AimQuality01 = 1f - Mathf.Max(yaw01, pitch01);

		if (m_SpineHorizontalAim == null)
			m_SpineHorizontalAim = GetComponent<UnitSpineHorizontalAim>();

		if (m_SpineHorizontalAim != null && m_SpineHorizontalAim.WantsRootRecenter)
			m_AimSaturation = AimSaturation.BodyRecenterRequired;
		else if (m_SpineHorizontalAim != null && m_SpineHorizontalAim.IsSaturated)
			m_AimSaturation = AimSaturation.Spine;
		else if (Mathf.Abs(m_ResidualYawDegrees) > yawBudget)
			m_AimSaturation = AimSaturation.ArmYaw;
		else if (Mathf.Abs(m_ResidualPitchDegrees) > pitchBudget)
			m_AimSaturation = AimSaturation.ArmPitch;
		else
			m_AimSaturation = AimSaturation.None;

		PublishAimSolverDebug();
	}

	private void PublishAimSolverDebug()
	{
		m_DebugResidualYawDegrees = m_ResidualYawDegrees;
		m_DebugResidualPitchDegrees = m_ResidualPitchDegrees;
		m_DebugAimQuality01 = m_AimQuality01;
		m_DebugAimSaturation = m_AimSaturation;
	}

	/// <summary>
	/// Closed-loop trim on the desired aim angle. Pitch lowers an over-elevated barrel,
	/// yaw adds toward the target. Uses the pre-recoil barrel residual.
	/// </summary>
	private void UpdateAimTrim()
	{
		float smooth = Mathf.Max(0.01f, m_AimTrimSmoothTime);
		float pitchTarget = Mathf.Clamp(
			-m_NaturalResidualPitchDegrees * m_AimTrimGain,
			-m_AimTrimPitchMaxDegrees,
			m_AimTrimPitchMaxDegrees);
		float yawTarget = Mathf.Clamp(
			m_NaturalResidualYawDegrees * m_AimTrimGain,
			-m_AimTrimYawMaxDegrees,
			m_AimTrimYawMaxDegrees);
		m_AimTrimPitchDegrees = SmoothExp(m_AimTrimPitchDegrees, pitchTarget, smooth);
		m_AimTrimYawDegrees = SmoothExp(m_AimTrimYawDegrees, yawTarget, smooth);
	}

	/// <summary>
	/// Vertical aim solver blend: 0 in HighReady/LowReady/NotReady, 1 in HipFire/Aiming.
	/// The upper-body aim layer is gated separately by <see cref="PoseUsesAimLayerNow"/>.
	/// </summary>
	private float GetFireCapableAimBlend01()
	{
		if (m_EquippedWeaponPose != null)
			return Mathf.Clamp01(m_EquippedWeaponPose.FireCapableBlend01);

		return m_ReadyHands != null && m_ReadyHands.IsWeaponEquippedAndReady() ? 1f : 0f;
	}

	private void TickModelAimGate()
	{
		// After stop: ease how complete aiming animation/quality may be. Does not rotate weapon local.
		if (IsLocomotionMovingNow())
		{
			if (ShouldKeepCombatWalkBodyAim())
			{
				m_ModelAimGate01 = 1f;
				return;
			}

			m_ModelAimGate01 = 0f;
			m_WasLocomotionMovingForAim = true;
			m_HasLastAimHandWorld = false;
			m_HoldModelAimAfterFireUntil = -1f;
			return;
		}

		if (!m_WasLocomotionMovingForAim)
		{
			m_ModelAimGate01 = 1f;
			return;
		}

		float ease = Mathf.Max(0.05f, m_FireRaiseAimCorrectionEaseSeconds);
		m_ModelAimGate01 = Mathf.MoveTowards(m_ModelAimGate01, 1f, Time.deltaTime / ease);
		if (m_ModelAimGate01 >= 0.999f)
		{
			m_ModelAimGate01 = 1f;
			m_WasLocomotionMovingForAim = false;
		}
	}

	private bool IsLocomotionMovingNow()
	{
		if (m_Animator != null && m_Animator.GetFloat(s_NavSpeed) >= c_MoveNavSpeedAnimatorThreshold)
			return true;
		if (IsRunOrSprintMoveNow())
			return true;
		return false;
	}

	/// <summary>
	/// Fixed Aim_Point offset for Aiming walk clips. Not a closed loop on residual.
	/// Pose weight lerps with overlay poses; stance offset lerps with grip StanceBlend01
	/// so crouch xfade does not snap stand −4.5 → crouch −6.5 while arms are still blending.
	/// </summary>
	private float ResolveWalkPitchCompensationDegrees()
	{
		if (IsRunOrSprintMoveNow() || !IsLocomotionMovingNow())
			return 0f;
		if (m_ReloadController != null && m_ReloadController.IsReloadBusy)
			return 0f;
		if (m_GrenadeThrowController != null && m_GrenadeThrowController.IsThrowAnimPlaying)
			return 0f;
		if (m_MagazineLoadingController != null && m_MagazineLoadingController.IsLoadingMagazine)
			return 0f;
		if (m_BlockAimDuringStanceTransition && m_BusyState != null && m_BusyState.IsBusy &&
		    (m_BusyState.Reasons & UnitBusyState.BusyReason.StanceTransition) != 0)
			return 0f;

		float poseWeight = ResolveWalkCompensationPoseWeight();
		if (poseWeight <= 0.001f)
			return 0f;

		return poseWeight * ResolveWalkCompensationStanceDegrees();
	}

	private float ResolveWalkCompensationPoseWeight()
	{
		if (m_EquippedWeaponPose == null)
		{
			WeaponPoseState pose = m_ReadyHands != null
				? m_ReadyHands.EffectivePoseState
				: WeaponPoseState.LowReady;
			return PoseUsesAimPitch(pose) ? 1f : 0f;
		}

		float from = PoseUsesAimPitch(m_EquippedWeaponPose.CurrentPose) ? 1f : 0f;
		float to = PoseUsesAimPitch(m_EquippedWeaponPose.TargetPose) ? 1f : 0f;
		if (!m_EquippedWeaponPose.IsPoseBlendAnimating)
			return to;

		return Mathf.Lerp(from, to, m_EquippedWeaponPose.PoseBlend01);
	}

	private float ResolveWalkCompensationStanceDegrees()
	{
		if (m_Animator != null && m_Animator.GetInteger(s_Stance) == (int)LocomotionStance.Prone)
			return 0f;

		if (m_GripResolver == null)
			m_GripResolver = GetComponent<WeaponGripResolver>();
		if (m_GripResolver != null)
		{
			WeaponHoldContext hold = m_GripResolver.HoldContext;
			float from = CompensationForWeaponStance(hold.StanceFrom);
			float to = CompensationForWeaponStance(hold.StanceTo);
			if (!hold.IsStanceBlending)
				return to;
			return Mathf.Lerp(from, to, hold.StanceBlend01);
		}

		int stance = m_Animator != null ? m_Animator.GetInteger(s_Stance) : 0;
		if (stance == (int)LocomotionStance.Crouch)
			return m_WalkPitchCompensationCrouchDegrees;
		return m_WalkPitchCompensationStandDegrees;
	}

	private float CompensationForWeaponStance(WeaponStance _stance)
	{
		if (_stance == WeaponStance.Crouching)
			return m_WalkPitchCompensationCrouchDegrees;
		if (_stance == WeaponStance.Standing)
			return m_WalkPitchCompensationStandDegrees;
		return 0f;
	}

	private bool IsRunOrSprintMoveNow()
	{
		if (m_ClickToMove != null && m_ClickToMove.isActiveAndEnabled &&
		    (m_ClickToMove.IsRunMoveMode || m_ClickToMove.IsSprintMoveMode))
			return true;
		if (m_LocomotionDriver != null && m_LocomotionDriver.isActiveAndEnabled &&
		    (m_LocomotionDriver.IsRunMoveMode || m_LocomotionDriver.IsSprintMoveMode))
			return true;
		return false;
	}

	/// <summary>
	/// Movement source for the movement-only HighReady/LowReady overlay. Nav animator speed
	/// settles too slowly after HardStop; use the driver's presentation state when available.
	/// </summary>
	private bool IsMovingForAimOverlay()
	{
		if (m_LocomotionDriver != null && m_LocomotionDriver.isActiveAndEnabled)
			return m_LocomotionDriver.IsMovingForPresentation;
		if (m_ClickToMove != null && m_ClickToMove.isActiveAndEnabled)
			return m_ClickToMove.HasMoveIntent || IsLocomotionMovingNow();
		return IsLocomotionMovingNow();
	}

	/// <summary>
	/// HipFire / Aiming walk keeps bodyAim (root barrel facing). Run/sprint still zeroes the gate.
	/// Does not write weapon local.
	/// </summary>
	private bool ShouldKeepCombatWalkBodyAim()
	{
		if (IsRunOrSprintMoveNow())
			return false;
		if (GetHipFirePoseWeight() >= 0.999f)
			return true;
		WeaponPoseState pose = m_ReadyHands != null
			? m_ReadyHands.EffectivePoseState
			: WeaponPoseState.LowReady;
		return pose.IsArmedCombatPose();
	}

	private bool IsMoveHoldAimMix()
	{
		if (ShouldKeepCombatWalkBodyAim())
			return false;
		return IsLocomotionMovingNow() || m_WasLocomotionMovingForAim;
	}

	/// <summary>
	/// 1 = HipFire (authored hip slot, no local barrel twist).
	/// 0 = not HipFire.
	/// </summary>
	private float GetHipFirePoseWeight()
	{
		if (m_EquippedWeaponPose == null)
		{
			return m_ReadyHands != null && m_ReadyHands.EffectivePoseState.IsHipFireHold()
				? 1f
				: 0f;
		}

		float from = m_EquippedWeaponPose.CurrentPose.IsHipFireHold() ? 1f : 0f;
		float to = m_EquippedWeaponPose.TargetPose.IsHipFireHold() ? 1f : 0f;
		if (!m_EquippedWeaponPose.IsPoseBlendAnimating)
			return to;

		return Mathf.Lerp(from, to, m_EquippedWeaponPose.PoseBlend01);
	}

	/// <summary>All armed combat poses use the upper-body aim overlay (Aim_Point_U90-D90).</summary>
	private static bool PoseUsesAimLayer(WeaponPoseState _pose) =>
		_pose.IsArmedCombatPose();

	/// <summary>Vertical aim solver: Aiming and HipFire. HighReady/LowReady keep AimPitch at 0.</summary>
	private static bool PoseUsesAimPitch(WeaponPoseState _pose) =>
		_pose == WeaponPoseState.Aiming || _pose == WeaponPoseState.HipFire;

	/// <summary>
	/// HighReady/LowReady hold the overlay only while moving: at idle the root-facing gate
	/// expects the pose-specific barrel offset, and the aim body overlay would keep re-applying it.
	/// HighReady additionally needs an aim point; without one the route/arrow facing must keep
	/// the authored barrel offset. Aiming/HipFire keep the overlay in both idle and movement.
	/// </summary>
	private bool PoseUsesAimLayerNow(WeaponPoseState _pose)
	{
		if (!PoseUsesAimLayer(_pose))
			return false;
		if (PoseUsesAimPitch(_pose))
			return true;
		if (_pose == WeaponPoseState.HighReady &&
		    (m_TargetSelector == null || !m_TargetSelector.HasSelectedAimPoint))
			return false;
		return IsMovingForAimOverlay();
	}

	private WeaponPoseState ResolveAimPointPose()
	{
		if (m_EquippedWeaponPose != null)
			return m_EquippedWeaponPose.TargetPose;
		if (m_ReadyHands != null)
			return m_ReadyHands.EffectivePoseState;
		return WeaponPoseState.LowReady;
	}

	private float ResolveAimPointLayerWeight()
	{
		if (m_EquippedWeaponPose == null || !m_EquippedWeaponPose.IsPoseBlendAnimating)
			return 1f;

		bool fromWants = PoseUsesAimLayerNow(m_EquippedWeaponPose.CurrentPose);
		bool toWants = PoseUsesAimLayerNow(m_EquippedWeaponPose.TargetPose);
		return Mathf.Lerp(fromWants ? 1f : 0f, toWants ? 1f : 0f, m_EquippedWeaponPose.PoseBlend01);
	}

	private bool IsAimBlockedByStanceOrReload()
	{
		if (m_BlockAimDuringStanceTransition && m_BusyState != null && m_BusyState.IsBusy &&
		    (m_BusyState.Reasons & UnitBusyState.BusyReason.StanceTransition) != 0)
			return true;

		if (m_BlockCombatAimDuringReload &&
		    m_ReloadController != null &&
		    m_ReloadController.IsReloadBusy)
			return true;

		return false;
	}

	private Vector3 GetBodyForwardXZ()
	{
		Transform forwardSource = m_UnitForwardSource != null ? m_UnitForwardSource : transform;
		return ProjectOnHorizontalPlane(forwardSource.forward);
	}

	private static Vector3 ProjectOnHorizontalPlane(Vector3 _vector)
	{
		Vector3 projected = _vector;
		projected.y = 0f;
		if (projected.sqrMagnitude < 1e-6f)
			return Vector3.zero;

		return projected.normalized;
	}

	private void TickReloadAimMixLog()
	{
		if (!m_LogReloadAimMix)
			return;

		bool reloadBusy = m_ReloadController != null && m_ReloadController.IsReloadBusy;
		bool boltHeld = m_UnitEquipment != null && m_UnitEquipment.IsWeaponHeldForBoltCycle;
		bool magLoad = m_MagazineLoadingController != null && m_MagazineLoadingController.IsLoadingMagazine;
		bool busy = reloadBusy || boltHeld || magLoad;
		string edge = null;
		if (busy && !m_LoggedReloadBusy)
		{
			m_ReloadAimLogId++;
			m_ReloadAimLogUntilTime = float.PositiveInfinity;
			edge = "START";
		}
		else if (!busy && m_LoggedReloadBusy)
		{
			m_ReloadAimLogUntilTime = Time.unscaledTime + Mathf.Max(0.2f, m_LogReloadAimAfterSeconds);
			edge = "END";
		}

		m_LoggedReloadBusy = busy;
		if (!busy && Time.unscaledTime > m_ReloadAimLogUntilTime)
			return;

		if (edge == null && Time.unscaledTime < m_NextReloadAimLogTime)
			return;

		m_NextReloadAimLogTime = Time.unscaledTime + Mathf.Max(0.05f, m_LogReloadAimIntervalSeconds);
		LogAimMixSnapshot("ReloadAim", m_ReloadAimLogId, edge ?? (busy ? "RELOAD" : "AFTER"));
	}

	private void TickHipFireAimMixLog()
	{
		if (!m_LogHipFireAimMix)
			return;

		WeaponPoseState poseFrom = m_EquippedWeaponPose != null
			? m_EquippedWeaponPose.CurrentPose
			: WeaponPoseState.NotReady;
		WeaponPoseState poseTo = m_EquippedWeaponPose != null
			? m_EquippedWeaponPose.TargetPose
			: poseFrom;
		bool blending = m_EquippedWeaponPose != null && m_EquippedWeaponPose.IsPoseBlendAnimating;
		WeaponPoseState effective = m_ReadyHands != null ? m_ReadyHands.EffectivePoseState : poseTo;
		bool hipPose = InvolvesHipFire(poseFrom, poseTo) || effective.IsHipFireHold();

		bool reloadBusy = m_ReloadController != null && m_ReloadController.IsReloadBusy;
		bool boltHeld = m_UnitEquipment != null && m_UnitEquipment.IsWeaponHeldForBoltCycle;
		bool magLoad = m_MagazineLoadingController != null && m_MagazineLoadingController.IsLoadingMagazine;
		bool busy = reloadBusy || boltHeld || magLoad;

		string edge = null;
		if (!m_HasHipFirePoseLogBaseline)
		{
			m_HasHipFirePoseLogBaseline = true;
			m_HipFireLoggedFrom = poseFrom;
			m_HipFireLoggedTo = poseTo;
			m_HipFireLoggedBlending = blending;
		}
		else
		{
			bool pairChanged = poseFrom != m_HipFireLoggedFrom || poseTo != m_HipFireLoggedTo;
			bool blendEnded = m_HipFireLoggedBlending && !blending;
			bool loggedHip = InvolvesHipFire(m_HipFireLoggedFrom, m_HipFireLoggedTo);
			bool nowHip = InvolvesHipFire(poseFrom, poseTo);
			if (blendEnded && loggedHip)
			{
				edge = "END";
				m_HipFireAimLogUntilTime = Time.unscaledTime + Mathf.Max(0.2f, m_LogHipFireAimAfterSeconds);
			}
			else if (pairChanged && blending && m_HipFireLoggedBlending && (loggedHip || nowHip))
			{
				edge = "INVERT";
				if (!nowHip)
					m_HipFireAimLogUntilTime = Time.unscaledTime + Mathf.Max(0.2f, m_LogHipFireAimAfterSeconds);
			}
			else if (pairChanged && blending && nowHip)
			{
				m_HipFireAimLogId++;
				edge = "START";
			}
			else if (pairChanged && nowHip)
			{
				m_HipFireAimLogId++;
				m_HipFireAimLogUntilTime = Time.unscaledTime + Mathf.Max(0.2f, m_LogHipFireAimAfterSeconds);
				edge = "SNAP";
			}
			else if (blending && nowHip && Time.unscaledTime >= m_NextHipFireAimLogTime)
				edge = "BLEND";

			m_HipFireLoggedFrom = poseFrom;
			m_HipFireLoggedTo = poseTo;
			m_HipFireLoggedBlending = blending;
		}

		if (busy && !m_LoggedHipFireReloadBusy)
		{
			if (hipPose)
			{
				m_HipFireReloadSession = true;
				m_HipFireAimLogId++;
				edge = "START";
			}
		}
		else if (!busy && m_LoggedHipFireReloadBusy && m_HipFireReloadSession)
		{
			m_HipFireAimLogUntilTime = Time.unscaledTime + Mathf.Max(0.2f, m_LogHipFireAimAfterSeconds);
			edge = "END";
		}

		m_LoggedHipFireReloadBusy = busy && (m_HipFireReloadSession || hipPose);
		if (!busy)
			m_HipFireReloadSession = false;

		bool poseWindow = blending && InvolvesHipFire(poseFrom, poseTo);
		bool afterWindow = Time.unscaledTime <= m_HipFireAimLogUntilTime;
		if (edge == null && !poseWindow && !afterWindow && !(busy && hipPose))
			return;

		if (edge == null && Time.unscaledTime < m_NextHipFireAimLogTime)
			return;

		m_NextHipFireAimLogTime = Time.unscaledTime + Mathf.Max(0.05f, m_LogHipFireAimIntervalSeconds);
		string phase = edge;
		if (phase == null)
		{
			if (busy && (hipPose || m_LoggedHipFireReloadBusy))
				phase = "RELOAD";
			else if (poseWindow)
				phase = "BLEND";
			else
				phase = "AFTER";
		}

		LogAimMixSnapshot("HipFireAim", m_HipFireAimLogId, phase);
	}

	private static bool InvolvesHipFire(WeaponPoseState _from, WeaponPoseState _to) =>
		_from.IsHipFireHold() || _to.IsHipFireHold();

	private void TickWeaponSpinLog()
	{
		if (!m_LogWeaponSpin || !LogWeaponSpinMasterEnabled)
			return;

		WeaponPoseState pose = m_ReadyHands != null
			? m_ReadyHands.EffectivePoseState
			: WeaponPoseState.NotReady;
		WeaponPoseState poseFrom = m_EquippedWeaponPose != null ? m_EquippedWeaponPose.CurrentPose : pose;
		WeaponPoseState poseTo = m_EquippedWeaponPose != null ? m_EquippedWeaponPose.TargetPose : pose;
		bool blending = m_EquippedWeaponPose != null && m_EquippedWeaponPose.IsPoseBlendAnimating;
		float poseT = m_EquippedWeaponPose != null ? m_EquippedWeaponPose.PoseBlend01 : 1f;

		bool reloadBusy = m_ReloadController != null && m_ReloadController.IsReloadBusy;
		bool mag = m_ReloadController != null && m_ReloadController.IsReloadingWeapon;
		bool bolt = m_ReloadController != null && m_ReloadController.IsCyclingBolt;
		bool boltHeld = m_UnitEquipment != null && m_UnitEquipment.IsWeaponHeldForBoltCycle;
		bool magLoad = m_MagazineLoadingController != null && m_MagazineLoadingController.IsLoadingMagazine;
		bool busy = reloadBusy || boltHeld || magLoad;
		bool moving = IsLocomotionMovingNow();
		bool firing = IsFiringForSteadyAim();
		bool lean = false;

		Transform weaponRoot = m_UnitEquipment != null ? m_UnitEquipment.MainWeaponRoot : null;
		Transform hand = weaponRoot != null ? weaponRoot.parent : null;
		float rootYaw = transform.eulerAngles.y;
		float rootDelta = 0f;
		float weaponLocalDelta = 0f;
		float handDelta = 0f;
		float barrelDelta = 0f;
		Quaternion weaponLocal = weaponRoot != null ? weaponRoot.localRotation : Quaternion.identity;
		Quaternion handWorld = hand != null ? hand.rotation : Quaternion.identity;
		Vector3 barrelFwd = m_BarrelTransform != null ? m_BarrelTransform.forward : Vector3.forward;

		Vector3 composeEuler = Vector3.zero;
		if (m_EquippedWeaponPose != null)
		{
			Quaternion delta = Quaternion.Inverse(m_EquippedWeaponPose.CurrentBaseWeaponLocalRotation) *
			                   m_EquippedWeaponPose.ComposedAimLocalRotation;
			composeEuler = WrapEuler180(delta.eulerAngles);
		}

		if (m_HasWeaponSpinBaseline)
			rootDelta = Mathf.DeltaAngle(m_SpinLastRootYaw, rootYaw);
		if (m_HasSpinLastWeaponLocal)
			weaponLocalDelta = Quaternion.Angle(m_SpinLastWeaponLocal, weaponLocal);
		if (m_HasSpinLastHandWorld)
			handDelta = Quaternion.Angle(m_SpinLastHandWorld, handWorld);
		if (m_HasSpinLastBarrelFwd && barrelFwd.sqrMagnitude > 1e-8f && m_SpinLastBarrelFwd.sqrMagnitude > 1e-8f)
			barrelDelta = Vector3.Angle(m_SpinLastBarrelFwd, barrelFwd);

		string edge = null;
		if (!m_HasWeaponSpinBaseline)
		{
			m_HasWeaponSpinBaseline = true;
			m_SpinLoggedFrom = poseFrom;
			m_SpinLoggedTo = poseTo;
			m_SpinLoggedBlending = blending;
			m_SpinLoggedReloadBusy = busy;
			m_SpinLoggedMoving = moving;
			m_SpinLoggedFiring = firing;
			StoreWeaponSpinSample(rootYaw, weaponLocal, handWorld, barrelFwd, composeEuler);
			return;
		}

		bool pairChanged = poseFrom != m_SpinLoggedFrom || poseTo != m_SpinLoggedTo;
		bool blendEnded = m_SpinLoggedBlending && !blending;
		if (blendEnded)
			edge = "POSE-END";
		else if (pairChanged && blending)
		{
			m_WeaponSpinLogId++;
			edge = "POSE-START";
		}
		else if (pairChanged)
		{
			m_WeaponSpinLogId++;
			edge = "POSE-SNAP";
		}

		if (busy && !m_SpinLoggedReloadBusy)
		{
			m_WeaponSpinLogId++;
			edge = "RELOAD-START";
		}
		else if (!busy && m_SpinLoggedReloadBusy)
			edge = edge ?? "RELOAD-END";

		if (moving && !m_SpinLoggedMoving)
		{
			m_WeaponSpinLogId++;
			edge = edge ?? "MOVE-START";
		}
		else if (!moving && m_SpinLoggedMoving)
			edge = edge ?? "MOVE-STOP";

		if (firing && !m_SpinLoggedFiring)
			edge = edge ?? "FIRE-START";
		else if (!firing && m_SpinLoggedFiring)
			edge = edge ?? "FIRE-STOP";

		if (Mathf.Abs(rootDelta) >= m_WeaponSpinRootTurnDegrees)
			edge = edge ?? "TURN";

		float composeJump = m_HasSpinLastWeaponLocal
			? Quaternion.Angle(Quaternion.Euler(m_SpinLastComposeEuler), Quaternion.Euler(composeEuler))
			: 0f;
		bool authoredDrive = blending || busy;
		bool spinInHand = !authoredDrive &&
		                  weaponLocalDelta >= m_WeaponSpinLocalJumpDegrees &&
		                  weaponLocalDelta > handDelta + 3f;
		bool spinBarrel = !authoredDrive &&
		                  barrelDelta >= m_WeaponSpinBarrelJumpDegrees &&
		                  barrelDelta > handDelta + 5f;
		bool spinCompose = !authoredDrive &&
		                   composeJump >= m_WeaponSpinLocalJumpDegrees &&
		                   composeJump > handDelta + 3f;
		float pitchErrDelta = m_HasWeaponSpinBaseline
			? Mathf.Abs(m_DebugWeaponPitchErrorDegrees - m_SpinLastPitchErr)
			: 0f;
		float yawErrDelta = m_HasWeaponSpinBaseline
			? Mathf.Abs(m_DebugWeaponYawErrorDegrees - m_SpinLastYawErr)
			: 0f;
		bool spinErrSpike = !authoredDrive && (pitchErrDelta >= 10f || yawErrDelta >= 10f);
		bool atYawLimit = Mathf.Abs(m_DebugWeaponYawAppliedDegrees) >= m_WeaponModelYawLimitDegrees - 0.15f;
		bool atPitchLimit = m_DebugWeaponPitchAppliedDegrees >= m_WeaponModelPitchUpLimitDegrees - 0.15f
		                    || m_DebugWeaponPitchAppliedDegrees <= -m_WeaponModelPitchDownLimitDegrees + 0.15f;
		bool leftover = Mathf.Abs(m_DebugWeaponYawErrorDegrees) > m_WeaponModelYawLimitDegrees + 4f
		                || Mathf.Abs(m_DebugWeaponPitchErrorDegrees) > 12f;
		bool spinAttractor = !authoredDrive && atYawLimit && atPitchLimit && leftover;
		if (spinInHand || spinBarrel || spinCompose || spinErrSpike || spinAttractor)
		{
			string spinTag = spinInHand ? "SPIN-HAND"
				: spinBarrel ? "SPIN-BARREL"
				: spinCompose ? "SPIN-COMPOSE"
				: spinErrSpike ? "SPIN-ERR"
				: "SPIN-ATTRACTOR";
			if (edge == null)
			{
				m_WeaponSpinLogId++;
				edge = spinTag;
			}
			else if (edge.IndexOf("SPIN", System.StringComparison.Ordinal) < 0)
				edge = edge + "+" + spinTag;
		}

		if (edge != null)
			m_SpinLogUntilTime = Time.unscaledTime + Mathf.Max(0.2f, m_LogWeaponSpinAfterSeconds);

		bool live = blending || busy || moving || firing;
		bool afterWindow = Time.unscaledTime <= m_SpinLogUntilTime;
		bool quiet = weaponLocalDelta < 0.2f
		             && handDelta < 0.2f
		             && barrelDelta < 0.2f
		             && composeJump < 0.2f
		             && Mathf.Abs(rootDelta) < 0.2f
		             && pitchErrDelta < 1f;
		if (edge == null && (quiet || (!live && !afterWindow)))
		{
			m_SpinLoggedFrom = poseFrom;
			m_SpinLoggedTo = poseTo;
			m_SpinLoggedBlending = blending;
			m_SpinLoggedReloadBusy = busy;
			m_SpinLoggedMoving = moving;
			m_SpinLoggedFiring = firing;
			StoreWeaponSpinSample(rootYaw, weaponLocal, handWorld, barrelFwd, composeEuler);
			return;
		}

		bool isSpin = edge != null && edge.StartsWith("SPIN", System.StringComparison.Ordinal);
		if (edge == null && !isSpin && Time.unscaledTime < m_NextWeaponSpinLogTime)
		{
			m_SpinLoggedFrom = poseFrom;
			m_SpinLoggedTo = poseTo;
			m_SpinLoggedBlending = blending;
			m_SpinLoggedReloadBusy = busy;
			m_SpinLoggedMoving = moving;
			m_SpinLoggedFiring = firing;
			StoreWeaponSpinSample(rootYaw, weaponLocal, handWorld, barrelFwd, composeEuler);
			return;
		}

		m_NextWeaponSpinLogTime = Time.unscaledTime + Mathf.Max(0.05f, m_LogWeaponSpinIntervalSeconds);
		string phase = edge ?? (busy ? "RELOAD" : moving ? "MOVE" : blending ? "BLEND" : firing ? "FIRE" : "TICK");
		LogWeaponSpinLine(
			phase,
			pose,
			poseFrom,
			poseTo,
			poseT,
			blending,
			reloadBusy,
			mag,
			bolt,
			boltHeld,
			busy,
			moving,
			firing,
			lean,
			rootYaw,
			rootDelta,
			weaponLocalDelta,
			handDelta,
			barrelDelta,
			composeJump,
			weaponLocal,
			composeEuler);

		m_SpinLoggedFrom = poseFrom;
		m_SpinLoggedTo = poseTo;
		m_SpinLoggedBlending = blending;
		m_SpinLoggedReloadBusy = busy;
		m_SpinLoggedMoving = moving;
		m_SpinLoggedFiring = firing;
		StoreWeaponSpinSample(rootYaw, weaponLocal, handWorld, barrelFwd, composeEuler);
	}

	private void StoreWeaponSpinSample(
		float _rootYaw,
		Quaternion _weaponLocal,
		Quaternion _handWorld,
		Vector3 _barrelFwd,
		Vector3 _composeEuler)
	{
		m_SpinLastRootYaw = _rootYaw;
		m_SpinLastWeaponLocal = _weaponLocal;
		m_SpinLastHandWorld = _handWorld;
		m_SpinLastBarrelFwd = _barrelFwd;
		m_SpinLastComposeEuler = _composeEuler;
		m_SpinLastPitchErr = m_DebugWeaponPitchErrorDegrees;
		m_SpinLastYawErr = m_DebugWeaponYawErrorDegrees;
		m_HasSpinLastWeaponLocal = true;
		m_HasSpinLastHandWorld = true;
		m_HasSpinLastBarrelFwd = _barrelFwd.sqrMagnitude > 1e-8f;
	}

	private void LogWeaponSpinLine(
		string _phase,
		WeaponPoseState _pose,
		WeaponPoseState _from,
		WeaponPoseState _to,
		float _poseT,
		bool _blending,
		bool _reloadBusy,
		bool _mag,
		bool _bolt,
		bool _boltHeld,
		bool _busy,
		bool _moving,
		bool _firing,
		bool _lean,
		float _rootYaw,
		float _rootDelta,
		float _weaponLocalDelta,
		float _handDelta,
		float _barrelDelta,
		float _composeJump,
		Quaternion _weaponLocal,
		Vector3 _composeEuler)
	{
		bool stanceBusy = m_BusyState != null && m_BusyState.IsBusy &&
		                  (m_BusyState.Reasons & UnitBusyState.BusyReason.StanceTransition) != 0;
		bool modelAim = false;
		float pointAimW = 0f;
		bool hasTarget = m_TargetSelector != null &&
		                 m_TargetSelector.HasSelectedAimPoint &&
		                 m_TargetSelector.SelectedTarget != null;
		float nav = m_Animator != null ? m_Animator.GetFloat(s_NavSpeed) : 0f;
		Vector3 weaponEu = WrapEuler180(_weaponLocal.eulerAngles);

		float barrelPitch = 0f;
		float barrelYawErr = 0f;
		if (m_BarrelTransform != null)
		{
			Vector3 f = m_BarrelTransform.forward;
			float horiz = Mathf.Sqrt(f.x * f.x + f.z * f.z);
			barrelPitch = Mathf.Atan2(f.y, horiz) * Mathf.Rad2Deg;
			if (hasTarget)
			{
				Vector3 toTarget = m_TargetSelector.GetEngageableAimPointWorld() - m_BarrelTransform.position;
				toTarget.y = 0f;
				Vector3 barrelXZ = f;
				barrelXZ.y = 0f;
				if (toTarget.sqrMagnitude > 1e-6f && barrelXZ.sqrMagnitude > 1e-6f)
					barrelYawErr = Vector3.SignedAngle(barrelXZ.normalized, toTarget.normalized, Vector3.up);
			}
		}

		if (m_SpineHorizontalAim == null)
			m_SpineHorizontalAim = GetComponent<UnitSpineHorizontalAim>();
		float spineYaw = m_SpineHorizontalAim != null ? m_SpineHorizontalAim.CurrentAbsorbedYawDegrees : 0f;
		float spinePitch = m_SpineHorizontalAim != null ? m_SpineHorizontalAim.CurrentAbsorbedPitchDegrees : 0f;
		bool spineRecenter = m_SpineHorizontalAim != null && m_SpineHorizontalAim.WantsRootRecenter;

		float? arrowYaw = null;
		if (m_ClickToMove != null && m_ClickToMove.OverrideFacingAngle.HasValue)
			arrowYaw = m_ClickToMove.OverrideFacingAngle;
		else if (m_LocomotionDriver != null && m_LocomotionDriver.OverrideFacingAngle.HasValue)
			arrowYaw = m_LocomotionDriver.OverrideFacingAngle;

		string mix = BuildReloadAimMixTag(
			_busy,
			modelAim,
			m_DebugCombatAimActive,
			_blending,
			IsHoldingWeaponModelAimAfterReload(),
			IsMoveHoldAimMix());

		string line =
			$"[WeaponSpin #{m_WeaponSpinLogId}] {_phase} unit={name} pose={_pose} {_from}→{_to} " +
			$"t={_poseT:F2} blending={(_blending ? 1 : 0)} " +
			$"reload={(_reloadBusy ? 1 : 0)} mag={(_mag ? 1 : 0)} bolt={(_bolt ? 1 : 0)} boltHeld={(_boltHeld ? 1 : 0)} " +
			$"settle={(IsHoldingWeaponModelAimAfterReload() ? 1 : 0)} stance={(stanceBusy ? 1 : 0)} " +
			$"nav={nav:F2} move={(_moving ? 1 : 0)} fire={(_firing ? 1 : 0)} lean={(_lean ? 1 : 0)} " +
			$"rootYaw={_rootYaw:F1} rootΔ={_rootDelta:F1}° spine={spineYaw:F1} spinePitch={spinePitch:F1} recenter={(spineRecenter ? 1 : 0)} " +
			$"arrow={(arrowYaw.HasValue ? arrowYaw.Value.ToString("F0") : "-")} " +
			$"handΔ={_handDelta:F1}° wpnLocalΔ={_weaponLocalDelta:F1}° barrelΔ={_barrelDelta:F1}° " +
			$"localVsHand={(_weaponLocalDelta - _handDelta):F1}° composeJump={_composeJump:F1}° " +
			$"wpnLocal=({weaponEu.x:F1},{weaponEu.y:F1},{weaponEu.z:F1}) " +
			$"mix={mix} combatAim={(m_DebugCombatAimActive ? 1 : 0)} modelAim={(modelAim ? 1 : 0)} " +
			$"fireBlend={GetFireCapableAimBlend01():F2} gate={m_ModelAimGate01:F2} corr=authored " +
			$"AimPitch={m_SmoothedPitch01:F2} walkComp={m_DebugWalkPitchCompensationDegrees:F1} layerW={m_SmoothedLayerWeight:F2} " +
			$"yawErr={m_DebugWeaponYawErrorDegrees:F1}° appliedYaw={m_DebugWeaponYawAppliedDegrees:F1}° " +
			$"pitchErr={m_DebugWeaponPitchErrorDegrees:F1}° appliedPitch={m_DebugWeaponPitchAppliedDegrees:F1}° " +
			$"fromTo={m_SmoothedPointAimDegrees:F1}° aimBarrelPitch={barrelPitch:F1}° barrelYawErr={barrelYawErr:F1}° " +
			$"desiredYaw={m_DesiredAimYawDegrees:F1} desiredPitch={m_DesiredAimPitchDegrees:F1} " +
			$"bodyYawError={m_BodyYawErrorDegrees:F1} spineYaw={spineYaw:F1} " +
			$"residualYaw={m_ResidualYawDegrees:F1} residualPitch={m_ResidualPitchDegrees:F1} " +
			$"aimResidualPitch={m_ResidualPitchDegrees:F1} aimQuality={m_AimQuality01:F2} saturation={m_AimSaturation} " +
			$"{FormatVisualRecoilSpinTag()} {FormatHandIkSpinTag()} " +
			$"owner=base composeΔ=({_composeEuler.x:F1},{_composeEuler.y:F1},{_composeEuler.z:F1}) " +
			$"hasTarget={(hasTarget ? 1 : 0)}";

		Debug.Log(line, this);
	}

	/// <summary>
	/// Completes a deferred WeaponSpin line after visual recoil overlay (order 201).
	/// AimBarrel was captured at 65; VisualBarrel is the bore now.
	/// </summary>
	private void MeasureBarrelPitchAndTargetError(out float _barrelPitch, out float _yawErr, out float _residualPitch)
	{
		_barrelPitch = 0f;
		_yawErr = 0f;
		_residualPitch = 0f;
		if (m_BarrelTransform == null)
			return;

		Vector3 f = m_BarrelTransform.forward;
		float horiz = Mathf.Sqrt(f.x * f.x + f.z * f.z);
		_barrelPitch = Mathf.Atan2(f.y, Mathf.Max(1e-6f, horiz)) * Mathf.Rad2Deg;

		bool hasTarget = m_TargetSelector != null &&
		                 m_TargetSelector.HasSelectedAimPoint &&
		                 m_TargetSelector.SelectedTarget != null;
		if (!hasTarget)
			return;

		Vector3 toTarget = m_TargetSelector.GetEngageableAimPointWorld() - m_BarrelTransform.position;
		Vector3 toTargetXZ = toTarget;
		toTargetXZ.y = 0f;
		Vector3 barrelXZ = f;
		barrelXZ.y = 0f;
		if (toTargetXZ.sqrMagnitude > 1e-6f && barrelXZ.sqrMagnitude > 1e-6f)
			_yawErr = Vector3.SignedAngle(barrelXZ.normalized, toTargetXZ.normalized, Vector3.up);

		float targetHoriz = Mathf.Sqrt(toTarget.x * toTarget.x + toTarget.z * toTarget.z);
		float targetPitch = Mathf.Atan2(toTarget.y, Mathf.Max(1e-6f, targetHoriz)) * Mathf.Rad2Deg;
		_residualPitch = _barrelPitch - targetPitch;
	}

	private string FormatVisualRecoilSpinTag()
	{
		if (m_WeaponRecoil == null)
			m_WeaponRecoil = GetComponent<UnitWeaponRecoil>();
		if (m_VisualRecoilApplicator == null)
			m_VisualRecoilApplicator = GetComponent<WeaponVisualRecoilApplicator>();

		WeaponVisualRecoilState state = m_WeaponRecoil != null
			? m_WeaponRecoil.CurrentState
			: default;
		float recoilDelta = m_WeaponRecoil != null ? m_WeaponRecoil.RecoilRotationDeltaDegrees : 0f;
		float handRecoilDelta = 0f;
		if (m_VisualRecoilApplicator != null)
		{
			handRecoilDelta = Quaternion.Angle(
				m_VisualRecoilApplicator.LastHandBaseLocalRotation,
				m_VisualRecoilApplicator.LastHandFinalLocalRotation);
		}

		return $"recoilPitch={state.punchPitch:F2} recoilYaw={state.punchYaw:F2} " +
		       $"recoilBack={state.backOffset:F4} recoilUp={state.upOffset:F4} " +
		       $"climbPitch={state.climbPitch:F2} recoilΔ={recoilDelta:F2}° handRecoilΔ={handRecoilDelta:F2}°";
	}

	private string FormatHandIkSpinTag()
	{
		if (m_HandIk == null)
			m_HandIk = GetComponent<AnimatorHandIk>();
		if (m_HandIk == null)
			m_HandIk = GetComponentInChildren<AnimatorHandIk>();
		if (m_GripResolver == null)
			m_GripResolver = GetComponent<WeaponGripResolver>();

		WeaponHoldContext hold = m_GripResolver != null ? m_GripResolver.HoldContext : default;

		if (m_HandIk == null)
		{
			return $"ikState=- leftIkW=0/0 rightIkW=0/0 poseBlend={hold.PoseBlend01:F2} stanceBlend={hold.StanceBlend01:F2} " +
			       $"gripError=0 gripReachable=1";
		}

		GripValidity gripV = m_HandIk.LastGripValidity;
		return $"ikState={m_HandIk.CurrentMode} leftIkW={m_HandIk.CurrentLeftIkWeight:F2}/{m_HandIk.TargetLeftIkWeight:F2} " +
		       $"rightIkW={m_HandIk.CurrentRightIkWeight:F2}/{m_HandIk.TargetRightIkWeight:F2} " +
		       $"poseBlend={hold.PoseBlend01:F2} stanceBlend={hold.StanceBlend01:F2} " +
		       $"gripError={gripV.DistanceError:F3} gripReachable={(gripV.IsReachable ? 1 : 0)}";
	}

	private static Vector3 WrapEuler180(Vector3 _euler)
	{
		if (_euler.x > 180f) _euler.x -= 360f;
		if (_euler.y > 180f) _euler.y -= 360f;
		if (_euler.z > 180f) _euler.z -= 360f;
		return _euler;
	}

	private void LogAimMixSnapshot(string _tag, int _id, string _phase)
	{
		WeaponPoseState pose = m_ReadyHands != null
			? m_ReadyHands.EffectivePoseState
			: WeaponPoseState.NotReady;
		WeaponPoseState poseFrom = m_EquippedWeaponPose != null ? m_EquippedWeaponPose.CurrentPose : pose;
		WeaponPoseState poseTo = m_EquippedWeaponPose != null ? m_EquippedWeaponPose.TargetPose : pose;
		bool blending = m_EquippedWeaponPose != null && m_EquippedWeaponPose.IsPoseBlendAnimating;
		float poseT = m_EquippedWeaponPose != null ? m_EquippedWeaponPose.PoseBlend01 : 1f;

		bool reloadBusy = m_ReloadController != null && m_ReloadController.IsReloadBusy;
		bool mag = m_ReloadController != null && m_ReloadController.IsReloadingWeapon;
		bool bolt = m_ReloadController != null && m_ReloadController.IsCyclingBolt;
		bool boltHeld = m_UnitEquipment != null && m_UnitEquipment.IsWeaponHeldForBoltCycle;
		bool belt = m_ReloadController != null && m_ReloadController.IsLoadingLmgBelt;
		bool magLoad = m_MagazineLoadingController != null && m_MagazineLoadingController.IsLoadingMagazine;
		bool stanceBusy = m_BusyState != null && m_BusyState.IsBusy &&
		                  (m_BusyState.Reasons & UnitBusyState.BusyReason.StanceTransition) != 0;
		bool modelAim = false;
		float pointAimW = 0f;
		bool hasTarget = m_TargetSelector != null &&
		                 m_TargetSelector.HasSelectedAimPoint &&
		                 m_TargetSelector.SelectedTarget != null;

		float barrelPitch = 0f;
		float barrelYawErr = 0f;
		if (m_BarrelTransform != null)
		{
			Vector3 f = m_BarrelTransform.forward;
			float horiz = Mathf.Sqrt(f.x * f.x + f.z * f.z);
			barrelPitch = Mathf.Atan2(f.y, horiz) * Mathf.Rad2Deg;
			if (hasTarget)
			{
				Vector3 toTarget = m_TargetSelector.GetEngageableAimPointWorld() - m_BarrelTransform.position;
				toTarget.y = 0f;
				Vector3 barrelXZ = f;
				barrelXZ.y = 0f;
				if (toTarget.sqrMagnitude > 1e-6f && barrelXZ.sqrMagnitude > 1e-6f)
					barrelYawErr = Vector3.SignedAngle(barrelXZ.normalized, toTarget.normalized, Vector3.up);
			}
		}

		Vector3 composedDeltaEuler = Vector3.zero;
		if (m_EquippedWeaponPose != null)
		{
			Quaternion delta = Quaternion.Inverse(m_EquippedWeaponPose.CurrentBaseWeaponLocalRotation) *
			                   m_EquippedWeaponPose.ComposedAimLocalRotation;
			composedDeltaEuler = delta.eulerAngles;
			if (composedDeltaEuler.x > 180f) composedDeltaEuler.x -= 360f;
			if (composedDeltaEuler.y > 180f) composedDeltaEuler.y -= 360f;
			if (composedDeltaEuler.z > 180f) composedDeltaEuler.z -= 360f;
		}

		string mix = BuildReloadAimMixTag(
			reloadBusy || boltHeld,
			modelAim,
			m_DebugCombatAimActive,
			blending,
			false,
			IsMoveHoldAimMix());

		float nav = m_Animator != null ? m_Animator.GetFloat(s_NavSpeed) : 0f;
		Debug.Log(
			$"[{_tag} #{_id}] {_phase} unit={name} pose={pose} {poseFrom}→{poseTo} " +
			$"t={poseT:F2} blending={(blending ? 1 : 0)} " +
			$"reload={(reloadBusy ? 1 : 0)} mag={(mag ? 1 : 0)} bolt={(bolt ? 1 : 0)} boltHeld={(boltHeld ? 1 : 0)} belt={(belt ? 1 : 0)} " +
			$"magLoad={(magLoad ? 1 : 0)} stance={(stanceBusy ? 1 : 0)} settle=0 " +
			$"nav={nav:F2} move={(IsLocomotionMovingNow() ? 1 : 0)} gate={m_ModelAimGate01:F2} " +
			$"mix={mix} combatAim={ (m_DebugCombatAimActive ? 1 : 0)} modelAim={ (modelAim ? 1 : 0)} " +
			$"fireBlend={GetFireCapableAimBlend01():F2} corr=authored " +
			$"AimPitch={m_SmoothedPitch01:F2} rawPitch={m_DebugRawPitchDegrees:F1}° layerW={m_SmoothedLayerWeight:F2} " +
			$"yawErr={m_DebugWeaponYawErrorDegrees:F1}° appliedYaw={m_DebugWeaponYawAppliedDegrees:F1}° " +
			$"pitchErr={m_DebugWeaponPitchErrorDegrees:F1}° appliedPitch={m_DebugWeaponPitchAppliedDegrees:F1}° " +
			$"fromTo={m_SmoothedPointAimDegrees:F1}° barrelPitch={barrelPitch:F1}° barrelYawErr={barrelYawErr:F1}° " +
			$"composeΔ=({composedDeltaEuler.x:F1},{composedDeltaEuler.y:F1},{composedDeltaEuler.z:F1}) " +
			$"hasTarget={ (hasTarget ? 1 : 0)}",
			this);
	}

	private static string BuildReloadAimMixTag(
		bool _reloadBusy,
		bool _modelAim,
		bool _combatAim,
		bool _poseBlending,
		bool _reloadSettle,
		bool _moveHold)
	{
		string mix = _reloadBusy ? "reloadClip" : "";
		if (_combatAim)
			mix = string.IsNullOrEmpty(mix) ? "animAimPitch" : mix + "+animAimPitch";
		mix = string.IsNullOrEmpty(mix)
			? (_modelAim ? "modelCorr" : "authoredEase")
			: mix + (_modelAim ? "+modelCorr" : "+authoredEase");
		if (_reloadSettle)
			mix += "+reloadSettle";
		if (_moveHold)
			mix += "+moveHold";
		if (_poseBlending)
			mix += "+poseBlend";
		return mix;
	}

	private void TickReloadExitAimSettle()
	{
		bool busy = (m_ReloadController != null && m_ReloadController.IsReloadBusy)
		            || (m_UnitEquipment != null && m_UnitEquipment.IsWeaponHeldForBoltCycle);
		if (m_WasReloadPresentationBusy && !busy)
		{
			m_HoldWeaponModelAimUntil = Time.time + Mathf.Max(0.05f, m_ReloadExitAimSettleSeconds);
			ClearWeaponModelCorrectionVelocities();
		}

		m_WasReloadPresentationBusy = busy;
	}

	private bool IsHoldingWeaponModelAimAfterReload() =>
		Time.time < m_HoldWeaponModelAimUntil;

	private void ClearWeaponModelCorrectionVelocities()
	{
		m_WeaponYawVelocity = 0f;
	}

	private void ResetAimAnimatorParameters(bool _preserveActionLayerWeight = false)
	{
		m_LastEquippedDefinition = null;
		m_BarrelTransform = null;
		ClearLastValidAimPoint();
		m_SmoothedLayerWeight = 0f;
		m_SmoothedPitch01 = 0f;
		if (m_Animator != null)
		{
			m_Animator.SetFloat(s_AimPitch, 0f);
			if (_preserveActionLayerWeight)
				SetAimLayerWeights(1f);
			else
				SetAimLayerWeights(0f);
		}
		m_DebugCombatAimActive = false;
		m_DebugCurrentStance = 0;
		m_DebugAimPointWorld = Vector3.zero;
		m_DebugRawPitchDegrees = 0f;
		ResetWeaponModelCorrectionDebug();
		m_DebugSmoothedPitch01 = 0f;
		m_DebugAimLayerWeight = 0f;
		m_DebugWeaponVisualAimActive = false;
		m_DebugWeaponVisualAimAngleDegrees = 0f;
		m_HasDesiredAim = false;
		m_DesiredAimYawDegrees = 0f;
		m_DesiredAimPitchDegrees = 0f;
		m_ResidualYawDegrees = 0f;
		m_ResidualPitchDegrees = 0f;
		m_AimQuality01 = 1f;
		m_AimSaturation = AimSaturation.None;
		m_AimTrimPitchDegrees = 0f;
		m_AimTrimYawDegrees = 0f;
		m_AimTorsoPitch01 = 0f;
		m_AimTorsoLayerWeight = 0f;
		m_MeasuredAimActive = false;
		m_MeasuredAimPointWorld = Vector3.zero;
		m_MeasuredAimBodyForward = false;
		m_NaturalResidualYawDegrees = 0f;
		m_NaturalResidualPitchDegrees = 0f;
		m_DebugNaturalResidualYawDegrees = 0f;
		m_DebugNaturalResidualPitchDegrees = 0f;
		if (m_Animator != null && m_AimTorsoLayerIndex >= 0)
		{
			m_Animator.SetFloat(s_AimTorsoPitch, 0f);
			m_Animator.SetLayerWeight(m_AimTorsoLayerIndex, 0f);
		}
		m_SpineHorizontalAim?.SetCombatAimPitch(0f, false, 0f);
		RestoreWeaponVisualAim();
		PublishAimSolverDebug();
	}

	/// <summary>
	/// Мгновенно снять вес Aim-слоя (после гранатомёта/броска), чтобы не залипать в override-позе.
	/// </summary>
	public void SnapAimLayerWeightOff()
	{
		if (m_Animator != null && m_AimLayerIndex < 0)
			ResolveAimLayerIndices();

		m_SmoothedLayerWeight = 0f;
		m_SmoothedPitch01 = 0f;
		if (m_Animator != null)
			m_Animator.SetFloat(s_AimPitch, 0f);
		SetAimLayerWeights(0f);
		m_AimTorsoPitch01 = 0f;
		m_AimTorsoLayerWeight = 0f;
		m_AimTrimPitchDegrees = 0f;
		m_AimTrimYawDegrees = 0f;
		m_MeasuredAimActive = false;
		m_MeasuredAimPointWorld = Vector3.zero;
		m_MeasuredAimBodyForward = false;
		RestoreWristAssist();
		if (m_Animator != null && m_AimTorsoLayerIndex >= 0)
		{
			m_Animator.SetFloat(s_AimTorsoPitch, 0f);
			m_Animator.SetLayerWeight(m_AimTorsoLayerIndex, 0f);
		}
		m_SpineHorizontalAim?.SetCombatAimPitch(0f, false, 0f);
		m_DebugAimLayerWeight = 0f;
	}

	private void ResolveAimLayerIndices()
	{
		if (m_Animator == null)
		{
			m_AimLayerIndex = -1;
			m_ObsoleteAimCrouchLayerIndex = -1;
			m_AimTorsoLayerIndex = -1;
			return;
		}

		m_AimLayerIndex = m_Animator.GetLayerIndex(c_AimLayerName);
		m_ObsoleteAimCrouchLayerIndex = m_Animator.GetLayerIndex(c_ObsoleteAimCrouchLayerName);
		m_AimTorsoLayerIndex = m_Animator.GetLayerIndex(m_AimTorsoLayerName);
	}

	private void SetAimLayerWeights(float _weight)
	{
		if (m_Animator == null)
			return;

		if (m_AimLayerIndex >= 0)
			m_Animator.SetLayerWeight(m_AimLayerIndex, _weight);
		if (m_ObsoleteAimCrouchLayerIndex >= 0)
			m_Animator.SetLayerWeight(m_ObsoleteAimCrouchLayerIndex, 0f);
	}

	private void ResolveBarrelTransform(Transform _weaponRoot)
	{
		EquippedWeapon w = m_UnitEquipment != null ? m_UnitEquipment.EquippedWeapon : null;
		if (w != null)
		{
			m_BarrelTransform = w.BarrelTransform != null ? w.BarrelTransform : _weaponRoot;
			return;
		}

		m_BarrelTransform = _weaponRoot;
	}

	private bool TrySyncWeaponDefinition(Transform _weaponRoot, ItemDefinition _def)
	{
		if (_def != m_LastEquippedDefinition)
		{
			m_LastEquippedDefinition = _def;
			ResolveBarrelTransform(_weaponRoot);
			ResolveWeaponVisualTransform(_weaponRoot);
		}
		else if (m_WeaponVisualTransform == null)
		{
			ResolveWeaponVisualTransform(_weaponRoot);
		}

		return m_BarrelTransform != null;
	}

	private void ResolveWeaponVisualTransform(Transform _weaponRoot)
	{
		m_WeaponVisualTransform = null;

		if (_weaponRoot == null)
			return;

		Transform visual = null;
		if (m_BarrelTransform != null)
		{
			Transform current = m_BarrelTransform;
			while (current != null && current != _weaponRoot)
			{
				if (current.name == m_WeaponVisualChildName)
				{
					visual = current;
					break;
				}
				current = current.parent;
			}
		}

		if (visual == null)
			visual = _weaponRoot.Find(m_WeaponVisualChildName);
		if (visual == null && m_BarrelTransform != null && m_BarrelTransform.parent != _weaponRoot)
			visual = m_BarrelTransform.parent;

		if (visual == null)
			return;

		m_WeaponVisualTransform = visual;
		m_WeaponAimRoot = _weaponRoot;
		if (m_WeaponAimRoot != null)
		{
			// Оружие в кисти — неизменяемый authored-инвариант: наведение идёт корпусом/спиной,
			// остаточный доворот — только кистью (Hand_R), не weaponRoot.
			m_WeaponAimRootAuthoredLocal = m_WeaponAimRoot.localRotation;
			m_WeaponVisualLocalToRoot =
				Quaternion.Inverse(m_WeaponAimRoot.rotation) * m_WeaponVisualTransform.rotation;
		}
	}

	private Quaternion ResolveCurrentAuthoredWeaponLocalRotation()
	{
		if (m_UnitEquipment != null && m_UnitEquipment.IsWeaponHeldInLeftHandForBlindLeft)
			return CoverHidePose.BlindLeftWeaponLocalRotation;
		return m_WeaponAimRootAuthoredLocal;
	}

	private void RestoreWeaponVisualAim()
	{
		RestoreOffscreenFallback();
		if (m_WeaponAimRoot != null)
		{
			Quaternion authored = ResolveCurrentAuthoredWeaponLocalRotation();
			if (m_WeaponAimRoot.localRotation != authored)
				m_WeaponAimRoot.localRotation = authored;
		}
		RestoreWristApplied();
		m_SmoothedWristAngleDegrees = 0f;
		m_WristAssistFrame = -1;
		m_DebugWeaponVisualAimAngleDegrees = 0f;
	}

	private bool HasVisibleRenderer()
	{
		if (m_VisibilityFrame == Time.frameCount)
			return m_VisibilityCached;
		m_VisibilityFrame = Time.frameCount;
		m_VisibilityCached = ComputeVisibleRenderer();
		return m_VisibilityCached;
	}

	private bool ComputeVisibleRenderer()
	{
		if (!m_VisibilityResolved)
		{
			m_VisibilityResolved = true;
			m_VisibilityRenderers = GetComponentsInChildren<Renderer>(true);
		}

		if (m_VisibilityRenderers == null)
			return false;
		for (int i = 0; i < m_VisibilityRenderers.Length; i++)
		{
			Renderer r = m_VisibilityRenderers[i];
			if (r != null && r.enabled && r.gameObject.activeInHierarchy && r.isVisible)
				return true;
		}

		return false;
	}

	private bool ShouldUseOffscreenFallback()
	{
		return HasMeasuredAimForFrame &&
		       m_Animator != null &&
		       m_Animator.cullingMode != AnimatorCullingMode.AlwaysAnimate &&
		       !HasVisibleRenderer();
	}

	/// <summary>
	/// Невидимый юнит с culled-аниматором (CullUpdateTransforms) держит скелет в bind-позе;
	/// процедурная спина в анатомических лимитах не достаёт до цели. Для геймплейного
	/// barrel-gate/выстрела (и оффскрин-симуляции) возвращаем прежнюю look-at поправку
	/// только для невидимых; на экране она не применяется.
	/// </summary>
	private void ApplyOffscreenFallback()
	{
		if (!ShouldUseOffscreenFallback())
		{
			RestoreOffscreenFallback();
			return;
		}

		if (m_WeaponAimRoot == null || m_BarrelTransform == null || m_WeaponVisualTransform == null)
			return;
		if (!TryGetMeasuredAimPointWorld(out Vector3 aimPoint))
		{
			RestoreOffscreenFallback();
			return;
		}

		Vector3 dir = aimPoint - m_BarrelTransform.position;
		if (dir.sqrMagnitude < 1e-6f)
			return;

		Vector3 up = transform.up;
		if (Mathf.Abs(Vector3.Dot(dir.normalized, up)) > 0.985f)
			up = transform.forward;
		Quaternion desiredVisualWorld = Quaternion.LookRotation(dir.normalized, up);
		Quaternion desiredRootWorld = desiredVisualWorld * Quaternion.Inverse(m_WeaponVisualLocalToRoot);
		Transform parent = m_WeaponAimRoot.parent;
		m_WeaponAimRoot.localRotation = parent != null
			? Quaternion.Inverse(parent.rotation) * desiredRootWorld
			: desiredRootWorld;
		m_OffscreenFallbackApplied = true;
	}

	private void RestoreOffscreenFallback()
	{
		if (!m_OffscreenFallbackApplied)
			return;
		if (m_WeaponAimRoot != null)
			m_WeaponAimRoot.localRotation = ResolveCurrentAuthoredWeaponLocalRotation();
		m_OffscreenFallbackApplied = false;
	}

	private void RestoreWristApplied()
	{
		if (m_WristAppliedFrame < 0)
			return;
		if (m_UnitEquipment != null && m_UnitEquipment.RightHandAnchor != null)
		{
			Transform hand = m_UnitEquipment.RightHandAnchor;
			bool sameFrame = m_WristAppliedFrame == Time.frameCount;
			if (sameFrame || QuaternionNearEqual(hand.rotation, m_WristAppliedWorld))
				hand.rotation = m_WristBaseHandWorld;
		}
		m_WristAppliedFrame = -1;
	}

	private void RestoreWristAssist()
	{
		RestoreWristApplied();
		m_SmoothedWristAngleDegrees = 0f;
		m_DebugWeaponVisualAimAngleDegrees = 0f;
	}

	private static bool QuaternionNearEqual(Quaternion _a, Quaternion _b)
	{
		return Mathf.Abs(Quaternion.Dot(_a, _b)) > 0.999999f;
	}

	/// <summary>
	/// Ограниченный остаточный доворот кисти (Hand_R) после корпуса/спины. Оружие в кисти
	/// не вращается; лимит жёсткий (m_WristResidualMaxDegrees), включается только при
	/// остатке больше порога. Публичный вход для диагностических тестов.
	/// </summary>
	public void ApplyWeaponVisualAimCorrection(bool _force = false)
	{
		ApplyWristResidualAssist(_force);
	}

	/// <summary>
	/// Единый расчёт активного измеренного прицела (цель/вдоль корпуса) и его гейтов.
	/// Вызывается из Update-пути и из LateUpdate-исполнителей (спина/кисть), чтобы
	/// троттлинг презентации не сбрасывал прицел между кадрами оценки.
	/// </summary>
	public void RefreshMeasuredAimState()
	{
		if (m_MeasuredRefreshFrame == Time.frameCount)
			return;
		m_MeasuredRefreshFrame = Time.frameCount;

		if (!isActiveAndEnabled || PerformanceIsolation.DisableAnimationIk ||
		    !m_ApplyWeaponVisualAim || IsBlockedByRagdoll())
		{
			ClearMeasuredAimState();
			return;
		}

		if (m_PresentationHub == null)
			m_PresentationHub = UnitPresentationHub.Ensure(gameObject);
		if (m_PresentationHub != null && !PresentationLodPolicy.AllowsAim(m_PresentationHub.LodBand))
		{
			ClearMeasuredAimState();
			return;
		}

		if (m_SpineHorizontalAim == null)
			m_SpineHorizontalAim = GetComponent<UnitSpineHorizontalAim>();
		if (m_EquippedWeaponPose == null)
			m_EquippedWeaponPose = GetComponent<UnitEquippedWeaponPose>();
		if (m_EquippedWeaponPose != null && m_EquippedWeaponPose.IsCoverHidden)
		{
			ClearMeasuredAimState();
			return;
		}

		if (m_BarrelTransform == null)
		{
			if (m_UnitEquipment == null)
				m_UnitEquipment = GetComponent<UnitEquipment>();
			if (m_UnitEquipment != null)
				ResolveBarrelTransform(m_UnitEquipment.MainWeaponRoot);
		}

		bool stanceBlocks = m_BlockAimDuringStanceTransition && m_BusyState != null && m_BusyState.IsBusy &&
		                    (m_BusyState.Reasons & UnitBusyState.BusyReason.StanceTransition) != 0;
		bool reloadBlocks = m_BlockCombatAimDuringReload && m_ReloadController != null &&
		                    m_ReloadController.IsReloadBusy;
		bool throwBlocks = m_GrenadeThrowController != null && m_GrenadeThrowController.IsThrowAnimPlaying;
		bool magazineLoadingBlocks = m_MagazineLoadingController != null &&
		                             m_MagazineLoadingController.IsLoadingMagazine;
		bool facingSuppressed = m_SpineHorizontalAim != null && m_SpineHorizontalAim.IsAimSuppressedByFacingOrState;
		bool feedbackBlocked = stanceBlocks || reloadBlocks || throwBlocks || magazineLoadingBlocks ||
		                       IsRunOrSprintMoveNow() ||
		                       (m_UnitEquipment != null && m_UnitEquipment.IsWeaponHeldForBoltCycle) ||
		                       ShouldHoldAimLayerForRocketLauncher() ||
		                       (m_UnitEquipment != null && m_UnitEquipment.IsOperatingVehicleTurret) ||
		                       facingSuppressed;
		if (feedbackBlocked)
		{
			ClearMeasuredAimState();
			return;
		}

		WeaponPoseState feedbackPose = ResolveAimPointPose();
		bool poseAllowsFeedback = m_EquippedWeaponPose != null
			? m_EquippedWeaponPose.CurrentPose.CanShootFromPose() &&
			  m_EquippedWeaponPose.TargetPose.CanShootFromPose()
			: PoseUsesAimPitch(feedbackPose);
		bool poseWantsFeedback = feedbackPose == WeaponPoseState.Aiming ||
		                         (feedbackPose == WeaponPoseState.HipFire && m_ApplyWeaponVisualAimInHipFire);
		if (!poseAllowsFeedback || !poseWantsFeedback)
		{
			ClearMeasuredAimState();
			return;
		}

		Transform target = m_TargetSelector != null ? m_TargetSelector.SelectedTarget : null;
		Vector3 aimPoint = Vector3.zero;
		bool hasAimPoint = target != null && TryGetAimPointWorld(target, out aimPoint) &&
		                   aimPoint != Vector3.zero;
		bool targetMeasured = target != null && hasAimPoint && m_AimAtVisibleTarget;
		if (targetMeasured)
		{
			m_MeasuredAimActive = true;
			m_MeasuredPointFrame = Time.frameCount;
			m_MeasuredAimTarget = target;
			m_MeasuredAimPointWorld = aimPoint;
			m_MeasuredAimBodyForward = false;
		}
		else
		{
			bool bodyMeasured = feedbackPose == WeaponPoseState.Aiming &&
			                    m_ReadyHands != null && m_ReadyHands.IsWeaponEquippedAndReady();
			if (!bodyMeasured)
			{
				ClearMeasuredAimState();
				return;
			}

			m_MeasuredAimActive = true;
			m_MeasuredAimTarget = null;
			m_MeasuredAimPointWorld = Vector3.zero;
			m_MeasuredAimBodyForward = true;
		}

		m_DebugWeaponVisualAimActive = m_MeasuredAimActive;
	}

	private void ClearMeasuredAimState()
	{
		m_MeasuredAimActive = false;
		m_MeasuredAimTarget = null;
		m_MeasuredPointFrame = -1;
		m_MeasuredAimPointWorld = Vector3.zero;
		m_MeasuredAimBodyForward = false;
		m_DebugWeaponVisualAimActive = false;
	}

	public bool HasMeasuredAimForFrame => m_MeasuredAimActive;

	public bool TryGetMeasuredAimPointWorld(out Vector3 _point)
	{
		_point = Vector3.zero;
		if (!m_MeasuredAimActive || m_BarrelTransform == null)
			return false;

		if (m_MeasuredAimBodyForward)
		{
			_point = m_BarrelTransform.position + transform.forward * 10f;
			return true;
		}

		// Цель может двигаться/потерять engageable-точку между троттлинг-кадрами Update:
		// обновляем точку (или frozen-кэш) один раз на кадр, не дублируя запросы спины/кисти.
		if (m_MeasuredAimTarget != null && m_MeasuredPointFrame != Time.frameCount)
		{
			m_MeasuredPointFrame = Time.frameCount;
			if (TryGetAimPointWorld(m_MeasuredAimTarget, out Vector3 livePoint) &&
			    livePoint != Vector3.zero)
				m_MeasuredAimPointWorld = livePoint;
		}
		_point = m_MeasuredAimPointWorld;
		return _point != Vector3.zero;
	}

	private void ApplyWristResidualAssist(bool _force)
	{
		if (!m_ApplyWeaponVisualAim || m_BarrelTransform == null || m_WeaponVisualTransform == null)
		{
			RestoreWristAssist();
			return;
		}

		RefreshMeasuredAimState();
		if (ShouldUseOffscreenFallback())
		{
			RestoreWristAssist();
			ApplyOffscreenFallback();
			return;
		}

		RestoreOffscreenFallback();
		if (!HasMeasuredAimForFrame)
		{
			RestoreWristAssist();
			m_DebugWeaponVisualAimActive = false;
			return;
		}

		m_DebugWeaponVisualAimActive = true;
		if (m_WristAssistFrame == Time.frameCount)
			return;
		m_WristAssistFrame = Time.frameCount;
		RestoreWristApplied();

		if (m_SpineHorizontalAim == null)
			m_SpineHorizontalAim = GetComponent<UnitSpineHorizontalAim>();
		if (m_SpineHorizontalAim != null && m_SpineHorizontalAim.IsAimSuppressedByFacingOrState)
		{
			m_DebugWeaponVisualAimActive = false;
			RestoreWristAssist();
			return;
		}

		Transform hand = m_UnitEquipment != null ? m_UnitEquipment.RightHandAnchor : null;
		if (hand == null || !TryGetMeasuredAimPointWorld(out Vector3 aimPoint))
		{
			RestoreWristAssist();
			return;
		}

		float maxAngle = Mathf.Max(0f, m_WristResidualMaxDegrees);
		if (maxAngle <= 0.0001f)
		{
			RestoreWristAssist();
			return;
		}

		Vector3 currentFwd = GetAimBarrelForward();
		Vector3 dir = aimPoint - m_BarrelTransform.position;
		if (dir.sqrMagnitude < 1e-6f || currentFwd.sqrMagnitude < 1e-6f)
		{
			RestoreWristAssist();
			return;
		}

		float errorAngle = Vector3.Angle(currentFwd, dir);
		float targetAngle = Mathf.Min(errorAngle, maxAngle);
		if (targetAngle <= c_WeaponVisualAimWriteThresholdDegrees ||
		    (!_force && targetAngle <= m_WristResidualMinDegrees))
		{
			m_SmoothedWristAngleDegrees = 0f;
			m_DebugWeaponVisualAimAngleDegrees = 0f;
			return;
		}

		if (_force || m_WeaponVisualAimSmoothTime <= 0.0001f)
			m_SmoothedWristAngleDegrees = targetAngle;
		else
			m_SmoothedWristAngleDegrees = SmoothExp(m_SmoothedWristAngleDegrees, targetAngle, m_WeaponVisualAimSmoothTime);

		float appliedAngle = Mathf.Min(m_SmoothedWristAngleDegrees, maxAngle);
		if (appliedAngle <= c_WeaponVisualAimWriteThresholdDegrees)
		{
			m_DebugWeaponVisualAimAngleDegrees = 0f;
			return;
		}

		Quaternion baseWorld = hand.rotation;
		Quaternion desiredWorld = Quaternion.FromToRotation(currentFwd, dir.normalized) * baseWorld;
		Quaternion appliedWorld = Quaternion.RotateTowards(baseWorld, desiredWorld, appliedAngle);
		m_WristBaseHandWorld = baseWorld;
		m_WristAppliedWorld = appliedWorld;
		m_WristAppliedFrame = Time.frameCount;
		hand.rotation = appliedWorld;
		m_DebugWeaponVisualAimAngleDegrees = Quaternion.Angle(baseWorld, appliedWorld);
	}

	private void ApplyAnimatorAimParameters()
	{
		if (m_Animator != null && m_AimLayerIndex < 0)
			ResolveAimLayerIndices();

		bool logicalReady = m_ReadyHands != null && m_ReadyHands.IsWeaponEquippedAndReady();
		float fireBlend = GetFireCapableAimBlend01();
		Transform target = m_TargetSelector != null ? m_TargetSelector.SelectedTarget : null;
		bool hasTarget = target != null;
		bool hasAimPoint;
		Vector3 aimPoint;
		if (m_RocketLauncherOrder != null &&
		    m_RocketLauncherOrder.HasOrderAimPoint &&
		    m_RocketLauncherOrder.IsBusy)
		{
			aimPoint = m_RocketLauncherOrder.OrderAimPoint;
			hasAimPoint = true;
		}
		else
		{
			hasAimPoint = TryGetAimPointWorld(target, out aimPoint);
		}

		bool stanceBlocks = m_BlockAimDuringStanceTransition && m_BusyState != null && m_BusyState.IsBusy &&
		                    (m_BusyState.Reasons & UnitBusyState.BusyReason.StanceTransition) != 0;

		bool reloadBlocks = m_BlockCombatAimDuringReload &&
		                    m_ReloadController != null &&
		                    m_ReloadController.IsReloadBusy;

		bool throwBlocks = m_GrenadeThrowController != null && m_GrenadeThrowController.IsThrowAnimPlaying;

		bool magazineLoadingBlocks = m_MagazineLoadingController != null && m_MagazineLoadingController.IsLoadingMagazine;

		bool rocketLauncherNeedsAimLayer = ShouldHoldAimLayerForRocketLauncher();
		// Гранатомёт: подъём AimPitch к цели уже на фазе aim (не только fire).
		bool rocketLauncherCombatAim = rocketLauncherNeedsAimLayer &&
		                              hasTarget &&
		                              hasAimPoint &&
		                              m_AimAtVisibleTarget &&
		                              !stanceBlocks &&
		                              !throwBlocks &&
		                              !magazineLoadingBlocks;

		bool combatAim = (m_RequireReadyAndTarget && fireBlend > 0.001f && hasTarget && hasAimPoint && m_AimAtVisibleTarget && !stanceBlocks && !reloadBlocks && !throwBlocks && !magazineLoadingBlocks)
		                 || rocketLauncherCombatAim;
		// Hold DesiredAimPitch / AimPitch float across StanceTransition. Layer weight may still drop.
		bool keepAimPitchDuringStance = stanceBlocks &&
		                                fireBlend > 0.001f &&
		                                hasTarget &&
		                                hasAimPoint &&
		                                m_AimAtVisibleTarget &&
		                                !throwBlocks &&
		                                !magazineLoadingBlocks;
		// Гранатомётный приказ ведёт вертикальное наведение сам, независимо от позы
		// основной винтовки (HighReady/LowReady AimPitch не используют).
		bool aimPitchPose = PoseUsesAimPitch(ResolveAimPointPose()) || rocketLauncherCombatAim;
		// Reload/bolt/mag loading plays authored aim-layer clips; do not track the target with
		// AimPitch/spine while those clips run (the aim layer weight stays 1 for the clips).
		bool aimPitchActive = !reloadBlocks && aimPitchPose && (combatAim || keepAimPitchDuringStance);
		int currentStance = m_Animator != null ? m_Animator.GetInteger(s_Stance) : 0;

		bool canUseAimLayerForStance = currentStance == (int)LocomotionStance.Standing || currentStance == (int)LocomotionStance.Crouch;
		bool reloadNeedsAimLayerClips = m_ReloadController != null && m_ReloadController.IsReloadBusy;
		bool throwNeedsAimLayerClips = m_GrenadeThrowController != null && m_GrenadeThrowController.IsThrowAnimPlaying;
		bool poseWantsAimLayer = PoseUsesAimLayerNow(ResolveAimPointPose());
		if (m_AnimatorWeaponMode == null)
			m_AnimatorWeaponMode = GetComponent<UnitAnimatorWeaponMode>();
		// Layer weight may drop during StanceTransition. DesiredAimPitch / AimPitch float must not
		// (keepAimPitchDuringStance). Coupling them caused +0.18 → 0 → +0.18 after stand↔crouch.
		bool aimLayerHoldForCombat = m_RequireReadyAndTarget && hasTarget && m_AimAtVisibleTarget && poseWantsAimLayer
		                             && !stanceBlocks && !magazineLoadingBlocks && !throwBlocks
		                             && !IsRunOrSprintMoveNow();
		// Any armed combat pose without a selected target still holds the aim body/head overlay.
		// Otherwise the base Walk_Aim_* torso pivot is used while WeaponHold keeps the
		// pose-specific right arm, which leaves the barrel slightly off the body.
		bool aimBodyHoldForPose = m_RequireReadyAndTarget && poseWantsAimLayer && !hasTarget
		                          && !stanceBlocks && !magazineLoadingBlocks && !throwBlocks
		                          && !reloadNeedsAimLayerClips && !rocketLauncherNeedsAimLayer
		                          && !IsRunOrSprintMoveNow();
		bool poseBlendDrivesAimLayer = m_EquippedWeaponPose != null && m_EquippedWeaponPose.IsPoseBlendAnimating;
		float targetLayer = 0f;
		if (canUseAimLayerForStance)
		{
			if (reloadNeedsAimLayerClips || throwNeedsAimLayerClips || rocketLauncherNeedsAimLayer)
				targetLayer = 1f;
			else if (aimLayerHoldForCombat || aimBodyHoldForPose)
				targetLayer = ResolveAimPointLayerWeight();
		}

		if (reloadNeedsAimLayerClips || throwNeedsAimLayerClips || rocketLauncherNeedsAimLayer)
		{
			// Клипы перезарядки/затвора/броска/гранатомёта на Aim_Point_U90-D90; при весе 0 animation events не приходят.
			m_SmoothedLayerWeight = 1f;
			SetAimLayerWeights(1f);

			// Not-ready reload / бросок: нейтральный pitch.
			// Гранатомёт с целью — не обнулять: AimPitch поднимает трубу уже на aim.
			bool forceNeutralPitch = throwNeedsAimLayerClips ||
			                         (!logicalReady && !rocketLauncherCombatAim);
			if (forceNeutralPitch)
			{
				m_SmoothedPitch01 = 0f;
				m_Animator.SetFloat(s_AimPitch, 0f);
			}
		}
		else if (poseBlendDrivesAimLayer)
		{
			m_SmoothedLayerWeight = targetLayer;
			SetAimLayerWeights(m_SmoothedLayerWeight);
		}
		else
		{
			float wSmooth = Mathf.Max(0.0001f, m_LayerWeightSmoothSeconds);
			m_SmoothedLayerWeight = Mathf.MoveTowards(m_SmoothedLayerWeight, targetLayer, Time.deltaTime / wSmooth);
			SetAimLayerWeights(m_SmoothedLayerWeight);
		}

		if (m_SpineHorizontalAim == null)
			m_SpineHorizontalAim = GetComponent<UnitSpineHorizontalAim>();

		bool splitTorsoAim = m_UseSplitTorsoAim &&
		                     m_AimTorsoLayerIndex >= 0 &&
		                     m_SpineHorizontalAim != null &&
		                     aimPitchActive &&
		                     hasAimPoint &&
		                     canUseAimLayerForStance &&
		                     !rocketLauncherNeedsAimLayer;

		float torsoWeightTarget = 0f;
		float torsoWeightStep = Time.deltaTime / Mathf.Max(0.0001f, m_LayerWeightSmoothSeconds);
		m_AimTorsoLayerWeight = Mathf.MoveTowards(m_AimTorsoLayerWeight, torsoWeightTarget, torsoWeightStep);
		if (m_AimTorsoLayerIndex >= 0)
			m_Animator.SetLayerWeight(m_AimTorsoLayerIndex, m_AimTorsoLayerWeight);

		float targetPitch01 = 0f;
		float pitchSmoothUse = m_PitchSmoothTime;
		if (m_SofterAimPitchWhileFiring && combatAim && IsFiringForSteadyAim())
			pitchSmoothUse = Mathf.Max(pitchSmoothUse, m_PitchSmoothTimeWhileFiring);

		bool spineAimActive = false;
		float spineAimTarget = 0f;
		if (aimPitchActive && hasAimPoint && TryResolveAimPitchOrigin(out Vector3 pitchOrigin))
		{
			if (!splitTorsoAim && fireBlend < 0.08f)
				m_SmoothedPitch01 = ReadBarrelPitch01();

			m_DebugAimPointWorld = aimPoint;
			TickDesiredAim(aimPoint, pitchOrigin, combatAim && IsFiringForSteadyAim());
			m_DebugWeaponAimPitchDegrees = m_DesiredAimPitchDegrees;

			if (splitTorsoAim)
			{
				float desiredPitch = m_DesiredAimPitchDegrees + m_AimTrimPitchDegrees;
				spineAimTarget = Mathf.Clamp(desiredPitch, -m_SpineAimMaxDegrees, m_SpineAimMaxDegrees);
				// Вертикаль ведёт процедурная спина/грудь (измеренная ошибка ствола), не Animator-деревья.
				m_AimTorsoPitch01 = 0f;
				spineAimActive = true;
				m_SmoothedPitch01 = 0f;
				m_DebugWalkPitchCompensationDegrees = 0f;
			}
			else
			{
				float walkComp = ResolveWalkPitchCompensationDegrees();
				m_DebugWalkPitchCompensationDegrees = walkComp;
				targetPitch01 = Mathf.Clamp(
					(m_DesiredAimPitchDegrees + walkComp) / c_PitchDegreesMax, -1f, 1f);
				m_AimTorsoPitch01 = 0f;
			}
		}
		else
		{
			m_DebugAimPointWorld = Vector3.zero;
			m_DebugWalkPitchCompensationDegrees = 0f;
			TickDesiredAimIdle(pitchSmoothUse);
			m_AimTorsoPitch01 = 0f;
		}

		if (splitTorsoAim)
		{
			m_SmoothedPitch01 = 0f;
		}
		else if (pitchSmoothUse <= 0.0001f)
		{
			m_SmoothedPitch01 = targetPitch01;
		}
		else
		{
			m_SmoothedPitch01 = SmoothExp(m_SmoothedPitch01, targetPitch01, pitchSmoothUse);
		}

		if (aimBodyHoldForPose)
			m_SmoothedPitch01 = 0f;

		m_Animator.SetFloat(s_AimPitch, m_SmoothedPitch01);
		if (m_AimTorsoLayerIndex >= 0)
			m_Animator.SetFloat(s_AimTorsoPitch, m_AimTorsoPitch01);
		bool facingSuppressed = m_SpineHorizontalAim != null && m_SpineHorizontalAim.IsAimSuppressedByFacingOrState;
		bool spineDebugActive = spineAimActive && !facingSuppressed;
		m_SpineHorizontalAim?.SetCombatAimPitch(
			spineDebugActive ? spineAimTarget : 0f,
			spineDebugActive,
			spineDebugActive ? m_AimTrimYawDegrees : 0f);

		RefreshMeasuredAimState();

		m_DebugCombatAimActive = combatAim;
		m_DebugCurrentStance = currentStance;
		m_DebugSmoothedPitch01 = m_SmoothedPitch01;
		m_DebugAimLayerWeight = m_SmoothedLayerWeight;
		m_DebugSpineAimTargetDegrees = spineAimTarget;
		m_DebugAimTrimPitchDegrees = m_AimTrimPitchDegrees;
		m_DebugAimTrimYawDegrees = m_AimTrimYawDegrees;
		m_DebugAimTorsoPitch01 = m_AimTorsoPitch01;
		m_DebugAimTorsoLayerWeight = m_AimTorsoLayerWeight;
	}

	private Vector3 GetAimBarrelForward()
	{
		if (m_WeaponVisualTransform != null)
			return m_WeaponVisualTransform.forward;
		if (m_BarrelTransform != null)
			return m_BarrelTransform.forward;
		return Vector3.forward;
	}

	private float ReadBarrelPitch01()
	{
		if (m_BarrelTransform == null)
			return 0f;

		Vector3 dir = GetAimBarrelForward();
		float horiz = Mathf.Sqrt(dir.x * dir.x + dir.z * dir.z);
		if (horiz < 1e-6f && Mathf.Abs(dir.y) < 1e-6f)
			return 0f;

		float pitchDeg = Mathf.Atan2(dir.y, horiz) * Mathf.Rad2Deg;
		pitchDeg = Mathf.Clamp(pitchDeg, -c_PitchDegreesMax, c_PitchDegreesMax);
		return pitchDeg / c_PitchDegreesMax;
	}

	private Vector3 GetTargetAimPointWorld(Transform _targetRoot)
	{
		if (_targetRoot != null && m_TargetSelector != null && _targetRoot == m_TargetSelector.SelectedTarget)
			return TryGetAimPointWorld(_targetRoot, out Vector3 aimPoint) ? aimPoint : Vector3.zero;

		if (_targetRoot != null && _targetRoot.TryGetComponent(out UnitVision uv))
		{
			if (UnitBodyHitZoneVisionUtility.TryGetCombinedBounds(uv.BodyHitZones, out Bounds combined))
				return combined.center;

			if (uv.BodyCollider != null)
				return uv.BodyCollider.bounds.center;
		}

		return _targetRoot != null ? _targetRoot.position + Vector3.up * 1.2f : Vector3.zero;
	}

	private bool TryGetAimPointWorld(Transform _targetRoot, out Vector3 _aimPoint)
	{
		_aimPoint = Vector3.zero;
		if (_targetRoot == null)
		{
			ClearLastValidAimPoint();
			return false;
		}

		if (m_TargetSelector == null || m_TargetSelector.SelectedTarget != _targetRoot)
			return false;

		if (m_LastValidAimPointTarget != _targetRoot)
		{
			m_LastValidAimPointTarget = _targetRoot;
			m_LastValidAimPointWorld = Vector3.zero;
			m_HasLastValidAimPoint = false;
		}

		if (m_TargetSelector.TryGetEngageableAimPointWorld(out Vector3 liveAimPoint) &&
		    liveAimPoint.sqrMagnitude > 1e-6f)
		{
			CacheLastValidAimPoint(_targetRoot, liveAimPoint);
			_aimPoint = liveAimPoint;
			return true;
		}

		if (m_HasLastValidAimPoint)
		{
			_aimPoint = m_LastValidAimPointWorld;
			return true;
		}

		Vector3 storedAimPoint = m_TargetSelector.SelectedAimPointWorld;
		if (storedAimPoint.sqrMagnitude > 1e-6f)
		{
			CacheLastValidAimPoint(_targetRoot, storedAimPoint);
			_aimPoint = storedAimPoint;
			return true;
		}

		return false;
	}

	private void CacheLastValidAimPoint(Transform _target, Vector3 _aimPoint)
	{
		if (_target == null || _aimPoint.sqrMagnitude < 1e-6f)
			return;

		m_LastValidAimPointTarget = _target;
		m_LastValidAimPointWorld = _aimPoint;
		m_HasLastValidAimPoint = true;
	}

	private void ClearLastValidAimPoint()
	{
		m_LastValidAimPointTarget = null;
		m_LastValidAimPointWorld = Vector3.zero;
		m_HasLastValidAimPoint = false;
	}

	private bool IsFiringForSteadyAim()
	{
		return m_FireController != null && m_FireController.IsFiringCommandActive;
	}

	private void ResetWeaponModelCorrectionDebug()
	{
		m_SmoothedWeaponYawDegrees = 0f;
		m_SmoothedWeaponPitchDegrees = 0f;
		m_WeaponYawVelocity = 0f;
		m_SmoothedPointAimDegrees = 0f;
		m_PointAimAxisWorld = Vector3.up;
		m_DebugWeaponYawErrorDegrees = 0f;
		m_DebugWeaponPitchErrorDegrees = 0f;
		m_DebugWeaponYawAppliedDegrees = 0f;
		m_DebugWeaponPitchAppliedDegrees = 0f;
	}

	private static float SignedAngleOnPlane(Vector3 _from, Vector3 _to, Vector3 _planeNormal)
	{
		Vector3 fromProjected = Vector3.ProjectOnPlane(_from, _planeNormal);
		Vector3 toProjected = Vector3.ProjectOnPlane(_to, _planeNormal);
		if (fromProjected.sqrMagnitude < 1e-6f || toProjected.sqrMagnitude < 1e-6f)
			return 0f;

		fromProjected.Normalize();
		toProjected.Normalize();
		return Vector3.SignedAngle(fromProjected, toProjected, _planeNormal);
	}

	private static float SmoothExp(float _current, float _target, float _smoothTime)
	{
		if (_smoothTime <= 0.0001f)
			return _target;
		float t = 1f - Mathf.Exp(-Time.deltaTime / _smoothTime);
		return Mathf.Lerp(_current, _target, t);
	}

	private static float SmoothExpAngle(float _current, float _target, float _smoothTime)
	{
		if (_smoothTime <= 0.0001f)
			return _target;
		float t = 1f - Mathf.Exp(-Time.deltaTime / _smoothTime);
		return Mathf.LerpAngle(_current, _target, t);
	}
	#endregion
}
