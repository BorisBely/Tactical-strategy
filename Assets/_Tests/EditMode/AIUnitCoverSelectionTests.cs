using NUnit.Framework;
using UnityEngine;

public sealed class AIUnitCoverSelectionTests
{
	[Test]
	public void ProtectionScore_ClampsFullBodyAndStanceFit()
	{
		CoverSituation crouch = Situation(new Vector3(0f, 0f, 0f), CoverStance.Crouch);
		LegacyCoverCandidate candidate = Candidate(1, Vector3.zero, CoverType.Crouch);
		candidate.CrouchProfile = FullProfile();
		candidate.CrouchValid = true;

		Assert.That(CoverScoreMath.ProtectionScore(candidate, in crouch), Is.EqualTo(3.2f).Within(0.0001f));

		candidate.CrouchValid = false;
		Assert.That(CoverScoreMath.ProtectionScore(candidate, in crouch), Is.EqualTo(3f).Within(0.0001f));

		candidate.CrouchProfile = default;
		Assert.That(CoverScoreMath.ProtectionScore(candidate, in crouch), Is.EqualTo(0f));
	}

	[Test]
	public void TravelCost_ScalesWithDistanceAndRank()
	{
		CoverSituation situation = Situation(Vector3.zero, CoverStance.Standing);
		LegacyCoverCandidate candidate = Candidate(1, new Vector3(10f, 0f, 0f), CoverType.Edge);

		situation.Rank = CoverRankClass.Soldier;
		Assert.That(CoverScoreMath.TravelCost(candidate, in situation), Is.EqualTo(2f).Within(0.0001f));

		situation.Rank = CoverRankClass.Veteran;
		Assert.That(CoverScoreMath.TravelCost(candidate, in situation), Is.EqualTo(1.7f).Within(0.0001f));
	}

	[Test]
	public void DangerScore_UsesOpenCoverBaselineAndRank()
	{
		CoverSituation situation = Situation(Vector3.zero, CoverStance.Standing);
		LegacyCoverCandidate open = Candidate(1, new Vector3(3f, 0f, 0f), CoverType.None);

		situation.Rank = CoverRankClass.Soldier;
		Assert.That(CoverScoreMath.DangerScore(open, in situation), Is.EqualTo(0.7f).Within(0.0001f));

		situation.Rank = CoverRankClass.Recruit;
		Assert.That(CoverScoreMath.DangerScore(open, in situation), Is.EqualTo(0.805f).Within(0.0001f));

		situation.Rank = CoverRankClass.Veteran;
		Assert.That(CoverScoreMath.DangerScore(open, in situation), Is.EqualTo(0.56f).Within(0.0001f));
	}

	[Test]
	public void IsSelectable_RequiresTacticalTypeAndNavMesh()
	{
		LegacyCoverCandidate edge = Candidate(1, Vector3.zero, CoverType.Edge);
		Assert.That(CoverScoreMath.IsSelectable(edge), Is.True);

		edge.CoverType = CoverType.None;
		Assert.That(CoverScoreMath.IsSelectable(edge), Is.False);

		edge.CoverType = CoverType.Edge;
		edge.NavMeshValid = false;
		Assert.That(CoverScoreMath.IsSelectable(edge), Is.False);

		Assert.That(CoverScoreMath.IsSelectable(null), Is.False);
	}

	[Test]
	public void SwitchGate_RequiresNoticeableImprovement()
	{
		Assert.That(CoverSwitchMath.ShouldReposition(3f, 3.44f, CoverSwitchMath.DefaultSwitchingCost), Is.False);
		Assert.That(CoverSwitchMath.ShouldReposition(3f, 3.46f, CoverSwitchMath.DefaultSwitchingCost), Is.True);
	}

	[Test]
	public void ArrivalSnap_IsInclusive()
	{
		CoverSituation situation = Situation(Vector3.zero, CoverStance.Standing);
		LegacyCoverCandidate atEdge = Candidate(1, new Vector3(0.6f, 0f, 0f), CoverType.Edge);
		LegacyCoverCandidate beyond = Candidate(2, new Vector3(0.61f, 0f, 0f), CoverType.Edge);
		Assert.That(CoverScoreMath.IsAtCandidate(in situation, atEdge), Is.True);
		Assert.That(CoverScoreMath.IsAtCandidate(in situation, beyond), Is.False);
	}

	[Test]
	public void EvaluateOne_CombinesProtectionVisibilityTravelAndDanger()
	{
		var situation = new CoverSituation
		{
			UnitPosition = Vector3.zero,
			Stance = CoverStance.Crouch,
			Rank = CoverRankClass.Soldier,
			HasTarget = true,
			TargetPosition = new Vector3(0f, 1.5f, 10f),
			SectorForward = Vector3.forward
		};
		LegacyCoverCandidate candidate = Candidate(1, new Vector3(0f, 0f, 4f), CoverType.Crouch);
		candidate.Normal = Vector3.forward;
		candidate.CrouchProfile = FullProfile();
		candidate.CrouchValid = true;

		CoverPositionEvaluation evaluation = CoverScoreMath.EvaluateOne(
			candidate, in situation, new ClearLos(true));

		Assert.That(evaluation.Factors.Protection, Is.EqualTo(3.2f).Within(0.0001f));
		Assert.That(evaluation.Factors.Visibility, Is.EqualTo(2.4f).Within(0.0001f));
		Assert.That(evaluation.Factors.TravelCost, Is.EqualTo(0.8f).Within(0.0001f));
		Assert.That(evaluation.Factors.Danger, Is.EqualTo(0f));
		Assert.That(evaluation.Score, Is.EqualTo(4.8f).Within(0.0001f));
		Assert.That(evaluation.Valid, Is.True);
	}

