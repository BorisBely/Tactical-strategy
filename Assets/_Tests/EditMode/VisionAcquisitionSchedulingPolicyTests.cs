using NUnit.Framework;

public sealed class VisionAcquisitionSchedulingPolicyTests
{
	private static VisionLodObserverContext CreateContext(
		bool _hasOpponentInRange,
		float _secondsSinceDetail,
		float _secondsSinceMembership,
		bool _recentlyLost = false,
		bool _queuedDue = false)
	{
		return new VisionLodObserverContext
		{
			ImmediateScan = false,
			HasSelectedTarget = false,
			HasRecentlyLostContact = _recentlyLost,
			HasQueuedDetailDue = _queuedDue,
			HasOpponentInPerceptionRange = _hasOpponentInRange,
			SecondsSinceLastDetailScan = _secondsSinceDetail,
			SecondsSinceLastMembershipScan = _secondsSinceMembership,
			DiscoverIntervalSeconds = VisionLodMath.DefaultDiscoverIntervalSeconds,
			MembershipIntervalSeconds = VisionLodMath.DefaultMembershipIntervalSeconds
		};
	}

	[Test]
	public void NoOpponents_SlowLodIsPreserved()
	{
		VisionLodObserverContext context = CreateContext(false, 0.2f, 0.2f);
		Assert.That(VisionLodMath.ResolveObserverTier(context), Is.EqualTo(VisionScanTier.Idle));
	}

	[Test]
	public void OpponentInPerceptionRange_UsesWatchTier()
	{
		VisionLodObserverContext context = CreateContext(true, 0f, 0f);
		Assert.That(VisionLodMath.ResolveObserverTier(context), Is.EqualTo(VisionScanTier.RangeFov));
	}

	[Test]
	public void NewCoarseCandidate_DetailIsDueNow()
	{
		Assert.That(VisionAcquisitionSchedulingPolicy.NewCandidateDetailDelaySeconds,
			Is.EqualTo(0f));
		Assert.That(VisionAcquisitionSchedulingPolicy.ShouldScheduleImmediateFollowUp(true), Is.True);
	}

	[Test]
	public void NewCandidate_DoesNotRequestImmediateBypass()
	{
		Assert.That(VisionAcquisitionSchedulingPolicy.ShouldScheduleImmediateFollowUp(false), Is.False);
		VisionScanScheduler.ResetForTests();
		try
		{
			VisionScanScheduler.BeginFrameForTests(7);
			Assert.That(VisionScanScheduler.UsedThisFrame, Is.EqualTo(0));
		}
		finally
		{
			VisionScanScheduler.ResetForTests();
		}
	}

	[Test]
	public void DetailBudget_StillDeniesOverflow()
	{
		VisionScanScheduler.ResetForTests();
		try
		{
			VisionScanScheduler.BeginFrameForTests(11);
			VisionScanScheduler.DetailSlotsPerFrame = 1;
			Assert.That(VisionScanScheduler.TryAcquireDetailSlot(false), Is.True);
			Assert.That(VisionScanScheduler.TryAcquireDetailSlot(false), Is.False);
		}
		finally
		{
			VisionScanScheduler.ResetForTests();
		}
	}

	[Test]
	public void RepeatedCoarsePass_DoesNotScheduleExtraFollowUpByItself()
	{
		Assert.That(VisionAcquisitionSchedulingPolicy.ShouldUseWatch(
			true, 100f, 22500f, VisionFrequencyBand.Normal, true), Is.True);
		Assert.That(VisionAcquisitionSchedulingPolicy.ShouldScheduleImmediateFollowUp(false), Is.False);
	}

	[Test]
	public void OpponentOutsideCoarseFov_DoesNotEarnWatch()
	{
		Assert.That(VisionAcquisitionSchedulingPolicy.ShouldUseWatch(
			true, 100f, 22500f, VisionFrequencyBand.Normal, false), Is.False);
	}

	[Test]
	public void OpponentInCoarseFov_StillEarnsWatch()
	{
		Assert.That(VisionAcquisitionSchedulingPolicy.ShouldUseWatch(
			true, 100f, 22500f, VisionFrequencyBand.Combat, true), Is.True);
	}

	[Test]
	public void FarBand_NeverEarnsWatchEvenInsideFov()
	{
		Assert.That(VisionAcquisitionSchedulingPolicy.ShouldUseWatch(
			true, 100f, 22500f, VisionFrequencyBand.Far, true), Is.False);
	}

	[Test]
	public void RecentlyLost_StaysInDetailBand()
	{
		VisionLodObserverContext context = CreateContext(false, 0.1f, 0.1f, _recentlyLost: true);
		Assert.That(VisionLodMath.ResolveObserverTier(context), Is.EqualTo(VisionScanTier.Detail));
	}

	[Test]
	public void FarOrNoOpponent_DoesNotGetExtraDetail()
	{
		VisionLodObserverContext context = CreateContext(false, 10f, 10f);
		Assert.That(VisionLodMath.ResolveObserverTier(context), Is.EqualTo(VisionScanTier.RangeFov));
	}

	[Test]
	public void StablePhase_DistributesUnitsDeterministically()
	{
		float a = PerceptionWorkStagger.Phase01(12345);
		float b = PerceptionWorkStagger.Phase01(12345);
		float c = PerceptionWorkStagger.Phase01(54321);
		Assert.That(a, Is.EqualTo(b).Within(0.00001f));
		Assert.That(a, Is.InRange(0f, 1f));
		Assert.That(c, Is.InRange(0f, 1f));
	}

	[Test]
	public void WatchDelay_IsStableForSameInput()
	{
		float first = VisionAcquisitionSchedulingPolicy.ResolveWatchDelaySeconds(0.2f);
		float second = VisionAcquisitionSchedulingPolicy.ResolveWatchDelaySeconds(0.2f);
		Assert.That(first, Is.EqualTo(second).Within(0.00001f));
		Assert.That(first, Is.InRange(
			VisionAcquisitionSchedulingPolicy.MinWatchIntervalSeconds * 0.01f,
			VisionAcquisitionSchedulingPolicy.MaxWatchIntervalSeconds));
	}
}
