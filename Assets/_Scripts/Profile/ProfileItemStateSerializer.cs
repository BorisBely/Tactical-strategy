using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class ProfileItemStateSerializer
{
	#region Private Fields
	private readonly GameDataCatalog m_Catalog;
	private readonly List<string> m_Warnings;
	#endregion

	#region Public Properties
	public IReadOnlyList<string> Warnings => m_Warnings;
	#endregion

	#region Public Methods
	public ProfileItemStateSerializer(GameDataCatalog _catalog, List<string> _warnings = null)
	{
		m_Catalog = _catalog;
		m_Warnings = _warnings ?? new List<string>();
	}

	public void ClearWarnings()
	{
		m_Warnings.Clear();
	}

	public ItemInstanceData CaptureSlot(InventorySlotRuntimeData _slot)
	{
		var data = new ItemInstanceData();
		if (_slot.IsEmpty)
			return data;

		data.itemInstanceId = _slot.ItemInstanceId;
		data.definitionId = GetItemId(_slot.Definition);
		data.originTemplateEntryId = _slot.OriginTemplateEntryId;
		data.state = CaptureState(_slot.InstanceState);
		return data;
	}

	public bool TryRestoreSlot(ItemInstanceData _data, out InventorySlotRuntimeData _slot, bool _createPlaceholderIfMissing = false)
	{
		_slot = default;
		if (_data == null || string.IsNullOrWhiteSpace(_data.definitionId))
			return false;

		ItemDefinition definition = ResolveItem(_data.definitionId);
		if (definition == null && _createPlaceholderIfMissing)
			definition = ProfilePlaceholderUtility.GetOrCreate(_data.definitionId);
		if (definition == null)
			return false;

		_slot = InventorySlotRuntimeData.FromDefinition(definition);
		_slot.ItemInstanceId = _data.itemInstanceId;
		_slot.OriginTemplateEntryId = _data.originTemplateEntryId;
		_slot.InstanceState = definition.IsUnresolvedPlaceholder
			? ItemInstanceState.CreateForDefinition(definition)
			: RestoreState(definition, _data.state);
		_slot.WorldSource = null;
		return true;
	}
	#endregion

	#region Capture State
	private ItemStateData CaptureState(ItemInstanceState _state)
	{
		var data = new ItemStateData();
		if (_state == null)
			return data;

		if (_state.WeaponState != null)
		{
			data.kind = (int)TemplateItemStateKind.Weapon;
			data.weapon = CaptureWeapon(_state.WeaponState);
			return data;
		}

		if (_state.MagazineState != null)
		{
			data.kind = (int)TemplateItemStateKind.Magazine;
			data.magazine = CaptureMagazine(_state.MagazineState, null, null);
			return data;
		}

		if (_state.AmmoContainerState != null)
		{
			data.kind = (int)TemplateItemStateKind.Ammo;
			data.ammo.definitionId = GetAmmoId(_state.AmmoContainerState.AmmoDefinition);
			data.ammo.currentAmmoCount = _state.AmmoContainerState.CurrentAmmoCount;
			return data;
		}

		if (_state.MedkitState != null)
		{
			data.kind = (int)TemplateItemStateKind.Medkit;
			data.medkit.definitionId = GetMedkitId(_state.MedkitState.Definition);
			data.medkit.resourcePoints = _state.MedkitState.CurrentResourcePoints;
			return data;
		}

		if (_state.RocketLauncherState != null)
		{
			data.kind = (int)TemplateItemStateKind.RocketLauncher;
			data.rocket.isLoaded = _state.RocketLauncherState.IsLoaded;
			data.rocket.loadedRocketDefinitionId = GetItemId(_state.RocketLauncherState.LoadedRocketDefinition);
			return data;
		}

		return data;
	}

	private WeaponStateData CaptureWeapon(WeaponRuntimeState _state)
	{
		InventorySlotRuntimeData secondaryMagazine = _state.CurrentSecondaryMagazineItem;
		var data = new WeaponStateData
		{
			weaponDefinitionId = GetWeaponId(_state.WeaponDefinition),
			selectedFireMode = (int)_state.SelectedFireMode,
			wear01 = _state.Wear01,
			fouling01 = _state.Fouling01,
			attachmentDefinitionIds = CaptureAttachmentIds(_state.EquippedAttachments),
			attachmentItemDefinitionIds = CaptureItemIds(_state.EquippedAttachmentItems),
			isTerminallyBroken = _state.IsTerminallyBroken,
			hasRoundInChamber = _state.HasRoundInChamber,
			chamberedAmmoDefinitionId = GetAmmoId(_state.ChamberedAmmoDefinition),
			primaryMagazine = CaptureMagazine(
				_state.CurrentMagazine,
				_state.InsertedMagazineDefinition,
				_state.CurrentMagazineItemInstanceId),
			secondaryMagazine = CaptureMagazine(
				_state.CurrentSecondaryMagazine,
				secondaryMagazine.IsEmpty ? null : secondaryMagazine.Definition,
				_state.CurrentSecondaryMagazineItemInstanceId)
		};

		return data;
	}

	private MagazineStateData CaptureMagazine(
		MagazineRuntimeState _state,
		ItemDefinition _itemDefinition,
		string _itemInstanceId)
	{
		var data = new MagazineStateData();
		if (_state == null || !_state.HasMagazine)
			return data;

		data.itemDefinitionId = GetItemId(_itemDefinition);
		data.magazineDefinitionId = GetMagazineId(_state.Definition);
		data.loadedAmmoDefinitionId = GetAmmoId(_state.LoadedAmmoDefinition);
		data.currentAmmoCount = _state.CurrentAmmoCount;
		data.itemInstanceId = _itemInstanceId;
		return data;
	}

	private string[] CaptureAttachmentIds(WeaponAttachmentDefinition[] _definitions)
	{
		if (_definitions == null || _definitions.Length == 0)
			return Array.Empty<string>();

		var ids = new List<string>(_definitions.Length);
		for (int i = 0; i < _definitions.Length; i++)
		{
			string id = GetAttachmentId(_definitions[i]);
			if (!string.IsNullOrWhiteSpace(id))
				ids.Add(id);
		}

		return ids.ToArray();
	}

	private string[] CaptureItemIds(ItemDefinition[] _definitions)
	{
		if (_definitions == null || _definitions.Length == 0)
			return Array.Empty<string>();

		var ids = new List<string>(_definitions.Length);
		for (int i = 0; i < _definitions.Length; i++)
		{
			string id = GetItemId(_definitions[i]);
			if (!string.IsNullOrWhiteSpace(id))
				ids.Add(id);
		}

		return ids.ToArray();
	}
	#endregion

	#region Restore State
	private ItemInstanceState RestoreState(ItemDefinition _definition, ItemStateData _data)
	{
		ItemInstanceState state = ItemInstanceState.CreateForDefinition(_definition);
		if (_data == null)
			return state;

		var kind = (TemplateItemStateKind)_data.kind;
		switch (kind)
		{
			case TemplateItemStateKind.Weapon:
				if (_data.weapon != null)
					state.RestoreWeaponState(RestoreWeapon(_definition, _data.weapon));
				break;

			case TemplateItemStateKind.Magazine:
				if (_data.magazine != null && state.MagazineState != null)
					RestoreMagazineInPlace(state.MagazineState, _data.magazine);
				break;

			case TemplateItemStateKind.Ammo:
				if (_data.ammo != null && state.AmmoContainerState != null)
				{
					AmmoDefinition ammo = ResolveAmmo(_data.ammo.definitionId);
					if (ammo != null)
						state.AmmoContainerState.Configure(ammo, _data.ammo.currentAmmoCount);
				}
				break;

			case TemplateItemStateKind.Medkit:
				if (_data.medkit != null && state.MedkitState != null)
				{
					MedkitDefinition medkit = ResolveMedkit(_data.medkit.definitionId);
					if (medkit != null)
						state.MedkitState.Configure(medkit, _data.medkit.resourcePoints);
				}
				break;

			case TemplateItemStateKind.RocketLauncher:
				if (_data.rocket != null && state.RocketLauncherState != null)
				{
					ItemDefinition rocketDefinition = ResolveItem(_data.rocket.loadedRocketDefinitionId);
					if (rocketDefinition != null)
					{
						InventorySlotRuntimeData rocket = InventorySlotRuntimeData.FromDefinition(rocketDefinition);
						state.RocketLauncherState.SetLoadedRocket(rocket);
					}
					else
					{
						state.RocketLauncherState.SetLoaded(_data.rocket.isLoaded);
					}
				}
				break;
		}

		return state;
	}

	private WeaponRuntimeState RestoreWeapon(ItemDefinition _itemDefinition, WeaponStateData _data)
	{
		WeaponDefinition weaponDefinition = ResolveWeapon(_data.weaponDefinitionId);
		if (weaponDefinition == null && _itemDefinition != null)
			weaponDefinition = _itemDefinition.WeaponDefinition;

		var state = new WeaponRuntimeState();
		state.SetWeaponDefinition(weaponDefinition);
		state.SetSelectedFireMode((WeaponFireMode)_data.selectedFireMode);
		state.SetWear(_data.wear01);
		state.SetFouling(_data.fouling01);
		state.SetTerminallyBroken(_data.isTerminallyBroken);
		state.SetEquippedAttachmentSlotItems(
			ResolveAttachments(_data.attachmentDefinitionIds),
			ResolveItems(_data.attachmentItemDefinitionIds));

		ItemDefinition primaryItem = ResolveItem(_data.primaryMagazine?.itemDefinitionId);
		MagazineRuntimeState primaryState = RestoreMagazine(_data.primaryMagazine);
		ItemDefinition secondaryItem = ResolveItem(_data.secondaryMagazine?.itemDefinitionId);
		MagazineRuntimeState secondaryState = RestoreMagazine(_data.secondaryMagazine);

		state.RestoreInsertedMagazines(
			primaryItem,
			_data.primaryMagazine?.itemInstanceId,
			primaryState,
			secondaryItem,
			_data.secondaryMagazine?.itemInstanceId,
			secondaryState);

		state.RestoreChamber(_data.hasRoundInChamber ? ResolveAmmo(_data.chamberedAmmoDefinitionId) : null);
		return state;
	}

	private MagazineRuntimeState RestoreMagazine(MagazineStateData _data)
	{
		if (_data == null || string.IsNullOrWhiteSpace(_data.magazineDefinitionId))
			return null;

		MagazineDefinition definition = ResolveMagazine(_data.magazineDefinitionId);
		if (definition == null)
			return null;

		var state = new MagazineRuntimeState();
		state.Configure(definition, ResolveAmmo(_data.loadedAmmoDefinitionId), _data.currentAmmoCount);
		return state;
	}

	private void RestoreMagazineInPlace(MagazineRuntimeState _state, MagazineStateData _data)
	{
		if (_state == null || _data == null)
			return;

		MagazineDefinition definition = ResolveMagazine(_data.magazineDefinitionId);
		if (definition == null)
			return;

		_state.Configure(definition, ResolveAmmo(_data.loadedAmmoDefinitionId), _data.currentAmmoCount);
	}

	private WeaponAttachmentDefinition[] ResolveAttachments(string[] _ids)
	{
		if (_ids == null || _ids.Length == 0)
			return Array.Empty<WeaponAttachmentDefinition>();

		var result = new List<WeaponAttachmentDefinition>(_ids.Length);
		for (int i = 0; i < _ids.Length; i++)
		{
			WeaponAttachmentDefinition attachment = ResolveAttachment(_ids[i]);
			if (attachment != null)
				result.Add(attachment);
		}

		return result.ToArray();
	}

	private ItemDefinition[] ResolveItems(string[] _ids)
	{
		if (_ids == null || _ids.Length == 0)
			return Array.Empty<ItemDefinition>();

		var result = new List<ItemDefinition>(_ids.Length);
		for (int i = 0; i < _ids.Length; i++)
		{
			ItemDefinition item = ResolveItem(_ids[i]);
			if (item != null)
				result.Add(item);
		}

		return result.ToArray();
	}
	#endregion

	#region Id Resolution
	private string GetItemId(ItemDefinition _asset)
	{
		if (_asset == null)
			return null;

		if (m_Catalog != null && m_Catalog.TryGetItemId(_asset, out string id))
			return id;

		Warn($"Missing catalog id for ItemDefinition '{_asset.name}'.");
		return null;
	}

	private string GetWeaponId(WeaponDefinition _asset)
	{
		if (_asset == null)
			return null;

		if (m_Catalog != null && m_Catalog.TryGetWeaponId(_asset, out string id))
			return id;

		Warn($"Missing catalog id for WeaponDefinition '{_asset.name}'.");
		return null;
	}

	private string GetAmmoId(AmmoDefinition _asset)
	{
		if (_asset == null)
			return null;

		if (m_Catalog != null && m_Catalog.TryGetAmmoId(_asset, out string id))
			return id;

		Warn($"Missing catalog id for AmmoDefinition '{_asset.name}'.");
		return null;
	}

	private string GetMagazineId(MagazineDefinition _asset)
	{
		if (_asset == null)
			return null;

		if (m_Catalog != null && m_Catalog.TryGetMagazineId(_asset, out string id))
			return id;

		Warn($"Missing catalog id for MagazineDefinition '{_asset.name}'.");
		return null;
	}

	private string GetAttachmentId(WeaponAttachmentDefinition _asset)
	{
		if (_asset == null)
			return null;

		if (m_Catalog != null && m_Catalog.TryGetAttachmentId(_asset, out string id))
			return id;

		Warn($"Missing catalog id for WeaponAttachmentDefinition '{_asset.name}'.");
		return null;
	}

	private string GetMedkitId(MedkitDefinition _asset)
	{
		if (_asset == null)
			return null;

		if (m_Catalog != null && m_Catalog.TryGetMedkitId(_asset, out string id))
			return id;

		Warn($"Missing catalog id for MedkitDefinition '{_asset.name}'.");
		return null;
	}

	private ItemDefinition ResolveItem(string _id)
	{
		if (string.IsNullOrWhiteSpace(_id))
			return null;

		if (m_Catalog != null && m_Catalog.TryGetItem(_id, out ItemDefinition asset))
			return asset;

		Warn($"Missing ItemDefinition for id '{_id}'.");
		return null;
	}

	private WeaponDefinition ResolveWeapon(string _id)
	{
		if (string.IsNullOrWhiteSpace(_id))
			return null;

		if (m_Catalog != null && m_Catalog.TryGetWeapon(_id, out WeaponDefinition asset))
			return asset;

		Warn($"Missing WeaponDefinition for id '{_id}'.");
		return null;
	}

	private AmmoDefinition ResolveAmmo(string _id)
	{
		if (string.IsNullOrWhiteSpace(_id))
			return null;

		if (m_Catalog != null && m_Catalog.TryGetAmmo(_id, out AmmoDefinition asset))
			return asset;

		Warn($"Missing AmmoDefinition for id '{_id}'.");
		return null;
	}

	private MagazineDefinition ResolveMagazine(string _id)
	{
		if (string.IsNullOrWhiteSpace(_id))
			return null;

		if (m_Catalog != null && m_Catalog.TryGetMagazine(_id, out MagazineDefinition asset))
			return asset;

		Warn($"Missing MagazineDefinition for id '{_id}'.");
		return null;
	}

	private WeaponAttachmentDefinition ResolveAttachment(string _id)
	{
		if (string.IsNullOrWhiteSpace(_id))
			return null;

		if (m_Catalog != null && m_Catalog.TryGetAttachment(_id, out WeaponAttachmentDefinition asset))
			return asset;

		Warn($"Missing WeaponAttachmentDefinition for id '{_id}'.");
		return null;
	}

	private MedkitDefinition ResolveMedkit(string _id)
	{
		if (string.IsNullOrWhiteSpace(_id))
			return null;

		if (m_Catalog != null && m_Catalog.TryGetMedkit(_id, out MedkitDefinition asset))
			return asset;

		Warn($"Missing MedkitDefinition for id '{_id}'.");
		return null;
	}

	private void Warn(string _message)
	{
		if (!m_Warnings.Contains(_message))
			m_Warnings.Add(_message);
	}
	#endregion
}