	[Test]
	public void Visibility_WithoutTargetOrWithBlockedLos()
	{
		CoverSituation noTarget = Situation(Vector3.zero, CoverStance.Standing);
		LegacyCoverCandidate candidate = Candidate(1, Vector3.zero, CoverType.Edge);
		candidate.Normal = Vector3.zero;
		Assert.That(
			CoverScoreMath.VisibilityScore(candidate, in noTarget, new ClearLos(true)),
			Is.EqualTo(0.4f).Within(0.0001f));

		CoverSituation withTarget = Situation(Vector3.zero, CoverStance.Standing);
		withTarget.HasTarget = true;
		withTarget.TargetPosition = new Vector3(0f, 1.5f, 10f);
		Assert.That(
			CoverScoreMath.VisibilityScore(candidate, in withTarget, new ClearLos(false)),
			Is.EqualTo(0.2f).Within(0.0001f));
	}

	[Test]
	public void DecideFromScores_CurrentInvalidRepositionsToBest()
	{
		var solver = new TacticalCoverSolver();
		TacticalCoverDecision decision = solver.DecideFromScores(
			0f, 4f, 0.45f, false, 1, 7);
		Assert.That(decision.Decision, Is.EqualTo(TacticalCoverDecisionKind.Reposition));
		Assert.That(decision.Reason, Is.EqualTo(TacticalCoverReason.CurrentInvalid));
		Assert.That(decision.SelectedCandidateId, Is.EqualTo(7));
	}

	[Test]
	public void DecideFromScores_RespectsSwitchThreshold()
	{
		var solver = new TacticalCoverSolver();
		TacticalCoverDecision small = solver.DecideFromScores(3f, 3.44f, 0.45f, true, 1, 2);
		Assert.That(small.Decision, Is.EqualTo(TacticalCoverDecisionKind.Stay));
		Assert.That(small.Reason, Is.EqualTo(TacticalCoverReason.ImprovementTooSmall));

		TacticalCoverDecision better = solver.DecideFromScores(3f, 3.46f, 0.45f, true, 1, 2);
		Assert.That(better.Decision, Is.EqualTo(TacticalCoverDecisionKind.Reposition));
		Assert.That(better.Reason, Is.EqualTo(TacticalCoverReason.BetterTacticalPosition));
	}

	[Test]
	public void TacticalCover_IsAllowedOnlyForMissionStatesWithoutThreat()
	{
		Assert.That(TacticalCoverSolver.AllowsTactical(UnitAIState.Attack, false), Is.True);
		Assert.That(TacticalCoverSolver.AllowsTactical(UnitAIState.Defense, false), Is.True);
		Assert.That(TacticalCoverSolver.AllowsTactical(UnitAIState.Search, false), Is.False);
		Assert.That(TacticalCoverSolver.AllowsTactical(UnitAIState.Retreat, false), Is.False);
		Assert.That(TacticalCoverSolver.AllowsTactical(UnitAIState.Flee, false), Is.False);
		Assert.That(TacticalCoverSolver.AllowsTactical(UnitAIState.Attack, true), Is.False);
	}

	[Test]
	public void EmergencyScore_UsesItsOwnWeights()
	{
		var situation = new CoverSituation
		{
			UnitPosition = Vector3.zero,
			Stance = CoverStance.Crouch,
			Rank = CoverRankClass.Soldier,
			HasTarget = true,
			TargetPosition = new Vector3(0f, 1.5f, 10f),
			SectorForward = Vector3.forward
		};
		LegacyCoverCandidate candidate = Candidate(1, new Vector3(0f, 0f, 10f), CoverType.Crouch);
		candidate.Normal = Vector3.forward;
		candidate.CrouchProfile = FullProfile();
		candidate.CrouchValid = true;

		CoverEmergencyEvaluation evaluation = CoverEmergencyScoreMath.Evaluate(
			candidate, in situation, new ClearLos(true));
		Assert.That(evaluation.Protection, Is.EqualTo(3.2f).Within(0.0001f));
		Assert.That(evaluation.TravelCost, Is.EqualTo(2f).Within(0.0001f));
		Assert.That(evaluation.TravelMeters, Is.EqualTo(10f).Within(0.0001f));
		Assert.That(evaluation.Score, Is.EqualTo(2.6f).Within(0.0001f));
		Assert.That(evaluation.Acceptable, Is.True);
	}

