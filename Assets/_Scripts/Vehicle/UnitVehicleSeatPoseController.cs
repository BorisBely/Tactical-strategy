using UnityEngine;

/// <summary>
/// Позы в машине на слое Carried_Pose:
/// litter → Laying Sleeping; салон (не стрелок) → Driving;
/// у всех — скрыт декор оружия за спиной и рюкзак;
/// у водителя — скрыто основное оружие (без drop), base layer weight 0;
/// пассажиры — Driving + слой Vehicle_Passenger_Hands (Seat_relax или Seat_Aim_Blend) поверх.
/// Тюнер поз оружия может включить то же сидячее превью без посадки в машину.
/// Состояние готов/не готов в геймплее читает из <see cref="VehiclePassengerState"/>; сам не хранит.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(80)]
public sealed class UnitVehicleSeatPoseController : MonoBehaviour
{
	#region Constants
	public const string ParamIsVehicleDriving = "IsVehicleDriving";
	public const string ParamIsVehicleGunner = "IsVehicleGunner";
	public const string ParamIsGunnerCover = "IsGunnerCover";
	public const string ParamVehicleReady = "VehicleReady";
	public const string ParamVehicleAimYaw = "VehicleAimYaw";
	public const string ParamVehicleAimSide = "VehicleAimSide";
	public const string PassengerHandsLayerName = "Vehicle_Passenger_Hands";
	public const string SeatRelaxState = "Seat_relax";
	public const string DrivingState = "Driving";
	public const string SeatAimRightState = "Seat_Aim_R_Blend";
	#endregion

	#region Private Fields
	private static readonly int s_IsVehicleDriving = Animator.StringToHash(ParamIsVehicleDriving);
	private static readonly int s_IsVehicleGunner = Animator.StringToHash(ParamIsVehicleGunner);
	private static readonly int s_IsGunnerCover = Animator.StringToHash(ParamIsGunnerCover);
	private static readonly int s_IsStabilizedSleeping =
		Animator.StringToHash(UnitStabilizedUnconsciousPoseController.ParamIsStabilizedSleeping);
	private static readonly int s_VehicleReady = Animator.StringToHash(ParamVehicleReady);
	private static readonly int s_VehicleAimYaw = Animator.StringToHash(ParamVehicleAimYaw);
	private static readonly int s_VehicleAimSide = Animator.StringToHash(ParamVehicleAimSide);
	private static readonly int s_SeatRelaxState = Animator.StringToHash(SeatRelaxState);
	private static readonly int s_DrivingState = Animator.StringToHash(DrivingState);
	private static readonly int s_SeatAimRightState = Animator.StringToHash(SeatAimRightState);

	private Animator m_Animator;
	private VehiclePassengerState m_PassengerState;
	private UnitWeaponReadyHandsLayer m_ReadyHands;
	private UnitWeaponAiming m_WeaponAiming;
	private UnitRagdollController m_Ragdoll;
	private UnitStabilizedUnconsciousPoseController m_SleepPose;
	private UnitEquipment m_Equipment;
	private UnitBackWeaponHolsterVisuals m_Holster;
	private UnitBackEquipment m_BackEquipment;
	private UnitWeaponRecoil m_WeaponRecoil;
	private AnimatorHandIk m_HandIk;
	private UnitEquippedWeaponPose m_EquippedWeaponPose;
	private UnitProximityReadyController m_ProximityReady;
	private int m_CarriedPoseLayerIndex = -1;
	private int m_PassengerHandsLayerIndex = -1;
	private int m_AimLayerIndex = -1;
	private int m_MagazineLoadingLayerIndex = -1;
	private float m_BaseLayerWeightBefore = 1f;
	private bool m_BaseLayerZeroed;
	private float m_AimLayerWeightBefore = 1f;
	private bool m_AimLayerZeroedBySeat;
	private bool m_PoseActive;
	private bool m_IsDriverPose;
	private bool m_IsLitterPose;
	private bool m_IsPassengerHandsPose;
	private bool m_ReadyStateCaptured;
	private WeaponPoseMode m_ReadyModeBeforeSeat = WeaponPoseMode.LowReady;
	private bool m_WasPeacefulNotReadyBeforeSeat;
	private bool m_HadKeyboardInputEnabled;
	private bool m_HidMainWeapon;
	private bool m_SuppressedDriverWeaponSystems;
	private bool m_WeaponAimingWasEnabled;
	private bool m_WeaponRecoilWasEnabled;
	private bool m_HandIkWasEnabled;
	private bool m_WasVehicleReady;
	private bool m_WasPreparing;
	private bool m_PassengerWeaponAimingWasEnabled;
	private bool m_GunnerWeaponAimingWasEnabled;
	private bool m_TunerPreviewActive;
	private bool m_TunerPreviewWantsReady;
	#endregion

