using System.Collections.Generic;
using UnityEngine;

/// <summary>D-08B: why a ProtectionZone is not a usable runtime position. Not #13.2D.</summary>
public enum DiagnosticZoneUnusableReason
{
	None = 0,
	NoNavMesh = 1,
	NoClearance = 2,
	NoCapsuleFit = 3,
	NoRuntimePosition = 4,
	NoThreatFit = 5,
	NoCandidateSource = 6,
	GeometryInvalid = 7,
	Unknown = 8
}

public struct DiagnosticZoneUsabilitySnapshot
{
	public string Unit;
	public int ZoneId;
	public ProtectionZoneType ZoneType;

	public bool GeometryValid;
	public string GeometryReason;
	public bool GeometryEvaluated;

	public bool NavMeshValid;
	public string NavMeshReason;
	public bool NavMeshEvaluated;

	public bool CapsuleValid;
	public string CapsuleReason;
	public bool CapsuleEvaluated;

	public bool ClearanceValid;
	public string ClearanceReason;
	public bool ClearanceEvaluated;

	public bool ThreatInputPresent;
	public string ThreatReason;
	public bool ThreatEvaluated;
	public bool ThreatFit;

	public bool HasRuntimePosition;
	public bool HasCandidateSource;
	public bool ConsiderCandidateSource;

	public bool Usable;
	public DiagnosticZoneUnusableReason Reason;
}

public struct DiagnosticZoneCensusCounts
{
	public int Zones;
	public int Usable;
	public int GeometryValid;
	public int NoNavMesh;
	public int NoCapsuleFit;
	public int NoClearance;
	public int NoRuntimePosition;
	public int NoCandidateSource;
	public int NoThreatFit;
	public int GeometryInvalid;
	public int Other;
}

/// <summary>
/// Zone → usability diagnostic. Does not sample DesiredPosition / Facing / ExposureMode.
/// </summary>
public static class UnitDiagnosticZoneUsability
{
	#region Constants
	private const float c_MinExtent = 0.01f;
	private const float c_MinNormalSqr = 0.0001f;
	private const int c_MaxRegionChecks = 8;
	#endregion

	#region Private Fields
	private static int s_CensusedGeometryVersion = int.MinValue;
	#endregion

	#region Public Methods
	public static void Reset()
	{
		s_CensusedGeometryVersion = int.MinValue;
	}

	public static bool IsBakeError(int _protectionGeometryCount, int _coverCandidateCount)
	{
		return _protectionGeometryCount <= 0 && _coverCandidateCount <= 0;
	}

	public static DiagnosticZoneUnusableReason ClassifyCoverQueryUnusable(
		int _zoneCount,
		int _usableNow,
		int _legacyPointCount)
	{
		if (_usableNow > 0)
			return DiagnosticZoneUnusableReason.None;
		if (_zoneCount <= 0 && _legacyPointCount <= 0)
			return DiagnosticZoneUnusableReason.None;
		if (_zoneCount > 0 && _legacyPointCount <= 0)
			return DiagnosticZoneUnusableReason.NoCandidateSource;
		return DiagnosticZoneUnusableReason.NoRuntimePosition;
	}

	public static DiagnosticZoneUnusableReason Classify(in DiagnosticZoneUsabilitySnapshot _snap)
	{
		if (_snap.Usable)
			return DiagnosticZoneUnusableReason.None;
		if (_snap.GeometryEvaluated && !_snap.GeometryValid)
			return DiagnosticZoneUnusableReason.GeometryInvalid;
		if (_snap.NavMeshEvaluated && !_snap.NavMeshValid)
			return DiagnosticZoneUnusableReason.NoNavMesh;
		if (_snap.CapsuleEvaluated && !_snap.CapsuleValid)
			return DiagnosticZoneUnusableReason.NoCapsuleFit;
		if (_snap.ClearanceEvaluated && !_snap.ClearanceValid)
			return DiagnosticZoneUnusableReason.NoClearance;
		if (_snap.ThreatEvaluated && !_snap.ThreatFit)
			return DiagnosticZoneUnusableReason.NoThreatFit;
		if (_snap.ConsiderCandidateSource && !_snap.HasCandidateSource)
			return DiagnosticZoneUnusableReason.NoCandidateSource;
		if (!_snap.HasRuntimePosition)
			return DiagnosticZoneUnusableReason.NoRuntimePosition;
		return DiagnosticZoneUnusableReason.Unknown;
	}

