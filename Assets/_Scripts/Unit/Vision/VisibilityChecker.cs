using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Raycast / hit-zone LOS checks for vision detection.
/// Answers physical visibility and visible aim point — not combat target selection.
/// </summary>
public sealed class VisibilityChecker
{
	#region Private Fields
	private readonly Transform m_SelfRoot;
	private readonly RaycastHit[] m_Hits;
	private readonly List<UnitBodyHitZoneVisionUtility.VisionAimCandidate> m_AimCandidateScratch;
	private readonly List<(Vector3 from, Vector3 to, bool hitTarget)> m_DebugRays;
	private LayerMask m_LayerMask;
	private QueryTriggerInteraction m_QueryTriggerInteraction;
	private float m_VisionRange;
	private bool m_DrawVisionGizmos;
	private VisionScanStats m_Stats;
	public bool LastLosWasBlocked { get; private set; }
	public string LastLosBlocker { get; private set; }
	public CheapExposureSample LastCheapExposure { get; private set; }
	#endregion

	#region Types
	/// <summary>
	/// Far-optic cheap LOS: Head / Chest / Abdomen, one ray each.
	/// Exposure01 = visible / tested — not a boolean.
	/// </summary>
	public struct CheapExposureSample
	{
		public bool HeadTested;
		public bool ChestTested;
		public bool AbdomenTested;
		public bool HeadVisible;
		public bool ChestVisible;
		public bool AbdomenVisible;
		public int TestedZones;
		public int VisibleZones;
		public float Exposure01;
		public Vector3 AimPoint;
		public bool HasLos;

		public string FormatZones()
		{
			return
				$"Chest   visible={(ChestVisible ? 1 : 0)} tested={(ChestTested ? 1 : 0)}\n" +
				$"Head    visible={(HeadVisible ? 1 : 0)} tested={(HeadTested ? 1 : 0)}\n" +
				$"Abdomen visible={(AbdomenVisible ? 1 : 0)} tested={(AbdomenTested ? 1 : 0)}\n" +
				$"VisibleZones={VisibleZones}/{TestedZones}\n" +
				$"Exposure01={Exposure01:0.00}";
		}
	}
	#endregion

	#region Construction
	public VisibilityChecker(
		Transform _selfRoot,
		RaycastHit[] _hits,
		List<UnitBodyHitZoneVisionUtility.VisionAimCandidate> _aimCandidateScratch,
		List<(Vector3 from, Vector3 to, bool hitTarget)> _debugRays)
	{
		m_SelfRoot = _selfRoot;
		m_Hits = _hits;
		m_AimCandidateScratch = _aimCandidateScratch;
		m_DebugRays = _debugRays;
	}
	#endregion

	#region Public Methods
	public void Configure(LayerMask _layerMask, QueryTriggerInteraction _queryTriggerInteraction, float _visionRange, bool _drawGizmos)
	{
		m_LayerMask = _layerMask;
		m_QueryTriggerInteraction = _queryTriggerInteraction;
		m_VisionRange = _visionRange;
		m_DrawVisionGizmos = _drawGizmos;
	}

	public void BindStats(VisionScanStats _stats)
	{
		m_Stats = _stats;
	}

	public void ClearDebugRays()
	{
		m_DebugRays.Clear();
	}

	public bool TryFindBestVisibleAimPointFromHitZones(
		Vector3 _eye,
		UnitBodyHitZone[] _hitZones,
		Transform _opponentRoot,
		out Vector3 _aimPoint,
		out float _exposure01)
	{
		_aimPoint = Vector3.zero;
		_exposure01 = 0f;
		bool found = false;
		float bestWeight = float.MinValue;
		float totalWeight = 0f;
		float visibleWeight = 0f;

		for (int z = 0; z < _hitZones.Length; z++)
		{
			UnitBodyHitZone zone = _hitZones[z];
			if (!UnitBodyHitZoneVisionUtility.IsUsableVisionZone(zone, out Collider zoneCol))
				continue;

			UnitBodyHitZoneVisionUtility.BuildAimCandidates(zone.BodyPart, zoneCol, m_AimCandidateScratch);
			for (int i = 0; i < m_AimCandidateScratch.Count; i++)
			{
				m_Stats?.AddHitZoneCheck();
				UnitBodyHitZoneVisionUtility.VisionAimCandidate candidate = m_AimCandidateScratch[i];
				float weight = Mathf.Max(0.0001f, candidate.Weight);
				totalWeight += weight;

				bool ok = HasLineOfSightToPoint(_eye, candidate.Point, _opponentRoot, zoneCol, out Vector3 rayEnd, out bool hitTarget);
				if (m_DrawVisionGizmos)
					m_DebugRays.Add((_eye, rayEnd, hitTarget && ok));

				if (!ok)
					continue;

				visibleWeight += weight;
				if (candidate.Weight <= bestWeight)
					continue;

				bestWeight = candidate.Weight;
				_aimPoint = candidate.Point;
				found = true;
			}
		}

		_exposure01 = totalWeight > 0.0001f ? Mathf.Clamp01(visibleWeight / totalWeight) : 0f;
		return found;
	}

