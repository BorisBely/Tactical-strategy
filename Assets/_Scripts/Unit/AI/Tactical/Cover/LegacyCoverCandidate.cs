using System;
using UnityEngine;

/// <summary>
/// Grid cell for shared cover queries. Not a designer CoverPoint.
/// </summary>
public readonly struct CoverRegionId : IEquatable<CoverRegionId>
{
	public readonly int X;
	public readonly int Z;

	public CoverRegionId(int _x, int _z)
	{
		X = _x;
		Z = _z;
	}

	public string LogLabel => "R" + X + "_" + Z;

	public bool Equals(CoverRegionId _other)
	{
		return X == _other.X && Z == _other.Z;
	}

	public override bool Equals(object _obj)
	{
		return _obj is CoverRegionId other && Equals(other);
	}

	public override int GetHashCode()
	{
		unchecked
		{
			return (X * 397) ^ Z;
		}
	}

	public static bool operator ==(CoverRegionId _a, CoverRegionId _b)
	{
		return _a.Equals(_b);
	}

	public static bool operator !=(CoverRegionId _a, CoverRegionId _b)
	{
		return !_a.Equals(_b);
	}
}

/// <summary>
/// Shared geometry of one tactical position. No “best cover”. Individual AI scores this separately.
/// #13.2G.3: LEGACY_TEST_ONLY for destination use. Production destination path is Zone
/// (ProtectionGeometry → ZonePositionSolver → ZoneTacticalDestination → #14).
/// Remaining production reads: #14 route hop scoring, legacy Search/Retreat/Flee/RTS, editor, tests.
/// Migration destination use is forbidden; rename to LegacyCoverCandidate deferred to #13.2G.4.
/// </summary>
public sealed class LegacyCoverCandidate
{
	public int CandidateId;
	public Vector3 Position;
	public Vector3 Normal;
	public CoverType CoverType;
	public bool StandingValid;
	public bool CrouchValid;
	public bool PartialValid;
	public bool CornerValid;
	public bool EdgeValid;
	public bool OpeningValid;
	public bool WindowValid;
	public bool EdgeSeed;
	public bool OpeningSeed;
	public Vector3 EdgeDirection;
	public Vector3 OpeningAxis;
	public Vector3 OpeningCenter;
	public Vector3 WindowCenter;
	public Vector3 WindowAxis;
	public float LeftOffset;
	public float RightOffset;
	public float OpeningWidth;
	public float WindowWidth;
	public bool HasFrame;
	public bool HasTransparentPane;
	public bool CornerSeed;
	public Vector3 CornerFacing;
	public Vector3 CornerNormalA;
	public Vector3 CornerNormalB;
	public Vector3 CornerVertex;
	public CoverCornerOrientation CornerOrientation;
	public CoverCapabilities Capabilities;
	public CoverProtectionProfile StandingProfile;
	public CoverProtectionProfile CrouchProfile;
	public bool NavMeshValid;
	public CoverRegionId RegionId;
	public int GeometryVersion;
	public CoverOccupancy Occupancy;

	public bool IsTacticalSelectable => CoverClassifier.IsTacticalType(CoverType);
}
