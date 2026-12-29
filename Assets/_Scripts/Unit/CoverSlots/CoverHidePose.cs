using UnityEngine;

/// <summary>
/// Animator layers/states bound to the Hide poses: the full-body CoverHide layer carries the
/// blind hide + overhead fire pose (Crouch_WeaponHold_Overhead clip), the side blind poses
/// (BlindRight from WeaponHold_R(L), BlindLeft as its mirrored state) and the left-shoulder
/// aim pose (AimLeft from WeaponHold_L_Aim), while the arms-only CoverHideArms overlay carries
/// HighReady/Crouch_HighReady hands for ordinary hide. All layers are weight 0 by default.
/// </summary>
public static class CoverHidePose
{
	public const string LayerName = "CoverHide";
	public const string OverheadStateName = "Overhead";
	public const string OverheadClipPath = "Assets/Animations/New/Crouch_WeaponHold_Overhead.anim";
	public const string BlindRightStateName = "BlindRight";
	public const string BlindRightClipPath = "Assets/Animations/New/WeaponHold_R(L).anim";
	public const string BlindLeftStateName = "BlindLeft";
	public const string LeftAimStateName = "AimLeft";
	public const string LeftAimClipPath = "Assets/Animations/New/WeaponHold_L_Aim.anim";
	// Measured on M4_ModA_1 / WeaponHold_R(L) mirrored state: right-hand prefab pivot mirrored
	// onto Hand_L with barrel and vertical up matching the BlindRight mirror (muzzle x=-0.351,
	// y=1.331, z=0.870; yaw +1.1, pitch -2.1).
	public static readonly Quaternion BlindLeftWeaponLocalRotation = Quaternion.Euler(296.75f, 177.18f, 4.82f);

	public const string ArmsLayerName = "CoverHideArms";
	public const string ArmsHighReadyStateName = UnitEquippedWeaponPose.HighReadyStateName;
	public const string ArmsCrouchHighReadyStateName = UnitEquippedWeaponPose.CrouchHighReadyStateName;
	public const string ArmsMaskPath = "Assets/Animations/WeaponHold/CoverHideArms.mask";
	public const string ArmsHighReadyClipPath = "Assets/Animations/WeaponHold/WeaponHold_HighReady.anim";
	public const string ArmsCrouchHighReadyClipPath = "Assets/Animations/WeaponHold/Crouch_WeaponHold_HighReady.anim";
}