	/// <summary>Cheap far-optic Exposure: visibleZones / testedZones in 0..1.</summary>
	public static float CheapZoneExposure01(int _visibleZones, int _testedZones)
	{
		if (_testedZones <= 0)
			return 0f;
		return Mathf.Clamp01(_visibleZones / (float)_testedZones);
	}

	/// <summary>
	/// Scope / far path: one ray each to chest, head, abdomen.
	/// Exposure is the fraction of tested zones with LOS. Aim point prefers chest, then head, then abdomen.
	/// Does not expand the per-scan scope candidate budget.
	/// </summary>
	public bool TryFindFirstVisibleAimPointCheap(
		Vector3 _eye,
		UnitBodyHitZone[] _hitZones,
		Transform _opponentRoot,
		out Vector3 _aimPoint,
		out float _exposure01)
	{
		CheapExposureSample sample = default;
		_aimPoint = Vector3.zero;
		_exposure01 = 0f;
		if (_hitZones == null || _hitZones.Length == 0)
		{
			LastCheapExposure = sample;
			return false;
		}

		sample.ChestTested = TryProbeCheapZone(
			_eye, _hitZones, _opponentRoot, BodyPartType.Chest, out Vector3 chestAim, out sample.ChestVisible);
		sample.HeadTested = TryProbeCheapZone(
			_eye, _hitZones, _opponentRoot, BodyPartType.Head, out Vector3 headAim, out sample.HeadVisible);
		sample.AbdomenTested = TryProbeCheapZone(
			_eye, _hitZones, _opponentRoot, BodyPartType.Abdomen, out Vector3 abdomenAim, out sample.AbdomenVisible);

		if (sample.ChestTested)
			sample.TestedZones++;
		if (sample.HeadTested)
			sample.TestedZones++;
		if (sample.AbdomenTested)
			sample.TestedZones++;
		if (sample.ChestVisible)
			sample.VisibleZones++;
		if (sample.HeadVisible)
			sample.VisibleZones++;
		if (sample.AbdomenVisible)
			sample.VisibleZones++;

		if (sample.ChestVisible)
			sample.AimPoint = chestAim;
		else if (sample.HeadVisible)
			sample.AimPoint = headAim;
		else if (sample.AbdomenVisible)
			sample.AimPoint = abdomenAim;

		sample.Exposure01 = CheapZoneExposure01(sample.VisibleZones, sample.TestedZones);
		sample.HasLos = sample.VisibleZones > 0;
		LastCheapExposure = sample;
		_aimPoint = sample.AimPoint;
		_exposure01 = sample.Exposure01;
		return sample.HasLos;
	}

	private bool TryProbeCheapZone(
		Vector3 _eye,
		UnitBodyHitZone[] _hitZones,
		Transform _opponentRoot,
		BodyPartType _part,
		out Vector3 _aimPoint,
		out bool _visible)
	{
		_aimPoint = Vector3.zero;
		_visible = false;
		Collider zoneCol = UnitBodyHitZoneVisionUtility.TryGetPreferredCollider(_hitZones, _part);
		if (zoneCol == null)
			return false;

		UnitBodyHitZoneVisionUtility.BuildAimCandidates(_part, zoneCol, m_AimCandidateScratch);
		if (m_AimCandidateScratch.Count == 0)
			return false;

		m_Stats?.AddHitZoneCheck();
		UnitBodyHitZoneVisionUtility.VisionAimCandidate candidate = m_AimCandidateScratch[0];
		bool ok = HasLineOfSightToPoint(_eye, candidate.Point, _opponentRoot, zoneCol, out Vector3 rayEnd, out bool hitTarget);
		if (m_DrawVisionGizmos)
			m_DebugRays.Add((_eye, rayEnd, hitTarget && ok));
		_aimPoint = candidate.Point;
		_visible = ok;
		return true;
	}

