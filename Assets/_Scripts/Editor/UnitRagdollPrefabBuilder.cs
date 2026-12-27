#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Создаёт боевые ragdoll-коллайдеры на костях юнита с прежними логическими зонами тела.
/// </summary>
public static class UnitRagdollPrefabBuilder
{
	private enum ColliderKind
	{
		None,
		Box,
		Capsule,
		Sphere
	}

	private sealed class BoneSpec
	{
		public string Bone;
		public BodyPartType BodyPart;
		public bool IncludeInVision;
		public float Mass;
		public ColliderKind Collider;
		public float Radius;
		public float Height;
		public int Direction;
		public Vector3 Size;
		public Vector3 Center;
		public string ConnectedBone;
		public Vector3 TwistAxis;
		public Vector3 SwingAxis;
		public float LowTwist;
		public float HighTwist;
		public float Swing1;
		public float Swing2;
		public bool UseExplicitInertia;
		public Vector3 CenterOfMass;
		public Vector3 InertiaTensor;
	}

	private const string c_UnitPrefabPath = "Assets/Prefabs/Characters/Unit.prefab";
	private const int c_UnitLayer = 7;

	private static readonly BoneSpec[] s_Bones =
	{
		new BoneSpec
		{
			Bone = "Hips", BodyPart = BodyPartType.Abdomen, IncludeInVision = true, Mass = 3.125f,
			Collider = ColliderKind.Box, Size = new Vector3(0.14509046f, 0.27836922f, 0.38197827f),
			Center = new Vector3(-0.03138745f, 0.0010077655f, 0.00000011920929f)
		},
		new BoneSpec
		{
			Bone = "Spine_01", BodyPart = BodyPartType.Abdomen, IncludeInVision = true, Mass = 3.125f,
			Collider = ColliderKind.Box, Size = new Vector3(0.40920776f, 0.2783776f, 0.38197827f),
			Center = new Vector3(-0.20460391f, 0.025450096f, -0.00000010430813f),
			ConnectedBone = "Hips", TwistAxis = new Vector3(0f, 0f, 1f), SwingAxis = new Vector3(0f, -1f, 0f),
			LowTwist = -20f, HighTwist = 20f, Swing1 = 10f, Swing2 = 0f,
		},
		new BoneSpec
		{
			Bone = "Spine_02", BodyPart = BodyPartType.Chest, IncludeInVision = true, Mass = 2.5f,
			Collider = ColliderKind.Box, Size = new Vector3(0.40920776f, 0.2783776f, 0.38197827f),
			Center = new Vector3(-0.20460391f, 0.025450096f, -0.00000010430813f),
			ConnectedBone = "Spine_01", TwistAxis = new Vector3(0f, 0f, 1f), SwingAxis = new Vector3(0f, -1f, 0f),
			LowTwist = -20f, HighTwist = 20f, Swing1 = 10f, Swing2 = 0f,
		},
		new BoneSpec
		{
			Bone = "Spine_03", BodyPart = BodyPartType.Chest, IncludeInVision = true, Mass = 2.0f,
			Collider = ColliderKind.None, UseExplicitInertia = true,
			CenterOfMass = new Vector3(-0.06f, 0f, 0f), InertiaTensor = new Vector3(0.0064f, 0.0086f, 0.0086f),
			ConnectedBone = "Spine_02", TwistAxis = new Vector3(0f, 0f, 1f), SwingAxis = new Vector3(0f, -1f, 0f),
			LowTwist = -20f, HighTwist = 20f, Swing1 = 10f, Swing2 = 0f,
		},
		new BoneSpec
		{
			Bone = "Neck", BodyPart = BodyPartType.Neck, IncludeInVision = true, Mass = 1.25f,
			Collider = ColliderKind.Capsule, Radius = 0.06f, Height = 0.23f, Direction = 0,
			Center = new Vector3(-0.06f, 0f, 0f),
			ConnectedBone = "Spine_03", TwistAxis = new Vector3(1f, 0f, 0f), SwingAxis = new Vector3(0f, 0f, 1f),
			LowTwist = -10f, HighTwist = 10f, Swing1 = 14f, Swing2 = 10f,
		},
		new BoneSpec
		{
			Bone = "Head", BodyPart = BodyPartType.Head, IncludeInVision = true, Mass = 1.25f,
			Collider = ColliderKind.Sphere, Radius = 0.15f, Center = new Vector3(0f, 0.105f, 0.005f),
			ConnectedBone = "Neck", TwistAxis = new Vector3(1f, 0f, 0f), SwingAxis = new Vector3(0f, 0f, 1f),
			LowTwist = -40f, HighTwist = 25f, Swing1 = 25f, Swing2 = 0f,
		},
		new BoneSpec
		{
			Bone = "Shoulder_L", BodyPart = BodyPartType.LeftArm, IncludeInVision = true, Mass = 1.25f,
			Collider = ColliderKind.Capsule, Radius = 0.084868506f, Height = 0.33947402f, Direction = 0,
			Center = new Vector3(-0.16973701f, 0f, 0f),
			ConnectedBone = "Spine_03", TwistAxis = new Vector3(0f, 1f, 0f), SwingAxis = new Vector3(0f, 0f, 1f),
			LowTwist = -70f, HighTwist = 10f, Swing1 = 50f, Swing2 = 0f,
		},
		new BoneSpec
		{
			Bone = "Shoulder_R", BodyPart = BodyPartType.RightArm, IncludeInVision = true, Mass = 1.25f,
			Collider = ColliderKind.Capsule, Radius = 0.084868714f, Height = 0.33947486f, Direction = 0,
			Center = new Vector3(0.16973743f, 0f, 0f),
			ConnectedBone = "Spine_03", TwistAxis = new Vector3(0f, 1f, 0f), SwingAxis = new Vector3(0f, 0f, 1f),
			LowTwist = -70f, HighTwist = 10f, Swing1 = 50f, Swing2 = 0f,
		},
		new BoneSpec
		{
			Bone = "Elbow_L", BodyPart = BodyPartType.LeftArm, IncludeInVision = true, Mass = 1.25f,
			Collider = ColliderKind.Capsule, Radius = 0.098117106f, Height = 0.497f, Direction = 0,
			Center = new Vector3(-0.2485f, 0f, 0f),
			ConnectedBone = "Shoulder_L", TwistAxis = new Vector3(0f, 0f, -1f), SwingAxis = new Vector3(0f, 1f, 0f),
			LowTwist = -90f, HighTwist = 0f, Swing1 = 0f, Swing2 = 0f,
		},
		new BoneSpec
		{
			Bone = "Elbow_R", BodyPart = BodyPartType.RightArm, IncludeInVision = true, Mass = 1.25f,
			Collider = ColliderKind.Capsule, Radius = 0.09811648f, Height = 0.497f, Direction = 0,
			Center = new Vector3(0.2485f, 0f, 0f),
			ConnectedBone = "Shoulder_R", TwistAxis = new Vector3(0f, 0f, -1f), SwingAxis = new Vector3(0f, 1f, 0f),
			LowTwist = -90f, HighTwist = 0f, Swing1 = 0f, Swing2 = 0f,
		},
		new BoneSpec
		{
			Bone = "Hand_L", BodyPart = BodyPartType.LeftArm, IncludeInVision = false, Mass = 1.25f,
			Collider = ColliderKind.None, UseExplicitInertia = true,
			CenterOfMass = new Vector3(-0.07f, 0f, 0f), InertiaTensor = new Vector3(0.008f, 0.012f, 0.012f),
			ConnectedBone = "Elbow_L", TwistAxis = new Vector3(1f, 0f, 0f), SwingAxis = new Vector3(0f, 0f, 1f),
			LowTwist = -15f, HighTwist = 15f, Swing1 = 20f, Swing2 = 15f,
		},
		new BoneSpec
		{
			Bone = "Hand_R", BodyPart = BodyPartType.RightArm, IncludeInVision = false, Mass = 1.25f,
			Collider = ColliderKind.None, UseExplicitInertia = true,
			CenterOfMass = new Vector3(0.07f, 0f, 0f), InertiaTensor = new Vector3(0.008f, 0.012f, 0.012f),
			ConnectedBone = "Elbow_R", TwistAxis = new Vector3(1f, 0f, 0f), SwingAxis = new Vector3(0f, 0f, 1f),
			LowTwist = -15f, HighTwist = 15f, Swing1 = 20f, Swing2 = 15f,
		},
		new BoneSpec
		{
			Bone = "UpperLeg_L", BodyPart = BodyPartType.LeftLeg, IncludeInVision = true, Mass = 1.875f,
			Collider = ColliderKind.Capsule, Radius = 0.11979278f, Height = 0.39930925f, Direction = 0,
			Center = new Vector3(0.19965462f, 0f, 0f),
			ConnectedBone = "Hips", TwistAxis = new Vector3(0f, 1f, 0f), SwingAxis = new Vector3(0f, 0f, 1f),
			LowTwist = -20f, HighTwist = 70f, Swing1 = 30f, Swing2 = 0f,
		},
		new BoneSpec
		{
			Bone = "UpperLeg_R", BodyPart = BodyPartType.RightLeg, IncludeInVision = true, Mass = 1.875f,
			Collider = ColliderKind.Capsule, Radius = 0.11979278f, Height = 0.39930925f, Direction = 0,
			Center = new Vector3(-0.19965462f, 0f, 0f),
			ConnectedBone = "Hips", TwistAxis = new Vector3(0f, 1f, 0f), SwingAxis = new Vector3(0f, 0f, -1f),
			LowTwist = -20f, HighTwist = 70f, Swing1 = 30f, Swing2 = 0f,
		},
		new BoneSpec
		{
			Bone = "LowerLeg_L", BodyPart = BodyPartType.LeftLeg, IncludeInVision = true, Mass = 1.875f,
			Collider = ColliderKind.Capsule, Radius = 0.125f, Height = 0.43154725f, Direction = 0,
			Center = new Vector3(0.21577363f, 0.05f, 0f),
			ConnectedBone = "UpperLeg_L", TwistAxis = new Vector3(0f, 0f, -1f), SwingAxis = new Vector3(0f, 1f, 0f),
			LowTwist = -80f, HighTwist = 0f, Swing1 = 0f, Swing2 = 0f,
		},
		new BoneSpec
		{
			Bone = "LowerLeg_R", BodyPart = BodyPartType.RightLeg, IncludeInVision = true, Mass = 1.875f,
			Collider = ColliderKind.Capsule, Radius = 0.125f, Height = 0.43154788f, Direction = 0,
			Center = new Vector3(-0.21577394f, -0.05f, 0f),
			ConnectedBone = "UpperLeg_R", TwistAxis = new Vector3(0f, 0f, -1f), SwingAxis = new Vector3(0f, -1f, 0f),
			LowTwist = -80f, HighTwist = 0f, Swing1 = 0f, Swing2 = 0f,
		}
	};

