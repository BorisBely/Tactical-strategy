using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;

public sealed class CampMovementPlayModeTests
{
	private const string c_CatalogPath = "Assets/GameData/Catalogs/GameDataCatalog.asset";
	private const string c_DefaultsPath = "Assets/GameData/Profile/NewGameDefaults.asset";
	private const string c_TemplateLibraryPath = "Assets/GameData/Profile/EquipmentTemplateLibrary.asset";
	private const int c_GroundLayer = 6;

	[UnityTest]
	public IEnumerator CampUnits_ActivateNavigation_GroupOrdersAndTacticalCommands()
	{
		GameDataCatalog catalog = AssetDatabase.LoadAssetAtPath<GameDataCatalog>(c_CatalogPath);
		NewGameDefaults defaults = AssetDatabase.LoadAssetAtPath<NewGameDefaults>(c_DefaultsPath);
		EquipmentTemplateLibrary templates = AssetDatabase.LoadAssetAtPath<EquipmentTemplateLibrary>(c_TemplateLibraryPath);
		Assert.That(catalog, Is.Not.Null);
		Assert.That(defaults, Is.Not.Null);
		Assert.That(templates, Is.Not.Null);

		string tempRoot = Path.Combine(
			Path.GetTempPath(),
			"MyProject001_CampMovementTests",
			System.Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(tempRoot);

		var created = new List<GameObject>();
		GameProfileService service = null;
		try
		{
			GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
			created.Add(ground);
			ground.name = "CampMovementGround";
			ground.layer = c_GroundLayer;
			ground.transform.position = Vector3.zero;
			ground.transform.localScale = new Vector3(5f, 1f, 5f);

			NavMeshSurface surface = ground.AddComponent<NavMeshSurface>();
			surface.collectObjects = CollectObjects.All;
			surface.useGeometry = NavMeshCollectGeometry.RenderMeshes;
			surface.layerMask = 1 << c_GroundLayer;
			surface.agentTypeID = 0;
			surface.BuildNavMesh();

			GameObject root = new GameObject("CampMovementTest");
			created.Add(root);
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

			Vector3[] spawnPoints =
			{
				new Vector3(-3f, 0f, -4f),
				new Vector3(-1f, 0f, -4f),
				new Vector3(1f, 0f, -4f),
				new Vector3(3f, 0f, -4f)
			};
			for (int i = 0; i < spawnPoints.Length; i++)
			{
				Assert.That(NavMesh.SamplePosition(spawnPoints[i], out _, 2f, NavMesh.AllAreas), Is.True,
					$"Spawn point {i} is not on the runtime NavMesh.");
				var marker = new GameObject($"UnitMarker_{i}");
				marker.transform.SetParent(unitMarkerRoot, false);
				marker.transform.position = spawnPoints[i];
				marker.AddComponent<CampUnitSpawnMarker>().SetIndex(i);
			}

			spawner.Configure(roster, unitsParent, unitMarkerRoot, vehiclesParent, vehicleMarkerRoot);

			var serviceObject = new GameObject("GameProfileService");
			created.Add(serviceObject);
			service = serviceObject.AddComponent<GameProfileService>();
			service.Configure(catalog, defaults, tempRoot);
			NewGameProfileResult newGame = service.CreateNewGame();
			Assert.That(newGame.Success, Is.True, newGame.Error);
			ProfileSaveData profile = service.ActiveProfile;
			if (profile.units.Count > spawnPoints.Length)
				profile.units.RemoveRange(spawnPoints.Length, profile.units.Count - spawnPoints.Length);
			profile.vehicles.Clear();

			Assert.That(spawner.SpawnRoster(profile, defaults, catalog), Is.True);
			yield return null;
			yield return null;

			Assert.That(roster.Units.Count, Is.EqualTo(spawnPoints.Length));
			var members = new List<RtsUnitMember>(spawnPoints.Length);
			for (int i = 0; i < roster.Units.Count; i++)
			{
				GameObject unit = roster.Units[i];
				NavMeshAgent agent = unit.GetComponentInChildren<NavMeshAgent>(true);
				UnitNavLocomotionDriver driver = unit.GetComponentInChildren<UnitNavLocomotionDriver>(true);
				UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
				RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
				UnitClickToMove click = unit.GetComponentInChildren<UnitClickToMove>(true);

				Assert.That(agent, Is.Not.Null);
				Assert.That(agent.enabled, Is.True);
				Assert.That(agent.isOnNavMesh, Is.True);
				Assert.That(driver, Is.Not.Null);
				Assert.That(driver.enabled, Is.True);
				Assert.That(ai, Is.Not.Null);
				Assert.That(ai.enabled, Is.True);
				Assert.That(ai.ControlMode, Is.EqualTo(UnitAIControlMode.Player));
				Assert.That(ai.CurrentState, Is.EqualTo(UnitAIState.Idle));
				Assert.That(member, Is.Not.Null);
				Assert.That(member.enabled, Is.True);
				Assert.That(click, Is.Not.Null);
				Assert.That(click.enabled, Is.True);
				Assert.That(click.DirectInputEnabled, Is.False);
				Assert.That(unit.GetComponent<UnitNavMoveCommand>(), Is.Not.Null);
				EnemyPatrolAI legacyPatrol = unit.GetComponentInChildren<EnemyPatrolAI>(true);
				Assert.That(legacyPatrol == null || !legacyPatrol.enabled, Is.True);
				members.Add(member);
			}

			GameObject cameraObject = new GameObject("CampMovementCamera");
			created.Add(cameraObject);
			cameraObject.tag = "MainCamera";
			cameraObject.transform.position = new Vector3(0f, 18f, -20f);
			cameraObject.transform.LookAt(new Vector3(0f, 1f, 0f));
			Camera camera = cameraObject.AddComponent<Camera>();
			camera.fieldOfView = 60f;

			GameObject selectionObject = new GameObject("CampMovementSelection");
			created.Add(selectionObject);
			var selection = selectionObject.AddComponent<CampSelectionService>();
			var windowCoordinator = selectionObject.AddComponent<CampWindowCoordinator>();
			var manager = selectionObject.AddComponent<RtsUnitSelectionManager>();
			manager.ConfigureCamp(camera, 1 << 7, 1 << c_GroundLayer);
			var bridge = selectionObject.AddComponent<CampUnitSelectionBridge>();
			bridge.Configure(selection, windowCoordinator, manager);
			yield return null;
			yield return null;

			manager.SetSelection(new List<RtsUnitMember>(members));
			Assert.That(manager.SelectedUnitCount, Is.EqualTo(members.Count));
			Assert.That(selection.SelectedUnit, Is.SameAs(members[0].gameObject));

			selection.Select(members[1].gameObject);
			Assert.That(manager.SelectedUnitCount, Is.EqualTo(1));
			Assert.That(manager.IsUnitSelected(members[1]), Is.True);

			manager.SetSelection(new List<RtsUnitMember>(members));
			Vector3 target = new Vector3(0f, 0f, 4f);
			Assert.That(manager.IssueGroupMove(new List<RtsUnitMember>(members), target, UnitClickToMove.MoveTier.Walk),
				Is.EqualTo(members.Count));
			yield return new WaitForSecondsRealtime(0.4f);
			for (int i = 0; i < members.Count; i++)
			{
				UnitNavLocomotionDriver driver = members[i].GetComponentInChildren<UnitNavLocomotionDriver>(true);
				Assert.That(driver.CurrentMoveTier, Is.EqualTo(UnitNavLocomotionDriver.MoveTier.Walk));
				UnitAIController ai = members[i].GetComponentInChildren<UnitAIController>(true);
				Assert.That(ai.CurrentState, Is.EqualTo(UnitAIState.Idle));
			}

			Assert.That(manager.IssueGroupMove(new List<RtsUnitMember>(members), target, UnitClickToMove.MoveTier.Run),
				Is.EqualTo(members.Count));
			yield return new WaitForSecondsRealtime(0.6f);
			for (int i = 0; i < members.Count; i++)
			{
				UnitNavLocomotionDriver driver = members[i].GetComponentInChildren<UnitNavLocomotionDriver>(true);
				Assert.That(driver.CurrentMoveTier, Is.EqualTo(UnitNavLocomotionDriver.MoveTier.Run));
			}

			Vector3 sprintTarget = new Vector3(0f, 0f, 10f);
			Assert.That(manager.IssueGroupMove(new List<RtsUnitMember>(members), sprintTarget, UnitClickToMove.MoveTier.Sprint),
				Is.EqualTo(members.Count));
			yield return new WaitForSecondsRealtime(0.6f);
			for (int i = 0; i < members.Count; i++)
			{
				UnitNavLocomotionDriver driver = members[i].GetComponentInChildren<UnitNavLocomotionDriver>(true);
				Assert.That(driver.CurrentMoveTier, Is.EqualTo(UnitNavLocomotionDriver.MoveTier.Sprint));
			}

			float timeout = 6f;
			while (timeout > 0f)
			{
				bool allNear = true;
				for (int i = 0; i < members.Count; i++)
				{
					if (PlanarDistance(members[i].transform.position, sprintTarget) > 10f)
					{
						allNear = false;
						break;
					}
				}

				if (allNear)
					break;
				timeout -= Time.unscaledDeltaTime;
				yield return null;
			}

			for (int i = 0; i < members.Count; i++)
			{
				NavMeshAgent agent = members[i].GetComponentInChildren<NavMeshAgent>(true);
				Assert.That(agent.isOnNavMesh, Is.True);
			}

			Assert.That(service.IsDirty, Is.False);
			UnitAIController tacticalAi = members[0].GetComponentInChildren<UnitAIController>(true);
			GameCommandResult defensResult = GameCommandService.Issue(
				members[0].gameObject,
				TacticalCommand.Defense(new Vector3(0f, 0f, 0f), TacticalCommandSource.Game));
			Assert.That(defensResult.Accepted, Is.True);
			yield return new WaitForSecondsRealtime(0.2f);
			Assert.That(tacticalAi.CurrentState, Is.EqualTo(UnitAIState.Defense));
			GameCommandResult cancelResult = GameCommandService.Issue(
				members[0].gameObject,
				TacticalCommand.Cancel(TacticalCommandSource.Game));
			Assert.That(cancelResult.Accepted, Is.True);
			yield return new WaitForSecondsRealtime(0.2f);
			Assert.That(tacticalAi.CurrentState, Is.EqualTo(UnitAIState.Idle));

			var cinematicCamera = cameraObject.AddComponent<CampCinematicCameraController>();
			var loadout = selectionObject.AddComponent<CampUnitLoadoutService>();
			var inventoryEdit = selectionObject.AddComponent<CampInventoryEditService>();
			inventoryEdit.Configure(service, catalog, null);
			var inventoryPanel = selectionObject.AddComponent<CampInventoryPanelController>();
			inventoryPanel.Configure(service, catalog, inventoryEdit, roster);
			var screen = selectionObject.AddComponent<CampPresetScreenController>();
			screen.Configure(roster, selection, loadout, templates, catalog, null, null, null, service);
			windowCoordinator.Configure(screen, inventoryPanel, cinematicCamera);

			Assert.That(manager.IssueGroupMove(new List<RtsUnitMember>(members), new Vector3(0f, 0f, 18f),
				UnitClickToMove.MoveTier.Walk), Is.EqualTo(members.Count));
			yield return new WaitForSecondsRealtime(0.45f);
			screen.Show();
			yield return null;
			windowCoordinator.SyncCinematicCamera();
			yield return null;
			yield return null;

			Assert.That(screen.IsOpen, Is.True);
			Assert.That(manager.InputBlocked, Is.True);
			Assert.That(cinematicCamera.IsActive, Is.True);
			Assert.That(cinematicCamera.Target, Is.SameAs(selection.SelectedUnit));
			Assert.That(manager.SelectedUnitCount, Is.EqualTo(members.Count));

			Vector3 unitStart = selection.SelectedUnit.transform.position;
			yield return new WaitForSecondsRealtime(2.4f);
			Assert.That(PlanarDistance(selection.SelectedUnit.transform.position, unitStart), Is.GreaterThan(0.3f),
				"Units must keep moving while the camp window is open.");
			Assert.That(cinematicCamera.IsActive, Is.True);
			Assert.That(cinematicCamera.Target, Is.SameAs(selection.SelectedUnit));
			Vector3 viewport = camera.WorldToViewportPoint(selection.SelectedUnit.transform.position + Vector3.up * 1.45f);
			Assert.That(viewport.x, Is.InRange(0.6f, 1.05f));
			Assert.That(viewport.y, Is.InRange(0.15f, 0.9f));

			Vector3 poseBeforeInventory = camera.transform.position;
			Quaternion rotationBeforeInventory = camera.transform.rotation;
			Assert.That(windowCoordinator.OpenInventory(), Is.True);
			yield return null;
			Assert.That(inventoryPanel.IsOpen, Is.True);
			Assert.That(screen.IsOpen, Is.False);
			Assert.That(manager.InputBlocked, Is.True);
			Assert.That(cinematicCamera.IsActive, Is.False);
			Assert.That(cinematicCamera.Target, Is.Null);
			unitStart = selection.SelectedUnit.transform.position;
			yield return new WaitForSecondsRealtime(0.7f);
			Assert.That(PlanarDistance(selection.SelectedUnit.transform.position, unitStart), Is.GreaterThan(0.2f),
				"Units must keep moving while the inventory panel is open.");
			Assert.That(cinematicCamera.IsActive, Is.False);
			Assert.That(cinematicCamera.Target, Is.Null);
			Assert.That(Vector3.Distance(camera.transform.position, poseBeforeInventory), Is.LessThan(0.01f));
			Assert.That(Quaternion.Angle(camera.transform.rotation, rotationBeforeInventory), Is.LessThan(0.1f));

			windowCoordinator.CloseInventory();
			yield return null;
			Assert.That(screen.IsOpen, Is.True);
			screen.Hide();
			windowCoordinator.SyncCinematicCamera();
			yield return null;
			Assert.That(manager.InputBlocked, Is.False);
			Assert.That(cinematicCamera.IsActive, Is.False);
		}
		finally
		{
			for (int i = 0; i < created.Count; i++)
			{
				if (created[i] != null)
					Object.Destroy(created[i]);
			}

			if (service != null)
				Object.Destroy(service.gameObject);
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

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		_a.y = 0f;
		_b.y = 0f;
		return Vector3.Distance(_a, _b);
	}
}
