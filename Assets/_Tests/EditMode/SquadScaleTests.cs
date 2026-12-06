using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class SquadScaleTests
{
	private SquadRulesConfig m_Rules;
	private SquadRepository m_Repository;
	private SquadCommandService m_Commands;
	private FakeAdapter m_Adapter;
	private SquadSelectionService m_Selection;

	[SetUp]
	public void SetUp()
	{
		m_Rules = ScriptableObject.CreateInstance<SquadRulesConfig>();
		m_Repository = new SquadRepository();
		m_Commands = new SquadCommandService(m_Repository, m_Rules);
		m_Adapter = new FakeAdapter();
		m_Selection = new SquadSelectionService(m_Repository, m_Rules, m_Adapter, null);
	}

	[TearDown]
	public void TearDown()
	{
		m_Selection.Dispose();
		m_Repository.Clear();
		UnityEngine.Object.DestroyImmediate(m_Rules);
	}

	[Test]
	public void TwentyFourUnits_SixSubgroups_ProjectIntoTwoRows()
	{
		SquadDefinition squad = m_Repository.AddSquad();
		List<UnitId> units = new List<UnitId>(24);

		for (int i = 0; i < 6; i++)
		{
			SubgroupDefinition subgroup = m_Repository.AddSubgroup(squad.Id);
			for (int j = 0; j < 4; j++)
			{
				UnitId unitId = UnitId.New();
				m_Repository.TryAddUnit(squad.Id, subgroup.Id, unitId);
				units.Add(unitId);
			}
		}

		SquadCardProjection projection = SquadLayoutProjector.Project(squad, m_Rules);

		Assert.That(squad.UnitCount, Is.EqualTo(24));
		Assert.That(projection.Rows.Count, Is.EqualTo(2));
		Assert.That(projection.ShowRowLabels, Is.True);
		Assert.That(projection.Rows[0].Subgroups.Count, Is.EqualTo(3));
		Assert.That(projection.Rows[1].Subgroups.Count, Is.EqualTo(3));
		Assert.That(m_Selection.GetSquadState(squad.Id), Is.EqualTo(SquadSelectionState.None));
	}

	[Test]
	public void SelectSquad_WithTwentyFourUnits_SelectsAllAndReportsFull()
	{
		SquadDefinition squad = m_Repository.AddSquad();
		for (int i = 0; i < 6; i++)
		{
			SubgroupDefinition subgroup = m_Repository.AddSubgroup(squad.Id);
			for (int j = 0; j < 4; j++)
				m_Repository.TryAddUnit(squad.Id, subgroup.Id, UnitId.New());
		}

		m_Selection.SelectSquad(squad.Id);

		Assert.That(m_Adapter.GetSelectedUnitIds().Count, Is.EqualTo(24));
		Assert.That(m_Selection.GetSquadState(squad.Id), Is.EqualTo(SquadSelectionState.Full));
	}

	[Test]
	public void Commands_OnFullSquad_RespectLimitsAtomically()
	{
		SquadDefinition squad = m_Repository.AddSquad();
		SubgroupDefinition lastSubgroup = null;
		for (int i = 0; i < 6; i++)
		{
			lastSubgroup = m_Repository.AddSubgroup(squad.Id);
			for (int j = 0; j < 4; j++)
				m_Repository.TryAddUnit(squad.Id, lastSubgroup.Id, UnitId.New());
		}

		SquadOperationResult moveIntoFull = m_Commands.Execute(
			SquadOperationRequest.MoveUnitsToNewSubgroup(
				new[] { UnitId.New() },
				squad.Id));

		Assert.That(moveIntoFull.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(moveIntoFull.Validation.HasCode(SquadValidationCode.SubgroupLimitExceeded), Is.True);
		Assert.That(squad.UnitCount, Is.EqualTo(24));
		Assert.That(squad.SubgroupCount, Is.EqualTo(6));
	}

	private sealed class FakeAdapter : ISquadSelectionAdapter
	{
		private readonly List<UnitId> m_Selected = new List<UnitId>(32);

		public event Action SelectionChanged;

		public IReadOnlyList<UnitId> GetSelectedUnitIds()
		{
			return m_Selected;
		}

		public void SetSelectedUnitIds(IReadOnlyList<UnitId> _unitIds)
		{
			m_Selected.Clear();
			if (_unitIds == null)
			{
				SelectionChanged?.Invoke();
				return;
			}

			for (int i = 0; i < _unitIds.Count; i++)
			{
				if (!m_Selected.Contains(_unitIds[i]))
					m_Selected.Add(_unitIds[i]);
			}

			SelectionChanged?.Invoke();
		}
	}
}
