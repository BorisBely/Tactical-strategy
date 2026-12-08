using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

public sealed class SquadPersistenceServiceTests
{
	private SquadRulesConfig m_Rules;
	private SquadRepository m_Repository;
	private SquadPersistenceService m_Service;

	[SetUp]
	public void SetUp()
	{
		m_Rules = ScriptableObject.CreateInstance<SquadRulesConfig>();
		m_Repository = new SquadRepository();
		m_Service = new SquadPersistenceService(m_Rules);
	}

	[TearDown]
	public void TearDown()
	{
		m_Repository.Clear();
		Object.DestroyImmediate(m_Rules);
	}

	[Test]
	public void CaptureAndLoad_PreservesIdsOrderCompositionVehicleAndDeployment()
	{
		SquadFixture squad = CreateSquad(2, 1);
		VehicleId vehicleId = VehicleId.New();
		m_Repository.TryAssignVehicle(squad.Squad.Id, vehicleId);
		squad.Squad.DisplayName = "Alpha";
		squad.Squad.Deployment = DeploymentMode.NearVehicle;
		squad.Squad.Lifecycle = SquadLifecycleState.Active;

		SquadSaveData data = m_Service.Capture(m_Repository);
		SquadLoadResult result = m_Service.Load(data);

		Assert.That(result.Success, Is.True);
		Assert.That(result.Snapshot, Is.Not.Null);

		SquadRepository loaded = new SquadRepository();
		SquadPersistenceService.Apply(loaded, result);

		Assert.That(loaded.Count, Is.EqualTo(1));
		SquadDefinition restored = loaded.GetSquadAt(0);
		Assert.That(restored.Id, Is.EqualTo(squad.Squad.Id));
		Assert.That(restored.DisplayNumber, Is.EqualTo(squad.Squad.DisplayNumber));
		Assert.That(restored.DisplayName, Is.EqualTo("Alpha"));
		Assert.That(restored.Deployment, Is.EqualTo(DeploymentMode.NearVehicle));
		Assert.That(restored.AssignedVehicle.HasValue, Is.True);
		Assert.That(restored.AssignedVehicle.Value, Is.EqualTo(vehicleId));
		Assert.That(restored.SubgroupCount, Is.EqualTo(2));
		Assert.That(restored.Subgroups[0].Id, Is.EqualTo(squad.Subgroups[0].Id));
		Assert.That(restored.Subgroups[0].UnitIds, Is.EqualTo(squad.UnitsBySubgroup[0]));
		Assert.That(restored.Subgroups[1].UnitIds, Is.EqualTo(squad.UnitsBySubgroup[1]));

		loaded.Clear();
	}

	[Test]
	public void CaptureAndLoad_PreservesTransportLinkAndSeats()
	{
		SquadFixture host = CreateSquad(2, 1);
		SquadFixture guest = CreateSquad(2, 1);
		VehicleId vehicleId = VehicleId.New();
		m_Repository.TryAssignVehicle(host.Squad.Id, vehicleId);
		Assert.That(m_Repository.TryAttachPassenger(host.Squad.Id, guest.Squad.Id), Is.True);

		m_Repository.VehicleSeats.Assign(vehicleId, VehicleSeatId.Driver, host.UnitsBySubgroup[0][0]);
		m_Repository.VehicleSeats.Assign(vehicleId, VehicleSeatId.Commander, host.UnitsBySubgroup[0][1]);
		m_Repository.VehicleSeats.Assign(vehicleId, VehicleSeatId.Gunner, host.UnitsBySubgroup[1][0]);
		m_Repository.VehicleSeats.Assign(vehicleId, VehicleSeatId.RearLeft, guest.UnitsBySubgroup[0][0]);
		m_Repository.VehicleSeats.Assign(vehicleId, VehicleSeatId.RearCenter, guest.UnitsBySubgroup[0][1]);
		m_Repository.VehicleSeats.Assign(vehicleId, VehicleSeatId.RearRight, guest.UnitsBySubgroup[1][0]);

		SquadLoadResult result = m_Service.Load(m_Service.Capture(m_Repository));

		Assert.That(result.Success, Is.True);
		SquadRepository loaded = new SquadRepository();
		SquadPersistenceService.Apply(loaded, result);

		Assert.That(loaded.TryGetPassengerSquad(host.Squad.Id, out SquadId restoredGuest), Is.True);
		Assert.That(restoredGuest, Is.EqualTo(guest.Squad.Id));
		Assert.That(loaded.TryGetTransportHost(guest.Squad.Id, out SquadId restoredHost), Is.True);
		Assert.That(restoredHost, Is.EqualTo(host.Squad.Id));
		Assert.That(loaded.VehicleSeats.CountVehicle(vehicleId), Is.EqualTo(6));
		Assert.That(
			loaded.VehicleSeats.TryGetSeatUnit(vehicleId, VehicleSeatId.Driver, out UnitId driver),
			Is.True);
		Assert.That(driver, Is.EqualTo(host.UnitsBySubgroup[0][0]));

		loaded.Clear();
	}

