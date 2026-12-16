using System;
using System.Collections.Generic;
using UnityEngine;

public enum SquadDropPreviewState
{
	Invalid = 0,
	Valid = 1,
	NoOp = 2
}

public enum SquadBoardDragKind
{
	None = 0,
	UnitCell = 1,
	VehicleCell = 2,
	SquadUnit = 3
}

public enum SquadBoardDropTargetRole
{
	None = 0,
	UnitSlot = 1,
	AddSubgroup = 2,
	CreateSquad = 3,
	VehicleSlot = 4
}

public static class SquadBoardDragContext
{
	private static readonly HashSet<UnityEngine.Object> s_AllowedTargets =
		new HashSet<UnityEngine.Object>();

	public static event Action Changed;

	public static SquadBoardDragKind Kind { get; private set; }
	public static MissionPrepUnitCellView SourceCell { get; private set; }
	public static UnitId SourceUnitId { get; private set; }
	public static bool IsActive => Kind != SquadBoardDragKind.None;
	public static bool IsUnitOrVehicleCellDragActive =>
		Kind == SquadBoardDragKind.UnitCell ||
		Kind == SquadBoardDragKind.VehicleCell ||
		Kind == SquadBoardDragKind.SquadUnit;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		s_AllowedTargets.Clear();
		Kind = SquadBoardDragKind.None;
		SourceCell = null;
		SourceUnitId = default;
		Changed = null;
	}

	public static void BeginCell(MissionPrepUnitCellView _cell)
	{
		if (_cell == null)
			return;

		s_AllowedTargets.Clear();
		Kind = _cell.IsVehicleCell ? SquadBoardDragKind.VehicleCell : SquadBoardDragKind.UnitCell;
		SourceCell = _cell;
		SourceUnitId = default;
		Changed?.Invoke();
	}

	public static void BeginUnit(UnitId _unitId)
	{
		if (_unitId.IsEmpty)
			return;

		s_AllowedTargets.Clear();
		Kind = SquadBoardDragKind.SquadUnit;
		SourceCell = null;
		SourceUnitId = _unitId;
		Changed?.Invoke();
	}

	public static void EndCell(MissionPrepUnitCellView _cell)
	{
		if (Kind != SquadBoardDragKind.UnitCell && Kind != SquadBoardDragKind.VehicleCell)
			return;
		if (!ReferenceEquals(SourceCell, _cell))
			return;

		Reset();
	}

	public static void EndUnit(UnitId _unitId)
	{
		if (Kind != SquadBoardDragKind.SquadUnit || SourceUnitId != _unitId)
			return;

		Reset();
	}

	public static void Reset()
	{
		if (Kind == SquadBoardDragKind.None && s_AllowedTargets.Count == 0)
			return;

		s_AllowedTargets.Clear();
		Kind = SquadBoardDragKind.None;
		SourceCell = null;
		SourceUnitId = default;
		Changed?.Invoke();
	}

	public static void SetAllowedTargets(IReadOnlyList<UnityEngine.Object> _targets)
	{
		s_AllowedTargets.Clear();
		if (_targets == null)
			return;

		for (int i = 0; i < _targets.Count; i++)
		{
			UnityEngine.Object target = _targets[i];
			if (target != null)
				s_AllowedTargets.Add(target);
		}
	}

	public static void ClearAllowedTargets()
	{
		s_AllowedTargets.Clear();
	}

	public static bool IsTargetAllowed(UnityEngine.Object _target)
	{
		return _target != null && s_AllowedTargets.Contains(_target);
	}
}

public interface ISquadDragSource
{
	IReadOnlyList<UnitId> DraggedUnits { get; }
	void NotifyDropAccepted();
}

public interface ISquadDropTarget
{
	bool TryAcceptUnits(IReadOnlyList<UnitId> _units);
	bool CanAcceptUnitsPreview(IReadOnlyList<UnitId> _units);
	void SetDragHighlight(bool _active, bool _valid);
}

public interface ISquadSubgroupDragSource
{
	SubgroupId DraggedSubgroupId { get; }
	void NotifyDropAccepted();
}

public interface ISquadSubgroupDropTarget
{
	bool TryAcceptSubgroup(SubgroupId _subgroupId);
	bool CanAcceptSubgroupPreview(SubgroupId _subgroupId);
	void SetDragHighlight(bool _active, bool _valid);
}
