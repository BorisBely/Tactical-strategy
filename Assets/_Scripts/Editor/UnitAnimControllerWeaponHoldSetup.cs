#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Creates/repairs the <c>WeaponHold</c> animator layer used by <see cref="UnitEquippedWeaponPose"/>.
/// The layer masks the right hand/arm and carries one state per combat pose:
/// LowReady, HighReady, Aiming, HipFire. NotReady stays on the base body with layer weight 0.
/// Placeholder clips are copies of Stand_Aim_Idle until authored poses are added.
/// </summary>
public static class UnitAnimControllerWeaponHoldSetup
{
	private const string c_ControllerPath = "Assets/Animations/UnitAnimController.controller";
	private const string c_ClipFolder = "Assets/Animations/WeaponHold";
	private const string c_MaskPath = "Assets/Animations/WeaponHold/WeaponHold_HandsMask.mask";
	private const string c_PlaceholderSource = "Assets/Animations/Rifle/Stand/Stand_Aim_Idle.anim";
	private const string c_LayerName = UnitEquippedWeaponPose.WeaponHoldLayerName;

	private static readonly string[] c_StateNames =
	{
		UnitEquippedWeaponPose.LowReadyStateName,
		UnitEquippedWeaponPose.HighReadyStateName,
		UnitEquippedWeaponPose.AimingStateName,
		UnitEquippedWeaponPose.HipFireStateName,
	};

	[MenuItem("Polygone/Weapons/Poses/Setup WeaponHold Animator Layer")]
	public static void SetupMenu()
	{
		Setup();
		EditorUtility.DisplayDialog("WeaponHold", "Animator WeaponHold layer is set up.", "OK");
	}

	[InitializeOnLoadMethod]
	private static void TryRunPendingSetup()
	{
		string marker = Path.Combine(Application.dataPath, "..", "WeaponHoldSetupPending");
		if (!File.Exists(marker))
			return;
		EditorApplication.delayCall += () =>
		{
			if (!File.Exists(marker))
				return;
			Setup();
			File.Delete(marker);
			AssetDatabase.Refresh();
		};
	}

	/// <summary>Batch: Unity -batchmode -executeMethod UnitAnimControllerWeaponHoldSetup.SetupBatch</summary>
	public static void SetupBatch()
	{
		Setup();
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
	}

	public static void Setup()
	{
		EnsureFolder(c_ClipFolder);
		AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(c_ControllerPath);
		if (controller == null)
		{
			Debug.LogError($"[WeaponHoldSetup] Controller not found: {c_ControllerPath}");
			return;
		}

		AvatarMask mask = EnsureMask();
		AnimatorControllerLayer layer = FindLayer(controller, c_LayerName);
		if (layer == null || layer.stateMachine == null)
		{
			layer = CreateLayer(controller, c_LayerName);
		}

		layer.name = c_LayerName;
		layer.defaultWeight = 0f;
		layer.avatarMask = mask;
		layer.iKPass = false;

		AnimatorStateMachine stateMachine = layer.stateMachine;
		AnimatorState defaultState = null;
		var states = new List<AnimatorState>();
		for (int i = 0; i < c_StateNames.Length; i++)
		{
			string stateName = c_StateNames[i];
			AnimationClip clip = EnsurePlaceholderClip(stateName);
			AnimatorState state = FindState(stateMachine, stateName);
			if (state == null)
				state = stateMachine.AddState(stateName, new Vector3(260f, 60f + i * 60f, 0f));
			state.motion = clip;
			state.writeDefaultValues = false;
			state.speed = 1f;
			states.Add(state);
			if (defaultState == null)
				defaultState = state;
		}

		stateMachine.defaultState = defaultState;
		PlaceLayerLast(controller, layer);
		EditorUtility.SetDirty(controller);
		if (layer.stateMachine != null)
			EditorUtility.SetDirty(layer.stateMachine);
		AssetDatabase.SaveAssets();
		Debug.Log($"[WeaponHoldSetup] Layer '{c_LayerName}' ready: {string.Join(", ", c_StateNames)}");
		Validate(controller);
	}

