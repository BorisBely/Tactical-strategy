using NUnit.Framework;

public sealed class AIUnitReadinessTests
{
	[Test]
	public void RaiseMaySkip_DecayIsOneStep()
	{
		Assert.That(ReadinessMath.IsAllowed(ReadinessState.NotReady, ReadinessState.Aim), Is.True);
		Assert.That(ReadinessMath.IsAllowed(ReadinessState.Aim, ReadinessState.HighReady), Is.False);
		Assert.That(ReadinessMath.IsAllowed(ReadinessState.Aim, ReadinessState.PreAim), Is.True);
		Assert.That(ReadinessMath.IsAllowed(ReadinessState.PreAim, ReadinessState.HighReady), Is.True);
		Assert.That(ReadinessMath.IsAllowed(ReadinessState.Patrol, ReadinessState.NotReady), Is.True);
	}

	[Test]
	public void TransitionDurations_UseRankModifiers()
	{
		ReadinessProfile soldier = ReadinessProfile.ForRank(ReadinessRankKind.Soldier);
		ReadinessProfile recruit = ReadinessProfile.ForRank(ReadinessRankKind.Recruit);
		Assert.That(ReadinessMath.TransitionDuration(ReadinessState.NotReady, ReadinessState.Aim, in soldier),
			Is.EqualTo(0.8f).Within(0.0001f));
		Assert.That(ReadinessMath.TransitionDuration(ReadinessState.NotReady, ReadinessState.Aim, in recruit),
			Is.EqualTo(0.8f / 0.7f).Within(0.0001f));
		Assert.That(ReadinessMath.TransitionDuration(ReadinessState.NotReady, ReadinessState.HighReady, in soldier),
			Is.EqualTo(0.22f).Within(0.0001f));
		Assert.That(ReadinessMath.TransitionDuration(ReadinessState.Aim, ReadinessState.PreAim, in soldier),
			Is.EqualTo(0.4f).Within(0.0001f));
	}

	[Test]
	public void EffectiveHoldTime_ScalesWithRank()
	{
		ReadinessProfile soldier = ReadinessProfile.ForRank(ReadinessRankKind.Soldier);
		ReadinessProfile recruit = ReadinessProfile.ForRank(ReadinessRankKind.Recruit);
		ReadinessProfile elite = ReadinessProfile.ForRank(ReadinessRankKind.Elite);
		Assert.That(ReadinessMath.EffectiveHoldTime(ReadinessState.Aim, in soldier),
			Is.EqualTo(6f).Within(0.0001f));
		Assert.That(ReadinessMath.EffectiveHoldTime(ReadinessState.Aim, in recruit),
			Is.EqualTo(5.1f).Within(0.0001f));
		Assert.That(ReadinessMath.EffectiveHoldTime(ReadinessState.Aim, in elite),
			Is.EqualTo(7.2f).Within(0.0001f));
	}

	[Test]
	public void NextDecay_StepsDownTheLadder()
	{
		ReadinessProfile soldier = ReadinessProfile.ForRank(ReadinessRankKind.Soldier);
		Assert.That(ReadinessMath.NextDecayState(ReadinessState.Aim, in soldier),
			Is.EqualTo(ReadinessState.PreAim));
		Assert.That(ReadinessMath.NextDecayState(ReadinessState.PreAim, in soldier),
			Is.EqualTo(ReadinessState.LowReady));
		Assert.That(ReadinessMath.NextDecayState(ReadinessState.HighReady, in soldier),
			Is.EqualTo(ReadinessState.Patrol));
		Assert.That(ReadinessMath.NextDecayState(ReadinessState.Patrol, in soldier),
			Is.EqualTo(ReadinessState.Patrol));
	}

	[Test]
	public void ArmFatigue_AccumulatesAndRecovers()
	{
		ArmFatigueProfile profile = ArmFatigueProfile.PlayPrototype();
		float aim = ArmFatigueMath.Step(
			0.5f, 1f, ReadinessState.Aim, false, true, in profile, out _);
		Assert.That(aim, Is.EqualTo(0.64f).Within(0.0001f));

		float firing = ArmFatigueMath.Step(
			0.5f, 1f, ReadinessState.Aim, true, true, in profile, out _);
		Assert.That(firing, Is.EqualTo(0.78f).Within(0.0001f));

		float recovery = ArmFatigueMath.Step(
			0.5f, 1f, ReadinessState.NotReady, false, true, in profile, out _);
		Assert.That(recovery, Is.EqualTo(0.42f).Within(0.0001f));

		float disabled = ArmFatigueMath.Step(
			0.5f, 1f, ReadinessState.Aim, true, false, in profile, out _);
		Assert.That(disabled, Is.EqualTo(0.5f).Within(0.0001f));
	}

