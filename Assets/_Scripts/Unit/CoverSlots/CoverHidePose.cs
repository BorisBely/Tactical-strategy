/// <summary>
/// Animator layers/states bound to the Hide pose: full-body Crouch_Hide body clip and the
/// arms-only HighReady overlay. Both layers are weight 0 by default and inserted before WeaponHold.
/// </summary>
public static class CoverHidePose
{
	public const string LayerName = "CoverHide";
	public const string StateName = "Crouch_Hide";
	public const string ClipResourcePath = "Assets/Animations/New/Crouch_Hide.anim";

	public const string ArmsLayerName = "CoverHideArms";
	public const string ArmsHighReadyStateName = UnitEquippedWeaponPose.HighReadyStateName;
	public const string ArmsCrouchHighReadyStateName = UnitEquippedWeaponPose.CrouchHighReadyStateName;
	public const string ArmsMaskPath = "Assets/Animations/WeaponHold/CoverHideArms.mask";
	public const string ArmsHighReadyClipPath = "Assets/Animations/WeaponHold/WeaponHold_HighReady.anim";
	public const string ArmsCrouchHighReadyClipPath = "Assets/Animations/WeaponHold/Crouch_WeaponHold_HighReady.anim";
}
