using NUnit.Framework;

public sealed class VisionRayBudgetTests
{
	[TearDown]
	public void TearDown()
	{
		VisionRayBudget.ResetForTests();
	}

	[Test]
	public void DefaultLimit_Is160()
	{
		VisionRayBudget.ResetForTests();
		Assert.That(VisionRayBudget.RaysPerFrame, Is.EqualTo(160));
	}

	[Test]
	public void TakesUpToLimit_ThenExhausted()
	{
		VisionRayBudget.ResetForTests();
		VisionRayBudget.RaysPerFrame = 3;
		VisionRayBudget.BeginFrameForTests(7);

		Assert.That(VisionRayBudget.TryTake(), Is.EqualTo(VisionRayTake.Taken));
		Assert.That(VisionRayBudget.TryTake(), Is.EqualTo(VisionRayTake.Taken));
		Assert.That(VisionRayBudget.TryTake(), Is.EqualTo(VisionRayTake.Taken));
		Assert.That(VisionRayBudget.TryTake(), Is.EqualTo(VisionRayTake.Exhausted));
		Assert.That(VisionRayBudget.UsedThisFrame, Is.EqualTo(3));
		Assert.That(VisionRayBudget.DeniedTotal, Is.EqualTo(1));
	}

	[Test]
	public void LegacyTryTakeRay_MirrorsTriState()
	{
		VisionRayBudget.ResetForTests();
		VisionRayBudget.RaysPerFrame = 1;
		VisionRayBudget.BeginFrameForTests(11);

		Assert.That(VisionRayBudget.TryTakeRay(), Is.True);
		Assert.That(VisionRayBudget.TryTakeRay(), Is.False);
	}

	[Test]
	public void NewFrame_ResetsUsage_ButKeepsDeniedTotal()
	{
		VisionRayBudget.ResetForTests();
		VisionRayBudget.RaysPerFrame = 1;
		VisionRayBudget.BeginFrameForTests(1);
		VisionRayBudget.TryTake();
		VisionRayBudget.TryTake();

		VisionRayBudget.BeginFrameForTests(2);
		Assert.That(VisionRayBudget.UsedThisFrame, Is.EqualTo(0));
		Assert.That(VisionRayBudget.TryTake(), Is.EqualTo(VisionRayTake.Taken));
		Assert.That(VisionRayBudget.DeniedTotal, Is.EqualTo(1));
	}

	[Test]
	public void Starvation_NoSingleFrameMonopoly_AcrossObservers()
	{
		// The whole point of the budget: one frame cannot burn an unbounded
		// number of rays; deferred pairs retry instead of false-negatives.
		VisionRayBudget.ResetForTests();
		VisionRayBudget.RaysPerFrame = 160;
		VisionRayBudget.BeginFrameForTests(42);

		int taken = 0;
		for (int i = 0; i < 1000; i++)
		{
			if (VisionRayBudget.TryTake() == VisionRayTake.Taken)
				taken++;
		}

		Assert.That(taken, Is.EqualTo(160));
		Assert.That(VisionRayBudget.DeniedTotal, Is.EqualTo(840));
		Assert.That(VisionRayBudget.BudgetExhaustedThisFrame, Is.True);
	}

	[Test]
	public void RaysPerFrame_ClampsNegativeToZero()
	{
		VisionRayBudget.ResetForTests();
		VisionRayBudget.RaysPerFrame = -5;
		Assert.That(VisionRayBudget.RaysPerFrame, Is.EqualTo(0));
		VisionRayBudget.BeginFrameForTests(3);
		Assert.That(VisionRayBudget.TryTake(), Is.EqualTo(VisionRayTake.Exhausted));
	}
}
