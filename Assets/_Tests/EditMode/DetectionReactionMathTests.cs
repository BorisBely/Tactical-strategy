using NUnit.Framework;
using UnityEngine;

public sealed class DetectionReactionMathTests
{
	private const float c_Epsilon = 0.0005f;

	[Test]
	public void HighQuality_NewContact_UsesShortRecognitionTime()
	{
		Assert.That(DetectionReactionMath.ResolveAcquireSeconds(0.70f, 1f),
			Is.EqualTo(0.18f).Within(c_Epsilon));
		Assert.That(DetectionReactionMath.ResolveAcquireSeconds(1f, 1f),
			Is.EqualTo(0.18f).Within(c_Epsilon));
		Assert.That(DetectionReactionMath.IntegrateProgress(0f, 1f, 0f, 1f),
			Is.EqualTo(0f).Within(c_Epsilon));
		Assert.That(DetectionReactionMath.IntegrateProgress(0f, 1f, 0.18f, 1f),
			Is.EqualTo(1f).Within(c_Epsilon));
	}

	[Test]
	public void QualityBands_UseConfiguredAcquireTime()
	{
		Assert.That(DetectionReactionMath.ResolveAcquireSeconds(0.55f, 1f),
			Is.EqualTo(0.32f).Within(c_Epsilon));
		Assert.That(DetectionReactionMath.ResolveAcquireSeconds(0.40f, 1f),
			Is.EqualTo(0.60f).Within(c_Epsilon));
		Assert.That(DetectionReactionMath.ResolveAcquireSeconds(0.30f, 1f),
			Is.EqualTo(1.00f).Within(c_Epsilon));
		Assert.That(DetectionReactionMath.ResolveAcquireSeconds(0.275f, 1f),
			Is.EqualTo(1.20f).Within(c_Epsilon));
	}

	[Test]
	public void Acquire_CompletesOnlyAfterAccumulatedEvidenceTime()
	{
		float progress = 0f;
		for (int i = 0; i < 8; i++)
			progress = DetectionReactionMath.IntegrateProgress(progress, 0.5f, 0.05f, 1f);
		Assert.That(progress, Is.LessThan(1f));

		progress = DetectionReactionMath.IntegrateProgress(progress, 0.5f, 0.05f, 1f);
		Assert.That(progress, Is.EqualTo(1f).Within(c_Epsilon));
	}

	[Test]
	public void LostObservation_DoesNotAccumulateInvisibleTime()
	{
		float progress = DetectionReactionMath.IntegrateProgress(0.5f, 0f, 0.1f, 1f);
		Assert.That(progress, Is.LessThan(0.5f));
	}

	[Test]
	public void QualityAtOrBelowAcquireThreshold_DoesNotGrow()
	{
		float atThreshold = DetectionReactionMath.IntegrateProgress(0.2f, 0.25f, 1f, 1f);
		Assert.That(atThreshold, Is.EqualTo(0.2f).Within(c_Epsilon));

		float below = DetectionReactionMath.IntegrateProgress(0.2f, 0.20f, 1f, 1f);
		Assert.That(below, Is.LessThan(0.2f));
	}

	[Test]
	public void Attention_SpeedsAcquireButCannotBypassQualityGate()
	{
		float normal = DetectionReactionMath.ResolveAcquireSeconds(0.5f, 1f);
		float focused = DetectionReactionMath.ResolveAcquireSeconds(0.5f, 2f);
		Assert.That(focused, Is.LessThan(normal));
		Assert.That(DetectionReactionMath.ResolveAcquireSeconds(1f, 2.5f),
			Is.EqualTo(DetectionReactionMath.MinReactionSeconds).Within(c_Epsilon));
		Assert.That(DetectionReactionMath.ResolveAcquireSeconds(0.25f, 3f), Is.LessThan(0f));

		float progress = DetectionReactionMath.IntegrateProgress(0f, 0.25f, 1f, 3f);
		Assert.That(progress, Is.EqualTo(0f));
	}

