using System.Collections.Generic;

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