	public static DiagnosticZoneUsabilitySnapshot ClassifyRecord(
		in BakedProtectionZoneRecord _zone,
		bool _hasCandidateSource,
		bool _threatInputPresent)
	{
		bool geometryValid = TryClassifyGeometry(in _zone, out string geometryReason);
		var snap = new DiagnosticZoneUsabilitySnapshot
		{
			ZoneId = _zone.ZoneId,
			ZoneType = _zone.GeometryType,
			GeometryEvaluated = true,
			GeometryValid = geometryValid,
			GeometryReason = geometryReason,
			NavMeshEvaluated = true,
			NavMeshValid = _zone.NavMeshValid,
			NavMeshReason = _zone.NavMeshValid ? "ok" : "BakeNavMeshInvalid",
			CapsuleEvaluated = false,
			CapsuleValid = false,
			CapsuleReason = "NotEvaluated",
			ClearanceEvaluated = false,
			ClearanceValid = false,
			ClearanceReason = "NotEvaluated",
			ThreatInputPresent = _threatInputPresent,
			ThreatReason = _threatInputPresent ? "Present" : "NoThreatInput",
			ThreatEvaluated = false,
			ThreatFit = false,
			HasRuntimePosition = false,
			HasCandidateSource = _hasCandidateSource,
			ConsiderCandidateSource = false,
			Usable = false
		};
		snap.Reason = Classify(in snap);
		if (!snap.Usable && snap.Reason == DiagnosticZoneUnusableReason.Unknown)
			snap.Reason = DiagnosticZoneUnusableReason.NoRuntimePosition;
		return snap;
	}

	public static bool TryClassifyGeometry(in BakedProtectionZoneRecord _zone, out string _reason)
	{
		if (!IsFinite(_zone.Center) || !IsFinite(_zone.Axis) || !IsFinite(_zone.SurfaceNormal))
		{
			_reason = "InvalidCenter";
			return false;
		}

		switch (_zone.GeometryType)
		{
			case ProtectionZoneType.Wall:
				if (_zone.Width < c_MinExtent)
				{
					_reason = "WidthTooSmall";
					return false;
				}

				if (_zone.ProtectionHeight < c_MinExtent)
				{
					_reason = "HeightTooSmall";
					return false;
				}

				if (_zone.SurfaceNormal.sqrMagnitude < c_MinNormalSqr)
				{
					_reason = "MissingNormal";
					return false;
				}

				break;
			case ProtectionZoneType.Opening:
				if (_zone.OpeningWidth < c_MinExtent && _zone.Width < c_MinExtent)
				{
					_reason = "WidthTooSmall";
					return false;
				}

				break;
			case ProtectionZoneType.Window:
				if (_zone.WindowWidth < c_MinExtent && _zone.OpeningWidth < c_MinExtent && _zone.Width < c_MinExtent)
				{
					_reason = "WidthTooSmall";
					return false;
				}

				break;
			case ProtectionZoneType.Corner:
				if (_zone.CornerMaxRadius < c_MinExtent && _zone.Width < c_MinExtent)
				{
					_reason = "WidthTooSmall";
					return false;
				}

				if (_zone.CornerNormalA.sqrMagnitude < c_MinNormalSqr &&
				    _zone.CornerNormalB.sqrMagnitude < c_MinNormalSqr &&
				    _zone.SurfaceNormal.sqrMagnitude < c_MinNormalSqr)
				{
					_reason = "MissingNormal";
					return false;
				}

				break;
			case ProtectionZoneType.Obstacle:
				if (_zone.Width < c_MinExtent &&
				    _zone.ObstacleExtents.sqrMagnitude < c_MinNormalSqr)
				{
					_reason = "WidthTooSmall";
					return false;
				}

				if (_zone.ProtectionHeight < c_MinExtent && _zone.ObstacleExtents.y < c_MinExtent)
				{
					_reason = "HeightTooSmall";
					return false;
				}

				break;
			case ProtectionZoneType.Edge:
				if (_zone.Width < c_MinExtent)
				{
					_reason = "WidthTooSmall";
					return false;
				}

				break;
			default:
				_reason = "UnknownType";
				return false;
		}

		_reason = "ok";
		return true;
	}

