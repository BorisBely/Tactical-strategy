using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class SquadSelectionServiceTests
{
	private SquadRulesConfig m_Rules;
	private SquadRepository m_Repository;
	private SquadCommandService m_Commands;
	private FakeSelectionAdapter m_Adapter;
	private FakeAvailabilityProvider m_Availability;
	private FakeEditabilityProvider m_Editability;
	private SquadSelectionService m_Selection;

	[SetUp]
	public void SetUp()
	{
		m_Rules = ScriptableObject.CreateInstance<SquadRulesConfig>();
		m_Repository = new SquadRepository();
		m_Commands = new SquadCommandService(m_Repository, m_Rules);
		m_Adapter = new FakeSelectionAdapter();
		m_Availability = new FakeAvailabilityProvider();
		m_Editability = new FakeEditabilityProvider();
		m_Selection = new SquadSelectionService(m_Repository, m_Rules, m_Adapter, m_Availability, m_Editability);
	}

	[TearDown]
	public void TearDown()
	{
		m_Selection.Dispose();
		m_Repository.Clear();
		UnityEngine.Object.DestroyImmediate(m_Rules);
	}

	[Test]
	public void SelectSquad_ReplacesSelectionWithAllAvailableUnits()
	{
		SquadFixture squad = CreateSquad(2, 1);
		m_Adapter.SetSelectedUnitIds(new[] { UnitId.New() });

		m_Selection.SelectSquad(squad.Squad.Id);

		Assert.That(m_Adapter.GetSelectedUnitIds(), Is.EqualTo(squad.Units));
		Assert.That(m_Selection.GetSquadState(squad.Squad.Id), Is.EqualTo(SquadSelectionState.Full));
	}

	[Test]
	public void SelectSquad_SkipsUnavailableUnits()
	{
		SquadFixture squad = CreateSquad(2);
		m_Availability.SetUnavailable(squad.Units[0]);

		m_Selection.SelectSquad(squad.Squad.Id);

		Assert.That(m_Adapter.GetSelectedUnitIds(), Is.EqualTo(new[] { squad.Units[1] }));
		Assert.That(m_Selection.GetSquadState(squad.Squad.Id), Is.EqualTo(SquadSelectionState.Full));
	}

	[Test]
	public void SelectSquad_AllUnavailable_DoesNotChangeSelection()
	{
		SquadFixture squad = CreateSquad(1);
		UnitId other = UnitId.New();
		m_Adapter.SetSelectedUnitIds(new[] { other });
		m_Availability.SetUnavailable(squad.Units[0]);

		m_Selection.SelectSquad(squad.Squad.Id);

		Assert.That(m_Adapter.GetSelectedUnitIds(), Is.EqualTo(new[] { other }));
		Assert.That(m_Selection.GetSquadState(squad.Squad.Id), Is.EqualTo(SquadSelectionState.Unavailable));
	}

	[Test]
	public void PruneUnavailable_RemovesUnavailableSelectedUnit()
	{
		SquadFixture squad = CreateSquad(2);
		m_Selection.SelectSquad(squad.Squad.Id);
		Assert.That(m_Adapter.GetSelectedUnitIds(), Is.EqualTo(squad.Units));

		m_Availability.SetUnavailable(squad.Units[0]);
		m_Selection.PruneUnavailable();

		Assert.That(m_Adapter.GetSelectedUnitIds(), Is.EqualTo(new[] { squad.Units[1] }));
		Assert.That(m_Selection.GetSquadState(squad.Squad.Id), Is.EqualTo(SquadSelectionState.Full));
	}

	[Test]
	public void SelectSubgroup_SelectsOnlyItsUnits()
	{
		SquadFixture squad = CreateSquad(2, 2);

		m_Selection.SelectSubgroup(squad.Subgroups[1].Id);

		Assert.That(m_Adapter.GetSelectedUnitIds(), Is.EqualTo(squad.UnitsBySubgroup[1]));
		Assert.That(m_Selection.GetSubgroupState(squad.Subgroups[0].Id), Is.EqualTo(SquadSelectionState.None));
		Assert.That(m_Selection.GetSubgroupState(squad.Subgroups[1].Id), Is.EqualTo(SquadSelectionState.Full));
		Assert.That(m_Selection.GetSquadState(squad.Squad.Id), Is.EqualTo(SquadSelectionState.Partial));
	}

	[Test]
	public void SelectRow_SelectsOnlyRowUnits()
	{
		SquadFixture squad = CreateSquad(1, 1, 1, 1);
		List<UnitId> expected = new List<UnitId>
		{
			squad.UnitsBySubgroup[0][0],
			squad.UnitsBySubgroup[1][0],
			squad.UnitsBySubgroup[2][0]
		};

		m_Selection.SelectRow(squad.Squad.Id, 0);

		Assert.That(m_Adapter.GetSelectedUnitIds(), Is.EqualTo(expected));
		Assert.That(m_Selection.GetRowState(squad.Squad.Id, 0), Is.EqualTo(SquadSelectionState.Full));
		Assert.That(m_Selection.GetRowState(squad.Squad.Id, 1), Is.EqualTo(SquadSelectionState.None));
		Assert.That(m_Selection.GetSquadState(squad.Squad.Id), Is.EqualTo(SquadSelectionState.Partial));
	}

	[Test]
	public void SelectRow_OutOfRange_DoesNothing()
	{
		SquadFixture squad = CreateSquad(1);
		UnitId other = UnitId.New();
		m_Adapter.SetSelectedUnitIds(new[] { other });

		m_Selection.SelectRow(squad.Squad.Id, 5);

		Assert.That(m_Adapter.GetSelectedUnitIds(), Is.EqualTo(new[] { other }));
	}

	[Test]
	public void SelectModeAdd_UnionsWithExistingSelection()
	{
		SquadFixture first = CreateSquad(1);
		SquadFixture second = CreateSquad(1);
		m_Selection.SelectSquad(first.Squad.Id);

		m_Selection.SelectSquad(second.Squad.Id, SquadSelectionMode.Add);

		Assert.That(m_Adapter.GetSelectedUnitIds(), Is.EquivalentTo(new[]
		{
			first.Units[0],
			second.Units[0]
		}));
	}

	[Test]
	public void SelectModeToggle_AddsAllWhenPartiallySelected()
	{
		SquadFixture squad = CreateSquad(3);
		m_Adapter.SetSelectedUnitIds(new[] { squad.Units[0] });

		m_Selection.SelectSquad(squad.Squad.Id, SquadSelectionMode.Toggle);

		Assert.That(m_Adapter.GetSelectedUnitIds(), Is.EquivalentTo(squad.Units));
	}

	[Test]
	public void SelectModeToggle_RemovesAllWhenFullySelected()
	{
		SquadFixture squad = CreateSquad(2);
		m_Selection.SelectSquad(squad.Squad.Id);

		m_Selection.SelectSquad(squad.Squad.Id, SquadSelectionMode.Toggle);

		Assert.That(m_Adapter.GetSelectedUnitIds(), Is.Empty);
	}

	[Test]
	public void SelectUnit_SelectsOnlyThatUnit()
	{
		SquadFixture squad = CreateSquad(2);

		m_Selection.SelectUnit(squad.Units[1]);

		Assert.That(m_Adapter.GetSelectedUnitIds(), Is.EqualTo(new[] { squad.Units[1] }));
		Assert.That(m_Selection.GetUnitState(squad.Units[0]), Is.EqualTo(SquadSelectionState.None));
		Assert.That(m_Selection.GetUnitState(squad.Units[1]), Is.EqualTo(SquadSelectionState.Full));
	}

	[Test]
	public void GetUnitState_UnavailableUnit()
	{
		SquadFixture squad = CreateSquad(1);
		m_Availability.SetUnavailable(squad.Units[0]);

		Assert.That(m_Selection.GetUnitState(squad.Units[0]), Is.EqualTo(SquadSelectionState.Unavailable));
	}

	[Test]
	public void SelectUnits_FiltersUnavailableAndDuplicates()
	{
		SquadFixture squad = CreateSquad(2);
		m_Availability.SetUnavailable(squad.Units[1]);

		m_Selection.SelectUnits(new[] { squad.Units[0], squad.Units[0], squad.Units[1] });

		Assert.That(m_Adapter.GetSelectedUnitIds(), Is.EqualTo(new[] { squad.Units[0] }));
	}

	[Test]
	public void ClearSelection_RemovesEverything()
	{
		SquadFixture squad = CreateSquad(2);
		m_Selection.SelectSquad(squad.Squad.Id);

		m_Selection.ClearSelection();

		Assert.That(m_Adapter.GetSelectedUnitIds(), Is.Empty);
		Assert.That(m_Selection.GetSquadState(squad.Squad.Id), Is.EqualTo(SquadSelectionState.None));
	}

	[Test]
	public void ExternalSelectionChange_RaisesServiceEvent()
	{
		int changes = 0;
		m_Selection.SelectionChanged += () => changes++;

		m_Adapter.SetSelectedUnitIds(new[] { UnitId.New() });

		Assert.That(changes, Is.EqualTo(1));
	}

	[Test]
	public void SelectionSurvivesReorganization_ByUnitId()
	{
		SquadFixture first = CreateSquad(2);
		SquadFixture second = CreateSquad(1);
		m_Selection.SelectSquad(first.Squad.Id);

		Assert.That(m_Commands.Execute(SquadOperationRequest.MoveUnits(
			new[] { first.Units[0] },
			second.Squad.Id,
			second.Subgroups[0].Id)).IsSuccess, Is.True);

		Assert.That(m_Adapter.GetSelectedUnitIds().Count, Is.EqualTo(2));
		Assert.That(m_Selection.GetSquadState(first.Squad.Id), Is.EqualTo(SquadSelectionState.Full));
		Assert.That(m_Selection.GetSquadState(second.Squad.Id), Is.EqualTo(SquadSelectionState.Partial));
	}

	[Test]
	public void EmptySquadState_IsUnavailable()
	{
		SquadDefinition squad = m_Repository.AddSquad();

		Assert.That(m_Selection.GetSquadState(squad.Id), Is.EqualTo(SquadSelectionState.Unavailable));
	}

	[Test]
	public void SelectSquadOrVehicle_FullyBoarded_SelectsVehicle()
	{
		SquadFixture squad = CreateSquad(2);
		VehicleId vehicleId = VehicleId.New();
		m_Repository.TryAssignVehicle(squad.Squad.Id, vehicleId);
		m_Editability.Set(squad.Units[0], SquadUnitEditability.InVehicle);
		m_Editability.Set(squad.Units[1], SquadUnitEditability.InVehicle);

		bool selectedVehicle = m_Selection.SelectSquadOrVehicle(squad.Squad.Id);

		Assert.That(selectedVehicle, Is.True);
		Assert.That(m_Adapter.LastSelectedVehicle, Is.EqualTo(vehicleId));
		Assert.That(m_Adapter.GetSelectedUnitIds(), Is.Empty);
	}

	[Test]
	public void SelectSquadOrVehicle_PartiallyBoarded_SelectsAvailableUnits()
	{
		SquadFixture squad = CreateSquad(2);
		VehicleId vehicleId = VehicleId.New();
		m_Repository.TryAssignVehicle(squad.Squad.Id, vehicleId);
		m_Editability.Set(squad.Units[0], SquadUnitEditability.InVehicle);
		m_Availability.SetUnavailable(squad.Units[0]);

		bool selectedVehicle = m_Selection.SelectSquadOrVehicle(squad.Squad.Id);

		Assert.That(selectedVehicle, Is.False);
		Assert.That(m_Adapter.LastSelectedVehicle.IsEmpty, Is.True);
		Assert.That(m_Adapter.GetSelectedUnitIds(), Is.EqualTo(new[] { squad.Units[1] }));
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

		return fixture;
	}

	private sealed class SquadFixture
	{
		public SquadDefinition Squad;
		public readonly List<SubgroupDefinition> Subgroups = new List<SubgroupDefinition>();
		public readonly List<UnitId> Units = new List<UnitId>();
		public List<UnitId>[] UnitsBySubgroup;
	}

	private sealed class FakeSelectionAdapter : ISquadSelectionAdapter, ISquadVehicleSelectionAdapter
	{
		public VehicleId LastSelectedVehicle { get; private set; }

		private readonly List<UnitId> m_Selected = new List<UnitId>();

		public event Action SelectionChanged;

		public IReadOnlyList<UnitId> GetSelectedUnitIds()
		{
			return m_Selected;
		}

		public bool TrySelectVehicle(VehicleId _vehicleId)
		{
			LastSelectedVehicle = _vehicleId;
			return true;
		}

		public void SetSelectedUnitIds(IReadOnlyList<UnitId> _unitIds)
		{
			m_Selected.Clear();
			if (_unitIds != null)
			{
				for (int i = 0; i < _unitIds.Count; i++)
				{
					if (!m_Selected.Contains(_unitIds[i]))
						m_Selected.Add(_unitIds[i]);
				}
			}

			SelectionChanged?.Invoke();
		}
	}

	private sealed class FakeEditabilityProvider : ISquadUnitEditabilityProvider
	{
		private readonly Dictionary<UnitId, SquadUnitEditability> m_States =
			new Dictionary<UnitId, SquadUnitEditability>();

		public void Set(UnitId _unitId, SquadUnitEditability _state)
		{
			m_States[_unitId] = _state;
		}

		public SquadUnitEditability GetEditability(UnitId _unitId)
		{
			return m_States.TryGetValue(_unitId, out SquadUnitEditability state)
				? state
				: SquadUnitEditability.Editable;
		}
	}

	private sealed class FakeAvailabilityProvider : ISquadUnitAvailabilityProvider
	{
		private readonly HashSet<UnitId> m_Unavailable = new HashSet<UnitId>();

		public void SetUnavailable(UnitId _unitId)
		{
			m_Unavailable.Add(_unitId);
		}

		public bool IsAvailable(UnitId _unitId)
		{
			return !m_Unavailable.Contains(_unitId);
		}
	}
}