	[MenuItem("Polygone/Combat/Build Unit Ragdoll Hitboxes")]
	public static void BuildFromMenu()
	{
		Build();
	}

	public static void Build()
	{
		GameObject root = PrefabUtility.LoadPrefabContents(c_UnitPrefabPath);
		if (root == null)
		{
			Debug.LogError($"Missing prefab: {c_UnitPrefabPath}");
			return;
		}

		RemoveExistingHitboxRig(root);
		RemoveExistingRagdollZones(root);

		var bodies = new Dictionary<string, Rigidbody>(s_Bones.Length);
		for (int i = 0; i < s_Bones.Length; i++)
		{
			BoneSpec spec = s_Bones[i];
			Rigidbody body = CreateRagdollZone(root, spec);
			if (body != null)
				bodies[spec.Bone] = body;
		}

		for (int i = 0; i < s_Bones.Length; i++)
		{
			BoneSpec spec = s_Bones[i];
			if (string.IsNullOrEmpty(spec.ConnectedBone))
				continue;

			if (!bodies.TryGetValue(spec.Bone, out Rigidbody body))
				continue;
			if (!bodies.TryGetValue(spec.ConnectedBone, out Rigidbody connectedBody))
			{
				Debug.LogWarning($"Ragdoll joint '{spec.Bone}' skipped: connected bone '{spec.ConnectedBone}' has no Rigidbody.");
				continue;
			}

			ConfigureJoint(body.gameObject.AddComponent<CharacterJoint>(), connectedBody, spec);
		}

		Collider selectionBounds = CreateSelectionBounds(root);
		DisableLegacyColliders(root);
		WireComponentReferences(root, selectionBounds);
		EnsureCoreComponents(root);
		ConfigureRagdollController(root);

		PrefabUtility.SaveAsPrefabAsset(root, c_UnitPrefabPath);
		PrefabUtility.UnloadPrefabContents(root);
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
		Debug.Log($"Unit prefab updated: ragdoll bodies={bodies.Count}, zones={s_Bones.Length}.");
	}

