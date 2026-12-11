using NUnit.Framework;

public sealed class VisionSteppedExposureTests
{
	[Test]
	public void ExposureForStep_MatchesAgreedLadder()
	{
		Assert.That(VisionSteppedExposure.ExposureForStep(VisionSteppedStep.Chest), Is.EqualTo(1f));
		Assert.That(VisionSteppedExposure.ExposureForStep(VisionSteppedStep.Crown), Is.EqualTo(0.5f));
		Assert.That(VisionSteppedExposure.ExposureForStep(VisionSteppedStep.Flank), Is.EqualTo(0.3f));
		Assert.That(VisionSteppedExposure.ExposureForStep(VisionSteppedStep.Hidden), Is.EqualTo(0f));
	}

	[Test]
	public void FlankExposure_CreepsCloseUp_HoldsAtDistance()
	{
		// A limb sticking out from behind a pillar must creep, not snap, to
		// detected: above acquire at point-blank (slow grow), below it as soon
		// as distance attenuates Q.
		float closeQ = DetectionQualityMath.VisibilityQuality(1f, 1f, VisionSteppedExposure.FlankExposure, 1f);
		Assert.That(closeQ, Is.GreaterThan(DetectionQualityMath.DefaultAcquireThreshold));
		float farQ = DetectionQualityMath.VisibilityQuality(0.68f, 1f, VisionSteppedExposure.FlankExposure, 1f);
		Assert.That(farQ, Is.LessThanOrEqualTo(DetectionQualityMath.DefaultAcquireThreshold));
		Assert.That(VisionSteppedExposure.FlankExposure, Is.LessThan(VisionSteppedExposure.CrownExposure));
	}

	[Test]
	public void FlankExposure_ProgressGrowsSlowerThanChest()
	{
		float chestQ = DetectionQualityMath.VisibilityQuality(1f, 1f, VisionSteppedExposure.ChestExposure, 1f);
		float flankQ = DetectionQualityMath.VisibilityQuality(1f, 1f, VisionSteppedExposure.FlankExposure, 1f);
		float chestGrown = DetectionReactionMath.IntegrateProgress(0f, chestQ, 0.1f, 1f);
		float flankGrown = DetectionReactionMath.IntegrateProgress(0f, flankQ, 0.1f, 1f);
		Assert.That(flankGrown, Is.GreaterThan(0f));
		Assert.That(flankGrown, Is.LessThan(chestGrown));
	}

	[Test]
	public void StanceFactor_StandingIsNeutral_CrouchAndProneDiscount()
	{
		Assert.That(VisionSteppedExposure.StanceFactor(LocomotionStance.Standing), Is.EqualTo(1f));
		Assert.That(VisionSteppedExposure.StanceFactor(LocomotionStance.Crouch), Is.EqualTo(0.6f).Within(1e-6f));
		Assert.That(VisionSteppedExposure.StanceFactor(LocomotionStance.Prone), Is.EqualTo(0.35f).Within(1e-6f));
	}

	[Test]
	public void Combine_ClampsToUnitRange()
	{
		Assert.That(VisionSteppedExposure.Combine(1f, LocomotionStance.Standing), Is.EqualTo(1f));
		Assert.That(VisionSteppedExposure.Combine(1f, LocomotionStance.Prone), Is.EqualTo(0.35f).Within(1e-6f));
		Assert.That(VisionSteppedExposure.Combine(0.5f, LocomotionStance.Crouch), Is.EqualTo(0.3f).Within(1e-6f));
		Assert.That(VisionSteppedExposure.Combine(0f, LocomotionStance.Prone), Is.EqualTo(0f));
	}

	[Test]
	public void Combine_StandingPreservesStepExposure()
	{
		Assert.That(
			VisionSteppedExposure.Combine(VisionSteppedExposure.CrownExposure, LocomotionStance.Standing),
			Is.EqualTo(VisionSteppedExposure.CrownExposure));
	}

	[Test]
	public void FlankHalfOffset_StaysOnBody_AndPositive()
	{
		// Probe point must sit ON the chest surface, never in the air beside it.
		Assert.That(VisionSteppedExposure.FlankHalfOffset(0.2f), Is.LessThan(0.2f));
		Assert.That(VisionSteppedExposure.FlankHalfOffset(0.2f), Is.GreaterThan(0f));
		Assert.That(VisionSteppedExposure.FlankHalfOffset(0.001f), Is.GreaterThan(0f));
	}
}
