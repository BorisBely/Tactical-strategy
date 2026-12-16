using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public sealed class UnresolvedProfileReference
{
	public string ownerType;
	public string ownerId;
	public string field;
	public string definitionId;

	public override string ToString()
	{
		return $"{ownerType} '{ownerId}' · {field}: {definitionId}";
	}
}

public static class ProfileRecoveryState
{
	#region Events
	public static event Action Changed;
	#endregion

	#region Private Fields
	private static readonly List<UnresolvedProfileReference> s_Unresolved = new List<UnresolvedProfileReference>();
	#endregion

	#region Public Properties
	public static bool HasUnresolved => s_Unresolved.Count > 0;
	public static bool UsedBackup { get; private set; }
	public static string LoadError { get; private set; }
	public static IReadOnlyList<UnresolvedProfileReference> Unresolved => s_Unresolved;
	public static int UnresolvedCount => s_Unresolved.Count;
	public static bool IsSaveBlocked => HasUnresolved || UsedBackup;
	public static string BlockReason
	{
		get
		{
			if (HasUnresolved)
				return $"Сохранение заблокировано: не найдено ссылок — {UnresolvedCount}.";
			if (UsedBackup)
				return "Загружен backup: сохранение заблокировано до восстановления.";
			return null;
		}
	}
	#endregion

	#region Public Methods
	public static void Reset()
	{
		s_Unresolved.Clear();
		UsedBackup = false;
		LoadError = null;
		ProfilePlaceholderUtility.Clear();
		Notify();
	}

	public static void SetLoadInfo(bool _usedBackup, string _loadError)
	{
		UsedBackup = _usedBackup;
		LoadError = _loadError;
		Notify();
	}

	public static IReadOnlyList<UnresolvedProfileReference> ValidateProfile(ProfileSaveData _profile, GameDataCatalog _catalog)
	{
		s_Unresolved.Clear();
		if (_profile != null)
		{
			ValidateTemplates(_profile, _catalog, s_Unresolved);
			ValidateUnits(_profile, _catalog, s_Unresolved);
			ValidateVehicles(_profile, _catalog, s_Unresolved);
			ValidateUnplaced(_profile, _catalog, s_Unresolved);
		}

		Notify();
		return s_Unresolved;
	}

	public static string BuildSummary(int _maxLines = 8)
	{
		var builder = new StringBuilder();
		if (UsedBackup)
			builder.AppendLine("Основной файл профиля был повреждён — загружена предыдущая резервная копия (backup).");
		if (HasUnresolved)
		{
			builder.AppendLine($"Не найдено ссылок в каталоге: {UnresolvedCount}.");
			int limit = Mathf.Min(_maxLines, s_Unresolved.Count);
			for (int i = 0; i < limit; i++)
				builder.AppendLine("• " + s_Unresolved[i]);
			if (s_Unresolved.Count > limit)
				builder.AppendLine($"…и ещё {s_Unresolved.Count - limit}.");
		}

		return builder.ToString().TrimEnd();
	}

	public static void ClearUnresolved()
	{
		s_Unresolved.Clear();
		Notify();
	}

	public static void Notify()
	{
		Changed?.Invoke();
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		s_Unresolved.Clear();
		UsedBackup = false;
		LoadError = null;
		Changed = null;
	}
	#endregion

	#region Validation
	private static void ValidateTemplates(ProfileSaveData _profile, GameDataCatalog _catalog, List<UnresolvedProfileReference> _results)
	{
		if (_profile.templates == null)
			return;

		for (int i = 0; i < _profile.templates.Count; i++)
		{
			ProfileTemplateData template = _profile.templates[i];
			if (template == null)
				continue;

			string ownerId = string.IsNullOrWhiteSpace(template.templateId) ? $"template[{i}]" : template.templateId;
			ValidateTemplateItem(template.mainHand, _catalog, ownerId, "mainHand", _results);
			ValidateTemplateItem(template.head, _catalog, ownerId, "head", _results);
			ValidateTemplateItem(template.back, _catalog, ownerId, "back", _results);
			if (template.bagItems == null)
				continue;
			for (int bagIndex = 0; bagIndex < template.bagItems.Count; bagIndex++)
				ValidateTemplateItem(template.bagItems[bagIndex], _catalog, ownerId, $"bagItems[{bagIndex}]", _results);
		}
	}

	private static void ValidateUnits(ProfileSaveData _profile, GameDataCatalog _catalog, List<UnresolvedProfileReference> _results)
	{
		if (_profile.units == null)
			return;

		for (int i = 0; i < _profile.units.Count; i++)
		{
			UnitProfileData unit = _profile.units[i];
			if (unit == null)
				continue;

			string ownerId = string.IsNullOrWhiteSpace(unit.unitId) ? $"unit[{i}]" : unit.unitId;
			ValidateLoadout(unit.loadout, "unit", ownerId, _catalog, _results);
		}
	}

