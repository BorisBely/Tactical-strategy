using System.Collections.Generic;

public enum SquadDropPreviewState
{
	Invalid = 0,
	Valid = 1,
	NoOp = 2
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
