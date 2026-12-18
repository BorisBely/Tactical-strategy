using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// Stage 2.2b: squad movement on Tests/TestArena (baked NavMesh, SelectionManager).
/// Covers single orders, IssueGroupMove formation orders and HardStop.
/// </summary>
public sealed class SquadMoveTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";
	private const string k_UnitPrefabPath = "Assets/Prefabs/Characters/Unit.prefab";
	private const float k_ArriveDistance = 1.5f;
	private const float k_TimeoutSeconds = 30f;

	private readonly List<GameObject> m_Spawned = new List<GameObject>(8);
	private GameObject m_UnitPrefab;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_Spawned.Clear();
		SceneManager.LoadScene(k_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(k_ArenaPath));
		Assert.That(RtsUnitSelectionManager.Instance, Is.Not.Null, "TestArena needs RtsSelectionManager");

		// GameObject.Find skips inactive objects — the template stays inactive on purpose.
		m_UnitPrefab = FindInActiveScene("UnitTemplate");
		Assert.That(m_UnitPrefab, Is.Not.Null, "TestArena needs inactive UnitTemplate");
		Assert.That(m_UnitPrefab.activeSelf, Is.False, "UnitTemplate must stay inactive");
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
			if (m_Spawned[i] != null)
				Object.Destroy(m_Spawned[i]);
		m_Spawned.Clear();
	}

	[UnityTest]
	public IEnumerator SingleUnit_IssueMoveOrder_Arrives()
	{
		RtsUnitMember unit = SpawnUnit(new Vector3(0f, 0f, -10f));
		yield return null;
		yield return null;

		Vector3 target = new Vector3(0f, 0f, 10f);
		unit.SetDestinationDirect(target, UnitClickToMove.MoveTier.Walk);
		unit.IssueMoveOrder(target, UnitClickToMove.MoveTier.Walk);

		// Plain orders drive the NavMeshAgent directly (route bookkeeping stays
		// idle) — activation means the agent owns a long path.
		yield return WaitUntil(() => AgentRemaining(unit) > 5f, "order activation", 5f);

		// Full travel: walk the whole 20 m to the target.
		yield return WaitUntil(() => PlanarDistance(unit.transform.position, target) < 1.5f, "single unit arrival");

		Assert.That(
			PlanarDistance(unit.transform.position, target),
			Is.LessThan(1.5f),
			"unit stopped far from target");
	}

	[UnityTest]
	[Category("Long")]
	public IEnumerator Squad_IssueGroupMove_AllArrive_WithSpread()
	{
		var units = new List<RtsUnitMember>(4);
		var spawns = new List<Vector3>(4);
		for (int i = 0; i < 4; i++)
		{
			Vector3 spawn = new Vector3(-6f + i * 4f, 0f, -10f);
			spawns.Add(spawn);
			units.Add(SpawnUnit(spawn));
		}
		yield return null;
		yield return null;

		Vector3 target = new Vector3(0f, 0f, 12f);
		RtsUnitSelectionManager.Instance.SetSelection(new List<RtsUnitMember>(units));
		int issued = RtsUnitSelectionManager.Instance.IssueGroupMove(
			new List<RtsUnitMember>(units), target, UnitClickToMove.MoveTier.Walk);

		Assert.That(issued, Is.EqualTo(4));

		// Approach: every unit must get within plausible formation depth.
		yield return WaitUntil(() =>
		{
			for (int i = 0; i < units.Count; i++)
				if (PlanarDistance(units[i].transform.position, target) >= 10f)
					return false;
			return true;
		}, "squad approach");

		// Then a full stop: 2s of stillness (4 consecutive polls), so a momentary
		// avoidance hitch cannot end the wait early.
		Vector3[] last = new Vector3[units.Count];
		for (int i = 0; i < units.Count; i++)
			last[i] = units[i].transform.position;
		int stillPolls = 0;
		yield return WaitUntil(() =>
		{
			bool allStill = true;
			for (int i = 0; i < units.Count; i++)
			{
				Vector3 p = units[i].transform.position;
				if (PlanarDistance(p, last[i]) >= 0.2f)
					allStill = false;
				last[i] = p;
			}
			stillPolls = allStill ? stillPolls + 1 : 0;
			return stillPolls >= 4;
		}, "squad full stop");

		// Compact frontage: every slot stays within plausible formation depth.
		Vector3 centroid = Vector3.zero;
		for (int i = 0; i < units.Count; i++)
		{
			Vector3 p = units[i].transform.position;
			centroid += p;
			float travelled = PlanarDistance(p, spawns[i]);
			UnityEngine.AI.NavMeshAgent agent = units[i].GetComponent<UnityEngine.AI.NavMeshAgent>();
			Debug.Log($"[SQUAD] unit{i} final pos={p} travelled={travelled:F1}m dest={agent.destination} hasPath={agent.hasPath} stopped={agent.isStopped} rem={agent.remainingDistance:F2}");
			Assert.That(travelled, Is.GreaterThan(10f), "unit never marched");
			Assert.That(PlanarDistance(p, target), Is.LessThan(5f), "unit off its slot");
		}
		centroid /= units.Count;
		Assert.That(PlanarDistance(centroid, target), Is.LessThan(3f), "squad centroid off target");

		for (int i = 0; i < units.Count; i++)
			for (int j = i + 1; j < units.Count; j++)
				Assert.That(
					Vector3.Distance(units[i].transform.position, units[j].transform.position),
					Is.GreaterThan(0.5f),
					"formation collapsed: units stacked");
	}

	[UnityTest]
	public IEnumerator WaitPoint_SettlesNavSpeedAnimatorParam()
	{
		RtsUnitMember unit = SpawnUnit(new Vector3(0f, 0f, -15f));
		yield return null;
		yield return null;

		Vector3 waitPoint = new Vector3(0f, 0f, -5f);
		Vector3 finalTarget = new Vector3(0f, 0f, 10f);
		unit.EnqueueWaypoint(
			waitPoint,
			UnitClickToMove.MoveTier.Walk,
			null,
			RtsUnitMember.FacingArrowMode.TurnOverDistance,
			_waitGroup: 1);
		unit.EnqueueWaypoint(finalTarget, UnitClickToMove.MoveTier.Walk, null);

		yield return WaitUntil(() => unit.IsWaitingAtRouteGate, "intermediate wait gate");

		NavMeshAgent agent = unit.GetComponent<NavMeshAgent>();
		Animator animator = unit.GetComponentInChildren<Animator>(true);
		Assert.That(agent, Is.Not.Null, "Unit.prefab has no NavMeshAgent");
		Assert.That(animator, Is.Not.Null, "Unit.prefab has no Animator");

		yield return new WaitForSeconds(0.75f);

		Assert.That(unit.IsWaitingAtRouteGate, Is.True, "wait gate closed by itself");
		Assert.That(
			animator.GetFloat(UnitClickToMove.ParamNavSpeed),
			Is.LessThan(0.055f),
			"NavSpeed stayed high at the intermediate wait point: movement clip loops in place");
		Assert.That(
			new Vector3(agent.velocity.x, 0f, agent.velocity.z).magnitude,
			Is.LessThan(0.05f),
			"agent still moves while waiting at the route gate");
		Assert.That(
			PlanarDistance(unit.transform.position, waitPoint),
			Is.LessThan(1f),
			"unit did not stop at the intermediate wait point");

		Assert.That(unit.TryContinueRouteWaitGroup(1), Is.True, "wait group 1 did not continue");
		yield return WaitUntil(
			() => unit.transform.position.z > -2f,
			"movement resumes after the wait point");
	}

	[UnityTest]
	public IEnumerator HardStop_StopsUnitMidRoute()
	{
		RtsUnitMember unit = SpawnUnit(new Vector3(0f, 0f, -15f));
		yield return null;
		yield return null;

		Vector3 farTarget = new Vector3(0f, 0f, 20f);
		unit.SetDestinationDirect(farTarget, UnitClickToMove.MoveTier.Run);
		unit.IssueMoveOrder(farTarget, UnitClickToMove.MoveTier.Run);
		yield return WaitUntil(() => AgentRemaining(unit) > 5f, "order activation", 5f);
		yield return new WaitForSeconds(1.5f);

		float travelled = Vector3.Distance(unit.transform.position, new Vector3(0f, 0f, -15f));
		Assert.That(travelled, Is.GreaterThan(0.5f), "unit never started moving");

		unit.HardStop();
		Vector3 stopPos = unit.transform.position;
		yield return new WaitForSeconds(1.5f);

		Assert.That(Vector3.Distance(unit.transform.position, stopPos), Is.LessThan(0.5f));
		Assert.That(PlanarDistance(unit.transform.position, farTarget), Is.GreaterThan(2f), "unit reached target despite HardStop");
	}

	[UnityTest]
	public IEnumerator HardStop_SettlesNavSpeedAnimatorParam()
	{
		RtsUnitMember unit = SpawnUnit(new Vector3(0f, 0f, -15f));
		yield return null;
		yield return null;

		Vector3 farTarget = new Vector3(0f, 0f, 20f);
		unit.SetDestinationDirect(farTarget, UnitClickToMove.MoveTier.Walk);
		unit.IssueMoveOrder(farTarget, UnitClickToMove.MoveTier.Walk);
		yield return WaitUntil(() => AgentRemaining(unit) > 5f, "order activation", 5f);
		yield return new WaitForSeconds(1.5f);

		Animator animator = unit.GetComponentInChildren<Animator>(true);
		Assert.That(animator, Is.Not.Null, "Unit.prefab has no Animator");
		Assert.That(
			animator.GetFloat(UnitClickToMove.ParamNavSpeed),
			Is.GreaterThan(0.055f),
			"unit never animated movement");

		unit.HardStop();
		yield return new WaitForSeconds(1f);

		Assert.That(
			animator.GetFloat(UnitClickToMove.ParamNavSpeed),
			Is.LessThan(0.055f),
			"NavSpeed stayed high after hard stop: movement clip loops in place");
	}

	[UnityTest]
	public IEnumerator GroupRunToSprint_TierOnly_KeepsPathSlotsAndDestinations()
	{
		var units = new List<RtsUnitMember>(3);
		for (int i = 0; i < 3; i++)
			units.Add(SpawnUnit(new Vector3(-2f + i * 2f, 0f, -10f)));
		yield return null;
		yield return null;

		RtsUnitSelectionManager.Instance.SetSelection(new List<RtsUnitMember>(units));
		int issued = RtsUnitSelectionManager.Instance.IssueGroupMove(
			new List<RtsUnitMember>(units),
			new Vector3(0f, 0f, 12f),
			UnitClickToMove.MoveTier.Run);
		Assert.That(issued, Is.EqualTo(3));

		GroupMoveSession session = units[0].ActiveGroupMoveSession;
		Assert.That(session, Is.Not.Null, "group session was not created");
		Assert.That(session.Order.MoveTier, Is.EqualTo(UnitClickToMove.MoveTier.Run));
		Assert.That(session.IsCohesionSyncEnabled, Is.True);

		List<Vector3> pathReference = session.ReferencePath;
		int pathCount = pathReference.Count;
		Vector3[] destinations = session.ResolvedDestinations.ToArray();
		Vector3[] offsets = session.LocalOffsets.ToArray();

		session.SetMoveTier(UnitClickToMove.MoveTier.Sprint);
		yield return null;

		Assert.That(session.Order.MoveTier, Is.EqualTo(UnitClickToMove.MoveTier.Sprint));
		Assert.That(session.IsCohesionSyncEnabled, Is.False);
		Assert.That(ReferenceEquals(session.ReferencePath, pathReference), Is.True,
			"tier-only change rebuilt the reference path");
		Assert.That(session.ReferencePath.Count, Is.EqualTo(pathCount));
		Assert.That(session.ResolvedDestinations, Is.EqualTo(destinations));
		Assert.That(session.LocalOffsets, Is.EqualTo(offsets));

		session.SetMoveTier(UnitClickToMove.MoveTier.Walk);
		yield return null;

		Assert.That(session.Order.MoveTier, Is.EqualTo(UnitClickToMove.MoveTier.Walk));
		Assert.That(session.IsCohesionSyncEnabled, Is.True);
		Assert.That(session.ResolvedDestinations, Is.EqualTo(destinations));

		for (int i = 0; i < units.Count; i++)
			units[i].HardStop();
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

	private RtsUnitMember SpawnUnit(Vector3 _position)
	{
		GameObject go = Object.Instantiate(m_UnitPrefab, _position, Quaternion.identity);
		go.SetActive(true);
		go.name = m_UnitPrefab.name + "_TestClone";
		m_Spawned.Add(go);
		RtsUnitMember member = go.GetComponentInChildren<RtsUnitMember>();
		Assert.That(member, Is.Not.Null, "Unit.prefab has no RtsUnitMember");
		return member;
	}

	// Agent-level remaining: honest signal for plain (driver-direct) orders,
	// for which RtsUnitMember route bookkeeping stays idle by design.
	private static float AgentRemaining(RtsUnitMember _unit)
	{
		if (_unit == null)
			return 0f;
		UnityEngine.AI.NavMeshAgent agent = _unit.GetComponent<UnityEngine.AI.NavMeshAgent>();
		if (agent == null || !agent.hasPath || agent.pathPending)
			return 0f;
		float remaining = agent.remainingDistance;
		return float.IsPositiveInfinity(remaining) || float.IsNaN(remaining) ? 0f : remaining;
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}

	private static IEnumerator WaitUntil(System.Func<bool> _condition, string _what, float _timeout = k_TimeoutSeconds)
	{
		float elapsed = 0f;
		while (!_condition() && elapsed < _timeout)
		{
			yield return new WaitForSeconds(0.5f);
			elapsed += 0.5f;
		}

		Assert.That(_condition(), Is.True, "timeout waiting: " + _what);
	}
}
