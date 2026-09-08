using UnityEngine;

/// <summary>
/// #13.2D.11 telemetry. Not the production DTO. Solve() does not call this.
/// </summary>
public static class ZonePositionSharedGeometryLog
{
	#region Public Methods
	public static string Format(in SharedProtectionGeometryView _geometry)
	{
		return "zoneId=" + _geometry.ZoneId +
		       " geometryVersion=" + _geometry.GeometryVersion +
		       " prepareCount=" + ZonePositionSharedGeometry.PrepareCount +
		       " geometryType=" + _geometry.GeometryType;
	}

	public static void Emit(Component _actor, in SharedProtectionGeometryView _geometry)
	{
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.SharedGeometry,
			Format(in _geometry));
	}
	#endregion
}