	private static void RemoveExistingHitboxRig(GameObject _root)
	{
		string[] names =
		{
			"Hitbox_Head", "Hitbox_Neck", "Hitbox_Chest", "Hitbox_Abdomen",
			"Hitbox_LeftArm", "Hitbox_RightArm", "Hitbox_LeftLeg", "Hitbox_RightLeg",
			"AimProxy", "SelectionBounds"
		};

		for (int i = 0; i < names.Length; i++)
		{
			Transform existing = FindDeepChild(_root.transform, names[i]);
			if (existing != null)
				UnityEngine.Object.DestroyImmediate(existing.gameObject);
		}
	}

	private static void RemoveExistingRagdollZones(GameObject _root)
	{
		UnitBodyHitZone[] zones = _root.GetComponentsInChildren<UnitBodyHitZone>(true);
		for (int i = 0; i < zones.Length; i++)
		{
			UnitBodyHitZone zone = zones[i];
			if (zone == null)
				continue;

			GameObject go = zone.gameObject;
			UnityEngine.Object.DestroyImmediate(zone);

			CharacterJoint joint = go.GetComponent<CharacterJoint>();
			if (joint != null)
				UnityEngine.Object.DestroyImmediate(joint);

			Rigidbody body = go.GetComponent<Rigidbody>();
			if (body != null)
				UnityEngine.Object.DestroyImmediate(body);

			Collider col = go.GetComponent<Collider>();
			if (col != null && go.name != "SelectionBounds")
				UnityEngine.Object.DestroyImmediate(col);
		}
	}

