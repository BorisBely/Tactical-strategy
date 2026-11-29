using System;
using UnityEngine;

/// <summary>
/// Compatibility shell for the retired play-mode pose tuner.
/// Pose authoring moved to Unity Animation on the <c>WeaponHold</c> animator layer.
/// Runtime tuning is intentionally disabled; all tuning branches in consumers are inert.
/// </summary>
[DisallowMultipleComponent]
[Obsolete("Weaponhold poses are authored in Unity Animation. This component is a no-op compatibility shell.")]
public sealed class UnitEquippedWeaponPoseRuntimeTuner : MonoBehaviour
{
	public enum TuningTarget
	{
		HandsFrozen = 0,
		NotReady = 1,
		LowReady = 2,
		HipFire = 3,
		PointAim = 4,
		Aiming = 5,
		HighReady = 6,
		NotReadyPatrol = 7,
		HipFireWalk = 8,
		HipFireCrouchWalk = 9,
	}

	public enum TuningPosture
	{
		Standing = 0,
		Crouch = 1,
		Vehicle = 2,
	}

	public event Action TuningModeChanged;

	public bool IsTuningActive => false;
	public bool ShouldFreezeWalkAnimator => false;
	public bool ShouldDisableAllHandIk => false;
	public bool ShouldSkipWeaponPoseWrite => false;
	public bool UsesRocketLauncherContext => false;
	public float ForcedReadyBlend01 => 1f;
	public TuningTarget ActiveTarget => TuningTarget.HandsFrozen;
	public TuningPosture ActivePosture => TuningPosture.Standing;
	public WeaponPoseState ActiveWeaponPoseState => WeaponPoseState.LowReady;

	/// <summary>No-op; retained for rocket-launcher/setup call sites.</summary>
	public void ApplyActiveTargetPoseToWeapon() { }

	/// <summary>No-op; retained for old call sites.</summary>
	public void NotifyTuningModeChanged() => TuningModeChanged?.Invoke();
}
