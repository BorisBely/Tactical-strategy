using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Pins the full-body CoverHide animator layer (weight 0 by default): it carries the Overhead
/// pose (Crouch_WeaponHold_Overhead clip) for blind hide + overhead fire. The arms-only
/// CoverHideArms layer keeps HighReady/Crouch_HighReady hands for ordinary hide. Both layers are
/// inserted before WeaponHold (WeaponHold stays last). The legacy Crouch_Hide state is removed.
/// </summary>
public sealed class UnitAnimControllerCoverHideTests
{
	private const string c_ControllerPath = "Assets/Animations/UnitAnimController.controller";
	private const string c_LegacyStateName = "Crouch_Hide";
	private const string c_OverheadClipName = "Crouch_WeaponHold_Overhead";

	[Test]
	public void Controller_HasCoverHideLayer_BeforeWeaponHold_WithOverheadClip()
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
		AnimatorState blindRight = null;
		AnimatorState blindLeft = null;
		AnimatorState leftAim = null;
		ChildAnimatorState[] states = layer.stateMachine.states;
		for (int i = 0; i < states.Length; i++)
		{
			Assert.That(states[i].state != null ? states[i].state.name : string.Empty, Is.Not.EqualTo(c_LegacyStateName),
				"legacy Crouch_Hide state must be removed from the CoverHide layer");
			if (states[i].state != null && states[i].state.name == CoverHidePose.OverheadStateName)
				state = states[i].state;
			if (states[i].state != null && states[i].state.name == CoverHidePose.BlindRightStateName)
				blindRight = states[i].state;
			if (states[i].state != null && states[i].state.name == CoverHidePose.BlindLeftStateName)
				blindLeft = states[i].state;
			if (states[i].state != null && states[i].state.name == CoverHidePose.LeftAimStateName)
				leftAim = states[i].state;
		}

		Assert.That(state, Is.Not.Null, "Overhead state missing");
		Assert.That(layer.stateMachine.defaultState, Is.EqualTo(state), "Overhead is the CoverHide default state");
		AnimationClip clip = state.motion as AnimationClip;
		Assert.That(clip, Is.Not.Null);
		Assert.That(clip.name, Is.EqualTo(c_OverheadClipName));
		Assert.That(clip.isLooping, Is.True, "Overhead clip must loop");
		Assert.That(blindRight, Is.Not.Null, "BlindRight state missing");
		AnimationClip blindRightClip = blindRight.motion as AnimationClip;
		Assert.That(blindRightClip, Is.Not.Null);
		Assert.That(blindRightClip.name, Is.EqualTo("WeaponHold_R(L)"));
		Assert.That(blindRightClip.isLooping, Is.True, "BlindRight clip must loop");
		Assert.That(blindRight.mirror, Is.False, "BlindRight plays the clip as authored");
		Assert.That(blindLeft, Is.Not.Null, "BlindLeft state missing");
		AnimationClip blindLeftClip = blindLeft.motion as AnimationClip;
		Assert.That(blindLeftClip, Is.Not.Null);
		Assert.That(blindLeftClip.name, Is.EqualTo("WeaponHold_R(L)"), "BlindLeft mirrors the BlindRight clip");
		Assert.That(blindLeft.mirror, Is.True, "BlindLeft must mirror WeaponHold_R(L)");
		Assert.That(leftAim, Is.Not.Null, "AimLeft state missing");
		AnimationClip leftAimClip = leftAim.motion as AnimationClip;
		Assert.That(leftAimClip, Is.Not.Null);
		Assert.That(leftAimClip.name, Is.EqualTo("WeaponHold_L_Aim"));
		Assert.That(leftAimClip.isLooping, Is.True, "AimLeft clip must loop");
		Assert.That(leftAim.mirror, Is.False, "AimLeft plays the authored left-shoulder clip");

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
			Assert.That(baseStates[i].state != null ? baseStates[i].state.name : string.Empty, Is.Not.EqualTo(c_LegacyStateName),
				"Crouch_Hide must not live in Base Layer");
	}

	[Test]
	public void BlindRightClipAsset_Exists_AtContractPath()
	{
		AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(CoverHidePose.BlindRightClipPath);
		Assert.That(clip, Is.Not.Null, "BlindRight clip missing at " + CoverHidePose.BlindRightClipPath);
		Assert.That(clip.name, Is.EqualTo("WeaponHold_R(L)"));
		Assert.That(clip.length, Is.EqualTo(4f).Within(0.05f));
		Assert.That(clip.isLooping, Is.True, "BlindRight clip must loop");
		Assert.That(clip.humanMotion, Is.True, "BlindRight clip is a humanoid clip");
		Assert.That(clip.events != null ? clip.events.Length : 0, Is.Zero, "BlindRight clip has no events");
	}

	[Test]
	public void LeftAimClipAsset_Exists_AtContractPath()
	{
		AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(CoverHidePose.LeftAimClipPath);
		Assert.That(clip, Is.Not.Null, "AimLeft clip missing at " + CoverHidePose.LeftAimClipPath);
		Assert.That(clip.name, Is.EqualTo("WeaponHold_L_Aim"));
		Assert.That(clip.length, Is.EqualTo(2f).Within(0.05f));
		Assert.That(clip.isLooping, Is.True, "AimLeft clip must loop");
		Assert.That(clip.humanMotion, Is.True, "AimLeft clip is a humanoid clip");
		Assert.That(clip.events != null ? clip.events.Length : 0, Is.Zero, "AimLeft clip has no events");
	}

	[Test]
	public void OverheadClipAsset_Exists_AtContractPath()
	{
		AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(CoverHidePose.OverheadClipPath);
		Assert.That(clip, Is.Not.Null, "Overhead clip missing at " + CoverHidePose.OverheadClipPath);
		Assert.That(clip.name, Is.EqualTo(c_OverheadClipName));
		Assert.That(clip.length, Is.EqualTo(2f).Within(0.05f));
		Assert.That(clip.isLooping, Is.True, "Overhead clip must loop");
		Assert.That(clip.humanMotion, Is.True, "Overhead clip is a humanoid clip");
		Assert.That(clip.events != null ? clip.events.Length : 0, Is.Zero, "Overhead clip has no events");
	}
}
