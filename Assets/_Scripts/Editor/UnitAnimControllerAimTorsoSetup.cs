#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Creates/repairs the dedicated <c>AimPitchTorso</c> animator layer.
/// It reuses only the U90/D90 torso-pitch blend trees from the Aim_Point layer
/// and masks them to Body + Head, so arms/fingers/hand IK stay owned by the
/// level Aim_Point pose and the WeaponHold layer.
/// </summary>
public static class UnitAnimControllerAimTorsoSetup
{
	private const string c_ControllerPath = "Assets/Animations/UnitAnimController.controller";
	private const string c_MaskPath = "Assets/GameData/AimTorso.mask";
	private const string c_LayerName = "AimPitchTorso";
	private const string c_WeaponHoldLayerName = "WeaponHold";
	private const string c_Parameter = "AimTorsoPitch";
	private const string c_SourceStandState = "Stand_Aim_Pitch_Blend";
	private const string c_SourceCrouchState = "Crouch_Aim_Pitch_Blend";
	private const string c_StandState = "Stand_Aim_Torso_Pitch";
	private const string c_CrouchState = "Crouch_Aim_Torso_Pitch";
	private const string c_StandTree = "Stand_Aim_Torso_U90_D90";
	private const string c_CrouchTree = "Crouch_Aim_Torso_U90_D90";
	private const float c_StanceTransitionDuration = 0.2f;

	[MenuItem("Polygone/Weapons/Poses/Setup Aim Torso Pitch Layer", false, 22)]
	public static void SetupMenu()
	{
		Setup();
		EditorUtility.DisplayDialog("AimTorso", "AimPitchTorso layer is set up.", "OK");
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
			Debug.LogError($"[AimTorsoSetup] Controller not found: {c_ControllerPath}");
			return;
		}

		AnimatorState sourceStand = FindState(controller, c_SourceStandState);
		AnimatorState sourceCrouch = FindState(controller, c_SourceCrouchState);
		if (sourceStand == null || sourceCrouch == null ||
		    sourceStand.motion is not BlendTree sourceStandTree ||
		    sourceCrouch.motion is not BlendTree sourceCrouchTree)
		{
			Debug.LogError("[AimTorsoSetup] Source pitch blend states/trees not found.");
			return;
		}

		AvatarMask mask = EnsureMask();
		EnsureParameter(controller);

		BlendTree standTree = EnsureTorsoTree(controller, c_StandTree, sourceStandTree);
		BlendTree crouchTree = EnsureTorsoTree(controller, c_CrouchTree, sourceCrouchTree);

		int layerIndex = EnsureLayer(controller, mask);
		AnimatorControllerLayer[] layers = controller.layers;
		AnimatorStateMachine stateMachine = layers[layerIndex].stateMachine;
		if (stateMachine == null)
		{
			Debug.LogError("[AimTorsoSetup] AimPitchTorso state machine is missing.");
			return;
		}

		AnimatorState standState = EnsureState(stateMachine, c_StandState, standTree);
		AnimatorState crouchState = EnsureState(stateMachine, c_CrouchState, crouchTree);
		stateMachine.defaultState = standState;
		RemoveTransitions(standState);
		RemoveTransitions(crouchState);
		AddStanceTransition(standState, crouchState, (int)LocomotionStance.Crouch);
		AddStanceTransition(crouchState, standState, (int)LocomotionStance.Standing);

		PlaceBeforeWeaponHold(controller);

		EditorUtility.SetDirty(controller);
		EditorUtility.SetDirty(layers[layerIndex].stateMachine);
		EditorUtility.SetDirty(standTree);
		EditorUtility.SetDirty(crouchTree);
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();

