/// <summary>
/// Единая матрица свободы действий. Внешние приказы разрешены обеим ролям;
/// ограничения относятся только к решениям, которые юнит принимает сам.
/// </summary>
public static class UnitAIControlPolicy
{
	public static bool AllowsAutomaticEngage(UnitAIControlMode _mode)
	{
		return _mode == UnitAIControlMode.Player || _mode == UnitAIControlMode.Enemy;
	}

	public static bool AllowsAutonomousMissionChanges(UnitAIControlMode _mode)
	{
		return _mode == UnitAIControlMode.Enemy;
	}

	public static bool AllowsAutonomousSearch(UnitAIControlMode _mode)
	{
		return _mode == UnitAIControlMode.Enemy;
	}

	public static bool AllowsAutonomousCover(UnitAIControlMode _mode)
	{
		return _mode == UnitAIControlMode.Enemy;
	}

	public static bool AllowsAutonomousEscape(UnitAIControlMode _mode)
	{
		return _mode == UnitAIControlMode.Enemy;
	}
}