	#region Public Properties
	public bool IsPoseActive => m_PoseActive;
	public bool IsPassengerHandsPoseActive => m_PoseActive && m_IsPassengerHandsPose;
	public bool IsTunerPreviewActive => m_TunerPreviewActive;

	/// <summary>
	/// Tuner vehicle preview sits the unit in place: root still faces original yaw,
	/// Seat_Aim_R looks out the right window. Look/fire axis is 90° to that root (right), plus VehicleAimYaw.
	/// </summary>
	public bool TryGetTunerLookForwardXZ(out Vector3 _forwardXZ)
	{
		_forwardXZ = default;
		if (!m_TunerPreviewActive)
			return false;

		Vector3 right = transform.right;
		right.y = 0f;
		if (right.sqrMagnitude < 1e-6f)
			return false;
		right.Normalize();

		int aimSide = m_Animator != null ? m_Animator.GetInteger(s_VehicleAimSide) : 1;
		Vector3 perp = aimSide == 0 ? -right : right;
		float yaw = m_Animator != null ? m_Animator.GetFloat(s_VehicleAimYaw) : 0f;
		_forwardXZ = Quaternion.AngleAxis(-yaw, Vector3.up) * perp;
		return _forwardXZ.sqrMagnitude > 1e-6f;
	}
	#endregion

	#region Public Methods
	public void ApplySeatPose(VehicleSeatId _seatId, VehicleController _vehicle = null)
	{
		CacheRefs();

		ClearSeatPose();
		CaptureReadyStateBeforeSeat();

		m_Holster?.SetForcedHidden(true);
		m_BackEquipment?.SetForcedHidden(true);

		if (_seatId == VehicleSeatId.Gunner)
		{
			ApplyGunnerPose(_vehicle);
			return;
		}

		if (m_Animator == null || m_CarriedPoseLayerIndex < 0)
			return;

		m_PoseActive = true;
		m_IsLitterPose = VehicleSeatLayout.IsLitterSeat(_seatId);
		m_IsDriverPose = _seatId == VehicleSeatId.Driver;
		m_IsPassengerHandsPose = false;

		m_SleepPose?.NotifyExternalPoseOverride(true);

		if (!m_Animator.enabled)
			m_Animator.enabled = true;
		m_Animator.applyRootMotion = false;

		if (m_IsLitterPose)
		{
			m_ReadyHands?.SetReadyWanted(false);
			ApplyLitterPose();
			return;
		}

		m_Animator.SetBool(s_IsStabilizedSleeping, false);
		m_Animator.SetBool(s_IsVehicleDriving, true);
		m_Animator.SetLayerWeight(m_CarriedPoseLayerIndex, 1f);

		if (m_IsDriverPose)
		{
			m_ReadyHands?.SetReadyWanted(false);
			ApplyDriverPose();
			return;
		}

		ApplyPassengerPose(_seatId, _vehicle);
	}