		Validate(controller, mask);
	}

	private static AvatarMask EnsureMask()
	{
		AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(c_MaskPath);
		if (mask == null)
		{
			mask = new AvatarMask();
			AssetDatabase.CreateAsset(mask, c_MaskPath);
		}

		for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
			mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
		mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
		mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
		EditorUtility.SetDirty(mask);
		return mask;
	}

	private static void EnsureParameter(AnimatorController _controller)
	{
		for (int i = 0; i < _controller.parameters.Length; i++)
		{
			if (_controller.parameters[i].name == c_Parameter)
				return;
		}

		_controller.AddParameter(c_Parameter, AnimatorControllerParameterType.Float);
	}

	private static BlendTree EnsureTorsoTree(AnimatorController _controller, string _name, BlendTree _source)
	{
		BlendTree tree = FindBlendTree(_controller, _name);
		if (tree == null)
		{
			tree = new BlendTree
			{
				name = _name,
				blendType = _source.blendType,
				blendParameter = c_Parameter,
				useAutomaticThresholds = _source.useAutomaticThresholds
			};

			ChildMotion[] sourceChildren = _source.children;
			for (int i = 0; i < sourceChildren.Length; i++)
			{
				ChildMotion child = sourceChildren[i];
				if (child.motion != null)
					tree.AddChild(child.motion, child.threshold);
			}

			tree.minThreshold = _source.minThreshold;
			tree.maxThreshold = _source.maxThreshold;
			AssetDatabase.AddObjectToAsset(tree, _controller);
		}
		else
		{
			tree.blendParameter = c_Parameter;
			EditorUtility.SetDirty(tree);
		}

		return tree;
	}

	private static BlendTree FindBlendTree(AnimatorController _controller, string _name)
	{
		Object[] assets = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(_controller));
		for (int i = 0; i < assets.Length; i++)
		{
			if (assets[i] is BlendTree tree && tree.name == _name)
				return tree;
		}

		return null;
	}

	private static AnimatorState FindState(AnimatorController _controller, string _name)
	{
		AnimatorControllerLayer[] layers = _controller.layers;
		for (int i = 0; i < layers.Length; i++)
		{
			AnimatorState found = FindStateRecursive(layers[i].stateMachine, _name);
			if (found != null)
				return found;
		}

		return null;
	}

	private static AnimatorState FindStateRecursive(AnimatorStateMachine _stateMachine, string _name)
	{
		if (_stateMachine == null)
			return null;

		ChildAnimatorState[] states = _stateMachine.states;
		for (int i = 0; i < states.Length; i++)
		{
			if (states[i].state != null && states[i].state.name == _name)
				return states[i].state;
		}

		ChildAnimatorStateMachine[] machines = _stateMachine.stateMachines;
		for (int i = 0; i < machines.Length; i++)
		{
			AnimatorState found = FindStateRecursive(machines[i].stateMachine, _name);
			if (found != null)
				return found;
		}

		return null;
	}

	private static int EnsureLayer(AnimatorController _controller, AvatarMask _mask)
	{
		int layerIndex = FindLayerIndex(_controller, c_LayerName);
		if (layerIndex < 0)
		{
			_controller.AddLayer(c_LayerName);
			layerIndex = FindLayerIndex(_controller, c_LayerName);
		}

		if (layerIndex < 0)
		{
			Debug.LogError("[AimTorsoSetup] Could not create AimPitchTorso layer.");
			return -1;
		}

		AnimatorControllerLayer[] layers = _controller.layers;
		AnimatorControllerLayer layer = layers[layerIndex];
		layer.name = c_LayerName;
		layer.defaultWeight = 0f;
		layer.blendingMode = AnimatorLayerBlendingMode.Override;
		layer.avatarMask = _mask;
		layer.iKPass = false;
		if (layer.stateMachine == null)
		{
			layer.stateMachine = new AnimatorStateMachine { name = c_LayerName };
			AssetDatabase.AddObjectToAsset(layer.stateMachine, _controller);
		}

		layers[layerIndex] = layer;
		_controller.layers = layers;
		return layerIndex;
	}

	private static int FindLayerIndex(AnimatorController _controller, string _name)
	{
		AnimatorControllerLayer[] layers = _controller.layers;
		for (int i = 0; i < layers.Length; i++)
		{
			if (layers[i].name == _name)
				return i;
		}

		return -1;
	}

	private static AnimatorState EnsureState(AnimatorStateMachine _stateMachine, string _name, Motion _motion)
	{
		ChildAnimatorState[] states = _stateMachine.states;
		for (int i = 0; i < states.Length; i++)
		{
			if (states[i].state != null && states[i].state.name == _name)
			{
				states[i].state.motion = _motion;
				states[i].state.writeDefaultValues = true;
				states[i].state.speed = 1f;
				return states[i].state;
			}
		}

		AnimatorState state = _stateMachine.AddState(_name);
		state.motion = _motion;
		state.writeDefaultValues = true;
		state.speed = 1f;
		return state;
	}

	private static void RemoveTransitions(AnimatorState _state)
	{
		AnimatorStateTransition[] transitions = _state.transitions;
		for (int i = transitions.Length - 1; i >= 0; i--)
			_state.RemoveTransition(transitions[i]);
	}

	private static void AddStanceTransition(AnimatorState _from, AnimatorState _to, int _stance)
	{
		AnimatorStateTransition transition = _from.AddTransition(_to);
		transition.duration = c_StanceTransitionDuration;
		transition.hasExitTime = false;
		transition.exitTime = 0f;
		transition.hasFixedDuration = true;
		transition.canTransitionToSelf = false;
		transition.AddCondition(
			AnimatorConditionMode.Equals,
			_stance,
			UnitAnimatorWeaponMode.ParamStance);
	}

	private static void PlaceBeforeWeaponHold(AnimatorController _controller)
	{
		AnimatorControllerLayer[] layers = _controller.layers;
		int index = FindLayerIndex(_controller, c_LayerName);
		int weaponIndex = FindLayerIndex(_controller, c_WeaponHoldLayerName);
		if (index < 0 || weaponIndex < 0 || index == weaponIndex - 1)
			return;

		var list = new List<AnimatorControllerLayer>(layers);
		AnimatorControllerLayer layer = list[index];
		list.RemoveAt(index);
		int newWeaponIndex = list.FindIndex(l => l.name == c_WeaponHoldLayerName);
		if (newWeaponIndex < 0)
			list.Add(layer);
		else
			list.Insert(newWeaponIndex, layer);
		_controller.layers = list.ToArray();
	}

	private static void Validate(AnimatorController _controller, AvatarMask _mask)
	{
		int layerIndex = FindLayerIndex(_controller, c_LayerName);
		int weaponIndex = FindLayerIndex(_controller, c_WeaponHoldLayerName);
		bool beforeWeapon = layerIndex >= 0 && weaponIndex > layerIndex;
		bool maskOk = _mask != null &&
		              _mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.Body) &&
		              _mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.Head) &&
		              !_mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm);
		bool parameterOk = false;
		for (int i = 0; i < _controller.parameters.Length; i++)
		{
			if (_controller.parameters[i].name == c_Parameter)
			{
				parameterOk = true;
				break;
			}
		}

		if (layerIndex < 0 || !beforeWeapon || !maskOk || !parameterOk)
			Debug.LogError($"[AimTorsoSetup] VALIDATION FAIL layer={layerIndex} beforeWeapon={beforeWeapon} mask={maskOk} param={parameterOk}");
		else
			Debug.Log($"[AimTorsoSetup] VALIDATION PASS layer={layerIndex} weaponHold={weaponIndex} mask={c_MaskPath}");
	}
}
#endif
