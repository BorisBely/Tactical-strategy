#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Creates/repairs the Hide animator layers: the full-body CoverHide layer (Overhead pose from
/// Crouch_WeaponHold_Overhead for blind hide + overhead fire) and the arms-only CoverHideArms
/// layer (HighReady/Crouch_HighReady hands for ordinary hide). Both default weight 0
/// and sit before WeaponHold so WeaponHold stays last.
/// Batch: -executeMethod UnitAnimControllerCoverHideSetup.SetupBatch
/// </summary>
public static class UnitAnimControllerCoverHideSetup
{
	private const string c_ControllerPath = "Assets/Animations/UnitAnimController.controller";
	private const string c_WeaponHoldLayerName = "WeaponHold";
	private const string c_LegacyBaseStateName = "Crouch_Hide";
	private const string c_ArmsMaskName = "CoverHideArms";

	[MenuItem("Polygone/Cover/Setup CoverHide Animator Layer")]
	public static void SetupMenu()
	{
		Setup();
		EditorUtility.DisplayDialog("CoverHide", "Animator CoverHide layer is set up.", "OK");
	}

	public static void SetupBatch()
	{
		Setup();
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
	}

	public static void Setup()
	{
		AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(c_ControllerPath);
		if (controller == null)
		{
			Debug.LogError("[CoverHideSetup] Controller not found: " + c_ControllerPath);
			return;
		}

		AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(CoverHidePose.OverheadClipPath);
		if (clip == null)
		{
			Debug.LogError("[CoverHideSetup] Clip not found: " + CoverHidePose.OverheadClipPath);
			return;
		}

		AnimationClip blindRightClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(CoverHidePose.BlindRightClipPath);
		AnimationClip leftAimClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(CoverHidePose.LeftAimClipPath);
		if (blindRightClip == null || leftAimClip == null)
		{
			Debug.LogError("[CoverHideSetup] Clip not found: " + CoverHidePose.BlindRightClipPath + " / " +
			               CoverHidePose.LeftAimClipPath);
			return;
		}

		AnimationClip crouchHighReadyClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(CoverHidePose.ArmsCrouchHighReadyClipPath);
		AnimationClip highReadyClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(CoverHidePose.ArmsHighReadyClipPath);
		if (crouchHighReadyClip == null || highReadyClip == null)
		{
			Debug.LogError("[CoverHideSetup] HighReady arm clips not found: " +
			               CoverHidePose.ArmsCrouchHighReadyClipPath + " / " + CoverHidePose.ArmsHighReadyClipPath);
			return;
		}

		RemoveBaseLayerLegacyState(controller, c_LegacyBaseStateName);
		AnimatorControllerLayer layer = FindLayer(controller, CoverHidePose.LayerName);
		if (layer == null || layer.stateMachine == null)
			layer = CreateLayer(controller, CoverHidePose.LayerName);

		layer.name = CoverHidePose.LayerName;
		layer.defaultWeight = 0f;
		layer.avatarMask = null;
		layer.iKPass = false;
		layer.blendingMode = AnimatorLayerBlendingMode.Override;

		AnimatorStateMachine stateMachine = layer.stateMachine;
		RemoveState(stateMachine, c_LegacyBaseStateName);
		AnimatorState state = EnsureState(stateMachine, CoverHidePose.OverheadStateName, clip, new Vector3(260f, 120f, 0f));
		AnimatorState blindRightState = EnsureState(
			stateMachine, CoverHidePose.BlindRightStateName, blindRightClip, new Vector3(380f, 120f, 0f));
		blindRightState.mirror = false;
		AnimatorState blindLeftState = EnsureState(
			stateMachine, CoverHidePose.BlindLeftStateName, blindRightClip, new Vector3(380f, 260f, 0f));
		blindLeftState.mirror = true;
		AnimatorState leftAimState = EnsureState(
			stateMachine, CoverHidePose.LeftAimStateName, leftAimClip, new Vector3(380f, 20f, 0f));
		leftAimState.mirror = false;
		stateMachine.defaultState = state;

		AvatarMask armsMask = EnsureArmsMask();
		AnimatorControllerLayer armsLayer = FindLayer(controller, CoverHidePose.ArmsLayerName);
		if (armsLayer == null || armsLayer.stateMachine == null)
			armsLayer = CreateLayer(controller, CoverHidePose.ArmsLayerName);

		armsLayer.name = CoverHidePose.ArmsLayerName;
		armsLayer.defaultWeight = 0f;
		armsLayer.avatarMask = armsMask;
		armsLayer.iKPass = false;
		armsLayer.blendingMode = AnimatorLayerBlendingMode.Override;

		AnimatorStateMachine armsStateMachine = armsLayer.stateMachine;
		AnimatorState crouchHighReady = EnsureState(
			armsStateMachine, CoverHidePose.ArmsCrouchHighReadyStateName, crouchHighReadyClip, new Vector3(260f, 100f, 0f));
		EnsureState(armsStateMachine, CoverHidePose.ArmsHighReadyStateName, highReadyClip, new Vector3(260f, 160f, 0f));
		armsStateMachine.defaultState = crouchHighReady;

		InsertLayerBeforeWeaponHold(controller, layer);
		InsertLayerBeforeWeaponHold(controller, armsLayer);
		EditorUtility.SetDirty(controller);
		if (layer.stateMachine != null)
			EditorUtility.SetDirty(layer.stateMachine);
		if (armsLayer.stateMachine != null)
			EditorUtility.SetDirty(armsLayer.stateMachine);
		AssetDatabase.SaveAssets();
		Validate(controller);
	}