	public void ClearSeatPose()
	{
		if (!m_PoseActive && m_Animator == null)
			return;

		CacheRefs();
		bool hadSeatPose = m_PoseActive || m_ReadyStateCaptured;

		if (m_Animator != null)
		{
			m_Animator.SetBool(s_IsVehicleDriving, false);
			m_Animator.SetBool(s_IsVehicleGunner, false);
			m_Animator.SetBool(s_IsGunnerCover, false);
			m_Animator.SetBool(s_VehicleReady, false);
			m_Animator.SetFloat(s_VehicleAimYaw, 0f);
			m_Animator.SetInteger(s_VehicleAimSide, 0);
			if (m_IsLitterPose)
				m_Animator.SetBool(s_IsStabilizedSleeping, false);

			if (m_CarriedPoseLayerIndex >= 0)
				m_Animator.SetLayerWeight(m_CarriedPoseLayerIndex, 0f);

			SetPassengerHandsLayerActive(false);

			if (m_BaseLayerZeroed)
			{
				m_Animator.SetLayerWeight(0, m_BaseLayerWeightBefore);
				m_BaseLayerZeroed = false;
			}
		}

		if (m_IsLitterPose)
			m_Ragdoll?.SetWeaponControlFrozenForAnimatedPose(false);

		SuppressDriverWeaponSystems(false);

		if (m_IsPassengerHandsPose && m_WeaponAiming != null && m_PassengerWeaponAimingWasEnabled)
			m_WeaponAiming.enabled = true;

		if (m_AimLayerZeroedBySeat && m_Animator != null && m_AimLayerIndex >= 0)
		{
			m_Animator.SetLayerWeight(m_AimLayerIndex, m_AimLayerWeightBefore);
			m_AimLayerZeroedBySeat = false;
		}

		if (m_WeaponAiming != null && m_GunnerWeaponAimingWasEnabled)
			m_WeaponAiming.enabled = true;
		m_GunnerWeaponAimingWasEnabled = false;

		if (m_ProximityReady != null)
			m_ProximityReady.enabled = true;

		if (m_HidMainWeapon && m_Equipment != null)
		{
			m_Equipment.SetMainWeaponVisualActive(true);
			m_HidMainWeapon = false;
		}

		if (hadSeatPose)
		{
			RestoreReadyStateAfterSeat();
			if (m_ReadyHands != null)
				m_ReadyHands.SetKeyboardInputEnabled(m_HadKeyboardInputEnabled);
		}

		m_Holster?.SetForcedHidden(false);
		m_BackEquipment?.SetForcedHidden(false);

		m_SleepPose?.NotifyExternalPoseOverride(false);

		if (m_PassengerState != null)
		{
			m_PassengerState.Detach();
			m_PassengerState = null;
		}

		SetWeaponHoldSuppressed(false);

		m_PoseActive = false;
		m_IsDriverPose = false;
		m_IsLitterPose = false;
		m_IsPassengerHandsPose = false;
		m_ReadyStateCaptured = false;
		m_WasPeacefulNotReadyBeforeSeat = false;
		m_ReadyModeBeforeSeat = WeaponPoseMode.LowReady;
		m_HadKeyboardInputEnabled = false;
		m_WasVehicleReady = false;
		m_WasPreparing = false;
		m_PassengerWeaponAimingWasEnabled = false;
		m_GunnerWeaponAimingWasEnabled = false;
		m_AimLayerZeroedBySeat = false;
		m_AimLayerWeightBefore = 1f;
		m_TunerPreviewActive = false;
		m_TunerPreviewWantsReady = false;
	}

	public static UnitVehicleSeatPoseController GetOrAdd(GameObject _unitObject)
	{
		if (_unitObject == null)
			return null;
		if (!_unitObject.TryGetComponent(out UnitVehicleSeatPoseController pose))
			pose = _unitObject.AddComponent<UnitVehicleSeatPoseController>();
		return pose;
	}

	public void SetGunnerCover(bool _cover)
	{
		CacheRefs();
		if (m_Animator != null)
			m_Animator.SetBool(s_IsGunnerCover, _cover);
	}

