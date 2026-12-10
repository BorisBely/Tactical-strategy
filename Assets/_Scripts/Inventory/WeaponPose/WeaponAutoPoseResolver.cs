using UnityEngine;

/// <summary>Inputs for Auto pose selection. Kept for compatibility; runtime uses <see cref="WeaponEngagementPosePolicy"/>.</summary>
public struct WeaponAutoPoseContext
{
	public bool HasTarget;
	public float DistanceMeters;
	public bool HasCombatAlert;
	public WeaponPoseState CurrentPose;
}

/// <summary>
/// Legacy Auto pose helper. No target is always calm HipFire now; the shared engagement policy
/// owns the live HipFire/Aiming chain. Borders come from <see cref="WeaponPoseRangeMath"/>.
/// </summary>
public static class WeaponAutoPoseResolver
{
	public const float EmergencyHipFireMeters = WeaponPoseRangeMath.EmergencyHipFireMeters;
	public const float HysteresisBand = WeaponPoseRangeMath.HysteresisBand;

	public static WeaponPoseState Resolve(in WeaponPoseAutoCapabilityCache _cache, in WeaponAutoPoseContext _ctx)
	{
		if (!_ctx.HasTarget || _ctx.DistanceMeters < 0f)
			return WeaponPoseState.HipFire;

		float distance = _ctx.DistanceMeters;
		float enterHip = WeaponPoseRangeMath.ResolveEnterHipMeters(
			_cache.HipFirePreferredMeters,
			_cache.HipFireMaxMeters);
		float exitHip = WeaponPoseRangeMath.ResolveExitHipMeters(enterHip);

		if (_ctx.CurrentPose == WeaponPoseState.HipFire && distance <= exitHip)
			return WeaponPoseState.HipFire;
		if (_ctx.CurrentPose == WeaponPoseState.Aiming && distance > enterHip)
			return WeaponPoseState.Aiming;
		return distance <= enterHip ? WeaponPoseState.HipFire : WeaponPoseState.Aiming;
	}
}
