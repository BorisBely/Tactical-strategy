using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// Phase 1: actual unit detection/targeting behind a low window wall and a full wall.
/// The low wall blocks the chest probe but leaves the head/crown visible.
/// </summary>
public sealed class CoverTargetabilityTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";
	private const float k_TimeoutSeconds = 15f;

	private readonly List<GameObject> m_Spawned = new List<GameObject>(4);
	private readonly List<GameObject> m_Cover = new List<GameObject>(4);
	private GameObject m_ArmedTemplate;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_Spawned.Clear();
		m_Cover.Clear();
		SceneManager.LoadScene(k_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		m_ArmedTemplate = FindInActiveScene("ArmedUnitTemplate");
		Assert.That(m_ArmedTemplate, Is.Not.Null, "TestArena needs ArmedUnitTemplate");
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Cover.Count; i++)
			if (m_Cover[i] != null)
				Object.Destroy(m_Cover[i]);
		for (int i = 0; i < m_Spawned.Count; i++)
			if (m_Spawned[i] != null)
				Object.Destroy(m_Spawned[i]);
		m_Cover.Clear();
		m_Spawned.Clear();
	}

	[UnityTest]
	public IEnumerator WindowWall_HeadVisible_TargetDetectedAndSelected()
	{
		UnitPair pair = SpawnFaceoff();
		BuildWall(new Vector3(0f, 0.775f, 0f), new Vector3(6f, 1.55f, 0.2f));
		Physics.SyncTransforms();

		DetectionProcessor processor = pair.Observer.GetComponentInChildren<DetectionProcessor>();
		TargetSelector selector = pair.Observer.GetComponentInChildren<TargetSelector>();
		Assert.That(processor, Is.Not.Null);
		Assert.That(selector, Is.Not.Null);

		PerceivedContact contact = null;
		yield return WaitUntil(() =>
		{
			return processor.TryGetContact(pair.Target.transform, out contact) &&
			       contact != null &&
			       contact.CanTarget &&
			       contact.LastObservation.HasAimPoint;
		}, "visible head contact detected");

		Assert.That(contact.LastObservation.VisiblePart, Is.EqualTo(VisionVisiblePart.Head));
		Assert.That(contact.LastObservation.CoverState, Is.EqualTo(VisionCoverState.Partial));
		Assert.That(contact.LastObservation.AimPoint.y, Is.GreaterThan(1.3f));
		Assert.That(selector.SelectedTarget, Is.EqualTo(pair.Target.transform));
	}

	[UnityTest]
	public IEnumerator WindowWall_ChestRayBlocked_HeadRayClear()
	{
		UnitPair pair = SpawnFaceoff();
		yield return null;

		UnitBodyHitZone[] zones = pair.Target.GetComponentsInChildren<UnitBodyHitZone>(true);
		Collider chest = FindZone(zones, BodyPartType.Chest);
		Collider head = FindZone(zones, BodyPartType.Head);
		Assert.That(chest, Is.Not.Null, "target has no chest zone");
		Assert.That(head, Is.Not.Null, "target has no head zone");

		Vector3 eye = pair.Observer.transform.position + Vector3.up * 1.5f;
		Vector3 headCrown = new Vector3(
			head.bounds.center.x,
			head.bounds.max.y - 0.02f,
			head.bounds.center.z);
		float chestAtWall = (eye.y + chest.bounds.center.y) * 0.5f;
		float crownAtWall = (eye.y + headCrown.y) * 0.5f;
		float wallTop = (chestAtWall + crownAtWall) * 0.5f;
		BuildWall(new Vector3(0f, wallTop * 0.5f, 0f), new Vector3(6f, wallTop, 0.2f));
		Physics.SyncTransforms();
		Physics.Raycast(eye, (chest.bounds.center - eye).normalized, out RaycastHit chestHit,
			Vector3.Distance(eye, chest.bounds.center) + 0.2f, ~0, QueryTriggerInteraction.Ignore);
		Physics.Raycast(eye, (headCrown - eye).normalized, out RaycastHit headHit,
			Vector3.Distance(eye, headCrown) + 0.2f, ~0, QueryTriggerInteraction.Ignore);

		Assert.That(chestHit.collider, Is.Not.Null);
		Assert.That(chestHit.collider.transform.IsChildOf(pair.Target.transform), Is.False,
			"chest must be blocked by the window wall");
		Assert.That(headHit.collider, Is.Not.Null);
		Assert.That(headHit.collider.transform.IsChildOf(pair.Target.transform), Is.True,
			"head must remain exposed above the window wall");
	}

	private static Collider FindZone(UnitBodyHitZone[] _zones, BodyPartType _part)
	{
		for (int i = 0; i < _zones.Length; i++)
		{
			if (_zones[i] != null && _zones[i].BodyPart == _part)
				return _zones[i].GetComponent<Collider>();
		}

		return null;
	}

	[UnityTest]
	public IEnumerator FullWall_NoContact_NoTarget()
	{
		UnitPair pair = SpawnFaceoff();
		BuildWall(new Vector3(0f, 1.5f, 0f), new Vector3(6f, 3f, 0.2f));
		Physics.SyncTransforms();

		DetectionProcessor processor = pair.Observer.GetComponentInChildren<DetectionProcessor>();
		TargetSelector selector = pair.Observer.GetComponentInChildren<TargetSelector>();
		Assert.That(processor, Is.Not.Null);
		Assert.That(selector, Is.Not.Null);

		float end = Time.realtimeSinceStartup + 3f;
		while (Time.realtimeSinceStartup < end)
			yield return null;

		processor.TryGetContact(pair.Target.transform, out PerceivedContact contact);
		Assert.That(contact == null || !contact.CanTarget, Is.True);
		Assert.That(selector.SelectedTarget, Is.Null);
	}

	private UnitPair SpawnFaceoff()
	{
		Vector3 observerPos = new Vector3(0f, 0f, -10f);
		Vector3 targetPos = new Vector3(0f, 0f, 10f);

		GameObject observer = Object.Instantiate(
			m_ArmedTemplate, observerPos,
			Quaternion.LookRotation((targetPos - observerPos).normalized));
		observer.name = "CoverObserver";
		GameObject target = Object.Instantiate(
			m_ArmedTemplate, targetPos,
			Quaternion.LookRotation((observerPos - targetPos).normalized));
		target.name = "CoverTarget";

		observer.SetActive(true);
		target.SetActive(true);
		m_Spawned.Add(observer);
		m_Spawned.Add(target);

		ConfigureLikeSpawner(observer, UnitTeamId.Player, BuildStarterBasedLoadout(m_ArmedTemplate));
		ConfigureLikeSpawner(target, UnitTeamId.Enemy, new UnitSpawnLoadout());

		return new UnitPair { Observer = observer, Target = target };
	}

	private void BuildWall(Vector3 _center, Vector3 _scale)
	{
		GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
		wall.name = "CoverWall";
		wall.transform.position = _center;
		wall.transform.localScale = _scale;
		m_Cover.Add(wall);
	}

	private static void ConfigureLikeSpawner(GameObject _root, UnitTeamId _team, UnitSpawnLoadout _loadout)
	{
		UnitFactionConfigurator configurator = _root.GetComponentInChildren<UnitFactionConfigurator>();
		Assert.That(configurator, Is.Not.Null, "no UnitFactionConfigurator on unit");
		configurator.Configure(new UnitSpawnConfig(_team, _loadout, false));
		configurator.ApplyConfiguration();
	}

	private static UnitSpawnLoadout BuildStarterBasedLoadout(GameObject _template)
	{
		CharacterInventoryStarterLoadout starter =
			_template.GetComponentInChildren<CharacterInventoryStarterLoadout>(true);
		Assert.That(starter, Is.Not.Null, "template has no starter loadout");

		System.Type type = starter.GetType();
		System.Reflection.BindingFlags flags =
			System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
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

	private static GameObject FindInActiveScene(string _name)
	{
		GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			Transform[] children = roots[i].GetComponentsInChildren<Transform>(true);
			for (int j = 0; j < children.Length; j++)
			{
				if (children[j] != null && children[j].name == _name)
					return children[j].gameObject;
			}
		}

		return null;
	}

	private static IEnumerator WaitUntil(System.Func<bool> _condition, string _what)
	{
		float end = Time.realtimeSinceStartup + k_TimeoutSeconds;
		while (!_condition())
		{
			if (Time.realtimeSinceStartup >= end)
				Assert.Fail("timeout waiting for " + _what);
			yield return null;
		}
	}

	private struct UnitPair
	{
		public GameObject Observer;
		public GameObject Target;
	}
}
