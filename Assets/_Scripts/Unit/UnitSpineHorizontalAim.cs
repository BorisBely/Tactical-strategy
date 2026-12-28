using UnityEngine;

/// <summary>
/// Measured barrel feedback on Spine_01 / Spine_02 / Spine_03: corrects the torso with a
/// clamped quaternion from actual barrel error (yaw ±35°, pitch ±70°); lean is applied before
/// the measurement. Without measured aim, target follow still uses Spine_01 / Spine_02 yaw
/// (+ optional pitch) within the same yaw limit; at the limit the root recenters on the target.
/// Does not write equipped weapon local TRS — that is <see cref="UnitEquippedWeaponPose"/> BASE.
/// Not Aim_Point; animation supplies pose/grip only. Combat shoot walk leaves yaw to
/// barrel-centric root facing. HighReady / LowReady keep AimPitch neutral.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-10)]
public sealed class UnitSpineHorizontalAim : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private Animator m_Animator;
	[SerializeField] private TargetSelector m_TargetSelector;
	[SerializeField] private UnitWeaponReadyHandsLayer m_ReadyHands;
	[SerializeField] private UnitAnimatorStance m_Stance;
	[SerializeField] private UnitBusyState m_BusyState;
	[SerializeField] private UnitRagdollController m_RagdollController;
	[SerializeField] private UnitGrenadeThrowController m_GrenadeThrowController;
	[SerializeField] private UnitFallenDragController m_FallenDragController;
	[SerializeField] private UnitFiremanCarryController m_FiremanCarryController;
	[SerializeField] private VehiclePassengerState m_VehiclePassengerState;
	[SerializeField] private RtsUnitMember m_RtsMember;
	[SerializeField] private UnitClickToMove m_ClickToMove;
	[SerializeField] private UnitNavLocomotionDriver m_LocomotionDriver;
	[SerializeField] private UnitEquipment m_Equipment;
	[SerializeField] private UnitWeaponReloadController m_ReloadController;
	[SerializeField] private UnitEquippedWeaponPose m_EquippedWeaponPose;
	[SerializeField] private UnitWeaponAiming m_WeaponAiming;

	[Header("Bones")]
	[SerializeField] private Transform m_Spine01;
	[SerializeField] private Transform m_Spine02;
	[SerializeField] private Transform m_Spine03;
	[Tooltip("Доля суммарного yaw на Spine_01 (остальное — Spine_02).")]
	[SerializeField, Range(0f, 1f)] private float m_Spine01Weight = 0.35f;
	[Tooltip("Доля остатка, уходящая в Spine_03/UpperChest (остальное — Spine_02).")]
	[SerializeField, Range(0f, 1f)] private float m_Spine03Share = 0.5f;

	[Header("Limits")]
	[Tooltip("Максимальный суммарный yaw торса относительно корня (градусы).")]
	[SerializeField, Range(5f, 70f)] private float m_MaxAbsorbDegrees = 35f;
	[Tooltip("Сглаживание поворота спины (сек). Экспонента без перелёта — SmoothDamp давал рывок туда-обратно.")]
	[SerializeField, Min(0.01f)] private float m_YawSmoothTime = 0.13f;
	[Tooltip("Пока |угол корень→цель| больше лимита — корень выравнивается на цель до этого порога.")]
	[SerializeField, Range(0.5f, 10f)] private float m_RecenterCompleteDegrees = 2.5f;
	[Tooltip("Не крутить спину во время StanceTransition.")]
	[SerializeField] private bool m_BlockDuringStanceTransition = true;

	[Header("Combat walk pitch")]
	[Tooltip("Максимальный pitch торса на шаге HipFireWalk без aim-цели (closed-loop к neutral pitch). Когда aim solver активен, pitch ведёт к цели.")]
	[SerializeField, Range(5f, 30f)] private float m_MaxHipFireWalkPitchDegrees = 18f;
	[Tooltip("Neutral world barrel pitch on HipFire crouch walk without an aim target. Closed-loop holds this, not the target elevation.")]
	[SerializeField, Range(0f, 12f)] private float m_HipFireWalkBarrelLiftCrouch = 5f;
	[Tooltip("Neutral world barrel pitch on HipFire standing walk without an aim target. Closed-loop holds this, not the target elevation.")]
	[SerializeField, Range(0f, 12f)] private float m_HipFireWalkBarrelLiftStand = 4f;
	[Tooltip("Максимальный yaw торса на стоячем HipFire-шаге, чтобы выровнять ствол с телом.")]
	[SerializeField, Range(5f, 25f)] private float m_MaxHipFireWalkYawDegrees = 14f;
	[SerializeField, Min(0.01f)] private float m_PitchSmoothTime = 0.13f;
	[Tooltip("Максимальный pitch процедурной спины/груди по измеренной ошибке ствола (Aiming/HipFire).")]
	[SerializeField, Range(10f, 85f)] private float m_MaxMeasuredPitchDegrees = 70f;

	[Header("Combat aim pitch")]
	[Tooltip("Максимальный pitch торса в боевом прицеле. Выше угла включаются U90/D90 деревья торса.")]
	[SerializeField, Range(10f, 75f)] private float m_MaxCombatAimPitchDegrees = 45f;
	[Tooltip("Максимальный yaw-trim торса по остаточной ошибке ствола.")]
	[SerializeField, Range(0f, 15f)] private float m_MaxCombatAimYawTrimDegrees = 6f;

	[Header("Debug")]
	[SerializeField] private bool m_DebugIsActive;
	[SerializeField] private bool m_DebugWantsRootRecenter;
	[SerializeField] private float m_DebugBodyToTargetYaw;
	[SerializeField] private float m_DebugSmoothedSpineYaw;
	[SerializeField] private float m_DebugSmoothedSpinePitch;
	#endregion

	#region Private Fields
	private float m_SmoothedSpineYaw;
	private float m_SmoothedSpinePitch;
	private bool m_IsRecentering;
	private bool m_BonesResolved;
	private bool m_ReferencesResolved;
	private float m_LastRootYaw;
	private bool m_HasLastRootYaw;
	private UnitSpineLean m_SpineLean;
	private bool m_SpineLeanResolved;
	private UnitPresentationHub m_PresentationHub;
	private bool m_AimAllowedThisFrame;
	private bool m_CombatAimPitchActive;
	private float m_CombatAimPitchTargetDegrees;
	private float m_CombatAimYawTrimDegrees;
	private float m_NaturalBarrelYawOffsetDegrees;
	private bool m_HasNaturalBarrelYawOffset;
	private bool m_HasAimBoneState;
	private Quaternion m_PreAimSpine01Local = Quaternion.identity;
	private Quaternion m_PreAimSpine02Local = Quaternion.identity;
	private Quaternion m_PreAimSpine03Local = Quaternion.identity;
	private Quaternion m_PostAimSpine01Local = Quaternion.identity;
	private Quaternion m_PostAimSpine02Local = Quaternion.identity;
	private Quaternion m_PostAimSpine03Local = Quaternion.identity;
	#endregion

	#region Public Properties
	/// <summary>Спина управляет горизонталью engage (корень крутится только при recenter).</summary>
	public bool IsActive => m_DebugIsActive;

	/// <summary>Нужно выровнять корень на цель, чтобы спина вернулась к 0°.</summary>
	public bool WantsRootRecenter => m_DebugIsActive && m_IsRecentering;

	public float MaxAbsorbDegrees => m_MaxAbsorbDegrees;
	public float CurrentAbsorbedYawDegrees => m_SmoothedSpineYaw;
	public float CurrentAbsorbedPitchDegrees => m_SmoothedSpinePitch;
	public float BodyToTargetYawDegrees => m_DebugBodyToTargetYaw;
	public bool IsSaturated =>
		m_DebugIsActive && Mathf.Abs(m_SmoothedSpineYaw) >= m_MaxAbsorbDegrees - 0.5f;
	public bool CombatAimPitchActive => m_CombatAimPitchActive;
	public float CombatAimPitchTargetDegrees => m_CombatAimPitchTargetDegrees;
	/// <summary>Натуральное смещение ствола относительно корпуса (градусы) до процедурной доводки.</summary>
	public float NaturalBarrelYawOffsetDegrees => m_HasNaturalBarrelYawOffset ? m_NaturalBarrelYawOffsetDegrees : 0f;

	/// <summary>Наведение спиной/грудью запрещено намеренным facing/состоянием (ручной/route-facing, prone и т.п.).</summary>
	public bool IsAimSuppressedByFacingOrState => TryGetFacingOrStateSuppression(out _);

	private bool TryGetFacingOrStateSuppression(out string _reason)
	{
		EnsureReferencesResolved();
		if (m_RagdollController != null && m_RagdollController.ShouldBlockWeaponPoseScripts)
		{
			_reason = "ragdoll";
			return true;
		}
		if (m_VehiclePassengerState != null && m_VehiclePassengerState.IsVehicleReady)
		{
			_reason = "vehicle";
			return true;
		}
		if (m_EquippedWeaponPose != null && m_EquippedWeaponPose.IsCoverHidden)
		{
			_reason = "coverHide";
			return true;
		}
		if (m_EquippedWeaponPose != null && m_EquippedWeaponPose.IsCoverOverhead)
		{
			_reason = "coverOverhead";
			return true;
		}
		if (m_FallenDragController != null && m_FallenDragController.IsDragging)
		{
			_reason = "drag";
			return true;
		}
		if (m_FiremanCarryController != null && m_FiremanCarryController.IsCarryingFallen)
		{
			_reason = "carry";
			return true;
		}
		if (m_GrenadeThrowController != null &&
		    (m_GrenadeThrowController.IsAiming || m_GrenadeThrowController.IsThrowAnimPlaying))
		{
			_reason = "grenade";
			return true;
		}
		if (m_BlockDuringStanceTransition && m_BusyState != null && m_BusyState.IsBusy &&
		    (m_BusyState.Reasons & UnitBusyState.BusyReason.StanceTransition) != 0)
		{
			_reason = "stance";
			return true;
		}
		if (m_Stance != null && m_Stance.CurrentStance == LocomotionStance.Prone)
		{
			_reason = "prone";
			return true;
		}
		if (m_RtsMember != null &&
		    m_RtsMember.IsRotatingToRouteFacing &&
		    !m_RtsMember.ShouldYieldRouteFacingToCombatTarget)
		{
			_reason = "routeFacing";
			return true;
		}
		if (m_RtsMember != null && m_RtsMember.IsManualBarrelFacingActive)
		{
			_reason = "manualBarrel";
			return true;
		}
		if (IsRunOrSprintActive())
		{
			_reason = "runSprint";
			return true;
		}
		_reason = "ok";
		return false;
	}

	/// <summary>Vertical aim target from the weapon solver. Spine is the small-angle writer and final trim.</summary>
	public void SetCombatAimPitch(float _pitchDegrees, bool _active, float _yawTrimDegrees)
	{
		m_CombatAimPitchActive = _active;
		float maxPitch = Mathf.Max(1f, m_MaxCombatAimPitchDegrees);
		m_CombatAimPitchTargetDegrees = _active
			? Mathf.Clamp(_pitchDegrees, -maxPitch, maxPitch)
			: 0f;
		float maxYawTrim = Mathf.Max(0f, m_MaxCombatAimYawTrimDegrees);
		m_CombatAimYawTrimDegrees = _active
			? Mathf.Clamp(_yawTrimDegrees, -maxYawTrim, maxYawTrim)
			: 0f;
	}

	public string FormatFacingDebugLine()
	{
		if (m_DebugIsActive)
		{
			return $"spine=ON absorb={m_SmoothedSpineYaw:F1}/{m_MaxAbsorbDegrees:F0} " +
			       $"pitch={m_SmoothedSpinePitch:F1}/{m_MaxCombatAimPitchDegrees:F0} " +
			       $"aimPitch={(m_CombatAimPitchActive ? 1 : 0)} trimYaw={m_CombatAimYawTrimDegrees:F1} " +
			       $"recenter={(m_IsRecentering ? 1 : 0)} body↔target={m_DebugBodyToTargetYaw:F1}°";
		}

		TryGetSpineSkipReason(out string reason);
		return $"spine=off reason={reason} body↔target={m_DebugBodyToTargetYaw:F1}°";
	}
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		EnsureReferencesResolved();
		ResolveBones();
		m_SpineLean = GetComponent<UnitSpineLean>();
	}

	private void OnDisable()
	{
		m_SmoothedSpineYaw = 0f;
		m_SmoothedSpinePitch = 0f;
		m_IsRecentering = false;
		m_HasLastRootYaw = false;
		m_DebugIsActive = false;
		m_DebugWantsRootRecenter = false;
		m_DebugBodyToTargetYaw = 0f;
		m_DebugSmoothedSpineYaw = 0f;
		m_DebugSmoothedSpinePitch = 0f;
		m_CombatAimPitchActive = false;
		m_CombatAimPitchTargetDegrees = 0f;
		m_CombatAimYawTrimDegrees = 0f;
	}

	private void Update()
	{
		if (IsRagdollPoseBlocked())
		{
			ResetStateForRagdoll();
			return;
		}

		// ClickToMove читает WantsRootRecenter в Update — флаг считаем до поворота корня.
		EvaluateRecenterFlag();

		if (m_PresentationHub == null)
			m_PresentationHub = UnitPresentationHub.Ensure(gameObject);
		UnitPresentationHub hub = m_PresentationHub;
		// Spine rotation is a persistent pose, like hand IK: skipping LateUpdate releases it
		// back to the animator and causes visible oscillation at throttled LOD bands.
		// Only VeryFar disables the pose; UnitWeaponAiming still owns the throttled aim clock.
		m_AimAllowedThisFrame = hub == null || PresentationLodPolicy.AllowsAim(hub.LodBand);
		if (!m_AimAllowedThisFrame)
			return;

		if (m_SpineLean == null)
			m_SpineLean = GetComponent<UnitSpineLean>();
		m_SpineLean?.EvaluateLeanNow();
	}

	private void LateUpdate()
	{
		if (IsRagdollPoseBlocked())
		{
			ResetStateForRagdoll();
			return;
		}

		if (!m_AimAllowedThisFrame)
		{
			if (m_HasAimBoneState)
			{
				if (!m_BonesResolved)
					ResolveBones();
				RestoreMeasuredBoneBaseIfUnchanged();
			}
			return;
		}
		if (!m_BonesResolved)
			ResolveBones();
		if (!m_BonesResolved)
			return;

		if (m_SpineLean == null)
			m_SpineLean = GetComponent<UnitSpineLean>();

		// Если Animator не перезаписал кости (culling/оффскрин), снимаем прошлую
		// измеренную поправку (включая lean), чтобы кадр начинался с чистой базы анимации.
		RestoreMeasuredBoneBaseIfUnchanged();

		if (m_EquippedWeaponPose != null && (m_EquippedWeaponPose.IsCoverHidden || m_EquippedWeaponPose.IsCoverOverhead))
		{
			ResetForCoverHide();
			return;
		}

		if (m_WeaponAiming == null)
			m_WeaponAiming = GetComponent<UnitWeaponAiming>();
		if (m_WeaponAiming != null)
			m_WeaponAiming.RefreshMeasuredAimState();
		bool measuredApplied = false;
		if (m_WeaponAiming != null &&
		    m_WeaponAiming.TryGetMeasuredAimPointWorld(out Vector3 measuredAimPoint) &&
		    !IsAimSuppressedByFacingOrState)
		{
			CaptureMeasuredBoneBase();
			// Наклон корпуса — часть позы, которую надо учесть до замера ствола.
			m_SpineLean?.ApplyLatePose();
			measuredApplied = TryApplyMeasuredBarrelAim(measuredAimPoint);
			if (measuredApplied)
				StoreMeasuredBonePostState();
			else
				RestoreCapturedBoneBase();
		}

		if (!measuredApplied)
		{
			// Корень уже повернулся в Update: снимаем этот yaw со спины, чтобы грудь не улетела вместе с ногами.
			CompensateSpineForRootYaw();
			EvaluateSpineYawAfterRootFacing();
			ApplySpineYaw(m_SmoothedSpineYaw);
			EvaluateSpinePitchForCombatWalk();
			ApplySpinePitch(m_SmoothedSpinePitch);

			m_SpineLean?.ApplyLatePose();
		}
	}
	#endregion

	#region Private Methods
	private bool IsRagdollPoseBlocked()
	{
		EnsureReferencesResolved();
		return m_RagdollController != null && m_RagdollController.ShouldBlockWeaponPoseScripts;
	}

	private void ResetForCoverHide()
	{
		m_SmoothedSpineYaw = 0f;
		m_SmoothedSpinePitch = 0f;
		m_CombatAimPitchActive = false;
		m_CombatAimPitchTargetDegrees = 0f;
		m_CombatAimYawTrimDegrees = 0f;
		m_IsRecentering = false;
		m_HasLastRootYaw = false;
		m_DebugIsActive = false;
		m_DebugWantsRootRecenter = false;
		if (m_HasAimBoneState)
		{
			RestoreCapturedBoneBase();
			m_HasAimBoneState = false;
		}

		m_SpineLean?.ApplyLatePose();
	}

	private void ResetStateForRagdoll()
	{
		if (m_HasAimBoneState &&
		    (m_RagdollController == null || !m_RagdollController.IsRagdollActive))
			RestoreCapturedBoneBase();
		m_HasAimBoneState = false;
		m_CombatAimPitchActive = false;
		m_CombatAimPitchTargetDegrees = 0f;
		m_CombatAimYawTrimDegrees = 0f;
		m_NaturalBarrelYawOffsetDegrees = 0f;
		m_HasNaturalBarrelYawOffset = false;
		m_SmoothedSpineYaw = 0f;
		m_SmoothedSpinePitch = 0f;
		m_IsRecentering = false;
		m_HasLastRootYaw = false;
		m_AimAllowedThisFrame = false;
		m_DebugIsActive = false;
		m_DebugWantsRootRecenter = false;
		m_DebugBodyToTargetYaw = 0f;
		m_DebugSmoothedSpineYaw = 0f;
		m_DebugSmoothedSpinePitch = 0f;
		if (!m_SpineLeanResolved)
		{
			if (m_SpineLean == null)
				m_SpineLean = GetComponent<UnitSpineLean>();
			m_SpineLeanResolved = true;
		}
		m_SpineLean?.ResetForRagdoll();
	}

	private static bool QuaternionNearEqual(Quaternion _a, Quaternion _b)
	{
		return Mathf.Abs(Quaternion.Dot(_a, _b)) > 0.999999f;
	}

	private void CaptureMeasuredBoneBase()
	{
		if (m_Spine01 != null)
			m_PreAimSpine01Local = m_Spine01.localRotation;
		if (m_Spine02 != null)
			m_PreAimSpine02Local = m_Spine02.localRotation;
		if (m_Spine03 != null)
			m_PreAimSpine03Local = m_Spine03.localRotation;
	}

	private void RestoreCapturedBoneBase()
	{
		if (m_Spine01 != null)
			m_Spine01.localRotation = m_PreAimSpine01Local;
		if (m_Spine02 != null)
			m_Spine02.localRotation = m_PreAimSpine02Local;
		if (m_Spine03 != null)
			m_Spine03.localRotation = m_PreAimSpine03Local;
	}

	private void StoreMeasuredBonePostState()
	{
		if (m_Spine01 != null)
			m_PostAimSpine01Local = m_Spine01.localRotation;
		if (m_Spine02 != null)
			m_PostAimSpine02Local = m_Spine02.localRotation;
		if (m_Spine03 != null)
			m_PostAimSpine03Local = m_Spine03.localRotation;
		m_HasAimBoneState = true;
	}

	private void RestoreMeasuredBoneBaseIfUnchanged()
	{
		if (!m_HasAimBoneState)
			return;

		bool unchanged =
			(m_Spine01 == null || QuaternionNearEqual(m_Spine01.localRotation, m_PostAimSpine01Local)) &&
			(m_Spine02 == null || QuaternionNearEqual(m_Spine02.localRotation, m_PostAimSpine02Local)) &&
			(m_Spine03 == null || QuaternionNearEqual(m_Spine03.localRotation, m_PostAimSpine03Local));
		if (unchanged)
			RestoreCapturedBoneBase();
		m_HasAimBoneState = false;
	}

	/// <summary>
	/// Наводит ствол измеренной ошибкой по цепочке Spine_01/Spine_02/(Spine_03) вокруг
	/// корневых осей. Оружие в кисти не вращается; анимация даёт только базу позы.
	/// </summary>
	private bool TryApplyMeasuredBarrelAim(Vector3 _aimPointWorld)
	{
		if (m_Equipment == null)
			m_Equipment = GetComponent<UnitEquipment>();
		EquippedWeapon weapon = m_Equipment != null ? m_Equipment.EquippedWeapon : null;
		if (weapon == null)
			return false;

		Transform barrel = weapon.BarrelTransform;
		if (barrel == null)
			return false;

		Vector3 fwd = weapon.AimForward;
		Vector3 dir = _aimPointWorld - barrel.position;
		if (fwd.sqrMagnitude < 1e-6f || dir.sqrMagnitude < 1e-6f)
			return false;

		Vector3 bodyXZ = transform.forward;
		bodyXZ.y = 0f;
		Vector3 barrelXZ = fwd;
		barrelXZ.y = 0f;
		if (bodyXZ.sqrMagnitude > 1e-6f && barrelXZ.sqrMagnitude > 1e-6f)
		{
			m_NaturalBarrelYawOffsetDegrees = Vector3.SignedAngle(bodyXZ.normalized, barrelXZ.normalized, Vector3.up);
			m_HasNaturalBarrelYawOffset = true;
		}
		else
		{
			m_HasNaturalBarrelYawOffset = false;
		}

		float baseYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
		float baseHoriz = Mathf.Sqrt(fwd.x * fwd.x + fwd.z * fwd.z);
		float basePitch = Mathf.Atan2(fwd.y, Mathf.Max(1e-6f, baseHoriz)) * Mathf.Rad2Deg;

		float targetHoriz = Mathf.Sqrt(dir.x * dir.x + dir.z * dir.z);
		float targetYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
		float targetPitch = Mathf.Atan2(dir.y, Mathf.Max(1e-6f, targetHoriz)) * Mathf.Rad2Deg;
		float yawError = Mathf.DeltaAngle(baseYaw, targetYaw);
		float pitchError = targetPitch - basePitch;

		float maxYaw = Mathf.Max(1f, m_MaxAbsorbDegrees);
		float maxPitch = Mathf.Max(1f, m_MaxMeasuredPitchDegrees);
		float clampedYaw = Mathf.Clamp(yawError, -maxYaw, maxYaw);
		float clampedPitch = Mathf.Clamp(pitchError, -maxPitch, maxPitch);
		// Прямая поправка по измеренной ошибке: каждый кадр аниматор сбрасывает позу,
		// поэтому угол — чистая коррекция к анимационной базе (без инерции/накопления).
		m_SmoothedSpineYaw = clampedYaw;
		m_SmoothedSpinePitch = clampedPitch;
		m_DebugSmoothedSpineYaw = m_SmoothedSpineYaw;
		m_DebugSmoothedSpinePitch = m_SmoothedSpinePitch;

		// Каждый кадр аниматор сбрасывает позу, поэтому применяется сглаженная
		// абсолютная поправка к анимационной базе (без накопления между кадрами).
		float desiredYaw = baseYaw + m_SmoothedSpineYaw;
		float desiredPitch = Mathf.Clamp(basePitch + m_SmoothedSpinePitch, -89.5f, 89.5f);
		float yawRad = desiredYaw * Mathf.Deg2Rad;
		float pitchRad = desiredPitch * Mathf.Deg2Rad;
		float cosPitch = Mathf.Cos(pitchRad);
		Vector3 desiredDirection = new Vector3(
			cosPitch * Mathf.Sin(yawRad),
			Mathf.Sin(pitchRad),
			cosPitch * Mathf.Cos(yawRad));
		Quaternion aimRotation = Quaternion.FromToRotation(fwd.normalized, desiredDirection);
		ApplySpineWorldRotation(aimRotation);
		return true;
	}

	private void ApplySpineWorldRotation(Quaternion _rotation)
	{
		float w1 = Mathf.Clamp01(m_Spine01Weight);
		float remaining = 1f - w1;
		float w2 = remaining;
		float w3 = 0f;
		if (m_Spine03 != null && remaining > 0.0001f)
		{
			w3 = remaining * Mathf.Clamp01(m_Spine03Share);
			w2 = remaining - w3;
		}

		if (m_Spine01 != null && w1 > 0.0001f)
			m_Spine01.rotation = Quaternion.Slerp(Quaternion.identity, _rotation, w1) * m_Spine01.rotation;
		if (m_Spine02 != null && w2 > 0.0001f)
			m_Spine02.rotation = Quaternion.Slerp(Quaternion.identity, _rotation, w2) * m_Spine02.rotation;
		if (m_Spine03 != null && w3 > 0.0001f)
			m_Spine03.rotation = Quaternion.Slerp(Quaternion.identity, _rotation, w3) * m_Spine03.rotation;
	}

	private void EnsureReferencesResolved()
	{
		if (m_ReferencesResolved)
			return;
		m_ReferencesResolved = true;
		ResolveReferences();
	}

	private void ResolveReferences()
	{
		if (m_Animator == null)
			m_Animator = GetComponentInChildren<Animator>();
		ResolveTargetSelector();
		if (m_ReadyHands == null)
			m_ReadyHands = GetComponent<UnitWeaponReadyHandsLayer>();
		if (m_Stance == null)
			m_Stance = GetComponent<UnitAnimatorStance>();
		if (m_BusyState == null)
			m_BusyState = GetComponent<UnitBusyState>();
		if (m_RagdollController == null)
			m_RagdollController = GetComponent<UnitRagdollController>();
		if (m_GrenadeThrowController == null)
			m_GrenadeThrowController = GetComponent<UnitGrenadeThrowController>();
		if (m_FallenDragController == null)
			m_FallenDragController = GetComponent<UnitFallenDragController>();
		if (m_FiremanCarryController == null)
			m_FiremanCarryController = GetComponent<UnitFiremanCarryController>();
		if (m_VehiclePassengerState == null)
			m_VehiclePassengerState = GetComponent<VehiclePassengerState>();
		if (m_RtsMember == null)
			m_RtsMember = GetComponent<RtsUnitMember>();
		if (m_ClickToMove == null)
			m_ClickToMove = GetComponent<UnitClickToMove>();
		if (m_LocomotionDriver == null)
			m_LocomotionDriver = GetComponent<UnitNavLocomotionDriver>();
		if (m_Equipment == null)
			m_Equipment = GetComponent<UnitEquipment>();
		if (m_ReloadController == null)
			m_ReloadController = GetComponent<UnitWeaponReloadController>();
		if (m_EquippedWeaponPose == null)
			m_EquippedWeaponPose = GetComponent<UnitEquippedWeaponPose>();
		if (m_WeaponAiming == null)
			m_WeaponAiming = GetComponent<UnitWeaponAiming>();
	}

	private void ResolveTargetSelector()
	{
		if (m_TargetSelector == null)
			m_TargetSelector = GetComponent<TargetSelector>();
	}

	private void ResolveBones()
	{
		m_BonesResolved = false;
		if (m_Animator == null)
			return;

		if (m_Spine01 == null)
		{
			m_Spine01 = m_Animator.GetBoneTransform(HumanBodyBones.Spine);
			if (m_Spine01 == null)
				m_Spine01 = FindChildRecursive(transform, "Spine_01");
		}

		if (m_Spine02 == null)
		{
			m_Spine02 = m_Animator.GetBoneTransform(HumanBodyBones.Chest);
			if (m_Spine02 == null)
				m_Spine02 = FindChildRecursive(transform, "Spine_02");
		}

		if (m_Spine03 == null)
		{
			m_Spine03 = m_Animator.GetBoneTransform(HumanBodyBones.UpperChest);
			if (m_Spine03 == null)
				m_Spine03 = FindChildRecursive(transform, "Spine_03");
			if (m_Spine03 != null && m_Spine02 != null && !m_Spine03.IsChildOf(m_Spine02))
				m_Spine03 = null;
		}

		m_BonesResolved = m_Spine01 != null && m_Spine02 != null;
	}

	private void EvaluateRecenterFlag()
	{
		bool canAim = CanUseSpineAim(out float bodyToTargetYaw);
		m_DebugBodyToTargetYaw = bodyToTargetYaw;
		if (!canAim)
		{
			m_DebugIsActive = false;
			m_IsRecentering = false;
			m_DebugWantsRootRecenter = false;
			return;
		}

		m_DebugIsActive = true;
		// Barrel-centric walk keeps the body offset from the target on purpose.
		// Recenter would stick forever at ~18° body↔target and starve aimQuality.
		if (IsCombatShootWalkNow())
		{
			m_IsRecentering = false;
			m_DebugWantsRootRecenter = false;
			return;
		}

		UpdateRecenterState(bodyToTargetYaw);
		m_DebugWantsRootRecenter = m_IsRecentering;
	}

	private void EvaluateSpineYawAfterRootFacing()
	{
		bool canAim = CanUseSpineAim(out float bodyToTargetYaw);
		m_DebugBodyToTargetYaw = bodyToTargetYaw;
		if (!canAim || IsCombatShootWalkNow())
		{
			float walkSpineTarget = 0f;
			// Standing HipFire walk without a target: cancel clip yaw so the bore tracks the body.
			// Crouch keeps 0 — root already barrel-aligns when a target exists.
			// PointAim / Aiming walk with a target: spine stays 0; root owns barrel-centric yaw.
			if (IsHipFireWalkNow() &&
			    IsStandingNow() &&
			    !canAim &&
			    TryGetBodyBarrelYawOffset(out float bodyBarrelYaw))
			{
				float maxYaw = Mathf.Max(1f, m_MaxHipFireWalkYawDegrees);
				walkSpineTarget = Mathf.Clamp(-bodyBarrelYaw, -maxYaw, maxYaw);
			}

			SmoothSpineYawToward(walkSpineTarget);
			m_DebugSmoothedSpineYaw = m_SmoothedSpineYaw;
			return;
		}

		float maxAbsorb = Mathf.Max(1f, m_MaxAbsorbDegrees);
		m_SmoothedSpineYaw = Mathf.Clamp(m_SmoothedSpineYaw, -maxAbsorb, maxAbsorb);
		float yawTrim = m_CombatAimPitchActive ? m_CombatAimYawTrimDegrees : 0f;
		float spineTarget = Mathf.Clamp(bodyToTargetYaw + yawTrim, -maxAbsorb, maxAbsorb);
		SmoothSpineYawToward(spineTarget);
		m_DebugSmoothedSpineYaw = m_SmoothedSpineYaw;
	}

	private void CompensateSpineForRootYaw()
	{
		float rootYaw = transform.eulerAngles.y;
		if (!m_HasLastRootYaw)
		{
			m_LastRootYaw = rootYaw;
			m_HasLastRootYaw = true;
			return;
		}

		float rootDelta = Mathf.DeltaAngle(m_LastRootYaw, rootYaw);
		m_LastRootYaw = rootYaw;
		if (Mathf.Abs(rootDelta) < 0.0001f)
			return;

		// Peel root yaw off the torso only during idle recenter. Combat shoot walk yaws the
		// whole unit on purpose; without a target the peel lags ~8° and looks like a side pull.
		if (!m_DebugIsActive || IsCombatShootWalkNow())
			return;

		m_SmoothedSpineYaw = Mathf.DeltaAngle(0f, m_SmoothedSpineYaw - rootDelta);
	}

	private bool IsHipFireWalkNow()
	{
		return UnitHorizontalFacingUtility.IsHipFireWalk(
			m_ReadyHands,
			m_Animator,
			IsRunOrSprintActive());
	}

	private bool IsCombatShootWalkNow()
	{
		return UnitHorizontalFacingUtility.IsCombatShootWalk(
			m_ReadyHands,
			m_Animator,
			IsRunOrSprintActive());
	}

	private bool CanUseSpineAim(out float _bodyToTargetYaw)
	{
		_bodyToTargetYaw = 0f;
		if (TryGetSpineSkipReason(out _))
			return false;

		if (m_TargetSelector == null ||
		    !m_TargetSelector.TryGetEngageableAimPointWorld(out Vector3 aimPoint))
			return false;

		Vector3 toTarget = aimPoint - transform.position;
		toTarget.y = 0f;
		if (toTarget.sqrMagnitude < 1e-6f)
			return false;

		Vector3 bodyFwd = transform.forward;
		bodyFwd.y = 0f;
		if (bodyFwd.sqrMagnitude < 1e-6f)
			return false;

		bodyFwd.Normalize();
		_bodyToTargetYaw = Vector3.SignedAngle(bodyFwd, toTarget.normalized, Vector3.up);
		return true;
	}

	private bool TryGetSpineSkipReason(out string _reason)
	{
		ResolveTargetSelector();
		if (TryGetFacingOrStateSuppression(out _reason))
			return true;
		if (m_ReadyHands == null)
		{
			_reason = "noReadyHands";
			return true;
		}
		if (!m_ReadyHands.WantsCombatTargetFacing())
		{
			_reason = $"pose={m_ReadyHands.EffectivePoseState}(notRaised)";
			return true;
		}
		if (m_TargetSelector == null)
		{
			_reason = "noSelector";
			return true;
		}
		if (m_TargetSelector.SelectedTarget == null)
		{
			_reason = "noTarget";
			return true;
		}
		if (!m_BonesResolved && m_Animator != null)
			ResolveBones();
		if (!m_BonesResolved)
		{
			_reason = "noBones";
			return true;
		}

		if (!m_TargetSelector.TryGetEngageableAimPointWorld(out Vector3 aimPoint))
		{
			_reason = "noAimPoint";
			return true;
		}

		Vector3 toTarget = aimPoint - transform.position;
		toTarget.y = 0f;
		if (toTarget.sqrMagnitude < 1e-6f)
		{
			_reason = "noAimPoint";
			return true;
		}

		Vector3 bodyFwd = transform.forward;
		bodyFwd.y = 0f;
		if (bodyFwd.sqrMagnitude < 1e-6f)
		{
			_reason = "noBodyFwd";
			return true;
		}

		_reason = "ok";
		return false;
	}

	private void UpdateRecenterState(float _bodyToTargetYaw)
	{
		float maxAbsorb = Mathf.Max(1f, m_MaxAbsorbDegrees);
		float complete = Mathf.Clamp(m_RecenterCompleteDegrees, 0.5f, maxAbsorb);

		if (m_IsRecentering)
		{
			if (Mathf.Abs(_bodyToTargetYaw) <= complete)
				m_IsRecentering = false;
			return;
		}

		if (Mathf.Abs(_bodyToTargetYaw) > maxAbsorb)
			m_IsRecentering = true;
	}

	private void SmoothSpineYawToward(float _targetYaw)
	{
		float smooth = Mathf.Max(0.0001f, m_YawSmoothTime);
		float t = 1f - Mathf.Exp(-Time.deltaTime / smooth);
		m_SmoothedSpineYaw = Mathf.LerpAngle(m_SmoothedSpineYaw, _targetYaw, t);
	}

	private void ApplySpineYaw(float _totalYawDegrees)
	{
		if (Mathf.Abs(_totalYawDegrees) < 0.0001f)
			return;

		float w1 = Mathf.Clamp01(m_Spine01Weight);
		float yaw1 = _totalYawDegrees * w1;
		float yaw2 = _totalYawDegrees * (1f - w1);

		if (m_Spine01 != null && Mathf.Abs(yaw1) > 0.0001f)
			m_Spine01.rotation = Quaternion.AngleAxis(yaw1, Vector3.up) * m_Spine01.rotation;
		if (m_Spine02 != null && Mathf.Abs(yaw2) > 0.0001f)
			m_Spine02.rotation = Quaternion.AngleAxis(yaw2, Vector3.up) * m_Spine02.rotation;
	}

	private void EvaluateSpinePitchForCombatWalk()
	{
		float targetPitch = 0f;
		if (m_CombatAimPitchActive)
		{
			targetPitch = m_CombatAimPitchTargetDegrees;
		}
		// Aiming / HipFire with an aim target drive pitch through CombatAimPitchActive:
		// the combat target already includes the small-angle spine solve and the closed-loop trim.
		// This fallback holds only the no-target HipFire walk at its locomotion-neutral barrel pitch.
		else if (!IsReloadBusyNow() && !IsPoseBlendAnimatingNow() &&
		         IsHipFireWalkNow() && TryGetBarrelWorldPitchDegrees(out float barrelPitch))
		{
			float maxPitch = Mathf.Max(1f, m_MaxHipFireWalkPitchDegrees);
			float desiredPitch = GetHipFireWalkNeutralPitchDegrees();
			targetPitch = Mathf.Clamp(desiredPitch - barrelPitch, -maxPitch, maxPitch);
		}

		SmoothSpinePitchToward(targetPitch);
		m_DebugSmoothedSpinePitch = m_SmoothedSpinePitch;
	}

	private bool IsPoseBlendAnimatingNow()
	{
		if (m_EquippedWeaponPose == null)
			m_EquippedWeaponPose = GetComponent<UnitEquippedWeaponPose>();
		return m_EquippedWeaponPose != null && m_EquippedWeaponPose.IsPoseBlendAnimating;
	}

	private float GetHipFireWalkNeutralPitchDegrees()
	{
		return IsCrouchNow() ? m_HipFireWalkBarrelLiftCrouch : m_HipFireWalkBarrelLiftStand;
	}

	private bool IsStandingNow() =>
		m_Stance == null || m_Stance.CurrentStance == LocomotionStance.Standing;

	private bool IsCrouchNow() =>
		m_Stance != null && m_Stance.CurrentStance == LocomotionStance.Crouch;

	private bool TryGetBodyBarrelYawOffset(out float _offsetDegrees)
	{
		if (m_Equipment == null)
			m_Equipment = GetComponent<UnitEquipment>();
		return UnitHorizontalFacingUtility.TryGetBodyBarrelYawOffset(transform, m_Equipment, out _offsetDegrees);
	}

	private bool TryGetBarrelWorldPitchDegrees(out float _barrelPitch)
	{
		_barrelPitch = 0f;
		if (!TryGetBarrelTransform(out Transform barrel))
			return false;

		Vector3 barrelFwd = barrel.forward;
		if (barrelFwd.sqrMagnitude < 1e-6f)
			return false;

		float barrelHoriz = Mathf.Sqrt(barrelFwd.x * barrelFwd.x + barrelFwd.z * barrelFwd.z);
		_barrelPitch = Mathf.Atan2(barrelFwd.y, Mathf.Max(1e-6f, barrelHoriz)) * Mathf.Rad2Deg;
		return true;
	}

	private bool TryGetBarrelTransform(out Transform _barrel)
	{
		_barrel = null;
		if (m_Equipment == null)
			m_Equipment = GetComponent<UnitEquipment>();
		if (m_Equipment == null)
			return false;

		EquippedWeapon weapon = m_Equipment.EquippedWeapon;
		if (weapon == null)
			return false;

		_barrel = weapon.BarrelTransform != null ? weapon.BarrelTransform : weapon.FireOriginTransform;
		return _barrel != null;
	}

	private void SmoothSpinePitchToward(float _targetPitch)
	{
		float smooth = Mathf.Max(0.0001f, m_PitchSmoothTime);
		float t = 1f - Mathf.Exp(-Time.deltaTime / smooth);
		m_SmoothedSpinePitch = Mathf.Lerp(m_SmoothedSpinePitch, _targetPitch, t);
	}

	private void ApplySpinePitch(float _totalPitchDegrees)
	{
		if (Mathf.Abs(_totalPitchDegrees) < 0.0001f)
			return;

		Vector3 pitchAxis = transform.right;
		pitchAxis.y = 0f;
		if (pitchAxis.sqrMagnitude < 1e-6f)
			return;
		pitchAxis.Normalize();

		float w1 = Mathf.Clamp01(m_Spine01Weight);
		float pitch1 = _totalPitchDegrees * w1;
		float pitch2 = _totalPitchDegrees * (1f - w1);

		if (m_Spine01 != null && Mathf.Abs(pitch1) > 0.0001f)
			m_Spine01.rotation = Quaternion.AngleAxis(pitch1, pitchAxis) * m_Spine01.rotation;
		if (m_Spine02 != null && Mathf.Abs(pitch2) > 0.0001f)
			m_Spine02.rotation = Quaternion.AngleAxis(pitch2, pitchAxis) * m_Spine02.rotation;
	}

	private bool IsReloadBusyNow()
	{
		if (m_ReloadController == null)
			m_ReloadController = GetComponent<UnitWeaponReloadController>();
		return m_ReloadController != null && m_ReloadController.IsReloadBusy;
	}

	private bool IsRunOrSprintActive()
	{
		if (m_ClickToMove != null && m_ClickToMove.isActiveAndEnabled)
			return m_ClickToMove.IsRunMoveMode || m_ClickToMove.IsSprintMoveMode;
		if (m_LocomotionDriver != null && m_LocomotionDriver.isActiveAndEnabled)
			return m_LocomotionDriver.IsRunMoveMode || m_LocomotionDriver.IsSprintMoveMode;
		return false;
	}

	private static Transform FindChildRecursive(Transform _root, string _name)
	{
		if (_root == null || string.IsNullOrEmpty(_name))
			return null;
		if (_root.name == _name)
			return _root;

		for (int i = 0; i < _root.childCount; i++)
		{
			Transform found = FindChildRecursive(_root.GetChild(i), _name);
			if (found != null)
				return found;
		}

		return null;
	}
	#endregion
}
