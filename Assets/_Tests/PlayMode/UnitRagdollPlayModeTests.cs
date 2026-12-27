using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class UnitRagdollPlayModeTests
{
	private const string c_UnitPrefabPath = "Assets/Prefabs/Characters/Unit.prefab";
	private readonly List<GameObject> m_Spawned = new List<GameObject>(4);
	private bool m_AutoSyncOverridden;
	private bool m_PreviousAutoSyncTransforms;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_Spawned.Clear();
		m_AutoSyncOverridden = false;
		yield return AIUnitPlayModeTestKit.LoadArena();
	}

	[TearDown]
	public void TearDown()
	{
		if (m_AutoSyncOverridden)
		{
			Physics.autoSyncTransforms = m_PreviousAutoSyncTransforms;
			m_AutoSyncOverridden = false;
		}

		for (int i = 0; i < m_Spawned.Count; i++)
		{
			if (m_Spawned[i] != null)
				Object.Destroy(m_Spawned[i]);
		}

		m_Spawned.Clear();
		AIUnitPlayModeTestKit.DestroyAll();
	}

	[UnityTest]
	public IEnumerator ActiveAimKnockout_Spine02LocalRotationStopsAfterSettle()
	{
		GameObject unit = SpawnPrefabUnit(Vector3.zero, "RagdollAimTestUnit");
		yield return null;
		yield return null;

		UnitRagdollController ragdoll = unit.GetComponentInChildren<UnitRagdollController>(true);
		UnitSpineHorizontalAim spineAim = unit.GetComponentInChildren<UnitSpineHorizontalAim>(true);
		UnitSpineLean spineLean = unit.GetComponentInChildren<UnitSpineLean>(true);
		UnitWeaponAiming weaponAiming = unit.GetComponentInChildren<UnitWeaponAiming>(true);
		Animator animator = unit.GetComponentInChildren<Animator>(true);
		Transform spine02 = FindDeepChild(unit.transform, "Spine_02");
		Assert.That(ragdoll, Is.Not.Null, "unit has no UnitRagdollController");
		Assert.That(spineAim, Is.Not.Null, "unit has no UnitSpineHorizontalAim");
		Assert.That(spineLean, Is.Not.Null, "unit has no UnitSpineLean");
		Assert.That(spine02, Is.Not.Null, "unit has no Spine_02 bone");

		if (animator != null)
			animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

		// Simulate active combat aim and lean that used to survive into ragdoll.
		spineLean.SetLeanLevel(2, 1);
		spineAim.SetCombatAimPitch(20f, true, 0f);

		ragdoll.SetRagdollActive(true);
		float settleDeadline = Time.time + 15f;
		while (!ragdoll.IsRagdollSettled && Time.time < settleDeadline)
			yield return null;
		if (!ragdoll.IsRagdollSettled)
		{
			string speeds = string.Empty;
			UnitBodyHitZone[] zones = unit.GetComponentsInChildren<UnitBodyHitZone>(true);
			for (int i = 0; i < zones.Length; i++)
			{
				Rigidbody body = zones[i].GetComponent<Rigidbody>();
				if (body == null)
					continue;
				speeds += $"{body.name}: lin={body.linearVelocity.magnitude:F2} ang={body.angularVelocity.magnitude:F2} kin={body.isKinematic}; ";
			}
			Assert.Fail("ragdoll did not settle in 15 s: " + speeds);
		}
		yield return new WaitForSeconds(0.2f);

		Assert.That(spineAim.CombatAimPitchActive, Is.False, "aim pitch must be cleared by ragdoll");
		Assert.That(spineLean.CurrentLeanDegrees, Is.EqualTo(0f).Within(0.001f), "lean must be cleared by ragdoll");
		Assert.That(spineLean.TargetLeanDegrees, Is.EqualTo(0f).Within(0.001f), "lean target must be cleared by ragdoll");
		Quaternion localBefore = spine02.localRotation;
		yield return new WaitForSeconds(0.5f);
		float localDelta = Quaternion.Angle(localBefore, spine02.localRotation);
		Assert.That(localDelta, Is.LessThan(0.5f),
			$"Spine_02 still accumulates local rotation during ragdoll: {localDelta:F2}° in 0.5 s");
	}

	[UnityTest]
	public IEnumerator RagdollSelfCollision_IgnoresAllHitZoneColliderPairs()
	{
		GameObject unit = SpawnPrefabUnit(Vector3.zero, "RagdollSelfCollisionUnit");
		yield return null;
		yield return null;

		UnitBodyHitZone[] zones = unit.GetComponentsInChildren<UnitBodyHitZone>(true);
		var colliders = new List<Collider>(13);
		for (int i = 0; i < zones.Length; i++)
		{
			Collider collider = zones[i].GetComponent<Collider>();
			if (collider != null && !collider.isTrigger)
				colliders.Add(collider);
		}

		Assert.That(colliders.Count, Is.EqualTo(13), "expected 13 active hit-zone colliders");
		for (int i = 0; i < colliders.Count; i++)
		{
			for (int j = i + 1; j < colliders.Count; j++)
			{
				Assert.That(Physics.GetIgnoreCollision(colliders[i], colliders[j]), Is.True,
					$"ragdoll self-collision not ignored: {colliders[i].name} <-> {colliders[j].name}");
			}
		}
	}

	[UnityTest]
	public IEnumerator HitImpulse_GivesShouldersAndLegsRotationalKick()
	{
		GameObject unit = SpawnPrefabUnit(new Vector3(0f, 10f, 0f), "RagdollImpactUnit");
		yield return null;
		yield return null;

		UnitRagdollController ragdoll = unit.GetComponentInChildren<UnitRagdollController>(true);
		Rigidbody shoulder = FindDeepChild(unit.transform, "Shoulder_L").GetComponent<Rigidbody>();
		Rigidbody leg = FindDeepChild(unit.transform, "UpperLeg_L").GetComponent<Rigidbody>();
		Assert.That(ragdoll, Is.Not.Null);
		Assert.That(shoulder, Is.Not.Null);
		Assert.That(leg, Is.Not.Null);

		Vector3 gravityBefore = Physics.gravity;
		Physics.gravity = Vector3.zero;
		Physics.SyncTransforms();

		Vector3 incoming = Vector3.forward;
		DamageHitInfo hit = new DamageHitInfo
		{
			IncomingDirection = incoming,
			BodyPart = BodyPartType.Chest,
			HitCollider = null
		};
		ragdoll.SetRagdollActive(true, hit, UnitRagdollController.RagdollFallProfile.BackwardKnockback);
		yield return new WaitForFixedUpdate();
		yield return null;

		Vector3 shoulderVelocity = shoulder.angularVelocity;
		Vector3 legVelocity = leg.angularVelocity;
		Physics.gravity = gravityBefore;
		Assert.That(shoulderVelocity.magnitude, Is.GreaterThan(0.05f),
			$"shoulders received no rotational kick: w={shoulderVelocity}");
		Assert.That(legVelocity.magnitude, Is.GreaterThan(0.05f),
			$"legs received no rotational kick: w={legVelocity}");
	}

	[UnityTest]
	public IEnumerator HitImpulse_MinimalRigHasOppositeBoundedLimbKicksAndNoRepeatOnActive()
	{
		GameObject root = new GameObject("RagdollMinimalRig");
		m_Spawned.Add(root);
		Rigidbody hips = CreateMinimalRigBody(root.transform, "Hips", new Vector3(0f, 10f, 0f));
		Rigidbody shoulderL = CreateMinimalRigBody(root.transform, "Shoulder_L", new Vector3(-0.3f, 10f, 0f));
		Rigidbody shoulderR = CreateMinimalRigBody(root.transform, "Shoulder_R", new Vector3(0.3f, 10f, 0f));
		Rigidbody upperLegL = CreateMinimalRigBody(root.transform, "UpperLeg_L", new Vector3(-0.15f, 9.6f, 0f));
		Rigidbody upperLegR = CreateMinimalRigBody(root.transform, "UpperLeg_R", new Vector3(0.15f, 9.6f, 0f));
		Rigidbody pickup = CreateMinimalRigBody(root.transform, "InventoryPickup", new Vector3(0.7f, 10f, 0f), false);
		UnitRagdollController ragdoll = root.AddComponent<UnitRagdollController>();
		yield return null;

		Vector3 gravityBefore = Physics.gravity;
		Physics.gravity = Vector3.zero;
		Vector3 incoming = Vector3.forward;
		Vector3 torqueAxis = Vector3.Cross(incoming.normalized, Vector3.up).normalized;
		DamageHitInfo hit = new DamageHitInfo
		{
			IncomingDirection = incoming,
			BodyPart = BodyPartType.Chest,
			HitCollider = null
		};
		ragdoll.SetRagdollActive(true, hit, UnitRagdollController.RagdollFallProfile.BackwardKnockback);
		yield return new WaitForFixedUpdate();
		yield return null;

		Assert.That(pickup.isKinematic, Is.True, "non-hit-zone Rigidbody must not be driven by ragdoll");
		float shoulderLAlong = Vector3.Dot(shoulderL.angularVelocity, torqueAxis);
		float shoulderRAlong = Vector3.Dot(shoulderR.angularVelocity, torqueAxis);
		float legLAlong = Vector3.Dot(upperLegL.angularVelocity, torqueAxis);
		float legRAlong = Vector3.Dot(upperLegR.angularVelocity, torqueAxis);
		float[] kicks = { Mathf.Abs(shoulderLAlong), Mathf.Abs(shoulderRAlong), Mathf.Abs(legLAlong), Mathf.Abs(legRAlong) };
		for (int i = 0; i < kicks.Length; i++)
		{
			Assert.That(kicks[i], Is.GreaterThan(0.05f), $"limb kick too weak: {kicks[i]:F3}");
			Assert.That(kicks[i], Is.LessThan(2.5f), $"limb kick saturated/too strong: {kicks[i]:F3}");
		}

		Assert.That(shoulderLAlong, Is.LessThan(-0.05f), "left shoulder must kick opposite to leg axis");
		Assert.That(shoulderRAlong, Is.LessThan(-0.05f), "right shoulder must kick opposite to leg axis");
		Assert.That(legLAlong, Is.GreaterThan(0.05f), "left leg must kick along axis");
		Assert.That(legRAlong, Is.GreaterThan(0.05f), "right leg must kick along axis");

		foreach (Rigidbody body in new[] { hips, shoulderL, shoulderR, upperLegL, upperLegR })
		{
			body.linearVelocity = Vector3.zero;
			body.angularVelocity = Vector3.zero;
		}

		ragdoll.SetRagdollActive(true, hit, UnitRagdollController.RagdollFallProfile.BackwardKnockback);
		Physics.gravity = gravityBefore;
		Assert.That(shoulderL.angularVelocity.sqrMagnitude, Is.LessThan(0.000001f), "repeat KO applied a second shoulder kick");
		Assert.That(upperLegL.angularVelocity.sqrMagnitude, Is.LessThan(0.000001f), "repeat KO applied a second leg kick");
		Assert.That(hips.linearVelocity.sqrMagnitude, Is.LessThan(0.000001f), "repeat KO applied a second root impulse");
	}

	[UnityTest]
	public IEnumerator Tone_AliveHoldsDeadFadesAndDragPauses()
	{
		GameObject alive = SpawnPrefabUnit(new Vector3(0f, 10f, 0f), "RagdollToneAlive");
		GameObject dead = SpawnPrefabUnit(new Vector3(4f, 10f, 0f), "RagdollToneDead");
		GameObject dragged = SpawnPrefabUnit(new Vector3(8f, 10f, 0f), "RagdollToneDrag");
		yield return null;
		yield return null;

		UnitRagdollController aliveRagdoll = alive.GetComponentInChildren<UnitRagdollController>(true);
		UnitRagdollController deadRagdoll = dead.GetComponentInChildren<UnitRagdollController>(true);
		UnitRagdollController draggedRagdoll = dragged.GetComponentInChildren<UnitRagdollController>(true);
		Rigidbody aliveHips = FindDeepChild(alive.transform, "Hips").GetComponent<Rigidbody>();
		Rigidbody deadHips = FindDeepChild(dead.transform, "Hips").GetComponent<Rigidbody>();
		Rigidbody draggedHips = FindDeepChild(dragged.transform, "Hips").GetComponent<Rigidbody>();
		UnitHealth deadHealth = dead.GetComponentInChildren<UnitHealth>(true);
		UnitHealth draggedHealth = dragged.GetComponentInChildren<UnitHealth>(true);
		Assert.That(deadHealth, Is.Not.Null, "unit has no UnitHealth");
		Assert.That(draggedHealth, Is.Not.Null, "dragged unit has no UnitHealth");

		Vector3 gravityBefore = Physics.gravity;
		Physics.gravity = Vector3.zero;
		deadHealth.EnterDead();
		draggedHealth.EnterDead();
		aliveRagdoll.SetRagdollActive(true);
		deadRagdoll.SetRagdollActive(true);
		draggedRagdoll.SetRagdollActive(true);
		draggedRagdoll.SetDragControlled(true);

		for (int i = 0; i < 130; i++)
		{
			KeepRagdollUnsettled(aliveHips);
			KeepRagdollUnsettled(deadHips);
			KeepRagdollUnsettled(draggedHips);
			yield return new WaitForFixedUpdate();
		}

		Physics.gravity = gravityBefore;
		Assert.That(aliveRagdoll.IsRagdollSettled, Is.False, "alive tone fixture must stay active");
		Assert.That(deadRagdoll.IsRagdollSettled, Is.False, "dead tone fixture must stay active");
		Assert.That(draggedRagdoll.IsRagdollSettled, Is.False, "drag tone fixture must stay unsettled");
		Assert.That(aliveRagdoll.CurrentTone01, Is.GreaterThan(0.95f), "alive unconscious must keep tone");
		Assert.That(deadRagdoll.CurrentTone01, Is.LessThan(0.75f), "dead tone must fade while ragdoll is active");
		Assert.That(deadRagdoll.CurrentTone01, Is.GreaterThan(0f), "dead tone must fade gradually, not instantly");
		Assert.That(draggedRagdoll.CurrentTone01, Is.GreaterThan(0.99f), "drag-controlled ragdoll must pause tone fade");

		float toneBeforeRelease = draggedRagdoll.CurrentTone01;
		draggedRagdoll.SetDragControlled(false);
		for (int i = 0; i < 80; i++)
		{
			KeepRagdollUnsettled(draggedHips);
			yield return new WaitForFixedUpdate();
		}

		Assert.That(draggedRagdoll.CurrentTone01, Is.LessThan(toneBeforeRelease - 0.2f),
			$"tone fade must resume after drag control ends: before={toneBeforeRelease:F3}, after={draggedRagdoll.CurrentTone01:F3}, settled={draggedRagdoll.IsRagdollSettled}");
	}

	private static void KeepRagdollUnsettled(Rigidbody _hips)
	{
		if (_hips == null)
			return;
		_hips.linearVelocity = Vector3.zero;
		_hips.angularVelocity = new Vector3(0f, 1.5f, 1.5f);
		_hips.WakeUp();
	}

	private static Rigidbody CreateMinimalRigBody(Transform _parent, string _name, Vector3 _position, bool _withZone = true)
	{
		GameObject go = new GameObject(_name);
		go.transform.SetParent(_parent, false);
		go.transform.position = _position;
		Rigidbody body = go.AddComponent<Rigidbody>();
		body.mass = 1.25f;
		body.isKinematic = true;
		body.useGravity = false;
		body.automaticCenterOfMass = false;
		body.automaticInertiaTensor = false;
		body.inertiaTensor = Vector3.one * 0.02f;
		if (_withZone)
			go.AddComponent<UnitBodyHitZone>();
		return body;
	}

	[UnityTest]
	public IEnumerator AnimatedPoseKnockout_PreservesCurrentPoseAndReanchorsJoints()
	{
		BeginAutoSyncOffTest();
		GameObject unit = SpawnPrefabUnit(new Vector3(0f, 1.5f, 0f), "RagdollAnimatedPoseUnit");
		yield return null;
		yield return null;
		PoseAnimatedUnitForTest(unit, 1f);
		yield return null;
		yield return null;

		UnitRagdollController ragdoll = unit.GetComponentInChildren<UnitRagdollController>(true);
		Assert.That(ragdoll, Is.Not.Null, "unit has no UnitRagdollController");
		UnitBodyHitZone[] zones = unit.GetComponentsInChildren<UnitBodyHitZone>(true);
		Rigidbody[] bodies = new Rigidbody[zones.Length];
		Vector3[] beforePositions = new Vector3[zones.Length];
		Quaternion[] beforeRotations = new Quaternion[zones.Length];
		for (int i = 0; i < zones.Length; i++)
		{
			Rigidbody body = zones[i].GetComponent<Rigidbody>();
			Assert.That(body, Is.Not.Null);
			bodies[i] = body;
			beforePositions[i] = body.transform.position;
			beforeRotations[i] = body.transform.rotation;
		}

		Collider[] colliders = GetActiveHitColliders(unit);
		Vector3[] expectedCenters = new Vector3[colliders.Length];
		for (int i = 0; i < colliders.Length; i++)
			expectedCenters[i] = ColliderWorldCenter(colliders[i]);

		CharacterJoint[] joints = unit.GetComponentsInChildren<CharacterJoint>(true);
		Assert.That(joints.Length, Is.EqualTo(15), "expected 15 CharacterJoints");
		Vector3[] expectedAnchors = new Vector3[joints.Length];
		for (int i = 0; i < joints.Length; i++)
			expectedAnchors[i] = ComputeConnectedAnchorFromTransforms(joints[i]);

		ragdoll.SetRagdollActive(true, true);

		for (int i = 0; i < bodies.Length; i++)
		{
			Rigidbody body = bodies[i];
			Assert.That(body.isKinematic, Is.False, $"{body.name} must be dynamic after activation");
			Assert.That(body.interpolation, Is.EqualTo(RigidbodyInterpolation.Interpolate), $"{body.name} interpolation");
			Assert.That(body.collisionDetectionMode, Is.EqualTo(CollisionDetectionMode.ContinuousSpeculative), $"{body.name} collision mode");
			Assert.That(Vector3.Distance(body.position, beforePositions[i]), Is.LessThan(0.002f),
				$"{body.name} physics pose must match animated transform position");
			Assert.That(Quaternion.Angle(body.rotation, beforeRotations[i]), Is.LessThan(0.2f),
				$"{body.name} physics pose must match animated transform rotation");
		}

		for (int i = 0; i < colliders.Length; i++)
		{
			Assert.That(Vector3.Distance(colliders[i].bounds.center, expectedCenters[i]), Is.LessThan(0.01f),
				$"{colliders[i].name} collider bounds must follow animated pose");
		}

		for (int i = 0; i < joints.Length; i++)
		{
			Assert.That(joints[i].autoConfigureConnectedAnchor, Is.False, $"{joints[i].name} must use anchored pose");
			Assert.That(Vector3.Distance(joints[i].connectedAnchor, expectedAnchors[i]), Is.LessThan(0.002f),
				$"{joints[i].name} connected anchor must match animated pose");
		}

		yield return new WaitForFixedUpdate();
		float maxPositionDelta = 0f;
		float maxAngleDelta = 0f;
		string maxPositionBody = "";
		string maxAngleBody = "";
		for (int i = 0; i < bodies.Length; i++)
		{
			Rigidbody body = bodies[i];
			float positionDelta = Vector3.Distance(body.transform.position, beforePositions[i]);
			float angleDelta = Quaternion.Angle(body.transform.rotation, beforeRotations[i]);
			if (positionDelta > maxPositionDelta) { maxPositionDelta = positionDelta; maxPositionBody = body.name; }
			if (angleDelta > maxAngleDelta) { maxAngleDelta = angleDelta; maxAngleBody = body.name; }
		}

		UnityEngine.Debug.Log($"[RagdollAnimatedPose] maxPositionDelta={maxPositionDelta:F4} ({maxPositionBody}) maxAngleDelta={maxAngleDelta:F2} ({maxAngleBody})");
		Assert.That(maxPositionDelta, Is.LessThan(0.05f), "ragdoll snapped away from the animated pose");
		Assert.That(maxAngleDelta, Is.LessThan(15f), "ragdoll rotated away from the animated pose");

		ragdoll.SetRagdollActive(false);
		for (int i = 0; i < bodies.Length; i++)
		{
			Rigidbody body = bodies[i];
			Assert.That(body.isKinematic, Is.True, $"{body.name} must be kinematic after deactivation");
			Assert.That(body.interpolation, Is.EqualTo(RigidbodyInterpolation.None), $"{body.name} idle interpolation");
			Assert.That(body.collisionDetectionMode, Is.EqualTo(CollisionDetectionMode.Discrete), $"{body.name} idle collision mode");
			Assert.That(Vector3.Distance(body.position, body.transform.position), Is.LessThan(0.005f),
				$"{body.name} kinematic physics pose must match restored transform");
			Assert.That(Quaternion.Angle(body.rotation, body.transform.rotation), Is.LessThan(0.5f),
				$"{body.name} kinematic physics rotation must match restored transform");
		}

		for (int i = 0; i < joints.Length; i++)
		{
			Vector3 expected = ComputeConnectedAnchorFromTransforms(joints[i]);
			Assert.That(Vector3.Distance(joints[i].connectedAnchor, expected), Is.LessThan(0.005f),
				$"{joints[i].name} connected anchor must match restored pose");
		}
	}

	[UnityTest]
	public IEnumerator MovingRootKnockout_InheritsCommonBoundedVelocity()
	{
		BeginAutoSyncOffTest();
		GameObject unit = SpawnPrefabUnit(new Vector3(0f, 2f, 0f), "RagdollMovingPoseUnit");
		yield return null;
		yield return null;
		PoseAnimatedUnitForTest(unit, 2f);
		Vector3 rootDelta = new Vector3(0.12f, 0.02f, -0.05f);
		unit.transform.position += rootDelta;

		UnitRagdollController ragdoll = unit.GetComponentInChildren<UnitRagdollController>(true);
		ragdoll.SetRagdollActive(true, true);

		UnitBodyHitZone[] zones = unit.GetComponentsInChildren<UnitBodyHitZone>(true);
		Assert.That(zones.Length, Is.EqualTo(16));
		Rigidbody first = zones[0].GetComponent<Rigidbody>();
		Vector3 commonVelocity = first.linearVelocity;
		float speed = commonVelocity.magnitude;
		Assert.That(speed, Is.GreaterThan(0.05f), "root linear velocity must carry into ragdoll");
		Assert.That(speed, Is.LessThanOrEqualTo(10.01f), "animation velocity must be bounded by m_MaxAnimationVelocity");
		Assert.That(Vector3.Dot(commonVelocity.normalized, rootDelta.normalized), Is.GreaterThan(0.99f),
			"common ragdoll velocity must follow the root movement direction");
		for (int i = 0; i < zones.Length; i++)
		{
			Rigidbody body = zones[i].GetComponent<Rigidbody>();
			Assert.That(body.linearVelocity.magnitude, Is.LessThanOrEqualTo(10.01f),
				$"{body.name} animation velocity exceeds clamp");
			Assert.That(Vector3.Distance(body.linearVelocity, commonVelocity), Is.LessThan(0.001f),
				$"{body.name} must share the root-only initial velocity");
		}
	}

	[UnityTest]
	public IEnumerator ProceduralLimbPoseKnockout_DoesNotInjectLateralVelocity()
	{
		BeginAutoSyncOffTest();
		GameObject unit = SpawnPrefabUnit(new Vector3(0f, 2f, 0f), "RagdollProceduralPoseUnit");
		yield return null;
		yield return null;
		Vector3 rootBefore = unit.transform.position;
		PoseProceduralLimbsForTest(unit, 1f);

		UnitRagdollController ragdoll = unit.GetComponentInChildren<UnitRagdollController>(true);
		ragdoll.SetRagdollActive(true, true);
		Assert.That(Vector3.Distance(unit.transform.position, rootBefore), Is.LessThan(0.0001f),
			"procedural pose test must not move the unit root");

		UnitBodyHitZone[] zones = unit.GetComponentsInChildren<UnitBodyHitZone>(true);
		Assert.That(zones.Length, Is.EqualTo(16));
		for (int i = 0; i < zones.Length; i++)
		{
			Rigidbody body = zones[i].GetComponent<Rigidbody>();
			Assert.That(body.linearVelocity.sqrMagnitude, Is.LessThan(1e-6f),
				$"{body.name} must not inherit velocity from procedural limb pose changes");
			Assert.That(body.angularVelocity.sqrMagnitude, Is.LessThan(1e-6f),
				$"{body.name} must not inherit angular velocity from procedural limb pose changes");
		}
	}

	[UnityTest]
	public IEnumerator MassAnimatedKnockout_SyncsAllUnitsAndActivationHelperDoesNotAllocate()
	{
		BeginAutoSyncOffTest();
		const int unitCount = 24;
		var ragdolls = new List<UnitRagdollController>(unitCount);
		for (int i = 0; i < unitCount; i++)
		{
			Vector3 position = new Vector3((i % 6) * 2.5f - 6f, 1.5f, (i / 6) * 2.5f - 4f);
			GameObject unit = SpawnPrefabUnit(position, "RagdollMassAnimatedUnit_" + i);
			PoseAnimatedUnitForTest(unit, i);
			ragdolls.Add(unit.GetComponentInChildren<UnitRagdollController>(true));
		}

		yield return null;
		yield return null;

		MethodInfo helper = typeof(UnitRagdollController).GetMethod(
			"SyncKinematicBodiesToTransformsAndReanchorJoints",
			BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.That(helper, Is.Not.Null, "pose sync helper not found");
		var syncPose = (System.Action)System.Delegate.CreateDelegate(
			typeof(System.Action), ragdolls[0], helper);
		syncPose();
		syncPose();
		long helperAllocBefore = System.GC.GetAllocatedBytesForCurrentThread();
		var helperWatch = Stopwatch.StartNew();
		for (int i = 0; i < 32; i++)
			syncPose();
		helperWatch.Stop();
		long helperAllocated = System.GC.GetAllocatedBytesForCurrentThread() - helperAllocBefore;

		long batchAllocBefore = System.GC.GetAllocatedBytesForCurrentThread();
		var batchWatch = Stopwatch.StartNew();
		for (int i = 0; i < ragdolls.Count; i++)
			ragdolls[i].SetRagdollActive(true, true);
		batchWatch.Stop();
		long batchAllocated = System.GC.GetAllocatedBytesForCurrentThread() - batchAllocBefore;

		UnityEngine.Debug.Log(
			$"[RagdollSyncPerf] Helper x32={helperWatch.Elapsed.TotalMilliseconds:F2}ms alloc={helperAllocated}B; " +
			$"MassActivation units={unitCount} ms={batchWatch.Elapsed.TotalMilliseconds:F2} alloc={batchAllocated}B");
		Assert.That(helperAllocated, Is.EqualTo(0L), "pose sync/reanchor helper must not allocate");
		Assert.That(batchAllocated, Is.EqualTo(0L), "mass animated knockout activation must not allocate");

		for (int i = 0; i < m_Spawned.Count; i++)
		{
			GameObject unit = m_Spawned[i];
			UnitBodyHitZone[] zones = unit.GetComponentsInChildren<UnitBodyHitZone>(true);
			Assert.That(zones.Length, Is.EqualTo(16));
			for (int z = 0; z < zones.Length; z++)
			{
				Rigidbody body = zones[z].GetComponent<Rigidbody>();
				Assert.That(body.isKinematic, Is.False, $"{unit.name}/{body.name} must be dynamic");
				Assert.That(Vector3.Distance(body.position, body.transform.position), Is.LessThan(0.002f),
					$"{unit.name}/{body.name} physics pose must match animated transform");
				Assert.That(Quaternion.Angle(body.rotation, body.transform.rotation), Is.LessThan(0.2f),
					$"{unit.name}/{body.name} physics rotation must match animated transform");
			}

			CharacterJoint[] joints = unit.GetComponentsInChildren<CharacterJoint>(true);
			for (int j = 0; j < joints.Length; j++)
			{
				Assert.That(joints[j].autoConfigureConnectedAnchor, Is.False, $"{unit.name}/{joints[j].name} anchors");
				Vector3 expected = ComputeConnectedAnchorFromTransforms(joints[j]);
				Assert.That(Vector3.Distance(joints[j].connectedAnchor, expected), Is.LessThan(0.003f),
					$"{unit.name}/{joints[j].name} connected anchor mismatch");
			}
		}
	}

	[UnityTest]
	public IEnumerator RagdollSettle_AllBodiesBecomeKinematicAndStop()
	{
		GameObject unit = SpawnPrefabUnit(Vector3.zero, "RagdollSettleUnit");
		yield return null;
		yield return null;

		UnitRagdollController ragdoll = unit.GetComponentInChildren<UnitRagdollController>(true);
		Assert.That(ragdoll, Is.Not.Null, "unit has no UnitRagdollController");
		float startedAt = Time.time;
		ragdoll.SetRagdollActive(true);
		UnitBodyHitZone[] activeZones = unit.GetComponentsInChildren<UnitBodyHitZone>(true);
		for (int i = 0; i < activeZones.Length; i++)
		{
			Rigidbody body = activeZones[i].GetComponent<Rigidbody>();
			Assert.That(body.interpolation, Is.EqualTo(RigidbodyInterpolation.Interpolate),
				$"{activeZones[i].name} must switch to Interpolate during ragdoll");
			Assert.That(body.collisionDetectionMode, Is.EqualTo(CollisionDetectionMode.ContinuousSpeculative),
				$"{activeZones[i].name} must switch to ContinuousSpeculative during ragdoll");
		}
		float settleDeadline = Time.time + 10f;
		while (!ragdoll.IsRagdollSettled && Time.time < settleDeadline)
			yield return null;
		float settleSeconds = Time.time - startedAt;
		if (!ragdoll.IsRagdollSettled)
		{
			string speeds = string.Empty;
			UnitBodyHitZone[] debugZones = unit.GetComponentsInChildren<UnitBodyHitZone>(true);
			for (int i = 0; i < debugZones.Length; i++)
			{
				Rigidbody body = debugZones[i].GetComponent<Rigidbody>();
				if (body != null)
					speeds += $"{body.name}: lin={body.linearVelocity.magnitude:F2} ang={body.angularVelocity.magnitude:F2}; ";
			}
			Assert.Fail("ragdoll did not settle in 10 s: " + speeds);
		}
		Assert.That(settleSeconds, Is.LessThan(8f), $"ragdoll settle is too slow: {settleSeconds:F2} s");

		Rigidbody spine03 = FindDeepChild(unit.transform, "Spine_03").GetComponent<Rigidbody>();
		Rigidbody handL = FindDeepChild(unit.transform, "Hand_L").GetComponent<Rigidbody>();
		Assert.That(spine03.automaticInertiaTensor, Is.False, "Spine_03 needs explicit inertia");
		Assert.That(handL.automaticInertiaTensor, Is.False, "Hand_L needs explicit inertia");
		Assert.That(spine03.inertiaTensor, Is.Not.EqualTo(Vector3.one), "Spine_03 inertia fell back to default");
		Assert.That(handL.centerOfMass.sqrMagnitude, Is.GreaterThan(0.0001f), "Hand_L center of mass fell back to origin");

		UnitBodyHitZone[] zones = unit.GetComponentsInChildren<UnitBodyHitZone>(true);
		Assert.That(zones.Length, Is.EqualTo(16), "expected 16 ragdoll hit zones");
		for (int i = 0; i < zones.Length; i++)
		{
			Rigidbody body = zones[i].GetComponent<Rigidbody>();
			Assert.That(body, Is.Not.Null, $"{zones[i].name} has no ragdoll Rigidbody");
			Assert.That(body.isKinematic, Is.True, $"{body.name} must be kinematic after settle");
			Assert.That(body.angularVelocity.sqrMagnitude, Is.LessThan(0.0001f),
				$"{body.name} keeps angular velocity after settle");
			Assert.That(body.linearVelocity.sqrMagnitude, Is.LessThan(0.0001f),
				$"{body.name} keeps linear velocity after settle");
			Assert.That(body.interpolation, Is.EqualTo(RigidbodyInterpolation.None),
				$"{body.name} must restore idle Interpolation None after settle");
			Assert.That(body.collisionDetectionMode, Is.EqualTo(CollisionDetectionMode.Discrete),
				$"{body.name} must restore idle Discrete collision mode after settle");
		}

		ragdoll.SetRagdollActive(false);
		for (int i = 0; i < zones.Length; i++)
		{
			Rigidbody body = zones[i].GetComponent<Rigidbody>();
			Assert.That(body.isKinematic, Is.True, $"{body.name} must stay kinematic after deactivation");
			Assert.That(body.interpolation, Is.EqualTo(RigidbodyInterpolation.None), $"{body.name} idle interpolation after deactivation");
			Assert.That(body.collisionDetectionMode, Is.EqualTo(CollisionDetectionMode.Discrete), $"{body.name} idle collision mode after deactivation");
			Assert.That(Vector3.Distance(body.position, body.transform.position), Is.LessThan(0.005f),
				$"{body.name} kinematic pose must match restored transform after deactivation");
			Assert.That(Quaternion.Angle(body.rotation, body.transform.rotation), Is.LessThan(0.5f),
				$"{body.name} kinematic rotation must match restored transform after deactivation");
		}

		CharacterJoint[] idleJoints = unit.GetComponentsInChildren<CharacterJoint>(true);
		Assert.That(idleJoints.Length, Is.EqualTo(15));
		for (int i = 0; i < idleJoints.Length; i++)
		{
			Vector3 expected = ComputeConnectedAnchorFromTransforms(idleJoints[i]);
			Assert.That(Vector3.Distance(idleJoints[i].connectedAnchor, expected), Is.LessThan(0.005f),
				$"{idleJoints[i].name} connected anchor must match restored pose");
		}
	}

	[UnityTest]
	public IEnumerator SteadyStateRootSyncAndSoftSpringTick_DoNotAllocate()
	{
		GameObject unit = SpawnPrefabUnit(new Vector3(0f, 10f, 0f), "RagdollAllocUnit");
		yield return null;
		yield return null;
		UnitRagdollController ragdoll = unit.GetComponentInChildren<UnitRagdollController>(true);
		Vector3 gravityBefore = Physics.gravity;
		Physics.gravity = Vector3.zero;

		ragdoll.SyncRootTransformToRootBone();
		ragdoll.SyncRootTransformToRootBone();
		long syncBefore = System.GC.GetAllocatedBytesForCurrentThread();
		var syncWatch = Stopwatch.StartNew();
		for (int i = 0; i < 2000; i++)
			ragdoll.SyncRootTransformToRootBone();
		syncWatch.Stop();
		long syncAllocated = System.GC.GetAllocatedBytesForCurrentThread() - syncBefore;

		foreach (MonoBehaviour behaviour in unit.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (behaviour != ragdoll && behaviour.enabled)
				behaviour.enabled = false;
		}

		ragdoll.SetRagdollActive(true);
		Rigidbody hips = FindDeepChild(unit.transform, "Hips").GetComponent<Rigidbody>();
		hips.angularVelocity = new Vector3(0f, 3f, 3f);
		MethodInfo method = typeof(UnitRagdollController).GetMethod(
			"UpdateSoftJointSprings", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.That(method, Is.Not.Null, "UpdateSoftJointSprings not found");
		var tick = (System.Action)System.Delegate.CreateDelegate(typeof(System.Action), ragdoll, method);
		tick();
		tick();
		long tickBefore = System.GC.GetAllocatedBytesForCurrentThread();
		var tickWatch = Stopwatch.StartNew();
		for (int i = 0; i < 2000; i++)
			tick();
		tickWatch.Stop();
		long tickAllocated = System.GC.GetAllocatedBytesForCurrentThread() - tickBefore;
		Physics.gravity = gravityBefore;

		UnityEngine.Debug.Log(
			$"[RagdollPerf] SyncRoot x2000={syncWatch.Elapsed.TotalMilliseconds:F2}ms " +
			$"({syncWatch.Elapsed.TotalMilliseconds / 2f:F2}us/call) alloc={syncAllocated}B; " +
			$"SoftSpringTick x2000={tickWatch.Elapsed.TotalMilliseconds:F2}ms " +
			$"({tickWatch.Elapsed.TotalMilliseconds / 2f:F2}us/tick) alloc={tickAllocated}B");
		Assert.That(syncAllocated, Is.EqualTo(0L), "root sync must not allocate in steady state");
		Assert.That(tickAllocated, Is.EqualTo(0L), "soft spring tick must not allocate");
	}

	private void BeginAutoSyncOffTest()
	{
		if (m_AutoSyncOverridden)
			return;
		m_PreviousAutoSyncTransforms = Physics.autoSyncTransforms;
		Physics.autoSyncTransforms = false;
		m_AutoSyncOverridden = true;
	}

	private static void PoseAnimatedUnitForTest(GameObject _unit, float _phase)
	{
		Animator[] animators = _unit.GetComponentsInChildren<Animator>(true);
		for (int i = 0; i < animators.Length; i++)
			animators[i].enabled = false;

		Transform hips = FindDeepChild(_unit.transform, "Hips");
		Assert.That(hips, Is.Not.Null, "unit has no Hips");
		hips.localPosition += new Vector3(0.05f + _phase * 0.01f, -0.02f, 0.05f);
		hips.localRotation *= Quaternion.Euler(10f + _phase * 2f, 28f + _phase * 3f, 8f);
		ShiftBoneForTest(_unit, "Spine_01", new Vector3(0f, 0.01f, -0.01f));
		ShiftBoneForTest(_unit, "Shoulder_L", new Vector3(0.01f, -0.01f, 0.02f));
		ShiftBoneForTest(_unit, "Elbow_R", new Vector3(-0.01f, 0f, 0.01f));
		ShiftBoneForTest(_unit, "LowerLeg_L", new Vector3(0f, 0.012f, 0f));
		RotateBoneForTest(_unit, "Spine_01", new Vector3(0f, 0f, 6f + _phase));
		RotateBoneForTest(_unit, "Spine_02", new Vector3(0f, 0f, -5f));
		RotateBoneForTest(_unit, "Spine_03", new Vector3(0f, 0f, 4f));
		RotateBoneForTest(_unit, "Neck", new Vector3(4f, 0f, 0f));
		RotateBoneForTest(_unit, "Head", new Vector3(6f, 0f, 0f));
		RotateBoneForTest(_unit, "Shoulder_L", new Vector3(0f, -6f, 0f));
		RotateBoneForTest(_unit, "Shoulder_R", new Vector3(0f, -6f, 0f));
		RotateBoneForTest(_unit, "Elbow_L", new Vector3(0f, 0f, -10f));
		RotateBoneForTest(_unit, "Elbow_R", new Vector3(0f, 0f, -10f));
		RotateBoneForTest(_unit, "UpperLeg_L", new Vector3(0f, -5f, 0f));
		RotateBoneForTest(_unit, "UpperLeg_R", new Vector3(0f, -5f, 0f));
		RotateBoneForTest(_unit, "LowerLeg_L", new Vector3(0f, 0f, -10f));
		RotateBoneForTest(_unit, "LowerLeg_R", new Vector3(0f, 0f, -10f));
		RotateBoneForTest(_unit, "Hand_L", new Vector3(6f, 0f, 0f));
		RotateBoneForTest(_unit, "Hand_R", new Vector3(6f, 0f, 0f));
	}

	private static void PoseProceduralLimbsForTest(GameObject _unit, float _phase)
	{
		Animator[] animators = _unit.GetComponentsInChildren<Animator>(true);
		for (int i = 0; i < animators.Length; i++)
			animators[i].enabled = false;

		RotateBoneForTest(_unit, "Spine_01", new Vector3(0f, 0f, 7f + _phase));
		RotateBoneForTest(_unit, "Spine_02", new Vector3(0f, 12f, 4f));
		RotateBoneForTest(_unit, "Spine_03", new Vector3(0f, 8f, 6f));
		RotateBoneForTest(_unit, "Neck", new Vector3(4f, 0f, 0f));
		RotateBoneForTest(_unit, "Head", new Vector3(6f, 0f, 0f));
		RotateBoneForTest(_unit, "Shoulder_L", new Vector3(20f, -12f, 5f));
		RotateBoneForTest(_unit, "Shoulder_R", new Vector3(20f, -12f, 5f));
		RotateBoneForTest(_unit, "Elbow_L", new Vector3(0f, 0f, -30f));
		RotateBoneForTest(_unit, "Elbow_R", new Vector3(0f, 0f, -25f));
		RotateBoneForTest(_unit, "Hand_L", new Vector3(15f, 0f, 0f));
		RotateBoneForTest(_unit, "Hand_R", new Vector3(15f, 0f, 0f));
	}

	private static void ShiftBoneForTest(GameObject _unit, string _boneName, Vector3 _localDelta)
	{
		Transform bone = FindDeepChild(_unit.transform, _boneName);
		Assert.That(bone, Is.Not.Null, "missing bone " + _boneName);
		bone.localPosition += _localDelta;
	}

	private static void RotateBoneForTest(GameObject _unit, string _boneName, Vector3 _eulerDelta)
	{
		Transform bone = FindDeepChild(_unit.transform, _boneName);
		Assert.That(bone, Is.Not.Null, "missing bone " + _boneName);
		bone.localRotation *= Quaternion.Euler(_eulerDelta);
	}

	private static Collider[] GetActiveHitColliders(GameObject _unit)
	{
		UnitBodyHitZone[] zones = _unit.GetComponentsInChildren<UnitBodyHitZone>(true);
		var colliders = new List<Collider>(13);
		for (int i = 0; i < zones.Length; i++)
		{
			Collider collider = zones[i].GetComponent<Collider>();
			if (collider != null && collider.enabled && !collider.isTrigger)
				colliders.Add(collider);
		}

		return colliders.ToArray();
	}

	private static Vector3 ColliderWorldCenter(Collider _collider)
	{
		if (_collider is BoxCollider box)
			return box.transform.TransformPoint(box.center);
		if (_collider is SphereCollider sphere)
			return sphere.transform.TransformPoint(sphere.center);
		if (_collider is CapsuleCollider capsule)
			return capsule.transform.TransformPoint(capsule.center);
		return _collider.bounds.center;
	}

	private static Vector3 ComputeConnectedAnchorFromTransforms(CharacterJoint _joint)
	{
		Rigidbody body = _joint.GetComponent<Rigidbody>();
		Rigidbody connected = _joint.connectedBody;
		Assert.That(body, Is.Not.Null, $"{_joint.name} missing body");
		Assert.That(connected, Is.Not.Null, $"{_joint.name} missing connected body");
		Vector3 worldAnchor = body.transform.rotation * _joint.anchor + body.transform.position;
		return Quaternion.Inverse(connected.transform.rotation) * (worldAnchor - connected.transform.position);
	}

	private GameObject SpawnPrefabUnit(Vector3 _position, string _name)
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(c_UnitPrefabPath);
		Assert.That(prefab, Is.Not.Null, "Unit.prefab is missing");
		GameObject instance = Object.Instantiate(prefab, _position, Quaternion.identity);
		instance.name = _name;
		instance.SetActive(true);
		m_Spawned.Add(instance);
		return instance;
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
