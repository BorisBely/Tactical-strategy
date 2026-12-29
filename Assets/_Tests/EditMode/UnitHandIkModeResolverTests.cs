using NUnit.Framework;

public sealed class UnitHandIkModeResolverTests
{
	private static UnitHandIkModeResolver.Weights DefaultWeights()
	{
		return new UnitHandIkModeResolver.Weights
		{
			GripLeftDefault = 0.9f,
			GripRightDefault = 0.35f,
			RightNotReadyWeight = 1f,
			ReadyBlend01 = 1f,
			RunLeft = 1f,
			RunRight = 0f
		};
	}

	[Test]
	public void CoverOverhead_KeepsLeftHandWeaponHoldIk_AndRightFullAnimation()
	{
		var query = new UnitHandIkModeResolver.Query { CoverOverhead = true };
		UnitHandIkModeResolver.Result result = UnitHandIkModeResolver.Resolve(query, DefaultWeights());

		Assert.That(result.Mode, Is.EqualTo(HandIkMode.Hold));
		Assert.That(result.LeftIntent, Is.EqualTo(HandIkIntent.WeaponHold));
		Assert.That(result.RightIntent, Is.EqualTo(HandIkIntent.FullAnimation));
		Assert.That(result.LeftWeightTarget, Is.EqualTo(0.9f).Within(0.0001f));
		Assert.That(result.RightWeightTarget, Is.Zero);
	}

	[Test]
	public void CoverOverhead_TakesPriorityOverPoseBlendingAndStanceBusy()
	{
		var query = new UnitHandIkModeResolver.Query
		{
			CoverOverhead = true,
			PoseBlending = true,
			StanceBlending = true,
			StanceBusy = true,
			Reacquiring = true,
			Running = true
		};
		UnitHandIkModeResolver.Result result = UnitHandIkModeResolver.Resolve(query, DefaultWeights());

		Assert.That(result.Mode, Is.EqualTo(HandIkMode.Hold));
		Assert.That(result.LeftIntent, Is.EqualTo(HandIkIntent.WeaponHold));
		Assert.That(result.RightIntent, Is.EqualTo(HandIkIntent.FullAnimation));
		Assert.That(result.LeftWeightTarget, Is.EqualTo(0.9f).Within(0.0001f));
		Assert.That(result.RightWeightTarget, Is.Zero);
	}

	[Test]
	public void CoverBlindLeft_SwapsIkToRightHand_LeftFullAnimation()
	{
		var query = new UnitHandIkModeResolver.Query { CoverOverhead = true, CoverBlindLeft = true };
		UnitHandIkModeResolver.Result result = UnitHandIkModeResolver.Resolve(query, DefaultWeights());

		Assert.That(result.Mode, Is.EqualTo(HandIkMode.Hold));
		Assert.That(result.LeftIntent, Is.EqualTo(HandIkIntent.FullAnimation));
		Assert.That(result.RightIntent, Is.EqualTo(HandIkIntent.WeaponHold));
		Assert.That(result.LeftWeightTarget, Is.Zero);
		Assert.That(result.RightWeightTarget, Is.EqualTo(0.9f).Within(0.0001f));
	}

	[Test]
	public void CoverHidden_StillUsesHoldLeftIk_RightFullAnimation()
	{
		var query = new UnitHandIkModeResolver.Query { CoverHidden = true };
		UnitHandIkModeResolver.Result result = UnitHandIkModeResolver.Resolve(query, DefaultWeights());

		Assert.That(result.Mode, Is.EqualTo(HandIkMode.Hold));
		Assert.That(result.LeftIntent, Is.EqualTo(HandIkIntent.WeaponHold));
		Assert.That(result.RightIntent, Is.EqualTo(HandIkIntent.FullAnimation));
		Assert.That(result.LeftWeightTarget, Is.EqualTo(0.9f).Within(0.0001f));
		Assert.That(result.RightWeightTarget, Is.Zero);
	}
}