	[Test]
	public void JsonRoundTrip_RestoresSameStructure()
	{
		SquadFixture squad = CreateSquad(1, 1);
		squad.Squad.Visuals.Color = new Color32(10, 20, 30, 255);
		squad.Squad.Visuals.IconId = 4;

		string json = m_Service.ToJson(m_Repository);
		SquadLoadResult result = m_Service.LoadFromJson(json);

		Assert.That(result.Success, Is.True);
		SquadRepository loaded = new SquadRepository();
		SquadPersistenceService.Apply(loaded, result);

		SquadDefinition restored = loaded.GetSquadAt(0);
		Assert.That(restored.Id, Is.EqualTo(squad.Squad.Id));
		Assert.That(restored.Visuals.Color.r, Is.EqualTo(10));
		Assert.That(restored.Visuals.Color.g, Is.EqualTo(20));
		Assert.That(restored.Visuals.Color.b, Is.EqualTo(30));
		Assert.That(restored.Visuals.IconId, Is.EqualTo(4));
		Assert.That(restored.UnitCount, Is.EqualTo(2));

		loaded.Clear();
	}

	[Test]
	public void Capture_SkipsEmptySubgroups()
	{
		SquadDefinition squad = m_Repository.AddSquad();
		m_Repository.AddSubgroup(squad.Id);
		SubgroupDefinition filled = m_Repository.AddSubgroup(squad.Id);
		m_Repository.TryAddUnit(squad.Id, filled.Id, UnitId.New());

		SquadSaveData data = m_Service.Capture(m_Repository);

		Assert.That(data.squads.Count, Is.EqualTo(1));
		Assert.That(data.squads[0].subgroups.Count, Is.EqualTo(1));
		Assert.That(data.squads[0].subgroups[0].id, Is.EqualTo(filled.Id.ToString()));
	}

	[Test]
	public void CaptureAndLoad_PreservesMissionFreeUnitsAndVehicles()
	{
		SquadFixture squad = CreateSquad(1);
		MissionRosterState mission = new MissionRosterState();
		mission.AddUnit(squad.Units[0]);
		UnitId freeUnit = UnitId.New();
		mission.AddUnit(freeUnit);
		VehicleId freeVehicle = VehicleId.New();
		mission.AddVehicle(freeVehicle);

		SquadSaveData data = m_Service.Capture(m_Repository, mission);
		SquadLoadResult result = m_Service.Load(data);

		Assert.That(result.Success, Is.True);
		Assert.That(result.MissionSnapshot.UnitIds, Is.EquivalentTo(new[] { squad.Units[0], freeUnit }));
		Assert.That(result.MissionSnapshot.VehicleIds, Is.EquivalentTo(new[] { freeVehicle }));
	}

