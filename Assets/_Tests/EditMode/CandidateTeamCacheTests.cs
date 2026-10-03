using NUnit.Framework;
using UnityEngine;

public sealed class CandidateTeamCacheTests
{
	private GameObject m_Observer;
	private GameObject m_Target;
	private CandidateTeamCache m_Cache;

	[SetUp]
	public void SetUp()
	{
		m_Observer = new GameObject("TeamCacheObserver");
		m_Target = new GameObject("TeamCacheTarget");
		m_Cache = new CandidateTeamCache();
	}

	[TearDown]
	public void TearDown()
	{
		if (m_Observer != null)
			Object.DestroyImmediate(m_Observer);
		if (m_Target != null)
			Object.DestroyImmediate(m_Target);
	}

	private static UnitTeamId TeamOf(GameObject _go)
	{
		return _go.GetComponent<UnitTeam>().Team;
	}

	[Test]
	public void MissingTeam_ReturnsFalse()
	{
		Assert.That(m_Cache.TryGetTeamId(m_Target.transform, out _), Is.False);
		Assert.That(m_Cache.TryGetTeamId(null, out _), Is.False);
	}

	[Test]
	public void HostilePair_ResolvesBothSides()
	{
		m_Observer.AddComponent<UnitTeam>().SetTeam(UnitTeamId.Player);
		m_Target.AddComponent<UnitTeam>().SetTeam(UnitTeamId.Enemy);

		Assert.That(m_Cache.TryGetTeamId(m_Target.transform, out UnitTeamId targetTeam), Is.True);
		Assert.That(targetTeam, Is.EqualTo(UnitTeamId.Enemy));
		Assert.That(UnitTeam.AreHostile(TeamOf(m_Observer), targetTeam), Is.True);
	}

	[Test]
	public void SameTeam_IsNotHostile()
	{
		m_Observer.AddComponent<UnitTeam>().SetTeam(UnitTeamId.Player);
		m_Target.AddComponent<UnitTeam>().SetTeam(UnitTeamId.Player);

		Assert.That(m_Cache.TryGetTeamId(m_Target.transform, out UnitTeamId targetTeam), Is.True);
		Assert.That(UnitTeam.AreHostile(TeamOf(m_Observer), targetTeam), Is.False);
	}

	[Test]
	public void Neutral_IsNeverHostile()
	{
		m_Observer.AddComponent<UnitTeam>().SetTeam(UnitTeamId.Player);
		m_Target.AddComponent<UnitTeam>().SetTeam(UnitTeamId.Neutral);

		m_Cache.TryGetTeamId(m_Target.transform, out UnitTeamId targetTeam);
		Assert.That(UnitTeam.AreHostile(TeamOf(m_Observer), targetTeam), Is.False);
	}

	[Test]
	public void TeamSwitch_InvalidatesCache_NoStaleness()
	{
		UnitTeam targetTeam = m_Target.AddComponent<UnitTeam>();
		targetTeam.SetTeam(UnitTeamId.Enemy);
		Assert.That(m_Cache.TryGetTeamId(m_Target.transform, out UnitTeamId before), Is.True);
		Assert.That(before, Is.EqualTo(UnitTeamId.Enemy));

		targetTeam.SetTeam(UnitTeamId.Neutral);
		Assert.That(m_Cache.TryGetTeamId(m_Target.transform, out UnitTeamId after), Is.True);
		Assert.That(after, Is.EqualTo(UnitTeamId.Neutral));
	}

	[Test]
	public void DestroyedTarget_PurgesWithoutThrow()
	{
		m_Target.AddComponent<UnitTeam>().SetTeam(UnitTeamId.Enemy);
		Assert.That(m_Cache.TryGetTeamId(m_Target.transform, out _), Is.True);

		Object.DestroyImmediate(m_Target);
		m_Target = null;
		Assert.DoesNotThrow(() => m_Cache.PurgeUnreachable());
	}
}
