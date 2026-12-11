using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class AIUnitSearchDecisionTests
{
	private GameObject m_TargetObject;

	[SetUp]
	public void SetUp()
	{
		m_TargetObject = new GameObject("SearchTarget");
	}

	[TearDown]
	public void TearDown()
	{
		if (m_TargetObject != null)
			UnityEngine.Object.DestroyImmediate(m_TargetObject);
	}

	[Test]
	public void Attack_WaitsLostVisibleDwell()
	{
		AIPerceptionFrame frame = FrameWithRememberedHostile();
		Assert.That(
			UnitAISearchDecision.ShouldStartSearch(
				UnitAIState.Attack, in frame, 1.49f, 0f),
			Is.False);
		Assert.That(
			UnitAISearchDecision.ShouldStartSearch(
				UnitAIState.Attack, in frame, 1.50f, 0f),
			Is.True);
	}

	[Test]
	public void Defense_StartsSearchImmediately()
	{
		AIPerceptionFrame frame = FrameWithRememberedHostile();
		Assert.That(
			UnitAISearchDecision.ShouldStartSearch(
				UnitAIState.Defense, in frame, 0.01f, 0f),
			Is.True);
	}

	[Test]
	public void Attack_CombatSoundBypassesDwell()
	{
		AIPerceptionFrame gunshot = FrameWithSound(SoundEventType.Gunshot, true);
		AIPerceptionFrame footsteps = FrameWithSound(SoundEventType.Footstep, true);
		Assert.That(
			UnitAISearchDecision.ShouldStartSearch(UnitAIState.Attack, in gunshot, 0.05f, 0f),
			Is.True);
		Assert.That(
			UnitAISearchDecision.ShouldStartSearch(UnitAIState.Attack, in footsteps, 0.05f, 0f),
			Is.False);
	}

	[Test]
	public void Attack_HostileReportBypassesDwell()
	{
		AIPerceptionFrame hostile = FrameWithReport(PerceivedIdentity.Hostile, 1f);
		AIPerceptionFrame unknown = FrameWithReport(PerceivedIdentity.Unknown, 1f);
		Assert.That(
			UnitAISearchDecision.ShouldStartSearch(UnitAIState.Attack, in hostile, 0.05f, 0f),
			Is.True);
		Assert.That(
			UnitAISearchDecision.ShouldStartSearch(UnitAIState.Attack, in unknown, 0.05f, 0f),
			Is.False);
	}

	[Test]
	public void SearchFinishesWhenHostileVisibleAgain()
	{
		AIPerceptionFrame visible = FrameWithVisibleHostile();
		Assert.That(
			UnitAISearchDecision.ShouldFinishSearchBecauseFound(UnitAIState.Search, in visible),
			Is.True);
		Assert.That(
			UnitAISearchDecision.ShouldFinishSearchBecauseMemoryGone(UnitAIState.Search, in visible),
			Is.False);
	}

	[Test]
	public void SearchFinishesWhenEveryCueIsGone()
	{
		AIPerceptionFrame empty = AIPerceptionFrame.Empty;
		Assert.That(
			UnitAISearchDecision.ShouldFinishSearchBecauseMemoryGone(UnitAIState.Search, in empty),
			Is.True);

		AIPerceptionFrame remembered = FrameWithRememberedHostile();
		Assert.That(
			UnitAISearchDecision.ShouldFinishSearchBecauseMemoryGone(UnitAIState.Search, in remembered),
			Is.False);
	}

	[Test]
	public void SearchArea_PrefersVisualMemory()
	{
		AIPerceptionFrame frame = FrameWithCuePriorityConflict();
		Assert.That(UnitAISearchDecision.TryBuildSearchArea(in frame, 0f, out UnitAISearchArea area), Is.True);
		Assert.That(area.Source, Is.EqualTo(UnitAISearchCue.VisualMemory));
		Assert.That(area.Center, Is.EqualTo(new Vector3(5f, 0f, 4f)));
		Assert.That(area.Radius, Is.EqualTo(UnitAISearchDecision.DefaultAreaRadius));
	}

	[Test]
	public void SearchArea_FallsBackToSoundThenReport()
	{
		AIPerceptionFrame soundFrame = FrameWithSound(SoundEventType.Gunshot, true);
		Assert.That(UnitAISearchDecision.TryBuildSearchArea(in soundFrame, 0f, out UnitAISearchArea sound), Is.True);
		Assert.That(sound.Source, Is.EqualTo(UnitAISearchCue.Sound));

		AIPerceptionFrame reportFrame = FrameWithReport(PerceivedIdentity.Hostile, 1f);
		Assert.That(UnitAISearchDecision.TryBuildSearchArea(in reportFrame, 0f, out UnitAISearchArea report), Is.True);
		Assert.That(report.Source, Is.EqualTo(UnitAISearchCue.AllyReport));
	}

	[Test]
	public void SearchArea_RequiresAnyCue()
	{
		Assert.That(
			UnitAISearchDecision.TryBuildSearchArea(in AIPerceptionFrame.Empty, 0f, out _),
			Is.False);
	}

	[Test]
	public void Planner_ProducesDeterministicBoundedPlan()
	{
		var area = new UnitAISearchArea(
			Vector3.zero, 15f, UnitAISearchCue.VisualMemory, 1f, 0f);
		var results = new List<UnitAISearchCandidate>(8);
		UnitAISearchPlanner.Build(
			in area, Vector3.zero, 0f, UnitAISearchAlwaysReachable.Instance, results);

		Assert.That(results.Count, Is.GreaterThan(0));
		Assert.That(results.Count, Is.LessThanOrEqualTo(UnitAISearchPlanner.MaxSearchCandidates));
		Assert.That(results[0].Position, Is.EqualTo(Vector3.zero));
		Assert.That(results[0].Score, Is.EqualTo(1f).Within(0.0001f));

		for (int i = 0; i < results.Count; i++)
		{
			Assert.That(
				UnitSearchNavigationMath.IsInsideSearchArea(results[i].Position, Vector3.zero, 15f),
				Is.True);
			for (int j = i + 1; j < results.Count; j++)
			{
				Assert.That(
					UnitSearchNavigationMath.PlanarDistance(
						results[i].Position, results[j].Position),
					Is.GreaterThan(UnitAISearchPlanner.DuplicateRadius));
			}
		}
	}

	[Test]
	public void Planner_HonoursReachabilityFailure()
	{
		var area = new UnitAISearchArea(
			Vector3.zero, 15f, UnitAISearchCue.VisualMemory, 1f, 0f);
		var results = new List<UnitAISearchCandidate>(8);
		UnitAISearchPlanner.Build(
			in area, Vector3.zero, 0f, new NeverReachable(), results);
		Assert.That(results.Count, Is.EqualTo(0));
	}

	[Test]
	public void Freshness_FadesOverHorizon()
	{
		Assert.That(UnitAISearchPlanner.Freshness(0f, 0f), Is.EqualTo(1f));
		Assert.That(UnitAISearchPlanner.Freshness(0f, 15f), Is.EqualTo(0.5f).Within(0.0001f));
		Assert.That(UnitAISearchPlanner.Freshness(0f, 30f), Is.EqualTo(0f));
		Assert.That(UnitAISearchPlanner.Freshness(0f, 45f), Is.EqualTo(0f));
		Assert.That(UnitAISearchPlanner.Freshness(10f, 5f), Is.EqualTo(1f));
	}

	[Test]
	public void Session_AdvancesThroughCandidatesAndKeepsFirstCompletion()
	{
		var session = new UnitAISearchSession();
		var area = new UnitAISearchArea(
			Vector3.zero, 15f, UnitAISearchCue.VisualMemory, 1f, 0f);
		session.Reset(in area);
		Assert.That(session.HasCandidates, Is.False);
		Assert.That(session.Completion, Is.EqualTo(UnitAISearchCompletionReason.None));

		session.CandidateBuffer.Add(new UnitAISearchCandidate(new Vector3(0f, 0f, 0f), 1f));
		session.CandidateBuffer.Add(new UnitAISearchCandidate(new Vector3(2f, 0f, 0f), 0.8f));
		session.CandidateBuffer.Add(new UnitAISearchCandidate(new Vector3(4f, 0f, 0f), 0.6f));
		session.BindBuiltPlan();
		Assert.That(session.Remaining, Is.EqualTo(2));
		Assert.That(session.TryAdvance(), Is.True);
		Assert.That(session.TryAdvance(), Is.True);
		Assert.That(session.TryAdvance(), Is.False);
		Assert.That(session.Remaining, Is.EqualTo(0));

		session.SetCompletion(UnitAISearchCompletionReason.Found);
		session.SetCompletion(UnitAISearchCompletionReason.Exhausted);
		Assert.That(session.Completion, Is.EqualTo(UnitAISearchCompletionReason.Found));
	}

	[Test]
	public void Session_EmptyPlanFallsBackToAreaCenter()
	{
		var session = new UnitAISearchSession();
		var area = new UnitAISearchArea(
			new Vector3(3f, 0f, 4f), 15f, UnitAISearchCue.Sound, 0.5f, 0f);
		session.Reset(in area);
		session.BindBuiltPlan();
		Assert.That(session.HasCandidates, Is.True);
		Assert.That(session.CurrentPosition, Is.EqualTo(new Vector3(3f, 0f, 4f)));
		Assert.That(session.CurrentScore, Is.EqualTo(0f));
	}

	private PerceivedContact RememberedHostileContact()
	{
		return new PerceivedContact
		{
			Target = m_TargetObject.transform,
			State = DetectionState.Detected,
			ObservationState = ObservationState.RecentlyLost,
			Relationship = PerceivedRelationship.Hostile,
			Identity = PerceivedIdentity.Unknown,
			LastSeenConfidence = 1f,
			LastSeenPosition = new Vector3(5f, 0f, 4f),
			LastKnownPosition = new Vector3(5f, 0f, 4f),
			LastSeenTime = 0f
		};
	}

	private AIPerceptionFrame FrameWithRememberedHostile()
	{
		AIContactKnowledge knowledge = AIContactKnowledge.From(RememberedHostileContact());
		return Frame(new[] { knowledge });
	}

	private AIPerceptionFrame FrameWithVisibleHostile()
	{
		var contact = new PerceivedContact
		{
			Target = m_TargetObject.transform,
			State = DetectionState.Detected,
			ObservationState = ObservationState.Observed,
			Relationship = PerceivedRelationship.Hostile,
			LastSeenConfidence = 1f
		};
		return Frame(new[] { AIContactKnowledge.From(contact) });
	}

	private AIPerceptionFrame FrameWithSound(SoundEventType _type, bool _hostile)
	{
		var sound = new AISoundContact(
			m_TargetObject.transform,
			new Vector3(6f, 0f, 0f),
			_type,
			1f,
			0f,
			0f,
			_hostile);
		return Frame(Array.Empty<AIContactKnowledge>(), new[] { sound });
	}

	private AIPerceptionFrame FrameWithReport(PerceivedIdentity _identity, float _confidence)
	{
		var report = new AIReportContact(
			null,
			m_TargetObject.transform,
			new Vector3(7f, 0f, 1f),
			_identity,
			_confidence,
			0f,
			0f);
		return Frame(
			Array.Empty<AIContactKnowledge>(),
			Array.Empty<AISoundContact>(),
			new[] { report });
	}

	private AIPerceptionFrame FrameWithCuePriorityConflict()
	{
		AIContactKnowledge memory = AIContactKnowledge.From(RememberedHostileContact());
		var sound = new AISoundContact(
			m_TargetObject.transform,
			new Vector3(9f, 0f, 9f),
			SoundEventType.Gunshot,
			1f,
			0f,
			0f,
			true);
		var report = new AIReportContact(
			null,
			m_TargetObject.transform,
			new Vector3(2f, 0f, 8f),
			PerceivedIdentity.Hostile,
			1f,
			0f,
			0f);
		return Frame(new[] { memory }, new[] { sound }, new[] { report });
	}

	private static AIPerceptionFrame Frame(
		AIContactKnowledge[] _contacts,
		AISoundContact[] _sounds = null,
		AIReportContact[] _reports = null)
	{
		return new AIPerceptionFrame(
			_contacts ?? Array.Empty<AIContactKnowledge>(),
			Array.Empty<AIContactKnowledge>(),
			_contacts ?? Array.Empty<AIContactKnowledge>(),
			Array.Empty<AIContactKnowledge>(),
			Array.Empty<AIContactKnowledge>(),
			_contacts ?? Array.Empty<AIContactKnowledge>(),
			ThreatLevel.High,
			_sounds ?? Array.Empty<AISoundContact>(),
			_reports ?? Array.Empty<AIReportContact>());
	}

	private sealed class NeverReachable : ISearchReachability
	{
		public bool TryAccept(Vector3 _from, Vector3 _candidate, out Vector3 _sampled)
		{
			_sampled = _candidate;
			return false;
		}
	}
}
