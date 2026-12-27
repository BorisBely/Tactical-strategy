using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// Stage 1 cover-size measurement: samples stand/crouch base idle with Aiming, HipFire
/// and the new overhead hold clips. Values are root-relative (unit root at ground y=0).
/// </summary>
[Category("Long")]
public sealed class CoverPoseMeasurementPlayModeTests
{
	private const int c_SettleSteps = 10;
	private const int c_SampleCount = 6;
	private const float c_AnimatorStepSeconds = 0.05f;
	private const float c_SampleStepSeconds = 0.25f;

	private readonly List<GameObject> m_Spawned = new List<GameObject>(2);

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		LogAssert.ignoreFailingMessages = true;
		m_Spawned.Clear();
		yield return AIUnitPlayModeTestKit.LoadArena();
	}

	[UnityTearDown]
	public IEnumerator TearDown()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			if (m_Spawned[i] != null)
				Object.Destroy(m_Spawned[i]);
		}

		m_Spawned.Clear();
		AIUnitPlayModeTestKit.DestroyAll();
		yield return null;
		LogAssert.ignoreFailingMessages = false;
	}

	[UnityTest]
	public IEnumerator Measure_StandCrouch_AimingHipFireOverhead_MatchesCoverSpec()
	{
		yield return RunMeasurements();
	}

	[UnityTest]
	public IEnumerator Measure_CrouchHide_LowHidePose_MatchesCoverSpec()
	{
		yield return RunCrouchHideMeasurement();
	}

	private IEnumerator RunMeasurements()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity, "CoverMeasureUnit");
		m_Spawned.Add(unit);
		yield return null;
		yield return null;

		DisableGameplayDrivers(unit);
		unit.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
		yield return null;

		Animator animator = unit.GetComponentInChildren<Animator>(true);
		Assert.That(animator, Is.Not.Null, "Measure unit has no Animator");
		animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
		animator.enabled = true;
		int holdLayer = animator.GetLayerIndex(UnitEquippedWeaponPose.WeaponHoldLayerName);
		Assert.That(holdLayer, Is.GreaterThanOrEqualTo(0), "Animator has no WeaponHold layer");
		Debug.Log("[CoverMeasure] animator enabled=" + animator.enabled +
			" culling=" + animator.cullingMode +
			" controller=" + (animator.runtimeAnimatorController != null ? animator.runtimeAnimatorController.name : "null") +
			" avatar=" + (animator.avatar != null ? animator.avatar.name : "null") +
			" layers=" + animator.layerCount +
			" holdLayer=" + holdLayer);

		UnitEquipment equipment = unit.GetComponentInChildren<UnitEquipment>(true);
		EquippedWeapon equipped = equipment != null ? equipment.EquippedWeapon : null;
		Assert.That(equipped, Is.Not.Null, "Measure unit has no equipped weapon");
		Assert.That(equipped.FireOriginTransform, Is.Not.Null, "Equipped weapon has no fire origin");
		Transform hand = FindDeep(unit.transform, "Hand_R");
		Assert.That(hand, Is.Not.Null, "Measure unit has no Hand_R bone");
		UnitObservationSource observation = unit.GetComponentInChildren<UnitObservationSource>(true);
		Assert.That(observation, Is.Not.Null, "Measure unit has no UnitObservationSource");
		UnitBodyHitZone[] zones = unit.GetComponentsInChildren<UnitBodyHitZone>(true);
		Assert.That(zones.Length, Is.GreaterThan(0), "Measure unit has no body hit zones");

		string weaponName = equipment.EquippedDefinition != null ? equipment.EquippedDefinition.name : "unknown";
		Debug.Log("[CoverMeasure] weapon=" + weaponName + " root=" + unit.transform.position);

		yield return MeasurePose(
			animator,
			holdLayer,
			unit.transform,
			equipped,
			hand,
			observation,
			zones,
			"Stand_Aiming",
			0,
			"Stand_Aim_Idle",
			"Aiming",
			ArenaCoverSpec.StandAimingMuzzleHeight,
			ArenaCoverSpec.StandAimingSightHeight,
			ArenaCoverSpec.StandBodyTopHeight);
		yield return MeasurePose(
			animator,
			holdLayer,
			unit.transform,
			equipped,
			hand,
			observation,
			zones,
			"Stand_HipFire",
			0,
			"Stand_Aim_Idle",
			"HipFire",
			ArenaCoverSpec.StandHipFireMuzzleHeight,
			ArenaCoverSpec.StandHipFireSightHeight,
			ArenaCoverSpec.StandBodyTopHeight);
		yield return MeasurePose(
			animator,
			holdLayer,
			unit.transform,
			equipped,
			hand,
			observation,
			zones,
			"Stand_Overhead",
			0,
			"Stand_Aim_Idle",
			"Overhead",
			ArenaCoverSpec.StandOverheadMuzzleHeight,
			ArenaCoverSpec.StandOverheadSightHeight,
			ArenaCoverSpec.StandOverheadTopHeight);
		yield return MeasurePose(
			animator,
			holdLayer,
			unit.transform,
			equipped,
			hand,
			observation,
			zones,
			"Crouch_Aiming",
			1,
			"RifleCrouch_Idle_Ready",
			"Crouch_Aiming",
			ArenaCoverSpec.CrouchAimingMuzzleHeight,
			ArenaCoverSpec.CrouchAimingSightHeight,
			ArenaCoverSpec.CrouchBodyTopHeight);
		yield return MeasurePose(
			animator,
			holdLayer,
			unit.transform,
			equipped,
			hand,
			observation,
			zones,
			"Crouch_HipFire",
			1,
			"RifleCrouch_Idle_Ready",
			"Crouch_HipFire",
			ArenaCoverSpec.CrouchHipFireMuzzleHeight,
			ArenaCoverSpec.CrouchHipFireSightHeight,
			ArenaCoverSpec.CrouchBodyTopHeight);
		yield return MeasurePose(
			animator,
			holdLayer,
			unit.transform,
			equipped,
			hand,
			observation,
			zones,
			"Crouch_Overhead",
			1,
			"RifleCrouch_Idle_Ready",
			"Crouch_Overhead",
			ArenaCoverSpec.CrouchOverheadMuzzleHeight,
			ArenaCoverSpec.CrouchOverheadSightHeight,
			ArenaCoverSpec.CrouchOverheadTopHeight);
	}

	private IEnumerator RunCrouchHideMeasurement()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity, "CoverHideMeasureUnit");
		m_Spawned.Add(unit);
		yield return null;
		yield return null;

		DisableGameplayDrivers(unit);
		unit.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
		yield return null;

		Animator animator = unit.GetComponentInChildren<Animator>(true);
		Assert.That(animator, Is.Not.Null, "Measure unit has no Animator");
		animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
		animator.enabled = true;
		int hideLayer = animator.GetLayerIndex(CoverHidePose.LayerName);
		Assert.That(hideLayer, Is.GreaterThanOrEqualTo(0), "Animator has no CoverHide layer");

		UnitEquipment equipment = unit.GetComponentInChildren<UnitEquipment>(true);
		EquippedWeapon equipped = equipment != null ? equipment.EquippedWeapon : null;
		Assert.That(equipped, Is.Not.Null, "Measure unit has no equipped weapon");
		Assert.That(equipped.FireOriginTransform, Is.Not.Null, "Equipped weapon has no fire origin");
		Transform hand = FindDeep(unit.transform, "Hand_R");
		Assert.That(hand, Is.Not.Null, "Measure unit has no Hand_R bone");
		Transform leftHand = FindDeep(unit.transform, "Hand_L");
		Assert.That(leftHand, Is.Not.Null, "Measure unit has no Hand_L bone");
		UnitObservationSource observation = unit.GetComponentInChildren<UnitObservationSource>(true);
		Assert.That(observation, Is.Not.Null, "Measure unit has no UnitObservationSource");
		UnitBodyHitZone[] zones = unit.GetComponentsInChildren<UnitBodyHitZone>(true);
		Assert.That(zones.Length, Is.GreaterThan(0), "Measure unit has no body hit zones");

		animator.SetFloat("NavSpeed", 0f);
		animator.SetFloat("NavStrafe", 0f);
		animator.SetFloat("NavForward", 1f);
		animator.SetInteger("LocomotionTier", 0);
		animator.SetFloat("LocomotionTierBlend", 0f);
		animator.SetInteger("Stance", 1);
		animator.SetFloat("StanceBlend", 1f);
		animator.SetInteger("WeaponMode", 0);
		animator.SetBool("WeaponReady", false);
		animator.SetInteger("WeaponStandIdle", 0);
		animator.SetFloat("AimPitch", 0f);
		animator.SetFloat("AimTorsoPitch", 0f);
		animator.SetLayerWeight(0, 1f);
		animator.SetLayerWeight(hideLayer, 1f);
		animator.CrossFadeInFixedTime(CoverHidePose.StateName, 0f, hideLayer, 0f);
		for (int i = 0; i < c_SettleSteps; i++)
			animator.Update(c_AnimatorStepSeconds);

		AnimatorStateInfo hideInfo = animator.GetCurrentAnimatorStateInfo(hideLayer);
		Debug.Log("[CoverMeasure] stateCheck pose=Crouch_Hide hideLayer=" + hideLayer +
			" ok=" + hideInfo.IsName(CoverHidePose.StateName) +
			" weight=" + animator.GetLayerWeight(hideLayer).ToString("F2"));

		float minMuzzleY = float.MaxValue;
		float maxMuzzleY = float.MinValue;
		float sumMuzzleY = 0f;
		float minEyeY = float.MaxValue;
		float maxEyeY = float.MinValue;
		float minHeadTop = float.MaxValue;
		float maxHeadTop = float.MinValue;
		float minSightY = float.MaxValue;
		float maxSightY = float.MinValue;
		float minHandY = float.MaxValue;
		float maxHandY = float.MinValue;
		float minLeftHandY = float.MaxValue;
		float maxLeftHandY = float.MinValue;
		Vector3 minMuzzleLocal = Vector3.zero;
		Vector3 maxMuzzleLocal = Vector3.zero;

		for (int s = 0; s < c_SampleCount; s++)
		{
			Physics.SyncTransforms();
			Vector3 rootPosition = unit.transform.position;
			Vector3 muzzleLocal = unit.transform.InverseTransformPoint(equipped.FireOriginTransform.position);
			float muzzleY = muzzleLocal.y;
			sumMuzzleY += muzzleY;
			if (muzzleY < minMuzzleY)
			{
				minMuzzleY = muzzleY;
				minMuzzleLocal = muzzleLocal;
			}

			if (muzzleY > maxMuzzleY)
			{
				maxMuzzleY = muzzleY;
				maxMuzzleLocal = muzzleLocal;
			}

			Vector3 eyeLocal = unit.transform.InverseTransformPoint(observation.GetEyeWorldPosition());
			float eyeY = eyeLocal.y;
			if (eyeY < minEyeY) minEyeY = eyeY;
			if (eyeY > maxEyeY) maxEyeY = eyeY;

			float headTop = 0f;
			for (int z = 0; z < zones.Length; z++)
			{
				UnitBodyHitZone zone = zones[z];
				if (zone == null || zone.VisionCollider == null || !zone.VisionCollider.enabled)
					continue;
				float top = zone.VisionCollider.bounds.max.y - rootPosition.y;
				if (top > headTop)
					headTop = top;
			}

			if (headTop < minHeadTop) minHeadTop = headTop;
			if (headTop > maxHeadTop) maxHeadTop = headTop;

			float sightY = 0f;
			Transform sight = equipped.SightPivotTransform;
			if (sight != null)
				sightY = unit.transform.InverseTransformPoint(sight.position).y;
			if (sightY < minSightY) minSightY = sightY;
			if (sightY > maxSightY) maxSightY = sightY;

			float handY = unit.transform.InverseTransformPoint(hand.position).y;
			if (handY < minHandY) minHandY = handY;
			if (handY > maxHandY) maxHandY = handY;
			float leftHandY = unit.transform.InverseTransformPoint(leftHand.position).y;
			if (leftHandY < minLeftHandY) minLeftHandY = leftHandY;
			if (leftHandY > maxLeftHandY) maxLeftHandY = leftHandY;
			animator.Update(c_SampleStepSeconds);
		}

		float meanMuzzleY = sumMuzzleY / c_SampleCount;
		float meanSightY = (minSightY + maxSightY) * 0.5f;
		Debug.Log(
			"[CoverMeasure] pose=Crouch_Hide" +
			" muzzleY(min/mean/max)=" + minMuzzleY.ToString("F3") + "/" + meanMuzzleY.ToString("F3") + "/" + maxMuzzleY.ToString("F3") +
			" muzzleLocalMin=" + minMuzzleLocal.ToString("F3") +
			" muzzleLocalMax=" + maxMuzzleLocal.ToString("F3") +
			" eyeY(min/max)=" + minEyeY.ToString("F3") + "/" + maxEyeY.ToString("F3") +
			" headTop(min/max)=" + minHeadTop.ToString("F3") + "/" + maxHeadTop.ToString("F3") +
			" sightY(min/max)=" + minSightY.ToString("F3") + "/" + maxSightY.ToString("F3") +
			" handRY(min/max)=" + minHandY.ToString("F3") + "/" + maxHandY.ToString("F3") +
			" handLY(min/max)=" + minLeftHandY.ToString("F3") + "/" + maxLeftHandY.ToString("F3"));

		float tolerance = ArenaCoverSpec.MeasurementToleranceMeters;
		Assert.That(meanMuzzleY, Is.EqualTo(ArenaCoverSpec.CrouchHideMuzzleHeight).Within(tolerance), "Crouch_Hide muzzle height mismatch");
		Assert.That(meanSightY, Is.EqualTo(ArenaCoverSpec.CrouchHideSightHeight).Within(tolerance), "Crouch_Hide sight height mismatch");
		Assert.That(maxHeadTop, Is.EqualTo(ArenaCoverSpec.CrouchHideTopHeight).Within(tolerance), "Crouch_Hide top height mismatch");
		Assert.That(maxHeadTop, Is.LessThan(ArenaCoverSpec.CrouchBodyTopHeight), "Crouch_Hide lowers the body vs regular crouch");
		Assert.That(minLeftHandY, Is.GreaterThan(0.05f), "Crouch_Hide left hand must be measured");
		Assert.That(minHandY, Is.GreaterThan(0.05f), "Crouch_Hide right hand must be measured");
		float meanLeftHandY = (minLeftHandY + maxLeftHandY) * 0.5f;
		float meanRightHandY = (minHandY + maxHandY) * 0.5f;
		Assert.That(meanLeftHandY, Is.EqualTo(ArenaCoverSpec.CrouchHideLeftHandHeight).Within(tolerance),
			"Crouch_Hide left hand height mismatch");
		Assert.That(meanRightHandY, Is.EqualTo(ArenaCoverSpec.CrouchHideRightHandHeight).Within(tolerance),
			"Crouch_Hide right hand height mismatch");

		int armsLayer = animator.GetLayerIndex(CoverHidePose.ArmsLayerName);
		Assert.That(armsLayer, Is.GreaterThanOrEqualTo(0), "Animator has no CoverHideArms layer");
		int holdLayer = animator.GetLayerIndex(UnitEquippedWeaponPose.WeaponHoldLayerName);
		if (holdLayer >= 0)
			animator.SetLayerWeight(holdLayer, 0f);
		animator.SetLayerWeight(hideLayer, 1f);
		animator.SetLayerWeight(armsLayer, 1f);
		animator.CrossFadeInFixedTime(CoverHidePose.ArmsCrouchHighReadyStateName, 0f, armsLayer, 0f);
		for (int i = 0; i < c_SettleSteps; i++)
			animator.Update(c_AnimatorStepSeconds);

		float compositeMinRightHandY = float.MaxValue;
		float compositeMaxRightHandY = float.MinValue;
		float compositeMinLeftHandY = float.MaxValue;
		float compositeMaxLeftHandY = float.MinValue;
		for (int s = 0; s < c_SampleCount; s++)
		{
			Physics.SyncTransforms();
			float rightY = unit.transform.InverseTransformPoint(hand.position).y;
			if (rightY < compositeMinRightHandY) compositeMinRightHandY = rightY;
			if (rightY > compositeMaxRightHandY) compositeMaxRightHandY = rightY;
			float leftY = unit.transform.InverseTransformPoint(leftHand.position).y;
			if (leftY < compositeMinLeftHandY) compositeMinLeftHandY = leftY;
			if (leftY > compositeMaxLeftHandY) compositeMaxLeftHandY = leftY;
			animator.Update(c_SampleStepSeconds);
		}

		Debug.Log(
			"[CoverMeasure] pose=Crouch_Hide+HighReadyArms" +
			" handRY(min/max)=" + compositeMinRightHandY.ToString("F3") + "/" + compositeMaxRightHandY.ToString("F3") +
			" handLY(min/max)=" + compositeMinLeftHandY.ToString("F3") + "/" + compositeMaxLeftHandY.ToString("F3"));
		Assert.That(compositeMinRightHandY, Is.GreaterThan(0.05f), "composite right hand measured");
		Assert.That(compositeMinLeftHandY, Is.GreaterThan(0.05f), "composite left hand measured");
		float compositeMeanRightHandY = (compositeMinRightHandY + compositeMaxRightHandY) * 0.5f;
		float compositeMeanLeftHandY = (compositeMinLeftHandY + compositeMaxLeftHandY) * 0.5f;
		Assert.That(compositeMeanRightHandY, Is.EqualTo(ArenaCoverSpec.CrouchHideHighReadyRightHandHeight).Within(tolerance),
			"composite Hide high-ready right hand height mismatch");
		Assert.That(compositeMeanLeftHandY, Is.EqualTo(ArenaCoverSpec.CrouchHideHighReadyLeftHandHeight).Within(tolerance),
			"composite Hide high-ready left hand height mismatch");

		AnimatorHandIk handIk = unit.GetComponentInChildren<AnimatorHandIk>(true);
		UnitEquippedWeaponPose equippedPose = unit.GetComponentInChildren<UnitEquippedWeaponPose>(true);
		Assert.That(handIk, Is.Not.Null, "Measure unit has no AnimatorHandIk");
		Assert.That(equippedPose, Is.Not.Null, "Measure unit has no UnitEquippedWeaponPose");
		equippedPose.SetCoverHidden(true);
		handIk.enabled = true;
		float ikWait = 0f;
		while ((handIk.CurrentLeftIkWeight < 0.85f || handIk.CurrentRightIkWeight > 0.02f) && ikWait < 2f)
		{
			ikWait += Time.deltaTime;
			yield return null;
		}

		float ikMinRightHandY = float.MaxValue;
		float ikMaxRightHandY = float.MinValue;
		float ikMinLeftHandY = float.MaxValue;
		float ikMaxLeftHandY = float.MinValue;
		for (int s = 0; s < c_SampleCount; s++)
		{
			Physics.SyncTransforms();
			float rightY = unit.transform.InverseTransformPoint(hand.position).y;
			if (rightY < ikMinRightHandY) ikMinRightHandY = rightY;
			if (rightY > ikMaxRightHandY) ikMaxRightHandY = rightY;
			float leftY = unit.transform.InverseTransformPoint(leftHand.position).y;
			if (leftY < ikMinLeftHandY) ikMinLeftHandY = leftY;
			if (leftY > ikMaxLeftHandY) ikMaxLeftHandY = leftY;
			yield return null;
		}

		Debug.Log(
			"[CoverMeasure] pose=Crouch_Hide+HighReadyArms+LeftIk" +
			" handRY(min/max)=" + ikMinRightHandY.ToString("F3") + "/" + ikMaxRightHandY.ToString("F3") +
			" handLY(min/max)=" + ikMinLeftHandY.ToString("F3") + "/" + ikMaxLeftHandY.ToString("F3") +
			" leftIkWeight=" + handIk.CurrentLeftIkWeight.ToString("F2") +
			" rightIkWeight=" + handIk.CurrentRightIkWeight.ToString("F2"));
		Assert.That(handIk.CurrentLeftIkWeight, Is.GreaterThan(0.8f), "composite Hide left hand IK must be active");
		Assert.That(handIk.CurrentRightIkWeight, Is.LessThan(0.02f), "composite Hide right IK must stay off");
		Assert.That(ikMinLeftHandY, Is.GreaterThan(0.05f), "composite Hide left hand measured");
		Assert.That(ikMinRightHandY, Is.GreaterThan(0.05f), "composite Hide right hand measured");
		yield break;
	}

	private static void DisableGameplayDrivers(GameObject _unit)
	{
		Disable<UnitAIController>(_unit);
		Disable<AnimatorHandIk>(_unit);
		Disable<UnitWeaponReadyHandsLayer>(_unit);
		Disable<UnitEquippedWeaponPose>(_unit);
		Disable<UnitAnimatorWeaponMode>(_unit);
		Disable<UnitAnimatorStance>(_unit);
		Disable<UnitSpineHorizontalAim>(_unit);
		Disable<UnitSpineLean>(_unit);
		Disable<UnitWeaponAiming>(_unit);
		Disable<UnitNavLocomotionDriver>(_unit);
		Disable<UnitClickToMove>(_unit);

		UnityEngine.AI.NavMeshAgent agent = _unit.GetComponentInChildren<UnityEngine.AI.NavMeshAgent>(true);
		if (agent != null)
			agent.enabled = false;
	}

	private static void Disable<T>(GameObject _unit) where T : Behaviour
	{
		T[] behaviours = _unit.GetComponentsInChildren<T>(true);
		for (int i = 0; i < behaviours.Length; i++)
		{
			if (behaviours[i] != null)
				behaviours[i].enabled = false;
		}
	}

	private static IEnumerator MeasurePose(
		Animator _animator,
		int _holdLayer,
		Transform _root,
		EquippedWeapon _equipped,
		Transform _hand,
		UnitObservationSource _observation,
		UnitBodyHitZone[] _zones,
		string _label,
		int _stance,
		string _baseLeafState,
		string _holdState,
		float _expectedMuzzleHeight,
		float _expectedSightHeight,
		float _expectedTopHeight)
	{
		_animator.SetFloat("NavSpeed", 0f);
		_animator.SetFloat("NavStrafe", 0f);
		_animator.SetFloat("NavForward", 1f);
		_animator.SetInteger("LocomotionTier", 0);
		_animator.SetFloat("LocomotionTierBlend", 0f);
		_animator.SetInteger("Stance", _stance);
		_animator.SetFloat("StanceBlend", _stance);
		_animator.SetInteger("WeaponMode", 0);
		_animator.SetBool("WeaponReady", true);
		_animator.SetInteger("WeaponStandIdle", 0);
		_animator.SetFloat("AimPitch", 0f);
		_animator.SetFloat("AimTorsoPitch", 0f);

		// Use the same qualified paths as UnitPoseResolver / UnitAnimatorWeaponMode.
		string basePath = _stance == 1
			? "Base Layer.Rifle_Crouch." + _baseLeafState
			: "Base Layer.Rifle_Standing." + _baseLeafState;
		_animator.CrossFadeInFixedTime(basePath, 0f, 0, 0f);
		_animator.SetLayerWeight(_holdLayer, 1f);
		_animator.CrossFadeInFixedTime(_holdState, 0f, _holdLayer, 0f);

		for (int i = 0; i < c_SettleSteps; i++)
			_animator.Update(c_AnimatorStepSeconds);

		AnimatorStateInfo baseInfo = _animator.GetCurrentAnimatorStateInfo(0);
		AnimatorStateInfo holdInfo = _animator.GetCurrentAnimatorStateInfo(_holdLayer);
		Debug.Log(
			"[CoverMeasure] stateCheck pose=" + _label +
			" baseOk=" + baseInfo.IsName(basePath) +
			" baseHash=" + baseInfo.fullPathHash +
			" holdOk=" + holdInfo.IsName(_holdState) +
			" holdHash=" + holdInfo.fullPathHash +
			" holdWeight=" + _animator.GetLayerWeight(_holdLayer).ToString("F2"));

		float minMuzzleY = float.MaxValue;
		float maxMuzzleY = float.MinValue;
		float sumMuzzleY = 0f;
		float minEyeY = float.MaxValue;
		float maxEyeY = float.MinValue;
		float minHeadTop = float.MaxValue;
		float maxHeadTop = float.MinValue;
		float minSightY = float.MaxValue;
		float maxSightY = float.MinValue;
		float minHandY = float.MaxValue;
		float maxHandY = float.MinValue;
		Vector3 minMuzzleLocal = Vector3.zero;
		Vector3 maxMuzzleLocal = Vector3.zero;
		float minMuzzleYSeen = float.MaxValue;

		for (int s = 0; s < c_SampleCount; s++)
		{
			Physics.SyncTransforms();
			Vector3 rootPosition = _root.position;
			Vector3 muzzleLocal = _root.InverseTransformPoint(_equipped.FireOriginTransform.position);
			float muzzleY = muzzleLocal.y;
			sumMuzzleY += muzzleY;
			if (muzzleY < minMuzzleY)
			{
				minMuzzleY = muzzleY;
				minMuzzleLocal = muzzleLocal;
				minMuzzleYSeen = muzzleY;
			}

			if (muzzleY > maxMuzzleY)
			{
				maxMuzzleY = muzzleY;
				maxMuzzleLocal = muzzleLocal;
			}

			Vector3 eyeLocal = _root.InverseTransformPoint(_observation.GetEyeWorldPosition());
			float eyeY = eyeLocal.y;
			if (eyeY < minEyeY) minEyeY = eyeY;
			if (eyeY > maxEyeY) maxEyeY = eyeY;

			float headTop = 0f;
			for (int z = 0; z < _zones.Length; z++)
			{
				UnitBodyHitZone zone = _zones[z];
				if (zone == null || zone.VisionCollider == null || !zone.VisionCollider.enabled)
					continue;
				float top = zone.VisionCollider.bounds.max.y - rootPosition.y;
				if (top > headTop)
					headTop = top;
			}

			if (headTop < minHeadTop) minHeadTop = headTop;
			if (headTop > maxHeadTop) maxHeadTop = headTop;

			float sightY = 0f;
			Transform sight = _equipped.SightPivotTransform;
			if (sight != null)
				sightY = _root.InverseTransformPoint(sight.position).y;
			if (sightY < minSightY) minSightY = sightY;
			if (sightY > maxSightY) maxSightY = sightY;

			float handY = _root.InverseTransformPoint(_hand.position).y;
			if (handY < minHandY) minHandY = handY;
			if (handY > maxHandY) maxHandY = handY;

			_animator.Update(c_SampleStepSeconds);
		}

		float meanMuzzleY = sumMuzzleY / c_SampleCount;
		float meanSightY = (minSightY + maxSightY) * 0.5f;
		float topY = maxHeadTop;
		Debug.Log(
			"[CoverMeasure] pose=" + _label +
			" stance=" + _stance +
			" base=" + _baseLeafState +
			" hold=" + _holdState +
			" muzzleY(min/mean/max)=" + minMuzzleY.ToString("F3") + "/" + meanMuzzleY.ToString("F3") + "/" + maxMuzzleY.ToString("F3") +
			" muzzleLocalMin=" + minMuzzleLocal.ToString("F3") +
			" muzzleLocalMax=" + maxMuzzleLocal.ToString("F3") +
			" eyeY(min/max)=" + minEyeY.ToString("F3") + "/" + maxEyeY.ToString("F3") +
			" headTop(min/max)=" + minHeadTop.ToString("F3") + "/" + maxHeadTop.ToString("F3") +
			" sightY(min/max)=" + minSightY.ToString("F3") + "/" + maxSightY.ToString("F3") +
			" handRY(min/max)=" + minHandY.ToString("F3") + "/" + maxHandY.ToString("F3"));
		Assert.That(minMuzzleYSeen, Is.GreaterThan(0.05f), _label + " muzzle height is not above ground");
		float tolerance = ArenaCoverSpec.MeasurementToleranceMeters;
		Assert.That(meanMuzzleY, Is.EqualTo(_expectedMuzzleHeight).Within(tolerance),
			_label + " muzzle height mismatch");
		Assert.That(meanSightY, Is.EqualTo(_expectedSightHeight).Within(tolerance),
			_label + " sight height mismatch");
		Assert.That(topY, Is.EqualTo(_expectedTopHeight).Within(tolerance),
			_label + " body/arms top height mismatch");
		Assert.That(maxEyeY, Is.EqualTo(ArenaCoverSpec.ObservationEyeHeight).Within(0.01f),
			_label + " observation eye height mismatch");
		if (_label == "Crouch_Aiming")
		{
			float forward = (minMuzzleLocal.z + maxMuzzleLocal.z) * 0.5f;
			Assert.That(forward, Is.EqualTo(ArenaCoverSpec.CrouchAimingMuzzleForwardOffset).Within(tolerance),
				"Crouch_Aiming muzzle local forward offset mismatch");
		}

		yield break;
	}

	private static Transform FindDeep(Transform _root, string _name)
	{
		if (_root == null)
			return null;
		if (_root.name == _name)
			return _root;
		for (int i = 0; i < _root.childCount; i++)
		{
			Transform found = FindDeep(_root.GetChild(i), _name);
			if (found != null)
				return found;
		}

		return null;
	}
}
