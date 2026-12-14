using UnityEngine;

/// <summary>
/// Скорость накопления летального давления по типу травмы.
/// Runtime-значения берутся из кэша <see cref="InjuryUiEntry"/>; fallback по SortPriority удалён.
/// </summary>
public static class InjuryDeteriorationTable
{
	#region Constants
	public const float LethalPressureThreshold = 100f;
	// Сохранено для совместимости API оценок; сознание больше не ускоряет ухудшение.
	public const float DefaultUnconsciousPressureMultiplier = 1f;
	public const float DefaultSelfStabilizationRetreatMaxSeconds = 0f;

	public const float WorstStabilizedSurvivalSeconds = 600f;
	public const float LightStabilizedSurvivalSeconds = 2700f;
	public const float WorstBleedingPressurePerSecond = 0.75f;
	public const float LightBleedingPressurePerSecond = 0.10f;
	#endregion

	#region Public Methods
	public static float GetPressurePerSecond(in InjuryUiEntry _injury)
	{
		if (_injury.Definition != null)
			return _injury.Definition.GetPressurePerSecond(false, _injury.Severity);
		if (_injury.TryResolveDefinition(out InjuryDefinition definition))
			return definition.GetPressurePerSecond(false, _injury.Severity);

		return 0f;
	}

	public static float GetStabilizedPressurePerSecond(in InjuryUiEntry _injury)
	{
		if (_injury.Definition != null)
			return _injury.Definition.GetPressurePerSecond(true, _injury.Severity);
		if (_injury.TryResolveDefinition(out InjuryDefinition definition))
			return definition.GetPressurePerSecond(true, _injury.Severity);

		return 0f;
	}

	/// <summary>Legacy helper for migration tooling only; not used by runtime pressure.</summary>
	public static float GetFallbackPressurePerSecond(int _sortPriority)
	{
		if (_sortPriority <= 10)
			return 0.70f;
		if (_sortPriority <= 20)
			return 0.45f;
		if (_sortPriority <= 30)
			return 0.20f;
		if (_sortPriority <= 40)
			return 0.12f;

		return 0.08f;
	}

	public static float GetSelfStabilizationDurationSeconds(int _sortPriority)
	{
		int cycles = SelfHealPresentationTiming.ResolveHealCycles(_sortPriority);
		return DefaultSelfStabilizationRetreatMaxSeconds +
		       SelfHealPresentationTiming.GetTotalPresentationDurationSeconds(cycles);
	}

	public static float EstimateSecondsToLethalPressure(
		float _pressurePerSecond,
		float _startingPressure = 0f,
		bool _isUnconscious = false,
		float _unconsciousMultiplier = DefaultUnconsciousPressureMultiplier,
		float _tickSeconds = 1f)
	{
		float rate = Mathf.Max(0f, _pressurePerSecond);
		if (rate <= 0f)
			return float.PositiveInfinity;

		// Параметры сознания оставлены в сигнатуре для совместимости со старыми вызовами.
		// Ускорение допустимо только как свойство конкретной травмы, а не всего юнита.
		float remaining = LethalPressureThreshold - Mathf.Max(0f, _startingPressure);
		if (remaining <= 0f)
			return 0f;

		float tickRate = rate * Mathf.Max(0.1f, _tickSeconds);
		int ticks = Mathf.CeilToInt(remaining / tickRate);
		return ticks * Mathf.Max(0.1f, _tickSeconds);
	}

	public static float EstimateTotalSecondsToLethalAfterSelfStabilization(in InjuryUiEntry _injury)
	{
		float baseRate = GetPressurePerSecond(_injury);
		if (baseRate <= 0f)
			return float.PositiveInfinity;

		float healSeconds = GetSelfStabilizationDurationSeconds(_injury.SortPriority);
		float pressureDuringHeal = baseRate * healSeconds;
		float stabilizedRate = GetStabilizedPressurePerSecond(_injury);
		float afterHealSeconds = EstimateSecondsToLethalPressure(stabilizedRate, pressureDuringHeal);
		if (float.IsPositiveInfinity(afterHealSeconds))
			return float.PositiveInfinity;

		return healSeconds + afterHealSeconds;
	}

	public static float EstimateUnitSecondsToLethal(
		UnitHealth _health,
		bool _isUnconscious,
		float _unconsciousMultiplier = DefaultUnconsciousPressureMultiplier,
		float _tickSeconds = 1f)
	{
		if (_health == null || _health.IsDead || !_health.HasInjuries)
			return float.PositiveInfinity;

		float currentPressure = _health.GetTotalLethalPressure();
		if (currentPressure >= LethalPressureThreshold)
			return 0f;

		float ratePerSecond = 0f;
		for (int i = 0; i < _health.InjuryCount; i++)
			ratePerSecond += _health.GetPressurePerSecond(i);

		return EstimateSecondsToLethalPressure(
			ratePerSecond,
			currentPressure,
			_isUnconscious,
			_unconsciousMultiplier,
			_tickSeconds);
	}

	public static string FormatRoundedSurvivalEstimate(float _secondsToLethal)
	{
		if (float.IsPositiveInfinity(_secondsToLethal))
			return LocalizationManager.Get("health.survival.stable", "стабилен");

		if (_secondsToLethal <= 0f)
			return LocalizationManager.Get("health.survival.imminent", "смерть неизбежна");

		float minutes = _secondsToLethal / 60f;
		if (minutes <= 1f)
			return LocalizationManager.Get("health.survival.less_than_1_min", "меньше 1 минуты");
		if (minutes <= 5f)
			return LocalizationManager.Get("health.survival.less_than_5_min", "меньше 5 минут");
		if (minutes <= 10f)
			return LocalizationManager.Get("health.survival.less_than_10_min", "меньше 10 минут");
		if (minutes <= 15f)
			return LocalizationManager.Get("health.survival.less_than_15_min", "меньше 15 минут");
		if (minutes <= 30f)
			return LocalizationManager.Get("health.survival.less_than_30_min", "меньше 30 минут");
		if (minutes <= 60f)
			return LocalizationManager.Get("health.survival.less_than_60_min", "меньше 1 часа");

		return LocalizationManager.Get("health.survival.more_than_60_min", "более 1 часа");
	}

	/// <summary>Legacy migration helper: stabilized rate by old formula.</summary>
	public static float ComputeLegacyStabilizedPressurePerSecond(float _baseRate, int _sortPriority)
	{
		if (_baseRate <= 0f)
			return 0f;

		float targetSurvivalSeconds = ResolveTargetStabilizedSurvivalSeconds(_baseRate);
		float healSeconds = GetSelfStabilizationDurationSeconds(_sortPriority);
		float pressureDuringHeal = _baseRate * healSeconds;
		float remainingPressure = LethalPressureThreshold - pressureDuringHeal;
		float afterHealSeconds = targetSurvivalSeconds - healSeconds;
		if (remainingPressure <= 0f || afterHealSeconds <= 0f)
			return 0f;

		return remainingPressure / afterHealSeconds;
	}
	#endregion

	#region Private Methods
	private static float ResolveTargetStabilizedSurvivalSeconds(float _baseRate)
	{
		float clampedRate = Mathf.Clamp(
			_baseRate,
			LightBleedingPressurePerSecond,
			WorstBleedingPressurePerSecond);
		float severity01 = (WorstBleedingPressurePerSecond - clampedRate) /
		                   (WorstBleedingPressurePerSecond - LightBleedingPressurePerSecond);

		return Mathf.Lerp(
			WorstStabilizedSurvivalSeconds,
			LightStabilizedSurvivalSeconds,
			severity01);
	}
	#endregion
}