	private static Rigidbody CreateRagdollZone(GameObject _root, BoneSpec _spec)
	{
		Transform bone = FindDeepChild(_root.transform, _spec.Bone);
		if (bone == null)
		{
			Debug.LogWarning($"Bone '{_spec.Bone}' not found on Unit prefab. Skipping ragdoll zone {_spec.BodyPart}.");
			return null;
		}

		bone.gameObject.layer = c_UnitLayer;

		if (_spec.Collider != ColliderKind.None)
			CreateCollider(bone.gameObject, _spec);

		Rigidbody body = bone.gameObject.AddComponent<Rigidbody>();
		body.mass = Mathf.Max(0.01f, _spec.Mass);
		body.isKinematic = true;
		body.useGravity = false;
		body.linearDamping = 0f;
		body.angularDamping = 0.05f;
		body.interpolation = RigidbodyInterpolation.None;
		body.collisionDetectionMode = CollisionDetectionMode.Discrete;
		body.maxDepenetrationVelocity = 0.8f;
		body.sleepThreshold = 0.08f;
		if (_spec.UseExplicitInertia)
		{
			body.automaticCenterOfMass = false;
			body.centerOfMass = _spec.CenterOfMass;
			body.automaticInertiaTensor = false;
			body.inertiaTensor = _spec.InertiaTensor;
			body.inertiaTensorRotation = Quaternion.identity;
		}

		UnitBodyHitZone zone = bone.gameObject.AddComponent<UnitBodyHitZone>();
		SerializedObject zoneSo = new SerializedObject(zone);
		zoneSo.FindProperty("m_BodyPart").enumValueIndex = (int)_spec.BodyPart;
		zoneSo.FindProperty("m_IncludeInVision").boolValue = _spec.IncludeInVision;
		zoneSo.ApplyModifiedPropertiesWithoutUndo();

		return body;
	}

	private static void CreateCollider(GameObject _boneObject, BoneSpec _spec)
	{
		switch (_spec.Collider)
		{
			case ColliderKind.Box:
			{
				BoxCollider box = _boneObject.AddComponent<BoxCollider>();
				box.isTrigger = false;
				box.size = _spec.Size;
				box.center = _spec.Center;
				break;
			}
			case ColliderKind.Capsule:
			{
				CapsuleCollider capsule = _boneObject.AddComponent<CapsuleCollider>();
				capsule.isTrigger = false;
				capsule.direction = _spec.Direction;
				capsule.radius = _spec.Radius;
				capsule.height = _spec.Height;
				capsule.center = _spec.Center;
				break;
			}
			case ColliderKind.Sphere:
			{
				SphereCollider sphere = _boneObject.AddComponent<SphereCollider>();
				sphere.isTrigger = false;
				sphere.radius = _spec.Radius;
				sphere.center = _spec.Center;
				break;
			}
		}
	}

