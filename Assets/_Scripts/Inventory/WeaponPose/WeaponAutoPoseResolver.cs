using UnityEngine;

/// <summary>Inputs for Auto pose selection (PLAN §68–72).</summary>
public struct WeaponAutoPoseContext
{
	public bool HasTarget;
	public float DistanceMeters;
	public bool HasCombatAlert;
	public WeaponPoseState CurrentPose;
}

/// <summary>
/// Distance + alert Auto pose. Rank is already baked into preferred distances on the cache.
/// No target: LowReady (calm) / HighReady (alert). With target: HipFire near, Aiming far.
/// </summary>
public static class WeaponAutoPoseResolver
{
	public const float EmergencyHipFireMeters = 3f;
	public const float HysteresisBand = 0.15f;

	public static WeaponPoseState Resolve(in WeaponPoseAutoCapabilityCache _cache, in WeaponAutoPoseContext _ctx)
	{
		if (!_ctx.HasTarget || _ctx.DistanceMeters < 0f)
			return _ctx.HasCombatAlert ? WeaponPoseState.HighReady : WeaponPoseState.LowReady;

		float distance = _ctx.DistanceMeters;
		float hipPref = _cache.HipFirePreferredMeters > 0.1f ? _cache.HipFirePreferredMeters : 6f;
		float aimPref = _cache.AimingPreferredMeters > 0.1f ? _cache.AimingPreferredMeters : 32f;

		if (_ctx.CurrentPose == WeaponPoseState.LowReady && distance <= EmergencyHipFireMeters)
			return WeaponPoseState.HipFire;

		WeaponPoseState desired = distance <= hipPref
			? WeaponPoseState.HipFire
			: WeaponPoseState.Aiming;

		return ApplyHysteresis(_ctx.CurrentPose, desired, distance, hipPref, aimPref);
	}

	private static WeaponPoseState ApplyHysteresis(
		WeaponPoseState _current,
		WeaponPoseState _desired,
		float _distance,
		float _hipPref,
		float _aimPref)
	{
		if (_current == _desired)
			return _desired;

		float hipStay = _hipPref * (1f + HysteresisBand);
		float aimStay = _aimPref * (1f + HysteresisBand);

		if (_current == WeaponPoseState.HipFire && _desired == WeaponPoseState.Aiming && _distance <= hipStay)
			return WeaponPoseState.HipFire;
		if (_current == WeaponPoseState.Aiming && _desired == WeaponPoseState.HipFire &&
		    _distance >= _hipPref * (1f - HysteresisBand))
			return WeaponPoseState.Aiming;

		_ = aimStay;
		return _desired;
	}
}
