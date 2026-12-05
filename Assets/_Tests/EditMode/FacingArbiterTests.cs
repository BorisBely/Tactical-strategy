using NUnit.Framework;

/// <summary>
/// Priority and state-reset contract for the pure facing arbiter.
/// No Unity scene, components or time are involved.
/// </summary>
public sealed class FacingArbiterTests
{
	private const float k_Enter = 35f;
	private const float k_Return = 30f;

	private static FacingArbiterInput Base()
	{
		return new FacingArbiterInput
		{
			ManualFacingAllowed = false,
			Moving = false,
			HasMovementDirection = false,
			HighReadyPose = false,
			SpineActive = false,
			SpineWantsRootRecenter = false,
			HasAlert = false,
			ArrivalSettleActive = false,
			Engaging = false,
			RunSprintActive = false,
			CombatGraceActive = false,
			ReloadBusy = false
		};
	}

	private static FacingArbitrationResult Resolve(FacingArbiterInput _input, bool _highReady = false)
	{
		return FacingArbiter.Resolve(in _input, _highReady, k_Enter, k_Return);
	}

	[Test]
	public void EmptyState_IsIdle_AndRestoresTurnReady()
	{
		FacingArbitrationResult result = Resolve(Base());
		Assert.That(result.Mode, Is.EqualTo(NavFacingMode.Idle));
		Assert.That(result.RestoreTurnReady, Is.True);
		Assert.That(result.HighReadyTargetMode, Is.False);
	}

	[Test]
	public void ExternalBlocked_WinsAndResetsTransientState()
	{
		FacingArbiterInput input = Base();
		input.ExternalBlocked = true;
		input.Engaging = true;
		input.ManualFacingAllowed = true;

		FacingArbitrationResult result = Resolve(input, _highReady: true);
		Assert.That(result.Mode, Is.EqualTo(NavFacingMode.Blocked));
		Assert.That(result.HighReadyTargetMode, Is.False);
		Assert.That(result.CancelArrivalSettle, Is.True);
		Assert.That(result.ResetCombatVelocity, Is.True);
	}

	[Test]
	public void BeingDraggedOrCarried_IsBlocked()
	{
		FacingArbiterInput input = Base();
		input.BeingDraggedOrCarried = true;
		input.HasMovementDirection = true;
		Assert.That(Resolve(input).Mode, Is.EqualTo(NavFacingMode.Blocked));
	}

	[Test]
	public void SelfHealing_BeatsManualAndCombat()
	{
		FacingArbiterInput input = Base();
		input.SelfHealing = true;
		input.ManualFacingAllowed = true;
		input.Engaging = true;
		Assert.That(Resolve(input).Mode, Is.EqualTo(NavFacingMode.Idle));
	}

	[Test]
	public void StabilizeOther_OnlyUsesVictimOverride()
	{
		FacingArbiterInput input = Base();
		input.StabilizingOther = true;
		input.ManualFacingAllowed = true;
		Assert.That(Resolve(input).Mode, Is.EqualTo(NavFacingMode.Idle));

		input.HasVictimFacingOverride = true;
		Assert.That(Resolve(input).Mode, Is.EqualTo(NavFacingMode.Manual));
	}

	[Test]
	public void CarrierOrProne_IsPathOnly()
	{
		FacingArbiterInput input = Base();
		input.CarrierOrDragger = true;
		input.HasMovementDirection = true;
		input.ManualFacingAllowed = true;
		input.Engaging = true;
		Assert.That(Resolve(input).Mode, Is.EqualTo(NavFacingMode.PathMovement));

		input.CarrierOrDragger = false;
		input.Prone = true;
		input.RunSprintActive = true;
		Assert.That(Resolve(input).Mode, Is.EqualTo(NavFacingMode.RunMovement));
	}

	[Test]
	public void ManualOverride_BeatsRunAndCombat()
	{
		FacingArbiterInput input = Base();
		input.ManualFacingAllowed = true;
		input.RunSprintActive = true;
		input.HasMovementDirection = true;
		input.Engaging = true;
		Assert.That(Resolve(input).Mode, Is.EqualTo(NavFacingMode.Manual));
	}