	/// <summary>
	/// Play Mode tuner: sit as a fire-capable passenger without boarding a vehicle.
	/// Skips if the unit is already mounted. Does not attach <see cref="VehiclePassengerState"/>.
	/// </summary>
	public void SetTunerPassengerPreview(bool _enable, bool _wantsReady)
	{
		CacheRefs();

		if (HasRealSeatPose())
			return;

		if (!_enable)
		{
			if (m_TunerPreviewActive)
				ClearSeatPose();
			return;
		}

		if (!m_TunerPreviewActive)
			BeginTunerPassengerPreview();

		SyncTunerPassengerReady(_wantsReady);
	}
	#endregion

	#region Unity Lifecycle
	private void LateUpdate()
	{
		if (!m_PoseActive || m_Animator == null)
			return;

		if (m_TunerPreviewActive)
			MaintainTunerPassengerPreview();

		if (m_Animator.GetBool(s_IsVehicleGunner))
		{
			MaintainGunnerIkLayers();
			return;
		}

		if (!m_IsPassengerHandsPose)
			return;

		if (m_PassengerHandsLayerIndex < 0)
			ResolvePassengerHandsLayerIndex();
		if (m_PassengerHandsLayerIndex < 0)
			return;

		if (m_Animator.GetLayerWeight(m_PassengerHandsLayerIndex) < 0.99f)
			m_Animator.SetLayerWeight(m_PassengerHandsLayerIndex, 1f);

		if (m_PassengerState == null)
			return;

		SyncPassengerReadyState();
	}

	private void MaintainGunnerIkLayers()
	{
		SetWeaponHoldSuppressed(true);
		if (m_CarriedPoseLayerIndex >= 0 && m_Animator.GetLayerWeight(m_CarriedPoseLayerIndex) < 0.99f)
			m_Animator.SetLayerWeight(m_CarriedPoseLayerIndex, 1f);

		if (m_AimLayerIndex < 0)
			m_AimLayerIndex = m_Animator.GetLayerIndex("Aim_Point_U90-D90");
		if (m_AimLayerIndex >= 0 && m_Animator.GetLayerWeight(m_AimLayerIndex) > 0f)
			ZeroAimLayerWeight();

		if (m_MagazineLoadingLayerIndex < 0)
			m_MagazineLoadingLayerIndex = m_Animator.GetLayerIndex(UnitMagazineLoadingController.MagazineLoadingHandsLayerName);
		if (m_MagazineLoadingLayerIndex >= 0 && m_Animator.GetLayerWeight(m_MagazineLoadingLayerIndex) > 0f)
			m_Animator.SetLayerWeight(m_MagazineLoadingLayerIndex, 0f);

		if (m_HandIk != null && !m_HandIk.enabled)
			m_HandIk.enabled = true;

		if (m_WeaponAiming != null && m_WeaponAiming.enabled)
			m_WeaponAiming.enabled = false;
	}

	private void OnDisable()
	{
		if (m_PoseActive)
			ClearSeatPose();
	}
	#endregion

	#region Private Methods — Seat Apply
	private void ApplyGunnerPose(VehicleController _vehicle)
	{
		CacheRefs();

		if (m_Animator == null || m_CarriedPoseLayerIndex < 0)
		{
			m_PoseActive = true;
			return;
		}

		m_PoseActive = true;
		m_IsDriverPose = false;
		m_IsLitterPose = false;
		m_IsPassengerHandsPose = false;
		SetWeaponHoldSuppressed(true);

		if (!m_Animator.enabled)
			m_Animator.enabled = true;
		m_Animator.applyRootMotion = false;

		ZeroBaseLayerWeight();
		m_Animator.SetBool(s_IsStabilizedSleeping, false);
		m_Animator.SetBool(s_IsVehicleDriving, false);
		m_Animator.SetBool(s_IsVehicleGunner, true);
		m_Animator.SetLayerWeight(m_CarriedPoseLayerIndex, 1f);

		// Пехотный AimPitch/Aim_Point конфликтует с IK на турели; турель крутится на машине.
		if (m_WeaponAiming != null)
		{
			m_GunnerWeaponAimingWasEnabled = m_WeaponAiming.enabled;
			m_WeaponAiming.enabled = false;
		}

		ZeroAimLayerWeight();

		if (m_Equipment != null)
		{
			m_Equipment.SetMainWeaponVisualActive(false);
			m_HidMainWeapon = true;
		}

		if (_vehicle != null)
		{
			m_ReadyHands?.SetPoseModeWanted(WeaponPoseMode.Aiming, true);
			m_ReadyHands?.SetKeyboardInputEnabled(false);
		}
	}