	[Test]
	public void Load_SquadUnitMissingFromMission_Rejected()
	{
		SquadSaveData data = new SquadSaveData();
		string unitId = UnitId.New().ToString();
		SquadSaveSquadData squad = CreateSaveSquad(1, 1, unitId);
		data.squads.Add(squad);

		SquadLoadResult result = m_Service.Load(data);

		Assert.That(result.Success, Is.False);
		Assert.That(result.HasCode(SquadPersistenceCode.MissionInvariantViolation), Is.True);
	}

	[Test]
	public void Load_InvalidDeploymentEnum_Rejected()
	{
		SquadSaveData data = new SquadSaveData();
		string unitId = UnitId.New().ToString();
		SquadSaveSquadData squad = CreateSaveSquad(1, 1, unitId);
		squad.deployment = 999;
		data.squads.Add(squad);
		FillMission(data);

		SquadLoadResult result = m_Service.Load(data);

		Assert.That(result.Success, Is.False);
		Assert.That(result.HasCode(SquadPersistenceCode.InvalidDeployment), Is.True);
	}
	[Test]
	public void Load_DuplicateUnitId_Rejected()
	{
		UnitId unitId = UnitId.New();
		SquadSaveData data = new SquadSaveData();
		data.squads.Add(CreateSaveSquad(1, 1, unitId.ToString()));
		data.squads.Add(CreateSaveSquad(2, 1, unitId.ToString()));
		FillMission(data);

		SquadLoadResult result = m_Service.Load(data);

		Assert.That(result.Success, Is.False);
		Assert.That(result.HasCode(SquadPersistenceCode.DuplicateUnitId), Is.True);
		Assert.That(result.Snapshot, Is.Null);
	}

	[Test]
	public void Load_SubgroupLimitAgainstCurrentRules_Rejected()
	{
		m_Rules.MaxSubgroupsPerSquad = 2;
		SquadSaveData data = new SquadSaveData();
		SquadSaveSquadData squad = CreateSaveSquad(1, 1);
		squad.subgroups.Add(CreateSaveSubgroup(UnitId.New().ToString()));
		squad.subgroups.Add(CreateSaveSubgroup(UnitId.New().ToString()));
		squad.subgroups.Add(CreateSaveSubgroup(UnitId.New().ToString()));
		data.squads.Add(squad);
		FillMission(data);

		SquadLoadResult result = m_Service.Load(data);

		Assert.That(result.Success, Is.False);
		Assert.That(result.HasCode(SquadPersistenceCode.SubgroupLimitExceeded), Is.True);
	}

	[Test]
	public void Load_DuplicateVehicleAssignment_Rejected()
	{
		VehicleId vehicleId = VehicleId.New();
		SquadSaveData data = new SquadSaveData();
		SquadSaveSquadData first = CreateSaveSquad(1, 1, UnitId.New().ToString());
		first.vehicleId = vehicleId.ToString();
		SquadSaveSquadData second = CreateSaveSquad(2, 1, UnitId.New().ToString());
		second.vehicleId = vehicleId.ToString();
		data.squads.Add(first);
		data.squads.Add(second);
		FillMission(data);

		SquadLoadResult result = m_Service.Load(data);

		Assert.That(result.Success, Is.False);
		Assert.That(result.HasCode(SquadPersistenceCode.DuplicateVehicleAssignment), Is.True);
	}

	[Test]
	public void Load_UnsupportedVersion_Rejected()
	{
		SquadSaveData data = new SquadSaveData { schemaVersion = 99 };
		data.squads.Add(CreateSaveSquad(1, 1, UnitId.New().ToString()));

		SquadLoadResult result = m_Service.Load(data);

		Assert.That(result.Success, Is.False);
		Assert.That(result.HasCode(SquadPersistenceCode.UnsupportedVersion), Is.True);
	}

