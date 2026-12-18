using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Contract audit for the NotReady Run/Sprint loops (Run_F, SprintFwdLoop):
/// cyclic closure, C1 continuity, torso/head/shoulder amplitudes, carry-pose arms and the loop seam pose.
/// </summary>
public sealed class RunSprintClipAuditTests
{
	private const string c_RunClipPath = "Assets/Animations/Rifle/Stand/Run_F.anim";
	private const string c_SprintClipPath = "Assets/Animations/Rifle/Stand/SprintFwdLoop.anim";
	private const string c_WalkReferencePath = "Assets/Animations/Rifle/Stand/Walk_F_Loop.anim";
	private const string c_UnitPrefabPath = "Assets/Prefabs/Characters/Unit.prefab";

	private const float c_LoopValueTolerance = 1e-4f;
	private const float c_RootXTolerance = 1e-3f;
	private const float c_RootXAmplitudeMax = 0.05f;
	private const float c_SlopeKinkMaxPerSecond = 2f;
	private const float c_TorsoLateralSumMax = 0.25f;
	private const float c_TorsoLateralMeanMax = 0.05f;
	private const float c_TorsoTwistSumMax = 0.5f;
	private const float c_SpineLateralMaxSprint = 0.10f;
	private const float c_HeadTurnRangeMax = 0.15f;
	private const float c_NeckTurnRangeMax = 0.15f;
	private const float c_ShoulderRangeMax = 0.5f;
	private const float c_CarryConstantRangeMax = 0.02f;
	private const float c_CarryMatchWalkTolerance = 0.02f;
	private const float c_HandIkRangeMax = 0.02f;
	private const float c_HandIkMatchWalkTolerance = 0.05f;
	private const int c_SampleSteps = 120;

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

	private static readonly string[] c_SeamBoneNames =
	{
		"Hand_R",
		"Hand_L",
		"Head",
		"Spine_03",
	};

	private const float c_SeamStepRatioMax = 1.5f;

	private struct ClipAudit
	{
		public string Label;
		public AnimationClip Clip;
		public Dictionary<string, AnimationCurve> Curves;
		public float Duration;
	}

	[Test]
	public void AllCurvesExceptRootForward_AreCyclic()
	{
		var failures = new List<string>();
		ClipAudit[] clips = LoadAuditedClips();
		for (int c = 0; c < clips.Length; c++)
		{
			ClipAudit clip = clips[c];
			foreach (KeyValuePair<string, AnimationCurve> pair in clip.Curves)
			{
				string name = pair.Key;
				AnimationCurve curve = pair.Value;
				Keyframe[] keys = curve.keys;
				if (keys.Length < 2)
					continue;

				if (name == "RootT.z")
					continue;

				float first = keys[0].value;
				float last = keys[keys.Length - 1].value;
				float jump = Mathf.Abs(last - first);

				if (name == "RootT.x")
				{
					if (jump > c_RootXTolerance)
					{
						failures.Add($"{clip.Label} {name}: seam jump {jump:F4} > {c_RootXTolerance:F4} (first={first:F4}, last={last:F4})");
					}

					float amplitude = MaxAbs(curve, clip.Duration, c_SampleSteps);
					if (amplitude > c_RootXAmplitudeMax)
					{
						failures.Add($"{clip.Label} {name}: amplitude {amplitude:F3} > {c_RootXAmplitudeMax:F3}");
					}

					continue;
				}

				if (jump > c_LoopValueTolerance)
				{
					failures.Add($"{clip.Label} {name}: seam value jump {jump:F4} > {c_LoopValueTolerance:F4} (first={first:F4}, last={last:F4})");
				}
			}
		}

		Assert.That(failures, Is.Empty, "Non-cyclic curves:\n" + string.Join("\n", failures));
	}

