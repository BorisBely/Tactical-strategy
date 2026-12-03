using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Contract tests for the five-state weapon hold model and the WeaponHold animator layer.
/// The weapon is attached directly to Hand_R; the layer masks the right arm/hand.
/// </summary>
public sealed class WeaponHoldStateMappingTests
{
	private const string c_ControllerPath = "Assets/Animations/UnitAnimController.controller";
	private const string c_LayerName = "WeaponHold";

	private static readonly string[] c_StateNames =
	{
		"LowReady",
		"HighReady",
		"Aiming",
		"HipFire",
	};

	[Test]
	public void PoseEnum_ActiveValuesAreStable()
	{
		Assert.That((int)WeaponPoseState.NotReady, Is.EqualTo(0));
		Assert.That((int)WeaponPoseState.LowReady, Is.EqualTo(1));
		Assert.That((int)WeaponPoseState.HighReady, Is.EqualTo(2));
		Assert.That((int)WeaponPoseState.Aiming, Is.EqualTo(3));
		Assert.That((int)WeaponPoseState.HipFire, Is.EqualTo(4));
	}

	[Test]
	public void PoseClassification_MatchesFiveStateModel()
	{
		Assert.That(WeaponPoseState.NotReady.IsArmedCombatPose(), Is.False);
		Assert.That(WeaponPoseState.LowReady.IsArmedCombatPose(), Is.True);
		Assert.That(WeaponPoseState.HighReady.IsArmedCombatPose(), Is.True);
		Assert.That(WeaponPoseState.Aiming.IsArmedCombatPose(), Is.True);
		Assert.That(WeaponPoseState.HipFire.IsArmedCombatPose(), Is.True);

		Assert.That(WeaponPoseState.Aiming.CanShootFromPose(), Is.True);
		Assert.That(WeaponPoseState.HipFire.CanShootFromPose(), Is.True);
		Assert.That(WeaponPoseState.LowReady.CanShootFromPose(), Is.False);
		Assert.That(WeaponPoseState.HighReady.CanShootFromPose(), Is.False);
		Assert.That(WeaponPoseState.NotReady.CanShootFromPose(), Is.False);
	}

	[Test]
	public void WeaponHoldLayer_HasPoseStatesAndRightArmMask()
	{
		AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(c_ControllerPath);
		Assert.That(controller, Is.Not.Null, $"Missing {c_ControllerPath}");

		AnimatorControllerLayer layer = FindLayer(controller, c_LayerName);
		Assert.That(layer, Is.Not.Null, $"Missing animator layer {c_LayerName}");
		Assert.That(layer.avatarMask, Is.Not.Null, "WeaponHold must be masked to hands/arms");
		Assert.That(layer.defaultWeight, Is.EqualTo(0f), "Driver owns layer weight");

		int layerIndex = FindLayerIndex(controller, c_LayerName);
		Assert.That(layerIndex, Is.EqualTo(controller.layers.Length - 1), "WeaponHold must be the last layer");
		Assert.That(layer.avatarMask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm), Is.True);
		Assert.That(layer.avatarMask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers), Is.True);
		Assert.That(layer.avatarMask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm), Is.False);
		Assert.That(layer.avatarMask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFootIK), Is.False);

		var names = new HashSet<string>();
		ChildAnimatorState[] states = layer.stateMachine.states;
		for (int i = 0; i < states.Length; i++)
		{
			if (states[i].state != null)
				names.Add(states[i].state.name);
		}

		for (int i = 0; i < c_StateNames.Length; i++)
			Assert.That(names.Contains(c_StateNames[i]), Is.True, $"Missing state {c_StateNames[i]}");

		Assert.That(names.Contains("NotReady"), Is.False, "NotReady stays on the base body");
	}

	[Test]
	public void TransitionTable_CoversAllActivePoses()
	{
		WeaponPoseState[] poses =
		{
			WeaponPoseState.NotReady,
			WeaponPoseState.LowReady,
			WeaponPoseState.HighReady,
			WeaponPoseState.Aiming,
			WeaponPoseState.HipFire,
		};

		for (int i = 0; i < poses.Length; i++)
		{
			for (int j = 0; j < poses.Length; j++)
			{
				if (i == j)
					continue;
				float seconds = WeaponPoseAutoCapabilityCache.DefaultTransitionSeconds(poses[i], poses[j]);
				Assert.That(seconds, Is.GreaterThan(0f), $"{poses[i]} -> {poses[j]}");
			}
		}
	}

	private static AnimatorControllerLayer FindLayer(AnimatorController _controller, string _name)
	{
		AnimatorControllerLayer[] layers = _controller.layers;
		for (int i = 0; i < layers.Length; i++)
		{
			if (layers[i] != null && layers[i].name == _name)
				return layers[i];
		}
		return null;
	}

	private static int FindLayerIndex(AnimatorController _controller, string _name)
	{
		AnimatorControllerLayer[] layers = _controller.layers;
		for (int i = 0; i < layers.Length; i++)
		{
			if (layers[i] != null && layers[i].name == _name)
				return i;
		}
		return -1;
	}
}
