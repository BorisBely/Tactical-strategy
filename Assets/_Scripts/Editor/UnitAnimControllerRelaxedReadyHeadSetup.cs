#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Overlay: голова/шея из RelaxedHead-клипов только в LowReady / HighReady.
/// Руки и корпус остаются на базовом Walk_Aim / RifleCrouch_Move.
/// </summary>
public static class UnitAnimControllerRelaxedReadyHeadSetup
{
	#region Constants
	private const string c_ControllerPath = "Assets/Animations/UnitAnimController.controller";
	private const string c_MaskPath = "Assets/Animations/HeadNeck.mask";
	private const string c_StandClipPath = "Assets/Animations/Rifle/Stand/Walk_Aim_F_Loop_RelaxedHead.anim";
	private const string c_CrouchClipPath = "Assets/Animations/Rifle/Crouch/CrouchWalk_Aim_F_Loop_RelaxedHead.anim";
	private const string c_LayerName = UnitAnimatorWeaponMode.RelaxedReadyHeadLayerName;
	private const string c_Param = UnitAnimatorWeaponMode.ParamRelaxedReadyHead;
	private const string c_StateEmpty = "RelaxedReadyHead_Empty";
	private const string c_StateStand = "Walk_Aim_F_Loop_RelaxedHead";
	private const string c_StateCrouch = "CrouchWalk_Aim_F_Loop_RelaxedHead";
	#endregion

	#region Menu
	[MenuItem("Polygone/Animation/Setup Relaxed Ready Head Layer")]
	public static void SetupRelaxedReadyHeadLayer()
	{
		AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(c_ControllerPath);
		if (controller == null)
		{
			Debug.LogError($"Не найден Animator Controller: {c_ControllerPath}");
			return;
		}

		AnimationClip standClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(c_StandClipPath);
		AnimationClip crouchClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(c_CrouchClipPath);
		if (standClip == null || crouchClip == null)
		{
			Debug.LogError(
				$"Нет RelaxedHead-клипов. Stand={standClip != null} Crouch={crouchClip != null}");
			return;
		}

		Undo.RecordObject(controller, "Setup Relaxed Ready Head Layer");
		AvatarMask mask = EnsureHeadNeckMask();
		EnsureParameter(controller, c_Param, AnimatorControllerParameterType.Bool);
		PrepareOverlayClip(standClip);
		PrepareOverlayClip(crouchClip);

		int layerIndex = EnsureLayer(controller, mask);
		AnimatorControllerLayer layer = controller.layers[layerIndex];
		AnimatorStateMachine stateMachine = layer.stateMachine;
		AnimatorState empty = EnsureMotionState(stateMachine, c_StateEmpty, null);
		AnimatorState stand = EnsureMotionState(stateMachine, c_StateStand, standClip);
		AnimatorState crouch = EnsureMotionState(stateMachine, c_StateCrouch, crouchClip);

		stateMachine.defaultState = empty;
		RemoveTransitions(stateMachine);
		RemoveTransitions(empty);
		RemoveTransitions(stand);
		RemoveTransitions(crouch);

		AddGatedTransition(empty, stand, 0.08f, true, false);
		AddGatedTransition(empty, crouch, 0.08f, true, true);
		AddGatedTransition(stand, crouch, 0.08f, true, true);
		AddGatedTransition(crouch, stand, 0.08f, true, false);
		AddExitTransition(stand, empty, 0.08f);
		AddExitTransition(crouch, empty, 0.08f);

		EditorUtility.SetDirty(controller);
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
		Debug.Log("[RelaxedReadyHead] Layer configured. Mask=Head+Neck only.");
	}
	#endregion

	#region Helpers
	private static AvatarMask EnsureHeadNeckMask()
	{
		AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(c_MaskPath);
		if (mask == null)
		{
			mask = new AvatarMask();
			AssetDatabase.CreateAsset(mask, c_MaskPath);
		}

		for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
			mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);