	[Test]
	public void CyclicCurves_HaveNoTangentKinksOrSeamBreaks()
	{
		var failures = new List<string>();
		ClipAudit[] clips = LoadAuditedClips();
		for (int c = 0; c < clips.Length; c++)
		{
			ClipAudit clip = clips[c];
			foreach (KeyValuePair<string, AnimationCurve> pair in clip.Curves)
			{
				string name = pair.Key;
				if (name == "RootT.z")
					continue;

				Keyframe[] keys = pair.Value.keys;
				if (keys.Length < 2)
					continue;

				for (int i = 0; i < keys.Length; i++)
				{
					float kink = Mathf.Abs(keys[i].outTangent - keys[i].inTangent);
					if (kink > c_SlopeKinkMaxPerSecond)
					{
						failures.Add(
							$"{clip.Label} {name}: key {i} t={keys[i].time:F3} slope kink {kink:F2}/s > {c_SlopeKinkMaxPerSecond:F1}/s");
					}
				}

				float seam = Mathf.Abs(keys[keys.Length - 1].outTangent - keys[0].inTangent);
				if (seam > c_SlopeKinkMaxPerSecond)
				{
					failures.Add(
						$"{clip.Label} {name}: loop seam slope jump {seam:F2}/s > {c_SlopeKinkMaxPerSecond:F1}/s");
				}
			}
		}

		Assert.That(failures, Is.Empty, "Tangent kinks / seam breaks:\n" + string.Join("\n", failures));
	}

	[Test]
	public void TorsoHeadAndShoulders_StayWithinAmplitudeThresholds()
	{
		var failures = new List<string>();
		ClipAudit[] clips = LoadAuditedClips();
		for (int c = 0; c < clips.Length; c++)
		{
			ClipAudit clip = clips[c];

			float lateralMax = 0f;
			float lateralMean = 0f;
			float twistMax = 0f;
			for (int s = 0; s <= c_SampleSteps; s++)
			{
				float t = clip.Duration * s / c_SampleSteps;
				float lateral = SumCurves(clip.Curves, c_TorsoLateralCurves, t);
				float twist = SumCurves(clip.Curves, c_TorsoTwistCurves, t);
				lateralMax = Mathf.Max(lateralMax, Mathf.Abs(lateral));
				lateralMean += lateral;
				twistMax = Mathf.Max(twistMax, Mathf.Abs(twist));
			}

			lateralMean = Mathf.Abs(lateralMean / (c_SampleSteps + 1));
			if (lateralMax > c_TorsoLateralSumMax)
			{
				failures.Add($"{clip.Label} torso lateral sum max {lateralMax:F3} > {c_TorsoLateralSumMax:F3}");
			}

			if (lateralMean > c_TorsoLateralMeanMax)
			{
				failures.Add($"{clip.Label} torso lateral sum mean {lateralMean:F3} > {c_TorsoLateralMeanMax:F3} (not symmetric)");
			}

			if (twistMax > c_TorsoTwistSumMax)
			{
				failures.Add($"{clip.Label} torso twist sum max {twistMax:F3} > {c_TorsoTwistSumMax:F3}");
			}

			if (clip.Clip.name == "SprintFwdLoop")
			{
				float spineMax = MaxAbs(GetCurve(clip.Curves, "Spine Left-Right"), clip.Duration, c_SampleSteps);
				if (spineMax > c_SpineLateralMaxSprint)
				{
					failures.Add($"{clip.Label} Spine Left-Right max {spineMax:F3} > {c_SpineLateralMaxSprint:F3}");
				}
			}

			float headRange = Range(GetCurve(clip.Curves, "Head Turn Left-Right"), clip.Duration, c_SampleSteps);
			if (headRange > c_HeadTurnRangeMax)
			{
				failures.Add($"{clip.Label} Head Turn range {headRange:F3} > {c_HeadTurnRangeMax:F3}");
			}

			float neckRange = Range(GetCurve(clip.Curves, "Neck Turn Left-Right"), clip.Duration, c_SampleSteps);
			if (neckRange > c_NeckTurnRangeMax)
			{
				failures.Add($"{clip.Label} Neck Turn range {neckRange:F3} > {c_NeckTurnRangeMax:F3}");
			}

			CheckShoulderRange(failures, clip, "Left Shoulder Front-Back");
			CheckShoulderRange(failures, clip, "Left Shoulder Down-Up");
			CheckShoulderRange(failures, clip, "Right Shoulder Front-Back");
			CheckShoulderRange(failures, clip, "Right Shoulder Down-Up");
		}

		Assert.That(failures, Is.Empty, "Amplitude threshold violations:\n" + string.Join("\n", failures));
	}

