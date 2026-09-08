/// <summary>
/// Position lifecycle classifier. Observability for future #13.2D — not a new solver.
/// </summary>
public enum DiagnosticPositionLifecycle
{
	NoZone = 0,
	ZoneExists_NoUsablePosition = 1,
	DesiredPositionValid = 2,
	DestinationSet = 3,
	NavReached = 4,
	Acquired = 5,
	Occupied = 6
}

public struct DiagnosticPositionSnapshot
{
	public bool ZoneExists;
	public bool HasUsablePosition;
	public bool HasDesiredPosition;
	public bool HasDestination;
	public bool NavReached;
	public bool Acquired;
	public bool Occupied;
	public int CandidateId;
	public string CoverLabel;
}

/// <summary>Un-glues cover=0 / C0 / NoCandidate into a lifecycle.</summary>
public static class UnitDiagnosticPosition
{
	#region Public Methods
	public static DiagnosticPositionLifecycle Classify(in DiagnosticPositionSnapshot _snap)
	{
		if (_snap.Occupied)
			return DiagnosticPositionLifecycle.Occupied;
		if (_snap.Acquired)
			return DiagnosticPositionLifecycle.Acquired;
		if (_snap.NavReached)
			return DiagnosticPositionLifecycle.NavReached;
		if (_snap.HasDestination)
			return DiagnosticPositionLifecycle.DestinationSet;
		if (_snap.HasDesiredPosition)
			return DiagnosticPositionLifecycle.DesiredPositionValid;
		if (_snap.ZoneExists)
			return DiagnosticPositionLifecycle.ZoneExists_NoUsablePosition;
		return DiagnosticPositionLifecycle.NoZone;
	}

	public static string Format(in DiagnosticPositionSnapshot _snap, DiagnosticPositionLifecycle _lifecycle)
	{
		return "lifecycle=" + _lifecycle +
		       " zone=" + (_snap.ZoneExists ? "1" : "0") +
		       " usable=" + (_snap.HasUsablePosition ? "1" : "0") +
		       " desired=" + (_snap.HasDesiredPosition ? "1" : "0") +
		       " destination=" + (_snap.HasDestination ? "1" : "0") +
		       " navReached=" + (_snap.NavReached ? "1" : "0") +
		       " acquired=" + (_snap.Acquired ? "1" : "0") +
		       " occupied=" + (_snap.Occupied ? "1" : "0") +
		       " cover=" + (string.IsNullOrEmpty(_snap.CoverLabel) ? "none" : _snap.CoverLabel) +
		       " candidate=" + _snap.CandidateId;
	}

	public static void EmitIfChanged(UnityEngine.Component _actor, in DiagnosticPositionSnapshot _snap)
	{
		DiagnosticPositionLifecycle lifecycle = Classify(in _snap);
		string payload = Format(in _snap, lifecycle);
		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
		if (trace != null && !trace.NotePositionLifecycle(lifecycle, payload))
			return;

		UnitDiagnosticLog.Write(_actor, UnitActionLog.PositionChange, payload);
		switch (lifecycle)
		{
			case DiagnosticPositionLifecycle.NoZone:
				UnitDiagnosticCounters.AddPosition("NoZone");
				break;
			case DiagnosticPositionLifecycle.ZoneExists_NoUsablePosition:
				UnitDiagnosticCounters.AddPosition("NoUsablePosition");
				break;
			case DiagnosticPositionLifecycle.DesiredPositionValid:
				UnitDiagnosticCounters.AddPosition("DesiredPosition");
				break;
			case DiagnosticPositionLifecycle.Acquired:
				UnitDiagnosticCounters.AddPosition("Acquired");
				break;
			case DiagnosticPositionLifecycle.Occupied:
				UnitDiagnosticCounters.AddPosition("Occupied");
				break;
		}
	}
	#endregion
}
