using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Pins the measured animator-derived cover classes, minimal/optimal sizes and prototype
/// dimensions. Contract: _Docs/design/Cover_Map_Instruction.md.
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
		Assert.That(ArenaCoverSpec.CrouchOverheadMuzzleHeight, Is.GreaterThan(ArenaCoverSpec.CrouchAimingMuzzleHeight));
		Assert.That(ArenaCoverSpec.CrouchOverheadSightHeight, Is.GreaterThan(ArenaCoverSpec.CrouchAimingSightHeight));
		Assert.That(ArenaCoverSpec.CrouchOverheadMuzzleHeight, Is.LessThanOrEqualTo(ArenaCoverSpec.CrouchOverheadSightHeight));
	}

	[Test]
	public void DerivedBands_FollowMeasuredHeights()
	{
		Assert.That(ArenaCoverSpec.CrouchFireCoverMaxHeight, Is.EqualTo(0.755f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingAimFireCoverMaxHeight, Is.EqualTo(1.313f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingHipFireCoverMaxHeight, Is.EqualTo(1.159f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingHideMinHeight, Is.EqualTo(1.719f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingOverheadFireMaxHeight, Is.EqualTo(1.771f).Within(0.001f));
		Assert.That(ArenaCoverSpec.CrouchOverheadFireMaxHeight, Is.EqualTo(1.342f).Within(0.001f));
		Assert.That(ArenaCoverSpec.CrouchHideMinHeight, Is.EqualTo(1.122f).Within(0.001f));
		Assert.That(ArenaCoverSpec.StandingHideMinHeight, Is.GreaterThan(ArenaCoverSpec.CrouchFireCoverMaxHeight));
	}

	[Test]
	public void CoverClasses_FollowMeasuredBands()
	{
		Assert.That(ArenaCoverSpec.CrouchCoverMinHeight, Is.EqualTo(ArenaCoverSpec.CrouchHideMinHeight));
		Assert.That(ArenaCoverSpec.CrouchCoverMaxHeight, Is.EqualTo(ArenaCoverSpec.StandingAimFireCoverMaxHeight));
		Assert.That(ArenaCoverSpec.CrouchCoverMinHeight, Is.LessThan(ArenaCoverSpec.CrouchCoverMaxHeight));
		Assert.That(ArenaCoverSpec.CrouchCoverMaxHeight, Is.LessThanOrEqualTo(ArenaCoverSpec.CrouchOverheadFireMaxHeight),
			"Crouch cover must allow crouch Overhead fire over the top");

		Assert.That(ArenaCoverSpec.FullCoverHideMinHeight, Is.EqualTo(ArenaCoverSpec.StandingHideMinHeight));
		Assert.That(ArenaCoverSpec.FullCoverMinHeight, Is.EqualTo(2.00f).Within(0.001f),
			"Class A minimum is unified at 2.0 m for walls, corners, perimeter and fences");
		Assert.That(ArenaCoverSpec.FullCoverMinHeight, Is.GreaterThan(ArenaCoverSpec.FullCoverHideMinHeight));
		Assert.That(ArenaCoverSpec.FullCoverMinHeight, Is.GreaterThan(ArenaCoverSpec.CrouchCoverMaxHeight));
		Assert.That(ArenaCoverSpec.FullCoverMinHeight, Is.GreaterThan(ArenaCoverSpec.CrouchOverheadFireMaxHeight),
			"Full cover must block crouch Overhead fire over the top");
		Assert.That(ArenaCoverSpec.FullCoverMinHeight, Is.GreaterThan(ArenaCoverSpec.StandingOverheadFireMaxHeight),
			"Full cover minimum keeps a margin over the reference standing Overhead limit");
		Assert.That(ArenaCoverSpec.FullCoverFenceHeight, Is.EqualTo(ArenaCoverSpec.FullCoverMinHeight));
		Assert.That(ArenaCoverSpec.FullCoverRecommendedHeight, Is.GreaterThanOrEqualTo(ArenaCoverSpec.FullCoverMinHeight));
	}

	[Test]
	public void CrouchCover_IsFiringCover_AndHidesCrouchedUnit()
	{
		float h = ArenaCoverSpec.CrouchCoverHeight;
		Assert.That(ArenaCoverSpec.IsCrouchCover(h), Is.True);
		Assert.That(ArenaCoverSpec.HidesCrouchFully(h), Is.True, "Crouched unit must be hidden behind the crouch cover");
		Assert.That(ArenaCoverSpec.IsStandingAimFireable(h), Is.True, "Standing Aiming must fire over the crouch cover");
		Assert.That(ArenaCoverSpec.IsCrouchOverheadFireable(h), Is.True, "Crouch Overhead must fire over the crouch cover");
		Assert.That(ArenaCoverSpec.IsCrouchFireable(h), Is.False, "Crouch cover is too tall for normal crouch aimed fire");
		Assert.That(ArenaCoverSpec.HidesStandingFully(h), Is.False, "Standing stays exposed above the crouch cover");
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(h), Is.False);
	}

	[Test]
	public void CrouchCover_Bounds_AcceptOnlyFiringBand()
	{
		float min = ArenaCoverSpec.CrouchCoverMinHeight;
		float max = ArenaCoverSpec.CrouchCoverMaxHeight;
		Assert.That(ArenaCoverSpec.IsCrouchCover(min), Is.True, "Minimum crouch cover height must be valid");
		Assert.That(ArenaCoverSpec.IsCrouchCover(max), Is.True, "Maximum crouch cover height must be valid");
		Assert.That(ArenaCoverSpec.IsCrouchCover(min - 0.01f), Is.False, "Below minimum the crouched unit is not hidden");
		Assert.That(ArenaCoverSpec.IsCrouchCover(max + 0.01f), Is.False, "Above maximum standing Aiming cannot fire over");
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(min - 0.01f), Is.True);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(max + 0.01f), Is.True);
	}

	[Test]
	public void FullCoverFence_IsFullCover_WithoutFireOver()
	{
		float h = ArenaCoverSpec.FullCoverFenceHeight;
		Assert.That(h, Is.EqualTo(2.00f).Within(0.001f));
		Assert.That(ArenaCoverSpec.HidesStandingFully(h), Is.True);
		Assert.That(ArenaCoverSpec.IsFullCover(h), Is.True);
		Assert.That(ArenaCoverSpec.IsStandingAimFireable(h), Is.False, "Standing Aiming must not fire over a full cover fence");
		Assert.That(ArenaCoverSpec.IsCrouchOverheadFireable(h), Is.False, "Crouch Overhead must not fire over a full cover fence");
		Assert.That(ArenaCoverSpec.IsCrouchFireable(h), Is.False, "Full cover must not be used as a crouch-fire cover");
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(h), Is.False);
	}

	[Test]
	public void TallWall_IsFullCover_AndBlocksOverheadFire()
	{
		float h = ArenaCoverSpec.TallWallHeight;
		Assert.That(ArenaCoverSpec.IsFullCover(h), Is.True);
		Assert.That(ArenaCoverSpec.IsTallWall(h), Is.True);
		Assert.That(ArenaCoverSpec.HidesStandingFully(h), Is.True);
		Assert.That(ArenaCoverSpec.IsStandingOverheadFireable(h), Is.False,
			"Tall wall must require corners/windows/doors instead of overhead fire");
		Assert.That(ArenaCoverSpec.IsStandingAimFireable(h), Is.False);
		Assert.That(ArenaCoverSpec.IsCrouchOverheadFireable(h), Is.False);
		Assert.That(ArenaCoverSpec.IsCrouchFireable(h), Is.False);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(h), Is.False);

		float min = ArenaCoverSpec.FullCoverMinHeight;
		Assert.That(ArenaCoverSpec.IsFullCover(min), Is.True);
		Assert.That(ArenaCoverSpec.IsStandingOverheadFireable(min), Is.False,
			"Full cover minimum keeps a margin over the reference standing Overhead limit");
		Assert.That(ArenaCoverSpec.IsFullCover(min - 0.01f), Is.False, "Below 2.0 m is not a full cover class A piece");
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(min - 0.01f), Is.True);
	}

	[Test]
	public void DoorAndWindow_MinimumAndRecommendedSizes_ClearStandingFire()
	{
		Assert.That(ArenaCoverSpec.DoorMinWidth, Is.GreaterThanOrEqualTo(0.7f));
		Assert.That(ArenaCoverSpec.DoorMinHeight, Is.GreaterThan(ArenaCoverSpec.StandBodyTopHeight + 0.2f));
		Assert.That(ArenaCoverSpec.IsDoorOpeningValid(ArenaCoverSpec.DoorWidth, ArenaCoverSpec.DoorHeight), Is.True,
			"Recommended door must satisfy the minimums");
		Assert.That(ArenaCoverSpec.DoorWidth, Is.GreaterThanOrEqualTo(ArenaCoverSpec.DoorMinWidth));
		Assert.That(ArenaCoverSpec.DoorHeight, Is.GreaterThanOrEqualTo(ArenaCoverSpec.DoorMinHeight));
		Assert.That(ArenaCoverSpec.IsDoorOpeningValid(ArenaCoverSpec.DoorMinWidth, ArenaCoverSpec.DoorMinHeight), Is.True);

		Assert.That(ArenaCoverSpec.WindowMinWidth, Is.GreaterThanOrEqualTo(0.7f));
		Assert.That(ArenaCoverSpec.WindowSillMaxHeight,
			Is.EqualTo(ArenaCoverSpec.StandAimingMuzzleHeight - ArenaCoverSpec.FireClearanceMeters).Within(0.001f),
			"Highest sill still lets the standing Aiming muzzle clear with fire clearance");
		Assert.That(ArenaCoverSpec.WindowTopMinHeight, Is.GreaterThanOrEqualTo(ArenaCoverSpec.ObservationEyeHeight),
			"Standing eye must clear the top of the opening");
		Assert.That(ArenaCoverSpec.IsWindowOpeningValid(
			ArenaCoverSpec.WindowOpeningWidth, ArenaCoverSpec.WindowSillHeight, ArenaCoverSpec.WindowOpeningTopHeight), Is.True,
			"Recommended window opening must satisfy the minimums");
		Assert.That(ArenaCoverSpec.WindowOpeningWidth, Is.GreaterThanOrEqualTo(ArenaCoverSpec.WindowMinWidth));
		Assert.That(ArenaCoverSpec.WindowSillHeight, Is.LessThanOrEqualTo(ArenaCoverSpec.WindowSillMaxHeight));
		Assert.That(ArenaCoverSpec.WindowSillHeight, Is.LessThanOrEqualTo(ArenaCoverSpec.CrouchFireCoverMaxHeight),
			"Recommended sill also serves as crouch-fire cover");
		Assert.That(ArenaCoverSpec.WindowOpeningTopHeight, Is.GreaterThanOrEqualTo(ArenaCoverSpec.WindowTopMinHeight));
		Assert.That(ArenaCoverSpec.WindowOpeningTopHeight, Is.LessThan(ArenaCoverSpec.TallWallHeight));
		Assert.That(ArenaCoverSpec.IsWindowOpeningValid(
			ArenaCoverSpec.WindowMinWidth, ArenaCoverSpec.WindowSillMaxHeight, ArenaCoverSpec.WindowTopMinHeight), Is.True);
	}

	[Test]
	public void Corner_MinimumAndRecommendedCoverFullHeight()
	{
		Assert.That(ArenaCoverSpec.CornerWallLength, Is.GreaterThanOrEqualTo(ArenaCoverSpec.CornerMinArmLength));
		Assert.That(ArenaCoverSpec.CornerHeight, Is.GreaterThanOrEqualTo(ArenaCoverSpec.FullCoverMinHeight));
		Assert.That(ArenaCoverSpec.IsFullCover(ArenaCoverSpec.CornerHeight), Is.True);
		Assert.That(ArenaCoverSpec.HidesStandingFully(ArenaCoverSpec.CornerHeight), Is.True);
	}

	[Test]
	public void CoverGeometry_FitsBakeSettings()
	{
		var bake = new CoverGenerationSettings();
		Assert.That(ArenaCoverSpec.WallThickness, Is.LessThanOrEqualTo(bake.MaxOpeningWallThicknessMeters));
		Assert.That(ArenaCoverSpec.FenceThickness, Is.LessThanOrEqualTo(bake.MaxOpeningWallThicknessMeters));
		Assert.That(ArenaCoverSpec.DoorWidth, Is.InRange(bake.MinOpeningWidthMeters, bake.MaxOpeningWidthMeters));
		Assert.That(ArenaCoverSpec.WindowOpeningWidth, Is.InRange(bake.MinOpeningWidthMeters, bake.MaxOpeningWidthMeters));
		Assert.That(ArenaCoverSpec.DoorWidth, Is.GreaterThanOrEqualTo(bake.MinOpeningWidthMeters));
		Assert.That(ArenaCoverSpec.WindowOpeningWidth, Is.GreaterThanOrEqualTo(bake.MinOpeningWidthMeters));
		Assert.That(ArenaCoverSpec.WallOpeningSideLength, Is.GreaterThanOrEqualTo(bake.MinOpeningSurfaceLengthMeters));
		Assert.That(ArenaCoverSpec.WallOpeningSideLength * 2f + ArenaCoverSpec.WindowOpeningWidth,
			Is.EqualTo(ArenaCoverSpec.WallModuleLength).Within(0.001f));
		Assert.That(ArenaCoverSpec.WallOpeningSideLength * 2f + ArenaCoverSpec.DoorWidth,
			Is.EqualTo(ArenaCoverSpec.WallModuleLength).Within(0.001f));
		Assert.That(ArenaCoverSpec.CornerMinArmLength, Is.GreaterThanOrEqualTo(bake.MinProtectedCornerArmLengthMeters));
		Assert.That(ArenaCoverSpec.HideMarginMeters, Is.GreaterThan(0f));
		Assert.That(ArenaCoverSpec.FireClearanceMeters, Is.GreaterThan(0f));
	}

	[Test]
	public void ForbiddenBand_RejectsExampleHeights()
	{
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(0.9f), Is.True);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(1.0f), Is.True);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(1.5f), Is.True);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(1.75f), Is.True,
			"Below the unified 2.0 m full cover minimum is forbidden");
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(1.9f), Is.True);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(ArenaCoverSpec.StandingHideMinHeight), Is.True,
			"1.719 hides standing but stays below the 2.0 m full cover minimum");
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(ArenaCoverSpec.CrouchFireCoverMaxHeight), Is.False);
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(ArenaCoverSpec.CrouchCoverHeight), Is.False,
			"Crouch-hidden + standing Aiming / crouch Overhead fire cover is a valid class");
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(ArenaCoverSpec.FullCoverMinHeight), Is.False,
			"Full cover minimum 2.0 m is a valid class");
		Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(ArenaCoverSpec.FullCoverFenceHeight), Is.False);
	}

	[Test]
	public void PrototypeHeights_MatchClassificationThresholds()
	{
		var settings = new CoverClassificationSettings();
		Assert.That(ArenaCoverSpec.CrouchCoverHeight, Is.GreaterThan(settings.CrouchHeadMeters),
			"Crouch cover hides the crouched silhouette including head");
		Assert.That(ArenaCoverSpec.CrouchCoverHeight, Is.LessThan(settings.StandingTorsoMeters),
			"Standing torso stays exposed above the crouch cover");
		Assert.That(ArenaCoverSpec.CrouchCoverHeight, Is.LessThanOrEqualTo(ArenaCoverSpec.StandingAimFireCoverMaxHeight));
		Assert.That(ArenaCoverSpec.CrouchCoverHeight, Is.LessThanOrEqualTo(ArenaCoverSpec.CrouchOverheadFireMaxHeight));
		Assert.That(ArenaCoverSpec.FullCoverFenceHeight, Is.GreaterThan(settings.StandingHeadMeters));
		Assert.That(ArenaCoverSpec.FullCoverFenceHeight, Is.GreaterThan(ArenaCoverSpec.CrouchHideMinHeight));
		Assert.That(ArenaCoverSpec.TallWallHeight, Is.GreaterThan(settings.StandingHeadMeters));
	}
}
