using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public enum SquadPersistenceCode
{
	None,
	InvalidJson,
	IoError,
	UnsupportedVersion,
	InvalidSquadId,
	InvalidSubgroupId,
	InvalidUnitId,
	InvalidVehicleId,
	InvalidDeploymentPointId,
	DuplicateSquadId,
	DuplicateSubgroupId,
	DuplicateUnitId,
	DuplicateDisplayNumber,
	DuplicateVehicleAssignment,
	SubgroupLimitExceeded,
	SquadUnitLimitExceeded,
	SquadLimitExceeded,
	MissingUnitReference,
	MissingVehicleReference,
	NullSquadEntry,
	InvalidDeployment,
	InvalidLifecycle,
	MissionInvariantViolation,
	DuplicateVehicleSeat,
	SeatUnitNotInTransport,
	TransportGuestOwnsVehicle
}

public readonly struct SquadPersistenceIssue
{
	public SquadPersistenceIssue(
		SquadPersistenceCode _code,
		string _message,
		SquadId _squadId = default,
		SubgroupId _subgroupId = default,
		UnitId _unitId = default,
		VehicleId _vehicleId = default)
	{
		Code = _code;
		Message = _message;
		SquadId = _squadId;
		SubgroupId = _subgroupId;
		UnitId = _unitId;
		VehicleId = _vehicleId;
	}

	public SquadPersistenceCode Code { get; }
	public string Message { get; }
	public SquadId SquadId { get; }
	public SubgroupId SubgroupId { get; }
	public UnitId UnitId { get; }
	public VehicleId VehicleId { get; }
}

public sealed class SquadLoadResult
{
	private readonly List<SquadPersistenceIssue> m_Issues = new List<SquadPersistenceIssue>(8);

	public bool Success { get; internal set; }
	public SquadModelSnapshot Snapshot { get; internal set; }
	public MissionRosterSnapshot MissionSnapshot { get; internal set; }
	public IReadOnlyList<SquadPersistenceIssue> Issues => m_Issues;
	public int IssueCount => m_Issues.Count;

	public bool HasErrors
	{
		get
		{
			for (int i = 0; i < m_Issues.Count; i++)
			{
				if (IsError(m_Issues[i].Code))
					return true;
			}

			return false;
		}
	}

	public bool HasCode(SquadPersistenceCode _code)
	{
		for (int i = 0; i < m_Issues.Count; i++)
		{
			if (m_Issues[i].Code == _code)
				return true;
		}

		return false;
	}

	internal void Add(SquadPersistenceIssue _issue)
	{
		m_Issues.Add(_issue);
		if (IsError(_issue.Code))
			Success = false;
	}

	private static bool IsError(SquadPersistenceCode _code)
	{
		return _code != SquadPersistenceCode.None
		       && _code != SquadPersistenceCode.MissingUnitReference
		       && _code != SquadPersistenceCode.MissingVehicleReference;
	}
}

public sealed class SquadPersistenceService
{
	public const int CurrentSchemaVersion = 3;

	private readonly SquadRulesConfig m_Rules;
	private readonly Func<UnitId, bool> m_UnitExists;
	private readonly Func<VehicleId, bool> m_VehicleExists;

	public SquadPersistenceService(
		SquadRulesConfig _rules = null,
		Func<UnitId, bool> _unitExists = null,
		Func<VehicleId, bool> _vehicleExists = null)
	{
		m_Rules = _rules != null ? _rules : SquadRulesConfig.Default;
		m_UnitExists = _unitExists;
		m_VehicleExists = _vehicleExists;
	}

