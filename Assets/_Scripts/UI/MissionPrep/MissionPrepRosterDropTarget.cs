public interface IMissionPrepRosterDropTarget
{
	bool TryAccept(MissionPrepUnitCellView _cell);
	bool OwnsCell(MissionPrepUnitCellView _cell);
	bool CanAcceptPreview(MissionPrepUnitCellView _cell);
	void SetDragHighlight(bool _active, bool _valid);
}