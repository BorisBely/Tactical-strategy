using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class BaseCampLegacyIntegrationPlayModeTests
{
	private const string c_ScenePath = "Assets/Scenes/BaseCamp.unity";
	private const string c_CatalogPath = "Assets/GameData/Catalogs/GameDataCatalog.asset";
	private const string c_AvailableLibraryPath = "Assets/GameData/Profile/AvailableEquipmentLibrary.asset";

	private string m_TempRoot;
	private GameDataCatalog m_Catalog;
	private CampMissionPrepProfileBridge m_Bridge;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		LogAssert.ignoreFailingMessages = true;
		ProfileRecoveryState.Reset();
		if (GameProfileService.Instance != null)
		{
			Object.Destroy(GameProfileService.Instance.gameObject);
			yield return null;
		}

		m_TempRoot = Path.Combine(
			Path.GetTempPath(),
			"MyProject001_BaseCampLegacyIntegrationTests",
			System.Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(m_TempRoot);
		CampMissionPrepProfileBridge.ProfileRootOverrideForTests = m_TempRoot;
		m_Catalog = AssetDatabase.LoadAssetAtPath<GameDataCatalog>(c_CatalogPath);
		Assert.That(m_Catalog, Is.Not.Null);

		SceneManager.LoadScene(c_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		m_Bridge = Object.FindAnyObjectByType<CampMissionPrepProfileBridge>(FindObjectsInactive.Include);
		Assert.That(m_Bridge, Is.Not.Null);
		for (int i = 0; i < 120 && !m_Bridge.IsInitialized; i++)
			yield return null;

		Assert.That(m_Bridge.IsInitialized, Is.True, "BaseCamp profile bridge did not initialize.");
	}

	[UnityTearDown]
	public IEnumerator TearDown()
	{
		if (MissionPrepScreenBindings.Instance != null)
			MissionPrepScreenBindings.Instance.SetMissionPrepWindowOpen(false);
		if (InventoryScreenBindings.Instance != null)
			InventoryScreenBindings.Instance.SetInventoryWindowOpen(false);

		CampMissionPrepProfileBridge.ProfileRootOverrideForTests = null;
		ProfileRecoveryState.Reset();
		LogAssert.ignoreFailingMessages = false;

		if (GameProfileService.Instance != null)
			Object.Destroy(GameProfileService.Instance.gameObject);

		yield return null;

		Scene scene = SceneManager.GetActiveScene();
		if (scene.IsValid() && scene.isLoaded)
		{
			GameObject[] roots = scene.GetRootGameObjects();
			for (int i = 0; i < roots.Length; i++)
			{
				if (roots[i] != null)
					Object.Destroy(roots[i]);
			}
		}

		yield return null;

		try
		{
			if (!string.IsNullOrWhiteSpace(m_TempRoot) && Directory.Exists(m_TempRoot))
				Directory.Delete(m_TempRoot, true);
		}
		catch
		{
		}
	}

	[UnityTest]
	public IEnumerator BaseCamp_BootstrapsProfileRoster_AndLegacyUiWindowsControlCameraAndInput()
	{
		LogAssert.ignoreFailingMessages = true;
		GameProfileService service = m_Bridge.GetComponentInChildren<GameProfileService>() ??
		                            GameProfileService.Instance;
		Assert.That(service, Is.Not.Null);
		ProfileSaveData profile = service.ActiveProfile;
		Assert.That(profile, Is.Not.Null);
		Assert.That(profile.units.Count, Is.EqualTo(24));
		Assert.That(profile.vehicles.Count, Is.EqualTo(3));
		Assert.That(profile.templates.Count, Is.EqualTo(24));

		CampRosterService roster = m_Bridge.GetComponentInChildren<CampRosterService>() ??
		                          Object.FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		MissionPrepSquadSpawner spawner = Object.FindAnyObjectByType<MissionPrepSquadSpawner>(FindObjectsInactive.Include);
		Assert.That(roster, Is.Not.Null);
		Assert.That(spawner, Is.Not.Null);
		Assert.That(roster.Units.Count, Is.EqualTo(24));
		Assert.That(roster.Vehicles.Count, Is.EqualTo(3));
		Assert.That(spawner.SpawnedUnits.Count, Is.EqualTo(24));
		Assert.That(spawner.SpawnedVehicles.Count, Is.EqualTo(3));
		Assert.That(spawner.UnitCells.Count, Is.EqualTo(24));
		Assert.That(spawner.UnitCells[0].BoundUnitRoot, Is.Not.Null);

		for (int i = 0; i < roster.Units.Count; i++)
		{
			GameObject unit = roster.Units[i];
			CampUnitIdentity identity = unit.GetComponent<CampUnitIdentity>();
			Assert.That(identity, Is.Not.Null);
			Assert.That(string.IsNullOrWhiteSpace(identity.UnitId), Is.False);

			CampUnitTemplateState templateState = unit.GetComponent<CampUnitTemplateState>();
			Assert.That(templateState, Is.Not.Null);
			Assert.That(string.IsNullOrWhiteSpace(templateState.TemplateId), Is.False);
			Assert.That(m_Bridge.FindTemplateIndex(templateState.TemplateId), Is.GreaterThanOrEqualTo(0));

			MissionPrepUnitPresetState presetState = unit.GetComponent<MissionPrepUnitPresetState>();
			Assert.That(presetState, Is.Not.Null);
			Assert.That(m_Bridge.Templates[presetState.PresetCatalogIndex].TemplateId, Is.EqualTo(templateState.TemplateId));
		}

		GameObject firstUnit = roster.Units[0];
		UnitProfileData firstData = profile.units.Find(_unit => _unit != null && _unit.unitId == firstUnit.GetComponent<CampUnitIdentity>().UnitId);
		Assert.That(firstData, Is.Not.Null);
		CharacterInventory firstInventory = firstUnit.GetComponentInChildren<CharacterInventory>(true);
		Assert.That(firstInventory, Is.Not.Null);
		Assert.That(firstInventory.MainHandEquipment.ItemInstanceId, Is.EqualTo(firstData.loadout.mainHand.itemInstanceId));

		MissionPrepSquadSpawner squadSpawner = spawner;
		MissionPrepScreenBindings screenBindings = MissionPrepScreenBindings.Instance;
		CampLegacyUiAdapter adapter = Object.FindAnyObjectByType<CampLegacyUiAdapter>(FindObjectsInactive.Include);
		CampCinematicCameraController cinematicCamera = Object.FindAnyObjectByType<CampCinematicCameraController>(FindObjectsInactive.Include);
		RtsUnitSelectionManager selection = RtsUnitSelectionManager.Instance;
		RtsSceneFlyCameraController rtsCamera = Object.FindAnyObjectByType<RtsSceneFlyCameraController>(FindObjectsInactive.Include);
		Assert.That(screenBindings, Is.Not.Null);
		Assert.That(adapter, Is.Not.Null);
		Assert.That(cinematicCamera, Is.Not.Null);
		Assert.That(selection, Is.Not.Null);
		Assert.That(rtsCamera, Is.Not.Null);

		RtsUnitMember firstMember = firstUnit.GetComponentInChildren<RtsUnitMember>(true);
		selection.SetSelection(new List<RtsUnitMember> { firstMember });
		yield return null;

		Vector3 initialRtsPosition = rtsCamera.transform.position;
		Quaternion initialRtsRotation = rtsCamera.transform.rotation;
		screenBindings.SetMissionPrepWindowOpen(true);
		yield return null;
		yield return null;

		Assert.That(screenBindings.IsMissionPrepOpen, Is.True);
		Assert.That(squadSpawner.SpawnedUnits.Count, Is.EqualTo(24), "Opening legacy U must not duplicate the profile roster.");
		Assert.That(adapter.IsLegacyWindowOpen, Is.True);
		Assert.That(selection.InputBlocked, Is.True);
		Assert.That(cinematicCamera.IsActive, Is.True);
		Assert.That(adapter.CurrentCameraTarget, Is.Not.Null);
		Assert.That(rtsCamera.enabled, Is.False);

		MissionPrepScreenController screen = Object.FindAnyObjectByType<MissionPrepScreenController>(FindObjectsInactive.Include);
		screen.SelectUnitForEditing(firstUnit);
		yield return null;
		yield return null;
		Assert.That(adapter.CurrentCameraTarget, Is.SameAs(firstUnit));

		yield return new WaitForSecondsRealtime(0.4f);

		InventoryScreenBindings inventoryBindings = InventoryScreenBindings.Instance;
		Assert.That(inventoryBindings, Is.Not.Null);
		inventoryBindings.SetInventoryWindowOpen(true);
		yield return null;
		yield return null;

		Assert.That(inventoryBindings.IsInventoryOpen, Is.True);
		Assert.That(screenBindings.IsMissionPrepOpen, Is.False);
		Assert.That(adapter.IsLegacyWindowOpen, Is.True);
		Assert.That(selection.InputBlocked, Is.True);
		Assert.That(cinematicCamera.IsActive, Is.False);
		Assert.That(cinematicCamera.Target, Is.Null);
		Assert.That(adapter.CurrentCameraTarget, Is.Null);
		Assert.That(rtsCamera.enabled, Is.True);
		Assert.That(Vector3.Distance(cinematicCamera.transform.position, initialRtsPosition), Is.GreaterThan(0.5f));
		Assert.That(Quaternion.Angle(cinematicCamera.transform.rotation, initialRtsRotation), Is.GreaterThan(1f));

		Vector3 poseDuringInventory = cinematicCamera.transform.position;
		Quaternion rotationDuringInventory = cinematicCamera.transform.rotation;
		yield return new WaitForSecondsRealtime(0.2f);
		Assert.That(Vector3.Distance(cinematicCamera.transform.position, poseDuringInventory), Is.LessThan(0.05f));
		Assert.That(Quaternion.Angle(cinematicCamera.transform.rotation, rotationDuringInventory), Is.LessThan(0.5f));

		inventoryBindings.SetInventoryWindowOpen(false);
		yield return null;
		yield return null;
		Assert.That(adapter.IsLegacyWindowOpen, Is.False);
		Assert.That(selection.InputBlocked, Is.False);
		Assert.That(cinematicCamera.IsActive, Is.False);
		Assert.That(rtsCamera.enabled, Is.True);
		Assert.That(Vector3.Distance(cinematicCamera.transform.position, poseDuringInventory), Is.LessThan(0.05f));
		Assert.That(Quaternion.Angle(cinematicCamera.transform.rotation, rotationDuringInventory), Is.LessThan(0.5f));
		Assert.That(Vector3.Distance(cinematicCamera.transform.position, initialRtsPosition), Is.GreaterThan(0.5f));
		Assert.That(Quaternion.Angle(cinematicCamera.transform.rotation, initialRtsRotation), Is.GreaterThan(1f));
	}

	[UnityTest]
	public IEnumerator BaseCamp_OpeningInventoryDoesNotMoveCameraAndClosingKeepsPose()
	{
		LogAssert.ignoreFailingMessages = true;
		CampRosterService roster = Object.FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		RtsUnitSelectionManager selection = RtsUnitSelectionManager.Instance;
		InventoryScreenBindings inventoryBindings = InventoryScreenBindings.Instance;
		CampLegacyUiAdapter adapter = Object.FindAnyObjectByType<CampLegacyUiAdapter>(FindObjectsInactive.Include);
		CampCinematicCameraController cinematicCamera = Object.FindAnyObjectByType<CampCinematicCameraController>(FindObjectsInactive.Include);
		RtsSceneFlyCameraController rtsCamera = Object.FindAnyObjectByType<RtsSceneFlyCameraController>(FindObjectsInactive.Include);
		Assert.That(roster, Is.Not.Null);
		Assert.That(selection, Is.Not.Null);
		Assert.That(inventoryBindings, Is.Not.Null);
		Assert.That(adapter, Is.Not.Null);
		Assert.That(cinematicCamera, Is.Not.Null);
		Assert.That(rtsCamera, Is.Not.Null);

		GameObject unit = roster.Units[0];
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(member, Is.Not.Null);
		selection.SetSelection(new List<RtsUnitMember> { member });
		yield return null;
		yield return null;

		Vector3 rtsPosition = cinematicCamera.transform.position;
		Quaternion rtsRotation = cinematicCamera.transform.rotation;

		inventoryBindings.SetInventoryWindowOpen(true);
		yield return null;
		yield return null;

		Assert.That(inventoryBindings.IsInventoryOpen, Is.True);
		Assert.That(adapter.CurrentCameraTarget, Is.Null);
		Assert.That(cinematicCamera.IsActive, Is.False);
		Assert.That(cinematicCamera.Target, Is.Null);
		Assert.That(rtsCamera.enabled, Is.True);
		Assert.That(Vector3.Distance(cinematicCamera.transform.position, rtsPosition), Is.LessThan(0.05f));
		Assert.That(Quaternion.Angle(cinematicCamera.transform.rotation, rtsRotation), Is.LessThan(0.5f));

		inventoryBindings.SetInventoryWindowOpen(false);
		yield return null;
		yield return null;

		Assert.That(inventoryBindings.IsInventoryOpen, Is.False);
		Assert.That(cinematicCamera.IsActive, Is.False);
		Assert.That(rtsCamera.enabled, Is.True);
		Assert.That(Vector3.Distance(cinematicCamera.transform.position, rtsPosition), Is.LessThan(0.05f));
		Assert.That(Quaternion.Angle(cinematicCamera.transform.rotation, rtsRotation), Is.LessThan(0.5f));
	}

	[UnityTest]
	public IEnumerator LegacyMissionPrepTemplateEdit_UpdatesProfileAndResyncsUnits()
	{
		LogAssert.ignoreFailingMessages = true;
		GameProfileService service = GameProfileService.Instance;
		CampRosterService roster = Object.FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		CampProfileCaptureService capture = Object.FindAnyObjectByType<CampProfileCaptureService>(FindObjectsInactive.Include);
		MissionPrepScreenBindings screenBindings = MissionPrepScreenBindings.Instance;
		Assert.That(service, Is.Not.Null);
		Assert.That(roster, Is.Not.Null);
		Assert.That(capture, Is.Not.Null);
		Assert.That(screenBindings, Is.Not.Null);

		screenBindings.SetMissionPrepWindowOpen(true);
		yield return null;
		yield return null;

		MissionPrepScreenController screen = Object.FindAnyObjectByType<MissionPrepScreenController>(FindObjectsInactive.Include);
		MissionPrepLoadoutCoordinator coordinator = Object.FindAnyObjectByType<MissionPrepLoadoutCoordinator>(FindObjectsInactive.Include);
		Assert.That(screen, Is.Not.Null);
		Assert.That(coordinator, Is.Not.Null);

		GameObject firstUnit = roster.Units[0];
		GameObject secondUnit = roster.Units[1];
		screen.SelectUnitForEditing(firstUnit);
		yield return null;
		Assert.That(coordinator.BoundPresetState, Is.Not.Null);
		int sharedPresetIndex = coordinator.BoundPresetState.PresetCatalogIndex;
		string templateId = m_Bridge.Templates[sharedPresetIndex].TemplateId;

		screen.SelectUnitForEditing(secondUnit);
		yield return null;
		coordinator.SwitchToPreset(sharedPresetIndex);
		yield return null;
		yield return null;
		Assert.That(secondUnit.GetComponent<MissionPrepUnitPresetState>().PresetCatalogIndex, Is.EqualTo(sharedPresetIndex));
		Assert.That(secondUnit.GetComponent<CampUnitTemplateState>().TemplateId, Is.EqualTo(templateId));

		screen.SelectUnitForEditing(firstUnit);
		yield return null;
		int currentArmor = coordinator.GetActivePresetArmorIndex();
		int nextArmor = (currentArmor + 1) % MissionPrepUnitArmorVisualController.ArmorVariantCount;
		coordinator.SetActivePresetArmor(nextArmor);
		yield return null;

		EquipmentTemplateDefinition editedTemplate = m_Bridge.Templates[sharedPresetIndex];
		Assert.That(editedTemplate.ArmorVisualIndex, Is.EqualTo(nextArmor));
		for (int i = 0; i < roster.Units.Count; i++)
		{
			GameObject unit = roster.Units[i];
			if (unit.GetComponent<CampUnitTemplateState>().TemplateId != templateId)
				continue;

			MissionPrepUnitArmorVisualController armorVisual =
				unit.GetComponentInChildren<MissionPrepUnitArmorVisualController>(true);
			Assert.That(armorVisual, Is.Not.Null);
			Assert.That(armorVisual.CurrentArmorIndex, Is.EqualTo(nextArmor));
		}

		Assert.That(capture.SaveNow(), Is.True);
		ProfileLoadResult reload = service.Storage.Load(service.ActiveProfile.profileId);
		Assert.That(reload.Success, Is.True, reload.Error);
		ProfileTemplateData savedTemplate = reload.Profile.templates.Find(_template => _template != null && _template.templateId == templateId);
		Assert.That(savedTemplate, Is.Not.Null);
		Assert.That(savedTemplate.armorVisualIndex, Is.EqualTo(nextArmor));

		CharacterInventory firstInventory = firstUnit.GetComponentInChildren<CharacterInventory>(true);
		Assert.That(firstInventory, Is.Not.Null);
		firstInventory.EnsureItemInstanceIds();
		string removedMainHandId = firstInventory.MainHandEquipment.ItemInstanceId;
		Assert.That(string.IsNullOrWhiteSpace(removedMainHandId), Is.False);
		Assert.That(coordinator.TryUnequipPresetMainHandToBag(), Is.True);
		yield return null;
		Assert.That(firstInventory.MainHandEquipment.IsEmpty, Is.True);
		Assert.That(secondUnit.GetComponentInChildren<CharacterInventory>(true).MainHandEquipment.IsEmpty, Is.True);
		Assert.That(service.ActiveProfile.unplacedItems.Exists(_item =>
			_item != null && _item.itemInstanceId == removedMainHandId), Is.True);

		Assert.That(capture.SaveNow(), Is.True);
		ProfileLoadResult afterUnplacedSave = service.Storage.Load(service.ActiveProfile.profileId);
		Assert.That(afterUnplacedSave.Success, Is.True, afterUnplacedSave.Error);
		Assert.That(afterUnplacedSave.Profile.unplacedItems.Exists(_item =>
			_item != null && _item.itemInstanceId == removedMainHandId), Is.True);

		Assert.That(coordinator.TryCreateUserPreset("Integration Preset", out int newPresetIndex), Is.True);
		yield return null;
		Assert.That(service.ActiveProfile.templates.Count, Is.EqualTo(25));
		Assert.That(m_Bridge.Templates.Count, Is.EqualTo(25));
		Assert.That(m_Bridge.Templates[newPresetIndex].DisplayName, Is.EqualTo("Integration Preset"));

		Assert.That(coordinator.TryRenameUserPreset(newPresetIndex, "Integration Renamed"), Is.True);
		Assert.That(service.ActiveProfile.templates[newPresetIndex].displayName, Is.EqualTo("Integration Renamed"));
		Assert.That(m_Bridge.Templates[newPresetIndex].DisplayName, Is.EqualTo("Integration Renamed"));

		Assert.That(coordinator.TryDeleteUserPreset(newPresetIndex), Is.True);
		yield return null;
		yield return null;
		Assert.That(service.ActiveProfile.templates.Count, Is.EqualTo(24));
		Assert.That(m_Bridge.Templates.Count, Is.EqualTo(24));

		screenBindings.SetMissionPrepWindowOpen(false);
		yield return null;
	}

	[UnityTest]
	public IEnumerator LegacyInventoryAndProfileCapture_PersistUnitAndVehicleChanges()
	{
		LogAssert.ignoreFailingMessages = true;
		GameProfileService service = GameProfileService.Instance;
		CampRosterService roster = Object.FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		CampProfileCaptureService capture = Object.FindAnyObjectByType<CampProfileCaptureService>(FindObjectsInactive.Include);
		CampSaveIndicatorController saveIndicator = Object.FindAnyObjectByType<CampSaveIndicatorController>(FindObjectsInactive.Include);
		RtsUnitSelectionManager selection = RtsUnitSelectionManager.Instance;
		InventoryScreenBindings inventoryBindings = InventoryScreenBindings.Instance;
		AvailableEquipmentLibrary availableLibrary = AssetDatabase.LoadAssetAtPath<AvailableEquipmentLibrary>(c_AvailableLibraryPath);
		Assert.That(service, Is.Not.Null);
		Assert.That(roster, Is.Not.Null);
		Assert.That(capture, Is.Not.Null);
		Assert.That(saveIndicator, Is.Not.Null);
		Assert.That(saveIndicator.SaveButton, Is.Not.Null);
		Assert.That(selection, Is.Not.Null);
		Assert.That(inventoryBindings, Is.Not.Null);
		Assert.That(availableLibrary, Is.Not.Null);
		Assert.That(availableLibrary.Items.Count, Is.GreaterThan(0));

		GameObject unit = roster.Units[0];
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		selection.SetSelection(new List<RtsUnitMember> { member });
		yield return null;

		inventoryBindings.SetInventoryWindowOpen(true);
		yield return null;
		yield return null;
		Assert.That(inventoryBindings.IsInventoryOpen, Is.True);

		CharacterInventory inventory = unit.GetComponentInChildren<CharacterInventory>(true);
		Assert.That(inventory, Is.Not.Null);
		inventory.EnsureItemInstanceIds();
		Assert.That(inventory.HasMainHandEquipment, Is.True);
		string mainHandId = inventory.MainHandEquipment.ItemInstanceId;
		Assert.That(inventory.TryUnequipMainHandToBag(), Is.True);

		yield return new WaitForSecondsRealtime(0.9f);
		Assert.That(capture.IsDirty, Is.True, "Manual-save mode must not autosave inventory changes.");
		Assert.That(saveIndicator.StatusText, Does.Contain("несохран"));
		ProfileLoadResult beforeButtonSave = service.Storage.Load(service.ActiveProfile.profileId);
		Assert.That(beforeButtonSave.Success, Is.True, beforeButtonSave.Error);
		UnitProfileData unsavedUnit = beforeButtonSave.Profile.units.Find(_data =>
			_data != null && _data.unitId == unit.GetComponent<CampUnitIdentity>().UnitId);
		Assert.That(unsavedUnit, Is.Not.Null);
		Assert.That(string.IsNullOrWhiteSpace(unsavedUnit.loadout.mainHand.definitionId), Is.False);
		Assert.That(unsavedUnit.loadout.bagItems.Exists(_item => _item != null && _item.itemInstanceId == mainHandId), Is.False);

		Assert.That(saveIndicator.SaveButton.interactable, Is.True);
		saveIndicator.SaveButton.onClick.Invoke();
		yield return null;
		Assert.That(capture.IsDirty, Is.False);
		Assert.That(saveIndicator.StatusText, Is.EqualTo("Сохранено"));
		ProfileLoadResult afterButtonSave = service.Storage.Load(service.ActiveProfile.profileId);
		Assert.That(afterButtonSave.Success, Is.True, afterButtonSave.Error);
		UnitProfileData savedUnit = afterButtonSave.Profile.units.Find(_data =>
			_data != null && _data.unitId == unit.GetComponent<CampUnitIdentity>().UnitId);
		Assert.That(savedUnit, Is.Not.Null);
		Assert.That(string.IsNullOrWhiteSpace(savedUnit.loadout.mainHand.definitionId), Is.True);
		Assert.That(savedUnit.loadout.bagItems.Exists(_item => _item != null && _item.itemInstanceId == mainHandId), Is.True);

		VehicleController vehicle = roster.Vehicles[0].GetComponentInChildren<VehicleController>(true);
		Assert.That(vehicle, Is.Not.Null);
		VehicleInventory vehicleInventory = vehicle.GetComponentInChildren<VehicleInventory>(true);
		Assert.That(vehicleInventory, Is.Not.Null);
		ItemDefinition available = availableLibrary.Items[0].Definition;
		Assert.That(available, Is.Not.Null);
		InventorySlotRuntimeData vehicleItem = InventorySlotRuntimeData.FromDefinition(available);
		ProfileItemIdentity.EnsureSlot(ref vehicleItem);
		string vehicleItemId = vehicleItem.ItemInstanceId;
		Assert.That(vehicleInventory.ForceAddToBag(vehicleItem), Is.True);
		yield return null;
		Assert.That(capture.IsDirty, Is.True);
		saveIndicator.SaveNow();
		yield return null;

		ProfileLoadResult afterVehicleSave = service.Storage.Load(service.ActiveProfile.profileId);
		Assert.That(afterVehicleSave.Success, Is.True, afterVehicleSave.Error);
		VehicleProfileData savedVehicle = afterVehicleSave.Profile.vehicles.Find(_data =>
			_data != null && _data.vehicleId == roster.Vehicles[0].GetComponent<CampVehicleIdentity>().VehicleId);
		Assert.That(savedVehicle, Is.Not.Null);
		Assert.That(savedVehicle.inventory.bagItems.Exists(_item => _item != null && _item.itemInstanceId == vehicleItemId), Is.True);

		inventoryBindings.SetInventoryWindowOpen(false);
		yield return null;
	}

	[UnityTest]
	public IEnumerator BaseCamp_ReloadsSavedProfileIntoLegacyRoster()
	{
		LogAssert.ignoreFailingMessages = true;
		GameProfileService service = GameProfileService.Instance;
		CampRosterService roster = Object.FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		CampProfileCaptureService capture = Object.FindAnyObjectByType<CampProfileCaptureService>(FindObjectsInactive.Include);
		Assert.That(service, Is.Not.Null);
		Assert.That(roster, Is.Not.Null);
		Assert.That(capture, Is.Not.Null);

		GameObject unit = roster.Units[0];
		CampUnitIdentity identity = unit.GetComponent<CampUnitIdentity>();
		CharacterInventory inventory = unit.GetComponentInChildren<CharacterInventory>(true);
		Assert.That(identity, Is.Not.Null);
		Assert.That(inventory, Is.Not.Null);
		inventory.EnsureItemInstanceIds();
		string mainHandId = inventory.MainHandEquipment.ItemInstanceId;
		Assert.That(inventory.TryUnequipMainHandToBag(), Is.True);
		UnitArmor armor = unit.GetComponentInChildren<UnitArmor>(true);
		Assert.That(armor, Is.Not.Null);
		float armorBefore = armor.Durability;
		armor.RestoreState(armor.ArmorType, Mathf.Max(1f, armorBefore - 12f), armor.MaxDurability);
		Assert.That(capture.SaveNow(), Is.True);

		string profileId = service.ActiveProfile.profileId;
		Object.Destroy(service.gameObject);
		yield return null;

		SceneManager.LoadScene(c_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;
		CampMissionPrepProfileBridge reloadedBridge = Object.FindAnyObjectByType<CampMissionPrepProfileBridge>(FindObjectsInactive.Include);
		Assert.That(reloadedBridge, Is.Not.Null);
		for (int i = 0; i < 120 && !reloadedBridge.IsInitialized; i++)
			yield return null;
		Assert.That(reloadedBridge.IsInitialized, Is.True);

		GameProfileService reloadedService = GameProfileService.Instance;
		CampRosterService reloadedRoster = Object.FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		Assert.That(reloadedService, Is.Not.Null);
		Assert.That(reloadedRoster, Is.Not.Null);
		Assert.That(reloadedService.ActiveProfile.profileId, Is.EqualTo(profileId));
		Assert.That(reloadedRoster.Units.Count, Is.EqualTo(24));
		Assert.That(reloadedRoster.Vehicles.Count, Is.EqualTo(3));

		GameObject reloadedUnit = null;
		for (int i = 0; i < reloadedRoster.Units.Count; i++)
		{
			GameObject candidate = reloadedRoster.Units[i];
			CampUnitIdentity candidateIdentity = candidate != null ? candidate.GetComponent<CampUnitIdentity>() : null;
			if (candidateIdentity != null && candidateIdentity.UnitId == identity.UnitId)
			{
				reloadedUnit = candidate;
				break;
			}
		}

		Assert.That(reloadedUnit, Is.Not.Null);
		CharacterInventory reloadedInventory = reloadedUnit.GetComponentInChildren<CharacterInventory>(true);
		Assert.That(reloadedInventory, Is.Not.Null);
		Assert.That(reloadedInventory.MainHandEquipment.IsEmpty, Is.True);
		Assert.That(ContainsBagInstanceId(reloadedInventory, mainHandId), Is.True);
		UnitArmor reloadedArmor = reloadedUnit.GetComponentInChildren<UnitArmor>(true);
		Assert.That(reloadedArmor, Is.Not.Null);
		Assert.That(reloadedArmor.Durability, Is.EqualTo(Mathf.Max(1f, armorBefore - 12f)).Within(0.05f));
	}

	private static bool ContainsBagInstanceId(CharacterInventory _inventory, string _itemInstanceId)
	{
		if (_inventory == null || string.IsNullOrWhiteSpace(_itemInstanceId))
			return false;
		for (int i = 0; i < _inventory.BagCount; i++)
		{
			if (string.Equals(_inventory.BagItems[i].ItemInstanceId, _itemInstanceId, System.StringComparison.Ordinal))
				return true;
		}

		return false;
	}

	[UnityTest]
	public IEnumerator BaseCamp_UnresolvedProfile_ShowsRecoveryPanel_AndBackupRestoreReloadsScene()
	{
		LogAssert.ignoreFailingMessages = true;
		GameProfileService service = GameProfileService.Instance;
		CampRosterService roster = Object.FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		CampProfileCaptureService capture = Object.FindAnyObjectByType<CampProfileCaptureService>(FindObjectsInactive.Include);
		Assert.That(service, Is.Not.Null);
		Assert.That(roster, Is.Not.Null);
		Assert.That(capture, Is.Not.Null);

		string profileId = service.ActiveProfile.profileId;
		string firstUnitId = service.ActiveProfile.units[0].unitId;
		Assert.That(service.Storage.Save(service.ActiveProfile), Is.True);
		Assert.That(service.Storage.HasBackup(profileId), Is.True);

		const string missingId = "missing.definition.for.basecamp.test";
		service.ActiveProfile.units[0].loadout.mainHand.definitionId = missingId;
		Assert.That(service.Storage.Save(service.ActiveProfile), Is.True);

		Object.Destroy(service.gameObject);
		yield return null;

		SceneManager.LoadScene(c_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		CampMissionPrepProfileBridge unresolvedBridge = Object.FindAnyObjectByType<CampMissionPrepProfileBridge>(FindObjectsInactive.Include);
		Assert.That(unresolvedBridge, Is.Not.Null);
		for (int i = 0; i < 120 && !unresolvedBridge.IsInitialized; i++)
			yield return null;
		Assert.That(unresolvedBridge.IsInitialized, Is.True);

		GameProfileService unresolvedService = GameProfileService.Instance;
		CampRecoveryPanelController recoveryPanel = Object.FindAnyObjectByType<CampRecoveryPanelController>(FindObjectsInactive.Include);
		CampLegacyUiAdapter adapter = Object.FindAnyObjectByType<CampLegacyUiAdapter>(FindObjectsInactive.Include);
		CampProfileCaptureService unresolvedCapture = Object.FindAnyObjectByType<CampProfileCaptureService>(FindObjectsInactive.Include);
		CampRosterService unresolvedRoster = Object.FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		Assert.That(unresolvedService, Is.Not.Null);
		Assert.That(recoveryPanel, Is.Not.Null);
		Assert.That(adapter, Is.Not.Null);
		Assert.That(unresolvedCapture, Is.Not.Null);
		Assert.That(unresolvedRoster, Is.Not.Null);
		Assert.That(ProfileRecoveryState.HasUnresolved, Is.True);
		Assert.That(unresolvedService.IsSaveBlocked, Is.True);
		Assert.That(recoveryPanel.IsPanelVisible, Is.True);
		Assert.That(adapter.IsRecoveryOpen, Is.True);
		Assert.That(unresolvedCapture.SaveNow(), Is.False);
		Assert.That(unresolvedRoster.Units.Count, Is.EqualTo(24));

		GameObject unresolvedUnit = null;
		for (int i = 0; i < unresolvedRoster.Units.Count; i++)
		{
			CampUnitIdentity identity = unresolvedRoster.Units[i] != null
				? unresolvedRoster.Units[i].GetComponent<CampUnitIdentity>()
				: null;
			if (identity != null && identity.UnitId == firstUnitId)
			{
				unresolvedUnit = unresolvedRoster.Units[i];
				break;
			}
		}

		Assert.That(unresolvedUnit, Is.Not.Null);
		CharacterInventory unresolvedInventory = unresolvedUnit.GetComponentInChildren<CharacterInventory>(true);
		Assert.That(unresolvedInventory, Is.Not.Null);
		Assert.That(unresolvedInventory.MainHandEquipment.Definition, Is.Not.Null);
		Assert.That(unresolvedInventory.MainHandEquipment.Definition.IsUnresolvedPlaceholder, Is.True);

		ProfileLoadResult diskAfterUnresolved = unresolvedService.Storage.Load(profileId);
		Assert.That(diskAfterUnresolved.Success, Is.True, diskAfterUnresolved.Error);
		Assert.That(diskAfterUnresolved.Profile.units[0].loadout.mainHand.definitionId, Is.EqualTo(missingId));

		Assert.That(recoveryPanel.TryLoadBackup(), Is.True);
		for (int i = 0; i < 10; i++)
			yield return null;

		CampMissionPrepProfileBridge restoredBridge = Object.FindAnyObjectByType<CampMissionPrepProfileBridge>(FindObjectsInactive.Include);
		Assert.That(restoredBridge, Is.Not.Null);
		for (int i = 0; i < 120 && !restoredBridge.IsInitialized; i++)
			yield return null;
		Assert.That(restoredBridge.IsInitialized, Is.True);

		GameProfileService restoredService = GameProfileService.Instance;
		CampRecoveryPanelController restoredPanel = Object.FindAnyObjectByType<CampRecoveryPanelController>(FindObjectsInactive.Include);
		CampRosterService restoredRoster = Object.FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		Assert.That(restoredService, Is.Not.Null);
		Assert.That(restoredPanel, Is.Not.Null);
		Assert.That(restoredRoster, Is.Not.Null);
		Assert.That(ProfileRecoveryState.HasUnresolved, Is.False);
		Assert.That(restoredService.IsSaveBlocked, Is.False);
		Assert.That(restoredPanel.IsPanelVisible, Is.False);
		Assert.That(restoredService.ActiveProfile.profileId, Is.EqualTo(profileId));
		Assert.That(restoredService.SaveNow(), Is.True);

		GameObject restoredUnit = null;
		for (int i = 0; i < restoredRoster.Units.Count; i++)
		{
			CampUnitIdentity identity = restoredRoster.Units[i] != null
				? restoredRoster.Units[i].GetComponent<CampUnitIdentity>()
				: null;
			if (identity != null && identity.UnitId == firstUnitId)
			{
				restoredUnit = restoredRoster.Units[i];
				break;
			}
		}

		Assert.That(restoredUnit, Is.Not.Null);
		CharacterInventory restoredInventory = restoredUnit.GetComponentInChildren<CharacterInventory>(true);
		Assert.That(restoredInventory, Is.Not.Null);
		Assert.That(restoredInventory.MainHandEquipment.Definition, Is.Not.Null);
		Assert.That(restoredInventory.MainHandEquipment.Definition.IsUnresolvedPlaceholder, Is.False);
	}

	[UnityTest]
	public IEnumerator BaseCamp_UnitsKeepMovingWhileLegacyWindowOpen()
	{
		LogAssert.ignoreFailingMessages = true;
		CampRosterService roster = Object.FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		RtsUnitSelectionManager selection = RtsUnitSelectionManager.Instance;
		MissionPrepScreenBindings screenBindings = MissionPrepScreenBindings.Instance;
		CampLegacyUiAdapter adapter = Object.FindAnyObjectByType<CampLegacyUiAdapter>(FindObjectsInactive.Include);
		CampCinematicCameraController cinematicCamera = Object.FindAnyObjectByType<CampCinematicCameraController>(FindObjectsInactive.Include);
		Assert.That(roster, Is.Not.Null);
		Assert.That(selection, Is.Not.Null);
		Assert.That(screenBindings, Is.Not.Null);
		Assert.That(adapter, Is.Not.Null);
		Assert.That(cinematicCamera, Is.Not.Null);

		GameObject unit = roster.Units[0];
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(member, Is.Not.Null);
		selection.SetSelection(new List<RtsUnitMember> { member });
		yield return null;

		Vector3 target = unit.transform.position + new Vector3(0f, 0f, -4f);
		if (!UnityEngine.AI.NavMesh.SamplePosition(target, out UnityEngine.AI.NavMeshHit hit, 6f, UnityEngine.AI.NavMesh.AllAreas))
			Assert.Fail("No NavMesh near movement target.");
		target = hit.position;
		Assert.That(selection.IssueGroupMove(new List<RtsUnitMember> { member }, target, UnitClickToMove.MoveTier.Walk), Is.EqualTo(1));
		yield return new WaitForSecondsRealtime(0.35f);

		Vector3 beforeOpen = unit.transform.position;
		screenBindings.SetMissionPrepWindowOpen(true);
		yield return null;
		yield return null;
		Assert.That(adapter.IsLegacyWindowOpen, Is.True);
		Assert.That(selection.InputBlocked, Is.True);
		Assert.That(cinematicCamera.IsActive, Is.True);
		Assert.That(cinematicCamera.Target, Is.SameAs(unit));

		yield return new WaitForSecondsRealtime(0.8f);
		float moved = Vector3.Distance(
			new Vector3(beforeOpen.x, 0f, beforeOpen.z),
			new Vector3(unit.transform.position.x, 0f, unit.transform.position.z));
		Assert.That(moved, Is.GreaterThan(0.25f), "Units must keep moving while legacy U is open.");
		Assert.That(cinematicCamera.Target, Is.SameAs(unit));
		Assert.That(adapter.CurrentCameraTarget, Is.SameAs(unit));

		screenBindings.SetMissionPrepWindowOpen(false);
		yield return null;
		Assert.That(selection.InputBlocked, Is.False);
		Assert.That(cinematicCamera.IsActive, Is.False);
	}
}

