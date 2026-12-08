using NUnit.Framework;
using UnityEngine;

public sealed class SquadRulesConfigTests
{
	private SquadRulesConfig m_Rules;

	[SetUp]
	public void SetUp()
	{
		m_Rules = ScriptableObject.CreateInstance<SquadRulesConfig>();
	}

	[TearDown]
	public void TearDown()
	{
		Object.DestroyImmediate(m_Rules);
	}

	[Test]
	public void Defaults_MatchStandardProfile()
	{
		Assert.That(m_Rules.MaxUnitsPerSubgroup, Is.EqualTo(4));
		Assert.That(m_Rules.MaxSubgroupsPerSquad, Is.EqualTo(3));
		Assert.That(m_Rules.MaxUnitsPerSquad, Is.EqualTo(9));
		Assert.That(m_Rules.SubgroupsPerVisualRow, Is.EqualTo(3));
		Assert.That(m_Rules.UnitGridColumns, Is.EqualTo(2));
		Assert.That(m_Rules.MaxSquads, Is.EqualTo(0));
		Assert.That(m_Rules.VehicleCapacityPolicy, Is.EqualTo(VehicleCapacityPolicy.Warn));
		Assert.That(m_Rules.DefaultDeploymentMode, Is.EqualTo(DeploymentMode.MissionDefault));
		Assert.That(m_Rules.AllowBattleSquadCreation, Is.True);
		Assert.That(m_Rules.AllowBattleReorganization, Is.True);
		Assert.That(m_Rules.ShowUnitMapMarkers, Is.EqualTo(UnitMarkerVisibility.OnHoverOrSelection));
		Assert.That(m_Rules.KeepDestroyedSquadCards, Is.True);
	}

	[Test]
	public void InvalidValues_AreClampedByAccessors()
	{
		m_Rules.MaxUnitsPerSubgroup = 0;
		m_Rules.MaxSubgroupsPerSquad = -2;
		m_Rules.MaxUnitsPerSquad = 0;
		m_Rules.SubgroupsPerVisualRow = 0;
		m_Rules.UnitGridColumns = 0;
		m_Rules.MaxSquads = -5;

		Assert.That(m_Rules.MaxUnitsPerSubgroup, Is.EqualTo(1));
		Assert.That(m_Rules.MaxSubgroupsPerSquad, Is.EqualTo(1));
		Assert.That(m_Rules.MaxUnitsPerSquad, Is.EqualTo(1));
		Assert.That(m_Rules.SubgroupsPerVisualRow, Is.EqualTo(1));
		Assert.That(m_Rules.UnitGridColumns, Is.EqualTo(1));
		Assert.That(m_Rules.MaxSquads, Is.EqualTo(0));
	}

	[Test]
	public void Default_ReturnsSameInstance()
	{
		Assert.That(SquadRulesConfig.Default, Is.SameAs(SquadRulesConfig.Default));
		Assert.That(SquadRulesConfig.Default.MaxUnitsPerSubgroup, Is.EqualTo(4));
	}
}