	[Test]
	public void EmergencyAcceptable_RequiresProtectionFloor()
	{
		CoverSituation situation = Situation(Vector3.zero, CoverStance.Crouch);
		LegacyCoverCandidate candidate = Candidate(1, Vector3.zero, CoverType.Crouch);
		candidate.CrouchProfile = new CoverProtectionProfile
		{
			Head = 0.4f,
			Torso = 0.4f,
			Pelvis = 0.4f,
			Legs = 0.4f
		};
		candidate.CrouchValid = true;

		Assert.That(CoverScoreMath.ProtectionScore(candidate, in situation),
			Is.EqualTo(1.4f).Within(0.0001f));
		Assert.That(CoverEmergencyScoreMath.IsAcceptable(candidate, 99f, in situation), Is.False);
	}

	[Test]
	public void EmergencySolver_StaysWhenCurrentCoverIsSufficient()
	{
		CoverSituation situation = Situation(Vector3.zero, CoverStance.Crouch);
		LegacyCoverCandidate occupying = Candidate(5, Vector3.zero, CoverType.Crouch);
		occupying.CrouchProfile = FullProfile();
		occupying.CrouchValid = true;

		var solver = new EmergencyCoverSolver();
		EmergencyCoverDecision decision = solver.Decide(
			true,
			UnitAIState.Attack,
			in situation,
			new LegacyCoverCandidate[0],
			occupying,
			new ClearLos(true));

		Assert.That(decision.Active, Is.True);
		Assert.That(decision.Result, Is.EqualTo(EmergencyCoverResult.Stay));
		Assert.That(decision.Reason, Is.EqualTo(EmergencyCoverReason.CurrentCoverSufficient));
		Assert.That(decision.HasDestination, Is.False);
		Assert.That(decision.Destination, Is.EqualTo(occupying.Position));
	}

	[Test]
	public void EmergencySolver_NoCandidatesAndNoCover_DisablesOverlay()
	{
		CoverSituation situation = Situation(Vector3.zero, CoverStance.Standing);
		var solver = new EmergencyCoverSolver();
		EmergencyCoverDecision decision = solver.Decide(
			true,
			UnitAIState.Defense,
			in situation,
			new LegacyCoverCandidate[0],
			null,
			new ClearLos(true));

		Assert.That(decision.Active, Is.True);
		Assert.That(decision.Result, Is.EqualTo(EmergencyCoverResult.None));
		Assert.That(decision.Reason, Is.EqualTo(EmergencyCoverReason.NoCandidates));
		Assert.That(decision.HasDestination, Is.False);
	}

	[Test]
	public void EmergencyOverlay_IsForbiddenForRetreatAndFlee()
	{
		Assert.That(EmergencyCoverSolver.AllowsOverlay(UnitAIState.Attack), Is.True);
		Assert.That(EmergencyCoverSolver.AllowsOverlay(UnitAIState.Defense), Is.True);
		Assert.That(EmergencyCoverSolver.AllowsOverlay(UnitAIState.Search), Is.True);
		Assert.That(EmergencyCoverSolver.AllowsOverlay(UnitAIState.Retreat), Is.False);
		Assert.That(EmergencyCoverSolver.AllowsOverlay(UnitAIState.Flee), Is.False);
	}

	[Test]
	public void EmergencySolver_QueriesOnlyWithoutSufficientCover()
	{
		CoverSituation situation = Situation(Vector3.zero, CoverStance.Crouch);
		LegacyCoverCandidate sufficient = Candidate(5, Vector3.zero, CoverType.Crouch);
		sufficient.CrouchProfile = FullProfile();
		sufficient.CrouchValid = true;

		var solver = new EmergencyCoverSolver();
		Assert.That(solver.ShouldQueryCandidates(
				false, UnitAIState.Attack, in situation, null, null, new ClearLos(true)),
			Is.False);
		Assert.That(solver.ShouldQueryCandidates(
				true, UnitAIState.Retreat, in situation, null, null, new ClearLos(true)),
			Is.False);
		Assert.That(solver.ShouldQueryCandidates(
				true, UnitAIState.Attack, in situation, null, null, new ClearLos(true)),
			Is.True);
		Assert.That(solver.ShouldQueryCandidates(
				true, UnitAIState.Attack, in situation, sufficient, null, new ClearLos(true)),
			Is.False);
	}

	private static CoverSituation Situation(Vector3 _unitPosition, CoverStance _stance)
	{
		return new CoverSituation
		{
			UnitPosition = _unitPosition,
			Stance = _stance,
			Rank = CoverRankClass.Soldier,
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

	private static CoverProtectionProfile FullProfile()
	{
		return new CoverProtectionProfile
		{
			Head = 1f,
			Torso = 1f,
			Pelvis = 1f,
			Legs = 1f
		};
	}

	private sealed class ClearLos : ICoverLineOfSightProbe
	{
		private readonly bool m_Clear;

		public ClearLos(bool _clear)
		{
			m_Clear = _clear;
		}

		public bool HasClearLook(Vector3 _from, Vector3 _to)
		{
			return m_Clear;
		}
	}
}
