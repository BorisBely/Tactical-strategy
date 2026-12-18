#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Deterministic rework of the NotReady Run/Sprint loops (Run_F, SprintFwdLoop):
/// - arms/hands/fingers/clavicles = constant carry pose of Walk_F_Loop (weapons in hands, no arm swing);
/// - torso lateral bend and twist reduced/centred; head/neck turn range reduced;
/// - RootT.x lateral root drift removed; every cyclic curve closed and re-sloped to periodic C1 tangents;
/// - RootT.z forward advance, durations and clip GUIDs stay untouched.
/// Idempotent: running twice produces the same curves.
/// </summary>
public static class RunSprintLoopClipRework
{
	#region Constants
	private const string c_RunClipPath = "Assets/Animations/Rifle/Stand/Run_F.anim";
	private const string c_SprintClipPath = "Assets/Animations/Rifle/Stand/SprintFwdLoop.anim";
	private const string c_ReferenceClipPath = "Assets/Animations/Rifle/Stand/Walk_F_Loop.anim";

	private const float c_TorsoLateralTarget = 0.20f;
	private const float c_TorsoTwistTarget = 0.42f;
	private const float c_SpineLateralTargetSprint = 0.09f;
	private const float c_HeadNeckTurnRangeTarget = 0.13f;

	private static readonly string[] c_TorsoLateralCurves =
	{
		"Spine Left-Right",
		"Chest Left-Right",
		"UpperChest Left-Right",
	};

	private static readonly string[] c_TorsoTwistCurves =
	{
		"Spine Twist Left-Right",
		"Chest Twist Left-Right",
		"UpperChest Twist Left-Right",
	};

	private static readonly string[] c_ArmHoldCurves =
	{
		"Left Shoulder Front-Back",
		"Left Shoulder Down-Up",
		"Right Shoulder Front-Back",
		"Right Shoulder Down-Up",
		"Left Arm Front-Back",
		"Left Arm Down-Up",
		"Left Arm Twist In-Out",
		"Left Forearm Stretch",
		"Left Forearm Twist In-Out",
		"Left Hand Down-Up",
		"Left Hand In-Out",
		"Right Arm Front-Back",
		"Right Arm Down-Up",
		"Right Arm Twist In-Out",
		"Right Forearm Stretch",
		"Right Forearm Twist In-Out",
		"Right Hand Down-Up",
		"Right Hand In-Out",
	};

	private static readonly string[] c_RightHandIkCurves =
	{
		"RightHandT.x",
		"RightHandT.y",
		"RightHandT.z",
		"RightHandQ.x",
		"RightHandQ.y",
		"RightHandQ.z",
		"RightHandQ.w",
	};

	private static readonly string[] c_HeadNeckTurnCurves =
	{
		"Head Turn Left-Right",
		"Neck Turn Left-Right",
	};

	private static readonly string[] c_TorsoLateralScaleCurves =
	{
		"Spine Left-Right",
	};

	private static readonly string[] c_SkipReworkCurves =
	{
		"RootT.z",
	};
	#endregion

	#region Private Types
	private sealed class ClipCurves
	{
		public AnimationClip Clip;
		public string Path;
		public float Duration;
		public readonly Dictionary<string, EditorCurveBinding> Bindings = new Dictionary<string, EditorCurveBinding>();
		public readonly Dictionary<string, AnimationCurve> Curves = new Dictionary<string, AnimationCurve>();
	}
	#endregion

	#region Menu And Batch
	[MenuItem("Polygone/Animation/Rework Run-Sprint Loop Clips")]
	public static void ReworkMenu()
	{
		Rework();
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
	}

	/// <summary>Batch: Unity -batchmode -executeMethod RunSprintLoopClipRework.ReworkBatch</summary>
	public static void ReworkBatch()
	{
		Rework();
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
	}
	#endregion

	#region Public Methods
	public static void Rework()
	{
		ClipCurves reference = LoadClip(c_ReferenceClipPath);
		if (reference == null)
		{
			Debug.LogError($"[RunSprintClipRework] Missing reference clip: {c_ReferenceClipPath}");
			return;
		}

		ReworkClip(c_RunClipPath, reference, _isSprint: false);
		ReworkClip(c_SprintClipPath, reference, _isSprint: true);
	}
	#endregion

