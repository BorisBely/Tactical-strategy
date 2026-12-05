/// <summary>
/// Hysteresis for HighReady root ownership while walking. The angle is the world
/// angle between movement direction and target direction, not body↔target.
/// </summary>
public static class FacingArbitrationMath
{
	public static bool ResolveHighReadyTargetMode(
		bool _targetModeActive,
		float _movementToTargetAngleDegrees,
		float _enterAngleDegrees,
		float _returnAngleDegrees)
	{
		float enter = _enterAngleDegrees;
		float exit = _returnAngleDegrees;
		if (exit > enter)
			exit = enter;

		if (_targetModeActive)
			return _movementToTargetAngleDegrees > exit;

		return _movementToTargetAngleDegrees > enter;
	}
}
