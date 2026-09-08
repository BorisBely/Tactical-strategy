/// <summary>
/// #13.2G.5 Final Legacy Removal Verification. Which production path produced a position:
/// exactly one canonical Zone path (ProtectionGeometry → ZonePositionSolver →
/// ZoneTacticalDestination → #14), legacy only inside allowed legacy consumers.
/// Verification marker + classification only — no deletion, no behavior change.
/// </summary>
public enum PositionProductionPath
{
	Unknown = 0,
	Zone = 1,
	Legacy = 2
}

/// <summary>
/// #13.2G.5 compile marker and MOVE_REQUEST destination-source classifier.
/// ZoneDesiredPosition is the single canonical production path.
/// MissionPoint / CoverSlot / EmergencyCover / TacticalReposition / SearchEvidence
/// are legacy consumers (Search/Retreat/Flee/RTS allowed). None is unclassified and forbidden.
/// </summary>
public static class LegacyFinalVerification
{
	#region Constants
	public const string CompileMarker = "G5-V1";
	#endregion

	#region Public Methods
	public static PositionProductionPath ProductionPathFor(DiagnosticDestinationSource _source)
	{
		if (_source == DiagnosticDestinationSource.ZoneDesiredPosition)
			return PositionProductionPath.Zone;
		if (_source == DiagnosticDestinationSource.None)
			return PositionProductionPath.Unknown;
		return PositionProductionPath.Legacy;
	}
	#endregion
}
