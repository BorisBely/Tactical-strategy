using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

public sealed class CampProfileSquadSaveTests
{
	private string m_TempRoot;

	[SetUp]
	public void SetUp()
	{
		m_TempRoot = Path.Combine(
			Path.GetTempPath(),
			"MyProject001_CampProfileSquadSaveTests",
			System.Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(m_TempRoot);
	}

	[TearDown]
	public void TearDown()
	{
		try
		{
			if (Directory.Exists(m_TempRoot))
				Directory.Delete(m_TempRoot, true);
		}
		catch
		{
		}
	}

	[Test]
	public void ProfileSchema_CurrentVersionIsTwo_WithSquadBlock()
	{
		Assert.That(ProfileSchema.CurrentVersion, Is.EqualTo(2));
		var profile = new ProfileSaveData();
		Assert.That(profile.schemaVersion, Is.EqualTo(2));
		Assert.That(profile.squads, Is.Not.Null);
		Assert.That(profile.squads.squads, Is.Empty);
	}

	[Test]
	public void ProfileFileStorage_MigratesVersionOne_ToVersionTwoWithEmptySquadBlock()
	{
		string storageRoot = Path.Combine(m_TempRoot, "Slots");
		var storage = new ProfileFileStorage(storageRoot);
		var legacy = new ProfileSaveData
		{
			schemaVersion = 1,
			profileId = "legacy-slot",
			meta = new ProfileMetaData { displayName = "Legacy" },
			squads = null
		};
		string profileDirectory = Path.Combine(storageRoot, "legacy-slot");
		Directory.CreateDirectory(profileDirectory);
		File.WriteAllText(
			Path.Combine(profileDirectory, "profile.json"),
			JsonUtility.ToJson(legacy),
			System.Text.Encoding.UTF8);

		ProfileLoadResult result = storage.Load("legacy-slot");
		Assert.That(result.Success, Is.True, result.Error);
		Assert.That(result.Profile, Is.Not.Null);
		Assert.That(result.Profile.schemaVersion, Is.EqualTo(2));
		Assert.That(result.Profile.squads, Is.Not.Null);
		Assert.That(result.Profile.squads.schemaVersion, Is.EqualTo(SquadPersistenceService.CurrentSchemaVersion));
		Assert.That(result.Profile.squads.squads, Is.Empty);
		Assert.That(result.Profile.squads.missionUnitIds, Is.Empty);
		Assert.That(result.Profile.squads.missionVehicleIds, Is.Empty);
		Assert.That(result.Profile.squads.vehicleSeats, Is.Empty);
	}

	[Test]
	public void ProfileFileStorage_RoundTripsFullSquadBlock()
	{
		string storageRoot = Path.Combine(m_TempRoot, "RoundTrip");
		var storage = new ProfileFileStorage(storageRoot);
		string squadId = SquadId.New().ToString();
		string subgroupA = SubgroupId.New().ToString();
		string subgroupB = SubgroupId.New().ToString();
		string passengerId = SquadId.New().ToString();
		string unitA = UnitId.New().ToString();
		string unitB = UnitId.New().ToString();
		string vehicleId = VehicleId.New().ToString();
		string missionFreeUnit = UnitId.New().ToString();

		var profile = new ProfileSaveData
		{
			schemaVersion = ProfileSchema.CurrentVersion,
			profileId = "with-squads",
			meta = new ProfileMetaData { displayName = "With squads" },
			squads = new SquadSaveData
			{
				schemaVersion = SquadPersistenceService.CurrentSchemaVersion,
				squads = new List<SquadSaveSquadData>
				{
					new SquadSaveSquadData
					{
						id = squadId,
						displayNumber = 3,
						displayName = "Отряд 3",
						hotkey = "3",
						vehicleId = vehicleId,
						deployment = (int)DeploymentMode.NearVehicle,
						lifecycle = (int)SquadLifecycleState.Active,
						colorR = 10,
						colorG = 20,
						colorB = 30,
						colorA = 255,
						iconId = 4,
						passengerSquadId = passengerId,
						subgroups = new List<SquadSaveSubgroupData>
						{
							new SquadSaveSubgroupData
							{
								id = subgroupA,
								displayName = "A",
								unitIds = new List<string> { unitA, unitB }
							},
							new SquadSaveSubgroupData
							{
								id = subgroupB,
								displayName = "B",
								unitIds = new List<string>()
							}
						}
					}
				},
				missionUnitIds = new List<string> { unitA, unitB, missionFreeUnit },
				missionVehicleIds = new List<string> { vehicleId },
				vehicleSeats = new List<SquadSaveVehicleSeatData>
				{
					new SquadSaveVehicleSeatData
					{
						vehicleId = vehicleId,
						seatId = (int)VehicleSeatId.Driver,
						unitId = unitA
					}
				}
			}
		};

		Assert.That(storage.Save(profile), Is.True);
		ProfileLoadResult result = storage.Load("with-squads");
		Assert.That(result.Success, Is.True, result.Error);
		Assert.That(result.Profile, Is.Not.Null);
		SquadSaveData saved = result.Profile.squads;
		Assert.That(saved, Is.Not.Null);
		Assert.That(saved.squads.Count, Is.EqualTo(1));
		Assert.That(saved.squads[0].id, Is.EqualTo(squadId));
		Assert.That(saved.squads[0].displayNumber, Is.EqualTo(3));
		Assert.That(saved.squads[0].vehicleId, Is.EqualTo(vehicleId));
		Assert.That(saved.squads[0].passengerSquadId, Is.EqualTo(passengerId));
		Assert.That(saved.squads[0].subgroups.Count, Is.EqualTo(2));
		Assert.That(saved.squads[0].subgroups[0].id, Is.EqualTo(subgroupA));
		Assert.That(saved.squads[0].subgroups[0].unitIds, Is.EqualTo(new[] { unitA, unitB }));
		Assert.That(saved.squads[0].subgroups[1].unitIds, Is.Empty);
		Assert.That(saved.missionUnitIds, Is.EqualTo(new[] { unitA, unitB, missionFreeUnit }));
		Assert.That(saved.missionVehicleIds, Is.EqualTo(new[] { vehicleId }));
		Assert.That(saved.vehicleSeats.Count, Is.EqualTo(1));
		Assert.That(saved.vehicleSeats[0].seatId, Is.EqualTo((int)VehicleSeatId.Driver));
		Assert.That(saved.vehicleSeats[0].unitId, Is.EqualTo(unitA));
	}

	[Test]
	public void ProfileSaveDataCopy_CloneForSlot_KeepsSquadBlock()
	{
		string unitId = UnitId.New().ToString();
		var profile = new ProfileSaveData
		{
			profileId = "source",
			squads = new SquadSaveData
			{
				squads = new List<SquadSaveSquadData>
				{
					new SquadSaveSquadData
					{
						id = SquadId.New().ToString(),
						displayNumber = 2,
						subgroups = new List<SquadSaveSubgroupData>
						{
							new SquadSaveSubgroupData
							{
								id = SubgroupId.New().ToString(),
								unitIds = new List<string> { unitId }
							}
						}
					}
				}
			}
		};

		ProfileSaveData clone = ProfileSaveDataCopy.CloneForSlot(profile, "target", "Slot");
		Assert.That(clone, Is.Not.Null);
		Assert.That(clone.profileId, Is.EqualTo("target"));
		Assert.That(clone.squads, Is.Not.Null);
		Assert.That(clone.squads.squads.Count, Is.EqualTo(1));
		Assert.That(clone.squads.squads[0].displayNumber, Is.EqualTo(2));
		Assert.That(clone.squads.squads[0].subgroups[0].unitIds, Is.EqualTo(new[] { unitId }));
	}

	[Test]
	public void ProfileSchema_Migrate_VersionOne_NullSquads_CreatesBlock()
	{
		var profile = new ProfileSaveData { schemaVersion = 1, squads = null };
		ProfileSchema.Migrate(profile);
		Assert.That(profile.schemaVersion, Is.EqualTo(2));
		Assert.That(profile.squads, Is.Not.Null);
		Assert.That(profile.squads.squads, Is.Empty);
	}
}
