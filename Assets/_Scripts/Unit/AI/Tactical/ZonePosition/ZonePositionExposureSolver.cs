using UnityEngine;

/// <summary>
/// #13.2D.9 ExposureMode. Input is an already chosen DesiredPosition + DesiredFacing.
/// Does not re-select stance. Does not Lean / Fire / Move / CoverScore.
/// </summary>
public static class ZonePositionExposureSolver
{
	#region Public Methods
	public static ZonePositionResult EvaluateExposure(
		in ZonePositionResult _position,
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit)
	{
		return EvaluateExposure(in _position, _zone, in _threat, in _unit, ZonePositionNavContext.Available);
	}

	public static ZonePositionResult EvaluateExposure(
		in ZonePositionResult _position,
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav)
	{
		if (_position.Status != ZonePositionStatus.Success)
			return _position;

		if (_zone == null)
			return _position.WithExposure(ZoneExposureMode.Hidden, ZoneExposureReason.NoReference);

		if (!ZonePositionExposureMath.TryClassify(
			    _zone,
			    _position.DesiredPosition,
			    _position.DesiredFacing,
			    in _threat,
			    in _unit,
			    out ZoneExposureMode mode,
			    out ZoneExposureReason reason))
			return _position.WithExposure(ZoneExposureMode.Hidden, ZoneExposureReason.NoReference);

		if (!_nav.HasQuery || !_nav.MeshAvailable)
			reason = ZoneExposureReason.InvalidPosition;

		return _position.WithExposure(mode, reason);
	}
	#endregion
}
