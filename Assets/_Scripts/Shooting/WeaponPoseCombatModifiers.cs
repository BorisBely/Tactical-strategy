/// <summary>
/// Единая тройка позы оружия: θ / kick / recovery.
/// Стойка лёжа сюда не входит — locomotion Prone отключён.
/// </summary>
public static class WeaponPoseCombatModifiers
{
	#region Constants
	public const float AimingSpreadMultiplier = 1f;
	public const float AimingKickMultiplier = 1f;
	public const float AimingRecoveryMultiplier = 1f;

	public const float HipFireSpreadMultiplier = 2.5f;
	public const float HipFireKickMultiplier = 1.35f;
	public const float HipFireRecoveryMultiplier = 0.7f;
	#endregion

	#region Public Methods
	public static float GetSpreadMultiplier(WeaponPoseState _pose)
	{
		if (_pose.IsHipFireHold())
			return HipFireSpreadMultiplier;
		return AimingSpreadMultiplier;
	}

	public static float GetKickMultiplier(WeaponPoseState _pose)
	{
		if (_pose.IsHipFireHold())
			return HipFireKickMultiplier;
		return AimingKickMultiplier;
	}

	public static float GetRecoveryMultiplier(WeaponPoseState _pose)
	{
		if (_pose.IsHipFireHold())
			return HipFireRecoveryMultiplier;
		return AimingRecoveryMultiplier;
	}
	#endregion
}
