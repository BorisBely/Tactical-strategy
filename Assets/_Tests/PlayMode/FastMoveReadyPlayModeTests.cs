using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// PlayMode integration for run/sprint fast-move (plan 2): lock, restore, player interrupt,
/// fire gates, proximity, group tier and the real RTS input path.
/// </summary>
public sealed class FastMoveReadyPlayModeTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";
	private const float k_TimeoutSeconds = 25f;

	private readonly List<GameObject> m_Spawned = new List<GameObject>(4);
	private GameObject m_ArmedTemplate;
	private GameObject m_UnitTemplate;
	private RtsUnitSelectionManager m_Manager;
	private Camera m_Camera;
	private InputTestFixture m_Input;
	private Keyboard m_Keyboard;
	private Mouse m_Mouse;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_Spawned.Clear();
		m_Input = new InputTestFixture();
		m_Input.Setup();

		SceneManager.LoadScene(k_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		m_ArmedTemplate = FindInActiveScene("ArmedUnitTemplate");
		Assert.That(m_ArmedTemplate, Is.Not.Null, "TestArena needs inactive ArmedUnitTemplate");
		m_UnitTemplate = FindInActiveScene("UnitTemplate");
		Assert.That(m_UnitTemplate, Is.Not.Null, "TestArena needs inactive UnitTemplate");

		m_Manager = RtsUnitSelectionManager.Instance;
		Assert.That(m_Manager, Is.Not.Null, "TestArena needs RtsUnitSelectionManager");
		m_Camera = Camera.main;
		if (m_Camera == null)
		{
			GameObject cameraGo = new GameObject("FastMoveTestCamera");
			m_Camera = cameraGo.AddComponent<Camera>();
		}

		m_Camera.transform.position = new Vector3(0f, 20f, -10f);
		m_Camera.transform.LookAt(Vector3.zero);
		SetPrivateField(m_Manager, "m_SelectionCamera", m_Camera);
		SetPrivateField(m_Manager, "m_BlockPointerOverUi", false);
		SetPrivateField(m_Manager, "m_SelectionRaycastMask", (LayerMask)(-1));
		SetPrivateField(m_Manager, "m_CommandGroundMask", (LayerMask)(-1));

		m_Keyboard = InputSystem.AddDevice<Keyboard>();
		m_Mouse = InputSystem.AddDevice<Mouse>();
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			if (m_Spawned[i] != null)
			{
				RtsUnitMember member = m_Spawned[i].GetComponentInChildren<RtsUnitMember>(true);
				if (member != null && member.isActiveAndEnabled)
					member.HardStop();
				Object.Destroy(m_Spawned[i]);
			}
		}

		m_Spawned.Clear();
		m_Input?.TearDown();
		m_Input = null;
	}

	[UnityTest]
	public IEnumerator RunFromHighReady_LocksAndForcesNotReady()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		unit.Hands.SetPoseModeWanted(WeaponPoseMode.HighReady, false);
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.HighReady,
			"high ready before run");

		IssueRoute(unit, new Vector3(0f, 0f, 14f), UnitClickToMove.MoveTier.Run);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock on run");

		Assert.That(unit.Hands.SavedWantedModeForFastMove, Is.EqualTo(WeaponPoseMode.HighReady));
		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));
		Assert.That(unit.Hands.IsWeaponReadyToFire(), Is.False);
		Assert.That(unit.Member.ActiveMoveTierForDiagnostics, Is.EqualTo(UnitClickToMove.MoveTier.Run));
	}

	[UnityTest]
	public IEnumerator SprintFromHipFire_LocksAndForcesNotReady()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		unit.Hands.SetPoseModeWanted(WeaponPoseMode.HipFire, false);
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.HipFire,
			"hip fire before sprint");

		IssueRoute(unit, new Vector3(0f, 0f, 24f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock on sprint");

		Assert.That(unit.Hands.SavedWantedModeForFastMove, Is.EqualTo(WeaponPoseMode.HipFire));
		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));
		Assert.That(unit.Hands.IsWeaponReadyToFire(), Is.False);
		Assert.That(unit.Member.ActiveMoveTierForDiagnostics, Is.EqualTo(UnitClickToMove.MoveTier.Sprint));
	}

	[UnityTest]
	public IEnumerator RunToSprint_KeepsSingleSnapshotAndNoRestore()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		Vector3 destination = new Vector3(0f, 0f, 24f);
		IssueRoute(unit, destination, UnitClickToMove.MoveTier.Run);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock on run");

		int beginCount = unit.Hands.FastMoveBeginCount;
		int restoreCount = unit.Hands.FastMoveRestoreCount;

		Assert.That(unit.Member.TryUpgradeMoveTargetToTier(destination, UnitClickToMove.MoveTier.Sprint),
			Is.True, "active run segment did not upgrade to sprint");
		yield return null;

		Assert.That(unit.Member.ActiveMoveTierForDiagnostics, Is.EqualTo(UnitClickToMove.MoveTier.Sprint));
		Assert.That(unit.Hands.IsFastMoveReadyLocked, Is.True);
		Assert.That(unit.Hands.FastMoveBeginCount, Is.EqualTo(beginCount),
			"run→sprint restarted the snapshot");
		Assert.That(unit.Hands.FastMoveRestoreCount, Is.EqualTo(restoreCount),
			"run→sprint restored the pose");
		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));
	}

	[UnityTest]
	public IEnumerator Arrival_RestoresSavedWantedMode()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		unit.Hands.SetPoseModeWanted(WeaponPoseMode.HighReady, false);
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.HighReady,
			"high ready before arrival sprint");

		IssueRoute(unit, new Vector3(0f, 0f, 4f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock before arrival");
		yield return WaitUntil(() => !unit.Hands.IsFastMoveReadyLocked, "fast lock release on arrival");
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.HighReady,
			"restored high ready after arrival");

		Assert.That(unit.Hands.WantedMode, Is.EqualTo(WeaponPoseMode.HighReady));
		Assert.That(unit.Hands.FastMoveRestoreCount, Is.GreaterThanOrEqualTo(1));
		Assert.That(unit.Hands.LastFastMoveExitReason, Is.EqualTo(FastMoveExitReason.Arrived));
	}

	[UnityTest]
	public IEnumerator Sprint_CloseTarget_NoShotThenHipFireAfterStop()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		GameObject enemy = SpawnEnemy(new Vector3(0f, 0f, 4f));
		yield return null;
		yield return null;

		unit.Selector.SetSelectedTargetForDiagnostics(
			enemy.transform,
			enemy.transform.position + Vector3.up * 1.2f);
		unit.Selector.enabled = false;

		IssueRoute(unit, new Vector3(0f, 0f, 20f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock with close target");

		int ammoBefore = MagazineAmmo(unit.Runtime);
		WeaponShotAttemptResult duringFast = unit.Fire.TryFireSingleShot();
		Assert.That(duringFast, Is.Not.EqualTo(WeaponShotAttemptResult.Success),
			"fast move allowed a shot");
		Assert.That(MagazineAmmo(unit.Runtime), Is.EqualTo(ammoBefore));
		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));

		unit.Member.HardStop();
		yield return WaitUntil(() => !unit.Hands.IsFastMoveReadyLocked, "fast lock release on hard stop");
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.HipFire,
			"close hip fire after fast stop");
		Assert.That(unit.Hands.IsCurrentFirePoseRangeValid, Is.True);
	}

	[UnityTest]
	public IEnumerator Sprint_FarTarget_AcquiresAimingAfterStop()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		GameObject enemy = SpawnEnemy(new Vector3(0f, 0f, 30f));
		yield return null;
		yield return null;

		unit.Selector.SetSelectedTargetForDiagnostics(
			enemy.transform,
			enemy.transform.position + Vector3.up * 1.2f);
		unit.Selector.enabled = false;

		IssueRoute(unit, new Vector3(0f, 0f, 22f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock with far target");

		int ammoBefore = MagazineAmmo(unit.Runtime);
		Assert.That(unit.Fire.TryFireSingleShot(), Is.Not.EqualTo(WeaponShotAttemptResult.Success));
		Assert.That(MagazineAmmo(unit.Runtime), Is.EqualTo(ammoBefore));
		Assert.That(unit.Hands.SavedWantedModeForFastMove, Is.EqualTo(WeaponPoseMode.HipFire),
			"snapshot must keep WantedMode, not the effective Aiming pose");

		unit.Member.HardStop();
		yield return WaitUntil(() => !unit.Hands.IsFastMoveReadyLocked, "fast lock release before acquire");

		bool observedAcquire = unit.Hands.CurrentEngagementPhase == WeaponEngagementPhase.HipFireAcquire;
		if (observedAcquire)
		{
			Assert.That(unit.Hands.IsCurrentFirePoseRangeValid, Is.False,
				"far hip-fire acquire must not authorize a shot");
			Assert.That(unit.Fire.TryFireSingleShot(), Is.Not.EqualTo(WeaponShotAttemptResult.Success));
		}

		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.Aiming,
			"far target acquire → aiming");
		Assert.That(unit.Hands.IsCurrentFirePoseRangeValid, Is.True);
	}

	[UnityTest]
	public IEnumerator DirectFireControllerDuringFast_IsDeniedWithoutAmmoLoss()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		IssueRoute(unit, new Vector3(0f, 0f, 24f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock before direct fire");

		int ammoBefore = MagazineAmmo(unit.Runtime);
		UnitClickToMove.MoveTier tierBefore = unit.Member.ActiveMoveTierForDiagnostics;

		WeaponShotAttemptResult result = unit.Fire.TryFireSingleShot();
		yield return null;

		Assert.That(result, Is.EqualTo(WeaponShotAttemptResult.NotReady));
		Assert.That(MagazineAmmo(unit.Runtime), Is.EqualTo(ammoBefore), "fast move consumed ammo");
		Assert.That(unit.Member.ActiveMoveTierForDiagnostics, Is.EqualTo(tierBefore),
			"direct fire changed the movement tier");
		Assert.That(unit.Hands.IsFastMoveReadyLocked, Is.True);
	}

	[UnityTest]
	public IEnumerator FireCommandDuringFast_StopsWithoutInterrupt()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		IssueRoute(unit, new Vector3(0f, 0f, 24f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock before fire command");

		unit.Fire.StartFiring();
		yield return null;
		yield return null;

		Assert.That(unit.Fire.IsFiringCommandActive, Is.False,
			"automatic fire command stayed active during fast move");
		Assert.That(unit.Hands.IsFastMoveReadyLocked, Is.True);
		Assert.That(unit.Hands.FastMovePlayerInterruptCount, Is.Zero);
		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));
	}

	[UnityTest]
	public IEnumerator PlayerReadyInterrupt_ConvertsRouteToWalkAndHipFire()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		unit.Hands.SetPoseModeWanted(WeaponPoseMode.HighReady, false);
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.HighReady,
			"high ready before player interrupt");

		unit.Member.EnqueueWaypoint(new Vector3(0f, 0f, 10f), UnitClickToMove.MoveTier.Sprint, null);
		unit.Member.EnqueueWaypoint(new Vector3(0f, 0f, 20f), UnitClickToMove.MoveTier.Sprint, null);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock before ready interrupt");
		yield return WaitUntil(() => unit.Member.QueuedCommandCountForDiagnostics >= 1,
			"second sprint waypoint queued");

		int restoreBefore = unit.Hands.FastMoveRestoreCount;
		bool interrupted = unit.Member.RequestPlayerCombatInterrupt(FastMoveExitReason.PlayerReady);
		yield return null;
		yield return null;

		Assert.That(interrupted, Is.True);
		Assert.That(unit.Hands.IsFastMoveReadyLocked, Is.False);
		Assert.That(unit.Member.ActiveMoveTierForDiagnostics, Is.EqualTo(UnitClickToMove.MoveTier.Walk));
		Assert.That(unit.Member.GetQueuedCommandTierForDiagnostics(0), Is.EqualTo(UnitClickToMove.MoveTier.Walk),
			"remaining queued sprint segment was not converted to walk");
		Assert.That(unit.Hands.WantedMode, Is.EqualTo(WeaponPoseMode.HipFire));
		Assert.That(unit.Hands.FastMoveRestoreCount, Is.EqualTo(restoreBefore),
			"player interrupt restored the old wanted mode");
		Assert.That(unit.Hands.FastMovePlayerInterruptCount, Is.EqualTo(1));
	}

	[UnityTest]
	public IEnumerator PlayerFireInterrupt_WalksAndPreparesHipFire()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		unit.Hands.SetPoseModeWanted(WeaponPoseMode.HighReady, false);
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.HighReady,
			"high ready before manual fire");

		IssueRoute(unit, new Vector3(0f, 0f, 24f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock before manual fire");

		unit.Member.StartFiring();
		yield return WaitUntil(() => !unit.Hands.IsFastMoveReadyLocked, "fire interrupt released fast lock");
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.HipFire,
			"manual fire interrupt prepared hip fire");

		Assert.That(unit.Member.ActiveMoveTierForDiagnostics, Is.EqualTo(UnitClickToMove.MoveTier.Walk));
		Assert.That(unit.Hands.WantedMode, Is.EqualTo(WeaponPoseMode.HipFire));
		Assert.That(unit.Hands.FastMovePlayerInterruptCount, Is.EqualTo(1));
	}

	[UnityTest]
	public IEnumerator ProximityDuringFast_StaysNotReadyThenHighReady()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		unit.Hands.SetProximityReadyBlock(true);
		IssueRoute(unit, new Vector3(0f, 0f, 18f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock with proximity block");

		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady),
			"proximity overrode the fast-lock pose");

		unit.Member.HardStop();
		yield return WaitUntil(() => !unit.Hands.IsFastMoveReadyLocked, "fast lock release with proximity");
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.HighReady,
			"proximity produced high ready after fast exit");

		unit.Hands.SetProximityReadyBlock(false);
	}

	[UnityTest]
	public IEnumerator GroupRunToSprint_SessionUpdatesWithoutPathRebuild()
	{
		TestUnit first = SpawnArmedShooter(new Vector3(-1f, 0f, 0f));
		TestUnit second = SpawnArmedShooter(new Vector3(1f, 0f, 0f));
		yield return null;
		yield return null;

		var units = new List<RtsUnitMember> { first.Member, second.Member };
		m_Manager.SetSelection(units);
		int issued = m_Manager.IssueGroupMove(units, new Vector3(0f, 0f, 16f), UnitClickToMove.MoveTier.Run);
		Assert.That(issued, Is.EqualTo(2));
		yield return null;

		GroupMoveSession session = first.Member.ActiveGroupMoveSession;
		Assert.That(session, Is.Not.Null, "group session was not created");
		Assert.That(second.Member.ActiveGroupMoveSession, Is.SameAs(session));
		Assert.That(session.Order.MoveTier, Is.EqualTo(UnitClickToMove.MoveTier.Run));
		Assert.That(session.IsCohesionSyncEnabled, Is.True);

		List<Vector3> pathReference = session.ReferencePath;
		int pathCount = pathReference.Count;

		session.SetMoveTier(UnitClickToMove.MoveTier.Sprint);
		yield return null;

		Assert.That(session.Order.MoveTier, Is.EqualTo(UnitClickToMove.MoveTier.Sprint));
		Assert.That(session.IsCohesionSyncEnabled, Is.False);
		Assert.That(ReferenceEquals(session.ReferencePath, pathReference), Is.True,
			"group tier change rebuilt the reference path");
		Assert.That(session.ReferencePath.Count, Is.EqualTo(pathCount));
		Assert.That(session.Members.Count, Is.EqualTo(2));
	}

	[UnityTest]
	public IEnumerator TripleClick_RealInput_IssuesSprintOnce()
	{
		TestUnit unit = SpawnArmedShooter(new Vector3(0f, 0f, -10f));
		yield return null;
		yield return null;
		m_Manager.SetSelection(new List<RtsUnitMember> { unit.Member });

		Vector2 screen = ScreenPoint(new Vector3(0f, 0f, -4f));
		m_Input.Set(m_Mouse.position, screen);

		yield return ClickRight();
		yield return ClickRight();
		yield return ClickRight();

		yield return WaitUntil(() => unit.Member.ActiveMoveTierForDiagnostics == UnitClickToMove.MoveTier.Sprint,
			"triple click sprint tier");
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "triple click fast lock");
		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));
		Assert.That(unit.Member.QueuedCommandCountForDiagnostics, Is.Zero,
			"triple click created a duplicate waypoint");
		Assert.That(unit.Member.PathLine, Is.Not.Null, "sprint route line missing");
		Assert.That(unit.Member.PathLine.startColor.g, Is.LessThan(0.5f),
			"sprint line is not visually distinct from run");
	}

	[UnityTest]
	public IEnumerator SprintModifier_RealInput_SingleClickIssuesSprint()
	{
		TestUnit unit = SpawnArmedShooter(new Vector3(0f, 0f, -10f));
		yield return null;
		yield return null;
		m_Manager.SetSelection(new List<RtsUnitMember> { unit.Member });

		Vector2 screen = ScreenPoint(new Vector3(0f, 0f, -4f));
		m_Input.Set(m_Mouse.position, screen);
		m_Input.Press(m_Keyboard.xKey);
		yield return null;

		yield return ClickRight();
		m_Input.Release(m_Keyboard.xKey);

		yield return WaitUntil(() => unit.Member.ActiveMoveTierForDiagnostics == UnitClickToMove.MoveTier.Sprint,
			"X + RMB sprint tier");
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "X + RMB fast lock");
		Assert.That(unit.Member.QueuedCommandCountForDiagnostics, Is.Zero,
			"X + RMB created a duplicate waypoint");
	}

	[UnityTest]
	public IEnumerator LongFastLock_KeepsStateWithoutRestoreSpam()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		IssueRoute(unit, new Vector3(0f, 0f, 24f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "long route fast lock");

		int begin = unit.Hands.FastMoveBeginCount;
		int restore = unit.Hands.FastMoveRestoreCount;
		int clear = unit.Hands.FastMoveClearCount;
		UnitClickToMove.MoveTier tier = unit.Member.ActiveMoveTierForDiagnostics;

		yield return new WaitForSeconds(3f);

		Assert.That(unit.Hands.IsFastMoveReadyLocked, Is.True, "fast lock released while still moving");
		Assert.That(unit.Member.ActiveMoveTierForDiagnostics, Is.EqualTo(tier));
		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));
		Assert.That(unit.Hands.FastMoveBeginCount, Is.EqualTo(begin));
		Assert.That(unit.Hands.FastMoveRestoreCount, Is.EqualTo(restore));
		Assert.That(unit.Hands.FastMoveClearCount, Is.EqualTo(clear));
	}

	[UnityTest]
	public IEnumerator AlreadyExhausted_DoesNotEnterFastLock()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		UnitStamina stamina = unit.Root.GetComponentInChildren<UnitStamina>(true);
		Assert.That(stamina, Is.Not.Null, "unit has no UnitStamina");
		FieldInfo staminaField = typeof(UnitStamina).GetField("m_Stamina",
			BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.That(staminaField, Is.Not.Null);
		staminaField.SetValue(stamina, -1000f);

		IssueRoute(unit, new Vector3(0f, 0f, 20f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Member.ActiveMoveTierForDiagnostics == UnitClickToMove.MoveTier.Walk,
			"exhausted sprint normalized to walk");

		Assert.That(unit.Hands.IsFastMoveReadyLocked, Is.False,
			"exhausted unit received a transient fast lock");
		Assert.That(unit.Hands.FastMoveBeginCount, Is.Zero);
	}

	[UnityTest]
	public IEnumerator CrouchBeforeFast_StandsAndStaysStanding()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		unit.Member.RequestStance(LocomotionStance.Crouch);
		yield return WaitUntil(() => unit.Stance.CurrentStance == LocomotionStance.Crouch,
			"unit crouched before fast move");

		IssueRoute(unit, new Vector3(0f, 0f, 16f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock while crouched");
		yield return WaitUntil(() => unit.Stance.CurrentStance == LocomotionStance.Standing,
			"fast move stands the crouched unit");

		unit.Member.HardStop();
		yield return WaitUntil(() => !unit.Hands.IsFastMoveReadyLocked, "fast lock release after crouch sprint");
		yield return null;
		Assert.That(unit.Stance.CurrentStance, Is.EqualTo(LocomotionStance.Standing),
			"arrival restored the old crouch stance");
	}

	[UnityTest]
	public IEnumerator SoundAlertDuringFast_DoesNotBreakLockOrRaisePose()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		IssueRoute(unit, new Vector3(0f, 0f, 24f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock before sound alert");

		unit.Hands.NotifyCombatAlert();
		bool switched = unit.Hands.TrySwitchNotReadyTo(WeaponPoseState.HighReady);
		yield return null;

		Assert.That(switched, Is.False, "combat alert raised the pose during fast move");
		Assert.That(unit.Hands.IsFastMoveReadyLocked, Is.True);
		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));
		Assert.That(unit.Member.ActiveMoveTierForDiagnostics, Is.EqualTo(UnitClickToMove.MoveTier.Sprint));
	}

	[UnityTest]
	public IEnumerator GroupPlayerInterrupt_ConvertsWholeSessionToWalk()
	{
		TestUnit first = SpawnArmedShooter(new Vector3(-1f, 0f, 0f));
		TestUnit second = SpawnArmedShooter(new Vector3(1f, 0f, 0f));
		yield return null;
		yield return null;

		var units = new List<RtsUnitMember> { first.Member, second.Member };
		m_Manager.SetSelection(units);
		int issued = m_Manager.IssueGroupMove(units, new Vector3(0f, 0f, 20f), UnitClickToMove.MoveTier.Run);
		Assert.That(issued, Is.EqualTo(2));
		yield return WaitUntil(() => first.Hands.IsFastMoveReadyLocked && second.Hands.IsFastMoveReadyLocked,
			"group fast lock before player interrupt");

		GroupMoveSession session = first.Member.ActiveGroupMoveSession;
		Assert.That(session, Is.Not.Null);
		Assert.That(second.Member.ActiveGroupMoveSession, Is.SameAs(session));

		bool interrupted = first.Member.RequestPlayerCombatInterrupt(FastMoveExitReason.PlayerReady);
		yield return null;
		yield return null;

		Assert.That(interrupted, Is.True);
		Assert.That(session.Order.MoveTier, Is.EqualTo(UnitClickToMove.MoveTier.Walk));
		Assert.That(session.IsCohesionSyncEnabled, Is.True);
		Assert.That(first.Member.ActiveMoveTierForDiagnostics, Is.EqualTo(UnitClickToMove.MoveTier.Walk));
		Assert.That(second.Member.ActiveMoveTierForDiagnostics, Is.EqualTo(UnitClickToMove.MoveTier.Walk));
		Assert.That(first.Hands.IsFastMoveReadyLocked, Is.False);
		Assert.That(second.Hands.IsFastMoveReadyLocked, Is.False);
	}

	[UnityTest]
	public IEnumerator FacingTurnAtFastWaypoint_KeepsLockWithoutPoseFlash()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		unit.Hands.SetPoseModeWanted(WeaponPoseMode.LowReady, false);
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.LowReady,
			"low ready before fast corner");

		Vector3 corner = new Vector3(0f, 0f, 8f);
		Vector3 destination = new Vector3(0f, 0f, 20f);
		unit.Member.EnqueueWaypoint(
			corner,
			UnitClickToMove.MoveTier.Run,
			90f,
			RtsUnitMember.FacingArrowMode.TurnOnArrival);
		unit.Member.EnqueueWaypoint(destination, UnitClickToMove.MoveTier.Run, null);

		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock before corner turn");
		int beginBefore = unit.Hands.FastMoveBeginCount;
		int restoreBefore = unit.Hands.FastMoveRestoreCount;

		float start = Time.time;
		while (Time.time - start < 20f && PlanarDistance(unit.Root.transform.position, destination) > 1.5f)
		{
			if (PlanarDistance(unit.Root.transform.position, destination) > 2f)
			{
				Assert.That(unit.Hands.IsFastMoveReadyLocked, Is.True,
					"fast lock ended at an intermediate waypoint: reason=" +
					unit.Hands.LastFastMoveExitReason +
					" dist=" + PlanarDistance(unit.Root.transform.position, destination).ToString("F1") +
					" rotating=" + unit.Member.IsRotatingToRouteFacing +
					" activeDest=" + unit.Member.HasActiveDestination +
					" queued=" + unit.Member.HasQueuedCommands +
					" tier=" + unit.Member.ActiveMoveTierForDiagnostics);
				Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady),
					"pose flashed during an intermediate fast waypoint transition");
				Assert.That(unit.Hands.FastMoveRestoreCount, Is.EqualTo(restoreBefore),
					"pose restore fired at an intermediate waypoint");
				Assert.That(unit.Hands.FastMoveBeginCount, Is.EqualTo(beginBefore),
					"fast move re-entered at an intermediate waypoint");
			}

			yield return null;
		}

		yield return WaitUntil(() => !unit.Hands.IsFastMoveReadyLocked, "final fast lock release");
		Assert.That(unit.Hands.LastFastMoveExitReason, Is.EqualTo(FastMoveExitReason.Arrived));
		Assert.That(unit.Hands.FastMoveRestoreCount, Is.EqualTo(restoreBefore + 1));
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.LowReady,
			"low ready restored after final arrival");
	}

	[UnityTest]
	public IEnumerator RapidRunSprintSwitches_KeepOneLockAndSnapshot()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		unit.Hands.SetPoseModeWanted(WeaponPoseMode.HighReady, false);
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.HighReady,
			"high ready before rapid tier switches");

		Vector3 destination = new Vector3(0f, 0f, 24f);
		IssueRoute(unit, destination, UnitClickToMove.MoveTier.Run);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "rapid switch first lock");
		int beginBefore = unit.Hands.FastMoveBeginCount;
		int restoreBefore = unit.Hands.FastMoveRestoreCount;

		Assert.That(unit.Member.TryUpgradeMoveTargetToTier(destination, UnitClickToMove.MoveTier.Sprint),
			Is.True, "run did not upgrade to sprint");
		yield return null;
		AssertRunSprintSwitchState(unit, UnitClickToMove.MoveTier.Sprint, beginBefore, restoreBefore);

		Assert.That(unit.Member.TryUpgradeMoveTargetToTier(
				destination, UnitClickToMove.MoveTier.Run, 0.75f, _allowDowngrade: true),
			Is.True, "sprint did not downgrade to run");
		yield return null;
		AssertRunSprintSwitchState(unit, UnitClickToMove.MoveTier.Run, beginBefore, restoreBefore);

		Assert.That(unit.Member.TryUpgradeMoveTargetToTier(destination, UnitClickToMove.MoveTier.Sprint),
			Is.True, "run did not upgrade to sprint again");
		yield return null;
		AssertRunSprintSwitchState(unit, UnitClickToMove.MoveTier.Sprint, beginBefore, restoreBefore);

		float start = Time.time;
		while (Time.time - start < 1f)
		{
			Assert.That(unit.Hands.IsFastMoveReadyLocked, Is.True, "rapid tier switch released the lock");
			Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady),
				"rapid tier switch published a non-fast pose");
			Assert.That(unit.Hands.FastMoveBeginCount, Is.EqualTo(beginBefore));
			Assert.That(unit.Hands.FastMoveRestoreCount, Is.EqualTo(restoreBefore));
			yield return null;
		}
	}

	[UnityTest]
	public IEnumerator DeathDuringFast_ClearsWithoutRestore()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		unit.Hands.SetPoseModeWanted(WeaponPoseMode.HighReady, false);
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.HighReady,
			"high ready before death");

		IssueRoute(unit, new Vector3(0f, 0f, 24f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock before death");

		int restoreBefore = unit.Hands.FastMoveRestoreCount;
		unit.Health.EnterDead();
		yield return WaitUntil(() => !unit.Hands.IsFastMoveReadyLocked, "death clears fast lock");

		Assert.That(unit.Hands.LastFastMoveExitReason, Is.EqualTo(FastMoveExitReason.Life));
		Assert.That(unit.Hands.FastMoveClearCount, Is.EqualTo(1));
		Assert.That(unit.Hands.FastMoveRestoreCount, Is.EqualTo(restoreBefore),
			"death restored the old wanted mode");
	}

	[UnityTest]
	public IEnumerator UnconsciousDuringFast_ClearsWithoutRestore()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		unit.Hands.SetPoseModeWanted(WeaponPoseMode.HighReady, false);
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.HighReady,
			"high ready before knockout");

		IssueRoute(unit, new Vector3(0f, 0f, 24f), UnitClickToMove.MoveTier.Run);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock before knockout");

		int restoreBefore = unit.Hands.FastMoveRestoreCount;
		unit.Consciousness.EnterUnconscious();
		yield return WaitUntil(() => !unit.Hands.IsFastMoveReadyLocked, "knockout clears fast lock");

		Assert.That(unit.Hands.LastFastMoveExitReason, Is.EqualTo(FastMoveExitReason.Life));
		Assert.That(unit.Hands.FastMoveClearCount, Is.EqualTo(1));
		Assert.That(unit.Hands.FastMoveRestoreCount, Is.EqualTo(restoreBefore));
	}

	[UnityTest]
	public IEnumerator WeaponChangedDuringFast_ClearsWithoutRestore()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		unit.Hands.SetPoseModeWanted(WeaponPoseMode.HighReady, false);
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.HighReady,
			"high ready before weapon change");

		IssueRoute(unit, new Vector3(0f, 0f, 24f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock before weapon change");

		int restoreBefore = unit.Hands.FastMoveRestoreCount;
		unit.Equipment.ClearMainWeapon();
		yield return WaitUntil(() => !unit.Hands.IsFastMoveReadyLocked, "weapon change clears fast lock");
		yield return null;
		yield return null;

		Assert.That(unit.Hands.LastFastMoveExitReason, Is.EqualTo(FastMoveExitReason.WeaponChanged));
		Assert.That(unit.Hands.FastMoveClearCount, Is.EqualTo(1));
		Assert.That(unit.Hands.FastMoveRestoreCount, Is.EqualTo(restoreBefore),
			"weapon change restored the old wanted mode");
		Assert.That(unit.Hands.WantedMode, Is.Not.EqualTo(WeaponPoseMode.HighReady));
		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));
	}

	[UnityTest]
	public IEnumerator ObserveThenFast_ObservationIsNotRestored()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		Assert.That(unit.Hands.SetObservationWanted(true), Is.True, "observation did not start");
		yield return WaitUntil(() => unit.Hands.IsObservationActive &&
		                             unit.Hands.EffectivePoseState == WeaponPoseState.Aiming,
			"observation aiming");

		IssueRoute(unit, new Vector3(0f, 0f, 20f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock during observation");

		Assert.That(unit.Hands.IsObservationActive, Is.False, "fast move kept observing");
		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));

		unit.Member.HardStop();
		yield return WaitUntil(() => !unit.Hands.IsFastMoveReadyLocked, "fast lock release after observation");
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.HipFire,
			"hip fire after observation fast move");
		yield return new WaitForSeconds(0.5f);

		Assert.That(unit.Hands.IsObservationActive, Is.False, "observation was restored after fast move");
		Assert.That(unit.Hands.EffectivePoseState, Is.Not.EqualTo(WeaponPoseState.Aiming));
	}

	[UnityTest]
	public IEnumerator ImmediateThreatDuringFast_KeepsLockAndTier()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		GameObject enemy = SpawnEnemy(new Vector3(0f, 0f, 12f));
		yield return null;
		yield return null;

		Assert.That(unit.Ai, Is.Not.Null, "unit has no UnitAIController");
		IssueRoute(unit, new Vector3(0f, 0f, 24f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock before threat");

		int ammoBefore = MagazineAmmo(unit.Runtime);
		unit.Ai.NotifyHostileAttack(enemy.transform, ImmediateThreatCause.IncomingFire);
		yield return WaitUntil(() => unit.Ai.ImmediateThreat, "immediate threat flag");
		yield return new WaitForSeconds(1f);

		Assert.That(unit.Hands.IsFastMoveReadyLocked, Is.True, "immediate threat cancelled fast move");
		Assert.That(unit.Member.ActiveMoveTierForDiagnostics, Is.EqualTo(UnitClickToMove.MoveTier.Sprint));
		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));
		Assert.That(unit.Hands.FastMovePlayerInterruptCount, Is.Zero);
		Assert.That(MagazineAmmo(unit.Runtime), Is.EqualTo(ammoBefore));
	}

	[UnityTest]
	public IEnumerator FireDisciplineDuringFast_DoesNotFireOrInterrupt()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		GameObject enemy = SpawnEnemy(new Vector3(0f, 0f, 30f));
		yield return null;
		yield return null;

		unit.Selector.SetSelectedTargetForDiagnostics(
			enemy.transform,
			enemy.transform.position + Vector3.up * 1.2f);
		unit.Selector.enabled = false;

		Assert.That(unit.Discipline, Is.Not.Null, "unit has no fire discipline controller");
		unit.Fire.RequireVisibleTarget = false;
		int starts = 0;
		System.Action onStart = () => starts++;
		unit.Fire.FiringCommandStarted += onStart;

		yield return WaitUntil(() => unit.Discipline.HasActivePlan, "fire discipline plan", 15f);
		Assert.That(unit.Fire.ShouldHoldVirtualTriggerIgnoringAim(), Is.True,
			"discipline had no engageable target before fast move");

		IssueRoute(unit, new Vector3(0f, 0f, 22f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock before discipline check");
		yield return null;

		starts = 0;
		int ammoBefore = MagazineAmmo(unit.Runtime);
		yield return new WaitForSeconds(1.5f);

		Assert.That(starts, Is.Zero, "fire discipline issued a firing command during fast move");
		Assert.That(unit.Discipline.HasActivePlan, Is.False, "fire discipline stayed engaged during fast move");
		Assert.That(unit.Fire.IsFiringCommandActive, Is.False);
		Assert.That(unit.Fire.ShouldHoldVirtualTriggerIgnoringAim(), Is.False,
			"virtual trigger stayed eligible during fast move");
		Assert.That(unit.Hands.IsFastMoveReadyLocked, Is.True);
		Assert.That(unit.Hands.FastMovePlayerInterruptCount, Is.Zero);
		Assert.That(MagazineAmmo(unit.Runtime), Is.EqualTo(ammoBefore));

		unit.Fire.FiringCommandStarted -= onStart;
	}

	[UnityTest]
	public IEnumerator RunManualFire_CloseTarget_WalksThenShootsAfterGates()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		GameObject enemy = SpawnEnemy(new Vector3(0f, 0f, 4f));
		yield return null;
		yield return null;

		unit.Selector.SetSelectedTargetForDiagnostics(
			enemy.transform,
			enemy.transform.position + Vector3.up * 1.2f);
		unit.Selector.enabled = false;
		unit.Fire.RequireVisibleTarget = false;

		FieldInfo autoLoop = typeof(UnitWeaponFireController).GetField(
			"m_EnableAutomaticFireLoop", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.That(autoLoop, Is.Not.Null);
		autoLoop.SetValue(unit.Fire, false);

		IssueRoute(unit, new Vector3(0f, 0f, 20f), UnitClickToMove.MoveTier.Run);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "fast lock before manual close fire");

		unit.Member.StartFiring();
		yield return WaitUntil(() => !unit.Hands.IsFastMoveReadyLocked, "manual fire released run lock");

		Assert.That(unit.Member.ActiveMoveTierForDiagnostics, Is.EqualTo(UnitClickToMove.MoveTier.Walk));
		Assert.That(unit.Hands.WantedMode, Is.EqualTo(WeaponPoseMode.HipFire));
		Assert.That(unit.Hands.FastMovePlayerInterruptCount, Is.EqualTo(1));

		unit.Member.HardStop();
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.HipFire &&
		                             unit.Hands.IsCurrentFirePoseRangeValid,
			"close hip fire after manual interrupt", 15f);
		yield return WaitUntil(() => unit.Fire.ShouldHoldVirtualTrigger(), "fire gates open after walk", 15f);

		int ammoBeforeShot = MagazineAmmo(unit.Runtime);
		unit.Member.StopFiring();
		yield return null;
		unit.Member.TryFireSingleShot();
		yield return WaitUntil(() => MagazineAmmo(unit.Runtime) < ammoBeforeShot,
			"manual shot after pose and aim gates", 10f);
	}

	[UnityTest]
	[Category("Long")]
	public IEnumerator InterruptThenNewFast_TakesFreshHipFireSnapshot()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		unit.Hands.SetPoseModeWanted(WeaponPoseMode.HighReady, false);
		yield return WaitUntil(() => unit.Hands.EffectivePoseState == WeaponPoseState.HighReady,
			"high ready before first fast move");

		IssueRoute(unit, new Vector3(0f, 0f, 20f), UnitClickToMove.MoveTier.Run);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "first fast lock");

		Assert.That(unit.Member.RequestPlayerCombatInterrupt(FastMoveExitReason.PlayerReady), Is.True);
		yield return null;
		yield return null;

		Assert.That(unit.Hands.IsFastMoveReadyLocked, Is.False);
		Assert.That(unit.Hands.WantedMode, Is.EqualTo(WeaponPoseMode.HipFire));

		IssueRoute(unit, new Vector3(0f, 0f, 24f), UnitClickToMove.MoveTier.Sprint);
		yield return WaitUntil(() => unit.Hands.IsFastMoveReadyLocked, "second fast lock");

		Assert.That(unit.Hands.FastMoveBeginCount, Is.EqualTo(2));
		Assert.That(unit.Hands.SavedWantedModeForFastMove, Is.EqualTo(WeaponPoseMode.HipFire),
			"second fast move reused the old high-ready snapshot");
	}

	[UnityTest]
	public IEnumerator CruiseSpeeds_MatchCalibratedRunAndSprint()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;

		FieldInfo runSpeed = typeof(UnitNavLocomotionDriver).GetField(
			"m_RunSpeed", BindingFlags.Instance | BindingFlags.NonPublic);
		FieldInfo sprintSpeed = typeof(UnitNavLocomotionDriver).GetField(
			"m_SprintSpeed", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.That(runSpeed, Is.Not.Null);
		Assert.That(sprintSpeed, Is.Not.Null);

		Assert.That((float)runSpeed.GetValue(unit.Locomotion), Is.EqualTo(4.69f).Within(0.001f));
		Assert.That((float)sprintSpeed.GetValue(unit.Locomotion), Is.EqualTo(5.88f).Within(0.001f));
	}

	private static void AssertRunSprintSwitchState(
		TestUnit _unit,
		UnitClickToMove.MoveTier _expectedTier,
		int _beginBefore,
		int _restoreBefore)
	{
		Assert.That(_unit.Member.ActiveMoveTierForDiagnostics, Is.EqualTo(_expectedTier));
		Assert.That(_unit.Hands.IsFastMoveReadyLocked, Is.True,
			"tier switch released the fast lock");
		Assert.That(_unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady),
			"tier switch published a non-fast pose");
		Assert.That(_unit.Hands.FastMoveBeginCount, Is.EqualTo(_beginBefore),
			"tier switch restarted the fast snapshot");
		Assert.That(_unit.Hands.FastMoveRestoreCount, Is.EqualTo(_restoreBefore),
			"tier switch restored the pose");
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}

	private IEnumerator ClickRight()
	{
		m_Input.Press(m_Mouse.rightButton);
		yield return null;
		m_Input.Release(m_Mouse.rightButton);
		yield return null;
	}

	private void IssueRoute(TestUnit _unit, Vector3 _destination, UnitClickToMove.MoveTier _tier)
	{
		_unit.Member.EnqueueWaypoint(_destination, _tier, null);
	}

	private Vector2 ScreenPoint(Vector3 _worldPoint)
	{
		return m_Camera.WorldToScreenPoint(_worldPoint);
	}

	private TestUnit SpawnArmedShooter(Vector3 _position)
	{
		GameObject go = Object.Instantiate(m_ArmedTemplate, _position, Quaternion.identity);
		go.name = "FastMoveShooter";
		m_Spawned.Add(go);
		go.SetActive(true);
		ConfigureLikeSpawner(go, UnitTeamId.Player, BuildStarterBasedLoadout(m_ArmedTemplate));

		return new TestUnit
		{
			Root = go,
			Member = go.GetComponentInChildren<RtsUnitMember>(),
			Hands = go.GetComponentInChildren<UnitWeaponReadyHandsLayer>(),
			Fire = go.GetComponentInChildren<UnitWeaponFireController>(),
			Selector = go.GetComponentInChildren<TargetSelector>(),
			Runtime = go.GetComponentInChildren<UnitWeaponRuntime>(),
			Reload = go.GetComponentInChildren<UnitWeaponReloadController>(true),
			Locomotion = go.GetComponentInChildren<UnitNavLocomotionDriver>(),
			Stance = go.GetComponentInChildren<UnitAnimatorStance>(),
			Discipline = go.GetComponentInChildren<UnitWeaponFireDisciplineController>(true),
			Ai = go.GetComponentInChildren<UnitAIController>(true),
			Equipment = go.GetComponentInChildren<UnitEquipment>(true),
			Health = go.GetComponentInChildren<UnitHealth>(true),
			Consciousness = go.GetComponentInChildren<UnitConsciousness>(true),
		};
	}

	private GameObject SpawnEnemy(Vector3 _position)
	{
		GameObject go = Object.Instantiate(m_UnitTemplate, _position, Quaternion.identity);
		go.name = "FastMoveEnemy";
		m_Spawned.Add(go);
		go.SetActive(true);
		ConfigureLikeSpawner(go, UnitTeamId.Enemy, new UnitSpawnLoadout());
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

	private static int MagazineAmmo(UnitWeaponRuntime _runtime)
	{
		if (_runtime == null || _runtime.CurrentMagazine == null)
			return -1;
		return _runtime.CurrentMagazine.CurrentAmmoCount;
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

	private static void SetPrivateField(object _target, string _name, object _value)
	{
		FieldInfo field = _target.GetType().GetField(_name, BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.That(field, Is.Not.Null, "field not found: " + _name);
		field.SetValue(_target, _value);
	}

	private static IEnumerator WaitUntil(System.Func<bool> _condition, string _what, float _timeout = k_TimeoutSeconds)
	{
		bool ok = false;
		float elapsed = 0f;
		while (!ok && elapsed < _timeout)
		{
			ok = _condition();
			if (!ok)
			{
				yield return new WaitForSeconds(0.05f);
				elapsed += 0.05f;
			}
		}

		Assert.That(ok, Is.True, "timeout waiting: " + _what);
	}

	private struct TestUnit
	{
		public GameObject Root;
		public RtsUnitMember Member;
		public UnitWeaponReadyHandsLayer Hands;
		public UnitWeaponFireController Fire;
		public TargetSelector Selector;
		public UnitWeaponRuntime Runtime;
		public UnitWeaponReloadController Reload;
		public UnitNavLocomotionDriver Locomotion;
		public UnitAnimatorStance Stance;
		public UnitWeaponFireDisciplineController Discipline;
		public UnitAIController Ai;
		public UnitEquipment Equipment;
		public UnitHealth Health;
		public UnitConsciousness Consciousness;
	}
}
