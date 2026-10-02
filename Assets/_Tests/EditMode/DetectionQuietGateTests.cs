using NUnit.Framework;

public sealed class DetectionQuietGateTests
{
	[Test]
	public void ProgressPinned_TopHoldsDownToLose()
	{
		// Grow (Q > acquire) and hold (lose < Q <= acquire) both stay clamped at 1.
		Assert.That(DetectionQuietGate.ProgressPinned(1f, 0.5f, 0.2f), Is.True);
		Assert.That(DetectionQuietGate.ProgressPinned(1f, 0.21f, 0.2f), Is.True);
		Assert.That(DetectionQuietGate.ProgressPinned(1f, 0.2f, 0.2f), Is.False);
		Assert.That(DetectionQuietGate.ProgressPinned(1f, 0.1f, 0.2f), Is.False);
		Assert.That(DetectionQuietGate.ProgressPinned(0.99f, 0.9f, 0.2f), Is.False);
	}

	[Test]
	public void ProgressPinned_BottomDecaysToZero()
	{
		Assert.That(DetectionQuietGate.ProgressPinned(0f, 0.1f, 0.2f), Is.True);
		Assert.That(DetectionQuietGate.ProgressPinned(0f, 0.2f, 0.2f), Is.True);
		Assert.That(DetectionQuietGate.ProgressPinned(0f, 0.21f, 0.2f), Is.False);
		Assert.That(DetectionQuietGate.ProgressPinned(0.01f, 0.1f, 0.2f), Is.False);
	}

	[Test]
	public void DistBandForSq_MatchesThreatEdges()
	{
		Assert.That(DetectionQuietGate.DistBandForSq(0f), Is.EqualTo(0));
		Assert.That(DetectionQuietGate.DistBandForSq(625f), Is.EqualTo(0));
		Assert.That(DetectionQuietGate.DistBandForSq(626f), Is.EqualTo(1));
		Assert.That(DetectionQuietGate.DistBandForSq(6400f), Is.EqualTo(1));
		Assert.That(DetectionQuietGate.DistBandForSq(6401f), Is.EqualTo(2));
	}

	[Test]
	public void Fingerprint_IsStable_ForIdenticalInputs()
	{
		int a = DetectionQuietGate.Fingerprint(true, ObservableAffiliation.Hostile, 0.8f, 900f, PerceivedIdentity.Hostile);
		int b = DetectionQuietGate.Fingerprint(true, ObservableAffiliation.Hostile, 0.8f, 900f, PerceivedIdentity.Hostile);
		Assert.That(a, Is.EqualTo(b));
	}

	[Test]
	public void Fingerprint_Changes_WhenAnyInputChanges()
	{
		int baseFp = DetectionQuietGate.Fingerprint(true, ObservableAffiliation.Hostile, 0.8f, 900f, PerceivedIdentity.Hostile);
		Assert.That(
			DetectionQuietGate.Fingerprint(false, ObservableAffiliation.Hostile, 0.8f, 900f, PerceivedIdentity.Hostile),
			Is.Not.EqualTo(baseFp));
		Assert.That(
			DetectionQuietGate.Fingerprint(true, ObservableAffiliation.Friendly, 0.8f, 900f, PerceivedIdentity.Hostile),
			Is.Not.EqualTo(baseFp));
		Assert.That(
			DetectionQuietGate.Fingerprint(true, ObservableAffiliation.Hostile, 0.3f, 900f, PerceivedIdentity.Hostile),
			Is.Not.EqualTo(baseFp));
		Assert.That(
			DetectionQuietGate.Fingerprint(true, ObservableAffiliation.Hostile, 0.8f, 100000f, PerceivedIdentity.Hostile),
			Is.Not.EqualTo(baseFp));
		Assert.That(
			DetectionQuietGate.Fingerprint(true, ObservableAffiliation.Hostile, 0.8f, 900f, PerceivedIdentity.Unknown),
			Is.Not.EqualTo(baseFp));
	}

	[Test]
	public void Fingerprint_ToleratesFloatDust()
	{
		int a = DetectionQuietGate.Fingerprint(true, ObservableAffiliation.Hostile, 0.8f, 900f, PerceivedIdentity.Hostile);
		int b = DetectionQuietGate.Fingerprint(true, ObservableAffiliation.Hostile, 0.805f, 901f, PerceivedIdentity.Hostile);
		Assert.That(a, Is.EqualTo(b));
	}
}
