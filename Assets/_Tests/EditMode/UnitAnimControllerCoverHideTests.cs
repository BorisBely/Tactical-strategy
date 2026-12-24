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
		int layerIndex = -1;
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

			if (current.name == "WeaponHold")
				holdIndex = i;
		}

		Assert.That(layer, Is.Not.Null, "CoverHide layer missing");
		Assert.That(controller.layers.Length, Is.EqualTo(10), "CoverHide adds exactly one animator layer");
		Assert.That(holdIndex, Is.EqualTo(controller.layers.Length - 1), "WeaponHold must stay the last layer");
		Assert.That(layerIndex, Is.EqualTo(controller.layers.Length - 2), "CoverHide must be inserted right before WeaponHold");
		Assert.That(layer.defaultWeight, Is.EqualTo(0f).Within(0.0001f), "CoverHide must be off by default");
		Assert.That(layer.avatarMask, Is.Null, "CoverHide overrides the full body");
		Assert.That(layer.stateMachine, Is.Not.Null);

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
