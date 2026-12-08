using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// View of the authoritative squad vehicle seat state for Mission Prep.
/// Writes go through SquadCommandService so validation and undo stay in one place.
/// </summary>
public sealed class MissionPrepVehicleAssignmentStore
{
	private static readonly List<VehicleSeatPlacement> s_Placements = new List<VehicleSeatPlacement>(8);

	public event Action Changed;

	private static SquadRepository Repository => SquadSystem.Instance != null
		? SquadSystem.Instance.Repository
		: null;

	public void ClearAll()
	{
		SquadRepository repository = Repository;
		if (repository == null)
			return;

		repository.VehicleSeats.Clear();
		Changed?.Invoke();
	}

	public bool Assign(VehicleController _vehicle, VehicleSeatId _seatId, GameObject _unitRoot)
	{
		if (_vehicle == null || _unitRoot == null)
			return false;

		VehicleId vehicleId = VehiclePersistentId.EnsureFor(_vehicle.gameObject);
		UnitId unitId = UnitPersistentId.EnsureFor(_unitRoot);
		if (vehicleId.IsEmpty || unitId.IsEmpty)
			return false;

		SquadSystem system = SquadSystem.Instance;
		if (system != null)
		{
			SquadOperationResult result = system.Commands.Execute(
				SquadOperationRequest.AssignSeat(vehicleId, _seatId, unitId));
			if (!result.IsSuccess && !result.IsNoOp)
				return false;
		}
		else
		{
			SquadRepository repository = Repository;
			if (repository == null)
				return false;
			repository.VehicleSeats.Assign(vehicleId, _seatId, unitId);
		}

		Changed?.Invoke();
		return true;
	}

	public void ClearSeat(VehicleController _vehicle, VehicleSeatId _seatId)
	{
		if (_vehicle == null)
			return;

		VehicleId vehicleId = VehiclePersistentId.EnsureFor(_vehicle.gameObject);
		if (vehicleId.IsEmpty)
			return;

		SquadSystem system = SquadSystem.Instance;
		if (system != null)
		{
			system.Commands.Execute(SquadOperationRequest.ClearSeat(vehicleId, _seatId));
		}
		else
		{
			Repository?.VehicleSeats.ClearSeat(vehicleId, _seatId);
		}

		Changed?.Invoke();
	}

	public void ClearUnitFromAll(GameObject _unitRoot, bool _raise = true)
	{
		if (_unitRoot == null)
			return;

		UnitId unitId = UnitPersistentId.EnsureFor(_unitRoot);
		if (unitId.IsEmpty)
			return;

		SquadRepository repository = Repository;
		if (repository == null)
			return;

		if (!repository.VehicleSeats.TryGetUnitSeat(unitId, out VehicleSeatPlacement placement))
			return;

		SquadSystem system = SquadSystem.Instance;
		if (system != null)
		{
			system.Commands.Execute(SquadOperationRequest.ClearSeat(placement.VehicleId, placement.SeatId));
		}
		else
		{
			repository.VehicleSeats.ClearUnit(unitId);
		}

		if (_raise)
			Changed?.Invoke();
	}

	public void Prune(Func<VehicleController, GameObject, bool> _isValid)
	{
		if (_isValid == null)
			return;

		SquadRepository repository = Repository;
		if (repository == null)
			return;

		s_Placements.Clear();
		foreach (KeyValuePair<UnitId, VehicleSeatPlacement> pair in repository.VehicleSeats.CapturePlacements())
			s_Placements.Add(pair.Value);

		bool changed = false;
		for (int i = 0; i < s_Placements.Count; i++)
		{
			VehicleSeatPlacement placement = s_Placements[i];
			if (!UnitPersistentId.TryResolve(placement.UnitId, out GameObject unitRoot)
			    || unitRoot == null)
			{
				repository.VehicleSeats.ClearSeat(placement.VehicleId, placement.SeatId);
				changed = true;
				continue;
			}

			VehicleController vehicle = FindVehicle(placement.VehicleId);
			if (_isValid(vehicle, unitRoot))
				continue;

			repository.VehicleSeats.ClearSeat(placement.VehicleId, placement.SeatId);
			changed = true;
		}

		if (changed)
			Changed?.Invoke();
	}

	public bool TryGetAssignedUnit(
		VehicleController _vehicle,
		VehicleSeatId _seatId,
		out GameObject _unitRoot)
	{
		_unitRoot = null;
		if (_vehicle == null)
			return false;

		SquadRepository repository = Repository;
		if (repository == null)
			return false;

		VehicleId vehicleId = VehiclePersistentId.EnsureFor(_vehicle.gameObject);
		if (!repository.VehicleSeats.TryGetSeatUnit(vehicleId, _seatId, out UnitId unitId))
			return false;

		return UnitPersistentId.TryResolve(unitId, out _unitRoot) && _unitRoot != null;
	}

	public bool TryGetUnitAssignment(
		GameObject _unitRoot,
		out VehicleController _vehicle,
		out VehicleSeatId _seatId)
	{
		_vehicle = null;
		_seatId = default;
		if (_unitRoot == null)
			return false;

		SquadRepository repository = Repository;
		if (repository == null)
			return false;

		UnitId unitId = UnitPersistentId.EnsureFor(_unitRoot);
		if (!repository.VehicleSeats.TryGetUnitSeat(unitId, out VehicleSeatPlacement placement))
			return false;

		_seatId = placement.SeatId;
		_vehicle = FindVehicle(placement.VehicleId);
		return _vehicle != null;
	}

	private static VehicleController FindVehicle(VehicleId _vehicleId)
	{
		IReadOnlyList<VehicleController> instances = VehicleController.Instances;
		for (int i = 0; i < instances.Count; i++)
		{
			VehicleController vehicle = instances[i];
			if (vehicle != null
			    && VehiclePersistentId.EnsureFor(vehicle.gameObject) == _vehicleId)
			{
				return vehicle;
			}
		}

		return null;
	}
}
