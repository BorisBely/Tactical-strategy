using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "GameDataCatalog", menuName = "Polygone/Profile/Game Data Catalog", order = 30)]
public sealed class GameDataCatalog : ScriptableObject
{
	#region Serializable Types
	[Serializable]
	public sealed class Entry
	{
		[SerializeField] private string m_Id;
		[SerializeField] private UnityEngine.Object m_Asset;

		public string Id => m_Id;
		public UnityEngine.Object Asset => m_Asset;
	}
	#endregion

	#region Serialized Fields
	[SerializeField] private List<Entry> m_ItemEntries = new List<Entry>();
	[SerializeField] private List<Entry> m_WeaponEntries = new List<Entry>();
	[SerializeField] private List<Entry> m_AmmoEntries = new List<Entry>();
	[SerializeField] private List<Entry> m_MagazineEntries = new List<Entry>();
	[SerializeField] private List<Entry> m_AttachmentEntries = new List<Entry>();
	[SerializeField] private List<Entry> m_MedkitEntries = new List<Entry>();
	[SerializeField] private List<Entry> m_RankEntries = new List<Entry>();
	[SerializeField] private List<Entry> m_VisualProfileEntries = new List<Entry>();
	#endregion

	#region Private Fields
	private readonly Dictionary<string, ItemDefinition> m_ItemsById =
		new Dictionary<string, ItemDefinition>(StringComparer.Ordinal);
	private readonly Dictionary<ItemDefinition, string> m_ItemIdsByAsset =
		new Dictionary<ItemDefinition, string>();

	private readonly Dictionary<string, WeaponDefinition> m_WeaponsById =
		new Dictionary<string, WeaponDefinition>(StringComparer.Ordinal);
	private readonly Dictionary<WeaponDefinition, string> m_WeaponIdsByAsset =
		new Dictionary<WeaponDefinition, string>();

	private readonly Dictionary<string, AmmoDefinition> m_AmmoById =
		new Dictionary<string, AmmoDefinition>(StringComparer.Ordinal);
	private readonly Dictionary<AmmoDefinition, string> m_AmmoIdsByAsset =
		new Dictionary<AmmoDefinition, string>();

	private readonly Dictionary<string, MagazineDefinition> m_MagazinesById =
		new Dictionary<string, MagazineDefinition>(StringComparer.Ordinal);
	private readonly Dictionary<MagazineDefinition, string> m_MagazineIdsByAsset =
		new Dictionary<MagazineDefinition, string>();

	private readonly Dictionary<string, WeaponAttachmentDefinition> m_AttachmentsById =
		new Dictionary<string, WeaponAttachmentDefinition>(StringComparer.Ordinal);
	private readonly Dictionary<WeaponAttachmentDefinition, string> m_AttachmentIdsByAsset =
		new Dictionary<WeaponAttachmentDefinition, string>();

	private readonly Dictionary<string, MedkitDefinition> m_MedkitsById =
		new Dictionary<string, MedkitDefinition>(StringComparer.Ordinal);
	private readonly Dictionary<MedkitDefinition, string> m_MedkitIdsByAsset =
		new Dictionary<MedkitDefinition, string>();

	private readonly Dictionary<string, UnitCombatRankDefinition> m_RanksById =
		new Dictionary<string, UnitCombatRankDefinition>(StringComparer.Ordinal);
	private readonly Dictionary<UnitCombatRankDefinition, string> m_RankIdsByAsset =
		new Dictionary<UnitCombatRankDefinition, string>();

	private readonly Dictionary<string, EquipmentVisualProfileDefinition> m_VisualProfilesById =
		new Dictionary<string, EquipmentVisualProfileDefinition>(StringComparer.Ordinal);
	private readonly Dictionary<EquipmentVisualProfileDefinition, string> m_VisualProfileIdsByAsset =
		new Dictionary<EquipmentVisualProfileDefinition, string>();

	private bool m_LookupsBuilt;
	#endregion

	#region Public Properties
	public IReadOnlyList<Entry> ItemEntries => m_ItemEntries;
	public IReadOnlyList<Entry> WeaponEntries => m_WeaponEntries;
	public IReadOnlyList<Entry> AmmoEntries => m_AmmoEntries;
	public IReadOnlyList<Entry> MagazineEntries => m_MagazineEntries;
	public IReadOnlyList<Entry> AttachmentEntries => m_AttachmentEntries;
	public IReadOnlyList<Entry> MedkitEntries => m_MedkitEntries;
	public IReadOnlyList<Entry> RankEntries => m_RankEntries;
	public IReadOnlyList<Entry> VisualProfileEntries => m_VisualProfileEntries;
	#endregion

	#region Unity Lifecycle
	private void OnEnable()
	{
		RebuildLookups();
	}

#if UNITY_EDITOR
	private void OnValidate()
	{
		m_LookupsBuilt = false;
	}
#endif
	#endregion

	#region Public Methods
	public void RebuildLookups()
	{
		BuildLookup(m_ItemEntries, m_ItemsById, m_ItemIdsByAsset, nameof(ItemDefinition));
		BuildLookup(m_WeaponEntries, m_WeaponsById, m_WeaponIdsByAsset, nameof(WeaponDefinition));
		BuildLookup(m_AmmoEntries, m_AmmoById, m_AmmoIdsByAsset, nameof(AmmoDefinition));
		BuildLookup(m_MagazineEntries, m_MagazinesById, m_MagazineIdsByAsset, nameof(MagazineDefinition));
		BuildLookup(m_AttachmentEntries, m_AttachmentsById, m_AttachmentIdsByAsset, nameof(WeaponAttachmentDefinition));
		BuildLookup(m_MedkitEntries, m_MedkitsById, m_MedkitIdsByAsset, nameof(MedkitDefinition));
		BuildLookup(m_RankEntries, m_RanksById, m_RankIdsByAsset, nameof(UnitCombatRankDefinition));
		BuildLookup(m_VisualProfileEntries, m_VisualProfilesById, m_VisualProfileIdsByAsset, nameof(EquipmentVisualProfileDefinition));
		m_LookupsBuilt = true;
	}

