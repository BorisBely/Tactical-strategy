using UnityEngine;

/// <summary>ARCH.2.13.3–2.13.7: deterministic priority + distance hysteresis.</summary>
public static class UnitPerformanceLodPolicy
{
	public const float NearEnterMeters = 30f;
	public const float NearExitMeters = 38f;
	public const float MidEnterMeters = 80f;
	public const float MidExitMeters = 68f;
	public const float MinDwellSeconds = 0.25f;

	public static UnitPerformanceImportance ResolveTarget(in UnitPerformanceLodInput _input)
	{
		if (_input.ImmediateThreat)
			return UnitPerformanceImportance.Critical;
		if (_input.Selected)
			return UnitPerformanceImportance.High;
		if (_input.CombatRelevant && _input.DistanceToPlayerMeters <= NearEnterMeters)
			return UnitPerformanceImportance.High;
		if (_input.DistanceToPlayerMeters <= NearEnterMeters)
			return UnitPerformanceImportance.Normal;
		if (_input.DistanceToPlayerMeters <= MidEnterMeters)
			return UnitPerformanceImportance.Low;
		return UnitPerformanceImportance.Far;
	}

	public static bool CanTransition(
		UnitPerformanceImportance _current,
		UnitPerformanceImportance _target,
		float _secondsSinceChange)
	{
		if (_target >= _current)
			return true;
		return _secondsSinceChange >= MinDwellSeconds;
	}

	public static UnitPerformanceImportance ApplyDistanceHysteresis(
		UnitPerformanceImportance _target,
		UnitPerformanceImportance _current,
		float _distanceMeters)
	{
		if (_target >= _current)
			return _target;

		switch (_current)
		{
			case UnitPerformanceImportance.High:
			case UnitPerformanceImportance.Normal:
				if (_target < UnitPerformanceImportance.Normal &&
				    _distanceMeters < NearExitMeters)
					return UnitPerformanceImportance.Normal;
				break;
			case UnitPerformanceImportance.Low:
				if (_target == UnitPerformanceImportance.Far &&
				    _distanceMeters < MidExitMeters)
					return UnitPerformanceImportance.Low;
				break;
		}

		return _target;
	}
}
