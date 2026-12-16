using System;

public static class ProfileItemIdentity
{
	#region Public Methods
	public static string NewItemInstanceId()
	{
		return Guid.NewGuid().ToString("N");
	}

	public static void EnsureSlot(ref InventorySlotRuntimeData _slot)
	{
		if (_slot.IsEmpty)
			return;

		if (string.IsNullOrWhiteSpace(_slot.ItemInstanceId))
			_slot.ItemInstanceId = NewItemInstanceId();

		_slot.InstanceState?.WeaponState?.EnsureItemInstanceIds(NewItemInstanceId);
	}
	#endregion
}
