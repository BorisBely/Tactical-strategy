using System.Collections.Generic;

public enum SquadValidationSeverity
{
	Warning,
	Error
}

public enum SquadValidationCode
{
	EmptyDraft,
	EmptySubgroup,
	DuplicateDisplayNumber,
	SubgroupLimitExceeded,
	SquadUnitLimitExceeded,
	SquadLimitExceeded,
	UnitInMultiplePlaces,
	VehicleAssignedToMultipleSquads,
	DeploymentRequiresVehicle,
	MissingDeploymentPoint,
	NotEnoughVehicleSeats,
	EmbarkedCapacityExceeded,
	InvalidRequest,
	UnitIsInVehicle,
	UnitUnavailable,
	TargetSquadMissing,
	TargetSubgroupMissing,
	SourceSquadMissing,
	SubgroupUnitCapacityExceeded,
	BattleSquadCreationDisabled,
	BattleReorganizationDisabled,
	VehicleReassignmentBlocked,
	UndoUnavailable,
	RedoUnavailable,
	MissionInvariantViolation,
	VehicleAssignedToSquad,
	UnitNotInSquad,
	VehicleNotAssignedToSquad,
	TransportHostMissing,
	TransportGuestMissing,
	TransportHostHasNoVehicle,
	TransportGuestHasVehicle,
	TransportGuestAlreadyTransported,
	TransportHostAlreadyHasPassenger,
	TransportCycle,
	TransportCapacityExceeded,
	TransportSeatOccupied,
	TransportSeatUnitNotInTransport,
	TransportHostDisbandBlocked,
	TransportGuestDisbandBlocked,
	VehicleSeatInvalid
}

public readonly struct SquadValidationIssue
{
	public SquadValidationIssue(
		SquadValidationSeverity _severity,
		SquadValidationCode _code,
		SquadId _squadId = default,
		SubgroupId _subgroupId = default,
		UnitId _unitId = default,
		VehicleId _vehicleId = default,
		int _actualValue = 0,
		int _limitValue = 0)
	{
		Severity = _severity;
		Code = _code;
		SquadId = _squadId;
		SubgroupId = _subgroupId;
		UnitId = _unitId;
		VehicleId = _vehicleId;
		ActualValue = _actualValue;
		LimitValue = _limitValue;
	}

	public SquadValidationSeverity Severity { get; }
	public SquadValidationCode Code { get; }
	public SquadId SquadId { get; }
	public SubgroupId SubgroupId { get; }
	public UnitId UnitId { get; }
	public VehicleId VehicleId { get; }
	public int ActualValue { get; }
	public int LimitValue { get; }
}

public sealed class SquadValidationResult
{
	private readonly List<SquadValidationIssue> m_Issues = new List<SquadValidationIssue>(8);

	public IReadOnlyList<SquadValidationIssue> Issues => m_Issues;
	public int IssueCount => m_Issues.Count;

	public bool HasErrors
	{
		get
		{
			for (int i = 0; i < m_Issues.Count; i++)
			{
				if (m_Issues[i].Severity == SquadValidationSeverity.Error)
					return true;
			}

			return false;
		}
	}

	public bool HasWarnings
	{
		get
		{
			for (int i = 0; i < m_Issues.Count; i++)
			{
				if (m_Issues[i].Severity == SquadValidationSeverity.Warning)
					return true;
			}

			return false;
		}
	}

	public bool HasCode(SquadValidationCode _code)
	{
		for (int i = 0; i < m_Issues.Count; i++)
		{
			if (m_Issues[i].Code == _code)
				return true;
		}

		return false;
	}

	internal void Add(SquadValidationIssue _issue)
	{
		m_Issues.Add(_issue);
	}
}

public interface IVehicleCapacityProvider
{
	bool TryGetCapacity(VehicleId _vehicleId, out int _capacity);
}

public interface IVehicleBoardingSeatProvider
{
	bool TryGetBoardingSeats(VehicleId _vehicleId, List<VehicleSeatId> _seats);
}