	[Test]
	public void CombatGrace_HoldsRootUnlessRunning()
	{
		FacingArbiterInput input = Base();
		input.CombatGraceActive = true;
		input.HasMovementDirection = true;
		Assert.That(Resolve(input).Mode, Is.EqualTo(NavFacingMode.CombatReleaseHold));

		input.RunSprintActive = true;
		Assert.That(Resolve(input).Mode, Is.EqualTo(NavFacingMode.RunMovement));
	}

	[Test]
	public void RunSprint_IgnoresTarget()
	{
		FacingArbiterInput input = Base();
		input.RunSprintActive = true;
		input.HasMovementDirection = true;
		input.Engaging = true;
		input.SpineActive = true;
		Assert.That(Resolve(input).Mode, Is.EqualTo(NavFacingMode.RunMovement));
	}

	[Test]
	public void ReloadOnTheMove_FollowsMovement()
	{
		FacingArbiterInput input = Base();
		input.Engaging = true;
		input.ReloadBusy = true;
		input.Moving = true;
		input.HasMovementDirection = true;
		Assert.That(Resolve(input).Mode, Is.EqualTo(NavFacingMode.PathMovement));
	}

	[Test]
	public void CombatShootWalk_IsBarrelCentric()
	{
		FacingArbiterInput input = Base();
		input.Engaging = true;
		input.Moving = true;
		input.HasMovementDirection = true;
		input.CombatShootWalk = true;
		Assert.That(Resolve(input).Mode, Is.EqualTo(NavFacingMode.CombatBarrel));
	}

	[Test]
	public void HighReady_Hysteresis_EntersAndReturns()
	{
		FacingArbiterInput input = Base();
		input.Engaging = true;
		input.HighReadyPose = true;
		input.Moving = true;
		input.HasMovementDirection = true;

		input.MoveToTargetAngleDegrees = 36f;
		FacingArbitrationResult entered = Resolve(input, _highReady: false);
		Assert.That(entered.Mode, Is.EqualTo(NavFacingMode.CombatTarget));
		Assert.That(entered.HighReadyTargetMode, Is.True);

		input.MoveToTargetAngleDegrees = 32f;
		FacingArbitrationResult held = Resolve(input, _highReady: true);
		Assert.That(held.Mode, Is.EqualTo(NavFacingMode.CombatTarget));

		input.MoveToTargetAngleDegrees = 29f;
		FacingArbitrationResult returned = Resolve(input, _highReady: true);
		Assert.That(returned.Mode, Is.EqualTo(NavFacingMode.PathMovement));
		Assert.That(returned.HighReadyTargetMode, Is.False);
	}

	[Test]
	public void HighReadyWithoutMovementDirection_ClearsTargetMode()
	{
		FacingArbiterInput input = Base();
		input.Engaging = true;
		input.HighReadyPose = true;
		input.Moving = true;
		input.HasMovementDirection = false;

		FacingArbitrationResult result = Resolve(input, _highReady: true);
		Assert.That(result.Mode, Is.EqualTo(NavFacingMode.PathMovement));
		Assert.That(result.HighReadyTargetMode, Is.False);
	}

	[Test]
	public void EngagingWithoutShootWalkOrHighReady_UsesSpineThenTarget()
	{
		FacingArbiterInput input = Base();
		input.Engaging = true;
		input.SpineActive = true;
		Assert.That(Resolve(input).Mode, Is.EqualTo(NavFacingMode.CombatSpine));

		input.SpineActive = false;
		Assert.That(Resolve(input).Mode, Is.EqualTo(NavFacingMode.CombatTarget));
	}

	[Test]
	public void NonEngagingPriorities_AlertThenSettleThenPath()
	{
		FacingArbiterInput input = Base();
		input.HasAlert = true;
		input.ArrivalSettleActive = true;
		input.HasMovementDirection = true;
		Assert.That(Resolve(input).Mode, Is.EqualTo(NavFacingMode.Alert));

		input.HasAlert = false;
		Assert.That(Resolve(input).Mode, Is.EqualTo(NavFacingMode.ArrivalSettle));

		input.ArrivalSettleActive = false;
		Assert.That(Resolve(input).Mode, Is.EqualTo(NavFacingMode.PathMovement));
	}
}
