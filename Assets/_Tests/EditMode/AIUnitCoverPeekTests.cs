using NUnit.Framework;
using UnityEngine;

public sealed class AIUnitCoverPeekTests
{
	[Test]
	public void CanPeek_OnlyCornerAndPartial()
	{
		Assert.That(CoverPeekGeometry.CanPeek(CoverType.Corner), Is.True);
		Assert.That(CoverPeekGeometry.CanPeek(CoverType.Partial), Is.True);
		Assert.That(CoverPeekGeometry.CanPeek(CoverType.Edge), Is.False);
		Assert.That(CoverPeekGeometry.CanPeek(CoverType.Window), Is.False);
		Assert.That(CoverPeekGeometry.CanPeek(CoverType.None), Is.False);
	}

	[Test]
	public void RightTangent_AndEyePoses()
	{
		Assert.That(CoverPeekGeometry.RightTangent(Vector3.forward), Is.EqualTo(Vector3.right));

		LegacyCoverCandidate candidate = Candidate(1, Vector3.zero, CoverType.Corner);
		var settings = new CoverPeekSettings();

		Assert.That(
			CoverPeekGeometry.EyeWithoutLean(candidate, CoverStance.Standing, settings),
			Is.EqualTo(Vector3.up * settings.EyeHeightStandingMeters));
		Assert.That(
			CoverPeekGeometry.EyeWithoutLean(candidate, CoverStance.Crouch, settings),
			Is.EqualTo(Vector3.up * settings.EyeHeightCrouchMeters));
		Assert.That(
			CoverPeekGeometry.EyeWithLean(
				candidate, CoverStance.Standing, CoverPeekDirection.Left, CoverLeanLevel.Small, settings),
			Is.EqualTo(Vector3.up * settings.EyeHeightStandingMeters + Vector3.left * settings.SmallOffsetMeters));
		Assert.That(
			CoverPeekGeometry.EyeWithLean(
				candidate, CoverStance.Standing, CoverPeekDirection.Right, CoverLeanLevel.Deep, settings),
			Is.EqualTo(Vector3.up * settings.EyeHeightStandingMeters + Vector3.right * settings.DeepOffsetMeters));
	}

	[Test]
	public void Sides_NullProbeMeansBothOnlyForPeekableCover()
	{
		Assert.That(
			CoverPeekGeometry.Sides(Candidate(1, Vector3.zero, CoverType.Corner), null).Any,
			Is.True);
		Assert.That(
			CoverPeekGeometry.Sides(Candidate(1, Vector3.zero, CoverType.Edge), null),
			Is.EqualTo(CoverPeekSides.None));
	}

	[Test]
	public void Sides_UseOcclusionProbePerTangent()
	{
		CoverPeekSides sides = CoverPeekGeometry.Sides(
			Candidate(1, Vector3.zero, CoverType.Corner),
			new BlockRightOcclusion());
		Assert.That(sides.Left, Is.True);
		Assert.That(sides.Right, Is.False);
	}

	[Test]
	public void Solver_RejectsNonPeekableCover()
	{
		CoverSituation situation = Situation(_withTarget: true);
		var solver = new CoverPeekSolver();
		CoverPeekDecision decision = solver.Evaluate(
			Candidate(1, Vector3.zero, CoverType.Edge),
			in situation,
			CoverPeekSides.Both,
			new AllClearLos());
		Assert.That(decision.Reason, Is.EqualTo(CoverPeekReason.NotApplicable));
		Assert.That(decision.Kind, Is.EqualTo(CoverPeekDecisionKind.None));
		Assert.That(decision.PeekAvailable, Is.False);
	}

	[Test]
	public void Solver_RequiresAnySide()
	{
		CoverSituation situation = Situation(_withTarget: true);
		var solver = new CoverPeekSolver();
		CoverPeekDecision decision = solver.Evaluate(
			Candidate(1, Vector3.zero, CoverType.Corner),
			in situation,
			CoverPeekSides.None,
			new AllClearLos());
		Assert.That(decision.Reason, Is.EqualTo(CoverPeekReason.NoOpportunity));
		Assert.That(decision.PeekAvailable, Is.False);
	}

	[Test]
	public void Solver_NoTargetIsNoBenefitButOpportunityExists()
	{
		CoverSituation situation = Situation(_withTarget: false);
		var solver = new CoverPeekSolver();
		CoverPeekDecision decision = solver.Evaluate(
			Candidate(1, Vector3.zero, CoverType.Corner),
			in situation,
			CoverPeekSides.Both,
			new AllClearLos());
		Assert.That(decision.Reason, Is.EqualTo(CoverPeekReason.NoBenefit));
		Assert.That(decision.PeekAvailable, Is.True);
		Assert.That(decision.Opportunity.Available, Is.True);
		Assert.That(decision.RequestsLean, Is.False);
	}