	public SquadSaveData Capture(SquadRepository _repository, MissionRosterState _missionRoster = null)
	{
		SquadSaveData data = new SquadSaveData();
		if (_repository == null)
			return data;

		for (int i = 0; i < _repository.Order.Count; i++)
		{
			SquadDefinition squad = _repository.GetSquad(_repository.Order[i]);
			if (squad == null)
				continue;

			SquadSaveSquadData squadData = new SquadSaveSquadData
			{
				id = squad.Id.ToString(),
				displayNumber = squad.DisplayNumber,
				displayName = squad.DisplayName,
				hotkey = squad.Hotkey,
				vehicleId = squad.AssignedVehicle.HasValue ? squad.AssignedVehicle.Value.ToString() : string.Empty,
				deployment = (int)squad.Deployment,
				deploymentPointId = squad.DeploymentPoint.HasValue ? squad.DeploymentPoint.Value.ToString() : string.Empty,
				lifecycle = (int)squad.Lifecycle,
				colorR = squad.Visuals.Color.r,
				colorG = squad.Visuals.Color.g,
				colorB = squad.Visuals.Color.b,
				colorA = squad.Visuals.Color.a,
				iconId = squad.Visuals.IconId,
				passengerSquadId = _repository.TryGetPassengerSquad(squad.Id, out SquadId passengerId)
					? passengerId.ToString()
					: string.Empty,
				transportHostSquadId = _repository.TryGetTransportHost(squad.Id, out SquadId hostId)
					? hostId.ToString()
					: string.Empty
			};

			for (int j = 0; j < squad.Subgroups.Count; j++)
			{
				SubgroupDefinition subgroup = squad.Subgroups[j];
				if (subgroup.UnitCount == 0)
					continue;

				SquadSaveSubgroupData subgroupData = new SquadSaveSubgroupData
				{
					id = subgroup.Id.ToString(),
					displayName = subgroup.DisplayName
				};

				for (int k = 0; k < subgroup.UnitIds.Count; k++)
					subgroupData.unitIds.Add(subgroup.UnitIds[k].ToString());

				squadData.subgroups.Add(subgroupData);
			}

			data.squads.Add(squadData);
		}

		List<VehicleSeatSnapshot> seatSnapshot = _repository.VehicleSeats.CaptureSnapshot();
		for (int i = 0; i < seatSnapshot.Count; i++)
		{
			data.vehicleSeats.Add(new SquadSaveVehicleSeatData
			{
				vehicleId = seatSnapshot[i].VehicleId.ToString(),
				seatId = (int)seatSnapshot[i].SeatId,
				unitId = seatSnapshot[i].UnitId.ToString()
			});
		}

		if (_missionRoster != null)
		{
			for (int i = 0; i < _missionRoster.UnitCount; i++)
				data.missionUnitIds.Add(_missionRoster.MissionUnitIds[i].ToString());
			for (int i = 0; i < _missionRoster.VehicleCount; i++)
				data.missionVehicleIds.Add(_missionRoster.MissionVehicleIds[i].ToString());
		}
		else
		{
			for (int i = 0; i < data.squads.Count; i++)
			{
				SquadSaveSquadData squadData = data.squads[i];
				for (int j = 0; j < squadData.subgroups.Count; j++)
				{
					SquadSaveSubgroupData subgroupData = squadData.subgroups[j];
					for (int k = 0; k < subgroupData.unitIds.Count; k++)
						data.missionUnitIds.Add(subgroupData.unitIds[k]);
				}

				if (!string.IsNullOrWhiteSpace(squadData.vehicleId))
					data.missionVehicleIds.Add(squadData.vehicleId);
			}
		}

		return data;
	}

	public string ToJson(SquadRepository _repository, MissionRosterState _missionRoster = null)
	{
		return JsonUtility.ToJson(Capture(_repository, _missionRoster), true);
	}

	public SquadLoadResult LoadFromJson(string _json)
	{
		SquadLoadResult result = new SquadLoadResult();
		if (string.IsNullOrWhiteSpace(_json))
		{
			result.Add(new SquadPersistenceIssue(SquadPersistenceCode.InvalidJson, "JSON is empty."));
			return result;
		}

		SquadSaveData data;
		try
		{
			data = JsonUtility.FromJson<SquadSaveData>(_json);
		}
		catch (Exception exception)
		{
			result.Add(new SquadPersistenceIssue(
				SquadPersistenceCode.InvalidJson,
				exception.Message));
			return result;
		}

		if (data == null)
		{
			result.Add(new SquadPersistenceIssue(SquadPersistenceCode.InvalidJson, "JSON payload is null."));
			return result;
		}

		return Load(data);
	}