	private static void ValidateVehicles(ProfileSaveData _profile, GameDataCatalog _catalog, List<UnresolvedProfileReference> _results)
	{
		if (_profile.vehicles == null)
			return;

		for (int i = 0; i < _profile.vehicles.Count; i++)
		{
			VehicleProfileData vehicle = _profile.vehicles[i];
			if (vehicle == null)
				continue;

			string ownerId = string.IsNullOrWhiteSpace(vehicle.vehicleId) ? $"vehicle[{i}]" : vehicle.vehicleId;
			ValidateLoadout(vehicle.inventory, "vehicle", ownerId, _catalog, _results);
		}
	}

	private static void ValidateUnplaced(ProfileSaveData _profile, GameDataCatalog _catalog, List<UnresolvedProfileReference> _results)
	{
		if (_profile.unplacedItems == null)
			return;

		for (int i = 0; i < _profile.unplacedItems.Count; i++)
			ValidateItem(_profile.unplacedItems[i], _catalog, "unplaced", "profile", $"unplacedItems[{i}]", _results);
	}

	private static void ValidateLoadout(
		LoadoutData _loadout,
		string _ownerType,
		string _ownerId,
		GameDataCatalog _catalog,
		List<UnresolvedProfileReference> _results)
	{
		if (_loadout == null)
			return;

		ValidateItem(_loadout.mainHand, _catalog, _ownerType, _ownerId, "mainHand", _results);
		ValidateItem(_loadout.head, _catalog, _ownerType, _ownerId, "head", _results);
		ValidateItem(_loadout.back, _catalog, _ownerType, _ownerId, "back", _results);
		if (_loadout.bagItems == null)
			return;

		for (int i = 0; i < _loadout.bagItems.Count; i++)
			ValidateItem(_loadout.bagItems[i], _catalog, _ownerType, _ownerId, $"bagItems[{i}]", _results);
	}

	private static void ValidateTemplateItem(
		ProfileTemplateItemData _item,
		GameDataCatalog _catalog,
		string _ownerId,
		string _field,
		List<UnresolvedProfileReference> _results)
	{
		if (_item == null || string.IsNullOrWhiteSpace(_item.definitionId))
			return;

		if (!ItemExists(_catalog, _item.definitionId))
			AddReference(_results, "template", _ownerId, _field, _item.definitionId);
		ValidateState(_item.state, _catalog, "template", _ownerId, _field, _results);
	}

	private static void ValidateItem(
		ItemInstanceData _item,
		GameDataCatalog _catalog,
		string _ownerType,
		string _ownerId,
		string _field,
		List<UnresolvedProfileReference> _results)
	{
		if (_item == null || string.IsNullOrWhiteSpace(_item.definitionId))
			return;

		if (!ItemExists(_catalog, _item.definitionId))
			AddReference(_results, _ownerType, _ownerId, _field, _item.definitionId);
		ValidateState(_item.state, _catalog, _ownerType, _ownerId, _field, _results);
	}

	private static void ValidateState(
		ItemStateData _state,
		GameDataCatalog _catalog,
		string _ownerType,
		string _ownerId,
		string _field,
		List<UnresolvedProfileReference> _results)
	{
		if (_state == null || _state.weapon == null)
			return;

		WeaponStateData weapon = _state.weapon;
		if (weapon.attachmentItemDefinitionIds != null)
		{
			for (int i = 0; i < weapon.attachmentItemDefinitionIds.Length; i++)
				ValidateNestedItemId(weapon.attachmentItemDefinitionIds[i], _catalog, _ownerType, _ownerId, _field + ".attachments", _results);
		}

		ValidateMagazineItemId(weapon.primaryMagazine, _catalog, _ownerType, _ownerId, _field + ".primaryMagazine", _results);
		ValidateMagazineItemId(weapon.secondaryMagazine, _catalog, _ownerType, _ownerId, _field + ".secondaryMagazine", _results);
	}

	private static void ValidateMagazineItemId(
		MagazineStateData _magazine,
		GameDataCatalog _catalog,
		string _ownerType,
		string _ownerId,
		string _field,
		List<UnresolvedProfileReference> _results)
	{
		if (_magazine == null)
			return;
		ValidateNestedItemId(_magazine.itemDefinitionId, _catalog, _ownerType, _ownerId, _field, _results);
	}

	private static void ValidateNestedItemId(
		string _definitionId,
		GameDataCatalog _catalog,
		string _ownerType,
		string _ownerId,
		string _field,
		List<UnresolvedProfileReference> _results)
	{
		if (string.IsNullOrWhiteSpace(_definitionId))
			return;
		if (!ItemExists(_catalog, _definitionId))
			AddReference(_results, _ownerType, _ownerId, _field, _definitionId);
	}

	private static bool ItemExists(GameDataCatalog _catalog, string _definitionId)
	{
		return _catalog != null && _catalog.TryGetItem(_definitionId, out ItemDefinition item) && item != null;
	}

	private static void AddReference(
		List<UnresolvedProfileReference> _results,
		string _ownerType,
		string _ownerId,
		string _field,
		string _definitionId)
	{
		_results.Add(new UnresolvedProfileReference
		{
			ownerType = _ownerType,
			ownerId = _ownerId,
			field = _field,
			definitionId = _definitionId
		});
	}
	#endregion
}
