using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class RocketLauncherAlignmentPlayModeTests
{
	private const string c_ScenePath = "Assets/Scenes/Tests/EnemyAITestArena.unity";

	[UnityTest]
	public IEnumerator PlayerPointOrder_RootAndMuzzleAlignWithAimPoint_WhenDispersionDisabled()
	{
		SceneManager.LoadScene(c_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;
		bool previousNavFacing = PerformanceIsolation.DisableNavFacing;
		PerformanceIsolation.DisableNavFacing = false;

		EnemyAITestArenaController arena = Object.FindAnyObjectByType<EnemyAITestArenaController>();
		Assert.That(arena, Is.Not.Null);

		GameObject prefab = GetPrivate<GameObject>(arena, "m_UnitPrefab");
		ItemDefinition launcher = GetPrivate<ItemDefinition>(arena, "m_RpgLauncher");
		ItemDefinition rocket = GetPrivate<ItemDefinition>(arena, "m_RpgRocket");
		Assert.That(prefab, Is.Not.Null);
		Assert.That(launcher, Is.Not.Null);
		Assert.That(rocket, Is.Not.Null);

		Transform spawn = GameObject.Find("PlayerTargetSpawn")?.transform;
		Vector3 position = spawn != null ? spawn.position : new Vector3(0f, 0f, 60f);

		GameObject unit = Object.Instantiate(prefab, position, Quaternion.Euler(0f, 180f, 0f));
		unit.name = "RpgAlignmentTestUnit";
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
			Assert.That(inventory, Is.Not.Null);
			int bagIndex = FindLauncherBagIndex(inventory);
			Assert.That(bagIndex, Is.GreaterThanOrEqualTo(0));
			LoadLauncher(inventory, bagIndex);

			Vector3 aimPoint = position + Vector3.forward * 2f + Vector3.up * 30f;
			bool started = controller.TryStartOrderAtPoint(bagIndex, aimPoint, out RocketLauncherOrderDeny deny);
			Assert.That(started, Is.True, "order denied: " + deny);

			RocketLauncherOrderResult result = RocketLauncherOrderResult.None;
			controller.OrderFinished += r => result = r;
			float startedAt = Time.time;
			float maxLauncherRootAngle = 0f;
			while (result == RocketLauncherOrderResult.None && Time.time - startedAt < 15f)
			{
				Transform launcherRoot = controller.HandLauncherRoot;
				if (launcherRoot != null)
					maxLauncherRootAngle = Mathf.Max(maxLauncherRootAngle,
						Quaternion.Angle(launcherRoot.localRotation, Quaternion.identity));
				yield return null;
			}

			Assert.That(result, Is.EqualTo(RocketLauncherOrderResult.Completed), "order did not fire");
			Assert.That(maxLauncherRootAngle, Is.LessThan(0.01f),
				"launcher prefab root must remain identity in the hand");
			Assert.That(controller.LastFireTime, Is.GreaterThanOrEqualTo(startedAt));

			Vector3 aimDirection = controller.LastAimPoint - controller.LastRootPosition;
			aimDirection.y = 0f;
			Vector3 rootDirection = controller.LastRootForward;
			rootDirection.y = 0f;
			float rootAngle = aimDirection.sqrMagnitude > 0.001f && rootDirection.sqrMagnitude > 0.001f
				? Vector3.Angle(rootDirection, aimDirection)
				: 180f;
			Assert.That(rootAngle, Is.LessThan(5f), "root did not face the order point");

			float fireAngle = Vector3.Angle(
				controller.LastPerfectDirection,
				controller.LastFireDirection);
			Assert.That(fireAngle, Is.LessThan(0.2f), "fire direction differs from solved direction");

			float launcherAxisAngle = Vector3.Angle(
				controller.LastLauncherAxisForward,
				controller.LastFireDirection);
			Assert.That(launcherAxisAngle, Is.LessThan(0.2f),
				"launcher axis does not point along the actual projectile direction");
			Assert.That(Vector3.Angle(controller.LastMuzzleForward, controller.LastFireDirection),
				Is.LessThan(0.2f), "muzzle does not point along the actual projectile direction");
		}
		finally
		{
			PerformanceIsolation.DisableNavFacing = previousNavFacing;
			if (unit != null)
				Object.Destroy(unit);
		}
	}

	[UnityTest]
	public IEnumerator Disposable_PointOrderFiresOnceAndAlwaysRemovesLauncher()
	{
		SceneManager.LoadScene(c_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;
		bool previousNavFacing = PerformanceIsolation.DisableNavFacing;
		PerformanceIsolation.DisableNavFacing = false;

		EnemyAITestArenaController arena = Object.FindAnyObjectByType<EnemyAITestArenaController>();
		Assert.That(arena, Is.Not.Null);
		GameObject prefab = GetPrivate<GameObject>(arena, "m_UnitPrefab");
		ItemDefinition launcher = GetPrivate<ItemDefinition>(arena, "m_DisposableLauncher");
		Assert.That(prefab, Is.Not.Null);
		Assert.That(launcher, Is.Not.Null);
		Transform spawn = GameObject.Find("PlayerTargetSpawn")?.transform;
		Vector3 position = spawn != null ? spawn.position : new Vector3(0f, 0f, 60f);

		GameObject unit = Object.Instantiate(prefab, position, Quaternion.Euler(0f, 180f, 0f));
		unit.name = "DisposableLauncherTestUnit";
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

			UnitRocketLauncherOrderController controller =
				unit.GetComponentInChildren<UnitRocketLauncherOrderController>(true);
			Assert.That(controller, Is.Not.Null);
			CharacterInventory inventory = unit.GetComponent<CharacterInventory>();
			int bagIndex = FindLauncherBagIndex(inventory);
			Assert.That(bagIndex, Is.GreaterThanOrEqualTo(0));

			RocketLauncherOrderResult result = RocketLauncherOrderResult.None;
			controller.OrderFinished += r => result = r;
			Vector3 aimPoint = unit.transform.position + Vector3.forward * 2f + Vector3.up * 30f;
			float startedAt = Time.time;
			Assert.That(controller.TryStartOrderAtPoint(bagIndex, aimPoint, out RocketLauncherOrderDeny deny),
				Is.True, "disposable order denied: " + deny);
			Transform discardedRoot = controller.HandLauncherRoot;
			Assert.That(discardedRoot, Is.Not.Null, "disposable visual was not spawned in hand");

			float maxLauncherRootAngle = 0f;
			while (result == RocketLauncherOrderResult.None && Time.time - startedAt < 15f)
			{
				Transform launcherRoot = controller.HandLauncherRoot;
				if (launcherRoot != null)
					maxLauncherRootAngle = Mathf.Max(maxLauncherRootAngle,
						Quaternion.Angle(launcherRoot.localRotation, Quaternion.identity));
				yield return null;
			}

			Assert.That(result, Is.EqualTo(RocketLauncherOrderResult.Completed), "disposable did not fire");
			Assert.That(controller.LastFireTime, Is.GreaterThanOrEqualTo(startedAt));
			Assert.That(controller.HandLauncherRoot, Is.Null, "disposable visual is still held");
			Assert.That(discardedRoot, Is.Not.Null, "discarded disposable launcher was destroyed");
			Rigidbody discardedBody = discardedRoot.GetComponent<Rigidbody>();
			Assert.That(discardedBody, Is.Not.Null, "discarded disposable launcher has no Rigidbody");
			Assert.That(discardedBody.isKinematic, Is.False, "discarded disposable launcher physics must be active");
			string[] discardedVisualParts =
			{
				"SM_Wep_RocketLauncher_01",
				"SM_Wep_RocketLauncher_Handle_01",
				"SM_Wep_RocketLauncher_Handle_02",
				"polySurface801",
			};
			for (int i = 0; i < discardedVisualParts.Length; i++)
			{
				Transform part = FindChildRecursive(discardedRoot, discardedVisualParts[i]);
				Assert.That(part, Is.Not.Null, "Missing discarded disposable visual part: " + discardedVisualParts[i]);
				Assert.That(part.gameObject.activeInHierarchy, Is.True,
					$"Discarded disposable visual part '{discardedVisualParts[i]}' is hidden");
			}
			Assert.That(maxLauncherRootAngle, Is.LessThan(0.01f),
				"disposable prefab root must remain identity in the hand");
			Assert.That(Vector3.Angle(controller.LastMuzzleForward, controller.LastFireDirection),
				Is.LessThan(0.2f), "muzzle and dispersed projectile directions differ");
			Assert.That(FindLauncherBagIndex(inventory), Is.LessThan(0),
				"used disposable launcher remained in inventory");
			Assert.That(controller.HasAnyRocketLauncher(), Is.False,
				"used disposable launcher can be ordered again");
		}
		finally
		{
			PerformanceIsolation.DisableNavFacing = previousNavFacing;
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

	private static void LoadLauncher(CharacterInventory _inventory, int _bagIndex)
	{
		InventorySlotRuntimeData slot = _inventory.BagItems[_bagIndex];
		ItemInstanceState state = slot.InstanceState ?? ItemInstanceState.CreateForDefinition(slot.Definition);
		slot.InstanceState = state;
		state.EnsureRocketLauncherState(slot.Definition);
		state.RocketLauncherState.SetLoaded(true);
		_inventory.TrySetBagItemAt(_bagIndex, slot);
	}

	private static Transform FindChildRecursive(Transform _root, string _name)
	{
		if (_root == null)
			return null;

		Transform[] children = _root.GetComponentsInChildren<Transform>(true);
		for (int i = 0; i < children.Length; i++)
		{
			if (children[i] != null && children[i].name == _name)
				return children[i];
		}

		return null;
	}

	private static T GetPrivate<T>(object _target, string _fieldName) where T : class
	{
		FieldInfo field = _target.GetType().GetField(_fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
		return field?.GetValue(_target) as T;
	}
}