		// Humanoid Head includes neck. Arms / body / legs stay on the base layer.
		mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
		EditorUtility.SetDirty(mask);
		return mask;
	}

	private static void PrepareOverlayClip(AnimationClip _clip)
	{
		AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(_clip);
		settings.loopTime = true;
		AnimationUtility.SetAnimationClipSettings(_clip, settings);
		AnimationUtility.SetAnimationEvents(_clip, System.Array.Empty<AnimationEvent>());
		EditorUtility.SetDirty(_clip);
	}

	private static int EnsureLayer(AnimatorController _controller, AvatarMask _mask)
	{
		int existing = FindLayerIndex(_controller, c_LayerName);
		if (existing < 0)
		{
			_controller.AddLayer(c_LayerName);
			existing = FindLayerIndex(_controller, c_LayerName);
		}

		AnimatorControllerLayer[] layers = _controller.layers;
		AnimatorControllerLayer layer = layers[existing];
		layer.name = c_LayerName;
		layer.defaultWeight = 0f;
		layer.blendingMode = UnityEditor.Animations.AnimatorLayerBlendingMode.Override;
		layer.avatarMask = _mask;

		if (layer.stateMachine == null)
		{
			layer.stateMachine = new AnimatorStateMachine { name = c_LayerName };
			AssetDatabase.AddObjectToAsset(layer.stateMachine, _controller);
		}

		layers[existing] = layer;
		_controller.layers = layers;
		return existing;
	}

	private static int FindLayerIndex(AnimatorController _controller, string _layerName)
	{
		AnimatorControllerLayer[] layers = _controller.layers;
		for (int i = 0; i < layers.Length; i++)
		{
			if (layers[i].name == _layerName)
				return i;
		}

		return -1;
	}

	private static AnimatorState EnsureMotionState(AnimatorStateMachine _stateMachine, string _stateName, Motion _motion)
	{
		ChildAnimatorState[] states = _stateMachine.states;
		for (int i = 0; i < states.Length; i++)
		{
			if (states[i].state != null && states[i].state.name == _stateName)
			{
				states[i].state.motion = _motion;
				return states[i].state;
			}
		}

		AnimatorState state = _stateMachine.AddState(_stateName);
		state.motion = _motion;
		return state;
	}

	private static void EnsureParameter(
		AnimatorController _controller,
		string _name,
		AnimatorControllerParameterType _type)
	{
		for (int i = 0; i < _controller.parameters.Length; i++)
		{
			if (_controller.parameters[i].name == _name)
				return;
		}

		_controller.AddParameter(_name, _type);
	}

	private static void RemoveTransitions(AnimatorStateMachine _stateMachine)
	{
		AnimatorStateTransition[] transitions = _stateMachine.anyStateTransitions;
		for (int i = transitions.Length - 1; i >= 0; i--)
			_stateMachine.RemoveAnyStateTransition(transitions[i]);
	}

	private static void RemoveTransitions(AnimatorState _state)
	{
		AnimatorStateTransition[] transitions = _state.transitions;
		for (int i = transitions.Length - 1; i >= 0; i--)
			_state.RemoveTransition(transitions[i]);
	}

	private static void AddGatedTransition(
		AnimatorState _from,
		AnimatorState _to,
		float _duration,
		bool _relaxedHead,
		bool _crouch)
	{
		AnimatorStateTransition transition = _from.AddTransition(_to);
		ConfigureTransition(transition, _duration);
		if (_relaxedHead)
			transition.AddCondition(AnimatorConditionMode.If, 0f, c_Param);
		transition.AddCondition(
			AnimatorConditionMode.Equals,
			_crouch ? (int)LocomotionStance.Crouch : (int)LocomotionStance.Standing,
			UnitAnimatorWeaponMode.ParamStance);
	}

	private static void AddExitTransition(AnimatorState _from, AnimatorState _empty, float _duration)
	{
		AnimatorStateTransition transition = _from.AddTransition(_empty);
		ConfigureTransition(transition, _duration);
		transition.AddCondition(AnimatorConditionMode.IfNot, 0f, c_Param);
	}

	private static void ConfigureTransition(AnimatorStateTransition _transition, float _duration)
	{
		_transition.duration = _duration;
		_transition.hasExitTime = false;
		_transition.exitTime = 0f;
		_transition.hasFixedDuration = true;
		_transition.canTransitionToSelf = false;
	}
	#endregion
}
#endif
