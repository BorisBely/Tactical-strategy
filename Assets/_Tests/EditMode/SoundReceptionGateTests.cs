using NUnit.Framework;
using UnityEngine;

public sealed class SoundReceptionGateTests
{
	private GameObject m_Source;

	[SetUp]
	public void SetUp()
	{
		m_Source = new GameObject("SoundReceptionGateSource");
	}

	[TearDown]
	public void TearDown()
	{
		if (m_Source != null)
			Object.DestroyImmediate(m_Source);
	}

	[Test]
	public void FirstGunshotFromNewSource_IsImmediate()
	{
		var gate = new SoundReceptionGate();
		Assert.That(
			gate.Accept(m_Source.transform, SoundEventType.Gunshot, Vector3.zero, 0.5f, false, 0f),
			Is.True);
	}

	[Test]
	public void CalmRepeat_WaitsForHalfSecond()
	{
		var gate = new SoundReceptionGate();
		Assert.That(gate.Accept(m_Source.transform, SoundEventType.Gunshot, Vector3.zero, 0.5f, false, 0f), Is.True);
		Assert.That(gate.Accept(m_Source.transform, SoundEventType.Gunshot, Vector3.zero, 0.5f, false, 0.49f), Is.False);
		Assert.That(gate.Accept(m_Source.transform, SoundEventType.Gunshot, Vector3.zero, 0.5f, false, 0.5f), Is.True);
	}

	[Test]
	public void CombatRepeat_WaitsForOneSecond()
	{
		var gate = new SoundReceptionGate();
		Assert.That(gate.Accept(m_Source.transform, SoundEventType.Gunshot, Vector3.zero, 0.5f, true, 0f), Is.True);
		Assert.That(gate.Accept(m_Source.transform, SoundEventType.Gunshot, Vector3.zero, 0.5f, true, 0.99f), Is.False);
		Assert.That(gate.Accept(m_Source.transform, SoundEventType.Gunshot, Vector3.zero, 0.5f, true, 1f), Is.True);
	}

	[Test]
	public void SignificantShift_BypassesCadenceAfterHardFloor()
	{
		var gate = new SoundReceptionGate();
		Assert.That(gate.Accept(m_Source.transform, SoundEventType.Gunshot, Vector3.zero, 0.5f, true, 0f), Is.True);
		Assert.That(
			gate.Accept(m_Source.transform, SoundEventType.Gunshot, new Vector3(21f, 0f, 0f), 0.5f, true, 0.09f),
			Is.False);
		Assert.That(
			gate.Accept(m_Source.transform, SoundEventType.Gunshot, new Vector3(21f, 0f, 0f), 0.5f, true, 0.1f),
			Is.True);
	}

	[Test]
	public void ConfidenceGrowth_BypassesCadenceAfterHardFloor()
	{
		var gate = new SoundReceptionGate();
		Assert.That(gate.Accept(m_Source.transform, SoundEventType.Gunshot, Vector3.zero, 0.5f, true, 0f), Is.True);
		Assert.That(gate.Accept(m_Source.transform, SoundEventType.Gunshot, Vector3.zero, 0.7f, true, 0.05f), Is.False);
		Assert.That(gate.Accept(m_Source.transform, SoundEventType.Gunshot, Vector3.zero, 0.7f, true, 0.1f), Is.True);
	}

	[Test]
	public void Explosion_IsAlwaysImmediate()
	{
		var gate = new SoundReceptionGate();
		Assert.That(gate.Accept(m_Source.transform, SoundEventType.Explosion, Vector3.zero, 1f, true, 0f), Is.True);
		Assert.That(gate.Accept(m_Source.transform, SoundEventType.Explosion, Vector3.zero, 1f, true, 0.01f), Is.True);
	}

	[Test]
	public void FootstepAndImpact_AreNeverAccepted()
	{
		var gate = new SoundReceptionGate();
		Assert.That(gate.Accept(m_Source.transform, SoundEventType.Footstep, Vector3.zero, 1f, false, 0f), Is.False);
		Assert.That(gate.Accept(m_Source.transform, SoundEventType.Impact, Vector3.zero, 1f, false, 0f), Is.False);
	}

	[Test]
	public void Prune_DropsOldAndDestroyedSources()
	{
		var gate = new SoundReceptionGate();
		gate.Accept(m_Source.transform, SoundEventType.Explosion, Vector3.zero, 1f, false, 0f);
		Assert.That(gate.Count, Is.EqualTo(1));

		gate.Prune(11f);
		Assert.That(gate.Count, Is.EqualTo(0));

		gate.Accept(m_Source.transform, SoundEventType.Explosion, Vector3.zero, 1f, false, 20f);
		Object.DestroyImmediate(m_Source);
		m_Source = null;
		gate.Prune(20f);
		Assert.That(gate.Count, Is.EqualTo(0));
	}
}
