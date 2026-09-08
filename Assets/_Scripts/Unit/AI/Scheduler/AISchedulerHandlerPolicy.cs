/// <summary>
/// ARCH.2.9.5: handler lifecycle policy. Handlers declare need; scheduler decides when.
/// </summary>
public enum AIHandlerScheduleMode
{
	Off = 0,
	Periodic = 1,
}

public static class AISchedulerHandlerPolicy
{
	#region Constants
	public const float SearchIntervalSeconds = AISchedulerPolicy.NormalIntervalSeconds;
	public const float CombatNavIntervalSeconds = AISchedulerPolicy.HighIntervalSeconds;
	#endregion

	#region Public Methods
	public static AIHandlerScheduleMode ModeForState(UnitAIState _state)
	{
		switch (_state)
		{
			case UnitAIState.Idle:
				return AIHandlerScheduleMode.Off;
			case UnitAIState.Search:
			case UnitAIState.Defense:
			case UnitAIState.Attack:
			case UnitAIState.Retreat:
			case UnitAIState.Flee:
				return AIHandlerScheduleMode.Periodic;
			default:
				return AIHandlerScheduleMode.Off;
		}
	}

	public static bool NeedsHandlerWork(UnitAIState _state)
	{
		return ModeForState(_state) != AIHandlerScheduleMode.Off;
	}

	public static float IntervalForState(UnitAIState _state)
	{
		switch (_state)
		{
			case UnitAIState.Search:
				return SearchIntervalSeconds;
			case UnitAIState.Defense:
			case UnitAIState.Attack:
			case UnitAIState.Retreat:
			case UnitAIState.Flee:
				return CombatNavIntervalSeconds;
			default:
				return AISchedulerPolicy.NormalIntervalSeconds;
		}
	}

	public static float InitialStaggerSeconds(int _unitId, UnitAIState _state)
	{
		if (!NeedsHandlerWork(_state))
			return 0f;
		int slots = AISchedulerPolicy.StaggerSlots;
		int slot = System.Math.Abs(_unitId) % System.Math.Max(1, slots);
		float interval = IntervalForState(_state);
		return slot * (interval / System.Math.Max(1, slots));
	}

	public static bool HandlerEmergencyWake(UnitAIState _state, AIDirtyFlag _dirty)
	{
		if ((_dirty & AIDirtyFlag.ImmediateThreat) == 0)
			return false;
		return _state == UnitAIState.Retreat || _state == UnitAIState.Flee;
	}

	public static bool HandlerDirtyWake(AIDirtyFlag _dirty)
	{
		const AIDirtyFlag handlerFlags =
			AIDirtyFlag.Perception |
			AIDirtyFlag.Command |
			AIDirtyFlag.Movement |
			AIDirtyFlag.Target |
			AIDirtyFlag.State;
		return (_dirty & handlerFlags) != 0;
	}
	#endregion
}
