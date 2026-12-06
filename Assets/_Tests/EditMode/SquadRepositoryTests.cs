using System.Collections.Generic;
using NUnit.Framework;

public sealed class SquadRepositoryTests
{
	private SquadRepository m_Repository;

	[SetUp]
	public void SetUp()
	{
		m_Repository = new SquadRepository();
	}

	[TearDown]
	public void TearDown()
	{
		m_Repository.Clear();
	}

	[Test]
	public void AddSquad_UsesSmallestFreeDisplayNumber()
	{
		SquadDefinition first = m_Repository.AddSquad();
		SquadDefinition second = m_Repository.AddSquad();

		Assert.That(first.DisplayNumber, Is.EqualTo(1));
		Assert.That(second.DisplayNumber, Is.EqualTo(2));

		m_Repository.RemoveSquad(first.Id);
		SquadDefinition third = m_Repository.AddSquad();

		Assert.That(third.DisplayNumber, Is.EqualTo(1));
		Assert.That(second.DisplayNumber, Is.EqualTo(2));
	}

	[Test]
	public void TryAddUnit_RejectsPlacementInSecondSquad()
	{
		SquadDefinition first = m_Repository.AddSquad();
		SubgroupDefinition firstSubgroup = m_Repository.AddSubgroup(first.Id);
		SquadDefinition second = m_Repository.AddSquad();
		SubgroupDefinition secondSubgroup = m_Repository.AddSubgroup(second.Id);
		UnitId unitId = UnitId.New();

		Assert.That(m_Repository.TryAddUnit(first.Id, firstSubgroup.Id, unitId), Is.True);
		Assert.That(m_Repository.TryAddUnit(second.Id, secondSubgroup.Id, unitId), Is.False);
		Assert.That(m_Repository.TryGetMembership(unitId, out SquadMembership membership), Is.True);
		Assert.That(membership.SquadId, Is.EqualTo(first.Id));
		Assert.That(m_Repository.TryValidateIntegrity(out string error), Is.True, error);
	}

	[Test]
	public void TryMoveUnit_MovesBetweenSubgroupsAndKeepsTargetOrder()
	{
		SquadDefinition squad = m_Repository.AddSquad();
		SubgroupDefinition source = m_Repository.AddSubgroup(squad.Id);
		SubgroupDefinition target = m_Repository.AddSubgroup(squad.Id);
		UnitId unitOne = UnitId.New();
		UnitId unitTwo = UnitId.New();
		UnitId unitThree = UnitId.New();

		m_Repository.TryAddUnit(squad.Id, source.Id, unitOne);
		m_Repository.TryAddUnit(squad.Id, source.Id, unitTwo);
		m_Repository.TryAddUnit(squad.Id, target.Id, unitThree);

		Assert.That(m_Repository.TryMoveUnit(unitOne, squad.Id, target.Id, 0), Is.True);
		Assert.That(target.UnitIds, Is.EqualTo(new[] { unitOne, unitThree }));
		Assert.That(source.UnitIds, Is.EqualTo(new[] { unitTwo }));
		Assert.That(m_Repository.TryGetMembership(unitOne, out SquadMembership membership), Is.True);
		Assert.That(membership.SubgroupId, Is.EqualTo(target.Id));
		Assert.That(m_Repository.TryValidateIntegrity(out string error), Is.True, error);
	}

	[Test]
	public void TryMoveUnit_WithinSameSubgroup_Reorders()
	{
		SquadDefinition squad = m_Repository.AddSquad();
		SubgroupDefinition subgroup = m_Repository.AddSubgroup(squad.Id);
		UnitId unitOne = UnitId.New();
		UnitId unitTwo = UnitId.New();
		UnitId unitThree = UnitId.New();

		m_Repository.TryAddUnit(squad.Id, subgroup.Id, unitOne);
		m_Repository.TryAddUnit(squad.Id, subgroup.Id, unitTwo);
		m_Repository.TryAddUnit(squad.Id, subgroup.Id, unitThree);

		Assert.That(m_Repository.TryMoveUnit(unitThree, squad.Id, subgroup.Id, 0), Is.True);
		Assert.That(subgroup.UnitIds, Is.EqualTo(new[] { unitThree, unitOne, unitTwo }));
	}

	[Test]
	public void RemoveSubgroup_RemovesUnitMembership()
	{
		SquadDefinition squad = m_Repository.AddSquad();
		SubgroupDefinition first = m_Repository.AddSubgroup(squad.Id);
		SubgroupDefinition second = m_Repository.AddSubgroup(squad.Id);
		UnitId unitOne = UnitId.New();
		UnitId unitTwo = UnitId.New();
		UnitId unitThree = UnitId.New();

		m_Repository.TryAddUnit(squad.Id, first.Id, unitOne);
		m_Repository.TryAddUnit(squad.Id, first.Id, unitTwo);
		m_Repository.TryAddUnit(squad.Id, second.Id, unitThree);

		Assert.That(m_Repository.RemoveSubgroup(squad.Id, first.Id), Is.True);
		Assert.That(m_Repository.ContainsUnit(unitOne), Is.False);
		Assert.That(m_Repository.ContainsUnit(unitTwo), Is.False);
		Assert.That(m_Repository.ContainsUnit(unitThree), Is.True);
		Assert.That(m_Repository.TryValidateIntegrity(out string error), Is.True, error);
	}

