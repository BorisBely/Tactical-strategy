using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Contract tests that every hand-held weapon prefab is ready for the back holster:
/// zero root, Visual pivot owns meshes and gameplay/attachment points, and resetting
/// Visual on the spawned instance restores the legacy back layout (barrel along +Z).
/// </summary>
public sealed class HandWeaponBackHolsterPrefabTests
{
	#region Constants
	private static readonly string[] c_ItemFolders =
	{
		"Assets/GameData/Inventory/AK",
		"Assets/GameData/Inventory/M4",
		"Assets/GameData/Inventory/Standalone",
		"Assets/GameData/Inventory/RocketLaunchers",
	};

	private static readonly string[] c_RocketRootTargetNames =
	{
		"RightHandIkTarget",
		"RightHandIkTarget_NotReady",
		"LeftHandIkTarget",
		"LeftHandIkTarget_NotReady",
	};

	private static readonly string[] c_RocketRequiredPointNames =
	{
		"Muzzle",
		"Backblast",
		"GripRig",
	};

	private static readonly string[] c_RocketPointNames =
	{
		"Muzzle",
		"Backblast",
		"RocketSocket",
		"GripRig",
	};

	private static readonly string[] c_CommonPointNames =
	{
		"ShellEject",
		"MuzzleModuleVisualSocket",
		"MuzzleExit",
		"OpticModuleVisualSocket",
		"SideRailModuleVisualSocket",
		"MagazineSocket",
		"MagazineSocket (1)",
		"SecondaryMagazineSocket",
		"StockSocket",
		"UnderBarrelSocket",
		"RailSocket_1",
		"RailSocket_2",
		"RailSocket_3",
		"GripRig",
		"LeftHandIK",
		"RightHandGrip",
		"RightHandIK",
	};

	private static readonly string[] c_OriginBodyMeshNames =
	{
		"SM_Wep_Mod_A_Body_01",
		"SM_Wep_Mod_B_Body_01",
		"SM_Wep_MachineGun_USA_01",
		"SM_Wep_MachineGun_Bandit_01",
		"SM_Wep_Rifle_01",
		"SM_Wep_Preset_B_Sniper_01",
		"SM_Wep_Sniper_01",
		"SM_Wep_Shotgun_01",
		"SM_Wep_RPG_01",
		"SM_Wep_RocketLauncher_01",
	};

	private const float c_MaxBackAxisAngleDegrees = 12f;
	private const float c_MinBarrelAxisLength = 0.2f;
	private const float c_MaxBackOriginOffsetMeters = 0.03f;
	#endregion

	#region Tests
	[Test]
	public void HandHeldWeaponPrefabs_AreZeroRootWithVisualPivotAndPointsUnderVisual()
	{
		List<WeaponEntry> entries = CollectWeaponEntries();
		Assert.That(entries.Count, Is.GreaterThanOrEqualTo(26),
			"Expected all hand-held weapon prefabs (AK, M4, Standalone, RocketLaunchers).");

		var issues = new List<string>();
		foreach (WeaponEntry entry in entries)
			ValidateHierarchy(entry, issues);

		Assert.That(issues, Is.Empty, string.Join("\n", issues));
	}

	[Test]
	public void BackHolsterReset_KeepsAllPointsAndAlignsBarrelWithCellForward()
	{
		List<WeaponEntry> entries = CollectWeaponEntries();
		Assert.That(entries.Count, Is.GreaterThan(0));

		var issues = new List<string>();
		foreach (WeaponEntry entry in entries)
			ValidateBackResetLayout(entry, issues);

		Assert.That(issues, Is.Empty, string.Join("\n", issues));
	}
	#endregion

	#region Validation
	private sealed class WeaponEntry
	{
		public ItemDefinition Item;
		public GameObject Prefab;
		public bool IsRocketLauncher;
	}

	private static List<WeaponEntry> CollectWeaponEntries()
	{
		var entries = new List<WeaponEntry>();
		var seenPrefabs = new HashSet<string>();
		var guids = new List<string>();
		for (int i = 0; i < c_ItemFolders.Length; i++)
			guids.AddRange(AssetDatabase.FindAssets("t:ItemDefinition", new[] { c_ItemFolders[i] }));

		for (int i = 0; i < guids.Count; i++)
		{
			string itemPath = AssetDatabase.GUIDToAssetPath(guids[i]);
			ItemDefinition item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(itemPath);
			if (!IsHandHeldWeaponItem(item))
				continue;

			string prefabPath = AssetDatabase.GetAssetPath(item.EquippedVisualPrefab);
			if (string.IsNullOrEmpty(prefabPath) || !seenPrefabs.Add(prefabPath))
				continue;

			entries.Add(new WeaponEntry
			{
				Item = item,
				Prefab = item.EquippedVisualPrefab,
				IsRocketLauncher = item.IsRocketLauncher,
			});
		}

		entries.Sort((a, b) => string.CompareOrdinal(a.Item.name, b.Item.name));
		return entries;
	}

