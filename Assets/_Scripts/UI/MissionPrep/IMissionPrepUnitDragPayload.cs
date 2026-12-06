using System.Collections.Generic;

public interface IMissionPrepUnitDragPayload
{
	int ResolveCount(UnitId _cellUnitId);
	void CopyUnits(UnitId _cellUnitId, List<UnitId> _buffer);
}
