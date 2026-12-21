/// <summary>
/// Fixed reference values for cover configurations of the test arena and future maps.
/// Pose heights were measured from the Unit animator (M4_ModA_1, idle Aiming/HipFire/Overhead,
/// stand and crouch) by CoverPoseMeasurementPlayModeTests; cover classes and sizes are derived
/// from them. Contract: _Docs/design/Cover_Map_Instruction.md.
/// </summary>
public static class ArenaCoverSpec
{
	#region Measured Pose Heights
	public const float MeasurementToleranceMeters = 0.03f;

	public const float StandAimingMuzzleHeight = 1.393f;
	public const float StandAimingSightHeight = 1.434f;
	public const float StandHipFireMuzzleHeight = 1.239f;
	public const float StandHipFireSightHeight = 1.291f;
	/// <summary>Reference only: cover classes are not designed for standing Overhead.</summary>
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
	/// <summary>Reference only: standing Overhead fire is not used to calculate cover.</summary>
	public const float StandingOverheadFireMaxHeight = StandOverheadMuzzleHeight - FireClearanceMeters;
	public const float CrouchOverheadFireMaxHeight = CrouchOverheadMuzzleHeight - FireClearanceMeters;
	public const float CrouchHideMinHeight = CrouchBodyTopHeight + HideMarginMeters;
	/// <summary>Conservative full-cover minimum: 1.771 + 0.20 margin over standing Overhead.</summary>
	public const float TallWallMinHeight = StandingOverheadFireMaxHeight + 0.20f;
	#endregion

	#region Cover Classes
	// Class B - firing / crouch cover: crouch is fully hidden and cannot fire normally;
	// standing Aiming and crouch Overhead fire over it; corners/openings are always allowed.
	public const float CrouchCoverMinHeight = CrouchHideMinHeight;            // 1.122
	public const float CrouchCoverMaxHeight = StandingAimFireCoverMaxHeight;  // 1.313
	public const float CrouchCoverRecommendedHeight = 1.25f;

	// Class A - full protection: hides standing fully; nothing fires over it; fire only from
	// corners, doors and windows. Standing Overhead is not used in the calculation.
	public const float FullCoverHideMinHeight = StandingHideMinHeight;        // 1.719 - practical minimum (no standing Overhead)
	public const float FullCoverPracticalMinHeight = 1.72f;
	public const float FullCoverFenceHeight = 1.75f;                          // practical minimum fence
	public const float FullCoverMinHeight = TallWallMinHeight;                // 1.971 - conservative minimum for walls
	public const float FullCoverRecommendedHeight = 2.50f;
	#endregion

	#region Prototype Cover Dimensions
	public const float CrouchCoverHeight = CrouchCoverRecommendedHeight;
	public const float TallWallHeight = FullCoverRecommendedHeight;
	public const float FenceThickness = 0.25f;
	public const float WallThickness = 0.40f;
	public const float FenceSegmentLength = 3.00f;
	public const float WallModuleLength = 6.00f;
	public const float WallOpeningSideLength = 2.40f;
	public const float DoorWidth = 1.20f;
	public const float DoorHeight = 2.10f;
	public const float DoorMinWidth = 1.00f;
	public const float DoorMinHeight = 1.90f;
	public const float WindowSillHeight = 0.75f;
	public const float WindowOpeningTopHeight = 1.95f;
	public const float WindowOpeningWidth = 1.20f;
	public const float WindowMinWidth = 0.70f;
	public const float WindowSillMaxHeight = StandingAimFireCoverMaxHeight;          // 1.313
	public const float WindowTopMinHeight = ObservationEyeHeight + FireClearanceMeters; // 1.68
	public const float CornerWallLength = 3.00f;
	public const float CornerMinArmLength = 1.20f;
	public const float CornerHeight = FullCoverRecommendedHeight;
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

	public static bool IsCrouchCover(float _height)
	{
		return _height >= CrouchCoverMinHeight && _height <= CrouchCoverMaxHeight;
	}

	/// <summary>Practical full cover: hides standing and blocks all over-fire modes used by cover classes.</summary>
	public static bool IsPracticalFullCover(float _height)
	{
		return _height >= FullCoverHideMinHeight;
	}

	/// <summary>Conservative full cover for solid walls (margin over the reference standing Overhead limit).</summary>
	public static bool IsFullCover(float _height)
	{
		return _height >= FullCoverMinHeight;
	}

	/// <summary>
	/// Gaps where a solid standalone cover gives no usable class: can neither crouch-fire,
	/// nor hide crouch while allowing standing aimed fire, nor hide standing.
	/// Forbidden bands: (CrouchFireCoverMaxHeight; CrouchHideMinHeight) and
	/// (StandingAimFireCoverMaxHeight; StandingHideMinHeight).
	/// </summary>
	public static bool IsStandaloneSolidForbiddenBand(float _height)
	{
		if (_height <= 0f)
			return false;
		if (IsCrouchFireable(_height))
			return false;
		if (IsCrouchCover(_height))
			return false;
		if (IsPracticalFullCover(_height))
			return false;
		return true;
	}

	public static bool IsDoorOpeningValid(float _width, float _height)
	{
		return _width >= DoorMinWidth && _height >= DoorMinHeight;
	}

	public static bool IsWindowOpeningValid(float _width, float _sill, float _top)
	{
		return _width >= WindowMinWidth &&
		       _sill > 0f &&
		       _sill <= WindowSillMaxHeight &&
		       _top >= WindowTopMinHeight &&
		       _top > _sill;
	}

	public static bool IsTallWall(float _height)
	{
		return IsFullCover(_height);
	}
	#endregion
}
