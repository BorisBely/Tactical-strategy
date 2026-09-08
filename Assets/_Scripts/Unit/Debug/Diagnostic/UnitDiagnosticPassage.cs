using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Pre-fire passage / first-opening nav stall. Observability only.
/// Does not change #14 acquire (0.60) or stuck remaining (0.05).
/// </summary>
public enum DiagnosticPassageEvent
{
	None = 0,
	Enter = 1,
	Sample = 2,
	Stall = 3,
	Corner = 4,
	Exit = 5,
	PendingSolve = 6
}

public struct DiagnosticPassageSnapshot
{
	public DiagnosticPassageEvent Event;
	public string Phase;
	public bool HasShot;
	public int OpeningId;
	public string OpeningType;
	public float DistOpening;
	public Vector3 OpeningPos;
	public bool HasOpening;
	public int JambId;
	public float DistJamb;
	public bool HasJamb;
	public float Velocity;
	public float AgentSpeed;
	public float Remaining;
	public bool RemainingFinite;
	public string PathStatus;
	public Vector3 Position;
	public Vector3 Destination;
	public bool HasDestination;
	public float DistDestination;
	public float AgentRadius;
	public bool AutoBraking;
	public string Avoidance;
	public Vector3 NextCorner;
	public float DistCorner;
	public int CornerIndex;
	public bool HasCorner;
	public bool PathPending;
	public bool RemainingKnown;
	public DiagnosticNavRemainingKind RemainingKind;
	public DiagnosticPassageMotion Motion;
}

/// <summary>Logs speed and stall at the first opening / path corner before the first shot.</summary>
public static class UnitDiagnosticPassage
{
	#region Constants
	public const float ApproachMeters = 4f;
	public const float StallVelocity = 0.15f;
	public const float StallFarRemaining = 0.35f;
	public const float CornerApproachMeters = 1.25f;
	public const float SampleIntervalSeconds = 0.2f;
	public const float StallIntervalSeconds = 0.35f;
	#endregion

	#region Private Fields
	private static IReadOnlyList<BakedProtectionZoneRecord> s_Zones;
	private static int s_ZoneStamp = -1;
	#endregion

	#region Public Methods
	public static bool IsOpeningKind(ProtectionZoneType _type, ProtectionEdgeKind _edge)
	{
		return _type == ProtectionZoneType.Opening ||
		       _type == ProtectionZoneType.Window ||
		       (_type == ProtectionZoneType.Edge && _edge == ProtectionEdgeKind.OpeningJamb);
	}

	public static bool IsStall(
		float _velocity,
		bool _remainingFinite,
		float _remaining,
		float _distDestination,
		bool _hasDestination)
	{
		return IsStall(
			_velocity,
			_remainingFinite,
			_remaining,
			_distDestination,
			_hasDestination,
			false,
			true,
			NavMeshPathStatus.PathComplete);
	}

	public static bool IsStall(
		float _velocity,
		bool _remainingFinite,
		float _remaining,
		float _distDestination,
		bool _hasDestination,
		bool _pathPending,
		bool _hasPath,
		NavMeshPathStatus _pathStatus)
	{
		return TacticalNavIssueMath.ClassifyMotion(
			       _velocity,
			       _hasDestination,
			       _pathPending,
			       _hasPath,
			       _pathStatus,
			       _remainingFinite,
			       _remaining,
			       _distDestination) == DiagnosticPassageMotion.Stall;
	}

