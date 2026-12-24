/// <summary>
/// Fixed reference values for the primitive cover test arena.
/// Pose heights were measured from the Unit animator (M4_ModA_1, idle Aiming/HipFire/Overhead,
/// stand and crouch) by CoverPoseMeasurementPlayModeTests; cover heights are derived from them.
/// Do not add solid cover heights inside (CrouchFireCoverMaxHeight, StandingHideMinHeight).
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
	public const float CrouchAimingSightHeight = 0.870f;
	public const float CrouchHipFireMuzzleHeight = 0.647f;
	public const float CrouchHipFireSightHeight = 0.697f;
	public const float CrouchOverheadMuzzleHeight = 0.848f;
	public const float CrouchOverheadSightHeight = 1.143f;
	public const float CrouchBodyTopHeight = 1.102f;
	public const float CrouchOverheadTopHeight = 1.302f;
	// Low hide pose from Assets/Animations/New/Crouch_Hide.anim (measured by CoverPoseMeasurementPlayModeTests).
	public const float CrouchHideMuzzleHeight = 0.204f;
	public const float CrouchHideSightHeight = 0.523f;
	public const float CrouchHideTopHeight = 0.926f;
	#endregion

	#region Derived Fire And Hide Bands
	public const float FireClearanceMeters = 0.08f;
	public const float HideMarginMeters = 0.02f;

	public const float CrouchFireCoverMaxHeight = CrouchAimingMuzzleHeight - FireClearanceMeters;
	public const float StandingAimFireCoverMaxHeight = StandAimingMuzzleHeight - FireClearanceMeters;
	public const float StandingHipFireCoverMaxHeight = StandHipFireMuzzleHeight - FireClearanceMeters;
	public const float StandingHideMinHeight = StandBodyTopHeight + HideMarginMeters;
	public const float StandingOverheadFireMaxHeight = StandOverheadMuzzleHeight - FireClearanceMeters;
	public const float CrouchOverheadFireMaxHeight = CrouchOverheadMuzzleHeight - FireClearanceMeters;
	public const float CrouchHideMinHeight = CrouchBodyTopHeight + HideMarginMeters;
	public const float CrouchHideCoverMinHeight = CrouchHideTopHeight + HideMarginMeters;
	public const float TallWallMinHeight = StandingOverheadFireMaxHeight + 0.20f;
	#endregion

	#region Prototype Cover Dimensions
	public const float LowFenceHeight = 0.75f;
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
	public const float WindowSillHeight = LowFenceHeight;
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
	public static bool IsCrouchFireable(float _height)
	{
		return _height > 0f && _height <= CrouchFireCoverMaxHeight;
	}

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

	public static bool IsCrouchOverheadFireable(float _height)
	{
		return _height > 0f && _height <= CrouchOverheadFireMaxHeight;
	}

	public static bool IsStandaloneSolidForbiddenBand(float _height)
	{
		return _height > CrouchFireCoverMaxHeight && _height < StandingHideMinHeight;
	}

	public static bool IsTallWall(float _height)
	{
		return _height >= TallWallMinHeight;
	}
	#endregion
}