	[Test]
	public void ArmFatigueEffects_AtFullFatigue()
	{
		ArmFatigueProfile profile = ArmFatigueProfile.PlayPrototype();
		Assert.That(ArmFatigueMath.AimTimeMultiplier(1f, in profile), Is.EqualTo(1.55f).Within(0.0001f));
		Assert.That(ArmFatigueMath.RecoilControlModifier(1f, in profile), Is.EqualTo(0.55f).Within(0.0001f));
		Assert.That(ArmFatigueMath.TurnTimeMultiplier(1f, in profile), Is.EqualTo(1.5f).Within(0.0001f));
		Assert.That(ArmFatigueMath.FinalAimTime(0.4f, 1f, in profile), Is.EqualTo(0.62f).Within(0.0001f));
		Assert.That(ArmFatigueMath.FinalTurnToTargetTime(1f, in profile), Is.EqualTo(0.525f).Within(0.0001f));
	}

	[Test]
	public void ThresholdBand_Boundaries()
	{
		Assert.That(ArmFatigueMath.ThresholdBand(0.249f), Is.EqualTo(0));
		Assert.That(ArmFatigueMath.ThresholdBand(0.25f), Is.EqualTo(1));
		Assert.That(ArmFatigueMath.ThresholdBand(0.5f), Is.EqualTo(2));
		Assert.That(ArmFatigueMath.ThresholdBand(0.75f), Is.EqualTo(3));
		Assert.That(ArmFatigueMath.ThresholdBand(1f), Is.EqualTo(4));
	}

	[Test]
	public void ReadinessPose_MapLogicalStates()
	{
		Assert.That(ReadinessPoseMath.ToPose(ReadinessState.Aim), Is.EqualTo(WeaponPoseState.HipFire));
		Assert.That(ReadinessPoseMath.ToPose(ReadinessState.PreAim), Is.EqualTo(WeaponPoseState.HipFire));
		Assert.That(ReadinessPoseMath.ToPose(ReadinessState.Patrol), Is.EqualTo(WeaponPoseState.NotReady));
		Assert.That(ReadinessPoseMath.ToPose(ReadinessState.HighReady), Is.EqualTo(WeaponPoseState.HighReady));
		Assert.That(ReadinessPoseMath.LogicalSkipsIntermediates(ReadinessState.NotReady, ReadinessState.Aim),
			Is.True);
		Assert.That(ReadinessPoseMath.FromState(ReadinessState.Aim).Mode, Is.EqualTo(WeaponPoseMode.HipFire));
		Assert.That(ReadinessPoseMath.Incapacitated().FromLifeGate, Is.True);
	}

	[Test]
	public void ReadinessController_HostileVisibleRaisesToAim()
	{
		var controller = new ReadinessController();
		controller.Reset(ReadinessRankKind.Soldier, 0f);
		ReadinessDecision decision = controller.Tick(0.1f, new ReadinessFrame { HostileVisible = true });
		Assert.That(decision.State, Is.EqualTo(ReadinessState.Aim));
		Assert.That(decision.Changed, Is.True);
		Assert.That(decision.Reason, Is.EqualTo(ReadinessChangeReason.HostileVisible));
		Assert.That(controller.RequestsFire, Is.False);
	}

	[Test]
	public void ReadinessController_DisallowedFreezesTransitions()
	{
		var controller = new ReadinessController();
		controller.Reset(ReadinessRankKind.Soldier, 0f);
		controller.SetAllowed(false);
		ReadinessState before = controller.CurrentState;
		controller.Tick(1f, new ReadinessFrame { HostileVisible = true });
		Assert.That(controller.CurrentState, Is.EqualTo(before));
		Assert.That(controller.RequestTransition(
				ReadinessState.Aim, ReadinessChangeReason.HostileVisible, 2f),
			Is.False);
	}

	[Test]
	public void StimulusPriority_HostileVisibleWins()
	{
		var frame = new ReadinessFrame
		{
			HostileVisible = true,
			CombatActivity = true,
			GunshotHeard = true
		};
		Assert.That(ReadinessStimulusMath.Dominant(frame),
			Is.EqualTo(ReadinessStimulus.HostileVisible));
	}
}
