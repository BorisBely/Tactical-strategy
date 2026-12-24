using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// PlayMode probe for Run/Sprint layers: steady state must keep WeaponHold / Aim_Point / AimPitchTorso at zero
/// on every presentation LOD, base layer must play the expected loop and left-hand IK must stay full.
/// </summary>
public sealed class RunSprintLayerProbePlayModeTests
{
	private const string c_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";
	private const float c_TimeoutSeconds = 15f;
	private const float c_WeightEpsilon = 0.001f;
	private const float c_SettleSeconds = 0.6f;

	private readonly List<GameObject> m_Spawned = new List<GameObject>(4);
	private GameObject m_ArmedTemplate;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_Spawned.Clear();
		SceneManager.LoadScene(c_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		m_ArmedTemplate = FindInActiveScene("ArmedUnitTemplate");
		Assert.That(m_ArmedTemplate, Is.Not.Null, "TestArena needs inactive ArmedUnitTemplate");
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			if (m_Spawned[i] == null)
				continue;
			UnitNavLocomotionDriver driver = m_Spawned[i].GetComponentInChildren<UnitNavLocomotionDriver>(true);
			if (driver != null)
				driver.HardStop();
			Object.Destroy(m_Spawned[i]);
		}

		m_Spawned.Clear();
	}

	[UnityTest]
	public IEnumerator Near_SteadyState_ClearsOverrideLayers_AndSprintUsesLeftIkFull()
	{
		UnitNavLocomotionDriver.MoveTier[] tiers =
		{
			UnitNavLocomotionDriver.MoveTier.Run,
			UnitNavLocomotionDriver.MoveTier.Sprint,
		};

		for (int t = 0; t < tiers.Length; t++)
		{
			string tierName = tiers[t].ToString();
			yield return ProbeSteady(tierName + "_NotReady_Near", tiers[t], _fromHipFire: false, PresentationLodBand.Near);
			yield return ProbeSteady(tierName + "_HipFire_Near", tiers[t], _fromHipFire: true, PresentationLodBand.Near);
		}
	}

	[UnityTest]
	public IEnumerator NormalAndFar_HipFireToRun_ClearsOverrideLayers()
	{
		UnitNavLocomotionDriver.MoveTier[] tiers =
		{
			UnitNavLocomotionDriver.MoveTier.Run,
			UnitNavLocomotionDriver.MoveTier.Sprint,
		};

		PresentationLodBand[] bands =
		{
			PresentationLodBand.Normal,
			PresentationLodBand.Far,
		};

		for (int b = 0; b < bands.Length; b++)
		{
			for (int t = 0; t < tiers.Length; t++)
			{
				yield return ProbeSteady(
					tiers[t] + "_HipFire_" + bands[b],
					tiers[t],
					_fromHipFire: true,
					bands[b]);
			}
		}
	}

	[UnityTest]
	public IEnumerator VeryFar_HipFireToRun_DoesNotLeaveAimLayerActive()
	{
		UnitNavLocomotionDriver.MoveTier[] tiers =
		{
			UnitNavLocomotionDriver.MoveTier.Run,
			UnitNavLocomotionDriver.MoveTier.Sprint,
		};

		for (int t = 0; t < tiers.Length; t++)
		{
			yield return ProbeSteady(tiers[t] + "_HipFire_VeryFar", tiers[t], _fromHipFire: true, PresentationLodBand.VeryFar);
		}
	}

	private IEnumerator ProbeSteady(
		string _label,
		UnitNavLocomotionDriver.MoveTier _tier,
		bool _fromHipFire,
		PresentationLodBand _band)
	{
		GameObject go = SpawnArmed(Vector3.zero);
		yield return null;
		yield return null;

		UnitPresentationHub hub = go.GetComponentInChildren<UnitPresentationHub>(true);
		if (hub == null)
			hub = UnitPresentationHub.Ensure(go);
		hub.SetLodOverride(PresentationLodBand.Near, true);
		hub.RegisterWithScheduler();

		UnitWeaponReadyHandsLayer hands = go.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		UnitNavLocomotionDriver driver = go.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		Animator animator = go.GetComponentInChildren<Animator>(true);
		AnimatorHandIk handIk = go.GetComponentInChildren<AnimatorHandIk>(true);
		Assert.That(hands, Is.Not.Null, _label + ": no UnitWeaponReadyHandsLayer");
		Assert.That(driver, Is.Not.Null, _label + ": no UnitNavLocomotionDriver");
		Assert.That(animator, Is.Not.Null, _label + ": no Animator");
		Assert.That(handIk, Is.Not.Null, _label + ": no AnimatorHandIk");

		int aimLayerIndex = animator.GetLayerIndex("Aim_Point_U90-D90");
		int torsoLayerIndex = animator.GetLayerIndex("AimPitchTorso");
		int weaponHoldLayerIndex = animator.GetLayerIndex("WeaponHold");
		Assert.That(aimLayerIndex, Is.GreaterThanOrEqualTo(0), _label + ": no Aim_Point_U90-D90 layer");
		Assert.That(torsoLayerIndex, Is.GreaterThanOrEqualTo(0), _label + ": no AimPitchTorso layer");
		Assert.That(weaponHoldLayerIndex, Is.GreaterThanOrEqualTo(0), _label + ": no WeaponHold layer");

		hands.SetPeacefulCarryPose(WeaponPoseState.NotReady);
		yield return WaitUntil(() => hands.EffectivePoseState == WeaponPoseState.NotReady, _label + ": NotReady pose");

		if (_fromHipFire)
		{
			hands.SetPoseModeWanted(WeaponPoseMode.HipFire, true);
			yield return WaitUntil(() => hands.EffectivePoseState == WeaponPoseState.HipFire, _label + ": HipFire pose");
			yield return WaitUntil(() => animator.GetLayerWeight(aimLayerIndex) >= 0.9f, _label + ": HipFire aim layer weight", 4f);
			yield return new WaitForSeconds(0.35f);
		}

		if (_band != PresentationLodBand.Near)
		{
			hub.SetLodOverride(_band, true);
			yield return null;
			yield return null;
			if (_fromHipFire)
			{
				Assert.That(animator.GetLayerWeight(aimLayerIndex), Is.GreaterThan(0.9f),
					_label + ": setup expected Aim layer active before run at " + _band);
			}
		}

		Vector3 moveTarget = go.transform.position + Quaternion.Euler(0f, 90f, 0f) * Vector3.forward * 10f;
		Assert.That(driver.IssueNavOrder(moveTarget, _tier), Is.True, _label + ": nav order rejected");
		yield return WaitUntil(
			() => hands.IsFastMoveReadyLocked &&
			      hands.EffectivePoseState == WeaponPoseState.NotReady &&
			      animator.GetFloat("NavSpeed") >= 0.1f,
			_label + ": fast lock + movement",
			8f);
		yield return new WaitForSeconds(c_SettleSeconds);

		Assert.That(animator.layerCount, Is.EqualTo(10), _label + ": animator must keep 10 layers");
		Assert.That(animator.GetLayerWeight(0), Is.EqualTo(1f).Within(c_WeightEpsilon),
			$"{_label}: base layer weight {animator.GetLayerWeight(0):F3} must stay 1");
		for (int layer = 1; layer < animator.layerCount; layer++)
		{
			float weight = animator.GetLayerWeight(layer);
			Assert.That(weight, Is.LessThanOrEqualTo(c_WeightEpsilon),
				$"{_label}: layer[{layer}] {animator.GetLayerName(layer)} weight {weight:F3} must be 0 in Run/Sprint");
		}

		Assert.That(animator.GetLayerWeight(weaponHoldLayerIndex), Is.LessThanOrEqualTo(c_WeightEpsilon),
			$"{_label}: WeaponHold weight must be 0 in Run/Sprint");
		Assert.That(animator.GetLayerWeight(aimLayerIndex), Is.LessThanOrEqualTo(c_WeightEpsilon),
			$"{_label}: Aim_Point_U90-D90 weight must be 0 in Run/Sprint");
		Assert.That(animator.GetLayerWeight(torsoLayerIndex), Is.LessThanOrEqualTo(c_WeightEpsilon),
			$"{_label}: AimPitchTorso weight must be 0 in Run/Sprint");

		string expectedStateName = _tier == UnitNavLocomotionDriver.MoveTier.Run ? "Run_F_Loop" : "Sprint_F_Loop";
		AnimatorStateInfo baseState = animator.GetCurrentAnimatorStateInfo(0);
		Assert.That(baseState.IsName(expectedStateName), Is.True,
			$"{_label}: base layer hash {baseState.shortNameHash} is not {expectedStateName}");
		Assert.That(animator.IsInTransition(0), Is.False, _label + ": base layer still transitioning");

		Assert.That(handIk.CurrentMode, Is.EqualTo(HandIkMode.SoftHold),
			$"{_label}: hand IK mode {handIk.CurrentMode}, expected SoftHold");
		Assert.That(handIk.LeftIkIntent, Is.EqualTo(HandIkIntent.WeaponHold),
			$"{_label}: left IK intent {handIk.LeftIkIntent}, expected WeaponHold");
		Assert.That(handIk.RightIkIntent, Is.EqualTo(HandIkIntent.MovementRelaxation),
			$"{_label}: right IK intent {handIk.RightIkIntent}, expected MovementRelaxation");
		Assert.That(handIk.TargetLeftIkWeight, Is.EqualTo(1f).Within(c_WeightEpsilon),
			$"{_label}: left IK target weight {handIk.TargetLeftIkWeight:F3} must be 1.0");
		Assert.That(handIk.TargetRightIkWeight, Is.LessThanOrEqualTo(c_WeightEpsilon),
			$"{_label}: right IK target weight {handIk.TargetRightIkWeight:F3} must be 0");
		Assert.That(handIk.CurrentLeftIkWeight, Is.GreaterThanOrEqualTo(0.95f),
			$"{_label}: current left IK weight {handIk.CurrentLeftIkWeight:F2} must stay ~1.0");

		driver.HardStop();
		yield return new WaitForSeconds(0.2f);
		m_Spawned.Remove(go);
		Object.Destroy(go);
		yield return null;
	}

	private GameObject SpawnArmed(Vector3 _position)
	{
		GameObject go = Object.Instantiate(m_ArmedTemplate, _position, Quaternion.identity);
		go.name = "RunSprintProbeUnit";
		m_Spawned.Add(go);
		go.SetActive(true);
		ConfigureLikeSpawner(go, UnitTeamId.Player, BuildStarterBasedLoadout(m_ArmedTemplate));
		DisableFire(go);
		return go;
	}

	private static void ConfigureLikeSpawner(GameObject _root, UnitTeamId _team, UnitSpawnLoadout _loadout)
	{
		UnitFactionConfigurator configurator = _root.GetComponentInChildren<UnitFactionConfigurator>();
		Assert.That(configurator, Is.Not.Null, "no UnitFactionConfigurator on unit");
		configurator.Configure(new UnitSpawnConfig(_team, _loadout, true));
		configurator.ApplyConfiguration();
	}

	private static UnitSpawnLoadout BuildStarterBasedLoadout(GameObject _template)
	{
		CharacterInventoryStarterLoadout starter =
			_template.GetComponentInChildren<CharacterInventoryStarterLoadout>(true);
		Assert.That(starter, Is.Not.Null, "template has no starter loadout");

		System.Type type = starter.GetType();
		BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
		ItemDefinition weapon = type.GetField("m_WeaponItem", flags)?.GetValue(starter) as ItemDefinition;
		ItemDefinition mag = type.GetField("m_MagazineItem", flags)?.GetValue(starter) as ItemDefinition;
		AmmoDefinition ammo = type.GetField("m_AmmoForMagazines", flags)?.GetValue(starter) as AmmoDefinition;
		int spares = 2;
		object spareObj = type.GetField("m_SpareLoadedMagazinesInBag", flags)?.GetValue(starter);
		if (spareObj is int spareCount)
			spares = spareCount;

		ItemDefinition[] bagMags = new ItemDefinition[Mathf.Max(0, spares)];
		for (int i = 0; i < bagMags.Length; i++)
			bagMags[i] = mag;
		return new UnitSpawnLoadout(
			weapon, null, null, bagMags,
			System.Array.Empty<ItemDefinition>(), ammo, -1, true);
	}

	private static void DisableFire(GameObject _root)
	{
		UnitWeaponFireController fire = _root.GetComponentInChildren<UnitWeaponFireController>(true);
		if (fire != null)
			fire.enabled = false;

		UnitWeaponAimProgressController aimProgress = _root.GetComponentInChildren<UnitWeaponAimProgressController>(true);
		if (aimProgress != null)
			aimProgress.enabled = false;
	}

	private static GameObject FindInActiveScene(string _name)
	{
		GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			Transform[] children = roots[i].GetComponentsInChildren<Transform>(true);
			for (int j = 0; j < children.Length; j++)
				if (children[j].name == _name)
					return children[j].gameObject;
		}

		return null;
	}

	private static IEnumerator WaitUntil(System.Func<bool> _condition, string _what, float _timeout = c_TimeoutSeconds)
	{
		float elapsed = 0f;
		while (elapsed < _timeout && !_condition())
		{
			yield return new WaitForSeconds(0.05f);
			elapsed += 0.05f;
		}

		Assert.That(_condition(), Is.True, "timeout waiting: " + _what);
	}
}
