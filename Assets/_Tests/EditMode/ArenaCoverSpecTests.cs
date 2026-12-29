using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Pins the measured animator-derived cover bands and the prototype cover dimensions.
/// See _Docs/Metrics/CoverArena and _Docs/reports/CoverArena-Report.md.
/// </summary>
public sealed class ArenaCoverSpecTests
{
	[Test]
	public void MeasuredPoseHeights_AreOrderedAsExpected()
	{
		Assert.That(ArenaCoverSpec.CrouchHipFireMuzzleHeight, Is.LessThan(ArenaCoverSpec.CrouchAimingMuzzleHeight));
		Assert.That(ArenaCoverSpec.CrouchBodyTopHeight, Is.GreaterThan(ArenaCoverSpec.CrouchAimingMuzzleHeight));

		Assert.That(ArenaCoverSpec.StandingHideOverheadMuzzleHeight, Is.LessThan(ArenaCoverSpec.StandingHideOverheadSightHeight));
		Assert.That(ArenaCoverSpec.StandingHideOverheadSightHeight, Is.LessThan(ArenaCoverSpec.StandingHideOverheadTopHeight));
		Assert.That(ArenaCoverSpec.StandingHideOverheadMuzzleHeight, Is.GreaterThan(ArenaCoverSpec.StandingAimCoverHeight));
		Assert.That(ArenaCoverSpec.StandAimingMuzzleHeight, Is.GreaterThan(ArenaCoverSpec.StandingHideOverheadTopHeight));

		Assert.That(ArenaCoverSpec.StandHipFireMuzzleHeight, Is.LessThan(ArenaCoverSpec.StandAimingMuzzleHeight));
		Assert.That(ArenaCoverSpec.StandAimingMuzzleHeight, Is.LessThan(ArenaCoverSpec.StandOverheadMuzzleHeight));
		Assert.That(ArenaCoverSpec.StandBodyTopHeight, Is.GreaterThan(ArenaCoverSpec.StandAimingMuzzleHeight));
		Assert.That(ArenaCoverSpec.StandOverheadTopHeight, Is.GreaterThan(ArenaCoverSpec.StandBodyTopHeight));
		Assert.That(ArenaCoverSpec.StandAimingMuzzleHeight, Is.GreaterThan(ArenaCoverSpec.CrouchBodyTopHeight));
	}