	#region Private Methods
	private static void ReworkClip(string _path, ClipCurves _reference, bool _isSprint)
	{
		ClipCurves clip = LoadClip(_path);
		if (clip == null)
		{
			Debug.LogError($"[RunSprintClipRework] Missing clip: {_path}");
			return;
		}

		float duration = clip.Duration;
		var pending = new Dictionary<string, AnimationCurve>();

		// 1. Carry pose constants (arms, forearms, hands, fingers, clavicles, right-hand IK targets).
		var constantNames = new List<string>(c_ArmHoldCurves);
		constantNames.AddRange(c_RightHandIkCurves);
		foreach (string name in clip.Curves.Keys)
		{
			if (IsFingerCurve(name))
				constantNames.Add(name);
		}

		for (int i = 0; i < constantNames.Count; i++)
		{
			string name = constantNames[i];
			if (!clip.Curves.ContainsKey(name))
				continue;
			if (!_reference.Curves.TryGetValue(name, out AnimationCurve referenceCurve))
			{
				Debug.LogWarning($"[RunSprintClipRework] {clip.Clip.name}: reference curve missing for '{name}'");
				continue;
			}

			pending[name] = BuildConstantCurve(duration, referenceCurve.Evaluate(0f));
		}

		// 2. Torso / head / root transforms on top of the existing key values.
		var values = new Dictionary<string, float[]>();
		foreach (KeyValuePair<string, AnimationCurve> pair in clip.Curves)
		{
			if (pending.ContainsKey(pair.Key) || IsSkipped(pair.Key))
				continue;
			values[pair.Key] = ExtractValues(pair.Value);
		}

		CenterAndScaleSum(values, c_TorsoLateralCurves, c_TorsoLateralTarget);
		CenterAndScaleSum(values, c_TorsoTwistCurves, c_TorsoTwistTarget);

		if (_isSprint)
		{
			CenterAndScaleSingle(values, c_TorsoLateralScaleCurves, c_SpineLateralTargetSprint);
		}

		for (int i = 0; i < c_HeadNeckTurnCurves.Length; i++)
		{
			CenterAndScaleSingle(values, new[] { c_HeadNeckTurnCurves[i] }, c_HeadNeckTurnRangeTarget);
		}

		if (values.TryGetValue("RootT.x", out float[] rootX))
		{
			for (int i = 0; i < rootX.Length; i++)
				rootX[i] = 0f;
		}

		// 3. Rebuild every reworked curve: cyclic closure + periodic C1 tangents.
		foreach (KeyValuePair<string, AnimationCurve> pair in clip.Curves)
		{
			string name = pair.Key;
			if (IsSkipped(name))
				continue;

			if (pending.TryGetValue(name, out AnimationCurve constant))
				continue;

			Keyframe[] keys = pair.Value.keys;
			if (keys.Length < 2)
				continue;

			if (values.TryGetValue(name, out float[] curveValues))
			{
				for (int i = 0; i < keys.Length; i++)
					keys[i].value = curveValues[i];
			}

			// Close the loop on the duplicated last key.
			keys[keys.Length - 1].value = keys[0].value;
			pending[name] = BuildPeriodicCurve(keys, duration);
		}

		// 4. Apply to the clip.
		var touched = new List<string>();
		foreach (KeyValuePair<string, AnimationCurve> pair in pending)
		{
			if (!clip.Bindings.TryGetValue(pair.Key, out EditorCurveBinding binding))
				continue;
			AnimationUtility.SetEditorCurve(clip.Clip, binding, pair.Value);
			touched.Add(pair.Key);
		}

		EditorUtility.SetDirty(clip.Clip);
		Debug.Log($"[RunSprintClipRework] {clip.Clip.name}: reworked {touched.Count} curves (duration={duration:F4}s)");
		LogMetrics(clip.Clip.name, pending, clip.Curves, duration);
	}

