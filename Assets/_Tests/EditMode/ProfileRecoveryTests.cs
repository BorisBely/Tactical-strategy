using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class ProfileRecoveryTests
{
	private const string c_CatalogPath = "Assets/GameData/Catalogs/GameDataCatalog.asset";
	private const string c_DefaultsPath = "Assets/GameData/Profile/NewGameDefaults.asset";

	private GameDataCatalog m_Catalog;
	private NewGameDefaults m_Defaults;
	private string m_TempRoot;
	private GameObject m_ServiceObject;

	[SetUp]
	public void SetUp()
	{
		ProfileRecoveryState.Reset();
		m_Catalog = AssetDatabase.LoadAssetAtPath<GameDataCatalog>(c_CatalogPath);
		m_Defaults = AssetDatabase.LoadAssetAtPath<NewGameDefaults>(c_DefaultsPath);
		Assert.That(m_Catalog, Is.Not.Null);
		Assert.That(m_Defaults, Is.Not.Null);

		m_TempRoot = Path.Combine(
			Path.GetTempPath(),
			"MyProject001_ProfileRecoveryTests",
			Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(m_TempRoot);
	}

	[TearDown]
	public void TearDown()
	{
		if (m_ServiceObject != null)
			UnityEngine.Object.DestroyImmediate(m_ServiceObject);
		m_ServiceObject = null;
		ProfileRecoveryState.Reset();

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
	public void UnresolvedReference_CreatesPlaceholderAndBlocksSave()
	{
		GameProfileService service = CreateService();
		NewGameProfileResult created = service.CreateNewGame();
		Assert.That(created.Success, Is.True, created.Error);
		Assert.That(ProfileRecoveryState.IsSaveBlocked, Is.False);

		ProfileSaveData profile = service.ActiveProfile;
		Assert.That(profile.units[0].loadout.bagItems.Count, Is.GreaterThan(0));
		ItemInstanceData missing = profile.units[0].loadout.bagItems[0];
		string itemInstanceId = missing.itemInstanceId;
		Assert.That(itemInstanceId, Is.Not.Null.And.Not.Empty);
		missing.definitionId = "missing.definition.id";
		Assert.That(service.Storage.Save(profile), Is.True);
		string profileId = profile.profileId;

		UnityEngine.Object.DestroyImmediate(service.gameObject);
		m_ServiceObject = null;

		GameProfileService reloaded = CreateService();
		ProfileLoadResult load = reloaded.TryLoadActiveProfile();
		Assert.That(load.Success, Is.True, load.Error);
		Assert.That(ProfileRecoveryState.HasUnresolved, Is.True);
		Assert.That(ProfileRecoveryState.UnresolvedCount, Is.GreaterThan(0));
		Assert.That(ProfileRecoveryState.IsSaveBlocked, Is.True);
		Assert.That(reloaded.IsSaveBlocked, Is.True);
		Assert.That(reloaded.SaveNow(), Is.False);

		ProfileLoadResult disk = reloaded.Storage.Load(profileId);
		Assert.That(disk.Success, Is.True, disk.Error);
		Assert.That(disk.Profile.units[0].loadout.bagItems[0].definitionId, Is.EqualTo("missing.definition.id"));

		ItemInstanceData dto = reloaded.ActiveProfile.units[0].loadout.bagItems[0];
		var serializer = new ProfileItemStateSerializer(m_Catalog);
		Assert.That(serializer.TryRestoreSlot(dto, out InventorySlotRuntimeData slot, true), Is.True);
		Assert.That(slot.Definition, Is.Not.Null);
		Assert.That(slot.Definition.IsUnresolvedPlaceholder, Is.True);
		Assert.That(slot.Definition.GetLocalizedDisplayName(), Does.Contain("missing.definition.id"));
		Assert.That(slot.ItemInstanceId, Is.EqualTo(itemInstanceId));
		Assert.That(dto.definitionId, Is.EqualTo("missing.definition.id"));
		Assert.That(new ProfileItemStateSerializer(m_Catalog).TryRestoreSlot(dto, out _, false), Is.False);

		Assert.That(reloaded.CreateNewGame().Success, Is.True);
		Assert.That(ProfileRecoveryState.IsSaveBlocked, Is.False);
		Assert.That(reloaded.SaveNow(), Is.True);
	}

	[Test]
	public void CorruptMainProfile_FallsBackToBackupAndBlocksSave()
	{
		GameProfileService service = CreateService();
		NewGameProfileResult created = service.CreateNewGame();
		Assert.That(created.Success, Is.True, created.Error);
		string profileId = service.ActiveProfile.profileId;

		Assert.That(service.SaveNow(), Is.True);
		service.ActiveProfile.meta.displayName = "Second save";
		Assert.That(service.SaveNow(), Is.True);
		Assert.That(service.Storage.HasBackup(profileId), Is.True);

		string mainPath = service.Storage.GetProfilePath(profileId);
		string backupPath = service.Storage.GetBackupPath(profileId);
		File.WriteAllText(mainPath, "{ corrupt");

		UnityEngine.Object.DestroyImmediate(service.gameObject);
		m_ServiceObject = null;

		GameProfileService reloaded = CreateService();
		ProfileLoadResult load = reloaded.TryLoadActiveProfile();
		Assert.That(load.Success, Is.True, load.Error);
		Assert.That(load.UsedBackup, Is.True);
		Assert.That(ProfileRecoveryState.UsedBackup, Is.True);
		Assert.That(ProfileRecoveryState.IsSaveBlocked, Is.True);
		Assert.That(reloaded.ActiveProfile.meta.displayName, Is.EqualTo("Default Campaign"));
		Assert.That(reloaded.SaveNow(), Is.False);
		Assert.That(File.ReadAllText(mainPath), Is.EqualTo("{ corrupt"));

		ProfileLoadResult backup = reloaded.LoadBackup(profileId);
		Assert.That(backup.Success, Is.True, backup.Error);
		Assert.That(backup.UsedBackup, Is.True);
		Assert.That(File.Exists(backupPath), Is.True);
		Assert.That(File.ReadAllText(mainPath), Does.Contain("schemaVersion"));
		Assert.That(ProfileRecoveryState.UsedBackup, Is.False);
		Assert.That(reloaded.SaveNow(), Is.True);
	}

	private GameProfileService CreateService()
	{
		m_ServiceObject = new GameObject("GameProfileService");
		var service = m_ServiceObject.AddComponent<GameProfileService>();
		service.Configure(m_Catalog, m_Defaults, m_TempRoot);
		return service;
	}
}
