using UnityEngine;

/// <summary>
/// #13.2D production status.
/// </summary>
public enum ZonePositionStatus
{
	NoPosition = 0,
	Success = 1
}

/// <summary>
/// Contract-level failure. Surface and end solvers share these reasons; end details are not bake types.
/// </summary>
public enum ZonePositionFailureReason
{
	None = 0,
	NoZone = 1,
	InvalidZone = 2,
	NoNavMesh = 3,
	NoUnitFit = 4,
	NoValidRegion = 5,
	NoCandidatePosition = 6,
	NoFacingReference = 7,
	InvalidDirection = 8,
	NoSpaceOnSurface = 9
}

/// <summary>
/// #13.2D.9 diagnostic reason. Production output is still Hidden / Peek / Exposed.
/// </summary>
public enum ZoneExposureReason
{
	None = 0,
	HiddenByGeometry = 1,
	PartialExposure = 2,
	NoProtection = 3,
	InvalidPosition = 4,
	NoReference = 5
}

/// <summary>
/// Contract result value. Not #13.2E execution. None is NoPosition only.
/// </summary>
public enum ZoneExposureMode
{
	None = 0,
	Hidden = 1,
	Peek = 2,
	Exposed = 3
}

/// <summary>
/// Unit geometry / context for #13.2D. Capsule, clearance, preferred standoff. Not weapon role, rank, or #15A.
/// </summary>
public readonly struct ZonePositionUnitContext
{
	#region Public Fields
	public readonly int UnitId;
	public readonly float CapsuleRadius;
	public readonly float CapsuleHeight;
	public readonly Vector3 WorldPosition;
	public readonly float ClearanceMeters;
	public readonly float PreferredStandoffMeters;
	#endregion

	#region Constructors
	public ZonePositionUnitContext(
		int _unitId,
		float _capsuleRadius,
		float _capsuleHeight,
		Vector3 _worldPosition)
		: this(_unitId, _capsuleRadius, _capsuleHeight, _worldPosition, 0f, 0f)
	{
	}

	public ZonePositionUnitContext(
		int _unitId,
		float _capsuleRadius,
		float _capsuleHeight,
		Vector3 _worldPosition,
		float _clearanceMeters)
		: this(_unitId, _capsuleRadius, _capsuleHeight, _worldPosition, _clearanceMeters, 0f)
	{
	}

	public ZonePositionUnitContext(
		int _unitId,
		float _capsuleRadius,
		float _capsuleHeight,
		Vector3 _worldPosition,
		float _clearanceMeters,
		float _preferredStandoffMeters)
	{
		UnitId = _unitId;
		CapsuleRadius = _capsuleRadius;
		CapsuleHeight = _capsuleHeight;
		WorldPosition = _worldPosition;
		ClearanceMeters = Mathf.Max(0f, _clearanceMeters);
		PreferredStandoffMeters = Mathf.Max(0f, _preferredStandoffMeters);
	}
	#endregion
}

/// <summary>
/// NavMesh query. Point validity only. Not a route / Walk / Destination.
/// </summary>
public readonly struct ZonePositionNavContext
{
	#region Public Fields
	public readonly bool HasQuery;
	public readonly bool MeshAvailable;
	public readonly IZonePositionNavSampler Sampler;
	#endregion

	#region Constructors
	public ZonePositionNavContext(bool _hasQuery, bool _meshAvailable)
		: this(_hasQuery, _meshAvailable, null)
	{
	}

	public ZonePositionNavContext(bool _hasQuery, bool _meshAvailable, IZonePositionNavSampler _sampler)
	{
		HasQuery = _hasQuery;
		MeshAvailable = _meshAvailable;
		Sampler = _sampler;
	}
	#endregion

	#region Public Properties
	public static ZonePositionNavContext Missing => new ZonePositionNavContext(false, false, null);

	public static ZonePositionNavContext Available => new ZonePositionNavContext(true, true, null);

	public static ZonePositionNavContext NoMesh => new ZonePositionNavContext(true, false, null);
	#endregion
}

/// <summary>
/// Point-on-mesh probe for #13.2D.1. Not pathfinding.
/// </summary>
public interface IZonePositionNavSampler
{
	bool TrySample(Vector3 _world, out Vector3 _onMesh);
}

/// <summary>
/// Capsule / body fit at a candidate stance. Not CoverScore.
/// </summary>
public interface IZonePositionClearanceProbe
{
	bool HasClearance(Vector3 _position, Vector3 _protectionNormal);
}

/// <summary>
/// Picks t on the Surface interior interval. Not an end fallback. Not a tactical score.
/// </summary>
public interface ISurfacePositionSampler
{
	float SampleT(float _tMin, float _tMax);
}
