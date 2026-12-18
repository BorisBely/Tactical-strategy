using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class GroupFormationPlayModeTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/FormationTestArena.unity";
	private const string k_UnitPrefabPath = "Assets/Prefabs/Characters/Unit.prefab";
	private const string k_VehiclePrefabPath = "Assets/Prefabs/Vehicles/Light_Armored_Car.prefab";
	private const float k_TimeoutSeconds = 45f;

	private readonly List<GameObject> m_Spawned = new List<GameObject>(8);
	private GameObject m_UnitPrefab;
	private GameObject m_ArmedUnitPrefab;
	private GameObject m_VehiclePrefab;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		GroupMoveSessionRegistry.Clear();
		QueuedGroupMoveCoordinator.Clear();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		GroupMoveSession.ResetTestCounters();
#endif

		m_Spawned.Clear();
		SceneManager.LoadScene(k_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(k_ArenaPath));
		Assert.That(RtsUnitSelectionManager.Instance, Is.Not.Null, "FormationTestArena needs RtsSelectionManager");
		Assert.That(
			NavMesh.SamplePosition(new Vector3(20f, 0f, 2f), out _, 0.2f, NavMesh.AllAreas),
			Is.False,
			"wall is not carved from the baked NavMesh");
		Assert.That(
			NavMesh.SamplePosition(new Vector3(20f, 0f, 14f), out _, 0.2f, NavMesh.AllAreas),
			Is.True,
			"corridor gap is not walkable");

		m_UnitPrefab = FindInActiveScene("UnitTemplate");
		Assert.That(m_UnitPrefab, Is.Not.Null, "FormationTestArena needs inactive UnitTemplate");
		m_ArmedUnitPrefab = FindInActiveScene("ArmedUnitTemplate");
		Assert.That(m_ArmedUnitPrefab, Is.Not.Null, "FormationTestArena needs inactive ArmedUnitTemplate");
		m_VehiclePrefab = AssetDatabaseLoadPrefab(k_VehiclePrefabPath);
	}

	[TearDown]
	public void TearDown()
	{
		GroupMoveSessionRegistry.Clear();
		QueuedGroupMoveCoordinator.Clear();

		for (int i = 0; i < m_Spawned.Count; i++)
			if (m_Spawned[i] != null)
				Object.Destroy(m_Spawned[i]);
		m_Spawned.Clear();
	}

	[UnityTest]
	public IEnumerator Group_ReachesTargetAndCompletesSession()
	{
		var units = new List<RtsUnitMember>(5);
		for (int i = 0; i < 5; i++)
			units.Add(SpawnUnit(new Vector3(11.5f + i * 0.4f, 0f, -5f)));

		yield return null;
		yield return null;

		Vector3 target = new Vector3(12f, 0f, 2f);
		RtsUnitSelectionManager.Instance.SetSelection(new List<RtsUnitMember>(units));
		int issued = RtsUnitSelectionManager.Instance.IssueGroupMove(
			units,
			target,
			UnitClickToMove.MoveTier.Walk,
			_enqueue: false,
			_waitGroup: 0);

		Assert.That(issued, Is.EqualTo(units.Count));
		GroupMoveSession session = units[0].ActiveGroupMoveSession;
		Assert.That(session, Is.Not.Null, "group session was not created");

		yield return WaitUntil(
			() => AllNear(units, target, 8f),
			"group arrival");
		yield return WaitUntil(
			() => session.IsComplete,
			"group session completion");

		Assert.That(session.IsComplete, Is.True);
	}

	[UnityTest]
	[Category("Long")]
	public IEnumerator Wall_GroupReachesTargetAndStaysOnNavMesh()
	{
		var units = new List<RtsUnitMember>(4);
		for (int i = 0; i < 4; i++)
			units.Add(SpawnUnit(new Vector3(18.5f + i, 0f, -5f)));

		yield return null;
		yield return null;

		Vector3 target = new Vector3(20f, 0f, 5.5f);
		RtsUnitSelectionManager.Instance.SetSelection(new List<RtsUnitMember>(units));
		int issued = RtsUnitSelectionManager.Instance.IssueGroupMove(units, target);

		Assert.That(issued, Is.EqualTo(units.Count));
		Assert.That(units[0].ActiveGroupMoveSession, Is.Not.Null, "group session was not created");
		GroupMoveSession session = units[0].ActiveGroupMoveSession;

		yield return WaitUntil(
			() => AllNear(units, target, 3.5f),
			"wall group arrival");
		yield return WaitUntil(
			() => session.IsComplete,
			"wall group session completion");

		for (int i = 0; i < units.Count; i++)
		{
			Assert.That(
				NavMesh.SamplePosition(units[i].transform.position, out _, 1.5f, NavMesh.AllAreas),
				Is.True,
				$"unit{i} left the NavMesh");
		}

		Assert.That(session.IsComplete, Is.True, "group session did not complete");
	}

	[UnityTest]
	public IEnumerator Corner_GroupArrivesWithoutMemberDetach()
	{
		var units = new List<RtsUnitMember>(3)
		{
			SpawnUnit(new Vector3(14.5f, 0f, -10f)),
			SpawnUnit(new Vector3(15.5f, 0f, -10.5f)),
			SpawnUnit(new Vector3(16.5f, 0f, -10f)),
		};

		yield return null;
		yield return null;

		Vector3 target = new Vector3(23f, 0f, -2f);
		RtsUnitSelectionManager.Instance.SetSelection(new List<RtsUnitMember>(units));
		int issued = RtsUnitSelectionManager.Instance.IssueGroupMove(units, target);

		Assert.That(issued, Is.EqualTo(units.Count));
		GroupMoveSession session = units[0].ActiveGroupMoveSession;
		Assert.That(session, Is.Not.Null, "group session was not created");

		yield return WaitUntil(
			() => AllNear(units, target, 4f),
			"corner group arrival");
		yield return WaitUntil(
			() => session.IsComplete,
			"corner group session completion");

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		Assert.That(GroupMoveSession.TestDetachedMembers, Is.EqualTo(0), "group member detached at corner");
#endif
		Assert.That(session.IsComplete, Is.True, "group session did not complete");
	}

	[UnityTest]
	public IEnumerator NarrowPassage_GroupPassesWithoutDeadlock()
	{
		var units = new List<RtsUnitMember>(4);
		for (int i = 0; i < 4; i++)
			units.Add(SpawnUnit(new Vector3(19f + (i % 2), 0f, 6.5f - (i / 2))));

		yield return null;
		yield return null;

		Vector3 target = new Vector3(20f, 0f, 22f);
		RtsUnitSelectionManager.Instance.SetSelection(new List<RtsUnitMember>(units));
		int issued = RtsUnitSelectionManager.Instance.IssueGroupMove(units, target);

		Assert.That(issued, Is.EqualTo(units.Count));
		GroupMoveSession session = units[0].ActiveGroupMoveSession;
		Assert.That(session, Is.Not.Null, "group session was not created");

		yield return WaitUntil(
			() => AllNear(units, target, 4f),
			"narrow passage arrival");
		yield return WaitUntil(
			() => session.IsComplete,
			"narrow passage session completion");

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		Assert.That(GroupMoveSession.TestDetachedMembers, Is.EqualTo(0), "unit detached in narrow passage");
#endif
		Assert.That(session.IsComplete, Is.True, "group session did not complete");
	}

	[UnityTest]
	public IEnumerator Unconscious_RemovesMemberAndOthersContinue()
	{
		var units = new List<RtsUnitMember>(3);
		for (int i = 0; i < 3; i++)
			units.Add(SpawnUnit(new Vector3(19f + i, 0f, -5f)));

		yield return null;
		yield return null;

		Vector3 target = new Vector3(20f, 0f, 4f);
		RtsUnitSelectionManager.Instance.SetSelection(new List<RtsUnitMember>(units));
		RtsUnitSelectionManager.Instance.IssueGroupMove(units, target);

		GroupMoveSession session = units[0].ActiveGroupMoveSession;
		Assert.That(session, Is.Not.Null, "group session was not created");
		Assert.That(session.Members.Count, Is.EqualTo(3));

		UnitConsciousness consciousness = units[1].GetComponentInChildren<UnitConsciousness>(true);
		Assert.That(consciousness, Is.Not.Null, "unit has no UnitConsciousness");
		consciousness.EnterUnconscious();

		yield return WaitUntil(
			() => units[1].ActiveGroupMoveSession == null && session.Members.Count < 3,
			"unconscious member detach");

		yield return WaitUntil(
			() => AllNear(new List<RtsUnitMember> { units[0], units[2] }, target, 4f),
			"remaining units arrival");
	}

	[UnityTest]
	public IEnumerator VehicleBoarding_RemovesMemberFromGroup()
	{
		var units = new List<RtsUnitMember>(2)
		{
			SpawnUnit(new Vector3(19.5f, 0f, -6f)),
			SpawnUnit(new Vector3(20.5f, 0f, -6f)),
		};

		Assert.That(m_VehiclePrefab, Is.Not.Null, "vehicle prefab not found");
		GameObject vehicleObject = Object.Instantiate(
			m_VehiclePrefab,
			new Vector3(20f, 0f, -9f),
			Quaternion.identity);
		vehicleObject.SetActive(true);
		m_Spawned.Add(vehicleObject);
		VehicleController vehicle = vehicleObject.GetComponentInChildren<VehicleController>();
		Assert.That(vehicle, Is.Not.Null, "vehicle prefab has no VehicleController");

		yield return null;
		yield return null;

		Vector3 target = new Vector3(20f, 0f, 4f);
		RtsUnitSelectionManager.Instance.SetSelection(new List<RtsUnitMember>(units));
		RtsUnitSelectionManager.Instance.IssueGroupMove(units, target);
		Assert.That(units[0].ActiveGroupMoveSession, Is.Not.Null, "group session was not created");

		vehicle.BoardUnits(new List<RtsUnitMember> { units[0] }, VehicleBoardSide.Any, _forceRun: false);

		yield return WaitUntil(
			() => IsUnitAttached(units[0]),
			"vehicle boarding attach",
			90f);

		yield return WaitUntil(
			() => units[0].ActiveGroupMoveSession == null,
			"boarding member group detach",
			10f);
	}

	[UnityTest]
	public IEnumerator MountDuringFast_ClearsLockWithoutRestore()
	{
		var units = new List<RtsUnitMember>(2)
		{
			SpawnArmedUnit(new Vector3(19.5f, 0f, -6f)),
			SpawnArmedUnit(new Vector3(20.5f, 0f, -6f)),
		};
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands = units[0].GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no weapon ready layer");

		RtsUnitSelectionManager.Instance.SetSelection(new List<RtsUnitMember>(units));
		int issued = RtsUnitSelectionManager.Instance.IssueGroupMove(
			units,
			new Vector3(20f, 0f, 4f),
			UnitClickToMove.MoveTier.Run);
		Assert.That(issued, Is.EqualTo(2));
		yield return WaitUntil(() => hands.IsFastMoveReadyLocked, "fast lock before mount", 10f);

		int restoreBefore = hands.FastMoveRestoreCount;

		Assert.That(m_VehiclePrefab, Is.Not.Null, "vehicle prefab not found");
		GameObject vehicleObject = Object.Instantiate(
			m_VehiclePrefab,
			new Vector3(20f, 0f, -9f),
			Quaternion.identity);
		vehicleObject.SetActive(true);
		m_Spawned.Add(vehicleObject);
		VehicleController vehicle = vehicleObject.GetComponentInChildren<VehicleController>();
		Assert.That(vehicle, Is.Not.Null, "vehicle prefab has no VehicleController");
		yield return null;
		yield return null;

		Assert.That(vehicle.Seats.TryGetSeat(VehicleSeatId.Driver, out VehicleSeatLayout.SeatBinding seat), Is.True);
		Assert.That(seat.Anchor, Is.Not.Null, "driver seat has no anchor");

		UnitVehicleMountState mountState = UnitVehicleMountState.GetOrAdd(units[0]);
		mountState.Mount(vehicle, VehicleSeatId.Driver, seat.Anchor, false);

		Assert.That(UnitVehicleMountState.IsUnitMounted(units[0]), Is.True);
		Assert.That(hands.IsFastMoveReadyLocked, Is.False, "mount kept the fast lock");
		Assert.That(hands.LastFastMoveExitReason, Is.EqualTo(FastMoveExitReason.Mount));
		Assert.That(hands.FastMoveClearCount, Is.EqualTo(1));
		Assert.That(hands.FastMoveRestoreCount, Is.EqualTo(restoreBefore),
			"mount restored the old wanted mode");

		mountState.DismountWorldPosition(new Vector3(19.5f, 0f, -6f), Quaternion.identity);
		yield return null;
	}

	[UnityTest]
	public IEnumerator ShiftQueuedGroupMove_CreatesSessionOnActivation()
	{
		var units = new List<RtsUnitMember>(2)
		{
			SpawnUnit(new Vector3(19f, 0f, -5f)),
			SpawnUnit(new Vector3(21f, 0f, -5f)),
		};

		yield return null;
		yield return null;

		Vector3 target = new Vector3(20f, 0f, 5f);
		RtsUnitSelectionManager.Instance.SetSelection(new List<RtsUnitMember>(units));
		int issued = RtsUnitSelectionManager.Instance.IssueGroupMove(
			units,
			target,
			UnitClickToMove.MoveTier.Walk,
			_enqueue: true);

		Assert.That(issued, Is.EqualTo(units.Count));

		yield return WaitUntil(
			() => units[0].ActiveGroupMoveSession != null,
			"queued group session activation",
			10f);

		GroupMoveSession session = units[0].ActiveGroupMoveSession;
		Assert.That(session, Is.Not.Null);
		Assert.That(session.Members.Count, Is.GreaterThanOrEqualTo(2));
		Assert.That(session.Order.MemberIds.Length, Is.EqualTo(2));

		yield return WaitUntil(
			() => AllNear(units, target, 4f),
			"queued group arrival");
	}

	[UnityTest]
	public IEnumerator QueuedCoordinator_LateMemberJoinsActiveSession()
	{
		var units = new List<RtsUnitMember>(3);
		for (int i = 0; i < 3; i++)
			units.Add(SpawnUnit(new Vector3(-1f + i, 0f, -5f)));

		yield return null;
		yield return null;

		Vector3 target = new Vector3(0f, 0f, 8f);
		var order = new GroupMoveOrder(
			-424242,
			target,
			Vector3.forward,
			3,
			2,
			1.5f,
			UnitClickToMove.MoveTier.Walk,
			new int[3]);
		QueuedGroupMoveCoordinator.Activate(
			units[0],
			new GroupMoveQueuedContext(order, 0, Vector3.zero, target));
		QueuedGroupMoveCoordinator.Activate(
			units[1],
			new GroupMoveQueuedContext(order, 1, new Vector3(1.5f, 0f, 0f), target));

		Assert.That(units[0].ActiveGroupMoveSession, Is.Null, "session started before grouping window");

		yield return new WaitForSeconds(1f);

		GroupMoveSession session = units[0].ActiveGroupMoveSession;
		Assert.That(session, Is.Not.Null, "grouping window did not start the session");
		Assert.That(session.Members.Count, Is.EqualTo(2));

		QueuedGroupMoveCoordinator.Activate(
			units[2],
			new GroupMoveQueuedContext(order, 2, new Vector3(3f, 0f, 0f), target));

		yield return null;

		Assert.That(session.Members.Count, Is.EqualTo(3), "late member was not added to the session");
	}

	private static bool IsUnitAttached(RtsUnitMember _unit)
	{
		return UnitVehicleMountState.IsUnitMounted(_unit);
	}

	private static bool AllNear(List<RtsUnitMember> _units, Vector3 _target, float _distance)
	{
		for (int i = 0; i < _units.Count; i++)
		{
			if (_units[i] == null)
				continue;
			Vector3 delta = _units[i].transform.position - _target;
			delta.y = 0f;
			if (delta.sqrMagnitude > _distance * _distance)
				return false;
		}

		return true;
	}

	private RtsUnitMember SpawnUnit(Vector3 _position)
	{
		GameObject go = Object.Instantiate(m_UnitPrefab, _position, Quaternion.identity);
		go.SetActive(true);
		go.name = m_UnitPrefab.name + "_FormationTestClone";
		m_Spawned.Add(go);
		RtsUnitMember member = go.GetComponentInChildren<RtsUnitMember>();
		Assert.That(member, Is.Not.Null, "Unit.prefab has no RtsUnitMember");
		return member;
	}

	private RtsUnitMember SpawnArmedUnit(Vector3 _position)
	{
		GameObject go = Object.Instantiate(m_ArmedUnitPrefab, _position, Quaternion.identity);
		go.SetActive(true);
		go.name = m_ArmedUnitPrefab.name + "_FormationFastClone";
		m_Spawned.Add(go);
		RtsUnitMember member = go.GetComponentInChildren<RtsUnitMember>();
		Assert.That(member, Is.Not.Null, "ArmedUnitTemplate has no RtsUnitMember");
		return member;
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

	private static GameObject AssetDatabaseLoadPrefab(string _path)
	{
#if UNITY_EDITOR
		return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(_path);
#else
		return null;
#endif
	}

	private static IEnumerator WaitUntil(
		System.Func<bool> _condition,
		string _what,
		float _timeout = k_TimeoutSeconds)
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
