using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class UnitAllyFireStepPolicyTests
{
	[Test]
	public void StepDistances_AreOrderedAndBoundedToMaxMeter()
	{
		Assert.That(UnitAllyFireStepPolicy.StepDistances.Length, Is.EqualTo(3));
		Assert.That(UnitAllyFireStepPolicy.StepDistances[0], Is.EqualTo(0.5f));
		Assert.That(UnitAllyFireStepPolicy.StepDistances[1], Is.EqualTo(0.75f));
		Assert.That(UnitAllyFireStepPolicy.StepDistances[2], Is.EqualTo(1.0f));
		Assert.That(UnitAllyFireStepPolicy.MaxStepMeters, Is.LessThanOrEqualTo(1.0f));
	}

	[Test]
	public void IsBlockerClose_UsesTwoMeterLimit()
	{
		Assert.That(UnitAllyFireStepPolicy.IsBlockerClose(-1f), Is.False);
		Assert.That(UnitAllyFireStepPolicy.IsBlockerClose(0.3f), Is.True);
		Assert.That(UnitAllyFireStepPolicy.IsBlockerClose(UnitAllyFireStepPolicy.MaxBlockerDistanceMeters), Is.True);
		Assert.That(UnitAllyFireStepPolicy.IsBlockerClose(UnitAllyFireStepPolicy.MaxBlockerDistanceMeters + 0.01f), Is.False);
	}

	[Test]
	public void TryResolveFireDirection_FlattensAimAndFallsBackToForward()
	{
		bool ok = UnitAllyFireStepPolicy.TryResolveFireDirection(
			new Vector3(0f, 1f, 0f),
			new Vector3(0f, 5f, 10f),
			Vector3.right,
			out Vector3 direction);
		Assert.That(ok, Is.True);
		Assert.That(direction, Is.EqualTo(Vector3.forward));

		bool fallback = UnitAllyFireStepPolicy.TryResolveFireDirection(
			new Vector3(1f, 1f, 2f),
			new Vector3(1f, 4f, 2f),
			new Vector3(1f, 0f, 0f),
			out Vector3 fallbackDirection);
		Assert.That(fallback, Is.True);
		Assert.That(fallbackDirection, Is.EqualTo(Vector3.right));

		bool invalid = UnitAllyFireStepPolicy.TryResolveFireDirection(
			Vector3.zero,
			new Vector3(0f, 3f, 0f),
			new Vector3(0f, 5f, 0f),
			out _);
		Assert.That(invalid, Is.False);
	}

	[Test]
	public void ResolveLateral_WithForward_IsRightAndPerpendicular()
	{
		Vector3 lateral = UnitAllyFireStepPolicy.ResolveLateral(Vector3.forward);
		Assert.That(lateral, Is.EqualTo(Vector3.right));
		Assert.That(Vector3.Dot(lateral, Vector3.forward), Is.EqualTo(0f).Within(0.0001f));

		Vector3 stride = UnitAllyFireStepPolicy.BuildCandidate(Vector3.zero, lateral, 0.75f);
		Assert.That(stride, Is.EqualTo(new Vector3(0.75f, 0f, 0f)));
	}

	[Test]
	public void ResolvePreferredSideSign_StepsAwayFromBlocker_AndTieGoesRight()
	{
		Vector3 forward = Vector3.forward;
		Vector3 lateral = Vector3.right;

		int blockerRight = UnitAllyFireStepPolicy.ResolvePreferredSideSign(
			Vector3.zero, lateral, new Vector3(0.4f, 0f, 1f));
		Assert.That(blockerRight, Is.EqualTo(-1), "blocker on the right should move the shooter left");

		int blockerLeft = UnitAllyFireStepPolicy.ResolvePreferredSideSign(
			Vector3.zero, lateral, new Vector3(-0.4f, 0f, 1f));
		Assert.That(blockerLeft, Is.EqualTo(1), "blocker on the left should move the shooter right");

		int centered = UnitAllyFireStepPolicy.ResolvePreferredSideSign(
			Vector3.zero, lateral, new Vector3(0f, 0f, 1f));
		Assert.That(centered, Is.EqualTo(1), "centered blocker tie must step right");

		Assert.That(UnitAllyFireStepPolicy.ResolveLateral(forward), Is.EqualTo(lateral));
	}

	[Test]
	public void AnchorBudget_AllowsOneMeterAroundAnchor_NotCumulativeDrift()
	{
		Vector3 anchor = new Vector3(3f, 0f, -2f);
		Assert.That(UnitAllyFireStepPolicy.IsWithinAnchorBudget(anchor, anchor + new Vector3(0.75f, 0f, 0f)), Is.True);
		Assert.That(UnitAllyFireStepPolicy.IsWithinAnchorBudget(anchor, anchor + new Vector3(-1f, 0f, 0f)), Is.True);
		Assert.That(UnitAllyFireStepPolicy.IsWithinAnchorBudget(anchor, anchor + new Vector3(1.05f, 0f, 0f)), Is.False);
		Assert.That(UnitAllyFireStepPolicy.IsWithinAnchorBudget(anchor, anchor + new Vector3(0.8f, 0f, 0.8f)), Is.False);
	}

	[Test]
	public void ShortPath_AcceptsDirectStep_RejectsDetourAndTooFar()
	{
		Assert.That(UnitAllyFireStepPolicy.IsShortPath(0.75f, 0.75f), Is.True);
		Assert.That(UnitAllyFireStepPolicy.IsShortPath(1.1f, 0.75f), Is.True);
		Assert.That(UnitAllyFireStepPolicy.IsShortPath(2.4f, 0.75f), Is.False, "long detour around a wall is not a small step");
		Assert.That(UnitAllyFireStepPolicy.IsShortPath(1.6f, 1.4f), Is.False, "planar step above 1 m plus snap tolerance must fail");
		Assert.That(UnitAllyFireStepPolicy.IsShortPath(0.02f, 0.02f), Is.False);
		Assert.That(UnitAllyFireStepPolicy.IsShortPath(-1f, 0.5f), Is.False);
	}

	[Test]
	public void Controllers_DeclareNoPerUnitUpdateLoop()
	{
		AssertNoUnityUpdateLoop(typeof(UnitAllyFireStepController));
		AssertNoUnityUpdateLoop(typeof(UnitProximityReadyController));
	}

	private static void AssertNoUnityUpdateLoop(System.Type _type)
	{
		BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
		Assert.That(_type.GetMethod("Update", flags), Is.Null, _type.Name + " must not declare Update");
		Assert.That(_type.GetMethod("LateUpdate", flags), Is.Null, _type.Name + " must not declare LateUpdate");
		Assert.That(_type.GetMethod("FixedUpdate", flags), Is.Null, _type.Name + " must not declare FixedUpdate");
	}
}
