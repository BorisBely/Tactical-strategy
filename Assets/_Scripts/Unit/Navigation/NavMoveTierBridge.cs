/// <summary>PERF-ARCH.2.6: tier enum bridge between input/command adapters and locomotion driver.</summary>
public static class NavMoveTierBridge
{
	public static UnitNavLocomotionDriver.MoveTier ToDriver(UnitClickToMove.MoveTier _tier)
	{
		return _tier switch
		{
			UnitClickToMove.MoveTier.Run => UnitNavLocomotionDriver.MoveTier.Run,
			UnitClickToMove.MoveTier.Sprint => UnitNavLocomotionDriver.MoveTier.Sprint,
			_ => UnitNavLocomotionDriver.MoveTier.Walk
		};
	}

	public static UnitClickToMove.MoveTier ToClickToMove(UnitNavLocomotionDriver.MoveTier _tier)
	{
		return _tier switch
		{
			UnitNavLocomotionDriver.MoveTier.Run => UnitClickToMove.MoveTier.Run,
			UnitNavLocomotionDriver.MoveTier.Sprint => UnitClickToMove.MoveTier.Sprint,
			_ => UnitClickToMove.MoveTier.Walk
		};
	}
}