	public SquadLoadResult Load(SquadSaveData _data)
	{
		SquadLoadResult result = new SquadLoadResult();
		if (_data == null)
		{
			result.Add(new SquadPersistenceIssue(SquadPersistenceCode.InvalidJson, "Save data is null."));
			return result;
		}

		if (_data.schemaVersion < 2 || _data.schemaVersion > CurrentSchemaVersion)
		{
			result.Add(new SquadPersistenceIssue(
				SquadPersistenceCode.UnsupportedVersion,
				$"Schema {_data.schemaVersion} is not supported."));
			return result;
		}

		if (_data.squads == null)
		{
			result.Add(new SquadPersistenceIssue(SquadPersistenceCode.InvalidJson, "Squad list is null."));
			return result;
		}

		if (m_Rules.MaxSquads > 0 && _data.squads.Count > m_Rules.MaxSquads)
		{
			result.Add(new SquadPersistenceIssue(
				SquadPersistenceCode.SquadLimitExceeded,
				$"Squad limit {_data.squads.Count} of {m_Rules.MaxSquads}."));
		}

		SquadModelSnapshot snapshot = new SquadModelSnapshot();
		MissionRosterSnapshot missionSnapshot = new MissionRosterSnapshot();
		HashSet<SquadId> squadIds = new HashSet<SquadId>();
		HashSet<SubgroupId> subgroupIds = new HashSet<SubgroupId>();
		HashSet<UnitId> unitIds = new HashSet<UnitId>();
		HashSet<UnitId> missionUnitIds = new HashSet<UnitId>();
		HashSet<int> displayNumbers = new HashSet<int>();
		HashSet<VehicleId> vehicleIds = new HashSet<VehicleId>();
		HashSet<VehicleId> missionVehicleIds = new HashSet<VehicleId>();
		bool hasHardError = false;

		if (_data.missionUnitIds != null)
		{
			for (int i = 0; i < _data.missionUnitIds.Count; i++)
			{
				if (!TryParseUnitId(_data.missionUnitIds[i], out UnitId unitId))
				{
					result.Add(new SquadPersistenceIssue(
						SquadPersistenceCode.InvalidUnitId,
						$"Invalid mission unit id '{_data.missionUnitIds[i]}'."));
					hasHardError = true;
					continue;
				}

				if (!missionUnitIds.Add(unitId))
				{
					result.Add(new SquadPersistenceIssue(
						SquadPersistenceCode.DuplicateUnitId,
						$"Mission unit {unitId} is listed more than once.",
						_unitId: unitId));
					hasHardError = true;
					continue;
				}

				missionSnapshot.UnitIds.Add(unitId);

				if (m_UnitExists != null && !m_UnitExists(unitId))
				{
					result.Add(new SquadPersistenceIssue(
						SquadPersistenceCode.MissingUnitReference,
						$"Mission unit {unitId} is missing.",
						_unitId: unitId));
				}
			}
		}

		if (_data.missionVehicleIds != null)
		{
			for (int i = 0; i < _data.missionVehicleIds.Count; i++)
			{
				if (!TryParseVehicleId(_data.missionVehicleIds[i], out VehicleId vehicleId))
				{
					result.Add(new SquadPersistenceIssue(
						SquadPersistenceCode.InvalidVehicleId,
						$"Invalid mission vehicle id '{_data.missionVehicleIds[i]}'."));
					hasHardError = true;
					continue;
				}

				if (!missionVehicleIds.Add(vehicleId))
				{
					result.Add(new SquadPersistenceIssue(
						SquadPersistenceCode.DuplicateVehicleAssignment,
						$"Mission vehicle {vehicleId} is listed more than once.",
						_vehicleId: vehicleId));
					hasHardError = true;
					continue;
				}

				missionSnapshot.VehicleIds.Add(vehicleId);

				if (m_VehicleExists != null && !m_VehicleExists(vehicleId))
				{
					result.Add(new SquadPersistenceIssue(
						SquadPersistenceCode.MissingVehicleReference,
						$"Mission vehicle {vehicleId} is missing.",
						_vehicleId: vehicleId));
				}
			}
		}

		for (int i = 0; i < _data.squads.Count; i++)
		{
			SquadSaveSquadData squadData = _data.squads[i];
			if (squadData == null)
			{
				result.Add(new SquadPersistenceIssue(
					SquadPersistenceCode.NullSquadEntry,
					$"Squad entry {i} is null."));
				hasHardError = true;
				continue;
			}

			if (!TryParseSquadId(squadData.id, out SquadId squadId))
			{
				result.Add(new SquadPersistenceIssue(
					SquadPersistenceCode.InvalidSquadId,
					$"Invalid squad id '{squadData.id}'."));
				hasHardError = true;
				continue;
			}

			if (!squadIds.Add(squadId))
			{
				result.Add(new SquadPersistenceIssue(
					SquadPersistenceCode.DuplicateSquadId,
					$"Duplicate squad id {squadId}.",
					squadId));
				hasHardError = true;
				continue;
			}

			if (squadData.displayNumber > 0 && !displayNumbers.Add(squadData.displayNumber))
			{
				result.Add(new SquadPersistenceIssue(
					SquadPersistenceCode.DuplicateDisplayNumber,
					$"Duplicate display number {squadData.displayNumber}.",
					squadId));
				hasHardError = true;
			}

			if (squadData.deployment < (int)DeploymentMode.MissionDefault
			    || squadData.deployment > (int)DeploymentMode.DeploymentPoint)
			{
				result.Add(new SquadPersistenceIssue(
					SquadPersistenceCode.InvalidDeployment,
					$"Squad {squadId} has invalid deployment {squadData.deployment}.",
					squadId));
				hasHardError = true;
			}

			if (squadData.lifecycle < (int)SquadLifecycleState.Draft
			    || squadData.lifecycle > (int)SquadLifecycleState.Disbanded)
			{
				result.Add(new SquadPersistenceIssue(
					SquadPersistenceCode.InvalidLifecycle,
					$"Squad {squadId} has invalid lifecycle {squadData.lifecycle}.",
					squadId));
				hasHardError = true;
			}

			SquadSnapshot squadSnapshot = new SquadSnapshot
			{
				Id = squadId,
				DisplayNumber = squadData.displayNumber,
				DisplayName = squadData.displayName,
				Hotkey = squadData.hotkey,
				Deployment = (DeploymentMode)squadData.deployment,
				Lifecycle = (SquadLifecycleState)squadData.lifecycle,
				Color = new Color32(
					(byte)Mathf.Clamp(squadData.colorR, 0, 255),
					(byte)Mathf.Clamp(squadData.colorG, 0, 255),
					(byte)Mathf.Clamp(squadData.colorB, 0, 255),
					(byte)Mathf.Clamp(squadData.colorA, 0, 255)),
				IconId = squadData.iconId
			};

			if (!string.IsNullOrWhiteSpace(squadData.passengerSquadId))
			{
				if (TryParseSquadId(squadData.passengerSquadId, out SquadId passengerSquadId))
					squadSnapshot.PassengerSquadId = passengerSquadId;
				else
				{
					result.Add(new SquadPersistenceIssue(
						SquadPersistenceCode.InvalidSquadId,
						$"Invalid passenger squad id '{squadData.passengerSquadId}'.",
						squadId));
					hasHardError = true;
				}
			}

			if (!string.IsNullOrWhiteSpace(squadData.transportHostSquadId))
			{
				if (TryParseSquadId(squadData.transportHostSquadId, out SquadId transportHostSquadId))
					squadSnapshot.TransportHostSquadId = transportHostSquadId;
				else
				{
					result.Add(new SquadPersistenceIssue(
						SquadPersistenceCode.InvalidSquadId,
						$"Invalid transport host squad id '{squadData.transportHostSquadId}'.",
						squadId));
					hasHardError = true;
				}
			}

			if (!string.IsNullOrWhiteSpace(squadData.vehicleId))
			{
				if (!TryParseVehicleId(squadData.vehicleId, out VehicleId vehicleId))
				{
					result.Add(new SquadPersistenceIssue(
						SquadPersistenceCode.InvalidVehicleId,
						$"Invalid vehicle id '{squadData.vehicleId}'.",
						squadId));
					hasHardError = true;
				}
				else
				{
					if (!vehicleIds.Add(vehicleId))
					{
						result.Add(new SquadPersistenceIssue(
							SquadPersistenceCode.DuplicateVehicleAssignment,
							$"Vehicle {vehicleId} is assigned more than once.",
							squadId,
							_vehicleId: vehicleId));
						hasHardError = true;
					}

					squadSnapshot.AssignedVehicle = vehicleId;

					if (!missionVehicleIds.Contains(vehicleId))
					{
						result.Add(new SquadPersistenceIssue(
							SquadPersistenceCode.MissionInvariantViolation,
							$"Squad {squadId} vehicle {vehicleId} is not in mission.",
							squadId,
							_vehicleId: vehicleId));
						hasHardError = true;
					}

					if (m_VehicleExists != null && !m_VehicleExists(vehicleId))
					{
						result.Add(new SquadPersistenceIssue(
							SquadPersistenceCode.MissingVehicleReference,
							$"Vehicle {vehicleId} is missing.",
							squadId,
							_vehicleId: vehicleId));
					}
				}
			}

			if (!string.IsNullOrWhiteSpace(squadData.deploymentPointId))
			{
				if (TryParseDeploymentPointId(squadData.deploymentPointId, out DeploymentPointId pointId))
					squadSnapshot.DeploymentPoint = pointId;
				else
				{
					result.Add(new SquadPersistenceIssue(
						SquadPersistenceCode.InvalidDeploymentPointId,
						$"Invalid deployment point id '{squadData.deploymentPointId}'.",
						squadId));
					hasHardError = true;
				}
			}

			if (squadData.subgroups != null)
			{
				if (squadData.subgroups.Count > m_Rules.MaxSubgroupsPerSquad)
				{
					result.Add(new SquadPersistenceIssue(
						SquadPersistenceCode.SubgroupLimitExceeded,
						$"Squad {squadId} has {squadData.subgroups.Count} subgroups of {m_Rules.MaxSubgroupsPerSquad}.",
						squadId));
					hasHardError = true;
				}

				for (int j = 0; j < squadData.subgroups.Count; j++)
				{
					SquadSaveSubgroupData subgroupData = squadData.subgroups[j];
					if (subgroupData == null || subgroupData.unitIds == null || subgroupData.unitIds.Count == 0)
						continue;

					if (!TryParseSubgroupId(subgroupData.id, out SubgroupId subgroupId))
					{
						result.Add(new SquadPersistenceIssue(
							SquadPersistenceCode.InvalidSubgroupId,
							$"Invalid subgroup id '{subgroupData.id}'.",
							squadId));
						hasHardError = true;
						continue;
					}

					if (!subgroupIds.Add(subgroupId))
					{
						result.Add(new SquadPersistenceIssue(
							SquadPersistenceCode.DuplicateSubgroupId,
							$"Duplicate subgroup id {subgroupId}.",
							squadId,
							subgroupId));
						hasHardError = true;
						continue;
					}

					SubgroupSnapshot subgroupSnapshot = new SubgroupSnapshot
					{
						Id = subgroupId,
						DisplayName = subgroupData.displayName
					};

					for (int k = 0; k < subgroupData.unitIds.Count; k++)
					{
						if (!TryParseUnitId(subgroupData.unitIds[k], out UnitId unitId))
						{
							result.Add(new SquadPersistenceIssue(
								SquadPersistenceCode.InvalidUnitId,
								$"Invalid unit id '{subgroupData.unitIds[k]}'.",
								squadId,
								subgroupId));
							hasHardError = true;
							continue;
						}

						if (!unitIds.Add(unitId))
						{
							result.Add(new SquadPersistenceIssue(
								SquadPersistenceCode.DuplicateUnitId,
								$"Unit {unitId} is listed more than once.",
								squadId,
								subgroupId,
								_unitId: unitId));
							hasHardError = true;
							continue;
						}

						subgroupSnapshot.UnitIds.Add(unitId);

						if (!missionUnitIds.Contains(unitId))
						{
							result.Add(new SquadPersistenceIssue(
								SquadPersistenceCode.MissionInvariantViolation,
								$"Squad {squadId} unit {unitId} is not in mission.",
								squadId,
								subgroupId,
								unitId));
							hasHardError = true;
						}

						if (m_UnitExists != null && !m_UnitExists(unitId))
						{
							result.Add(new SquadPersistenceIssue(
								SquadPersistenceCode.MissingUnitReference,
								$"Unit {unitId} is missing.",
								squadId,
								subgroupId,
								unitId));
						}
					}

					if (subgroupSnapshot.UnitIds.Count > m_Rules.MaxUnitsPerSubgroup)
					{
						result.Add(new SquadPersistenceIssue(
							SquadPersistenceCode.SubgroupLimitExceeded,
							$"Subgroup {subgroupId} has {subgroupSnapshot.UnitIds.Count} units of {m_Rules.MaxUnitsPerSubgroup}.",
							squadId,
							subgroupId));
						hasHardError = true;
					}

					if (subgroupSnapshot.UnitIds.Count > 0)
						squadSnapshot.Subgroups.Add(subgroupSnapshot);
				}
			}

			int squadUnitCount = 0;
			for (int j = 0; j < squadSnapshot.Subgroups.Count; j++)
				squadUnitCount += squadSnapshot.Subgroups[j].UnitIds.Count;

			if (squadUnitCount > m_Rules.MaxUnitsPerSquad)
			{
				result.Add(new SquadPersistenceIssue(
					SquadPersistenceCode.SquadUnitLimitExceeded,
					$"Squad {squadId} has {squadUnitCount} units of {m_Rules.MaxUnitsPerSquad}.",
					squadId));
				hasHardError = true;
			}

			snapshot.Squads.Add(squadSnapshot);
		}

		Dictionary<SquadId, SquadSnapshot> squadsById = new Dictionary<SquadId, SquadSnapshot>(snapshot.Squads.Count);
		for (int i = 0; i < snapshot.Squads.Count; i++)
			squadsById[snapshot.Squads[i].Id] = snapshot.Squads[i];

		Dictionary<VehicleId, SquadId> vehicleHosts = new Dictionary<VehicleId, SquadId>();
		for (int i = 0; i < snapshot.Squads.Count; i++)
		{
			SquadSnapshot squad = snapshot.Squads[i];
			if (squad.AssignedVehicle.HasValue)
				vehicleHosts[squad.AssignedVehicle.Value] = squad.Id;
		}

		for (int i = 0; i < snapshot.Squads.Count; i++)
		{
			SquadSnapshot host = snapshot.Squads[i];
			if (!host.PassengerSquadId.HasValue)
				continue;

			SquadId guestId = host.PassengerSquadId.Value;
			if (!squadsById.TryGetValue(guestId, out SquadSnapshot guest))
			{
				result.Add(new SquadPersistenceIssue(
					SquadPersistenceCode.MissionInvariantViolation,
					$"Squad {host.Id} points to a missing passenger squad {guestId}.",
					host.Id));
				hasHardError = true;
				continue;
			}

			if (!host.AssignedVehicle.HasValue)
			{
				result.Add(new SquadPersistenceIssue(
					SquadPersistenceCode.MissionInvariantViolation,
					$"Host squad {host.Id} has a passenger but no vehicle.",
					host.Id));
				hasHardError = true;
			}

			if (guest.AssignedVehicle.HasValue)
			{
				result.Add(new SquadPersistenceIssue(
					SquadPersistenceCode.TransportGuestOwnsVehicle,
					$"Passenger squad {guest.Id} owns a vehicle.",
					guest.Id,
					_vehicleId: guest.AssignedVehicle.Value));
				hasHardError = true;
			}

			if (!guest.TransportHostSquadId.HasValue)
				guest.TransportHostSquadId = host.Id;
			else if (guest.TransportHostSquadId.Value != host.Id)
			{
				result.Add(new SquadPersistenceIssue(
					SquadPersistenceCode.MissionInvariantViolation,
					$"Passenger squad {guest.Id} points to a different host.",
					guest.Id));
				hasHardError = true;
			}
		}

		for (int i = 0; i < snapshot.Squads.Count; i++)
		{
			SquadSnapshot guest = snapshot.Squads[i];
			if (!guest.TransportHostSquadId.HasValue)
				continue;

			SquadId hostId = guest.TransportHostSquadId.Value;
			if (!squadsById.TryGetValue(hostId, out SquadSnapshot host))
			{
				result.Add(new SquadPersistenceIssue(
					SquadPersistenceCode.MissionInvariantViolation,
					$"Squad {guest.Id} points to a missing transport host {hostId}.",
					guest.Id));
				hasHardError = true;
				continue;
			}

			if (!host.PassengerSquadId.HasValue)
				host.PassengerSquadId = guest.Id;
			else if (host.PassengerSquadId.Value != guest.Id)
			{
				result.Add(new SquadPersistenceIssue(
					SquadPersistenceCode.MissionInvariantViolation,
					$"Host squad {host.Id} has a different passenger.",
					host.Id));
				hasHardError = true;
			}
		}

		if (_data.schemaVersion >= 3 && _data.vehicleSeats != null)
		{
			HashSet<string> seatKeys = new HashSet<string>();
			HashSet<UnitId> seatedUnits = new HashSet<UnitId>();
			for (int i = 0; i < _data.vehicleSeats.Count; i++)
			{
				SquadSaveVehicleSeatData seatData = _data.vehicleSeats[i];
				if (seatData == null)
					continue;

				if (!TryParseVehicleId(seatData.vehicleId, out VehicleId vehicleId)
				    || !TryParseUnitId(seatData.unitId, out UnitId unitId)
				    || seatData.seatId < 0
				    || seatData.seatId > (int)VehicleSeatId.Litter2)
				{
					result.Add(new SquadPersistenceIssue(
						SquadPersistenceCode.InvalidVehicleId,
						$"Invalid vehicle seat entry {i}.",
						_vehicleId: vehicleId));
					hasHardError = true;
					continue;
				}

				string seatKey = vehicleId.ToString() + ":" + seatData.seatId;
				if (!seatKeys.Add(seatKey) || !seatedUnits.Add(unitId))
				{
					result.Add(new SquadPersistenceIssue(
						SquadPersistenceCode.DuplicateVehicleSeat,
						$"Duplicate vehicle seat or unit {unitId}.",
						_vehicleId: vehicleId,
						_unitId: unitId));
					hasHardError = true;
					continue;
				}

				if (!vehicleHosts.TryGetValue(vehicleId, out SquadId hostId))
				{
					result.Add(new SquadPersistenceIssue(
						SquadPersistenceCode.SeatUnitNotInTransport,
						$"Vehicle {vehicleId} is not assigned to a host squad.",
						_vehicleId: vehicleId,
						_unitId: unitId));
					hasHardError = true;
					continue;
				}

				SquadSnapshot host = squadsById[hostId];
				SquadId? guestId = host.PassengerSquadId;
				bool unitInHost = SquadContainsUnit(host, unitId);
				bool unitInGuest = guestId.HasValue
				                   && squadsById.TryGetValue(guestId.Value, out SquadSnapshot guest)
				                   && SquadContainsUnit(guest, unitId);
				if (!unitInHost && !unitInGuest)
				{
					result.Add(new SquadPersistenceIssue(
						SquadPersistenceCode.SeatUnitNotInTransport,
						$"Unit {unitId} is not in the vehicle host or passenger squad.",
						hostId,
						_vehicleId: vehicleId,
						_unitId: unitId));
					hasHardError = true;
					continue;
				}

				snapshot.VehicleSeats.Add(new VehicleSeatSnapshot
				{
					VehicleId = vehicleId,
					SeatId = (VehicleSeatId)seatData.seatId,
					UnitId = unitId
				});
			}

			for (int i = 0; i < snapshot.Squads.Count; i++)
			{
				SquadSnapshot host = snapshot.Squads[i];
				if (!host.AssignedVehicle.HasValue)
					continue;

				int seated = 0;
				for (int j = 0; j < snapshot.VehicleSeats.Count; j++)
				{
					if (snapshot.VehicleSeats[j].VehicleId == host.AssignedVehicle.Value)
						seated++;
				}

				if (!host.PassengerSquadId.HasValue && seated == 0)
					continue;

				int expected = SquadUnitCount(host);
				if (host.PassengerSquadId.HasValue
				    && squadsById.TryGetValue(host.PassengerSquadId.Value, out SquadSnapshot guest))
				{
					expected += SquadUnitCount(guest);
				}

				if (seated != expected)
				{
					result.Add(new SquadPersistenceIssue(
						SquadPersistenceCode.MissionInvariantViolation,
						$"Host squad {host.Id} has {seated} seated units of {expected}.",
						host.Id,
						_vehicleId: host.AssignedVehicle.Value));
					hasHardError = true;
				}
			}
		}

		if (!hasHardError
		    && (result.HasErrors
		        || snapshot.Squads.Count > 0 && !ValidateSnapshotIntegrity(snapshot, result)))
		{
			hasHardError = true;
		}

		if (hasHardError || result.HasErrors)
		{
			result.Success = false;
			return result;
		}

		SquadRepository temp = new SquadRepository();
		try
		{
			temp.RestoreSnapshot(snapshot);
		}
		catch (Exception exception)
		{
			result.Add(new SquadPersistenceIssue(SquadPersistenceCode.InvalidJson, exception.Message));
			result.Success = false;
			return result;
		}

		result.Snapshot = snapshot;
		result.MissionSnapshot = missionSnapshot;
		result.Success = true;
		return result;
	}