	[Test]
	public void Solver_AlreadyVisible_DoesNotLean()
	{
		CoverSituation situation = Situation(_withTarget: true);
		var solver = new CoverPeekSolver();
		CoverPeekDecision decision = solver.Evaluate(
			Candidate(1, Vector3.zero, CoverType.Corner),
			in situation,
			CoverPeekSides.Both,
			new AllClearLos());
		Assert.That(decision.Reason, Is.EqualTo(CoverPeekReason.AlreadyVisible));
		Assert.That(decision.VisibleWithoutLean, Is.True);
		Assert.That(decision.Kind, Is.EqualTo(CoverPeekDecisionKind.None));
		Assert.That(decision.RequestsLean, Is.False);
	}

	[Test]
	public void Solver_ChoosesMinimumSufficientDepth()
	{
		CoverSituation situation = Situation(_withTarget: true);
		var solver = new CoverPeekSolver();
		CoverPeekDecision decision = solver.Evaluate(
			Candidate(1, Vector3.zero, CoverType.Corner),
			in situation,
			CoverPeekSides.Both,
			new LeftMediumOnlyLos());
		Assert.That(decision.Reason, Is.EqualTo(CoverPeekReason.TargetAccess));
		Assert.That(decision.Kind, Is.EqualTo(CoverPeekDecisionKind.Lean));
		Assert.That(decision.Direction, Is.EqualTo(CoverPeekDirection.Left));
		Assert.That(decision.Depth, Is.EqualTo(CoverLeanLevel.Medium));
		Assert.That(decision.Risk, Is.EqualTo(0.35f).Within(0.0001f));
		Assert.That(decision.RequestsLean, Is.True);
	}

	[Test]
	public void Solver_NoBenefitWhenEveryPoseIsBlocked()
	{
		CoverSituation situation = Situation(_withTarget: true);
		var solver = new CoverPeekSolver();
		CoverPeekDecision decision = solver.Evaluate(
			Candidate(1, Vector3.zero, CoverType.Corner),
			in situation,
			CoverPeekSides.Both,
			new AllBlockedLos());
		Assert.That(decision.Reason, Is.EqualTo(CoverPeekReason.NoBenefit));
		Assert.That(decision.Kind, Is.EqualTo(CoverPeekDecisionKind.None));
		Assert.That(decision.Opportunity.Direction, Is.EqualTo(CoverPeekDirection.None));
		Assert.That(decision.RequestsLean, Is.False);
	}

	[Test]
	public void Settings_MapLeanDepthToOffsetAndExposure()
	{
		var settings = new CoverPeekSettings();
		Assert.That(settings.OffsetMeters(CoverLeanLevel.None), Is.EqualTo(0f));
		Assert.That(settings.OffsetMeters(CoverLeanLevel.Small), Is.EqualTo(settings.SmallOffsetMeters));
		Assert.That(settings.OffsetMeters(CoverLeanLevel.Medium), Is.EqualTo(settings.MediumOffsetMeters));
		Assert.That(settings.OffsetMeters(CoverLeanLevel.Deep), Is.EqualTo(settings.DeepOffsetMeters));
		Assert.That(settings.Exposure(CoverLeanLevel.Small), Is.EqualTo(0.20f));
		Assert.That(settings.Exposure(CoverLeanLevel.Medium), Is.EqualTo(0.35f));
		Assert.That(settings.Exposure(CoverLeanLevel.Deep), Is.EqualTo(0.50f));
	}

	private static CoverSituation Situation(bool _withTarget)
	{
		return new CoverSituation
		{
			UnitPosition = Vector3.zero,
			Stance = CoverStance.Standing,
			Rank = CoverRankClass.Soldier,
			HasTarget = _withTarget,
			TargetPosition = _withTarget ? new Vector3(0f, 1.5f, 10f) : Vector3.zero,
			SectorForward = Vector3.forward,
			GeometryVersion = 1
		};
	}

	private static LegacyCoverCandidate Candidate(int _id, Vector3 _position, CoverType _type)
	{
		return new LegacyCoverCandidate
		{
			CandidateId = _id,
			Position = _position,
			Normal = Vector3.forward,
			CoverType = _type,
			NavMeshValid = true,
			GeometryVersion = 1
		};
	}

	private sealed class BlockRightOcclusion : ICoverOcclusionProbe
	{
		public bool IsBlocked(Vector3 _from, Vector3 _to)
		{
			return _from.x > 0f;
		}
	}

	private sealed class AllClearLos : ICoverLineOfSightProbe
	{
		public bool HasClearLook(Vector3 _from, Vector3 _to)
		{
			return true;
		}
	}

	private sealed class AllBlockedLos : ICoverLineOfSightProbe
	{
		public bool HasClearLook(Vector3 _from, Vector3 _to)
		{
			return false;
		}
	}

	private sealed class LeftMediumOnlyLos : ICoverLineOfSightProbe
	{
		public bool HasClearLook(Vector3 _from, Vector3 _to)
		{
			return _from.x < -0.25f && _from.x > -0.40f;
		}
	}
}
