using UnityEngine;

/// <summary>
/// Result of evaluating whether an edge/corner peek needs the configured spine lean for the
/// current target direction.
/// </summary>
public enum CoverEdgePeekVerdict : byte
{
	None = 0,
	Open = 1,
	LeanNeeded = 2,
	BlockedEvenLeaned = 3,
	NoTarget = 4,
	InvalidFrame = 5
}

/// <summary>
/// Cached geometry for edge-peek lean usefulness. Uses the cover face frame from
/// <see cref="CoverProtectionFrame"/> and a fixed peek position/eye height plus the lean side.
/// </summary>
public readonly struct CoverEdgePeekFrame
{
	public readonly CoverProtectionFrame Cover;
	public readonly Vector3 PeekPosition;
	public readonly float EyeHeight;
	public readonly int LeanSide;

	public CoverEdgePeekFrame(in CoverProtectionFrame _cover, Vector3 _peekPosition, float _eyeHeight, int _leanSide)
	{
		Cover = _cover;
		PeekPosition = _peekPosition;
		EyeHeight = _eyeHeight;
		LeanSide = _leanSide >= 0 ? 1 : -1;
	}

	public bool IsValid => Cover.IsValid && EyeHeight > 0.1f;
}

/// <summary>
/// Tunables for lazy edge-peek lean evaluation. The leaned probe must clear the cover edge by
/// <see cref="EdgeSafetyMarginMeters"/> before the lean is considered useful.
/// </summary>
public struct CoverEdgePeekSettings
{
	public float LeanEyeShiftMeters;
	public float EdgeSafetyMarginMeters;
	public float TargetMoveThresholdMeters;
	public float DebounceSeconds;
	public float MinSwitchIntervalSeconds;

	public static CoverEdgePeekSettings Default => new CoverEdgePeekSettings
	{
		LeanEyeShiftMeters = 0.25f,
		EdgeSafetyMarginMeters = 0.05f,
		TargetMoveThresholdMeters = 0.02f,
		DebounceSeconds = 0.25f,
		MinSwitchIntervalSeconds = 0.35f,
	};
}

/// <summary>
/// Per-unit cached state for lazy edge-peek lean evaluation.
/// </summary>
public struct CoverEdgePeekTracker
{
	public bool HasEvaluation;
	public bool NeedsLean;
	public CoverEdgePeekVerdict Verdict;
	public bool HasPending;
	public bool PendingNeedsLean;
	public float PendingSinceSeconds;
	public float LastDecisionChangeSeconds;
	public float LastEvaluationSeconds;
	public bool LastHasTarget;
	public Vector3 LastTargetPoint;
	public Vector3 PeekPosition;
	public float EyeHeight;
	public int LeanSide;
	public int ZoneId;
	public int GeometryVersion;
	public Vector3 CoverForward;
	public Vector3 CoverPlanePoint;
	public float CoverPlaneDistance;
	public float CoverHalfWidth;

	public void Reset()
	{
		this = default;
	}
}

/// <summary>
/// Reusable, allocation-free edge-peek lean math for the showcase and live-unit block 4.
/// No Unity scene queries, Physics calls or allocations: the cover is treated as a planar
/// footprint from <see cref="CoverProtectionFrame"/>; neutral and leaned eye rays are tested
/// geometrically. Lean is requested only when the neutral ray is blocked and the leaned ray
/// clears the edge by the safety margin; blocked-even-leaned and open directions stay upright.
/// </summary>
public static class CoverEdgePeekMath
{
	#region Frame Building

	public static bool TryBuildFrame(
		in CoverProtectionFrame _cover,
		Vector3 _peekPosition,
		float _eyeHeight,
		int _leanSide,
		out CoverEdgePeekFrame _frame)
	{
		_frame = default;
		if (!_cover.IsValid || _eyeHeight <= 0.1f)
			return false;
		Vector3 peek = _peekPosition;
		peek.y = 0f;
		_frame = new CoverEdgePeekFrame(in _cover, peek, _eyeHeight, _leanSide);
		return true;
	}

	#endregion

	#region Evaluation

