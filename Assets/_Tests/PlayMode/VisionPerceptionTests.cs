using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class VisionPerceptionTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";
	private readonly List<GameObject> m_Spawned = new List<GameObject>(4);
	private GameObject m_Template;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_Spawned.Clear();
		SceneManager.LoadScene(k_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		m_Template = FindInActiveScene("UnitTemplate");
		Assert.That(m_Template, Is.Not.Null, "TestArena needs inactive UnitTemplate");
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			if (m_Spawned[i] != null)
				Object.Destroy(m_Spawned[i]);
		}

		m_Spawned.Clear();
	}

	[UnityTest]
	public IEnumerator UnselectedUnit_WithEnemyInRange_DetectsFarFromCamera()
	{
		Camera cam = Camera.main;
		Assert.That(cam, Is.Not.Null);

		Vector3 origin = new Vector3(-60f, 0f, 0f);
		Vector3 targetPosition = new Vector3(60f, 0f, 0f);
		cam.transform.position = origin + new Vector3(0f, 10f, -100f);

		GameObject observer = Spawn("Observer", origin, UnitTeamId.Player, Quaternion.LookRotation(targetPosition - origin));
		GameObject target = Spawn("Target", targetPosition, UnitTeamId.Enemy, Quaternion.LookRotation(origin - targetPosition));
		yield return null;
		yield return null;

		UnitVision vision = observer.GetComponent<UnitVision>();
		DetectionProcessor processor = observer.GetComponent<DetectionProcessor>();
		UnitPerformanceLOD lod = UnitPerformanceLOD.Ensure(observer);
		Assert.That(vision, Is.Not.Null);
		Assert.That(processor, Is.Not.Null);

		lod.NotifySelectionChanged(false);
		lod.SetCombatRelevant(false);
		lod.EvaluateNow();
		vision.enabled = true;
		vision.SetVisionRange(300f);
		vision.DeferNextScan();
		yield return new WaitForSeconds(6f);

		bool detected = processor.TryGetContact(target.transform, out PerceivedContact contact) &&
		                contact != null &&
		                contact.State == DetectionState.Detected;
		Assert.That(detected, Is.True,
			$"unselected far unit did not detect in-range enemy; importance={lod.Importance} band={vision.CurrentFrequencyBand} tier={vision.CurrentScanTier}");
	}

	[UnityTest]
	[Category("Long")]
	public IEnumerator PeripheralZone_61Degrees_RespectsRangeBoundary()
	{
		Camera cam = Camera.main;
		Assert.That(cam, Is.Not.Null);

		Vector3 origin = new Vector3(-60f, 0f, 0f);
		cam.transform.position = origin + new Vector3(0f, 10f, -20f);
		Quaternion forward = Quaternion.LookRotation(Vector3.right);

		yield return ProbeZone(origin, forward, 49f, 61f, true);
		yield return ProbeZone(origin, forward, 51f, 61f, false);
	}

	private IEnumerator ProbeZone(
		Vector3 _origin,
		Quaternion _forward,
		float _distance,
		float _angle,
		bool _expected)
	{
		float rad = _angle * Mathf.Deg2Rad;
		Vector3 targetPosition = _origin + new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad)) * _distance;

		GameObject observer = Spawn("Observer", _origin, UnitTeamId.Player, _forward);
		GameObject target = Spawn("Target", targetPosition, UnitTeamId.Enemy, Quaternion.LookRotation(_origin - targetPosition));
		yield return null;
		yield return null;

		UnitVision vision = observer.GetComponent<UnitVision>();
		DetectionProcessor processor = observer.GetComponent<DetectionProcessor>();
		UnitPerformanceLOD lod = UnitPerformanceLOD.Ensure(observer);
		lod.NotifySelectionChanged(false);
		lod.SetCombatRelevant(false);
		lod.EvaluateNow();
		vision.enabled = true;
		vision.SetVisionRange(150f);
		vision.DeferNextScan();
		yield return new WaitForSeconds(7f);

		bool detected = processor.TryGetContact(target.transform, out PerceivedContact contact) &&
		                contact != null &&
		                contact.State == DetectionState.Detected;
		Assert.That(detected, Is.EqualTo(_expected),
			$"zone unexpected at {_distance}m {_angle}deg; blocker={vision.DebugLastLosBlocker}");

		Object.Destroy(observer);
		Object.Destroy(target);
		yield return null;
	}

	private GameObject Spawn(string _name, Vector3 _position, UnitTeamId _team, Quaternion _rotation)
	{
		GameObject instance = Object.Instantiate(m_Template, _position, _rotation);
		instance.name = _name;

		UnitTeam team = instance.GetComponent<UnitTeam>();
		if (team != null)
			team.SetTeam(_team);

		UnitNavLocomotionDriver driver = instance.GetComponent<UnitNavLocomotionDriver>();
		if (driver != null)
			driver.enabled = false;
		UnityEngine.AI.NavMeshAgent agent = instance.GetComponent<UnityEngine.AI.NavMeshAgent>();
		if (agent != null)
			agent.enabled = false;
		UnitClickToMove clickToMove = instance.GetComponent<UnitClickToMove>();
		if (clickToMove != null)
			clickToMove.enabled = false;

		instance.SetActive(true);
		m_Spawned.Add(instance);

		UnitAIController ai = instance.GetComponent<UnitAIController>();
		if (ai != null)
			ai.enabled = false;
		TargetSelector selector = instance.GetComponent<TargetSelector>();
		if (selector != null)
			selector.enabled = false;
		return instance;
	}

	private static GameObject FindInActiveScene(string _name)
	{
		GameObject[] all = Resources.FindObjectsOfTypeAll<GameObject>();
		for (int i = 0; i < all.Length; i++)
		{
			GameObject go = all[i];
			if (go != null && go.name == _name && go.scene.IsValid())
				return go;
		}

		return null;
	}
}
