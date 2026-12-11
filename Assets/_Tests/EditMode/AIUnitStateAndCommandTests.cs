using NUnit.Framework;
using UnityEngine;

public sealed class AIUnitStateAndCommandTests
{
	[Test]
	public void SameState_IsAlwaysAllowed()
	{
		foreach (UnitAIState state in System.Enum.GetValues(typeof(UnitAIState)))
			Assert.That(UnitAITransitionTable.CanTransition(state, state), Is.True, state.ToString());
	}

	[Test]
	public void Idle_CanEnterMissionSearchOrFlee_ButNotRetreat()
	{
		Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Idle, UnitAIState.Defense), Is.True);
		Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Idle, UnitAIState.Attack), Is.True);
		Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Idle, UnitAIState.Search), Is.True);
		Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Idle, UnitAIState.Flee), Is.True);
		Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Idle, UnitAIState.Retreat), Is.False);
	}

	[Test]
	public void DefenseAndAttack_AllowAllStates()
	{
		foreach (UnitAIState to in System.Enum.GetValues(typeof(UnitAIState)))
		{
			Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Defense, to), Is.True, "Defense->" + to);
			Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Attack, to), Is.True, "Attack->" + to);
		}
	}

	[Test]
	public void Search_AllowsAllStates()
	{
		foreach (UnitAIState to in System.Enum.GetValues(typeof(UnitAIState)))
			Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Search, to), Is.True, "Search->" + to);
	}

	[Test]
	public void Retreat_AllowsOnlyDefenseIdleFlee()
	{
		Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Retreat, UnitAIState.Defense), Is.True);
		Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Retreat, UnitAIState.Idle), Is.True);
		Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Retreat, UnitAIState.Flee), Is.True);
		Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Retreat, UnitAIState.Attack), Is.False);
		Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Retreat, UnitAIState.Search), Is.False);
	}

	[Test]
	public void Flee_AllowsOnlyIdle()
	{
		Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Flee, UnitAIState.Idle), Is.True);
		Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Flee, UnitAIState.Defense), Is.False);
		Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Flee, UnitAIState.Attack), Is.False);
		Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Flee, UnitAIState.Search), Is.False);
		Assert.That(UnitAITransitionTable.CanTransition(UnitAIState.Flee, UnitAIState.Retreat), Is.False);
	}

	[Test]
	public void StateContext_ClampsAreaRadius()
	{
		UnitAIStateContext defense = UnitAIStateContext.ForDefense(
			Vector3.zero, Vector3.one, -5f, Vector3.forward);
		UnitAIStateContext search = UnitAIStateContext.ForSearch(
			Vector3.zero, Vector3.one, -3f);
		Assert.That(defense.AreaRadius, Is.EqualTo(0f));
		Assert.That(search.AreaRadius, Is.EqualTo(0f));
	}

	[Test]
	public void StateContext_FleeDestinationIsOptional()
	{
		UnitAIStateContext withoutDestination = UnitAIStateContext.ForFlee(Vector3.right);
		UnitAIStateContext withDestination = UnitAIStateContext.ForFlee(Vector3.right, Vector3.forward);
		Assert.That(withoutDestination.HasDestination, Is.False);
		Assert.That(withDestination.HasDestination, Is.True);
	}

	[Test]
	public void BandOf_MapsEveryState()
	{
		Assert.That(UnitAICommandPriority.BandOf(UnitAIState.Idle), Is.EqualTo(UnitAIPriorityBand.Routine));
		Assert.That(UnitAICommandPriority.BandOf(UnitAIState.Search), Is.EqualTo(UnitAIPriorityBand.Tactical));
		Assert.That(UnitAICommandPriority.BandOf(UnitAIState.Attack), Is.EqualTo(UnitAIPriorityBand.Mission));
		Assert.That(UnitAICommandPriority.BandOf(UnitAIState.Defense), Is.EqualTo(UnitAIPriorityBand.Mission));
		Assert.That(UnitAICommandPriority.BandOf(UnitAIState.Retreat), Is.EqualTo(UnitAIPriorityBand.High));
		Assert.That(UnitAICommandPriority.BandOf(UnitAIState.Flee), Is.EqualTo(UnitAIPriorityBand.Emergency));
	}

	[Test]
	public void SameStateCommand_ReplacesContextBeforeCancel()
	{
		UnitAIPriorityEvaluation result = UnitAICommandPriority.EvaluateCommand(
			UnitAIState.Attack, UnitAIState.Attack, true);
		Assert.That(result.Decision, Is.EqualTo(UnitAIPriorityDecision.ReplaceContext));
		Assert.That(result.Reason, Is.EqualTo(UnitAIPriorityReason.SameStateReplace));
	}

	[Test]
	public void CancelFromSearch_ResumesReturnState()
	{
		UnitAIPriorityEvaluation result = UnitAICommandPriority.EvaluateCommand(
			UnitAIState.Search, UnitAIState.Idle, true);
		Assert.That(result.Decision, Is.EqualTo(UnitAIPriorityDecision.Resume));
		Assert.That(result.Reason, Is.EqualTo(UnitAIPriorityReason.ResumeReturnState));
		Assert.That(
			UnitAICommandPriority.Predict(UnitAIState.Search, true, UnitAIState.Idle, true, false, UnitAIState.Idle),
			Is.EqualTo(UnitAIState.Idle));
	}

	[Test]
	public void CancelOutsideSearch_InterruptsEvenIntoLowerBand()
	{
		UnitAIPriorityEvaluation result = UnitAICommandPriority.EvaluateCommand(
			UnitAIState.Attack, UnitAIState.Idle, true);
		Assert.That(result.Decision, Is.EqualTo(UnitAIPriorityDecision.Interrupt));
		Assert.That(result.Reason, Is.EqualTo(UnitAIPriorityReason.PlayerCancel));
	}

	[Test]
	public void SearchOverlay_IsAcceptedOnAttackAndDefense()
	{
		UnitAIPriorityEvaluation attack = UnitAICommandPriority.EvaluateCommand(
			UnitAIState.Attack, UnitAIState.Search, false);
		UnitAIPriorityEvaluation defense = UnitAICommandPriority.EvaluateCommand(
			UnitAIState.Defense, UnitAIState.Search, false);
		Assert.That(attack.Decision, Is.EqualTo(UnitAIPriorityDecision.Accept));
		Assert.That(attack.Reason, Is.EqualTo(UnitAIPriorityReason.OverlaySearch));
		Assert.That(defense.Decision, Is.EqualTo(UnitAIPriorityDecision.Accept));
		Assert.That(defense.Reason, Is.EqualTo(UnitAIPriorityReason.OverlaySearch));
	}

	[Test]
	public void Bands_DecideInterruptAcceptAndReject()
	{
		UnitAIPriorityEvaluation higher = UnitAICommandPriority.EvaluateCommand(
			UnitAIState.Defense, UnitAIState.Retreat, false);
		Assert.That(higher.Decision, Is.EqualTo(UnitAIPriorityDecision.Interrupt));
		Assert.That(higher.Reason, Is.EqualTo(UnitAIPriorityReason.HigherPriority));

		UnitAIPriorityEvaluation same = UnitAICommandPriority.EvaluateCommand(
			UnitAIState.Attack, UnitAIState.Defense, false);
		Assert.That(same.Decision, Is.EqualTo(UnitAIPriorityDecision.Accept));
		Assert.That(same.Reason, Is.EqualTo(UnitAIPriorityReason.ReplaceMission));

		UnitAIPriorityEvaluation lower = UnitAICommandPriority.EvaluateCommand(
			UnitAIState.Retreat, UnitAIState.Attack, false);
		Assert.That(lower.Decision, Is.EqualTo(UnitAIPriorityDecision.Reject));
		Assert.That(lower.Reason, Is.EqualTo(UnitAIPriorityReason.LowerPriority));
	}

	[Test]
	public void ImmediateThreat_HoldsCurrentState()
	{
		UnitAIPriorityEvaluation result = UnitAICommandPriority.EvaluateImmediateThreat(UnitAIState.Flee);
		Assert.That(result.Decision, Is.EqualTo(UnitAIPriorityDecision.HoldState));
		Assert.That(result.Reason, Is.EqualTo(UnitAIPriorityReason.EmergencyLocal));
		Assert.That(result.IncomingState, Is.EqualTo(UnitAIState.Flee));
		Assert.That(result.IncomingBand, Is.EqualTo(UnitAIPriorityBand.Emergency));
	}

	[Test]
	public void InternalSearchCompletion_IsAccepted()
	{
		UnitAIPriorityEvaluation result = UnitAICommandPriority.EvaluateInternal(
			UnitAIState.Search, UnitAIState.Attack);
		Assert.That(result.Kind, Is.EqualTo(UnitAIPriorityKind.StateCompletion));
		Assert.That(result.Decision, Is.EqualTo(UnitAIPriorityDecision.Accept));
		Assert.That(result.Reason, Is.EqualTo(UnitAIPriorityReason.StateCompletion));
	}

	[Test]
	public void IllegalTransition_IsRejected()
	{
		UnitAIPriorityEvaluation result = UnitAICommandPriority.Illegal(
			UnitAIState.Attack, UnitAIState.Attack);
		Assert.That(result.IsReject, Is.True);
		Assert.That(result.Reason, Is.EqualTo(UnitAIPriorityReason.IllegalTransition));
	}

	[Test]
	public void Predict_KeepsStateWhenNoCommandOrCommandRejected()
	{
		Assert.That(
			UnitAICommandPriority.Predict(UnitAIState.Attack, false, UnitAIState.Idle, false, true, UnitAIState.Idle),
			Is.EqualTo(UnitAIState.Attack));
		Assert.That(
			UnitAICommandPriority.Predict(UnitAIState.Retreat, true, UnitAIState.Attack, false, false, UnitAIState.Idle),
			Is.EqualTo(UnitAIState.Retreat));
	}
}