	[Test]
	public void KnownTarget_ReacquiresImmediately()
	{
		var root = new GameObject("ReacquireRoot");
		Transform target = new GameObject("ReacquireTarget").transform;
		try
		{
			var sim = new PerceivedContactLifecycleSimulator(recentlyLostDurationSeconds: 1f);
			float now = 0f;
			sim.ApplyEvidence(target, 0.5f, Vector3.one, now);
			for (int i = 0; i < 10 && (!sim.TryGet(target, out PerceivedContact c) || c.State != DetectionState.Detected); i++)
			{
				now += 0.05f;
				sim.Advance(0.05f, now);
			}

			Assert.That(sim.TryGet(target, out PerceivedContact detected), Is.True);
			Assert.That(detected.HasDetectionHistory, Is.True);

			sim.SoftLose(target, now);
			now += 2f;
			sim.Advance(2f, now);
			Assert.That(sim.TryGet(target, out PerceivedContact lost), Is.True);
			Assert.That(lost.ObservationState, Is.EqualTo(ObservationState.Lost));

			sim.ApplyEvidence(target, 0.5f, Vector3.one, now);
			Assert.That(sim.TryGet(target, out PerceivedContact again), Is.True);
			Assert.That(ReferenceEquals(again, detected), Is.True);
			Assert.That(again.State, Is.EqualTo(DetectionState.Detected));
			Assert.That(again.DetectionProgress, Is.EqualTo(1f));
		}
		finally
		{
			Object.DestroyImmediate(target.gameObject);
			Object.DestroyImmediate(root);
		}
	}

	[Test]
	public void KnownTarget_ReacquireRestoresDetectedForVisibleNow()
	{
		var root = new GameObject("ReacquireNowRoot");
		Transform target = new GameObject("ReacquireNowTarget").transform;
		try
		{
			var sim = new PerceivedContactLifecycleSimulator(recentlyLostDurationSeconds: 0.5f);
			float now = 0f;
			sim.ApplyEvidence(target, 1f, Vector3.one, now);
			now += 0.2f;
			sim.Advance(0.2f, now);
			Assert.That(sim.TryGet(target, out PerceivedContact contact), Is.True);

			sim.SoftLose(target, now);
			now += 1f;
			sim.Advance(1f, now);
			sim.ApplyEvidence(target, 0.5f, Vector3.one, now);

			Assert.That(AIPerceptionSemantics.IsVisibleNow(contact), Is.True);
		}
		finally
		{
			Object.DestroyImmediate(target.gameObject);
			Object.DestroyImmediate(root);
		}
	}

	[Test]
	public void FriendlyCue_IsProtectiveBeforeDetection()
	{
		var target = new GameObject("FriendlyCueTarget").transform;
		try
		{
			var sim = new PerceivedContactLifecycleSimulator();
			sim.SetAffiliationCue(target, ObservableAffiliation.Friendly);
			sim.ApplyEvidence(target, 0.30f, Vector3.one, 0f);

			Assert.That(sim.TryGet(target, out PerceivedContact c), Is.True);
			Assert.That(c.State, Is.Not.EqualTo(DetectionState.Detected));
			Assert.That(c.Relationship, Is.EqualTo(PerceivedRelationship.Friendly));
		}
		finally
		{
			Object.DestroyImmediate(target.gameObject);
		}
	}

	[Test]
	public void UnknownCue_DoesNotBecomeHostile()
	{
		var target = new GameObject("UnknownCueTarget").transform;
		try
		{
			var sim = new PerceivedContactLifecycleSimulator();
			sim.ApplyEvidence(target, 1f, Vector3.one, 0f);
			sim.Advance(0.2f, 0.2f);

			Assert.That(sim.TryGet(target, out PerceivedContact c), Is.True);
			Assert.That(c.State, Is.EqualTo(DetectionState.Detected));
			Assert.That(c.Relationship, Is.EqualTo(PerceivedRelationship.Unknown));
		}
		finally
		{
			Object.DestroyImmediate(target.gameObject);
		}
	}