	private static bool IsHandHeldWeaponItem(ItemDefinition _item)
	{
		if (_item == null || _item.EquippedVisualPrefab == null)
			return false;
		if (_item.IsRocketLauncher)
			return true;
		if (_item.Category != ItemCategory.Equipment || _item.EquipmentKind != EquipmentKind.Weapon)
			return false;
		if (_item.WeaponAttachmentDefinition != null || _item.MagazineDefinition != null || _item.AmmoDefinition != null)
			return false;
		if (_item.WeaponDefinition == null)
			return false;
		return _item.name.StartsWith("Item_Weapon_");
	}

	private static void ValidateHierarchy(WeaponEntry _entry, List<string> _issues)
	{
		string label = _entry.Item.name + " (" + _entry.Prefab.name + ")";
		Transform root = _entry.Prefab.transform;

		if (root.localPosition.sqrMagnitude > 1e-8f ||
		    Quaternion.Angle(root.localRotation, Quaternion.identity) > 0.02f ||
		    Vector3.Distance(root.localScale, Vector3.one) > 1e-4f)
		{
			_issues.Add($"{label}: root local TRS is not identity.");
		}

		if (_entry.Prefab.GetComponent<Renderer>() != null)
			_issues.Add($"{label}: root owns a Renderer.");
		if (_entry.Prefab.GetComponent<Collider>() != null)
			_issues.Add($"{label}: root owns a Collider.");

		Transform visual = root.Find("Visual");
		if (visual == null)
		{
			_issues.Add($"{label}: missing direct child Visual.");
			return;
		}

		Renderer[] renderers = _entry.Prefab.GetComponentsInChildren<Renderer>(true);
		for (int i = 0; i < renderers.Length; i++)
		{
			if (renderers[i] != null && !IsStrictDescendant(renderers[i].transform, visual))
				_issues.Add($"{label}: renderer '{renderers[i].name}' is outside Visual.");
		}

		for (int i = 0; i < root.childCount; i++)
		{
			Transform child = root.GetChild(i);
			if (child == visual)
				continue;
			if (_entry.IsRocketLauncher && IsAllowedRocketRootTarget(child.name))
				continue;
			_issues.Add($"{label}: root child '{child.name}' is outside Visual.");
		}

		EquippedWeapon equipped = _entry.Prefab.GetComponent<EquippedWeapon>();
		WeaponGripRig gripRig = _entry.Prefab.GetComponent<WeaponGripRig>();

		if (_entry.IsRocketLauncher)
		{
			if (gripRig == null)
				_issues.Add($"{label}: missing WeaponGripRig.");
			for (int i = 0; i < c_RocketRequiredPointNames.Length; i++)
			{
				if (FindDescendant(visual, c_RocketRequiredPointNames[i]) == null)
					_issues.Add($"{label}: missing rocket point '{c_RocketRequiredPointNames[i]}' under Visual.");
			}
		}
		else
		{
			if (equipped == null)
				_issues.Add($"{label}: missing EquippedWeapon on root.");
			if (gripRig == null)
				_issues.Add($"{label}: missing WeaponGripRig on root.");
		}

		if (equipped != null)
		{
			ValidateEquippedPoint(label, equipped.BarrelTransform, visual, "Barrel", _issues);
			ValidateEquippedPoint(label, equipped.ShellEjectTransform, visual, "ShellEject", _issues);
			ValidateEquippedPoint(label, equipped.SightPivotTransform, visual, "SightPivot", _issues);
			ValidateEquippedPoint(label, equipped.MagazineSocketTransform, visual, "MagazineSocket", _issues);
			ValidateEquippedPoint(label, equipped.MuzzleModuleVisualSocket, visual, "MuzzleSocket", _issues);
			ValidateEquippedPoint(label, equipped.OpticModuleVisualSocket, visual, "OpticSocket", _issues);
			ValidateEquippedPoint(label, equipped.UnderBarrelSocketTransform, visual, "UnderBarrelSocket", _issues);
			for (int i = 0; i < EquippedWeapon.RailSocketCount; i++)
				ValidateEquippedPoint(label, equipped.GetRailSocketTransform(i), visual, $"RailSocket_{i + 1}", _issues);
		}

		var commonNames = new HashSet<string>(c_CommonPointNames);
		var rocketNames = new HashSet<string>(c_RocketPointNames);
		Transform[] transforms = _entry.Prefab.GetComponentsInChildren<Transform>(true);
		for (int i = 0; i < transforms.Length; i++)
		{
			Transform t = transforms[i];
			if (t == null || t == root || t == visual)
				continue;
			bool isKnownPoint = commonNames.Contains(t.name) || (_entry.IsRocketLauncher && rocketNames.Contains(t.name));
			if (isKnownPoint && !IsStrictDescendant(t, visual))
				_issues.Add($"{label}: attachment point '{t.name}' is outside Visual (parent={t.parent?.name}).");
		}
	}

