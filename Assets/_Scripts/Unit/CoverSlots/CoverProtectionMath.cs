using UnityEngine;

/// <summary>
/// Result of evaluating whether a cover still protects the unit from the current target direction.
/// </summary>
public enum CoverProtectionVerdict : byte
{
	None = 0,
	Protected = 1,
	Flanked = 2,
	BehindOrTooClose = 3,
	NoTarget = 4,
	InvalidFrame = 5
}

/// <summary>
/// Cached geometric frame of a cover slot used for protection/usefulness checks.
/// Forward points from the hide position through the cover toward the threat side; the cover
/// protects when the ray from the hide position to the target crosses the cover plane inside
/// [-HalfWidth; HalfWidth] and the target lies beyond the plane.
/// </summary>
public readonly struct CoverProtectionFrame
{
	public readonly Vector3 HidePosition;
	public readonly Vector3 Forward;
	public readonly Vector3 Right;
	public readonly Vector3 PlanePoint;
	public readonly float PlaneDistance;
	public readonly float HalfWidth;
	public readonly float ProtectionHeight;
	public readonly int ZoneId;
	public readonly int GeometryVersion;

	public CoverProtectionFrame(
		Vector3 _hidePosition,
		Vector3 _forward,
		Vector3 _planePoint,
		float _planeDistance,
		float _halfWidth,
		float _protectionHeight,
		int _zoneId,
		int _geometryVersion)
	{
		HidePosition = _hidePosition;
		Forward = _forward;
		Right = Vector3.Cross(Vector3.up, _forward);
		PlanePoint = _planePoint;
		PlaneDistance = _planeDistance;
		HalfWidth = _halfWidth;
		ProtectionHeight = _protectionHeight;
		ZoneId = _zoneId;
		GeometryVersion = _geometryVersion;
	}

	public bool IsValid =>
		HalfWidth > 0.001f &&
		Forward.sqrMagnitude > 0.5f &&
		PlaneDistance > 0.001f;
}

/// <summary>
/// Tunable thresholds for <see cref="CoverProtectionMath"/>. Hysteresis: entering Blind requires
/// the target ray to cross further inside the cover edge than staying in Blind.
/// </summary>
public struct CoverProtectionSettings
{
	public float EnterInsetMeters;
	public float ExitInsetMeters;
	public float MinBeyondCoverMeters;
	public float TargetMoveThresholdMeters;
	public float DebounceSeconds;
	public float MinSwitchIntervalSeconds;

	public static CoverProtectionSettings Default => new CoverProtectionSettings
	{
		EnterInsetMeters = 0.20f,
		ExitInsetMeters = 0.05f,
		MinBeyondCoverMeters = 0.05f,
		TargetMoveThresholdMeters = 0.02f,
		DebounceSeconds = 0.25f,
		MinSwitchIntervalSeconds = 0.35f,
	};
}

/// <summary>
/// Per-unit cached state for lazy, event/period driven re-evaluation of cover usefulness.
/// Pure data; safe to embed in a unit component or a test/arena state struct.
/// </summary>
public struct CoverProtectionTracker
{
	public bool HasEvaluation;
	public bool IsProtected;
	public CoverProtectionVerdict Verdict;
	public bool HasPending;
	public bool PendingProtected;
	public float PendingSinceSeconds;
	public float LastDecisionChangeSeconds;
	public float LastEvaluationSeconds;
	public bool LastHasTarget;
	public Vector3 LastTargetPoint;
	public Vector3 FrameHidePosition;
	public Vector3 FrameForward;
	public float FramePlaneDistance;
	public float FrameHalfWidth;
	public int FrameZoneId;
	public int FrameGeometryVersion;

	public void Reset()
	{
		this = default;
	}
}

/// <summary>
/// Reusable, allocation-free cover protection math for Blind overhead fire and live-unit
/// block 4 decisions. No Unity scene queries, Physics calls or allocations.
/// </summary>
public static class CoverProtectionMath
{
	#region Frame Building

	public static bool TryBuildFrame(
		in CoverSlot _slot,
		Vector3 _hidePosition,
		Vector3 _coverPlanePoint,
		float _halfWidth,
		out CoverProtectionFrame _frame)
	{
		_frame = default;
		Vector3 forward = _slot.Facing;
		forward.y = 0f;
		if (forward.sqrMagnitude < 0.001f)
		{
			forward = _slot.Peek.Direction;
			forward.y = 0f;
		}
		if (forward.sqrMagnitude < 0.001f || _halfWidth <= 0.001f)
			return false;
		forward.Normalize();

		Vector3 hide = _hidePosition;
		hide.y = 0f;
		Vector3 plane = _coverPlanePoint;
		plane.y = 0f;
		float planeDistance = Vector3.Dot(plane - hide, forward);
		if (planeDistance <= 0.001f)
			return false;

		_frame = new CoverProtectionFrame(
			hide,
			forward,
			plane,
			planeDistance,
			_halfWidth,
			_slot.ProtectionHeight,
			_slot.ZoneId,
			_slot.GeometryVersion);
		return true;
	}

	/// <summary>
	/// Convenience overload for straight wall/obstacle zones: cover plane is the zone center,
	/// half-width is <see cref="ProtectionZone.Width"/> / 2. For corner/custom faces pass an
	/// explicit plane point and half-width to the main overload.
	/// </summary>
	public static bool TryBuildFrame(
		in CoverSlot _slot,
		ProtectionZone _zone,
		Vector3 _hidePosition,
		out CoverProtectionFrame _frame)
	{
		if (_zone == null)
		{
			_frame = default;
			return false;
		}
		return TryBuildFrame(in _slot, _hidePosition, _zone.Center, _zone.Width * 0.5f, out _frame);
	}

