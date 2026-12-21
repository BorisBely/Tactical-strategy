using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

[Category("Long")]
public sealed class CampSquadStagingPreviewPlayModeTests
{
	private const string c_ScenePath = "Assets/Scenes/BaseCamp.unity";
	private const string c_CatalogPath = "Assets/GameData/Catalogs/GameDataCatalog.asset";

	private string m_TempRoot;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		LogAssert.ignoreFailingMessages = true;
		ProfileRecoveryState.Reset();
		if (GameProfileService.Instance != null)
		{
			Object.Destroy(GameProfileService.Instance.gameObject);
			yield return null;
		}

		m_TempRoot = Path.Combine(
			Path.GetTempPath(),
			"MyProject001_CampSquadStagingPreviewTests",
			System.Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(m_TempRoot);
		CampMissionPrepProfileBridge.ProfileRootOverrideForTests = m_TempRoot;
		Assert.That(AssetDatabase.LoadAssetAtPath<GameDataCatalog>(c_CatalogPath), Is.Not.Null);

		yield return LoadCampScene();
	}

	[UnityTearDown]
	public IEnumerator TearDown()
	{
		if (MissionPrepScreenBindings.Instance != null)
			MissionPrepScreenBindings.Instance.SetMissionPrepWindowOpen(false);
		if (InventoryScreenBindings.Instance != null)
			InventoryScreenBindings.Instance.SetInventoryWindowOpen(false);

		CampMissionPrepProfileBridge.ProfileRootOverrideForTests = null;
		ProfileRecoveryState.Reset();
		LogAssert.ignoreFailingMessages = false;
		yield return DestroySceneAndServices();
		try
		{
			if (!string.IsNullOrWhiteSpace(m_TempRoot) && Directory.Exists(m_TempRoot))
				Directory.Delete(m_TempRoot, true);
		}
		catch
		{
		}
	}

	[UnityTest]
	public IEnumerator Staging_FreeUnitsAtHomes_CreateSquadRunsToSlot_ManualOrderSticks_AssignVehicleTeleports()
	{
		CampSquadStagingService staging = Object.FindAnyObjectByType<CampSquadStagingService>(FindObjectsInactive.Include);
		CampRosterService roster = Object.FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		SquadSystem system = SquadSystem.Instance;
		Assert.That(staging, Is.Not.Null);
		Assert.That(staging.IsInitialized, Is.True);
		Assert.That(roster, Is.Not.Null);
		Assert.That(system, Is.Not.Null);
		Assert.That(system.IsCampMode, Is.True);
		Assert.That(system.Rules.MaxSquads, Is.EqualTo(SquadRulesConfig.CampMaxSquads));
		Assert.That(Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include), Is.Null,
			"Camp SquadSystem must not create the battle overlay.");
		Assert.That(system.Repository.Count, Is.EqualTo(0));
		Assert.That(roster.Units.Count, Is.EqualTo(24));
		Assert.That(roster.Vehicles.Count, Is.EqualTo(3));

		Assert.That(staging.HomeAssignments.Count, Is.EqualTo(24));
		var homeMarkers = new Dictionary<int, Vector3>();
		CampHomeMarker[] markers = Object.FindObjectsByType<CampHomeMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		for (int i = 0; i < markers.Length; i++)
			homeMarkers[markers[i].Index] = markers[i].transform.position;

		var freeUnitsByGroup = new Dictionary<int, int>();
		for (int i = 0; i < staging.HomeAssignments.Count; i++)
		{
			CampHomeAssignment assignment = staging.HomeAssignments[i];
			Assert.That(assignment.AtHome, Is.True, "All units are free in a fresh camp profile.");
			Assert.That(homeMarkers.ContainsKey(assignment.HomeIndex), Is.True);
			freeUnitsByGroup.TryGetValue(assignment.GroupIndex, out int count);
			freeUnitsByGroup[assignment.GroupIndex] = count + 1;
			Assert.That(UnitPersistentId.TryResolve(assignment.UnitId, out GameObject unitRoot), Is.True);
			float planar = PlanarDistance(unitRoot.transform.position, homeMarkers[assignment.HomeIndex]);
			Assert.That(planar, Is.LessThanOrEqualTo(0.35f),
				$"Free unit {assignment.UnitId} must stand at its home marker.");
		}

		foreach (KeyValuePair<int, int> pair in freeUnitsByGroup)
			Assert.That(pair.Value, Is.InRange(2, 4), "Free units must be grouped 2-4 at homes.");

		UnitId unitId = PickFreeUnitClosestToPad(staging, roster, 0);
		Assert.That(unitId.IsEmpty, Is.False);
		Assert.That(UnitPersistentId.TryResolve(unitId, out GameObject movingUnit), Is.True);
		RtsUnitMember member = movingUnit.GetComponentInChildren<RtsUnitMember>(true);
		UnitNavLocomotionDriver driver = movingUnit.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		Assert.That(member, Is.Not.Null);
		Assert.That(driver, Is.Not.Null);

