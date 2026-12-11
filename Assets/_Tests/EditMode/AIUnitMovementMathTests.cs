using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class AIUnitMovementMathTests
{
	[Test]
	public void ReplanEventPriority_IsDeterministic()
	{
		Assert.That(TacticalReplanMath.EventRank(TacticalReplanEvent.Of(TacticalReplanEventKind.MissionChanged)),
			Is.EqualTo(100));
		Assert.That(TacticalReplanMath.EventRank(TacticalReplanEvent.Of(TacticalReplanEventKind.RouteBlocked)),
			Is.EqualTo(100));
		Assert.That(TacticalReplanMath.EventRank(TacticalReplanEvent.Of(TacticalReplanEventKind.CoverInvalid)),
			Is.EqualTo(90));
		Assert.That(TacticalReplanMath.EventRank(TacticalReplanEvent.Of(TacticalReplanEventKind.ImmediateThreat)),
			Is.EqualTo(80));
		Assert.That(TacticalReplanMath.EventRank(TacticalReplanEvent.Geometry(true, 7)), Is.EqualTo(70));
		Assert.That(TacticalReplanMath.EventRank(TacticalReplanEvent.Geometry(false, 7)), Is.EqualTo(5));
		Assert.That(TacticalReplanMath.EventRank(TacticalReplanEvent.Of(TacticalReplanEventKind.NewHostile)),
			Is.EqualTo(40));
		Assert.That(TacticalReplanMath.EventRank(default), Is.EqualTo(0));
	}

	[Test]
	public void Coalesce_KeepsHighestPriorityAndMaximumDelta()
	{
		var events = new List<TacticalReplanEvent>
		{
			TacticalReplanEvent.Of(TacticalReplanEventKind.NewHostile, 0.4f),
			TacticalReplanEvent.Geometry(true, 7),
			TacticalReplanEvent.Of(TacticalReplanEventKind.ImmediateThreat, 0.1f)
		};
		TacticalReplanEvent merged = TacticalReplanMath.Coalesce(events, out int count);
		Assert.That(count, Is.EqualTo(3));
		Assert.That(merged.Kind, Is.EqualTo(TacticalReplanEventKind.ImmediateThreat));
		Assert.That(merged.Delta, Is.EqualTo(1f).Within(0.0001f));
		Assert.That(merged.OnRoute, Is.True);
		Assert.That(merged.GeometryVersion, Is.EqualTo(7));
	}

	[Test]
	public void Gate_NoEventDoesNotReevaluate()
	{
		TacticalReplanCheck check = TacticalReplanMath.EvaluateGate(
			default, default, 0, 10f, -1f, TacticalReplanMath.DefaultCooldownSeconds);
		Assert.That(check.ShouldReevaluate, Is.False);
		Assert.That(check.Reason, Is.EqualTo(TacticalReplanReason.NoEvent));
	}

	[Test]
	public void Gate_CooldownBlocksNonEmergencyButNotImmediateThreat()
	{
		TacticalReplanCheck normal = TacticalReplanMath.EvaluateGate(
			default,
			TacticalReplanEvent.Of(TacticalReplanEventKind.NewHostile, 0.4f),
			1,
			1.1f,
			1f,
			0.75f);
		Assert.That(normal.ShouldReevaluate, Is.False);
		Assert.That(normal.FromCooldown, Is.True);
		Assert.That(normal.Reason, Is.EqualTo(TacticalReplanReason.Cooldown));

		TacticalReplanCheck emergency = TacticalReplanMath.EvaluateGate(
			default,
			TacticalReplanEvent.Of(TacticalReplanEventKind.ImmediateThreat),
			1,
			1.1f,
			1f,
			0.75f);
		Assert.That(emergency.ShouldReevaluate, Is.True);
		Assert.That(emergency.EmergencyBypass, Is.True);
		Assert.That(emergency.Reason, Is.EqualTo(TacticalReplanReason.ImmediateThreat));
	}

	[Test]
	public void Gate_MandatoryEventsReplanWithoutCost()
	{
		TacticalReplanCheck blocked = TacticalReplanMath.EvaluateGate(
			default,
			TacticalReplanEvent.Of(TacticalReplanEventKind.RouteBlocked),
			1,
			10f,
			-1f,
			0.75f);
		Assert.That(blocked.ShouldReevaluate, Is.True);
		Assert.That(blocked.Mandatory, Is.True);
		Assert.That(blocked.Reason, Is.EqualTo(TacticalReplanReason.RouteInvalid));
		Assert.That(blocked.ReplanningCost, Is.EqualTo(0f));
	}

	[Test]
	public void Gate_GeometryChangeDependsOnRouteMembership()
	{
		TacticalReplanCheck offRoute = TacticalReplanMath.EvaluateGate(
			default, TacticalReplanEvent.Geometry(false, 2), 1, 10f, -1f, 0.75f);
		Assert.That(offRoute.ShouldReevaluate, Is.False);
		Assert.That(offRoute.Reason, Is.EqualTo(TacticalReplanReason.GeometryOffRoute));

		TacticalReplanCheck onRoute = TacticalReplanMath.EvaluateGate(
			default, TacticalReplanEvent.Geometry(true, 2), 1, 10f, -1f, 0.75f);
		Assert.That(onRoute.ShouldReevaluate, Is.True);
		Assert.That(onRoute.Reason, Is.EqualTo(TacticalReplanReason.GeometryOnRoute));
	}

	[Test]
	public void Gate_ExposureDeltaThresholds()
	{
		TacticalReplanCheck small = TacticalReplanMath.EvaluateGate(
			default,
			TacticalReplanEvent.Of(TacticalReplanEventKind.NewHostile, 0.07f),
			1, 10f, -1f, 0.75f);
		Assert.That(small.ShouldReevaluate, Is.False);
		Assert.That(small.Reason, Is.EqualTo(TacticalReplanReason.DeltaTooSmall));

		TacticalReplanCheck large = TacticalReplanMath.EvaluateGate(
			default,
			TacticalReplanEvent.Of(TacticalReplanEventKind.NewHostile, 0.25f),
			1, 10f, -1f, 0.75f);
		Assert.That(large.ShouldReevaluate, Is.True);
		Assert.That(large.Reason, Is.EqualTo(TacticalReplanReason.ExposureWorsened));
	}

	[Test]
	public void ReplanningCost_ScalesWithProgressAndEmergency()
	{
		var route = new TacticalCommittedRoute { Progress01 = 0f };
		Assert.That(TacticalReplanMath.ComputeReplanningCost(in route, false),
			Is.EqualTo(0.45f).Within(0.0001f));
		route.Progress01 = 0.5f;
		Assert.That(TacticalReplanMath.ComputeReplanningCost(in route, false),
			Is.EqualTo(0.85f).Within(0.0001f));
		route.Progress01 = 1f;
		Assert.That(TacticalReplanMath.ComputeReplanningCost(in route, false),
			Is.EqualTo(1.25f).Within(0.0001f));
		Assert.That(TacticalReplanMath.ComputeReplanningCost(in route, true),
			Is.EqualTo(0.3125f).Within(0.0001f));
	}

	[Test]
	public void Progress_AndAdvantageMath()
	{
		Assert.That(TacticalReplanMath.Progress01(
				Vector3.zero, new Vector3(0f, 0f, 10f), new Vector3(0f, 0f, 5f)),
			Is.EqualTo(0.5f).Within(0.0001f));
		Assert.That(TacticalReplanMath.Progress01(Vector3.zero, Vector3.zero, Vector3.one),
			Is.EqualTo(1f));
		Assert.That(TacticalReplanMath.AdvantageBeatsCost(5f, 5.45f, 0.45f), Is.False);
		Assert.That(TacticalReplanMath.AdvantageBeatsCost(5f, 5.46f, 0.45f), Is.True);
	}

	[Test]
	public void MandatoryEvents_AreClassified()
	{
		Assert.That(TacticalReplanMath.IsMandatory(
			TacticalReplanEvent.Of(TacticalReplanEventKind.RouteBlocked)), Is.True);
		Assert.That(TacticalReplanMath.IsMandatory(
			TacticalReplanEvent.Of(TacticalReplanEventKind.MissionChanged)), Is.True);
		Assert.That(TacticalReplanMath.IsMandatory(
			TacticalReplanEvent.Of(TacticalReplanEventKind.ImmediateThreat)), Is.False);
	}

	[Test]
	public void UnderFire_NoThreatAndMissionOverride()
	{
		TacticalUnderFireDecision noThreat = TacticalUnderFireMath.Decide(default);
		Assert.That(noThreat.Action, Is.EqualTo(TacticalUnderFireAction.None));
		Assert.That(noThreat.Reason, Is.EqualTo(TacticalUnderFireReason.NoThreat));

		TacticalUnderFireDecision overrideDecision = TacticalUnderFireMath.Decide(
			new TacticalUnderFireSituation
			{
				ImmediateThreat = true,
				MissionOverride = true
			});
		Assert.That(overrideDecision.Reason, Is.EqualTo(TacticalUnderFireReason.CommandOverride));
	}

	[Test]
	public void UnderFire_ProtectedPositionHolds()
	{
		TacticalUnderFireDecision decision = TacticalUnderFireMath.Decide(
			new TacticalUnderFireSituation
			{
				ImmediateThreat = true,
				CurrentPositionProtected = true,
				RouteBlocked = true
			});
		Assert.That(decision.Action, Is.EqualTo(TacticalUnderFireAction.Hold));
		Assert.That(decision.Reason, Is.EqualTo(TacticalUnderFireReason.AlreadyProtected));
	}

	[Test]
	public void UnderFire_CoverAheadAndShortDashContinue()
	{
		TacticalUnderFireDecision coverAhead = TacticalUnderFireMath.Decide(
			new TacticalUnderFireSituation
			{
				ImmediateThreat = true,
				CoverAheadProtected = true,
				CoverAheadMeters = TacticalUnderFireMath.NearbyCoverMeters,
				RemainingHopMeters = 20f
			});
		Assert.That(coverAhead.Action, Is.EqualTo(TacticalUnderFireAction.Continue));
		Assert.That(coverAhead.Reason, Is.EqualTo(TacticalUnderFireReason.CoverAhead));

		TacticalUnderFireDecision shortDash = TacticalUnderFireMath.Decide(
			new TacticalUnderFireSituation
			{
				ImmediateThreat = true,
				CoverAheadProtected = true,
				CoverAheadMeters = 10f,
				RemainingHopMeters = TacticalUnderFireMath.ShortHopMeters
			});
		Assert.That(shortDash.Action, Is.EqualTo(TacticalUnderFireAction.Continue));
		Assert.That(shortDash.Reason, Is.EqualTo(TacticalUnderFireReason.ShortDash));
	}

	[Test]
	public void UnderFire_BlockedRouteChoosesAlternativeOrEmergencyCover()
	{
		TacticalUnderFireDecision replan = TacticalUnderFireMath.Decide(
			new TacticalUnderFireSituation
			{
				ImmediateThreat = true,
				RouteBlocked = true,
				HasSaferAlternative = true,
				CurrentExposure01 = 0.8f,
				AlternativeExposure01 = 0.2f
			});
		Assert.That(replan.Action, Is.EqualTo(TacticalUnderFireAction.Replan));
		Assert.That(replan.Reason, Is.EqualTo(TacticalUnderFireReason.RouteBlocked));

		TacticalUnderFireDecision cover = TacticalUnderFireMath.Decide(
			new TacticalUnderFireSituation
			{
				ImmediateThreat = true,
				RouteBlocked = true,
				HasNearbyEmergencyCover = true
			});
		Assert.That(cover.Action, Is.EqualTo(TacticalUnderFireAction.EmergencyCover));
		Assert.That(cover.Reason, Is.EqualTo(TacticalUnderFireReason.RouteBlocked));
		Assert.That(cover.NeedsEmergencyCover, Is.True);
	}

	[Test]
	public void UnderFire_HighExposureLongHopGoesToCover()
	{
		TacticalUnderFireDecision decision = TacticalUnderFireMath.Decide(
			new TacticalUnderFireSituation
			{
				ImmediateThreat = true,
				RemainingHopMeters = TacticalUnderFireMath.LongHopMeters,
				CurrentExposure01 = TacticalUnderFireMath.HighExposure,
				HasNearbyEmergencyCover = true
			});
		Assert.That(decision.Action, Is.EqualTo(TacticalUnderFireAction.EmergencyCover));
		Assert.That(decision.Reason, Is.EqualTo(TacticalUnderFireReason.RouteTooExposed));
		Assert.That(decision.NeedsEmergencyCover, Is.True);
	}

	[Test]
	public void UnderFire_SaferAlternativeReplans()
	{
		TacticalUnderFireDecision decision = TacticalUnderFireMath.Decide(
			new TacticalUnderFireSituation
			{
				ImmediateThreat = true,
				RemainingHopMeters = 20f,
				CurrentExposure01 = 0.7f,
				AlternativeExposure01 = 0.3f,
				HasSaferAlternative = true
			});
		Assert.That(decision.Action, Is.EqualTo(TacticalUnderFireAction.Replan));
		Assert.That(decision.Reason, Is.EqualTo(TacticalUnderFireReason.AlternativeSafer));
	}

	[Test]
	public void UnderFire_FireAlignmentAndSuppression()
	{
		var aligned = new TacticalUnderFireSituation
		{
			ThreatDirection = Vector3.right,
			MoveDirection = Vector3.right
		};
		Assert.That(TacticalUnderFireMath.FireAlignment(in aligned), Is.EqualTo(1f).Within(0.0001f));
		Assert.That(TacticalUnderFireMath.MovingIntoFire(in aligned), Is.True);

		var perpendicular = new TacticalUnderFireSituation
		{
			ThreatDirection = Vector3.right,
			MoveDirection = Vector3.forward
		};
		Assert.That(TacticalUnderFireMath.MovingIntoFire(in perpendicular), Is.False);

		Assert.That(TacticalUnderFireMath.ShouldSuppressReplan(
			new TacticalUnderFireDecision { Action = TacticalUnderFireAction.Hold }, false),
			Is.True);
		Assert.That(TacticalUnderFireMath.ShouldSuppressReplan(
			new TacticalUnderFireDecision { Action = TacticalUnderFireAction.EmergencyCover }, false),
			Is.True);
		Assert.That(TacticalUnderFireMath.ShouldSuppressReplan(
			new TacticalUnderFireDecision
			{
				Action = TacticalUnderFireAction.Continue,
				Reason = TacticalUnderFireReason.NoAlternativeFallback
			}, false),
			Is.False);
	}

	[Test]
	public void RouteScore_UsesModeWeightTables()
	{
		var candidate = new TacticalRouteCandidate { DistanceMeters = 10f };
		TacticalRouteScoreFactors normal = TacticalRouteScoreMath.EvaluateFactors(
			candidate, TacticalMovementMode.Normal);
		TacticalRouteScoreFactors tactical = TacticalRouteScoreMath.EvaluateFactors(
			candidate, TacticalMovementMode.Tactical);
		TacticalRouteScoreFactors emergency = TacticalRouteScoreMath.EvaluateFactors(
			candidate, TacticalMovementMode.Emergency);

		Assert.That(normal.Total, Is.EqualTo(-1.6f).Within(0.0001f));
		Assert.That(tactical.Total, Is.EqualTo(-0.45f).Within(0.0001f));
		Assert.That(emergency.Total, Is.EqualTo(-1.35f).Within(0.0001f));
		Assert.That(normal.RebuiltTotal, Is.EqualTo(normal.Total).Within(0.0001f));
	}

	[Test]
	public void RouteScore_TieBreaksByDistanceThenId()
	{
		var shorter = new TacticalRouteEvaluation
		{
			Viable = true,
			Score = 1f,
			Candidate = new TacticalRouteCandidate { CandidateId = 2, DistanceMeters = 5f }
		};
		var longer = new TacticalRouteEvaluation
		{
			Viable = true,
			Score = 1f,
			Candidate = new TacticalRouteCandidate { CandidateId = 1, DistanceMeters = 8f }
		};
		Assert.That(TacticalRouteScoreMath.IsBetter(in shorter, in longer, true), Is.True);
		Assert.That(TacticalRouteScoreMath.IsBetter(in longer, in shorter, true), Is.False);

		var lowerId = new TacticalRouteEvaluation
		{
			Viable = true,
			Score = 1f,
			Candidate = new TacticalRouteCandidate { CandidateId = 1, DistanceMeters = 5f }
		};
		Assert.That(TacticalRouteScoreMath.IsBetter(in lowerId, in shorter, true), Is.True);
	}

	[Test]
	public void RouteMath_PolylineQuantizeAndDestinationCheck()
	{
		var waypoints = new List<TacticalRouteWaypoint>
		{
			TacticalRouteWaypoint.At(new Vector3(0f, 0f, 5f)),
			TacticalRouteWaypoint.At(new Vector3(0f, 0f, 10f))
		};
		Assert.That(TacticalRouteScoreMath.PolylineMeters(
				Vector3.zero, new Vector3(0f, 0f, 10f), waypoints),
			Is.EqualTo(10f).Within(0.0001f));
		Assert.That(TacticalRouteMath.Quantize(0.4f), Is.EqualTo(1));
		Assert.That(TacticalRouteMath.Quantize(0.3f), Is.EqualTo(0));
	}

	[Test]
	public void RouteGenerator_DirectFirstAndDiverseOffsets()
	{
		var situation = new TacticalRouteSituation
		{
			Origin = Vector3.zero,
			Destination = new Vector3(0f, 0f, 20f),
			HasDestination = true,
			Mode = TacticalMovementMode.Tactical
		};
		var results = new List<TacticalRouteCandidate>(8);
		int count = TacticalRouteGenerator.Generate(
			in situation,
			results,
			TacticalRouteGenerator.DefaultMaxRouteCandidates,
			TacticalRouteGenerator.DefaultDiversityMeters,
			TacticalRouteGenerator.DefaultOffsetMeters);

		Assert.That(count, Is.EqualTo(4));
		Assert.That(results[0].Kind, Is.EqualTo(TacticalRouteKind.Direct));
		Assert.That(results[0].Intermediates.Count, Is.EqualTo(0));
		for (int i = 1; i < results.Count; i++)
			Assert.That(results[i].Kind, Is.EqualTo(TacticalRouteKind.Waypoint));

		int capped = TacticalRouteGenerator.Generate(
			in situation, results, 1,
			TacticalRouteGenerator.DefaultDiversityMeters,
			TacticalRouteGenerator.DefaultOffsetMeters);
		Assert.That(capped, Is.EqualTo(1));
	}
}
