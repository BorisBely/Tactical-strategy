using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Pins the full-body CoverHide animator layer (weight 0 by default) that carries the low
/// Crouch_Hide clip for Hide states. The layer is inserted before WeaponHold (WeaponHold stays last).
/// </summary>
public sealed class UnitAnimControllerCoverHideTests
{
	private const string c_ControllerPath = "Assets/Animations/UnitAnimController.controller";

	[Test]
	public void Controller_HasCoverHideLayer_BeforeWeaponHold_WithCrouchHideClip()
	{
		AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(c_ControllerPath);
		Assert.That(controller, Is.Not.Null, "UnitAnimController missing");

		AnimatorControllerLayer layer = null;
		AnimatorControllerLayer armsLayer = null;
		int layerIndex = -1;
		int armsIndex = -1;
		int holdIndex = -1;
		for (int i = 0; i < controller.layers.Length; i++)
		{
			AnimatorControllerLayer current = controller.layers[i];
			if (current == null)
				continue;
			if (current.name == CoverHidePose.LayerName)
			{
				layer = current;
				layerIndex = i;
			}
			if (current.name == CoverHidePose.ArmsLayerName)
			{
				armsLayer = current;
				armsIndex = i;
			}

			if (current.name == "WeaponHold")
				holdIndex = i;
		}

		Assert.That(layer, Is.Not.Null, "CoverHide layer missing");
		Assert.That(armsLayer, Is.Not.Null, "CoverHideArms layer missing");
		Assert.That(controller.layers.Length, Is.EqualTo(11), "CoverHide adds full-body and arms layers");
		Assert.That(holdIndex, Is.EqualTo(controller.layers.Length - 1), "WeaponHold must stay the last layer");
		Assert.That(armsIndex, Is.EqualTo(controller.layers.Length - 2), "CoverHideArms must be inserted right before WeaponHold");
		Assert.That(layerIndex, Is.EqualTo(controller.layers.Length - 3), "CoverHide must be right before CoverHideArms");
		Assert.That(layer.defaultWeight, Is.EqualTo(0f).Within(0.0001f), "CoverHide must be off by default");
		Assert.That(layer.avatarMask, Is.Null, "CoverHide overrides the full body");
		Assert.That(layer.stateMachine, Is.Not.Null);
		Assert.That(armsLayer.defaultWeight, Is.EqualTo(0f).Within(0.0001f), "CoverHideArms must be off by default");
		Assert.That(armsLayer.avatarMask, Is.Not.Null, "CoverHideArms needs a humanoid mask");
		AvatarMask armsMask = armsLayer.avatarMask;
		Assert.That(armsMask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm), Is.True, "left arm");
		Assert.That(armsMask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm), Is.True, "right arm");
		Assert.That(armsMask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers), Is.True, "left fingers");
		Assert.That(armsMask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers), Is.True, "right fingers");
		Assert.That(armsMask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.Body), Is.False, "body must stay on CoverHide/base");
		Assert.That(armsMask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg), Is.False, "left leg");
		Assert.That(armsMask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg), Is.False, "right leg");
		Assert.That(armsLayer.stateMachine, Is.Not.Null);
		AnimatorState armsCrouch = null;
		AnimatorState armsStanding = null;
		ChildAnimatorState[] armsStates = armsLayer.stateMachine.states;
		for (int i = 0; i < armsStates.Length; i++)
		{
			if (armsStates[i].state == null)
				continue;
			if (armsStates[i].state.name == CoverHidePose.ArmsCrouchHighReadyStateName)
				armsCrouch = armsStates[i].state;
			if (armsStates[i].state.name == CoverHidePose.ArmsHighReadyStateName)
				armsStanding = armsStates[i].state;
		}

		Assert.That(armsCrouch, Is.Not.Null, "Crouch_HighReady state missing");
		Assert.That(armsStanding, Is.Not.Null, "HighReady state missing");
		Assert.That(armsLayer.stateMachine.defaultState, Is.EqualTo(armsCrouch));
		Assert.That((armsCrouch.motion as AnimationClip)?.name, Is.EqualTo("Crouch_WeaponHold_HighReady"));
		Assert.That((armsStanding.motion as AnimationClip)?.name, Is.EqualTo("WeaponHold_HighReady"));

		AnimatorState state = null;
		ChildAnimatorState[] states = layer.stateMachine.states;
		for (int i = 0; i < states.Length; i++)
		{
			if (states[i].state != null && states[i].state.name == CoverHidePose.StateName)
			{
				state = states[i].state;
				break;
			}
		}

		Assert.That(state, Is.Not.Null, "Crouch_Hide state missing");
		Assert.That(layer.stateMachine.defaultState, Is.EqualTo(state));
		AnimationClip clip = state.motion as AnimationClip;
		Assert.That(clip, Is.Not.Null);
		Assert.That(clip.name, Is.EqualTo(CoverHidePose.StateName));
		Assert.That(clip.isLooping, Is.True, "Crouch_Hide clip must loop");

		AnimatorControllerLayer baseLayer = null;
		for (int i = 0; i < controller.layers.Length; i++)
		{
			if (controller.layers[i] != null && controller.layers[i].name == "Base Layer")
			{
				baseLayer = controller.layers[i];
				break;
			}
		}

		Assert.That(baseLayer, Is.Not.Null);
		Assert.That(baseLayer.stateMachine, Is.Not.Null);
		ChildAnimatorState[] baseStates = baseLayer.stateMachine.states;
		for (int i = 0; i < baseStates.Length; i++)
			Assert.That(baseStates[i].state != null ? baseStates[i].state.name : string.Empty, Is.Not.EqualTo(CoverHidePose.StateName),
				"Crouch_Hide must live in CoverHide layer, not in Base Layer");
	}

	[Test]
	public void CrouchHideClipAsset_Exists_AtContractPath()
	{
		AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(CoverHidePose.ClipResourcePath);
		Assert.That(clip, Is.Not.Null, "Crouch_Hide clip missing at " + CoverHidePose.ClipResourcePath);
		Assert.That(clip.name, Is.EqualTo(CoverHidePose.StateName));
		Assert.That(clip.length, Is.EqualTo(2f).Within(0.05f));
	}
}