	[Test]
	public void RemoveSquad_CleansMembershipAndVehicleIndex()
	{
		SquadDefinition squad = m_Repository.AddSquad();
		SubgroupDefinition subgroup = m_Repository.AddSubgroup(squad.Id);
		UnitId unitId = UnitId.New();
		VehicleId vehicleId = VehicleId.New();

		m_Repository.TryAddUnit(squad.Id, subgroup.Id, unitId);
		Assert.That(m_Repository.TryAssignVehicle(squad.Id, vehicleId), Is.True);

		Assert.That(m_Repository.RemoveSquad(squad.Id), Is.True);
		Assert.That(m_Repository.Count, Is.EqualTo(0));
		Assert.That(m_Repository.ContainsUnit(unitId), Is.False);
		Assert.That(m_Repository.TryGetSquadForVehicle(vehicleId, out _), Is.False);
		Assert.That(m_Repository.TryValidateIntegrity(out string error), Is.True, error);
	}

	[Test]
	public void TryAssignVehicle_RejectsSecondSquad()
	{
		SquadDefinition first = m_Repository.AddSquad();
		SquadDefinition second = m_Repository.AddSquad();
		VehicleId vehicleId = VehicleId.New();

		Assert.That(m_Repository.TryAssignVehicle(first.Id, vehicleId), Is.True);
		Assert.That(m_Repository.TryAssignVehicle(second.Id, vehicleId), Is.False);
		Assert.That(m_Repository.TryGetSquadForVehicle(vehicleId, out SquadId owner), Is.True);
		Assert.That(owner, Is.EqualTo(first.Id));
	}

	[Test]
	public void TryAssignVehicle_ReplacesPreviousVehicleOfSameSquad()
	{
		SquadDefinition squad = m_Repository.AddSquad();
		VehicleId firstVehicle = VehicleId.New();
		VehicleId secondVehicle = VehicleId.New();

		Assert.That(m_Repository.TryAssignVehicle(squad.Id, firstVehicle), Is.True);
		Assert.That(m_Repository.TryAssignVehicle(squad.Id, secondVehicle), Is.True);
		Assert.That(m_Repository.TryGetSquadForVehicle(firstVehicle, out _), Is.False);
		Assert.That(m_Repository.TryGetSquadForVehicle(secondVehicle, out SquadId owner), Is.True);
		Assert.That(owner, Is.EqualTo(squad.Id));
		Assert.That(m_Repository.TryValidateIntegrity(out string error), Is.True, error);
	}

	[Test]
	public void MoveSubgroup_ChangesSubgroupOrder()
	{
		SquadDefinition squad = m_Repository.AddSquad();
		SubgroupDefinition first = m_Repository.AddSubgroup(squad.Id);
		SubgroupDefinition second = m_Repository.AddSubgroup(squad.Id);
		SubgroupDefinition third = m_Repository.AddSubgroup(squad.Id);

		Assert.That(m_Repository.MoveSubgroup(squad.Id, third.Id, 0), Is.True);

		Assert.That(squad.Subgroups[0].Id, Is.EqualTo(third.Id));
		Assert.That(squad.Subgroups[1].Id, Is.EqualTo(first.Id));
		Assert.That(squad.Subgroups[2].Id, Is.EqualTo(second.Id));
	}

	[Test]
	public void GetUnits_ReturnsUnitsInSubgroupOrder()
	{
		SquadDefinition squad = m_Repository.AddSquad();
		SubgroupDefinition first = m_Repository.AddSubgroup(squad.Id);
		SubgroupDefinition second = m_Repository.AddSubgroup(squad.Id);
		UnitId firstUnit = UnitId.New();
		UnitId secondUnit = UnitId.New();
		UnitId thirdUnit = UnitId.New();

		m_Repository.TryAddUnit(squad.Id, first.Id, firstUnit);
		m_Repository.TryAddUnit(squad.Id, first.Id, secondUnit);
		m_Repository.TryAddUnit(squad.Id, second.Id, thirdUnit);

		List<UnitId> units = new List<UnitId>();
		m_Repository.GetUnits(squad.Id, units);

		Assert.That(units, Is.EqualTo(new[] { firstUnit, secondUnit, thirdUnit }));
	}

	[Test]
	public void TryAddUnit_SameSubgroupTwice_Rejected()
	{
		SquadDefinition squad = m_Repository.AddSquad();
		SubgroupDefinition subgroup = m_Repository.AddSubgroup(squad.Id);
		UnitId unitId = UnitId.New();

		Assert.That(m_Repository.TryAddUnit(squad.Id, subgroup.Id, unitId), Is.True);
		Assert.That(m_Repository.TryAddUnit(squad.Id, subgroup.Id, unitId), Is.False);
		Assert.That(subgroup.UnitCount, Is.EqualTo(1));
	}

	[Test]
	public void TryMoveUnit_UnknownUnit_Rejected()
	{
		SquadDefinition squad = m_Repository.AddSquad();
		SubgroupDefinition subgroup = m_Repository.AddSubgroup(squad.Id);

		Assert.That(m_Repository.TryMoveUnit(UnitId.New(), squad.Id, subgroup.Id, 0), Is.False);
		Assert.That(m_Repository.TryValidateIntegrity(out string error), Is.True, error);
	}
}