	public static string Format(in DiagnosticZoneUsabilitySnapshot _snap)
	{
		return "unit=" + OrNone(_snap.Unit) +
		       " zoneId=" + _snap.ZoneId +
		       " zoneType=" + _snap.ZoneType +
		       " geometryValid=" + Flag(_snap.GeometryValid) +
		       " geometryReason=" + OrNone(_snap.GeometryReason) +
		       " navMeshValid=" + Flag(_snap.NavMeshValid) +
		       " navMeshReason=" + OrNone(_snap.NavMeshReason) +
		       " capsuleValid=" + Flag(_snap.CapsuleValid) +
		       " capsuleReason=" + OrNone(_snap.CapsuleReason) +
		       " clearanceValid=" + Flag(_snap.ClearanceValid) +
		       " clearanceReason=" + OrNone(_snap.ClearanceReason) +
		       " threatInputPresent=" + Flag(_snap.ThreatInputPresent) +
		       " threatReason=" + OrNone(_snap.ThreatReason) +
		       " usable=" + Flag(_snap.Usable) +
		       " reason=" + _snap.Reason;
	}

	public static string FormatSummary(
		string _unit,
		string _region,
		in DiagnosticZoneCensusCounts _counts,
		DiagnosticZoneUnusableReason _queryReason)
	{
		return "unit=" + OrNone(_unit) +
		       " region=" + OrNone(_region) +
		       " zones=" + _counts.Zones +
		       " usable=" + _counts.Usable +
		       " geometryValid=" + _counts.GeometryValid +
		       " NoNavMesh=" + _counts.NoNavMesh +
		       " NoCapsuleFit=" + _counts.NoCapsuleFit +
		       " NoClearance=" + _counts.NoClearance +
		       " NoRuntimePosition=" + _counts.NoRuntimePosition +
		       " NoCandidateSource=" + _counts.NoCandidateSource +
		       " Other=" + _counts.Other +
		       " queryReason=" + _queryReason;
	}

	public static DiagnosticZoneCensusCounts Count(
		IReadOnlyList<BakedProtectionZoneRecord> _zones,
		bool _hasCandidateSource,
		bool _threatInputPresent)
	{
		var counts = default(DiagnosticZoneCensusCounts);
		if (_zones == null)
			return counts;
		counts.Zones = _zones.Count;
		for (int i = 0; i < _zones.Count; i++)
			AddCount(ref counts, ClassifyRecord(_zones[i], _hasCandidateSource, _threatInputPresent));
		return counts;
	}

	public static void EmitForQuery(
		Component _actor,
		in CoverSituation _situation,
		in DiagnosticCoverQuerySnapshot _query,
		IReadOnlyList<LegacyCoverCandidate> _candidates)
	{
		bool hasCandidateSource = _query.LegacyPointCount > 0 ||
		                          (_candidates != null && _candidates.Count > 0);
		bool threatPresent = _situation.HasThreatDirection;
		TacticalWorld world = TacticalWorld.Find(null);
		IReadOnlyList<BakedProtectionZoneRecord> zones = world != null ? world.Zones : null;
		CensusIfNeeded(zones, hasCandidateSource, threatPresent, _query.GeometryVersion);

		DiagnosticZoneCensusCounts counts = Count(zones, hasCandidateSource, threatPresent);
		DiagnosticZoneUnusableReason queryReason = ClassifyCoverQueryUnusable(
			_query.ZoneCount,
			_query.UsableNow,
			_query.LegacyPointCount);
		string unit = _actor != null ? UnitActionLog.Slot(_actor) : _query.Unit;
		string summary = FormatSummary(unit, _query.Region, in counts, queryReason);
		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
		if (trace == null || trace.NoteZoneUsabilitySummaryKey(summary))
			UnitDiagnosticLog.Write(_actor, UnitActionLog.ZoneUsabilitySummary, summary);

		EmitRegionChecks(_actor, unit, zones, _situation.RegionId, hasCandidateSource, threatPresent);
	}

	public static string UnusableLabel(DiagnosticZoneUnusableReason _reason)
	{
		return _reason == DiagnosticZoneUnusableReason.None ? "none" : _reason.ToString();
	}
	#endregion