	private void ApplyLitterPose()
	{
		SetWeaponHoldSuppressed(true);
		ZeroBaseLayerWeight();
		m_Animator.SetBool(s_IsStabilizedSleeping, true);
		m_Animator.SetBool(s_IsVehicleDriving, false);
		m_Animator.SetLayerWeight(m_CarriedPoseLayerIndex, 1f);
		SetPassengerHandsLayerActive(false);
		m_Ragdoll?.SetWeaponControlFrozenForAnimatedPose(true);

		if (m_Equipment != null)
		{
			m_Equipment.SetMainWeaponVisualActive(false);
			m_HidMainWeapon = true;
		}
	}

	private void ApplyDriverPose()
	{
		SetWeaponHoldSuppressed(true);
		ZeroBaseLayerWeight();
		SetPassengerHandsLayerActive(false);
		SuppressDriverWeaponSystems(true);
	}

	private void ApplyPassengerPose(VehicleSeatId _seatId, VehicleController _vehicle)
	{
		SetWeaponHoldSuppressed(true);
		SetPassengerHandsLayerActive(true);
		m_Animator.SetBool(s_VehicleReady, false);
		m_Animator.SetFloat(s_VehicleAimYaw, 0f);

		int aimSide = IsLeftSideSeat(_seatId) ? 0 : 1;
		m_Animator.SetInteger(s_VehicleAimSide, aimSide);

		ZeroBaseLayerWeight();

		m_PassengerState = VehiclePassengerState.GetOrAdd(gameObject);
		m_PassengerState.Attach(_vehicle, _seatId);

		EnsurePassengerComponents(_vehicle);

		m_WasVehicleReady = false;
		m_WasPreparing = false;

		// Пассажир начинает в не готов; E на клавиатуре заблокирована.
		m_ReadyHands?.SetReadyWanted(false);
		m_ReadyHands?.SetKeyboardInputEnabled(false);

		// Корпус машины не должен блокировать ProximityReady.
		m_ProximityReady = GetComponent<UnitProximityReadyController>();
		if (m_ProximityReady != null)
			m_ProximityReady.enabled = false;
	}

	private bool HasRealSeatPose()
	{
		if (TryGetComponent(out UnitVehicleMountState mount) && mount.IsMounted)
			return true;
		return m_PoseActive && !m_TunerPreviewActive;
	}

	private void BeginTunerPassengerPreview()
	{
		if (m_Animator == null || m_CarriedPoseLayerIndex < 0)
			return;

		CaptureReadyStateBeforeSeat();
		SetWeaponHoldSuppressed(true);

		m_Holster?.SetForcedHidden(true);
		m_BackEquipment?.SetForcedHidden(true);

		m_PoseActive = true;
		m_TunerPreviewActive = true;
		m_IsLitterPose = false;
		m_IsDriverPose = false;
		m_IsPassengerHandsPose = false;

		m_SleepPose?.NotifyExternalPoseOverride(true);

		if (!m_Animator.enabled)
			m_Animator.enabled = true;
		m_Animator.applyRootMotion = false;

		m_Animator.SetBool(s_IsStabilizedSleeping, false);
		m_Animator.SetBool(s_IsVehicleGunner, false);
		m_Animator.SetBool(s_IsGunnerCover, false);
		m_Animator.SetBool(s_IsVehicleDriving, true);
		m_Animator.SetLayerWeight(m_CarriedPoseLayerIndex, 1f);
		m_Animator.Play(s_DrivingState, m_CarriedPoseLayerIndex, 0f);

		SetPassengerHandsLayerActive(true);
		m_Animator.SetBool(s_VehicleReady, false);
		m_Animator.SetFloat(s_VehicleAimYaw, 0f);
		m_Animator.SetInteger(s_VehicleAimSide, 1);

		ZeroBaseLayerWeight();

		m_WasVehicleReady = false;
		m_TunerPreviewWantsReady = false;

		m_ReadyHands?.SetKeyboardInputEnabled(false);

		m_ProximityReady = GetComponent<UnitProximityReadyController>();
		if (m_ProximityReady != null)
			m_ProximityReady.enabled = false;
	}