	public bool SaveToFile(SquadRepository _repository, string _path, out string _error)
	{
		return SaveToFile(_repository, null, _path, out _error);
	}

	public bool SaveToFile(
		SquadRepository _repository,
		MissionRosterState _missionRoster,
		string _path,
		out string _error)
	{
		_error = string.Empty;
		if (string.IsNullOrWhiteSpace(_path))
		{
			_error = "Path is empty.";
			return false;
		}

		try
		{
			string directory = Path.GetDirectoryName(_path);
			if (!string.IsNullOrWhiteSpace(directory) && !Directory.Exists(directory))
				Directory.CreateDirectory(directory);

			File.WriteAllText(_path, ToJson(_repository, _missionRoster));
			return true;
		}
		catch (Exception exception)
		{
			_error = exception.Message;
			return false;
		}
	}

	public SquadLoadResult LoadFromFile(string _path)
	{
		if (string.IsNullOrWhiteSpace(_path) || !File.Exists(_path))
		{
			SquadLoadResult missing = new SquadLoadResult();
			missing.Add(new SquadPersistenceIssue(
				SquadPersistenceCode.IoError,
				$"File not found: {_path}"));
			return missing;
		}

		try
		{
			return LoadFromJson(File.ReadAllText(_path));
		}
		catch (Exception exception)
		{
			SquadLoadResult result = new SquadLoadResult();
			result.Add(new SquadPersistenceIssue(SquadPersistenceCode.IoError, exception.Message));
			return result;
		}
	}

