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
	private readonly List<(Vector3 from, Vector3 to, bool hitTarget)> m_DebugRays;
	private LayerMask m_LayerMask;
	private QueryTriggerInteraction m_QueryTriggerInteraction;
	private float m_VisionRange;
	private bool m_DrawVisionGizmos;
	private VisionScanStats m_Stats;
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
		List<(Vector3 from, Vector3 to, bool hitTarget)> _debugRays)
	{
		m_SelfRoot = _selfRoot;
		m_Hits = _hits;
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

	/// <summary>Cheap far-optic Exposure: visibleZones / testedZones in 0..1.</summary>
	public static float CheapZoneExposure01(int _visibleZones, int _testedZones)
	{
		if (_testedZones <= 0)
			return 0f;
		return Mathf.Clamp01(_visibleZones / (float)_testedZones);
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
			LastLosBlocker = nearestBlockerHit.collider != null ? nearestBlockerHit.collider.name : null;
			_rayEndDebug = nearestBlockerHit.point;
			return false;
		}

		return false;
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