	private static void ValidateEquippedPoint(
		string _label,
		Transform _point,
		Transform _visual,
		string _field,
		List<string> _issues)
	{
		if (_point == null)
		{
			_issues.Add($"{_label}: EquippedWeapon.{_field} is missing.");
			return;
		}

		if (!IsStrictDescendant(_point, _visual))
			_issues.Add($"{_label}: EquippedWeapon.{_field} -> '{_point.name}' is outside Visual.");
	}

	private static void ValidateBackResetLayout(WeaponEntry _entry, List<string> _issues)
	{
		string label = _entry.Item.name + " (" + _entry.Prefab.name + ")";
		GameObject instance = Object.Instantiate(_entry.Prefab);
		instance.name = _entry.Item.name + "_BackTest";
		try
		{
			Transform root = instance.transform;
			root.localPosition = Vector3.zero;
			root.localRotation = Quaternion.identity;
			root.localScale = Vector3.one;

			Transform visual = root.Find("Visual");
			if (visual == null)
			{
				_issues.Add($"{label}: no Visual child.");
				return;
			}

			// Back holster restores the legacy layout by resetting the hand-fit Visual transform.
			visual.localPosition = Vector3.zero;
			visual.localRotation = Quaternion.identity;
			visual.localScale = Vector3.one;

			Transform body = FindOriginBody(visual);
			if (body == null)
			{
				_issues.Add($"{label}: cannot resolve origin body mesh under Visual.");
			}
			else
			{
				Vector3 bodyOffset = root.InverseTransformPoint(body.position);
				if (bodyOffset.magnitude > c_MaxBackOriginOffsetMeters)
				{
					_issues.Add(
						$"{label}: back reset shifts body origin by {bodyOffset.magnitude:F3} m " +
						$"({bodyOffset.x:F3}, {bodyOffset.y:F3}, {bodyOffset.z:F3}); " +
						$"max {c_MaxBackOriginOffsetMeters:F2} m.");
				}
			}

			Transform muzzle = _entry.IsRocketLauncher
				? FindDescendant(visual, "Muzzle")
				: FindDescendant(visual, "MuzzleModuleVisualSocket");
			Transform rear = _entry.IsRocketLauncher
				? FindDescendant(visual, "Backblast")
				: FindDescendant(visual, "StockSocket")
				  ?? FindDescendant(visual, "UnderBarrelSocket")
				  ?? FindDescendant(visual, "MagazineSocket");

			if (muzzle == null || rear == null)
			{
				_issues.Add($"{label}: cannot resolve muzzle/rear points for back layout.");
				return;
			}

			Vector3 axis = muzzle.position - rear.position;
			float angle = Vector3.Angle(axis, root.forward);
			if (axis.magnitude < c_MinBarrelAxisLength || angle > c_MaxBackAxisAngleDegrees)
			{
				_issues.Add(
					$"{label}: back reset barrel axis magnitude={axis.magnitude:F2} angle={angle:F1}° " +
					$"(expected >= {c_MinBarrelAxisLength:F2} and <= {c_MaxBackAxisAngleDegrees:F0}°).");
			}
		}
		finally
		{
			Object.DestroyImmediate(instance);
		}
	}
	#endregion

	#region Helpers
	private static bool IsAllowedRocketRootTarget(string _name)
	{
		for (int i = 0; i < c_RocketRootTargetNames.Length; i++)
		{
			if (c_RocketRootTargetNames[i] == _name)
				return true;
		}

		return false;
	}

	private static bool IsStrictDescendant(Transform _transform, Transform _ancestor)
	{
		if (_transform == null || _ancestor == null || _transform == _ancestor)
			return false;

		Transform current = _transform.parent;
		while (current != null)
		{
			if (current == _ancestor)
				return true;
			current = current.parent;
		}

		return false;
	}

	private static Transform FindOriginBody(Transform _visual)
	{
		for (int i = 0; i < c_OriginBodyMeshNames.Length; i++)
		{
			Transform body = FindDescendant(_visual, c_OriginBodyMeshNames[i]);
			if (body != null)
				return body;
		}

		return null;
	}

	private static Transform FindDescendant(Transform _root, string _name)
	{
		if (_root == null)
			return null;

		for (int i = 0; i < _root.childCount; i++)
		{
			Transform child = _root.GetChild(i);
			if (child.name == _name)
				return child;

			Transform nested = FindDescendant(child, _name);
			if (nested != null)
				return nested;
		}

		return null;
	}
	#endregion
}