	#region Private Methods
	private static void CensusIfNeeded(
		IReadOnlyList<BakedProtectionZoneRecord> _zones,
		bool _hasCandidateSource,
		bool _threatInputPresent,
		int _geometryVersion)
	{
		if (_zones == null || _zones.Count == 0)
			return;
		if (s_CensusedGeometryVersion == _geometryVersion)
			return;
		s_CensusedGeometryVersion = _geometryVersion;
		DiagnosticZoneCensusCounts counts = default;
		counts.Zones = _zones.Count;
		for (int i = 0; i < _zones.Count; i++)
		{
			DiagnosticZoneUsabilitySnapshot snap = ClassifyRecord(
				_zones[i],
				_hasCandidateSource,
				_threatInputPresent);
			snap.Unit = "census";
			AddCount(ref counts, in snap);
			UnitDiagnosticCounters.AddZoneReason(snap.Usable, snap.Reason);
			if (UnitActionLog.Enabled)
				UnitActionLog.Timeline(UnitActionLog.ZoneUsabilityCheck, Format(in snap));
		}

		UnitDiagnosticCounters.NoteZoneCensus(counts.Zones, counts.Usable);
		int openingZones = 0;
		int windowZones = 0;
		for (int i = 0; i < _zones.Count; i++)
		{
			if (_zones[i].GeometryType == ProtectionZoneType.Opening)
				openingZones++;
			else if (_zones[i].GeometryType == ProtectionZoneType.Window)
				windowZones++;
		}

		UnitDiagnosticCounters.NoteOpeningZones(openingZones);
		UnitDiagnosticCounters.NoteWindowZones(windowZones);
	}

	private static void EmitRegionChecks(
		Component _actor,
		string _unit,
		IReadOnlyList<BakedProtectionZoneRecord> _zones,
		CoverRegionId _region,
		bool _hasCandidateSource,
		bool _threatInputPresent)
	{
		if (_zones == null || _actor == null)
			return;
		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
		if (trace != null && !trace.TryBeginZoneUsabilityChecks())
			return;
		int[] emitted = new int[9];
		for (int i = 0; i < _zones.Count; i++)
		{
			BakedProtectionZoneRecord zone = _zones[i];
			if (zone.RegionX != _region.X || zone.RegionZ != _region.Z)
				continue;
			DiagnosticZoneUsabilitySnapshot snap = ClassifyRecord(
				zone,
				_hasCandidateSource,
				_threatInputPresent);
			snap.Unit = _unit;
			int reasonIndex = (int)snap.Reason;
			if (reasonIndex < 0 || reasonIndex >= emitted.Length)
				reasonIndex = (int)DiagnosticZoneUnusableReason.Unknown;
			if (emitted[reasonIndex] >= c_MaxRegionChecks)
				continue;
			emitted[reasonIndex]++;
			UnitDiagnosticLog.Write(_actor, UnitActionLog.ZoneUsabilityCheck, Format(in snap));
		}
	}

	private static void AddCount(ref DiagnosticZoneCensusCounts _counts, in DiagnosticZoneUsabilitySnapshot _snap)
	{
		if (_snap.GeometryValid)
			_counts.GeometryValid++;
		if (_snap.Usable)
		{
			_counts.Usable++;
			return;
		}

		switch (_snap.Reason)
		{
			case DiagnosticZoneUnusableReason.NoNavMesh:
				_counts.NoNavMesh++;
				break;
			case DiagnosticZoneUnusableReason.NoCapsuleFit:
				_counts.NoCapsuleFit++;
				break;
			case DiagnosticZoneUnusableReason.NoClearance:
				_counts.NoClearance++;
				break;
			case DiagnosticZoneUnusableReason.NoRuntimePosition:
				_counts.NoRuntimePosition++;
				_counts.Other++;
				break;
			case DiagnosticZoneUnusableReason.NoCandidateSource:
				_counts.NoCandidateSource++;
				_counts.Other++;
				break;
			case DiagnosticZoneUnusableReason.NoThreatFit:
				_counts.NoThreatFit++;
				_counts.Other++;
				break;
			case DiagnosticZoneUnusableReason.GeometryInvalid:
				_counts.GeometryInvalid++;
				_counts.Other++;
				break;
			default:
				_counts.Other++;
				break;
		}
	}

	private static bool IsFinite(Vector3 _value)
	{
		return !(float.IsNaN(_value.x) || float.IsNaN(_value.y) || float.IsNaN(_value.z) ||
		         float.IsInfinity(_value.x) || float.IsInfinity(_value.y) || float.IsInfinity(_value.z));
	}

	private static string OrNone(string _value)
	{
		return string.IsNullOrEmpty(_value) ? "none" : _value;
	}

	private static string Flag(bool _value)
	{
		return _value ? "1" : "0";
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		Reset();
	}
	#endregion
}
