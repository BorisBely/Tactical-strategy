/// <summary>Aim-progress thresholds required before a pose is allowed to pull the trigger.</summary>
public static class WeaponPoseFireThresholds
{
	public const float HipFireFireThreshold01 = 0.35f;
	public const float AimingFireThreshold01 = 1f;

	public static float GetPoseFireThreshold01(WeaponPoseState _pose)
	{
		switch (_pose)
		{
			case WeaponPoseState.HipFire:
				return HipFireFireThreshold01;
			case WeaponPoseState.Aiming:
				return AimingFireThreshold01;
			default:
				return 1f;
		}
	}
}