	public static string Format(in DiagnosticPassageSnapshot _snap)
	{
		return "phase=" + (string.IsNullOrEmpty(_snap.Phase) ? "preFire" : _snap.Phase) +
		       " event=" + _snap.Event +
		       " hasShot=" + (_snap.HasShot ? "1" : "0") +
		       " openingId=" + (_snap.HasOpening ? _snap.OpeningId.ToString() : "none") +
		       " openingType=" + (string.IsNullOrEmpty(_snap.OpeningType) ? "none" : _snap.OpeningType) +
		       " distOpening=" + (_snap.HasOpening ? UnitActionLog.F2(_snap.DistOpening) : "n/a") +
		       " openingPos=" + (_snap.HasOpening ? UnitActionLog.Vec(_snap.OpeningPos) : "none") +
		       " jambId=" + (_snap.HasJamb ? _snap.JambId.ToString() : "none") +
		       " distJamb=" + (_snap.HasJamb ? UnitActionLog.F2(_snap.DistJamb) : "n/a") +
		       " vel=" + UnitActionLog.F2(_snap.Velocity) +
		       " agentSpeed=" + UnitActionLog.F2(_snap.AgentSpeed) +
		       " remaining=" + (_snap.RemainingFinite ? UnitActionLog.F2(_snap.Remaining) : "inf") +
		       " remainingFinite=" + (_snap.RemainingFinite ? "1" : "0") +
		       " pathStatus=" + (string.IsNullOrEmpty(_snap.PathStatus) ? "none" : _snap.PathStatus) +
		       " destDist=" + (_snap.HasDestination ? UnitActionLog.F2(_snap.DistDestination) : "n/a") +
		       " dest=" + (_snap.HasDestination ? UnitActionLog.Vec(_snap.Destination) : "none") +
		       " pos=" + UnitActionLog.Vec(_snap.Position) +
		       " agentRadius=" + UnitActionLog.F2(_snap.AgentRadius) +
		       " autoBraking=" + (_snap.AutoBraking ? "1" : "0") +
		       " avoidance=" + (string.IsNullOrEmpty(_snap.Avoidance) ? "n/a" : _snap.Avoidance) +
		       " nextCorner=" + (_snap.HasCorner ? UnitActionLog.Vec(_snap.NextCorner) : "none") +
		       " distCorner=" + (_snap.HasCorner ? UnitActionLog.F2(_snap.DistCorner) : "n/a") +
		       " cornerIndex=" + (_snap.HasCorner ? _snap.CornerIndex.ToString() : "n/a") +
		       " pathPending=" + (_snap.PathPending ? "1" : "0") +
		       " remainingKnown=" + (_snap.RemainingKnown ? "1" : "0") +
		       " remainingKind=" + _snap.RemainingKind +
		       " motion=" + _snap.Motion;
	}

