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
	private readonly List<SquadHistoryEntry> m_UndoHistory = new List<SquadHistoryEntry>(16);
	private readonly List<SquadHistoryEntry> m_RedoHistory = new List<SquadHistoryEntry>(16);

	public SquadCommandService(
		SquadRepository _repository,
		SquadRulesConfig _rules = null,
		SquadValidationService _validator = null,
		ISquadUnitEditabilityProvider _editability = null)
	{
		m_Repository = _repository ?? throw new ArgumentNullException(nameof(_repository));
		m_Rules = _rules != null ? _rules : SquadRulesConfig.Default;
		m_Validator = _validator != null ? _validator : new SquadValidationService(m_Rules);
		m_Editability = _editability;
	}

	public event Action<SquadChangedEvent> SquadChanged;

	public SquadEditingContext Context { get; set; } = SquadEditingContext.Editor;
	public bool CanUndo => m_UndoHistory.Count > 0;
	public bool CanRedo => m_RedoHistory.Count > 0;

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
		SquadExecutionReport cloneReport = new SquadExecutionReport();

		if (!ExecuteCore(clone, _request, normalized, cloneReport))
		{
			MergeIssues(preview.Validation, cloneReport.Issues);
			preview.Status = cloneReport.NoOp ? SquadOperationStatus.NoOp : SquadOperationStatus.Rejected;
			preview.Cards = ProjectRepository(clone);
			preview.AffectedSquads = cloneReport.AffectedArray;
			return preview;
		}

		if (cloneReport.NoOp)
		{
			preview.Status = SquadOperationStatus.NoOp;
			preview.Cards = ProjectRepository(clone);
			preview.AffectedSquads = cloneReport.AffectedArray;
			return preview;
		}

		SquadValidationResult cloneValidation = m_Validator.Validate(clone);
		MergeIssues(preview.Validation, cloneValidation.Issues);

		if (cloneValidation.HasErrors)
		{
			preview.Status = SquadOperationStatus.Rejected;
			preview.Cards = ProjectRepository(clone);
			preview.AffectedSquads = cloneReport.AffectedArray;
			return preview;
		}

		preview.Status = SquadOperationStatus.Success;
		preview.CanApply = true;
		preview.Cards = ProjectRepository(clone);
		preview.AffectedSquads = cloneReport.AffectedArray;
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
		SquadExecutionReport cloneReport = new SquadExecutionReport();

		if (!ExecuteCore(clone, _request, normalized, cloneReport))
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

		if (cloneValidation.HasErrors)
		{
			result.Status = SquadOperationStatus.Rejected;
			return result;
		}

		SquadModelSnapshot before = m_Repository.CaptureSnapshot();
		SquadExecutionReport liveReport = new SquadExecutionReport();

		if (!ExecuteCore(m_Repository, _request, normalized, liveReport))
		{
			m_Repository.RestoreSnapshot(before);
			MergeIssues(result.Validation, liveReport.Issues);
			result.Status = SquadOperationStatus.Rejected;
			return result;
		}

		SquadValidationResult liveValidation = m_Validator.Validate(m_Repository);
		MergeIssues(result.Validation, liveValidation.Issues);

		if (liveValidation.HasErrors)
		{
			m_Repository.RestoreSnapshot(before);
			result.Status = SquadOperationStatus.Rejected;
			return result;
		}

		SquadModelSnapshot after = m_Repository.CaptureSnapshot();
		SquadId[] affected = liveReport.AffectedArray;

		PushHistory(before, after, ResolveChangeKind(_request), affected);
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
		result = RestoreHistory(entry, entry.Before, true);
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
		result = RestoreHistory(entry, entry.After, false);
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
				CheckEditability(_normalized, result);
				break;

			case SquadOperationKind.MoveUnits:
				ValidateMoveUnits(_repository, _request, _normalized, result, ref _noOp);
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
		}

		return result;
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

			bool hasIncoming = false;
			for (int i = 0; i < _units.Count; i++)
			{
				UnitId unitId = _units[i];
				if (!_repository.TryGetMembership(unitId, out SquadMembership membership)
				    || membership.SquadId != targetSquad.Id
				    || membership.SubgroupId != targetSubgroup.Id)
				{
					hasIncoming = true;
					break;
				}
			}

			if (!hasIncoming)
			{
				if (_request.InsertIndex < 0)
					_noOp = true;
				else
					CheckEditability(_units, _result);

				return;
			}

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

		bool anyToAdd = false;
		for (int i = 0; i < _units.Count; i++)
		{
			UnitId unitId = _units[i];
			if (!_repository.TryGetMembership(unitId, out SquadMembership membership)
			    || membership.SquadId != targetSquad.Id)
			{
				anyToAdd = true;
				CheckUnitEditability(unitId, _result);
			}
		}

		if (!anyToAdd)
			_noOp = true;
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

		if (!_repository.TryGetSquad(_request.SquadId, out _))
		{
			AddError(_result, SquadValidationCode.TargetSquadMissing, _squadId: _request.SquadId);
			return;
		}

		CheckEditability(_units, _result);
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

			default:
				_report.Fail(SquadValidationCode.InvalidRequest);
				break;
		}

		return _report.Success;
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

		_report.Touch(targetSquad.Id);
		SetActive(targetSquad);
		CleanupSources(_repository, plan.SourceSquads, _report);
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
			groupedIds.Add(sourceSquad.Subgroups[i].Id);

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

		if (_repository.TryGetSquadForVehicle(_request.VehicleId, out SquadId owner) && owner != squad.Id)
		{
			AddError(
				_result,
				SquadValidationCode.VehicleReassignmentBlocked,
				squad.Id,
				_vehicleId: _request.VehicleId);
			return;
		}

		if (squad.AssignedVehicle.HasValue && squad.AssignedVehicle.Value == _request.VehicleId)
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

		if (!_repository.TryUnassignVehicle(squad.Id))
		{
			_report.NoOp = true;
			return;
		}

		_report.Touch(squad.Id);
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
		ValidateHistoryTransition(current, _target, result.Validation);

		if (result.Validation.HasErrors)
		{
			result.Status = SquadOperationStatus.Rejected;
			return result;
		}

		SquadRepository temp = new SquadRepository();
		temp.RestoreSnapshot(_target);
		SquadValidationResult validation = m_Validator.Validate(temp);
		MergeIssues(result.Validation, validation.Issues);

		if (validation.HasErrors)
		{
			result.Status = SquadOperationStatus.Rejected;
			return result;
		}

		m_Repository.RestoreSnapshot(_target);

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
		SquadModelSnapshot _target,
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
		SquadModelSnapshot _after,
		SquadChangeKind _kind,
		SquadId[] _affectedSquads)
	{
		m_UndoHistory.Add(new SquadHistoryEntry(_before, _after, _kind, _affectedSquads));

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

			case SquadOperationKind.ReorderSubgroup:
				return SquadChangeKind.SubgroupReordered;

			case SquadOperationKind.AssignVehicle:
			case SquadOperationKind.UnassignVehicle:
				return SquadChangeKind.VehicleAssignmentChanged;

			case SquadOperationKind.SetDeployment:
				return SquadChangeKind.DeploymentChanged;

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
			SquadModelSnapshot _after,
			SquadChangeKind _kind,
			SquadId[] _affectedSquads)
		{
			Before = _before;
			After = _after;
			Kind = _kind;
			AffectedSquads = _affectedSquads ?? Array.Empty<SquadId>();
		}

		public SquadModelSnapshot Before { get; }
		public SquadModelSnapshot After { get; }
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
