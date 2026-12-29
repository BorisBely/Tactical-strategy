/// <summary>
/// Fixed reference values for the primitive cover test arena.
/// Pose heights were measured from the Unit animator (M4_ModA_1, idle Aiming/HipFire/Overhead,
/// stand and crouch) by CoverPoseMeasurementPlayModeTests; cover heights are derived from them.
/// Low cover up to 0.80 m is removed (owner decision 2026-12-28): standalone solid cover heights
/// below CrouchHideMinHeight (1.122 m) are forbidden. The second-cover band
/// [CrouchHideMinHeight, StandingAimFireCoverMaxHeight] gives standing aimed peek over the top
/// (or blind overhead fire from the Crouch_WeaponHold_Overhead clip) and ordinary crouch hide below.
/// Other standalone solid cover heights in (StandingAimFireCoverMaxHeight, StandingHideMinHeight)
/// stay forbidden. Window/Opening remain separate exceptions.
/// </summary>
public static class ArenaCoverSpec
{
	#region Measured Pose Heights
	public const float MeasurementToleranceMeters = 0.03f;

	public const float StandAimingMuzzleHeight = 1.393f;
	public const float StandAimingSightHeight = 1.434f;
	public const float StandHipFireMuzzleHeight = 1.239f;
	public const float StandHipFireSightHeight = 1.291f;
	public const float StandOverheadMuzzleHeight = 1.851f;
	public const float StandOverheadSightHeight = 1.895f;
	public const float StandBodyTopHeight = 1.699f;
	public const float StandOverheadTopHeight = 1.999f;
	public const float ObservationEyeHeight = 1.600f;

	public const float CrouchAimingMuzzleHeight = 0.835f;
	public const float CrouchAimingMuzzleForwardOffset = 1.066f;
	public const float CrouchAimingSightHeight = 0.870f;
	public const float CrouchHipFireMuzzleHeight = 0.647f;
	public const float CrouchHipFireSightHeight = 0.697f;
	public const float CrouchBodyTopHeight = 1.102f;
	// Hide + overhead pose from Assets/Animations/New/Crouch_WeaponHold_Overhead.anim
	// (Stage M, 2026-12-28, TestResults/gate/20261228-221755; full 2.0 s loop).
	// Muzzle clearance over the 1.25 m cover is 0.031 min / 0.034 mean / 0.036 max: below the 0.08
	// orientation, owner 2026-12-28 accepted ~0.034 m pending review; the fire gate uses the measured clearance.
	public const float StandingHideOverheadMuzzleHeight = 1.284f;
	public const float StandingHideOverheadSightHeight = 1.331f;
	public const float StandingHideOverheadTopHeight = 1.373f;
	public const float StandingHideOverheadLeftHandHeight = 1.213f;
	public const float StandingHideOverheadRightHandHeight = 1.231f;
	public const float StandingHideOverheadMuzzleForwardOffset = 0.951f;
	public const float StandingHideOverheadFireClearanceMeters = 0.02f;
	#endregion

	#region Derived Fire And Hide Bands
	public const float FireClearanceMeters = 0.08f;
	public const float HideMarginMeters = 0.02f;

	public const float StandingAimFireCoverMaxHeight = StandAimingMuzzleHeight - FireClearanceMeters;
	public const float StandingHipFireCoverMaxHeight = StandHipFireMuzzleHeight - FireClearanceMeters;
	public const float StandingHideMinHeight = StandBodyTopHeight + HideMarginMeters;
	public const float StandingOverheadFireMaxHeight = StandOverheadMuzzleHeight - FireClearanceMeters;
	public const float CrouchHideMinHeight = CrouchBodyTopHeight + HideMarginMeters;
	public const float StandingHideOverheadFireMaxHeight = StandingHideOverheadMuzzleHeight - StandingHideOverheadFireClearanceMeters;
	public const float TallWallMinHeight = StandingOverheadFireMaxHeight + 0.20f;
	#endregion

	#region Prototype Cover Dimensions
	public const float StandingAimCoverHeight = 1.25f;
	public const float StandingFenceHeight = 1.75f;
	public const float TallWallHeight = 2.50f;
	public const float FenceThickness = 0.25f;
	public const float WallThickness = 0.40f;
	public const float FenceSegmentLength = 3.00f;
	public const float WallModuleLength = 6.00f;
	public const float WallOpeningSideLength = 2.40f;
	// Legacy door prototype values; expanded arena uses RoomDoorWidth/RoomDoorHeight and HallOpening*.
	public const float DoorWidth = 1.20f;
	public const float DoorHeight = 2.10f;
	public const float WindowSillHeight = 0.75f;
	public const float WindowOpeningTopHeight = 1.95f;
	public const float WindowOpeningWidth = 1.20f;
	public const float WindowPaneThickness = 0.06f;
	public const float CornerWallLength = 3.00f;
	public const float CornerHeight = TallWallHeight;
	#endregion

