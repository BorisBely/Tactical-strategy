#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Validates and prepares hand-held weapon prefabs for the back holster contract:
/// root stays at zero, the hand fit lives on the direct child Visual, all renderers and
/// gameplay/attachment points live under Visual, and resetting Visual restores the legacy
/// back layout. Works for rifles/long guns (AK/M4/Standalone) and rocket launchers.
/// </summary>
public static class HandWeaponBackHolsterSetup
{
	#region Constants
	private const string c_VisualName = "Visual";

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

	private static readonly string[] c_CoreEquippedSocketFields =
	{
		"m_Barrel",
		"m_ShellEject",
		"m_SightPivot",
		"m_MagazineSocket",
		"m_MuzzleModuleVisualSocket",
		"m_OpticModuleVisualSocket",
		"m_UnderBarrelSocket",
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

	private const float c_IdentityPositionEpsilon = 1e-4f;
	private const float c_IdentityRotationEpsilonDegrees = 0.02f;
	private const float c_IdentityScaleEpsilon = 1e-3f;
	private const float c_MinBarrelAxisLength = 0.2f;
	private const float c_MaxBackAxisAngleDegrees = 12f;
	private const float c_MaxBackOriginOffsetMeters = 0.03f;
	private const string c_ModelOriginNodeName = "Model";
	#endregion

	#region Menu
	[MenuItem("Polygone/Weapons/Architecture/Validate Back Holster Prefabs", false, 22)]
	public static void ValidateAllMenu()
	{
		RunValidation(true);
	}

	[MenuItem("Polygone/Weapons/Architecture/Prepare Back Holster Prefabs", false, 23)]
	public static void PrepareAllMenu()
	{
		RunPrepare();
	}

	public static void ValidateAllBatch()
	{
		bool ok = RunValidation(false);
		if (Application.isBatchMode)
			EditorApplication.Exit(ok ? 0 : 1);
	}

	public static void PrepareAllBatch()
	{
		bool ok = RunPrepare();
		if (Application.isBatchMode)
			EditorApplication.Exit(ok ? 0 : 1);
	}
	#endregion

	#region Validation
	private static bool RunValidation(bool _showDialog)
	{
		var errors = new List<string>();
		var warnings = new List<string>();
		List<PrefabEntry> entries = CollectWeaponPrefabs();

		foreach (PrefabEntry entry in entries)
		{
			GameObject root = PrefabUtility.LoadPrefabContents(entry.PrefabPath);
			if (root == null)
			{
				errors.Add($"{entry.PrefabPath}: could not load prefab contents.");
				continue;
			}

			try
			{
				ValidateLoadedPrefab(root, entry, errors, warnings);
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
		}

		var sb = new StringBuilder();
		sb.AppendLine($"[HandWeaponBackHolster] prefabs={entries.Count} errors={errors.Count} warnings={warnings.Count}");
		for (int i = 0; i < errors.Count; i++)
			sb.AppendLine("ERROR " + errors[i]);
		for (int i = 0; i < warnings.Count; i++)
			sb.AppendLine("WARN  " + warnings[i]);

		string report = sb.ToString();
		Debug.Log(report);
		if (_showDialog)
			EditorUtility.DisplayDialog("Back Holster Validation", report, "OK");
		return errors.Count == 0;
	}

	private static void ValidateLoadedPrefab(
		GameObject _root,
		PrefabEntry _entry,
		List<string> _errors,
		List<string> _warnings)
	{
		string name = _entry.Item != null ? _entry.Item.name : _root.name;
		Transform root = _root.transform;

		if (!IsIdentityLocal(root))
			_errors.Add($"{name}: root local TRS is not identity.");
		if (_root.GetComponent<Renderer>() != null)
			_errors.Add($"{name}: root still owns a Renderer; move the mesh under Visual.");
		if (_root.GetComponent<Collider>() != null)
			_errors.Add($"{name}: root still owns a Collider.");

		Transform visual = root.Find(c_VisualName);
		if (visual == null)
		{
			_errors.Add($"{name}: direct child 'Visual' is missing.");
			return;
		}

		Renderer[] renderers = _root.GetComponentsInChildren<Renderer>(true);
		for (int i = 0; i < renderers.Length; i++)
		{
			if (renderers[i] != null && !IsStrictDescendant(renderers[i].transform, visual))
				_errors.Add($"{name}: renderer '{renderers[i].name}' is outside Visual.");
		}

		for (int i = 0; i < root.childCount; i++)
		{
			Transform child = root.GetChild(i);
			if (child == visual)
				continue;
			if (_entry.IsRocketLauncher && IsRocketRootTarget(child.name))
				continue;
			_errors.Add($"{name}: root child '{child.name}' must live under Visual.");
		}

		EquippedWeapon equipped = _root.GetComponent<EquippedWeapon>();
		WeaponGripRig gripRig = _root.GetComponent<WeaponGripRig>();

		if (_entry.IsRocketLauncher)
		{
			if (gripRig == null)
				_errors.Add($"{name}: rocket launcher prefab has no WeaponGripRig.");
			for (int i = 0; i < c_RocketRequiredPointNames.Length; i++)
			{
				string pointName = c_RocketRequiredPointNames[i];
				Transform point = FindDescendant(visual, pointName);
				if (point == null)
					_errors.Add($"{name}: rocket point '{pointName}' is missing under Visual.");
			}
		}
		else
		{
			if (equipped == null)
				_errors.Add($"{name}: hand weapon prefab has no EquippedWeapon on root.");
			if (gripRig == null)
				_errors.Add($"{name}: hand weapon prefab has no WeaponGripRig on root.");
		}

		if (equipped != null)
		{
			ValidateComponentReferences(name, equipped, visual, _errors);
			ValidateCoreEquippedFields(name, equipped, _errors);
			ValidateWeaponSlots(name, _entry.Item, equipped, _warnings);
		}

		if (gripRig != null)
			ValidateComponentReferences(name, gripRig, visual, _errors);

		Transform[] allTransforms = _root.GetComponentsInChildren<Transform>(true);
		var commonPoints = new HashSet<string>(c_CommonPointNames);
		var rocketPoints = new HashSet<string>(c_RocketPointNames);
		for (int i = 0; i < allTransforms.Length; i++)
		{
			Transform t = allTransforms[i];
			if (t == null || t == root || t == visual)
				continue;
			bool isKnownPoint = commonPoints.Contains(t.name) || (_entry.IsRocketLauncher && rocketPoints.Contains(t.name));
			if (isKnownPoint && !IsStrictDescendant(t, visual))
				_errors.Add($"{name}: attachment point '{t.name}' is outside Visual (parent={t.parent?.name ?? "null"}).");
		}

		ValidateBackResetLayout(name, visual, _entry.IsRocketLauncher, _errors);
	}

	private static void ValidateComponentReferences(
		string _name,
		Component _component,
		Transform _visual,
		List<string> _errors)
	{
		var so = new SerializedObject(_component);
		SerializedProperty prop = so.GetIterator();
		while (prop.NextVisible(true))
		{
			if (IsNativeSerializedObjectProperty(prop.name))
				continue;
			if (prop.propertyType != SerializedPropertyType.ObjectReference)
				continue;

			Object value = prop.objectReferenceValue;
			Transform target = value as Transform;
			if (target == null && value is GameObject go)
				target = go.transform;
			if (target == null)
				continue;

			if (!IsStrictDescendant(target, _visual))
				_errors.Add($"{_name}: {_component.GetType().Name}.{prop.propertyPath} -> '{target.name}' is outside Visual.");
		}
	}

	private static void ValidateCoreEquippedFields(string _name, EquippedWeapon _equipped, List<string> _errors)
	{
		var so = new SerializedObject(_equipped);
		for (int i = 0; i < c_CoreEquippedSocketFields.Length; i++)
		{
			SerializedProperty field = so.FindProperty(c_CoreEquippedSocketFields[i]);
			if (field != null && field.objectReferenceValue == null)
				_errors.Add($"{_name}: EquippedWeapon.{c_CoreEquippedSocketFields[i]} is null.");
		}

		SerializedProperty rails = so.FindProperty("m_RailSockets");
		if (rails != null && rails.isArray)
		{
			for (int i = 0; i < rails.arraySize; i++)
			{
				if (rails.GetArrayElementAtIndex(i).objectReferenceValue == null)
					_errors.Add($"{_name}: EquippedWeapon.m_RailSockets[{i}] is null.");
			}
		}
	}

	private static void ValidateWeaponSlots(
		string _name,
		ItemDefinition _item,
		EquippedWeapon _equipped,
		List<string> _warnings)
	{
		WeaponDefinition weapon = _item != null ? _item.WeaponDefinition : null;
		WeaponAttachmentSlotDefinition[] slots = weapon != null ? weapon.AttachmentSlots : null;
		if (slots == null || slots.Length == 0)
			return;

		var so = new SerializedObject(_equipped);
		int railIndex = 0;
		for (int i = 0; i < slots.Length; i++)
		{
			WeaponAttachmentSlotType slotType = slots[i].SlotType;
			string propertyName;
			switch (slotType)
			{
				case WeaponAttachmentSlotType.Muzzle:
					propertyName = "m_MuzzleModuleVisualSocket";
					break;
				case WeaponAttachmentSlotType.Optic:
					propertyName = "m_OpticModuleVisualSocket";
					break;
				case WeaponAttachmentSlotType.SideRail:
					propertyName = "m_SideRailModuleVisualSocket";
					break;
				case WeaponAttachmentSlotType.Stock:
					propertyName = "m_StockSocket";
					break;
				case WeaponAttachmentSlotType.UnderBarrel:
					propertyName = "m_UnderBarrelSocket";
					break;
				case WeaponAttachmentSlotType.Rail:
				{
					SerializedProperty rails = so.FindProperty("m_RailSockets");
					bool hasRail = rails != null && rails.isArray && railIndex < rails.arraySize &&
					               rails.GetArrayElementAtIndex(railIndex).objectReferenceValue != null;
					if (!hasRail)
						_warnings.Add($"{_name}: slot Rail[{railIndex}] has no socket.");
					railIndex++;
					continue;
				}
				default:
					continue;
			}

			SerializedProperty socket = so.FindProperty(propertyName);
			if (socket == null || socket.objectReferenceValue == null)
				_warnings.Add($"{_name}: slot {slotType} has no {propertyName}.");
		}
	}

	private static void ValidateBackResetLayout(string _name, Transform _visual, bool _isRocketLauncher, List<string> _errors)
	{
		Transform body = FindOriginBody(_visual);
		if (body == null)
		{
			_errors.Add($"{_name}: cannot resolve origin body mesh under Visual.");
		}
		else
		{
			Vector3 bodyInBackSpace = _visual.InverseTransformPoint(body.position);
			if (bodyInBackSpace.magnitude > c_MaxBackOriginOffsetMeters)
			{
				_errors.Add(
					$"{_name}: reset Visual pose shifts body origin by {bodyInBackSpace.magnitude:F3} m " +
					$"({bodyInBackSpace.x:F3}, {bodyInBackSpace.y:F3}, {bodyInBackSpace.z:F3}); " +
					$"max {c_MaxBackOriginOffsetMeters:F2} m.");
			}
		}

		Transform muzzle = _isRocketLauncher
			? FindDescendant(_visual, "Muzzle")
			: FindDescendant(_visual, "MuzzleModuleVisualSocket");
		if (muzzle == null)
			return;

		Transform rear = null;
		if (_isRocketLauncher)
		{
			rear = FindDescendant(_visual, "Backblast");
		}
		else
		{
			rear = FindDescendant(_visual, "StockSocket")
			       ?? FindDescendant(_visual, "UnderBarrelSocket")
			       ?? FindDescendant(_visual, "MagazineSocket");
		}

		if (rear == null)
			return;

		Vector3 muzzleLocal = _visual.InverseTransformPoint(muzzle.position);
		Vector3 rearLocal = _visual.InverseTransformPoint(rear.position);
		Vector3 axis = muzzleLocal - rearLocal;
		float angle = Vector3.Angle(axis, Vector3.forward);
		if (axis.z < c_MinBarrelAxisLength || angle > c_MaxBackAxisAngleDegrees)
		{
			_errors.Add(
				$"{_name}: reset Visual pose barrel axis z={axis.z:F3} angle={angle:F1}° " +
				$"(expected +Z, max {c_MaxBackAxisAngleDegrees:F0}°).");
		}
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
	#endregion

	#region Prepare
	private static bool RunPrepare()
	{
		var errors = new List<string>();
		var warnings = new List<string>();
		var changed = new List<string>();
		List<PrefabEntry> entries = CollectWeaponPrefabs();

		foreach (PrefabEntry entry in entries)
		{
			GameObject root = PrefabUtility.LoadPrefabContents(entry.PrefabPath);
			if (root == null)
			{
				errors.Add($"{entry.PrefabPath}: could not load prefab contents.");
				continue;
			}

			try
			{
				bool prefabChanged = PrepareLoadedPrefab(root, entry);
				ValidateLoadedPrefab(root, entry, errors, warnings);
				if (prefabChanged)
				{
					PrefabUtility.SaveAsPrefabAsset(root, entry.PrefabPath);
					changed.Add(AssetDatabase.AssetPathToGUID(entry.PrefabPath) + " " + entry.PrefabPath);
				}
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
		}

		if (changed.Count > 0)
			AssetDatabase.SaveAssets();

		var sb = new StringBuilder();
		sb.AppendLine(
			$"[HandWeaponBackHolster] prepared prefabs={entries.Count} changed={changed.Count} " +
			$"errors={errors.Count} warnings={warnings.Count}");
		for (int i = 0; i < changed.Count; i++)
			sb.AppendLine("CHANGED " + changed[i]);
		for (int i = 0; i < errors.Count; i++)
			sb.AppendLine("ERROR " + errors[i]);
		for (int i = 0; i < warnings.Count; i++)
			sb.AppendLine("WARN  " + warnings[i]);

		Debug.Log(sb.ToString());
		return errors.Count == 0;
	}

	private static bool PrepareLoadedPrefab(GameObject _root, PrefabEntry _entry)
	{
		bool changed = false;
		Transform root = _root.transform;

		if (!IsIdentityLocal(root))
		{
			root.localPosition = Vector3.zero;
			root.localRotation = Quaternion.identity;
			root.localScale = Vector3.one;
			changed = true;
		}

		Transform visual = root.Find(c_VisualName);
		if (visual == null)
		{
			GameObject visualObject = new GameObject(c_VisualName);
			visual = visualObject.transform;
			visual.SetParent(root, false);
			visual.localPosition = Vector3.zero;
			visual.localRotation = Quaternion.identity;
			visual.localScale = Vector3.one;
			changed = true;
		}

		if (MoveRootMeshUnderVisual(_root, visual))
			changed = true;

		for (int i = root.childCount - 1; i >= 0; i--)
		{
			Transform child = root.GetChild(i);
			if (child == visual)
				continue;
			if (_entry.IsRocketLauncher && IsRocketRootTarget(child.name))
				continue;

			// Keep the local values: attachment points kept the legacy visual-space coordinates
			// when the hand fit moved onto Visual, so they must travel with Visual in coordinates.
			child.SetParent(visual, false);
			changed = true;
		}

		if (NormalizeBackOrigin(visual))
			changed = true;

		if (RewireComponentReferences(_root, visual))
			changed = true;

		if (changed)
			EditorUtility.SetDirty(_root);
		return changed;
	}

	private static bool NormalizeBackOrigin(Transform _visual)
	{
		Transform body = FindOriginBody(_visual);
		if (body == null)
			return false;

		Vector3 bodyInVisual = _visual.InverseTransformPoint(body.position);
		if (bodyInVisual.magnitude <= c_MaxBackOriginOffsetMeters)
			return false;

		// Shift the whole raw model under a dedicated origin node and compensate the
		// hand-fit Visual pivot so the in-hand world pose stays identical.
		Vector3 correction = -bodyInVisual;
		Transform model = _visual.Find(c_ModelOriginNodeName);
		if (model == null)
		{
			GameObject modelObject = new GameObject(c_ModelOriginNodeName);
			model = modelObject.transform;
			model.SetParent(_visual, false);
			model.localPosition = Vector3.zero;
			model.localRotation = Quaternion.identity;
			model.localScale = Vector3.one;

			for (int i = _visual.childCount - 1; i >= 0; i--)
			{
				Transform child = _visual.GetChild(i);
				if (child != model)
					child.SetParent(model, false);
			}
		}

		model.localPosition += correction;
		_visual.localPosition -= _visual.localRotation * correction;
		return true;
	}

	private static bool MoveRootMeshUnderVisual(GameObject _root, Transform _visual)
	{
		MeshFilter filter = _root.GetComponent<MeshFilter>();
		MeshRenderer renderer = _root.GetComponent<MeshRenderer>();
		MeshCollider collider = _root.GetComponent<MeshCollider>();
		if (filter == null && renderer == null && collider == null)
			return false;

		if (filter != null || renderer != null)
		{
			string partName = filter != null && filter.sharedMesh != null ? filter.sharedMesh.name : _root.name + "_Mesh";
			GameObject part = new GameObject(partName);
			part.layer = _root.layer;
			part.transform.SetParent(_visual, false);
			part.transform.localPosition = Vector3.zero;
			part.transform.localRotation = Quaternion.identity;
			part.transform.localScale = Vector3.one;

			if (filter != null)
			{
				MeshFilter partFilter = part.AddComponent<MeshFilter>();
				EditorUtility.CopySerialized(filter, partFilter);
				Object.DestroyImmediate(filter);
			}

			if (renderer != null)
			{
				MeshRenderer partRenderer = part.AddComponent<MeshRenderer>();
				EditorUtility.CopySerialized(renderer, partRenderer);
				Object.DestroyImmediate(renderer);
			}
		}

		if (collider != null)
			Object.DestroyImmediate(collider);
		return true;
	}

	private static bool RewireComponentReferences(GameObject _root, Transform _visual)
	{
		bool changed = false;
		EquippedWeapon equipped = _root.GetComponent<EquippedWeapon>();
		if (equipped != null)
			changed |= RewireComponentReferences(equipped, _visual, true);
		WeaponGripRig gripRig = _root.GetComponent<WeaponGripRig>();
		if (gripRig != null)
			changed |= RewireComponentReferences(gripRig, _visual, false);
		return changed;
	}

	private static bool RewireComponentReferences(Component _component, Transform _visual, bool _isEquippedWeapon)
	{
		bool changed = false;
		var so = new SerializedObject(_component);
		SerializedProperty prop = so.GetIterator();
		while (prop.NextVisible(true))
		{
			if (IsNativeSerializedObjectProperty(prop.name))
				continue;
			if (prop.propertyType != SerializedPropertyType.ObjectReference)
				continue;

			Object value = prop.objectReferenceValue;
			bool isGameObjectRef = value is GameObject;
			Transform target = value as Transform;
			if (target == null && isGameObjectRef)
				target = ((GameObject)value).transform;

			if (target != null)
			{
				if (IsStrictDescendant(target, _visual))
					continue;
				Transform replacement = FindDescendant(_visual, target.name);
				if (replacement == null)
					continue;
				prop.objectReferenceValue = isGameObjectRef ? (Object)replacement.gameObject : replacement;
				changed = true;
				continue;
			}

			if (value != null)
				continue;

			string expectedName = ResolveExpectedSocketName(prop.propertyPath, _isEquippedWeapon);
			if (string.IsNullOrEmpty(expectedName))
				continue;

			Transform socket = FindDescendant(_visual, expectedName);
			if (socket == null && expectedName == "SecondaryMagazineSocket")
				socket = FindDescendant(_visual, "MagazineSocket (1)");
			if (socket == null)
				continue;

			prop.objectReferenceValue = socket;
			changed = true;
		}

		if (changed)
			so.ApplyModifiedPropertiesWithoutUndo();
		return changed;
	}

	private static string ResolveExpectedSocketName(string _propertyPath, bool _isEquippedWeapon)
	{
		if (_propertyPath == null)
			return null;

		if (_isEquippedWeapon)
		{
			switch (_propertyPath)
			{
				case "m_Barrel":
				case "m_MuzzleModuleVisualSocket":
					return "MuzzleModuleVisualSocket";
				case "m_ShellEject":
					return "ShellEject";
				case "m_SightPivot":
				case "m_OpticModuleVisualSocket":
					return "OpticModuleVisualSocket";
				case "m_MagazineSocket":
					return "MagazineSocket";
				case "m_SecondaryMagazineSocket":
					return "SecondaryMagazineSocket";
				case "m_SideRailModuleVisualSocket":
					return "SideRailModuleVisualSocket";
				case "m_StockSocket":
					return "StockSocket";
				case "m_UnderBarrelSocket":
					return "UnderBarrelSocket";
			}

			Match railMatch = Regex.Match(_propertyPath, @"^m_RailSockets\.Array\.data\[(\d+)\]$");
			if (railMatch.Success)
				return "RailSocket_" + (int.Parse(railMatch.Groups[1].Value) + 1);
			return null;
		}

		switch (_propertyPath)
		{
			case "m_LeftHandIk":
			case "m_LeftHandGrip":
				return "LeftHandIK";
			case "m_RightHandGrip":
				return "RightHandGrip";
			case "m_RightHandIkRoot":
				return "RightHandIK";
			default:
				return null;
		}
	}
	#endregion

	#region Helpers
	private sealed class PrefabEntry
	{
		public ItemDefinition Item;
		public string PrefabPath;
		public bool IsRocketLauncher;
	}

	private static List<PrefabEntry> CollectWeaponPrefabs()
	{
		var entries = new List<PrefabEntry>();
		var seenPaths = new HashSet<string>();
		var itemGuids = new List<string>();
		for (int i = 0; i < c_ItemFolders.Length; i++)
			itemGuids.AddRange(AssetDatabase.FindAssets("t:ItemDefinition", new[] { c_ItemFolders[i] }));

		for (int i = 0; i < itemGuids.Count; i++)
		{
			string itemPath = AssetDatabase.GUIDToAssetPath(itemGuids[i]);
			ItemDefinition item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(itemPath);
			if (!IsHandHeldWeaponItem(item))
				continue;

			string prefabPath = AssetDatabase.GetAssetPath(item.EquippedVisualPrefab);
			if (string.IsNullOrEmpty(prefabPath) || !seenPaths.Add(prefabPath))
				continue;

			entries.Add(new PrefabEntry
			{
				Item = item,
				PrefabPath = prefabPath,
				IsRocketLauncher = item.IsRocketLauncher,
			});
		}

		entries.Sort((a, b) => string.CompareOrdinal(a.PrefabPath, b.PrefabPath));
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

	private static bool IsNativeSerializedObjectProperty(string _name)
	{
		switch (_name)
		{
			case "m_ObjectHideFlags":
			case "m_CorrespondingSourceObject":
			case "m_PrefabInstance":
			case "m_PrefabAsset":
			case "m_GameObject":
			case "m_Enabled":
			case "m_EditorHideFlags":
			case "m_Script":
			case "m_Name":
			case "m_EditorClassIdentifier":
				return true;
			default:
				return false;
		}
	}

	private static bool IsRocketRootTarget(string _name)
	{
		for (int i = 0; i < c_RocketRootTargetNames.Length; i++)
		{
			if (c_RocketRootTargetNames[i] == _name)
				return true;
		}

		return false;
	}

	private static bool IsIdentityLocal(Transform _transform)
	{
		return _transform.localPosition.sqrMagnitude <= c_IdentityPositionEpsilon * c_IdentityPositionEpsilon &&
		       Quaternion.Angle(_transform.localRotation, Quaternion.identity) <= c_IdentityRotationEpsilonDegrees &&
		       Vector3.Distance(_transform.localScale, Vector3.one) <= c_IdentityScaleEpsilon;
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
#endif
