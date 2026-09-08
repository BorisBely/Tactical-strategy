using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// D-01 spatial crowding telemetry. Not #16 formation. Individual tactic only.
/// </summary>
public struct DiagnosticSpatialSnapshot
{
	public float NearestAllyDistance;
	public float MedianAllyDistance;
	public bool HasAlly;
	public string NearestAlly;
	public bool NearestAllyOnFireRay;
	public int AlliesWithin1m;
	public int AlliesWithin2m;
	public bool SameDestination;
	public bool SameCover;
	public bool SameMissionPoint;
	public float NearestBlockerDistance;
	public string NearestBlocker;
}

/// <summary>SPATIAL_CONVERGENCE. Does not change movement or LoF.</summary>
public static class UnitDiagnosticSpatial
{
	#region Constants
	public const float SamePointMeters = 2f;
	public const float OnFireRayMeters = 0.4f;
	public const float NearEnemyMeters = 4f;
	#endregion

	#region Nested
	public struct AllySample
	{
		public string Slot;
		public Vector3 Position;
		public Vector3 Destination;
		public Vector3 MissionPoint;
		public int CoverId;
		public bool HasDestination;
		public bool HasMission;
	}
	#endregion

	#region Public Methods
	public static DiagnosticSpatialSnapshot Classify(
		Vector3 _self,
		Vector3 _destination,
		bool _hasDestination,
		Vector3 _mission,
		bool _hasMission,
		int _coverId,
		Vector3 _fireOrigin,
		Vector3 _fireTarget,
		bool _hasFireRay,
		IReadOnlyList<AllySample> _allies)
	{
		var snap = new DiagnosticSpatialSnapshot
		{
			NearestAllyDistance = float.PositiveInfinity,
			MedianAllyDistance = float.PositiveInfinity,
			NearestBlockerDistance = float.PositiveInfinity,
			NearestAlly = "none",
			NearestBlocker = "none"
		};
		if (_allies == null || _allies.Count == 0)
			return snap;

		var distances = new List<float>(_allies.Count);
		for (int i = 0; i < _allies.Count; i++)
		{
			AllySample ally = _allies[i];
			float dist = UnitDiagnosticCoverIdentity.PlanarDistance(_self, ally.Position);
			distances.Add(dist);
			if (dist < snap.NearestAllyDistance)
			{
				snap.NearestAllyDistance = dist;
				snap.NearestAlly = string.IsNullOrEmpty(ally.Slot) ? "none" : ally.Slot;
				snap.HasAlly = true;
			}

			if (dist <= 1f)
				snap.AlliesWithin1m++;
			if (dist <= 2f)
				snap.AlliesWithin2m++;

			if (_hasDestination && ally.HasDestination &&
			    UnitDiagnosticCoverIdentity.PlanarDistance(_destination, ally.Destination) <= SamePointMeters)
				snap.SameDestination = true;
			if (_hasMission && ally.HasMission &&
			    UnitDiagnosticCoverIdentity.PlanarDistance(_mission, ally.MissionPoint) <= SamePointMeters)
				snap.SameMissionPoint = true;
			if (_coverId > 0 && ally.CoverId == _coverId)
				snap.SameCover = true;

			if (_hasFireRay && IsOnSegment(ally.Position, _fireOrigin, _fireTarget, OnFireRayMeters))
			{
				snap.NearestAllyOnFireRay = true;
				if (dist < snap.NearestBlockerDistance)
				{
					snap.NearestBlockerDistance = dist;
					snap.NearestBlocker = string.IsNullOrEmpty(ally.Slot) ? "none" : ally.Slot;
				}
			}
		}

		distances.Sort();
		snap.MedianAllyDistance = Median(distances);
		if (!snap.HasAlly)
		{
			snap.NearestAllyDistance = -1f;
			snap.MedianAllyDistance = -1f;
		}

		if (snap.NearestAllyOnFireRay && snap.NearestBlocker == "none")
			snap.NearestBlocker = snap.NearestAlly;
		return snap;
	}

