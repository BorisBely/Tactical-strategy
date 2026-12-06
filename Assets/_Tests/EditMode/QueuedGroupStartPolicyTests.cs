using NUnit.Framework;

public sealed class QueuedGroupStartPolicyTests
{
	[Test]
	public void ShouldStartGroup_RequiresAtLeastTwoActivated()
	{
		Assert.That(
			QueuedGroupStartPolicy.ShouldStartGroup(0, 4, 10f, 0f),
			Is.False);
		Assert.That(
			QueuedGroupStartPolicy.ShouldStartGroup(1, 4, 10f, 0f),
			Is.False);
	}

	[Test]
	public void ShouldStartGroup_AllActivated_StartsImmediately()
	{
		Assert.That(
			QueuedGroupStartPolicy.ShouldStartGroup(4, 4, 1f, 0f),
			Is.True);
	}

	[Test]
	public void ShouldStartGroup_PartialGroup_WaitsForWindow()
	{
		Assert.That(
			QueuedGroupStartPolicy.ShouldStartGroup(2, 4, 0.4f, 0f),
			Is.False);
		Assert.That(
			QueuedGroupStartPolicy.ShouldStartGroup(2, 4, 0.81f, 0f),
			Is.True);
	}

	[Test]
	public void ShouldStartGroup_PairStartsImmediatelyAfterSecondActivation()
	{
		Assert.That(
			QueuedGroupStartPolicy.ShouldStartGroup(2, 2, 0.1f, 0f),
			Is.True);
	}

	[Test]
	public void IsPendingExpired_RespectsTimeout()
	{
		Assert.That(
			QueuedGroupStartPolicy.IsPendingExpired(10f, 9f, 15f),
			Is.False);
		Assert.That(
			QueuedGroupStartPolicy.IsPendingExpired(25f, 10f, 15f),
			Is.True);
		Assert.That(
			QueuedGroupStartPolicy.IsPendingExpired(100f, 10f),
			Is.False);
		Assert.That(
			QueuedGroupStartPolicy.IsPendingExpired(131f, 10f),
			Is.True);
	}
}