	[Test]
	public void DetectedHostileCue_SetsRelationshipWithoutIdentityWait()
	{
		var target = new GameObject("HostileCueTarget").transform;
		try
		{
			var sim = new PerceivedContactLifecycleSimulator();
			sim.SetAffiliationCue(target, ObservableAffiliation.Hostile);
			sim.ApplyEvidence(target, 1f, Vector3.one, 0f);
			sim.Advance(0.2f, 0.2f);

			Assert.That(sim.TryGet(target, out PerceivedContact c), Is.True);
			Assert.That(c.Relationship, Is.EqualTo(PerceivedRelationship.Hostile));
			Assert.That(c.Identity, Is.EqualTo(PerceivedIdentity.Unknown));
			Assert.That(c.IdentityConfidence, Is.LessThan(0.5f),
				"combat relationship must not wait for identity commit");
		}
		finally
		{
			Object.DestroyImmediate(target.gameObject);
		}
	}

	[Test]
	public void ConflictingCue_ResetsProvisionalKnowledge()
	{
		var target = new GameObject("ConflictCueTarget").transform;
		try
		{
			var sim = new PerceivedContactLifecycleSimulator();
			sim.SetAffiliationCue(target, ObservableAffiliation.Hostile);
			sim.ApplyEvidence(target, 1f, Vector3.one, 0f);
			sim.Advance(0.2f, 0.2f);
			float now = 0f;
			for (int i = 0; i < 20; i++)
				sim.Advance(0.2f, now += 0.2f);

			Assert.That(sim.TryGet(target, out PerceivedContact committed), Is.True);
			Assert.That(committed.Identity, Is.EqualTo(PerceivedIdentity.Hostile));

			sim.SetAffiliationCue(target, ObservableAffiliation.Friendly);
			sim.ApplyEvidence(target, 1f, Vector3.one, now);
			Assert.That(committed.Identity, Is.EqualTo(PerceivedIdentity.Unknown));
			Assert.That(committed.Relationship, Is.EqualTo(PerceivedRelationship.Friendly));
		}
		finally
		{
			Object.DestroyImmediate(target.gameObject);
		}
	}

	[Test]
	public void LossThresholdAndHysteresis_ArePreserved()
	{
		float held = DetectionReactionMath.IntegrateProgress(0.5f, 0.22f, 1f, 1f);
		Assert.That(held, Is.EqualTo(0.5f).Within(c_Epsilon));

		float decaying = DetectionReactionMath.IntegrateProgress(0.5f, 0.19f, 1f, 1f);
		Assert.That(decaying, Is.LessThan(0.5f));

		float growing = DetectionReactionMath.IntegrateProgress(0.5f, 0.30f, 0.05f, 1f);
		Assert.That(growing, Is.GreaterThan(0.5f));
	}

	[Test]
	public void SameInputs_ProduceSameResultWithoutRandom()
	{
		float a = DetectionReactionMath.IntegrateProgress(0.1f, 0.47f, 0.13f, 1.2f);
		float b = DetectionReactionMath.IntegrateProgress(0.1f, 0.47f, 0.13f, 1.2f);
		Assert.That(a, Is.EqualTo(b));
	}

	[Test]
	public void ZeroOrNegativeDt_DoesNotChangeProgress()
	{
		Assert.That(DetectionReactionMath.IntegrateProgress(0.4f, 0.9f, 0f, 1f),
			Is.EqualTo(0.4f).Within(c_Epsilon));
		Assert.That(DetectionReactionMath.IntegrateProgress(0.4f, 0.9f, -1f, 1f),
			Is.EqualTo(0.4f).Within(c_Epsilon));
	}

	[Test]
	public void LargeFrameDt_IsClampedAndDoesNotCorruptState()
	{
		float huge = DetectionReactionMath.IntegrateProgress(0.1f, 0.5f, 100f, 1f);
		float clamped = DetectionReactionMath.IntegrateProgress(0.1f, 0.5f, 0.5f, 1f);
		Assert.That(huge, Is.EqualTo(clamped).Within(c_Epsilon));
		Assert.That(huge, Is.InRange(0f, 1f));
	}
}