	public static bool IsOnSegment(Vector3 _point, Vector3 _origin, Vector3 _target, float _radius)
	{
		Vector3 a = Flatten(_origin);
		Vector3 b = Flatten(_target);
		Vector3 p = Flatten(_point);
		Vector3 ab = b - a;
		float magSq = ab.sqrMagnitude;
		if (magSq < 0.0001f)
			return (p - a).magnitude <= _radius;
		float t = Vector3.Dot(p - a, ab) / magSq;
		if (t < 0f || t > 1f)
			return false;
		Vector3 closest = a + ab * t;
		return (p - closest).magnitude <= _radius;
	}

	public static bool DestinationIsNearEnemy(float _distanceToEnemy, bool _hasEnemy)
	{
		return _hasEnemy && _distanceToEnemy >= 0f && _distanceToEnemy <= NearEnemyMeters;
	}

	public static string Format(in DiagnosticSpatialSnapshot _snap)
	{
		return "nearestAlly=" + (string.IsNullOrEmpty(_snap.NearestAlly) ? "none" : _snap.NearestAlly) +
		       " nearestAllyDistance=" + FormatDist(_snap.HasAlly, _snap.NearestAllyDistance) +
		       " medianAllyDistance=" + FormatDist(_snap.HasAlly, _snap.MedianAllyDistance) +
		       " nearestAllyOnFireRay=" + (_snap.NearestAllyOnFireRay ? "1" : "0") +
		       " alliesWithin1m=" + _snap.AlliesWithin1m +
		       " alliesWithin2m=" + _snap.AlliesWithin2m +
		       " sameDestination=" + (_snap.SameDestination ? "1" : "0") +
		       " sameCover=" + (_snap.SameCover ? "1" : "0") +
		       " sameMissionPoint=" + (_snap.SameMissionPoint ? "1" : "0") +
		       " nearestBlocker=" + (string.IsNullOrEmpty(_snap.NearestBlocker) ? "none" : _snap.NearestBlocker) +
		       " nearestBlockerDistance=" + FormatDist(
			       _snap.NearestAllyOnFireRay,
			       _snap.NearestBlockerDistance);
	}

	public static void EmitIfChanged(Component _actor, in DiagnosticSpatialSnapshot _snap)
	{
		string payload = Format(in _snap);
		string key =
			(_snap.NearestAlly ?? "none") +
			"|" + (_snap.SameDestination ? "1" : "0") +
			"|" + (_snap.SameMissionPoint ? "1" : "0") +
			"|" + (_snap.SameCover ? "1" : "0") +
			"|" + (_snap.NearestAllyOnFireRay ? "1" : "0") +
			"|" + _snap.AlliesWithin1m +
			"|" + _snap.AlliesWithin2m;
		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
		if (trace != null && !trace.NoteSpatialKey(key))
			return;

		UnitDiagnosticLog.Write(_actor, UnitActionLog.SpatialConvergence, payload);
		if (_snap.SameDestination)
			UnitDiagnosticCounters.AddSpatial("SameDestination");
		if (_snap.SameMissionPoint)
			UnitDiagnosticCounters.AddSpatial("SameMissionPoint");
		if (_snap.SameCover)
			UnitDiagnosticCounters.AddSpatial("SameCover");
		if (_snap.NearestAllyOnFireRay)
			UnitDiagnosticCounters.AddSpatial("OnFireRay");
		if (_snap.AlliesWithin1m > 0)
			UnitDiagnosticCounters.AddSpatial("AlliesWithin1m");
		if (_snap.AlliesWithin2m > 0)
			UnitDiagnosticCounters.AddSpatial("AlliesWithin2m");
		if (_snap.HasAlly && _snap.NearestAllyDistance >= 0f)
			UnitDiagnosticCounters.AddSample(UnitDiagnosticCounters.NearestAllyDistance, _snap.NearestAllyDistance);
	}
	#endregion

	#region Private Methods
	private static Vector3 Flatten(Vector3 _v)
	{
		return new Vector3(_v.x, 0f, _v.z);
	}

	private static float Median(List<float> _sorted)
	{
		if (_sorted == null || _sorted.Count == 0)
			return -1f;
		int mid = _sorted.Count / 2;
		if ((_sorted.Count & 1) == 1)
			return _sorted[mid];
		return (_sorted[mid - 1] + _sorted[mid]) * 0.5f;
	}

	private static string FormatDist(bool _has, float _value)
	{
		if (!_has || float.IsInfinity(_value) || _value < 0f)
			return "none";
		return UnitActionLog.F2(_value);
	}
	#endregion
}
