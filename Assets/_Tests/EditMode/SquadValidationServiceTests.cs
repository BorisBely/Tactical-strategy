using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class SquadValidationServiceTests
{
	private SquadRulesConfig m_Rules;
	private SquadRepository m_Repository;

	[SetUp]
	public void SetUp()
	{
		m_Rules = ScriptableObject.CreateInstance<SquadRulesConfig>();
		m_Repository = new SquadRepository();
	}

	[TearDown]
	public void TearDown()
	{
		m_Repository.Clear();
		Object.DestroyImmediate(m_Rules);
	}

	[Test]
	public void EmptyDraft_ProducesWarningOnly()
	{
		m_Repository.AddSquad();
		SquadValidationResult result = Validate();

		Assert.That(result.HasErrors, Is.False);
		Assert.That(result.HasWarnings, Is.True);
		Assert.That(result.HasCode(SquadValidationCode.EmptyDraft), Is.True);
	}

	[Test]
	public void SubgroupLimitExceeded_ProducesError()
	{
		m_Rules.MaxSubgroupsPerSquad = 2;
		SquadDefinition squad = m_Repository.AddSquad();
		m_Repository.AddSubgroup(squad.Id);
		m_Repository.AddSubgroup(squad.Id);
		m_Repository.AddSubgroup(squad.Id);

		SquadValidationResult result = Validate();

		Assert.That(result.HasErrors, Is.True);
		Assert.That(result.HasCode(SquadValidationCode.SubgroupLimitExceeded), Is.True);
	}

	[Test]
	public void SquadUnitLimitExceeded_ProducesError()
	{
		m_Rules.MaxUnitsPerSubgroup = 4;
		m_Rules.MaxSubgroupsPerSquad = 3;
		m_Rules.MaxUnitsPerSquad = 9;
		SquadDefinition squad = m_Repository.AddSquad();
		AddSubgroupWithUnits(squad, 4);
		AddSubgroupWithUnits(squad, 4);
		AddSubgroupWithUnits(squad, 2);

		SquadValidationResult result = Validate();

		Assert.That(result.HasCode(SquadValidationCode.SquadUnitLimitExceeded), Is.True);
	}

	[Test]
	public void SquadLimitExceeded_ProducesError()
	{
		m_Rules.MaxSquads = 1;
		m_Repository.AddSquad();
		m_Repository.AddSquad();

		SquadValidationResult result = Validate();

		Assert.That(result.HasCode(SquadValidationCode.SquadLimitExceeded), Is.True);
	}

	[Test]
	public void EmbarkedWithoutVehicle_ProducesError()
	{
		SquadDefinition squad = m_Repository.AddSquad();
		squad.Deployment = DeploymentMode.Embarked;

		SquadValidationResult result = Validate();

		Assert.That(result.HasCode(SquadValidationCode.DeploymentRequiresVehicle), Is.True);
		Assert.That(result.HasErrors, Is.True);
	}

	[Test]
	public void DeploymentPointWithoutPoint_ProducesWarning()
	{
		SquadDefinition squad = m_Repository.AddSquad();
		squad.Deployment = DeploymentMode.DeploymentPoint;

		SquadValidationResult result = Validate();

		Assert.That(result.HasCode(SquadValidationCode.MissingDeploymentPoint), Is.True);
		Assert.That(result.HasCode(SquadValidationCode.DeploymentRequiresVehicle), Is.False);
	}

	[Test]
	public void DuplicateDisplayNumber_ProducesError()
	{
		m_Repository.AddSquad(1);
		m_Repository.AddSquad(1);

		SquadValidationResult result = Validate();

		Assert.That(result.HasCode(SquadValidationCode.DuplicateDisplayNumber), Is.True);
	}

	[Test]
	public void CapacityWarn_ProducesWarning()
	{
		m_Rules.VehicleCapacityPolicy = VehicleCapacityPolicy.Warn;
		SquadDefinition squad = CreateActiveSquad(3);
		VehicleId vehicleId = VehicleId.New();
		m_Repository.TryAssignVehicle(squad.Id, vehicleId);

		FakeCapacityProvider provider = new FakeCapacityProvider();
		provider.Set(vehicleId, 2);
		SquadValidationResult result = Validate(provider);

		Assert.That(result.HasCode(SquadValidationCode.NotEnoughVehicleSeats), Is.True);
		Assert.That(result.HasErrors, Is.False);
	}

	[Test]
	public void CapacityStrict_ProducesError()
	{
		m_Rules.VehicleCapacityPolicy = VehicleCapacityPolicy.Strict;
		SquadDefinition squad = CreateActiveSquad(3);
		VehicleId vehicleId = VehicleId.New();
		m_Repository.TryAssignVehicle(squad.Id, vehicleId);

		FakeCapacityProvider provider = new FakeCapacityProvider();
		provider.Set(vehicleId, 2);
		SquadValidationResult result = Validate(provider);

		Assert.That(result.HasCode(SquadValidationCode.NotEnoughVehicleSeats), Is.True);
		Assert.That(result.HasErrors, Is.True);
	}

	[Test]
	public void CapacityIgnore_ProducesNoCapacityIssue()
	{
		m_Rules.VehicleCapacityPolicy = VehicleCapacityPolicy.Ignore;
		SquadDefinition squad = CreateActiveSquad(3);
		VehicleId vehicleId = VehicleId.New();
		m_Repository.TryAssignVehicle(squad.Id, vehicleId);

		FakeCapacityProvider provider = new FakeCapacityProvider();
		provider.Set(vehicleId, 2);
		SquadValidationResult result = Validate(provider);

		Assert.That(result.HasCode(SquadValidationCode.NotEnoughVehicleSeats), Is.False);
		Assert.That(result.HasCode(SquadValidationCode.EmbarkedCapacityExceeded), Is.False);
	}

	[Test]
	public void EmbarkedCapacityShortage_IsErrorEvenWithWarnPolicy()
	{
		m_Rules.VehicleCapacityPolicy = VehicleCapacityPolicy.Warn;
		SquadDefinition squad = CreateActiveSquad(3);
		squad.Deployment = DeploymentMode.Embarked;
		VehicleId vehicleId = VehicleId.New();
		m_Repository.TryAssignVehicle(squad.Id, vehicleId);

		FakeCapacityProvider provider = new FakeCapacityProvider();
		provider.Set(vehicleId, 2);
		SquadValidationResult result = Validate(provider);

		Assert.That(result.HasCode(SquadValidationCode.EmbarkedCapacityExceeded), Is.True);
		Assert.That(result.HasErrors, Is.True);
	}

	[Test]
	public void ValidSquad_ProducesNoIssues()
	{
		SquadDefinition squad = m_Repository.AddSquad();
		squad.Lifecycle = SquadLifecycleState.Active;
		AddSubgroupWithUnits(squad, 4);
		AddSubgroupWithUnits(squad, 1);
		VehicleId vehicleId = VehicleId.New();
		m_Repository.TryAssignVehicle(squad.Id, vehicleId);

		FakeCapacityProvider provider = new FakeCapacityProvider();
		provider.Set(vehicleId, 6);
		SquadValidationResult result = Validate(provider);

		Assert.That(result.IssueCount, Is.EqualTo(0));
	}

	private SquadDefinition CreateActiveSquad(int _unitCount)
	{
		SquadDefinition squad = m_Repository.AddSquad();
		squad.Lifecycle = SquadLifecycleState.Active;
		AddSubgroupWithUnits(squad, _unitCount);
		return squad;
	}

	private SubgroupDefinition AddSubgroupWithUnits(SquadDefinition _squad, int _unitCount)
	{
		SubgroupDefinition subgroup = m_Repository.AddSubgroup(_squad.Id);
		for (int i = 0; i < _unitCount; i++)
			m_Repository.TryAddUnit(_squad.Id, subgroup.Id, UnitId.New());

		return subgroup;
	}

	private SquadValidationResult Validate(IVehicleCapacityProvider _provider = null)
	{
		return new SquadValidationService(m_Rules, _provider).Validate(m_Repository);
	}

	private sealed class FakeCapacityProvider : IVehicleCapacityProvider
	{
		private readonly Dictionary<VehicleId, int> m_Capacities = new Dictionary<VehicleId, int>();

		public void Set(VehicleId _vehicleId, int _capacity)
		{
			m_Capacities[_vehicleId] = _capacity;
		}

		public bool TryGetCapacity(VehicleId _vehicleId, out int _capacity)
		{
			return m_Capacities.TryGetValue(_vehicleId, out _capacity);
		}
	}
}
