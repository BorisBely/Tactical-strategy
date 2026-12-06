using NUnit.Framework;
using UnityEngine;

public sealed class SquadLayoutProjectionTests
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
	public void Project_EmptySquad_HasNoRowsOrSubgroups()
	{
		SquadDefinition squad = CreateSquad(0, 0);
		SquadCardProjection card = SquadLayoutProjector.Project(squad, m_Rules);

		Assert.That(card.Rows.Count, Is.EqualTo(0));
		Assert.That(card.Subgroups.Count, Is.EqualTo(0));
		Assert.That(card.ShowRowLabels, Is.False);
		Assert.That(card.UnitCount, Is.EqualTo(0));
	}

	[Test]
	public void Project_OneToThreeSubgroups_SingleRowWithoutLabels()
	{
		for (int count = 1; count <= 3; count++)
		{
			SquadDefinition squad = CreateSquad(count, 1);
			SquadCardProjection card = SquadLayoutProjector.Project(squad, m_Rules);

			Assert.That(card.Rows.Count, Is.EqualTo(1), $"subgroups={count}");
			Assert.That(card.Rows[0].HasLabel, Is.False, $"subgroups={count}");
			Assert.That(card.ShowRowLabels, Is.False, $"subgroups={count}");
			Assert.That(card.Rows[0].Subgroups.Count, Is.EqualTo(count), $"subgroups={count}");
		}
	}

	[Test]
	public void Project_FourSubgroups_TwoRowsWithLabels()
	{
		SquadDefinition squad = CreateSquad(4, 1);
		SquadCardProjection card = SquadLayoutProjector.Project(squad, m_Rules);

		Assert.That(card.Rows.Count, Is.EqualTo(2));
		Assert.That(card.ShowRowLabels, Is.True);
		Assert.That(card.Rows[0].Label, Is.EqualTo("A"));
		Assert.That(card.Rows[1].Label, Is.EqualTo("B"));
		Assert.That(card.Rows[0].Subgroups.Count, Is.EqualTo(3));
		Assert.That(card.Rows[1].Subgroups.Count, Is.EqualTo(1));
	}

	[Test]
	public void Project_SixSubgroups_TwoBalancedRows()
	{
		SquadDefinition squad = CreateSquad(6, 1);
		SquadCardProjection card = SquadLayoutProjector.Project(squad, m_Rules);

		Assert.That(card.Rows.Count, Is.EqualTo(2));
		Assert.That(card.Rows[0].Subgroups.Count, Is.EqualTo(3));
		Assert.That(card.Rows[1].Subgroups.Count, Is.EqualTo(3));
	}

	[Test]
	public void Project_CustomRowWidth_UsesConfiguredRowSize()
	{
		m_Rules.SubgroupsPerVisualRow = 2;
		SquadDefinition squad = CreateSquad(3, 1);
		SquadCardProjection card = SquadLayoutProjector.Project(squad, m_Rules);

		Assert.That(card.Rows.Count, Is.EqualTo(2));
		Assert.That(card.ShowRowLabels, Is.True);
		Assert.That(card.Rows[0].Subgroups.Count, Is.EqualTo(2));
		Assert.That(card.Rows[1].Subgroups.Count, Is.EqualTo(1));
	}

	[Test]
	public void Project_SevenSubgroups_WithRaisedLimit_ProducesThreeRows()
	{
		m_Rules.MaxSubgroupsPerSquad = 8;
		SquadDefinition squad = CreateSquad(7, 1);
		SquadCardProjection card = SquadLayoutProjector.Project(squad, m_Rules);

		Assert.That(card.Rows.Count, Is.EqualTo(3));
		Assert.That(card.Rows[0].Label, Is.EqualTo("A"));
		Assert.That(card.Rows[1].Label, Is.EqualTo("B"));
		Assert.That(card.Rows[2].Label, Is.EqualTo("C"));
		Assert.That(card.Rows[2].Subgroups.Count, Is.EqualTo(1));
	}

	[Test]
	public void Project_SubgroupGrid_UsesTwoColumnsAndRoundsRowsUp()
	{
		SquadDefinition squad = CreateSquad(1, 3);
		SquadCardProjection card = SquadLayoutProjector.Project(squad, m_Rules);
		SquadSubgroupProjection subgroup = card.Subgroups[0];

		Assert.That(subgroup.GridColumns, Is.EqualTo(2));
		Assert.That(subgroup.GridRows, Is.EqualTo(2));
		Assert.That(subgroup.SlotCount, Is.EqualTo(4));
	}

	[Test]
	public void Project_EmptySubgroup_HasNoGridRows()
	{
		SquadDefinition squad = CreateSquad(1, 0);
		SquadCardProjection card = SquadLayoutProjector.Project(squad, m_Rules);

		Assert.That(card.Subgroups[0].GridRows, Is.EqualTo(0));
		Assert.That(card.Subgroups[0].SlotCount, Is.EqualTo(0));
	}

	[Test]
	public void Project_SubgroupNumbersFollowSquadOrder()
	{
		SquadDefinition squad = CreateSquad(3, 1);
		SquadCardProjection card = SquadLayoutProjector.Project(squad, m_Rules);

		Assert.That(card.Subgroups[0].DisplayNumber, Is.EqualTo(1));
		Assert.That(card.Subgroups[1].DisplayNumber, Is.EqualTo(2));
		Assert.That(card.Subgroups[2].DisplayNumber, Is.EqualTo(3));
	}

	[Test]
	public void ResolveRowLabel_HandlesAlphabetWrap()
	{
		Assert.That(SquadLayoutProjector.ResolveRowLabel(0), Is.EqualTo("A"));
		Assert.That(SquadLayoutProjector.ResolveRowLabel(25), Is.EqualTo("Z"));
		Assert.That(SquadLayoutProjector.ResolveRowLabel(26), Is.EqualTo("AA"));
		Assert.That(SquadLayoutProjector.ResolveRowLabel(27), Is.EqualTo("AB"));
	}

	[Test]
	public void ProjectAll_KeepsSquadOrder()
	{
		SquadDefinition first = CreateSquad(1, 1);
		SquadDefinition second = CreateSquad(2, 1);
		System.Collections.Generic.List<SquadCardProjection> cards =
			SquadLayoutProjector.ProjectAll(new[] { first, second }, m_Rules);

		Assert.That(cards.Count, Is.EqualTo(2));
		Assert.That(cards[0].SquadId, Is.EqualTo(first.Id));
		Assert.That(cards[1].SquadId, Is.EqualTo(second.Id));
	}

	private static SquadDefinition CreateSquad(int _subgroups, int _unitsPerSubgroup)
	{
		SquadDefinition squad = new SquadDefinition(SquadId.New(), 1);

		for (int i = 0; i < _subgroups; i++)
		{
			SubgroupDefinition subgroup = squad.AddSubgroup(SubgroupId.New());
			for (int j = 0; j < _unitsPerSubgroup; j++)
				subgroup.AddUnit(UnitId.New());
		}

		return squad;
	}
}