	/// <summary>Expanded layout (stage 1, 2026-12-23). Opening heights 2.3 m: NavMesh agent height 2.0
	/// disconnects 2.1 m openings during bake (verified in PlayMode).</summary>
	#region Expanded Arena Layout (Stage 1)
	public const float ArenaHalfX = 36f;
	public const float ArenaHalfZ = 32f;
	public const float ArenaGroundWidth = ArenaHalfX * 2f;
	public const float ArenaGroundDepth = ArenaHalfZ * 2f;
	public const float ArenaPlayableHalfX = 35f;
	public const float ArenaPlayableHalfZ = 31f;
	public const float PerimeterHeight = 3f;
	public const float PerimeterThickness = 0.5f;

	public const float RoomDoorWidth = 1.60f;
	public const float RoomDoorHeight = 2.30f;
	public const float HallOpeningWidth = 2.40f;
	public const float HallOpeningHeight = 2.30f;
	public const float CorridorPinchWidth = 2.20f;
	public const float CorridorFenceLength = 2.00f;

	public const float CrateLowSize = 1.00f;
	public const float CrateTallSize = 1.20f;
	public const float ColumnWidth = 1.00f;
	public const float ColumnHeight = TallWallHeight;
	public const float VehicleSilhouetteLength = 5.00f;
	public const float VehicleSilhouetteWidth = 2.20f;
	public const float VehicleSilhouetteHeight = 2.05f;
	public const float VehicleCabinLength = 2.40f;
	public const float VehicleCabinHeight = 0.85f;
	public const float PartialFenceLength = 3.00f;
	public const float PartialPierWidth = 0.60f;
	#endregion

	#region Rules
	public static bool IsStandingAimFireable(float _height)
	{
		return _height > 0f && _height <= StandingAimFireCoverMaxHeight;
	}

	public static bool HidesStandingFully(float _height)
	{
		return _height >= StandingHideMinHeight;
	}

	public static bool IsStandingOverheadFireable(float _height)
	{
		return _height > 0f && _height <= StandingOverheadFireMaxHeight;
	}

	/// <summary>Blind hide + overhead fire: second-cover band whose top is cleared by the measured overhead muzzle.</summary>
	public static bool SupportsStandingHideOverheadFire(float _height)
	{
		return _height >= CrouchHideMinHeight && _height <= StandingHideOverheadFireMaxHeight;
	}

	/// <summary>Blind hide + side edge fire around a tall wall/corner (BlindRight / BlindLeft poses).</summary>
	public static bool SupportsStandingBlindSideFire(float _height, CoverPeekKind _peekKind)
	{
		return (_peekKind == CoverPeekKind.SideRight || _peekKind == CoverPeekKind.SideLeft) &&
		       _height >= TallWallMinHeight;
	}

	/// <summary>
	/// Measured BlindRight root offset from the Aiming fixed peek position (station 2 wall):
	/// 0.21 m left (inset from the wall edge) and 0.22 m back behind the wall. Baseline exposed
	/// 27 core body samples (head/spine/hips) and 72 total; these values hide all core samples
	/// (0 core / 15 arm+shoulder) while keeping chest->muzzle and muzzle->target clear with
	/// >=0.05 m margin across the protected front sector.
	/// </summary>
	public const float BlindRightRootInsetMeters = 0.21f;
	public const float BlindRightRootBackOffsetMeters = 0.22f;
	/// <summary>
	/// BlindLeft offset from the Aiming peek point (station 3 left edge): 0.17 m inward (right of
	/// the wall edge) and 0.22 m back. The non-mirrored gun handedness (muzzle local x=-0.351 vs
	/// +0.392 on BlindRight) requires a 0.04 m smaller inset than the exact mirror to keep the
	/// muzzle->front-center ray in front of the wall front face; measured exposure stays arm-only
	/// (left shoulder/elbow + right elbow, 0 core/head/torso) with chest->muzzle clear.
	/// </summary>
	public const float BlindLeftRootInsetMeters = 0.17f;
	public const float BlindLeftRootBackOffsetMeters = 0.22f;

	public static bool IsStandaloneSolidForbiddenBand(float _height)
	{
		if (_height <= 0f)
			return false;
		if (_height < StandingHideMinHeight)
		{
			// Second cover: standing aimed peek over the top, ordinary crouch hide below.
			if (_height >= CrouchHideMinHeight && _height <= StandingAimFireCoverMaxHeight)
				return false;
			return true;
		}

		return false;
	}

	public static bool IsTallWall(float _height)
	{
		return _height >= TallWallMinHeight;
	}
	#endregion
}