	[Test]
	public void ArmsHoldCarryPose_AreConstantAndMatchWalkReference()
	{
		var failures = new List<string>();
		ClipAudit walk = LoadClip("Walk", c_WalkReferencePath);
		ClipAudit[] clips = LoadAuditedClips();
		for (int c = 0; c < clips.Length; c++)
		{
			ClipAudit clip = clips[c];

			for (int i = 0; i < c_ArmHoldCurves.Length; i++)
			{
				CheckConstantMatches(failures, clip, walk, c_ArmHoldCurves[i], c_CarryMatchWalkTolerance);
			}

			foreach (KeyValuePair<string, AnimationCurve> pair in clip.Curves)
			{
				if (!IsFingerCurve(pair.Key))
					continue;
				CheckConstantMatches(failures, clip, walk, pair.Key, c_CarryMatchWalkTolerance);
			}

			for (int i = 0; i < c_RightHandIkCurves.Length; i++)
			{
				string name = c_RightHandIkCurves[i];
				AnimationCurve curve = GetCurve(clip.Curves, name);
				float curveRange = Range(curve, clip.Duration, c_SampleSteps);
				if (curveRange > c_HandIkRangeMax)
				{
					failures.Add($"{clip.Label} {name}: range {curveRange:F3} > {c_HandIkRangeMax:F3}");
				}

				if (!walk.Curves.TryGetValue(name, out AnimationCurve walkCurve))
					continue;

				float delta = Mathf.Abs(curve.Evaluate(0f) - Mean(walkCurve, walk.Duration, c_SampleSteps));
				if (delta > c_HandIkMatchWalkTolerance)
				{
					failures.Add(
						$"{clip.Label} {name}: value {curve.Evaluate(0f):F3} differs from Walk mean {Mean(walkCurve, walk.Duration, c_SampleSteps):F3} by {delta:F3}");
				}
			}
		}

		Assert.That(failures, Is.Empty, "Arm carry pose violations:\n" + string.Join("\n", failures));
	}

	[Test]
	public void LoopSeam_SampledBonePoses_DoNotJump()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(c_UnitPrefabPath);
		Assert.That(prefab, Is.Not.Null, "Missing " + c_UnitPrefabPath);

