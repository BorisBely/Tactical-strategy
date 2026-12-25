using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// Reproduction tests for continuous facing and root ownership.
/// These cover residual rotation, repeated overrides, moving targets,
/// arrival settle, deferred route facing and sleep restoration.
/// </summary>
[Category("Long")]
public sealed class FacingContinuityTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";
	private const float k_TimeoutSeconds = 20f;

	private readonly List<GameObject> m_Spawned = new List<GameObject>(8);
	private GameObject m_UnitTemplate;
	private GameObject m_ArmedTemplate;
	private GameObject m_Target;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		PerformanceIsolation.DisableNavFacing = false;
		PerformanceIsolation.BypassNavFacingGate = false;

		m_Spawned.Clear();
		DestroyTarget();

		SceneManager.LoadScene(k_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(k_ArenaPath));
		m_UnitTemplate = FindInActiveScene("UnitTemplate");
		m_ArmedTemplate = FindInActiveScene("ArmedUnitTemplate");
		Assert.That(m_UnitTemplate, Is.Not.Null, "TestArena needs inactive UnitTemplate");
		Assert.That(m_ArmedTemplate, Is.Not.Null, "TestArena needs inactive ArmedUnitTemplate");
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
			if (m_Spawned[i] != null)
				Object.Destroy(m_Spawned[i]);
		m_Spawned.Clear();
		DestroyTarget();
		PerformanceIsolation.BypassNavFacingGate = false;
	}

	[UnityTest]
	public IEnumerator WalkAfterNinetyDegreeTurn_AlignsWithinTwoSeconds()
	{
		GameObject unit = SpawnSimple(new Vector3(-10f, 0f, -10f), Quaternion.identity);
		yield return null;
		yield return null;

		UnitNavLocomotionDriver driver = unit.GetComponentInChildren<UnitNavLocomotionDriver>();
		Assert.That(driver, Is.Not.Null, "unit has no locomotion driver");

		Vector3 target = new Vector3(10f, 0f, -10f);
		Assert.That(
			driver.IssueNavOrder(target, UnitNavLocomotionDriver.MoveTier.Walk),
			Is.True,
			"walk order was rejected");

		yield return new WaitForSeconds(2f);

		float yawError = Mathf.Abs(Mathf.DeltaAngle(unit.transform.eulerAngles.y, 90f));
		Assert.That(
			yawError,
			Is.LessThan(2f),
			$"root did not finish the 90° turn (yaw={unit.transform.eulerAngles.y:F1}, error={yawError:F1})");
	}

	[UnityTest]
	public IEnumerator RepeatedSameOverride_ContinuesUntilReached()
	{
		GameObject unit = SpawnSimple(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		UnitNavLocomotionDriver driver = unit.GetComponentInChildren<UnitNavLocomotionDriver>();
		Assert.That(driver, Is.Not.Null, "unit has no locomotion driver");

		driver.OverrideFacingAngle = 135f;
		yield return new WaitForSeconds(0.2f);
		driver.OverrideFacingAngle = 135f;

		yield return WaitUntil(
			() => Mathf.Abs(Mathf.DeltaAngle(unit.transform.eulerAngles.y, 135f)) <= 2f,
			"repeated override alignment",
			3f);

		float yawError = Mathf.Abs(Mathf.DeltaAngle(unit.transform.eulerAngles.y, 135f));
		Assert.That(
			yawError,
			Is.LessThan(2f),
			$"repeated same override did not finish the turn (yaw={unit.transform.eulerAngles.y:F1})");

		yield return WaitUntil(
			() => Mathf.Abs(Mathf.DeltaAngle(unit.transform.eulerAngles.y, 135f)) <= 0.4f,
			"persistent override settle",
			2f);
		yield return new WaitForSeconds(1f);

		int writesBefore = PerfDiagWork.FacingRotationWrites;
		yield return new WaitForSeconds(1f);
		int writeDelta = PerfDiagWork.FacingRotationWrites - writesBefore;
		Assert.That(writeDelta, Is.EqualTo(0), $"persistent override kept writing after alignment: {writeDelta} writes");
		Assert.That(driver.OverrideFacingAngle.HasValue, Is.True, "driver cleared a persistent manual override");
		Assert.That(driver.OverrideFacingAngle.Value, Is.EqualTo(135f));
	}

	[UnityTest]
	public IEnumerator MovingTargetOutsideCone_RecentersRootAndBody()
	{
		GameObject shooter = SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands =
			shooter.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
		UnitNavLocomotionDriver driver =
			shooter.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(selector, Is.Not.Null, "armed unit has no TargetSelector");
		Assert.That(driver, Is.Not.Null, "armed unit has no locomotion driver");

		hands.SetPoseModeWanted(WeaponPoseMode.HighReady, true);
		yield return WaitUntil(() => hands.WantsCombatTargetFacing(), "high-ready pose", 5f);

		m_Target = new GameObject("FacingMovingTarget");
		Vector3 front = new Vector3(0f, 0f, 15f);
		m_Target.transform.position = front;
		selector.SetSelectedTargetForDiagnostics(
			m_Target.transform,
			front + Vector3.up * 1.2f);
		selector.enabled = false;
		yield return new WaitForSeconds(0.5f);

		Vector3 side = Quaternion.Euler(0f, 60f, 0f) * new Vector3(0f, 0f, 15f);
		m_Target.transform.position = side;
		selector.SetSelectedTargetForDiagnostics(
			m_Target.transform,
			side + Vector3.up * 1.2f);

		yield return WaitUntil(
			() =>
			{
				Vector3 toTarget = m_Target.transform.position - shooter.transform.position;
				toTarget.y = 0f;
				return Vector3.Angle(shooter.transform.forward, toTarget) <= 8f;
			},
			"root recenter onto moved target",
			4f);

		Vector3 finalToTarget = m_Target.transform.position - shooter.transform.position;
		finalToTarget.y = 0f;
		Assert.That(
			Vector3.Angle(shooter.transform.forward, finalToTarget),
			Is.LessThan(8f),
			"root did not recenter onto the moving target");
	}

	[UnityTest]
	public IEnumerator ArrivalWithResidualAngle_SettlesToTravelDirection()
	{
		GameObject unit = SpawnSimple(Vector3.zero, Quaternion.Euler(0f, 90f, 0f));
		yield return null;
		yield return null;

		UnitNavLocomotionDriver driver = unit.GetComponentInChildren<UnitNavLocomotionDriver>();
		Assert.That(driver, Is.Not.Null, "unit has no locomotion driver");

		Vector3 target = new Vector3(0f, 0f, 12f);
		Assert.That(
			driver.IssueNavOrder(target, UnitNavLocomotionDriver.MoveTier.Walk),
			Is.True,
			"walk order was rejected");

		yield return WaitUntil(
			() => PlanarDistance(unit.transform.position, target) < 1.5f,
			"arrival",
			20f);
		yield return new WaitForSeconds(1f);

		float yawError = Mathf.Abs(Mathf.DeltaAngle(unit.transform.eulerAngles.y, 0f));
		Assert.That(
			yawError,
			Is.LessThan(3f),
			$"arrival did not settle to travel direction (yaw={unit.transform.eulerAngles.y:F1})");
	}

	[UnityTest]
	public IEnumerator DeferredRouteFacingDuringRun_DoesNotBlockMovementFacing()
	{
		GameObject unit = SpawnSimple(
			new Vector3(0f, 0f, -10f),
			Quaternion.Euler(0f, 90f, 0f));
		yield return null;
		yield return null;

		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>();
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 10f),
			UnitClickToMove.MoveTier.Run,
			null);
		yield return WaitUntil(() => member.HasActiveDestination, "route activation", 3f);
		member.SetWantedFacingAngle(180f);

		yield return new WaitForSeconds(1.5f);

		float yawError = Mathf.Abs(Mathf.DeltaAngle(unit.transform.eulerAngles.y, 0f));
		Assert.That(
			yawError,
			Is.LessThan(15f),
			$"deferred route facing blocked movement-facing (yaw={unit.transform.eulerAngles.y:F1})");
	}

	[UnityTest]
	public IEnumerator RouteWaypointFacing_TurnsAtArrival()
	{
		GameObject unit = SpawnSimple(
			new Vector3(0f, 0f, -6f),
			Quaternion.identity);
		yield return null;
		yield return null;

		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>();
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 0f),
			UnitClickToMove.MoveTier.Walk,
			90f,
			RtsUnitMember.FacingArrowMode.TurnOverDistance);

		bool reached = false;
		float elapsed = 0f;
		while (elapsed < 8f)
		{
			if (Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)) <= 3f)
			{
				reached = true;
				break;
			}

			yield return null;
			elapsed += Time.deltaTime;
		}

		Debug.Log(
			$"[RouteFacingTest] reached={reached} pos={unit.transform.position} bodyYaw={unit.transform.eulerAngles.y:F1} " +
			$"barrelYaw={GetBarrelYaw(unit):F1} hasDest={member.HasActiveDestination} " +
			$"waypoints={member.WaypointCount} queued={member.HasQueuedCommands} " +
			$"phase={member.CurrentArrowPriorityPhase} rotating={member.IsRotatingToRouteFacing} " +
			$"routeApplied={member.IsRouteFacingEffectivelyApplied}");
		Assert.That(reached, Is.True, "route waypoint facing did not finish");
	}

	[UnityTest]
	public IEnumerator ArmedObservationNoTarget_YellowFinalWaypoint_Turns()
	{
		GameObject unit = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		DisableWeaponFire(unit);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands = unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		hands.SetObservationWanted(true);
		yield return WaitUntil(() => hands.EffectivePoseState == WeaponPoseState.Aiming,
			"armed aiming pose", 5f);

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 0f),
			UnitClickToMove.MoveTier.Walk,
			90f,
			RtsUnitMember.FacingArrowMode.TurnOverDistance);

		bool reached = false;
		float elapsed = 0f;
		while (elapsed < 8f)
		{
			if (Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)) <= 3f)
			{
				reached = true;
				break;
			}

			yield return null;
			elapsed += Time.deltaTime;
		}

		Assert.That(reached, Is.True, "armed aiming unit did not turn to the yellow final waypoint arrow");
	}

	[UnityTest]
	public IEnumerator ArmedObservationNoTarget_YellowFinalWaypoint_WithWait()
	{
		GameObject unit = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		DisableWeaponFire(unit);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands = unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		hands.SetObservationWanted(true);
		yield return WaitUntil(() => hands.EffectivePoseState == WeaponPoseState.Aiming,
			"armed aiming pose with wait", 5f);

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 0f),
			UnitClickToMove.MoveTier.Walk,
			90f,
			RtsUnitMember.FacingArrowMode.TurnOverDistance,
			_waitGroup: 1);

		yield return WaitUntil(() => member.IsWaitingAtRouteGate, "yellow final wait gate", 15f);
		yield return WaitUntil(
			() => Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)) <= 3f,
			"yellow turn before final wait gate",
			8f);

	}

	[UnityTest]
	public IEnumerator ArmedObservationNoTarget_YellowFinalWaypoint_SetFacingAfterOrders()
	{
		GameObject unit = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		DisableWeaponFire(unit);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands = unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		hands.SetObservationWanted(true);
		yield return WaitUntil(() => hands.EffectivePoseState == WeaponPoseState.Aiming,
			"armed aiming pose with set facing", 5f);

		Vector3 destination = new Vector3(0f, 0f, 0f);
		member.EnqueueWaypoint(destination, UnitClickToMove.MoveTier.Walk, null);
		yield return WaitUntil(() => member.HasActiveDestination, "armed route activation", 3f);

		member.SetWaypointFacing(
			0,
			90f,
			destination,
			RtsUnitMember.FacingArrowMode.TurnOverDistance);

		bool setFacingReached = false;
		float setFacingElapsed = 0f;
		while (setFacingElapsed < 8f)
		{
			if (Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)) <= 3f)
			{
				setFacingReached = true;
				break;
			}

			yield return null;
			setFacingElapsed += Time.deltaTime;
		}

		Assert.That(setFacingReached, Is.True, "yellow turn after SetWaypointFacing did not finish");
	}

	[UnityTest]
	public IEnumerator ArmedObservationNoTarget_YellowFinalWaypoint_TwoLegsSetFacing()
	{
		GameObject unit = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		DisableWeaponFire(unit);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands = unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		hands.SetObservationWanted(true);
		yield return WaitUntil(() => hands.EffectivePoseState == WeaponPoseState.Aiming,
			"armed aiming pose two legs", 5f);

		member.EnqueueWaypoint(new Vector3(0f, 0f, -2f), UnitClickToMove.MoveTier.Walk, null);
		member.EnqueueWaypoint(new Vector3(0f, 0f, 0f), UnitClickToMove.MoveTier.Walk, null);
		yield return WaitUntil(() => member.HasActiveDestination, "armed two-leg activation", 3f);

		// Final waypoint is index 1; it is still a queued command while leg 0 is active.
		member.SetWaypointFacing(
			1,
			90f,
			new Vector3(0f, 0f, 0f),
			RtsUnitMember.FacingArrowMode.TurnOverDistance);

		bool reached = false;
		float elapsed = 0f;
		while (elapsed < 10f)
		{
			if (Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)) <= 3f)
			{
				reached = true;
				break;
			}

			yield return null;
			elapsed += Time.deltaTime;
		}

		Assert.That(reached, Is.True, "two-leg armed yellow final arrow did not finish");
	}

	[UnityTest]
	public IEnumerator ArmedObservationNoTarget_YellowFinalWaypoint_180()
	{
		GameObject unit = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		DisableWeaponFire(unit);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands = unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		hands.SetObservationWanted(true);
		yield return WaitUntil(() => hands.EffectivePoseState == WeaponPoseState.Aiming,
			"armed aiming pose 180", 5f);

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 0f),
			UnitClickToMove.MoveTier.Walk,
			180f,
			RtsUnitMember.FacingArrowMode.TurnOverDistance);

		bool reached = false;
		float elapsed = 0f;
		while (elapsed < 8f)
		{
			if (Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 180f)) <= 4f)
			{
				reached = true;
				break;
			}

			yield return null;
			elapsed += Time.deltaTime;
		}

		Assert.That(reached, Is.True, "armed yellow final 180 arrow did not finish");
	}

	[UnityTest]
	public IEnumerator ArmedObservationNoTarget_YellowFinalWaypoint_Selected()
	{
		GameObject unit = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		DisableWeaponFire(unit);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands = unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		RtsUnitSelectionManager manager = Object.FindAnyObjectByType<RtsUnitSelectionManager>();
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");
		Assert.That(manager, Is.Not.Null, "TestArena needs a selection manager");

		hands.SetObservationWanted(true);
		yield return WaitUntil(() => hands.EffectivePoseState == WeaponPoseState.Aiming,
			"armed aiming selected pose", 5f);
		manager.SetSelection(new List<RtsUnitMember> { member });
		yield return null;

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 0f),
			UnitClickToMove.MoveTier.Walk,
			90f,
			RtsUnitMember.FacingArrowMode.TurnOverDistance);

		bool reached = false;
		float elapsed = 0f;
		while (elapsed < 8f)
		{
			if (Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)) <= 3f)
			{
				reached = true;
				break;
			}

			yield return null;
			elapsed += Time.deltaTime;
		}

		if (reached)
		{
			yield return new WaitForSeconds(2f);
		}

		Assert.That(reached, Is.True, "selected armed yellow final arrow did not finish");
		Assert.That(
			Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)),
			Is.LessThan(4f),
			"yellow final facing did not hold after the turn");
	}

	[UnityTest]
	public IEnumerator ArmedHighReadyNoTarget_YellowFinalWaypoint_Turns()
	{
		GameObject unit = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		DisableWeaponFire(unit);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands = unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		hands.SetPoseModeWanted(WeaponPoseMode.HighReady, true);
		yield return WaitUntil(() => hands.EffectivePoseState == WeaponPoseState.HighReady,
			"armed high-ready pose", 5f);

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 0f),
			UnitClickToMove.MoveTier.Walk,
			90f,
			RtsUnitMember.FacingArrowMode.TurnOverDistance);

		bool reached = false;
		float elapsed = 0f;
		while (elapsed < 8f)
		{
			if (Mathf.Abs(Mathf.DeltaAngle(unit.transform.eulerAngles.y, 90f)) <= 4f)
			{
				reached = true;
				break;
			}

			yield return null;
			elapsed += Time.deltaTime;
		}

		if (reached)
			yield return new WaitForSeconds(1f);

		Assert.That(reached, Is.True, "high-ready armed yellow final arrow did not finish");
		Assert.That(
			Mathf.Abs(Mathf.DeltaAngle(unit.transform.eulerAngles.y, 90f)),
			Is.LessThan(4f),
			"high-ready body did not hold the yellow final waypoint heading");
	}

	[UnityTest]
	public IEnumerator RunTurnOnArrival_StillTurnsAfterStopping()
	{
		GameObject unit = SpawnSimple(
			new Vector3(0f, 0f, -6f),
			Quaternion.identity);
		yield return null;
		yield return null;

		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>();
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 0f),
			UnitClickToMove.MoveTier.Run,
			90f,
			RtsUnitMember.FacingArrowMode.TurnOnArrival);

		yield return WaitUntil(
			() => Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)) <= 3f,
			"run TurnOnArrival facing",
			12f);
	}

	[UnityTest]
	public IEnumerator QTurn_ContinuousApply_ReachesTarget()
	{
		GameObject unit = SpawnSimple(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>();
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		member.IssueInPlaceFacingOrder(135f);

		yield return WaitUntil(
			() => Mathf.Abs(Mathf.DeltaAngle(unit.transform.eulerAngles.y, 135f)) <= 1.01f,
			"Q-turn alignment",
			3f);

		float yawError = Mathf.Abs(Mathf.DeltaAngle(unit.transform.eulerAngles.y, 135f));
		Assert.That(yawError, Is.LessThan(1.01f), $"Q-turn residual yaw={yawError:F2}°");
	}

	[UnityTest]
	public IEnumerator InPlaceYellow_SelectedNonAimTarget_StillTurns()
	{
		GameObject shooter = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		yield return null;
		yield return null;

		RtsUnitMember member = shooter.GetComponentInChildren<RtsUnitMember>(true);
		TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
		UnitWeaponReadyHandsLayer hands =
			shooter.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");
		Assert.That(selector, Is.Not.Null, "armed unit has no TargetSelector");
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");

		hands.SetPoseModeWanted(WeaponPoseMode.HighReady, true);
		yield return WaitUntil(() => hands.WantsCombatTargetFacing(), "raised weapon", 5f);

		m_Target = new GameObject("FacingNonAimTarget");
		Vector3 targetPosition = new Vector3(10f, 0f, -6f);
		m_Target.transform.position = targetPosition;
		selector.SetSelectedTargetForDiagnostics(
			m_Target.transform,
			targetPosition + Vector3.up * 1.2f);
		selector.SuppressCurrentTargetForLineOfFire(20f);
		selector.enabled = false;

		Assert.That(selector.SelectedTarget, Is.Not.Null, "target selection was lost");
		Assert.That(selector.HasSelectedAimPoint, Is.False, "LoF hold kept an aim point");
		Assert.That(selector.GetEngageableSelectedTarget(), Is.Null, "target should not be engageable");
		Assert.That(hands.WantsCombatTargetFacing(), Is.True, "weapon is not raised");

		member.IssueInPlaceFacingOrder(90f);

		yield return WaitUntil(
			() => Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(shooter), 90f)) <= 2f,
			"in-place yellow turn with a selected non-aim target",
			3f);
	}

	[UnityTest]
	public IEnumerator QTurnYellow_SelectedNonAimTarget_UsesRequestedHeading()
	{
		GameObject shooter = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		yield return null;
		yield return null;

		RtsUnitMember member = shooter.GetComponentInChildren<RtsUnitMember>(true);
		TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
		UnitWeaponReadyHandsLayer hands =
			shooter.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");
		Assert.That(selector, Is.Not.Null, "armed unit has no TargetSelector");
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");

		hands.SetPoseModeWanted(WeaponPoseMode.HighReady, true);
		yield return WaitUntil(() => hands.WantsCombatTargetFacing(), "raised weapon", 5f);

		m_Target = new GameObject("FacingRouteNonAimTarget");
		Vector3 targetPosition = new Vector3(15f, 0f, -6f);
		m_Target.transform.position = targetPosition;
		selector.SetSelectedTargetForDiagnostics(
			m_Target.transform,
			targetPosition + Vector3.up * 1.2f);
		selector.SuppressCurrentTargetForLineOfFire(20f);
		selector.enabled = false;

		Assert.That(selector.SelectedTarget, Is.Not.Null, "target selection was lost");
		Assert.That(selector.HasSelectedAimPoint, Is.False, "LoF hold kept an aim point");
		Assert.That(selector.GetEngageableSelectedTarget(), Is.Null, "target should not be engageable");

		member.IssueYellowFacingCheckOrder(180f);

		yield return WaitUntil(
			() => Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(shooter), 180f)) <= 3f,
			"yellow turn to the requested heading instead of the old target",
			4f);
	}

	[UnityTest]
	public IEnumerator ReloadOnMove_RootFollowsMovementNotTarget()
	{
		GameObject shooter = SpawnArmed(
			new Vector3(0f, 0f, -10f),
			Quaternion.identity);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands =
			shooter.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
		UnitWeaponReloadController reload =
			shooter.GetComponentInChildren<UnitWeaponReloadController>(true);
		UnitNavLocomotionDriver driver =
			shooter.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(selector, Is.Not.Null, "armed unit has no TargetSelector");
		Assert.That(reload, Is.Not.Null, "armed unit has no reload controller");
		Assert.That(driver, Is.Not.Null, "armed unit has no locomotion driver");

		hands.SetObservationWanted(true);
		yield return WaitUntil(() => hands.WantsCombatTargetFacing(), "aiming pose", 5f);

		m_Target = new GameObject("FacingReloadTarget");
		Vector3 targetPosition = new Vector3(0f, 0f, 10f);
		m_Target.transform.position = targetPosition;
		selector.SetSelectedTargetForDiagnostics(
			m_Target.transform,
			targetPosition + Vector3.up * 1.2f);
		selector.enabled = false;

		Assert.That(
			driver.IssueNavOrder(
				new Vector3(12f, 0f, -10f),
				UnitNavLocomotionDriver.MoveTier.Walk),
			Is.True,
			"walk order was rejected");

		yield return WaitUntil(() => reload.TryStartReload(), "reload start", 4f);

		yield return new WaitForSeconds(1f);
		Assert.That(reload.IsReloadBusy, Is.True, "reload finished before the assertion");

		float yawError = Mathf.Abs(Mathf.DeltaAngle(shooter.transform.eulerAngles.y, 90f));
		Assert.That(
			yawError,
			Is.LessThan(15f),
			$"reload on the move did not follow movement (yaw={shooter.transform.eulerAngles.y:F1})");

		yield return WaitUntil(() => !reload.IsReloadBusy, "reload finish", 8f);
		yield return new WaitForSeconds(1.5f);

		Vector3 toTarget = targetPosition - shooter.transform.position;
		toTarget.y = 0f;
		float targetYaw = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;
		float targetYawError = Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(shooter), targetYaw));
		Assert.That(
			targetYawError,
			Is.LessThan(15f),
			$"combat facing did not resume after reload (barrelYaw={GetBarrelYaw(shooter):F1}, targetYaw={targetYaw:F1})");
	}

	[UnityTest]
	public IEnumerator StraightWalk_AfterAlignment_DoesNotApplyEveryFrame()
	{
		GameObject unit = SpawnSimple(
			new Vector3(-10f, 0f, -10f),
			Quaternion.Euler(0f, 90f, 0f));
		yield return null;
		yield return null;

		UnitNavLocomotionDriver driver = unit.GetComponentInChildren<UnitNavLocomotionDriver>();
		Assert.That(driver, Is.Not.Null, "unit has no locomotion driver");

		PerfDiagWork.Reset();
		Assert.That(
			driver.IssueNavOrder(
				new Vector3(10f, 0f, -10f),
				UnitNavLocomotionDriver.MoveTier.Walk),
			Is.True,
			"walk order was rejected");

		yield return new WaitForSeconds(1.5f);
		int appliesBefore = PerfDiagWork.NavFacingApplies;
		int writesBefore = PerfDiagWork.FacingRotationWrites;
		yield return new WaitForSeconds(5f);
		int applyDelta = PerfDiagWork.NavFacingApplies - appliesBefore;
		int writeDelta = PerfDiagWork.FacingRotationWrites - writesBefore;

		Assert.That(
			applyDelta,
			Is.EqualTo(0),
			$"facing kept applying after alignment: {applyDelta} applies in 5s");
		Assert.That(
			writeDelta,
			Is.EqualTo(0),
			$"facing kept writing root rotation after alignment: {writeDelta} writes in 5s");
	}

	[UnityTest]
	public IEnumerator IdleWithoutTarget_WritesNothing()
	{
		GameObject unit = SpawnSimple(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		yield return new WaitForSeconds(1f);
		int appliesBefore = PerfDiagWork.NavFacingApplies;
		int writesBefore = PerfDiagWork.FacingRotationWrites;
		yield return new WaitForSeconds(2f);
		int applyDelta = PerfDiagWork.NavFacingApplies - appliesBefore;
		int writeDelta = PerfDiagWork.FacingRotationWrites - writesBefore;

		Assert.That(applyDelta, Is.EqualTo(0), $"idle applied facing {applyDelta} times");
		Assert.That(writeDelta, Is.EqualTo(0), $"idle wrote root rotation {writeDelta} times");
	}

	[UnityTest]
	public IEnumerator HighReadyWalk_OutsideCone_TurnsToTarget_ThenReturnsToMovement()
	{
		GameObject shooter = SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands =
			shooter.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
		UnitNavLocomotionDriver driver =
			shooter.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(selector, Is.Not.Null, "armed unit has no TargetSelector");
		Assert.That(driver, Is.Not.Null, "armed unit has no locomotion driver");

		hands.SetPoseModeWanted(WeaponPoseMode.HighReady, true);
		yield return WaitUntil(() => hands.WantsCombatTargetFacing(), "high-ready pose", 5f);

		m_Target = new GameObject("FacingHighReadyTarget");
		Vector3 outside = new Vector3(10f, 0f, 0f);
		m_Target.transform.position = outside;
		selector.SetSelectedTargetForDiagnostics(
			m_Target.transform,
			outside + Vector3.up * 1.2f);
		selector.enabled = false;

		Assert.That(
			driver.IssueNavOrder(new Vector3(0f, 0f, 10f), UnitNavLocomotionDriver.MoveTier.Walk),
			Is.True,
			"walk order was rejected");

		yield return WaitUntil(
			() => Vector3.Angle(shooter.transform.forward, Vector3.right) <= 15f,
			"HighReady outside-cone target facing",
			4f);

		MakeTargetNonEngageable(m_Target);
		Vector3 inside = Quaternion.Euler(0f, 20f, 0f) * new Vector3(0f, 0f, 10f);
		m_Target.transform.position = inside;
		selector.SetSelectedTargetForDiagnostics(
			m_Target.transform,
			inside + Vector3.up * 1.2f);

		yield return WaitUntil(
			() => Vector3.Angle(shooter.transform.forward, Vector3.forward) <= 12f,
			"HighReady return to movement facing",
			4f);
	}

	[UnityTest]
	public IEnumerator HipFireWalk_KeepsBarrelOnTargetWithoutSpineDuplication()
	{
		GameObject shooter = SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands =
			shooter.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
		UnitNavLocomotionDriver driver =
			shooter.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		UnitSpineHorizontalAim spine =
			shooter.GetComponentInChildren<UnitSpineHorizontalAim>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(selector, Is.Not.Null, "armed unit has no TargetSelector");
		Assert.That(driver, Is.Not.Null, "armed unit has no locomotion driver");
		Assert.That(spine, Is.Not.Null, "armed unit has no spine aim");

		hands.SetPoseModeWanted(WeaponPoseMode.HipFire, true);
		yield return WaitUntil(() => hands.WantsCombatTargetFacing(), "hip-fire pose", 5f);

		m_Target = new GameObject("FacingHipFireTarget");
		Vector3 targetPosition = new Vector3(0f, 0f, 10f);
		m_Target.transform.position = targetPosition;
		selector.SetSelectedTargetForDiagnostics(
			m_Target.transform,
			targetPosition + Vector3.up * 1.2f);
		selector.enabled = false;

		Assert.That(
			driver.IssueNavOrder(new Vector3(10f, 0f, 0f), UnitNavLocomotionDriver.MoveTier.Walk),
			Is.True,
			"walk order was rejected");

		yield return new WaitForSeconds(2f);

		Vector3 toTarget = targetPosition - shooter.transform.position;
		toTarget.y = 0f;
		float targetYaw = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;
		float barrelYawToTarget = Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(shooter), targetYaw));
		Assert.That(
			barrelYawToTarget,
			Is.LessThan(10f),
			$"barrel did not track target while strafing (error={barrelYawToTarget:F1})");
		Assert.That(
			shooter.transform.position.x,
			Is.GreaterThan(1f),
			"strafe movement stopped while barrel-facing");
		Assert.That(
			Mathf.Abs(spine.CurrentAbsorbedYawDegrees),
			Is.LessThan(15f),
			$"spine duplicated the root barrel yaw (absorbed={spine.CurrentAbsorbedYawDegrees:F1}°)");
	}

	[UnityTest]
	public IEnumerator HighReadyWalk_HoldsAimUpperBodyLayer_NoPitch()
	{
		GameObject shooter = SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands =
			shooter.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
		UnitNavLocomotionDriver driver =
			shooter.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		UnitWeaponAiming aiming = shooter.GetComponentInChildren<UnitWeaponAiming>(true);
		UnitEquippedWeaponPose equippedPose =
			shooter.GetComponentInChildren<UnitEquippedWeaponPose>(true);
		UnitSpineHorizontalAim spine =
			shooter.GetComponentInChildren<UnitSpineHorizontalAim>(true);
		Animator animator = shooter.GetComponentInChildren<Animator>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(selector, Is.Not.Null, "armed unit has no TargetSelector");
		Assert.That(driver, Is.Not.Null, "armed unit has no locomotion driver");
		Assert.That(aiming, Is.Not.Null, "armed unit has no weapon aiming");
		Assert.That(equippedPose, Is.Not.Null, "armed unit has no equipped pose");
		Assert.That(animator, Is.Not.Null, "armed unit has no animator");

		ForceNearPresentation(shooter);
		UnitWeaponAimProgressController aimProgress =
			shooter.GetComponentInChildren<UnitWeaponAimProgressController>(true);
		if (aimProgress != null)
			aimProgress.enabled = false;
		hands.SetPoseModeWanted(WeaponPoseMode.HighReady, true);
		yield return WaitUntil(
			() => hands.EffectivePoseState == WeaponPoseState.HighReady &&
			      equippedPose.TargetPose == WeaponPoseState.HighReady,
			"high ready pose", 5f);

		m_Target = new GameObject("FacingHighReadyAimTarget");
		Vector3 targetPosition = new Vector3(0f, 0f, 10f);
		m_Target.transform.position = targetPosition;
		selector.SetSelectedTargetForDiagnostics(
			m_Target.transform,
			targetPosition + Vector3.up * 1.2f);
		MakeTargetNonEngageable(m_Target);
		selector.enabled = false;

		Assert.That(
			driver.IssueNavOrder(new Vector3(10f, 0f, 0f), UnitNavLocomotionDriver.MoveTier.Walk),
			Is.True,
			"walk order was rejected");
		yield return WaitUntil(
			() => shooter.transform.position.x > 1f && animator.GetFloat("NavSpeed") >= 0.1f,
			"high ready walk", 6f);
		yield return new WaitForSeconds(1f);

		int aimLayer = animator.GetLayerIndex("Aim_Point_U90-D90");
		Assert.That(aimLayer, Is.GreaterThanOrEqualTo(0), "aim point layer not found");
		float aimWeight = animator.GetLayerWeight(aimLayer);
		float aimPitch = animator.GetFloat("AimPitch");
		Debug.Log(
			$"[HighReadyWalkAimLayer] aimW={aimWeight:F2} aimPitch={aimPitch:F3} " +
			$"torsoW={aiming.AimTorsoLayerWeight:F2} torsoPitch={aiming.AimTorsoPitch01:F2} " +
			$"spinePitch={(spine != null && spine.CombatAimPitchActive)} " +
			$"nav={animator.GetFloat("NavSpeed"):F2}");

		Assert.That(aimWeight, Is.GreaterThan(0.9f), "HighReady walk must hold the aim upper-body layer");
		Assert.That(Mathf.Abs(aimPitch), Is.LessThan(0.02f), "HighReady walk must not drive AimPitch");
		Assert.That(aiming.AimTorsoLayerWeight, Is.LessThan(0.01f), "HighReady walk must not drive the torso pitch layer");
		Assert.That(spine == null || !spine.CombatAimPitchActive, "HighReady walk must not drive spine aim pitch");
		Assert.That(hands.IsWeaponReadyToFire(), Is.False, "HighReady walk must stay unable to fire");
	}

	[UnityTest]
	public IEnumerator LowReadyWalk_NoTarget_HoldsAimUpperBodyLayer()
	{
		GameObject shooter = SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands =
			shooter.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
		UnitNavLocomotionDriver driver =
			shooter.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		UnitWeaponAiming aiming = shooter.GetComponentInChildren<UnitWeaponAiming>(true);
		UnitEquippedWeaponPose equippedPose =
			shooter.GetComponentInChildren<UnitEquippedWeaponPose>(true);
		UnitSpineHorizontalAim spine =
			shooter.GetComponentInChildren<UnitSpineHorizontalAim>(true);
		Animator animator = shooter.GetComponentInChildren<Animator>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(selector, Is.Not.Null, "armed unit has no TargetSelector");
		Assert.That(driver, Is.Not.Null, "armed unit has no locomotion driver");
		Assert.That(aiming, Is.Not.Null, "armed unit has no weapon aiming");
		Assert.That(equippedPose, Is.Not.Null, "armed unit has no equipped pose");
		Assert.That(animator, Is.Not.Null, "armed unit has no animator");

		ForceNearPresentation(shooter);
		selector.SetSelectedTargetForDiagnostics(null, Vector3.zero);
		selector.enabled = false;

		hands.SetPoseModeWanted(WeaponPoseMode.LowReady, true);
		yield return WaitUntil(
			() => hands.EffectivePoseState == WeaponPoseState.LowReady &&
			      equippedPose.TargetPose == WeaponPoseState.LowReady,
			"low ready pose", 5f);

		Assert.That(
			driver.IssueNavOrder(new Vector3(10f, 0f, 0f), UnitNavLocomotionDriver.MoveTier.Walk),
			Is.True,
			"walk order was rejected");
		yield return WaitUntil(
			() => shooter.transform.position.x > 1f && animator.GetFloat("NavSpeed") >= 0.1f,
			"low ready walk", 6f);
		yield return new WaitForSeconds(1f);

		int aimLayer = animator.GetLayerIndex("Aim_Point_U90-D90");
		Assert.That(aimLayer, Is.GreaterThanOrEqualTo(0), "aim point layer not found");
		float aimWeight = animator.GetLayerWeight(aimLayer);
		float aimPitch = animator.GetFloat("AimPitch");
		Debug.Log(
			$"[LowReadyWalkAimLayer] aimW={aimWeight:F2} aimPitch={aimPitch:F3} " +
			$"torsoW={aiming.AimTorsoLayerWeight:F2} torsoPitch={aiming.AimTorsoPitch01:F2} " +
			$"spinePitch={(spine != null && spine.CombatAimPitchActive)} " +
			$"nav={animator.GetFloat("NavSpeed"):F2}");

		Assert.That(aimWeight, Is.GreaterThan(0.9f), "LowReady walk must hold the aim upper-body layer without a target");
		Assert.That(Mathf.Abs(aimPitch), Is.LessThan(0.02f), "LowReady walk must not drive AimPitch");
		Assert.That(aiming.AimTorsoLayerWeight, Is.LessThan(0.01f), "LowReady walk must not drive the torso pitch layer");
		Assert.That(spine == null || !spine.CombatAimPitchActive, "LowReady walk must not drive spine aim pitch");
		Assert.That(hands.IsWeaponReadyToFire(), Is.False, "LowReady walk must stay unable to fire");
	}

	[UnityTest]
	public IEnumerator HipFireWalk_UsesAimingPitch_OnElevatedTarget()
	{
		GameObject shooter = SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands =
			shooter.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
		UnitNavLocomotionDriver driver =
			shooter.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		UnitWeaponAiming aiming = shooter.GetComponentInChildren<UnitWeaponAiming>(true);
		UnitEquippedWeaponPose equippedPose =
			shooter.GetComponentInChildren<UnitEquippedWeaponPose>(true);
		UnitSpineHorizontalAim spine =
			shooter.GetComponentInChildren<UnitSpineHorizontalAim>(true);
		Animator animator = shooter.GetComponentInChildren<Animator>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(selector, Is.Not.Null, "armed unit has no TargetSelector");
		Assert.That(driver, Is.Not.Null, "armed unit has no locomotion driver");
		Assert.That(aiming, Is.Not.Null, "armed unit has no weapon aiming");
		Assert.That(equippedPose, Is.Not.Null, "armed unit has no equipped pose");
		Assert.That(animator, Is.Not.Null, "armed unit has no animator");

		hands.SetPoseModeWanted(WeaponPoseMode.HipFire, true);
		yield return WaitUntil(
			() => hands.EffectivePoseState == WeaponPoseState.HipFire &&
			      equippedPose.TargetPose == WeaponPoseState.HipFire,
			"hip fire pose", 5f);

		ForceNearPresentation(shooter);

		m_Target = new GameObject("FacingHipFireElevatedAimTarget");
		Vector3 targetPosition = new Vector3(0f, 0f, 10f);
		m_Target.transform.position = targetPosition;
		selector.SetSelectedTargetForDiagnostics(
			m_Target.transform,
			targetPosition + Vector3.up * 25f);
		selector.enabled = false;

		Assert.That(
			driver.IssueNavOrder(new Vector3(10f, 0f, 0f), UnitNavLocomotionDriver.MoveTier.Walk),
			Is.True,
			"walk order was rejected");
		yield return WaitUntil(
			() => shooter.transform.position.x > 1f && animator.GetFloat("NavSpeed") >= 0.1f,
			"hip fire walk", 6f);
		yield return new WaitForSeconds(1.5f);

		int aimLayer = animator.GetLayerIndex("Aim_Point_U90-D90");
		Assert.That(aimLayer, Is.GreaterThanOrEqualTo(0), "aim point layer not found");
		float aimWeight = animator.GetLayerWeight(aimLayer);
		float aimPitch = animator.GetFloat("AimPitch");
		float torsoPitch = animator.GetFloat("AimTorsoPitch");
		Debug.Log(
			$"[HipFireWalkAimLayer] aimW={aimWeight:F2} aimPitch={aimPitch:F3} " +
			$"torsoW={aiming.AimTorsoLayerWeight:F2} torsoPitch={torsoPitch:F2}/{aiming.AimTorsoPitch01:F2} " +
			$"spinePitch={(spine != null && spine.CombatAimPitchActive)} " +
			$"spineTarget={aiming.SpineAimTargetDegrees:F1} " +
			$"nav={animator.GetFloat("NavSpeed"):F2}");

		Assert.That(aimWeight, Is.GreaterThan(0.9f), "HipFire walk must hold the aim upper-body layer");
		Assert.That(aiming.AimTorsoLayerWeight, Is.LessThan(0.01f),
			"HipFire walk must not drive AimPitchTorso animation; vertical aim is procedural spine");
		Assert.That(Mathf.Abs(aiming.AimTorsoPitch01), Is.LessThan(0.05f),
			"HipFire walk U90/D90 torso tree must stay neutral");
		Assert.That(Mathf.Abs(torsoPitch), Is.LessThan(0.05f), "HipFire walk AimTorsoPitch did not stay neutral");
		Assert.That(spine != null && spine.CombatAimPitchActive, "HipFire walk must drive spine aim pitch");
		Assert.That(aiming.SpineAimTargetDegrees, Is.GreaterThan(0f), "HipFire walk spine pitch target is not positive");
		Assert.That(Mathf.Abs(aimPitch), Is.LessThan(0.02f), "HipFire walk split torso must keep AimPitch neutral");
	}

	[UnityTest]
	public IEnumerator ObservationWalk_NoTarget_KeepsBarrelForward()
	{
		GameObject shooter = SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands =
			shooter.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
		UnitNavLocomotionDriver driver =
			shooter.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		UnitWeaponAiming aiming = shooter.GetComponentInChildren<UnitWeaponAiming>(true);
		Animator animator = shooter.GetComponentInChildren<Animator>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(selector, Is.Not.Null, "armed unit has no TargetSelector");
		Assert.That(driver, Is.Not.Null, "armed unit has no locomotion driver");
		Assert.That(aiming, Is.Not.Null, "armed unit has no weapon aiming");
		Assert.That(animator, Is.Not.Null, "armed unit has no animator");

		selector.SetSelectedTargetForDiagnostics(null, Vector3.zero);
		selector.enabled = false;

		ForceNearPresentation(shooter);
		hands.SetObservationWanted(true);
		yield return WaitUntil(
			() => hands.EffectivePoseState == WeaponPoseState.Aiming,
			"aiming pose",
			5f);

		yield return new WaitForSeconds(2f);
		float idleBarrelOffset = Mathf.DeltaAngle(
			shooter.transform.eulerAngles.y,
			GetBarrelYaw(shooter));

		UnitEquipment idleEquipment = shooter.GetComponentInChildren<UnitEquipment>(true);
		EquippedWeapon idleWeapon = idleEquipment != null ? idleEquipment.EquippedWeapon : null;
		Transform idleBarrel = idleWeapon != null
			? (idleWeapon.BarrelTransform != null ? idleWeapon.BarrelTransform : idleWeapon.FireOriginTransform)
			: null;
		Assert.That(
			Mathf.Abs(idleBarrelOffset),
			Is.LessThan(2f),
			$"barrel is already sideways while standing in Aiming (offset={idleBarrelOffset:F1}°)");

		Assert.That(
			driver.IssueNavOrder(new Vector3(10f, 0f, 0f), UnitNavLocomotionDriver.MoveTier.Walk),
			Is.True,
			"walk order was rejected");

		yield return WaitUntil(
			() => shooter.transform.position.x > 1.5f &&
			      animator.GetFloat("NavSpeed") >= 0.1f,
			"aiming walk",
			6f);
		yield return new WaitForSeconds(0.75f);

		float bodyYaw = shooter.transform.eulerAngles.y;
		float barrelOffset = Mathf.DeltaAngle(bodyYaw, GetBarrelYaw(shooter));
		int aimLayer = animator.GetLayerIndex("Aim_Point_U90-D90");
		Assert.That(aimLayer, Is.GreaterThanOrEqualTo(0), "aim point layer not found");
		yield return WaitUntil(
			() => animator.GetLayerWeight(aimLayer) >= 0.9f,
			"aim body layer settle during aiming walk",
			5f);
		float aimLayerWeight = animator.GetLayerWeight(aimLayer);

		Debug.Log(
			$"[AimWalkNoTarget] offset={barrelOffset:F1} idleOffset={idleBarrelOffset:F1} " +
			$"aimW={aimLayerWeight:F2} nav={animator.GetFloat("NavSpeed"):F2} " +
			$"pose={hands.EffectivePoseState} target={(selector.SelectedTarget != null ? 1 : 0)} " +
			$"aimPitch={animator.GetFloat("AimPitch"):F2}");

		Assert.That(
			Mathf.Abs(barrelOffset),
			Is.LessThan(3f),
			$"barrel drifted sideways while aiming walk without a target (offset={barrelOffset:F1}°)");
		Assert.That(
			aimLayerWeight,
			Is.GreaterThan(0.9f),
			$"aim body layer did not hold during aiming walk (weight={aimLayerWeight:F2} " +
			$"pose={hands.EffectivePoseState} phase={hands.CurrentEngagementPhase} " +
			$"obs={hands.IsObservationActive} wanted={hands.WantedMode})");
		Assert.That(
			shooter.transform.position.x,
			Is.GreaterThan(1.5f),
			"aiming walk movement stopped");
	}

	[UnityTest]
	public IEnumerator ObservationWalk_NoTarget_FootstepsStayOnForwardClip()
	{
		GameObject shooter = SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands =
			shooter.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
		UnitNavLocomotionDriver driver =
			shooter.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		UnitFootsteps footsteps = shooter.GetComponentInChildren<UnitFootsteps>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(selector, Is.Not.Null, "armed unit has no TargetSelector");
		Assert.That(driver, Is.Not.Null, "armed unit has no locomotion driver");
		Assert.That(footsteps, Is.Not.Null, "armed unit has no footsteps");

		selector.SetSelectedTargetForDiagnostics(null, Vector3.zero);
		selector.enabled = false;
		hands.SetObservationWanted(true);
		yield return WaitUntil(
			() => hands.EffectivePoseState == WeaponPoseState.Aiming,
			"aiming pose",
			5f);

		Assert.That(
			driver.IssueNavOrder(new Vector3(10f, 0f, 0f), UnitNavLocomotionDriver.MoveTier.Walk),
			Is.True,
			"walk order was rejected");
		yield return WaitUntil(
			() => shooter.transform.position.x > 1.5f,
			"aiming walk",
			6f);

		footsteps.ResetFootstepDiagnostics();
		yield return new WaitForSeconds(1.5f);

		int accepted = footsteps.DiagnosticAcceptedFootstepCount;
		int suppressed = footsteps.DiagnosticSuppressedWeightCount;
		string lastClip = footsteps.DiagnosticLastAcceptedFootstepClip;
		Debug.Log(
			$"[AimWalkFootsteps] accepted={accepted} suppressedWeight={suppressed} " +
			$"lastClip={lastClip ?? "null"}");

		Assert.That(accepted, Is.GreaterThan(0), "no footsteps were accepted while walking");
		Assert.That(
			accepted,
			Is.LessThanOrEqualTo(3),
			$"too many footsteps in 1.5s - blend-tree duplicates (accepted={accepted})");
		Assert.That(
			lastClip,
			Does.Contain("Walk_Aim_F"),
			$"last accepted footstep came from a non-forward blend clip: {lastClip ?? "null"}");
	}

	[UnityTest]
	public IEnumerator SleepRestore_KeepsAgentRotationDisabled()
	{
		GameObject unit = SpawnSimple(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		NavMeshAgent agent = unit.GetComponentInChildren<NavMeshAgent>();
		UnitStabilizedUnconsciousPoseController sleepPose =
			unit.GetComponentInChildren<UnitStabilizedUnconsciousPoseController>(true);
		Assert.That(agent, Is.Not.Null, "unit has no NavMeshAgent");
		Assert.That(sleepPose, Is.Not.Null, "unit has no sleep-pose controller");

		System.Type type = typeof(UnitStabilizedUnconsciousPoseController);
		FieldInfo disabledForSleep = type.GetField(
			"m_DisabledNavAgentForSleep",
			BindingFlags.NonPublic | BindingFlags.Instance);
		MethodInfo restore = type.GetMethod(
			"RestoreNavigationAfterSleepPose",
			BindingFlags.NonPublic | BindingFlags.Instance);
		Assert.That(disabledForSleep, Is.Not.Null, "sleep gate field not found");
		Assert.That(restore, Is.Not.Null, "sleep restore method not found");

		disabledForSleep.SetValue(sleepPose, true);
		restore.Invoke(sleepPose, null);
		yield return null;

		Assert.That(
			agent.updateRotation,
			Is.False,
			"sleep restore returned rotation ownership to the NavMeshAgent");
	}

	[UnityTest]
	[Category("Perf")]
	public IEnumerator SixStrafingShooters_FacingBudget()
	{
		bool samplerBefore = PerformanceIsolation.CpuSampler;
		PerformanceIsolation.CpuSampler = true;
		try
		{
			const int count = 6;
			const float radius = 6f;
			GameObject[] shooters = new GameObject[count];
			UnitNavLocomotionDriver[] drivers = new UnitNavLocomotionDriver[count];

			m_Target = new GameObject("FacingPerfTarget");
			m_Target.transform.position = Vector3.zero;

			for (int i = 0; i < count; i++)
			{
				float angle = i * Mathf.PI * 2f / count;
				Vector3 position = new Vector3(
					Mathf.Sin(angle) * radius,
					0f,
					Mathf.Cos(angle) * radius);
				GameObject shooter = SpawnArmed(
					position,
					Quaternion.LookRotation(-position, Vector3.up));
				shooters[i] = shooter;

				UnitWeaponReadyHandsLayer hands =
					shooter.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
				TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
				drivers[i] = shooter.GetComponentInChildren<UnitNavLocomotionDriver>(true);
				Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
				Assert.That(selector, Is.Not.Null, "armed unit has no TargetSelector");
				Assert.That(drivers[i], Is.Not.Null, "armed unit has no locomotion driver");

				hands.SetObservationWanted(true);
				selector.SetSelectedTargetForDiagnostics(
					m_Target.transform,
					new Vector3(0f, 1.2f, 0f));
				selector.enabled = false;
			}

			yield return new WaitForSeconds(1f);

			for (int i = 0; i < count; i++)
			{
				Vector3 radial = shooters[i].transform.position;
				radial.y = 0f;
				Vector3 tangent = Vector3.Cross(Vector3.up, radial.normalized);
				Vector3 destination = shooters[i].transform.position + tangent * 4f;
				Assert.That(
					drivers[i].IssueNavOrder(destination, UnitNavLocomotionDriver.MoveTier.Walk),
					Is.True,
					"perf shooter walk order was rejected");
			}

			yield return new WaitForSeconds(3f);

			PerfDiagWork.Reset();
			PerfDiagCpu.Reset();
			int frameStart = Time.frameCount;
			yield return new WaitForSeconds(3f);
			int frames = Mathf.Max(1, Time.frameCount - frameStart);

			double facingMs = PerfDiagCpu.GetMs(PerfDiagBucket.NavFacingTotal);
			double facingMsPerFrame = facingMs / frames;
			double arbitrationsPerFrame = PerfDiagWork.FacingArbitrations / (double)frames;

			Debug.Log(
				$"[FacingPerf] frames={frames} facingMsPerFrame={facingMsPerFrame:F4} " +
				$"arbitrationsPerFrame={arbitrationsPerFrame:F2} " +
				$"writes={PerfDiagWork.FacingRotationWrites} " +
				$"applyCalls={PerfDiagWork.FacingApplyCalls} " +
				$"writeSkips={PerfDiagWork.FacingWriteSkips} " +
				$"deadzone={PerfDiagWork.FacingSkippedDeadzone}");

			Assert.That(
				facingMsPerFrame,
				Is.LessThan(2.0),
				$"facing total CPU exceeded budget: {facingMsPerFrame:F4} ms/frame");
			Assert.That(
				arbitrationsPerFrame,
				Is.LessThan(count + 1.5),
				$"facing arbitration ran more than once per unit per frame: {arbitrationsPerFrame:F2}");
			Assert.That(
				PerfDiagWork.FacingRotationWrites,
				Is.GreaterThan(0),
				"expected active root facing while strafing");
		}
		finally
		{
			PerformanceIsolation.CpuSampler = samplerBefore;
		}
	}

	[UnityTest]
	[Category("Perf")]
	public IEnumerator FacingCost_CurrentVsDisabled()
	{
		bool cpuBefore = PerformanceIsolation.CpuSampler;
		bool allocBefore = PerformanceIsolation.AllocSampler;
		bool disableFacingBefore = PerformanceIsolation.DisableNavFacing;
		const int count = 6;
		const int measureFrames = 180;
		const float radius = 6f;

		try
		{
			PerformanceIsolation.CpuSampler = false;
			PerformanceIsolation.AllocSampler = false;
			PerformanceIsolation.DisableNavFacing = false;
			PerfDiagAlloc.SetEventCountersEnabled(false);

			GameObject[] shooters = new GameObject[count];
			UnitNavLocomotionDriver[] drivers = new UnitNavLocomotionDriver[count];

			m_Target = new GameObject("FacingCostTarget");
			m_Target.transform.position = Vector3.zero;

			for (int i = 0; i < count; i++)
			{
				float angle = i * Mathf.PI * 2f / count;
				Vector3 position = new Vector3(
					Mathf.Sin(angle) * radius,
					0f,
					Mathf.Cos(angle) * radius);
				GameObject shooter = SpawnArmed(
					position,
					Quaternion.LookRotation(-position, Vector3.up));
				shooters[i] = shooter;

				UnitWeaponReadyHandsLayer hands =
					shooter.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
				TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
				drivers[i] = shooter.GetComponentInChildren<UnitNavLocomotionDriver>(true);
				Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
				Assert.That(selector, Is.Not.Null, "armed unit has no TargetSelector");
				Assert.That(drivers[i], Is.Not.Null, "armed unit has no locomotion driver");

				hands.SetObservationWanted(true);
				selector.SetSelectedTargetForDiagnostics(
					m_Target.transform,
					new Vector3(0f, 1.2f, 0f));
				selector.enabled = false;
			}

			yield return new WaitForSeconds(1f);
			IssueFacingCostOrders(shooters, drivers, 12f);
			yield return new WaitForSeconds(2f);

			// CPU-only pass: no alloc sampler, no recorder side effects.
			PerformanceIsolation.CpuSampler = true;
			PerformanceIsolation.AllocSampler = false;
			PerformanceIsolation.DisableNavFacing = false;
			IssueFacingCostOrders(shooters, drivers, 12f);
			PerfDiagWork.Reset();
			PerfDiagCpu.Reset();
			int frameStartA = Time.frameCount;
			while (Time.frameCount - frameStartA < measureFrames)
				yield return null;
			int framesA = Mathf.Max(1, Time.frameCount - frameStartA);
			double msA = PerfDiagCpu.GetMs(PerfDiagBucket.NavFacingTotal);
			int arbitrationsA = PerfDiagWork.FacingArbitrations;
			int writesA = PerfDiagWork.FacingRotationWrites;
			int contextsA = PerfDiagWork.FacingContextBuilds;
			int aimReadsA = PerfDiagWork.FacingTargetAimReads;
			int snapshotsA = PerfDiagWork.NavAgentSnapshots;
			int componentSearchesA = PerfDiagWork.FacingComponentSearches;

			PerformanceIsolation.DisableNavFacing = true;
			PerfDiagWork.Reset();
			PerfDiagCpu.Reset();
			int frameStartB = Time.frameCount;
			while (Time.frameCount - frameStartB < measureFrames)
				yield return null;
			int framesB = Mathf.Max(1, Time.frameCount - frameStartB);
			double msB = PerfDiagCpu.GetMs(PerfDiagBucket.NavFacingTotal);
			int arbitrationsB = PerfDiagWork.FacingArbitrations;
			int writesB = PerfDiagWork.FacingRotationWrites;

			// Allocation pass: real GC.Alloc frame totals via ProfilerRecorder.
			PerformanceIsolation.CpuSampler = false;
			PerformanceIsolation.AllocSampler = true;
			PerformanceIsolation.DisableNavFacing = false;
			IssueFacingCostOrders(shooters, drivers, 12f);

			long allocEnabledBytes = 0;
			long allocDisabledBytes = 0;
			bool allocMeasured = false;
			int allocFrames = 0;
			PerfDiagWork.Reset();
			PerfDiagAlloc.Reset();
			int componentSearchesAllocA = 0;

			bool profilerWasEnabled = UnityEngine.Profiling.Profiler.enabled;
			Unity.Profiling.ProfilerRecorder allocRecorder = default;
			try
			{
				UnityEngine.Profiling.Profiler.enabled = true;
				allocRecorder = Unity.Profiling.ProfilerRecorder.StartNew(
					Unity.Profiling.ProfilerCategory.Memory,
					"GC.Alloc",
					1,
					Unity.Profiling.ProfilerRecorderOptions.SumAllSamplesInFrame |
					Unity.Profiling.ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
				allocMeasured = allocRecorder.Valid;
				if (allocMeasured)
				{
					yield return null;
					int frameStartAllocA = Time.frameCount;
					while (Time.frameCount - frameStartAllocA < measureFrames)
					{
						yield return null;
						allocEnabledBytes += allocRecorder.LastValue;
					}
					allocFrames = Mathf.Max(1, Time.frameCount - frameStartAllocA);
					componentSearchesAllocA = PerfDiagWork.FacingComponentSearches;

					PerformanceIsolation.DisableNavFacing = true;
					PerfDiagWork.Reset();
					PerfDiagAlloc.Reset();
					yield return null;
					int frameStartAllocB = Time.frameCount;
					while (Time.frameCount - frameStartAllocB < measureFrames)
					{
						yield return null;
						allocDisabledBytes += allocRecorder.LastValue;
					}
				}
				else
				{
					Debug.Log("[FacingAB] allocStatus=NotMeasured (GC.Alloc recorder unavailable)");
				}
			}
			finally
			{
				allocRecorder.Dispose();
				UnityEngine.Profiling.Profiler.enabled = profilerWasEnabled;
			}

			long heapGrowthA = PerfDiagAlloc.GetBytes(PerfDiagBucket.NavFacingTotal);

			Debug.Log(
				$"[FacingAB] cpuA_frames={framesA} cpuA_msPerFrame={msA / framesA:F4} " +
				$"cpuA_arb={arbitrationsA} cpuA_writes={writesA} " +
				$"cpuA_contexts={contextsA} cpuA_aimReads={aimReadsA} cpuA_snapshots={snapshotsA} " +
				$"cpuA_componentSearches={componentSearchesA}; " +
				$"cpuB_frames={framesB} cpuB_msPerFrame={msB / framesB:F4} " +
				$"cpuB_arb={arbitrationsB} cpuB_writes={writesB}; " +
				$"allocStatus={(allocMeasured ? "Measured" : "NotMeasured")} " +
				$"allocEnabledBytes={allocEnabledBytes} allocDisabledBytes={allocDisabledBytes} " +
				$"allocFrames={allocFrames} allocFacingDelta={allocEnabledBytes - allocDisabledBytes} " +
				$"allocComponentSearches={componentSearchesAllocA} " +
				$"heapNetGrowthA={heapGrowthA}");

			Assert.That(componentSearchesA, Is.EqualTo(0), "facing searched components in the CPU pass");
			Assert.That(componentSearchesAllocA, Is.EqualTo(0), "facing searched components in the alloc pass");
			Assert.That(arbitrationsB, Is.EqualTo(0), "facing arbitration ran while DisableNavFacing=true");
			Assert.That(writesB, Is.EqualTo(0), "facing wrote rotation while DisableNavFacing=true");
			Assert.That(arbitrationsA, Is.GreaterThan(0), "expected active facing in the enabled pass");
			Assert.That(
				contextsA,
				Is.EqualTo(framesA * count),
				$"facing context count mismatch: {contextsA} != {framesA * count}");
			Assert.That(
				aimReadsA,
				Is.EqualTo(framesA * count),
				$"target aim read count mismatch: {aimReadsA} != {framesA * count}");
			Assert.That(
				snapshotsA,
				Is.EqualTo(framesA * count),
				$"NavMesh snapshot count mismatch: {snapshotsA} != {framesA * count}");
			Assert.That(
				msA / framesA,
				Is.LessThan(0.5),
				$"facing CPU exceeded regression budget: {msA / framesA:F4} ms/frame");
			if (allocMeasured && allocFrames > 0)
			{
				long facingDelta = allocEnabledBytes - allocDisabledBytes;
				Assert.That(
					facingDelta,
					Is.LessThanOrEqualTo(allocFrames * 64L),
					$"facing GC.Alloc delta exceeded budget: {facingDelta} over {allocFrames} frames");
			}
		}
		finally
		{
			PerfDiagAlloc.SetEventCountersEnabled(false);
			PerformanceIsolation.DisableNavFacing = disableFacingBefore;
			PerformanceIsolation.AllocSampler = allocBefore;
			PerformanceIsolation.CpuSampler = cpuBefore;
		}
	}

	private static void IssueFacingCostOrders(
		GameObject[] _shooters,
		UnitNavLocomotionDriver[] _drivers,
		float _tangentLength)
	{
		for (int i = 0; i < _shooters.Length; i++)
		{
			Vector3 radial = _shooters[i].transform.position;
			radial.y = 0f;
			Vector3 tangent = Vector3.Cross(Vector3.up, radial.normalized);
			Assert.That(
				_drivers[i].IssueNavOrder(
					_shooters[i].transform.position + tangent * _tangentLength,
					UnitNavLocomotionDriver.MoveTier.Walk),
				Is.True,
				"facing-cost walk order was rejected");
		}
	}

	[UnityTest]
	[Category("Perf")]
	public IEnumerator FacingScaling_CpuPerUnit()
	{
		bool cpuBefore = PerformanceIsolation.CpuSampler;
		bool allocBefore = PerformanceIsolation.AllocSampler;
		bool disableFacingBefore = PerformanceIsolation.DisableNavFacing;
		try
		{
			PerformanceIsolation.CpuSampler = true;
			PerformanceIsolation.AllocSampler = false;
			PerformanceIsolation.DisableNavFacing = false;

			const int measureFrames = 120;
			const float radius = 8f;
			int[] sizes = { 6, 12, 32 };
			double[] msPerUnit = new double[sizes.Length];

			m_Target = new GameObject("FacingScalingTarget");
			m_Target.transform.position = Vector3.zero;

			for (int sizeIndex = 0; sizeIndex < sizes.Length; sizeIndex++)
			{
				int count = sizes[sizeIndex];
				GameObject[] units = new GameObject[count];
				UnitNavLocomotionDriver[] drivers = new UnitNavLocomotionDriver[count];

				for (int i = 0; i < count; i++)
				{
					float angle = i * Mathf.PI * 2f / count;
					Vector3 position = new Vector3(
						Mathf.Sin(angle) * radius,
						0f,
						Mathf.Cos(angle) * radius);
					GameObject unit = SpawnArmed(
						position,
						Quaternion.LookRotation(-position, Vector3.up));
					units[i] = unit;

					UnitWeaponReadyHandsLayer hands =
						unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
					TargetSelector selector = unit.GetComponentInChildren<TargetSelector>(true);
					drivers[i] = unit.GetComponentInChildren<UnitNavLocomotionDriver>(true);
					hands.SetObservationWanted(true);
					selector.SetSelectedTargetForDiagnostics(
						m_Target.transform,
						new Vector3(0f, 1.2f, 0f));
					selector.enabled = false;
				}

				yield return new WaitForSeconds(1f);
				IssueFacingCostOrders(units, drivers, 6f);
				yield return new WaitForSeconds(1f);

				PerfDiagWork.Reset();
				PerfDiagCpu.Reset();
				int frameStart = Time.frameCount;
				while (Time.frameCount - frameStart < measureFrames)
					yield return null;
				int frames = Mathf.Max(1, Time.frameCount - frameStart);

				double ms = PerfDiagCpu.GetMs(PerfDiagBucket.NavFacingTotal);
				msPerUnit[sizeIndex] = ms / frames / count;
				int contexts = PerfDiagWork.FacingContextBuilds;
				int snapshots = PerfDiagWork.NavAgentSnapshots;
				int componentSearches = PerfDiagWork.FacingComponentSearches;

				Debug.Log(
					$"[FacingScaling] units={count} frames={frames} msPerUnitPerFrame={msPerUnit[sizeIndex]:F5} " +
					$"contexts={contexts} snapshots={snapshots} componentSearches={componentSearches}");

				Assert.That(
					componentSearches,
					Is.EqualTo(0),
					$"facing searched components with {count} units");
				Assert.That(
					contexts,
					Is.EqualTo(frames * count),
					$"context builds mismatch at {count} units: {contexts} != {frames * count}");
				Assert.That(
					snapshots,
					Is.EqualTo(frames * count),
					$"NavMesh snapshots mismatch at {count} units: {snapshots} != {frames * count}");

				for (int i = 0; i < units.Length; i++)
					Object.Destroy(units[i]);
				yield return null;
				yield return null;
			}

			Assert.That(
				msPerUnit[2],
				Is.LessThanOrEqualTo(msPerUnit[0] * 2.0),
				$"facing cost per unit grew superlinearly: 6u={msPerUnit[0]:F5}, 32u={msPerUnit[2]:F5}");
		}
		finally
		{
			PerformanceIsolation.DisableNavFacing = disableFacingBefore;
			PerformanceIsolation.AllocSampler = allocBefore;
			PerformanceIsolation.CpuSampler = cpuBefore;
		}
	}


	[UnityTest]
	public IEnumerator BypassGateNegativeControl_ForcesThenStopsApplies()
	{
		GameObject unit = SpawnSimple(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		UnitNavLocomotionDriver driver =
			unit.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		Assert.That(driver, Is.Not.Null, "unit has no locomotion driver");

		bool bypassBefore = PerformanceIsolation.BypassNavFacingGate;
		PerformanceIsolation.BypassNavFacingGate = false;
		try
		{
			driver.OverrideFacingAngle = 45f;
			yield return WaitUntil(
				() => Mathf.Abs(Mathf.DeltaAngle(unit.transform.eulerAngles.y, 45f)) <= 0.4f,
				"bypass control alignment",
				3f);
			yield return new WaitForSeconds(0.5f);

			int appliesBefore = PerfDiagWork.NavFacingApplies;
			for (int i = 0; i < 30; i++)
				yield return null;
			int normalApplies = PerfDiagWork.NavFacingApplies - appliesBefore;
			Assert.That(normalApplies, Is.EqualTo(0), $"aligned hold applied {normalApplies} times");

			PerformanceIsolation.BypassNavFacingGate = true;
			appliesBefore = PerfDiagWork.NavFacingApplies;
			for (int i = 0; i < 30; i++)
				yield return null;
			int bypassApplies = PerfDiagWork.NavFacingApplies - appliesBefore;
			Assert.That(bypassApplies, Is.GreaterThanOrEqualTo(25), $"bypass did not force applies: {bypassApplies}");

			PerformanceIsolation.BypassNavFacingGate = false;
			appliesBefore = PerfDiagWork.NavFacingApplies;
			for (int i = 0; i < 30; i++)
				yield return null;
			int afterApplies = PerfDiagWork.NavFacingApplies - appliesBefore;
			Assert.That(afterApplies, Is.EqualTo(0), $"aligned hold applied after bypass off: {afterApplies}");
		}
		finally
		{
			PerformanceIsolation.BypassNavFacingGate = bypassBefore;
		}
	}

	[UnityTest]
	public IEnumerator RealSleepCycle_DisablesFacingAndRestoresRotationOwnership()
	{
		GameObject unit = SpawnSimple(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		NavMeshAgent agent = unit.GetComponentInChildren<NavMeshAgent>();
		UnitConsciousness consciousness = unit.GetComponentInChildren<UnitConsciousness>(true);
		UnitHealth health = unit.GetComponentInChildren<UnitHealth>(true);
		UnitStabilizedUnconsciousPoseController sleepPose =
			unit.GetComponentInChildren<UnitStabilizedUnconsciousPoseController>(true);
		Assert.That(agent, Is.Not.Null, "unit has no NavMeshAgent");
		Assert.That(consciousness, Is.Not.Null, "unit has no UnitConsciousness");
		Assert.That(health, Is.Not.Null, "unit has no UnitHealth");
		Assert.That(sleepPose, Is.Not.Null, "unit has no sleep-pose controller");

		consciousness.EnterUnconscious();
		health.AddDebugInjuryArmBleeding();
		Assert.That(health.TryMarkInjuryStabilized(0), Is.True, "failed to stabilize the debug injury");

		yield return WaitUntil(() => sleepPose.IsSleepPoseActive, "real sleep pose", 10f);

		int writesBefore = PerfDiagWork.FacingRotationWrites;
		yield return new WaitForSeconds(1f);
		Assert.That(
			PerfDiagWork.FacingRotationWrites - writesBefore,
			Is.EqualTo(0),
			"facing wrote root rotation during the real sleep cycle");
		Assert.That(agent.updateRotation, Is.False, "sleep pose handed rotation to the NavMeshAgent");

		consciousness.WakeUp();
		yield return WaitUntil(() => !sleepPose.IsSleepPoseActive, "real wake up", 10f);
		yield return WaitUntil(() => agent.enabled, "NavMeshAgent restore after wake", 8f);

		Assert.That(agent.updateRotation, Is.False, "wake up returned rotation ownership to the NavMeshAgent");
	}

	[UnityTest]
	public IEnumerator BlueHold_PersistsAfterAlignment()
	{
		GameObject unit = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands =
			unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		UnitNavLocomotionDriver driver =
			unit.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>();
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(driver, Is.Not.Null, "armed unit has no locomotion driver");
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");
		hands.SetPoseModeWanted(WeaponPoseMode.HighReady, true);
		yield return WaitUntil(() => hands.WantsCombatTargetFacing(), "blue hold ready pose", 5f);

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 10f),
			UnitClickToMove.MoveTier.Walk,
			90f,
			RtsUnitMember.FacingArrowMode.HoldToEnd,
			_activateAtSegmentStart: true);

		yield return WaitUntil(
			() => member.CurrentArrowPriorityPhase == RtsUnitMember.ArrowPriorityPhase.BlueHold,
			"blue hold phase",
			12f);
		yield return WaitUntil(
			() => Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)) <= 3f,
			"blue hold alignment",
			8f);

		driver.HardStop();
		yield return new WaitForSeconds(0.5f);
		float rootYawBefore = unit.transform.eulerAngles.y;
		int appliesBefore = PerfDiagWork.NavFacingApplies;
		int writesBefore = PerfDiagWork.FacingRotationWrites;
		yield return new WaitForSeconds(1f);
		int applyDelta = PerfDiagWork.NavFacingApplies - appliesBefore;
		int writeDelta = PerfDiagWork.FacingRotationWrites - writesBefore;
		float rootDrift = Mathf.Abs(Mathf.DeltaAngle(rootYawBefore, unit.transform.eulerAngles.y));

		Assert.That(applyDelta, Is.EqualTo(0), $"blue hold applied {applyDelta} times after alignment");
		Assert.That(writeDelta, Is.EqualTo(0), $"blue hold wrote root rotation {writeDelta} times after alignment");
		Assert.That(rootDrift, Is.LessThan(1.5f), $"blue hold root yaw drifted {rootDrift:F2}°");
		Assert.That(
			member.CurrentArrowPriorityPhase,
			Is.EqualTo(RtsUnitMember.ArrowPriorityPhase.BlueHold),
			"blue hold was cleared while the route was active");
		Assert.That(driver.OverrideFacingAngle.HasValue, Is.True, "driver lost the blue hold override");
	}

	[UnityTest]
	public IEnumerator GreenHold_PersistsAfterAlignment()
	{
		GameObject unit = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands =
			unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		UnitNavLocomotionDriver driver =
			unit.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>();
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(driver, Is.Not.Null, "armed unit has no locomotion driver");
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");
		hands.SetPoseModeWanted(WeaponPoseMode.HighReady, true);
		yield return WaitUntil(() => hands.WantsCombatTargetFacing(), "green hold ready pose", 5f);

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 10f),
			UnitClickToMove.MoveTier.Walk,
			0f,
			RtsUnitMember.FacingArrowMode.LookAtPoint,
			_lookPoint: new Vector3(1000f, 0f, -6f),
			_activateAtSegmentStart: true);

		yield return WaitUntil(
			() => member.CurrentArrowPriorityPhase == RtsUnitMember.ArrowPriorityPhase.GreenHold,
			"green hold phase",
			12f);
		yield return WaitUntil(
			() => Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)) <= 4f,
			"green hold alignment",
			8f);

		driver.HardStop();
		yield return new WaitForSeconds(0.5f);
		float rootYawBefore = unit.transform.eulerAngles.y;
		int appliesBefore = PerfDiagWork.NavFacingApplies;
		int writesBefore = PerfDiagWork.FacingRotationWrites;
		yield return new WaitForSeconds(1f);
		int applyDelta = PerfDiagWork.NavFacingApplies - appliesBefore;
		int writeDelta = PerfDiagWork.FacingRotationWrites - writesBefore;
		float rootDrift = Mathf.Abs(Mathf.DeltaAngle(rootYawBefore, unit.transform.eulerAngles.y));

		Assert.That(applyDelta, Is.EqualTo(0), $"green hold applied {applyDelta} times after alignment");
		Assert.That(writeDelta, Is.EqualTo(0), $"green hold wrote root rotation {writeDelta} times after alignment");
		Assert.That(rootDrift, Is.LessThan(1.5f), $"green hold root yaw drifted {rootDrift:F2}°");
		Assert.That(
			member.CurrentArrowPriorityPhase,
			Is.EqualTo(RtsUnitMember.ArrowPriorityPhase.GreenHold),
			"green hold was cleared while the route was active");
		Assert.That(driver.OverrideFacingAngle.HasValue, Is.True, "driver lost the green hold override");
	}

	[UnityTest]
	public IEnumerator GreenHold_RecomputesLookDirectionWhileMoving()
	{
		GameObject unit = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands = unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		hands.SetPoseModeWanted(WeaponPoseMode.HighReady, true);
		yield return WaitUntil(() => hands.WantsCombatTargetFacing(), "green tracking ready pose", 5f);

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 6f),
			UnitClickToMove.MoveTier.Walk,
			0f,
			RtsUnitMember.FacingArrowMode.LookAtPoint,
			_lookPoint: new Vector3(10f, 0f, 6f),
			_activateAtSegmentStart: true);

		yield return WaitUntil(
			() => member.CurrentArrowPriorityPhase == RtsUnitMember.ArrowPriorityPhase.GreenHold,
			"green tracking hold",
			12f);

		float yawAtStart = GetBarrelYaw(unit);
		yield return WaitUntil(
			() => unit.transform.position.z > 0f,
			"green tracking movement",
			12f);
		float yawAfterMove = GetBarrelYaw(unit);

		Assert.That(
			Mathf.Abs(Mathf.DeltaAngle(yawAtStart, yawAfterMove)),
			Is.GreaterThan(6f),
			$"green hold did not recompute the look direction while moving (start={yawAtStart:F1}, after={yawAfterMove:F1})");
	}

	[UnityTest]
	public IEnumerator BlueHold_IgnoresSelectedTargetWhileHoldingRoute()
	{
		GameObject unit = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		DisableWeaponFire(unit);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands = unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		TargetSelector selector = unit.GetComponentInChildren<TargetSelector>(true);
		UnitNavLocomotionDriver driver = unit.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(selector, Is.Not.Null, "armed unit has no TargetSelector");
		Assert.That(driver, Is.Not.Null, "armed unit has no locomotion driver");
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		hands.SetPoseModeWanted(WeaponPoseMode.HighReady, true);
		yield return WaitUntil(() => hands.WantsCombatTargetFacing(), "blue tracking ready pose", 5f);

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 10f),
			UnitClickToMove.MoveTier.Walk,
			90f,
			RtsUnitMember.FacingArrowMode.HoldToEnd,
			_activateAtSegmentStart: true);

		yield return WaitUntil(
			() => member.CurrentArrowPriorityPhase == RtsUnitMember.ArrowPriorityPhase.BlueHold,
			"blue tracking hold",
			12f);
		yield return WaitUntil(
			() => Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)) <= 8f,
			"blue tracking base heading",
			8f);

		m_Target = new GameObject("BlueHoldIgnoredTarget");
		m_Target.transform.position = unit.transform.position + new Vector3(-10f, 0f, 0f);
		selector.SetSelectedTargetForDiagnostics(
			m_Target.transform,
			m_Target.transform.position + Vector3.up * 1.2f);
		MakeTargetNonEngageable(m_Target);
		selector.enabled = false;

		yield return new WaitForSeconds(0.75f);

		Assert.That(
			Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)),
			Is.LessThan(8f),
			"blue arrow yielded to a selected target on the left");

		driver.HardStop();
		yield return new WaitForSeconds(0.25f);

		m_Target.transform.position = unit.transform.position + new Vector3(0f, 0f, 10f);
		selector.SetSelectedTargetForDiagnostics(
			m_Target.transform,
			m_Target.transform.position + Vector3.up * 1.2f);
		MakeTargetNonEngageable(m_Target);

		yield return new WaitForSeconds(0.75f);

		Assert.That(
			Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)),
			Is.LessThan(8f),
			"blue arrow lost its heading after the selected target moved");
	}

	[UnityTest]
	public IEnumerator ShiftQueue_GreenArrows_TurnAtEachLeg()
	{
		GameObject unit = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		DisableWeaponFire(unit);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands = unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		hands.SetPoseModeWanted(WeaponPoseMode.HighReady, true);
		yield return WaitUntil(() => hands.WantsCombatTargetFacing(), "green shift queue ready pose", 5f);

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 0f),
			UnitClickToMove.MoveTier.Walk,
			0f,
			RtsUnitMember.FacingArrowMode.LookAtPoint,
			_lookPoint: new Vector3(10f, 0f, 0f));
		member.EnqueueWaypoint(
			new Vector3(6f, 0f, 0f),
			UnitClickToMove.MoveTier.Walk,
			0f,
			RtsUnitMember.FacingArrowMode.LookAtPoint,
			_lookPoint: new Vector3(6f, 0f, 10f));
		member.EnqueueWaypoint(
			new Vector3(6f, 0f, 6f),
			UnitClickToMove.MoveTier.Walk,
			0f,
			RtsUnitMember.FacingArrowMode.LookAtPoint,
			_lookPoint: new Vector3(0f, 0f, 6f));

		yield return WaitUntil(
			() => !member.HasActiveDestination && !member.HasQueuedCommands,
			"green shift queue route finish",
			30f);

		Assert.That(
			member.GreenHoldStartCount,
			Is.GreaterThanOrEqualTo(3),
			$"green hold started only {member.GreenHoldStartCount} times for 3 legs");
		Assert.That(
			PlanarDistance(unit.transform.position, new Vector3(6f, 0f, 6f)),
			Is.LessThan(1.5f),
			"unit did not follow all green queued legs");
	}

	[UnityTest]
	public IEnumerator GreenHold_IgnoresSelectedTargetInsideCone()
	{
		GameObject unit = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		DisableWeaponFire(unit);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands = unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		TargetSelector selector = unit.GetComponentInChildren<TargetSelector>(true);
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(selector, Is.Not.Null, "armed unit has no TargetSelector");
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		hands.SetPoseModeWanted(WeaponPoseMode.HighReady, true);
		yield return WaitUntil(() => hands.WantsCombatTargetFacing(), "green ignore ready pose", 5f);

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 10f),
			UnitClickToMove.MoveTier.Walk,
			0f,
			RtsUnitMember.FacingArrowMode.LookAtPoint,
			_lookPoint: new Vector3(1000f, 0f, -6f),
			_activateAtSegmentStart: true);

		yield return WaitUntil(
			() => member.CurrentArrowPriorityPhase == RtsUnitMember.ArrowPriorityPhase.GreenHold,
			"green ignore hold",
			12f);
		yield return WaitUntil(
			() => Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)) <= 4f,
			"green ignore alignment",
			8f);

		m_Target = new GameObject("GreenHoldIgnoredTarget");
		m_Target.transform.position = unit.transform.position + new Vector3(10f, 0f, 10f);
		selector.SetSelectedTargetForDiagnostics(
			m_Target.transform,
			m_Target.transform.position + Vector3.up * 1.2f);
		MakeTargetNonEngageable(m_Target);
		selector.enabled = false;

		yield return new WaitForSeconds(0.75f);

		Assert.That(
			Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)),
			Is.LessThan(4f),
			"green arrow yielded to a selected target inside the view cone");
	}

	[UnityTest]
	public IEnumerator BlueMidSegment_CrossingActivatesWhileRunning()
	{
		GameObject unit = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		DisableWeaponFire(unit);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands = unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		hands.SetPoseModeWanted(WeaponPoseMode.HighReady, true);
		yield return WaitUntil(() => hands.WantsCombatTargetFacing(), "mid-segment ready pose", 5f);

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 14f),
			UnitClickToMove.MoveTier.Run,
			null);
		yield return WaitUntil(() => member.HasActiveDestination, "mid-segment route activation", 3f);

		member.SetWaypointFacing(
			0,
			90f,
			new Vector3(0f, 0f, 4f),
			RtsUnitMember.FacingArrowMode.HoldToEnd);

		yield return WaitUntil(
			() => member.CurrentArrowPriorityPhase == RtsUnitMember.ArrowPriorityPhase.BlueHold,
			"mid-segment blue crossing",
			15f);

		Assert.That(
			unit.transform.position.z,
			Is.GreaterThan(0f),
			"unit did not reach the mid-segment arrow while running");
		Assert.That(
			Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)),
			Is.LessThan(8f),
			"mid-segment blue arrow did not hold its heading after crossing");
	}

	[UnityTest]
	public IEnumerator BlueMidSegment_CrossingActivatesWhileSprinting()
	{
		GameObject unit = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		DisableWeaponFire(unit);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands = unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		hands.SetPoseModeWanted(WeaponPoseMode.HighReady, true);
		yield return WaitUntil(() => hands.WantsCombatTargetFacing(), "sprint crossing ready pose", 5f);

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 14f),
			UnitClickToMove.MoveTier.Sprint,
			null);
		yield return WaitUntil(() => member.HasActiveDestination, "sprint crossing route activation", 3f);

		member.SetWaypointFacing(
			0,
			90f,
			new Vector3(0f, 0f, 4f),
			RtsUnitMember.FacingArrowMode.HoldToEnd);

		yield return WaitUntil(
			() => member.CurrentArrowPriorityPhase == RtsUnitMember.ArrowPriorityPhase.BlueHold,
			"sprint crossing blue hold",
			15f);

		Assert.That(
			unit.transform.position.z,
			Is.GreaterThan(0f),
			"unit did not reach the mid-segment arrow while sprinting");
		Assert.That(
			Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)),
			Is.LessThan(8f),
			"sprint crossing blue arrow did not hold its heading");
	}

	[UnityTest]
	public IEnumerator ShiftQueue_BlueArrows_TurnAtEachLeg()
	{
		GameObject unit = SpawnArmed(new Vector3(0f, 0f, -6f), Quaternion.identity);
		DisableWeaponFire(unit);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer hands = unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		hands.SetPoseModeWanted(WeaponPoseMode.HighReady, true);
		yield return WaitUntil(() => hands.WantsCombatTargetFacing(), "shift queue ready pose", 5f);

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 0f),
			UnitClickToMove.MoveTier.Walk,
			90f,
			RtsUnitMember.FacingArrowMode.HoldToEnd);
		member.EnqueueWaypoint(
			new Vector3(6f, 0f, 0f),
			UnitClickToMove.MoveTier.Walk,
			180f,
			RtsUnitMember.FacingArrowMode.HoldToEnd);
		member.EnqueueWaypoint(
			new Vector3(6f, 0f, 6f),
			UnitClickToMove.MoveTier.Walk,
			270f,
			RtsUnitMember.FacingArrowMode.HoldToEnd);

		yield return WaitUntil(
			() => !member.HasActiveDestination && !member.HasQueuedCommands,
			"shift queue route finish",
			30f);

		Assert.That(
			member.BlueHoldStartCount,
			Is.GreaterThanOrEqualTo(3),
			$"blue hold started only {member.BlueHoldStartCount} times for 3 legs");
		Assert.That(
			PlanarDistance(unit.transform.position, new Vector3(6f, 0f, 6f)),
			Is.LessThan(1.5f),
			"unit did not follow all queued legs");
	}

	[UnityTest]
	public IEnumerator YellowArrow_MidRoute_TurnsAndContinuesRoute()
	{
		GameObject unit = SpawnSimple(new Vector3(0f, 0f, -6f), Quaternion.identity);
		yield return null;
		yield return null;

		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 0f),
			UnitClickToMove.MoveTier.Walk,
			90f,
			RtsUnitMember.FacingArrowMode.TurnOverDistance);
		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 8f),
			UnitClickToMove.MoveTier.Walk,
			null);

		bool reachedArrowHeading = false;
		float elapsed = 0f;
		while (elapsed < 12f && !reachedArrowHeading)
		{
			if (Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)) <= 5f)
				reachedArrowHeading = true;
			yield return null;
			elapsed += Time.deltaTime;
		}

		Assert.That(
			reachedArrowHeading,
			Is.True,
			$"yellow mid-route arrow did not reach 90° (barrel={GetBarrelYaw(unit):F1})");

		yield return WaitUntil(
			() => !member.HasActiveDestination && !member.HasQueuedCommands,
			"route did not finish after the yellow mid-route arrow",
			25f);

		Assert.That(
			PlanarDistance(unit.transform.position, new Vector3(0f, 0f, 8f)),
			Is.LessThan(1.5f),
			"route stopped at the wrong waypoint after the yellow arrow");
	}

	[UnityTest]
	public IEnumerator YellowArrow_TargetBehindWall_DoesNotEnterDeferredSector()
	{
		GameObject unit = SpawnSimple(new Vector3(0f, 0f, -6f), Quaternion.identity);
		SpawnSimpleEnemy(new Vector3(0f, 0f, 6f), Quaternion.identity);
		SpawnWall(new Vector3(0f, 1.5f, 2f), new Vector3(6f, 3f, 0.5f));
		yield return null;
		yield return null;

		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 0f),
			UnitClickToMove.MoveTier.Walk,
			0f,
			RtsUnitMember.FacingArrowMode.TurnOverDistance);

		bool reachedHeading = false;
		float elapsed = 0f;
		while (elapsed < 12f && !(reachedHeading && !member.HasActiveDestination))
		{
			if (Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 0f)) <= 5f)
				reachedHeading = true;
			yield return null;
			elapsed += Time.deltaTime;
		}

		Assert.That(reachedHeading, Is.True, "yellow arrow turn never completed");
		Assert.That(member.HasActiveDestination, Is.False, "route did not end at the yellow anchor");

		yield return new WaitForSeconds(1f);

		Assert.That(
			member.YellowRememberedAngle,
			Is.Null,
			$"enemy behind a wall was counted as a target in the yellow arrow sector (angle={member.YellowRememberedAngle})");
	}

	[UnityTest]
	public IEnumerator YellowArrow_VisibleTargetInSector_EntersDeferredSector()
	{
		GameObject unit = SpawnSimple(new Vector3(0f, 0f, -6f), Quaternion.identity);
		SpawnSimpleEnemy(new Vector3(0f, 0f, 6f), Quaternion.identity);
		yield return null;
		yield return null;

		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 0f),
			UnitClickToMove.MoveTier.Walk,
			0f,
			RtsUnitMember.FacingArrowMode.TurnOverDistance);

		bool reachedHeading = false;
		float elapsed = 0f;
		while (elapsed < 12f && !(reachedHeading && !member.HasActiveDestination))
		{
			if (Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 0f)) <= 5f)
				reachedHeading = true;
			yield return null;
			elapsed += Time.deltaTime;
		}

		Assert.That(reachedHeading, Is.True, "yellow arrow turn never completed");
		yield return WaitUntil(
			() => member.YellowRememberedAngle.HasValue,
			"yellow deferred sector for a visible target",
			5f);
	}

	[UnityTest]
	public IEnumerator InPlaceFacing_BlueMode_HoldsPostTurn()
	{
		GameObject unit = SpawnSimple(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		UnitNavLocomotionDriver driver = unit.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");
		Assert.That(driver, Is.Not.Null, "unit has no locomotion driver");

		member.IssueInPlaceFacingOrder(90f, RtsUnitMember.FacingArrowMode.HoldToEnd);

		yield return WaitUntil(
			() => member.CurrentArrowPriorityPhase == RtsUnitMember.ArrowPriorityPhase.BlueHold,
			"in-place blue hold",
			8f);
		yield return WaitUntil(
			() => Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)) <= 5f,
			"in-place blue alignment",
			5f);

		yield return new WaitForSeconds(1f);

		Assert.That(
			member.CurrentArrowPriorityPhase,
			Is.EqualTo(RtsUnitMember.ArrowPriorityPhase.BlueHold),
			"in-place blue hold was lost");
		Assert.That(driver.OverrideFacingAngle.HasValue, Is.True, "in-place blue hold lost the override");
	}

	[UnityTest]
	public IEnumerator InPlaceFacing_GreenMode_LooksAtPassedPoint()
	{
		GameObject unit = SpawnSimple(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		member.IssueInPlaceFacingOrder(
			0f,
			RtsUnitMember.FacingArrowMode.LookAtPoint,
			_lookPoint: new Vector3(10f, 0f, 0f));

		yield return WaitUntil(
			() => member.CurrentArrowPriorityPhase == RtsUnitMember.ArrowPriorityPhase.GreenHold,
			"in-place green hold",
			8f);
		yield return WaitUntil(
			() => Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)) <= 5f,
			"in-place green look-at alignment",
			5f);
	}

	[UnityTest]
	public IEnumerator InPlaceFacing_GreenPointAtSelf_UsesArrowAngle()
	{
		GameObject unit = SpawnSimple(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		member.IssueInPlaceFacingOrder(
			45f,
			RtsUnitMember.FacingArrowMode.LookAtPoint,
			_lookPoint: unit.transform.position);

		yield return WaitUntil(
			() => member.CurrentArrowPriorityPhase == RtsUnitMember.ArrowPriorityPhase.GreenHold,
			"in-place green self-point hold",
			8f);
		yield return WaitUntil(
			() => Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 45f)) <= 5f,
			"in-place green self-point uses the requested angle",
			5f);
	}

	[UnityTest]
	public IEnumerator BlueArrow_AtFinalWaypoint_ClearsWhenRouteEnds()
	{
		GameObject unit = SpawnSimple(new Vector3(0f, 0f, -6f), Quaternion.identity);
		yield return null;
		yield return null;

		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		UnitNavLocomotionDriver driver = unit.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");
		Assert.That(driver, Is.Not.Null, "unit has no locomotion driver");

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 0f),
			UnitClickToMove.MoveTier.Walk,
			90f,
			RtsUnitMember.FacingArrowMode.HoldToEnd);

		bool reachedHeading = false;
		float elapsed = 0f;
		while (elapsed < 14f && !(reachedHeading && !member.HasActiveDestination && !member.HasQueuedCommands))
		{
			if (Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)) <= 5f)
				reachedHeading = true;
			yield return null;
			elapsed += Time.deltaTime;
		}

		Assert.That(reachedHeading, Is.True, "blue final-waypoint arrow never turned");
		Assert.That(member.HasActiveDestination, Is.False, "route did not end at the blue final waypoint");

		yield return new WaitForSeconds(1.5f);

		Assert.That(
			member.CurrentArrowPriorityPhase,
			Is.EqualTo(RtsUnitMember.ArrowPriorityPhase.None),
			"blue hold survived the end of its route");
		Assert.That(driver.OverrideFacingAngle.HasValue, Is.False, "blue hold override survived the end of its route");
	}

	[UnityTest]
	public IEnumerator GreenArrow_AtFinalWaypoint_ClearsWhenRouteEnds()
	{
		GameObject unit = SpawnSimple(new Vector3(0f, 0f, -6f), Quaternion.identity);
		yield return null;
		yield return null;

		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		UnitNavLocomotionDriver driver = unit.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");
		Assert.That(driver, Is.Not.Null, "unit has no locomotion driver");

		member.EnqueueWaypoint(
			new Vector3(0f, 0f, 0f),
			UnitClickToMove.MoveTier.Walk,
			0f,
			RtsUnitMember.FacingArrowMode.LookAtPoint,
			_lookPoint: new Vector3(10f, 0f, 0f));

		bool reachedHeading = false;
		float elapsed = 0f;
		while (elapsed < 14f && !(reachedHeading && !member.HasActiveDestination && !member.HasQueuedCommands))
		{
			if (Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)) <= 5f)
				reachedHeading = true;
			yield return null;
			elapsed += Time.deltaTime;
		}

		Assert.That(reachedHeading, Is.True, "green final-waypoint arrow never turned");
		Assert.That(member.HasActiveDestination, Is.False, "route did not end at the green final waypoint");

		yield return new WaitForSeconds(1.5f);

		Assert.That(
			member.CurrentArrowPriorityPhase,
			Is.EqualTo(RtsUnitMember.ArrowPriorityPhase.None),
			"green hold survived the end of its route");
		Assert.That(driver.OverrideFacingAngle.HasValue, Is.False, "green hold override survived the end of its route");
	}

	[UnityTest]
	public IEnumerator GroupFacing_BlueMode_MatchesBetweenDirectOrderAndShiftQueue()
	{
		RtsUnitSelectionManager manager = Object.FindAnyObjectByType<RtsUnitSelectionManager>();
		Assert.That(manager, Is.Not.Null, "TestArena needs an RtsUnitSelectionManager");

		GameObject directA = SpawnSimple(new Vector3(-1f, 0f, -6f), Quaternion.identity);
		GameObject directB = SpawnSimple(new Vector3(1f, 0f, -6f), Quaternion.identity);
		GameObject directNoWaitA = SpawnSimple(new Vector3(-1f, 0f, -12f), Quaternion.identity);
		GameObject directNoWaitB = SpawnSimple(new Vector3(1f, 0f, -12f), Quaternion.identity);
		GameObject shiftA = SpawnSimple(new Vector3(-1f, 0f, -9f), Quaternion.identity);
		GameObject shiftB = SpawnSimple(new Vector3(1f, 0f, -9f), Quaternion.identity);
		yield return null;
		yield return null;

		List<Vector3> offsets = new List<Vector3> { new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f) };
		List<float> angles = new List<float> { 90f, 90f };

		SetManagerSelectedUnits(manager, directA, directB);
		InvokeExecuteWalkOrder(manager, offsets, Vector3.zero, angles, 1, RtsUnitMember.FacingArrowMode.HoldToEnd, false);
		yield return null;

		AssertWaypointMode(directA, RtsUnitMember.FacingArrowMode.HoldToEnd, "direct group blue");
		AssertWaypointMode(directB, RtsUnitMember.FacingArrowMode.HoldToEnd, "direct group blue");

		SetManagerSelectedUnits(manager, directNoWaitA, directNoWaitB);
		InvokeExecuteWalkOrder(manager, offsets, Vector3.zero, angles, 0, RtsUnitMember.FacingArrowMode.HoldToEnd, false);
		yield return null;

		AssertWaypointMode(directNoWaitA, RtsUnitMember.FacingArrowMode.HoldToEnd, "direct no-wait group blue");
		AssertWaypointMode(directNoWaitB, RtsUnitMember.FacingArrowMode.HoldToEnd, "direct no-wait group blue");

		SetManagerSelectedUnits(manager, shiftA, shiftB);
		InvokeExecuteWalkOrder(manager, offsets, Vector3.zero, angles, 0, RtsUnitMember.FacingArrowMode.HoldToEnd, true);
		yield return null;

		AssertWaypointMode(shiftA, RtsUnitMember.FacingArrowMode.HoldToEnd, "shift group blue");
		AssertWaypointMode(shiftB, RtsUnitMember.FacingArrowMode.HoldToEnd, "shift group blue");
	}

	[UnityTest]
	public IEnumerator DirectMoveWithFacing_TurnsToArrowOnArrival()
	{
		RtsUnitSelectionManager manager = Object.FindAnyObjectByType<RtsUnitSelectionManager>();
		Assert.That(manager, Is.Not.Null, "TestArena needs an RtsUnitSelectionManager");

		GameObject unit = SpawnSimple(new Vector3(0f, 0f, -6f), Quaternion.identity);
		yield return null;
		yield return null;

		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		SetManagerSelectedUnit(manager, unit);

		InvokeExecuteWalkOrder(
			manager,
			new List<Vector3> { Vector3.zero },
			Vector3.zero,
			new List<float> { 90f },
			0,
			RtsUnitMember.FacingArrowMode.TurnOverDistance,
			false);

		yield return WaitUntil(() => member.HasActiveDestination, "direct move facing route activation", 3f);

		float angle = member.GetWaypointFacing(0, out RtsUnitMember.FacingArrowMode mode);
		Assert.That(float.IsNaN(angle), Is.False, "the committed yellow arrow was dropped");
		Assert.That(mode, Is.EqualTo(RtsUnitMember.FacingArrowMode.TurnOverDistance));
		Assert.That(angle, Is.EqualTo(90f).Within(0.5f));

		yield return WaitUntil(
			() => Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(unit), 90f)) <= 3f,
			"yellow arrow arrival turn",
			15f);
	}

	[UnityTest]
	public IEnumerator SequentialFacingArrows_ActivateInOrder()
	{
		GameObject unit = SpawnSimple(new Vector3(0f, 0f, -6f), Quaternion.identity);
		yield return null;
		yield return null;

		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(member, Is.Not.Null, "unit has no RtsUnitMember");

		Vector3 firstAnchor = new Vector3(0f, 0f, 0f);
		Vector3 secondAnchor = new Vector3(0f, 0f, 8f);
		member.EnqueueWaypoint(
			firstAnchor,
			UnitClickToMove.MoveTier.Walk,
			90f,
			RtsUnitMember.FacingArrowMode.TurnOverDistance);
		member.EnqueueWaypoint(
			secondAnchor,
			UnitClickToMove.MoveTier.Walk,
			0f,
			RtsUnitMember.FacingArrowMode.TurnOverDistance);

		bool reachedFirst = false;
		bool reachedSecond = false;
		float elapsed = 0f;
		while (elapsed < 25f && !reachedSecond)
		{
			float yaw = GetBarrelYaw(unit);
			if (!reachedFirst &&
			    PlanarDistance(unit.transform.position, firstAnchor) <= 1.5f &&
			    Mathf.Abs(Mathf.DeltaAngle(yaw, 90f)) <= 6f)
				reachedFirst = true;

			if (reachedFirst &&
			    PlanarDistance(unit.transform.position, secondAnchor) <= 1.5f &&
			    Mathf.Abs(Mathf.DeltaAngle(yaw, 0f)) <= 6f)
				reachedSecond = true;

			yield return null;
			elapsed += Time.deltaTime;
		}

		Assert.That(reachedFirst, Is.True, "first sequential facing arrow did not activate");
		Assert.That(reachedSecond, Is.True, "second sequential facing arrow did not activate");
		yield return WaitUntil(
			() => !member.HasActiveDestination && !member.HasQueuedCommands,
			"sequential arrow route end",
			20f);
	}

	[UnityTest]
	public IEnumerator HighReady_BlockingStanceChange_ClearsStaleTargetMode()
	{
		bool proneFeatureBefore = LocomotionProneFeature.Enabled;
		LocomotionProneFeature.Enabled = true;
		try
		{
			GameObject shooter = SpawnArmed(Vector3.zero, Quaternion.identity);
			yield return null;
			yield return null;

			UnitWeaponReadyHandsLayer hands =
				shooter.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
			TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
			UnitNavLocomotionDriver driver =
				shooter.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		UnitAnimatorStance stance = shooter.GetComponentInChildren<UnitAnimatorStance>(true);
		NavMeshAgent agent = shooter.GetComponentInChildren<NavMeshAgent>(true);
		Assert.That(hands, Is.Not.Null, "armed unit has no ready-hands layer");
		Assert.That(selector, Is.Not.Null, "armed unit has no TargetSelector");
		Assert.That(driver, Is.Not.Null, "armed unit has no locomotion driver");
		Assert.That(stance, Is.Not.Null, "armed unit has no stance controller");
		Assert.That(agent, Is.Not.Null, "armed unit has no NavMeshAgent");

			hands.SetPoseModeWanted(WeaponPoseMode.HighReady, true);
			yield return WaitUntil(() => hands.WantsCombatTargetFacing(), "high-ready pose", 5f);

			m_Target = new GameObject("FacingStanceTarget");
			Vector3 outside = new Vector3(10f, 0f, 0f);
			m_Target.transform.position = outside;
			selector.SetSelectedTargetForDiagnostics(
				m_Target.transform,
				outside + Vector3.up * 1.2f);
			selector.enabled = false;

			Assert.That(
				driver.IssueNavOrder(new Vector3(0f, 0f, 10f), UnitNavLocomotionDriver.MoveTier.Walk),
				Is.True,
				"walk order was rejected");
			yield return WaitUntil(
				() => Vector3.Angle(shooter.transform.forward, Vector3.right) <= 15f,
				"HighReady target mode before stance change",
				4f);

			Vector3 insideHysteresisBand = Quaternion.Euler(0f, 32f, 0f) * new Vector3(0f, 0f, 10f);
			m_Target.transform.position = insideHysteresisBand;
			selector.SetSelectedTargetForDiagnostics(
				m_Target.transform,
				insideHysteresisBand + Vector3.up * 1.2f);

			stance.RequestProne();
			yield return WaitUntil(() => stance.CurrentStance == LocomotionStance.Prone, "prone transition", 8f);
			stance.RequestStanding();
			yield return WaitUntil(() => stance.CurrentStance == LocomotionStance.Standing, "stand transition", 8f);

			selector.SetSelectedTargetForDiagnostics(null, Vector3.zero);
			hands.SetPoseModeWanted(WeaponPoseMode.HighReady, true);
			yield return WaitUntil(() => hands.WantsCombatTargetFacing(), "high-ready restore", 5f);
			int combatTargetFramesBefore = PerfDiagWork.FacingCombatTargetFrames;
			Assert.That(
				driver.IssueNavOrder(new Vector3(0f, 0f, 10f), UnitNavLocomotionDriver.MoveTier.Walk),
				Is.True,
				"walk order after stance change was rejected");

		yield return WaitUntil(
			() => agent.velocity.z > 0.5f && Mathf.Abs(agent.velocity.x) < 0.2f,
			"movement direction +Z before hysteresis test",
			5f);

		yield return WaitUntil(
			() => Vector3.Angle(shooter.transform.forward, Vector3.forward) <= 12f,
			"movement facing after blocking stance change",
			5f);
		yield return new WaitForSeconds(0.5f);
		Assert.That(
			PerfDiagWork.FacingCombatTargetFrames - combatTargetFramesBefore,
			Is.EqualTo(0),
			"stale HighReady target mode produced a CombatTarget frame after the blocking stance change");
		Assert.That(
			driver.CurrentFacingMode,
			Is.EqualTo(NavFacingMode.PathMovement),
			$"unexpected facing mode after blocking stance change: {driver.CurrentFacingMode}");
		Assert.That(
			Vector3.Angle(shooter.transform.forward, Vector3.forward),
			Is.LessThan(15f),
			"stale HighReady target mode kept the root on the target after the blocking stance change");
		}
		finally
		{
			LocomotionProneFeature.Enabled = proneFeatureBefore;
		}
	}

	[UnityTest]
	public IEnumerator Unconscious_NoFacingWrites()
	{
		GameObject unit = SpawnSimple(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		UnitConsciousness consciousness = unit.GetComponentInChildren<UnitConsciousness>(true);
		Assert.That(consciousness, Is.Not.Null, "unit has no UnitConsciousness");

		consciousness.EnterUnconscious();
		yield return new WaitForSeconds(1f);

		int writesBefore = PerfDiagWork.FacingRotationWrites;
		yield return new WaitForSeconds(1f);
		Assert.That(
			PerfDiagWork.FacingRotationWrites - writesBefore,
			Is.EqualTo(0),
			"facing wrote root rotation during unconscious ragdoll");
	}

	[UnityTest]
	public IEnumerator Ragdoll_NoFacingWrites()
	{
		GameObject unit = SpawnSimple(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		UnitRagdollController ragdoll = unit.GetComponentInChildren<UnitRagdollController>(true);
		UnitNavLocomotionDriver driver =
			unit.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		Assert.That(ragdoll, Is.Not.Null, "unit has no UnitRagdollController");
		Assert.That(driver, Is.Not.Null, "unit has no locomotion driver");

		ragdoll.SetRagdollActive(true);
		yield return WaitUntil(() => ragdoll.IsRagdollActive, "ragdoll active", 5f);
		driver.OverrideFacingAngle = 90f;
		yield return new WaitForSeconds(0.5f);

		int writesBefore = PerfDiagWork.FacingRotationWrites;
		yield return new WaitForSeconds(1f);
		Assert.That(
			PerfDiagWork.FacingRotationWrites - writesBefore,
			Is.EqualTo(0),
			"facing wrote root rotation while the ragdoll owned the root");
	}

	[UnityTest]
	public IEnumerator DraggedCarrier_OnlyPathFacing()
	{
		GameObject victim = SpawnSimple(Vector3.zero, Quaternion.identity);
		GameObject dragger = SpawnSimple(new Vector3(1f, 0f, 0f), Quaternion.identity);
		yield return null;
		yield return null;

		UnitConsciousness victimConsciousness =
			victim.GetComponentInChildren<UnitConsciousness>(true);
		RtsUnitMember victimMember = victim.GetComponentInChildren<RtsUnitMember>(true);
		UnitFallenDragController dragController =
			dragger.GetComponentInChildren<UnitFallenDragController>(true);
		UnitNavLocomotionDriver draggerDriver =
			dragger.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		TargetSelector draggerSelector =
			dragger.GetComponentInChildren<TargetSelector>(true);
		Assert.That(victimConsciousness, Is.Not.Null, "victim has no UnitConsciousness");
		Assert.That(victimMember, Is.Not.Null, "victim has no RtsUnitMember");
		Assert.That(dragController, Is.Not.Null, "dragger has no UnitFallenDragController");
		Assert.That(draggerDriver, Is.Not.Null, "dragger has no locomotion driver");
		Assert.That(draggerSelector, Is.Not.Null, "dragger has no TargetSelector");

		victimConsciousness.EnterUnconscious();
		yield return new WaitForSeconds(1f);
		dragController.RequestBeginDrag(victimMember);
		yield return WaitUntil(() => dragController.IsDragging, "drag start", 10f);

		m_Target = new GameObject("CarrierSideTarget");
		Vector3 targetPosition = dragger.transform.position + Vector3.right * 10f;
		m_Target.transform.position = targetPosition;
		draggerSelector.SetSelectedTargetForDiagnostics(
			m_Target.transform,
			targetPosition + Vector3.up * 1.2f);
		draggerSelector.enabled = false;

		Assert.That(
			draggerDriver.IssueNavOrder(
				dragger.transform.position + Vector3.forward * 6f,
				UnitNavLocomotionDriver.MoveTier.Walk),
			Is.True,
			"carrier walk order was rejected");

		bool sawMovementFacing = false;
		for (int i = 0; i < 90; i++)
		{
			NavFacingMode mode = draggerDriver.CurrentFacingMode;
			Assert.That(
				mode,
				Is.Not.EqualTo(NavFacingMode.CombatTarget),
				"carrier entered CombatTarget while dragging");
			Assert.That(
				mode,
				Is.Not.EqualTo(NavFacingMode.CombatBarrel),
				"carrier entered CombatBarrel while dragging");
			Assert.That(
				mode,
				Is.Not.EqualTo(NavFacingMode.CombatSpine),
				"carrier entered CombatSpine while dragging");
			if (mode == NavFacingMode.PathMovement || mode == NavFacingMode.RunMovement)
				sawMovementFacing = true;
			yield return null;
		}

		Assert.That(sawMovementFacing, Is.True, "carrier never used movement facing while dragging");
	}

	[UnityTest]
	public IEnumerator VisionBoreCorrection_BlocksFacingWritesUntilCleared()
	{
		GameObject unit = SpawnSimple(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		UnitVision vision = unit.GetComponentInChildren<UnitVision>(true);
		UnitNavLocomotionDriver driver =
			unit.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		Assert.That(vision, Is.Not.Null, "unit has no UnitVision");
		Assert.That(driver, Is.Not.Null, "unit has no locomotion driver");

		const BindingFlags privateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
		FieldInfo correctionField = typeof(UnitVision).GetField(
			"m_HasReadyTransitionDesiredBoreForwardXZ",
			privateInstance);
		Assert.That(correctionField, Is.Not.Null, "vision bore correction field not found");

		driver.OverrideFacingAngle = 90f;
		correctionField.SetValue(vision, true);
		yield return new WaitForSeconds(0.5f);
		Assert.That(
			driver.CurrentFacingMode,
			Is.EqualTo(NavFacingMode.Blocked),
			"vision bore correction did not block navigation facing");

		int writesBefore = PerfDiagWork.FacingRotationWrites;
		yield return new WaitForSeconds(1f);
		Assert.That(
			PerfDiagWork.FacingRotationWrites - writesBefore,
			Is.EqualTo(0),
			"navigation facing wrote the root while vision owned it");

		correctionField.SetValue(vision, false);
		yield return WaitUntil(
			() => driver.CurrentFacingMode == NavFacingMode.Manual,
			"facing resume after vision handoff",
			3f);
		yield return new WaitForSeconds(1f);
		Assert.That(driver.OverrideFacingAngle.HasValue, Is.True);
	}

	[UnityTest]
	public IEnumerator SelfHealing_HoldsRootAgainstOverride()
	{
		GameObject unit = SpawnArmedWithIfak(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		UnitHealth health = unit.GetComponentInChildren<UnitHealth>(true);
		UnitSelfStabilizationController selfHeal =
			unit.GetComponentInChildren<UnitSelfStabilizationController>(true);
		UnitBusyState busy = unit.GetComponentInChildren<UnitBusyState>(true);
		UnitNavLocomotionDriver driver =
			unit.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		Assert.That(health, Is.Not.Null, "unit has no UnitHealth");
		Assert.That(selfHeal, Is.Not.Null, "unit has no self-stabilization controller");
		Assert.That(driver, Is.Not.Null, "unit has no locomotion driver");

		health.AddDebugInjuryArmBleeding();
		busy?.ClearAll();
		yield return null;
		if (selfHeal.CanRequestSelfStabilization())
			selfHeal.RequestSelfStabilization();
		yield return WaitUntil(
			() => selfHeal.IsSelfHealing || selfHeal.IsHealPresentationActive,
			"self-heal presentation",
			8f);

		driver.OverrideFacingAngle = 90f;
		yield return new WaitForSeconds(0.5f);

		int writesBefore = PerfDiagWork.FacingRotationWrites;
		yield return new WaitForSeconds(1f);
		Assert.That(
			PerfDiagWork.FacingRotationWrites - writesBefore,
			Is.EqualTo(0),
			"facing wrote root rotation while self-healing");
	}

	[UnityTest]
	public IEnumerator DraggedVictim_NoFacingWrites()
	{
		GameObject victim = SpawnSimple(Vector3.zero, Quaternion.identity);
		GameObject dragger = SpawnSimple(new Vector3(1f, 0f, 0f), Quaternion.identity);
		yield return null;
		yield return null;

		UnitConsciousness victimConsciousness =
			victim.GetComponentInChildren<UnitConsciousness>(true);
		RtsUnitMember victimMember = victim.GetComponentInChildren<RtsUnitMember>(true);
		RtsUnitMember draggerMember = dragger.GetComponentInChildren<RtsUnitMember>(true);
		UnitFallenDragController dragController =
			dragger.GetComponentInChildren<UnitFallenDragController>(true);
		UnitNavLocomotionDriver victimDriver =
			victim.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		Assert.That(victimConsciousness, Is.Not.Null, "victim has no UnitConsciousness");
		Assert.That(victimMember, Is.Not.Null, "victim has no RtsUnitMember");
		Assert.That(draggerMember, Is.Not.Null, "dragger has no RtsUnitMember");
		Assert.That(dragController, Is.Not.Null, "dragger has no UnitFallenDragController");
		Assert.That(victimDriver, Is.Not.Null, "victim has no locomotion driver");

		victimConsciousness.EnterUnconscious();
		yield return new WaitForSeconds(1f);
		Assert.That(dragController.CanBeginDrag(victimMember), Is.True, "dragger cannot begin dragging the victim");

		dragController.RequestBeginDrag(victimMember);
		yield return WaitUntil(() => dragController.IsDragging, "drag start", 10f);

		victimDriver.OverrideFacingAngle = 90f;
		yield return new WaitForSeconds(0.5f);
		int victimWritesBefore = victimDriver.FacingRotationWriteCount;
		float victimYawBefore = victim.transform.eulerAngles.y;
		yield return new WaitForSeconds(1f);
		Assert.That(
			victimDriver.FacingRotationWriteCount - victimWritesBefore,
			Is.EqualTo(0),
			"dragged victim driver wrote its own root rotation");
		Assert.That(
			Mathf.Abs(Mathf.DeltaAngle(victimYawBefore, victim.transform.eulerAngles.y)),
			Is.LessThan(1f),
			"dragged victim root yaw changed");
	}


	[UnityTest]
	public IEnumerator ThirtyVsOneTwentyFps_FinalYawMatches()
	{
		int previousCaptureFramerate = Time.captureFramerate;
		float[] yawAt30 = new float[1];
		float[] yawAt120 = new float[1];
		try
		{
			Time.captureFramerate = 30;
			yield return RunOverrideTurnAtFixedFps(yawAt30);

			Time.captureFramerate = 120;
			yield return RunOverrideTurnAtFixedFps(yawAt120);
		}
		finally
		{
			Time.captureFramerate = previousCaptureFramerate;
		}

		float difference = Mathf.Abs(Mathf.DeltaAngle(yawAt30[0], yawAt120[0]));
		Assert.That(
			difference,
			Is.LessThan(1.5f),
			$"fixed-FPS final yaw diverged (30fps={yawAt30[0]:F2}, 120fps={yawAt120[0]:F2})");
	}

	private IEnumerator RunOverrideTurnAtFixedFps(float[] _result)
	{
		GameObject unit = SpawnSimple(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;

		UnitNavLocomotionDriver driver = unit.GetComponentInChildren<UnitNavLocomotionDriver>();
		Assert.That(driver, Is.Not.Null, "unit has no locomotion driver");
		driver.OverrideFacingAngle = 135f;
		yield return new WaitForSeconds(2f);
		_result[0] = unit.transform.eulerAngles.y;
	}

	private GameObject SpawnSimple(Vector3 _position, Quaternion _rotation)
	{
		GameObject go = Object.Instantiate(m_UnitTemplate, _position, _rotation);
		go.name = "TestFacingUnit";
		m_Spawned.Add(go);
		go.SetActive(true);
		return go;
	}

	private static void ForceNearPresentation(GameObject _root)
	{
		UnitPresentationHub hub = _root.GetComponentInChildren<UnitPresentationHub>(true) ??
		                          UnitPresentationHub.Ensure(_root);
		hub.SetForcePresentation(true);
		hub.SetLodOverride(PresentationLodBand.Near, true);
		hub.RegisterWithScheduler();

		AnimatorHandIk handIk = _root.GetComponentInChildren<AnimatorHandIk>(true);
		if (handIk == null)
			return;

		UnitPresentationHub ikHub = handIk.GetComponent<UnitPresentationHub>() ??
		                            UnitPresentationHub.Ensure(handIk.gameObject);
		ikHub.SetForcePresentation(true);
		ikHub.SetLodOverride(PresentationLodBand.Near, true);
		ikHub.RegisterWithScheduler();
	}

	private GameObject SpawnArmed(Vector3 _position, Quaternion _rotation)
	{
		GameObject go = Object.Instantiate(m_ArmedTemplate, _position, _rotation);
		go.name = "TestFacingArmedUnit";
		m_Spawned.Add(go);
		go.SetActive(true);
		Animator facingAimAnimator = go.GetComponentInChildren<Animator>(true);
		if (facingAimAnimator != null)
			facingAimAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
		ConfigureLikeSpawner(go, UnitTeamId.Player, BuildStarterBasedLoadout(m_ArmedTemplate));
		return go;
	}

	private GameObject SpawnSimpleEnemy(Vector3 _position, Quaternion _rotation)
	{
		GameObject go = Object.Instantiate(m_UnitTemplate, _position, _rotation);
		go.name = "TestFacingEnemy";
		m_Spawned.Add(go);
		go.SetActive(true);

		UnitFactionConfigurator configurator = go.GetComponentInChildren<UnitFactionConfigurator>();
		Assert.That(configurator, Is.Not.Null, "no UnitFactionConfigurator on the enemy template");
		configurator.Configure(UnitFactionConfigurator.CreateEnemyConfig(new UnitSpawnLoadout()));
		configurator.ApplyConfiguration();
		return go;
	}

	private static void DisableWeaponFire(GameObject _unit)
	{
		UnitWeaponFireController fire = _unit.GetComponentInChildren<UnitWeaponFireController>(true);
		if (fire != null)
			fire.enabled = false;
	}

	/// <summary>
	/// Keeps the selected target and its aim point for aim-layer tests but makes it non-engageable,
	/// so the engagement chain does not replace a manual HighReady request with combat Aiming.
	/// </summary>
	private static void MakeTargetNonEngageable(GameObject _target)
	{
		DamageableTarget damageable = _target.GetComponent<DamageableTarget>();
		if (damageable == null)
			damageable = _target.AddComponent<DamageableTarget>();
		damageable.SetMaxHealth(1f);
		damageable.ApplyDamage(1f, _target.transform.position, Vector3.up, Vector3.forward, null);
		Assert.That(damageable.IsAlive, Is.False, "test target must be non-engageable");
	}

	private GameObject SpawnWall(Vector3 _position, Vector3 _scale)
	{
		GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
		wall.name = "TestLosWall";
		wall.transform.position = _position;
		wall.transform.localScale = _scale;
		m_Spawned.Add(wall);
		return wall;
	}

	private static void SetManagerSelectedUnit(
		RtsUnitSelectionManager _manager,
		GameObject _unit)
	{
		FieldInfo field = typeof(RtsUnitSelectionManager).GetField(
			"m_SelectedUnits",
			BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.That(field, Is.Not.Null, "RtsUnitSelectionManager.m_SelectedUnits not found");

		RtsUnitMember member = _unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(member, Is.Not.Null, "selected unit has no RtsUnitMember");

		field.SetValue(_manager, new List<RtsUnitMember>(1) { member });
	}

	private static void SetManagerSelectedUnits(
		RtsUnitSelectionManager _manager,
		GameObject _a,
		GameObject _b)
	{
		FieldInfo field = typeof(RtsUnitSelectionManager).GetField(
			"m_SelectedUnits",
			BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.That(field, Is.Not.Null, "RtsUnitSelectionManager.m_SelectedUnits not found");

		RtsUnitMember memberA = _a.GetComponentInChildren<RtsUnitMember>(true);
		RtsUnitMember memberB = _b.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(memberA, Is.Not.Null, "first selected unit has no RtsUnitMember");
		Assert.That(memberB, Is.Not.Null, "second selected unit has no RtsUnitMember");

		field.SetValue(_manager, new List<RtsUnitMember>(2) { memberA, memberB });
	}

	private static void InvokeExecuteWalkOrder(
		RtsUnitSelectionManager _manager,
		List<Vector3> _offsets,
		Vector3 _center,
		List<float> _facingAngles,
		int _waitGroup,
		RtsUnitMember.FacingArrowMode _mode,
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
			_facingAngles,
			_waitGroup,
			(RtsUnitMember.FacingArrowMode?)_mode,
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

	private static void AssertWaypointMode(
		GameObject _unit,
		RtsUnitMember.FacingArrowMode _expected,
		string _what)
	{
		RtsUnitMember member = _unit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(member, Is.Not.Null, _what + ": unit has no RtsUnitMember");

		float angle = member.GetWaypointFacing(0, out RtsUnitMember.FacingArrowMode mode);
		Assert.That(float.IsNaN(angle), Is.False, _what + ": no waypoint facing was issued");
		Assert.That(mode, Is.EqualTo(_expected), _what + $": mode={mode}, angle={angle:F1}");
	}

	private GameObject SpawnArmedWithIfak(Vector3 _position, Quaternion _rotation)
	{
		GameObject go = Object.Instantiate(m_ArmedTemplate, _position, _rotation);
		go.name = "TestFacingArmedUnitIfak";
		m_Spawned.Add(go);
		go.SetActive(true);
		Animator facingAimIfakAnimator = go.GetComponentInChildren<Animator>(true);
		if (facingAimIfakAnimator != null)
			facingAimIfakAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

		UnitSpawnLoadout loadout = BuildStarterBasedLoadout(m_ArmedTemplate);
		ItemDefinition ifak = LoadIfakForTests();
		if (ifak != null)
		{
			ItemDefinition[] bags = new ItemDefinition[loadout.BagItems.Length + 1];
			System.Array.Copy(loadout.BagItems, bags, loadout.BagItems.Length);
			bags[bags.Length - 1] = ifak;
			loadout = new UnitSpawnLoadout(
				loadout.MainHandWeapon,
				loadout.HeadItem,
				loadout.BackItem,
				bags,
				loadout.GrenadeItems,
				loadout.AmmoForMagazines,
				loadout.RoundsPerMagazine,
				loadout.LoadMagazineIntoWeapon);
		}

		ConfigureLikeSpawner(go, UnitTeamId.Player, loadout);
		return go;
	}

	private static ItemDefinition LoadIfakForTests()
	{
#if UNITY_EDITOR
		return UnityEditor.AssetDatabase.LoadAssetAtPath<ItemDefinition>(
			"Assets/GameData/Inventory/Medical/Item_IFAK.asset");
#else
		return null;
#endif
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

	private void DestroyTarget()
	{
		if (m_Target != null)
			Object.Destroy(m_Target);
		m_Target = null;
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

	private static float GetBarrelYaw(GameObject _unit)
	{
		Transform body = _unit.transform;
		UnitEquipment equipment = _unit.GetComponentInChildren<UnitEquipment>(true);
		if (UnitHorizontalFacingUtility.TryGetBodyBarrelYawOffset(
			    body,
			    equipment,
			    out float offset))
			return body.eulerAngles.y + offset;
		return body.eulerAngles.y;
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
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
				yield return null;
				elapsed += Time.deltaTime;
			}
		}

		Assert.That(ok, Is.True, "timeout waiting: " + _what);
	}
}