		SquadOperationResult createResult = system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new List<UnitId> { unitId }));
		Assert.That(createResult.IsSuccess, Is.True);
		Assert.That(createResult.AffectedSquads.Count, Is.EqualTo(1));
		SquadId squadId = createResult.AffectedSquads[0];
		SquadDefinition squad = system.Repository.GetSquad(squadId);
		int padIndex = CampSquadLayoutSolver.PadIndexForSquadNumber(squad.DisplayNumber);
		Vector3 slotPosition = CampSquadLayoutSolver.ResolveUnitSlotPosition(padIndex, 0, 1);

		yield return new WaitForSecondsRealtime(0.7f);
		Assert.That(driver.CurrentMoveTier, Is.EqualTo(UnitNavLocomotionDriver.MoveTier.Run),
			"Newly created squad unit must run to its slot.");

		float deadline = Time.realtimeSinceStartup + 30f;
		while (Time.realtimeSinceStartup < deadline)
		{
			if (PlanarDistance(movingUnit.transform.position, slotPosition) < 0.45f
			    && Vector3.Dot(movingUnit.transform.forward, Vector3.forward) > 0.95f)
				break;
			yield return null;
		}

		Assert.That(PlanarDistance(movingUnit.transform.position, slotPosition), Is.LessThan(0.75f),
			"Unit must arrive at its centered pad slot.");
		Assert.That(Vector3.Dot(movingUnit.transform.forward, Vector3.forward), Is.GreaterThan(0.95f),
			"Unit must turn to the pad front after arrival.");

		Vector3 manualTarget = slotPosition + new Vector3(0f, 0f, 2.5f);
		Vector3 beforeManual = movingUnit.transform.position;
		member.SetDestinationDirect(manualTarget, UnitClickToMove.MoveTier.Walk);
		member.IssueMoveOrder(manualTarget, UnitClickToMove.MoveTier.Walk);
		yield return new WaitForSecondsRealtime(1.2f);
		Assert.That(PlanarDistance(movingUnit.transform.position, beforeManual), Is.GreaterThan(0.25f),
			"Manual order must move the unit away from its slot.");
		Vector3 afterManual = movingUnit.transform.position;
		yield return new WaitForSecondsRealtime(0.5f);
		Assert.That(PlanarDistance(movingUnit.transform.position, slotPosition), Is.GreaterThan(0.25f),
			"Staging must not pull a manually moved unit back while idle.");
		Assert.That(PlanarDistance(movingUnit.transform.position, afterManual), Is.GreaterThan(0.01f),
			"Unit must keep following the manual order.");

		GameObject vehicleRoot = roster.Vehicles[0];
		VehicleId vehicleId = VehiclePersistentId.EnsureFor(vehicleRoot);
		Assert.That(vehicleId.IsEmpty, Is.False);
		SquadOperationResult assignResult = system.Commands.Execute(
			SquadOperationRequest.AssignVehicle(squadId, vehicleId));
		Assert.That(assignResult.IsSuccess, Is.True);
		Vector3 padVehiclePosition = CampSquadLayoutSolver.ResolveVehicleSlotPosition(padIndex);
		Quaternion padVehicleRotation = CampSquadLayoutSolver.ResolveVehicleSlotRotation(padIndex);
		Assert.That(Vector3.Distance(vehicleRoot.transform.position, padVehiclePosition), Is.LessThan(0.5f),
			"Assigned vehicle must teleport to the squad pad vehicle slot.");
		Assert.That(Mathf.Abs(Mathf.DeltaAngle(vehicleRoot.transform.eulerAngles.y, padVehicleRotation.eulerAngles.y)),
			Is.LessThan(1f));
		Rigidbody vehicleBody = vehicleRoot.GetComponentInChildren<Rigidbody>(true);
		if (vehicleBody != null)
		{
			Assert.That(vehicleBody.linearVelocity.magnitude, Is.LessThan(0.2f));
			Assert.That(vehicleBody.angularVelocity.magnitude, Is.LessThan(0.2f));
		}

		SquadOperationResult unassignResult = system.Commands.Execute(
			SquadOperationRequest.UnassignVehicle(squadId));
		Assert.That(unassignResult.IsSuccess, Is.True);
		Vector3 parkingPosition = CampSquadLayoutSolver.ResolveParkingPosition(0);
		Assert.That(Vector3.Distance(vehicleRoot.transform.position, parkingPosition), Is.LessThan(0.5f),
			"Unassigned vehicle must teleport back to its parking slot.");
	}

	[UnityTest]
	public IEnumerator Staging_AddUnit_ExistingSpreadAndTurn_NewcomerArrives_AllRecheckFacing()
	{
		CampSquadStagingService staging = Object.FindAnyObjectByType<CampSquadStagingService>(FindObjectsInactive.Include);
		CampRosterService roster = Object.FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		SquadSystem system = SquadSystem.Instance;
		Assert.That(staging, Is.Not.Null);
		Assert.That(roster, Is.Not.Null);
		Assert.That(system, Is.Not.Null);

		var excluded = new HashSet<UnitId>();
		UnitId firstId = PickFreeUnitClosestToPad(staging, roster, 0, excluded);
		excluded.Add(firstId);
		UnitId secondId = PickFreeUnitClosestToPad(staging, roster, 0, excluded);
		excluded.Add(secondId);
		UnitId newcomerId = PickFreeUnitClosestToPad(staging, roster, 0, excluded);
		Assert.That(firstId.IsEmpty, Is.False);
		Assert.That(secondId.IsEmpty, Is.False);
		Assert.That(newcomerId.IsEmpty, Is.False);

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new List<UnitId> { firstId, secondId })).IsSuccess, Is.True);
		SquadId squadId = system.Repository.Order[0];
		SquadDefinition squad = system.Repository.GetSquad(squadId);
		int padIndex = CampSquadLayoutSolver.PadIndexForSquadNumber(squad.DisplayNumber);
		yield return WaitForUnitAtSquadSlot(firstId, padIndex, 0, 2, 30f, "initial first");
		yield return WaitForUnitAtSquadSlot(secondId, padIndex, 1, 2, 30f, "initial second");

		Assert.That(UnitPersistentId.TryResolve(firstId, out GameObject firstRoot), Is.True);
		Assert.That(UnitPersistentId.TryResolve(secondId, out GameObject secondRoot), Is.True);
		Assert.That(UnitPersistentId.TryResolve(newcomerId, out GameObject newcomerRoot), Is.True);
		RtsUnitMember firstMember = firstRoot.GetComponentInChildren<RtsUnitMember>(true);
		RtsUnitMember secondMember = secondRoot.GetComponentInChildren<RtsUnitMember>(true);
		RtsUnitMember newcomerMember = newcomerRoot.GetComponentInChildren<RtsUnitMember>(true);
		NavMeshAgent firstAgent = firstRoot.GetComponentInChildren<NavMeshAgent>(true);
		NavMeshAgent secondAgent = secondRoot.GetComponentInChildren<NavMeshAgent>(true);
		Assert.That(firstMember, Is.Not.Null);
		Assert.That(secondMember, Is.Not.Null);
		Assert.That(newcomerMember, Is.Not.Null);
		Assert.That(firstAgent, Is.Not.Null);
		Assert.That(secondAgent, Is.Not.Null);

		Vector3 newcomerHomePosition = newcomerRoot.transform.position;

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.MoveUnits(new List<UnitId> { newcomerId }, squadId)).IsSuccess, Is.True);

		Vector3 firstNewSlot = CampSquadLayoutSolver.ResolveUnitSlotPosition(padIndex, 0, 3);
		Vector3 secondNewSlot = CampSquadLayoutSolver.ResolveUnitSlotPosition(padIndex, 1, 3);
		Assert.That(PlanarDistance(firstAgent.destination, firstNewSlot), Is.LessThan(0.2f),
			"Existing squad member 1 must start spreading immediately.");
		Assert.That(PlanarDistance(secondAgent.destination, secondNewSlot), Is.LessThan(0.2f),
			"Existing squad member 2 must start spreading immediately.");
		Assert.That(newcomerMember.HasPendingRtsCommand || newcomerMember.HasActiveDestination, Is.False,
			"Newcomer must wait until existing members free the slot.");
		Assert.That(PlanarDistance(newcomerRoot.transform.position, newcomerHomePosition), Is.LessThan(0.1f),
			"Newcomer must stay at home until existing members free the slot.");

		yield return WaitForUnitAtSquadSlot(firstId, padIndex, 0, 3, 15f, "existing first after add");
		yield return WaitForUnitAtSquadSlot(secondId, padIndex, 1, 3, 15f, "existing second after add");

		float launchDeadline = Time.realtimeSinceStartup + 1.5f;
		while (Time.realtimeSinceStartup < launchDeadline
		       && !newcomerMember.HasActiveDestination
		       && !newcomerMember.HasPendingRtsCommand
		       && PlanarDistance(newcomerRoot.transform.position, newcomerHomePosition) < 0.1f)
		{
			yield return null;
		}

		Assert.That(newcomerMember.HasActiveDestination || newcomerMember.HasPendingRtsCommand
		            || PlanarDistance(newcomerRoot.transform.position, newcomerHomePosition) >= 0.1f,
			Is.True, $"Newcomer must start after existing members free the slots. "
			        + $"home={newcomerHomePosition}, pos={newcomerRoot.transform.position}, "
			        + $"hasDest={newcomerMember.HasActiveDestination}, pending={newcomerMember.HasPendingRtsCommand}, "
			        + $"firstPos={firstRoot.transform.position}, secondPos={secondRoot.transform.position}");
		Vector3 newcomerSlot = CampSquadLayoutSolver.ResolveUnitSlotPosition(padIndex, 2, 3);
		Assert.That(PlanarDistance(newcomerRoot.transform.position, newcomerSlot), Is.GreaterThan(2f),
			"Newcomer must still be en route when the accidental turn is simulated.");

		firstRoot.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
		Assert.That(Vector3.Dot(firstRoot.transform.forward, Vector3.forward), Is.LessThan(0.1f),
			"Existing member must be sideways before the newcomer reports.");

		yield return WaitForUnitAtSquadSlot(firstId, padIndex, 0, 3, 30f, "existing first after newcomer");
		yield return WaitForUnitAtSquadSlot(secondId, padIndex, 1, 3, 30f, "existing second after newcomer");
		yield return WaitForUnitAtSquadSlot(newcomerId, padIndex, 2, 3, 30f, "newcomer");

		Assert.That(Vector3.Dot(firstRoot.transform.forward, Vector3.forward), Is.GreaterThan(0.95f),
			"Existing member must be re-faced forward after the newcomer arrives.");
	}

	[UnityTest]
	public IEnumerator Staging_ProfileSaveReload_RestoresSquadsOnPads_AndNestedSquadGetsOwnPad()
	{
		CampProfileCaptureService capture = Object.FindAnyObjectByType<CampProfileCaptureService>(FindObjectsInactive.Include);
		CampRosterService roster = Object.FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		SquadSystem system = SquadSystem.Instance;
		Assert.That(capture, Is.Not.Null);
		Assert.That(roster, Is.Not.Null);
		Assert.That(system, Is.Not.Null);

		UnitId hostUnitId = UnitPersistentId.EnsureFor(roster.Units[0]);
		UnitId guestUnitId = UnitPersistentId.EnsureFor(roster.Units[1]);
		VehicleId vehicleId = VehiclePersistentId.EnsureFor(roster.Vehicles[0].gameObject);
		Assert.That(system.Commands.Execute(SquadOperationRequest.CreateSquad(new List<UnitId> { hostUnitId })).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(SquadOperationRequest.CreateSquad(new List<UnitId> { guestUnitId })).IsSuccess, Is.True);
		SquadId hostSquadId = system.Repository.Order[0];
		SquadId guestSquadId = system.Repository.Order[1];
		Assert.That(system.Commands.Execute(SquadOperationRequest.AssignVehicle(hostSquadId, vehicleId)).IsSuccess, Is.True);
		SquadOperationResult attachResult = system.Commands.Execute(
			SquadOperationRequest.AttachTransport(hostSquadId, guestSquadId));
		Assert.That(attachResult.IsSuccess, Is.True);
		Assert.That(capture.SaveNow(), Is.True);
		ProfileSaveData profile = GameProfileService.Instance.ActiveProfile;
		Assert.That(profile.squads, Is.Not.Null);
		Assert.That(profile.squads.squads.Count, Is.EqualTo(2));
		Assert.That(profile.squads.squads[0].passengerSquadId, Is.EqualTo(guestSquadId.ToString()));
		Assert.That(profile.squads.squads[1].transportHostSquadId, Is.EqualTo(hostSquadId.ToString()));
		Assert.That(profile.squads.squads[0].vehicleId, Is.EqualTo(vehicleId.ToString()));

		SquadDefinition hostBefore = system.Repository.GetSquad(hostSquadId);
		SquadDefinition guestBefore = system.Repository.GetSquad(guestSquadId);
		int hostDisplay = hostBefore.DisplayNumber;
		int guestDisplay = guestBefore.DisplayNumber;

		yield return DestroySceneAndServices();
		if (GameProfileService.Instance != null)
			Object.Destroy(GameProfileService.Instance.gameObject);
		yield return null;
		yield return LoadCampScene();

		system = SquadSystem.Instance;
		CampSquadStagingService staging = Object.FindAnyObjectByType<CampSquadStagingService>(FindObjectsInactive.Include);
		roster = Object.FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		Assert.That(staging, Is.Not.Null);
		Assert.That(roster, Is.Not.Null);
		Assert.That(system, Is.Not.Null);
		Assert.That(system.Repository.Count, Is.EqualTo(2));

		SquadDefinition host = system.Repository.GetSquad(hostSquadId);
		SquadDefinition guest = system.Repository.GetSquad(guestSquadId);
		Assert.That(host, Is.Not.Null);
		Assert.That(guest, Is.Not.Null);
		Assert.That(host.DisplayNumber, Is.EqualTo(hostDisplay));
		Assert.That(guest.DisplayNumber, Is.EqualTo(guestDisplay));
		Assert.That(host.AssignedVehicle, Is.EqualTo(vehicleId));
		Assert.That(host.PassengerSquadId, Is.EqualTo(guestSquadId));
		Assert.That(guest.TransportHostSquadId, Is.EqualTo(hostSquadId));
		Assert.That(guest.AssignedVehicle.HasValue, Is.False);

		AssertUnitAtSquadSlot(hostUnitId, hostDisplay, 0, 1);
		AssertUnitAtSquadSlot(guestUnitId, guestDisplay, 0, 1);

		GameObject vehicleRoot = roster.Vehicles[0];
		int hostPadIndex = CampSquadLayoutSolver.PadIndexForSquadNumber(hostDisplay);
		Assert.That(Vector3.Distance(
				vehicleRoot.transform.position,
				CampSquadLayoutSolver.ResolveVehicleSlotPosition(hostPadIndex)),
			Is.LessThan(0.5f), "Assigned vehicle must be restored at the host pad.");

		CampHomeAssignment hostHome;
		CampHomeAssignment guestHome;
		Assert.That(staging.TryGetHomeAssignment(hostUnitId, out hostHome), Is.True);
		Assert.That(staging.TryGetHomeAssignment(guestUnitId, out guestHome), Is.True);
		Assert.That(hostHome.AtHome, Is.False);
		Assert.That(guestHome.AtHome, Is.False);

		int freeAtHome = 0;
		var freeByGroup = new Dictionary<int, int>();
		for (int i = 0; i < staging.HomeAssignments.Count; i++)
		{
			CampHomeAssignment assignment = staging.HomeAssignments[i];
			if (!assignment.AtHome)
				continue;

			freeAtHome++;
			freeByGroup.TryGetValue(assignment.GroupIndex, out int count);
			freeByGroup[assignment.GroupIndex] = count + 1;
			Assert.That(UnitPersistentId.TryResolve(assignment.UnitId, out GameObject freeRoot), Is.True);
			CampHomeMarker[] markers = Object.FindObjectsByType<CampHomeMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
			for (int m = 0; m < markers.Length; m++)
			{
				if (markers[m].Index != assignment.HomeIndex)
					continue;
				Assert.That(PlanarDistance(freeRoot.transform.position, markers[m].transform.position),
					Is.LessThanOrEqualTo(0.35f));
				break;
			}
		}

		Assert.That(freeAtHome, Is.EqualTo(22));
		foreach (KeyValuePair<int, int> pair in freeByGroup)
			Assert.That(pair.Value, Is.InRange(2, 4));
	}

	[UnityTest]
	public IEnumerator Board_NineSquads_BlocksCreateButtonAndDropPreview_AndReleasesAfterDisband()
	{
		MissionPrepScreenBindings bindings = MissionPrepScreenBindings.Instance;
		CampRosterService roster = Object.FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		SquadSystem system = SquadSystem.Instance;
		Assert.That(bindings, Is.Not.Null);
		Assert.That(roster, Is.Not.Null);
		Assert.That(system, Is.Not.Null);

		bindings.SetMissionPrepWindowOpen(true);
		yield return null;
		yield return null;

		MissionPrepSquadBoardController board = Object.FindAnyObjectByType<MissionPrepSquadBoardController>(FindObjectsInactive.Include);
		Assert.That(board, Is.Not.Null);
		Assert.That(board.IsInitialized, Is.True);

		for (int i = 0; i < 9; i++)
		{
			SquadOperationResult result = system.Commands.Execute(
				SquadOperationRequest.CreateSquad(new List<UnitId>()));
			Assert.That(result.IsSuccess, Is.True, $"Squad {i + 1} must be allowed.");
		}

		board.RefreshBoard();
		yield return null;
		Button createButton = FindButtonByName(board, "CreateSquadCard");
		Assert.That(createButton, Is.Not.Null);
		Assert.That(createButton.interactable, Is.False, "Create squad button must be disabled at 9 squads.");
		MissionPrepSquadBoardDropZone createZone = createButton.GetComponent<MissionPrepSquadBoardDropZone>();
		Assert.That(createZone, Is.Not.Null);
		UnitId unitId = UnitPersistentId.EnsureFor(roster.Units[0]);
		Assert.That(createZone.PreviewUnitState(unitId), Is.EqualTo(SquadDropPreviewState.Invalid),
			"Drop-to-create zone must reject drops at 9 squads.");

		board.CreateSquadDraft();
		Assert.That(system.Repository.Count, Is.EqualTo(9), "UI create must not add a tenth squad.");
		SquadOperationResult tenth = system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new List<UnitId>()));
		Assert.That(tenth.IsSuccess, Is.False);
		Assert.That(tenth.Validation.HasCode(SquadValidationCode.SquadLimitExceeded), Is.True);

		SquadId firstSquad = system.Repository.Order[0];
		Assert.That(system.Commands.Execute(SquadOperationRequest.DisbandSquad(firstSquad)).IsSuccess, Is.True);
		board.RefreshBoard();
		yield return null;
		createButton = FindButtonByName(board, "CreateSquadCard");
		Assert.That(createButton, Is.Not.Null);
		Assert.That(createButton.interactable, Is.True);
		createZone = createButton.GetComponent<MissionPrepSquadBoardDropZone>();
		Assert.That(createZone.PreviewUnitState(unitId), Is.Not.EqualTo(SquadDropPreviewState.Invalid));
	}

	[UnityTest]
	public IEnumerator Camera_DoubleClickFramesPadUnitAndParking_NoMoveOnSingleClick_ReleasesOnClose()
	{
		MissionPrepScreenBindings bindings = MissionPrepScreenBindings.Instance;
		CampRosterService roster = Object.FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		SquadSystem system = SquadSystem.Instance;
		CampCameraDirector director = Object.FindAnyObjectByType<CampCameraDirector>(FindObjectsInactive.Include);
		RtsSceneFlyCameraController rtsCamera = Object.FindAnyObjectByType<RtsSceneFlyCameraController>(FindObjectsInactive.Include);
		Camera camera = director != null ? director.GetComponent<Camera>() : null;
		Assert.That(bindings, Is.Not.Null);
		Assert.That(roster, Is.Not.Null);
		Assert.That(system, Is.Not.Null);
		Assert.That(director, Is.Not.Null);
		Assert.That(rtsCamera, Is.Not.Null);
		Assert.That(camera, Is.Not.Null);
		Assert.That(CampSquadPreviewBridge.Instance, Is.Not.Null);

		Vector3 initialCameraPosition = camera.transform.position;
		Quaternion initialCameraRotation = camera.transform.rotation;

		bindings.SetMissionPrepWindowOpen(true);
		yield return null;
		yield return null;
		Assert.That(director.IsActive, Is.False, "Opening U must not start camera preview without double click.");
		Assert.That(camera.transform.position, Is.EqualTo(initialCameraPosition));
		Assert.That(Quaternion.Angle(camera.transform.rotation, initialCameraRotation), Is.LessThan(0.1f));

		UnitId firstUnitId = UnitPersistentId.EnsureFor(roster.Units[0]);
		UnitId secondUnitId = UnitPersistentId.EnsureFor(roster.Units[1]);
		VehicleId vehicleId = VehiclePersistentId.EnsureFor(roster.Vehicles[0].gameObject);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new List<UnitId> { firstUnitId, secondUnitId })).IsSuccess, Is.True);
		SquadId squadId = system.Repository.Order[0];
		SquadDefinition squad = system.Repository.GetSquad(squadId);
		int padIndex = CampSquadLayoutSolver.PadIndexForSquadNumber(squad.DisplayNumber);
		Assert.That(system.Commands.Execute(SquadOperationRequest.AssignVehicle(squadId, vehicleId)).IsSuccess, Is.True);

		MissionPrepSquadBoardController board = Object.FindAnyObjectByType<MissionPrepSquadBoardController>(FindObjectsInactive.Include);
		Assert.That(board, Is.Not.Null);
		board.RefreshBoard();
		yield return null;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		Button cardButton = cardRoot.GetComponent<Button>();
		Assert.That(cardButton, Is.Not.Null);

		cardButton.onClick.Invoke();
		yield return null;
		Assert.That(director.IsActive, Is.False, "Single click must not move/focus the camera.");
		Assert.That(Vector3.Distance(camera.transform.position, initialCameraPosition), Is.LessThan(0.01f));
		yield return new WaitForSecondsRealtime(0.35f);

		cardButton.onClick.Invoke();
		cardButton.onClick.Invoke();
		yield return null;
		Assert.That(director.IsActive, Is.True);
		Assert.That(director.Kind, Is.EqualTo(CampCameraDirector.FocusKind.SquadPad));
		Assert.That(director.FocusedPadIndex, Is.EqualTo(padIndex));

		yield return new WaitForSecondsRealtime(1.6f);
		Assert.That(director.IsTransitioning, Is.False);
		CampSquadPadMarker padMarker = FindPadMarker(padIndex);
		Assert.That(padMarker, Is.Not.Null);
		Bounds padBounds = CampCameraFrameSolver.ResolvePadReservedBounds(padMarker);
		AssertBoundsInFreeStrip(camera, padBounds, "squad pad");

		Vector3 settledPosition = camera.transform.position;
		Quaternion settledRotation = camera.transform.rotation;
		yield return new WaitForSecondsRealtime(0.45f);
		Assert.That(Vector3.Distance(camera.transform.position, settledPosition), Is.LessThan(0.001f),
			"Squad frame must stay still while units run.");
		Assert.That(Quaternion.Angle(camera.transform.rotation, settledRotation), Is.LessThan(0.05f),
			"Squad frame must not auto-orbit.");

		Button unitButton = FindUnitButtonInCard(cardRoot);
		Assert.That(unitButton, Is.Not.Null);
		unitButton.onClick.Invoke();
		unitButton.onClick.Invoke();
		yield return null;
		Assert.That(director.Kind, Is.EqualTo(CampCameraDirector.FocusKind.Unit));
		Assert.That(director.FocusedUnit, Is.Not.Null);
		Assert.That(director.CurrentFrame.Yaw, Is.EqualTo(CampCameraFrameSolver.DefaultYawDegrees).Within(0.01f),
			"Squad -> unit transition must preserve yaw.");
		Assert.That(director.CurrentFrame.Pitch, Is.EqualTo(CampCameraFrameSolver.DefaultPitchDegrees).Within(0.01f),
			"Squad -> unit transition must preserve pitch.");

		yield return new WaitForSecondsRealtime(1.2f);
		GameObject focusedUnit = director.FocusedUnit;
		Vector3 unitAnchor = focusedUnit.transform.position + Vector3.up * CampCameraFrameSolver.UnitAnchorHeight;
		Vector3 unitViewport = camera.WorldToViewportPoint(unitAnchor);
		Assert.That(unitViewport.z, Is.GreaterThan(0f));
		Assert.That(unitViewport.x, Is.InRange(CampCameraFrameSolver.FreeViewportLeft, 1f));
		Assert.That(unitViewport.y, Is.InRange(0f, 1f));
		Assert.That(director.IsFollowingUnit, Is.True);

		Vector3 cameraBeforeMove = camera.transform.position;
		RtsUnitMember focusedMember = focusedUnit.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(focusedMember, Is.Not.Null);
		Vector3 moveTarget = focusedUnit.transform.position + new Vector3(0f, 0f, 2f);
		focusedMember.SetDestinationDirect(moveTarget, UnitClickToMove.MoveTier.Walk);
		focusedMember.IssueMoveOrder(moveTarget, UnitClickToMove.MoveTier.Walk);
		yield return new WaitForSecondsRealtime(1.0f);
		Assert.That(director.IsActive, Is.True);
		Assert.That(director.IsFollowingUnit, Is.True);
		Assert.That(Vector3.Distance(camera.transform.position, cameraBeforeMove), Is.GreaterThan(0.05f),
			"Unit frame must follow the moving unit.");

		cardButton.onClick.Invoke();
		cardButton.onClick.Invoke();
		yield return null;
		Assert.That(director.Kind, Is.EqualTo(CampCameraDirector.FocusKind.SquadPad));
		yield return new WaitForSecondsRealtime(1.4f);
		Assert.That(director.Kind, Is.EqualTo(CampCameraDirector.FocusKind.SquadPad));
		Assert.That(Vector3.Distance(camera.transform.position, settledPosition), Is.LessThan(0.05f),
			"Returning to pad must restore the same saved pad frame.");
		Assert.That(Quaternion.Angle(camera.transform.rotation, settledRotation), Is.LessThan(0.5f));

		VehicleId freeVehicleId = VehiclePersistentId.EnsureFor(roster.Vehicles[1].gameObject);
		Assert.That(CampSquadPreviewBridge.Instance.RequestParkingVehicle(freeVehicleId), Is.True);
		yield return new WaitForSecondsRealtime(1.2f);
		Assert.That(director.Kind, Is.EqualTo(CampCameraDirector.FocusKind.ParkingSlot));
		Assert.That(director.FocusedParkingSlot, Is.EqualTo(1));
		Bounds parkingBounds = CampCameraFrameSolver.ResolveParkingBounds(
			CampSquadLayoutSolver.ResolveParkingPosition(1));
		AssertBoundsInFreeStrip(camera, parkingBounds, "parking slot");

		Vector3 cameraBeforeClose = camera.transform.position;
		Quaternion rotationBeforeClose = camera.transform.rotation;
		bindings.SetMissionPrepWindowOpen(false);
		yield return null;
		yield return null;
		Assert.That(director.IsActive, Is.False);
		Assert.That(rtsCamera.enabled, Is.True);
		Assert.That(Vector3.Distance(camera.transform.position, cameraBeforeClose), Is.LessThan(0.05f),
			"Closing U must release focus without a camera jump.");
		Assert.That(Quaternion.Angle(camera.transform.rotation, rotationBeforeClose), Is.LessThan(0.5f));

		bindings.SetMissionPrepWindowOpen(true);
		yield return null;
		yield return null;
		Assert.That(director.IsActive, Is.False, "Reopening U must not restore preview without double click.");
	}

	private static IEnumerator LoadCampScene()
	{
		SceneManager.LoadScene(c_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;
		CampMissionPrepProfileBridge bridge = Object.FindAnyObjectByType<CampMissionPrepProfileBridge>(FindObjectsInactive.Include);
		Assert.That(bridge, Is.Not.Null);
		for (int i = 0; i < 180 && !bridge.IsInitialized; i++)
			yield return null;
		Assert.That(bridge.IsInitialized, Is.True, "BaseCamp profile bridge did not initialize.");
		CampSquadStagingService staging = Object.FindAnyObjectByType<CampSquadStagingService>(FindObjectsInactive.Include);
		Assert.That(staging, Is.Not.Null);
		for (int i = 0; i < 60 && !staging.IsInitialized; i++)
			yield return null;
		Assert.That(staging.IsInitialized, Is.True, "Camp squad staging service did not initialize.");
		yield return null;
	}

	private static IEnumerator DestroySceneAndServices()
	{
		if (GameProfileService.Instance != null)
			Object.Destroy(GameProfileService.Instance.gameObject);
		yield return null;
		Scene scene = SceneManager.GetActiveScene();
		if (scene.IsValid() && scene.isLoaded)
		{
			GameObject[] roots = scene.GetRootGameObjects();
			for (int i = 0; i < roots.Length; i++)
			{
				if (roots[i] != null)
					Object.Destroy(roots[i]);
			}
		}

		yield return null;
	}

	private static UnitId PickFreeUnitClosestToPad(
		CampSquadStagingService _staging,
		CampRosterService _roster,
		int _padIndex,
		HashSet<UnitId> _excluded = null)
	{
		Vector3 padRowCenter = CampSquadLayoutSolver.ResolveUnitRowCenter(_padIndex);
		UnitId bestId = UnitId.Empty;
		float bestDistance = float.MaxValue;
		for (int i = 0; i < _staging.HomeAssignments.Count; i++)
		{
			CampHomeAssignment assignment = _staging.HomeAssignments[i];
			if (!assignment.AtHome)
				continue;
			if (_excluded != null && _excluded.Contains(assignment.UnitId))
				continue;
			if (!UnitPersistentId.TryResolve(assignment.UnitId, out GameObject unitRoot) || unitRoot == null)
				continue;

			float distance = PlanarDistance(unitRoot.transform.position, padRowCenter);
			if (distance < bestDistance)
			{
				bestDistance = distance;
				bestId = assignment.UnitId;
			}
		}

		return bestId;
	}

	private static IEnumerator WaitForUnitAtSquadSlot(
		UnitId _unitId,
		int _padIndex,
		int _slotIndex,
		int _unitCount,
		float _timeoutSeconds,
		string _label)
	{
		Assert.That(UnitPersistentId.TryResolve(_unitId, out GameObject unitRoot), Is.True);
		Assert.That(unitRoot, Is.Not.Null);
		RtsUnitMember member = unitRoot.GetComponentInChildren<RtsUnitMember>(true);
		NavMeshAgent agent = unitRoot.GetComponentInChildren<NavMeshAgent>(true);
		Assert.That(member, Is.Not.Null);

		Vector3 expected = CampSquadLayoutSolver.ResolveUnitSlotPosition(_padIndex, _slotIndex, _unitCount);
		float deadline = Time.realtimeSinceStartup + _timeoutSeconds;
		while (Time.realtimeSinceStartup < deadline)
		{
			if (PlanarDistance(unitRoot.transform.position, expected) < 0.4f
			    && Vector3.Dot(unitRoot.transform.forward, Vector3.forward) > 0.95f
			    && !member.HasActiveDestination
			    && !member.HasQueuedCommands
			    && !member.HasPendingRtsCommand
			    && !member.HasWantedFacing
			    && !member.IsRotatingToRouteFacing
			    && (agent == null || agent.velocity.sqrMagnitude < 0.05f))
			{
				yield break;
			}

			yield return null;
		}

		Assert.Fail($"{_label}: unit {_unitId} did not settle at slot {_slotIndex} "
		            + $"(pos={unitRoot.transform.position}, expected={expected}, "
		            + $"dist={PlanarDistance(unitRoot.transform.position, expected):F2}, "
		            + $"dot={Vector3.Dot(unitRoot.transform.forward, Vector3.forward):F2}, "
		            + $"hasDest={member.HasActiveDestination}, queued={member.HasQueuedCommands}, "
		            + $"pending={member.HasPendingRtsCommand}, wanted={member.HasWantedFacing}, "
		            + $"rotating={member.IsRotatingToRouteFacing}, "
		            + $"agent={(agent != null ? $"vel={agent.velocity}, hasPath={agent.hasPath}, pathPending={agent.pathPending}, rem={agent.remainingDistance}, stopped={agent.isStopped}" : "null")})");
	}

	private static void AssertUnitAtSquadSlot(UnitId _unitId, int _displayNumber, int _slotIndex, int _unitCount)
	{
		Assert.That(UnitPersistentId.TryResolve(_unitId, out GameObject unitRoot), Is.True);
		Assert.That(unitRoot, Is.Not.Null);
		int padIndex = CampSquadLayoutSolver.PadIndexForSquadNumber(_displayNumber);
		Vector3 expected = CampSquadLayoutSolver.ResolveUnitSlotPosition(padIndex, _slotIndex, _unitCount);
		Assert.That(PlanarDistance(unitRoot.transform.position, expected), Is.LessThan(0.5f),
			$"Unit {_unitId} must be immediately restored at pad {padIndex} slot {_slotIndex}.");
		Assert.That(Vector3.Dot(unitRoot.transform.forward, Vector3.forward), Is.GreaterThan(0.95f),
			"Restored squad unit must face pad front.");
	}

	private static Button FindButtonByName(Component _root, string _name)
	{
		Button[] buttons = _root.GetComponentsInChildren<Button>(true);
		for (int i = 0; i < buttons.Length; i++)
		{
			if (buttons[i] != null && buttons[i].gameObject.name == _name)
				return buttons[i];
		}

		return null;
	}

	private static Button FindUnitButtonInCard(RectTransform _cardRoot)
	{
		Button[] buttons = _cardRoot.GetComponentsInChildren<Button>(true);
		for (int i = 0; i < buttons.Length; i++)
		{
			if (buttons[i] != null && buttons[i].gameObject.name == "UnitButton")
				return buttons[i];
		}

		return null;
	}

	private static CampSquadPadMarker FindPadMarker(int _padIndex)
	{
		CampSquadPadMarker[] markers = Object.FindObjectsByType<CampSquadPadMarker>(
			FindObjectsInactive.Include,
			FindObjectsSortMode.None);
		for (int i = 0; i < markers.Length; i++)
		{
			if (markers[i] != null && markers[i].PadIndex == _padIndex)
				return markers[i];
		}

		return null;
	}

	private static void AssertBoundsInFreeStrip(Camera _camera, Bounds _bounds, string _label)
	{
		Vector3 min = _bounds.min;
		Vector3 max = _bounds.max;
		for (int cornerIndex = 0; cornerIndex < 8; cornerIndex++)
		{
			Vector3 corner = new Vector3(
				(cornerIndex & 1) == 0 ? min.x : max.x,
				(cornerIndex & 2) == 0 ? min.y : max.y,
				(cornerIndex & 4) == 0 ? min.z : max.z);
			Vector3 viewport = _camera.WorldToViewportPoint(corner);
			Assert.That(viewport.z, Is.GreaterThan(0f), $"{_label} corner {cornerIndex} must be in front of the camera.");
			Assert.That(viewport.x, Is.GreaterThanOrEqualTo(CampCameraFrameSolver.FreeViewportLeft - 0.005f),
				$"{_label} corner {cornerIndex} must stay inside the right free strip (x={viewport.x}).");
			Assert.That(viewport.x, Is.LessThanOrEqualTo(1f),
				$"{_label} corner {cornerIndex} must stay on screen (x={viewport.x}).");
			Assert.That(viewport.y, Is.InRange(-0.02f, 1.02f),
				$"{_label} corner {cornerIndex} must stay on screen (y={viewport.y}).");
		}
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		_a.y = 0f;
		_b.y = 0f;
		return Vector3.Distance(_a, _b);
	}
}
