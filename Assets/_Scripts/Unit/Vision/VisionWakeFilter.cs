using UnityEngine;

/// <summary>
/// ARCH.2.10.4: cheap wake predicates. Relevant change only — no per-frame event storms.
/// </summary>
public enum VisionWakeReason
{
	CombatStarted = 0,
	MovementRelevantChanged = 1,
	AimLookChanged = 2,
	ImmediateThreat = 3
}

public static class VisionWakeFilter
{
	public const float DefaultMovementThresholdMeters = 2.5f;
	public const float DefaultMovementMinIntervalSeconds = 0.35f;
	public const float DefaultCombatWakeSeconds = 4f;

	public static bool ShouldWakeForMovement(
		Vector3 _current,
		ref Vector3 _lastPosition,
		float _thresholdMeters,
		float _minIntervalSeconds,
		ref float _lastWakeTime,
		float _now)
	{
		if (_now - _lastWakeTime < Mathf.Max(0.05f, _minIntervalSeconds))
			return false;

		float thresholdSq = Mathf.Max(0.1f, _thresholdMeters) * Mathf.Max(0.1f, _thresholdMeters);
		if ((_current - _lastPosition).sqrMagnitude < thresholdSq)
			return false;

		_lastPosition = _current;
		_lastWakeTime = _now;
		return true;
	}

	public static bool ShouldWakeForCombatStarted(int _hostileContactCount, ref int _lastHostileContactCount)
	{
		bool started = _hostileContactCount > 0 && _lastHostileContactCount == 0;
		_lastHostileContactCount = _hostileContactCount;
		return started;
	}

	public static bool ShouldWakeForImmediateThreat(bool _windowActive, ref bool _hadWindow)
	{
		bool edge = _windowActive && !_hadWindow;
		_hadWindow = _windowActive;
		return edge;
	}
}
