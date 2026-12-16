#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class GameDataCatalogBuilder
{
	#region Constants
	private const string c_CatalogFolder = "Assets/GameData/Catalogs";
	private const string c_CatalogPath = c_CatalogFolder + "/GameDataCatalog.asset";
	private const string c_SearchRoot = "Assets";
	#endregion

	#region Planned Entry
	private readonly struct PlannedEntry
	{
		public readonly string Id;
		public readonly UnityEngine.Object Asset;

		public PlannedEntry(string _id, UnityEngine.Object _asset)
		{
			Id = _id;
			Asset = _asset;
		}
	}
	#endregion

	#region Menu
	[MenuItem("Polygone/Profile/Rebuild Game Data Catalog", priority = 40)]
	public static void Rebuild()
	{
		EnsureFolder(c_CatalogFolder);

		GameDataCatalog catalog = AssetDatabase.LoadAssetAtPath<GameDataCatalog>(c_CatalogPath);
		if (catalog == null)
		{
			catalog = ScriptableObject.CreateInstance<GameDataCatalog>();
			AssetDatabase.CreateAsset(catalog, c_CatalogPath);
		}

		var usedIds = new HashSet<string>(StringComparer.Ordinal);
		var existingIds = new Dictionary<UnityEngine.Object, string>();
		if (!TryCollectExistingIds(catalog, usedIds, existingIds))
		{
			Debug.LogError("GameDataCatalog rebuild aborted: existing catalog has duplicate or invalid entries.");
			return;
		}

		List<PlannedEntry> itemEntries = BuildEntries(
			LoadAll<ItemDefinition>(), existingIds, GetItemId, usedIds, nameof(ItemDefinition));
		List<PlannedEntry> weaponEntries = BuildEntries(
			LoadAll<WeaponDefinition>(), existingIds, GetWeaponId, usedIds, nameof(WeaponDefinition));
		List<PlannedEntry> ammoEntries = BuildEntries(
			LoadAll<AmmoDefinition>(), existingIds, GetAmmoId, usedIds, nameof(AmmoDefinition));
		List<PlannedEntry> magazineEntries = BuildEntries(
			LoadAll<MagazineDefinition>(), existingIds, GetMagazineId, usedIds, nameof(MagazineDefinition));
		List<PlannedEntry> attachmentEntries = BuildEntries(
			LoadAll<WeaponAttachmentDefinition>(), existingIds, GetAttachmentId, usedIds, nameof(WeaponAttachmentDefinition));
		List<PlannedEntry> medkitEntries = BuildEntries(
			LoadAll<MedkitDefinition>(), existingIds, GetMedkitId, usedIds, nameof(MedkitDefinition));
		List<PlannedEntry> rankEntries = BuildEntries(
			LoadAll<UnitCombatRankDefinition>(), existingIds, GetRankId, usedIds, nameof(UnitCombatRankDefinition));
		List<PlannedEntry> visualProfileEntries = BuildEntries(
			LoadAll<EquipmentVisualProfileDefinition>(), existingIds, GetVisualProfileId, usedIds, nameof(EquipmentVisualProfileDefinition));

		if (!WriteEntries(catalog, "m_ItemEntries", itemEntries) ||
		    !WriteEntries(catalog, "m_WeaponEntries", weaponEntries) ||
		    !WriteEntries(catalog, "m_AmmoEntries", ammoEntries) ||
		    !WriteEntries(catalog, "m_MagazineEntries", magazineEntries) ||
		    !WriteEntries(catalog, "m_AttachmentEntries", attachmentEntries) ||
		    !WriteEntries(catalog, "m_MedkitEntries", medkitEntries) ||
		    !WriteEntries(catalog, "m_RankEntries", rankEntries) ||
		    !WriteEntries(catalog, "m_VisualProfileEntries", visualProfileEntries))
		{
			return;
		}

		EditorUtility.SetDirty(catalog);
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
		catalog.RebuildLookups();

		Debug.Log(
			$"GameDataCatalog rebuilt: items={itemEntries.Count}, weapons={weaponEntries.Count}, ammo={ammoEntries.Count}, " +
			$"magazines={magazineEntries.Count}, attachments={attachmentEntries.Count}, medkits={medkitEntries.Count}, " +
			$"ranks={rankEntries.Count}, visualProfiles={visualProfileEntries.Count}.");

		Validate();
	}

	[MenuItem("Polygone/Profile/Validate Game Data Catalog", priority = 41)]
	public static void Validate()
	{
		GameDataCatalog catalog = AssetDatabase.LoadAssetAtPath<GameDataCatalog>(c_CatalogPath);
		if (catalog == null)
		{
			Debug.LogError($"GameDataCatalog validation failed: missing asset at {c_CatalogPath}.");
			return;
		}

		catalog.RebuildLookups();

		var ids = new HashSet<string>(StringComparer.Ordinal);
		int errors = 0;
		errors += ValidateSection(catalog.ItemEntries, typeof(ItemDefinition), nameof(ItemDefinition), ids);
		errors += ValidateSection(catalog.WeaponEntries, typeof(WeaponDefinition), nameof(WeaponDefinition), ids);
		errors += ValidateSection(catalog.AmmoEntries, typeof(AmmoDefinition), nameof(AmmoDefinition), ids);
		errors += ValidateSection(catalog.MagazineEntries, typeof(MagazineDefinition), nameof(MagazineDefinition), ids);
		errors += ValidateSection(catalog.AttachmentEntries, typeof(WeaponAttachmentDefinition), nameof(WeaponAttachmentDefinition), ids);
		errors += ValidateSection(catalog.MedkitEntries, typeof(MedkitDefinition), nameof(MedkitDefinition), ids);
		errors += ValidateSection(catalog.RankEntries, typeof(UnitCombatRankDefinition), nameof(UnitCombatRankDefinition), ids);
		errors += ValidateSection(catalog.VisualProfileEntries, typeof(EquipmentVisualProfileDefinition), nameof(EquipmentVisualProfileDefinition), ids);

		if (errors == 0)
			Debug.Log($"GameDataCatalog validation passed: {ids.Count} unique ids.");
		else
			Debug.LogError($"GameDataCatalog validation failed: {errors} error(s).");
	}
	#endregion

	#region Build
	private static List<PlannedEntry> BuildEntries<T>(
		List<T> _assets,
		Dictionary<UnityEngine.Object, string> _existingIds,
		Func<T, string> _idFactory,
		HashSet<string> _usedIds,
		string _typeName)
		where T : UnityEngine.Object
	{
		var result = new List<PlannedEntry>(_assets.Count);
		var seenAssets = new HashSet<T>();

		for (int i = 0; i < _assets.Count; i++)
		{
			T asset = _assets[i];
			if (asset == null || !seenAssets.Add(asset))
			{
				if (asset != null)
					Debug.LogWarning($"GameDataCatalog: duplicate {_typeName} asset in scan '{asset.name}'.");
				continue;
			}

			if (_existingIds.TryGetValue(asset, out string existingId) && !string.IsNullOrWhiteSpace(existingId))
			{
				result.Add(new PlannedEntry(existingId, asset));
				continue;
			}

			string candidate = _idFactory(asset);
			string id = MakeUniqueId(candidate, asset.name, _usedIds);
			Debug.Log($"GameDataCatalog: assigned new id '{id}' to {_typeName} '{asset.name}'.");
			result.Add(new PlannedEntry(id, asset));
		}

		result.Sort(ComparePlannedEntries);
		return result;
	}

	private static bool TryCollectExistingIds(
		GameDataCatalog _catalog,
		HashSet<string> _usedIds,
		Dictionary<UnityEngine.Object, string> _existingIds)
	{
		bool valid = true;
		valid &= CollectExistingIds(_catalog.ItemEntries, nameof(ItemDefinition), _usedIds, _existingIds);
		valid &= CollectExistingIds(_catalog.WeaponEntries, nameof(WeaponDefinition), _usedIds, _existingIds);
		valid &= CollectExistingIds(_catalog.AmmoEntries, nameof(AmmoDefinition), _usedIds, _existingIds);
		valid &= CollectExistingIds(_catalog.MagazineEntries, nameof(MagazineDefinition), _usedIds, _existingIds);
		valid &= CollectExistingIds(_catalog.AttachmentEntries, nameof(WeaponAttachmentDefinition), _usedIds, _existingIds);
		valid &= CollectExistingIds(_catalog.MedkitEntries, nameof(MedkitDefinition), _usedIds, _existingIds);
		valid &= CollectExistingIds(_catalog.RankEntries, nameof(UnitCombatRankDefinition), _usedIds, _existingIds);
		valid &= CollectExistingIds(_catalog.VisualProfileEntries, nameof(EquipmentVisualProfileDefinition), _usedIds, _existingIds);
		return valid;
	}

	private static bool CollectExistingIds(
		IReadOnlyList<GameDataCatalog.Entry> _entries,
		string _typeName,
		HashSet<string> _usedIds,
		Dictionary<UnityEngine.Object, string> _existingIds)
	{
		bool valid = true;
		if (_entries == null)
			return true;

		for (int i = 0; i < _entries.Count; i++)
		{
			GameDataCatalog.Entry entry = _entries[i];
			if (entry == null)
			{
				Debug.LogWarning($"GameDataCatalog: null {_typeName} entry.");
				continue;
			}

			if (entry.Asset == null)
			{
				Debug.LogWarning($"GameDataCatalog: {_typeName} entry '{entry.Id}' has no asset and will be removed.");
				continue;
			}

			if (string.IsNullOrWhiteSpace(entry.Id))
			{
				Debug.LogError($"GameDataCatalog: {_typeName} asset '{entry.Asset.name}' has an empty id.");
				valid = false;
				continue;
			}

			if (!_usedIds.Add(entry.Id))
			{
				Debug.LogError($"GameDataCatalog: duplicate id '{entry.Id}' in existing catalog.");
				valid = false;
				continue;
			}

			if (_existingIds.ContainsKey(entry.Asset))
			{
				Debug.LogError($"GameDataCatalog: asset '{entry.Asset.name}' is listed more than once.");
				valid = false;
				continue;
			}

			_existingIds.Add(entry.Asset, entry.Id);
		}

		return valid;
	}

	private static bool WriteEntries(
		GameDataCatalog _catalog,
		string _propertyName,
		List<PlannedEntry> _entries)
	{
		var serialized = new SerializedObject(_catalog);
		SerializedProperty array = serialized.FindProperty(_propertyName);
		if (array == null)
		{
			Debug.LogError($"GameDataCatalog: serialized property '{_propertyName}' not found.");
			return false;
		}

		array.arraySize = _entries.Count;
		for (int i = 0; i < _entries.Count; i++)
		{
			SerializedProperty element = array.GetArrayElementAtIndex(i);
			element.FindPropertyRelative("m_Id").stringValue = _entries[i].Id;
			element.FindPropertyRelative("m_Asset").objectReferenceValue = _entries[i].Asset;
		}

		serialized.ApplyModifiedPropertiesWithoutUndo();
		return true;
	}

	private static List<T> LoadAll<T>() where T : UnityEngine.Object
	{
		string[] guids = AssetDatabase.FindAssets($"t:{typeof(T).Name}", new[] { c_SearchRoot });
		var result = new List<T>(guids.Length);

		for (int i = 0; i < guids.Length; i++)
		{
			string path = AssetDatabase.GUIDToAssetPath(guids[i]);
			T asset = AssetDatabase.LoadAssetAtPath<T>(path);
			if (asset != null)
				result.Add(asset);
		}

		return result;
	}
	#endregion

	#region Id Generation
	private static string GetItemId(ItemDefinition _asset)
	{
		return !string.IsNullOrWhiteSpace(_asset.LocalizationKey)
			? _asset.LocalizationKey
			: "item." + Slug(_asset.name);
	}

	private static string GetWeaponId(WeaponDefinition _asset)
	{
		return "weapon." + SlugWithoutPrefix(_asset.name, "Weapon_");
	}

	private static string GetAmmoId(AmmoDefinition _asset)
	{
		return "ammo." + SlugWithoutPrefix(_asset.name, "Ammo_");
	}

	private static string GetMagazineId(MagazineDefinition _asset)
	{
		return "mag." + SlugWithoutPrefix(_asset.name, "Magazine_");
	}

	private static string GetAttachmentId(WeaponAttachmentDefinition _asset)
	{
		return "attachment." + SlugWithoutPrefix(_asset.name, "Item_Attachment_", "Attachment_");
	}

	private static string GetMedkitId(MedkitDefinition _asset)
	{
		return "medkit." + SlugWithoutPrefix(_asset.name, "Medkit_");
	}

	private static string GetRankId(UnitCombatRankDefinition _asset)
	{
		return !string.IsNullOrWhiteSpace(_asset.LocalizationKey)
			? _asset.LocalizationKey
			: "rank." + Slug(_asset.name);
	}

	private static string GetVisualProfileId(EquipmentVisualProfileDefinition _asset)
	{
		return !string.IsNullOrWhiteSpace(_asset.ProfileId)
			? "visual_profile." + Slug(_asset.ProfileId)
			: "visual_profile." + Slug(_asset.name);
	}

	private static string MakeUniqueId(string _candidate, string _assetName, HashSet<string> _usedIds)
	{
		string baseId = string.IsNullOrWhiteSpace(_candidate)
			? "asset." + Slug(_assetName)
			: _candidate.Trim();

		string id = baseId;
		int suffix = 2;
		while (!_usedIds.Add(id))
		{
			id = baseId + "_" + suffix;
			suffix++;
		}

		return id;
	}

	private static string SlugWithoutPrefix(string _value, params string[] _prefixes)
	{
		string value = _value ?? string.Empty;
		for (int i = 0; i < _prefixes.Length; i++)
		{
			string prefix = _prefixes[i];
			if (string.IsNullOrEmpty(prefix) ||
			    !value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
				continue;

			value = value.Substring(prefix.Length);
			break;
		}

		return Slug(value);
	}

	private static string Slug(string _value)
	{
		if (string.IsNullOrWhiteSpace(_value))
			return "unnamed";

		var builder = new StringBuilder(_value.Length);
		bool previousWasSeparator = false;
		for (int i = 0; i < _value.Length; i++)
		{
			char character = _value[i];
			if (char.IsLetterOrDigit(character))
			{
				builder.Append(char.ToLowerInvariant(character));
				previousWasSeparator = false;
				continue;
			}

			if (previousWasSeparator)
				continue;

			builder.Append('_');
			previousWasSeparator = true;
		}

		string result = builder.ToString().Trim('_');
		return string.IsNullOrEmpty(result) ? "unnamed" : result;
	}
	#endregion

	#region Validation
	private static int ValidateSection(
		IReadOnlyList<GameDataCatalog.Entry> _entries,
		Type _expectedType,
		string _typeName,
		HashSet<string> _ids)
	{
		int errors = 0;
		if (_entries == null)
		{
			Debug.LogError($"GameDataCatalog validation: {_typeName} list is null.");
			return 1;
		}

		for (int i = 0; i < _entries.Count; i++)
		{
			GameDataCatalog.Entry entry = _entries[i];
			if (entry == null)
			{
				Debug.LogError($"GameDataCatalog validation: null {_typeName} entry at {i}.");
				errors++;
				continue;
			}

			if (entry.Asset == null)
			{
				Debug.LogError($"GameDataCatalog validation: {_typeName} entry '{entry.Id}' has no asset.");
				errors++;
				continue;
			}

			if (!_expectedType.IsInstanceOfType(entry.Asset))
			{
				Debug.LogError($"GameDataCatalog validation: {_typeName} entry '{entry.Id}' has wrong asset type '{entry.Asset.GetType().Name}'.");
				errors++;
				continue;
			}

			if (string.IsNullOrWhiteSpace(entry.Id))
			{
				Debug.LogError($"GameDataCatalog validation: {_typeName} asset '{entry.Asset.name}' has an empty id.");
				errors++;
				continue;
			}

			if (!_ids.Add(entry.Id))
			{
				Debug.LogError($"GameDataCatalog validation: duplicate id '{entry.Id}'.");
				errors++;
			}
		}

		return errors;
	}
	#endregion

	#region Private Methods
	private static int ComparePlannedEntries(PlannedEntry _a, PlannedEntry _b)
	{
		return string.CompareOrdinal(_a.Id, _b.Id);
	}

	private static void EnsureFolder(string _folder)
	{
		if (AssetDatabase.IsValidFolder(_folder))
			return;

		string parent = Path.GetDirectoryName(_folder)?.Replace('\\', '/');
		string leaf = Path.GetFileName(_folder);
		if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
			EnsureFolder(parent);

		AssetDatabase.CreateFolder(parent, leaf);
	}
	#endregion
}
#endif
