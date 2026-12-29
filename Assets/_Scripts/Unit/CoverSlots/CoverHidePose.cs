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
	// Mirrored local transform under Hand_L: Hand_L's mirrored bone frame is rotX180 from the
	// mirrored Hand_R frame, and negative local X mirrors the weapon geometry/offset so both the
	// left-hand grip and the mirrored muzzle/barrel align with WeaponHold_R(L) (muzzle ~-0.39,
	// 1.33, 0.87; yaw +1.1, pitch -2.1).
	public static readonly Quaternion BlindLeftWeaponLocalRotation = Quaternion.Euler(180f, 0f, 0f);
	public static readonly Vector3 BlindLeftWeaponLocalScale = new Vector3(-1f, 1f, 1f);

	public const string ArmsLayerName = "CoverHideArms";
	public const string ArmsHighReadyStateName = UnitEquippedWeaponPose.HighReadyStateName;
	public const string ArmsCrouchHighReadyStateName = UnitEquippedWeaponPose.CrouchHighReadyStateName;
	public const string ArmsMaskPath = "Assets/Animations/WeaponHold/CoverHideArms.mask";
	public const string ArmsHighReadyClipPath = "Assets/Animations/WeaponHold/WeaponHold_HighReady.anim";
	public const string ArmsCrouchHighReadyClipPath = "Assets/Animations/WeaponHold/Crouch_WeaponHold_HighReady.anim";
}
