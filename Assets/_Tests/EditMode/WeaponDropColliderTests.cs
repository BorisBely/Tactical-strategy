using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class WeaponDropColliderTests
{
	#region Constants
	private const string c_InventoryRoot = "Assets/GameData/Inventory";
	private const float c_EnclosureTolerance = 0.003f;
	private const float c_MaxExtraPerAxis =
		WeaponVisualBoundsUtility.DefaultColliderPadding * 2f + c_EnclosureTolerance;
	#endregion

	#region Tests
	[Test]
	public void AllWeaponDropPrefabs_ColliderEnclosesVisibleMesh()
	{
		List<string> paths = CollectWeaponDropPrefabPaths();
		Assert.That(paths.Count, Is.GreaterThanOrEqualTo(28),
			"Expected all weapon ItemDefinition.DropWorldPrefab assets (small arms, rocket launchers, turret weapons).");

		var issues = new List<string>();
		for (int i = 0; i < paths.Count; i++)
			ValidateDropPrefab(paths[i], issues);

		Assert.That(issues, Is.Empty, string.Join("\n", issues));
	}

	[Test]
	public void LocalBounds_FollowVisual_UnderRotatedRoot_AndIgnoreInactiveParts()
	{
		GameObject root = new GameObject("WeaponVisualBoundsTestRoot");
		try
		{
			root.transform.SetPositionAndRotation(new Vector3(4f, 2f, -3f), Quaternion.Euler(25f, 40f, 15f));

			GameObject visible = GameObject.CreatePrimitive(PrimitiveType.Cube);
			visible.transform.SetParent(root.transform, false);
			visible.transform.localPosition = new Vector3(0f, 0f, 0.4f);
			visible.transform.localRotation = Quaternion.identity;
			visible.transform.localScale = new Vector3(0.2f, 0.2f, 1.3f);

			GameObject hidden = GameObject.CreatePrimitive(PrimitiveType.Cube);
			hidden.transform.SetParent(root.transform, false);
			hidden.transform.localPosition = new Vector3(6f, 0f, 0f);
			hidden.transform.localScale = Vector3.one;
			hidden.SetActive(false);

			Assert.That(WeaponVisualBoundsUtility.TryGetVisibleLocalBounds(root, out Bounds visual), Is.True);
			Assert.That(visual.center.x, Is.EqualTo(0f).Within(1e-4f));
			Assert.That(visual.center.y, Is.EqualTo(0f).Within(1e-4f));
			Assert.That(visual.center.z, Is.EqualTo(0.4f).Within(1e-4f));
			Assert.That(visual.size.x, Is.EqualTo(0.2f).Within(1e-4f));
			Assert.That(visual.size.y, Is.EqualTo(0.2f).Within(1e-4f));
			Assert.That(visual.size.z, Is.EqualTo(1.3f).Within(1e-4f));

			Assert.That(WeaponVisualBoundsUtility.FitBoxCollider(root), Is.True);
			BoxCollider fitted = root.GetComponent<BoxCollider>();
			Assert.That(fitted, Is.Not.Null);
			Assert.That(fitted.center.x, Is.EqualTo(0f).Within(1e-4f));
			Assert.That(fitted.center.y, Is.EqualTo(0f).Within(1e-4f));
			Assert.That(fitted.center.z, Is.EqualTo(0.4f).Within(1e-4f));
			Assert.That(fitted.size.x, Is.EqualTo(0.22f).Within(1e-4f));
			Assert.That(fitted.size.y, Is.EqualTo(0.22f).Within(1e-4f));
			Assert.That(fitted.size.z, Is.EqualTo(1.32f).Within(1e-4f));

			BoxCollider childCollider = visible.GetComponent<BoxCollider>();
			Assert.That(childCollider, Is.Not.Null);
			Assert.That(childCollider.enabled, Is.False, "Root fit must disable nested colliders.");
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(root);
		}
	}
	#endregion

	#region Validation
	private static void ValidateDropPrefab(string _path, List<string> _issues)
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(_path);
		if (prefab == null)
		{
			_issues.Add($"{_path}: prefab not found");
			return;
		}

		GameObject instance = UnityEngine.Object.Instantiate(prefab);
		try
		{
			instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
			if (!TryGetVisibleWorldBounds(instance, out Bounds visual))
			{
				_issues.Add($"{_path}: no visible geometry");
				return;
			}

			BoxCollider box = instance.GetComponent<BoxCollider>();
			if (box == null || !box.enabled || box.isTrigger)
			{
				_issues.Add($"{_path}: missing enabled non-trigger root BoxCollider");
				return;
			}

			Collider[] colliders = instance.GetComponentsInChildren<Collider>(true);
			for (int i = 0; i < colliders.Length; i++)
			{
				Collider collider = colliders[i];
				if (collider != null && collider != box && collider.enabled)
					_issues.Add($"{_path}: extra enabled collider '{collider.name}'");
			}

			Bounds colliderBounds = box.bounds;
			if (colliderBounds.min.x > visual.min.x + c_EnclosureTolerance ||
			    colliderBounds.min.y > visual.min.y + c_EnclosureTolerance ||
			    colliderBounds.min.z > visual.min.z + c_EnclosureTolerance ||
			    colliderBounds.max.x < visual.max.x - c_EnclosureTolerance ||
			    colliderBounds.max.y < visual.max.y - c_EnclosureTolerance ||
			    colliderBounds.max.z < visual.max.z - c_EnclosureTolerance)
			{
				_issues.Add(
					$"{_path}: collider does not enclose visual. collider center={colliderBounds.center} size={colliderBounds.size}; visual center={visual.center} size={visual.size}");
			}

			Vector3 extra = colliderBounds.size - visual.size;
			if (extra.x > c_MaxExtraPerAxis || extra.y > c_MaxExtraPerAxis || extra.z > c_MaxExtraPerAxis ||
			    (colliderBounds.center - visual.center).magnitude > c_EnclosureTolerance)
			{
				_issues.Add(
					$"{_path}: collider is not fitted to visual. collider center={colliderBounds.center} size={colliderBounds.size}; visual center={visual.center} size={visual.size}");
			}

			if (_path.IndexOf("DisposableRocketLauncher", StringComparison.OrdinalIgnoreCase) >= 0 &&
			    Mathf.Max(colliderBounds.size.x, colliderBounds.size.y, colliderBounds.size.z) < 1.3f)
			{
				_issues.Add($"{_path}: disposable launcher collider is shorter than the model: size={colliderBounds.size}");
			}

			if (_path.IndexOf("Rpg7", StringComparison.OrdinalIgnoreCase) >= 0 &&
			    Mathf.Max(colliderBounds.size.x, colliderBounds.size.y, colliderBounds.size.z) < 1.0f)
			{
				_issues.Add($"{_path}: RPG-7 collider is shorter than the model: size={colliderBounds.size}");
			}
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(instance);
		}
	}

	private static List<string> CollectWeaponDropPrefabPaths()
	{
		var paths = new List<string>();
		var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string[] guids = AssetDatabase.FindAssets("t:ItemDefinition", new[] { c_InventoryRoot });

		for (int i = 0; i < guids.Length; i++)
		{
			string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
			ItemDefinition item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(assetPath);
			if (item == null || !IsWeaponItem(item) || item.DropWorldPrefab == null)
				continue;

			string prefabPath = AssetDatabase.GetAssetPath(item.DropWorldPrefab);
			if (string.IsNullOrEmpty(prefabPath) || !seen.Add(prefabPath))
				continue;

			paths.Add(prefabPath);
		}

		paths.Sort(StringComparer.OrdinalIgnoreCase);
		return paths;
	}

	private static bool IsWeaponItem(ItemDefinition _item)
	{
		return _item.WeaponDefinition != null || _item.IsRocketLauncher || _item.IsTurretWeapon;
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