	private static void LogMetrics(
		string _clipName,
		Dictionary<string, AnimationCurve> _pending,
		Dictionary<string, AnimationCurve> _original,
		float _duration)
	{
		var merged = new Dictionary<string, AnimationCurve>(_original);
		foreach (KeyValuePair<string, AnimationCurve> pair in _pending)
			merged[pair.Key] = pair.Value;

		float lateralMax = 0f;
		float lateralMean = 0f;
		float twistMax = 0f;
		const int steps = 120;
		for (int i = 0; i <= steps; i++)
		{
			float t = _duration * i / steps;
			float lateral = 0f;
			for (int c = 0; c < c_TorsoLateralCurves.Length; c++)
				lateral += Evaluate(merged, c_TorsoLateralCurves[c], t);
			lateralMax = Mathf.Max(lateralMax, Mathf.Abs(lateral));
			lateralMean += lateral;

			float twist = 0f;
			for (int c = 0; c < c_TorsoTwistCurves.Length; c++)
				twist += Evaluate(merged, c_TorsoTwistCurves[c], t);
			twistMax = Mathf.Max(twistMax, Mathf.Abs(twist));
		}

		lateralMean = Mathf.Abs(lateralMean / (steps + 1));
		float headRange = Range(merged, "Head Turn Left-Right", _duration, steps);
		float neckRange = Range(merged, "Neck Turn Left-Right", _duration, steps);
		Debug.Log(
			$"[RunSprintClipRework] {_clipName} metrics: lateralMax={lateralMax:F3} lateralMean={lateralMean:F3} " +
			$"twistMax={twistMax:F3} headTurnRange={headRange:F3} neckTurnRange={neckRange:F3}");
	}

	private static ClipCurves LoadClip(string _path)
	{
		AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(_path);
		if (clip == null)
			return null;

		var result = new ClipCurves
		{
			Clip = clip,
			Path = _path,
			Duration = clip.length,
		};

		EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(clip);
		for (int i = 0; i < bindings.Length; i++)
		{
			EditorCurveBinding binding = bindings[i];
			if (!string.IsNullOrEmpty(binding.path) || string.IsNullOrEmpty(binding.propertyName))
				continue;
			AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, binding);
			if (curve == null)
				continue;
			result.Bindings[binding.propertyName] = binding;
			result.Curves[binding.propertyName] = curve;
		}