public sealed class SquadValidationService
{
	private readonly SquadRulesConfig m_Rules;
	private readonly IVehicleCapacityProvider m_CapacityProvider;

	public SquadValidationService(SquadRulesConfig _rules, IVehicleCapacityProvider _capacityProvider = null)
	{
		m_Rules = _rules != null ? _rules : SquadRulesConfig.Default;
		m_CapacityProvider = _capacityProvider;
	}

	public bool TryGetVehicleCapacity(VehicleId _vehicleId, out int _capacity)
	{
		_capacity = 0;
		return m_CapacityProvider != null && m_CapacityProvider.TryGetCapacity(_vehicleId, out _capacity);
	}

	public bool TryGetBoardingSeats(VehicleId _vehicleId, List<VehicleSeatId> _seats)
	{
		if (m_CapacityProvider is IVehicleBoardingSeatProvider provider)
			return provider.TryGetBoardingSeats(_vehicleId, _seats);

		return false;
	}

	public SquadValidationResult Validate(SquadRepository _repository)
	{
		SquadValidationResult result = new SquadValidationResult();
		if (_repository == null)
			return result;

		if (m_Rules.MaxSquads > 0 && _repository.Count > m_Rules.MaxSquads)
		{
			result.Add(new SquadValidationIssue(
				SquadValidationSeverity.Error,
				SquadValidationCode.SquadLimitExceeded,
				_actualValue: _repository.Count,
				_limitValue: m_Rules.MaxSquads));
		}

		Dictionary<int, SquadId> displayNumbers = new Dictionary<int, SquadId>();
		Dictionary<UnitId, SquadId> unitOwners = new Dictionary<UnitId, SquadId>();
		Dictionary<VehicleId, SquadId> vehicleOwners = new Dictionary<VehicleId, SquadId>();

		for (int i = 0; i < _repository.Order.Count; i++)
		{
			SquadDefinition squad = _repository.GetSquad(_repository.Order[i]);
			if (squad == null)
				continue;

			ValidateSquad(_repository, squad, result, displayNumbers, unitOwners, vehicleOwners);
		}

		ValidateTransports(_repository, result);

		return result;
	}

