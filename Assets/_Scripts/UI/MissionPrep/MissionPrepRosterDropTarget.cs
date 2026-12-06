public interface IMissionPrepRosterDropTarget
{
	bool TryAccept(MissionPrepUnitCellView _cell);
	bool OwnsCell(MissionPrepUnitCellView _cell);
	void SetDragHighlight(bool _active);
}
