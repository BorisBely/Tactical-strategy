/// <summary>
/// Rate gate for combat target re-evaluation (G5). Selection formulas,
/// thresholds and hysteresis are untouched — only the frequency is capped:
/// at most one full pass per interval per observer, with force bypass for
/// priority/mission changes and target loss. Pure math, EditMode-tested.
/// </summary>
public static class TargetSelectionThrottle
{
	/// <summary>Production gate interval: switching lags by at most 0.1s (aim time is 0.28s).</summary>
	public const float DefaultMinIntervalSeconds = 0.1f;

	/// <summary>True when a full selection pass may run now.</summary>
	public static bool ShouldRun(float _now, float _lastRunTime, float _minIntervalSeconds, bool _force)
	{
		if (_force)
			return true;
		if (_minIntervalSeconds <= 0f)
			return true;
		return _now - _lastRunTime >= _minIntervalSeconds;
	}
}