	private void ValidateSquad(
		SquadRepository _repository,
		SquadDefinition _squad,
		SquadValidationResult _result,
		Dictionary<int, SquadId> _displayNumbers,
		Dictionary<UnitId, SquadId> _unitOwners,
		Dictionary<VehicleId, SquadId> _vehicleOwners)
	{
		if (_squad.DisplayNumber > 0)
		{
			if (_displayNumbers.ContainsKey(_squad.DisplayNumber))
			{
				_result.Add(new SquadValidationIssue(
					SquadValidationSeverity.Error,
					SquadValidationCode.DuplicateDisplayNumber,
					_squad.Id,
					_actualValue: _squad.DisplayNumber));
			}
			else
			{
				_displayNumbers.Add(_squad.DisplayNumber, _squad.Id);
			}
		}

		if (_squad.SubgroupCount > m_Rules.MaxSubgroupsPerSquad)
		{
			_result.Add(new SquadValidationIssue(
				SquadValidationSeverity.Error,
				SquadValidationCode.SubgroupLimitExceeded,
				_squad.Id,
				_actualValue: _squad.SubgroupCount,
				_limitValue: m_Rules.MaxSubgroupsPerSquad));
		}

		if (_squad.UnitCount > m_Rules.MaxUnitsPerSquad)
		{
			_result.Add(new SquadValidationIssue(
				SquadValidationSeverity.Error,
				SquadValidationCode.SquadUnitLimitExceeded,
				_squad.Id,
				_actualValue: _squad.UnitCount,
				_limitValue: m_Rules.MaxUnitsPerSquad));
		}

		if (_squad.Lifecycle == SquadLifecycleState.Draft && _squad.UnitCount == 0)
		{
			_result.Add(new SquadValidationIssue(
				SquadValidationSeverity.Warning,
				SquadValidationCode.EmptyDraft,
				_squad.Id));
		}

		if ((_squad.Deployment == DeploymentMode.Embarked || _squad.Deployment == DeploymentMode.NearVehicle)
		    && !_squad.AssignedVehicle.HasValue
		    && !HasTransportVehicle(_repository, _squad))
		{
			_result.Add(new SquadValidationIssue(
				SquadValidationSeverity.Error,
				SquadValidationCode.DeploymentRequiresVehicle,
				_squad.Id));
		}

		if (_squad.Deployment == DeploymentMode.DeploymentPoint && !_squad.DeploymentPoint.HasValue)
		{
			_result.Add(new SquadValidationIssue(
				SquadValidationSeverity.Warning,
				SquadValidationCode.MissingDeploymentPoint,
				_squad.Id));
		}

		for (int i = 0; i < _squad.Subgroups.Count; i++)
		{
			SubgroupDefinition subgroup = _squad.Subgroups[i];
			if (subgroup.UnitCount == 0)
			{
				_result.Add(new SquadValidationIssue(
					SquadValidationSeverity.Warning,
					SquadValidationCode.EmptySubgroup,
					_squad.Id,
					subgroup.Id));
			}

			if (subgroup.UnitCount > m_Rules.MaxUnitsPerSubgroup)
			{
				_result.Add(new SquadValidationIssue(
					SquadValidationSeverity.Error,
					SquadValidationCode.SubgroupLimitExceeded,
					_squad.Id,
					subgroup.Id,
					_actualValue: subgroup.UnitCount,
					_limitValue: m_Rules.MaxUnitsPerSubgroup));
			}

			for (int j = 0; j < subgroup.UnitIds.Count; j++)
			{
				UnitId unitId = subgroup.UnitIds[j];
				if (_unitOwners.ContainsKey(unitId))
				{
					_result.Add(new SquadValidationIssue(
						SquadValidationSeverity.Error,
						SquadValidationCode.UnitInMultiplePlaces,
						_squad.Id,
						subgroup.Id,
						unitId));
				}
				else
				{
					_unitOwners.Add(unitId, _squad.Id);
				}
			}
		}

		if (_squad.AssignedVehicle.HasValue)
		{
			VehicleId vehicleId = _squad.AssignedVehicle.Value;
			if (_vehicleOwners.ContainsKey(vehicleId))
			{
				_result.Add(new SquadValidationIssue(
					SquadValidationSeverity.Error,
					SquadValidationCode.VehicleAssignedToMultipleSquads,
					_squad.Id,
					_vehicleId: vehicleId));
			}
			else
			{
				_vehicleOwners.Add(vehicleId, _squad.Id);
			}

			ValidateCapacity(_squad, vehicleId, _result);
		}
	}

	private void ValidateCapacity(SquadDefinition _squad, VehicleId _vehicleId, SquadValidationResult _result)
	{
		if (m_Rules.VehicleCapacityPolicy == VehicleCapacityPolicy.Ignore)
			return;

		if (m_CapacityProvider == null || !m_CapacityProvider.TryGetCapacity(_vehicleId, out int capacity))
			return;

		if (capacity >= _squad.UnitCount)
			return;

		bool isEmbarked = _squad.Deployment == DeploymentMode.Embarked;
		bool isStrict = m_Rules.VehicleCapacityPolicy == VehicleCapacityPolicy.Strict;
		SquadValidationSeverity severity = isEmbarked || isStrict
			? SquadValidationSeverity.Error
			: SquadValidationSeverity.Warning;

		SquadValidationCode code = isEmbarked
			? SquadValidationCode.EmbarkedCapacityExceeded
			: SquadValidationCode.NotEnoughVehicleSeats;

		_result.Add(new SquadValidationIssue(
			severity,
			code,
			_squad.Id,
			_vehicleId: _vehicleId,
			_actualValue: _squad.UnitCount,
			_limitValue: capacity));
	}