	private static void ConfigureJoint(CharacterJoint _joint, Rigidbody _connectedBody, BoneSpec _spec)
	{
		_joint.connectedBody = _connectedBody;
		_joint.autoConfigureConnectedAnchor = true;
		_joint.enablePreprocessing = false;
		_joint.enableProjection = false;
		_joint.projectionDistance = 0.1f;
		_joint.projectionAngle = 180f;
		_joint.massScale = 1f;
		_joint.connectedMassScale = 1f;
		_joint.enableCollision = false;
		_joint.axis = _spec.TwistAxis;
		_joint.swingAxis = _spec.SwingAxis;
		_joint.lowTwistLimit = CreateLimit(_spec.LowTwist);
		_joint.highTwistLimit = CreateLimit(_spec.HighTwist);
		_joint.swing1Limit = CreateLimit(_spec.Swing1);
		_joint.swing2Limit = CreateLimit(_spec.Swing2);
		_joint.twistLimitSpring = default;
		_joint.swingLimitSpring = default;
	}

	private static SoftJointLimit CreateLimit(float _limit)
	{
		return new SoftJointLimit
		{
			limit = _limit,
			bounciness = 0f,
			contactDistance = 0f
		};
	}

	private static Collider CreateSelectionBounds(GameObject _root)
	{
		var boundsGo = new GameObject("SelectionBounds");
		boundsGo.layer = c_UnitLayer;
		Transform boundsTransform = boundsGo.transform;
		boundsTransform.SetParent(_root.transform, false);
		boundsTransform.localPosition = Vector3.zero;
		boundsTransform.localRotation = Quaternion.identity;
		boundsTransform.localScale = Vector3.one;

		var capsule = boundsGo.AddComponent<CapsuleCollider>();
		capsule.isTrigger = true;
		capsule.direction = 1;
		capsule.center = new Vector3(0f, 0.91f, 0f);
		capsule.radius = 0.22f;
		capsule.height = 1.82f;
		return capsule;
	}

	private static void DisableLegacyColliders(GameObject _root)
	{
		Collider rootCapsule = _root.GetComponent<CapsuleCollider>();
		if (rootCapsule != null)
			rootCapsule.enabled = false;

		Transform sphere = FindDeepChild(_root.transform, "Sphere");
		if (sphere != null)
		{
			Collider sphereCollider = sphere.GetComponent<Collider>();
			if (sphereCollider != null)
				sphereCollider.enabled = false;
		}
	}

	private static void WireComponentReferences(GameObject _root, Collider _selectionBounds)
	{
		if (_root.TryGetComponent(out UnitVision vision))
		{
			SerializedObject so = new SerializedObject(vision);
			so.FindProperty("m_BodyCollider").objectReferenceValue = null;
			so.ApplyModifiedPropertiesWithoutUndo();
		}

		if (_root.TryGetComponent(out RtsUnitMember member) && _selectionBounds != null)
		{
			SerializedObject so = new SerializedObject(member);
			so.FindProperty("m_SelectionCollider").objectReferenceValue = _selectionBounds;
			so.ApplyModifiedPropertiesWithoutUndo();
		}
	}

	private static void EnsureCoreComponents(GameObject _root)
	{
		EnsureComponent<InjuryResolver>(_root);
		EnsureComponent<UnitRagdollController>(_root);
		EnsureComponent<UnitConsciousness>(_root);
		EnsureComponent<UnitConsciousnessRules>(_root);
	}