	private static void Validate(AnimatorController _controller)
	{
		AnimatorControllerLayer[] layers = _controller.layers;
		int layerIndex = -1;
		for (int i = 0; i < layers.Length; i++)
		{
			if (layers[i] != null && layers[i].name == c_LayerName)
			{
				layerIndex = i;
				break;
			}
		}

		if (layerIndex < 0)
		{
			Debug.LogError("[WeaponHoldSetup] VALIDATION FAIL: layer missing");
			return;
		}

		AnimatorControllerLayer layer = layers[layerIndex];
		var names = new HashSet<string>();
		ChildAnimatorState[] states = layer.stateMachine.states;
		for (int i = 0; i < states.Length; i++)
		{
			AnimatorState state = states[i].state;
			if (state != null)
				names.Add(state.name);
		}

		bool statesOk = true;
		for (int i = 0; i < c_StateNames.Length; i++)
		{
			if (!names.Contains(c_StateNames[i]))
			{
				statesOk = false;
				Debug.LogError($"[WeaponHoldSetup] VALIDATION FAIL: missing state {c_StateNames[i]}");
			}
		}

		bool last = layerIndex == layers.Length - 1;
		bool maskOk = layer.avatarMask != null;
		bool maskPartsOk = maskOk
		                   && layer.avatarMask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm)
		                   && layer.avatarMask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers)
		                   && !layer.avatarMask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm)
		                   && !layer.avatarMask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFootIK);
		bool weightOk = Mathf.Approximately(layer.defaultWeight, 0f);
		if (!last)
			Debug.LogError($"[WeaponHoldSetup] VALIDATION FAIL: layer index {layerIndex} is not last ({layers.Length - 1})");
		if (!maskOk)
			Debug.LogError("[WeaponHoldSetup] VALIDATION FAIL: layer mask missing");
		if (maskOk && !maskPartsOk)
			Debug.LogError("[WeaponHoldSetup] VALIDATION FAIL: mask must be RightArm+RightFingers, without LeftArm/LeftFootIK");
		if (!weightOk)
			Debug.LogError($"[WeaponHoldSetup] VALIDATION FAIL: defaultWeight={layer.defaultWeight}");

		if (statesOk && last && maskOk && maskPartsOk && weightOk)
			Debug.Log($"[WeaponHoldSetup] VALIDATION PASS: layer={layerIndex}/{layers.Length - 1} states={names.Count} mask=RightArm+RightFingers");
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
		mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
		mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
		EditorUtility.SetDirty(mask);
		return mask;
	}

	private static AnimationClip EnsurePlaceholderClip(string _stateName)
	{
		string path = $"{c_ClipFolder}/WeaponHold_{_stateName}.anim";
		AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
		if (clip != null)
			return clip;

		if (AssetDatabase.LoadAssetAtPath<AnimationClip>(c_PlaceholderSource) != null)
		{
			if (AssetDatabase.CopyAsset(c_PlaceholderSource, path))
			{
				clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
				if (clip != null)
					return clip;
			}
		}

		clip = new AnimationClip { name = $"WeaponHold_{_stateName}" };
		AssetDatabase.CreateAsset(clip, path);
		return clip;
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

	private static void PlaceLayerLast(AnimatorController _controller, AnimatorControllerLayer _layer)
	{
		AnimatorControllerLayer[] layers = _controller.layers;
		var list = new List<AnimatorControllerLayer>(layers);
		int index = list.FindIndex(l => l.name == _layer.name);
		if (index < 0)
			return;

		AnimatorControllerLayer existing = list[index];
		existing.name = _layer.name;
		existing.defaultWeight = 0f;
		existing.avatarMask = _layer.avatarMask;
		existing.iKPass = false;
		existing.stateMachine = _layer.stateMachine;

		list.RemoveAt(index);
		list.Add(existing);
		_controller.layers = list.ToArray();
	}

	private static void EnsureFolder(string _path)
	{
		if (AssetDatabase.IsValidFolder(_path))
			return;
		string parent = Path.GetDirectoryName(_path)?.Replace('\\', '/');
		string leaf = Path.GetFileName(_path);
		if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
			EnsureFolder(parent);
		AssetDatabase.CreateFolder(parent, leaf);
	}
}
#endif
