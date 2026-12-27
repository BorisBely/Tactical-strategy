using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class UnitRagdollPrefabContractTests
{
	private const string c_UnitPrefabPath = "Assets/Prefabs/Characters/Unit.prefab";

	private static readonly string[] s_ExpectedBones =
	{
		"Hips", "Spine_01", "Spine_02", "Spine_03", "Neck", "Head",
		"Shoulder_L", "Shoulder_R", "Elbow_L", "Elbow_R", "Hand_L", "Hand_R",
		"UpperLeg_L", "UpperLeg_R", "LowerLeg_L", "LowerLeg_R"
	};

	private static readonly string[] s_ExpectedConnectedBones =
	{
		null, "Hips", "Spine_01", "Spine_02", "Spine_03", "Neck",
		"Spine_03", "Spine_03", "Shoulder_L", "Shoulder_R", "Elbow_L", "Elbow_R",
		"Hips", "Hips", "UpperLeg_L", "UpperLeg_R"
	};

	private static readonly string[] s_ColliderBones =
	{
		"Hips", "Spine_01", "Spine_02", "Neck", "Head",
		"Shoulder_L", "Shoulder_R", "Elbow_L", "Elbow_R",
		"LowerLeg_L", "LowerLeg_R", "UpperLeg_L", "UpperLeg_R"
	};

	[Test]
	public void PrefabRig_HasCompleteBodiesJointsZonesAndColliderComposition()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(c_UnitPrefabPath);
		Assert.That(prefab, Is.Not.Null, "Unit.prefab is missing");

		UnitBodyHitZone[] zones = prefab.GetComponentsInChildren<UnitBodyHitZone>(true);
		Rigidbody[] bodies = prefab.GetComponentsInChildren<Rigidbody>(true);
		CharacterJoint[] joints = prefab.GetComponentsInChildren<CharacterJoint>(true);

		Assert.That(zones.Length, Is.EqualTo(16), "hit zone count changed");
		Assert.That(bodies.Length, Is.EqualTo(16), "rigidbody count must cover all 16 zones");
		Assert.That(joints.Length, Is.EqualTo(15), "joint count must cover all zones except Hips");

		var byBone = new Dictionary<string, Transform>(StringComparer.Ordinal);
		for (int i = 0; i < s_ExpectedBones.Length; i++)
		{
			Transform bone = FindDeepChild(prefab.transform, s_ExpectedBones[i]);
			Assert.That(bone, Is.Not.Null, $"missing bone {s_ExpectedBones[i]}");
			byBone[s_ExpectedBones[i]] = bone;
		}

		for (int i = 0; i < zones.Length; i++)
		{
			UnitBodyHitZone zone = zones[i];
			Assert.That(zone, Is.Not.Null);
			Assert.That(byBone.ContainsKey(zone.gameObject.name), Is.True,
				$"unexpected hit zone bone {zone.gameObject.name}");
			Assert.That(zone.GetComponent<Rigidbody>(), Is.Not.Null,
				$"{zone.gameObject.name} has a hit zone but no Rigidbody");
		}

		for (int i = 0; i < s_ExpectedBones.Length; i++)
		{
			string boneName = s_ExpectedBones[i];
			Transform bone = byBone[boneName];
			Rigidbody body = bone.GetComponent<Rigidbody>();
			Assert.That(body, Is.Not.Null, $"{boneName} has no Rigidbody");
			Assert.That(body.mass, Is.GreaterThan(0f), $"{boneName} mass must be positive");
			Assert.That(body.interpolation, Is.EqualTo(RigidbodyInterpolation.None),
				$"{boneName} idle kinematic body must not interpolate; activation switches to Interpolate");
			Assert.That(body.collisionDetectionMode, Is.EqualTo(CollisionDetectionMode.Discrete),
				$"{boneName} idle kinematic body must use Discrete; activation switches to ContinuousSpeculative");

			string expectedConnected = s_ExpectedConnectedBones[i];
			CharacterJoint joint = bone.GetComponent<CharacterJoint>();
			if (expectedConnected == null)
			{
				Assert.That(joint, Is.Null, $"{boneName} is the root and must not have a joint");
				continue;
			}

			Assert.That(joint, Is.Not.Null, $"{boneName} has no CharacterJoint");
			Assert.That(joint.connectedBody, Is.Not.Null, $"{boneName} joint has no connected body");
			Assert.That(joint.connectedBody, Is.EqualTo(byBone[expectedConnected].GetComponent<Rigidbody>()),
				$"{boneName} joint must connect to {expectedConnected}, got {joint.connectedBody.name}");
			AssertValidJoint(boneName, joint);
		}
	}

	[Test]
	public void PrefabRig_PreservesThirteenHitCollidersWithoutNewShapes()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(c_UnitPrefabPath);
		Assert.That(prefab, Is.Not.Null, "Unit.prefab is missing");

		UnitBodyHitZone[] zones = prefab.GetComponentsInChildren<UnitBodyHitZone>(true);
		var collidersByBone = new Dictionary<string, List<Collider>>(StringComparer.Ordinal);
		int box = 0;
		int sphere = 0;
		int capsule = 0;
		for (int i = 0; i < zones.Length; i++)
		{
			GameObject boneGo = zones[i].gameObject;
			Collider[] colliders = boneGo.GetComponents<Collider>();
			var list = new List<Collider>(colliders.Length);
			list.AddRange(colliders);
			collidersByBone[boneGo.name] = list;

			for (int j = 0; j < colliders.Length; j++)
			{
				Collider collider = colliders[j];
				Assert.That(collider.isTrigger, Is.False, $"{boneGo.name} hit collider must not be trigger");
				Assert.That(collider.enabled, Is.True, $"{boneGo.name} hit collider must be enabled");
				if (collider is BoxCollider)
					box++;
				else if (collider is SphereCollider)
					sphere++;
				else if (collider is CapsuleCollider)
					capsule++;
			}
		}

		Assert.That(box, Is.EqualTo(3), "box hit colliders must stay Hips/Spine_01/Spine_02");
		Assert.That(sphere, Is.EqualTo(1), "sphere hit colliders must stay Head");
		Assert.That(capsule, Is.EqualTo(9), "capsule hit colliders must stay 9");
		Assert.That(box + sphere + capsule, Is.EqualTo(13), "hit collider count must stay 13");

		for (int i = 0; i < s_ColliderBones.Length; i++)
		{
			string boneName = s_ColliderBones[i];
			Assert.That(collidersByBone.ContainsKey(boneName) && collidersByBone[boneName].Count == 1, Is.True,
				$"{boneName} must keep exactly one hit collider");
		}

		AssertNoHitCollider(collidersByBone, "Spine_03");
		AssertNoHitCollider(collidersByBone, "Hand_L");
		AssertNoHitCollider(collidersByBone, "Hand_R");

		Collider[] allColliders = prefab.GetComponentsInChildren<Collider>(true);
		int activeNonTrigger = 0;
		for (int i = 0; i < allColliders.Length; i++)
		{
			if (allColliders[i].enabled && !allColliders[i].isTrigger)
				activeNonTrigger++;
		}
		Assert.That(activeNonTrigger, Is.EqualTo(13), "prefab must have exactly 13 active non-trigger colliders");

		BoxCollider hips = collidersByBone["Hips"][0] as BoxCollider;
		Assert.That(hips, Is.Not.Null);
		AssertVectorApproximately(hips.size, new Vector3(0.14509046f, 0.27836922f, 0.38197827f), "Hips box size");
		AssertVectorApproximately(hips.center, new Vector3(-0.03138745f, 0.0010077655f, 0.00000011920929f), "Hips box center");

		for (int i = 0; i < s_ColliderBones.Length; i++)
		{
			Collider collider = collidersByBone[s_ColliderBones[i]][0];
			Assert.That(collider.gameObject.layer, Is.EqualTo(7), $"{s_ColliderBones[i]} hit collider layer must stay 7");
		}

		BoxCollider spine01 = collidersByBone["Spine_01"][0] as BoxCollider;
		BoxCollider spine02 = collidersByBone["Spine_02"][0] as BoxCollider;
		Assert.That(spine01, Is.Not.Null);
		Assert.That(spine02, Is.Not.Null);
		AssertVectorApproximately(spine01.size, new Vector3(0.40920776f, 0.2783776f, 0.38197827f), "Spine_01 box size");
		AssertVectorApproximately(spine01.center, new Vector3(-0.20460391f, 0.025450096f, -0.00000010430813f), "Spine_01 box center");
		AssertVectorApproximately(spine02.size, spine01.size, "Spine_02 box size");
		AssertVectorApproximately(spine02.center, spine01.center, "Spine_02 box center");

		SphereCollider head = collidersByBone["Head"][0] as SphereCollider;
		Assert.That(head, Is.Not.Null);
		Assert.That(head.radius, Is.EqualTo(0.15f).Within(0.0001f), "Head sphere radius calibrated for headgear");
		AssertVectorApproximately(head.center, new Vector3(0f, 0.105f, 0.005f), "Head sphere center");

		CapsuleCollider neck = collidersByBone["Neck"][0] as CapsuleCollider;
		Assert.That(neck, Is.Not.Null);
		Assert.That(neck.radius, Is.EqualTo(0.06f).Within(0.0001f), "Neck capsule radius");
		Assert.That(neck.height, Is.EqualTo(0.23f).Within(0.0001f), "Neck capsule height");
		AssertVectorApproximately(neck.center, new Vector3(-0.06f, 0f, 0f), "Neck capsule center");

		AssertCapsule(collidersByBone, "Shoulder_L", 0.084868506f, 0.33947402f, new Vector3(-0.16973701f, 0f, 0f));
		AssertCapsule(collidersByBone, "Shoulder_R", 0.084868714f, 0.33947486f, new Vector3(0.16973743f, 0f, 0f));
		AssertCapsule(collidersByBone, "Elbow_L", 0.098117106f, 0.497f, new Vector3(-0.2485f, 0f, 0f));
		AssertCapsule(collidersByBone, "Elbow_R", 0.09811648f, 0.497f, new Vector3(0.2485f, 0f, 0f));
		AssertCapsule(collidersByBone, "UpperLeg_L", 0.11979278f, 0.39930925f, new Vector3(0.19965462f, 0f, 0f));
		AssertCapsule(collidersByBone, "UpperLeg_R", 0.11979278f, 0.39930925f, new Vector3(-0.19965462f, 0f, 0f));
		AssertCapsule(collidersByBone, "LowerLeg_L", 0.125f, 0.43154725f, new Vector3(0.21577363f, 0.05f, 0f));
		AssertCapsule(collidersByBone, "LowerLeg_R", 0.125f, 0.43154788f, new Vector3(-0.21577394f, -0.05f, 0f));

		Transform selection = FindDeepChild(prefab.transform, "SelectionBounds");
		Assert.That(selection, Is.Not.Null, "SelectionBounds is missing");
		CapsuleCollider selectionCapsule = selection.GetComponent<CapsuleCollider>();
		Assert.That(selectionCapsule, Is.Not.Null, "SelectionBounds needs CapsuleCollider");
		Assert.That(selectionCapsule.isTrigger, Is.True, "SelectionBounds capsule must stay trigger");
	}

	[Test]
	public void PrefabRig_HasPerJointSoftLimitsAndToneProfiles()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(c_UnitPrefabPath);
		Assert.That(prefab, Is.Not.Null, "Unit.prefab is missing");

		UnitRagdollController controller = prefab.GetComponentInChildren<UnitRagdollController>(true);
		Assert.That(controller, Is.Not.Null, "Unit.prefab has no UnitRagdollController");
		SerializedObject so = new SerializedObject(controller);
		SerializedProperty profiles = so.FindProperty("m_ToneProfiles");
		Assert.That(profiles, Is.Not.Null, "controller has no m_ToneProfiles");
		Assert.That(profiles.arraySize, Is.EqualTo(15), "every joint except Hips needs a tone profile");

		var profileBones = new HashSet<string>(StringComparer.Ordinal);
		for (int i = 0; i < profiles.arraySize; i++)
		{
			SerializedProperty element = profiles.GetArrayElementAtIndex(i);
			string boneName = element.FindPropertyRelative("BoneName").stringValue;
			Assert.That(string.IsNullOrEmpty(boneName), Is.False, "tone profile has empty BoneName");
			Assert.That(profileBones.Add(boneName), Is.True, $"duplicate tone profile {boneName}");
			Assert.That(boneName, Is.Not.EqualTo("Hips"), "Hips is the root and must not have a tone profile");
			bool hand = boneName == "Hand_L" || boneName == "Hand_R";
			Assert.That(element.FindPropertyRelative("Spring").floatValue, hand ? Is.GreaterThanOrEqualTo(0f) : Is.GreaterThan(0f), $"{boneName} tone spring");
			Assert.That(element.FindPropertyRelative("Damper").floatValue, hand ? Is.GreaterThanOrEqualTo(0f) : Is.GreaterThan(0f), $"{boneName} tone damper");
			Assert.That(element.FindPropertyRelative("MaxTorque").floatValue, hand ? Is.GreaterThanOrEqualTo(0f) : Is.GreaterThan(0f), $"{boneName} tone max torque");
			Assert.That(element.FindPropertyRelative("LimitSpring").floatValue, Is.GreaterThanOrEqualTo(0f), $"{boneName} limit spring");
			Assert.That(element.FindPropertyRelative("LimitDamper").floatValue, Is.GreaterThanOrEqualTo(0f), $"{boneName} limit damper");
			Assert.That(element.FindPropertyRelative("LimitMaxTorque").floatValue, Is.GreaterThanOrEqualTo(0f), $"{boneName} limit max torque");
		}

		for (int i = 1; i < s_ExpectedBones.Length; i++)
			Assert.That(profileBones.Contains(s_ExpectedBones[i]), Is.True, $"missing tone profile {s_ExpectedBones[i]}");

		SerializedProperty GetProfile(string _boneName)
		{
			for (int i = 0; i < profiles.arraySize; i++)
			{
				SerializedProperty element = profiles.GetArrayElementAtIndex(i);
				if (element.FindPropertyRelative("BoneName").stringValue == _boneName)
					return element;
			}

			Assert.Fail($"profile not found: {_boneName}");
			return null;
		}

		for (int i = 0; i < s_ExpectedBones.Length; i++)
		{
			string boneName = s_ExpectedBones[i];
			if (boneName == "Hips")
				continue;
			Transform bone = FindDeepChild(prefab.transform, boneName);
			CharacterJoint joint = bone.GetComponent<CharacterJoint>();
			Assert.That(joint, Is.Not.Null, $"{boneName} joint");
			Assert.That(joint.lowTwistLimit.contactDistance, Is.EqualTo(0f), $"{boneName} must not use contactDistance as soft zone");
			Assert.That(joint.highTwistLimit.contactDistance, Is.EqualTo(0f), $"{boneName} must not use contactDistance as soft zone");
			Assert.That(joint.swing1Limit.contactDistance, Is.EqualTo(0f), $"{boneName} must not use contactDistance as soft zone");
			Assert.That(joint.swing2Limit.contactDistance, Is.EqualTo(0f), $"{boneName} must not use contactDistance as soft zone");
			Assert.That(joint.twistLimitSpring.spring, Is.EqualTo(0f), $"{boneName} uses custom soft limits, not native twist spring");
			Assert.That(joint.swingLimitSpring.spring, Is.EqualTo(0f), $"{boneName} must not elasticize zero swing axes");
			Assert.That(joint.connectedMassScale, Is.GreaterThan(0f), $"{boneName} connectedMassScale");
		}

		SerializedProperty elbowProfile = GetProfile("Elbow_L");
		SerializedProperty elbowRProfile = GetProfile("Elbow_R");
		SerializedProperty kneeProfile = GetProfile("LowerLeg_L");
		SerializedProperty kneeRProfile = GetProfile("LowerLeg_R");
		foreach (SerializedProperty hinge in new[] { elbowProfile, elbowRProfile, kneeProfile, kneeRProfile })
		{
			Assert.That(hinge.FindPropertyRelative("LimitSpring").floatValue, Is.GreaterThan(0f), "hinge limit spring");
			Assert.That(hinge.FindPropertyRelative("LimitMaxTorque").floatValue, Is.GreaterThan(0f), "hinge limit max torque");
		}
		Assert.That(elbowProfile.FindPropertyRelative("LowTwistSoftDegrees").floatValue,
			Is.GreaterThan(elbowProfile.FindPropertyRelative("HighTwistSoftDegrees").floatValue + 5f),
			"elbow flexion soft zone must be wider than extension hard zone");
		Assert.That(kneeProfile.FindPropertyRelative("LowTwistSoftDegrees").floatValue,
			Is.GreaterThan(kneeProfile.FindPropertyRelative("HighTwistSoftDegrees").floatValue + 5f),
			"knee flexion soft zone must be wider than extension hard zone");

		AssertNeutralEuler(GetProfile("Shoulder_L"), new Vector3(0f, 45f, 45f));
		AssertNeutralEuler(GetProfile("Shoulder_R"), new Vector3(0f, 45f, 45f));
		AssertNeutralEuler(GetProfile("Elbow_L"), new Vector3(0f, 0f, -25f));
		AssertNeutralEuler(GetProfile("Elbow_R"), new Vector3(0f, 0f, -25f));
		AssertNeutralEuler(GetProfile("UpperLeg_L"), new Vector3(0f, -8f, 0f));
		AssertNeutralEuler(GetProfile("UpperLeg_R"), new Vector3(0f, -8f, 0f));
		AssertNeutralEuler(GetProfile("LowerLeg_L"), new Vector3(0f, 0f, -15f));
		AssertNeutralEuler(GetProfile("LowerLeg_R"), new Vector3(0f, 0f, -15f));

		for (int i = 0; i < s_ExpectedBones.Length; i++)
		{
			string boneName = s_ExpectedBones[i];
			if (boneName == "Hips")
				continue;
			CharacterJoint joint = FindDeepChild(prefab.transform, boneName).GetComponent<CharacterJoint>();
			SerializedProperty profile = GetProfile(boneName);
			Vector3 neutralEuler = profile.FindPropertyRelative("NeutralEulerDegrees").vector3Value;
			float physicalDegrees = UnitRagdollLimitMath.ExtractTwistDegrees(
				Quaternion.Euler(neutralEuler), joint.axis);
			float jointTwistDegrees = -physicalDegrees;
			Assert.That(jointTwistDegrees, Is.InRange(joint.lowTwistLimit.limit - 0.5f, joint.highTwistLimit.limit + 0.5f),
				$"{boneName} neutral pose twist {jointTwistDegrees:F1} outside hard limits " +
				$"[{joint.lowTwistLimit.limit:F1}, {joint.highTwistLimit.limit:F1}]");
		}

		AssertJointAxis(prefab, "Shoulder_L", new Vector3(0f, 1f, 0f));
		AssertJointAxis(prefab, "Shoulder_R", new Vector3(0f, 1f, 0f));
		AssertJointAxis(prefab, "Elbow_L", new Vector3(0f, 0f, -1f));
		AssertJointAxis(prefab, "Elbow_R", new Vector3(0f, 0f, -1f));
		AssertJointAxis(prefab, "UpperLeg_L", new Vector3(0f, 1f, 0f));
		AssertJointAxis(prefab, "UpperLeg_R", new Vector3(0f, 1f, 0f));
		AssertJointAxis(prefab, "LowerLeg_L", new Vector3(0f, 0f, -1f));
		AssertJointAxis(prefab, "LowerLeg_R", new Vector3(0f, 0f, -1f));

		AssertExplicitInertia(prefab, "Spine_03", new Vector3(-0.06f, 0f, 0f), new Vector3(0.0064f, 0.0086f, 0.0086f));
		AssertExplicitInertia(prefab, "Hand_L", new Vector3(-0.07f, 0f, 0f), new Vector3(0.008f, 0.012f, 0.012f));
		AssertExplicitInertia(prefab, "Hand_R", new Vector3(0.07f, 0f, 0f), new Vector3(0.008f, 0.012f, 0.012f));
	}

	[Test]
	public void SoftLimitMath_ExtractsTwistAndComputesAsymmetricBandTorque()
	{
		float physical = UnitRagdollLimitMath.ExtractTwistDegrees(
			Quaternion.AngleAxis(30f, Vector3.forward), Vector3.forward);
		Assert.That(physical, Is.EqualTo(30f).Within(0.01f), "physical twist extraction");

		float extrapolated = UnitRagdollLimitMath.ExtractTwistDegrees(
			Quaternion.AngleAxis(-120f, Vector3.right), Vector3.right);
		Assert.That(extrapolated, Is.EqualTo(-120f).Within(0.01f), "extended twist extraction");

		float extensionTorque = UnitRagdollLimitMath.ComputeSoftLimitTorque(
			-0.5f, -90f, 0f, 20f, 1.5f, 10f, 0f, 0f, 2f);
		float flexionTorque = UnitRagdollLimitMath.ComputeSoftLimitTorque(
			-75f, -90f, 0f, 20f, 1.5f, 10f, 0f, 0f, 2f);
		Assert.That(extensionTorque, Is.GreaterThan(0f), "extension soft zone must push back toward flexion");
		Assert.That(flexionTorque, Is.LessThan(0f), "flexion soft zone must push back toward extension");
		Assert.That(Mathf.Abs(flexionTorque), Is.GreaterThan(Mathf.Abs(extensionTorque) * 2f),
			"flexion soft zone must engage much earlier than extension");
		Assert.That(Mathf.Abs(flexionTorque), Is.LessThanOrEqualTo(2f), "soft limit torque must be clamped");

		float damped = UnitRagdollLimitMath.ComputeSoftLimitTorque(
			-75f, -90f, 0f, 20f, 1.5f, 10f, 0.1f, 2f, 2f);
		Assert.That(damped, Is.LessThan(flexionTorque), "positive twist velocity must be damped inside the soft zone");
		Assert.That(UnitRagdollLimitMath.ComputeSoftLimitTorque(
			-40f, -90f, 0f, 20f, 1.5f, 10f, 1.2f, 2f, 0.8f), Is.EqualTo(0f), "free travel inside limits must have no limit torque");

		Assert.That(UnitRagdollLimitMath.ComputeAngularImpulse(null, Vector3.up, 1f), Is.EqualTo(Vector3.zero));
	}

	[Test]
	public void NeutralPose_IsSymmetricRelaxedAndWithinHardLimitDirection()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(c_UnitPrefabPath);
		UnitRagdollController controller = prefab.GetComponentInChildren<UnitRagdollController>(true);
		SerializedObject so = new SerializedObject(controller);
		SerializedProperty profiles = so.FindProperty("m_ToneProfiles");
		var offsets = new Dictionary<string, Vector3>(StringComparer.Ordinal);
		for (int i = 0; i < profiles.arraySize; i++)
		{
			SerializedProperty element = profiles.GetArrayElementAtIndex(i);
			offsets[element.FindPropertyRelative("BoneName").stringValue] =
				element.FindPropertyRelative("NeutralEulerDegrees").vector3Value;
		}

		var poses = new Dictionary<Transform, (Vector3 Position, Quaternion Rotation)>();
		ComputeNeutralPose(prefab.transform, Quaternion.identity, Vector3.zero, offsets, poses);

		Vector3 shoulderL = poses[FindDeepChild(prefab.transform, "Shoulder_L")].Position;
		Vector3 elbowL = poses[FindDeepChild(prefab.transform, "Elbow_L")].Position;
		Vector3 handL = poses[FindDeepChild(prefab.transform, "Hand_L")].Position;
		Vector3 shoulderR = poses[FindDeepChild(prefab.transform, "Shoulder_R")].Position;
		Vector3 elbowR = poses[FindDeepChild(prefab.transform, "Elbow_R")].Position;
		Vector3 handR = poses[FindDeepChild(prefab.transform, "Hand_R")].Position;
		Vector3 hipL = poses[FindDeepChild(prefab.transform, "UpperLeg_L")].Position;
		Vector3 kneeL = poses[FindDeepChild(prefab.transform, "LowerLeg_L")].Position;
		Vector3 ankleL = poses[FindDeepChild(prefab.transform, "Ankle_L")].Position;
		Vector3 hipR = poses[FindDeepChild(prefab.transform, "UpperLeg_R")].Position;
		Vector3 kneeR = poses[FindDeepChild(prefab.transform, "LowerLeg_R")].Position;
		Vector3 ankleR = poses[FindDeepChild(prefab.transform, "Ankle_R")].Position;

		Vector3 upperArmL = elbowL - shoulderL;
		Vector3 upperArmR = elbowR - shoulderR;
		Vector3 foreArmL = handL - elbowL;
		Vector3 foreArmR = handR - elbowR;
		Vector3 upperLegL = kneeL - hipL;
		Vector3 upperLegR = kneeR - hipR;
		Vector3 lowerLegL = ankleL - kneeL;
		Vector3 lowerLegR = ankleR - kneeR;

		AssertMirrored(upperArmL, upperArmR, "upper arms");
		AssertMirrored(foreArmL, foreArmR, "forearms");
		AssertMirrored(upperLegL, upperLegR, "upper legs");
		AssertMirrored(lowerLegL, lowerLegR, "lower legs");
		Assert.That(handL.z - shoulderL.z, Is.GreaterThan(0.2f), "relaxed hands must point forward");
		Assert.That(handL.y, Is.LessThan(shoulderL.y - 0.2f), "relaxed hands must hang below shoulders");
		Assert.That(Vector3.Angle(upperArmL, foreArmL), Is.InRange(10f, 60f), "elbows need a relaxed bend");
		Assert.That(Vector3.Angle(upperArmR, foreArmR), Is.InRange(10f, 60f), "elbows need a symmetric relaxed bend");
		Assert.That(Vector3.Angle(upperLegL, lowerLegL), Is.InRange(5f, 35f), "knees need a slight relaxed bend");
		Assert.That(upperLegL.z, Is.GreaterThan(0f), "relaxed hips slightly flex forward");
		Assert.That(lowerLegL.z, Is.LessThan(0f), "relaxed knees bend backward");
	}

	[Test]
	public void CalibratedHitColliders_CoverHeadgearAndLimbExtentsAcrossAll33Variants()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(c_UnitPrefabPath);
		Assert.That(prefab, Is.Not.Null, "Unit.prefab is missing");
		SkinnedMeshRenderer[] renderers = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
		Assert.That(renderers.Length, Is.EqualTo(33), "all 33 body/headgear visual variants must be present");

		SphereCollider head = FindDeepChild(prefab.transform, "Head").GetComponent<SphereCollider>();
		CapsuleCollider elbowL = FindDeepChild(prefab.transform, "Elbow_L").GetComponent<CapsuleCollider>();
		CapsuleCollider elbowR = FindDeepChild(prefab.transform, "Elbow_R").GetComponent<CapsuleCollider>();
		CapsuleCollider legL = FindDeepChild(prefab.transform, "LowerLeg_L").GetComponent<CapsuleCollider>();
		CapsuleCollider legR = FindDeepChild(prefab.transform, "LowerLeg_R").GetComponent<CapsuleCollider>();
		Assert.That(head, Is.Not.Null);
		Assert.That(elbowL, Is.Not.Null);
		Assert.That(elbowR, Is.Not.Null);
		Assert.That(legL, Is.Not.Null);
		Assert.That(legR, Is.Not.Null);

		Vector3 headWorldCenter = head.transform.TransformPoint(head.center);
		float headTop = headWorldCenter.y + head.radius;
		float headgearTop = float.NegativeInfinity;
		float maxAbsX = 0f;
		int footVertices = 0;
		int footCovered = 0;
		int headgearRenderers = 0;
		for (int r = 0; r < renderers.Length; r++)
		{
			SkinnedMeshRenderer renderer = renderers[r];
			Mesh mesh = renderer.sharedMesh;
			Assert.That(mesh, Is.Not.Null, renderer.name + " has no shared mesh");
			Vector3[] vertices = mesh.vertices;
			Matrix4x4 matrix = renderer.transform.localToWorldMatrix;
			bool isBody = renderer.name.StartsWith("SM_Chr_") &&
			              !renderer.name.Contains("Attach") &&
			              !renderer.name.Contains("Attack");
			bool isHeadgear = renderer.name.Contains("Headpiece") || renderer.name.Contains("Ghillie_Mask");
			if (isHeadgear)
				headgearRenderers++;
			for (int i = 0; i < vertices.Length; i++)
			{
				Vector3 world = matrix.MultiplyPoint3x4(vertices[i]);
				float absX = Mathf.Abs(world.x);
				if (absX > maxAbsX)
					maxAbsX = absX;
				if (isHeadgear && world.y > headgearTop)
					headgearTop = world.y;
				if (isBody && world.y < 0.16f)
				{
					footVertices++;
					if (ContainsCapsule(legL, world) || ContainsCapsule(legR, world))
						footCovered++;
				}
			}
		}

		float elbowReach = Mathf.Max(
			Mathf.Abs(elbowL.transform.TransformPoint(new Vector3(
				elbowL.center.x - elbowL.height * 0.5f, elbowL.center.y, elbowL.center.z)).x),
			Mathf.Abs(elbowR.transform.TransformPoint(new Vector3(
				elbowR.center.x + elbowR.height * 0.5f, elbowR.center.y, elbowR.center.z)).x));
		float footCoverage = footVertices > 0 ? footCovered / (float)footVertices : 0f;
		TestContext.WriteLine($"calibration extents: headTop={headTop:F4} headgearTop={headgearTop:F4} " +
			$"maxAbsX={maxAbsX:F4} elbowReach={elbowReach:F4} footCoverage={footCoverage:F3} ({footCovered}/{footVertices}) headgearRenderers={headgearRenderers}");
		Assert.That(headgearRenderers, Is.EqualTo(5), "expected 4 Insurgent Headpieces + Ghillie_Mask for headgear top coverage");
		Assert.That(headTop, Is.GreaterThanOrEqualTo(headgearTop), "Head sphere must cover top of headgear variants");
		Assert.That(elbowReach, Is.GreaterThanOrEqualTo(maxAbsX), "Elbow capsules must reach the widest hand extents");
		Assert.That(footVertices, Is.GreaterThan(0), "no foot vertices found in body variants");
		Assert.That(footCoverage, Is.GreaterThan(0.5f), "LowerLeg capsules must cover a meaningful part of the boot/foot region (feet are not separate hit zones by owner decision)");
	}

	private static bool ContainsCapsule(CapsuleCollider _capsule, Vector3 _world)
	{
		Vector3 local = _capsule.transform.InverseTransformPoint(_world);
		Vector3 d = local - _capsule.center;
		float half = Mathf.Max(0f, _capsule.height * 0.5f - _capsule.radius);
		float axis = Mathf.Abs(d.x) - half;
		if (axis < 0f)
			axis = 0f;
		return axis * axis + d.y * d.y + d.z * d.z <= _capsule.radius * _capsule.radius;
	}

	private static void ComputeNeutralPose(
		Transform _transform,
		Quaternion _parentRotation,
		Vector3 _parentPosition,
		Dictionary<string, Vector3> _offsets,
		Dictionary<Transform, (Vector3 Position, Quaternion Rotation)> _poses)
	{
		Quaternion local = _transform.localRotation;
		if (_offsets.TryGetValue(_transform.name, out Vector3 offset))
			local *= Quaternion.Euler(offset);
		Quaternion worldRotation = _parentRotation * local;
		Vector3 worldPosition = _parentPosition + _parentRotation * _transform.localPosition;
		_poses[_transform] = (worldPosition, worldRotation);
		for (int i = 0; i < _transform.childCount; i++)
			ComputeNeutralPose(_transform.GetChild(i), worldRotation, worldPosition, _offsets, _poses);
	}

	private static void AssertMirrored(Vector3 _left, Vector3 _right, string _what)
	{
		Assert.That(Mathf.Abs(_left.x + _right.x), Is.LessThan(0.015f), $"{_what} X not mirrored: {_left} vs {_right}");
		Assert.That(Mathf.Abs(_left.y - _right.y), Is.LessThan(0.015f), $"{_what} Y not symmetric: {_left} vs {_right}");
		Assert.That(Mathf.Abs(_left.z - _right.z), Is.LessThan(0.015f), $"{_what} Z not symmetric: {_left} vs {_right}");
	}

	private static void AssertNoHitCollider(Dictionary<string, List<Collider>> _collidersByBone, string _boneName)
	{
		Assert.That(_collidersByBone.ContainsKey(_boneName), Is.True, $"missing zone {_boneName}");
		Assert.That(_collidersByBone[_boneName].Count, Is.EqualTo(0),
			$"{_boneName} must stay without a hit collider");
	}

	private static void AssertCapsule(
		Dictionary<string, List<Collider>> _collidersByBone,
		string _boneName,
		float _radius,
		float _height,
		Vector3 _center)
	{
		CapsuleCollider capsule = _collidersByBone[_boneName][0] as CapsuleCollider;
		Assert.That(capsule, Is.Not.Null, $"{_boneName} capsule missing");
		Assert.That(capsule.direction, Is.EqualTo(0), $"{_boneName} capsule direction");
		Assert.That(capsule.radius, Is.EqualTo(_radius).Within(0.0001f), $"{_boneName} capsule radius");
		Assert.That(capsule.height, Is.EqualTo(_height).Within(0.0001f), $"{_boneName} capsule height");
		AssertVectorApproximately(capsule.center, _center, $"{_boneName} capsule center");
	}

	private static void AssertNeutralEuler(SerializedProperty _profile, Vector3 _expected)
	{
		Vector3 actual = _profile.FindPropertyRelative("NeutralEulerDegrees").vector3Value;
		Assert.That(Vector3.Distance(actual, _expected), Is.LessThan(0.001f),
			$"{_profile.FindPropertyRelative("BoneName").stringValue} neutral Euler: expected {_expected}, got {actual}");
	}

	private static void AssertJointAxis(GameObject _prefab, string _boneName, Vector3 _expected)
	{
		CharacterJoint joint = FindDeepChild(_prefab.transform, _boneName).GetComponent<CharacterJoint>();
		Assert.That(joint, Is.Not.Null, $"{_boneName} joint missing");
		Assert.That(Vector3.Distance(joint.axis, _expected), Is.LessThan(0.001f),
			$"{_boneName} axis: expected {_expected}, got {joint.axis}");
	}

	private static void AssertExplicitInertia(GameObject _prefab, string _boneName, Vector3 _com, Vector3 _inertia)
	{
		Rigidbody body = FindDeepChild(_prefab.transform, _boneName).GetComponent<Rigidbody>();
		Assert.That(body, Is.Not.Null, $"{_boneName} rigidbody missing");
		Assert.That(body.automaticCenterOfMass, Is.False, $"{_boneName} automaticCenterOfMass must be off");
		Assert.That(body.automaticInertiaTensor, Is.False, $"{_boneName} automaticInertiaTensor must be off");
		SerializedObject so = new SerializedObject(body);
		AssertVectorApproximately(so.FindProperty("m_CenterOfMass").vector3Value, _com,
			$"{_boneName} explicit center of mass");
		AssertVectorApproximately(so.FindProperty("m_InertiaTensor").vector3Value, _inertia,
			$"{_boneName} explicit inertia tensor");
	}

	private static void AssertValidJoint(string _boneName, CharacterJoint _joint)
	{
		Assert.That(_joint.axis.sqrMagnitude, Is.GreaterThan(0.99f), $"{_boneName} joint axis is invalid");
		Assert.That(_joint.swingAxis.sqrMagnitude, Is.GreaterThan(0.99f), $"{_boneName} swingAxis is invalid");
		Assert.That(_joint.lowTwistLimit.limit, Is.LessThan(_joint.highTwistLimit.limit),
			$"{_boneName} twist limits are degenerate");
		Assert.That(_joint.swing1Limit.limit, Is.GreaterThanOrEqualTo(0f), $"{_boneName} swing1 is negative");
		Assert.That(_joint.swing2Limit.limit, Is.GreaterThanOrEqualTo(0f), $"{_boneName} swing2 is negative");
		Assert.That(_joint.connectedMassScale, Is.GreaterThan(0f), $"{_boneName} connectedMassScale must be positive");
	}

	private static void AssertVectorApproximately(Vector3 _actual, Vector3 _expected, string _what)
	{
		Assert.That(Vector3.Distance(_actual, _expected), Is.LessThan(0.0005f),
			$"{_what}: expected {_expected}, got {_actual}");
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
