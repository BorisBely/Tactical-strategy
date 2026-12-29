/// <summary>
/// Animator layers/states bound to the Hide poses: the full-body CoverHide layer carries the
/// blind hide + overhead fire pose (Crouch_WeaponHold_Overhead clip), and the arms-only
/// CoverHideArms overlay carries HighReady/Crouch_HighReady hands for ordinary hide.
/// Both layers are weight 0 by default and inserted before WeaponHold.
/// </summary>
public static class CoverHidePose
{
	public const string LayerName = "CoverHide";
	public const string OverheadStateName = "Overhead";
	public const string OverheadClipPath = "Assets/Animations/New/Crouch_WeaponHold_Overhead.anim";
	public const string BlindRightStateName = "BlindRight";
	public const string BlindRightClipPath = "Assets/Animations/New/WeaponHold_R(L).anim";

	public const string ArmsLayerName = "CoverHideArms";
	public const string ArmsHighReadyStateName = UnitEquippedWeaponPose.HighReadyStateName;
	public const string ArmsCrouchHighReadyStateName = UnitEquippedWeaponPose.CrouchHighReadyStateName;
	public const string ArmsMaskPath = "Assets/Animations/WeaponHold/CoverHideArms.mask";
	public const string ArmsHighReadyClipPath = "Assets/Animations/WeaponHold/WeaponHold_HighReady.anim";
	public const string ArmsCrouchHighReadyClipPath = "Assets/Animations/WeaponHold/Crouch_WeaponHold_HighReady.anim";
}
