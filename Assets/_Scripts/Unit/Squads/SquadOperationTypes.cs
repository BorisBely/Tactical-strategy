using System;
using System.Collections.Generic;

public enum SquadEditingContext
{
	Editor,
	Battle
}

public enum SquadOperationKind
{
	Invalid,
	CreateSquad,
	MoveUnits,
	SwapUnits,
	MoveUnitsToNewSubgroup,
	MoveSubgroup,
	MergeSquads,
	DisbandSquad,
	RemoveUnits,
	AddSubgroup,
	ReorderSubgroup,
	AssignVehicle,
	UnassignVehicle,
	SetDeployment,
	SetIdentity,
	AddUnitsToMission,
	RemoveUnitsFromMission,
	AddVehicleToMission,
	RemoveVehicleFromMission,
	AttachTransport,
	DetachTransport,
	AssignSeat,
	ClearSeat,
	SetSubgroupIdentity
}

public enum SquadOperationStatus
{
	Success,
	NoOp,
	Rejected
}

public enum SquadChangeKind
{
	None,
	Created,
	UnitsMoved,
	SubgroupMoved,
	SquadsMerged,
	SquadDisbanded,
	UnitsRemoved,
	SubgroupAdded,
	SubgroupReordered,
	VehicleAssignmentChanged,
	DeploymentChanged,
	IdentityChanged,
	MissionRosterChanged,
	TransportChanged,
	VehicleSeatChanged,
	SubgroupIdChanged,
	Casualties,
	Undo,
	Redo
}

public enum SquadUnitEditability
{
	Editable,
	InVehicle,
	Unavailable
}

public interface ISquadUnitEditabilityProvider
{
	SquadUnitEditability GetEditability(UnitId _unitId);
}

public readonly struct SquadChangedEvent
{
	private readonly SquadId[] m_AffectedSquads;

	public SquadChangedEvent(SquadChangeKind _kind, SquadId[] _affectedSquads, bool _fromHistory)
	{
		Kind = _kind;
		FromHistory = _fromHistory;
		m_AffectedSquads = _affectedSquads ?? Array.Empty<SquadId>();
	}

	public SquadChangeKind Kind { get; }
	public bool FromHistory { get; }
	public IReadOnlyList<SquadId> AffectedSquads => m_AffectedSquads;
}

public sealed class SquadOperationResult
{
	public SquadOperationStatus Status { get; internal set; } = SquadOperationStatus.Rejected;
	public SquadValidationResult Validation { get; internal set; } = new SquadValidationResult();
	public IReadOnlyList<SquadId> AffectedSquads { get; internal set; } = Array.Empty<SquadId>();

	public bool IsSuccess => Status == SquadOperationStatus.Success;
	public bool IsNoOp => Status == SquadOperationStatus.NoOp;
}

public sealed class SquadOperationPreview
{
	public bool CanApply { get; internal set; }
	public SquadOperationStatus Status { get; internal set; } = SquadOperationStatus.Rejected;
	public SquadValidationResult Validation { get; internal set; } = new SquadValidationResult();
	public IReadOnlyList<SquadCardProjection> Cards { get; internal set; } = Array.Empty<SquadCardProjection>();
	public IReadOnlyList<UnitId> NormalizedUnits { get; internal set; } = Array.Empty<UnitId>();
	public IReadOnlyList<SquadId> AffectedSquads { get; internal set; } = Array.Empty<SquadId>();
	public IReadOnlyList<UnitId> MissionUnitIds { get; internal set; } = Array.Empty<UnitId>();
	public IReadOnlyList<VehicleId> MissionVehicleIds { get; internal set; } = Array.Empty<VehicleId>();
}

public sealed class SquadOperationRequest
{
	private SquadOperationRequest(SquadOperationKind _kind)
	{
		Kind = _kind;
		InsertIndex = -1;
	}

	public SquadOperationKind Kind { get; }
	public List<UnitId> Units { get; } = new List<UnitId>();
	public SquadId SquadId { get; private set; }
	public SquadId SourceSquadId { get; private set; }
	public SubgroupId SubgroupId { get; private set; }
	public int InsertIndex { get; private set; }
	public int DisplayNumber { get; private set; }
	public string DisplayName { get; private set; }
	public bool ReleaseSourceVehicle { get; private set; }
	public VehicleId VehicleId { get; private set; }
	public VehicleSeatId SeatId { get; private set; }
	public DeploymentMode Deployment { get; private set; }

