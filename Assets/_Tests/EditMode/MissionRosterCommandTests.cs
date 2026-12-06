using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class MissionRosterCommandTests
{
	private SquadRulesConfig m_Rules;
	private SquadRepository m_Repository;
	private MissionRosterState m_Mission;
	private SquadCommandService m_Commands;
	private FakeEditabilityProvider m_Editability;

	[SetUp]
	public void SetUp()
	{
		m_Rules = ScriptableObject.CreateInstance<SquadRulesConfig>();
		m_Repository = new SquadRepository();
		m_Mission = new MissionRosterState();
		m_Editability = new FakeEditabilityProvider();
		m_Commands = new SquadCommandService(
			m_Repository,
			m_Rules,
			new SquadValidationService(m_Rules),
			m_Editability,
			m_Mission);
	}

	[TearDown]
	public void TearDown()
	{
		m_Repository.Clear();
		m_Mission.Clear();
		UnityEngine.Object.DestroyImmediate(m_Rules);
	}

	[Test]
	public void CreateSquad_FromReserve_AddsUnitsToMission()
	{
		List<UnitId> units = CreateFreeUnits(3);

		SquadOperationResult result = m_Commands.Execute(
			SquadOperationRequest.CreateSquad(units));

		Assert.That(result.IsSuccess, Is.True);
		for (int i = 0; i < units.Count; i++)
			Assert.That(m_Mission.ContainsUnit(units[i]), Is.True);
		Assert.That(m_Repository.GetSquadAt(0).UnitCount, Is.EqualTo(3));
	}

	[Test]
	public void RemoveUnitsFromSquad_KeepsUnitsOnMissionAsFree()
	{
		SquadFixture squad = CreateSquadWithMissionUnits(2);

		SquadOperationResult result = m_Commands.Execute(
			SquadOperationRequest.RemoveUnits(squad.Units));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(m_Repository.ContainsUnit(squad.Units[0]), Is.False);

		List<UnitId> free = new List<UnitId>();
		m_Mission.GetFreeMissionUnits(m_Repository, free);
		Assert.That(free, Is.EquivalentTo(squad.Units));
		Assert.That(squad.Squad.UnitCount, Is.EqualTo(0));
	}

	[Test]
	public void RemoveUnitsFromMission_ReturnsUnitsToReserve()
	{
		SquadFixture squad = CreateSquadWithMissionUnits(2);

		SquadOperationResult result = m_Commands.Execute(
			SquadOperationRequest.RemoveUnitsFromMission(squad.Units));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(m_Repository.ContainsUnit(squad.Units[0]), Is.False);
		Assert.That(m_Mission.ContainsUnit(squad.Units[0]), Is.False);
		Assert.That(m_Mission.UnitCount, Is.EqualTo(0));
	}

	[Test]
	public void DisbandSquad_KeepsUnitsOnMission()
	{
		SquadFixture squad = CreateSquadWithMissionUnits(3);

		SquadOperationResult result = m_Commands.Execute(
			SquadOperationRequest.DisbandSquad(squad.Squad.Id));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(m_Repository.Count, Is.EqualTo(0));
		for (int i = 0; i < squad.Units.Count; i++)
			Assert.That(m_Mission.ContainsUnit(squad.Units[i]), Is.True);

		List<UnitId> free = new List<UnitId>();
		m_Mission.GetFreeMissionUnits(m_Repository, free);
		Assert.That(free, Is.EquivalentTo(squad.Units));
	}

	[Test]
	public void AddUnitsToMission_WithoutSquad_CreatesMissionFreeUnits()
	{
		List<UnitId> units = CreateFreeUnits(4);

		SquadOperationResult result = m_Commands.Execute(
			SquadOperationRequest.AddUnitsToMission(units));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(m_Mission.UnitCount, Is.EqualTo(4));

		List<UnitId> free = new List<UnitId>();
		m_Mission.GetFreeMissionUnits(m_Repository, free);
		Assert.That(free, Is.EquivalentTo(units));
	}

	[Test]
	public void MoveMissionFreeUnitToSquad_KeepsMissionMembership()
	{
		List<UnitId> units = CreateFreeUnits(2);
		Assert.That(m_Commands.Execute(
			SquadOperationRequest.AddUnitsToMission(units)).IsSuccess, Is.True);

		SquadOperationResult result = m_Commands.Execute(
			SquadOperationRequest.CreateSquad(units));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(m_Mission.UnitCount, Is.EqualTo(2));
		for (int i = 0; i < units.Count; i++)
			Assert.That(m_Repository.ContainsUnit(units[i]), Is.True);
	}

	[Test]
	public void AssignVehicle_AddsVehicleToMission_AndUnassignKeepsIt()
	{
		SquadFixture squad = CreateSquadWithMissionUnits(1);
		VehicleId vehicleId = VehicleId.New();

		SquadOperationResult assigned = m_Commands.Execute(
			SquadOperationRequest.AssignVehicle(squad.Squad.Id, vehicleId));

		Assert.That(assigned.IsSuccess, Is.True);
		Assert.That(m_Mission.ContainsVehicle(vehicleId), Is.True);

		SquadOperationResult unassigned = m_Commands.Execute(
			SquadOperationRequest.UnassignVehicle(squad.Squad.Id));

		Assert.That(unassigned.IsSuccess, Is.True);
		Assert.That(m_Mission.ContainsVehicle(vehicleId), Is.True);
	}

	[Test]
	public void RemoveVehicleFromMission_BlockedWhileAssignedToSquad()
	{
		SquadFixture squad = CreateSquadWithMissionUnits(1);
		VehicleId vehicleId = VehicleId.New();
		m_Commands.Execute(SquadOperationRequest.AssignVehicle(squad.Squad.Id, vehicleId));

		SquadOperationResult result = m_Commands.Execute(
			SquadOperationRequest.RemoveVehicleFromMission(vehicleId));

		Assert.That(result.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(result.Validation.HasCode(SquadValidationCode.VehicleAssignedToSquad), Is.True);
		Assert.That(m_Mission.ContainsVehicle(vehicleId), Is.True);
	}

	[Test]
	public void RemoveUnitsFromMission_BlockedWhenUnitInVehicle()
	{
		SquadFixture squad = CreateSquadWithMissionUnits(1);
		m_Editability.Set(squad.Units[0], SquadUnitEditability.InVehicle);

		SquadOperationResult result = m_Commands.Execute(
			SquadOperationRequest.RemoveUnitsFromMission(squad.Units));

		Assert.That(result.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(result.Validation.HasCode(SquadValidationCode.UnitIsInVehicle), Is.True);
		Assert.That(m_Mission.ContainsUnit(squad.Units[0]), Is.True);
	}

	[Test]
	public void UndoRedo_RestoresMissionRosterWithSquads()
	{
		List<UnitId> units = CreateFreeUnits(3);
		Assert.That(m_Commands.Execute(
			SquadOperationRequest.CreateSquad(units)).IsSuccess, Is.True);
		Assert.That(m_Mission.UnitCount, Is.EqualTo(3));

		Assert.That(m_Commands.Undo().IsSuccess, Is.True);
		Assert.That(m_Mission.UnitCount, Is.EqualTo(0));
		Assert.That(m_Repository.Count, Is.EqualTo(0));

		Assert.That(m_Commands.Redo().IsSuccess, Is.True);
		Assert.That(m_Mission.UnitCount, Is.EqualTo(3));
		Assert.That(m_Repository.Count, Is.EqualTo(1));
	}

	[Test]
	public void RemoveFromMission_ThenUndo_RestoresMissionAndSquadMembership()
	{
		SquadFixture squad = CreateSquadWithMissionUnits(2);

		Assert.That(m_Commands.Execute(
			SquadOperationRequest.RemoveUnitsFromMission(new[] { squad.Units[0] })).IsSuccess,
			Is.True);
		Assert.That(m_Mission.ContainsUnit(squad.Units[0]), Is.False);

		Assert.That(m_Commands.Undo().IsSuccess, Is.True);
		Assert.That(m_Mission.ContainsUnit(squad.Units[0]), Is.True);
		Assert.That(m_Repository.TryGetMembership(squad.Units[0], out SquadMembership membership), Is.True);
		Assert.That(membership.SquadId, Is.EqualTo(squad.Squad.Id));
	}

	private SquadFixture CreateSquadWithMissionUnits(params int[] _sizes)
	{
		List<UnitId> units = CreateFreeUnits(Sum(_sizes));
		SquadOperationResult result = m_Commands.Execute(
			SquadOperationRequest.CreateSquad(units));
		Assert.That(result.IsSuccess, Is.True);

		SquadDefinition squad = m_Repository.GetSquadAt(0);
		SquadFixture fixture = new SquadFixture();
		fixture.Squad = squad;
		fixture.Units.AddRange(units);
		return fixture;
	}

	private static int Sum(int[] _values)
	{
		int total = 0;
		for (int i = 0; i < _values.Length; i++)
			total += _values[i];
		return total;
	}

	private static List<UnitId> CreateFreeUnits(int _count)
	{
		List<UnitId> units = new List<UnitId>(_count);
		for (int i = 0; i < _count; i++)
			units.Add(UnitId.New());
		return units;
	}

	private sealed class SquadFixture
	{
		public SquadDefinition Squad;
		public readonly List<UnitId> Units = new List<UnitId>();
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
}
