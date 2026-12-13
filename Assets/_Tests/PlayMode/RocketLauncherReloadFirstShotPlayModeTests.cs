using System.Collections;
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
			configurator.Configure(UnitFactionConfigurator.CreatePlayerConfig(loadout, false, unit.name));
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
			configurator.Configure(UnitFactionConfigurator.CreatePlayerConfig(loadout, false, unit.name));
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

	private static T GetPrivate<T>(object _target, string _fieldName) where T : class
	{
		FieldInfo field = _target.GetType().GetField(_fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
		return field?.GetValue(_target) as T;
	}
}
