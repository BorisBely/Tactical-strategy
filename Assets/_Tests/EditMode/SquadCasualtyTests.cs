using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class SquadCasualtyTests
{
	private SquadRulesConfig m_Rules;
	private SquadRepository m_Repository;
	private SquadCommandService m_Commands;
	private SquadRuntimeStateRepository m_RuntimeStates;

	[SetUp]
	public void SetUp()
	{
		m_Rules = ScriptableObject.CreateInstance<SquadRulesConfig>();
		m_Repository = new SquadRepository();
		m_Commands = new SquadCommandService(m_Repository, m_Rules);
		m_RuntimeStates = new SquadRuntimeStateRepository();
	}

	[TearDown]
	public void TearDown()
	{
		m_Repository.Clear();
		m_RuntimeStates.Clear();
		Object.DestroyImmediate(m_Rules);
	}

	[Test]
	public void ApplyCasualties_RemovesUnitAndRecordsHistory()
	{
		SquadFixture squad = CreateSquad(1, 1);
		UnitId deadUnit = squad.UnitsBySubgroup[0][0];

		SquadOperationResult result = m_Commands.ApplyCasualties(
			new[] { deadUnit },
			m_RuntimeStates);

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(m_Repository.ContainsUnit(deadUnit), Is.False);
		Assert.That(squad.Squad.UnitCount, Is.EqualTo(1));
		Assert.That(squad.Squad.SubgroupCount, Is.EqualTo(1));
		Assert.That(squad.Squad.Lifecycle, Is.EqualTo(SquadLifecycleState.Active));

		Assert.That(m_RuntimeStates.TryGet(squad.Squad.Id, out SquadRuntimeState state), Is.True);
		Assert.That(state.Casualties, Does.Contain(deadUnit));
		Assert.That(state.Casualties.Count, Is.EqualTo(1));
		Assert.That(state.Lifecycle, Is.EqualTo(SquadLifecycleState.Active));
	}

	[Test]
	public void ApplyCasualties_AllUnitsDead_MarksWipedAndKeepsSquad()
	{
		SquadFixture squad = CreateSquad(1);

		SquadOperationResult result = m_Commands.ApplyCasualties(
			new[] { squad.Units[0] },
			m_RuntimeStates);

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(m_Repository.TryGetSquad(squad.Squad.Id, out SquadDefinition after), Is.True);
		Assert.That(after.UnitCount, Is.EqualTo(0));
		Assert.That(after.Lifecycle, Is.EqualTo(SquadLifecycleState.Wiped));
		Assert.That(m_RuntimeStates.TryGet(squad.Squad.Id, out SquadRuntimeState state), Is.True);
		Assert.That(state.Lifecycle, Is.EqualTo(SquadLifecycleState.Wiped));
	}

	[Test]
	public void ApplyCasualties_ClearsUndoHistory()
	{
		Assert.That(m_Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { UnitId.New() })).IsSuccess, Is.True);
		Assert.That(m_Commands.CanUndo, Is.True);

		SquadFixture squad = CreateSquad(1);
		m_Commands.ApplyCasualties(new[] { squad.Units[0] }, m_RuntimeStates);

		Assert.That(m_Commands.CanUndo, Is.False);
		Assert.That(m_Commands.CanRedo, Is.False);
	}

	[Test]
	public void ApplyCasualties_FiresSingleBatchEvent()
	{
		SquadFixture first = CreateSquad(1);
		SquadFixture second = CreateSquad(1);
		List<SquadChangedEvent> events = new List<SquadChangedEvent>();
		m_Commands.SquadChanged += events.Add;

		SquadOperationResult result = m_Commands.ApplyCasualties(
			new[] { first.Units[0], second.Units[0] },
			m_RuntimeStates);

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(events.Count, Is.EqualTo(1));
		Assert.That(events[0].Kind, Is.EqualTo(SquadChangeKind.Casualties));
		Assert.That(events[0].AffectedSquads, Does.Contain(first.Squad.Id));
		Assert.That(events[0].AffectedSquads, Does.Contain(second.Squad.Id));
	}

	[Test]
	public void ApplyCasualties_UnknownUnit_NoOp()
	{
		SquadOperationResult result = m_Commands.ApplyCasualties(
			new[] { UnitId.New() },
			m_RuntimeStates);

		Assert.That(result.IsNoOp, Is.True);
		Assert.That(m_RuntimeStates.Count, Is.EqualTo(0));
	}

	private SquadFixture CreateSquad(params int[] _subgroupSizes)
	{
		SquadFixture fixture = new SquadFixture
		{
			Squad = m_Repository.AddSquad(),
			UnitsBySubgroup = new List<UnitId>[_subgroupSizes.Length]
		};

		for (int i = 0; i < _subgroupSizes.Length; i++)
		{
			SubgroupDefinition subgroup = m_Repository.AddSubgroup(fixture.Squad.Id);
			fixture.Subgroups.Add(subgroup);
			List<UnitId> units = new List<UnitId>(_subgroupSizes[i]);
			fixture.UnitsBySubgroup[i] = units;

			for (int j = 0; j < _subgroupSizes[i]; j++)
			{
				UnitId unitId = UnitId.New();
				m_Repository.TryAddUnit(fixture.Squad.Id, subgroup.Id, unitId);
				units.Add(unitId);
				fixture.Units.Add(unitId);
			}
		}

		fixture.Squad.Lifecycle = SquadLifecycleState.Active;
		return fixture;
	}

	private sealed class SquadFixture
	{
		public SquadDefinition Squad;
		public readonly List<SubgroupDefinition> Subgroups = new List<SubgroupDefinition>();
		public readonly List<UnitId> Units = new List<UnitId>();
		public List<UnitId>[] UnitsBySubgroup;
	}
}
