using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class ProfileSlotsTests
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
		ProfileRecoveryState.Reset();
		m_Catalog = AssetDatabase.LoadAssetAtPath<GameDataCatalog>(c_CatalogPath);
		m_Defaults = AssetDatabase.LoadAssetAtPath<NewGameDefaults>(c_DefaultsPath);
		Assert.That(m_Catalog, Is.Not.Null);
		Assert.That(m_Defaults, Is.Not.Null);

		m_TempRoot = Path.Combine(
			Path.GetTempPath(),
			"MyProject001_ProfileSlotsTests",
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
	public void ProfileFileStorage_ListSlots_ReturnsSortedLoadableSlotsAndSkipsInvalid()
	{
		var storage = new ProfileFileStorage(m_TempRoot);
		CreateSlot(storage, "slot_a", "Alpha", "2026-01-01T10:00:00.0000000Z");
		CreateSlot(storage, "slot_b", "Beta", "2026-02-01T10:00:00.0000000Z");

		ProfileSaveData backupSlot = CreateSlot(storage, "slot_c", "Gamma", "2026-03-01T10:00:00.0000000Z");
		backupSlot.meta.displayName = "Gamma Backup";
		Assert.That(storage.Save(backupSlot), Is.True);
		File.WriteAllText(storage.GetProfilePath("slot_c"), "{ corrupt", new UTF8Encoding(false));

		string brokenDirectory = Path.Combine(m_TempRoot, "broken_slot");
		Directory.CreateDirectory(brokenDirectory);
		File.WriteAllText(Path.Combine(brokenDirectory, "profile.json"), "{ not json", new UTF8Encoding(false));

		Directory.CreateDirectory(Path.Combine(m_TempRoot, "empty_slot"));
		File.WriteAllText(storage.GetActiveProfilePath(), "slot_a", new UTF8Encoding(false));

		ProfileSaveData mismatched = NewGameProfileFactory.Create(m_Defaults, m_Catalog, "other_id", "Mismatch").Profile;
		string mismatchDirectory = Path.Combine(m_TempRoot, "mismatch_slot");
		Directory.CreateDirectory(mismatchDirectory);
		File.WriteAllText(Path.Combine(mismatchDirectory, "profile.json"), JsonUtility.ToJson(mismatched), new UTF8Encoding(false));

		List<ProfileSlotInfo> slots = storage.ListSlots();

		Assert.That(slots.Count, Is.EqualTo(3));
		Assert.That(slots[0].ProfileId, Is.EqualTo("slot_c"));
		Assert.That(slots[0].DisplayName, Is.EqualTo("Gamma"));
		Assert.That(slots[0].UsedBackup, Is.True);
		Assert.That(slots[1].ProfileId, Is.EqualTo("slot_b"));
		Assert.That(slots[1].UsedBackup, Is.False);
		Assert.That(slots[2].ProfileId, Is.EqualTo("slot_a"));
		Assert.That(slots[2].DisplayName, Is.EqualTo("Alpha"));
		Assert.That(slots[0].LastPlayedUtcValue, Is.GreaterThan(slots[1].LastPlayedUtcValue));
		Assert.That(slots[1].LastPlayedUtcValue, Is.GreaterThan(slots[2].LastPlayedUtcValue));
	}

	[Test]
	public void GameProfileService_LoadProfile_PersistsActiveSlot_AndFailedLoadKeepsCurrentState()
	{
		GameProfileService service = CreateService();
		Assert.That(service.CreateNewGame("slot_a", "Alpha").Success, Is.True);
		Assert.That(service.SaveNow(), Is.True);
		Assert.That(service.CreateNewGame("slot_b", "Beta").Success, Is.True);
		Assert.That(service.SaveNow(), Is.True);

		ProfileLoadResult loaded = service.LoadProfile("slot_a");
		Assert.That(loaded.Success, Is.True, loaded.Error);
		Assert.That(service.ActiveProfile.profileId, Is.EqualTo("slot_a"));
		Assert.That(service.Storage.LoadActiveProfileId(), Is.EqualTo("slot_a"));

		ProfileRecoveryState.SetLoadInfo(true, "blocked-for-test");
		ProfileLoadResult failed = service.LoadProfile("missing_slot");
		Assert.That(failed.Success, Is.False);
		Assert.That(service.ActiveProfile.profileId, Is.EqualTo("slot_a"));
		Assert.That(service.Storage.LoadActiveProfileId(), Is.EqualTo("slot_a"));
		Assert.That(ProfileRecoveryState.IsSaveBlocked, Is.True);
		Assert.That(ProfileRecoveryState.LoadError, Is.EqualTo("blocked-for-test"));
		ProfileRecoveryState.Reset();

		UnityEngine.Object.DestroyImmediate(service.gameObject);
		GameProfileService reloaded = CreateService();
		ProfileLoadResult active = reloaded.TryLoadActiveProfile();
		Assert.That(active.Success, Is.True, active.Error);
		Assert.That(reloaded.ActiveProfile.profileId, Is.EqualTo("slot_a"));
		Assert.That(reloaded.ActiveProfile.meta.displayName, Is.EqualTo("Alpha"));
	}

	[Test]
	public void GameProfileService_CreateNewGameInExistingSlot_OverwritesSlotAndKeepsBackup()
	{
		GameProfileService service = CreateService();
		Assert.That(service.CreateNewGame("slot_a", "Alpha").Success, Is.True);
		Assert.That(service.SaveNow(), Is.True);

		NewGameProfileResult overwritten = service.CreateNewGame("slot_a", "Alpha");
		Assert.That(overwritten.Success, Is.True, overwritten.Error);
		Assert.That(service.ActiveProfile.profileId, Is.EqualTo("slot_a"));
		Assert.That(service.ActiveProfile.meta.displayName, Is.EqualTo("Alpha"));
		Assert.That(service.ActiveProfile.units.Count, Is.EqualTo(24));
		Assert.That(service.Storage.LoadActiveProfileId(), Is.EqualTo("slot_a"));
		Assert.That(service.Storage.HasBackup("slot_a"), Is.True);

		var actions = new PauseMenuSessionActions();
		string firstNewName = actions.BuildNewSlotName(service);
		Assert.That(firstNewName, Is.Not.Empty);
		Assert.That(service.CreateNewGame(firstNewName, firstNewName).Success, Is.True);
		string secondNewName = actions.BuildNewSlotName(service);
		Assert.That(secondNewName, Is.Not.Empty);
		Assert.That(secondNewName, Is.Not.EqualTo(firstNewName));
		Assert.That(secondNewName, Is.Not.EqualTo("Alpha"));
	}

	[Test]
	public void PauseMenuSessionActions_SaveLoadNewDelete_EnforceSlotRules()
	{
		GameProfileService service = CreateService();
		Assert.That(service.CreateNewGame("slot_a", "Alpha").Success, Is.True);
		Assert.That(service.SaveNow(), Is.True);

		GameObject captureObject = new GameObject("PauseMenuCaptureTest");
		m_Created.Add(captureObject);
		CampProfileCaptureService capture = captureObject.AddComponent<CampProfileCaptureService>();
		capture.Configure(service, null, m_Catalog, 0.75f);
		var actions = new PauseMenuSessionActions();

		Assert.That(actions.CanUseProfileActions(service, capture, out string _), Is.True);
		Assert.That(actions.CanUseProfileActions(service, null, out string reason), Is.False);
		Assert.That(reason, Is.Not.Empty);

		service.ActiveProfile.meta.displayName = "Changed";
		PauseMenuOperationResult save = actions.TrySave(service, capture);
		Assert.That(save.Success, Is.True, save.Message);
		ProfileLoadResult reload = service.Storage.Load("slot_a");
		Assert.That(reload.Success, Is.True, reload.Error);
		Assert.That(reload.Profile.meta.displayName, Is.EqualTo("Changed"));

		PauseMenuOperationResult deleteCurrent = actions.TryDeleteSlot(service, "slot_a", service.ActiveProfile.profileId);
		Assert.That(deleteCurrent.Success, Is.False);
		Assert.That(service.Storage.HasProfile("slot_a"), Is.True);

		Assert.That(service.CreateNewGame("slot_b", "Beta").Success, Is.True);
		Assert.That(service.SaveNow(), Is.True);
		PauseMenuOperationResult load = actions.TryLoad(service, "slot_a");
		Assert.That(load.Success, Is.True, load.Message);
		Assert.That(service.ActiveProfile.profileId, Is.EqualTo("slot_a"));
		Assert.That(service.ActiveProfile.meta.displayName, Is.EqualTo("Changed"));

		PauseMenuOperationResult deleteOther = actions.TryDeleteSlot(service, "slot_b", service.ActiveProfile.profileId);
		Assert.That(deleteOther.Success, Is.True, deleteOther.Message);
		Assert.That(service.Storage.HasProfile("slot_b"), Is.False);

		PauseMenuOperationResult newSlot = actions.TryCreateNewGame(service, capture, null);
		Assert.That(newSlot.Success, Is.True, newSlot.Message);
		string createdId = service.ActiveProfile.profileId;
		Assert.That(createdId, Is.Not.EqualTo("slot_a"));

		PauseMenuOperationResult overwrite = actions.TryCreateNewGame(service, capture, new ProfileSlotInfo
		{
			ProfileId = "slot_a",
			DisplayName = "Alpha"
		});
		Assert.That(overwrite.Success, Is.True, overwrite.Message);
		Assert.That(service.ActiveProfile.profileId, Is.EqualTo("slot_a"));
		Assert.That(service.ActiveProfile.meta.displayName, Is.EqualTo("Alpha"));
	}

	[Test]
	public void GameProfileService_SaveActiveProfileToSlot_CopiesIntoNewAndOverwritesExistingWithBackup()
	{
		GameProfileService service = CreateService();
		Assert.That(service.CreateNewGame("slot_a", "Alpha").Success, Is.True);
		Assert.That(service.ActiveProfile.units.Count, Is.GreaterThan(0));
		service.ActiveProfile.units[0].callsign = "Original";
		Assert.That(service.SaveNow(), Is.True);

		service.ActiveProfile.units[0].callsign = "CopyOne";
		Assert.That(service.SaveActiveProfileToSlot(null, "Campaign Copy", out string newError), Is.True, newError);
		string newSlotId = service.ActiveProfile.profileId;
		Assert.That(newSlotId, Is.Not.EqualTo("slot_a"));
		Assert.That(service.ActiveProfile.meta.displayName, Is.EqualTo("Campaign Copy"));
		Assert.That(service.Storage.LoadActiveProfileId(), Is.EqualTo(newSlotId));
		ProfileLoadResult newSlot = service.Storage.Load(newSlotId);
		Assert.That(newSlot.Success, Is.True, newSlot.Error);
		Assert.That(newSlot.Profile.units[0].callsign, Is.EqualTo("CopyOne"));
		ProfileLoadResult sourceSlot = service.Storage.Load("slot_a");
		Assert.That(sourceSlot.Success, Is.True, sourceSlot.Error);
		Assert.That(sourceSlot.Profile.units[0].callsign, Is.EqualTo("Original"));

		service.ActiveProfile.units[0].callsign = "CopyTwo";
		Assert.That(service.SaveActiveProfileToSlot("slot_a", "Alpha", out string overwriteError), Is.True, overwriteError);
		Assert.That(service.ActiveProfile.profileId, Is.EqualTo("slot_a"));
		Assert.That(service.ActiveProfile.meta.displayName, Is.EqualTo("Alpha"));
		Assert.That(service.Storage.LoadActiveProfileId(), Is.EqualTo("slot_a"));
		Assert.That(service.Storage.HasBackup("slot_a"), Is.True);
		ProfileLoadResult overwritten = service.Storage.Load("slot_a");
		Assert.That(overwritten.Success, Is.True, overwritten.Error);
		Assert.That(overwritten.Profile.units[0].callsign, Is.EqualTo("CopyTwo"));
		ProfileLoadResult previousNewSlot = service.Storage.Load(newSlotId);
		Assert.That(previousNewSlot.Success, Is.True, previousNewSlot.Error);
		Assert.That(previousNewSlot.Profile.units[0].callsign, Is.EqualTo("CopyOne"));
	}

	[Test]
	public void GameProfileService_SaveActiveProfileToSlot_HasNoSlotLimit_AndFailedSaveKeepsActiveSlot()
	{
		GameProfileService service = CreateService();
		Assert.That(service.CreateNewGame("slot_a", "Alpha").Success, Is.True);
		Assert.That(service.SaveNow(), Is.True);

		const int extraSlots = 12;
		for (int i = 1; i <= extraSlots; i++)
		{
			service.ActiveProfile.units[0].callsign = $"Copy{i}";
			Assert.That(service.SaveActiveProfileToSlot(null, $"Campaign {i}", out string error), Is.True, error);
		}

		List<ProfileSlotInfo> slots = service.Storage.ListSlots();
		Assert.That(slots.Count, Is.EqualTo(extraSlots + 1));
		string activeId = service.ActiveProfile.profileId;
		Assert.That(service.ActiveProfile.meta.displayName, Is.EqualTo($"Campaign {extraSlots}"));
		ProfileLoadResult last = service.Storage.Load(activeId);
		Assert.That(last.Success, Is.True, last.Error);
		Assert.That(last.Profile.units[0].callsign, Is.EqualTo($"Copy{extraSlots}"));

		File.WriteAllText(Path.Combine(m_TempRoot, "blocked_target"), "not a directory", new UTF8Encoding(false));
		LogAssert.Expect(LogType.Error, new Regex("ProfileFileStorage: failed to save profile"));
		ProfileSaveData beforeFailure = service.ActiveProfile;
		Assert.That(service.SaveActiveProfileToSlot("blocked_target", "Broken", out string failureError), Is.False);
		Assert.That(failureError, Is.Not.Empty);
		Assert.That(service.ActiveProfile, Is.SameAs(beforeFailure));
		Assert.That(service.ActiveProfile.profileId, Is.EqualTo(activeId));
		Assert.That(service.Storage.LoadActiveProfileId(), Is.EqualTo(activeId));
	}

	[Test]
	public void PauseMenuSessionActions_TrySaveToSlot_NewAndExistingTargets()
	{
		GameProfileService service = CreateService();
		Assert.That(service.CreateNewGame("slot_a", "Alpha").Success, Is.True);
		Assert.That(service.SaveNow(), Is.True);

		GameObject captureObject = new GameObject("PauseMenuCaptureSaveAsTest");
		m_Created.Add(captureObject);
		CampProfileCaptureService capture = captureObject.AddComponent<CampProfileCaptureService>();
		capture.Configure(service, null, m_Catalog, 0.75f);
		var actions = new PauseMenuSessionActions();

		service.ActiveProfile.units[0].callsign = "SessionNew";
		PauseMenuOperationResult newSlot = actions.TrySaveToSlot(service, capture, null);
		Assert.That(newSlot.Success, Is.True, newSlot.Message);
		Assert.That(capture.IsDirty, Is.False);
		string firstNewId = service.ActiveProfile.profileId;
		Assert.That(firstNewId, Is.Not.EqualTo("slot_a"));
		Assert.That(newSlot.Message, Does.Contain(service.ActiveProfile.meta.displayName));

		service.ActiveProfile.units[0].callsign = "SessionOverwrite";
		PauseMenuOperationResult overwrite = actions.TrySaveToSlot(service, capture, new ProfileSlotInfo
		{
			ProfileId = "slot_a",
			DisplayName = "Alpha"
		});
		Assert.That(overwrite.Success, Is.True, overwrite.Message);
		Assert.That(service.ActiveProfile.profileId, Is.EqualTo("slot_a"));
		Assert.That(service.Storage.HasBackup("slot_a"), Is.True);
		ProfileLoadResult copied = service.Storage.Load(firstNewId);
		Assert.That(copied.Success, Is.True, copied.Error);
		Assert.That(copied.Profile.units[0].callsign, Is.EqualTo("SessionNew"));

		ProfileRecoveryState.SetLoadInfo(true, "blocked-for-test");
		PauseMenuOperationResult blocked = actions.TrySaveToSlot(service, capture, null);
		Assert.That(blocked.Success, Is.False);
		Assert.That(service.ActiveProfile.profileId, Is.EqualTo("slot_a"));
		ProfileRecoveryState.Reset();
	}

	private GameProfileService CreateService()
	{
		var root = new GameObject("GameProfileService");
		m_Created.Add(root);
		var service = root.AddComponent<GameProfileService>();
		service.Configure(m_Catalog, m_Defaults, m_TempRoot);
		return service;
	}

	private ProfileSaveData CreateSlot(ProfileFileStorage _storage, string _id, string _name, string _lastPlayedUtc)
	{
		ProfileSaveData profile = NewGameProfileFactory.Create(m_Defaults, m_Catalog, _id, _name).Profile;
		Assert.That(profile, Is.Not.Null);
		profile.meta.lastPlayedUtc = _lastPlayedUtc;
		Assert.That(_storage.Save(profile), Is.True);
		return profile;
	}
}