		GameObject instance = Object.Instantiate(prefab);
		instance.name = "RunSprintSeamAuditUnit";
		try
		{
			Animator animator = instance.GetComponentInChildren<Animator>(true);
			Assert.That(animator, Is.Not.Null, "Unit prefab has no Animator");
			animator.Rebind();

			Transform hips = FindChildRecursive(instance.transform, "Hips");
			Assert.That(hips, Is.Not.Null, "Unit prefab has no Hips bone");

			Transform[] bones = new Transform[c_SeamBoneNames.Length];
			for (int i = 0; i < c_SeamBoneNames.Length; i++)
			{
				bones[i] = FindChildRecursive(instance.transform, c_SeamBoneNames[i]);
				Assert.That(bones[i], Is.Not.Null, "Unit prefab has no bone " + c_SeamBoneNames[i]);
			}

			var failures = new List<string>();
			ClipAudit[] clips = LoadAuditedClips();
			for (int c = 0; c < clips.Length; c++)
			{
				ClipAudit clip = clips[c];
				int samples = Mathf.Max(24, Mathf.RoundToInt(clip.Duration * 60f));
				float dt = clip.Duration / samples;

				// Measure relative to Hips: root forward advance (RootT.z) is root motion and is not applied in game.
				var positions = new Vector3[samples, bones.Length];
				var rotations = new Quaternion[samples, bones.Length];
				var hipsRotations = new Quaternion[samples];
				Quaternion hipsToInstance = Quaternion.Inverse(instance.transform.rotation);
				for (int s = 0; s < samples; s++)
				{
					float time = s * dt;
					clip.Clip.SampleAnimation(instance, time);
					Quaternion inverseHips = Quaternion.Inverse(hips.rotation);
					hipsRotations[s] = hipsToInstance * hips.rotation;
					for (int b = 0; b < bones.Length; b++)
					{
						positions[s, b] = hips.InverseTransformPoint(bones[b].position);
						rotations[s, b] = inverseHips * bones[b].rotation;
					}
				}

				float hipsSeamDeg = Quaternion.Angle(hipsRotations[samples - 1], hipsRotations[0]);
				float hipsMaxDeg = 0f;
				for (int s = 1; s < samples; s++)
					hipsMaxDeg = Mathf.Max(hipsMaxDeg, Quaternion.Angle(hipsRotations[s - 1], hipsRotations[s]));
				float hipsLimitDeg = hipsMaxDeg * c_SeamStepRatioMax;
				if (hipsSeamDeg > hipsLimitDeg)
				{
					failures.Add(
						$"{clip.Label} Hips: seam rotation jump {hipsSeamDeg:F2}deg > {hipsLimitDeg:F2}deg (max interior step {hipsMaxDeg:F2}deg, limit x{c_SeamStepRatioMax:F1})");
				}

				for (int b = 0; b < bones.Length; b++)
				{
					float maxStepPos = 0f;
					float maxStepDeg = 0f;
					for (int s = 1; s < samples; s++)
					{
						maxStepPos = Mathf.Max(maxStepPos, Vector3.Distance(positions[s - 1, b], positions[s, b]));
						maxStepDeg = Mathf.Max(maxStepDeg, Quaternion.Angle(rotations[s - 1, b], rotations[s, b]));
					}

					float seamPos = Vector3.Distance(positions[samples - 1, b], positions[0, b]);
					float seamDeg = Quaternion.Angle(rotations[samples - 1, b], rotations[0, b]);
					float posLimit = maxStepPos * c_SeamStepRatioMax;
					float degLimit = maxStepDeg * c_SeamStepRatioMax;
					if (seamPos > posLimit)
					{
						failures.Add(
							$"{clip.Label} {c_SeamBoneNames[b]}: seam position jump {seamPos:F4}m > {posLimit:F4}m (max interior step {maxStepPos:F4}m, limit x{c_SeamStepRatioMax:F1})");
					}

					if (seamDeg > degLimit)
					{
						failures.Add(
							$"{clip.Label} {c_SeamBoneNames[b]}: seam rotation jump {seamDeg:F2}deg > {degLimit:F2}deg (max interior step {maxStepDeg:F2}deg, limit x{c_SeamStepRatioMax:F1})");
					}
				}
			}

			Assert.That(failures, Is.Empty, "Loop seam pose jumps:\n" + string.Join("\n", failures));
		}
		finally
		{
			Object.DestroyImmediate(instance);
		}
	}

	private static ClipAudit[] LoadAuditedClips()
	{
		return new[]
		{
			LoadClip("Run_F", c_RunClipPath),
			LoadClip("SprintFwdLoop", c_SprintClipPath),
		};
	}

	private static ClipAudit LoadClip(string _label, string _path)
	{
		AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(_path);
		Assert.That(clip, Is.Not.Null, $"Missing clip {_path}");

		var curves = new Dictionary<string, AnimationCurve>();
		EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(clip);
		for (int i = 0; i < bindings.Length; i++)
		{
			EditorCurveBinding binding = bindings[i];
			if (!string.IsNullOrEmpty(binding.path))
				continue;

			AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, binding);
			if (curve != null && !string.IsNullOrEmpty(binding.propertyName))
				curves[binding.propertyName] = curve;
		}

		Assert.That(curves.Count, Is.GreaterThanOrEqualTo(100),
			$"{_path}: expected humanoid muscle curves, found {curves.Count}");

		return new ClipAudit
		{
			Label = _label,
			Clip = clip,
			Curves = curves,
			Duration = clip.length,
		};
	}

	private static void CheckShoulderRange(List<string> _failures, ClipAudit _clip, string _curveName)
	{
		float range = Range(GetCurve(_clip.Curves, _curveName), _clip.Duration, c_SampleSteps);
		if (range > c_ShoulderRangeMax)
		{
			_failures.Add($"{_clip.Label} {_curveName}: range {range:F3} > {c_ShoulderRangeMax:F3}");
		}
	}

	private static void CheckConstantMatches(
		List<string> _failures,
		ClipAudit _clip,
		ClipAudit _reference,
		string _curveName,
		float _tolerance)
	{
		if (!_clip.Curves.TryGetValue(_curveName, out AnimationCurve curve))
		{
			_failures.Add($"{_clip.Label} {_curveName}: curve missing");
			return;
		}

		float curveRange = Range(curve, _clip.Duration, c_SampleSteps);
		if (curveRange > c_CarryConstantRangeMax)
		{
			_failures.Add($"{_clip.Label} {_curveName}: range {curveRange:F3} > {c_CarryConstantRangeMax:F3} (must be constant hold)");
		}

		if (!_reference.Curves.TryGetValue(_curveName, out AnimationCurve referenceCurve))
			return;

		float referenceValue = referenceCurve.Evaluate(0f);
		float value = curve.Evaluate(0f);
		float delta = Mathf.Abs(value - referenceValue);
		if (delta > _tolerance)
		{
			_failures.Add(
				$"{_clip.Label} {_curveName}: value {value:F3} differs from Walk carry {referenceValue:F3} by {delta:F3} > {_tolerance:F3}");
		}
	}

	private static bool IsFingerCurve(string _name)
	{
		return _name.StartsWith("RightHand.") || _name.StartsWith("LeftHand.");
	}

	private static AnimationCurve GetCurve(Dictionary<string, AnimationCurve> _curves, string _name)
	{
		Assert.That(_curves.TryGetValue(_name, out AnimationCurve curve), Is.True, "Missing curve " + _name);
		return curve;
	}

	private static float SumCurves(Dictionary<string, AnimationCurve> _curves, string[] _names, float _time)
	{
		float sum = 0f;
		for (int i = 0; i < _names.Length; i++)
			sum += GetCurve(_curves, _names[i]).Evaluate(_time);
		return sum;
	}

	private static float MaxAbs(AnimationCurve _curve, float _duration, int _steps)
	{
		float max = 0f;
		for (int i = 0; i <= _steps; i++)
		{
			float t = _duration * i / _steps;
			max = Mathf.Max(max, Mathf.Abs(_curve.Evaluate(t)));
		}

		return max;
	}

	private static float Range(AnimationCurve _curve, float _duration, int _steps)
	{
		float min = float.MaxValue;
		float max = float.MinValue;
		for (int i = 0; i <= _steps; i++)
		{
			float value = _curve.Evaluate(_duration * i / _steps);
			min = Mathf.Min(min, value);
			max = Mathf.Max(max, value);
		}

		return max - min;
	}

	private static float Mean(AnimationCurve _curve, float _duration, int _steps)
	{
		float sum = 0f;
		for (int i = 0; i <= _steps; i++)
			sum += _curve.Evaluate(_duration * i / _steps);
		return sum / (_steps + 1);
	}

	private static Transform FindChildRecursive(Transform _root, string _name)
	{
		if (_root == null)
			return null;
		if (_root.name == _name)
			return _root;
		for (int i = 0; i < _root.childCount; i++)
		{
			Transform found = FindChildRecursive(_root.GetChild(i), _name);
			if (found != null)
				return found;
		}

		return null;
	}
}
