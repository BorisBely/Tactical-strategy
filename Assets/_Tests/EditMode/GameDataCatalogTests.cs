using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class GameDataCatalogTests
{
	private const string c_CatalogPath = "Assets/GameData/Catalogs/GameDataCatalog.asset";
	private const string c_SearchRoot = "Assets";

	private GameDataCatalog m_Catalog;

	[SetUp]
	public void SetUp()
	{
		m_Catalog = AssetDatabase.LoadAssetAtPath<GameDataCatalog>(c_CatalogPath);
		Assert.That(m_Catalog, Is.Not.Null, $"GameDataCatalog asset is missing at {c_CatalogPath}.");
		m_Catalog.RebuildLookups();
	}

	[Test]
	public void Catalog_HasEntriesForEveryContentAsset()
	{
		AssertAllAssetsResolve(
			nameof(ItemDefinition),
			item => GetIdOrNull(m_Catalog.TryGetItemId(item, out string id), id),
			id => GetAssetOrNull(m_Catalog.TryGetItem(id, out ItemDefinition item), item));

		AssertAllAssetsResolve(
			nameof(WeaponDefinition),
			weapon => GetIdOrNull(m_Catalog.TryGetWeaponId(weapon, out string id), id),
			id => GetAssetOrNull(m_Catalog.TryGetWeapon(id, out WeaponDefinition weapon), weapon));

		AssertAllAssetsResolve(
			nameof(AmmoDefinition),
			ammo => GetIdOrNull(m_Catalog.TryGetAmmoId(ammo, out string id), id),
			id => GetAssetOrNull(m_Catalog.TryGetAmmo(id, out AmmoDefinition ammo), ammo));

		AssertAllAssetsResolve(
			nameof(MagazineDefinition),
			magazine => GetIdOrNull(m_Catalog.TryGetMagazineId(magazine, out string id), id),
			id => GetAssetOrNull(m_Catalog.TryGetMagazine(id, out MagazineDefinition magazine), magazine));

		AssertAllAssetsResolve(
			nameof(WeaponAttachmentDefinition),
			attachment => GetIdOrNull(m_Catalog.TryGetAttachmentId(attachment, out string id), id),
			id => GetAssetOrNull(m_Catalog.TryGetAttachment(id, out WeaponAttachmentDefinition attachment), attachment));

		AssertAllAssetsResolve(
			nameof(MedkitDefinition),
			medkit => GetIdOrNull(m_Catalog.TryGetMedkitId(medkit, out string id), id),
			id => GetAssetOrNull(m_Catalog.TryGetMedkit(id, out MedkitDefinition medkit), medkit));

		AssertAllAssetsResolve(
			nameof(UnitCombatRankDefinition),
			rank => GetIdOrNull(m_Catalog.TryGetRankId(rank, out string id), id),
			id => GetAssetOrNull(m_Catalog.TryGetRank(id, out UnitCombatRankDefinition rank), rank));

		AssertAllAssetsResolve(
			nameof(EquipmentVisualProfileDefinition),
			profile => GetIdOrNull(m_Catalog.TryGetVisualProfileId(profile, out string id), id),
			id => GetAssetOrNull(m_Catalog.TryGetVisualProfile(id, out EquipmentVisualProfileDefinition profile), profile));
	}

	[Test]
	public void Catalog_IdsAreUniqueAcrossAllSections()
	{
		var ids = new HashSet<string>(StringComparer.Ordinal);
		AssertUnique(m_Catalog.ItemEntries, nameof(ItemDefinition), ids);
		AssertUnique(m_Catalog.WeaponEntries, nameof(WeaponDefinition), ids);
		AssertUnique(m_Catalog.AmmoEntries, nameof(AmmoDefinition), ids);
		AssertUnique(m_Catalog.MagazineEntries, nameof(MagazineDefinition), ids);
		AssertUnique(m_Catalog.AttachmentEntries, nameof(WeaponAttachmentDefinition), ids);
		AssertUnique(m_Catalog.MedkitEntries, nameof(MedkitDefinition), ids);
		AssertUnique(m_Catalog.RankEntries, nameof(UnitCombatRankDefinition), ids);
		AssertUnique(m_Catalog.VisualProfileEntries, nameof(EquipmentVisualProfileDefinition), ids);
	}

	[Test]
	public void Catalog_EntriesAreNotMissingAssetsOrIds()
	{
		AssertValidEntries(m_Catalog.ItemEntries, nameof(ItemDefinition));
		AssertValidEntries(m_Catalog.WeaponEntries, nameof(WeaponDefinition));
		AssertValidEntries(m_Catalog.AmmoEntries, nameof(AmmoDefinition));
		AssertValidEntries(m_Catalog.MagazineEntries, nameof(MagazineDefinition));
		AssertValidEntries(m_Catalog.AttachmentEntries, nameof(WeaponAttachmentDefinition));
		AssertValidEntries(m_Catalog.MedkitEntries, nameof(MedkitDefinition));
		AssertValidEntries(m_Catalog.RankEntries, nameof(UnitCombatRankDefinition));
		AssertValidEntries(m_Catalog.VisualProfileEntries, nameof(EquipmentVisualProfileDefinition));
	}

	[Test]
	public void Catalog_InvalidLookupsReturnFalse()
	{
		Assert.That(m_Catalog.TryGetItem(null, out ItemDefinition _), Is.False);
		Assert.That(m_Catalog.TryGetItem(string.Empty, out ItemDefinition _), Is.False);
		Assert.That(m_Catalog.TryGetItem("missing.item", out ItemDefinition _), Is.False);
		Assert.That(m_Catalog.TryGetItemId(null, out string _), Is.False);
		Assert.That(m_Catalog.TryGetWeapon(null, out WeaponDefinition _), Is.False);
		Assert.That(m_Catalog.TryGetAmmo(null, out AmmoDefinition _), Is.False);
		Assert.That(m_Catalog.TryGetMagazine(null, out MagazineDefinition _), Is.False);
		Assert.That(m_Catalog.TryGetAttachment(null, out WeaponAttachmentDefinition _), Is.False);
		Assert.That(m_Catalog.TryGetMedkit(null, out MedkitDefinition _), Is.False);
		Assert.That(m_Catalog.TryGetRank(null, out UnitCombatRankDefinition _), Is.False);
		Assert.That(m_Catalog.TryGetVisualProfile(null, out EquipmentVisualProfileDefinition _), Is.False);
	}

	[Test]
	public void Catalog_UsesStableLocalizationKeyForKnownItem()
	{
		var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(
			"Assets/GameData/Inventory/AK/Item_Weapon_AK47.asset");
		Assert.That(item, Is.Not.Null);

		Assert.That(m_Catalog.TryGetItemId(item, out string id), Is.True);
		Assert.That(id, Is.EqualTo("item.weapon.ak47"));
		Assert.That(m_Catalog.TryGetItem(id, out ItemDefinition resolved), Is.True);
		Assert.That(resolved, Is.SameAs(item));
	}

	private static string GetIdOrNull(bool _found, string _id)
	{
		return _found ? _id : null;
	}

	private static T GetAssetOrNull<T>(bool _found, T _asset) where T : UnityEngine.Object
	{
		return _found ? _asset : null;
	}

	private static void AssertAllAssetsResolve<T>(
		string _typeName,
		Func<T, string> _getId,
		Func<string, T> _getAsset)
		where T : UnityEngine.Object
	{
		string[] guids = AssetDatabase.FindAssets($"t:{_typeName}", new[] { c_SearchRoot });
		int checkedCount = 0;

		for (int i = 0; i < guids.Length; i++)
		{
			string path = AssetDatabase.GUIDToAssetPath(guids[i]);
			T asset = AssetDatabase.LoadAssetAtPath<T>(path);
			if (asset == null)
				continue;

			string id = _getId(asset);
			Assert.That(id, Is.Not.Null.And.Not.Empty, $"{_typeName} '{asset.name}' is missing in GameDataCatalog.");
			Assert.That(_getAsset(id), Is.SameAs(asset), $"{_typeName} '{asset.name}' does not round-trip by id '{id}'.");
			checkedCount++;
		}

		Assert.That(checkedCount, Is.GreaterThan(0), $"No {_typeName} assets were found.");
	}

	private static void AssertUnique(
		IReadOnlyList<GameDataCatalog.Entry> _entries,
		string _typeName,
		HashSet<string> _ids)
	{
		for (int i = 0; i < _entries.Count; i++)
		{
			GameDataCatalog.Entry entry = _entries[i];
			Assert.That(entry, Is.Not.Null, $"{_typeName} contains a null entry.");
			Assert.That(string.IsNullOrWhiteSpace(entry.Id), Is.False, $"{_typeName} contains an empty id.");
			Assert.That(_ids.Add(entry.Id), Is.True, $"Duplicate id '{entry.Id}' in {_typeName}.");
		}
	}

	private static void AssertValidEntries(
		IReadOnlyList<GameDataCatalog.Entry> _entries,
		string _typeName)
	{
		for (int i = 0; i < _entries.Count; i++)
		{
			GameDataCatalog.Entry entry = _entries[i];
			Assert.That(entry, Is.Not.Null, $"{_typeName} contains a null entry.");
			Assert.That(entry.Asset, Is.Not.Null, $"{_typeName} entry '{entry.Id}' has no asset.");
			Assert.That(string.IsNullOrWhiteSpace(entry.Id), Is.False, $"{_typeName} entry with asset '{entry.Asset.name}' has no id.");
		}
	}
}
