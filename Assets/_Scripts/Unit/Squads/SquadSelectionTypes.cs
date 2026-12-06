using System;
using System.Collections.Generic;

public enum SquadSelectionMode
{
	Replace,
	Add,
	Toggle
}

public enum SquadSelectionState
{
	None,
	Partial,
	Full,
	Unavailable
}

public interface ISquadSelectionAdapter
{
	IReadOnlyList<UnitId> GetSelectedUnitIds();
	void SetSelectedUnitIds(IReadOnlyList<UnitId> _unitIds);
	event Action SelectionChanged;
}

public interface ISquadUnitAvailabilityProvider
{
	bool IsAvailable(UnitId _unitId);
}

public interface ISquadOrderRecipientProvider
{
	void CopyOrderRecipients(List<RtsUnitMember> _buffer);
}

public interface ISquadVehicleSelectionAdapter
{
	bool TrySelectVehicle(VehicleId _vehicleId);
}