	public static CoverEdgePeekVerdict Evaluate(
		in CoverEdgePeekFrame _frame,
		Vector3 _targetAimPoint,
		bool _hasTarget,
		in CoverEdgePeekSettings _settings,
		out bool _neutralBlocked,
		out bool _leanedBlocked)
	{
		_neutralBlocked = false;
		_leanedBlocked = false;
		if (!_hasTarget)
			return CoverEdgePeekVerdict.NoTarget;
		if (!_frame.IsValid)
			return CoverEdgePeekVerdict.InvalidFrame;

		Vector3 neutralEye = _frame.PeekPosition + Vector3.up * _frame.EyeHeight;
		Vector3 planarTarget = _targetAimPoint;
		planarTarget.y = _frame.PeekPosition.y;
		Vector3 facing = planarTarget - _frame.PeekPosition;
		facing.y = 0f;
		if (facing.sqrMagnitude < 1e-6f)
			facing = _frame.Cover.Forward;
		facing.Normalize();
		Vector3 bodyRight = Vector3.Cross(Vector3.up, facing) * _frame.LeanSide;
		Vector3 leanedEye = neutralEye + bodyRight * Mathf.Max(0f, _settings.LeanEyeShiftMeters);

		_neutralBlocked = IsCoverBlockingRay(in _frame.Cover, neutralEye, _targetAimPoint, 0f);
		if (!_neutralBlocked)
			return CoverEdgePeekVerdict.Open;

		_leanedBlocked = IsCoverBlockingRay(in _frame.Cover, leanedEye, _targetAimPoint,
			Mathf.Max(0f, _settings.EdgeSafetyMarginMeters));
		return _leanedBlocked
			? CoverEdgePeekVerdict.BlockedEvenLeaned
			: CoverEdgePeekVerdict.LeanNeeded;
	}

	/// <summary>
	/// Tests whether the planar eye-to-target ray crosses the cover face plane inside its
	/// lateral footprint and below its protection height. Extra margin expands the footprint
	/// (used to require the leaned probe clears the edge).
	/// </summary>
	public static bool IsCoverBlockingRay(
		in CoverProtectionFrame _cover,
		Vector3 _eye,
		Vector3 _targetAimPoint,
		float _extraMarginMeters)
	{
		if (!_cover.IsValid)
			return false;
		Vector3 eyePlanar = new Vector3(_eye.x, 0f, _eye.z);
		Vector3 targetPlanar = new Vector3(_targetAimPoint.x, 0f, _targetAimPoint.z);
		Vector3 delta = targetPlanar - eyePlanar;
		float along = Vector3.Dot(delta, _cover.Forward);
		if (Mathf.Abs(along) < 1e-4f)
			return false;
		float planeOffset = Vector3.Dot(_cover.PlanePoint - eyePlanar, _cover.Forward);
		float t = planeOffset / along;
		if (t <= 0f || t >= 1f)
			return false;
		Vector3 crossing = eyePlanar + delta * t;
		float lateral = Vector3.Dot(crossing - _cover.PlanePoint, _cover.Right);
		float limit = _cover.HalfWidth + _extraMarginMeters;
		if (Mathf.Abs(lateral) > limit)
			return false;
		float crossingHeight = Mathf.Lerp(_eye.y, _targetAimPoint.y, t);
		return crossingHeight <= _cover.ProtectionHeight;
	}

	public static bool NeedsEvaluation(
		in CoverEdgePeekFrame _frame,
		Vector3 _targetAimPoint,
		bool _hasTarget,
		float _nowSeconds,
		float _maxRefreshSeconds,
		in CoverEdgePeekSettings _settings,
		in CoverEdgePeekTracker _tracker)
	{
		if (!_tracker.HasEvaluation)
			return true;
		if (_tracker.LastHasTarget != _hasTarget)
			return true;
		if (_tracker.ZoneId != _frame.Cover.ZoneId ||
		    _tracker.GeometryVersion != _frame.Cover.GeometryVersion)
			return true;
		if ((_tracker.PeekPosition - _frame.PeekPosition).sqrMagnitude > 1e-6f)
			return true;
		if (Mathf.Abs(_tracker.EyeHeight - _frame.EyeHeight) > 1e-4f ||
		    _tracker.LeanSide != _frame.LeanSide)
			return true;
		if (Vector3.Dot(_tracker.CoverForward, _frame.Cover.Forward) < 0.9999f)
			return true;
		if ((_tracker.CoverPlanePoint - _frame.Cover.PlanePoint).sqrMagnitude > 1e-6f)
			return true;
		if (Mathf.Abs(_tracker.CoverPlaneDistance - _frame.Cover.PlaneDistance) > 1e-4f ||
		    Mathf.Abs(_tracker.CoverHalfWidth - _frame.Cover.HalfWidth) > 1e-4f)
			return true;
		if (_hasTarget)
		{
			float threshold = Mathf.Max(0.001f, _settings.TargetMoveThresholdMeters);
			if ((_tracker.LastTargetPoint - _targetAimPoint).sqrMagnitude >= threshold * threshold)
				return true;
		}
		if (_maxRefreshSeconds > 0f && _nowSeconds - _tracker.LastEvaluationSeconds >= _maxRefreshSeconds)
			return true;
		if (_tracker.HasPending)
		{
			float debounce = Mathf.Max(0f, _settings.DebounceSeconds);
			float cooldown = Mathf.Max(0f, _settings.MinSwitchIntervalSeconds);
			if (_nowSeconds - _tracker.PendingSinceSeconds >= debounce &&
			    _nowSeconds - _tracker.LastDecisionChangeSeconds >= cooldown)
				return true;
		}
		return false;
	}

