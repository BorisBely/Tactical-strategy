using NUnit.Framework;
using UnityEngine;

public sealed class AIUnitWoundSafetyTests
{
	[Test]
	public void ProtectionOf_MapsExposureModes()
	{
		Assert.That(TacticalWoundSafetyContract.ProtectionOf(ZoneExposureMode.Hidden),
			Is.EqualTo(TacticalWoundSafetyContract.HiddenProtection));
		Assert.That(TacticalWoundSafetyContract.ProtectionOf(ZoneExposureMode.Peek),
			Is.EqualTo(TacticalWoundSafetyContract.PeekProtection));
		Assert.That(TacticalWoundSafetyContract.ProtectionOf(ZoneExposureMode.Exposed),
			Is.EqualTo(TacticalWoundSafetyContract.ExposedProtection));
		Assert.That(TacticalWoundSafetyContract.ProtectionOf(ZoneExposureMode.None),
			Is.EqualTo(TacticalWoundSafetyContract.ExposedProtection));
	}

	[Test]
	public void CanContinueFighting_RequiresConsciousAliveUnit()
	{
		Assert.That(TacticalWoundContract.CanContinueFighting(
				TacticalWoundState.Injured, UnitLifeState.Alive),
			Is.True);
		Assert.That(TacticalWoundContract.CanContinueFighting(
				TacticalWoundState.Injured, UnitLifeState.Unconscious),
			Is.False);
		Assert.That(TacticalWoundContract.CanContinueFighting(
				TacticalWoundState.Injured, UnitLifeState.Dead),
			Is.False);
		Assert.That(TacticalWoundContract.CanContinueFighting(
				TacticalWoundState.Injured, UnitLifeState.Incapacitated),
			Is.False);
		Assert.That(TacticalWoundContract.CanContinueFighting(
				TacticalWoundState.Incapacitated, UnitLifeState.Alive),
			Is.False);
		Assert.That(TacticalWoundContract.CanContinueFighting(
				TacticalWoundState.NotInjured, UnitLifeState.Alive),
			Is.True);
	}

	[Test]
	public void StateFrom_DeathIsIncapacitated()
	{
		Assert.That(TacticalWoundContract.StateFrom(null, UnitLifeState.Dead),
			Is.EqualTo(TacticalWoundState.Incapacitated));
		Assert.That(TacticalWoundContract.StateFrom(null, UnitLifeState.Unconscious),
			Is.EqualTo(TacticalWoundState.Incapacitated));
		Assert.That(TacticalWoundContract.StateFrom(null, UnitLifeState.Incapacitated),
			Is.EqualTo(TacticalWoundState.Incapacitated));
		Assert.That(TacticalWoundContract.StateFrom(null, UnitLifeState.Alive),
			Is.EqualTo(TacticalWoundState.NotInjured));
	}

	[Test]
	public void ResolveWithoutComponents_IsValidNotInjured()
	{
		TacticalWoundSnapshot snapshot = TacticalWoundContract.Resolve(
			null, null, false, 0f, null);
		Assert.That(snapshot.State, Is.EqualTo(TacticalWoundState.NotInjured));
		Assert.That(snapshot.CanContinueFighting, Is.True);
		Assert.That(snapshot.Valid, Is.True);
	}

	[Test]
	public void SuppressionThresholds_AreMonotone()
	{
		Assert.That(TacticalSuppressionContract.ResolveLevel(0.009f),
			Is.EqualTo(TacticalSuppressionLevel.None));
		Assert.That(TacticalSuppressionContract.ResolveLevel(0.01f),
			Is.EqualTo(TacticalSuppressionLevel.Low));
		Assert.That(TacticalSuppressionContract.ResolveLevel(0.339f),
			Is.EqualTo(TacticalSuppressionLevel.Low));
		Assert.That(TacticalSuppressionContract.ResolveLevel(0.34f),
			Is.EqualTo(TacticalSuppressionLevel.Medium));
		Assert.That(TacticalSuppressionContract.ResolveLevel(0.669f),
			Is.EqualTo(TacticalSuppressionLevel.Medium));
		Assert.That(TacticalSuppressionContract.ResolveLevel(0.67f),
			Is.EqualTo(TacticalSuppressionLevel.High));
	}

	[Test]
	public void WoundSafetyIntent_NoneHasNoDestination()
	{
		WoundSafetyIntent intent = WoundSafetyIntent.None;
		Assert.That(intent.MoveToSafety, Is.False);
		Assert.That(intent.HasDestination, Is.False);
		Assert.That(intent.DestinationChanged, Is.False);
		Assert.That(intent.RejectReason, Is.EqualTo(WoundSafetyRejectReason.None));
	}

	[Test]
	public void ZoneSolve_NotInjuredUsesWeaponRanking()
	{
		TacticalWoundSafetyContract.Clear();
		WoundSafetyZoneDecision decision = TacticalWoundSafetyContract.DecideZoneSolve(
			null,
			TacticalWoundState.NotInjured,
			Vector3.zero,
			ZoneExposureMode.Exposed,
			new ZonePositionResult[0],
			0f,
			false,
			out _);
		Assert.That(decision, Is.EqualTo(WoundSafetyZoneDecision.UseWeaponRanking));
	}

	[Test]
	public void ZoneSolve_InjuredWithoutOptionsHoldsCurrent()
	{
		TacticalWoundSafetyContract.Clear();
		WoundSafetyZoneDecision decision = TacticalWoundSafetyContract.DecideZoneSolve(
			null,
			TacticalWoundState.Injured,
			Vector3.zero,
			ZoneExposureMode.Exposed,
			new ZonePositionResult[0],
			0f,
			false,
			out ZonePositionResult selected);
		Assert.That(decision, Is.EqualTo(WoundSafetyZoneDecision.HoldCurrent));
		Assert.That(selected.Status, Is.EqualTo(ZonePositionStatus.NoPosition));
	}
}
