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

	/// <summary>
	/// One resolved ladder result. AimPoint is physically on the visible body sample.
	/// RaysUsed is the actual number of probes (1 chest / 2 head / 3 near flank / 4 fallback).
	/// </summary>
	public struct VisionProbeResult
	{
		public bool IsVisible;
		public Vector3 AimPoint;
		public float Exposure01;
		public VisionSteppedStep Step;
		public VisionVisiblePart VisiblePart;
		public VisionCoverState CoverState;
		public int RaysUsed;
		public bool BudgetExhausted;
	}
	#endregion

	#region Constants
	private const float c_CloseFlankFallbackMeters = 12f;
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
	/// Backward-compatible view of the adaptive ladder.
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
		bool visible = TryResolveSteppedAimPointEx(
			_eye,
			_opponentRoot,
			_chestCollider,
			_headCollider,
			out VisionProbeResult result);
		_aimPoint = result.AimPoint;
		_exposure01 = result.Exposure01;
		_step = result.Step;
		_budgetExhausted = result.BudgetExhausted;
		return visible;
	}

	/// <summary>
	/// Adaptive silhouette ladder: chest → head/crown → nearest flank →
	/// far flank only as a rare close-range fallback. Early exit on the first
	/// visible sample. Open field = 1 ray, window = 2, corner = 3.
	/// <paramref name="result"/>.BudgetExhausted = the pair was NOT tested;
	/// the caller must defer without writing a negative LOS cache entry.
	/// </summary>
	public bool TryResolveSteppedAimPointEx(
		Vector3 _eye,
		Transform _opponentRoot,
		Collider _chestCollider,
		Collider _headCollider,
		out VisionProbeResult result)
	{
		result = default;
		result.Exposure01 = VisionSteppedExposure.HiddenExposure;
		result.Step = VisionSteppedStep.Hidden;
		result.VisiblePart = VisionVisiblePart.None;
		result.CoverState = VisionCoverState.Hidden;

		if (_opponentRoot == null)
			return false;

		int raysUsed = 0;

		// Step 1: chest center — full exposure.
		if (_chestCollider != null)
		{
			Vector3 chestPoint = _chestCollider.bounds.center;
			if (ProbeSteppedPoint(
				    _eye, chestPoint, _opponentRoot, _chestCollider,
				    out bool chestBudgetOut, ref raysUsed))
			{
				return Visible(ref result, chestPoint, VisionSteppedExposure.ChestExposure,
					VisionSteppedStep.Chest, VisionVisiblePart.Chest, VisionCoverState.Open, raysUsed);
			}

			if (chestBudgetOut)
				return Exhausted(ref result, raysUsed);
		}

		// Step 2: crown — head-only cover (parapet / window).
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
				crownPoint = _chestCollider.bounds.center +
				             Vector3.up * VisionSteppedExposure.CrownFallbackHeightMeters;
			}

			if (ProbeSteppedPoint(
				    _eye, crownPoint, _opponentRoot, crownPrimary,
				    out bool crownBudgetOut, ref raysUsed))
			{
				return Visible(ref result, crownPoint, VisionSteppedExposure.CrownExposure,
					VisionSteppedStep.Crown, VisionVisiblePart.Head, VisionCoverState.Partial, raysUsed);
			}

			if (crownBudgetOut)
				return Exhausted(ref result, raysUsed);
		}

		// Steps 3-4: flanks on the chest surface. Probe the observer-facing
		// flank first; the opposite flank is only a close-range fallback.
		if (_chestCollider != null)
		{
			Bounds cb = _chestCollider.bounds;
			Vector3 axis = _opponentRoot.right;
			axis.y = 0f;
			if (axis.sqrMagnitude < 1e-6f)
				axis = Vector3.right;
			axis.Normalize();

			float shoulderHalfWidth =
				Mathf.Abs(axis.x) * cb.extents.x +
				Mathf.Abs(axis.y) * cb.extents.y +
				Mathf.Abs(axis.z) * cb.extents.z;
			float half = VisionSteppedExposure.FlankHalfOffset(shoulderHalfWidth);

			float nearSide = ResolveNearFlankSign(_opponentRoot, axis);
			VisionVisiblePart nearPart = nearSide > 0f
				? VisionVisiblePart.RightFlank
				: VisionVisiblePart.LeftFlank;
			VisionVisiblePart farPart = nearSide > 0f
				? VisionVisiblePart.LeftFlank
				: VisionVisiblePart.RightFlank;

			Vector3 nearPoint = cb.center + axis * (half * nearSide);
			if (ProbeSteppedPoint(
				    _eye, nearPoint, _opponentRoot, _chestCollider,
				    out bool nearBudgetOut, ref raysUsed))
			{
				return Visible(ref result, nearPoint, VisionSteppedExposure.FlankExposure,
					VisionSteppedStep.Flank, nearPart, VisionCoverState.Partial, raysUsed);
			}

			if (nearBudgetOut)
				return Exhausted(ref result, raysUsed);

			float distance = Vector3.Distance(_eye, cb.center);
			if (distance <= c_CloseFlankFallbackMeters)
			{
				Vector3 farPoint = cb.center - axis * (half * nearSide);
				if (ProbeSteppedPoint(
					    _eye, farPoint, _opponentRoot, _chestCollider,
					    out bool farBudgetOut, ref raysUsed))
				{
					return Visible(ref result, farPoint, VisionSteppedExposure.FlankExposure,
						VisionSteppedStep.Flank, farPart, VisionCoverState.Partial, raysUsed);
				}

				if (farBudgetOut)
					return Exhausted(ref result, raysUsed);
			}
		}

		result.RaysUsed = raysUsed;
		return false;
	}

	private static bool Visible(
		ref VisionProbeResult _result,
		Vector3 _aimPoint,
		float _exposure01,
		VisionSteppedStep _step,
		VisionVisiblePart _part,
		VisionCoverState _coverState,
		int _raysUsed)
	{
		_result.IsVisible = true;
		_result.AimPoint = _aimPoint;
		_result.Exposure01 = _exposure01;
		_result.Step = _step;
		_result.VisiblePart = _part;
		_result.CoverState = _coverState;
		_result.RaysUsed = _raysUsed;
		_result.BudgetExhausted = false;
		return true;
	}

	private static bool Exhausted(ref VisionProbeResult _result, int _raysUsed)
	{
		_result.IsVisible = false;
		_result.RaysUsed = _raysUsed;
		_result.BudgetExhausted = true;
		return false;
	}

	private float ResolveNearFlankSign(Transform _opponentRoot, Vector3 _shoulderAxis)
	{
		if (m_SelfRoot == null)
			return 1f;

		Vector3 toObserver = m_SelfRoot.position - _opponentRoot.position;
		toObserver.y = 0f;
		float dot = Vector3.Dot(toObserver, _shoulderAxis);
		return dot < 0f ? -1f : 1f;
	}

	private bool ProbeSteppedPoint(
		Vector3 _eye,
		Vector3 _point,
		Transform _opponentRoot,
		Collider _primaryTargetCollider,
		out bool _budgetExhausted,
		ref int _raysUsed)
	{
		_budgetExhausted = false;
		_raysUsed++;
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
			// Future glass hook: marked panes are not cover walls for vision.
			if (TacticalTransparency.IsMarked(hc))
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
			if (TacticalTransparency.IsMarked(hc))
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
