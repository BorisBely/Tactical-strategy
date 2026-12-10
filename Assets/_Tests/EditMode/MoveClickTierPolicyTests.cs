using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Deterministic EditMode suite for the RTS move-click sequence policy (plan 2 §16.3).
/// Pure classification: no InputSystem, no scene, no timers.
/// </summary>
public sealed class MoveClickTierPolicyTests
{
	private const float c_Epsilon = MoveClickTierPolicy.DefaultSamePointEpsilonMeters;

	[Test]
	public void SingleClick_StartsWalk()
	{
		MoveClickDecision decision = Resolve(MoveClickTier.None, hasSequence: false);
		Assert.That(decision, Is.EqualTo(MoveClickDecision.StartNewWalk));
	}

	[Test]
	public void DoubleClickInWindow_PromotesToRunWithoutDelay()
	{
		MoveClickDecision decision = Resolve(
			MoveClickTier.Walk,
			secondWindow: true,
			samePoint: true);

		Assert.That(decision, Is.EqualTo(MoveClickDecision.PromoteToRun));
	}

	[Test]
	public void ThirdClickInsideTripleWindow_PromotesToSprint()
	{
		MoveClickDecision decision = Resolve(
			MoveClickTier.Run,
			tripleWindow: true,
			samePoint: true);

		Assert.That(decision, Is.EqualTo(MoveClickDecision.PromoteToSprint));
	}

	[Test]
	public void ThirdClickAfterWindow_StartsNewWalkSequence()
	{
		MoveClickDecision decision = Resolve(
			MoveClickTier.Run,
			tripleWindow: false,
			samePoint: true);

		Assert.That(decision, Is.EqualTo(MoveClickDecision.StartNewWalk));
	}

	[Test]
	public void ThirdClickBeyondSamePointEpsilon_StartsNewWalkSequence()
	{
		MoveClickDecision decision = Resolve(
			MoveClickTier.Run,
			tripleWindow: true,
			samePoint: false);

		Assert.That(decision, Is.EqualTo(MoveClickDecision.StartNewWalk));
	}

	[Test]
	public void FourthClickInsideWindow_KeepsSprintWithoutDuplicate()
	{
		MoveClickDecision decision = Resolve(
			MoveClickTier.Sprint,
			tripleWindow: true,
			samePoint: true);

		Assert.That(decision, Is.EqualTo(MoveClickDecision.KeepSprint));
	}

	[Test]
	public void RunPreviewThenThirdClick_SprintPreviewAndSingleDecision()
	{
		MoveClickDecision promote = Resolve(
			MoveClickTier.Run,
			tripleWindow: true,
			samePoint: true);
		MoveClickDecision repeat = Resolve(
			MoveClickTier.Sprint,
			tripleWindow: true,
			samePoint: true);

		Assert.That(promote, Is.EqualTo(MoveClickDecision.PromoteToSprint));
		Assert.That(repeat, Is.EqualTo(MoveClickDecision.KeepSprint));
	}

	[Test]
	public void SprintModifierHeld_SingleOrDoubleClickRequestsSprint()
	{
		MoveClickDecision fresh = Resolve(
			MoveClickTier.None,
			hasSequence: false,
			modifier: true);
		MoveClickDecision samePointSprint = Resolve(
			MoveClickTier.Sprint,
			hasSequence: true,
			samePoint: true,
			modifier: true);

		Assert.That(fresh, Is.EqualTo(MoveClickDecision.PromoteToSprint));
		Assert.That(samePointSprint, Is.EqualTo(MoveClickDecision.KeepSprint));
	}

	[Test]
	public void SprintModifierOnAnotherPoint_StartsNewSprintSequence()
	{
		MoveClickDecision decision = Resolve(
			MoveClickTier.Sprint,
			hasSequence: true,
			samePoint: false,
			modifier: true);

		Assert.That(decision, Is.EqualTo(MoveClickDecision.PromoteToSprint));
	}

	[Test]
	public void DifferentUnitCount_StartsNewWalkSequence()
	{
		MoveClickTierInput input = new MoveClickTierInput
		{
			HasSequence = true,
			CurrentTier = MoveClickTier.Run,
			IsSecondClickWindow = false,
			IsTripleClickWindow = true,
			SamePoint = true,
			UnitCountMatches = false,
		};

		Assert.That(MoveClickTierPolicy.Resolve(in input), Is.EqualTo(MoveClickDecision.StartNewWalk));
	}

	[Test]
	public void GroupDestinations_AreComparedPerOwnSlot()
	{
		var previous = new List<Vector3>
		{
			new Vector3(-2f, 0f, 0f),
			new Vector3(0f, 0f, 0f),
			new Vector3(2f, 0f, 0f),
		};
		var sameSlots = new List<Vector3>
		{
			new Vector3(-2.1f, 0f, 0.1f),
			new Vector3(0f, 0f, 0.1f),
			new Vector3(2.1f, 0f, -0.1f),
		};
		var swappedSlots = new List<Vector3>
		{
			new Vector3(2f, 0f, 0f),
			new Vector3(0f, 0f, 0f),
			new Vector3(-2f, 0f, 0f),
		};

		Assert.That(MoveClickTierPolicy.AreDestinationsNear(previous, sameSlots), Is.True);
		Assert.That(MoveClickTierPolicy.AreDestinationsNear(previous, swappedSlots), Is.False,
			"slots must be compared by their own index, not by set equality");
	}

	[Test]
	public void SamePointBoundaries_AreDeterministicAndNaNSafe()
	{
		Vector3 origin = Vector3.zero;

		Assert.That(MoveClickTierPolicy.IsSamePoint(origin, new Vector3(c_Epsilon, 0f, 0f)), Is.True,
			"exact boundary must be accepted");
		Assert.That(MoveClickTierPolicy.IsSamePoint(origin, new Vector3(c_Epsilon + 0.001f, 0f, 0f)), Is.False);
		Assert.That(MoveClickTierPolicy.IsSamePoint(origin, new Vector3(0f, 0f, -c_Epsilon)), Is.True,
			"height is ignored (planar comparison)");
		Assert.That(MoveClickTierPolicy.IsSamePoint(new Vector3(float.NaN, 0f, 0f), origin), Is.False);
		Assert.That(MoveClickTierPolicy.IsSamePoint(origin, origin, 0f), Is.False);

		var empty = new List<Vector3>();
		Assert.That(MoveClickTierPolicy.AreDestinationsNear(empty, empty), Is.False);
	}

	private static MoveClickDecision Resolve(
		MoveClickTier _tier,
		bool hasSequence = true,
		bool secondWindow = false,
		bool tripleWindow = false,
		bool samePoint = true,
		bool unitCountMatches = true,
		bool modifier = false)
	{
		var input = new MoveClickTierInput
		{
			HasSequence = hasSequence,
			CurrentTier = _tier,
			IsSecondClickWindow = secondWindow,
			IsTripleClickWindow = tripleWindow,
			SamePoint = samePoint,
			UnitCountMatches = unitCountMatches,
			SprintModifierHeld = modifier,
		};
		return MoveClickTierPolicy.Resolve(in input);
	}
}
