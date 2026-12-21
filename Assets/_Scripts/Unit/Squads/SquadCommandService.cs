using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class SquadCommandService
{
	private const int c_MaxHistoryEntries = 100;

	private readonly SquadRepository m_Repository;
	private readonly SquadRulesConfig m_Rules;
	private readonly SquadValidationService m_Validator;
	private readonly ISquadUnitEditabilityProvider m_Editability;
	private readonly MissionRosterState m_MissionRoster;
	private readonly List<SquadHistoryEntry> m_UndoHistory = new List<SquadHistoryEntry>(16);
	private readonly List<SquadHistoryEntry> m_RedoHistory = new List<SquadHistoryEntry>(16);

	public SquadCommandService(
		SquadRepository _repository,
		SquadRulesConfig _rules = null,
		SquadValidationService _validator = null,
		ISquadUnitEditabilityProvider _editability = null,
		MissionRosterState _missionRoster = null)
	{
		m_Repository = _repository ?? throw new ArgumentNullException(nameof(_repository));
		m_Rules = _rules != null ? _rules : SquadRulesConfig.Default;
		m_Validator = _validator != null ? _validator : new SquadValidationService(m_Rules);
		m_Editability = _editability;
		m_MissionRoster = _missionRoster;
	}

	public event Action<SquadChangedEvent> SquadChanged;

	public SquadEditingContext Context { get; set; } = SquadEditingContext.Editor;
	public bool CanUndo => m_UndoHistory.Count > 0;
	public bool CanRedo => m_RedoHistory.Count > 0;

	public bool CanSwapUnits(UnitId _unitA, UnitId _unitB)
	{
		if (_unitA.IsEmpty || _unitB.IsEmpty || _unitA == _unitB)
			return false;

		if (Context == SquadEditingContext.Battle && !m_Rules.AllowBattleReorganization)
			return false;

		if (!m_Repository.TryGetMembership(_unitA, out SquadMembership membershipA)
		    || !m_Repository.TryGetMembership(_unitB, out SquadMembership membershipB))
		{
			return false;
		}

		SquadDefinition squadA = m_Repository.GetSquad(membershipA.SquadId);
		SquadDefinition squadB = m_Repository.GetSquad(membershipB.SquadId);
		if (squadA == null
		    || squadB == null
		    || squadA.FindSubgroup(membershipA.SubgroupId) == null
		    || squadB.FindSubgroup(membershipB.SubgroupId) == null)
		{
			return false;
		}

		return IsUnitEditable(_unitA) && IsUnitEditable(_unitB);
	}

	public SquadOperationPreview Preview(SquadOperationRequest _request)
	{
		SquadOperationPreview preview = new SquadOperationPreview();

		if (_request == null)
		{
			AddError(preview.Validation, SquadValidationCode.InvalidRequest);
			preview.Status = SquadOperationStatus.Rejected;
			preview.Cards = ProjectRepository(m_Repository);
			return preview;
		}

		SquadValidationResult requestValidation = ValidateRequest(
			m_Repository,
			_request,
			out List<UnitId> normalized,
			out bool noOp);

		preview.Validation = requestValidation;
		preview.NormalizedUnits = normalized;
		SetPreviewMission(preview, m_MissionRoster);

		if (requestValidation.HasErrors)
		{
			preview.Status = SquadOperationStatus.Rejected;
			preview.Cards = ProjectRepository(m_Repository);
			return preview;
		}

		if (noOp)
		{
			preview.Status = SquadOperationStatus.NoOp;
			preview.Cards = ProjectRepository(m_Repository);
			return preview;
		}

		SquadRepository clone = m_Repository.Clone();
		MissionRosterState missionClone = m_MissionRoster != null ? m_MissionRoster.Clone() : null;
		SyncMissionRosterWithRepository(clone, missionClone);
		SquadExecutionReport cloneReport = new SquadExecutionReport();

		if (!ExecuteCore(clone, missionClone, _request, normalized, cloneReport))
		{
			MergeIssues(preview.Validation, cloneReport.Issues);
			preview.Status = cloneReport.NoOp ? SquadOperationStatus.NoOp : SquadOperationStatus.Rejected;
			preview.Cards = ProjectRepository(clone);
			preview.AffectedSquads = cloneReport.AffectedArray;
			SetPreviewMission(preview, missionClone);
			return preview;
		}

		if (cloneReport.NoOp)
		{
			preview.Status = SquadOperationStatus.NoOp;
			preview.Cards = ProjectRepository(clone);
			preview.AffectedSquads = cloneReport.AffectedArray;
			SetPreviewMission(preview, missionClone);
			return preview;
		}

		SquadValidationResult cloneValidation = m_Validator.Validate(clone);
		MergeIssues(preview.Validation, cloneValidation.Issues);
		ValidateMissionInvariants(clone, missionClone, preview.Validation);

		if (cloneValidation.HasErrors || preview.Validation.HasErrors)
		{
			preview.Status = SquadOperationStatus.Rejected;
			preview.Cards = ProjectRepository(clone);
			preview.AffectedSquads = cloneReport.AffectedArray;
			SetPreviewMission(preview, missionClone);
			return preview;
		}

		preview.Status = SquadOperationStatus.Success;
		preview.CanApply = true;
		preview.Cards = ProjectRepository(clone);
		preview.AffectedSquads = cloneReport.AffectedArray;
		SetPreviewMission(preview, missionClone);
		return preview;
	}

	public SquadOperationResult Execute(SquadOperationRequest _request)
	{
		SquadOperationResult result = new SquadOperationResult();

		if (_request == null)
		{
			AddError(result.Validation, SquadValidationCode.InvalidRequest);
			result.Status = SquadOperationStatus.Rejected;
			return result;
		}

		SquadValidationResult requestValidation = ValidateRequest(
			m_Repository,
			_request,
			out List<UnitId> normalized,
			out bool noOp);

		result.Validation = requestValidation;

		if (requestValidation.HasErrors)
		{
			result.Status = SquadOperationStatus.Rejected;
			return result;
		}

		if (noOp)
		{
			result.Status = SquadOperationStatus.NoOp;
			return result;
		}

		SquadRepository clone = m_Repository.Clone();
		MissionRosterState missionClone = m_MissionRoster != null ? m_MissionRoster.Clone() : null;
		SyncMissionRosterWithRepository(clone, missionClone);
		SquadExecutionReport cloneReport = new SquadExecutionReport();

		if (!ExecuteCore(clone, missionClone, _request, normalized, cloneReport))
		{
			MergeIssues(result.Validation, cloneReport.Issues);
			result.Status = cloneReport.NoOp ? SquadOperationStatus.NoOp : SquadOperationStatus.Rejected;
			return result;
		}

		if (cloneReport.NoOp)
		{
			result.Status = SquadOperationStatus.NoOp;
			return result;
		}

		SquadValidationResult cloneValidation = m_Validator.Validate(clone);
		MergeIssues(result.Validation, cloneValidation.Issues);
		ValidateMissionInvariants(clone, missionClone, result.Validation);

		if (cloneValidation.HasErrors || result.Validation.HasErrors)
		{
			result.Status = SquadOperationStatus.Rejected;
			return result;
		}

		SquadModelSnapshot before = m_Repository.CaptureSnapshot();
		MissionRosterSnapshot missionBefore = m_MissionRoster?.Capture();
		SquadExecutionReport liveReport = new SquadExecutionReport();

		if (!ExecuteCore(m_Repository, m_MissionRoster, _request, normalized, liveReport))
		{
			m_Repository.RestoreSnapshot(before);
			m_MissionRoster?.ApplySnapshot(missionBefore);
			MergeIssues(result.Validation, liveReport.Issues);
			result.Status = SquadOperationStatus.Rejected;
			return result;
		}

		SquadValidationResult liveValidation = m_Validator.Validate(m_Repository);
		MergeIssues(result.Validation, liveValidation.Issues);
		ValidateMissionInvariants(m_Repository, m_MissionRoster, result.Validation);

		if (liveValidation.HasErrors || result.Validation.HasErrors)
		{
			m_Repository.RestoreSnapshot(before);
			m_MissionRoster?.ApplySnapshot(missionBefore);
			result.Status = SquadOperationStatus.Rejected;
			return result;
		}

		SquadModelSnapshot after = m_Repository.CaptureSnapshot();
		MissionRosterSnapshot missionAfter = m_MissionRoster?.Capture();
		SquadId[] affected = liveReport.AffectedArray;

		PushHistory(before, missionBefore, after, missionAfter, ResolveChangeKind(_request), affected);
		m_RedoHistory.Clear();

		result.Status = SquadOperationStatus.Success;
		result.AffectedSquads = affected;
		FireEvent(ResolveChangeKind(_request), affected, false);
		return result;
	}

	public void ClearHistory()
	{
		m_UndoHistory.Clear();
		m_RedoHistory.Clear();
	}

	public void NotifyStateRestored()
	{
		ClearHistory();
		FireEvent(
			SquadChangeKind.MissionRosterChanged,
			System.Array.Empty<SquadId>(),
			true);
	}

	public SquadOperationResult ApplyCasualties(
		IReadOnlyList<UnitId> _deadUnits,
		SquadRuntimeStateRepository _runtimeStates)
	{
		SquadOperationResult result = new SquadOperationResult();
		if (_deadUnits == null || _deadUnits.Count == 0)
		{
			result.Status = SquadOperationStatus.NoOp;
			return result;
		}

		List<UnitId> unique = NormalizeUnits(_deadUnits);
		List<SquadId> affected = new List<SquadId>(4);
		HashSet<SquadId> affectedSet = new HashSet<SquadId>();

		for (int i = 0; i < unique.Count; i++)
		{
			UnitId unitId = unique[i];
			if (!m_Repository.TryGetMembership(unitId, out SquadMembership membership))
				continue;

			SquadDefinition squad = m_Repository.GetSquad(membership.SquadId);
			if (squad == null)
				continue;

			m_Repository.TryRemoveUnit(unitId);
			m_MissionRoster?.RemoveUnit(unitId);

			SquadRuntimeState state = _runtimeStates?.GetOrCreate(squad.Id);
			state?.AddCasualty(unitId);

			for (int j = squad.Subgroups.Count - 1; j >= 0; j--)
			{
				SubgroupDefinition subgroup = squad.Subgroups[j];
				if (subgroup.UnitCount == 0)
					m_Repository.RemoveSubgroup(squad.Id, subgroup.Id);
			}

			if (squad.UnitCount == 0)
			{
				squad.Lifecycle = SquadLifecycleState.Wiped;
				if (state != null)
					state.Lifecycle = SquadLifecycleState.Wiped;
			}
			else if (state != null)
			{
				state.Lifecycle = squad.Lifecycle;
			}

			if (affectedSet.Add(squad.Id))
				affected.Add(squad.Id);
		}

		if (affected.Count == 0)
		{
			result.Status = SquadOperationStatus.NoOp;
			return result;
		}

		ClearHistory();
		result.Status = SquadOperationStatus.Success;
		result.AffectedSquads = affected.ToArray();
		FireEvent(SquadChangeKind.Casualties, result.AffectedSquads as SquadId[], false);
		return result;
	}

	public SquadOperationResult Undo()
	{
		SquadOperationResult result = new SquadOperationResult();

		if (m_UndoHistory.Count == 0)
		{
			AddError(result.Validation, SquadValidationCode.UndoUnavailable);
			result.Status = SquadOperationStatus.Rejected;
			return result;
		}

		SquadHistoryEntry entry = m_UndoHistory[m_UndoHistory.Count - 1];
		result = RestoreHistory(entry, entry.Before, entry.MissionBefore, true);
		return result;
	}

	public SquadOperationResult Redo()
	{
		SquadOperationResult result = new SquadOperationResult();

		if (m_RedoHistory.Count == 0)
		{
			AddError(result.Validation, SquadValidationCode.RedoUnavailable);
			result.Status = SquadOperationStatus.Rejected;
			return result;
		}

		SquadHistoryEntry entry = m_RedoHistory[m_RedoHistory.Count - 1];
		result = RestoreHistory(entry, entry.After, entry.MissionAfter, false);
		return result;
	}

	private SquadValidationResult ValidateRequest(
		SquadRepository _repository,
		SquadOperationRequest _request,
		out List<UnitId> _normalized,
		out bool _noOp)
	{
		SquadValidationResult result = new SquadValidationResult();
		_normalized = NormalizeUnits(_request.Units);
		_noOp = false;

		if (_request.Kind == SquadOperationKind.Invalid)
		{
			AddError(result, SquadValidationCode.InvalidRequest);
			return result;
		}

		if (Context == SquadEditingContext.Battle)
		{
			if (_request.Kind == SquadOperationKind.CreateSquad && !m_Rules.AllowBattleSquadCreation)
				AddError(result, SquadValidationCode.BattleSquadCreationDisabled);
			else if (_request.Kind != SquadOperationKind.CreateSquad && !m_Rules.AllowBattleReorganization)
				AddError(result, SquadValidationCode.BattleReorganizationDisabled);
		}

		switch (_request.Kind)
		{
			case SquadOperationKind.CreateSquad:
				ValidateCreateSquad(_repository, _request, _normalized, result);
				break;

			case SquadOperationKind.MoveUnits:
				ValidateMoveUnits(_repository, _request, _normalized, result, ref _noOp);
				break;

			case SquadOperationKind.SwapUnits:
				ValidateSwapUnits(_repository, _request, result, ref _noOp);
				break;

			case SquadOperationKind.MoveUnitsToNewSubgroup:
				ValidateMoveUnitsToNewSubgroup(_repository, _request, _normalized, result, ref _noOp);
				break;

			case SquadOperationKind.MoveSubgroup:
				ValidateMoveSubgroup(_repository, _request, result, ref _noOp);
				break;

			case SquadOperationKind.MergeSquads:
				ValidateMergeSquads(_repository, _request, result, ref _noOp);
				break;

			case SquadOperationKind.DisbandSquad:
				ValidateDisbandSquad(_repository, _request, result);
				break;

			case SquadOperationKind.RemoveUnits:
				ValidateRemoveUnits(_repository, _normalized, result, ref _noOp);
				break;

			case SquadOperationKind.AddSubgroup:
				ValidateAddSubgroup(_repository, _request, result, ref _noOp);
				break;

			case SquadOperationKind.ReorderSubgroup:
				ValidateReorderSubgroup(_repository, _request, result, ref _noOp);
				break;

			case SquadOperationKind.AssignVehicle:
				ValidateAssignVehicle(_repository, _request, result, ref _noOp);
				break;

			case SquadOperationKind.UnassignVehicle:
				ValidateUnassignVehicle(_repository, _request, result, ref _noOp);
				break;

			case SquadOperationKind.SetDeployment:
				ValidateSetDeployment(_repository, _request, result, ref _noOp);
				break;

			case SquadOperationKind.SetIdentity:
				ValidateSetIdentity(_repository, _request, result, ref _noOp);
				break;

			case SquadOperationKind.AddUnitsToMission:
				ValidateAddUnitsToMission(_repository, _normalized, result, ref _noOp);
				break;

			case SquadOperationKind.RemoveUnitsFromMission:
				ValidateRemoveUnitsFromMission(_repository, _normalized, result, ref _noOp);
				break;

			case SquadOperationKind.AddVehicleToMission:
				ValidateAddVehicleToMission(_repository, _request.VehicleId, result, ref _noOp);
				break;

			case SquadOperationKind.RemoveVehicleFromMission:
				ValidateRemoveVehicleFromMission(_repository, _request.VehicleId, result, ref _noOp);
				break;

			case SquadOperationKind.AttachTransport:
				ValidateAttachTransport(_repository, _request, result, ref _noOp);
				break;

			case SquadOperationKind.DetachTransport:
				ValidateDetachTransport(_repository, _request, result, ref _noOp);
				break;

			case SquadOperationKind.AssignSeat:
				ValidateAssignSeat(_repository, _request, result, ref _noOp);
				break;

			case SquadOperationKind.ClearSeat:
				ValidateClearSeat(_repository, _request, result, ref _noOp);
				break;

			case SquadOperationKind.SetSubgroupIdentity:
				ValidateSetSubgroupIdentity(_repository, _request, result, ref _noOp);
				break;
		}

		return result;
	}

	private void ValidateCreateSquad(
		SquadRepository _repository,
		SquadOperationRequest _request,
		IReadOnlyList<UnitId> _units,
		SquadValidationResult _result)
	{
		CheckEditability(_units, _result);

		if (_request.VehicleId.IsEmpty)
			return;

		if (_repository.TryGetSquadForVehicle(_request.VehicleId, out SquadId owner))
		{
			AddError(
				_result,
				SquadValidationCode.VehicleReassignmentBlocked,
				owner,
				_vehicleId: _request.VehicleId);
			return;
		}

		CheckIncomingCapacity(
			_repository,
			null,
			_units.Count,
			_request.VehicleId,
			SquadValidationCode.NotEnoughVehicleSeats,
			_result,
			default);
	}

	private void ValidateMoveUnits(
		SquadRepository _repository,
		SquadOperationRequest _request,
		IReadOnlyList<UnitId> _units,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (_units.Count == 0)
		{
			_noOp = true;
			return;
		}

		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition targetSquad))
		{
			AddError(_result, SquadValidationCode.TargetSquadMissing, _squadId: _request.SquadId);
			return;
		}

		if (!_request.SubgroupId.IsEmpty)
		{
			SubgroupDefinition targetSubgroup = targetSquad.FindSubgroup(_request.SubgroupId);
			if (targetSubgroup == null)
			{
				AddError(_result, SquadValidationCode.TargetSubgroupMissing, targetSquad.Id, _request.SubgroupId);
				return;
			}

			int incomingCount = 0;
			int externalToSquadCount = 0;
			for (int i = 0; i < _units.Count; i++)
			{
				UnitId unitId = _units[i];
				bool inTargetSquad = _repository.TryGetMembership(unitId, out SquadMembership membership)
				                     && membership.SquadId == targetSquad.Id;
				if (!inTargetSquad)
					externalToSquadCount++;

				if (!inTargetSquad || membership.SubgroupId != targetSubgroup.Id)
					incomingCount++;
			}

			if (incomingCount == 0)
			{
				if (_request.InsertIndex < 0)
					_noOp = true;
				else
					CheckEditability(_units, _result);

				return;
			}

			CheckIncomingCapacity(
				_repository,
				targetSquad,
				externalToSquadCount,
				default,
				SquadValidationCode.NotEnoughVehicleSeats,
				_result,
				targetSquad.Id);

			for (int i = 0; i < _units.Count; i++)
			{
				UnitId unitId = _units[i];
				if (!_repository.TryGetMembership(unitId, out SquadMembership membership)
				    || membership.SquadId != targetSquad.Id
				    || membership.SubgroupId != targetSubgroup.Id)
				{
					CheckUnitEditability(unitId, _result);
				}
			}

			return;
		}

		int anyToAddCount = 0;
		for (int i = 0; i < _units.Count; i++)
		{
			UnitId unitId = _units[i];
			if (!_repository.TryGetMembership(unitId, out SquadMembership membership)
			    || membership.SquadId != targetSquad.Id)
			{
				anyToAddCount++;
				CheckUnitEditability(unitId, _result);
			}
		}

		if (anyToAddCount == 0)
		{
			_noOp = true;
			return;
		}

		CheckIncomingCapacity(
			_repository,
			targetSquad,
			anyToAddCount,
			default,
			SquadValidationCode.NotEnoughVehicleSeats,
			_result,
			targetSquad.Id);
	}

	private void ValidateSwapUnits(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (_request.Units.Count != 2)
		{
			AddError(_result, SquadValidationCode.InvalidRequest);
			return;
		}

		UnitId first = _request.Units[0];
		UnitId second = _request.Units[1];
		if (first.IsEmpty || second.IsEmpty)
		{
			AddError(_result, SquadValidationCode.InvalidRequest);
			return;
		}

		if (first == second)
		{
			_noOp = true;
			return;
		}

		for (int i = 0; i < 2; i++)
		{
			UnitId unitId = i == 0 ? first : second;
			if (!_repository.TryGetMembership(unitId, out SquadMembership membership))
			{
				AddError(_result, SquadValidationCode.UnitNotInSquad, _unitId: unitId);
				return;
			}

			SquadDefinition squad = _repository.GetSquad(membership.SquadId);
			if (squad == null)
			{
				AddError(_result, SquadValidationCode.TargetSquadMissing, membership.SquadId, _unitId: unitId);
				return;
			}

			if (squad.FindSubgroup(membership.SubgroupId) == null)
			{
				AddError(
					_result,
					SquadValidationCode.TargetSubgroupMissing,
					membership.SquadId,
					membership.SubgroupId,
					unitId);
				return;
			}
		}

		CheckUnitEditability(first, _result);
		CheckUnitEditability(second, _result);
	}

	private void ValidateMoveUnitsToNewSubgroup(
		SquadRepository _repository,
		SquadOperationRequest _request,
		IReadOnlyList<UnitId> _units,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (_units.Count == 0)
		{
			_noOp = true;
			return;
		}

		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition targetSquad))
		{
			AddError(_result, SquadValidationCode.TargetSquadMissing, _squadId: _request.SquadId);
			return;
		}

		CheckEditability(_units, _result);

		int externalCount = 0;
		for (int i = 0; i < _units.Count; i++)
		{
			if (!_repository.TryGetMembership(_units[i], out SquadMembership membership)
			    || membership.SquadId != targetSquad.Id)
			{
				externalCount++;
			}
		}

		CheckIncomingCapacity(
			_repository,
			targetSquad,
			externalCount,
			default,
			SquadValidationCode.NotEnoughVehicleSeats,
			_result,
			targetSquad.Id);
	}

	private void ValidateMoveSubgroup(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (!_repository.TryGetSubgroupOwner(_request.SubgroupId, out SquadId sourceSquadId))
		{
			AddError(_result, SquadValidationCode.SourceSquadMissing, _subgroupId: _request.SubgroupId);
			return;
		}

		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition targetSquad))
		{
			AddError(_result, SquadValidationCode.TargetSquadMissing, _squadId: _request.SquadId);
			return;
		}

		SquadDefinition sourceSquad = _repository.GetSquad(sourceSquadId);
		SubgroupDefinition subgroup = sourceSquad != null ? sourceSquad.FindSubgroup(_request.SubgroupId) : null;
		if (subgroup == null)
		{
			AddError(_result, SquadValidationCode.SourceSquadMissing, sourceSquadId, _request.SubgroupId);
			return;
		}

		for (int i = 0; i < subgroup.UnitIds.Count; i++)
			CheckUnitEditability(subgroup.UnitIds[i], _result);

		if (sourceSquadId != targetSquad.Id)
		{
			CheckIncomingCapacity(
				_repository,
				targetSquad,
				subgroup.UnitCount,
				default,
				SquadValidationCode.NotEnoughVehicleSeats,
				_result,
				targetSquad.Id);
		}

		if (sourceSquadId == targetSquad.Id)
		{
			int currentIndex = sourceSquad.IndexOfSubgroup(_request.SubgroupId);
			int clamped = Mathf.Clamp(_request.InsertIndex, 0, Mathf.Max(0, sourceSquad.SubgroupCount - 1));
			if (_request.InsertIndex < 0 || clamped == currentIndex)
				_noOp = true;
		}
	}

	private void ValidateMergeSquads(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (!_repository.TryGetSquad(_request.SourceSquadId, out SquadDefinition sourceSquad))
		{
			AddError(_result, SquadValidationCode.SourceSquadMissing, _squadId: _request.SourceSquadId);
			return;
		}

		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition targetSquad))
		{
			AddError(_result, SquadValidationCode.TargetSquadMissing, _squadId: _request.SquadId);
			return;
		}

		if (sourceSquad.Id == targetSquad.Id)
		{
			AddError(_result, SquadValidationCode.InvalidRequest, targetSquad.Id);
			return;
		}

		if (_repository.TryGetPassengerSquad(sourceSquad.Id, out _)
		    || _repository.TryGetPassengerSquad(targetSquad.Id, out _))
		{
			AddError(_result, SquadValidationCode.TransportHostDisbandBlocked, targetSquad.Id);
			return;
		}

		if (sourceSquad.TransportHostSquadId.HasValue || targetSquad.TransportHostSquadId.HasValue)
		{
			AddError(_result, SquadValidationCode.TransportGuestDisbandBlocked, targetSquad.Id);
			return;
		}

		if (sourceSquad.AssignedVehicle.HasValue && !_request.ReleaseSourceVehicle)
		{
			AddError(
				_result,
				SquadValidationCode.VehicleReassignmentBlocked,
				sourceSquad.Id,
				_vehicleId: sourceSquad.AssignedVehicle.Value);
			return;
		}

		for (int i = 0; i < sourceSquad.Subgroups.Count; i++)
		{
			SubgroupDefinition subgroup = sourceSquad.Subgroups[i];
			for (int j = 0; j < subgroup.UnitIds.Count; j++)
				CheckUnitEditability(subgroup.UnitIds[j], _result);
		}

		CheckIncomingCapacity(
			_repository,
			targetSquad,
			sourceSquad.UnitCount,
			default,
			SquadValidationCode.NotEnoughVehicleSeats,
			_result,
			targetSquad.Id);
	}

	private void ValidateDisbandSquad(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadValidationResult _result)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition squad))
		{
			AddError(_result, SquadValidationCode.TargetSquadMissing, _squadId: _request.SquadId);
			return;
		}

		if (_repository.TryGetPassengerSquad(squad.Id, out _))
		{
			AddError(_result, SquadValidationCode.TransportHostDisbandBlocked, squad.Id);
			return;
		}

		if (squad.TransportHostSquadId.HasValue)
		{
			AddError(_result, SquadValidationCode.TransportGuestDisbandBlocked, squad.Id);
			return;
		}

		for (int i = 0; i < squad.Subgroups.Count; i++)
		{
			SubgroupDefinition subgroup = squad.Subgroups[i];
			for (int j = 0; j < subgroup.UnitIds.Count; j++)
				CheckUnitEditability(subgroup.UnitIds[j], _result);
		}
	}

	private void ValidateRemoveUnits(
		SquadRepository _repository,
		IReadOnlyList<UnitId> _units,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (_units.Count == 0)
		{
			_noOp = true;
			return;
		}

		bool anyInSquad = false;
		for (int i = 0; i < _units.Count; i++)
		{
			UnitId unitId = _units[i];
			if (!_repository.TryGetMembership(unitId, out _))
				continue;

			anyInSquad = true;
			CheckUnitEditability(unitId, _result);
		}

		if (!anyInSquad)
			_noOp = true;
	}

	private void ValidateAddSubgroup(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition squad))
		{
			AddError(_result, SquadValidationCode.TargetSquadMissing, _squadId: _request.SquadId);
			return;
		}

		int nextCount = squad.SubgroupCount + 1;
		if (nextCount > m_Rules.MaxSubgroupsPerSquad)
		{
			AddError(
				_result,
				SquadValidationCode.SubgroupLimitExceeded,
				squad.Id,
				_actual: nextCount,
				_limit: m_Rules.MaxSubgroupsPerSquad);
		}
	}

	private void ValidateReorderSubgroup(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition squad))
		{
			AddError(_result, SquadValidationCode.TargetSquadMissing, _squadId: _request.SquadId);
			return;
		}

		int currentIndex = squad.IndexOfSubgroup(_request.SubgroupId);
		if (currentIndex < 0)
		{
			AddError(_result, SquadValidationCode.TargetSubgroupMissing, squad.Id, _request.SubgroupId);
			return;
		}

		int clamped = Mathf.Clamp(_request.InsertIndex, 0, Mathf.Max(0, squad.SubgroupCount - 1));
		if (clamped == currentIndex)
			_noOp = true;
	}

	private bool ExecuteCore(
		SquadRepository _repository,
		MissionRosterState _missionRoster,
		SquadOperationRequest _request,
		IReadOnlyList<UnitId> _units,
		SquadExecutionReport _report)
	{
		switch (_request.Kind)
		{
			case SquadOperationKind.CreateSquad:
				ExecuteCreateSquad(_repository, _request, _units, _report);
				break;

			case SquadOperationKind.MoveUnits:
				ExecuteMoveUnits(_repository, _request, _units, _report);
				break;

			case SquadOperationKind.SwapUnits:
				ExecuteSwapUnits(_repository, _units, _report);
				break;

			case SquadOperationKind.MoveUnitsToNewSubgroup:
				ExecuteMoveUnitsToNewSubgroup(_repository, _request, _units, _report);
				break;

			case SquadOperationKind.MoveSubgroup:
				ExecuteMoveSubgroup(_repository, _request, _report);
				break;

			case SquadOperationKind.MergeSquads:
				ExecuteMergeSquads(_repository, _request, _report);
				break;

			case SquadOperationKind.DisbandSquad:
				ExecuteDisbandSquad(_repository, _request, _report);
				break;

			case SquadOperationKind.RemoveUnits:
				ExecuteRemoveUnits(_repository, _units, _report);
				break;

			case SquadOperationKind.AddSubgroup:
				ExecuteAddSubgroup(_repository, _request, _report);
				break;

			case SquadOperationKind.ReorderSubgroup:
				ExecuteReorderSubgroup(_repository, _request, _report);
				break;

			case SquadOperationKind.AssignVehicle:
				ExecuteAssignVehicle(_repository, _request, _report);
				break;

			case SquadOperationKind.UnassignVehicle:
				ExecuteUnassignVehicle(_repository, _request, _report);
				break;

			case SquadOperationKind.SetDeployment:
				ExecuteSetDeployment(_repository, _request, _report);
				break;

			case SquadOperationKind.SetIdentity:
				ExecuteSetIdentity(_repository, _request, _report);
				break;

			case SquadOperationKind.AddUnitsToMission:
				ExecuteAddUnitsToMission(_missionRoster, _units, _report);
				break;

			case SquadOperationKind.RemoveUnitsFromMission:
				ExecuteRemoveUnitsFromMission(_repository, _missionRoster, _units, _report);
				break;

			case SquadOperationKind.AddVehicleToMission:
				ExecuteAddVehicleToMission(_missionRoster, _request.VehicleId, _report);
				break;

			case SquadOperationKind.RemoveVehicleFromMission:
				ExecuteRemoveVehicleFromMission(_repository, _missionRoster, _request.VehicleId, _report);
				break;

			case SquadOperationKind.AttachTransport:
				ExecuteAttachTransport(_repository, _request, _report);
				break;

			case SquadOperationKind.DetachTransport:
				ExecuteDetachTransport(_repository, _request, _report);
				break;

			case SquadOperationKind.AssignSeat:
				ExecuteAssignSeat(_repository, _request, _report);
				break;

			case SquadOperationKind.ClearSeat:
				ExecuteClearSeat(_repository, _request, _report);
				break;

			case SquadOperationKind.SetSubgroupIdentity:
				ExecuteSetSubgroupIdentity(_repository, _request, _report);
				break;

			default:
				_report.Fail(SquadValidationCode.InvalidRequest);
				break;
		}

		if (_missionRoster != null && _report.Success && !_report.NoOp)
			SyncMissionRosterWithRepository(_repository, _missionRoster);

		return _report.Success;
	}

	private static void SyncMissionRosterWithRepository(
		SquadRepository _repository,
		MissionRosterState _missionRoster)
	{
		_missionRoster?.SyncWithRepository(_repository);
	}

	private void ExecuteAddUnitsToMission(
		MissionRosterState _missionRoster,
		IReadOnlyList<UnitId> _units,
		SquadExecutionReport _report)
	{
		if (_missionRoster == null)
		{
			_report.Fail(SquadValidationCode.InvalidRequest);
			return;
		}

		bool changed = false;
		for (int i = 0; i < _units.Count; i++)
			changed |= _missionRoster.AddUnit(_units[i]);

		if (!changed)
		{
			_report.NoOp = true;
			return;
		}

		_report.Touch(default);
	}

	private void ExecuteRemoveUnitsFromMission(
		SquadRepository _repository,
		MissionRosterState _missionRoster,
		IReadOnlyList<UnitId> _units,
		SquadExecutionReport _report)
	{
		if (_missionRoster == null || _units == null || _units.Count == 0)
		{
			_report.NoOp = true;
			return;
		}

		HashSet<SquadId> sourceSquads = CollectSourceSquads(_repository, _units);
		bool changed = false;

		for (int i = 0; i < _units.Count; i++)
		{
			_repository.TryRemoveUnit(_units[i]);
			changed |= _missionRoster.RemoveUnit(_units[i]);
		}

		if (!changed)
		{
			_report.NoOp = true;
			return;
		}

		CleanupSources(_repository, sourceSquads, _report);
		_report.Touch(default);
	}

	private void ExecuteAddVehicleToMission(
		MissionRosterState _missionRoster,
		VehicleId _vehicleId,
		SquadExecutionReport _report)
	{
		if (_missionRoster == null || _vehicleId.IsEmpty)
		{
			_report.Fail(SquadValidationCode.InvalidRequest);
			return;
		}

		if (!_missionRoster.AddVehicle(_vehicleId))
		{
			_report.NoOp = true;
			return;
		}

		_report.Touch(default);
	}

	private void ExecuteRemoveVehicleFromMission(
		SquadRepository _repository,
		MissionRosterState _missionRoster,
		VehicleId _vehicleId,
		SquadExecutionReport _report)
	{
		if (_missionRoster == null || _vehicleId.IsEmpty)
		{
			_report.Fail(SquadValidationCode.InvalidRequest);
			return;
		}

		if (!_missionRoster.RemoveVehicle(_vehicleId))
		{
			_report.NoOp = true;
			return;
		}

		_report.Touch(default);
	}

	private static void SetPreviewMission(SquadOperationPreview _preview, MissionRosterState _mission)
	{
		if (_preview == null)
			return;

		if (_mission == null)
		{
			_preview.MissionUnitIds = System.Array.Empty<UnitId>();
			_preview.MissionVehicleIds = System.Array.Empty<VehicleId>();
			return;
		}

		UnitId[] units = new UnitId[_mission.UnitCount];
		for (int i = 0; i < units.Length; i++)
			units[i] = _mission.MissionUnitIds[i];

		VehicleId[] vehicles = new VehicleId[_mission.VehicleCount];
		for (int i = 0; i < vehicles.Length; i++)
			vehicles[i] = _mission.MissionVehicleIds[i];

		_preview.MissionUnitIds = units;
		_preview.MissionVehicleIds = vehicles;
	}

	private static void ValidateMissionInvariants(
		SquadRepository _repository,
		MissionRosterState _missionRoster,
		SquadValidationResult _result)
	{
		if (_repository == null || _missionRoster == null)
			return;

		for (int i = 0; i < _repository.Order.Count; i++)
		{
			SquadDefinition squad = _repository.GetSquad(_repository.Order[i]);
			if (squad == null)
				continue;

			for (int j = 0; j < squad.Subgroups.Count; j++)
			{
				SubgroupDefinition subgroup = squad.Subgroups[j];
				for (int k = 0; k < subgroup.UnitIds.Count; k++)
				{
					UnitId unitId = subgroup.UnitIds[k];
					if (!_missionRoster.ContainsUnit(unitId))
					{
						AddError(
							_result,
							SquadValidationCode.MissionInvariantViolation,
							squad.Id,
							subgroup.Id,
							unitId);
					}
				}
			}

			if (squad.AssignedVehicle.HasValue
			    && !_missionRoster.ContainsVehicle(squad.AssignedVehicle.Value))
			{
				AddError(
					_result,
					SquadValidationCode.MissionInvariantViolation,
					squad.Id,
					_vehicleId: squad.AssignedVehicle.Value);
			}
		}
	}

	private void ExecuteCreateSquad(
		SquadRepository _repository,
		SquadOperationRequest _request,
		IReadOnlyList<UnitId> _units,
		SquadExecutionReport _report)
	{
		PlacementPlan plan = BuildPlacementPlan(_repository, _units, default, false, null);
		if (!plan.Success)
		{
			AddPlanFailure(_report, plan);
			return;
		}

		SquadDefinition squad = _repository.AddSquad(_request.DisplayNumber);
		if (squad == null)
		{
			_report.Fail(SquadValidationCode.InvalidRequest);
			return;
		}

		_report.Touch(squad.Id);
		squad.Deployment = m_Rules.DefaultDeploymentMode;

		if (!_request.VehicleId.IsEmpty
		    && !_repository.TryAssignVehicle(squad.Id, _request.VehicleId))
		{
			_report.Fail(
				SquadValidationCode.VehicleReassignmentBlocked,
				squad.Id,
				_vehicleId: _request.VehicleId);
			return;
		}

		int subgroupIndex = 0;
		for (int i = 0; i < plan.BlockSubgroups.Count; i++)
		{
			if (!_repository.TryMoveSubgroup(plan.BlockSubgroups[i], squad.Id, subgroupIndex++))
			{
				_report.Fail(SquadValidationCode.InvalidRequest, squad.Id, plan.BlockSubgroups[i]);
				return;
			}
		}

		for (int i = 0; i < plan.PackedGroups.Count; i++)
		{
			SubgroupDefinition subgroup = _repository.AddSubgroup(squad.Id);
			if (subgroup == null)
			{
				_report.Fail(SquadValidationCode.InvalidRequest, squad.Id);
				return;
			}

			List<UnitId> group = plan.PackedGroups[i];
			for (int j = 0; j < group.Count; j++)
			{
				if (!PlaceUnit(_repository, group[j], squad.Id, subgroup.Id, -1))
				{
					_report.Fail(SquadValidationCode.InvalidRequest, squad.Id, subgroup.Id, group[j]);
					return;
				}
			}
		}

		if (squad.AssignedVehicle.HasValue)
		{
			squad.Deployment = DeploymentMode.Embarked;
			if (!SeatUnseatedTransportUnits(_repository, squad, _report))
				return;
		}

		squad.Lifecycle = squad.UnitCount > 0 ? SquadLifecycleState.Active : SquadLifecycleState.Draft;
		CleanupSources(_repository, plan.SourceSquads, _report);
	}

	private void ExecuteMoveUnits(
		SquadRepository _repository,
		SquadOperationRequest _request,
		IReadOnlyList<UnitId> _units,
		SquadExecutionReport _report)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition targetSquad))
		{
			_report.Fail(SquadValidationCode.TargetSquadMissing, _request.SquadId);
			return;
		}

		if (!_request.SubgroupId.IsEmpty)
		{
			SubgroupDefinition targetSubgroup = targetSquad.FindSubgroup(_request.SubgroupId);
			if (targetSubgroup == null)
			{
				_report.Fail(SquadValidationCode.TargetSubgroupMissing, targetSquad.Id, _request.SubgroupId);
				return;
			}

			List<UnitId> incoming = new List<UnitId>(_units.Count);
			for (int i = 0; i < _units.Count; i++)
			{
				UnitId unitId = _units[i];
				if (!_repository.TryGetMembership(unitId, out SquadMembership membership)
				    || membership.SquadId != targetSquad.Id
				    || membership.SubgroupId != targetSubgroup.Id)
				{
					incoming.Add(unitId);
				}
			}

			if (incoming.Count == 0)
			{
				if (_request.InsertIndex < 0)
				{
					_report.NoOp = true;
					return;
				}

				ReorderUnitsInSubgroup(targetSubgroup, _units, _request.InsertIndex);
				_report.Touch(targetSquad.Id);
				SetActive(targetSquad);
				return;
			}

			int totalCount = targetSubgroup.UnitCount + incoming.Count;
			if (totalCount > m_Rules.MaxUnitsPerSubgroup)
			{
				_report.Fail(
					SquadValidationCode.SubgroupUnitCapacityExceeded,
					targetSquad.Id,
					targetSubgroup.Id,
					_actual: totalCount,
					_limit: m_Rules.MaxUnitsPerSubgroup);
				return;
			}

			HashSet<SquadId> sourceSquads = CollectSourceSquads(_repository, incoming);
			int insertIndex = _request.InsertIndex < 0
				? targetSubgroup.UnitCount
				: Mathf.Clamp(_request.InsertIndex, 0, targetSubgroup.UnitCount);

			for (int i = 0; i < incoming.Count; i++)
			{
				if (!PlaceUnit(_repository, incoming[i], targetSquad.Id, targetSubgroup.Id, insertIndex + i))
				{
					_report.Fail(SquadValidationCode.InvalidRequest, targetSquad.Id, targetSubgroup.Id, incoming[i]);
					return;
				}
			}

			if (!SeatUnseatedTransportUnits(_repository, targetSquad, _report))
				return;

			_report.Touch(targetSquad.Id);
			SetActive(targetSquad);
			CleanupSources(_repository, sourceSquads, _report);
			return;
		}

		PlacementPlan plan = BuildPlacementPlan(_repository, _units, targetSquad.Id, true, targetSquad);
		if (!plan.Success)
		{
			AddPlanFailure(_report, plan);
			return;
		}

		if (plan.NewSubgroupCount == 0)
		{
			_report.NoOp = true;
			return;
		}

		int subgroupIndex = _request.InsertIndex < 0
			? targetSquad.SubgroupCount
			: Mathf.Clamp(_request.InsertIndex, 0, targetSquad.SubgroupCount);

		for (int i = 0; i < plan.BlockSubgroups.Count; i++)
		{
			if (!_repository.TryMoveSubgroup(plan.BlockSubgroups[i], targetSquad.Id, subgroupIndex++))
			{
				_report.Fail(SquadValidationCode.InvalidRequest, targetSquad.Id, plan.BlockSubgroups[i]);
				return;
			}
		}

		for (int i = 0; i < plan.PackedGroups.Count; i++)
		{
			SubgroupDefinition subgroup = _repository.AddSubgroup(targetSquad.Id);
			if (subgroup == null)
			{
				_report.Fail(SquadValidationCode.InvalidRequest, targetSquad.Id);
				return;
			}

			List<UnitId> group = plan.PackedGroups[i];
			for (int j = 0; j < group.Count; j++)
			{
				if (!PlaceUnit(_repository, group[j], targetSquad.Id, subgroup.Id, -1))
				{
					_report.Fail(SquadValidationCode.InvalidRequest, targetSquad.Id, subgroup.Id, group[j]);
					return;
				}
			}
		}

		if (!SeatUnseatedTransportUnits(_repository, targetSquad, _report))
			return;

		_report.Touch(targetSquad.Id);
		SetActive(targetSquad);
		CleanupSources(_repository, plan.SourceSquads, _report);
	}

	private void ExecuteSwapUnits(
		SquadRepository _repository,
		IReadOnlyList<UnitId> _units,
		SquadExecutionReport _report)
	{
		if (_units.Count < 2)
		{
			_report.NoOp = true;
			return;
		}

		if (_units.Count != 2)
		{
			_report.Fail(SquadValidationCode.InvalidRequest);
			return;
		}

		UnitId unitA = _units[0];
		UnitId unitB = _units[1];
		if (unitA == unitB)
		{
			_report.NoOp = true;
			return;
		}

		if (!_repository.TryGetMembership(unitA, out SquadMembership membershipA)
		    || !_repository.TryGetMembership(unitB, out SquadMembership membershipB))
		{
			_report.Fail(SquadValidationCode.UnitNotInSquad, _unitId: unitA);
			return;
		}

		if (!_repository.TrySwapUnits(unitA, unitB))
		{
			_report.Fail(
				SquadValidationCode.InvalidRequest,
				membershipA.SquadId,
				membershipA.SubgroupId,
				unitA);
			return;
		}

		if (membershipA.SquadId != membershipB.SquadId)
		{
			SquadId hostA = ResolveVehicleHost(_repository, membershipA.SquadId);
			SquadId hostB = ResolveVehicleHost(_repository, membershipB.SquadId);
			if (!hostA.IsEmpty
			    && !SeatUnseatedTransportUnits(_repository, _repository.GetSquad(hostA), _report))
			{
				return;
			}

			if (!hostB.IsEmpty
			    && hostB != hostA
			    && !SeatUnseatedTransportUnits(_repository, _repository.GetSquad(hostB), _report))
			{
				return;
			}

			if (!hostA.IsEmpty)
				_report.Touch(hostA);
			if (!hostB.IsEmpty)
				_report.Touch(hostB);
		}

		_report.Touch(membershipA.SquadId);
		_report.Touch(membershipB.SquadId);
		SetActive(_repository.GetSquad(membershipA.SquadId));
		SetActive(_repository.GetSquad(membershipB.SquadId));
	}

	private static SquadId ResolveVehicleHost(SquadRepository _repository, SquadId _squadId)
	{
		SquadDefinition squad = _repository.GetSquad(_squadId);
		if (squad == null)
			return default;

		if (squad.AssignedVehicle.HasValue)
			return squad.Id;

		if (_repository.TryGetTransportHost(_squadId, out SquadId hostId))
		{
			SquadDefinition host = _repository.GetSquad(hostId);
			if (host != null && host.AssignedVehicle.HasValue)
				return host.Id;
		}

		return default;
	}

	private void ExecuteMoveUnitsToNewSubgroup(
		SquadRepository _repository,
		SquadOperationRequest _request,
		IReadOnlyList<UnitId> _units,
		SquadExecutionReport _report)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition targetSquad))
		{
			_report.Fail(SquadValidationCode.TargetSquadMissing, _request.SquadId);
			return;
		}

		if (_units.Count == 0)
		{
			_report.NoOp = true;
			return;
		}

		if (_units.Count > m_Rules.MaxUnitsPerSubgroup)
		{
			_report.Fail(
				SquadValidationCode.SubgroupUnitCapacityExceeded,
				targetSquad.Id,
				_actual: _units.Count,
				_limit: m_Rules.MaxUnitsPerSubgroup);
			return;
		}

		if (targetSquad.SubgroupCount + 1 > m_Rules.MaxSubgroupsPerSquad)
		{
			_report.Fail(
				SquadValidationCode.SubgroupLimitExceeded,
				targetSquad.Id,
				_actual: targetSquad.SubgroupCount + 1,
				_limit: m_Rules.MaxSubgroupsPerSquad);
			return;
		}

		int externalUnitCount = 0;
		for (int i = 0; i < _units.Count; i++)
		{
			if (!_repository.TryGetMembership(_units[i], out SquadMembership membership)
			    || membership.SquadId != targetSquad.Id)
			{
				externalUnitCount++;
			}
		}

		if (targetSquad.UnitCount + externalUnitCount > m_Rules.MaxUnitsPerSquad)
		{
			_report.Fail(
				SquadValidationCode.SquadUnitLimitExceeded,
				targetSquad.Id,
				_actual: targetSquad.UnitCount + externalUnitCount,
				_limit: m_Rules.MaxUnitsPerSquad);
			return;
		}

		HashSet<SquadId> sourceSquads = CollectSourceSquads(_repository, _units);
		SubgroupDefinition subgroup = _repository.AddSubgroup(targetSquad.Id);
		if (subgroup == null)
		{
			_report.Fail(SquadValidationCode.InvalidRequest, targetSquad.Id);
			return;
		}

		for (int i = 0; i < _units.Count; i++)
		{
			if (!PlaceUnit(_repository, _units[i], targetSquad.Id, subgroup.Id, -1))
			{
				_report.Fail(SquadValidationCode.InvalidRequest, targetSquad.Id, subgroup.Id, _units[i]);
				return;
			}
		}

		if (_request.InsertIndex >= 0)
		{
			int targetIndex = Mathf.Clamp(_request.InsertIndex, 0, Mathf.Max(0, targetSquad.SubgroupCount - 1));
			_repository.MoveSubgroup(targetSquad.Id, subgroup.Id, targetIndex);
		}

		if (!SeatUnseatedTransportUnits(_repository, targetSquad, _report))
			return;

		_report.Touch(targetSquad.Id);
		SetActive(targetSquad);
		CleanupSources(_repository, sourceSquads, _report);
	}

	private void ExecuteMoveSubgroup(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadExecutionReport _report)
	{
		if (!_repository.TryGetSubgroupOwner(_request.SubgroupId, out SquadId sourceSquadId))
		{
			_report.Fail(SquadValidationCode.SourceSquadMissing, _subgroupId: _request.SubgroupId);
			return;
		}

		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition targetSquad))
		{
			_report.Fail(SquadValidationCode.TargetSquadMissing, _request.SquadId);
			return;
		}

		SquadDefinition sourceSquad = _repository.GetSquad(sourceSquadId);
		SubgroupDefinition subgroup = sourceSquad != null ? sourceSquad.FindSubgroup(_request.SubgroupId) : null;
		if (subgroup == null)
		{
			_report.Fail(SquadValidationCode.SourceSquadMissing, sourceSquadId, _request.SubgroupId);
			return;
		}

		if (sourceSquad.Id == targetSquad.Id)
		{
			int currentIndex = sourceSquad.IndexOfSubgroup(_request.SubgroupId);
			int clamped = Mathf.Clamp(_request.InsertIndex, 0, Mathf.Max(0, sourceSquad.SubgroupCount - 1));
			if (_request.InsertIndex < 0 || clamped == currentIndex)
			{
				_report.NoOp = true;
				return;
			}

			_repository.MoveSubgroup(targetSquad.Id, _request.SubgroupId, clamped);
			_report.Touch(targetSquad.Id);
			return;
		}

		if (targetSquad.SubgroupCount + 1 > m_Rules.MaxSubgroupsPerSquad)
		{
			_report.Fail(
				SquadValidationCode.SubgroupLimitExceeded,
				targetSquad.Id,
				_actual: targetSquad.SubgroupCount + 1,
				_limit: m_Rules.MaxSubgroupsPerSquad);
			return;
		}

		if (targetSquad.UnitCount + subgroup.UnitCount > m_Rules.MaxUnitsPerSquad)
		{
			_report.Fail(
				SquadValidationCode.SquadUnitLimitExceeded,
				targetSquad.Id,
				_actual: targetSquad.UnitCount + subgroup.UnitCount,
				_limit: m_Rules.MaxUnitsPerSquad);
			return;
		}

		int insertIndex = _request.InsertIndex < 0
			? targetSquad.SubgroupCount
			: Mathf.Clamp(_request.InsertIndex, 0, targetSquad.SubgroupCount);

		if (!_repository.TryMoveSubgroup(_request.SubgroupId, targetSquad.Id, insertIndex))
		{
			_report.Fail(SquadValidationCode.InvalidRequest, targetSquad.Id, _request.SubgroupId);
			return;
		}

		for (int i = 0; i < subgroup.UnitIds.Count; i++)
			_repository.VehicleSeats.ClearUnit(subgroup.UnitIds[i]);

		if (!SeatUnseatedTransportUnits(_repository, targetSquad, _report))
			return;

		_report.Touch(sourceSquad.Id);
		_report.Touch(targetSquad.Id);
		SetActive(targetSquad);
		CleanupSources(_repository, new[] { sourceSquad.Id }, _report);
	}

	private void ExecuteMergeSquads(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadExecutionReport _report)
	{
		if (!_repository.TryGetSquad(_request.SourceSquadId, out SquadDefinition sourceSquad))
		{
			_report.Fail(SquadValidationCode.SourceSquadMissing, _request.SourceSquadId);
			return;
		}

		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition targetSquad))
		{
			_report.Fail(SquadValidationCode.TargetSquadMissing, _request.SquadId);
			return;
		}

		if (sourceSquad.Id == targetSquad.Id)
		{
			_report.Fail(SquadValidationCode.InvalidRequest, targetSquad.Id);
			return;
		}

		if (sourceSquad.AssignedVehicle.HasValue && !_request.ReleaseSourceVehicle)
		{
			_report.Fail(
				SquadValidationCode.VehicleReassignmentBlocked,
				sourceSquad.Id,
				_vehicleId: sourceSquad.AssignedVehicle.Value);
			return;
		}

		if (targetSquad.SubgroupCount + sourceSquad.SubgroupCount > m_Rules.MaxSubgroupsPerSquad)
		{
			_report.Fail(
				SquadValidationCode.SubgroupLimitExceeded,
				targetSquad.Id,
				_actual: targetSquad.SubgroupCount + sourceSquad.SubgroupCount,
				_limit: m_Rules.MaxSubgroupsPerSquad);
			return;
		}

		if (targetSquad.UnitCount + sourceSquad.UnitCount > m_Rules.MaxUnitsPerSquad)
		{
			_report.Fail(
				SquadValidationCode.SquadUnitLimitExceeded,
				targetSquad.Id,
				_actual: targetSquad.UnitCount + sourceSquad.UnitCount,
				_limit: m_Rules.MaxUnitsPerSquad);
			return;
		}

		if (_request.ReleaseSourceVehicle)
			_repository.TryUnassignVehicle(sourceSquad.Id);

		List<SubgroupId> groupedIds = new List<SubgroupId>(sourceSquad.SubgroupCount);
		for (int i = 0; i < sourceSquad.Subgroups.Count; i++)
		{
			SubgroupDefinition sourceSubgroup = sourceSquad.Subgroups[i];
			groupedIds.Add(sourceSubgroup.Id);
			for (int j = 0; j < sourceSubgroup.UnitIds.Count; j++)
				_repository.VehicleSeats.ClearUnit(sourceSubgroup.UnitIds[j]);
		}

		int insertIndex = targetSquad.SubgroupCount;
		for (int i = 0; i < groupedIds.Count; i++)
		{
			if (!_repository.TryMoveSubgroup(groupedIds[i], targetSquad.Id, insertIndex++))
			{
				_report.Fail(SquadValidationCode.InvalidRequest, targetSquad.Id, groupedIds[i]);
				return;
			}
		}

		_repository.RemoveSquad(sourceSquad.Id);

		if (!SeatUnseatedTransportUnits(_repository, targetSquad, _report))
			return;

		_report.Touch(sourceSquad.Id);
		_report.Touch(targetSquad.Id);
		SetActive(targetSquad);
	}

	private void ExecuteDisbandSquad(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadExecutionReport _report)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition squad))
		{
			_report.Fail(SquadValidationCode.TargetSquadMissing, _request.SquadId);
			return;
		}

		_repository.RemoveSquad(squad.Id);
		_report.Touch(squad.Id);
	}

	private void ExecuteRemoveUnits(
		SquadRepository _repository,
		IReadOnlyList<UnitId> _units,
		SquadExecutionReport _report)
	{
		if (_units.Count == 0)
		{
			_report.NoOp = true;
			return;
		}

		HashSet<SquadId> sourceSquads = CollectSourceSquads(_repository, _units);
		if (sourceSquads.Count == 0)
		{
			_report.NoOp = true;
			return;
		}

		for (int i = 0; i < _units.Count; i++)
			_repository.TryRemoveUnit(_units[i]);

		CleanupSources(_repository, sourceSquads, _report);
	}

	private void ExecuteAddSubgroup(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadExecutionReport _report)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition squad))
		{
			_report.Fail(SquadValidationCode.TargetSquadMissing, _request.SquadId);
			return;
		}

		SubgroupDefinition subgroup = _repository.AddSubgroup(squad.Id);
		if (subgroup == null)
		{
			_report.Fail(SquadValidationCode.InvalidRequest, squad.Id);
			return;
		}

		if (_request.InsertIndex >= 0)
			_repository.MoveSubgroup(squad.Id, subgroup.Id, _request.InsertIndex);

		_report.Touch(squad.Id);
	}

	private void ExecuteReorderSubgroup(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadExecutionReport _report)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition squad))
		{
			_report.Fail(SquadValidationCode.TargetSquadMissing, _request.SquadId);
			return;
		}

		int currentIndex = squad.IndexOfSubgroup(_request.SubgroupId);
		if (currentIndex < 0)
		{
			_report.Fail(SquadValidationCode.TargetSubgroupMissing, squad.Id, _request.SubgroupId);
			return;
		}

		int clamped = Mathf.Clamp(_request.InsertIndex, 0, Mathf.Max(0, squad.SubgroupCount - 1));
		if (clamped == currentIndex)
		{
			_report.NoOp = true;
			return;
		}

		_repository.MoveSubgroup(squad.Id, _request.SubgroupId, clamped);
		_report.Touch(squad.Id);
	}

	private void ValidateAddUnitsToMission(
		SquadRepository _repository,
		IReadOnlyList<UnitId> _units,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (m_MissionRoster == null)
		{
			AddError(_result, SquadValidationCode.InvalidRequest);
			return;
		}

		if (_units.Count == 0)
		{
			_noOp = true;
			return;
		}

		List<UnitId> toAdd = new List<UnitId>(_units.Count);
		for (int i = 0; i < _units.Count; i++)
		{
			if (!m_MissionRoster.ContainsUnit(_units[i]))
				toAdd.Add(_units[i]);
		}

		if (toAdd.Count == 0)
		{
			_noOp = true;
			return;
		}

		for (int i = 0; i < toAdd.Count; i++)
		{
			if (!_repository.ContainsUnit(toAdd[i]))
			{
				AddError(_result, SquadValidationCode.UnitNotInSquad, _unitId: toAdd[i]);
				continue;
			}

			CheckUnitEditability(toAdd[i], _result);
		}
	}

	private void ValidateRemoveUnitsFromMission(
		SquadRepository _repository,
		IReadOnlyList<UnitId> _units,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (m_MissionRoster == null)
		{
			AddError(_result, SquadValidationCode.InvalidRequest);
			return;
		}

		if (_units.Count == 0)
		{
			_noOp = true;
			return;
		}

		bool any = false;
		for (int i = 0; i < _units.Count; i++)
		{
			UnitId unitId = _units[i];
			bool inMission = m_MissionRoster.ContainsUnit(unitId);
			bool inSquad = _repository.TryGetMembership(unitId, out _);
			if (!inMission && !inSquad)
				continue;

			any = true;
			CheckUnitEditability(unitId, _result);
		}

		if (!any)
			_noOp = true;
	}

	private void ValidateAddVehicleToMission(
		SquadRepository _repository,
		VehicleId _vehicleId,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (m_MissionRoster == null || _vehicleId.IsEmpty)
		{
			AddError(_result, SquadValidationCode.InvalidRequest);
			return;
		}

		if (!_repository.TryGetSquadForVehicle(_vehicleId, out _))
		{
			AddError(_result, SquadValidationCode.VehicleNotAssignedToSquad, _vehicleId: _vehicleId);
			return;
		}

		if (m_MissionRoster.ContainsVehicle(_vehicleId))
			_noOp = true;
	}

	private void ValidateRemoveVehicleFromMission(
		SquadRepository _repository,
		VehicleId _vehicleId,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (m_MissionRoster == null || _vehicleId.IsEmpty)
		{
			AddError(_result, SquadValidationCode.InvalidRequest);
			return;
		}

		if (!m_MissionRoster.ContainsVehicle(_vehicleId))
		{
			_noOp = true;
			return;
		}

		if (_repository.TryGetSquadForVehicle(_vehicleId, out SquadId owner))
		{
			AddError(
				_result,
				SquadValidationCode.VehicleAssignedToSquad,
				owner,
				_vehicleId: _vehicleId);
		}
	}
	private void ValidateAssignVehicle(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition squad))
		{
			AddError(_result, SquadValidationCode.TargetSquadMissing, _squadId: _request.SquadId);
			return;
		}

		if (_request.VehicleId.IsEmpty)
		{
			AddError(_result, SquadValidationCode.InvalidRequest, squad.Id);
			return;
		}

		if (squad.TransportHostSquadId.HasValue)
		{
			AddError(_result, SquadValidationCode.TransportGuestHasVehicle, squad.Id);
			return;
		}

		CheckIncomingCapacity(
			_repository,
			squad,
			0,
			_request.VehicleId,
			SquadValidationCode.NotEnoughVehicleSeats,
			_result,
			squad.Id);

		if (_repository.TryGetSquadForVehicle(_request.VehicleId, out SquadId owner) && owner != squad.Id)
		{
			AddError(
				_result,
				SquadValidationCode.VehicleReassignmentBlocked,
				squad.Id,
				_vehicleId: _request.VehicleId);
			return;
		}

		if (squad.AssignedVehicle.HasValue
		    && squad.AssignedVehicle.Value == _request.VehicleId)
		{
			_noOp = true;
			return;
		}

		for (int i = 0; i < squad.Subgroups.Count; i++)
		{
			SubgroupDefinition subgroup = squad.Subgroups[i];
			for (int j = 0; j < subgroup.UnitIds.Count; j++)
				CheckUnitEditability(subgroup.UnitIds[j], _result);
		}
	}

	private void ValidateUnassignVehicle(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition squad))
		{
			AddError(_result, SquadValidationCode.TargetSquadMissing, _squadId: _request.SquadId);
			return;
		}

		if (!squad.AssignedVehicle.HasValue)
		{
			_noOp = true;
			return;
		}

		for (int i = 0; i < squad.Subgroups.Count; i++)
		{
			SubgroupDefinition subgroup = squad.Subgroups[i];
			for (int j = 0; j < subgroup.UnitIds.Count; j++)
				CheckUnitEditability(subgroup.UnitIds[j], _result);
		}
	}

	private void ValidateSetDeployment(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition squad))
		{
			AddError(_result, SquadValidationCode.TargetSquadMissing, _squadId: _request.SquadId);
			return;
		}

		if (squad.Deployment == _request.Deployment)
			_noOp = true;
	}

	private void ValidateSetIdentity(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition squad))
		{
			AddError(_result, SquadValidationCode.TargetSquadMissing, _squadId: _request.SquadId);
			return;
		}

		if (_request.DisplayNumber < 1)
		{
			AddError(_result, SquadValidationCode.InvalidRequest, _squadId: _request.SquadId);
			return;
		}

		for (int i = 0; i < _repository.Order.Count; i++)
		{
			SquadDefinition other = _repository.GetSquad(_repository.Order[i]);
			if (other != null
			    && other.Id != squad.Id
			    && other.DisplayNumber == _request.DisplayNumber)
			{
				AddError(
					_result,
					SquadValidationCode.DuplicateDisplayNumber,
					_squadId: _request.SquadId,
					_actual: _request.DisplayNumber);
				return;
			}
		}

		string name = _request.DisplayName ?? string.Empty;
		if (squad.DisplayNumber == _request.DisplayNumber
		    && string.Equals(squad.DisplayName ?? string.Empty, name, System.StringComparison.Ordinal))
		{
			_noOp = true;
		}
	}

	private void ValidateAttachTransport(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition host))
		{
			AddError(_result, SquadValidationCode.TransportHostMissing, _squadId: _request.SquadId);
			return;
		}

		if (!_repository.TryGetSquad(_request.SourceSquadId, out SquadDefinition guest))
		{
			AddError(_result, SquadValidationCode.TransportGuestMissing, _squadId: _request.SourceSquadId);
			return;
		}

		if (host.Id == guest.Id)
		{
			AddError(_result, SquadValidationCode.InvalidRequest, host.Id);
			return;
		}

		if (!host.AssignedVehicle.HasValue)
		{
			AddError(_result, SquadValidationCode.TransportHostHasNoVehicle, host.Id);
			return;
		}

		if (host.TransportHostSquadId.HasValue)
		{
			AddError(_result, SquadValidationCode.TransportCycle, host.Id);
			return;
		}

		if (_repository.TryGetPassengerSquad(host.Id, out _))
		{
			AddError(_result, SquadValidationCode.TransportHostAlreadyHasPassenger, host.Id);
			return;
		}

		if (guest.TransportHostSquadId.HasValue)
		{
			AddError(_result, SquadValidationCode.TransportGuestAlreadyTransported, guest.Id);
			return;
		}

		if (_repository.TryGetPassengerSquad(guest.Id, out _))
		{
			AddError(_result, SquadValidationCode.TransportCycle, guest.Id);
			return;
		}

		CheckIncomingCapacity(
			_repository,
			host,
			guest.UnitCount,
			host.AssignedVehicle.Value,
			SquadValidationCode.TransportCapacityExceeded,
			_result,
			host.Id);
	}

	private void ValidateDetachTransport(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out _))
		{
			AddError(_result, SquadValidationCode.TransportGuestMissing, _squadId: _request.SquadId);
			return;
		}

		if (!_repository.TryGetTransportHost(_request.SquadId, out _))
			_noOp = true;
	}

	private void ValidateAssignSeat(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (_request.VehicleId.IsEmpty || _request.Units.Count != 1)
		{
			AddError(_result, SquadValidationCode.InvalidRequest);
			return;
		}

		if (!TryGetTransportHostForVehicle(
			    _repository,
			    _request.VehicleId,
			    out SquadDefinition host,
			    out SquadDefinition guest))
		{
			AddError(_result, SquadValidationCode.TransportSeatUnitNotInTransport, _vehicleId: _request.VehicleId);
			return;
		}

		UnitId unitId = _request.Units[0];
		if (!_repository.TryGetMembership(unitId, out SquadMembership membership)
		    || (membership.SquadId != host.Id && (guest == null || membership.SquadId != guest.Id)))
		{
			AddError(
				_result,
				SquadValidationCode.TransportSeatUnitNotInTransport,
				host.Id,
				_unitId: unitId,
				_vehicleId: _request.VehicleId);
			return;
		}

		if (!IsBoardingSeat(_request.VehicleId, _request.SeatId))
		{
			AddError(
				_result,
				SquadValidationCode.VehicleSeatInvalid,
				host.Id,
				_unitId: unitId,
				_vehicleId: _request.VehicleId);
			return;
		}

		if (_repository.VehicleSeats.TryGetSeatUnit(_request.VehicleId, _request.SeatId, out UnitId current)
		    && current == unitId)
		{
			_noOp = true;
		}
	}

	private void ValidateClearSeat(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (_request.VehicleId.IsEmpty)
		{
			AddError(_result, SquadValidationCode.InvalidRequest);
			return;
		}

		if (!_repository.VehicleSeats.TryGetSeatUnit(_request.VehicleId, _request.SeatId, out _))
		{
			_noOp = true;
		}
	}

	private void ValidateSetSubgroupIdentity(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadValidationResult _result,
		ref bool _noOp)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition squad))
		{
			AddError(_result, SquadValidationCode.TargetSquadMissing, _squadId: _request.SquadId);
			return;
		}

		SubgroupDefinition subgroup = squad.FindSubgroup(_request.SubgroupId);
		if (subgroup == null)
		{
			AddError(_result, SquadValidationCode.TargetSubgroupMissing, squad.Id, _request.SubgroupId);
			return;
		}

		if (string.Equals(subgroup.DisplayName ?? string.Empty, _request.DisplayName ?? string.Empty,
			    System.StringComparison.Ordinal))
		{
			_noOp = true;
		}
	}

	private void ExecuteAssignVehicle(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadExecutionReport _report)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition squad))
		{
			_report.Fail(SquadValidationCode.TargetSquadMissing, _request.SquadId);
			return;
		}

		if (!_repository.TryAssignVehicle(squad.Id, _request.VehicleId))
		{
			_report.Fail(
				SquadValidationCode.VehicleReassignmentBlocked,
				squad.Id,
				_vehicleId: _request.VehicleId);
			return;
		}

		squad.Deployment = DeploymentMode.Embarked;

		if (!SeatUnseatedTransportUnits(_repository, squad, _report))
			return;

		_report.Touch(squad.Id);
	}

	private void ExecuteUnassignVehicle(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadExecutionReport _report)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition squad))
		{
			_report.Fail(SquadValidationCode.TargetSquadMissing, _request.SquadId);
			return;
		}

		SquadId? passengerId = _repository.TryGetPassengerSquad(squad.Id, out SquadId guestId)
			? guestId
			: (SquadId?)null;

		if (!_repository.TryUnassignVehicle(squad.Id))
		{
			_report.NoOp = true;
			return;
		}

		squad.Deployment = DeploymentMode.MissionDefault;
		_report.Touch(squad.Id);
		if (passengerId.HasValue)
		{
			SquadDefinition passenger = _repository.GetSquad(passengerId.Value);
			if (passenger != null)
				passenger.Deployment = DeploymentMode.MissionDefault;
			_report.Touch(passengerId.Value);
		}
	}

	private void ExecuteSetDeployment(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadExecutionReport _report)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition squad))
		{
			_report.Fail(SquadValidationCode.TargetSquadMissing, _request.SquadId);
			return;
		}

		squad.Deployment = _request.Deployment;
		_report.Touch(squad.Id);
	}

	private void ExecuteSetIdentity(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadExecutionReport _report)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition squad))
		{
			_report.Fail(SquadValidationCode.TargetSquadMissing, _request.SquadId);
			return;
		}

		squad.DisplayNumber = _request.DisplayNumber;
		squad.DisplayName = _request.DisplayName ?? string.Empty;
		_report.Touch(squad.Id);
	}

	private void ExecuteSetSubgroupIdentity(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadExecutionReport _report)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition squad))
		{
			_report.Fail(SquadValidationCode.TargetSquadMissing, _request.SquadId);
			return;
		}

		SubgroupDefinition subgroup = squad.FindSubgroup(_request.SubgroupId);
		if (subgroup == null)
		{
			_report.Fail(SquadValidationCode.TargetSubgroupMissing, squad.Id, _request.SubgroupId);
			return;
		}

		subgroup.DisplayName = _request.DisplayName ?? string.Empty;
		_report.Touch(squad.Id);
	}

	private void ExecuteAttachTransport(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadExecutionReport _report)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition host)
		    || !_repository.TryGetSquad(_request.SourceSquadId, out SquadDefinition guest))
		{
			_report.Fail(SquadValidationCode.TransportGuestMissing);
			return;
		}

		if (!host.AssignedVehicle.HasValue)
		{
			_report.Fail(SquadValidationCode.TransportHostHasNoVehicle, host.Id);
			return;
		}

		if (guest.AssignedVehicle.HasValue)
		{
			_repository.TryUnassignVehicle(guest.Id);
			_report.Touch(guest.Id);
		}

		if (!_repository.TryAttachPassenger(host.Id, guest.Id))
		{
			_report.Fail(SquadValidationCode.TransportCycle, host.Id);
			return;
		}

		host.Deployment = DeploymentMode.Embarked;
		guest.Deployment = DeploymentMode.Embarked;

		if (!SeatUnseatedTransportUnits(_repository, host, _report))
			return;

		_report.Touch(host.Id);
		_report.Touch(guest.Id);
	}

	private void ExecuteDetachTransport(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadExecutionReport _report)
	{
		if (!_repository.TryGetSquad(_request.SquadId, out SquadDefinition guest))
		{
			_report.Fail(SquadValidationCode.TransportGuestMissing, _request.SquadId);
			return;
		}

		if (!_repository.TryGetTransportHost(guest.Id, out SquadId hostId)
		    || !_repository.TryGetSquad(hostId, out SquadDefinition host))
		{
			_report.NoOp = true;
			return;
		}

		if (host.AssignedVehicle.HasValue)
		{
			VehicleId vehicleId = host.AssignedVehicle.Value;
			for (int i = 0; i < guest.Subgroups.Count; i++)
			{
				SubgroupDefinition subgroup = guest.Subgroups[i];
				for (int j = 0; j < subgroup.UnitIds.Count; j++)
					_repository.VehicleSeats.ClearUnit(subgroup.UnitIds[j]);
			}
		}

		_repository.TryDetachPassenger(host.Id);
		guest.Deployment = DeploymentMode.MissionDefault;
		_report.Touch(host.Id);
		_report.Touch(guest.Id);
	}

	private void ExecuteAssignSeat(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadExecutionReport _report)
	{
		if (_request.Units.Count != 1 || _request.VehicleId.IsEmpty)
		{
			_report.Fail(SquadValidationCode.InvalidRequest);
			return;
		}

		if (!TryGetTransportHostForVehicle(
			    _repository,
			    _request.VehicleId,
			    out SquadDefinition host,
			    out _))
		{
			_report.Fail(SquadValidationCode.TransportSeatUnitNotInTransport, _vehicleId: _request.VehicleId);
			return;
		}

		_repository.VehicleSeats.Assign(_request.VehicleId, _request.SeatId, _request.Units[0]);

		if (!SeatUnseatedTransportUnits(_repository, host, _report))
			return;

		_report.Touch(host.Id);
		if (_repository.TryGetPassengerSquad(host.Id, out SquadId guestId))
			_report.Touch(guestId);
	}

	private void ExecuteClearSeat(
		SquadRepository _repository,
		SquadOperationRequest _request,
		SquadExecutionReport _report)
	{
		if (_request.VehicleId.IsEmpty)
		{
			_report.Fail(SquadValidationCode.InvalidRequest);
			return;
		}

		_repository.VehicleSeats.ClearSeat(_request.VehicleId, _request.SeatId);

		if (!TryGetTransportHostForVehicle(
			    _repository,
			    _request.VehicleId,
			    out SquadDefinition host,
			    out _))
		{
			_report.Touch(default);
			return;
		}

		if (!SeatUnseatedTransportUnits(_repository, host, _report))
			return;

		_report.Touch(host.Id);
		if (_repository.TryGetPassengerSquad(host.Id, out SquadId guestId))
			_report.Touch(guestId);
	}

	private bool SeatUnseatedTransportUnits(
		SquadRepository _repository,
		SquadDefinition _host,
		SquadExecutionReport _report)
	{
		if (_host == null || !_host.AssignedVehicle.HasValue)
			return true;

		VehicleId vehicleId = _host.AssignedVehicle.Value;
		List<VehicleSeatId> seats = new List<VehicleSeatId>(8);
		GetBoardingSeats(vehicleId, seats);

		SquadDefinition guest = null;
		if (_repository.TryGetPassengerSquad(_host.Id, out SquadId guestId))
			guest = _repository.GetSquad(guestId);

		int nextSeatIndex = 0;
		if (!SeatSquadUnits(_repository, _host, vehicleId, seats, ref nextSeatIndex))
		{
			_report.Fail(
				SquadValidationCode.NotEnoughVehicleSeats,
				_host.Id,
				_vehicleId: vehicleId,
				_actual: _host.UnitCount + (guest != null ? guest.UnitCount : 0),
				_limit: seats.Count);
			return false;
		}

		if (guest != null
		    && !SeatSquadUnits(_repository, guest, vehicleId, seats, ref nextSeatIndex))
		{
			_report.Fail(
				SquadValidationCode.NotEnoughVehicleSeats,
				_host.Id,
				_vehicleId: vehicleId,
				_actual: _host.UnitCount + guest.UnitCount,
				_limit: seats.Count);
			return false;
		}

		return true;
	}

	private bool SeatSquadUnits(
		SquadRepository _repository,
		SquadDefinition _squad,
		VehicleId _vehicleId,
		List<VehicleSeatId> _seats,
		ref int _nextSeatIndex)
	{
		for (int i = 0; i < _squad.Subgroups.Count; i++)
		{
			SubgroupDefinition subgroup = _squad.Subgroups[i];
			for (int j = 0; j < subgroup.UnitIds.Count; j++)
			{
				UnitId unitId = subgroup.UnitIds[j];
				if (_repository.VehicleSeats.TryGetUnitSeat(unitId, out VehicleSeatPlacement placement))
				{
					if (placement.VehicleId == _vehicleId)
						continue;

					_repository.VehicleSeats.ClearUnit(unitId);
				}

				while (_nextSeatIndex < _seats.Count
				       && _repository.VehicleSeats.TryGetSeatUnit(
					       _vehicleId,
					       _seats[_nextSeatIndex],
					       out _))
				{
					_nextSeatIndex++;
				}

				if (_nextSeatIndex >= _seats.Count)
					return false;

				_repository.VehicleSeats.Assign(_vehicleId, _seats[_nextSeatIndex], unitId);
				_nextSeatIndex++;
			}
		}

		return true;
	}

	private void GetBoardingSeats(VehicleId _vehicleId, List<VehicleSeatId> _seats)
	{
		_seats.Clear();
		if (m_Validator.TryGetBoardingSeats(_vehicleId, _seats) && _seats.Count > 0)
			return;

		_seats.Add(VehicleSeatId.Driver);
		_seats.Add(VehicleSeatId.Commander);
		_seats.Add(VehicleSeatId.Gunner);
		_seats.Add(VehicleSeatId.RearLeft);
		_seats.Add(VehicleSeatId.RearCenter);
		_seats.Add(VehicleSeatId.RearRight);
	}

	private bool IsBoardingSeat(VehicleId _vehicleId, VehicleSeatId _seatId)
	{
		List<VehicleSeatId> seats = new List<VehicleSeatId>(8);
		GetBoardingSeats(_vehicleId, seats);
		return seats.Contains(_seatId);
	}

	private void CheckIncomingCapacity(
		SquadRepository _repository,
		SquadDefinition _targetSquad,
		int _incomingCount,
		VehicleId _explicitVehicle,
		SquadValidationCode _code,
		SquadValidationResult _result,
		SquadId _squadId)
	{
		VehicleId vehicleId;
		if (!_explicitVehicle.IsEmpty)
		{
			vehicleId = _explicitVehicle;
		}
		else if (_targetSquad != null && TryGetTransportVehicle(_repository, _targetSquad, out VehicleId assignedVehicle))
		{
			vehicleId = assignedVehicle;
		}
		else
		{
			return;
		}

		if (!m_Validator.TryGetVehicleCapacity(vehicleId, out int capacity))
			return;

		int currentCount = GetTransportUnitCount(_repository, _targetSquad);
		int total = currentCount + _incomingCount;
		if (total <= capacity)
			return;

		AddError(
			_result,
			_code,
			_squadId,
			_vehicleId: vehicleId,
			_actual: total,
			_limit: capacity);
	}

	private static int GetTransportUnitCount(SquadRepository _repository, SquadDefinition _squad)
	{
		if (_squad == null)
			return 0;

		if (_repository.TryGetTransportHost(_squad.Id, out SquadId hostId)
		    && _repository.TryGetSquad(hostId, out SquadDefinition host)
		    && host != null)
		{
			return host.UnitCount + _squad.UnitCount;
		}

		if (_repository.TryGetPassengerSquad(_squad.Id, out SquadId guestId)
		    && _repository.TryGetSquad(guestId, out SquadDefinition guest)
		    && guest != null)
		{
			return _squad.UnitCount + guest.UnitCount;
		}

		return _squad.UnitCount;
	}

	private static bool TryGetTransportVehicle(
		SquadRepository _repository,
		SquadDefinition _squad,
		out VehicleId _vehicleId)
	{
		_vehicleId = default;
		if (_squad == null)
			return false;

		if (_squad.AssignedVehicle.HasValue)
		{
			_vehicleId = _squad.AssignedVehicle.Value;
			return true;
		}

		if (_repository.TryGetTransportHost(_squad.Id, out SquadId hostId)
		    && _repository.TryGetSquad(hostId, out SquadDefinition host)
		    && host != null
		    && host.AssignedVehicle.HasValue)
		{
			_vehicleId = host.AssignedVehicle.Value;
			return true;
		}

		return false;
	}

	private static bool TryGetTransportHostForVehicle(
		SquadRepository _repository,
		VehicleId _vehicleId,
		out SquadDefinition _host,
		out SquadDefinition _guest)
	{
		_host = null;
		_guest = null;
		if (!_repository.TryGetSquadForVehicle(_vehicleId, out SquadId hostId)
		    || !_repository.TryGetSquad(hostId, out _host)
		    || _host == null)
		{
			return false;
		}

		if (_repository.TryGetPassengerSquad(hostId, out SquadId guestId))
			_guest = _repository.GetSquad(guestId);

		return true;
	}

	private PlacementPlan BuildPlacementPlan(
		SquadRepository _repository,
		IReadOnlyList<UnitId> _units,
		SquadId _targetSquadId,
		bool _excludeTargetSquadUnits,
		SquadDefinition _targetSquad)
	{
		PlacementPlan plan = new PlacementPlan();
		HashSet<UnitId> selected = new HashSet<UnitId>(_units);
		HashSet<SubgroupId> seenBlocks = new HashSet<SubgroupId>();
		List<UnitId> packedUnits = new List<UnitId>(_units.Count);

		for (int i = 0; i < _units.Count; i++)
		{
			UnitId unitId = _units[i];

			if (!_repository.TryGetMembership(unitId, out SquadMembership membership))
			{
				packedUnits.Add(unitId);
				continue;
			}

			if (_excludeTargetSquadUnits && membership.SquadId == _targetSquadId)
				continue;

			SquadDefinition sourceSquad = _repository.GetSquad(membership.SquadId);
			SubgroupDefinition sourceSubgroup = sourceSquad != null
				? sourceSquad.FindSubgroup(membership.SubgroupId)
				: null;

			if (sourceSubgroup == null)
			{
				packedUnits.Add(unitId);
				continue;
			}

			bool isFullBlock = true;
			for (int j = 0; j < sourceSubgroup.UnitIds.Count; j++)
			{
				if (!selected.Contains(sourceSubgroup.UnitIds[j]))
				{
					isFullBlock = false;
					break;
				}
			}

			if (isFullBlock)
			{
				if (seenBlocks.Add(sourceSubgroup.Id))
				{
					if (sourceSubgroup.UnitCount > m_Rules.MaxUnitsPerSubgroup)
					{
						plan.Success = false;
						plan.FailureCode = SquadValidationCode.SubgroupUnitCapacityExceeded;
						plan.FailureSquadId = sourceSquad.Id;
						plan.FailureSubgroupId = sourceSubgroup.Id;
						plan.FailureActual = sourceSubgroup.UnitCount;
						plan.FailureLimit = m_Rules.MaxUnitsPerSubgroup;
						return plan;
					}

					plan.BlockSubgroups.Add(sourceSubgroup.Id);
					plan.AddedUnitCount += sourceSubgroup.UnitCount;
					plan.SourceSquads.Add(sourceSquad.Id);
				}
			}
			else
			{
				packedUnits.Add(unitId);
				plan.SourceSquads.Add(sourceSquad.Id);
			}
		}

		for (int i = 0; i < packedUnits.Count; i += m_Rules.MaxUnitsPerSubgroup)
		{
			List<UnitId> group = new List<UnitId>(m_Rules.MaxUnitsPerSubgroup);
			int end = Mathf.Min(i + m_Rules.MaxUnitsPerSubgroup, packedUnits.Count);
			for (int j = i; j < end; j++)
				group.Add(packedUnits[j]);

			plan.PackedGroups.Add(group);
			plan.AddedUnitCount += group.Count;
		}

		int targetSubgroupCount = _targetSquad != null ? _targetSquad.SubgroupCount : 0;
		if (targetSubgroupCount + plan.NewSubgroupCount > m_Rules.MaxSubgroupsPerSquad)
		{
			plan.Success = false;
			plan.FailureCode = SquadValidationCode.SubgroupLimitExceeded;
			plan.FailureSquadId = _targetSquadId;
			plan.FailureActual = targetSubgroupCount + plan.NewSubgroupCount;
			plan.FailureLimit = m_Rules.MaxSubgroupsPerSquad;
			return plan;
		}

		int targetUnitCount = _targetSquad != null ? _targetSquad.UnitCount : 0;
		if (targetUnitCount + plan.AddedUnitCount > m_Rules.MaxUnitsPerSquad)
		{
			plan.Success = false;
			plan.FailureCode = SquadValidationCode.SquadUnitLimitExceeded;
			plan.FailureSquadId = _targetSquadId;
			plan.FailureActual = targetUnitCount + plan.AddedUnitCount;
			plan.FailureLimit = m_Rules.MaxUnitsPerSquad;
		}

		return plan;
	}

	private static bool PlaceUnit(
		SquadRepository _repository,
		UnitId _unitId,
		SquadId _targetSquadId,
		SubgroupId _targetSubgroupId,
		int _index)
	{
		if (_repository.TryGetMembership(_unitId, out SquadMembership membership))
		{
			if (membership.SquadId == _targetSquadId && membership.SubgroupId == _targetSubgroupId)
				return true;

			return _repository.TryMoveUnit(_unitId, _targetSquadId, _targetSubgroupId, _index);
		}

		if (!_repository.TryAddUnit(_targetSquadId, _targetSubgroupId, _unitId))
			return false;

		if (_index < 0)
			return true;

		SquadDefinition squad = _repository.GetSquad(_targetSquadId);
		SubgroupDefinition subgroup = squad != null ? squad.FindSubgroup(_targetSubgroupId) : null;
		return subgroup != null && subgroup.MoveUnit(_unitId, _index);
	}

	private static void ReorderUnitsInSubgroup(
		SubgroupDefinition _subgroup,
		IReadOnlyList<UnitId> _units,
		int _insertIndex)
	{
		for (int i = 0; i < _units.Count; i++)
			_subgroup.RemoveUnit(_units[i]);

		int insertIndex = Mathf.Clamp(_insertIndex, 0, _subgroup.UnitCount);
		for (int i = 0; i < _units.Count; i++)
			_subgroup.InsertUnit(insertIndex + i, _units[i]);
	}

	private static HashSet<SquadId> CollectSourceSquads(
		SquadRepository _repository,
		IReadOnlyList<UnitId> _units)
	{
		HashSet<SquadId> sourceSquads = new HashSet<SquadId>();
		for (int i = 0; i < _units.Count; i++)
		{
			if (_repository.TryGetMembership(_units[i], out SquadMembership membership))
				sourceSquads.Add(membership.SquadId);
		}

		return sourceSquads;
	}

	private void CleanupSources(
		SquadRepository _repository,
		IEnumerable<SquadId> _sourceSquadIds,
		SquadExecutionReport _report)
	{
		foreach (SquadId squadId in _sourceSquadIds)
			CleanupSquad(_repository, squadId, _report);
	}

	private void CleanupSquad(SquadRepository _repository, SquadId _squadId, SquadExecutionReport _report)
	{
		SquadDefinition squad = _repository.GetSquad(_squadId);
		if (squad == null)
			return;

		for (int i = squad.Subgroups.Count - 1; i >= 0; i--)
		{
			SubgroupDefinition subgroup = squad.Subgroups[i];
			if (subgroup.UnitCount == 0)
				_repository.RemoveSubgroup(squad.Id, subgroup.Id);
		}

		if (squad.UnitCount == 0)
		{
			if (Context == SquadEditingContext.Battle)
			{
				_repository.RemoveSquad(squad.Id);
			}
			else if (squad.Lifecycle != SquadLifecycleState.Draft)
			{
				squad.Lifecycle = SquadLifecycleState.Draft;
			}
		}

		_report.Touch(squad.Id);
	}

	private SquadOperationResult RestoreHistory(
		SquadHistoryEntry _entry,
		SquadModelSnapshot _target,
		MissionRosterSnapshot _targetMission,
		bool _isUndo)
	{
		SquadOperationResult result = new SquadOperationResult();

		if (Context == SquadEditingContext.Battle && !m_Rules.AllowBattleReorganization)
		{
			AddError(result.Validation, SquadValidationCode.BattleReorganizationDisabled);
			result.Status = SquadOperationStatus.Rejected;
			return result;
		}

		SquadModelSnapshot current = m_Repository.CaptureSnapshot();
		MissionRosterSnapshot currentMission = m_MissionRoster?.Capture();
		ValidateHistoryTransition(current, currentMission, _target, _targetMission, result.Validation);

		if (result.Validation.HasErrors)
		{
			result.Status = SquadOperationStatus.Rejected;
			return result;
		}

		SquadRepository temp = new SquadRepository();
		temp.RestoreSnapshot(_target);
		MissionRosterState tempMission = new MissionRosterState();
		tempMission.ApplySnapshot(_targetMission);
		SquadValidationResult validation = m_Validator.Validate(temp);
		MergeIssues(result.Validation, validation.Issues);
		if (m_MissionRoster != null)
			ValidateMissionInvariants(temp, tempMission, result.Validation);

		if (validation.HasErrors || result.Validation.HasErrors)
		{
			result.Status = SquadOperationStatus.Rejected;
			return result;
		}

		m_Repository.RestoreSnapshot(_target);
		m_MissionRoster?.ApplySnapshot(_targetMission);
		SyncMissionRosterWithRepository(m_Repository, m_MissionRoster);

		if (_isUndo)
		{
			m_UndoHistory.RemoveAt(m_UndoHistory.Count - 1);
			m_RedoHistory.Add(_entry);
		}
		else
		{
			m_RedoHistory.RemoveAt(m_RedoHistory.Count - 1);
			m_UndoHistory.Add(_entry);
		}

		TrimHistory();

		result.Status = SquadOperationStatus.Success;
		result.AffectedSquads = _entry.AffectedSquads;
		FireEvent(
			_isUndo ? SquadChangeKind.Undo : SquadChangeKind.Redo,
			_entry.AffectedSquads,
			true);

		return result;
	}

	private void ValidateHistoryTransition(
		SquadModelSnapshot _current,
		MissionRosterSnapshot _currentMission,
		SquadModelSnapshot _target,
		MissionRosterSnapshot _targetMission,
		SquadValidationResult _result)
	{
		if (m_Editability == null)
			return;

		Dictionary<UnitId, UnitPlacement> currentMap = BuildPlacementMap(_current);
		Dictionary<UnitId, UnitPlacement> targetMap = BuildPlacementMap(_target);
		HashSet<UnitId> visited = new HashSet<UnitId>();

		foreach (KeyValuePair<UnitId, UnitPlacement> pair in currentMap)
			CheckPlacementDifference(pair.Key, currentMap, targetMap, visited, _result);

		foreach (KeyValuePair<UnitId, UnitPlacement> pair in targetMap)
			CheckPlacementDifference(pair.Key, currentMap, targetMap, visited, _result);

		ValidateMissionTransition(_currentMission, _targetMission, _result);
		ValidateVehicleAssignmentTransition(_current, _target, _result);
	}

	private void ValidateMissionTransition(
		MissionRosterSnapshot _current,
		MissionRosterSnapshot _target,
		SquadValidationResult _result)
	{
		HashSet<UnitId> currentUnits = new HashSet<UnitId>();
		HashSet<UnitId> targetUnits = new HashSet<UnitId>();

		if (_current != null)
		{
			for (int i = 0; i < _current.UnitIds.Count; i++)
				currentUnits.Add(_current.UnitIds[i]);
		}

		if (_target != null)
		{
			for (int i = 0; i < _target.UnitIds.Count; i++)
				targetUnits.Add(_target.UnitIds[i]);
		}

		foreach (UnitId unitId in currentUnits)
		{
			if (!targetUnits.Contains(unitId))
				CheckUnitEditability(unitId, _result);
		}

		foreach (UnitId unitId in targetUnits)
		{
			if (!currentUnits.Contains(unitId))
				CheckUnitEditability(unitId, _result);
		}
	}

	private void ValidateVehicleAssignmentTransition(
		SquadModelSnapshot _current,
		SquadModelSnapshot _target,
		SquadValidationResult _result)
	{
		Dictionary<SquadId, VehicleId?> currentVehicles = BuildVehicleAssignmentMap(_current);
		Dictionary<SquadId, VehicleId?> targetVehicles = BuildVehicleAssignmentMap(_target);

		foreach (KeyValuePair<SquadId, VehicleId?> pair in currentVehicles)
		{
			targetVehicles.TryGetValue(pair.Key, out VehicleId? targetVehicle);
			if (Nullable.Equals(pair.Value, targetVehicle))
				continue;

			ValidateSquadUnitsEditability(pair.Key, _target, _result);
		}

		foreach (KeyValuePair<SquadId, VehicleId?> pair in targetVehicles)
		{
			if (currentVehicles.ContainsKey(pair.Key))
				continue;

			ValidateSquadUnitsEditability(pair.Key, _target, _result);
		}
	}

	private void ValidateSquadUnitsEditability(
		SquadId _squadId,
		SquadModelSnapshot _snapshot,
		SquadValidationResult _result)
	{
		if (_snapshot == null)
			return;

		for (int i = 0; i < _snapshot.Squads.Count; i++)
		{
			SquadSnapshot squad = _snapshot.Squads[i];
			if (squad.Id != _squadId)
				continue;

			for (int j = 0; j < squad.Subgroups.Count; j++)
			{
				SubgroupSnapshot subgroup = squad.Subgroups[j];
				for (int k = 0; k < subgroup.UnitIds.Count; k++)
					CheckUnitEditability(subgroup.UnitIds[k], _result);
			}

			return;
		}
	}

	private static Dictionary<SquadId, VehicleId?> BuildVehicleAssignmentMap(SquadModelSnapshot _snapshot)
	{
		Dictionary<SquadId, VehicleId?> map = new Dictionary<SquadId, VehicleId?>();
		if (_snapshot == null)
			return map;

		for (int i = 0; i < _snapshot.Squads.Count; i++)
		{
			SquadSnapshot squad = _snapshot.Squads[i];
			map[squad.Id] = squad.AssignedVehicle;
		}

		return map;
	}

	private void CheckPlacementDifference(
		UnitId _unitId,
		Dictionary<UnitId, UnitPlacement> _currentMap,
		Dictionary<UnitId, UnitPlacement> _targetMap,
		HashSet<UnitId> _visited,
		SquadValidationResult _result)
	{
		if (!_visited.Add(_unitId))
			return;

		bool hasCurrent = _currentMap.TryGetValue(_unitId, out UnitPlacement currentPlacement);
		bool hasTarget = _targetMap.TryGetValue(_unitId, out UnitPlacement targetPlacement);

		if (hasCurrent == hasTarget && (!hasCurrent || currentPlacement.Equals(targetPlacement)))
			return;

		CheckUnitEditability(_unitId, _result);
	}

	private static Dictionary<UnitId, UnitPlacement> BuildPlacementMap(SquadModelSnapshot _snapshot)
	{
		Dictionary<UnitId, UnitPlacement> map = new Dictionary<UnitId, UnitPlacement>();
		if (_snapshot == null)
			return map;

		for (int i = 0; i < _snapshot.Squads.Count; i++)
		{
			SquadSnapshot squad = _snapshot.Squads[i];
			for (int j = 0; j < squad.Subgroups.Count; j++)
			{
				SubgroupSnapshot subgroup = squad.Subgroups[j];
				for (int k = 0; k < subgroup.UnitIds.Count; k++)
					map[subgroup.UnitIds[k]] = new UnitPlacement(squad.Id, subgroup.Id, k);
			}
		}

		return map;
	}

	private void PushHistory(
		SquadModelSnapshot _before,
		MissionRosterSnapshot _missionBefore,
		SquadModelSnapshot _after,
		MissionRosterSnapshot _missionAfter,
		SquadChangeKind _kind,
		SquadId[] _affectedSquads)
	{
		m_UndoHistory.Add(new SquadHistoryEntry(
			_before,
			_missionBefore,
			_after,
			_missionAfter,
			_kind,
			_affectedSquads));

		if (m_UndoHistory.Count > c_MaxHistoryEntries)
			m_UndoHistory.RemoveAt(0);
	}

	private void TrimHistory()
	{
		while (m_UndoHistory.Count > c_MaxHistoryEntries)
			m_UndoHistory.RemoveAt(0);

		while (m_RedoHistory.Count > c_MaxHistoryEntries)
			m_RedoHistory.RemoveAt(0);
	}

	private void CheckEditability(IReadOnlyList<UnitId> _units, SquadValidationResult _result)
	{
		for (int i = 0; i < _units.Count; i++)
			CheckUnitEditability(_units[i], _result);
	}

	private void CheckUnitEditability(UnitId _unitId, SquadValidationResult _result)
	{
		if (m_Editability == null)
			return;

		switch (m_Editability.GetEditability(_unitId))
		{
			case SquadUnitEditability.InVehicle:
				AddError(_result, SquadValidationCode.UnitIsInVehicle, _unitId: _unitId);
				break;

			case SquadUnitEditability.Unavailable:
				AddError(_result, SquadValidationCode.UnitUnavailable, _unitId: _unitId);
				break;
		}
	}

	private bool IsUnitEditable(UnitId _unitId)
	{
		return m_Editability == null
		       || m_Editability.GetEditability(_unitId) == SquadUnitEditability.Editable;
	}

	private List<SquadCardProjection> ProjectRepository(SquadRepository _repository)
	{
		List<SquadDefinition> squads = new List<SquadDefinition>(_repository.Count);
		for (int i = 0; i < _repository.Order.Count; i++)
		{
			SquadDefinition squad = _repository.GetSquad(_repository.Order[i]);
			if (squad != null)
				squads.Add(squad);
		}

		return SquadLayoutProjector.ProjectAll(squads, m_Rules);
	}

	private static List<UnitId> NormalizeUnits(IReadOnlyList<UnitId> _units)
	{
		List<UnitId> normalized = new List<UnitId>(_units != null ? _units.Count : 0);
		if (_units == null)
			return normalized;

		HashSet<UnitId> seen = new HashSet<UnitId>();
		for (int i = 0; i < _units.Count; i++)
		{
			UnitId unitId = _units[i];
			if (!unitId.IsEmpty && seen.Add(unitId))
				normalized.Add(unitId);
		}

		return normalized;
	}

	private static SquadChangeKind ResolveChangeKind(SquadOperationRequest _request)
	{
		switch (_request.Kind)
		{
			case SquadOperationKind.CreateSquad:
				return SquadChangeKind.Created;

			case SquadOperationKind.MoveUnits:
			case SquadOperationKind.SwapUnits:
			case SquadOperationKind.MoveUnitsToNewSubgroup:
				return SquadChangeKind.UnitsMoved;

			case SquadOperationKind.MoveSubgroup:
				return SquadChangeKind.SubgroupMoved;

			case SquadOperationKind.MergeSquads:
				return SquadChangeKind.SquadsMerged;

			case SquadOperationKind.DisbandSquad:
				return SquadChangeKind.SquadDisbanded;

			case SquadOperationKind.RemoveUnits:
				return SquadChangeKind.UnitsRemoved;

			case SquadOperationKind.AddSubgroup:
				return SquadChangeKind.SubgroupAdded;

			case SquadOperationKind.ReorderSubgroup:
				return SquadChangeKind.SubgroupReordered;

			case SquadOperationKind.AssignVehicle:
			case SquadOperationKind.UnassignVehicle:
				return SquadChangeKind.VehicleAssignmentChanged;

			case SquadOperationKind.SetDeployment:
				return SquadChangeKind.DeploymentChanged;

			case SquadOperationKind.SetIdentity:
				return SquadChangeKind.IdentityChanged;

			case SquadOperationKind.AttachTransport:
			case SquadOperationKind.DetachTransport:
				return SquadChangeKind.TransportChanged;

			case SquadOperationKind.AssignSeat:
			case SquadOperationKind.ClearSeat:
				return SquadChangeKind.VehicleSeatChanged;

			case SquadOperationKind.SetSubgroupIdentity:
				return SquadChangeKind.SubgroupIdChanged;

			case SquadOperationKind.AddUnitsToMission:
			case SquadOperationKind.RemoveUnitsFromMission:
			case SquadOperationKind.AddVehicleToMission:
			case SquadOperationKind.RemoveVehicleFromMission:
				return SquadChangeKind.MissionRosterChanged;

			default:
				return SquadChangeKind.None;
		}
	}

	private void FireEvent(SquadChangeKind _kind, SquadId[] _affectedSquads, bool _fromHistory)
	{
		Action<SquadChangedEvent> handler = SquadChanged;
		handler?.Invoke(new SquadChangedEvent(_kind, _affectedSquads, _fromHistory));
	}

	private static void AddPlanFailure(SquadExecutionReport _report, PlacementPlan _plan)
	{
		_report.Fail(
			_plan.FailureCode,
			_plan.FailureSquadId,
			_plan.FailureSubgroupId,
			_actual: _plan.FailureActual,
			_limit: _plan.FailureLimit);
	}

	private static void AddError(
		SquadValidationResult _result,
		SquadValidationCode _code,
		SquadId _squadId = default,
		SubgroupId _subgroupId = default,
		UnitId _unitId = default,
		VehicleId _vehicleId = default,
		int _actual = 0,
		int _limit = 0)
	{
		_result.Add(new SquadValidationIssue(
			SquadValidationSeverity.Error,
			_code,
			_squadId,
			_subgroupId,
			_unitId,
			_vehicleId,
			_actual,
			_limit));
	}

	private static void SetActive(SquadDefinition _squad)
	{
		if (_squad != null
		    && _squad.UnitCount > 0
		    && _squad.Lifecycle == SquadLifecycleState.Draft)
		{
			_squad.Lifecycle = SquadLifecycleState.Active;
		}
	}

	private static void MergeIssues(SquadValidationResult _target, IReadOnlyList<SquadValidationIssue> _issues)
	{
		if (_issues == null)
			return;

		for (int i = 0; i < _issues.Count; i++)
			_target.Add(_issues[i]);
	}

	private sealed class SquadExecutionReport
	{
		private readonly List<SquadId> m_AffectedSquads = new List<SquadId>(4);
		private readonly HashSet<SquadId> m_AffectedSet = new HashSet<SquadId>();

		public readonly List<SquadValidationIssue> Issues = new List<SquadValidationIssue>(4);
		public bool Success = true;
		public bool NoOp;

		public SquadId[] AffectedArray => m_AffectedSquads.ToArray();

		public void Touch(SquadId _squadId)
		{
			if (!_squadId.IsEmpty && m_AffectedSet.Add(_squadId))
				m_AffectedSquads.Add(_squadId);
		}

		public void Fail(
			SquadValidationCode _code,
			SquadId _squadId = default,
			SubgroupId _subgroupId = default,
			UnitId _unitId = default,
			VehicleId _vehicleId = default,
			int _actual = 0,
			int _limit = 0)
		{
			Success = false;
			Issues.Add(new SquadValidationIssue(
				SquadValidationSeverity.Error,
				_code,
				_squadId,
				_subgroupId,
				_unitId,
				_vehicleId,
				_actual,
				_limit));
		}
	}

	private sealed class PlacementPlan
	{
		public readonly List<SubgroupId> BlockSubgroups = new List<SubgroupId>(4);
		public readonly List<List<UnitId>> PackedGroups = new List<List<UnitId>>(4);
		public readonly HashSet<SquadId> SourceSquads = new HashSet<SquadId>();

		public int AddedUnitCount;
		public bool Success = true;
		public SquadValidationCode FailureCode;
		public SquadId FailureSquadId;
		public SubgroupId FailureSubgroupId;
		public int FailureActual;
		public int FailureLimit;

		public int NewSubgroupCount => BlockSubgroups.Count + PackedGroups.Count;
	}

	private sealed class SquadHistoryEntry
	{
		public SquadHistoryEntry(
			SquadModelSnapshot _before,
			MissionRosterSnapshot _missionBefore,
			SquadModelSnapshot _after,
			MissionRosterSnapshot _missionAfter,
			SquadChangeKind _kind,
			SquadId[] _affectedSquads)
		{
			Before = _before;
			MissionBefore = _missionBefore ?? new MissionRosterSnapshot();
			After = _after;
			MissionAfter = _missionAfter ?? new MissionRosterSnapshot();
			Kind = _kind;
			AffectedSquads = _affectedSquads ?? Array.Empty<SquadId>();
		}

		public SquadModelSnapshot Before { get; }
		public MissionRosterSnapshot MissionBefore { get; }
		public SquadModelSnapshot After { get; }
		public MissionRosterSnapshot MissionAfter { get; }
		public SquadChangeKind Kind { get; }
		public SquadId[] AffectedSquads { get; }
	}

	private readonly struct UnitPlacement : IEquatable<UnitPlacement>
	{
		public UnitPlacement(SquadId _squadId, SubgroupId _subgroupId, int _unitIndex)
		{
			SquadId = _squadId;
			SubgroupId = _subgroupId;
			UnitIndex = _unitIndex;
		}

		public SquadId SquadId { get; }
		public SubgroupId SubgroupId { get; }
		public int UnitIndex { get; }

		public bool Equals(UnitPlacement _other)
		{
			return SquadId == _other.SquadId
			       && SubgroupId == _other.SubgroupId
			       && UnitIndex == _other.UnitIndex;
		}

		public override bool Equals(object _obj)
		{
			return _obj is UnitPlacement other && Equals(other);
		}

		public override int GetHashCode()
		{
			unchecked
			{
				int hash = SquadId.GetHashCode();
				hash = (hash * 397) ^ SubgroupId.GetHashCode();
				hash = (hash * 397) ^ UnitIndex;
				return hash;
			}
		}
	}
}