	public static void Apply(SquadRepository _repository, SquadLoadResult _result)
	{
		Apply(_repository, null, _result);
	}

	public static void Apply(
		SquadRepository _repository,
		MissionRosterState _missionRoster,
		SquadLoadResult _result)
	{
		if (_repository == null || _result == null || !_result.Success || _result.Snapshot == null)
			return;

		_repository.RestoreSnapshot(_result.Snapshot);
		_missionRoster?.ApplySnapshot(_result.MissionSnapshot);
	}

	private static bool SquadContainsUnit(SquadSnapshot _squad, UnitId _unitId)
	{
		for (int i = 0; i < _squad.Subgroups.Count; i++)
		{
			SubgroupSnapshot subgroup = _squad.Subgroups[i];
			for (int j = 0; j < subgroup.UnitIds.Count; j++)
			{
				if (subgroup.UnitIds[j] == _unitId)
					return true;
			}
		}

		return false;
	}

	private static int SquadUnitCount(SquadSnapshot _squad)
	{
		int count = 0;
		for (int i = 0; i < _squad.Subgroups.Count; i++)
			count += _squad.Subgroups[i].UnitIds.Count;

		return count;
	}

	private static bool ValidateSnapshotIntegrity(SquadModelSnapshot _snapshot, SquadLoadResult _result)
	{
		HashSet<UnitId> units = new HashSet<UnitId>();
		HashSet<VehicleId> vehicles = new HashSet<VehicleId>();

		for (int i = 0; i < _snapshot.Squads.Count; i++)
		{
			SquadSnapshot squad = _snapshot.Squads[i];
			for (int j = 0; j < squad.Subgroups.Count; j++)
			{
				SubgroupSnapshot subgroup = squad.Subgroups[j];
				for (int k = 0; k < subgroup.UnitIds.Count; k++)
				{
					if (!units.Add(subgroup.UnitIds[k]))
					{
						_result.Add(new SquadPersistenceIssue(
							SquadPersistenceCode.DuplicateUnitId,
							$"Unit {subgroup.UnitIds[k]} is listed more than once.",
							squad.Id,
							subgroup.Id,
							subgroup.UnitIds[k]));
						return false;
					}
				}
			}

			if (squad.AssignedVehicle.HasValue && !vehicles.Add(squad.AssignedVehicle.Value))
			{
				_result.Add(new SquadPersistenceIssue(
					SquadPersistenceCode.DuplicateVehicleAssignment,
					$"Vehicle {squad.AssignedVehicle.Value} is assigned more than once.",
					squad.Id,
					_vehicleId: squad.AssignedVehicle.Value));
				return false;
			}
		}

		return true;
	}

