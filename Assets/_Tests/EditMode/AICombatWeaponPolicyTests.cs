using NUnit.Framework;
using UnityEngine;

public sealed class AICombatWeaponPolicyTests
{
	private static AICombatWeaponContext BaseContext()
	{
		return new AICombatWeaponContext
		{
			IsAutonomousEnemy = true,
			ActionAllowsEngage = true,
			TargetAlive = true,
			TargetVisible = true,
			TargetDistanceSqr = 100f,
			PrimaryEffectiveRangeSqr = 400f,
			PrimaryCanFire = true,
			PrimaryCanReload = true,
			FragGrenadeCount = 1,
			GrenadeThrowRangeValid = true,
			GrenadeSelfSafe = true,
			GrenadeArcSafe = true,
			GrenadeBlastSafe = true,
			GrenadeCooldownReady = true,
			GrenadeTargetLimit = 1,
			VisibleHostilesNearTarget = 1,
			RocketAvailable = true,
			RocketRangeValid = true,
			RocketBallisticsReachable = true,
			RocketBackblastSafe = true,
			RocketBlastSafe = true,
			RocketCooldownReady = true
		};
	}

	[Test]
	public void Primary_UsedWhenTargetInEffectiveRange()
	{
		AICombatWeaponContext context = BaseContext();
		context.VisibleHostilesNearTarget = 1;

		AICombatWeaponDecision decision = AICombatWeaponPolicy.Evaluate(in context);

		Assert.That(decision.Kind, Is.EqualTo(AICombatWeaponKind.Primary));
	}

	[Test]
	public void Grenade_UsedAgainstClusterEvenWhenPrimaryWorks()
	{
		AICombatWeaponContext context = BaseContext();
		context.VisibleHostilesNearTarget = 3;

		AICombatWeaponDecision decision = AICombatWeaponPolicy.Evaluate(in context);

		Assert.That(decision.Kind, Is.EqualTo(AICombatWeaponKind.FragGrenade));
	}

	[Test]
	public void Grenade_UsedAsRareSingleThrow()
	{
		AICombatWeaponContext context = BaseContext();
		context.SingleGrenadeChancePassed = true;

		AICombatWeaponDecision decision = AICombatWeaponPolicy.Evaluate(in context);

		Assert.That(decision.Kind, Is.EqualTo(AICombatWeaponKind.FragGrenade));
	}

	[Test]
	public void Grenade_UsedAsFallbackWhenPrimaryOutOfRange()
	{
		AICombatWeaponContext context = BaseContext();
		context.TargetDistanceSqr = 900f;
		context.RocketAvailable = false;

		AICombatWeaponDecision decision = AICombatWeaponPolicy.Evaluate(in context);

		Assert.That(decision.Kind, Is.EqualTo(AICombatWeaponKind.FragGrenade));
	}

	[Test]
	public void Rocket_UsedAgainstVehicle()
	{
		AICombatWeaponContext context = BaseContext();
		context.TargetIsVehicle = true;

		AICombatWeaponDecision decision = AICombatWeaponPolicy.Evaluate(in context);

		Assert.That(decision.Kind, Is.EqualTo(AICombatWeaponKind.RocketLauncher));
	}

	[Test]
	public void Player_IsDeniedAutomaticWeaponChoice()
	{
		AICombatWeaponContext context = BaseContext();
		context.IsAutonomousEnemy = false;
		context.VisibleHostilesNearTarget = 4;

		AICombatWeaponDecision decision = AICombatWeaponPolicy.Evaluate(in context);

		Assert.That(decision.Kind, Is.EqualTo(AICombatWeaponKind.None));
		Assert.That(decision.Reason, Is.EqualTo(AICombatWeaponDenyReason.NotEnemy));
	}

	[Test]
	public void Grenade_IsDeniedByFriendlyBlast()
	{
		AICombatWeaponContext context = BaseContext();
		context.VisibleHostilesNearTarget = 3;
		context.GrenadeBlastSafe = false;

		AICombatWeaponDecision decision = AICombatWeaponPolicy.Evaluate(in context);

		Assert.That(decision.Kind, Is.Not.EqualTo(AICombatWeaponKind.FragGrenade));
	}
}
