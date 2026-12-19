using System.Collections.Generic;
using UnityEngine;

public static class CampSquadLayoutSolver
{
	public const int PadCount = 9;
	public const int UnitSlotsPerPad = 9;
	public const float SlotSpacing = 0.9f;
	public const float PadSpacing = 10f;
	public const float PadWidth = 9f;
	public const float PadDepth = 10f;
	public const float PadCenterZ = -55f;
	public const float UnitRowForwardOffset = 2f;
	public const float VehicleBackOffset = 2f;
	public const float VehicleYawOffsetDegrees = 36f;
	public const int MaxParkingSlots = 6;
	public const int ParkingColumns = 2;
	public const int ParkingRowsPerColumn = 3;
	public const float ParkingColumnOffset = 10f;
	public const float ParkingRowSpacing = 9f;
	public const float ParkingStartX = 19f;
	public const float ParkingStartZ = -27f;

	public static Vector3 PadFront => Vector3.forward;

	public static int PadIndexForSquadNumber(int _displayNumber)
	{
		int index = _displayNumber > 0 ? _displayNumber - 1 : 0;
		return Mathf.Clamp(index, 0, PadCount - 1);
	}

	public static Vector3 ResolvePadCenter(int _padIndex)
	{
		int clamped = Mathf.Clamp(_padIndex, 0, PadCount - 1);
		float x = (clamped - (PadCount - 1) * 0.5f) * PadSpacing;
		return new Vector3(x, 0f, PadCenterZ);
	}

	public static Vector3 ResolveUnitRowCenter(int _padIndex)
	{
		return ResolvePadCenter(_padIndex) + PadFront * UnitRowForwardOffset;
	}

	public static Quaternion ResolveUnitFacingRotation()
	{
		return Quaternion.identity;
	}

	public static float ResolveUnitArrivalYaw()
	{
		return 0f;
	}

	public static Vector3 ResolveUnitSlotPosition(int _padIndex, int _slotIndex, int _unitCount)
	{
		int count = Mathf.Clamp(_unitCount, 1, UnitSlotsPerPad);
		int slot = Mathf.Clamp(_slotIndex, 0, count - 1);
		float offset = (slot - (count - 1) * 0.5f) * SlotSpacing;
		return ResolveUnitRowCenter(_padIndex) + Vector3.right * offset;
	}

	public static Vector3 ResolveVehicleSlotPosition(int _padIndex)
	{
		return ResolvePadCenter(_padIndex) - PadFront * VehicleBackOffset;
	}

	public static Quaternion ResolveVehicleSlotRotation(int _padIndex)
	{
		return Quaternion.Euler(0f, VehicleYawOffsetDegrees, 0f);
	}

	public static int ResolveParkingIndex(int _vehicleRosterIndex)
	{
		return Mathf.Clamp(_vehicleRosterIndex, 0, MaxParkingSlots - 1);
	}

	public static Vector3 ResolveParkingPosition(int _parkingIndex)
	{
		int clamped = ResolveParkingIndex(_parkingIndex);
		int column = clamped / ParkingRowsPerColumn;
		int row = clamped % ParkingRowsPerColumn;
		float x = ParkingStartX + column * ParkingColumnOffset;
		float z = ParkingStartZ + row * ParkingRowSpacing;
		return new Vector3(x, 0f, z);
	}

	public static Quaternion ResolveParkingRotation(int _parkingIndex)
	{
		return Quaternion.Euler(0f, -90f, 0f);
	}

	public static void FlattenSquadUnits(SquadDefinition _squad, List<UnitId> _out)
	{
		if (_out == null)
			return;

		_out.Clear();
		if (_squad == null)
			return;

		for (int i = 0; i < _squad.Subgroups.Count; i++)
		{
			SubgroupDefinition subgroup = _squad.Subgroups[i];
			if (subgroup == null)
				continue;

			for (int j = 0; j < subgroup.UnitIds.Count; j++)
				_out.Add(subgroup.UnitIds[j]);
		}
	}
}
