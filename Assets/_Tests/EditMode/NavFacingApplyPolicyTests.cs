using NUnit.Framework;

/// <summary>
/// Contract for the error-gated facing apply used by UnitNavLocomotionDriver.
/// The gate may sleep after alignment, but an unchanged fingerprint must not
/// suppress a rotation that still has residual yaw error.
/// </summary>
public sealed class NavFacingApplyPolicyTests
{
	private static NavFacingApplyPolicy.Input Input(int _fingerprint, float _yawError)
	{
		return new NavFacingApplyPolicy.Input
		{
			Fingerprint = _fingerprint,
			YawErrorDegrees = _yawError
		};
	}

	[Test]
	public void FirstApply_IsAllowed()
	{
		Assert.That(
			NavFacingApplyPolicy.ShouldApply(
				default,
				Input(17, 0f),
				NavFacingApplyPolicy.Config.Default,
				false,
				false),
			Is.True);
	}

	[Test]
	public void SameFingerprint_WithResidualError_KeepsApplying()
	{
		NavFacingApplyPolicy.State state = NavFacingApplyPolicy.RecordApply(17);
		Assert.That(
			NavFacingApplyPolicy.ShouldApply(
				state,
				Input(17, 5f),
				NavFacingApplyPolicy.Config.Default,
				false,
				false),
			Is.True);
	}

	[Test]
	public void SameFingerprint_BelowTolerance_Sleeps()
	{
		NavFacingApplyPolicy.State state = NavFacingApplyPolicy.RecordApply(17);
		Assert.That(
			NavFacingApplyPolicy.ShouldApply(
				state,
				Input(17, 0.1f),
				NavFacingApplyPolicy.Config.Default,
				false,
				false),
			Is.False);
	}

	[Test]
	public void ForceAndBypass_AlwaysApply()
	{
		NavFacingApplyPolicy.State state = NavFacingApplyPolicy.RecordApply(17);
		Assert.That(
			NavFacingApplyPolicy.ShouldApply(
				state,
				Input(17, 0f),
				NavFacingApplyPolicy.Config.Default,
				true,
				false),
			Is.True);
		Assert.That(
			NavFacingApplyPolicy.ShouldApply(
				state,
				Input(17, 0f),
				NavFacingApplyPolicy.Config.Default,
				false,
				true),
			Is.True);
	}
}
