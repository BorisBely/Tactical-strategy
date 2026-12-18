using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class RocketLauncherReloadFirstShotPlayModeTests
{
	private const string c_ScenePath = "Assets/Scenes/Tests/EnemyAITestArena.unity";

	[UnityTest]
	public IEnumerator Rpg7_FirstOrderLoadsOnly_SecondOrderFires()
	{
		SceneManager.LoadScene(c_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		EnemyAITestArenaController arena = Object.FindAnyObjectByType<EnemyAITestArenaController>();
		Assert.That(arena, Is.Not.Null);

		GameObject prefab = GetPrivate<GameObject>(arena, "m_UnitPrefab");
		ItemDefinition launcher = GetPrivate<ItemDefinition>(arena, "m_RpgLauncher");
		ItemDefinition rocket = GetPrivate<ItemDefinition>(arena, "m_RpgRocket");
		Transform spawn = GameObject.Find("PlayerTargetSpawn")?.transform;
		Vector3 position = spawn != null ? spawn.position : new Vector3(0f, 0f, 60f);

		GameObject unit = Object.Instantiate(prefab, position, Quaternion.Euler(0f, 180f, 0f));
		unit.name = "RpgReloadTestUnit";
		try
		{
			UnitFactionConfigurator configurator = unit.GetComponent<UnitFactionConfigurator>();
			if (configurator == null)
				configurator = unit.AddComponent<UnitFactionConfigurator>();
			var loadout = new UnitSpawnLoadout(
				null,
				null,
				null,
				new[] { launcher, rocket },
				System.Array.Empty<ItemDefinition>(),
				null);
			configurator.Configure(UnitFactionConfigurator.CreatePlayerConfig(loadout, true, unit.name));
			configurator.ApplyConfiguration();
			configurator.ActivateSpawnedControl();
			yield return null;
			yield return null;

			UnitRocketLauncherOrderController controller =
				unit.GetComponentInChildren<UnitRocketLauncherOrderController>(true);
			Assert.That(controller, Is.Not.Null);
			controller.SuppressDispersionForDiagnostics = true;
			CharacterInventory inventory = unit.GetComponent<CharacterInventory>();
			int bagIndex = FindLauncherBagIndex(inventory);
			Assert.That(bagIndex, Is.GreaterThanOrEqualTo(0));

			Assert.That(controller.NeedsReloadBeforeFirstShot(out bool hasRocket), Is.True);
			Assert.That(hasRocket, Is.True);

			RocketLauncherOrderResult reloadResult = RocketLauncherOrderResult.None;
			controller.OrderFinished += r => reloadResult = r;
			Vector3 reloadPoint = unit.transform.position + Vector3.forward * 2f + Vector3.up * 30f;
			Assert.That(controller.TryStartManualPointOrder(reloadPoint, out RocketLauncherOrderDeny reloadDeny),
				Is.True, "first manual click denied: " + reloadDeny);
			float reloadStarted = Time.time;
			while (reloadResult == RocketLauncherOrderResult.None && Time.time - reloadStarted < 10f)
				yield return null;
			Assert.That(reloadResult, Is.EqualTo(RocketLauncherOrderResult.Completed),
				"first manual click must reload only and finish with a loaded RPG");
			Assert.That(controller.LastFireTime, Is.LessThan(reloadStarted),
				"first manual click must not fire");
			Assert.That(controller.NeedsReloadBeforeFirstShot(out _), Is.False,
				"RPG-7 must be loaded after the first click");

			bool fireFinished = false;
			RocketLauncherOrderResult fireResult = RocketLauncherOrderResult.None;
			controller.OrderFinished += r =>
			{
				fireResult = r;
				fireFinished = true;
			};

			Vector3 aimPoint = unit.transform.position + Vector3.forward * 2f + Vector3.up * 30f;
			Assert.That(controller.TryStartManualPointOrder(aimPoint, out RocketLauncherOrderDeny deny),
				Is.True, "second order denied: " + deny);

			float fireStarted = Time.time;
			while (!fireFinished && Time.time - fireStarted < 15f)
				yield return null;

			Assert.That(fireFinished, Is.True, "second order did not finish");
			Assert.That(fireResult, Is.EqualTo(RocketLauncherOrderResult.Completed));
			Assert.That(controller.LastFireTime, Is.GreaterThanOrEqualTo(fireStarted));
		}
		finally
		{
			if (unit != null)
				Object.Destroy(unit);
		}
	}

	[UnityTest]
	public IEnumerator Rpg7_FirstPointOrderReloadsAndFires_RocketVisualTracksState()
	{
		SceneManager.LoadScene(c_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		EnemyAITestArenaController arena = Object.FindAnyObjectByType<EnemyAITestArenaController>();
		Assert.That(arena, Is.Not.Null);
		GameObject prefab = GetPrivate<GameObject>(arena, "m_UnitPrefab");
		ItemDefinition launcher = GetPrivate<ItemDefinition>(arena, "m_RpgLauncher");
		ItemDefinition rocket = GetPrivate<ItemDefinition>(arena, "m_RpgRocket");
		Transform spawn = GameObject.Find("PlayerTargetSpawn")?.transform;
		Vector3 position = spawn != null ? spawn.position : new Vector3(0f, 0f, 60f);

		GameObject unit = Object.Instantiate(prefab, position, Quaternion.Euler(0f, 180f, 0f));
		unit.name = "RpgFirstPointOrderTestUnit";
		try
		{
			UnitFactionConfigurator configurator = unit.GetComponent<UnitFactionConfigurator>();
			if (configurator == null)
				configurator = unit.AddComponent<UnitFactionConfigurator>();
			var loadout = new UnitSpawnLoadout(
				null,
				null,
				null,
				new[] { rocket, rocket, launcher },
				System.Array.Empty<ItemDefinition>(),
				null);
			configurator.Configure(UnitFactionConfigurator.CreatePlayerConfig(loadout, true, unit.name));
			configurator.ApplyConfiguration();
			configurator.ActivateSpawnedControl();
			yield return null;
			yield return null;

			UnitRocketLauncherOrderController controller =
				unit.GetComponentInChildren<UnitRocketLauncherOrderController>(true);
			Assert.That(controller, Is.Not.Null);
			controller.SuppressDispersionForDiagnostics = true;
			CharacterInventory inventory = unit.GetComponent<CharacterInventory>();
			int bagIndex = FindLauncherBagIndex(inventory);
			Assert.That(bagIndex, Is.GreaterThanOrEqualTo(0));
			Assert.That(controller.NeedsReloadBeforeFirstShot(out bool hasRocket), Is.True);
			Assert.That(hasRocket, Is.True);

			RocketLauncherOrderResult result = RocketLauncherOrderResult.None;
			controller.OrderFinished += r => result = r;
			Vector3 aimPoint = unit.transform.position + Vector3.forward * 2f + Vector3.up * 30f;
			float startedAt = Time.time;
			Assert.That(controller.TryStartOrderAtPoint(bagIndex, aimPoint, out RocketLauncherOrderDeny deny),
				Is.True, "first point order denied: " + deny);

			bool sawLoadedVisual = false;
			bool sawUnloadedVisualAfterShot = false;
			float maxRootAngle = 0f;
			while (result == RocketLauncherOrderResult.None && Time.time - startedAt < 20f)
			{
				Transform root = controller.HandLauncherRoot;
				if (root != null)
				{
					maxRootAngle = Mathf.Max(maxRootAngle,
						Quaternion.Angle(root.localRotation, Quaternion.identity));
					Transform socket = RocketLauncherVisualUtility.FindRocketSocket(root);
					if (socket != null)
					{
						if (socket.gameObject.activeSelf)
							sawLoadedVisual = true;
						else if (sawLoadedVisual)
							sawUnloadedVisualAfterShot = true;
					}
				}
				yield return null;
			}

			Assert.That(result, Is.EqualTo(RocketLauncherOrderResult.Completed),
				"the first targeted order must reload and fire without a second command");
			Assert.That(controller.LastFireTime, Is.GreaterThanOrEqualTo(startedAt));
			Assert.That(sawLoadedVisual, Is.True, "loaded rocket was never visible in the RPG");
			Assert.That(sawUnloadedVisualAfterShot, Is.True, "rocket visual stayed visible after the shot");
			Assert.That(maxRootAngle, Is.LessThan(0.01f), "launcher prefab root rotated in the hand");
			Assert.That(Vector3.Angle(controller.LastMuzzleForward, controller.LastFireDirection),
				Is.LessThan(0.2f), "muzzle and projectile directions differ");

			bagIndex = FindLauncherBagIndex(inventory);
			Assert.That(bagIndex, Is.EqualTo(1),
				"launcher bag index must shift exactly once when the first rocket is removed");
			Assert.That(inventory.TryGetInventorySlot(false, bagIndex, out InventorySlotRuntimeData slot), Is.True);
			Assert.That(RocketLauncherVisualUtility.ResolveIsLoaded(slot), Is.False,
				"inventory state must be unloaded after the shot");
		}
		finally
		{
			if (unit != null)
				Object.Destroy(unit);
		}
	}

	[UnityTest]
	public IEnumerator EmptyRpg_CommandSelectedRocketLauncher_StartsReloadWithoutAimModeOrClick()
	{
		SceneManager.LoadScene(c_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		EnemyAITestArenaController arena = Object.FindAnyObjectByType<EnemyAITestArenaController>();
		Assert.That(arena, Is.Not.Null);
		GameObject prefab = GetPrivate<GameObject>(arena, "m_UnitPrefab");
		ItemDefinition launcher = GetPrivate<ItemDefinition>(arena, "m_RpgLauncher");
		ItemDefinition rocket = GetPrivate<ItemDefinition>(arena, "m_RpgRocket");
		Transform spawn = GameObject.Find("PlayerTargetSpawn")?.transform;
		Vector3 position = spawn != null ? spawn.position : new Vector3(0f, 0f, 60f);

		GameObject unit = Object.Instantiate(prefab, position, Quaternion.Euler(0f, 180f, 0f));
		unit.name = "RpgReloadCommandTestUnit";
		try
		{
			UnitFactionConfigurator configurator = unit.GetComponent<UnitFactionConfigurator>();
			if (configurator == null)
				configurator = unit.AddComponent<UnitFactionConfigurator>();
			var loadout = new UnitSpawnLoadout(
				null,
				null,
				null,
				new[] { launcher, rocket },
				System.Array.Empty<ItemDefinition>(),
				null);
			configurator.Configure(UnitFactionConfigurator.CreatePlayerConfig(loadout, true, unit.name));
			configurator.ApplyConfiguration();
			configurator.ActivateSpawnedControl();
			yield return null;
			yield return null;

			RtsUnitSelectionManager manager = RtsUnitSelectionManager.Instance;
			Assert.That(manager, Is.Not.Null, "EnemyAITestArena needs RtsUnitSelectionManager");
			RtsUnitMember member = unit.GetComponent<RtsUnitMember>();
			Assert.That(member, Is.Not.Null);
			manager.SetSelection(new List<RtsUnitMember> { member });

			UnitRocketLauncherOrderController controller =
				unit.GetComponentInChildren<UnitRocketLauncherOrderController>(true);
			Assert.That(controller, Is.Not.Null);
			controller.SuppressDispersionForDiagnostics = true;
			Assert.That(controller.NeedsReloadBeforeFirstShot(out bool hasRocket), Is.True);
			Assert.That(hasRocket, Is.True);

			RocketLauncherOrderResult reloadResult = RocketLauncherOrderResult.None;
			controller.OrderFinished += r => reloadResult = r;
			float reloadStarted = Time.time;
			manager.CommandSelectedRocketLauncher();

			Assert.That(IsRocketAimMode(manager), Is.False, "empty RPG must not enter aim mode");
			Assert.That(controller.CurrentPhase, Is.EqualTo(RocketLauncherOrderPhase.Reloading),
				"empty RPG must start reload immediately without waiting for a click");

			while (reloadResult == RocketLauncherOrderResult.None && Time.time - reloadStarted < 10f)
				yield return null;

			Assert.That(reloadResult, Is.EqualTo(RocketLauncherOrderResult.Completed),
				"immediate reload must complete with a loaded RPG");
			Assert.That(controller.LastFireTime, Is.LessThan(reloadStarted),
				"immediate reload must not fire");
			Assert.That(controller.NeedsReloadBeforeFirstShot(out _), Is.False,
				"RPG must be loaded after immediate reload");
			Assert.That(IsRocketAimMode(manager), Is.False,
				"immediate reload must not leave aim mode active");

			manager.CommandSelectedRocketLauncher();
			Assert.That(IsRocketAimMode(manager), Is.True, "loaded RPG must still enter aim mode");
			Assert.That(controller.CurrentPhase, Is.EqualTo(RocketLauncherOrderPhase.None),
				"loaded RPG aim mode must still wait for the target click");
			manager.CommandSelectedRocketLauncher();
			Assert.That(IsRocketAimMode(manager), Is.False, "repeated H must cancel rocket aim mode");
		}
		finally
		{
			if (unit != null)
				Object.Destroy(unit);
		}
	}

	[UnityTest]
	public IEnumerator EmptyRpg_RouteMenuReload_QueuesReloadOnlyWithoutAimMode()
	{
		SceneManager.LoadScene(c_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		EnemyAITestArenaController arena = Object.FindAnyObjectByType<EnemyAITestArenaController>();
		Assert.That(arena, Is.Not.Null);
		GameObject prefab = GetPrivate<GameObject>(arena, "m_UnitPrefab");
		ItemDefinition launcher = GetPrivate<ItemDefinition>(arena, "m_RpgLauncher");
		ItemDefinition rocket = GetPrivate<ItemDefinition>(arena, "m_RpgRocket");
		Transform spawn = GameObject.Find("PlayerTargetSpawn")?.transform;
		Vector3 position = spawn != null ? spawn.position : new Vector3(0f, 0f, 60f);

		GameObject unit = Object.Instantiate(prefab, position, Quaternion.Euler(0f, 180f, 0f));
		unit.name = "RpgRouteReloadTestUnit";
		try
		{
			UnitFactionConfigurator configurator = unit.GetComponent<UnitFactionConfigurator>();
			if (configurator == null)
				configurator = unit.AddComponent<UnitFactionConfigurator>();
			var loadout = new UnitSpawnLoadout(
				null,
				null,
				null,
				new[] { launcher, rocket },
				System.Array.Empty<ItemDefinition>(),
				null);
			configurator.Configure(UnitFactionConfigurator.CreatePlayerConfig(loadout, true, unit.name));
			configurator.ApplyConfiguration();
			configurator.ActivateSpawnedControl();
			yield return null;
			yield return null;

			RtsUnitSelectionManager manager = RtsUnitSelectionManager.Instance;
			Assert.That(manager, Is.Not.Null, "EnemyAITestArena needs RtsUnitSelectionManager");
			RtsUnitMember member = unit.GetComponent<RtsUnitMember>();
			Assert.That(member, Is.Not.Null);
			manager.SetSelection(new List<RtsUnitMember> { member });

			CharacterInventory inventory = unit.GetComponent<CharacterInventory>();
			int bagIndex = FindLauncherBagIndex(inventory);
			Assert.That(bagIndex, Is.GreaterThanOrEqualTo(0));
			Assert.That(manager.TryGetPrimarySelectedRocketLauncherController(out UnitRocketLauncherOrderController controller), Is.True);
			Assert.That(controller, Is.Not.Null);
			Assert.That(controller.NeedsReloadBeforeFirstShot(out bool hasRocket), Is.True);
			Assert.That(hasRocket, Is.True);

			MethodInfo handleMenuAction = typeof(RtsUnitSelectionManager).GetMethod(
				"HandleRouteInteractionMenuAction",
				BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.That(handleMenuAction, Is.Not.Null, "RtsUnitSelectionManager.HandleRouteInteractionMenuAction not found");
			handleMenuAction.Invoke(manager, new object[]
			{
				RouteInteractionMenuAction.RocketLauncher,
				member,
				0,
				unit.transform.position,
				bagIndex
			});

			Assert.That(IsRocketAimMode(manager), Is.False,
				"route menu reload on empty RPG must not enter aim mode");
			Assert.That(member.RocketLauncherOrderCount, Is.EqualTo(1),
				"route menu reload on empty RPG must queue a reload-only route order immediately");
			Assert.That(controller.CurrentPhase, Is.EqualTo(RocketLauncherOrderPhase.None),
				"route menu reload must not start firing aim");
		}
		finally
		{
			if (unit != null)
				Object.Destroy(unit);
		}
	}

	[UnityTest]
	public IEnumerator EmptyRpg_RouteReloadOrder_ExecutesAtAnchorWithoutAimOrFire()
	{
		SceneManager.LoadScene(c_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		EnemyAITestArenaController arena = Object.FindAnyObjectByType<EnemyAITestArenaController>();
		Assert.That(arena, Is.Not.Null);
		GameObject prefab = GetPrivate<GameObject>(arena, "m_UnitPrefab");
		ItemDefinition launcher = GetPrivate<ItemDefinition>(arena, "m_RpgLauncher");
		ItemDefinition rocket = GetPrivate<ItemDefinition>(arena, "m_RpgRocket");
		Transform spawn = GameObject.Find("PlayerTargetSpawn")?.transform;
		Vector3 position = spawn != null ? spawn.position : new Vector3(0f, 0f, 60f);

		GameObject unit = Object.Instantiate(prefab, position, Quaternion.Euler(0f, 180f, 0f));
		unit.name = "RpgRouteReloadExecTestUnit";
		try
		{
			UnitFactionConfigurator configurator = unit.GetComponent<UnitFactionConfigurator>();
			if (configurator == null)
				configurator = unit.AddComponent<UnitFactionConfigurator>();
			var loadout = new UnitSpawnLoadout(
				null,
				null,
				null,
				new[] { launcher, rocket },
				System.Array.Empty<ItemDefinition>(),
				null);
			configurator.Configure(UnitFactionConfigurator.CreatePlayerConfig(loadout, true, unit.name));
			configurator.ApplyConfiguration();
			configurator.ActivateSpawnedControl();
			yield return null;
			yield return null;

			RtsUnitSelectionManager manager = RtsUnitSelectionManager.Instance;
			Assert.That(manager, Is.Not.Null, "EnemyAITestArena needs RtsUnitSelectionManager");
			RtsUnitMember member = unit.GetComponent<RtsUnitMember>();
			Assert.That(member, Is.Not.Null);
			manager.SetSelection(new List<RtsUnitMember> { member });

			UnitRocketLauncherOrderController controller =
				unit.GetComponentInChildren<UnitRocketLauncherOrderController>(true);
			Assert.That(controller, Is.Not.Null);
			controller.SuppressDispersionForDiagnostics = true;
			CharacterInventory inventory = unit.GetComponent<CharacterInventory>();
			int bagIndex = FindLauncherBagIndex(inventory);
			Assert.That(bagIndex, Is.GreaterThanOrEqualTo(0));
			InventorySlotRuntimeData slot = inventory.BagItems[bagIndex];
			Vector3 anchor = unit.transform.position;

			MethodInfo activateOrder = typeof(RtsUnitMember).GetMethod(
				"TryActivateReachedRocketLauncherOrder",
				BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.That(activateOrder, Is.Not.Null,
				"RtsUnitMember.TryActivateReachedRocketLauncherOrder not found");

			member.AddRocketLauncherOrder(new RocketLauncherRouteOrder
			{
				BagIndex = bagIndex,
				LauncherInstance = slot.InstanceState,
				RouteSegmentIndex = 0,
				RouteSegmentT = 0f,
				WaypointPosition = anchor,
				HasTargetPosition = false
			});

			RocketLauncherOrderResult reloadResult = RocketLauncherOrderResult.None;
			controller.OrderFinished += r => reloadResult = r;
			float startedAt = Time.time;
			Assert.That((bool)activateOrder.Invoke(member, new object[] { anchor }), Is.True,
				"reload-only route order must activate at its anchor");
			Assert.That(IsRocketAimMode(manager), Is.False,
				"reload-only route order must not enter aim mode");
			Assert.That(controller.CurrentPhase, Is.EqualTo(RocketLauncherOrderPhase.Reloading),
				"reload-only route order must start reload, not aim");

			while (reloadResult == RocketLauncherOrderResult.None && Time.time - startedAt < 10f)
				yield return null;

			Assert.That(reloadResult, Is.EqualTo(RocketLauncherOrderResult.Completed),
				"reload-only route order must complete with a loaded RPG");
			Assert.That(controller.LastFireTime, Is.LessThan(startedAt),
				"reload-only route order must not fire");
			Assert.That(controller.NeedsReloadBeforeFirstShot(out _), Is.False,
				"RPG must be loaded after the route reload");
			Assert.That(IsRocketAimMode(manager), Is.False);

			float loadedAt = Time.time;
			float lastFireTime = controller.LastFireTime;
			member.AddRocketLauncherOrder(new RocketLauncherRouteOrder
			{
				BagIndex = bagIndex,
				LauncherInstance = slot.InstanceState,
				RouteSegmentIndex = 0,
				RouteSegmentT = 0f,
				WaypointPosition = anchor,
				HasTargetPosition = false
			});
			Assert.That((bool)activateOrder.Invoke(member, new object[] { anchor }), Is.True,
				"loaded reload-only route order must be consumed at its anchor");
			Assert.That(IsRocketAimMode(manager), Is.False,
				"already loaded reload-only route order must not enter aim mode");
			Assert.That(controller.CurrentPhase, Is.EqualTo(RocketLauncherOrderPhase.None),
				"already loaded reload-only route order must be skipped without firing");
			yield return null;
			Assert.That(controller.CurrentPhase, Is.EqualTo(RocketLauncherOrderPhase.None),
				"already loaded reload-only route order must not start an aim order");
			Assert.That(controller.LastFireTime, Is.EqualTo(lastFireTime).Within(0.0001f),
				"already loaded reload-only route order must not fire");
			Assert.That(member.RocketLauncherOrderCount, Is.EqualTo(0));
			Assert.That(Time.time, Is.GreaterThanOrEqualTo(loadedAt));
		}
		finally
		{
			if (unit != null)
				Object.Destroy(unit);
		}
	}

	[UnityTest]
	public IEnumerator EmptyRpg_WithoutRocket_DoesNotEnterAimOrQueueOrder()
	{
		SceneManager.LoadScene(c_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		EnemyAITestArenaController arena = Object.FindAnyObjectByType<EnemyAITestArenaController>();
		Assert.That(arena, Is.Not.Null);
		GameObject prefab = GetPrivate<GameObject>(arena, "m_UnitPrefab");
		ItemDefinition launcher = GetPrivate<ItemDefinition>(arena, "m_RpgLauncher");
		Transform spawn = GameObject.Find("PlayerTargetSpawn")?.transform;
		Vector3 position = spawn != null ? spawn.position : new Vector3(0f, 0f, 60f);

		GameObject unit = Object.Instantiate(prefab, position, Quaternion.Euler(0f, 180f, 0f));
		unit.name = "RpgNoRocketTestUnit";
		try
		{
			UnitFactionConfigurator configurator = unit.GetComponent<UnitFactionConfigurator>();
			if (configurator == null)
				configurator = unit.AddComponent<UnitFactionConfigurator>();
			var loadout = new UnitSpawnLoadout(
				null,
				null,
				null,
				new[] { launcher },
				System.Array.Empty<ItemDefinition>(),
				null);
			configurator.Configure(UnitFactionConfigurator.CreatePlayerConfig(loadout, true, unit.name));
			configurator.ApplyConfiguration();
			configurator.ActivateSpawnedControl();
			yield return null;
			yield return null;

			RtsUnitSelectionManager manager = RtsUnitSelectionManager.Instance;
			Assert.That(manager, Is.Not.Null, "EnemyAITestArena needs RtsUnitSelectionManager");
			RtsUnitMember member = unit.GetComponent<RtsUnitMember>();
			Assert.That(member, Is.Not.Null);
			manager.SetSelection(new List<RtsUnitMember> { member });

			UnitRocketLauncherOrderController controller =
				unit.GetComponentInChildren<UnitRocketLauncherOrderController>(true);
			Assert.That(controller, Is.Not.Null);
			Assert.That(controller.NeedsReloadBeforeFirstShot(out bool hasRocket), Is.True);
			Assert.That(hasRocket, Is.False);

			manager.CommandSelectedRocketLauncher();
			Assert.That(IsRocketAimMode(manager), Is.False,
				"empty RPG without a rocket must not enter aim mode via H");
			Assert.That(controller.CurrentPhase, Is.EqualTo(RocketLauncherOrderPhase.None),
				"empty RPG without a rocket must not start an order via H");

			CharacterInventory inventory = unit.GetComponent<CharacterInventory>();
			int bagIndex = FindLauncherBagIndex(inventory);
			Assert.That(bagIndex, Is.GreaterThanOrEqualTo(0));
			MethodInfo handleMenuAction = typeof(RtsUnitSelectionManager).GetMethod(
				"HandleRouteInteractionMenuAction",
				BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.That(handleMenuAction, Is.Not.Null,
				"RtsUnitSelectionManager.HandleRouteInteractionMenuAction not found");
			handleMenuAction.Invoke(manager, new object[]
			{
				RouteInteractionMenuAction.RocketLauncher,
				member,
				0,
				unit.transform.position,
				bagIndex
			});

			Assert.That(IsRocketAimMode(manager), Is.False,
				"empty RPG without a rocket must not enter aim mode via route menu");
			Assert.That(member.RocketLauncherOrderCount, Is.EqualTo(0),
				"empty RPG without a rocket must not queue a route order");
			Assert.That(controller.CurrentPhase, Is.EqualTo(RocketLauncherOrderPhase.None));
		}
		finally
		{
			if (unit != null)
				Object.Destroy(unit);
		}
	}

	private static int FindLauncherBagIndex(CharacterInventory _inventory)
	{
		for (int i = 0; i < _inventory.BagCount; i++)
		{
			if (_inventory.BagItems[i].Definition != null &&
			    _inventory.BagItems[i].Definition.IsRocketLauncher)
				return i;
		}

		return -1;
	}

	private static bool IsRocketAimMode(RtsUnitSelectionManager _manager)
	{
		FieldInfo field = typeof(RtsUnitSelectionManager).GetField(
			"m_IsRocketAimMode",
			BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.That(field, Is.Not.Null, "RtsUnitSelectionManager.m_IsRocketAimMode not found");
		return (bool)field.GetValue(_manager);
	}

	private static T GetPrivate<T>(object _target, string _fieldName) where T : class
	{
		FieldInfo field = _target.GetType().GetField(_fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
		return field?.GetValue(_target) as T;
	}
}
