using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class WeaponHoldSuppressionTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";
	private GameObject m_Template;
	private GameObject m_Spawned;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		SceneManager.LoadScene(k_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		m_Template = FindInActiveScene("ArmedUnitTemplate");
		Assert.That(m_Template, Is.Not.Null, "TestArena needs inactive ArmedUnitTemplate");
	}

	[TearDown]
	public void TearDown()
	{
		if (m_Spawned != null)
			Object.Destroy(m_Spawned);
		m_Spawned = null;
	}

	[UnityTest]
	public IEnumerator CrouchSwitch_UsesCrouchWeaponHoldState()
	{
		m_Spawned = Object.Instantiate(m_Template, Vector3.zero, Quaternion.identity);
		m_Spawned.name = "TestWeaponHoldStance";
		m_Spawned.SetActive(true);
		yield return null;
		yield return null;

		Animator animator = m_Spawned.GetComponentInChildren<Animator>(true);
		UnitAnimatorStance stance = m_Spawned.GetComponentInChildren<UnitAnimatorStance>(true);
		UnitWeaponReadyHandsLayer readyHands = m_Spawned.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		Assert.That(animator, Is.Not.Null, "unit has no Animator");
		Assert.That(stance, Is.Not.Null, "unit has no UnitAnimatorStance");
		Assert.That(readyHands, Is.Not.Null, "unit has no UnitWeaponReadyHandsLayer");

		int weaponHoldLayer = animator.GetLayerIndex(UnitEquippedWeaponPose.WeaponHoldLayerName);
		Assert.That(weaponHoldLayer, Is.GreaterThanOrEqualTo(0), "animator has no WeaponHold layer");

		readyHands.SetPoseModeWanted(WeaponPoseMode.HighReady, false);
		yield return WaitForWeaponHoldState(animator, weaponHoldLayer, UnitEquippedWeaponPose.HighReadyStateName);
		Assert.That(
			animator.GetCurrentAnimatorStateInfo(weaponHoldLayer).IsName(UnitEquippedWeaponPose.HighReadyStateName),
			Is.True,
			"standing unit must use the stand HighReady state");

		stance.RequestCrouch();
		yield return WaitForWeaponHoldState(animator, weaponHoldLayer, UnitEquippedWeaponPose.CrouchHighReadyStateName);
		Assert.That(
			animator.GetCurrentAnimatorStateInfo(weaponHoldLayer).IsName(UnitEquippedWeaponPose.CrouchHighReadyStateName),
			Is.True,
			"crouched unit must use the crouch HighReady state");

		stance.RequestStanding();
		yield return WaitForWeaponHoldState(animator, weaponHoldLayer, UnitEquippedWeaponPose.HighReadyStateName);
		Assert.That(
			animator.GetCurrentAnimatorStateInfo(weaponHoldLayer).IsName(UnitEquippedWeaponPose.HighReadyStateName),
			Is.True,
			"standing unit must return to the stand HighReady state");
	}

	private static IEnumerator WaitForWeaponHoldState(Animator _animator, int _layer, string _stateName)
	{
		float deadline = Time.realtimeSinceStartup + 3f;
		while (Time.realtimeSinceStartup < deadline)
		{
			if (!_animator.IsInTransition(_layer) &&
			    _animator.GetCurrentAnimatorStateInfo(_layer).IsName(_stateName))
				yield break;
			yield return null;
		}
	}

	[UnityTest]
	public IEnumerator DriverSeat_SuppressesWeaponHold_AndClearReleases()
	{
		m_Spawned = Object.Instantiate(m_Template, Vector3.zero, Quaternion.identity);
		m_Spawned.name = "TestWeaponHoldDriver";
		m_Spawned.SetActive(true);
		yield return null;
		yield return null;

		Animator animator = m_Spawned.GetComponentInChildren<Animator>(true);
		UnitEquippedWeaponPose equippedPose = m_Spawned.GetComponentInChildren<UnitEquippedWeaponPose>(true);
		Assert.That(animator, Is.Not.Null, "unit has no Animator");
		Assert.That(equippedPose, Is.Not.Null, "unit has no UnitEquippedWeaponPose");
		Assert.That(equippedPose.IsWeaponHoldSuppressed, Is.False, "fresh unit must not suppress WeaponHold");

		UnitVehicleSeatPoseController seatPose = UnitVehicleSeatPoseController.GetOrAdd(m_Spawned);
		seatPose.ApplySeatPose(VehicleSeatId.Driver);
		yield return null;

		int weaponHoldLayer = animator.GetLayerIndex(UnitEquippedWeaponPose.WeaponHoldLayerName);
		Assert.That(weaponHoldLayer, Is.GreaterThanOrEqualTo(0), "animator has no WeaponHold layer");
		Assert.That(equippedPose.IsWeaponHoldSuppressed, Is.True, "driver seat must suppress WeaponHold");
		Assert.That(animator.GetLayerWeight(weaponHoldLayer), Is.LessThan(0.01f),
			"driver seat must zero WeaponHold layer weight");

		seatPose.ClearSeatPose();
		yield return null;

		Assert.That(equippedPose.IsWeaponHoldSuppressed, Is.False, "dismount must release WeaponHold suppression");
	}

	private static GameObject FindInActiveScene(string _name)
	{
		GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			Transform[] children = roots[i].GetComponentsInChildren<Transform>(true);
			for (int j = 0; j < children.Length; j++)
			{
				if (children[j].name == _name)
					return children[j].gameObject;
			}
		}

		return null;
	}
}