	private void SyncTunerPassengerReady(bool _wantsReady)
	{
		if (m_Animator == null)
			return;

		if (_wantsReady == m_TunerPreviewWantsReady)
			return;

		SetWeaponHoldSuppressed(!_wantsReady);
		m_Animator.SetBool(s_VehicleReady, _wantsReady);

		if (m_PassengerHandsLayerIndex < 0)
			ResolvePassengerHandsLayerIndex();

		if (!_wantsReady)
		{
			if (m_PassengerHandsLayerIndex >= 0)
				m_Animator.Play(s_SeatRelaxState, m_PassengerHandsLayerIndex, 0f);

			if (m_WeaponAiming != null && m_PassengerWeaponAimingWasEnabled)
				m_WeaponAiming.enabled = true;

			RestoreAimLayerWeight();
		}
		else
		{
			if (m_PassengerHandsLayerIndex >= 0)
				m_Animator.Play(s_SeatAimRightState, m_PassengerHandsLayerIndex, 0f);

			if (m_WeaponAiming != null)
			{
				m_PassengerWeaponAimingWasEnabled = m_WeaponAiming.enabled;
				m_WeaponAiming.enabled = false;
			}

			ZeroAimLayerWeight();
		}

		m_TunerPreviewWantsReady = _wantsReady;
		m_WasVehicleReady = _wantsReady;
	}

	private void MaintainTunerPassengerPreview()
	{
		if (m_CarriedPoseLayerIndex >= 0 && m_Animator.GetLayerWeight(m_CarriedPoseLayerIndex) < 0.99f)
			m_Animator.SetLayerWeight(m_CarriedPoseLayerIndex, 1f);

		if (m_Animator.GetLayerWeight(0) > 0.01f)
			ZeroBaseLayerWeight();

		if (m_TunerPreviewWantsReady)
		{
			if (m_AimLayerIndex < 0)
				m_AimLayerIndex = m_Animator.GetLayerIndex("Aim_Point_U90-D90");
			if (m_AimLayerIndex >= 0 && m_Animator.GetLayerWeight(m_AimLayerIndex) > 0f)
				ZeroAimLayerWeight();
		}
	}

	private static bool IsLeftSideSeat(VehicleSeatId _seatId)
	{
		return _seatId == VehicleSeatId.RearLeft;
	}

	private void EnsurePassengerComponents(VehicleController _vehicle)
	{
		if (!TryGetComponent(out VehiclePassengerAimController aim))
			aim = gameObject.AddComponent<VehiclePassengerAimController>();
		if (!TryGetComponent(out VehiclePassengerFireValidator fire))
			fire = gameObject.AddComponent<VehiclePassengerFireValidator>();
	}

	private void SyncPassengerReadyState()
	{
		if (m_PassengerState == null)
			return;

		bool wantsReady = m_PassengerState.IsVehicleReady || m_PassengerState.IsPreparing;
		bool wasReady = m_WasVehicleReady || m_WasPreparing;
		SetWeaponHoldSuppressed(!wantsReady);

		if (wantsReady != wasReady)
		{
			m_Animator.SetBool(s_VehicleReady, wantsReady);

			if (!wantsReady)
			{
				m_Animator.Play(s_SeatRelaxState, m_PassengerHandsLayerIndex, 0f);
			}

			m_ReadyHands?.SetPoseModeWanted(
				wantsReady ? WeaponPoseMode.Aiming : WeaponPoseMode.LowReady, true);

			// В режиме готов в машине — отключаем пехотный доворот оружия,
			// иначе он конфликтует с боковой анимацией Seat_aim.
			if (wantsReady)
			{
				if (m_WeaponAiming != null)
				{
					m_PassengerWeaponAimingWasEnabled = m_WeaponAiming.enabled;
					m_WeaponAiming.enabled = false;
				}

				// Гасим Aim_Point_U90-D90 слой — его вес остался от пехоты.
				ZeroAimLayerWeight();
			}
			else
			{
				if (m_WeaponAiming != null && m_PassengerWeaponAimingWasEnabled)
					m_WeaponAiming.enabled = true;

				RestoreAimLayerWeight();
			}
		}

		m_WasVehicleReady = m_PassengerState.IsVehicleReady;
		m_WasPreparing = m_PassengerState.IsPreparing;
	}
	#endregion

