using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Phase 1 target gate: a first partial silhouette is visible but not targetable
/// until detection completes (or the contact is already known).
/// </summary>
public sealed class TargetDetectionGateTests
{
	private GameObject m_Target;

	[SetUp]
	public void SetUp()
	{
		m_Target = new GameObject("GateTarget");
	}

	[TearDown]
	public void TearDown()
	{
		if (m_Target != null)
			Object.DestroyImmediate(m_Target);
	}

	[Test]
	public void FirstVisibleSnapshot_IsNotTargetableUntilDetected()
	{
		var contact = new PerceivedContact
		{
			Target = m_Target.transform,
			State = DetectionState.Undetected,
			ObservationState = ObservationState.Observed,
			LastSeenConfidence = 1f,
			LastObservation = new VisionObservation { Target = m_Target.transform, IsVisible = true, HasAimPoint = true }
		};

		ContactSelectionPolicy policy = ContactSelectionPolicy.CreateDefault();
		bool eligible = ContactSelectionEligibility.Evaluate(
			contact, true, policy, out ContactSelectionRejectReason reason, contact.CanTarget);

		Assert.That(eligible, Is.False);
		Assert.That(reason, Is.EqualTo(ContactSelectionRejectReason.NotDetected));
	}

	[Test]
	public void DetectedContact_IsTargetable()
	{
		var contact = new PerceivedContact
		{
			Target = m_Target.transform,
			State = DetectionState.Detected,
			ObservationState = ObservationState.Observed,
			LastSeenConfidence = 1f
		};

		ContactSelectionPolicy policy = ContactSelectionPolicy.CreateDefault();
		bool eligible = ContactSelectionEligibility.Evaluate(
			contact, true, policy, out ContactSelectionRejectReason reason, contact.CanTarget);

		Assert.That(eligible, Is.True);
		Assert.That(reason, Is.EqualTo(ContactSelectionRejectReason.None));
	}

	[Test]
	public void KnownSoundContact_IsTargetableBeforeVisualDetection()
	{
		var contact = new PerceivedContact
		{
			Target = m_Target.transform,
			State = DetectionState.Undetected,
			ObservationState = ObservationState.Observed,
			LastSeenConfidence = 1f,
			SoundConfidence = 0.5f
		};

		ContactSelectionPolicy policy = ContactSelectionPolicy.CreateDefault();
		bool eligible = ContactSelectionEligibility.Evaluate(
			contact, true, policy, out ContactSelectionRejectReason reason, contact.CanTarget);

		Assert.That(eligible, Is.True);
		Assert.That(reason, Is.EqualTo(ContactSelectionRejectReason.None));
	}
}
