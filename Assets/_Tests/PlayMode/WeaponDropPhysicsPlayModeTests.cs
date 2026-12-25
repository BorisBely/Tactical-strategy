using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class WeaponDropPhysicsPlayModeTests
{
	#region Constants
	private const string c_DisposablePrefabPath =
		"Assets/Prefabs/Weapons/RocketLaunchers/Equipped/Equipped_DisposableLauncher.prefab";
	private const string c_RocketLauncherDataPath = "Assets/GameData/Combat/RocketLauncherData.asset";

	private static readonly string[] c_DropItemPaths =
	{
		"Assets/GameData/Inventory/AK/Item_Weapon_AK47.asset",
		"Assets/GameData/Inventory/M4/Item_Weapon_M4_ModA_1.asset",
		"Assets/GameData/Inventory/RocketLaunchers/Item_Weapon_Rpg7.asset",
		"Assets/GameData/Inventory/RocketLaunchers/Item_Weapon_DisposableRocketLauncher.asset"
	};

	private const float c_SettleTimeoutSeconds = 12f;
	private const float c_GroundTolerance = 0.04f;
	#endregion

	#region Tests
	[UnityTest]
	public IEnumerator DiscardedDisposableLauncher_SettlesWithoutVisualClipping()
	{
		Vector3 origin = new Vector3(1000f, 0f, 1000f);
		GameObject ground = CreateGround(origin, 24f);
		GameObject holder = new GameObject("DisposableHolder");
		GameObject handlerObject = new GameObject("DisposableDiscardHandler");
		GameObject weapon = null;
		GameObject discarded = null;
		float previousTimeScale = Time.timeScale;
		Time.timeScale = 1f;

		try
		{
			RocketLauncherData data = AssetDatabase.LoadAssetAtPath<RocketLauncherData>(c_RocketLauncherDataPath);
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(c_DisposablePrefabPath);
			Assert.That(data, Is.Not.Null, "Missing RocketLauncherData: " + c_RocketLauncherDataPath);
			Assert.That(prefab, Is.Not.Null, "Missing disposable launcher prefab: " + c_DisposablePrefabPath);

			holder.transform.SetPositionAndRotation(origin + Vector3.up * 1.6f, Quaternion.Euler(8f, 35f, 0f));
			weapon = Object.Instantiate(prefab);
			weapon.transform.SetParent(holder.transform, false);
			weapon.transform.localPosition = Vector3.zero;
			weapon.transform.localRotation = Quaternion.identity;

			UnitDisposableLauncherHandler handler = handlerObject.AddComponent<UnitDisposableLauncherHandler>();
			discarded = handler.DiscardLauncherVisual(weapon, null, -1, data, holder.transform);
			Assert.That(discarded, Is.Not.Null, "DiscardLauncherVisual returned null");

			Rigidbody body = discarded.GetComponent<Rigidbody>();
			Assert.That(body, Is.Not.Null, "Discarded launcher has no Rigidbody");
			Assert.That(body.isKinematic, Is.False);
			BoxCollider box = discarded.GetComponent<BoxCollider>();
			Assert.That(box, Is.Not.Null, "Discarded launcher has no fitted BoxCollider");
			Physics.SyncTransforms();
			AssertColliderEnclosesVisual(discarded, box, "immediately after discard");

			yield return WaitForBodiesToSettle(new List<Rigidbody> { body });
			Physics.SyncTransforms();

			AssertColliderEnclosesVisual(discarded, box, "after settling");
			AssertSettledOnGround(discarded, box, origin.y, "discarded disposable launcher");
		}
		finally
		{
			Time.timeScale = previousTimeScale;
			if (discarded != null)
				Object.Destroy(discarded);
			if (weapon != null)
				Object.Destroy(weapon);
			if (handlerObject != null)
				Object.Destroy(handlerObject);
			if (holder != null)
				Object.Destroy(holder);
			if (ground != null)
				Object.Destroy(ground);
		}
	}

	[UnityTest]
	public IEnumerator InventoryDroppedWeapons_SettleWithoutVisualClipping()
	{
		Vector3 origin = new Vector3(1100f, 0f, 1100f);
		GameObject ground = CreateGround(origin, 30f);
		var instances = new List<GameObject>();
		var bodies = new List<Rigidbody>();
		float previousTimeScale = Time.timeScale;
		Time.timeScale = 1f;

		try
		{
			for (int i = 0; i < c_DropItemPaths.Length; i++)
			{
				ItemDefinition item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(c_DropItemPaths[i]);
				Assert.That(item, Is.Not.Null, "Missing drop item: " + c_DropItemPaths[i]);
				Assert.That(item.DropWorldPrefab, Is.Not.Null, "Missing DropWorldPrefab: " + c_DropItemPaths[i]);

				Vector3 position = origin + new Vector3((i - 1.5f) * 3.2f, 2f, 0f);
				Quaternion rotation = Quaternion.Euler(15f, 25f * i, 10f);
				GameObject instance = Object.Instantiate(item.DropWorldPrefab, position, rotation);
				instance.name = "DropSettle_" + item.name;
				instances.Add(instance);

				Rigidbody body = instance.GetComponent<Rigidbody>();
				Assert.That(body, Is.Not.Null, "Drop prefab has no Rigidbody: " + item.name);
				body.linearVelocity = Vector3.zero;
				body.angularVelocity = Vector3.zero;
				bodies.Add(body);
			}

			yield return WaitForBodiesToSettle(bodies);
			Physics.SyncTransforms();

			for (int i = 0; i < instances.Count; i++)
			{
				GameObject instance = instances[i];
				BoxCollider box = instance.GetComponent<BoxCollider>();
				Assert.That(box, Is.Not.Null, "Drop prefab has no root BoxCollider: " + instance.name);
				AssertColliderEnclosesVisual(instance, box, "after settling");
				AssertSettledOnGround(instance, box, origin.y, instance.name);
			}
		}
		finally
		{
			Time.timeScale = previousTimeScale;
			for (int i = 0; i < instances.Count; i++)
			{
				if (instances[i] != null)
					Object.Destroy(instances[i]);
			}
			if (ground != null)
				Object.Destroy(ground);
		}
	}
	#endregion

	#region Helpers
	private static GameObject CreateGround(Vector3 _topCenter, float _size)
	{
		GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
		ground.name = "WeaponDropTestGround";
		ground.transform.SetPositionAndRotation(_topCenter + Vector3.down * 0.5f, Quaternion.identity);
		ground.transform.localScale = new Vector3(_size, 1f, _size);
		return ground;
	}

	private static IEnumerator WaitForBodiesToSettle(List<Rigidbody> _bodies)
	{
		yield return new WaitForFixedUpdate();
		float deadline = Time.time + c_SettleTimeoutSeconds;
		int stationaryFrames = 0;
		while (Time.time < deadline)
		{
			bool allSlow = true;
			for (int i = 0; i < _bodies.Count; i++)
			{
				Rigidbody body = _bodies[i];
				if (body == null)
					continue;
				if (!body.IsSleeping() &&
				    (body.linearVelocity.sqrMagnitude > 0.0025f || body.angularVelocity.sqrMagnitude > 0.01f))
				{
					allSlow = false;
					break;
				}
			}

			stationaryFrames = allSlow ? stationaryFrames + 1 : 0;
			if (stationaryFrames >= 8)
				yield break;

			yield return new WaitForFixedUpdate();
		}
	}

	private static void AssertColliderEnclosesVisual(GameObject _root, BoxCollider _box, string _phase)
	{
		Assert.That(TryGetVisibleWorldBounds(_root, out Bounds visual), Is.True,
			$"{_root.name}: no visible geometry {_phase}");
		Bounds colliderBounds = _box.bounds;
		Assert.That(colliderBounds.min.x, Is.LessThanOrEqualTo(visual.min.x + 0.003f), $"{_root.name}: X min not enclosed {_phase}");
		Assert.That(colliderBounds.min.y, Is.LessThanOrEqualTo(visual.min.y + 0.003f), $"{_root.name}: Y min not enclosed {_phase}");
		Assert.That(colliderBounds.min.z, Is.LessThanOrEqualTo(visual.min.z + 0.003f), $"{_root.name}: Z min not enclosed {_phase}");
		Assert.That(colliderBounds.max.x, Is.GreaterThanOrEqualTo(visual.max.x - 0.003f), $"{_root.name}: X max not enclosed {_phase}");
		Assert.That(colliderBounds.max.y, Is.GreaterThanOrEqualTo(visual.max.y - 0.003f), $"{_root.name}: Y max not enclosed {_phase}");
		Assert.That(colliderBounds.max.z, Is.GreaterThanOrEqualTo(visual.max.z - 0.003f), $"{_root.name}: Z max not enclosed {_phase}");
	}

	private static void AssertSettledOnGround(GameObject _root, BoxCollider _box, float _groundY, string _label)
	{
		Assert.That(TryGetVisibleWorldBounds(_root, out Bounds visual), Is.True, _label + ": no visible geometry");
		Bounds colliderBounds = _box.bounds;
		Assert.That(visual.min.y, Is.GreaterThanOrEqualTo(_groundY - c_GroundTolerance),
			$"{_label}: visual clipped into ground (minY={visual.min.y}, groundY={_groundY})");
		Assert.That(colliderBounds.min.y, Is.LessThanOrEqualTo(_groundY + c_GroundTolerance),
			$"{_label}: collider hovers above ground (minY={colliderBounds.min.y}, groundY={_groundY})");
		Assert.That(colliderBounds.min.y, Is.GreaterThanOrEqualTo(_groundY - c_GroundTolerance),
			$"{_label}: collider sank into ground (minY={colliderBounds.min.y}, groundY={_groundY})");
	}

	private static bool TryGetVisibleWorldBounds(GameObject _root, out Bounds _bounds)
	{
		_bounds = default;
		Renderer[] renderers = _root.GetComponentsInChildren<Renderer>(true);
		bool hasBounds = false;
		for (int i = 0; i < renderers.Length; i++)
		{
			Renderer renderer = renderers[i];
			if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
				continue;
			if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer))
				continue;

			if (!hasBounds)
			{
				_bounds = renderer.bounds;
				hasBounds = true;
			}
			else
			{
				_bounds.Encapsulate(renderer.bounds);
			}
		}

		return hasBounds;
	}
	#endregion
}