	public static SquadOperationRequest CreateSquad(
		IReadOnlyList<UnitId> _units,
		int _displayNumber = 0,
		VehicleId _vehicleId = default)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.CreateSquad);
		request.DisplayNumber = _displayNumber;
		request.VehicleId = _vehicleId;
		AppendUnits(request.Units, _units);
		return request;
	}

	public static SquadOperationRequest MoveUnits(
		IReadOnlyList<UnitId> _units,
		SquadId _targetSquadId,
		SubgroupId _targetSubgroupId = default,
		int _insertIndex = -1)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.MoveUnits);
		request.SquadId = _targetSquadId;
		request.SubgroupId = _targetSubgroupId;
		request.InsertIndex = _insertIndex;
		AppendUnits(request.Units, _units);
		return request;
	}

	public static SquadOperationRequest SwapUnits(UnitId _unitA, UnitId _unitB)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.SwapUnits);
		request.Units.Add(_unitA);
		request.Units.Add(_unitB);
		return request;
	}

	public static SquadOperationRequest MoveUnitsToNewSubgroup(
		IReadOnlyList<UnitId> _units,
		SquadId _targetSquadId,
		int _insertIndex = -1)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.MoveUnitsToNewSubgroup);
		request.SquadId = _targetSquadId;
		request.InsertIndex = _insertIndex;
		AppendUnits(request.Units, _units);
		return request;
	}

	public static SquadOperationRequest MoveSubgroup(
		SubgroupId _subgroupId,
		SquadId _targetSquadId,
		int _insertIndex = -1)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.MoveSubgroup);
		request.SubgroupId = _subgroupId;
		request.SquadId = _targetSquadId;
		request.InsertIndex = _insertIndex;
		return request;
	}

	public static SquadOperationRequest MergeSquads(
		SquadId _sourceSquadId,
		SquadId _targetSquadId,
		bool _releaseSourceVehicle = false)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.MergeSquads);
		request.SourceSquadId = _sourceSquadId;
		request.SquadId = _targetSquadId;
		request.ReleaseSourceVehicle = _releaseSourceVehicle;
		return request;
	}

	public static SquadOperationRequest DisbandSquad(SquadId _squadId)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.DisbandSquad);
		request.SquadId = _squadId;
		return request;
	}

	public static SquadOperationRequest RemoveUnits(IReadOnlyList<UnitId> _units)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.RemoveUnits);
		AppendUnits(request.Units, _units);
		return request;
	}

	public static SquadOperationRequest ReorderSubgroup(
		SquadId _squadId,
		SubgroupId _subgroupId,
		int _targetIndex)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.ReorderSubgroup);
		request.SquadId = _squadId;
		request.SubgroupId = _subgroupId;
		request.InsertIndex = _targetIndex;
		return request;
	}

	public static SquadOperationRequest AddSubgroup(SquadId _squadId, int _insertIndex = -1)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.AddSubgroup);
		request.SquadId = _squadId;
		request.InsertIndex = _insertIndex;
		return request;
	}

	public static SquadOperationRequest AssignVehicle(SquadId _squadId, VehicleId _vehicleId)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.AssignVehicle);
		request.SquadId = _squadId;
		request.VehicleId = _vehicleId;
		return request;
	}

	public static SquadOperationRequest UnassignVehicle(SquadId _squadId)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.UnassignVehicle);
		request.SquadId = _squadId;
		return request;
	}

	public static SquadOperationRequest SetDeployment(SquadId _squadId, DeploymentMode _mode)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.SetDeployment);
		request.SquadId = _squadId;
		request.Deployment = _mode;
		return request;
	}

	public static SquadOperationRequest SetIdentity(
		SquadId _squadId,
		int _displayNumber,
		string _displayName)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.SetIdentity);
		request.SquadId = _squadId;
		request.DisplayNumber = _displayNumber;
		request.DisplayName = _displayName;
		return request;
	}

	public static SquadOperationRequest AddUnitsToMission(IReadOnlyList<UnitId> _units)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.AddUnitsToMission);
		AppendUnits(request.Units, _units);
		return request;
	}

	public static SquadOperationRequest RemoveUnitsFromMission(IReadOnlyList<UnitId> _units)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.RemoveUnitsFromMission);
		AppendUnits(request.Units, _units);
		return request;
	}

	public static SquadOperationRequest AddVehicleToMission(VehicleId _vehicleId)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.AddVehicleToMission);
		request.VehicleId = _vehicleId;
		return request;
	}

	public static SquadOperationRequest RemoveVehicleFromMission(VehicleId _vehicleId)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.RemoveVehicleFromMission);
		request.VehicleId = _vehicleId;
		return request;
	}

	public static SquadOperationRequest AttachTransport(SquadId _hostSquadId, SquadId _guestSquadId)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.AttachTransport);
		request.SquadId = _hostSquadId;
		request.SourceSquadId = _guestSquadId;
		return request;
	}

	public static SquadOperationRequest DetachTransport(SquadId _guestSquadId)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.DetachTransport);
		request.SquadId = _guestSquadId;
		return request;
	}

	public static SquadOperationRequest AssignSeat(
		VehicleId _vehicleId,
		VehicleSeatId _seatId,
		UnitId _unitId)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.AssignSeat);
		request.VehicleId = _vehicleId;
		request.SeatId = _seatId;
		request.Units.Add(_unitId);
		return request;
	}

	public static SquadOperationRequest ClearSeat(VehicleId _vehicleId, VehicleSeatId _seatId)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.ClearSeat);
		request.VehicleId = _vehicleId;
		request.SeatId = _seatId;
		return request;
	}

	public static SquadOperationRequest SetSubgroupIdentity(
		SquadId _squadId,
		SubgroupId _subgroupId,
		string _displayName)
	{
		SquadOperationRequest request = new SquadOperationRequest(SquadOperationKind.SetSubgroupIdentity);
		request.SquadId = _squadId;
		request.SubgroupId = _subgroupId;
		request.DisplayName = _displayName;
		return request;
	}

	private static void AppendUnits(List<UnitId> _target, IReadOnlyList<UnitId> _units)
	{
		if (_units == null)
			return;

		for (int i = 0; i < _units.Count; i++)
			_target.Add(_units[i]);
	}
}