	public static void Tick(Component _actor, NavMeshAgent _agent, UnitWeaponFireController _fire)
	{
		if (!UnitActionLog.Enabled || _actor == null)
			return;

		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
		bool hasShot = (trace != null && trace.FirstFireRecorded) ||
		               (_fire != null && _fire.HasAttemptedShot);
		if (hasShot)
			return;

		if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
			return;

		bool hasDest = _agent.hasPath || _agent.pathPending;
		Vector3 dest = hasDest ? _agent.destination : default;
		Vector3 pos = _actor.transform.position;
		float destDist = hasDest
			? UnitDiagnosticCoverIdentity.PlanarDistance(pos, dest)
			: 0f;
		float remaining = 0f;
		bool remainingFinite = false;
		if (hasDest && !_agent.pathPending)
		{
			remaining = _agent.remainingDistance;
			remainingFinite = !float.IsPositiveInfinity(remaining) && !float.IsNaN(remaining);
		}

		bool pathComplete = _agent.hasPath && !_agent.pathPending &&
		                    _agent.pathStatus == NavMeshPathStatus.PathComplete;
		DiagnosticNavRemainingKind remainingKind = TacticalNavIssueMath.ClassifyRemaining(
			_agent.pathPending,
			_agent.hasPath || _agent.pathPending,
			_agent.pathStatus,
			pathComplete,
			remainingFinite);
		bool remainingKnown = TacticalNavIssueMath.RemainingIsUsableDistance(remainingKind);

		float vel = new Vector3(_agent.velocity.x, 0f, _agent.velocity.z).magnitude;
		FindNearestOpening(pos, out bool hasOpening, out int openingId, out string openingType,
			out Vector3 openingPos, out float distOpening);
		FindNearestJamb(pos, out bool hasJamb, out int jambId, out float distJamb);
		ReadNextCorner(_agent, pos, out bool hasCorner, out Vector3 nextCorner, out float distCorner,
			out int cornerIndex);

		bool nearOpening = hasOpening && distOpening <= ApproachMeters;
		bool nearJamb = hasJamb && distJamb <= ApproachMeters;
		bool nearPathCorner = hasCorner && distCorner <= CornerApproachMeters;
		bool inBand = nearOpening || nearJamb;
		if (!inBand && (trace == null || !trace.InsideOpening))
			return;

		if (trace != null && !trace.HasFirstOpening)
		{
			if (hasOpening)
				trace.NoteFirstOpening(openingId);
			else if (hasJamb)
				trace.NoteFirstOpening(jambId);
		}

		if (trace != null && trace.HasFirstOpening && hasOpening && openingId != trace.FirstOpeningId)
		{
			PreferLockedOpening(trace.FirstOpeningId, pos, ref hasOpening, ref openingId, ref openingType,
				ref openingPos, ref distOpening);
		}

		var snap = new DiagnosticPassageSnapshot
		{
			Phase = "preFire",
			HasShot = false,
			OpeningId = openingId,
			OpeningType = openingType,
			DistOpening = distOpening,
			OpeningPos = openingPos,
			HasOpening = hasOpening,
			JambId = jambId,
			DistJamb = distJamb,
			HasJamb = hasJamb,
			Velocity = vel,
			AgentSpeed = _agent.speed,
			Remaining = remaining,
			RemainingFinite = remainingFinite,
			PathStatus = UnitActionLog.AgentPath(_agent),
			Position = pos,
			Destination = dest,
			HasDestination = hasDest,
			DistDestination = destDist,
			AgentRadius = _agent.radius,
			AutoBraking = _agent.autoBraking,
			Avoidance = _agent.obstacleAvoidanceType.ToString(),
			NextCorner = nextCorner,
			DistCorner = distCorner,
			CornerIndex = cornerIndex,
			HasCorner = hasCorner,
			PathPending = _agent.pathPending,
			RemainingKnown = remainingKnown,
			RemainingKind = remainingKind,
			Motion = TacticalNavIssueMath.ClassifyMotion(
				vel,
				hasDest,
				_agent.pathPending,
				_agent.hasPath,
				_agent.pathStatus,
				remainingKnown,
				remaining,
				destDist)
		};

		bool inside = nearOpening || nearJamb;
		bool wasInside = trace != null && trace.InsideOpening;
		if (inside && !wasInside)
			Emit(_actor, DiagnosticPassageEvent.Enter, in snap, true);
		else if (!inside && wasInside)
			Emit(_actor, DiagnosticPassageEvent.Exit, in snap, true);

		if (trace != null)
			trace.NoteInsideOpening(inside);

		if (snap.Motion == DiagnosticPassageMotion.PendingSolve &&
		    (trace == null || trace.AllowPassageStall(Time.time, StallIntervalSeconds)))
			Emit(_actor, DiagnosticPassageEvent.PendingSolve, in snap, true);
		else if (snap.Motion == DiagnosticPassageMotion.Stall &&
		         (trace == null || trace.AllowPassageStall(Time.time, StallIntervalSeconds)))
			Emit(_actor, DiagnosticPassageEvent.Stall, in snap, true);

		if (nearPathCorner &&
		    (trace == null || trace.NotePassageCorner(cornerIndex)))
			Emit(_actor, DiagnosticPassageEvent.Corner, in snap, true);

		if (inside && (trace == null || trace.AllowPassageSample(Time.time, SampleIntervalSeconds)))
			Emit(_actor, DiagnosticPassageEvent.Sample, in snap, false);
	}
	#endregion

	#region Private Methods
	private static void Emit(
		Component _actor,
		DiagnosticPassageEvent _event,
		in DiagnosticPassageSnapshot _snap,
		bool _timeline)
	{
		DiagnosticPassageSnapshot snap = _snap;
		snap.Event = _event;
		string payload = Format(in snap);
		if (_timeline)
			UnitDiagnosticLog.Write(_actor, UnitActionLog.NavPassage, payload);
		else
		{
			string prefix = UnitDiagnosticLog.Prefix(_actor);
			UnitActionLog.Write(_actor, UnitActionLog.NavPassage, prefix + payload);
		}

		switch (_event)
		{
			case DiagnosticPassageEvent.Enter:
				UnitDiagnosticCounters.AddNav("PassageEnter");
				break;
			case DiagnosticPassageEvent.Stall:
				UnitDiagnosticCounters.AddNav("PassageStall");
				break;
			case DiagnosticPassageEvent.PendingSolve:
				UnitDiagnosticCounters.AddNav("PassagePendingSolve");
				break;
			case DiagnosticPassageEvent.Corner:
				UnitDiagnosticCounters.AddNav("PassageCorner");
				break;
			case DiagnosticPassageEvent.Exit:
				UnitDiagnosticCounters.AddNav("PassageExit");
				break;
			case DiagnosticPassageEvent.Sample:
				UnitDiagnosticCounters.AddNav("PassageSample");
				break;
		}
	}