	public bool TryFindBestVisibleAimPointFromCollider(
		Vector3 _eye,
		Collider _targetCol,
		Transform _opponentRoot,
		out Vector3 _aimPoint,
		out float _exposure01)
	{
		_aimPoint = Vector3.zero;
		_exposure01 = 0f;
		bool found = false;
		float bestWeight = float.MinValue;

		UnitBodyHitZoneVisionUtility.BuildAimCandidates(BodyPartType.Chest, _targetCol, m_AimCandidateScratch);
		for (int i = 0; i < m_AimCandidateScratch.Count; i++)
		{
			UnitBodyHitZoneVisionUtility.VisionAimCandidate candidate = m_AimCandidateScratch[i];
			bool ok = HasLineOfSightToPoint(_eye, candidate.Point, _opponentRoot, _targetCol, out Vector3 rayEnd, out bool hitTarget);
			if (m_DrawVisionGizmos)
				m_DebugRays.Add((_eye, rayEnd, hitTarget && ok));
			if (!ok || candidate.Weight <= bestWeight)
				continue;

			bestWeight = candidate.Weight;
			_aimPoint = candidate.Point;
			found = true;
		}

		// Legacy collider path: full exposure if any LOS sample succeeds.
		_exposure01 = found ? 1f : 0f;
		return found;
	}

	/// <summary>
	/// Stepped single-sensor ladder: chest center → crown → chest flanks
	/// (shoulder width, one ray each side), early exit on first visible step.
	/// Max 4 rays per pair, average ~1 (open field resolves on the chest ray).
	/// Hit zones are damage-only; the sensor reads only these probe points.
	/// <paramref name="_budgetExhausted"/> = the pair was NOT tested (budget
	/// spent): the caller must defer without writing a negative LOS cache entry.
	/// </summary>
	public bool TryResolveSteppedAimPoint(
		Vector3 _eye,
		Transform _opponentRoot,
		Collider _chestCollider,
		Collider _headCollider,
		out Vector3 _aimPoint,
		out float _exposure01,
		out VisionSteppedStep _step,
		out bool _budgetExhausted)
	{
		_aimPoint = Vector3.zero;
		_exposure01 = VisionSteppedExposure.HiddenExposure;
		_step = VisionSteppedStep.Hidden;
		_budgetExhausted = false;

		if (_opponentRoot == null)
			return false;

		// Step 1: chest center — full exposure.
		if (_chestCollider != null)
		{
			Vector3 chestPoint = _chestCollider.bounds.center;
			if (ProbeSteppedPoint(_eye, chestPoint, _opponentRoot, _chestCollider, out bool chestBudgetOut))
			{
				_aimPoint = chestPoint;
				_exposure01 = VisionSteppedExposure.ChestExposure;
				_step = VisionSteppedStep.Chest;
				return true;
			}

			if (chestBudgetOut)
			{
				_budgetExhausted = true;
				return false;
			}
		}

		// Step 2: crown — head-only cover (parapet / trench / window).
		Vector3 crownPoint;
		Collider crownPrimary = _headCollider != null ? _headCollider : _chestCollider;
		if (crownPrimary != null)
		{
			if (_headCollider != null)
			{
				Bounds hb = _headCollider.bounds;
				crownPoint = new Vector3(hb.center.x, hb.max.y - 0.02f, hb.center.z);
			}
			else
			{
				crownPoint = _chestCollider.bounds.center + Vector3.up * VisionSteppedExposure.CrownFallbackHeightMeters;
			}

			if (ProbeSteppedPoint(_eye, crownPoint, _opponentRoot, crownPrimary, out bool crownBudgetOut))
			{
				_aimPoint = crownPoint;
				_exposure01 = VisionSteppedExposure.CrownExposure;
				_step = VisionSteppedStep.Crown;
				return true;
			}

			if (crownBudgetOut)
			{
				_budgetExhausted = true;
				return false;
			}
		}

		// Steps 3-4: flanks on the chest surface (narrow cover: pillar / tree).
		// Probe points sit ON the body (inset from the side surface), never in
		// the air beside it — a ray into empty air can never hit the target.
		if (_chestCollider != null)
		{
			Bounds cb = _chestCollider.bounds;
			Vector3 axis = _opponentRoot.right;
			axis.y = 0f;
			if (axis.sqrMagnitude < 1e-6f)
				axis = Vector3.right;
			axis.Normalize();
			// Shoulder half-width = chest AABB support along the shoulder axis
			// (NOT extents.x: a rotated unit's local axes don't match world).
			float shoulderHalfWidth =
				Mathf.Abs(axis.x) * cb.extents.x +
				Mathf.Abs(axis.y) * cb.extents.y +
				Mathf.Abs(axis.z) * cb.extents.z;
			float half = VisionSteppedExposure.FlankHalfOffset(shoulderHalfWidth);

			for (int side = -1; side <= 1; side += 2)
			{
				Vector3 flankPoint = cb.center + axis * (half * side);
				if (ProbeSteppedPoint(_eye, flankPoint, _opponentRoot, _chestCollider, out bool flankBudgetOut))
				{
					_aimPoint = flankPoint;
					_exposure01 = VisionSteppedExposure.FlankExposure;
					_step = VisionSteppedStep.Flank;
					return true;
				}

				if (flankBudgetOut)
				{
					_budgetExhausted = true;
					return false;
				}
			}
		}

		return false;
	}

