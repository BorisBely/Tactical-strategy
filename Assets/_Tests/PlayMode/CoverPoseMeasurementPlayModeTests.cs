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
	public IEnumerator Measure_OverheadHide_OverheadPose_MatchesCoverSpec()
	{
		yield return RunOverheadHideMeasurement();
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
	}

	private IEnumerator RunOverheadHideMeasurement()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity, "CoverOverheadMeasureUnit");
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
		int armsLayer = animator.GetLayerIndex(CoverHidePose.ArmsLayerName);
		if (armsLayer >= 0)
			animator.SetLayerWeight(armsLayer, 0f);
		int holdLayer = animator.GetLayerIndex(UnitEquippedWeaponPose.WeaponHoldLayerName);
		if (holdLayer >= 0)
			animator.SetLayerWeight(holdLayer, 0f);
		animator.SetLayerWeight(hideLayer, 1f);
		animator.CrossFadeInFixedTime(CoverHidePose.OverheadStateName, 0f, hideLayer, 0f);
		for (int i = 0; i < c_SettleSteps; i++)
			animator.Update(c_AnimatorStepSeconds);

		AnimatorStateInfo hideInfo = animator.GetCurrentAnimatorStateInfo(hideLayer);
		Debug.Log("[CoverMeasure] stateCheck pose=Overhead hideLayer=" + hideLayer +
			" ok=" + hideInfo.IsName(CoverHidePose.OverheadStateName) +
			" weight=" + animator.GetLayerWeight(hideLayer).ToString("F2"));
		Assert.That(hideInfo.IsName(CoverHidePose.OverheadStateName), Is.True, "CoverHide layer must play Overhead");

		const int overheadSamples = 41;
		const float overheadStep = 0.05f;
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
		float minMuzzleX = float.MaxValue;
		float maxMuzzleX = float.MinValue;
		float minMuzzleZ = float.MaxValue;
		float maxMuzzleZ = float.MinValue;
		float sumMuzzleZ = 0f;

		for (int s = 0; s < overheadSamples; s++)
		{
			Physics.SyncTransforms();
			Vector3 rootPosition = unit.transform.position;
			Vector3 muzzleLocal = unit.transform.InverseTransformPoint(equipped.FireOriginTransform.position);
			float muzzleY = muzzleLocal.y;
			sumMuzzleY += muzzleY;
			if (muzzleY < minMuzzleY) minMuzzleY = muzzleY;
			if (muzzleY > maxMuzzleY) maxMuzzleY = muzzleY;
			if (muzzleLocal.x < minMuzzleX) minMuzzleX = muzzleLocal.x;
			if (muzzleLocal.x > maxMuzzleX) maxMuzzleX = muzzleLocal.x;
			if (muzzleLocal.z < minMuzzleZ) minMuzzleZ = muzzleLocal.z;
			if (muzzleLocal.z > maxMuzzleZ) maxMuzzleZ = muzzleLocal.z;
			sumMuzzleZ += muzzleLocal.z;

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
			animator.Update(overheadStep);
		}

		float meanMuzzleY = sumMuzzleY / overheadSamples;
		float meanSightY = (minSightY + maxSightY) * 0.5f;
		float meanMuzzleZ = sumMuzzleZ / overheadSamples;
		Debug.Log(
			"[CoverMeasure] pose=Overhead" +
			" muzzleY(min/mean/max)=" + minMuzzleY.ToString("F3") + "/" + meanMuzzleY.ToString("F3") + "/" + maxMuzzleY.ToString("F3") +
			" clearanceOver125(min/max)=" +
			(minMuzzleY - ArenaCoverSpec.StandingAimCoverHeight).ToString("F3") + "/" +
			(maxMuzzleY - ArenaCoverSpec.StandingAimCoverHeight).ToString("F3") +
			" muzzleLocalX(min/max)=" + minMuzzleX.ToString("F3") + "/" + maxMuzzleX.ToString("F3") +
			" muzzleLocalZ(min/mean/max)=" + minMuzzleZ.ToString("F3") + "/" + meanMuzzleZ.ToString("F3") + "/" + maxMuzzleZ.ToString("F3") +
			" eyeY(min/max)=" + minEyeY.ToString("F3") + "/" + maxEyeY.ToString("F3") +
			" headTop(min/max)=" + minHeadTop.ToString("F3") + "/" + maxHeadTop.ToString("F3") +
			" sightY(min/max)=" + minSightY.ToString("F3") + "/" + maxSightY.ToString("F3") +
			" handRY(min/max)=" + minHandY.ToString("F3") + "/" + maxHandY.ToString("F3") +
			" handLY(min/max)=" + minLeftHandY.ToString("F3") + "/" + maxLeftHandY.ToString("F3"));

		float tolerance = ArenaCoverSpec.MeasurementToleranceMeters;
		Assert.That(meanMuzzleY, Is.EqualTo(ArenaCoverSpec.StandingHideOverheadMuzzleHeight).Within(tolerance),
			"Overhead muzzle height mismatch");
		Assert.That(meanSightY, Is.EqualTo(ArenaCoverSpec.StandingHideOverheadSightHeight).Within(tolerance),
			"Overhead sight height mismatch");
		Assert.That(maxHeadTop, Is.EqualTo(ArenaCoverSpec.StandingHideOverheadTopHeight).Within(tolerance),
			"Overhead top height mismatch");
		Assert.That(meanMuzzleZ, Is.EqualTo(ArenaCoverSpec.StandingHideOverheadMuzzleForwardOffset).Within(tolerance),
			"Overhead muzzle forward offset mismatch");
		Assert.That(minHandY, Is.GreaterThan(0.05f), "Overhead right hand must be measured");
		Assert.That(minLeftHandY, Is.GreaterThan(0.05f), "Overhead left hand must be measured");
		float meanRightHandY = (minHandY + maxHandY) * 0.5f;
		float meanLeftHandY = (minLeftHandY + maxLeftHandY) * 0.5f;
		Assert.That(meanRightHandY, Is.EqualTo(ArenaCoverSpec.StandingHideOverheadRightHandHeight).Within(tolerance),
			"Overhead right hand height mismatch");
		Assert.That(meanLeftHandY, Is.EqualTo(ArenaCoverSpec.StandingHideOverheadLeftHandHeight).Within(tolerance),
			"Overhead left hand height mismatch");
		Assert.That(minMuzzleY - ArenaCoverSpec.StandingAimCoverHeight,
			Is.GreaterThanOrEqualTo(ArenaCoverSpec.StandingHideOverheadFireClearanceMeters),
			"blind fire clearance over the 1.25 cover must hold over the whole loop");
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