	#region Private Methods — Helpers
	private void CaptureReadyStateBeforeSeat()
	{
		m_ReadyStateCaptured = m_ReadyHands != null;
		if (!m_ReadyStateCaptured)
		{
			m_HadKeyboardInputEnabled = false;
			return;
		}

		m_ReadyModeBeforeSeat = m_ReadyHands.WantedMode;
		m_WasPeacefulNotReadyBeforeSeat = m_ReadyHands.IsPeacefulNotReady;
		m_HadKeyboardInputEnabled = m_ReadyHands.IsKeyboardInputEnabled;
	}

	private void RestoreReadyStateAfterSeat()
	{
		if (!m_ReadyStateCaptured || m_ReadyHands == null)
			return;

		if (m_WasPeacefulNotReadyBeforeSeat)
			m_ReadyHands.SetPeacefulCarryPose(WeaponPoseState.NotReady);
		else
			m_ReadyHands.SetPoseModeWanted(m_ReadyModeBeforeSeat, true);
	}

	private void SetWeaponHoldSuppressed(bool _suppressed)
	{
		if (m_EquippedWeaponPose == null)
			TryGetComponent(out m_EquippedWeaponPose);
		if (m_EquippedWeaponPose == null)
			m_EquippedWeaponPose = GetComponentInChildren<UnitEquippedWeaponPose>(true);

		m_EquippedWeaponPose?.SetWeaponHoldSuppressed(
			UnitEquippedWeaponPose.WeaponHoldSuppressReason.VehicleSeat, _suppressed);
	}

	private void ZeroBaseLayerWeight()
	{
		if (m_Animator == null)
			return;

		if (!m_BaseLayerZeroed)
		{
			m_BaseLayerWeightBefore = m_Animator.GetLayerWeight(0);
			m_BaseLayerZeroed = true;
		}

		m_Animator.SetLayerWeight(0, 0f);
	}

	private void ZeroAimLayerWeight()
	{
		if (m_Animator == null)
			return;
		if (m_AimLayerIndex < 0)
			m_AimLayerIndex = m_Animator.GetLayerIndex("Aim_Point_U90-D90");
		if (m_AimLayerIndex < 0)
			return;

		if (!m_AimLayerZeroedBySeat)
		{
			m_AimLayerWeightBefore = m_Animator.GetLayerWeight(m_AimLayerIndex);
			m_AimLayerZeroedBySeat = true;
		}

		m_Animator.SetLayerWeight(m_AimLayerIndex, 0f);
	}

	private void RestoreAimLayerWeight()
	{
		if (!m_AimLayerZeroedBySeat || m_Animator == null || m_AimLayerIndex < 0)
			return;

		m_Animator.SetLayerWeight(m_AimLayerIndex, m_AimLayerWeightBefore);
		m_AimLayerZeroedBySeat = false;
	}

	private void SetPassengerHandsLayerActive(bool _active)
	{
		ResolvePassengerHandsLayerIndex();
		if (m_Animator == null || m_PassengerHandsLayerIndex < 0)
		{
			if (_active)
			{
				Debug.LogWarning(
					$"[UnitVehicleSeatPose] Layer '{PassengerHandsLayerName}' not found. " +
					"Run Polygone/Animation/Setup Vehicle Driving Pose.",
					this);
			}

			return;
		}

		if (_active)
		{
			m_Animator.SetLayerWeight(m_PassengerHandsLayerIndex, 1f);
			m_Animator.Play(s_SeatRelaxState, m_PassengerHandsLayerIndex, 0f);
			m_IsPassengerHandsPose = true;
		}
		else
		{
			m_Animator.SetLayerWeight(m_PassengerHandsLayerIndex, 0f);
		}
	}

