#if UNITY_EDITOR
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;

public sealed class CampRosterPlayModeTests
{
	private const string c_CatalogPath = "Assets/GameData/Catalogs/GameDataCatalog.asset";
	private const string c_DefaultsPath = "Assets/GameData/Profile/NewGameDefaults.asset";
	private const string c_TemplateLibraryPath = "Assets/GameData/Profile/EquipmentTemplateLibrary.asset";
	private const string c_AvailableLibraryPath = "Assets/GameData/Profile/AvailableEquipmentLibrary.asset";

	[UnityTest]
	public IEnumerator Bootstrap_CreatesProfileAndSpawnsRoster()
	{
		GameDataCatalog catalog = AssetDatabase.LoadAssetAtPath<GameDataCatalog>(c_CatalogPath);
		NewGameDefaults defaults = AssetDatabase.LoadAssetAtPath<NewGameDefaults>(c_DefaultsPath);
		Assert.That(catalog, Is.Not.Null);
		Assert.That(defaults, Is.Not.Null);

		string tempRoot = Path.Combine(
			Path.GetTempPath(),
			"MyProject001_CampRosterPlayModeTests",
			System.Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(tempRoot);

		GameObject root = null;
		GameProfileService service = null;
		try
		{
			root = new GameObject("CampBootstrapTest");
			var roster = root.AddComponent<CampRosterService>();
			var spawner = root.AddComponent<CampRosterSpawner>();

			Transform unitsParent = new GameObject("Units").transform;
			unitsParent.SetParent(root.transform, false);
			Transform vehiclesParent = new GameObject("Vehicles").transform;
			vehiclesParent.SetParent(root.transform, false);
			Transform markerRoot = new GameObject("Markers").transform;
			markerRoot.SetParent(root.transform, false);
			Transform unitMarkerRoot = new GameObject("UnitMarkers").transform;
			unitMarkerRoot.SetParent(markerRoot, false);
			Transform vehicleMarkerRoot = new GameObject("VehicleMarkers").transform;
			vehicleMarkerRoot.SetParent(markerRoot, false);

			for (int i = 0; i < 24; i++)
			{
				var marker = new GameObject($"UnitMarker_{i}");
				marker.transform.SetParent(unitMarkerRoot, false);
				marker.transform.position = new Vector3((i % 6) * 3f, 0f, (i / 6) * 3f);
				marker.AddComponent<CampUnitSpawnMarker>().SetIndex(i);
			}

			for (int i = 0; i < 3; i++)
			{
				var marker = new GameObject($"VehicleMarker_{i}");
				marker.transform.SetParent(vehicleMarkerRoot, false);
				marker.transform.position = new Vector3(-6f + i * 6f, 0f, 10f);
				marker.AddComponent<CampVehicleSpawnMarker>().SetIndex(i);
			}

			spawner.Configure(roster, unitsParent, unitMarkerRoot, vehiclesParent, vehicleMarkerRoot);

			var serviceObject = new GameObject("GameProfileService");
			service = serviceObject.AddComponent<GameProfileService>();
			service.Configure(catalog, defaults, tempRoot);

			var bootstrapObject = new GameObject("CampProfileBootstrapper");
			var bootstrapper = bootstrapObject.AddComponent<CampProfileBootstrapper>();
			bootstrapper.Configure(service, catalog, defaults, spawner, tempRoot);

			Assert.That(bootstrapper.Bootstrap(), Is.True);
			Assert.That(service.ActiveProfile, Is.Not.Null);
			Assert.That(roster.Units.Count, Is.EqualTo(24));
			Assert.That(roster.Vehicles.Count, Is.EqualTo(3));
			Assert.That(service.ActiveProfile.units.Count, Is.EqualTo(24));
			Assert.That(service.ActiveProfile.vehicles.Count, Is.EqualTo(3));

			string firstUnitId = service.ActiveProfile.units[0].unitId;
			Assert.That(roster.TryGetUnit(firstUnitId, out GameObject unit), Is.True);
			Assert.That(unit, Is.Not.Null);
			Assert.That(File.Exists(service.Storage.GetProfilePath(service.ActiveProfile.profileId)), Is.True);
		}
		finally
		{
			if (service != null)
				Object.Destroy(service.gameObject);
			if (root != null)
				Object.Destroy(root);

			try
			{
				if (Directory.Exists(tempRoot))
					Directory.Delete(tempRoot, true);
			}
			catch
			{
			}
		}

		yield return null;
	}

	[UnityTest]
	[Category("Long")]
	public IEnumerator PresetScreen_ShowsRosterAndTemplates_AndAppliesTemplate()
	{
		GameDataCatalog catalog = AssetDatabase.LoadAssetAtPath<GameDataCatalog>(c_CatalogPath);
		NewGameDefaults defaults = AssetDatabase.LoadAssetAtPath<NewGameDefaults>(c_DefaultsPath);
		EquipmentTemplateLibrary templates = AssetDatabase.LoadAssetAtPath<EquipmentTemplateLibrary>(c_TemplateLibraryPath);
		AvailableEquipmentLibrary availableLibrary = AssetDatabase.LoadAssetAtPath<AvailableEquipmentLibrary>(c_AvailableLibraryPath);
		Assert.That(catalog, Is.Not.Null);
		Assert.That(defaults, Is.Not.Null);
		Assert.That(templates, Is.Not.Null);
		Assert.That(availableLibrary, Is.Not.Null);

		string tempRoot = Path.Combine(
			Path.GetTempPath(),
			"MyProject001_CampPresetScreenTests",
			System.Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(tempRoot);

		GameObject root = null;
		GameObject uiRoot = null;
		GameObject cameraRoot = null;
		GameProfileService service = null;
		try
		{
			root = new GameObject("CampPresetScreenTest");
			var roster = root.AddComponent<CampRosterService>();
			var spawner = root.AddComponent<CampRosterSpawner>();

			Transform unitsParent = new GameObject("Units").transform;
			unitsParent.SetParent(root.transform, false);
			Transform vehiclesParent = new GameObject("Vehicles").transform;
			vehiclesParent.SetParent(root.transform, false);
			Transform markerRoot = new GameObject("Markers").transform;
			markerRoot.SetParent(root.transform, false);
			Transform unitMarkerRoot = new GameObject("UnitMarkers").transform;
			unitMarkerRoot.SetParent(markerRoot, false);
			Transform vehicleMarkerRoot = new GameObject("VehicleMarkers").transform;
			vehicleMarkerRoot.SetParent(markerRoot, false);

			for (int i = 0; i < 24; i++)
			{
				var marker = new GameObject($"UnitMarker_{i}");
				marker.transform.SetParent(unitMarkerRoot, false);
				marker.transform.position = new Vector3((i % 6) * 3f, 0f, (i / 6) * 3f);
				marker.AddComponent<CampUnitSpawnMarker>().SetIndex(i);
			}

			for (int i = 0; i < 3; i++)
			{
				var marker = new GameObject($"VehicleMarker_{i}");
				marker.transform.SetParent(vehicleMarkerRoot, false);
				marker.transform.position = new Vector3(-6f + i * 6f, 0f, 10f);
				marker.AddComponent<CampVehicleSpawnMarker>().SetIndex(i);
			}

			spawner.Configure(roster, unitsParent, unitMarkerRoot, vehiclesParent, vehicleMarkerRoot);

			var serviceObject = new GameObject("GameProfileService");
			service = serviceObject.AddComponent<GameProfileService>();
			service.Configure(catalog, defaults, tempRoot);

			var bootstrapObject = new GameObject("CampProfileBootstrapper");
			var bootstrapper = bootstrapObject.AddComponent<CampProfileBootstrapper>();
			bootstrapper.Configure(service, catalog, defaults, spawner, tempRoot);
			Assert.That(bootstrapper.Bootstrap(), Is.True);
			Assert.That(roster.Units.Count, Is.EqualTo(24));

			uiRoot = new GameObject("CampUI");
			var selection = uiRoot.AddComponent<CampSelectionService>();
			var loadout = uiRoot.AddComponent<CampUnitLoadoutService>();
			var profileCapture = uiRoot.AddComponent<CampProfileCaptureService>();
			profileCapture.Configure(service, roster, catalog, 0.25f);
			var inventoryEditService = uiRoot.AddComponent<CampInventoryEditService>();
			inventoryEditService.Configure(service, catalog, profileCapture);
			var inventoryPanel = uiRoot.AddComponent<CampInventoryPanelController>();
			inventoryPanel.Configure(service, catalog, inventoryEditService);
			var templateStore = uiRoot.AddComponent<CampTemplateStore>();
			templateStore.Configure(service, templates, catalog, profileCapture);
			var templateEditService = uiRoot.AddComponent<CampTemplateEditService>();
			templateEditService.Configure(templateStore, roster, loadout, catalog);
			var screen = uiRoot.AddComponent<CampPresetScreenController>();
			screen.Configure(roster, selection, loadout, templates, catalog, templateStore, templateEditService, availableLibrary, service);
			templateStore.EnsureInitialized();

			cameraRoot = new GameObject("CampTestCamera");
			cameraRoot.tag = "MainCamera";
			cameraRoot.transform.position = new Vector3(0f, 18f, -28f);
			cameraRoot.transform.LookAt(new Vector3(0f, 1f, 4f));
			var testCamera = cameraRoot.AddComponent<Camera>();
			testCamera.fieldOfView = 60f;
			var rtsController = cameraRoot.AddComponent<RtsSceneFlyCameraController>();
			var cinematicCamera = cameraRoot.AddComponent<CampCinematicCameraController>();

			var coordinator = uiRoot.AddComponent<CampWindowCoordinator>();
			coordinator.Configure(screen, inventoryPanel, cinematicCamera);

			screen.Show();
			yield return null;
			coordinator.SyncCinematicCamera();
			yield return null;

			Assert.That(screen.IsOpen, Is.True);
			Assert.That(screen.IsUiBuilt, Is.True);
			Assert.That(screen.UnitRowCount, Is.EqualTo(24));
			Assert.That(screen.TemplateRowCount, Is.EqualTo(24));
			Assert.That(screen.AvailableRowCount, Is.EqualTo(service.ActiveProfile.availableEquipmentDefinitionIds.Count));
			Assert.That(selection.SelectedUnit, Is.Not.Null);
			Assert.That(cinematicCamera.IsActive, Is.True);
			Assert.That(cinematicCamera.Target, Is.SameAs(selection.SelectedUnit));
			Assert.That(rtsController.enabled, Is.False);

			GameObject selectedUnit = selection.SelectedUnit;
			CampUnitTemplateState state = selectedUnit.GetComponent<CampUnitTemplateState>();
			Assert.That(state, Is.Not.Null);
			GameObject sharedUnit = roster.Units[1];

			EquipmentTemplateDefinition editTemplate = null;
			ItemDefinition replacementWeapon = null;
			for (int i = 0; i < templateStore.Templates.Count && replacementWeapon == null; i++)
			{
				EquipmentTemplateDefinition candidate = templateStore.Templates[i];
				if (candidate == null || candidate.MainHand == null || candidate.MainHand.IsEmpty || candidate.MainHand.Item == null)
					continue;

				ItemDefinition alternative = FindAvailableItem(availableLibrary, EquipmentSlotType.MainHand, candidate.MainHand.Item);
				if (alternative != null)
				{
					editTemplate = candidate;
					replacementWeapon = alternative;
				}
			}

			Assert.That(editTemplate, Is.Not.Null, "No template with a replaceable main-hand weapon was found.");
			Assert.That(replacementWeapon, Is.Not.Null);
			ItemDefinition currentHelmet = editTemplate.Head != null && !editTemplate.Head.IsEmpty
				? editTemplate.Head.Item
				: null;
			ItemDefinition availableHelmet = FindAvailableItem(availableLibrary, EquipmentSlotType.Head, currentHelmet);
			Assert.That(availableHelmet, Is.Not.Null, "No alternative helmet is available for template editing.");
			Assert.That(loadout.ApplyTemplate(selectedUnit, editTemplate), Is.True);
			Assert.That(loadout.ApplyTemplate(sharedUnit, editTemplate), Is.True);
			string currentTemplateId = editTemplate.TemplateId;

			CharacterInventory selectedInventory = selectedUnit.GetComponentInChildren<CharacterInventory>(true);
			Assert.That(selectedInventory, Is.Not.Null);
			string mainHandInstanceId = selectedInventory.MainHandEquipment.ItemInstanceId;
			string headInstanceIdBefore = selectedInventory.HeadEquipment.ItemInstanceId;
			string backInstanceIdBefore = selectedInventory.BackEquipment.ItemInstanceId;
			Assert.That(mainHandInstanceId, Is.Not.Null.And.Not.Empty);
			Assert.That(backInstanceIdBefore, Is.Not.Null.And.Not.Empty);
			WeaponRuntimeState mainWeaponState = selectedInventory.MainHandEquipment.InstanceState != null
				? selectedInventory.MainHandEquipment.InstanceState.WeaponState
				: null;
			bool hasWeaponState = mainWeaponState != null;
			if (hasWeaponState)
				mainWeaponState.SetWear(0.37f);

			Assert.That(templateEditService.CycleArmor(selectedUnit), Is.True);
			Assert.That(templateStore.TryGetTemplate(currentTemplateId, out EquipmentTemplateDefinition armorEdited), Is.True);
			Assert.That(armorEdited.ArmorVisualIndex, Is.EqualTo((editTemplate.ArmorVisualIndex + 1) % MissionPrepUnitArmorVisualController.ArmorVariantCount));
			Assert.That(selectedInventory.MainHandEquipment.ItemInstanceId, Is.EqualTo(mainHandInstanceId));
			Assert.That(selectedInventory.HeadEquipment.ItemInstanceId, Is.EqualTo(headInstanceIdBefore));
			Assert.That(selectedInventory.BackEquipment.ItemInstanceId, Is.EqualTo(backInstanceIdBefore));
			if (hasWeaponState)
				Assert.That(selectedInventory.MainHandEquipment.InstanceState.WeaponState.Wear01, Is.EqualTo(0.37f).Within(0.001f));

			int unplacedBefore = service.ActiveProfile.unplacedItems != null ? service.ActiveProfile.unplacedItems.Count : 0;
			Assert.That(templateEditService.SetMainHand(selectedUnit, replacementWeapon), Is.True);
			Assert.That(templateStore.TryGetTemplate(currentTemplateId, out EquipmentTemplateDefinition weaponEdited), Is.True);
			Assert.That(weaponEdited.MainHand, Is.Not.Null);
			Assert.That(weaponEdited.MainHand.Item, Is.SameAs(replacementWeapon));
			Assert.That(selectedInventory.MainHandEquipment.Definition, Is.SameAs(replacementWeapon));
			Assert.That(selectedInventory.MainHandEquipment.ItemInstanceId, Is.Not.EqualTo(mainHandInstanceId));
			Assert.That(selectedInventory.MainHandEquipment.OriginTemplateEntryId, Is.Not.Null.And.Not.Empty);
			Assert.That(selectedInventory.HeadEquipment.ItemInstanceId, Is.EqualTo(headInstanceIdBefore));
			Assert.That(selectedInventory.BackEquipment.ItemInstanceId, Is.EqualTo(backInstanceIdBefore));

			CharacterInventory sharedInventory = sharedUnit.GetComponentInChildren<CharacterInventory>(true);
			Assert.That(sharedInventory, Is.Not.Null);
			Assert.That(sharedInventory.MainHandEquipment.Definition, Is.SameAs(replacementWeapon));
			Assert.That(service.ActiveProfile.unplacedItems, Is.Not.Null);
			Assert.That(service.ActiveProfile.unplacedItems.Count, Is.EqualTo(unplacedBefore + 2));
			Assert.That(service.ActiveProfile.unplacedItems.Exists(_item => _item != null && _item.itemInstanceId == mainHandInstanceId), Is.True);

			Assert.That(templateEditService.ApplyAvailableItem(selectedUnit, availableHelmet), Is.True);
			Assert.That(templateStore.TryGetTemplate(currentTemplateId, out EquipmentTemplateDefinition headEdited), Is.True);
			Assert.That(headEdited.Head, Is.Not.Null);
			Assert.That(headEdited.Head.Item, Is.SameAs(availableHelmet));
			Assert.That(selectedInventory.HeadEquipment.Definition, Is.SameAs(availableHelmet));
			Assert.That(sharedInventory.HeadEquipment.Definition, Is.SameAs(availableHelmet));

			Assert.That(profileCapture.SaveNow(), Is.True);
			ProfileLoadResult editedSavedResult = service.Storage.Load(service.ActiveProfile.profileId);
			Assert.That(editedSavedResult.Success, Is.True);
			Assert.That(catalog.TryGetItemId(replacementWeapon, out string expectedMainHandId2), Is.True);
			Assert.That(catalog.TryGetItemId(availableHelmet, out string expectedHelmetId), Is.True);
			ProfileTemplateData savedTemplate = editedSavedResult.Profile.templates.Find(_t => _t != null && _t.templateId == currentTemplateId);
			Assert.That(savedTemplate, Is.Not.Null);
			Assert.That(savedTemplate.mainHand.definitionId, Is.EqualTo(expectedMainHandId2));
			Assert.That(savedTemplate.head.definitionId, Is.EqualTo(expectedHelmetId));
			Assert.That(savedTemplate.armorVisualIndex, Is.EqualTo(armorEdited.ArmorVisualIndex));
			screen.Refresh();
			Assert.That(screen.AvailableRowCount, Is.EqualTo(service.ActiveProfile.availableEquipmentDefinitionIds.Count));

			EquipmentTemplateDefinition target = null;
			for (int i = 0; i < templates.Templates.Count; i++)
			{
				EquipmentTemplateDefinition candidate = templates.Templates[i];
				if (candidate != null && candidate.TemplateId != currentTemplateId)
				{
					target = candidate;
					break;
				}
			}

			Assert.That(target, Is.Not.Null);
			Assert.That(loadout.ApplyTemplate(selectedUnit, target), Is.True);
			state = selectedUnit.GetComponent<CampUnitTemplateState>();
			Assert.That(state.TemplateId, Is.EqualTo(target.TemplateId));

			CharacterInventory inventory = selectedUnit.GetComponentInChildren<CharacterInventory>(true);
			Assert.That(inventory, Is.Not.Null);
			Assert.That(inventory.MainHandEquipment.Definition, Is.SameAs(target.MainHand.Item));

			Assert.That(profileCapture.SaveNow(), Is.True);
			CampUnitIdentity selectedIdentity = selectedUnit.GetComponent<CampUnitIdentity>();
			Assert.That(selectedIdentity, Is.Not.Null);
			Assert.That(catalog.TryGetItemId(target.MainHand.Item, out string expectedMainHandId), Is.True);
			ProfileLoadResult savedResult = service.Storage.Load(service.ActiveProfile.profileId);
			Assert.That(savedResult.Success, Is.True);
			UnitProfileData savedUnit = savedResult.Profile.units.Find(_u => _u.unitId == selectedIdentity.UnitId);
			Assert.That(savedUnit, Is.Not.Null);
			Assert.That(savedUnit.templateId, Is.EqualTo(target.TemplateId));
			Assert.That(savedUnit.loadout.mainHand.definitionId, Is.EqualTo(expectedMainHandId));

			EquipmentTemplateDefinition autoSaveTarget = null;
			for (int i = 0; i < templates.Templates.Count; i++)
			{
				EquipmentTemplateDefinition candidate = templates.Templates[i];
				if (candidate != null &&
				    candidate.TemplateId != target.TemplateId &&
				    candidate.TemplateId != currentTemplateId)
				{
					autoSaveTarget = candidate;
					break;
				}
			}

			Assert.That(autoSaveTarget, Is.Not.Null);
			Assert.That(loadout.ApplyTemplate(selectedUnit, autoSaveTarget), Is.True);
			Assert.That(profileCapture.SaveNow(), Is.True);
			ProfileLoadResult autoSavedResult = service.Storage.Load(service.ActiveProfile.profileId);
			Assert.That(autoSavedResult.Success, Is.True);
			UnitProfileData autoSavedUnit = autoSavedResult.Profile.units.Find(_u => _u.unitId == selectedIdentity.UnitId);
			Assert.That(autoSavedUnit, Is.Not.Null);
			Assert.That(autoSavedUnit.templateId, Is.EqualTo(autoSaveTarget.TemplateId));

			screen.Refresh();
			Assert.That(screen.UnitRowCount, Is.EqualTo(24));

			Vector3 poseBeforeInventory = cameraRoot.transform.position;
			Quaternion rotationBeforeInventory = cameraRoot.transform.rotation;
			Assert.That(coordinator.OpenInventory(), Is.True);
			Assert.That(inventoryPanel.IsOpen, Is.True);
			Assert.That(screen.IsOpen, Is.False);
			Assert.That(inventoryPanel.BagRowCount, Is.GreaterThan(0));
			Assert.That(cinematicCamera.IsActive, Is.False);
			Assert.That(cinematicCamera.Target, Is.Null);
			Assert.That(rtsController.enabled, Is.True);
			Assert.That(Vector3.Distance(cameraRoot.transform.position, poseBeforeInventory), Is.LessThan(0.01f));
			Assert.That(Quaternion.Angle(cameraRoot.transform.rotation, rotationBeforeInventory), Is.LessThan(0.1f));

			coordinator.CloseInventory();
			Assert.That(inventoryPanel.IsOpen, Is.False);
			Assert.That(screen.IsOpen, Is.True);
			Assert.That(cinematicCamera.IsActive, Is.True);
			Assert.That(cinematicCamera.Target, Is.SameAs(selectedUnit));

			GameObject secondUnit = roster.Units[1];
			selection.Select(secondUnit);
			coordinator.SyncCinematicCamera();
			Assert.That(cinematicCamera.Target, Is.SameAs(secondUnit));

			screen.Hide();
			coordinator.SyncCinematicCamera();
			Assert.That(screen.IsOpen, Is.False);
			Assert.That(cinematicCamera.IsActive, Is.False);
			Assert.That(rtsController.enabled, Is.True);

			GameObject inventoryUnit = selectedUnit;
			selection.Select(inventoryUnit);
			Assert.That(inventory, Is.Not.Null);
			inventory.EnsureItemInstanceIds();
			Assert.That(inventory.BagCount, Is.GreaterThan(0));

			string firstBagItemId = inventory.BagItems[0].ItemInstanceId;
			Assert.That(firstBagItemId, Is.Not.Null.And.Not.Empty);
			Assert.That(inventoryEditService.TryMoveBagItemToUnplaced(inventoryUnit, 0, out string inventoryMessage), Is.True, inventoryMessage);
			Assert.That(service.ActiveProfile.unplacedItems.Exists(_item => _item != null && _item.itemInstanceId == firstBagItemId), Is.True);
			Assert.That(profileCapture.IsDirty, Is.True);
			Assert.That(coordinator.OpenInventory(), Is.True);
			Assert.That(inventoryPanel.IsOpen, Is.True);
			Assert.That(inventoryPanel.UnplacedRowCount, Is.EqualTo(service.ActiveProfile.unplacedItems.Count));
			Assert.That(inventoryPanel.BagRowCount, Is.EqualTo(inventory.BagCount));

			Assert.That(inventoryPanel.ReturnUnplacedItemToBag(firstBagItemId), Is.True);
			Assert.That(BagContainsInstanceId(inventory, firstBagItemId), Is.True);
			Assert.That(service.ActiveProfile.unplacedItems.Exists(_item => _item != null && _item.itemInstanceId == firstBagItemId), Is.False);
			Assert.That(inventoryPanel.UnplacedRowCount, Is.EqualTo(service.ActiveProfile.unplacedItems.Count));
			Assert.That(inventoryPanel.BagRowCount, Is.EqualTo(inventory.BagCount));

			inventory.EnsureItemInstanceIds();
			string mainHandId = inventory.MainHandEquipment.ItemInstanceId;
			Assert.That(mainHandId, Is.Not.Null.And.Not.Empty);
			Assert.That(inventoryPanel.MoveEquipmentToUnplaced(EquipmentSlotType.MainHand), Is.True);
			Assert.That(inventory.MainHandEquipment.IsEmpty, Is.True);
			Assert.That(service.ActiveProfile.unplacedItems.Exists(_item => _item != null && _item.itemInstanceId == mainHandId), Is.True);
			Assert.That(inventoryPanel.ReturnUnplacedItemToSlot(mainHandId, EquipmentSlotType.MainHand), Is.True);
			Assert.That(inventory.MainHandEquipment.ItemInstanceId, Is.EqualTo(mainHandId));
			Assert.That(service.ActiveProfile.unplacedItems.Exists(_item => _item != null && _item.itemInstanceId == mainHandId), Is.False);

			Assert.That(inventory.BagCount, Is.GreaterThan(0));
			string leftUnplacedId = inventory.BagItems[0].ItemInstanceId;
			Assert.That(inventoryPanel.MoveBagItemToUnplaced(0), Is.True);
			Assert.That(BagContainsInstanceId(inventory, leftUnplacedId), Is.False);
			Assert.That(service.ActiveProfile.unplacedItems.Exists(_item => _item != null && _item.itemInstanceId == leftUnplacedId), Is.True);

			coordinator.CloseInventory();
			Assert.That(inventoryPanel.IsOpen, Is.False);

			UnitArmor armor = inventoryUnit.GetComponentInChildren<UnitArmor>(true);
			Assert.That(armor, Is.Not.Null);
			float damagedArmorDurability = Mathf.Max(0f, armor.Durability - 5f);
			armor.RestoreState(armor.ArmorType, damagedArmorDurability, armor.MaxDurability);
			Assert.That(profileCapture.IsDirty, Is.True);

			UnitHealth health = inventoryUnit.GetComponentInChildren<UnitHealth>(true);
			Assert.That(health, Is.Not.Null);
			int injuriesBefore = health.GetSortedInjuryEntries().Count;
			health.AddInjury(InjuryUiEntry.FromLocalizedKeys("test.critical", _sortPriority: 10));
			Assert.That(health.GetSortedInjuryEntries().Count, Is.EqualTo(injuriesBefore + 1));

			GameObject vehicle = roster.Vehicles[0];
			Assert.That(vehicle, Is.Not.Null);
			CampVehicleIdentity vehicleIdentity = vehicle.GetComponent<CampVehicleIdentity>();
			Assert.That(vehicleIdentity, Is.Not.Null);
			VehicleHealth vehicleHealth = vehicle.GetComponentInChildren<VehicleHealth>(true);
			Assert.That(vehicleHealth, Is.Not.Null);
			float vehicleHealthBefore = vehicleHealth.CurrentHealth;
			vehicleHealth.SetInvulnerable(false);
			vehicleHealth.ApplyDamage(5f);
			Assert.That(vehicleHealth.CurrentHealth, Is.LessThan(vehicleHealthBefore));

			Assert.That(profileCapture.SaveNow(), Is.True);
			ProfileLoadResult stateSavedResult = service.Storage.Load(service.ActiveProfile.profileId);
			Assert.That(stateSavedResult.Success, Is.True);
			UnitProfileData savedStateUnit = stateSavedResult.Profile.units.Find(_u => _u != null && _u.unitId == selectedIdentity.UnitId);
			Assert.That(savedStateUnit, Is.Not.Null);
			Assert.That(savedStateUnit.condition, Is.Not.Null);
			Assert.That(savedStateUnit.condition.armorDurability, Is.EqualTo(armor.Durability).Within(0.01f));
			Assert.That(savedStateUnit.condition.injuries.Count, Is.EqualTo(health.GetSortedInjuryEntries().Count));
			Assert.That(savedStateUnit.condition.injuries.Count, Is.GreaterThan(injuriesBefore));
			VehicleProfileData savedVehicle = stateSavedResult.Profile.vehicles.Find(_v => _v != null && _v.vehicleId == vehicleIdentity.VehicleId);
			Assert.That(savedVehicle, Is.Not.Null);
			Assert.That(savedVehicle.condition, Is.Not.Null);
			Assert.That(savedVehicle.condition.currentHealth, Is.EqualTo(vehicleHealth.CurrentHealth).Within(0.01f));
			Assert.That(stateSavedResult.Profile.unplacedItems.Exists(_item => _item != null && _item.itemInstanceId == leftUnplacedId), Is.True);

			selection.Select(inventoryUnit);
			Assert.That(coordinator.OpenInventory(), Is.True);
			CampInventoryRowView bagRow = FindRow(inventoryPanel, CampInventoryDragKind.Bag);
			Assert.That(bagRow, Is.Not.Null);
			Assert.That(string.IsNullOrWhiteSpace(bagRow.TooltipText), Is.False);
			bagRow.OnPointerEnter(new PointerEventData(EventSystem.current) { position = Vector2.zero });
			Assert.That(inventoryPanel.IsTooltipVisible, Is.True);
			Assert.That(inventoryPanel.CurrentTooltipText, Is.EqualTo(bagRow.TooltipText));
			bagRow.OnPointerExit(new PointerEventData(EventSystem.current));
			Assert.That(inventoryPanel.IsTooltipVisible, Is.False);

			GameObject transferTarget = inventoryPanel.TransferTarget;
			Assert.That(transferTarget, Is.Not.Null);
			Assert.That(transferTarget, Is.Not.SameAs(inventoryUnit));
			CharacterInventory targetInventory = transferTarget.GetComponentInChildren<CharacterInventory>(true);
			Assert.That(targetInventory, Is.Not.Null);
			int transferBagIndex = FindTransferableBagIndex(inventory, targetInventory);
			Assert.That(transferBagIndex, Is.GreaterThanOrEqualTo(0));
			string transferredItemId = inventory.BagItems[transferBagIndex].ItemInstanceId;
			int targetBagBefore = targetInventory.BagCount;
			Assert.That(inventoryPanel.TransferBagItemToTarget(transferBagIndex), Is.True);
			Assert.That(BagContainsInstanceId(inventory, transferredItemId), Is.False);
			Assert.That(BagContainsInstanceId(targetInventory, transferredItemId), Is.True);
			Assert.That(targetInventory.BagCount, Is.EqualTo(targetBagBefore + 1));

			ItemDefinition heavyItem = FindHeaviestAvailableItem(availableLibrary);
			Assert.That(heavyItem, Is.Not.Null);
			int safety = 0;
			while (inventory.CargoWeightKg <= inventory.MaxBagWeightKg && safety < 100)
			{
				Assert.That(inventory.TryAdd(InventorySlotRuntimeData.FromDefinition(heavyItem), true), Is.True);
				safety++;
			}
			Assert.That(inventory.IsBagOverweight, Is.True);
			int unplacedBeforeOverflow = service.ActiveProfile.unplacedItems.Count;
			Assert.That(inventoryPanel.UnequipSlotToBag(EquipmentSlotType.MainHand), Is.True);
			Assert.That(inventory.IsBagOverweight, Is.False);
			Assert.That(service.ActiveProfile.unplacedItems.Count, Is.GreaterThan(unplacedBeforeOverflow));

			VehicleInventory vehicleInventory = vehicle.GetComponentInChildren<VehicleInventory>(true);
			Assert.That(vehicleInventory, Is.Not.Null);
			vehicleInventory.SetExchangeModificationAllowed(true);
			InventorySlotRuntimeData vehicleItem = InventorySlotRuntimeData.FromDefinition(availableHelmet);
			ProfileItemIdentity.EnsureSlot(ref vehicleItem);
			string vehicleItemId = vehicleItem.ItemInstanceId;
			Assert.That(vehicleInventory.ForceAddToBag(vehicleItem), Is.True);
			int vehicleBagBefore = vehicleInventory.BagCount;
			int vehicleItemIndex = FindVehicleBagIndex(vehicleInventory, vehicleItemId);
			Assert.That(vehicleItemIndex, Is.GreaterThanOrEqualTo(0));

			Assert.That(inventoryPanel.ShowVehicle(vehicle), Is.True);
			Assert.That(inventoryPanel.IsVehicleMode, Is.True);
			Assert.That(inventoryPanel.BagRowCount, Is.EqualTo(vehicleBagBefore));
			Assert.That(inventoryPanel.MoveBagItemToUnplaced(vehicleItemIndex), Is.True);
			Assert.That(vehicleInventory.BagCount, Is.EqualTo(vehicleBagBefore - 1));
			Assert.That(service.ActiveProfile.unplacedItems.Exists(_item => _item != null && _item.itemInstanceId == vehicleItemId), Is.True);
			Assert.That(inventoryPanel.ReturnUnplacedItemToBag(vehicleItemId), Is.True);
			Assert.That(FindVehicleBagIndex(vehicleInventory, vehicleItemId), Is.GreaterThanOrEqualTo(0));
			Assert.That(service.ActiveProfile.unplacedItems.Exists(_item => _item != null && _item.itemInstanceId == vehicleItemId), Is.False);
			Assert.That(inventoryPanel.BagRowCount, Is.EqualTo(vehicleInventory.BagCount));

			Assert.That(roster.Vehicles.Count, Is.GreaterThan(1));
			inventoryPanel.NextVehicleMode();
			Assert.That(inventoryPanel.ShownVehicle, Is.Not.Null);
			Assert.That(inventoryPanel.ShownVehicle, Is.Not.SameAs(vehicle));
			inventoryPanel.ToggleVehicleMode();
			Assert.That(inventoryPanel.IsVehicleMode, Is.False);
			Assert.That(inventoryPanel.ShownUnit, Is.SameAs(inventoryUnit));
			inventoryPanel.ToggleVehicleMode();
			Assert.That(inventoryPanel.IsVehicleMode, Is.True);
			Assert.That(inventoryPanel.ShownVehicle, Is.Not.Null);
			inventoryPanel.ToggleVehicleMode();
			Assert.That(inventoryPanel.IsVehicleMode, Is.False);
			coordinator.CloseInventory();
			Assert.That(inventoryPanel.IsOpen, Is.False);
		}
		finally
		{
			if (cameraRoot != null)
				Object.Destroy(cameraRoot);
			if (uiRoot != null)
				Object.Destroy(uiRoot);
			if (service != null)
				Object.Destroy(service.gameObject);
			if (root != null)
				Object.Destroy(root);

			try
			{
				if (Directory.Exists(tempRoot))
					Directory.Delete(tempRoot, true);
			}
			catch
			{
			}
		}
	}

	private static ItemDefinition FindAvailableItem(AvailableEquipmentLibrary _library, EquipmentSlotType _slot, ItemDefinition _exclude)
	{
		if (_library == null)
			return null;

		for (int i = 0; i < _library.Items.Count; i++)
		{
			AvailableEquipmentLibrary.Entry entry = _library.Items[i];
			if (entry == null || entry.IsEmpty || entry.Definition == null)
				continue;
			if (entry.Definition.EquipmentSlot == _slot && (_exclude == null || entry.Definition != _exclude))
				return entry.Definition;
		}

		return null;
	}

	private static bool BagContainsInstanceId(CharacterInventory _inventory, string _itemInstanceId)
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

	[Test]
	public void TemplateLibrary_AllTemplatesHaveKevlarHelmet()
	{
		EquipmentTemplateLibrary templates =
			AssetDatabase.LoadAssetAtPath<EquipmentTemplateLibrary>(c_TemplateLibraryPath);
		ItemDefinition kevlar = AssetDatabase.LoadAssetAtPath<ItemDefinition>(
			"Assets/GameData/Inventory/Helmets/Item_Helmet_1_Kevlar.asset");
		Assert.That(templates, Is.Not.Null);
		Assert.That(kevlar, Is.Not.Null);
		Assert.That(templates.Count, Is.GreaterThan(0));

		for (int i = 0; i < templates.Count; i++)
		{
			EquipmentTemplateDefinition template = templates.Templates[i];
			Assert.That(template, Is.Not.Null, $"template {i}");
			Assert.That(template.Head, Is.Not.Null, $"template {template.TemplateId} head");
			Assert.That(template.Head.IsEmpty, Is.False, $"template {template.TemplateId} head item");
			Assert.That(template.Head.Item, Is.EqualTo(kevlar), $"template {template.TemplateId} head item");
		}
	}

	[Test]
	public void NewGameProfile_RollsVisualTraitsAndEquipsKevlar()
	{
		GameDataCatalog catalog = AssetDatabase.LoadAssetAtPath<GameDataCatalog>(c_CatalogPath);
		NewGameDefaults defaults = AssetDatabase.LoadAssetAtPath<NewGameDefaults>(c_DefaultsPath);
		Assert.That(catalog, Is.Not.Null);
		Assert.That(defaults, Is.Not.Null);

		NewGameProfileResult result = NewGameProfileFactory.Create(defaults, catalog);
		Assert.That(result.Success, Is.True);
		Assert.That(result.Profile, Is.Not.Null);
		Assert.That(result.Profile.units.Count, Is.GreaterThan(0));

		for (int i = 0; i < result.Profile.units.Count; i++)
		{
			UnitProfileData unit = result.Profile.units[i];
			Assert.That(unit, Is.Not.Null, $"unit {i}");
			Assert.That(unit.traits, Is.Not.Null, $"unit {i} traits");
			Assert.That(unit.traits.equipmentVisualPreferences.Count, Is.GreaterThan(0),
				$"unit {i} visual preferences");
			Assert.That(unit.loadout, Is.Not.Null, $"unit {i} loadout");
			Assert.That(string.IsNullOrWhiteSpace(unit.loadout.head.definitionId), Is.False,
				$"unit {i} helmet");
		}
	}

	[Test]
	public void UnitPrefab_HeadDecorationVariantsAreAssigned()
	{
		GameObject unitPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
			"Assets/Prefabs/Characters/Unit.prefab");
		Assert.That(unitPrefab, Is.Not.Null);

		UnitCharacterHeadAppearance headAppearance =
			unitPrefab.GetComponent<UnitCharacterHeadAppearance>();
		Assert.That(headAppearance, Is.Not.Null);

		string[] fields =
		{
			"m_MaleHairShort04", "m_MaleHairLongBack02", "m_MaleHairRaised03", "m_MaleHairCurly05",
			"m_MaleHairMessy06", "m_MaleHairStylish07", "m_MaleHairShavedSides08",
			"m_MaleHairShavedSidesLong10", "m_MaleHair01", "m_MaleHair09", "m_MaleHair11",
			"m_FemaleHair01", "m_FemaleHair02", "m_FemaleHair03", "m_FemaleHair04",
			"m_FemaleHairCap02", "m_FemaleHairCap02Alt", "m_FemaleHairHelmetShort05", "m_FemaleHair05",
			"m_Hat01", "m_Hat02", "m_Hat03", "m_Hat04", "m_Hat05", "m_Beanie01", "m_Hat06",
			"m_Hat07", "m_HatCap01", "m_HatCap02", "m_CowboyHat01",
			"m_Beard01", "m_Beard04Mustache", "m_Beard04", "m_Beard09Mustache", "m_Beard09",
			"m_Beard10", "m_Beard11", "m_Beard12", "m_Mustache01", "m_Beard02", "m_Beard03",
			"m_Beard05", "m_Beard06", "m_Beard07", "m_Beard08"
		};

		SerializedObject serialized = new SerializedObject(headAppearance);
		for (int i = 0; i < fields.Length; i++)
		{
			SerializedProperty property = serialized.FindProperty(fields[i]);
			Assert.That(property, Is.Not.Null, fields[i]);
			SerializedProperty prefab = property.FindPropertyRelative("m_Prefab");
			Assert.That(prefab, Is.Not.Null, fields[i] + ".m_Prefab");
			Assert.That(prefab.objectReferenceValue, Is.Not.Null, fields[i] + " prefab missing");
		}
	}

	private static CampInventoryRowView FindRow(CampInventoryPanelController _panel, CampInventoryDragKind _kind)
	{
		CampInventoryRowView[] rows = _panel.GetComponentsInChildren<CampInventoryRowView>(true);
		for (int i = 0; i < rows.Length; i++)
		{
			CampInventoryRowView row = rows[i];
			if (row != null && row.gameObject.activeInHierarchy && row.Kind == _kind)
				return row;
		}

		return null;
	}

	private static int FindTransferableBagIndex(CharacterInventory _from, CharacterInventory _to)
	{
		for (int i = 0; i < _from.BagCount; i++)
		{
			InventorySlotRuntimeData slot = _from.BagItems[i];
			float weight = slot.Definition != null ? slot.Definition.WeightKg : 0f;
			if (!slot.IsEmpty && _to.CargoWeightKg + weight <= _to.MaxBagWeightKg)
				return i;
		}

		return -1;
	}

	private static int FindVehicleBagIndex(VehicleInventory _inventory, string _itemInstanceId)
	{
		if (_inventory == null || string.IsNullOrWhiteSpace(_itemInstanceId))
			return -1;
		for (int i = 0; i < _inventory.BagCount; i++)
		{
			if (string.Equals(_inventory.BagItems[i].ItemInstanceId, _itemInstanceId, System.StringComparison.Ordinal))
				return i;
		}

		return -1;
	}

	private static ItemDefinition FindHeaviestAvailableItem(AvailableEquipmentLibrary _library)
	{
		if (_library == null)
			return null;

		ItemDefinition best = null;
		float bestWeight = -1f;
		for (int i = 0; i < _library.Items.Count; i++)
		{
			AvailableEquipmentLibrary.Entry entry = _library.Items[i];
			if (entry == null || entry.IsEmpty || entry.Definition == null)
				continue;
			float weight = entry.Definition.WeightKg;
			if (weight > bestWeight)
			{
				bestWeight = weight;
				best = entry.Definition;
			}
		}

		return best;
	}
}
#endif