	private static AnimatorState EnsureState(
		AnimatorStateMachine _machine,
		string _name,
		AnimationClip _clip,
		Vector3 _position)
	{
		AnimatorState state = FindState(_machine, _name);
		if (state == null)
			state = _machine.AddState(_name, _position);
		state.motion = _clip;
		state.writeDefaultValues = false;
		state.speed = 1f;
		return state;
	}

	private static AvatarMask EnsureArmsMask()
	{
		AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(CoverHidePose.ArmsMaskPath);
		if (mask == null)
		{
			mask = new AvatarMask { name = c_ArmsMaskName };
			AssetDatabase.CreateAsset(mask, CoverHidePose.ArmsMaskPath);
		}

		for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
			mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
		mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
		mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
		mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
		mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
		EditorUtility.SetDirty(mask);
		return mask;
	}

	private static void Validate(AnimatorController _controller)
	{
		AnimatorControllerLayer[] layers = _controller.layers;
		int layerIndex = -1;
		int armsIndex = -1;
		int holdIndex = -1;
		for (int i = 0; i < layers.Length; i++)
		{
			if (layers[i] == null)
				continue;
			if (layers[i].name == CoverHidePose.LayerName)
				layerIndex = i;
			if (layers[i].name == CoverHidePose.ArmsLayerName)
				armsIndex = i;
			if (layers[i].name == c_WeaponHoldLayerName)
				holdIndex = i;
		}

		if (layerIndex < 0 || armsIndex < 0)
		{
			Debug.LogError("[CoverHideSetup] VALIDATION FAIL: layers missing CoverHide=" + layerIndex + " CoverHideArms=" + armsIndex);
			return;
		}

		AnimatorControllerLayer layer = layers[layerIndex];
		AnimatorState state = layer.stateMachine != null ? FindState(layer.stateMachine, CoverHidePose.OverheadStateName) : null;
		AnimationClip clip = state != null ? state.motion as AnimationClip : null;
		string expectedClipName = System.IO.Path.GetFileNameWithoutExtension(CoverHidePose.OverheadClipPath);
		AnimatorState blindRightState = layer.stateMachine != null
			? FindState(layer.stateMachine, CoverHidePose.BlindRightStateName)
			: null;
		AnimationClip blindRightClip = blindRightState != null ? blindRightState.motion as AnimationClip : null;
		string expectedBlindRightClipName = System.IO.Path.GetFileNameWithoutExtension(CoverHidePose.BlindRightClipPath);
		AnimatorState blindLeftState = layer.stateMachine != null
			? FindState(layer.stateMachine, CoverHidePose.BlindLeftStateName)
			: null;
		AnimationClip blindLeftClip = blindLeftState != null ? blindLeftState.motion as AnimationClip : null;
		AnimatorState leftAimState = layer.stateMachine != null
			? FindState(layer.stateMachine, CoverHidePose.LeftAimStateName)
			: null;
		AnimationClip leftAimClip = leftAimState != null ? leftAimState.motion as AnimationClip : null;
		string expectedLeftAimClipName = System.IO.Path.GetFileNameWithoutExtension(CoverHidePose.LeftAimClipPath);
		bool clipOk = clip != null && clip.name == expectedClipName
		              && (layer.stateMachine == null || FindState(layer.stateMachine, c_LegacyBaseStateName) == null)
		              && blindRightClip != null && blindRightClip.name == expectedBlindRightClipName
		              && blindRightState != null && !blindRightState.mirror
		              && blindLeftClip != null && blindLeftClip.name == expectedBlindRightClipName
		              && blindLeftState != null && blindLeftState.mirror
		              && leftAimClip != null && leftAimClip.name == expectedLeftAimClipName
		              && leftAimState != null && !leftAimState.mirror;
		bool weightOk = Mathf.Approximately(layer.defaultWeight, 0f);

		AnimatorControllerLayer armsLayer = layers[armsIndex];
		AnimatorState armsCrouch = armsLayer.stateMachine != null
			? FindState(armsLayer.stateMachine, CoverHidePose.ArmsCrouchHighReadyStateName)
			: null;
		AnimatorState armsStanding = armsLayer.stateMachine != null
			? FindState(armsLayer.stateMachine, CoverHidePose.ArmsHighReadyStateName)
			: null;
		AnimationClip armsCrouchClip = armsCrouch != null ? armsCrouch.motion as AnimationClip : null;
		AnimationClip armsStandingClip = armsStanding != null ? armsStanding.motion as AnimationClip : null;
		AvatarMask mask = armsLayer.avatarMask;
		bool armsOk = armsLayer.stateMachine != null
		              && armsLayer.stateMachine.defaultState == armsCrouch
		              && armsCrouchClip != null && armsCrouchClip.name == "Crouch_WeaponHold_HighReady"
		              && armsStandingClip != null && armsStandingClip.name == "WeaponHold_HighReady"
		              && Mathf.Approximately(armsLayer.defaultWeight, 0f)
		              && mask != null
		              && mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm)
		              && mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm)
		              && mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers)
		              && mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers)
		              && !mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.Body)
		              && !mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.Head)
		              && !mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg)
		              && !mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg);

		bool orderOk = holdIndex == layers.Length - 1
		               && armsIndex == layers.Length - 2
		               && layerIndex == layers.Length - 3;
		bool defaultOk = layer.stateMachine != null && layer.stateMachine.defaultState == state;
		if (!clipOk)
			Debug.LogError("[CoverHideSetup] VALIDATION FAIL: state clip=" + (clip != null ? clip.name : "null"));
		if (!weightOk)
			Debug.LogError("[CoverHideSetup] VALIDATION FAIL: defaultWeight=" + layer.defaultWeight);
		if (!armsOk)
			Debug.LogError("[CoverHideSetup] VALIDATION FAIL: CoverHideArms mask/states/weight invalid");
		if (!orderOk)
			Debug.LogError("[CoverHideSetup] VALIDATION FAIL: layer order CoverHide=" + layerIndex +
			               " CoverHideArms=" + armsIndex + " WeaponHold=" + holdIndex + " count=" + layers.Length);
		if (!defaultOk)
			Debug.LogError("[CoverHideSetup] VALIDATION FAIL: default state mismatch");
		if (clipOk && weightOk && armsOk && orderOk && defaultOk)
			Debug.Log("[CoverHideSetup] VALIDATION PASS: CoverHide=" + layerIndex +
			          " CoverHideArms=" + armsIndex + " WeaponHold=" + holdIndex + "/" + (layers.Length - 1) +
			          " states=" + CoverHidePose.OverheadStateName + "," + CoverHidePose.BlindRightStateName + "," +
			          CoverHidePose.BlindLeftStateName + "," + CoverHidePose.LeftAimStateName + "," +
			          CoverHidePose.ArmsCrouchHighReadyStateName + "," + CoverHidePose.ArmsHighReadyStateName);
	}

	private static void RemoveBaseLayerLegacyState(AnimatorController _controller, string _stateName)
	{
		AnimatorControllerLayer baseLayer = FindLayer(_controller, "Base Layer");
		if (baseLayer == null || baseLayer.stateMachine == null)
			return;
		RemoveState(baseLayer.stateMachine, _stateName);
	}

	private static void RemoveState(AnimatorStateMachine _machine, string _stateName)
	{
		if (_machine == null)
			return;
		AnimatorState state = FindState(_machine, _stateName);
		if (state == null)
			return;
		_machine.RemoveState(state);
		EditorUtility.SetDirty(_machine);
	}

	private static void InsertLayerBeforeWeaponHold(AnimatorController _controller, AnimatorControllerLayer _layer)
	{
		AnimatorControllerLayer[] layers = _controller.layers;
		var list = new List<AnimatorControllerLayer>(layers.Length + 1);
		AnimatorControllerLayer existing = _layer;
		int holdIndex = -1;
		for (int i = 0; i < layers.Length; i++)
		{
			AnimatorControllerLayer current = layers[i];
			if (current == null)
				continue;
			if (current.name == _layer.name)
			{
				existing = current;
				continue;
			}

			if (current.name == c_WeaponHoldLayerName && holdIndex < 0)
			{
				holdIndex = list.Count;
				list.Add(current);
				continue;
			}

			list.Add(current);
		}

		existing.name = _layer.name;
		existing.defaultWeight = 0f;
		existing.avatarMask = _layer.avatarMask;
		existing.iKPass = false;
		existing.blendingMode = AnimatorLayerBlendingMode.Override;
		existing.stateMachine = _layer.stateMachine;
		if (holdIndex >= 0)
			list.Insert(holdIndex, existing);
		else
			list.Add(existing);
		_controller.layers = list.ToArray();
	}

	private static AnimatorControllerLayer CreateLayer(AnimatorController _controller, string _name)
	{
		var stateMachine = new AnimatorStateMachine { name = _name };
		AssetDatabase.AddObjectToAsset(stateMachine, _controller);
		var layer = new AnimatorControllerLayer
		{
			name = _name,
			defaultWeight = 0f,
			stateMachine = stateMachine,
			iKPass = false,
			blendingMode = AnimatorLayerBlendingMode.Override
		};
		_controller.AddLayer(layer);
		return layer;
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

	private static AnimatorState FindState(AnimatorStateMachine _machine, string _name)
	{
		ChildAnimatorState[] states = _machine.states;
		for (int i = 0; i < states.Length; i++)
		{
			if (states[i].state != null && states[i].state.name == _name)
				return states[i].state;
		}

		return null;
	}
}
#endif