	[Test]
	public void DerivedBands_FollowMeasuredHeights()
	{
		Assert.That(ArenaCoverSpec.StandingAimFireCoverMaxHeight, Is.EqualTo(1.313f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingHipFireCoverMaxHeight, Is.EqualTo(1.159f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingHideMinHeight, Is.EqualTo(1.719f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingOverheadFireMaxHeight, Is.EqualTo(1.771f).Within(0.001f));
		Assert.That(ArenaCoverSpec.CrouchHideMinHeight, Is.EqualTo(1.122f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingHideOverheadFireMaxHeight,
			Is.EqualTo(ArenaCoverSpec.StandingHideOverheadMuzzleHeight - ArenaCoverSpec.StandingHideOverheadFireClearanceMeters)
				.Within(0.001f));
		Assert.That(ArenaCoverSpec.TallWallMinHeight, Is.EqualTo(1.971f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingHideMinHeight, Is.GreaterThan(ArenaCoverSpec.StandingAimFireCoverMaxHeight));
		Assert.That(ArenaCoverSpec.StandingHideOverheadFireClearanceMeters, Is.GreaterThan(0f));
		Assert.That(ArenaCoverSpec.StandingHideOverheadFireClearanceMeters, Is.LessThan(ArenaCoverSpec.FireClearanceMeters),
			"measured overhead clearance (~0.03) is below the 0.08 orientation; owner accepted pending review");
	}

	[Test]
	public void StandingHideOverheadPose_MeasuredValues_AndFireBand()
	{
		Assert.That(ArenaCoverSpec.StandingHideOverheadMuzzleHeight, Is.EqualTo(1.284f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingHideOverheadSightHeight, Is.EqualTo(1.331f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingHideOverheadTopHeight, Is.EqualTo(1.373f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingHideOverheadLeftHandHeight, Is.EqualTo(1.213f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingHideOverheadRightHandHeight, Is.EqualTo(1.231f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingHideOverheadMuzzleForwardOffset, Is.EqualTo(0.951f).Within(0.001f));
		float clearance = ArenaCoverSpec.StandingHideOverheadMuzzleHeight - ArenaCoverSpec.StandingAimCoverHeight;
		Assert.That(clearance, Is.EqualTo(0.034f).Within(0.001f));
		Assert.That(clearance, Is.GreaterThan(ArenaCoverSpec.StandingHideOverheadFireClearanceMeters),
			"measured clearance must pass the blind fire gate");
		Assert.That(ArenaCoverSpec.StandingHideOverheadTopHeight, Is.GreaterThan(ArenaCoverSpec.StandingAimCoverHeight),
			"arms and weapon protrude above the 1.25 cover");
		Assert.That(ArenaCoverSpec.StandingHideOverheadTopHeight, Is.LessThan(ArenaCoverSpec.StandAimingMuzzleHeight));
		Assert.That(ArenaCoverSpec.CrouchAimingMuzzleForwardOffset, Is.EqualTo(1.066f).Within(0.001f));
	}

	[Test]
	public void LowCover_080_IsBelowHideBand_AndForbidden()
	{
		Assert.That(0.80f, Is.LessThan(ArenaCoverSpec.CrouchHideMinHeight),
			"no cover below the ordinary crouch hide band");
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(0.80f), Is.True);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(1.0f), Is.True);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(ArenaCoverSpec.CrouchHideMinHeight - 0.01f), Is.True);
		Assert.That(ArenaCoverSpec.SupportsStandingHideOverheadFire(0.80f), Is.False);
		Assert.That(ArenaCoverSpec.SupportsStandingHideOverheadFire(1.0f), Is.False);
	}

	[Test]
	public void StandingFence_HidesStandingFully_AndSupportsStandingOverheadFire()
	{
		float h = ArenaCoverSpec.StandingFenceHeight;
		Assert.That(h, Is.EqualTo(1.75f).Within(0.001f));
		Assert.That(ArenaCoverSpec.HidesStandingFully(h), Is.True);
		Assert.That(ArenaCoverSpec.IsStandingOverheadFireable(h), Is.True,
			"Standing overhead muzzle must clear the standing fence");
		Assert.That(ArenaCoverSpec.IsStandingAimFireable(h), Is.False,
			"A standing fence must not allow normal aimed fire over the top");
		Assert.That(ArenaCoverSpec.SupportsStandingHideOverheadFire(h), Is.False,
			"Blind hide + overhead fire is only for the second-cover band");
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(h), Is.False);
	}

	[Test]
	public void SecondCover_StandingAimPeek_AndOrdinaryCrouchHideBand()
	{
		float h = ArenaCoverSpec.StandingAimCoverHeight;
		Assert.That(h, Is.EqualTo(1.25f).Within(0.001f));
		Assert.That(ArenaCoverSpec.IsStandingAimFireable(h), Is.True,
			"standing aimed shot must clear the second cover");
		Assert.That(ArenaCoverSpec.IsStandingOverheadFireable(h), Is.True);
		Assert.That(ArenaCoverSpec.HidesStandingFully(h), Is.False,
			"second cover hides the unit crouching, not standing");
		Assert.That(h, Is.GreaterThanOrEqualTo(ArenaCoverSpec.CrouchHideMinHeight),
			"ordinary crouch hides behind it");
		Assert.That(h, Is.LessThanOrEqualTo(ArenaCoverSpec.StandingAimFireCoverMaxHeight));
		Assert.That(h, Is.LessThan(ArenaCoverSpec.StandingHideMinHeight));
		Assert.That(ArenaCoverSpec.SupportsStandingHideOverheadFire(h), Is.True,
			"second cover supports blind hide + overhead fire");
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(h), Is.False);
	}

	[Test]
	public void TallWall_BlocksOverheadFire()
	{
		float h = ArenaCoverSpec.TallWallHeight;
		Assert.That(ArenaCoverSpec.IsTallWall(h), Is.True);
		Assert.That(ArenaCoverSpec.HidesStandingFully(h), Is.True);
		Assert.That(ArenaCoverSpec.IsStandingOverheadFireable(h), Is.False,
			"Tall wall must require corners/windows/doors instead of overhead fire");
		Assert.That(ArenaCoverSpec.SupportsStandingHideOverheadFire(h), Is.False);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(h), Is.False);
	}

	[Test]
	public void TallWall_SupportsBlindSideFire_OnBothEdges()
	{
		float h = ArenaCoverSpec.TallWallHeight;
		Assert.That(ArenaCoverSpec.SupportsStandingBlindSideFire(h, CoverPeekKind.SideRight), Is.True);
		Assert.That(ArenaCoverSpec.SupportsStandingBlindSideFire(h, CoverPeekKind.SideLeft), Is.True);
		Assert.That(ArenaCoverSpec.SupportsStandingBlindSideFire(h, CoverPeekKind.DirectStanding), Is.False);
		Assert.That(ArenaCoverSpec.SupportsStandingBlindSideFire(ArenaCoverSpec.StandingFenceHeight, CoverPeekKind.SideLeft),
			Is.False, "blind side fire is only for tall walls");
		Assert.That(ArenaCoverSpec.BlindLeftRootInsetMeters, Is.EqualTo(0.17f).Within(0.001f),
			"BlindLeft inset compensates non-mirrored muzzle x for corner clearance");
		Assert.That(ArenaCoverSpec.BlindLeftRootBackOffsetMeters, Is.EqualTo(0.22f).Within(0.001f));
	}

	[Test]
	public void DoorAndWindow_ClearTheMeasuredStandingSilhouette()
	{
		Assert.That(ArenaCoverSpec.DoorHeight, Is.GreaterThan(ArenaCoverSpec.StandBodyTopHeight + 0.2f));
		Assert.That(ArenaCoverSpec.DoorWidth, Is.GreaterThanOrEqualTo(1.0f));
		Assert.That(ArenaCoverSpec.WindowSillHeight, Is.EqualTo(0.75f).Within(0.001f),
			"window sill is a separate exception, not a low cover");
		Assert.That(ArenaCoverSpec.WindowSillHeight, Is.LessThan(ArenaCoverSpec.CrouchHideMinHeight));
		Assert.That(ArenaCoverSpec.WindowOpeningTopHeight, Is.GreaterThan(ArenaCoverSpec.StandBodyTopHeight + 0.2f));
		Assert.That(ArenaCoverSpec.WindowOpeningTopHeight, Is.LessThan(ArenaCoverSpec.TallWallHeight));
		Assert.That(ArenaCoverSpec.WindowOpeningWidth, Is.GreaterThanOrEqualTo(0.7f));
		Assert.That(ArenaCoverSpec.WindowOpeningWidth, Is.LessThanOrEqualTo(3.5f));
	}

	[Test]
	public void CoverGeometry_FitsBakeSettings()
	{
		var bake = new CoverGenerationSettings();
		Assert.That(ArenaCoverSpec.WallThickness, Is.LessThanOrEqualTo(bake.MaxOpeningWallThicknessMeters));
		Assert.That(ArenaCoverSpec.FenceThickness, Is.LessThanOrEqualTo(bake.MaxOpeningWallThicknessMeters));
		Assert.That(ArenaCoverSpec.DoorWidth, Is.InRange(bake.MinOpeningWidthMeters, bake.MaxOpeningWidthMeters));
		Assert.That(ArenaCoverSpec.WindowOpeningWidth, Is.InRange(bake.MinOpeningWidthMeters, bake.MaxOpeningWidthMeters));
		Assert.That(ArenaCoverSpec.WallOpeningSideLength, Is.GreaterThanOrEqualTo(bake.MinOpeningSurfaceLengthMeters));
		Assert.That(ArenaCoverSpec.WallOpeningSideLength * 2f + ArenaCoverSpec.WindowOpeningWidth,
			Is.EqualTo(ArenaCoverSpec.WallModuleLength).Within(0.001f));
		Assert.That(ArenaCoverSpec.WallOpeningSideLength * 2f + ArenaCoverSpec.DoorWidth,
			Is.EqualTo(ArenaCoverSpec.WallModuleLength).Within(0.001f));
		Assert.That(ArenaCoverSpec.HideMarginMeters, Is.GreaterThan(0f));
		Assert.That(ArenaCoverSpec.FireClearanceMeters, Is.GreaterThan(0f));
	}

	[Test]
	public void ForbiddenBand_RejectsExampleHeights_ButAllowsSecondCoverBand()
	{
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(0f), Is.False);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(0.5f), Is.True);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(0.80f), Is.True,
			"low cover is fully removed from the active model");
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(1.0f), Is.True);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(1.5f), Is.True);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(ArenaCoverSpec.CrouchHideMinHeight - 0.01f), Is.True);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(ArenaCoverSpec.CrouchHideMinHeight), Is.False);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(ArenaCoverSpec.StandingAimCoverHeight), Is.False);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(ArenaCoverSpec.StandingAimFireCoverMaxHeight), Is.False);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(ArenaCoverSpec.StandingAimFireCoverMaxHeight + 0.01f), Is.True);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(ArenaCoverSpec.StandingHideMinHeight), Is.False);
	}

	[Test]
	public void PrototypeHeights_MatchClassificationThresholds()
	{
		var settings = new CoverClassificationSettings();
		Assert.That(ArenaCoverSpec.StandingFenceHeight, Is.GreaterThan(settings.StandingHeadMeters));
		Assert.That(ArenaCoverSpec.TallWallHeight, Is.GreaterThan(settings.StandingHeadMeters));
		Assert.That(ArenaCoverSpec.StandingFenceHeight, Is.GreaterThan(ArenaCoverSpec.CrouchHideMinHeight));
		Assert.That(ArenaCoverSpec.StandingAimCoverHeight, Is.GreaterThan(ArenaCoverSpec.CrouchHideMinHeight));
		Assert.That(ArenaCoverSpec.StandingAimCoverHeight, Is.LessThan(ArenaCoverSpec.StandingHideMinHeight));
	}

	[Test]
	public void ExpandedArena_Constants_FitLayoutAndBakeRules()
	{
		Assert.That(ArenaCoverSpec.ArenaHalfX, Is.EqualTo(36f).Within(0.001f));
		Assert.That(ArenaCoverSpec.ArenaHalfZ, Is.EqualTo(32f).Within(0.001f));
		Assert.That(ArenaCoverSpec.ArenaGroundWidth, Is.EqualTo(72f).Within(0.001f));
		Assert.That(ArenaCoverSpec.ArenaGroundDepth, Is.EqualTo(64f).Within(0.001f));
		Assert.That(ArenaCoverSpec.ArenaPlayableHalfX, Is.EqualTo(35f).Within(0.001f));
		Assert.That(ArenaCoverSpec.ArenaPlayableHalfZ, Is.EqualTo(31f).Within(0.001f));

		var bake = new CoverGenerationSettings();
		Assert.That(ArenaCoverSpec.RoomDoorWidth, Is.EqualTo(1.60f).Within(0.001f));
		Assert.That(ArenaCoverSpec.HallOpeningWidth, Is.EqualTo(2.40f).Within(0.001f));
		Assert.That(ArenaCoverSpec.RoomDoorWidth, Is.InRange(bake.MinOpeningWidthMeters, bake.MaxOpeningWidthMeters));
		Assert.That(ArenaCoverSpec.HallOpeningWidth, Is.InRange(bake.MinOpeningWidthMeters, bake.MaxOpeningWidthMeters));
		Assert.That(ArenaCoverSpec.RoomDoorWidth, Is.GreaterThan(ArenaCoverSpec.DoorWidth));
		Assert.That(ArenaCoverSpec.HallOpeningWidth, Is.GreaterThan(ArenaCoverSpec.RoomDoorWidth));
		Assert.That(ArenaCoverSpec.RoomDoorHeight, Is.EqualTo(2.30f).Within(0.001f));
		Assert.That(ArenaCoverSpec.HallOpeningHeight, Is.EqualTo(2.30f).Within(0.001f));
		Assert.That(ArenaCoverSpec.RoomDoorHeight, Is.GreaterThan(ArenaCoverSpec.StandBodyTopHeight + 0.2f));
		Assert.That(ArenaCoverSpec.HallOpeningHeight, Is.GreaterThan(ArenaCoverSpec.DoorHeight));
		Assert.That(ArenaCoverSpec.CorridorPinchWidth, Is.EqualTo(2.20f).Within(0.001f));
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(ArenaCoverSpec.VehicleSilhouetteHeight), Is.False);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(ArenaCoverSpec.ColumnHeight), Is.False);
	}
}
