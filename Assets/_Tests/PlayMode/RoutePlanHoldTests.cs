using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class RoutePlanHoldTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";
	private const string k_UnitPrefabPath = "Assets/Prefabs/Characters/Unit.prefab";
	private const float k_ArriveDistance = 1.5f;
	private const float k_TimeoutSeconds = 30f;

	private readonly List<GameObject> m_Spawned = new List<GameObject>(4);
	private GameObject m_UnitPrefab;
	private GameObject m_ArmedPrefab;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_Spawned.Clear();
		SceneManager.LoadScene(k_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(k_ArenaPath));
		Assert.That(RtsUnitSelectionManager.Instance, Is.Not.Null, "TestArena needs RtsSelectionManager");

		m_UnitPrefab = FindInActiveScene("UnitTemplate");
		Assert.That(m_UnitPrefab, Is.Not.Null, "TestArena needs inactive UnitTemplate");
		Assert.That(m_UnitPrefab.activeSelf, Is.False, "UnitTemplate must stay inactive");
		m_ArmedPrefab = FindInActiveScene("ArmedUnitTemplate");
		Assert.That(m_ArmedPrefab, Is.Not.Null, "TestArena needs inactive ArmedUnitTemplate");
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
	[Category("Long")]
	public IEnumerator PlannedRoute_WaitsAtStart_ThenReleasesByWaitGroups()
	{
		Vector3 start = new Vector3(0f, 0f, -10f);
		Vector3 pointA = new Vector3(0f, 0f, -2f);
		Vector3 pointB = new Vector3(8f, 0f, -2f);
		Vector3 pointC = new Vector3(8f, 0f, 6f);

		RtsUnitMember unit = SpawnUnit(start);
		yield return null;
		yield return null;

		unit.EnqueueWaypoint(
			pointA, UnitClickToMove.MoveTier.Walk, null,
			RtsUnitMember.FacingArrowMode.TurnOverDistance, 1, null, false, 0f, null,
			_waitAtSegmentStart: true);
		unit.EnqueueWaypoint(
			pointB, UnitClickToMove.MoveTier.Walk, null,
			RtsUnitMember.FacingArrowMode.TurnOverDistance, 2, null, false, 0f, null,
			_waitAtSegmentStart: true);
		unit.EnqueueWaypoint(
			pointC, UnitClickToMove.MoveTier.Walk, null,
			RtsUnitMember.FacingArrowMode.TurnOverDistance, 3, null, false, 0f, null,
			_waitAtSegmentStart: true);

		yield return null;

		Assert.That(unit.ActiveWaitGroup, Is.EqualTo(1), "plan must start paused on group 1");
		Assert.That(unit.HasActiveDestination, Is.True);
		Assert.That(unit.HasQueuedCommands, Is.True);

		var descriptors = new List<RtsUnitMember.WaitPointDescriptor>();
		unit.CollectWaitPointDescriptors(descriptors);
		Assert.That(descriptors.Count, Is.EqualTo(3), "three numbered plan stops expected");

		Vector3 group2Position = Vector3.zero;
		Vector3 group3Position = Vector3.zero;
		for (int i = 0; i < descriptors.Count; i++)
		{
			if (descriptors[i].WaitGroup == 2)
				group2Position = descriptors[i].WorldPosition;
			else if (descriptors[i].WaitGroup == 3)
				group3Position = descriptors[i].WorldPosition;
		}

		Assert.That(PlanarDistance(group2Position, pointA), Is.LessThan(k_ArriveDistance),
			"group 2 stop must be at the first planned point");
		Assert.That(PlanarDistance(group3Position, pointB), Is.LessThan(k_ArriveDistance),
			"group 3 stop must be at the second planned point");

		Vector3 initialPosition = unit.transform.position;
		yield return new WaitForSeconds(1f);
		Assert.That(PlanarDistance(unit.transform.position, initialPosition), Is.LessThan(0.5f),
			"unit moved before F1");
		Assert.That(unit.ActiveWaitGroup, Is.EqualTo(1));

		Assert.That(unit.TryContinueRouteWaitGroup(1), Is.True);
		yield return WaitUntil(() => unit.ActiveWaitGroup == 2, "wait group 2 at first point");
		Assert.That(PlanarDistance(unit.transform.position, pointA), Is.LessThan(k_ArriveDistance));

		Assert.That(unit.TryContinueRouteWaitGroup(2), Is.True);
		yield return WaitUntil(() => unit.ActiveWaitGroup == 3, "wait group 3 at second point");
		Assert.That(PlanarDistance(unit.transform.position, pointB), Is.LessThan(k_ArriveDistance));

		Assert.That(unit.TryContinueRouteWaitGroup(3), Is.True);
		yield return WaitUntil(
			() => unit.ActiveWaitGroup == 0 && !unit.HasActiveDestination && !unit.HasQueuedCommands,
			"planned route completion");
		Assert.That(PlanarDistance(unit.transform.position, pointC), Is.LessThan(k_ArriveDistance));
	}

	[UnityTest]
	public IEnumerator FastRouteWait_ExitsFastAndNextRunTakesFreshSnapshot()
	{
		RtsUnitMember unit = SpawnArmedUnit(new Vector3(0f, 0f, -10f));
		UnitWeaponReadyHandsLayer hands = unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no weapon ready layer");
		yield return null;
		yield return null;

		hands.SetPoseModeWanted(WeaponPoseMode.HighReady, false);
		yield return WaitUntil(() => hands.EffectivePoseState == WeaponPoseState.HighReady,
			"high ready before fast wait");

		unit.EnqueueWaypoint(new Vector3(0f, 0f, -2f), UnitClickToMove.MoveTier.Run, null);
		unit.EnqueueWaypoint(
			new Vector3(0f, 0f, 6f), UnitClickToMove.MoveTier.Run, null,
			RtsUnitMember.FacingArrowMode.TurnOverDistance, 1, null, false, 0f, null,
			_waitAtSegmentStart: true);

		yield return WaitUntil(() => hands.IsFastMoveReadyLocked, "fast lock before route wait", 10f);
		yield return WaitUntil(() => unit.ActiveWaitGroup == 1, "route wait at first point", 20f);

		Assert.That(hands.IsFastMoveReadyLocked, Is.False, "fast lock survived an intentional wait");
		Assert.That(hands.LastFastMoveExitReason, Is.EqualTo(FastMoveExitReason.RouteWait));
		Assert.That(hands.FastMoveRestoreCount, Is.EqualTo(1));
		yield return WaitUntil(() => hands.EffectivePoseState == WeaponPoseState.HighReady,
			"wanted mode restored while waiting", 5f);

		unit.HardStop();
		yield return null;
		int beginBefore = hands.FastMoveBeginCount;
		unit.EnqueueWaypoint(new Vector3(0f, 0f, 10f), UnitClickToMove.MoveTier.Sprint, null);
		yield return WaitUntil(() => hands.IsFastMoveReadyLocked, "fresh fast lock after wait", 10f);

		Assert.That(hands.FastMoveBeginCount, Is.EqualTo(beginBefore + 1));
		Assert.That(hands.SavedWantedModeForFastMove, Is.EqualTo(WeaponPoseMode.HighReady),
			"next fast move reused the wait snapshot");
		unit.HardStop();
	}

	[UnityTest]
	public IEnumerator PlanWaitGroups_StopAfterThree()
	{
		RtsUnitMember unit = SpawnUnit(new Vector3(0f, 0f, -10f));
		yield return null;
		yield return null;

		Assert.That(unit.GetNextPlanWaitGroup(), Is.EqualTo(1));
		unit.EnqueueWaypoint(
			new Vector3(0f, 0f, -6f), UnitClickToMove.MoveTier.Walk, null,
			RtsUnitMember.FacingArrowMode.TurnOverDistance, 1, null, false, 0f, null,
			_waitAtSegmentStart: true);

		Assert.That(unit.GetNextPlanWaitGroup(), Is.EqualTo(2));
		unit.EnqueueWaypoint(
			new Vector3(0f, 0f, -2f), UnitClickToMove.MoveTier.Walk, null,
			RtsUnitMember.FacingArrowMode.TurnOverDistance, 2, null, false, 0f, null,
			_waitAtSegmentStart: true);

		Assert.That(unit.GetNextPlanWaitGroup(), Is.EqualTo(3));
		unit.EnqueueWaypoint(
			new Vector3(0f, 0f, 2f), UnitClickToMove.MoveTier.Walk, null,
			RtsUnitMember.FacingArrowMode.TurnOverDistance, 3, null, false, 0f, null,
			_waitAtSegmentStart: true);

		Assert.That(unit.GetNextPlanWaitGroup(), Is.EqualTo(0),
			"fourth plan leg must not duplicate wait group 3");

		unit.EnqueueWaypoint(
			new Vector3(0f, 0f, 6f), UnitClickToMove.MoveTier.Walk, null,
			RtsUnitMember.FacingArrowMode.TurnOverDistance, 0, null, false, 0f, null,
			_waitAtSegmentStart: false);

		yield return null;

		var descriptors = new List<RtsUnitMember.WaitPointDescriptor>();
		unit.CollectWaitPointDescriptors(descriptors);
		Assert.That(descriptors.Count, Is.EqualTo(3), "plan must expose exactly three numbered stops");
	}

	[UnityTest]
	public IEnumerator ShiftAltFourthLeg_RunsWithoutWaitGroup()
	{
		RtsUnitSelectionManager manager = RtsUnitSelectionManager.Instance;
		RtsUnitMember unit = SpawnUnit(new Vector3(0f, 0f, -10f));
		yield return null;
		yield return null;

		manager.SetSelection(new List<RtsUnitMember> { unit });
		var offsets = new List<Vector3> { Vector3.zero };
		InvokeExecuteWalkOrder(manager, offsets, new Vector3(0f, 0f, -6f), -1, true);
		InvokeExecuteWalkOrder(manager, offsets, new Vector3(0f, 0f, -2f), -1, true);
		InvokeExecuteWalkOrder(manager, offsets, new Vector3(0f, 0f, 2f), -1, true);
		InvokeExecuteWalkOrder(manager, offsets, new Vector3(0f, 0f, 6f), -1, true);
		yield return null;
		yield return WaitUntil(() => unit.ActiveWaitGroup == 1, "initial plan wait");

		var descriptors = new List<RtsUnitMember.WaitPointDescriptor>();
		unit.CollectWaitPointDescriptors(descriptors);
		Assert.That(descriptors.Count, Is.EqualTo(3), "fourth plan leg must not add another wait icon");
		Assert.That(unit.ActiveWaitGroup, Is.EqualTo(1), "plan must start on wait group 1");

		Assert.That(unit.TryContinueRouteWaitGroup(1), Is.True);
		yield return WaitUntil(() => unit.ActiveWaitGroup == 2, "group 2 after first leg");
		Assert.That(unit.TryContinueRouteWaitGroup(2), Is.True);
		yield return WaitUntil(() => unit.ActiveWaitGroup == 3, "group 3 after second leg");
		Assert.That(unit.TryContinueRouteWaitGroup(3), Is.True);
		yield return WaitUntil(
			() => !unit.HasActiveDestination && !unit.HasQueuedCommands,
			"route finish after capped wait plan",
			k_TimeoutSeconds);
		Assert.That(
			PlanarDistance(unit.transform.position, new Vector3(0f, 0f, 6f)),
			Is.LessThan(k_ArriveDistance),
			"fourth leg did not run after the third wait group");
	}

	[UnityTest]
	public IEnumerator PlanGroup_TwoUnitsWaitTogether_AndReleaseTogether()
	{
		RtsUnitSelectionManager manager = RtsUnitSelectionManager.Instance;
		RtsUnitMember unitA = SpawnUnit(new Vector3(-2f, 0f, -10f));
		RtsUnitMember unitB = SpawnUnit(new Vector3(2f, 0f, -10f));
		yield return null;
		yield return null;

		manager.SetSelection(new List<RtsUnitMember> { unitA, unitB });

		var offsets = new List<Vector3> { new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f) };
		InvokeExecuteWalkOrder(manager, offsets, new Vector3(0f, 0f, -4f), -1, true);
		yield return null;

		Assert.That(unitA.ActiveWaitGroup, Is.EqualTo(1));
		Assert.That(unitB.ActiveWaitGroup, Is.EqualTo(1));

		Vector3 posA = unitA.transform.position;
		Vector3 posB = unitB.transform.position;
		yield return new WaitForSeconds(0.75f);
		Assert.That(PlanarDistance(unitA.transform.position, posA), Is.LessThan(0.5f));
		Assert.That(PlanarDistance(unitB.transform.position, posB), Is.LessThan(0.5f));

		Assert.That(unitA.TryContinueRouteWaitGroup(1), Is.True);
		Assert.That(unitB.TryContinueRouteWaitGroup(1), Is.True);

		yield return WaitUntil(
			() => PlanarDistance(unitA.transform.position, posA) > 0.5f &&
			      PlanarDistance(unitB.transform.position, posB) > 0.5f,
			"both units start after group 1 release");
	}

	[UnityTest]
	public IEnumerator ShiftQueueWithoutAlt_StillStartsImmediately()
	{
		RtsUnitSelectionManager manager = RtsUnitSelectionManager.Instance;
		RtsUnitMember unit = SpawnUnit(new Vector3(0f, 0f, -10f));
		yield return null;
		yield return null;

		manager.SetSelection(new List<RtsUnitMember> { unit });

		Vector3 start = unit.transform.position;
		InvokeExecuteWalkOrder(manager, new List<Vector3> { Vector3.zero }, new Vector3(0f, 0f, -2f), 0, true);
		yield return null;

		Assert.That(unit.ActiveWaitGroup, Is.EqualTo(0), "plain shift queue must not wait");

		yield return WaitUntil(
			() => PlanarDistance(unit.transform.position, start) > 0.5f,
			"plain shift queue movement");
	}

	private static void InvokeExecuteWalkOrder(
		RtsUnitSelectionManager _manager,
		List<Vector3> _offsets,
		Vector3 _center,
		int _waitGroup,
		bool _shiftEnqueue)
	{
		MethodInfo method = typeof(RtsUnitSelectionManager).GetMethod(
			"ExecuteWalkOrder",
			BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.That(method, Is.Not.Null, "RtsUnitSelectionManager.ExecuteWalkOrder not found");

		method.Invoke(_manager, new object[]
		{
			_offsets,
			_center,
			null,
			_waitGroup,
			(RtsUnitMember.FacingArrowMode?)RtsUnitMember.FacingArrowMode.TurnOverDistance,
			null,
			UnitClickToMove.MoveTier.Walk,
			false,
			(Vector3?)null,
			false,
			(float?)null,
			false,
			_shiftEnqueue,
			null,
			null
		});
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

	private RtsUnitMember SpawnArmedUnit(Vector3 _position)
	{
		GameObject go = Object.Instantiate(m_ArmedPrefab, _position, Quaternion.identity);
		go.SetActive(true);
		go.name = m_ArmedPrefab.name + "_RoutePlanFastClone";
		m_Spawned.Add(go);
		RtsUnitMember member = go.GetComponentInChildren<RtsUnitMember>();
		Assert.That(member, Is.Not.Null, "ArmedUnitTemplate has no RtsUnitMember");
		return member;
	}

	private RtsUnitMember SpawnUnit(Vector3 _position)
	{
		GameObject go = Object.Instantiate(m_UnitPrefab, _position, Quaternion.identity);
		go.SetActive(true);
		go.name = m_UnitPrefab.name + "_RoutePlanClone";
		m_Spawned.Add(go);
		RtsUnitMember member = go.GetComponentInChildren<RtsUnitMember>();
		Assert.That(member, Is.Not.Null, "Unit.prefab has no RtsUnitMember");
		return member;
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
			yield return new WaitForSeconds(0.25f);
			elapsed += 0.25f;
		}

		Assert.That(_condition(), Is.True, "timeout waiting: " + _what);
	}
}