	#endregion

	#region Evaluation

	public static CoverProtectionVerdict Evaluate(
		in CoverProtectionFrame _frame,
		Vector3 _targetAimPoint,
		bool _hasTarget,
		bool _currentlyProtected,
		in CoverProtectionSettings _settings)
	{
		if (!_hasTarget)
			return CoverProtectionVerdict.NoTarget;
		if (!_frame.IsValid)
			return CoverProtectionVerdict.InvalidFrame;

		Vector3 delta = _targetAimPoint - _frame.HidePosition;
		delta.y = 0f;
		float along = Vector3.Dot(delta, _frame.Forward);
		if (along <= _frame.PlaneDistance + Mathf.Max(0f, _settings.MinBeyondCoverMeters))
			return CoverProtectionVerdict.BehindOrTooClose;

		float t = _frame.PlaneDistance / along;
		float lateral = Vector3.Dot(delta, _frame.Right) * t;
		float inset = _currentlyProtected ? _settings.ExitInsetMeters : _settings.EnterInsetMeters;
		float limit = Mathf.Max(0f, _frame.HalfWidth - Mathf.Max(0f, inset));
		return Mathf.Abs(lateral) <= limit
			? CoverProtectionVerdict.Protected
			: CoverProtectionVerdict.Flanked;
	}

	public static bool NeedsEvaluation(
		in CoverProtectionFrame _frame,
		Vector3 _targetAimPoint,
		bool _hasTarget,
		float _nowSeconds,
		float _maxRefreshSeconds,
		in CoverProtectionSettings _settings,
		in CoverProtectionTracker _tracker)
	{
		if (!_tracker.HasEvaluation)
			return true;
		if (_tracker.LastHasTarget != _hasTarget)
			return true;
		if (_tracker.FrameZoneId != _frame.ZoneId ||
		    _tracker.FrameGeometryVersion != _frame.GeometryVersion)
			return true;
		if ((_tracker.FrameHidePosition - _frame.HidePosition).sqrMagnitude > 1e-6f)
			return true;
		if (Vector3.Dot(_tracker.FrameForward, _frame.Forward) < 0.9999f)
			return true;
		if (Mathf.Abs(_tracker.FramePlaneDistance - _frame.PlaneDistance) > 1e-4f)
			return true;
		if (Mathf.Abs(_tracker.FrameHalfWidth - _frame.HalfWidth) > 1e-4f)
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
	/// Lazy evaluation entry point: recomputes only when the tracker is uninitialized, the target
	/// moved beyond threshold, the cover frame changed, or the periodic refresh elapsed; applies
	/// hysteresis/debounce/cooldown. Returns true when the debounced protection decision changed
	/// (including the first evaluation turning protected).
	/// </summary>
	public static bool UpdateIfNeeded(
		in CoverProtectionFrame _frame,
		Vector3 _targetAimPoint,
		bool _hasTarget,
		float _nowSeconds,
		float _maxRefreshSeconds,
		in CoverProtectionSettings _settings,
		ref CoverProtectionTracker _tracker,
		out CoverProtectionVerdict _verdict,
		bool _forceEvaluation = false)
	{
		_verdict = _tracker.Verdict;
		if (!_forceEvaluation &&
		    !NeedsEvaluation(in _frame, _targetAimPoint, _hasTarget, _nowSeconds, _maxRefreshSeconds, in _settings, in _tracker))
			return false;

		CoverProtectionVerdict raw = Evaluate(in _frame, _targetAimPoint, _hasTarget, _tracker.IsProtected, in _settings);
		bool candidate = raw == CoverProtectionVerdict.Protected;
		_tracker.Verdict = raw;
		_tracker.LastEvaluationSeconds = _nowSeconds;
		_tracker.LastHasTarget = _hasTarget;
		_tracker.LastTargetPoint = _targetAimPoint;
		_tracker.FrameHidePosition = _frame.HidePosition;
		_tracker.FrameForward = _frame.Forward;
		_tracker.FramePlaneDistance = _frame.PlaneDistance;
		_tracker.FrameHalfWidth = _frame.HalfWidth;
		_tracker.FrameZoneId = _frame.ZoneId;
		_tracker.FrameGeometryVersion = _frame.GeometryVersion;
		_verdict = raw;

		if (!_tracker.HasEvaluation || _forceEvaluation)
		{
			_tracker.HasEvaluation = true;
			_tracker.IsProtected = candidate;
			_tracker.HasPending = false;
			_tracker.PendingProtected = candidate;
			_tracker.LastDecisionChangeSeconds = _nowSeconds;
			return candidate;
		}

		if (candidate == _tracker.IsProtected)
		{
			_tracker.HasPending = false;
			_tracker.PendingProtected = candidate;
			return false;
		}

		if (!_tracker.HasPending || _tracker.PendingProtected != candidate)
		{
			_tracker.HasPending = true;
			_tracker.PendingProtected = candidate;
			_tracker.PendingSinceSeconds = _nowSeconds;
		}

		float debounce = Mathf.Max(0f, _settings.DebounceSeconds);
		float cooldown = Mathf.Max(0f, _settings.MinSwitchIntervalSeconds);
		bool debounceReady = _nowSeconds - _tracker.PendingSinceSeconds >= debounce;
		bool cooldownReady = _nowSeconds - _tracker.LastDecisionChangeSeconds >= cooldown;
		if (!debounceReady || !cooldownReady)
			return false;

		_tracker.IsProtected = candidate;
		_tracker.HasPending = false;
		_tracker.LastDecisionChangeSeconds = _nowSeconds;
		return true;
	}

	#endregion
}