	private bool ProbeSteppedPoint(
		Vector3 _eye,
		Vector3 _point,
		Transform _opponentRoot,
		Collider _primaryTargetCollider,
		out bool _budgetExhausted)
	{
		_budgetExhausted = false;
		bool visible = HasLineOfSightToPointEx(
			_eye,
			_point,
			_opponentRoot,
			_primaryTargetCollider,
			out Vector3 rayEnd,
			out bool hitTarget,
			out bool exhausted);
		if (exhausted)
		{
			_budgetExhausted = true;
			return false;
		}

		if (m_DrawVisionGizmos)
			m_DebugRays.Add((_eye, rayEnd, hitTarget && visible));
		m_Stats?.AddHitZoneCheck();
		return visible;
	}

	public bool HasLineOfSightToPoint(
		Vector3 _eye,
		Vector3 _worldPoint,
		Transform _opponentRoot,
		Collider _primaryTargetCollider,
		out Vector3 _rayEndDebug,
		out bool _hitTargetCollider)
	{
		return HasLineOfSightToPointEx(
			_eye,
			_worldPoint,
			_opponentRoot,
			_primaryTargetCollider,
			out _rayEndDebug,
			out _hitTargetCollider,
			out _);
	}

	/// <summary>
	/// Tri-state LOS: true = visible; false + <paramref name="_budgetExhausted"/>
	/// = pair not tested (defer, never negative-cache); false without it = blocked.
	/// </summary>
	public bool HasLineOfSightToPointEx(
		Vector3 _eye,
		Vector3 _worldPoint,
		Transform _opponentRoot,
		Collider _primaryTargetCollider,
		out Vector3 _rayEndDebug,
		out bool _hitTargetCollider,
		out bool _budgetExhausted)
	{
		LastLosWasBlocked = false;
		LastLosBlocker = null;
		_hitTargetCollider = false;
		_budgetExhausted = false;
		m_Stats?.AddLosCheck();
		Vector3 dir = (_worldPoint - _eye);
		float dist = dir.magnitude;
		if (dist < 0.02f)
		{
			_rayEndDebug = _worldPoint;
			return true;
		}

		// Perf §9.2/№2: global per-frame ray budget (UE MaxTracesPerTick analog).
		// On exhaustion the pair is NOT tested: report exhausted so the caller
		// defers (retries next scan) instead of caching a false negative.
		if (VisionRayBudget.TryTake() == VisionRayTake.Exhausted)
		{
			_budgetExhausted = true;
			_rayEndDebug = _eye;
			return false;
		}

		dir /= dist;
		float castMax = Mathf.Min(dist + 0.1f, m_VisionRange);
		Vector3 origin = _eye + dir * 0.08f;

		int hitCount = Physics.RaycastNonAlloc(
			origin,
			dir,
			m_Hits,
			castMax - 0.08f,
			m_LayerMask,
			QueryTriggerInteraction.Collide);

		_rayEndDebug = origin + dir * (castMax - 0.08f);
		if (hitCount <= 0)
			return false;

		// Perf: single pass for the nearest target-hit vs nearest blocker —
		// identical verdict to the old insertion-sort + first-hit scan.
		float nearestTargetDist = float.MaxValue;
		RaycastHit nearestTargetHit = default;
		bool hasTargetHit = false;
		float nearestBlockerDist = float.MaxValue;
		RaycastHit nearestBlockerHit = default;
		bool hasBlockerHit = false;

		for (int h = 0; h < hitCount; h++)
		{
			RaycastHit hit = m_Hits[h];
			Collider hc = hit.collider;
			if (hc == null)
				continue;
			if (hc.transform.IsChildOf(m_SelfRoot))
				continue;
			if (hc.isTrigger && !hc.transform.IsChildOf(_opponentRoot) && hc != _primaryTargetCollider)
				continue;

			if (hc == _primaryTargetCollider || hc.transform.IsChildOf(_opponentRoot))
			{
				if (hit.distance < nearestTargetDist)
				{
					nearestTargetDist = hit.distance;
					nearestTargetHit = hit;
					hasTargetHit = true;
				}
			}
			else if (hit.distance < nearestBlockerDist)
			{
				nearestBlockerDist = hit.distance;
				nearestBlockerHit = hit;
				hasBlockerHit = true;
			}
		}

		if (hasTargetHit && (!hasBlockerHit || nearestTargetDist <= nearestBlockerDist))
		{
			_hitTargetCollider = true;
			_rayEndDebug = nearestTargetHit.point;
			return true;
		}

		if (hasBlockerHit)
		{
			LastLosWasBlocked = true;
			LastLosBlocker = nearestBlockerHit.collider != null ? nearestBlockerHit.collider.name : null;
			_rayEndDebug = nearestBlockerHit.point;
			return false;
		}

		return false;
	}