	/// <summary>
	/// Lazy evaluation entry point: recomputes only on target movement beyond threshold,
	/// frame/geometry change, periodic refresh or ready pending transition. Returns true when
	/// the debounced NeedsLean decision changed (including initial true).
	/// </summary>
	public static bool UpdateIfNeeded(
		in CoverEdgePeekFrame _frame,
		Vector3 _targetAimPoint,
		bool _hasTarget,
		float _nowSeconds,
		float _maxRefreshSeconds,
		in CoverEdgePeekSettings _settings,
		ref CoverEdgePeekTracker _tracker,
		out CoverEdgePeekVerdict _verdict,
		bool _forceEvaluation = false)
	{
		_verdict = _tracker.Verdict;
		if (!_forceEvaluation &&
		    !NeedsEvaluation(in _frame, _targetAimPoint, _hasTarget, _nowSeconds, _maxRefreshSeconds, in _settings, in _tracker))
			return false;

		CoverEdgePeekVerdict raw = Evaluate(in _frame, _targetAimPoint, _hasTarget, in _settings, out _, out _);
		bool candidate = raw == CoverEdgePeekVerdict.LeanNeeded;
		_tracker.Verdict = raw;
		_tracker.LastEvaluationSeconds = _nowSeconds;
		_tracker.LastHasTarget = _hasTarget;
		_tracker.LastTargetPoint = _targetAimPoint;
		_tracker.PeekPosition = _frame.PeekPosition;
		_tracker.EyeHeight = _frame.EyeHeight;
		_tracker.LeanSide = _frame.LeanSide;
		_tracker.ZoneId = _frame.Cover.ZoneId;
		_tracker.GeometryVersion = _frame.Cover.GeometryVersion;
		_tracker.CoverForward = _frame.Cover.Forward;
		_tracker.CoverPlanePoint = _frame.Cover.PlanePoint;
		_tracker.CoverPlaneDistance = _frame.Cover.PlaneDistance;
		_tracker.CoverHalfWidth = _frame.Cover.HalfWidth;
		_verdict = raw;

		if (!_tracker.HasEvaluation || _forceEvaluation)
		{
			_tracker.HasEvaluation = true;
			_tracker.NeedsLean = candidate;
			_tracker.HasPending = false;
			_tracker.PendingNeedsLean = candidate;
			_tracker.LastDecisionChangeSeconds = _nowSeconds;
			return candidate;
		}

		if (candidate == _tracker.NeedsLean)
		{
			_tracker.HasPending = false;
			_tracker.PendingNeedsLean = candidate;
			return false;
		}

		if (!_tracker.HasPending || _tracker.PendingNeedsLean != candidate)
		{
			_tracker.HasPending = true;
			_tracker.PendingNeedsLean = candidate;
			_tracker.PendingSinceSeconds = _nowSeconds;
		}

		float debounce = Mathf.Max(0f, _settings.DebounceSeconds);
		float cooldown = Mathf.Max(0f, _settings.MinSwitchIntervalSeconds);
		bool debounceReady = _nowSeconds - _tracker.PendingSinceSeconds >= debounce;
		bool cooldownReady = _nowSeconds - _tracker.LastDecisionChangeSeconds >= cooldown;
		if (!debounceReady || !cooldownReady)
			return false;

		_tracker.NeedsLean = candidate;
		_tracker.HasPending = false;
		_tracker.LastDecisionChangeSeconds = _nowSeconds;
		return true;
	}

	#endregion
}
