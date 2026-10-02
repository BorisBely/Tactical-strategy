using NUnit.Framework;

public sealed class TargetSelectionThrottleTests
{
	[Test]
	public void FirstRun_AlwaysPasses()
	{
		Assert.That(TargetSelectionThrottle.ShouldRun(10f, -999f, 0.1f, false), Is.True);
	}

	[Test]
	public void RepeatInsideInterval_IsGated()
	{
		Assert.That(TargetSelectionThrottle.ShouldRun(10f, 10f, 0.1f, false), Is.False);
		Assert.That(TargetSelectionThrottle.ShouldRun(10.05f, 10f, 0.1f, false), Is.False);
	}

	[Test]
	public void AfterInterval_PassesAgain()
	{
		Assert.That(TargetSelectionThrottle.ShouldRun(10.1f, 10f, 0.1f, false), Is.True);
		Assert.That(TargetSelectionThrottle.ShouldRun(11f, 10f, 0.1f, false), Is.True);
	}

	[Test]
	public void Force_BypassesInterval()
	{
		Assert.That(TargetSelectionThrottle.ShouldRun(10f, 10f, 0.1f, true), Is.True);
		Assert.That(TargetSelectionThrottle.ShouldRun(10.01f, 10f, 0.1f, true), Is.True);
	}

	[Test]
	public void ZeroInterval_RestoresOldBehavior()
	{
		Assert.That(TargetSelectionThrottle.ShouldRun(10f, 10f, 0f, false), Is.True);
		Assert.That(TargetSelectionThrottle.ShouldRun(10f, 10f, -1f, false), Is.True);
	}

	[Test]
	public void DefaultInterval_IsPointOne()
	{
		Assert.That(TargetSelectionThrottle.DefaultMinIntervalSeconds, Is.EqualTo(0.1f));
	}
}
