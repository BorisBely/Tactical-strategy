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
		Assert.That(ArenaCoverSpec.CrouchAimingMuzzleHeight, Is.LessThan(ArenaCoverSpec.CrouchOverheadMuzzleHeight));
		Assert.That(ArenaCoverSpec.CrouchBodyTopHeight, Is.GreaterThan(ArenaCoverSpec.CrouchAimingMuzzleHeight));
		Assert.That(ArenaCoverSpec.CrouchOverheadTopHeight, Is.GreaterThan(ArenaCoverSpec.CrouchBodyTopHeight));

		Assert.That(ArenaCoverSpec.StandHipFireMuzzleHeight, Is.LessThan(ArenaCoverSpec.StandAimingMuzzleHeight));
		Assert.That(ArenaCoverSpec.StandAimingMuzzleHeight, Is.LessThan(ArenaCoverSpec.StandOverheadMuzzleHeight));
		Assert.That(ArenaCoverSpec.StandBodyTopHeight, Is.GreaterThan(ArenaCoverSpec.StandAimingMuzzleHeight));
		Assert.That(ArenaCoverSpec.StandOverheadTopHeight, Is.GreaterThan(ArenaCoverSpec.StandBodyTopHeight));
		Assert.That(ArenaCoverSpec.StandAimingMuzzleHeight, Is.GreaterThan(ArenaCoverSpec.CrouchOverheadTopHeight));
	}

	[Test]
	public void DerivedBands_FollowMeasuredHeights()
	{
		Assert.That(ArenaCoverSpec.CrouchFireCoverMaxHeight, Is.EqualTo(0.755f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingAimFireCoverMaxHeight, Is.EqualTo(1.313f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingHipFireCoverMaxHeight, Is.EqualTo(1.159f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingHideMinHeight, Is.EqualTo(1.719f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingOverheadFireMaxHeight, Is.EqualTo(1.771f).Within(0.001f));
		Assert.That(ArenaCoverSpec.CrouchOverheadFireMaxHeight, Is.EqualTo(0.768f).Within(0.001f));
		Assert.That(ArenaCoverSpec.CrouchHideMinHeight, Is.EqualTo(1.122f).Within(0.001f));
		Assert.That(ArenaCoverSpec.CrouchHideCoverMinHeight, Is.EqualTo(ArenaCoverSpec.CrouchHideTopHeight + ArenaCoverSpec.HideMarginMeters).Within(0.001f));
		Assert.That(ArenaCoverSpec.TallWallMinHeight, Is.EqualTo(1.971f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingHideMinHeight, Is.GreaterThan(ArenaCoverSpec.CrouchFireCoverMaxHeight));
	}

	[Test]
	public void LowHidePose_IsLowerThanCrouch_AndLowCoverUsesItEvenIfProtruding()
	{
		Assert.That(ArenaCoverSpec.CrouchHideTopHeight, Is.LessThan(ArenaCoverSpec.CrouchBodyTopHeight),
			"Crouch_Hide must lower the body vs regular crouch");
		Assert.That(ArenaCoverSpec.CrouchHideMuzzleHeight, Is.EqualTo(0.204f).Within(0.001f));
		Assert.That(ArenaCoverSpec.CrouchHideSightHeight, Is.EqualTo(0.523f).Within(0.001f));
		Assert.That(ArenaCoverSpec.CrouchHideTopHeight, Is.EqualTo(0.926f).Within(0.001f));
		Assert.That(ArenaCoverSpec.CrouchHideCoverMinHeight, Is.EqualTo(0.946f).Within(0.001f));
		Assert.That(ArenaCoverSpec.LowFenceHeight, Is.EqualTo(0.80f).Within(0.001f));
		Assert.That(ArenaCoverSpec.CrouchHideCoverMinHeight, Is.GreaterThan(ArenaCoverSpec.LowFenceHeight),
			"Crouch_Hide top protrudes above the 0.80 low cover; owner decision 2026-12-27: use the clip anyway");
		Assert.That(ArenaCoverSpec.CrouchAimingMuzzleForwardOffset, Is.EqualTo(1.066f).Within(0.001f));
	}

	[Test]
	public void LowFence_UsesCrouchAimPeek_AndIsNotForbidden()
	{
		float h = ArenaCoverSpec.LowFenceHeight;
		Assert.That(ArenaCoverSpec.LowCoverMaxHeight, Is.EqualTo(ArenaCoverSpec.LowFenceHeight).Within(0.001f));
		Assert.That(ArenaCoverSpec.IsLowCover(h), Is.True, "Low cover uses CrouchOver/Crouch_Aiming by height band");
		Assert.That(ArenaCoverSpec.IsCrouchFireable(h), Is.False,
			"Crouch muzzle clearance band is 0.755; the 0.80 low cover uses the pose even though it protrudes");
		Assert.That(ArenaCoverSpec.IsStandingAimFireable(h), Is.True);
		Assert.That(ArenaCoverSpec.IsStandingOverheadFireable(h), Is.True);
		Assert.That(ArenaCoverSpec.HidesStandingFully(h), Is.False);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(h), Is.False);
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
		Assert.That(ArenaCoverSpec.IsCrouchFireable(h), Is.False,
			"A standing fence must not be used as a crouch-fire cover");
		Assert.That(ArenaCoverSpec.IsCrouchOverheadFireable(h), Is.False,
			"Crouch overhead muzzle does not clear a standing fence");
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(h), Is.False);
	}

	[Test]
	public void SecondCover_StandingAimPeek_AndOrdinaryCrouchHideBand()
	{
		float h = ArenaCoverSpec.StandingAimCoverHeight;
		Assert.That(h, Is.EqualTo(1.25f).Within(0.001f));
		Assert.That(ArenaCoverSpec.IsLowCover(h), Is.False);
		Assert.That(ArenaCoverSpec.IsStandingAimFireable(h), Is.True,
			"standing aimed shot must clear the second cover");
		Assert.That(ArenaCoverSpec.IsStandingOverheadFireable(h), Is.True);
		Assert.That(ArenaCoverSpec.HidesStandingFully(h), Is.False,
			"second cover hides the unit crouching, not standing");
		Assert.That(h, Is.GreaterThanOrEqualTo(ArenaCoverSpec.CrouchHideMinHeight),
			"ordinary crouch (not Crouch_Hide) hides behind it");
		Assert.That(h, Is.LessThanOrEqualTo(ArenaCoverSpec.StandingAimFireCoverMaxHeight));
		Assert.That(h, Is.LessThan(ArenaCoverSpec.StandingHideMinHeight));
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
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(h), Is.False);
	}

	[Test]
	public void DoorAndWindow_ClearTheMeasuredStandingSilhouette()
	{
		Assert.That(ArenaCoverSpec.DoorHeight, Is.GreaterThan(ArenaCoverSpec.StandBodyTopHeight + 0.2f));
		Assert.That(ArenaCoverSpec.DoorWidth, Is.GreaterThanOrEqualTo(1.0f));
		Assert.That(ArenaCoverSpec.WindowSillHeight, Is.LessThanOrEqualTo(ArenaCoverSpec.CrouchFireCoverMaxHeight));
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
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(1.0f), Is.True);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(1.5f), Is.True);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(ArenaCoverSpec.LowFenceHeight), Is.False);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(ArenaCoverSpec.CrouchFireCoverMaxHeight), Is.False);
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
		Assert.That(ArenaCoverSpec.LowFenceHeight, Is.GreaterThan(settings.CrouchPelvisMeters));
		Assert.That(ArenaCoverSpec.LowFenceHeight, Is.LessThan(settings.CrouchHeadMeters));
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
