using UnityEngine;

public static class QueuedGroupStartPolicy
{
	public const float DefaultGroupingWindowSeconds = 0.8f;
	public const float DefaultPendingTimeoutSeconds = 120f;

	public static bool ShouldStartGroup(
		int _activatedCount,
		int _totalCount,
		float _now,
		float _firstActivationTime,
		float _groupingWindowSeconds = DefaultGroupingWindowSeconds)
	{
		if (_activatedCount < 2)
			return false;
		if (_activatedCount >= Mathf.Max(2, _totalCount))
			return true;

		return _now - _firstActivationTime >= Mathf.Max(0f, _groupingWindowSeconds);
	}

	public static bool IsPendingExpired(
		float _now,
		float _lastActivationTime,
		float _timeoutSeconds = DefaultPendingTimeoutSeconds)
	{
		return _now - _lastActivationTime >= Mathf.Max(0.5f, _timeoutSeconds);
	}
}
