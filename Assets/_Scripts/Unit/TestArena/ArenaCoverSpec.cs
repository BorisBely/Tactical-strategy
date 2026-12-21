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
	public const float CrouchOverheadMuzzleHeight = 1.422f;
	public const float CrouchOverheadSightHeight = 1.466f;
	public const float CrouchBodyTopHeight = 1.102f;
	public const float CrouchOverheadTopHeight = 1.622f;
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
	public const float TallWallMinHeight = StandingOverheadFireMaxHeight + 0.20f;
	#endregion

	#region Prototype Cover Dimensions
	/// <summary>Crouch-high cover: hides a crouched unit, standing Aiming and crouch Overhead fire clear it.</summary>
	public const float LowFenceHeight = 1.25f;
	public const float StandingFenceHeight = 1.75f;
	public const float TallWallHeight = 2.50f;
	public const float FenceThickness = 0.25f;
	public const float WallThickness = 0.40f;
	public const float FenceSegmentLength = 3.00f;
	public const float WallModuleLength = 6.00f;
	public const float WallOpeningSideLength = 2.40f;
	public const float DoorWidth = 1.20f;
	public const float DoorHeight = 2.10f;
	public const float WindowSillHeight = 0.75f;
	public const float WindowOpeningTopHeight = 1.95f;
	public const float WindowOpeningWidth = 1.20f;
	public const float CornerWallLength = 3.00f;
	public const float CornerHeight = TallWallHeight;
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

	public static bool HidesCrouchFully(float _height)
	{
		return _height >= CrouchHideMinHeight;
	}

	public static bool IsStandingOverheadFireable(float _height)
	{
		return _height > 0f && _height <= StandingOverheadFireMaxHeight;
	}

	public static bool IsCrouchOverheadFireable(float _height)
	{
		return _height > 0f && _height <= CrouchOverheadFireMaxHeight;
	}

	/// <summary>
	/// Gaps where a solid standalone cover gives no usable class: can neither crouch-fire,
	/// nor hide crouch while allowing standing aimed fire, nor hide standing.
	/// </summary>
	public static bool IsStandaloneSolidForbiddenBand(float _height)
	{
		if (_height <= 0f)
			return false;
		if (IsCrouchFireable(_height))
			return false;
		if (HidesCrouchFully(_height) && IsStandingAimFireable(_height))
			return false;
		if (HidesStandingFully(_height))
			return false;
		return true;
	}

	public static bool IsTallWall(float _height)
	{
		return _height >= TallWallMinHeight;
	}
	#endregion
}