	public bool TryCoarseLineOfSightToBounds(
		Vector3 _eye,
		Bounds _bounds,
		Transform _opponentRoot,
		Collider _primaryTargetCollider,
		out Vector3 _samplePoint)
	{
		_samplePoint = _bounds.ClosestPoint(_eye);
		if ((_samplePoint - _eye).sqrMagnitude < 0.0001f)
			_samplePoint = _bounds.center;

		return HasLineOfSightToPoint(
			_eye,
			_samplePoint,
			_opponentRoot,
			_primaryTargetCollider,
			out _,
			out _);
	}

	public bool TryGetLosBlocker(
		Vector3 _origin,
		Transform _visibleTarget,
		Vector3 _aimPoint,
		out string _blockerName)
	{
		_blockerName = null;

		if (_visibleTarget == null)
		{
			_blockerName = "no target or aim point";
			return true;
		}

		Vector3 dir = (_aimPoint - _origin);
		float dist = dir.magnitude;
		if (dist < 0.02f)
			return false;

		// Same global ray budget as the scan path: on exhaustion stay
		// conservative (report a blocker) instead of claiming visibility.
		if (VisionRayBudget.TryTake() == VisionRayTake.Exhausted)
		{
			_blockerName = "budget-exhausted";
			return true;
		}

		dir /= dist;
		float castDist = Mathf.Min(dist + 0.1f, m_VisionRange);
		Vector3 rayOrigin = _origin + dir * 0.08f;

		int hitCount = Physics.RaycastNonAlloc(
			rayOrigin,
			dir,
			m_Hits,
			castDist - 0.08f,
			m_LayerMask,
			m_QueryTriggerInteraction);

		for (int h = 0; h < hitCount; h++)
		{
			RaycastHit hit = m_Hits[h];
			Collider hc = hit.collider;
			if (hc == null)
				continue;
			if (hc.transform.IsChildOf(m_SelfRoot))
				continue;
			if (hc.transform == _visibleTarget || hc.transform.IsChildOf(_visibleTarget))
				return false;

			_blockerName = hc.name;
			return true;
		}

		_blockerName = "nothing hit";
		return true;
	}
	#endregion
}