	public bool TryGetItem(string _id, out ItemDefinition _asset)
	{
		EnsureLookupsBuilt();
		return TryGet(m_ItemsById, _id, out _asset);
	}

	public bool TryGetItemId(ItemDefinition _asset, out string _id)
	{
		EnsureLookupsBuilt();
		return TryGetId(m_ItemIdsByAsset, _asset, out _id);
	}

	public bool TryGetWeapon(string _id, out WeaponDefinition _asset)
	{
		EnsureLookupsBuilt();
		return TryGet(m_WeaponsById, _id, out _asset);
	}

	public bool TryGetWeaponId(WeaponDefinition _asset, out string _id)
	{
		EnsureLookupsBuilt();
		return TryGetId(m_WeaponIdsByAsset, _asset, out _id);
	}

	public bool TryGetAmmo(string _id, out AmmoDefinition _asset)
	{
		EnsureLookupsBuilt();
		return TryGet(m_AmmoById, _id, out _asset);
	}

	public bool TryGetAmmoId(AmmoDefinition _asset, out string _id)
	{
		EnsureLookupsBuilt();
		return TryGetId(m_AmmoIdsByAsset, _asset, out _id);
	}

	public bool TryGetMagazine(string _id, out MagazineDefinition _asset)
	{
		EnsureLookupsBuilt();
		return TryGet(m_MagazinesById, _id, out _asset);
	}

	public bool TryGetMagazineId(MagazineDefinition _asset, out string _id)
	{
		EnsureLookupsBuilt();
		return TryGetId(m_MagazineIdsByAsset, _asset, out _id);
	}

	public bool TryGetAttachment(string _id, out WeaponAttachmentDefinition _asset)
	{
		EnsureLookupsBuilt();
		return TryGet(m_AttachmentsById, _id, out _asset);
	}

	public bool TryGetAttachmentId(WeaponAttachmentDefinition _asset, out string _id)
	{
		EnsureLookupsBuilt();
		return TryGetId(m_AttachmentIdsByAsset, _asset, out _id);
	}

	public bool TryGetMedkit(string _id, out MedkitDefinition _asset)
	{
		EnsureLookupsBuilt();
		return TryGet(m_MedkitsById, _id, out _asset);
	}

	public bool TryGetMedkitId(MedkitDefinition _asset, out string _id)
	{
		EnsureLookupsBuilt();
		return TryGetId(m_MedkitIdsByAsset, _asset, out _id);
	}

	public bool TryGetRank(string _id, out UnitCombatRankDefinition _asset)
	{
		EnsureLookupsBuilt();
		return TryGet(m_RanksById, _id, out _asset);
	}

	public bool TryGetRankId(UnitCombatRankDefinition _asset, out string _id)
	{
		EnsureLookupsBuilt();
		return TryGetId(m_RankIdsByAsset, _asset, out _id);
	}

	public bool TryGetVisualProfile(string _id, out EquipmentVisualProfileDefinition _asset)
	{
		EnsureLookupsBuilt();
		return TryGet(m_VisualProfilesById, _id, out _asset);
	}

	public bool TryGetVisualProfileId(EquipmentVisualProfileDefinition _asset, out string _id)
	{
		EnsureLookupsBuilt();
		return TryGetId(m_VisualProfileIdsByAsset, _asset, out _id);
	}
	#endregion

	#region Private Methods
	private void EnsureLookupsBuilt()
	{
		if (!m_LookupsBuilt)
			RebuildLookups();
	}

	private static void BuildLookup<T>(
		List<Entry> _entries,
		Dictionary<string, T> _byId,
		Dictionary<T, string> _idByAsset,
		string _typeName)
		where T : UnityEngine.Object
	{
		_byId.Clear();
		_idByAsset.Clear();

		if (_entries == null)
			return;

		for (int i = 0; i < _entries.Count; i++)
		{
			Entry entry = _entries[i];
			if (entry == null)
				continue;

			T asset = entry.Asset as T;
			string id = entry.Id;
			if (asset == null || string.IsNullOrWhiteSpace(id))
			{
				Debug.LogWarning($"{nameof(GameDataCatalog)}: {_typeName} entry {i} has an invalid id or asset.");
				continue;
			}

			if (_byId.ContainsKey(id))
			{
				Debug.LogWarning($"{nameof(GameDataCatalog)}: duplicate {_typeName} id '{id}'.", asset);
				continue;
			}

			if (_idByAsset.ContainsKey(asset))
			{
				Debug.LogWarning($"{nameof(GameDataCatalog)}: duplicate {_typeName} asset '{asset.name}'.", asset);
				continue;
			}

			_byId.Add(id, asset);
			_idByAsset.Add(asset, id);
		}
	}

	private static bool TryGet<T>(Dictionary<string, T> _byId, string _id, out T _asset)
		where T : UnityEngine.Object
	{
		if (string.IsNullOrWhiteSpace(_id))
		{
			_asset = null;
			return false;
		}

		return _byId.TryGetValue(_id, out _asset) && _asset != null;
	}

	private static bool TryGetId<T>(Dictionary<T, string> _idByAsset, T _asset, out string _id)
		where T : UnityEngine.Object
	{
		if (_asset == null)
		{
			_id = null;
			return false;
		}

		return _idByAsset.TryGetValue(_asset, out _id) && !string.IsNullOrWhiteSpace(_id);
	}
	#endregion
}
