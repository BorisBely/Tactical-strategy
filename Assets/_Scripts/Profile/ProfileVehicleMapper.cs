using System.Collections.Generic;
using UnityEngine;

public sealed class ProfileVehicleMapper
{
	#region Private Fields
	private readonly GameDataCatalog m_Catalog;
	private readonly ProfileItemStateSerializer m_Items;
	private readonly List<string> m_Warnings;
	#endregion

	#region Public Properties
	public IReadOnlyList<string> Warnings => m_Warnings;
	#endregion

	#region Public Methods
	public ProfileVehicleMapper(GameDataCatalog _catalog)
	{
		m_Catalog = _catalog;
		m_Warnings = new List<string>();
		m_Items = new ProfileItemStateSerializer(_catalog, m_Warnings);
	}

	public VehicleProfileData Capture(GameObject _vehicleRoot)
	{
		if (_vehicleRoot == null)
			return null;

		m_Warnings.Clear();

		var data = new VehicleProfileData();
		CampVehicleIdentity identity = CampVehicleIdentity.GetOrCreate(_vehicleRoot);
		data.vehicleId = identity.EnsureVehicleId();
		data.archetypeId = identity.ArchetypeId;

		VehicleInventory inventory = _vehicleRoot.GetComponentInChildren<VehicleInventory>(true);
		if (inventory != null)
		{
			inventory.EnsureItemInstanceIds();
			data.inventory.mainHand = m_Items.CaptureSlot(inventory.TurretWeapon);
			data.inventory.head = m_Items.CaptureSlot(inventory.FrontalShield);
			data.inventory.back = m_Items.CaptureSlot(inventory.SurroundShield);

			IReadOnlyList<InventorySlotRuntimeData> bag = inventory.BagItems;
			for (int i = 0; i < bag.Count; i++)
				data.inventory.bagItems.Add(m_Items.CaptureSlot(bag[i]));
		}

		VehicleHealth health = _vehicleRoot.GetComponentInChildren<VehicleHealth>(true);
		if (health != null)
		{
			data.condition.currentHealth = health.CurrentHealth;
			data.condition.maxHealth = health.MaxHealth;
			data.condition.isDestroyed = health.IsDestroyed;
		}

		return data;
	}

	public bool TryRestore(VehicleProfileData _data, GameObject _vehicleRoot)
	{
		if (_data == null || _vehicleRoot == null)
			return false;

		m_Warnings.Clear();

		CampVehicleIdentity identity = CampVehicleIdentity.GetOrCreate(_vehicleRoot);
		identity.SetVehicleId(_data.vehicleId);
		identity.SetArchetypeId(_data.archetypeId);

		VehicleInventory inventory = _vehicleRoot.GetComponentInChildren<VehicleInventory>(true);
		if (inventory != null)
		{
			InventorySlotRuntimeData turret = RestoreSlot(_data.inventory?.mainHand, "turret");
			InventorySlotRuntimeData frontal = RestoreSlot(_data.inventory?.head, "frontalShield");
			InventorySlotRuntimeData surround = RestoreSlot(_data.inventory?.back, "surroundShield");

			var bag = new List<InventorySlotRuntimeData>();
			if (_data.inventory?.bagItems != null)
			{
				for (int i = 0; i < _data.inventory.bagItems.Count; i++)
				{
					ItemInstanceData item = _data.inventory.bagItems[i];
					if (item == null || string.IsNullOrWhiteSpace(item.definitionId))
						continue;

					if (m_Items.TryRestoreSlot(item, out InventorySlotRuntimeData slot, true))
						bag.Add(slot);
				}
			}

			inventory.RestoreFromLoadout(turret, frontal, surround, bag);
			inventory.EnsureItemInstanceIds();
		}
		else
		{
			AddWarning("Vehicle has no VehicleInventory.");
		}

		VehicleHealth health = _vehicleRoot.GetComponentInChildren<VehicleHealth>(true);
		if (health != null && _data.condition != null)
			health.RestoreState(_data.condition.currentHealth, _data.condition.maxHealth, _data.condition.isDestroyed);

		return true;
	}
	#endregion

	#region Private Methods
	private InventorySlotRuntimeData RestoreSlot(ItemInstanceData _data, string _slotName)
	{
		if (_data == null || string.IsNullOrWhiteSpace(_data.definitionId))
			return default;

		if (m_Items.TryRestoreSlot(_data, out InventorySlotRuntimeData slot, true))
			return slot;

		AddWarning($"Failed to restore vehicle {_slotName} item '{_data.definitionId}'.");
		return default;
	}

	private void AddWarning(string _message)
	{
		if (!m_Warnings.Contains(_message))
			m_Warnings.Add(_message);
	}
	#endregion
}