		return result;
	}

	private static float[] ExtractValues(AnimationCurve _curve)
	{
		Keyframe[] keys = _curve.keys;
		var values = new float[keys.Length];
		for (int i = 0; i < keys.Length; i++)
			values[i] = keys[i].value;
		return values;
	}

	private static void CenterAndScaleSum(Dictionary<string, float[]> _values, string[] _names, float _targetMaxAbs)
	{
		var curves = new float[_names.Length][];
		for (int c = 0; c < _names.Length; c++)
		{
			if (!_values.TryGetValue(_names[c], out curves[c]))
				return;
		}

		int count = curves[0].Length;
		for (int c = 1; c < curves.Length; c++)
		{
			if (curves[c].Length != count)
				return;
		}

		int unique = Mathf.Max(1, count - 1);
		float meanSum = 0f;
		for (int i = 0; i < unique; i++)
		{
			for (int c = 0; c < curves.Length; c++)
				meanSum += curves[c][i];
		}

		meanSum /= unique;

		var sum = new float[count];
		float maxAbs = 0f;
		for (int i = 0; i < count; i++)
		{
			float s = 0f;
			for (int c = 0; c < curves.Length; c++)
				s += curves[c][i] - meanSum / curves.Length;
			sum[i] = s;
			maxAbs = Mathf.Max(maxAbs, Mathf.Abs(s));
		}

		float scale = maxAbs > _targetMaxAbs && maxAbs > 1e-6f ? _targetMaxAbs / maxAbs : 1f;
		float offset = meanSum / curves.Length;
		for (int c = 0; c < curves.Length; c++)
		{
			float[] values = curves[c];
			for (int i = 0; i < count; i++)
				values[i] = (values[i] - offset) * scale;
		}
	}

	private static void CenterAndScaleSingle(Dictionary<string, float[]> _values, string[] _names, float _targetMaxAbs)
	{
		for (int c = 0; c < _names.Length; c++)
		{
			if (!_values.TryGetValue(_names[c], out float[] values))
				return;

			int unique = Mathf.Max(1, values.Length - 1);
			float mean = 0f;
			for (int i = 0; i < unique; i++)
				mean += values[i];
			mean /= unique;

			float maxAbs = 0f;
			float max = float.MinValue;
			float min = float.MaxValue;
			for (int i = 0; i < values.Length; i++)
			{
				float centred = values[i] - mean;
				maxAbs = Mathf.Max(maxAbs, Mathf.Abs(centred));
				max = Mathf.Max(max, centred);
				min = Mathf.Min(min, centred);
			}

			float range = max - min;
			bool useAbsTarget = IsCenteredZeroCurve(_names[c]);
			float scale = 1f;
			if (useAbsTarget)
			{
				if (maxAbs > _targetMaxAbs && maxAbs > 1e-6f)
					scale = _targetMaxAbs / maxAbs;
			}
			else if (range > _targetMaxAbs && range > 1e-6f)
			{
				scale = _targetMaxAbs / range;
			}

			for (int i = 0; i < values.Length; i++)
				values[i] = (values[i] - mean) * scale;
		}
	}

	private static bool IsCenteredZeroCurve(string _name)
	{
		return _name == "Spine Left-Right";
	}

	private static AnimationCurve BuildConstantCurve(float _duration, float _value)
	{
		var keys = new[]
		{
			new Keyframe(0f, _value, 0f, 0f),
			new Keyframe(_duration, _value, 0f, 0f),
		};
		return new AnimationCurve(keys);
	}

	private static AnimationCurve BuildPeriodicCurve(Keyframe[] _keys, float _duration)
	{
		int count = _keys.Length;
		int unique = count - 1;

		// Fresh Keyframes without inherited tangent modes: explicit in/out tangents stay as authored.
		if (unique <= 1)
		{
			return new AnimationCurve(
				new Keyframe(0f, _keys[0].value, 0f, 0f),
				new Keyframe(_duration, _keys[0].value, 0f, 0f));
		}

		float[] slopes = new float[unique];
		for (int j = 0; j < unique; j++)
		{
			int prev = (j - 1 + unique) % unique;
			int next = (j + 1) % unique;

			double tCurrent = _keys[j].time;
			double tPrev = _keys[prev].time;
			double tNext = _keys[next].time;
			double dtPrev = j == 0 ? tCurrent - tPrev + _duration : tCurrent - tPrev;
			double dtNext = j == unique - 1 ? tNext + _duration - tCurrent : tNext - tCurrent;
			if (dtPrev + dtNext <= 1e-9)
				continue;

			slopes[j] = (float)((_keys[next].value - _keys[prev].value) / (dtPrev + dtNext));
		}

		var rebuilt = new Keyframe[count];
		for (int j = 0; j < unique; j++)
			rebuilt[j] = new Keyframe(_keys[j].time, _keys[j].value, slopes[j], slopes[j]);

		rebuilt[count - 1] = new Keyframe(_keys[count - 1].time, _keys[0].value, slopes[0], slopes[0]);
		return new AnimationCurve(rebuilt);
	}

	private static bool IsFingerCurve(string _name)
	{
		return _name.StartsWith("RightHand.") || _name.StartsWith("LeftHand.");
	}

	private static bool IsSkipped(string _name)
	{
		for (int i = 0; i < c_SkipReworkCurves.Length; i++)
		{
			if (_name == c_SkipReworkCurves[i])
				return true;
		}

		return false;
	}

	private static float Evaluate(Dictionary<string, AnimationCurve> _curves, string _name, float _time)
	{
		return _curves.TryGetValue(_name, out AnimationCurve curve) ? curve.Evaluate(_time) : 0f;
	}

	private static float Range(Dictionary<string, AnimationCurve> _curves, string _name, float _duration, int _steps)
	{
		if (!_curves.TryGetValue(_name, out AnimationCurve curve))
			return 0f;

		float min = float.MaxValue;
		float max = float.MinValue;
		for (int i = 0; i <= _steps; i++)
		{
			float value = curve.Evaluate(_duration * i / _steps);
			min = Mathf.Min(min, value);
			max = Mathf.Max(max, value);
		}

		return max - min;
	}
	#endregion
}
#endif