	private static void ConfigureRagdollController(GameObject _root)
	{
		if (!_root.TryGetComponent(out UnitRagdollController controller))
			return;

		SerializedObject so = new SerializedObject(controller);
		SetFloat(so, "m_DefaultImpulse", 1.6f);
		SetFloat(so, "m_DefaultUpImpulse", 0f);
		SetFloat(so, "m_HitBoneImpulseMultiplier", 0.8f);
		SetFloat(so, "m_RootFollowThroughMultiplier", 0.25f);
		SetFloat(so, "m_RandomImpulseVariance", 0.2f);
		SetFloat(so, "m_RandomSideImpulse", 0.15f);
		SetBool(so, "m_IgnoreSelfCollision", true);
		SetFloat(so, "m_RagdollLinearDamping", 0.35f);
		SetFloat(so, "m_RagdollAngularDamping", 4.5f);
		SetFloat(so, "m_MaxRagdollAngularSpeed", 2.5f);
		SetFloat(so, "m_DragLinearDampingMultiplier", 2f);
		SetFloat(so, "m_DragAngularDampingMultiplier", 1.6f);
		SetFloat(so, "m_AngularDecayPerSecond", 10f);
		SetFloat(so, "m_SettleDelay", 0.7f);
		SetFloat(so, "m_SettleRequiredSeconds", 0.35f);
		SetFloat(so, "m_SleepLinearSpeed", 0.18f);
		SetFloat(so, "m_SleepAngularSpeed", 0.65f);
		SetBool(so, "m_MakeKinematicWhenSettled", true);
		SetFloat(so, "m_WeaponDropSideOffset", 0.18f);
		SetFloat(so, "m_WeaponDropDownOffset", 0.05f);
		SetFloat(so, "m_WeaponDropImpulse", 0.45f);
		SetFloat(so, "m_TransitionBlendDuration", 0.4f);
		SetFloat(so, "m_TransitionLinearDamping", 3f);
		SetFloat(so, "m_TransitionAngularDamping", 25f);
		SetFloat(so, "m_MaxAnimationVelocity", 10f);
		SetFloat(so, "m_FallTorqueMultiplier", 0.3f);
		SetFloat(so, "m_HitBodyTorqueMultiplier", 0.5f);
		SetFloat(so, "m_SoftSettleDuration", 0.6f);
		SetFloat(so, "m_SoftSettleLinearDamping", 50f);
		SetFloat(so, "m_SoftSettleAngularDamping", 200f);
		SetFloat(so, "m_MaxAutoSettleSeconds", 5f);
		SetFloat(so, "m_ForceSettleMaxLinearSpeed", 0.8f);
		SetFloat(so, "m_ForceSettleMaxAngularSpeed", 2f);
		SetFloat(so, "m_DeadToneFadeSeconds", 2f);
		SetFloat(so, "m_AliveToneRestoreSeconds", 0.25f);
		SetFloat(so, "m_LimbImpactAngularSpeed", 1.2f);
		SetFloat(so, "m_LimbImpactRandomVariance", 0.35f);
		WriteToneProfiles(so);
		SetBool(so, "m_LogImpulse", false);
		so.ApplyModifiedPropertiesWithoutUndo();
	}

	private static void WriteToneProfiles(SerializedObject _so)
	{
		SerializedProperty profiles = _so.FindProperty("m_ToneProfiles");
		if (profiles == null)
			return;

		UnitRagdollJointToneProfile[] defaults = UnitRagdollToneDefaults.CreateJointProfiles();
		profiles.arraySize = defaults.Length;
		for (int i = 0; i < defaults.Length; i++)
		{
			SerializedProperty element = profiles.GetArrayElementAtIndex(i);
			UnitRagdollJointToneProfile profile = defaults[i];
			element.FindPropertyRelative("BoneName").stringValue = profile.BoneName;
			element.FindPropertyRelative("NeutralEulerDegrees").vector3Value = profile.NeutralEulerDegrees;
			element.FindPropertyRelative("Spring").floatValue = profile.Spring;
			element.FindPropertyRelative("Damper").floatValue = profile.Damper;
			element.FindPropertyRelative("MaxTorque").floatValue = profile.MaxTorque;
			element.FindPropertyRelative("DeadbandDegrees").floatValue = profile.DeadbandDegrees;
			element.FindPropertyRelative("LowTwistSoftDegrees").floatValue = profile.LowTwistSoftDegrees;
			element.FindPropertyRelative("HighTwistSoftDegrees").floatValue = profile.HighTwistSoftDegrees;
			element.FindPropertyRelative("LimitSpring").floatValue = profile.LimitSpring;
			element.FindPropertyRelative("LimitDamper").floatValue = profile.LimitDamper;
			element.FindPropertyRelative("LimitMaxTorque").floatValue = profile.LimitMaxTorque;
		}
	}

	private static void SetFloat(SerializedObject _so, string _name, float _value)
	{
		SerializedProperty property = _so.FindProperty(_name);
		if (property != null)
			property.floatValue = _value;
	}

	private static void SetBool(SerializedObject _so, string _name, bool _value)
	{
		SerializedProperty property = _so.FindProperty(_name);
		if (property != null)
			property.boolValue = _value;
	}

	private static T EnsureComponent<T>(GameObject _root) where T : Component
	{
		if (_root.TryGetComponent(out T component))
			return component;

		return _root.AddComponent<T>();
	}

	private static Transform FindDeepChild(Transform _root, string _name)
	{
		if (_root.name == _name)
			return _root;

		for (int i = 0; i < _root.childCount; i++)
		{
			Transform found = FindDeepChild(_root.GetChild(i), _name);
			if (found != null)
				return found;
		}

		return null;
	}
}
#endif
