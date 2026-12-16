using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class ProfileStorageTests
{
	private const string c_CatalogPath = "Assets/GameData/Catalogs/GameDataCatalog.asset";
	private const string c_DefaultsPath = "Assets/GameData/Profile/NewGameDefaults.asset";

	private GameDataCatalog m_Catalog;
	private NewGameDefaults m_Defaults;
	private string m_TempRoot;
	private readonly List<GameObject> m_Created = new List<GameObject>();

	[SetUp]
	public void SetUp()
	{
		m_Catalog = AssetDatabase.LoadAssetAtPath<GameDataCatalog>(c_CatalogPath);
		m_Defaults = AssetDatabase.LoadAssetAtPath<NewGameDefaults>(c_DefaultsPath);
		Assert.That(m_Catalog, Is.Not.Null);
		Assert.That(m_Defaults, Is.Not.Null);

		m_TempRoot = Path.Combine(
			Path.GetTempPath(),
			"MyProject001_ProfileStorageTests",
			Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(m_TempRoot);
		m_Created.Clear();
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Created.Count; i++)
		{
			if (m_Created[i] != null)
				UnityEngine.Object.DestroyImmediate(m_Created[i]);
		}

		m_Created.Clear();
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
	public void NewGameProfileFactory_CreatesStartingRosterAndTemplates()
	{
		NewGameProfileResult result = NewGameProfileFactory.Create(m_Defaults, m_Catalog);

		Assert.That(result.Success, Is.True, result.Error);
		Assert.That(result.Profile, Is.Not.Null);
		Assert.That(result.Profile.profileId, Is.Not.Empty);
		Assert.That(result.Profile.units.Count, Is.EqualTo(24));
		Assert.That(result.Profile.vehicles.Count, Is.EqualTo(3));
		Assert.That(result.Profile.templates.Count, Is.EqualTo(24));
		Assert.That(result.Profile.availableEquipmentDefinitionIds.Count, Is.GreaterThan(0));
		Assert.That(result.Profile.units[0].unitId, Is.Not.Empty);
		Assert.That(result.Profile.units[0].templateId, Is.Not.Empty);
		Assert.That(result.Profile.units[0].loadout.mainHand.definitionId, Is.Not.Empty);
		Assert.That(result.Profile.units[0].loadout.mainHand.itemInstanceId, Is.Not.Empty);
		Assert.That(result.Profile.units[0].condition.isDead, Is.False);
		Assert.That(result.Profile.units[0].condition.armorDurability, Is.GreaterThan(0f));
	}

	[Test]
	public void ProfileFileStorage_SaveLoad_RoundTrip()
	{
		NewGameProfileResult created = NewGameProfileFactory.Create(m_Defaults, m_Catalog);
		Assert.That(created.Success, Is.True, created.Error);

		var storage = new ProfileFileStorage(m_TempRoot);
		Assert.That(storage.Save(created.Profile), Is.True);
		Assert.That(File.Exists(storage.GetProfilePath(created.Profile.profileId)), Is.True);

		ProfileLoadResult loaded = storage.Load(created.Profile.profileId);
		Assert.That(loaded.Success, Is.True, loaded.Error);
		Assert.That(loaded.UsedBackup, Is.False);
		Assert.That(loaded.Profile.profileId, Is.EqualTo(created.Profile.profileId));
		Assert.That(loaded.Profile.units.Count, Is.EqualTo(created.Profile.units.Count));
		Assert.That(loaded.Profile.templates.Count, Is.EqualTo(created.Profile.templates.Count));
		Assert.That(loaded.Profile.units[0].loadout.mainHand.itemInstanceId,
			Is.EqualTo(created.Profile.units[0].loadout.mainHand.itemInstanceId));
	}

	[Test]
	public void ProfileFileStorage_CorruptMain_LoadsPreviousBackup()
	{
		NewGameProfileResult created = NewGameProfileFactory.Create(m_Defaults, m_Catalog);
		Assert.That(created.Success, Is.True, created.Error);
		var storage = new ProfileFileStorage(m_TempRoot);
		Assert.That(storage.Save(created.Profile), Is.True);

		created.Profile.meta.displayName = "Second save";
		Assert.That(storage.Save(created.Profile), Is.True);
		Assert.That(File.Exists(storage.GetBackupPath(created.Profile.profileId)), Is.True);

		File.WriteAllText(storage.GetProfilePath(created.Profile.profileId), "{ corrupt");
		ProfileLoadResult loaded = storage.Load(created.Profile.profileId);
		Assert.That(loaded.Success, Is.True, loaded.Error);
		Assert.That(loaded.UsedBackup, Is.True);
		Assert.That(loaded.Profile.meta.displayName, Is.EqualTo("Default Campaign"));
	}

	[Test]
	public void ProfileFileStorage_RejectsUnsupportedSchema()
	{
		NewGameProfileResult created = NewGameProfileFactory.Create(m_Defaults, m_Catalog);
		Assert.That(created.Success, Is.True, created.Error);
		created.Profile.schemaVersion = 999;

		var storage = new ProfileFileStorage(m_TempRoot);
		Assert.That(storage.Save(created.Profile), Is.True);
		ProfileLoadResult loaded = storage.Load(created.Profile.profileId);
		Assert.That(loaded.Success, Is.False);
		Assert.That(loaded.Error, Does.Contain("schema"));
	}

	[Test]
	public void GameProfileService_NewGameAndContinue_UseActiveProfile()
	{
		GameProfileService first = CreateService();
		NewGameProfileResult created = first.CreateNewGame();
		Assert.That(created.Success, Is.True, created.Error);
		Assert.That(first.ActiveProfile, Is.Not.Null);
		string profileId = first.ActiveProfile.profileId;
		Assert.That(first.SaveNow(), Is.True);

		UnityEngine.Object.DestroyImmediate(first.gameObject);

		GameProfileService second = CreateService();
		ProfileLoadResult loaded = second.TryLoadActiveProfile();
		Assert.That(loaded.Success, Is.True, loaded.Error);
		Assert.That(second.ActiveProfile, Is.Not.Null);
		Assert.That(second.ActiveProfile.profileId, Is.EqualTo(profileId));
		Assert.That(second.ActiveProfile.units.Count, Is.EqualTo(24));
	}

	private GameProfileService CreateService()
	{
		var root = new GameObject("GameProfileService");
		m_Created.Add(root);
		var service = root.AddComponent<GameProfileService>();
		service.Configure(m_Catalog, m_Defaults, m_TempRoot);
		return service;
	}
}
