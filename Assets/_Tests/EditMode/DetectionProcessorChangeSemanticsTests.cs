using NUnit.Framework;
using UnityEngine;

public sealed class DetectionProcessorChangeSemanticsTests
{
	private GameObject m_Observer;
	private GameObject m_Target;
	private DetectionProcessor m_Detection;

	[SetUp]
	public void SetUp()
	{
		m_Observer = new GameObject("Detection observer");
		m_Observer.AddComponent<UnitPerception>();
		m_Detection = m_Observer.AddComponent<DetectionProcessor>();
		m_Detection.SetSimulatedTime(0f);
		m_Target = new GameObject("Detection target");
	}

	[TearDown]
	public void TearDown()
	{
		if (m_Observer != null)
			Object.DestroyImmediate(m_Observer);
		if (m_Target != null)
			Object.DestroyImmediate(m_Target);
	}

	[Test]
	public void SoundConfidenceDecay_DoesNotRaiseContactsChanged_UntilEvidenceExpires()
	{
		int contactsChangedCount = 0;
		m_Detection.ContactsChanged += () => contactsChangedCount++;
		int revisionBeforeSound = m_Detection.PerceptionRevision;
		m_Detection.ApplySyntheticSound(m_Target.transform, Vector3.forward, 1f);
		Assert.That(m_Detection.PerceptionRevision, Is.EqualTo(revisionBeforeSound),
			"Sound event must be coalesced instead of bumping the revision immediately.");
		Assert.That(contactsChangedCount, Is.EqualTo(0),
			"Sound event must not raise ContactsChanged before the maintenance tick.");

		m_Detection.Advance(0f, 0f);
		int revision = m_Detection.PerceptionRevision;
		Assert.That(revision, Is.EqualTo(revisionBeforeSound + 1),
			"Sound-only contact change must be dispatched once by the maintenance tick.");
		Assert.That(contactsChangedCount, Is.EqualTo(1));
		Assert.That(m_Detection.TryGetContact(m_Target.transform, out PerceivedContact contact), Is.True);
		float initialConfidence = contact.SoundConfidence;

		m_Detection.Advance(0.25f, 0.25f);

		Assert.That(contact.SoundConfidence, Is.LessThan(initialConfidence));
		Assert.That(contact.HasSoundEvidence, Is.True);
		Assert.That(m_Detection.PerceptionRevision, Is.EqualTo(revision));
		Assert.That(contactsChangedCount, Is.EqualTo(1));

		m_Detection.Advance(2.75f, 3f);

		Assert.That(contact.HasSoundEvidence, Is.False);
		Assert.That(m_Detection.PerceptionRevision, Is.EqualTo(revision + 1));
		Assert.That(contactsChangedCount, Is.EqualTo(2));
	}

	[Test]
	public void SharedConfidenceDecay_DoesNotRaiseContactsChanged_UntilEvidenceExpires()
	{
		m_Detection.ApplySyntheticShared(m_Target.transform, Vector3.forward, 1f);
		int revision = m_Detection.PerceptionRevision;
		Assert.That(m_Detection.TryGetContact(m_Target.transform, out PerceivedContact contact), Is.True);
		float initialConfidence = contact.SharedConfidence;

		m_Detection.Advance(0.25f, 0.25f);

		Assert.That(contact.SharedConfidence, Is.LessThan(initialConfidence));
		Assert.That(contact.HasSharedEvidence, Is.True);
		Assert.That(m_Detection.PerceptionRevision, Is.EqualTo(revision));

		m_Detection.Advance(7.75f, 8f);

		Assert.That(contact.HasSharedEvidence, Is.False);
		Assert.That(m_Detection.PerceptionRevision, Is.EqualTo(revision + 1));
	}

	[Test]
	public void AcquiringObservedContactCache_TracksObservationStartAndLoss()
	{
		Assert.That(m_Detection.HasAcquiringObservedContact, Is.False);

		m_Detection.ApplySyntheticObservation(m_Target.transform, 10f, 0f, 1f, Vector3.forward);

		Assert.That(m_Detection.TryGetContact(m_Target.transform, out PerceivedContact contact), Is.True);
		Assert.That(contact.State, Is.EqualTo(DetectionState.Detecting));
		Assert.That(m_Detection.HasAcquiringObservedContact, Is.True);

		m_Detection.ApplyEmptyObservationFrame();

		Assert.That(m_Detection.HasAcquiringObservedContact, Is.False);
	}
}
