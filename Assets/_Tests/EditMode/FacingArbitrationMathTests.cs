using NUnit.Framework;

/// <summary>
/// HighReady walking hysteresis: enter Target above 35°, return to Movement at 30°.
/// </summary>
public sealed class FacingArbitrationMathTests
{
	private const float k_Enter = 35f;
	private const float k_Return = 30f;

	[Test]
	public void BelowEnter_StaysMovement()
	{
		Assert.That(
			FacingArbitrationMath.ResolveHighReadyTargetMode(false, 34f, k_Enter, k_Return),
			Is.False);
	}

	[Test]
	public void AboveEnter_SwitchesToTarget()
	{
		Assert.That(
			FacingArbitrationMath.ResolveHighReadyTargetMode(false, 36f, k_Enter, k_Return),
			Is.True);
	}

	[Test]
	public void BetweenThresholds_KeepsCurrentMode()
	{
		Assert.That(
			FacingArbitrationMath.ResolveHighReadyTargetMode(true, 32f, k_Enter, k_Return),
			Is.True);
		Assert.That(
			FacingArbitrationMath.ResolveHighReadyTargetMode(false, 32f, k_Enter, k_Return),
			Is.False);
	}

	[Test]
	public void BelowReturn_LeavesTargetMode()
	{
		Assert.That(
			FacingArbitrationMath.ResolveHighReadyTargetMode(true, 29f, k_Enter, k_Return),
			Is.False);
	}
}