	private static bool TryParseSquadId(string _value, out SquadId _id)
	{
		_id = default;
		if (!Guid.TryParse(_value, out Guid guid) || guid == Guid.Empty)
			return false;

		_id = SquadId.FromGuid(guid);
		return true;
	}

	private static bool TryParseSubgroupId(string _value, out SubgroupId _id)
	{
		_id = default;
		if (!Guid.TryParse(_value, out Guid guid) || guid == Guid.Empty)
			return false;

		_id = SubgroupId.FromGuid(guid);
		return true;
	}

	private static bool TryParseUnitId(string _value, out UnitId _id)
	{
		_id = default;
		if (!Guid.TryParse(_value, out Guid guid) || guid == Guid.Empty)
			return false;

		_id = UnitId.FromGuid(guid);
		return true;
	}

	private static bool TryParseVehicleId(string _value, out VehicleId _id)
	{
		_id = default;
		if (!Guid.TryParse(_value, out Guid guid) || guid == Guid.Empty)
			return false;

		_id = VehicleId.FromGuid(guid);
		return true;
	}

	private static bool TryParseDeploymentPointId(string _value, out DeploymentPointId _id)
	{
		_id = default;
		if (!Guid.TryParse(_value, out Guid guid) || guid == Guid.Empty)
			return false;

		_id = DeploymentPointId.FromGuid(guid);
		return true;
	}
}
