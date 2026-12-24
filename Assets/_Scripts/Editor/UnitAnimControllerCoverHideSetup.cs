#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Creates/repairs the full-body CoverHide animator layer (default weight 0) carrying the low
/// Hide clip Crouch_Hide. The layer is inserted before WeaponHold so WeaponHold stays last.
/// Batch: -executeMethod UnitAnimControllerCoverHideSetup.SetupBatch
/// </summary>
public static class UnitAnimControllerCoverHideSetup
{
	private const string c_ControllerPath = "Assets/Animations/UnitAnimController.controller";
	private const string c_WeaponHoldLayerName = "WeaponHold";
	private const string c_LegacyBaseStateName = "Crouch_Hide";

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

		AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(CoverHidePose.ClipResourcePath);
		if (clip == null)
		{
			Debug.LogError("[CoverHideSetup] Clip not found: " + CoverHidePose.ClipResourcePath);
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
		AnimatorState state = FindState(stateMachine, CoverHidePose.StateName);
		if (state == null)
			state = stateMachine.AddState(CoverHidePose.StateName, new Vector3(260f, 120f, 0f));
		state.motion = clip;
		state.writeDefaultValues = false;
		state.speed = 1f;
		stateMachine.defaultState = state;

		InsertLayerBeforeWeaponHold(controller, layer);
		EditorUtility.SetDirty(controller);
		if (layer.stateMachine != null)
			EditorUtility.SetDirty(layer.stateMachine);
		AssetDatabase.SaveAssets();
		Validate(controller);
	}

	private static void Validate(AnimatorController _controller)
	{
		AnimatorControllerLayer[] layers = _controller.layers;
		int layerIndex = -1;
		int holdIndex = -1;
		for (int i = 0; i < layers.Length; i++)
		{
			if (layers[i] == null)
				continue;
			if (layers[i].name == CoverHidePose.LayerName)
				layerIndex = i;
			if (layers[i].name == c_WeaponHoldLayerName)
				holdIndex = i;
		}

		if (layerIndex < 0)
		{
			Debug.LogError("[CoverHideSetup] VALIDATION FAIL: layer missing");
			return;
		}

		AnimatorControllerLayer layer = layers[layerIndex];
		AnimatorState state = layer.stateMachine != null ? FindState(layer.stateMachine, CoverHidePose.StateName) : null;
		AnimationClip clip = state != null ? state.motion as AnimationClip : null;
		bool clipOk = clip != null && clip.name == CoverHidePose.StateName;
		bool weightOk = Mathf.Approximately(layer.defaultWeight, 0f);
		bool orderOk = holdIndex == layers.Length - 1 && layerIndex == layers.Length - 2;
		bool defaultOk = layer.stateMachine != null && layer.stateMachine.defaultState == state;
		if (!clipOk)
			Debug.LogError("[CoverHideSetup] VALIDATION FAIL: state clip=" + (clip != null ? clip.name : "null"));
		if (!weightOk)
			Debug.LogError("[CoverHideSetup] VALIDATION FAIL: defaultWeight=" + layer.defaultWeight);
		if (!orderOk)
			Debug.LogError("[CoverHideSetup] VALIDATION FAIL: layer order CoverHide=" + layerIndex + " WeaponHold=" + holdIndex + " count=" + layers.Length);
		if (!defaultOk)
			Debug.LogError("[CoverHideSetup] VALIDATION FAIL: default state mismatch");
		if (clipOk && weightOk && orderOk && defaultOk)
			Debug.Log("[CoverHideSetup] VALIDATION PASS: CoverHide=" + layerIndex + " WeaponHold=" + holdIndex + "/" + (layers.Length - 1) +
				" state=" + CoverHidePose.StateName + " clip=" + clip.name);
	}

	private static void RemoveBaseLayerLegacyState(AnimatorController _controller, string _stateName)
	{
		AnimatorControllerLayer baseLayer = FindLayer(_controller, "Base Layer");
		if (baseLayer == null || baseLayer.stateMachine == null)
			return;
		AnimatorState state = FindState(baseLayer.stateMachine, _stateName);
		if (state == null)
			return;
		baseLayer.stateMachine.RemoveState(state);
		EditorUtility.SetDirty(baseLayer.stateMachine);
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
		existing.avatarMask = null;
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
