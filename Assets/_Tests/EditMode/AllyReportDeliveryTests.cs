using NUnit.Framework;

public sealed class AllyReportDeliveryTests
{
	[Test]
	public void FirstSighting_AlwaysDelivers()
	{
		Assert.That(
			AllyReportDelivery.ShouldDeliver(false, false, PerceivedIdentity.Unknown, PerceivedIdentity.Hostile),
			Is.True);
	}

	[Test]
	public void UnobservedContact_AlwaysDelivers()
	{
		Assert.That(
			AllyReportDelivery.ShouldDeliver(true, false, PerceivedIdentity.Hostile, PerceivedIdentity.Hostile),
			Is.True);
	}

	[Test]
	public void UncommittedIdentity_AlwaysDelivers()
	{
		Assert.That(
			AllyReportDelivery.ShouldDeliver(true, true, PerceivedIdentity.Unknown, PerceivedIdentity.Hostile),
			Is.True);
	}

	[Test]
	public void ObservedMatchingKnowledge_IsSkipped()
	{
		Assert.That(
			AllyReportDelivery.ShouldDeliver(true, true, PerceivedIdentity.Hostile, PerceivedIdentity.Hostile),
			Is.False);
	}

	[Test]
	public void ObservedUnknownReport_IsSkipped()
	{
		Assert.That(
			AllyReportDelivery.ShouldDeliver(true, true, PerceivedIdentity.Hostile, PerceivedIdentity.Unknown),
			Is.False);
	}

	[Test]
	public void ObservedConflictingClaim_Delivers()
	{
		Assert.That(
			AllyReportDelivery.ShouldDeliver(true, true, PerceivedIdentity.Hostile, PerceivedIdentity.Friendly),
			Is.True);
	}
}
