using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CampInventoryEditService : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private GameProfileService m_ProfileService;
	[SerializeField] private GameDataCatalog m_Catalog;
	[SerializeField] private CampProfileCaptureService m_CaptureService;
	#endregion

	#region Public Methods
	public void Configure(
		GameProfileService _profileService,
		GameDataCatalog _catalog,
		CampProfileCaptureService _captureService = null)
	{
		m_ProfileService = _profileService;
		m_Catalog = _catalog;
		m_CaptureService = _captureService;
	}

	public bool TryEquipBagItem(GameObject _unit, int _bagIndex, out string _message)
	{
		return TryEquipBagItemInternal(_unit, _bagIndex, EquipmentSlotType.None, true, out _message);
	}

	public bool TryEquipBagItemToSlot(GameObject _unit, int _bagIndex, EquipmentSlotType _slot, out string _message)
	{
		return TryEquipBagItemInternal(_unit, _bagIndex, _slot, false, out _message);
	}

	public bool TryUnequipSlotToBag(GameObject _unit, EquipmentSlotType _slot, out string _message)
	{
		if (!TryGetContext(_unit, out CharacterInventory inventory, out ProfileSaveData profile, out _message))
			return false;
		if (!IsValidSlot(_slot))
		{
			_message = "Неизвестный слот экипировки.";
			return false;
		}

		bool changed = false;
		int movedToUnplaced = 0;
		inventory.BeginBatchInventoryChanges();
		try
		{
			switch (_slot)
			{
				case EquipmentSlotType.MainHand:
					changed = inventory.TryUnequipMainHandToBag();
					break;
				case EquipmentSlotType.Head:
					changed = inventory.TryUnequipHeadToBag();
					break;
				case EquipmentSlotType.Back:
					changed = inventory.TryUnequipBackToBag(false);
					break;
			}

			if (changed)
				movedToUnplaced = MoveExcessBagToUnplaced(inventory, profile);
		}
		finally
		{
			inventory.EndBatchInventoryChanges();
		}

		if (!changed)
		{
			_message = "Слот пуст.";
			return false;
		}

		RefreshEquipmentDependents(_unit);
		MarkDirty();
		_message = movedToUnplaced > 0
			? $"Предмет снят в сумку; {movedToUnplaced} предмет(ов) перемещено в арсенал из-за лимита веса."
			: "Предмет снят в сумку.";
		return true;
	}

	public bool TryMoveBagItemToUnplaced(GameObject _unit, int _bagIndex, out string _message)
	{
		if (!TryGetContext(_unit, out CharacterInventory inventory, out ProfileSaveData profile, out _message))
			return false;
		if (_bagIndex < 0 || _bagIndex >= inventory.BagCount)
		{
			_message = "Предмет в сумке не найден.";
			return false;
		}

		InventorySlotRuntimeData candidate = inventory.BagItems[_bagIndex];
		if (candidate.IsEmpty)
		{
			_message = "Ячейка сумки пуста.";
			return false;
		}

		ProfileItemIdentity.EnsureSlot(ref candidate);
		var serializer = new ProfileItemStateSerializer(ResolveCatalog());
		ItemInstanceData data = serializer.CaptureSlot(candidate);
		if (!IsValidUnplacedData(data))
		{
			_message = "Не удалось сохранить состояние предмета для арсенала.";
			return false;
		}

		if (FindUnplacedIndex(profile, data.itemInstanceId) >= 0)
		{
			_message = "Предмет уже находится в арсенале.";
			return false;
		}

		if (!inventory.TryRemoveBagAt(_bagIndex, out _))
		{
			_message = "Не удалось убрать предмет из сумки.";
			return false;
		}

		EnsureUnplacedList(profile).Add(data);
		MarkDirty();
		_message = "Предмет перемещён в арсенал.";
		return true;
	}

	public bool TryMoveEquipmentToUnplaced(GameObject _unit, EquipmentSlotType _slot, out string _message)
	{
		if (!TryGetContext(_unit, out CharacterInventory inventory, out ProfileSaveData profile, out _message))
			return false;
		if (!IsValidSlot(_slot))
		{
			_message = "Неизвестный слот экипировки.";
			return false;
		}

		InventorySlotRuntimeData candidate = GetEquipmentSlot(inventory, _slot);
		if (candidate.IsEmpty)
		{
			_message = "Слот пуст.";
			return false;
		}

		ProfileItemIdentity.EnsureSlot(ref candidate);
		var serializer = new ProfileItemStateSerializer(ResolveCatalog());
		ItemInstanceData data = serializer.CaptureSlot(candidate);
		if (!IsValidUnplacedData(data))
		{
			_message = "Не удалось сохранить состояние предмета для арсенала.";
			return false;
		}

		if (FindUnplacedIndex(profile, data.itemInstanceId) >= 0)
		{
			_message = "Предмет уже находится в арсенале.";
			return false;
		}

		bool removed = false;
		int movedToUnplaced = 0;
		inventory.BeginBatchInventoryChanges();
		try
		{
			switch (_slot)
			{
				case EquipmentSlotType.MainHand:
					removed = inventory.TryRemoveMainHandEquipment(out _);
					break;
				case EquipmentSlotType.Head:
					removed = inventory.TryRemoveHeadEquipment(out _);
					break;
				case EquipmentSlotType.Back:
					removed = inventory.TryRemoveBackEquipment(out _);
					break;
			}

			if (removed)
				movedToUnplaced = MoveExcessBagToUnplaced(inventory, profile);
		}
		finally
		{
			inventory.EndBatchInventoryChanges();
		}

		if (!removed)
		{
			_message = "Не удалось снять предмет из слота.";
			return false;
		}

		EnsureUnplacedList(profile).Add(data);
		RefreshEquipmentDependents(_unit);
		MarkDirty();
		_message = movedToUnplaced > 0
			? $"Предмет перемещён в арсенал; ещё {movedToUnplaced} предмет(ов) перемещено из-за лимита веса."
			: "Предмет перемещён в арсенал.";
		return true;
	}

	public bool TryReturnUnplacedToBag(GameObject _unit, string _itemInstanceId, out string _message)
	{
		if (!TryGetContext(_unit, out CharacterInventory inventory, out ProfileSaveData profile, out _message))
			return false;

		int index = FindUnplacedIndex(profile, _itemInstanceId);
		if (index < 0)
		{
			_message = "Предмет не найден в арсенале.";
			return false;
		}

		if (!TryRestoreUnplacedSlot(profile.unplacedItems[index], out InventorySlotRuntimeData slot, out _message))
			return false;

		if (!inventory.TryAdd(slot))
		{
			_message = "Не удалось вернуть предмет в сумку: превышен лимит веса.";
			return false;
		}

		profile.unplacedItems.RemoveAt(index);
		MarkDirty();
		_message = "Предмет возвращён в сумку.";
		return true;
	}

	public bool TryReturnUnplacedToSlot(GameObject _unit, string _itemInstanceId, EquipmentSlotType _slot, out string _message)
	{
		if (!TryGetContext(_unit, out CharacterInventory inventory, out ProfileSaveData profile, out _message))
			return false;
		if (!IsValidSlot(_slot))
		{
			_message = "Неизвестный слот экипировки.";
			return false;
		}

		int index = FindUnplacedIndex(profile, _itemInstanceId);
		if (index < 0)
		{
			_message = "Предмет не найден в арсенале.";
			return false;
		}

		if (!TryRestoreUnplacedSlot(profile.unplacedItems[index], out InventorySlotRuntimeData slot, out _message))
			return false;
		if (slot.Definition == null || slot.Definition.EquipmentSlot != _slot)
		{
			_message = "Предмет не подходит для выбранного слота.";
			return false;
		}

		bool equipped = false;
		int movedToUnplaced = 0;
		inventory.BeginBatchInventoryChanges();
		try
		{
			switch (_slot)
			{
				case EquipmentSlotType.MainHand:
					UnitEquipment equipment = _unit.GetComponentInChildren<UnitEquipment>(true);
					if (equipment == null)
					{
						_message = "У юнита нет компонента основного оружия.";
						return false;
					}
					equipped = inventory.TryEquipExternalItemToMainHand(slot, equipment);
					break;
				case EquipmentSlotType.Head:
					UnitHeadEquipment head = _unit.GetComponentInChildren<UnitHeadEquipment>(true);
					if (head == null)
					{
						_message = "У юнита нет компонента шлема.";
						return false;
					}
					equipped = inventory.TryEquipExternalItemToHead(
						slot,
						head,
						_unit.GetComponentInChildren<UnitIndividualTraits>(true),
						_unit.GetComponentInChildren<UnitCharacterAppearance>(true));
					break;
				case EquipmentSlotType.Back:
					UnitBackEquipment back = _unit.GetComponentInChildren<UnitBackEquipment>(true);
					if (back == null)
					{
						_message = "У юнита нет компонента рюкзака.";
						return false;
					}
					equipped = inventory.TryEquipExternalItemToBack(slot, back, false);
					break;
			}

			if (equipped)
				movedToUnplaced = MoveExcessBagToUnplaced(inventory, profile);
		}
		finally
		{
			inventory.EndBatchInventoryChanges();
		}

		if (!equipped)
		{
			_message = "Не удалось экипировать предмет из арсенала.";
			return false;
		}

		profile.unplacedItems.RemoveAt(index);
		RefreshEquipmentDependents(_unit);
		MarkDirty();
		_message = movedToUnplaced > 0
			? $"Предмет экипирован из арсенала; {movedToUnplaced} предмет(ов) перемещено в арсенал из-за лимита веса."
			: "Предмет экипирован из арсенала.";
		return true;
	}

	public bool TryTransferBagItemToUnit(GameObject _fromUnit, GameObject _toUnit, int _bagIndex, out string _message)
	{
		if (!TryGetContext(_fromUnit, out CharacterInventory fromInventory, out ProfileSaveData profile, out _message))
			return false;
		if (!TryGetTargetInventory(_fromUnit, _toUnit, out CharacterInventory toInventory, out _message))
			return false;
		if (_bagIndex < 0 || _bagIndex >= fromInventory.BagCount)
		{
			_message = "Предмет в сумке не найден.";
			return false;
		}

		InventorySlotRuntimeData slot = fromInventory.BagItems[_bagIndex];
		if (slot.IsEmpty)
		{
			_message = "Ячейка сумки пуста.";
			return false;
		}

		ProfileItemIdentity.EnsureSlot(ref slot);
		float weight = slot.Definition != null ? slot.Definition.WeightKg : 0f;
		if (toInventory.CargoWeightKg + weight > toInventory.MaxBagWeightKg)
		{
			_message = "У целевого юнита недостаточно свободного веса.";
			return false;
		}

		bool moved = false;
		fromInventory.BeginBatchInventoryChanges();
		toInventory.BeginBatchInventoryChanges();
		try
		{
			if (!toInventory.TryAdd(slot))
			{
				_message = "Целевой юнит не может принять предмет.";
				return false;
			}

			if (!fromInventory.TryRemoveBagAt(_bagIndex, out _))
			{
				toInventory.TryRemoveBagAt(toInventory.BagCount - 1, out _);
				_message = "Не удалось убрать предмет из сумки отправителя.";
				return false;
			}

			moved = true;
		}
		finally
		{
			toInventory.EndBatchInventoryChanges();
			fromInventory.EndBatchInventoryChanges();
		}

		if (!moved)
			return false;

		MarkDirty();
		_message = $"Предмет передан юниту «{GetUnitDisplayName(_toUnit)}».";
		return true;
	}

	public bool TryTransferEquipmentToUnit(GameObject _fromUnit, GameObject _toUnit, EquipmentSlotType _slot, out string _message)
	{
		if (!TryGetContext(_fromUnit, out CharacterInventory fromInventory, out ProfileSaveData profile, out _message))
			return false;
		if (!TryGetTargetInventory(_fromUnit, _toUnit, out CharacterInventory toInventory, out _message))
			return false;
		if (!IsValidSlot(_slot))
		{
			_message = "Неизвестный слот экипировки.";
			return false;
		}

		InventorySlotRuntimeData slot = GetEquipmentSlot(fromInventory, _slot);
		if (slot.IsEmpty)
		{
			_message = "Слот пуст.";
			return false;
		}

		ProfileItemIdentity.EnsureSlot(ref slot);
		float weight = slot.Definition != null ? slot.Definition.WeightKg : 0f;
		if (toInventory.CargoWeightKg + weight > toInventory.MaxBagWeightKg)
		{
			_message = "У целевого юнита недостаточно свободного веса.";
			return false;
		}

		bool moved = false;
		int movedToUnplaced = 0;
		fromInventory.BeginBatchInventoryChanges();
		toInventory.BeginBatchInventoryChanges();
		try
		{
			if (!toInventory.TryAdd(slot))
			{
				_message = "Целевой юнит не может принять предмет.";
				return false;
			}

			bool removed = false;
			switch (_slot)
			{
				case EquipmentSlotType.MainHand:
					removed = fromInventory.TryRemoveMainHandEquipment(out _);
					break;
				case EquipmentSlotType.Head:
					removed = fromInventory.TryRemoveHeadEquipment(out _);
					break;
				case EquipmentSlotType.Back:
					removed = fromInventory.TryRemoveBackEquipment(out _);
					break;
			}

			if (!removed)
			{
				toInventory.TryRemoveBagAt(toInventory.BagCount - 1, out _);
				_message = "Не удалось снять предмет со слота отправителя.";
				return false;
			}

			movedToUnplaced = MoveExcessBagToUnplaced(fromInventory, profile);
			moved = true;
		}
		finally
		{
			toInventory.EndBatchInventoryChanges();
			fromInventory.EndBatchInventoryChanges();
		}

		if (!moved)
			return false;

		RefreshEquipmentDependents(_fromUnit);
		MarkDirty();
		_message = movedToUnplaced > 0
			? $"Предмет передан юниту «{GetUnitDisplayName(_toUnit)}»; {movedToUnplaced} предмет(ов) перемещено в арсенал отправителя из-за лимита веса."
			: $"Предмет передан юниту «{GetUnitDisplayName(_toUnit)}».";
		return true;
	}

	public bool TryEquipVehicleBagItem(
		GameObject _vehicle,
		int _bagIndex,
		EquipmentSlotType _requestedSlot,
		bool _useDefaultSlot,
		out string _message)
	{
		if (!TryGetVehicleContext(_vehicle, out VehicleInventory inventory, out ProfileSaveData profile, out _message))
			return false;
		if (_bagIndex < 0 || _bagIndex >= inventory.BagCount)
		{
			_message = "Предмет в багаже техники не найден.";
			return false;
		}

		InventorySlotRuntimeData picked = inventory.BagItems[_bagIndex];
		if (picked.Definition == null)
		{
			_message = "У предмета нет определения.";
			return false;
		}

		VehicleEquipmentSlotId slotId;
		if (_useDefaultSlot)
		{
			if (!TryResolveVehicleSlotForItem(picked.Definition, out slotId))
			{
				_message = "Этот предмет нельзя установить на технику.";
				return false;
			}
		}
		else if (!TryMapVehicleSlot(_requestedSlot, out slotId))
		{
			_message = "Неизвестный слот техники.";
			return false;
		}

		if (!inventory.CanAcceptInSlot(slotId, picked))
		{
			_message = "Предмет не подходит для выбранного слота техники.";
			return false;
		}

		bool changed = false;
		int movedToUnplaced = 0;
		inventory.BeginInventoryChangeBatch();
		try
		{
			changed = inventory.TryEquipFromBag(_bagIndex, slotId);
			if (changed)
				movedToUnplaced = MoveExcessVehicleBagToUnplaced(inventory, profile);
		}
		finally
		{
			inventory.EndInventoryChangeBatch();
		}

		if (!changed)
		{
			_message = "Не удалось установить предмет на технику.";
			return false;
		}

		MarkDirty();
		_message = movedToUnplaced > 0
			? $"Предмет установлен на технику; {movedToUnplaced} предмет(ов) перемещено в арсенал из-за лимита веса."
			: "Предмет установлен на технику.";
		return true;
	}

	public bool TryUnequipVehicleSlotToBag(GameObject _vehicle, EquipmentSlotType _slot, out string _message)
	{
		if (!TryGetVehicleContext(_vehicle, out VehicleInventory inventory, out ProfileSaveData profile, out _message))
			return false;
		if (!TryMapVehicleSlot(_slot, out VehicleEquipmentSlotId slotId))
		{
			_message = "Неизвестный слот техники.";
			return false;
		}
		if (inventory.GetEquipmentSlot(slotId).IsEmpty)
		{
			_message = "Слот техники пуст.";
			return false;
		}

		bool changed = false;
		int movedToUnplaced = 0;
		inventory.BeginInventoryChangeBatch();
		try
		{
			changed = inventory.TryUnequipToBag(slotId);
			if (changed)
				movedToUnplaced = MoveExcessVehicleBagToUnplaced(inventory, profile);
		}
		finally
		{
			inventory.EndInventoryChangeBatch();
		}

		if (!changed)
		{
			_message = "Не удалось снять предмет со слота техники.";
			return false;
		}

		MarkDirty();
		_message = movedToUnplaced > 0
			? $"Предмет снят в багаж техники; {movedToUnplaced} предмет(ов) перемещено в арсенал из-за лимита веса."
			: "Предмет снят в багаж техники.";
		return true;
	}

	public bool TryMoveVehicleBagItemToUnplaced(GameObject _vehicle, int _bagIndex, out string _message)
	{
		if (!TryGetVehicleContext(_vehicle, out VehicleInventory inventory, out ProfileSaveData profile, out _message))
			return false;
		if (_bagIndex < 0 || _bagIndex >= inventory.BagCount)
		{
			_message = "Предмет в багаже техники не найден.";
			return false;
		}

		InventorySlotRuntimeData candidate = inventory.BagItems[_bagIndex];
		if (candidate.IsEmpty)
		{
			_message = "Ячейка багажа пуста.";
			return false;
		}

		ProfileItemIdentity.EnsureSlot(ref candidate);
		var serializer = new ProfileItemStateSerializer(ResolveCatalog());
		ItemInstanceData data = serializer.CaptureSlot(candidate);
		if (!IsValidUnplacedData(data))
		{
			_message = "Не удалось сохранить состояние предмета для арсенала.";
			return false;
		}
		if (FindUnplacedIndex(profile, data.itemInstanceId) >= 0)
		{
			_message = "Предмет уже находится в арсенале.";
			return false;
		}
		if (!inventory.TryRemoveBagAt(_bagIndex, out _))
		{
			_message = "Не удалось убрать предмет из багажа техники.";
			return false;
		}

		EnsureUnplacedList(profile).Add(data);
		MarkDirty();
		_message = "Предмет перемещён в арсенал.";
		return true;
	}

	public bool TryMoveVehicleEquipmentToUnplaced(GameObject _vehicle, EquipmentSlotType _slot, out string _message)
	{
		if (!TryGetVehicleContext(_vehicle, out VehicleInventory inventory, out ProfileSaveData profile, out _message))
			return false;
		if (!TryMapVehicleSlot(_slot, out VehicleEquipmentSlotId slotId))
		{
			_message = "Неизвестный слот техники.";
			return false;
		}

		InventorySlotRuntimeData candidate = inventory.GetEquipmentSlot(slotId);
		if (candidate.IsEmpty)
		{
			_message = "Слот техники пуст.";
			return false;
		}

		ProfileItemIdentity.EnsureSlot(ref candidate);
		var serializer = new ProfileItemStateSerializer(ResolveCatalog());
		ItemInstanceData data = serializer.CaptureSlot(candidate);
		if (!IsValidUnplacedData(data))
		{
			_message = "Не удалось сохранить состояние предмета для арсенала.";
			return false;
		}
		if (FindUnplacedIndex(profile, data.itemInstanceId) >= 0)
		{
			_message = "Предмет уже находится в арсенале.";
			return false;
		}

		bool removed = false;
		int movedToUnplaced = 0;
		inventory.BeginInventoryChangeBatch();
		try
		{
			removed = inventory.TryRemoveEquipment(slotId, out _);
			if (removed)
				movedToUnplaced = MoveExcessVehicleBagToUnplaced(inventory, profile);
		}
		finally
		{
			inventory.EndInventoryChangeBatch();
		}

		if (!removed)
		{
			_message = "Не удалось снять предмет со слота техники.";
			return false;
		}

		EnsureUnplacedList(profile).Add(data);
		MarkDirty();
		_message = movedToUnplaced > 0
			? $"Предмет перемещён в арсенал; ещё {movedToUnplaced} предмет(ов) перемещено из-за лимита веса."
			: "Предмет перемещён в арсенал.";
		return true;
	}

	public bool TryReturnUnplacedToVehicleBag(GameObject _vehicle, string _itemInstanceId, out string _message)
	{
		if (!TryGetVehicleContext(_vehicle, out VehicleInventory inventory, out ProfileSaveData profile, out _message))
			return false;

		int index = FindUnplacedIndex(profile, _itemInstanceId);
		if (index < 0)
		{
			_message = "Предмет не найден в арсенале.";
			return false;
		}
		if (!TryRestoreUnplacedSlot(profile.unplacedItems[index], out InventorySlotRuntimeData slot, out _message))
			return false;
		if (!inventory.TryAdd(slot))
		{
			_message = "Не удалось вернуть предмет в багаж техники: превышен лимит веса.";
			return false;
		}

		profile.unplacedItems.RemoveAt(index);
		MarkDirty();
		_message = "Предмет возвращён в багаж техники.";
		return true;
	}

	public bool TryReturnUnplacedToVehicleSlot(
		GameObject _vehicle,
		string _itemInstanceId,
		EquipmentSlotType _slot,
		out string _message)
	{
		if (!TryGetVehicleContext(_vehicle, out VehicleInventory inventory, out ProfileSaveData profile, out _message))
			return false;
		if (!TryMapVehicleSlot(_slot, out VehicleEquipmentSlotId slotId))
		{
			_message = "Неизвестный слот техники.";
			return false;
		}

		int index = FindUnplacedIndex(profile, _itemInstanceId);
		if (index < 0)
		{
			_message = "Предмет не найден в арсенале.";
			return false;
		}
		if (!TryRestoreUnplacedSlot(profile.unplacedItems[index], out InventorySlotRuntimeData slot, out _message))
			return false;
		if (!inventory.CanAcceptInSlot(slotId, slot))
		{
			_message = "Предмет не подходит для выбранного слота техники.";
			return false;
		}

		bool equipped = false;
		int movedToUnplaced = 0;
		inventory.BeginInventoryChangeBatch();
		try
		{
			equipped = inventory.TryEquipExternal(slot, slotId);
			if (equipped)
				movedToUnplaced = MoveExcessVehicleBagToUnplaced(inventory, profile);
		}
		finally
		{
			inventory.EndInventoryChangeBatch();
		}

		if (!equipped)
		{
			_message = "Не удалось установить предмет из арсенала на технику.";
			return false;
		}

		profile.unplacedItems.RemoveAt(index);
		MarkDirty();
		_message = movedToUnplaced > 0
			? $"Предмет установлен из арсенала; {movedToUnplaced} предмет(ов) перемещено в арсенал из-за лимита веса."
			: "Предмет установлен из арсенала на технику.";
		return true;
	}
	#endregion

	#region Private Methods
	private bool TryEquipBagItemInternal(
		GameObject _unit,
		int _bagIndex,
		EquipmentSlotType _requestedSlot,
		bool _useDefaultSlot,
		out string _message)
	{
		if (!TryGetContext(_unit, out CharacterInventory inventory, out ProfileSaveData profile, out _message))
			return false;
		if (_bagIndex < 0 || _bagIndex >= inventory.BagCount)
		{
			_message = "Предмет в сумке не найден.";
			return false;
		}

		InventorySlotRuntimeData picked = inventory.BagItems[_bagIndex];
		if (picked.Definition == null)
		{
			_message = "У предмета нет определения.";
			return false;
		}

		EquipmentSlotType targetSlot = _useDefaultSlot ? picked.Definition.EquipmentSlot : _requestedSlot;
		if (!IsValidSlot(targetSlot))
		{
			_message = "Этот предмет нельзя экипировать.";
			return false;
		}
		if (picked.Definition.EquipmentSlot != targetSlot)
		{
			_message = "Предмет не подходит для выбранного слота.";
			return false;
		}

		bool changed = false;
		int movedToUnplaced = 0;
		inventory.BeginBatchInventoryChanges();
		try
		{
			switch (targetSlot)
			{
				case EquipmentSlotType.MainHand:
					UnitEquipment equipment = _unit.GetComponentInChildren<UnitEquipment>(true);
					if (equipment == null)
					{
						_message = "У юнита нет компонента основного оружия.";
						return false;
					}
					changed = inventory.TryMoveBagItemToMainHand(_bagIndex, equipment);
					break;
				case EquipmentSlotType.Head:
					UnitHeadEquipment head = _unit.GetComponentInChildren<UnitHeadEquipment>(true);
					if (head == null)
					{
						_message = "У юнита нет компонента шлема.";
						return false;
					}
					changed = inventory.TryMoveBagItemToHead(
						_bagIndex,
						head,
						_unit.GetComponentInChildren<UnitIndividualTraits>(true),
						_unit.GetComponentInChildren<UnitCharacterAppearance>(true));
					break;
				case EquipmentSlotType.Back:
					UnitBackEquipment back = _unit.GetComponentInChildren<UnitBackEquipment>(true);
					if (back == null)
					{
						_message = "У юнита нет компонента рюкзака.";
						return false;
					}
					changed = inventory.TryMoveBagItemToBack(_bagIndex, back, false);
					break;
			}

			if (changed)
				movedToUnplaced = MoveExcessBagToUnplaced(inventory, profile);
		}
		finally
		{
			inventory.EndBatchInventoryChanges();
		}

		if (!changed)
		{
			_message = "Не удалось экипировать предмет.";
			return false;
		}

		RefreshEquipmentDependents(_unit);
		MarkDirty();
		_message = movedToUnplaced > 0
			? $"Предмет экипирован; {movedToUnplaced} предмет(ов) перемещено в арсенал из-за лимита веса."
			: "Предмет экипирован.";
		return true;
	}

	private int MoveExcessBagToUnplaced(CharacterInventory _inventory, ProfileSaveData _profile)
	{
		if (_inventory == null || _profile == null)
			return 0;

		int moved = 0;
		var serializer = new ProfileItemStateSerializer(ResolveCatalog());
		if (_inventory.CargoWeightKg <= _inventory.MaxBagWeightKg)
			return 0;

		_inventory.EnsureItemInstanceIds();
		while (_inventory.CargoWeightKg > _inventory.MaxBagWeightKg && _inventory.BagCount > 0)
		{
			InventorySlotRuntimeData candidate = _inventory.BagItems[0];
			ProfileItemIdentity.EnsureSlot(ref candidate);
			ItemInstanceData data = serializer.CaptureSlot(candidate);
			if (!IsValidUnplacedData(data) || FindUnplacedIndex(_profile, data.itemInstanceId) >= 0)
				break;

			if (!_inventory.TryRemoveBagAt(0, out _))
				break;

			EnsureUnplacedList(_profile).Add(data);
			moved++;
		}

		return moved;
	}

	private bool TryRestoreUnplacedSlot(
		ItemInstanceData _data,
		out InventorySlotRuntimeData _slot,
		out string _message)
	{
		_slot = default;
		var serializer = new ProfileItemStateSerializer(ResolveCatalog());
		if (!serializer.TryRestoreSlot(_data, out _slot))
		{
			_message = "Не удалось восстановить предмет из арсенала: отсутствует определение в каталоге.";
			return false;
		}

		ProfileItemIdentity.EnsureSlot(ref _slot);
		_message = null;
		return true;
	}

	private bool TryGetContext(
		GameObject _unit,
		out CharacterInventory _inventory,
		out ProfileSaveData _profile,
		out string _message)
	{
		_inventory = null;
		_profile = null;
		ResolveReferences();
		if (_unit == null)
		{
			_message = "Юнит не выбран.";
			return false;
		}

		_inventory = _unit.GetComponentInChildren<CharacterInventory>(true);
		if (_inventory == null)
		{
			_message = "У юнита нет CharacterInventory.";
			return false;
		}

		if (m_ProfileService == null || m_ProfileService.ActiveProfile == null)
		{
			_message = "Профиль не загружен.";
			return false;
		}

		_profile = m_ProfileService.ActiveProfile;
		EnsureUnplacedList(_profile);
		_inventory.EnsureItemInstanceIds();
		_message = null;
		return true;
	}

	private static InventorySlotRuntimeData GetEquipmentSlot(CharacterInventory _inventory, EquipmentSlotType _slot)
	{
		switch (_slot)
		{
			case EquipmentSlotType.MainHand:
				return _inventory.MainHandEquipment;
			case EquipmentSlotType.Head:
				return _inventory.HeadEquipment;
			case EquipmentSlotType.Back:
				return _inventory.BackEquipment;
			default:
				return default;
		}
	}

	private static bool IsValidSlot(EquipmentSlotType _slot)
	{
		return _slot == EquipmentSlotType.MainHand ||
		       _slot == EquipmentSlotType.Head ||
		       _slot == EquipmentSlotType.Back;
	}

	private static bool IsValidUnplacedData(ItemInstanceData _data)
	{
		return _data != null &&
		       !string.IsNullOrWhiteSpace(_data.definitionId) &&
		       !string.IsNullOrWhiteSpace(_data.itemInstanceId);
	}

	private static List<ItemInstanceData> EnsureUnplacedList(ProfileSaveData _profile)
	{
		if (_profile.unplacedItems == null)
			_profile.unplacedItems = new List<ItemInstanceData>();
		return _profile.unplacedItems;
	}

	private static int FindUnplacedIndex(ProfileSaveData _profile, string _itemInstanceId)
	{
		if (_profile == null || _profile.unplacedItems == null || string.IsNullOrWhiteSpace(_itemInstanceId))
			return -1;

		for (int i = 0; i < _profile.unplacedItems.Count; i++)
		{
			ItemInstanceData item = _profile.unplacedItems[i];
			if (item != null && string.Equals(item.itemInstanceId, _itemInstanceId, System.StringComparison.Ordinal))
				return i;
		}

		return -1;
	}

	private static void RefreshEquipmentDependents(GameObject _unit)
	{
		if (_unit == null)
			return;

		UnitWeaponRuntime weaponRuntime = _unit.GetComponentInChildren<UnitWeaponRuntime>(true);
		if (weaponRuntime != null)
			weaponRuntime.RefreshFromEquipment();

		UnitBackWeaponHolsterVisuals holster = _unit.GetComponentInChildren<UnitBackWeaponHolsterVisuals>(true);
		if (holster != null)
			holster.Refresh();
	}

	private bool TryGetTargetInventory(
		GameObject _fromUnit,
		GameObject _toUnit,
		out CharacterInventory _toInventory,
		out string _message)
	{
		_toInventory = null;
		if (_toUnit == null)
		{
			_message = "Целевой юнит не выбран.";
			return false;
		}
		if (_toUnit == _fromUnit)
		{
			_message = "Нельзя передать предмет тому же юниту.";
			return false;
		}

		_toInventory = _toUnit.GetComponentInChildren<CharacterInventory>(true);
		if (_toInventory == null)
		{
			_message = "У целевого юнита нет CharacterInventory.";
			return false;
		}

		_toInventory.EnsureItemInstanceIds();
		_message = null;
		return true;
	}

	private bool TryGetVehicleContext(
		GameObject _vehicle,
		out VehicleInventory _inventory,
		out ProfileSaveData _profile,
		out string _message)
	{
		_inventory = null;
		_profile = null;
		ResolveReferences();
		if (_vehicle == null)
		{
			_message = "Машина не выбрана.";
			return false;
		}

		_inventory = _vehicle.GetComponentInChildren<VehicleInventory>(true);
		if (_inventory == null)
		{
			_message = "У машины нет VehicleInventory.";
			return false;
		}

		if (m_ProfileService == null || m_ProfileService.ActiveProfile == null)
		{
			_message = "Профиль не загружен.";
			return false;
		}

		_profile = m_ProfileService.ActiveProfile;
		EnsureUnplacedList(_profile);
		_inventory.SetExchangeModificationAllowed(true);
		_inventory.EnsureItemInstanceIds();
		_message = null;
		return true;
	}

	private int MoveExcessVehicleBagToUnplaced(VehicleInventory _inventory, ProfileSaveData _profile)
	{
		if (_inventory == null || _profile == null)
			return 0;
		if (_inventory.CargoWeightKg <= _inventory.MaxCargoWeightKg)
			return 0;

		int moved = 0;
		var serializer = new ProfileItemStateSerializer(ResolveCatalog());
		_inventory.EnsureItemInstanceIds();
		while (_inventory.CargoWeightKg > _inventory.MaxCargoWeightKg && _inventory.BagCount > 0)
		{
			InventorySlotRuntimeData candidate = _inventory.BagItems[0];
			ProfileItemIdentity.EnsureSlot(ref candidate);
			ItemInstanceData data = serializer.CaptureSlot(candidate);
			if (!IsValidUnplacedData(data) || FindUnplacedIndex(_profile, data.itemInstanceId) >= 0)
				break;
			if (!_inventory.TryRemoveBagAt(0, out _))
				break;

			EnsureUnplacedList(_profile).Add(data);
			moved++;
		}

		return moved;
	}

	private static bool TryMapVehicleSlot(EquipmentSlotType _slot, out VehicleEquipmentSlotId _slotId)
	{
		switch (_slot)
		{
			case EquipmentSlotType.MainHand:
				_slotId = VehicleEquipmentSlotId.TurretWeapon;
				return true;
			case EquipmentSlotType.Head:
				_slotId = VehicleEquipmentSlotId.FrontalShield;
				return true;
			case EquipmentSlotType.Back:
				_slotId = VehicleEquipmentSlotId.SurroundShield;
				return true;
			default:
				_slotId = default;
				return false;
		}
	}

	private static bool TryResolveVehicleSlotForItem(ItemDefinition _definition, out VehicleEquipmentSlotId _slotId)
	{
		_slotId = default;
		if (_definition == null)
			return false;
		if (_definition.IsTurretWeapon)
		{
			_slotId = VehicleEquipmentSlotId.TurretWeapon;
			return true;
		}
		if (_definition.IsTurretFrontalShield)
		{
			_slotId = VehicleEquipmentSlotId.FrontalShield;
			return true;
		}
		if (_definition.IsTurretSurroundShield)
		{
			_slotId = VehicleEquipmentSlotId.SurroundShield;
			return true;
		}

		return false;
	}

	private static string GetUnitDisplayName(GameObject _unit)
	{
		if (_unit == null)
			return string.Empty;

		UnitRosterDisplayState roster = _unit.GetComponentInChildren<UnitRosterDisplayState>(true);
		return roster != null && !string.IsNullOrWhiteSpace(roster.DisplayName)
			? roster.DisplayName
			: _unit.name;
	}

	private GameDataCatalog ResolveCatalog()
	{
		if (m_Catalog == null && m_ProfileService != null)
			m_Catalog = m_ProfileService.Catalog;
		return m_Catalog;
	}

	private void MarkDirty()
	{
		if (m_CaptureService != null)
			m_CaptureService.MarkDirty();
	}

	private void ResolveReferences()
	{
		if (m_ProfileService == null)
			m_ProfileService = GameProfileService.Instance;
		if (m_ProfileService == null)
			m_ProfileService = FindAnyObjectByType<GameProfileService>(FindObjectsInactive.Include);
		if (m_Catalog == null && m_ProfileService != null)
			m_Catalog = m_ProfileService.Catalog;
		if (m_CaptureService == null)
			m_CaptureService = FindAnyObjectByType<CampProfileCaptureService>(FindObjectsInactive.Include);
	}
	#endregion
}