	private static void FindNearestOpening(
		Vector3 _pos,
		out bool _has,
		out int _id,
		out string _type,
		out Vector3 _center,
		out float _dist)
	{
		_has = false;
		_id = 0;
		_type = "none";
		_center = default;
		_dist = float.PositiveInfinity;
		IReadOnlyList<BakedProtectionZoneRecord> zones = ResolveZones();
		if (zones == null)
			return;
		for (int i = 0; i < zones.Count; i++)
		{
			BakedProtectionZoneRecord zone = zones[i];
			if (zone.GeometryType != ProtectionZoneType.Opening &&
			    zone.GeometryType != ProtectionZoneType.Window)
				continue;
			Vector3 center = zone.OpeningCenter.sqrMagnitude > 0.01f
				? zone.OpeningCenter
				: zone.Center;
			float dist = UnitDiagnosticCoverIdentity.PlanarDistance(_pos, center);
			if (dist >= _dist)
				continue;
			_has = true;
			_id = zone.ZoneId;
			_type = zone.GeometryType.ToString();
			_center = center;
			_dist = dist;
		}
	}

	private static void FindNearestJamb(
		Vector3 _pos,
		out bool _has,
		out int _id,
		out float _dist)
	{
		_has = false;
		_id = 0;
		_dist = float.PositiveInfinity;
		IReadOnlyList<BakedProtectionZoneRecord> zones = ResolveZones();
		if (zones == null)
			return;
		for (int i = 0; i < zones.Count; i++)
		{
			BakedProtectionZoneRecord zone = zones[i];
			if (zone.GeometryType != ProtectionZoneType.Edge ||
			    zone.EdgeKind != ProtectionEdgeKind.OpeningJamb)
				continue;
			float dist = UnitDiagnosticCoverIdentity.PlanarDistance(_pos, zone.Center);
			if (dist >= _dist)
				continue;
			_has = true;
			_id = zone.ZoneId;
			_dist = dist;
		}
	}

	private static void PreferLockedOpening(
		int _lockedId,
		Vector3 _pos,
		ref bool _has,
		ref int _id,
		ref string _type,
		ref Vector3 _center,
		ref float _dist)
	{
		IReadOnlyList<BakedProtectionZoneRecord> zones = ResolveZones();
		if (zones == null)
			return;
		for (int i = 0; i < zones.Count; i++)
		{
			BakedProtectionZoneRecord zone = zones[i];
			if (zone.ZoneId != _lockedId)
				continue;
			Vector3 center = zone.OpeningCenter.sqrMagnitude > 0.01f
				? zone.OpeningCenter
				: zone.Center;
			_has = true;
			_id = zone.ZoneId;
			_type = zone.GeometryType.ToString();
			_center = center;
			_dist = UnitDiagnosticCoverIdentity.PlanarDistance(_pos, center);
			return;
		}
	}

	private static void ReadNextCorner(
		NavMeshAgent _agent,
		Vector3 _pos,
		out bool _has,
		out Vector3 _corner,
		out float _dist,
		out int _index)
	{
		_has = false;
		_corner = default;
		_dist = float.PositiveInfinity;
		_index = -1;
		if (_agent.path == null || _agent.path.corners == null || _agent.path.corners.Length < 2)
			return;
		Vector3[] corners = _agent.path.corners;
		int best = -1;
		float bestDist = float.PositiveInfinity;
		for (int i = 1; i < corners.Length; i++)
		{
			float dist = UnitDiagnosticCoverIdentity.PlanarDistance(_pos, corners[i]);
			if (dist >= bestDist)
				continue;
			best = i;
			bestDist = dist;
		}

		if (best < 0)
			return;
		_has = true;
		_index = best;
		_corner = corners[best];
		_dist = bestDist;
	}

	private static IReadOnlyList<BakedProtectionZoneRecord> ResolveZones()
	{
		TacticalWorld world = TacticalWorld.Find(null);
		if (world == null)
		{
			s_Zones = null;
			s_ZoneStamp = -1;
			return null;
		}

		int stamp = world.ZoneCount * 397 + world.GetEntityId().GetHashCode();
		if (s_Zones != null && stamp == s_ZoneStamp)
			return s_Zones;
		s_Zones = world.Zones;
		s_ZoneStamp = stamp;
		return s_Zones;
	}
	#endregion
}
