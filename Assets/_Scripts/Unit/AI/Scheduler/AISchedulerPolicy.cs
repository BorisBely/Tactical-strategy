using UnityEngine;

/// <summary>
/// ARCH.2.9.4: scheduler cadence policy. Intervals are prototype — tune here, not in <see cref="UnitAIController"/>.
/// </summary>
public static class AISchedulerPolicy
{
	#region Constants
	public const float HighIntervalSeconds = 0.10f;
	public const float NormalIntervalSeconds = 0.25f;
	public const float LowIntervalSeconds = 0.50f;
	public const int StaggerSlots = 5;
	#endregion

	#region Public Methods
	public static float IntervalFor(AISchedulerTier _tier)
	{
		switch (_tier)
		{
			case AISchedulerTier.High:
				return HighIntervalSeconds;
			case AISchedulerTier.Normal:
				return NormalIntervalSeconds;
			case AISchedulerTier.Low:
				return LowIntervalSeconds;
			default:
				return NormalIntervalSeconds;
		}
	}

	public static AISchedulerTier TierForState(UnitAIState _state)
	{
		switch (_state)
		{
			case UnitAIState.Idle:
				return AISchedulerTier.Low;
			case UnitAIState.Attack:
			case UnitAIState.Defense:
			case UnitAIState.Search:
			case UnitAIState.Flee:
			case UnitAIState.Retreat:
				return AISchedulerTier.High;
			default:
				return AISchedulerTier.Normal;
		}
	}

	public static float InitialStaggerSeconds(int _unitId, AISchedulerTier _tier)
	{
		int slots = Mathf.Max(1, StaggerSlots);
		int slot = Mathf.Abs(_unitId) % slots;
		float interval = IntervalFor(_tier);
		return slot * (interval / slots);
	}
	#endregion
}