	private void ResolvePassengerHandsLayerIndex()
	{
		if (m_Animator == null)
		{
			m_PassengerHandsLayerIndex = -1;
			return;
		}

		m_PassengerHandsLayerIndex = m_Animator.GetLayerIndex(PassengerHandsLayerName);
	}

	private void SuppressDriverWeaponSystems(bool _suppress)
	{
		if (_suppress)
		{
			if (m_SuppressedDriverWeaponSystems)
				return;

			if (m_Equipment != null)
			{
				m_Equipment.SetMainWeaponVisualActive(false);
				m_HidMainWeapon = true;
			}

			if (m_WeaponAiming != null)
			{
				m_WeaponAimingWasEnabled = m_WeaponAiming.enabled;
				m_WeaponAiming.enabled = false;
			}

			if (m_WeaponRecoil != null)
			{
				m_WeaponRecoilWasEnabled = m_WeaponRecoil.enabled;
				m_WeaponRecoil.enabled = false;
			}

			if (m_HandIk != null)
			{
				m_HandIkWasEnabled = m_HandIk.enabled;
				m_HandIk.enabled = false;
			}

			m_SuppressedDriverWeaponSystems = true;
			return;
		}

		if (!m_SuppressedDriverWeaponSystems)
			return;

		if (m_HidMainWeapon && m_Equipment != null)
			m_Equipment.SetMainWeaponVisualActive(true);
		m_HidMainWeapon = false;

		if (m_WeaponAiming != null)
			m_WeaponAiming.enabled = m_WeaponAimingWasEnabled;
		if (m_WeaponRecoil != null)
			m_WeaponRecoil.enabled = m_WeaponRecoilWasEnabled;
		if (m_HandIk != null)
			m_HandIk.enabled = m_HandIkWasEnabled;

		m_SuppressedDriverWeaponSystems = false;
	}

	private void CacheRefs()
	{
		if (m_Animator == null)
			TryGetComponent(out m_Animator);
		if (m_Animator == null)
			m_Animator = GetComponentInChildren<Animator>(true);
		if (m_ReadyHands == null)
			TryGetComponent(out m_ReadyHands);
		if (m_Ragdoll == null)
			TryGetComponent(out m_Ragdoll);
		if (m_SleepPose == null)
			TryGetComponent(out m_SleepPose);
		if (m_Equipment == null)
			TryGetComponent(out m_Equipment);
		if (m_Holster == null)
			TryGetComponent(out m_Holster);
		if (m_Holster == null)
			m_Holster = GetComponentInChildren<UnitBackWeaponHolsterVisuals>(true);
		if (m_BackEquipment == null)
			TryGetComponent(out m_BackEquipment);
		if (m_BackEquipment == null)
			m_BackEquipment = GetComponentInChildren<UnitBackEquipment>(true);
		if (m_WeaponAiming == null)
			TryGetComponent(out m_WeaponAiming);
		if (m_WeaponRecoil == null)
			TryGetComponent(out m_WeaponRecoil);
		if (m_HandIk == null)
			m_HandIk = GetComponentInChildren<AnimatorHandIk>(true);
		if (m_EquippedWeaponPose == null)
			TryGetComponent(out m_EquippedWeaponPose);
		if (m_EquippedWeaponPose == null)
			m_EquippedWeaponPose = GetComponentInChildren<UnitEquippedWeaponPose>(true);
		if (m_PassengerState == null)
			TryGetComponent(out m_PassengerState);

		if (m_Animator != null && m_CarriedPoseLayerIndex < 0)
			m_CarriedPoseLayerIndex = m_Animator.GetLayerIndex(UnitFiremanCarryController.CarriedPoseLayerName);

		ResolvePassengerHandsLayerIndex();
	}
	#endregion
}