	[Test]
	public void Load_MissingUnitReference_IsWarningButKeepsComposition()
	{
		m_Service = new SquadPersistenceService(m_Rules, _unitId => false);
		SquadSaveData data = new SquadSaveData();
		string unitId = UnitId.New().ToString();
		data.squads.Add(CreateSaveSquad(1, 1, unitId));
		FillMission(data);

		SquadLoadResult result = m_Service.Load(data);

		Assert.That(result.Success, Is.True);
		Assert.That(result.HasCode(SquadPersistenceCode.MissingUnitReference), Is.True);
		Assert.That(result.Snapshot.Squads[0].Subgroups[0].UnitIds.Count, Is.EqualTo(1));
	}

	[Test]
	public void Load_InvalidGuid_Rejected()
	{
		SquadSaveData data = new SquadSaveData();
		SquadSaveSquadData squad = CreateSaveSquad(1, 1, "not-a-guid");
		data.squads.Add(squad);
		FillMission(data);

		SquadLoadResult result = m_Service.Load(data);

		Assert.That(result.Success, Is.False);
		Assert.That(result.HasCode(SquadPersistenceCode.InvalidUnitId), Is.True);
	}

	[Test]
	public void SaveToFile_AndLoadFromFile_RoundTrip()
	{
		CreateSquad(1, 1);
		string path = Path.Combine(Path.GetTempPath(), $"squads_test_{UnitId.New()}.json");

		try
		{
			Assert.That(m_Service.SaveToFile(m_Repository, path, out string error), Is.True, error);
			Assert.That(File.Exists(path), Is.True);

			SquadLoadResult result = m_Service.LoadFromFile(path);
			Assert.That(result.Success, Is.True);
			Assert.That(result.Snapshot.Squads.Count, Is.EqualTo(1));
		}
		finally
		{
			if (File.Exists(path))
				File.Delete(path);
		}
	}

	private static void FillMission(SquadSaveData _data)
	{
		for (int i = 0; i < _data.squads.Count; i++)
		{
			SquadSaveSquadData squad = _data.squads[i];
			for (int j = 0; j < squad.subgroups.Count; j++)
			{
				SquadSaveSubgroupData subgroup = squad.subgroups[j];
				for (int k = 0; k < subgroup.unitIds.Count; k++)
					_data.missionUnitIds.Add(subgroup.unitIds[k]);
			}

			if (!string.IsNullOrWhiteSpace(squad.vehicleId))
				_data.missionVehicleIds.Add(squad.vehicleId);
		}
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

	private static SquadSaveSquadData CreateSaveSquad(int _displayNumber, int _subgroupCount, params string[] _unitIds)
	{
		SquadSaveSquadData squad = new SquadSaveSquadData
		{
			id = SquadId.New().ToString(),
			displayNumber = _displayNumber,
			deployment = (int)DeploymentMode.MissionDefault,
			lifecycle = (int)SquadLifecycleState.Active,
			colorR = 255,
			colorG = 255,
			colorB = 255,
			colorA = 255
		};

		if (_unitIds == null || _unitIds.Length == 0)
		{
			SquadSaveSubgroupData empty = CreateSaveSubgroup();
			squad.subgroups.Add(empty);
			return squad;
		}

		int index = 0;
		for (int i = 0; i < _subgroupCount; i++)
		{
			SquadSaveSubgroupData subgroup = CreateSaveSubgroup();
			if (index < _unitIds.Length)
				subgroup.unitIds.Add(_unitIds[index++]);
			squad.subgroups.Add(subgroup);
		}

		return squad;
	}

	private static SquadSaveSubgroupData CreateSaveSubgroup(params string[] _unitIds)
	{
		SquadSaveSubgroupData subgroup = new SquadSaveSubgroupData
		{
			id = SubgroupId.New().ToString()
		};

		if (_unitIds != null)
		{
			for (int i = 0; i < _unitIds.Length; i++)
				subgroup.unitIds.Add(_unitIds[i]);
		}

		return subgroup;
	}

	private sealed class SquadFixture
	{
		public SquadDefinition Squad;
		public readonly List<SubgroupDefinition> Subgroups = new List<SubgroupDefinition>();
		public readonly List<UnitId> Units = new List<UnitId>();
		public List<UnitId>[] UnitsBySubgroup;
	}
}