	private static bool HasTransportVehicle(SquadRepository _repository, SquadDefinition _squad)
	{
		return _repository != null
		       && _repository.TryGetTransportHost(_squad.Id, out SquadId hostId)
		       && _repository.TryGetSquad(hostId, out SquadDefinition host)
		       && host != null
		       && host.AssignedVehicle.HasValue;
	}

	private void ValidateTransports(SquadRepository _repository, SquadValidationResult _result)
	{
		for (int i = 0; i < _repository.Order.Count; i++)
		{
			SquadDefinition host = _repository.GetSquad(_repository.Order[i]);
			if (host == null || !host.AssignedVehicle.HasValue)
				continue;

			SquadDefinition passenger = null;
			if (_repository.TryGetPassengerSquad(host.Id, out SquadId passengerId))
			{
				passenger = _repository.GetSquad(passengerId);
				if (passenger == null)
				{
					_result.Add(new SquadValidationIssue(
						SquadValidationSeverity.Error,
						SquadValidationCode.TransportGuestMissing,
						host.Id));
					continue;
				}

				if (passenger.AssignedVehicle.HasValue)
				{
					_result.Add(new SquadValidationIssue(
						SquadValidationSeverity.Error,
						SquadValidationCode.TransportGuestHasVehicle,
						passenger.Id,
						_vehicleId: passenger.AssignedVehicle.Value));
				}

				if (!_repository.TryGetTransportHost(passengerId, out SquadId reverseHost)
				    || reverseHost != host.Id)
				{
					_result.Add(new SquadValidationIssue(
						SquadValidationSeverity.Error,
						SquadValidationCode.TransportCycle,
						host.Id));
				}
			}

			VehicleId vehicleId = host.AssignedVehicle.Value;
			int combinedCount = host.UnitCount + (passenger != null ? passenger.UnitCount : 0);
			if (passenger == null && _repository.VehicleSeats.CountVehicle(vehicleId) == 0)
				continue;

			if (m_CapacityProvider == null
			    || !m_CapacityProvider.TryGetCapacity(vehicleId, out int capacity))
			{
				continue;
			}

			if (combinedCount > capacity)
			{
				_result.Add(new SquadValidationIssue(
					SquadValidationSeverity.Error,
					SquadValidationCode.TransportCapacityExceeded,
					host.Id,
					_vehicleId: vehicleId,
					_actualValue: combinedCount,
					_limitValue: capacity));
			}

			int seatedCount = _repository.VehicleSeats.CountVehicle(vehicleId);
			if (seatedCount != combinedCount)
			{
				_result.Add(new SquadValidationIssue(
					SquadValidationSeverity.Error,
					SquadValidationCode.VehicleSeatInvalid,
					host.Id,
					_vehicleId: vehicleId,
					_actualValue: seatedCount,
					_limitValue: combinedCount));
			}

			List<VehicleSeatPlacement> seats = new List<VehicleSeatPlacement>(capacity);
			_repository.VehicleSeats.GetVehicleSeats(vehicleId, seats);
			List<VehicleSeatId> boardingSeats = new List<VehicleSeatId>(capacity);
			bool hasBoardingSeatInfo = TryGetBoardingSeats(vehicleId, boardingSeats);
			for (int j = 0; j < seats.Count; j++)
			{
				UnitId unitId = seats[j].UnitId;
				if (hasBoardingSeatInfo && !boardingSeats.Contains(seats[j].SeatId))
				{
					_result.Add(new SquadValidationIssue(
						SquadValidationSeverity.Error,
						SquadValidationCode.VehicleSeatInvalid,
						host.Id,
						_unitId: unitId,
						_vehicleId: vehicleId));
					continue;
				}

				if (!_repository.TryGetMembership(unitId, out SquadMembership membership)
				    || (membership.SquadId != host.Id
				        && (passenger == null || membership.SquadId != passenger.Id)))
				{
					_result.Add(new SquadValidationIssue(
						SquadValidationSeverity.Error,
						SquadValidationCode.TransportSeatUnitNotInTransport,
						host.Id,
						_unitId: unitId,
						_vehicleId: vehicleId));
				}
			}
		}
	}
}
