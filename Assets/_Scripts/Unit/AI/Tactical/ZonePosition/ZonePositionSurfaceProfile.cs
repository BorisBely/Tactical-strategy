using UnityEngine;

/// <summary>
/// Midpoint t on [tMin, tMax]. Deterministic. Not a future competence formula.
/// </summary>
public sealed class MidpointSurfacePositionSampler : ISurfacePositionSampler
{
	#region Public Fields
	public static readonly MidpointSurfacePositionSampler Instance = new MidpointSurfacePositionSampler();
	#endregion

	#region Public Methods
	public float SampleT(float _tMin, float _tMax)
	{
		return (_tMin + _tMax) * 0.5f;
	}
	#endregion
}

/// <summary>
/// Surface Solver parameters. Standoff / end margin are profile values, not frozen balance.
/// </summary>
public readonly struct ZonePositionSurfaceProfile
{
	#region Public Fields
	public readonly float StandoffMeters;
	public readonly float EndMarginMeters;
	public readonly ISurfacePositionSampler Sampler;
	public readonly IZonePositionClearanceProbe Clearance;
	#endregion

	#region Constructors
	public ZonePositionSurfaceProfile(
		float _standoffMeters,
		float _endMarginMeters,
		ISurfacePositionSampler _sampler,
		IZonePositionClearanceProbe _clearance)
	{
		StandoffMeters = Mathf.Max(0.05f, _standoffMeters);
		EndMarginMeters = Mathf.Max(0f, _endMarginMeters);
		Sampler = _sampler != null ? _sampler : MidpointSurfacePositionSampler.Instance;
		Clearance = _clearance;
	}
	#endregion

	#region Public Properties
	/// <summary>
	/// Prototype default matches bake StandOffMeters. Not a freeze.
	/// </summary>
	public static ZonePositionSurfaceProfile Default =>
		new ZonePositionSurfaceProfile(0.45f, 0f, MidpointSurfacePositionSampler.Instance, null);
	#endregion

	#region Public Methods
	public ZonePositionSurfaceProfile WithClearance(IZonePositionClearanceProbe _clearance)
	{
		return new ZonePositionSurfaceProfile(StandoffMeters, EndMarginMeters, Sampler, _clearance);
	}

	public ZonePositionSurfaceProfile WithStandoff(float _standoffMeters)
	{
		return new ZonePositionSurfaceProfile(_standoffMeters, EndMarginMeters, Sampler, Clearance);
	}
	#endregion
}
