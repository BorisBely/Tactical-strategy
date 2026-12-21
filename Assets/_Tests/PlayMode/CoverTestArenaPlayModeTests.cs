using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// PlayMode checks for the primitive cover arena: copied UI canvas (inventory I + preset U),
/// manual 10+10 spawn buttons, RTS selection/camera, single persistent objective marker and
/// enemy approach -> defend/cover-position flow.
/// </summary>
[Category("Long")]
public sealed class CoverTestArenaPlayModeTests
{
	private const string c_ScenePath = "Assets/Scenes/Tests/CoverTestArena.unity";

	private InputTestFixture m_Input;
	private Keyboard m_Keyboard;
	private CoverTestArenaController m_Controller;
	private RtsUnitSelectionManager m_Selection;
	private InventoryScreenBindings m_InventoryBindings;
	private MissionPrepScreenBindings m_MissionBindings;
	private MissionPrepSquadSpawner m_MissionSpawner;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		LogAssert.ignoreFailingMessages = true;
		EscapeInputRouter.ClearLayersForTests();
		m_Input = new InputTestFixture();
		m_Input.Setup();
		m_Keyboard = InputSystem.AddDevice<Keyboard>();

		SceneManager.LoadScene(c_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;
		yield return null;

		m_Controller = Object.FindAnyObjectByType<CoverTestArenaController>();
		m_Selection = RtsUnitSelectionManager.Instance;
		m_InventoryBindings = InventoryScreenBindings.Instance;
		m_MissionBindings = MissionPrepScreenBindings.Instance;
		m_MissionSpawner = Object.FindAnyObjectByType<MissionPrepSquadSpawner>(FindObjectsInactive.Include);
		Assert.That(m_Controller, Is.Not.Null, "CoverTestArenaController missing in scene");
		Assert.That(m_Selection, Is.Not.Null, "RtsUnitSelectionManager missing");
		Assert.That(m_InventoryBindings, Is.Not.Null, "InventoryScreenBindings missing");
		Assert.That(m_MissionBindings, Is.Not.Null, "MissionPrepScreenBindings missing");
		Assert.That(m_MissionSpawner, Is.Not.Null, "MissionPrepSquadSpawner missing");
	}

	[UnityTearDown]
	public IEnumerator TearDown()
	{
		if (m_InventoryBindings != null && m_InventoryBindings.IsInventoryOpen)
			m_InventoryBindings.SetInventoryWindowOpen(false);
		if (m_MissionBindings != null && m_MissionBindings.IsMissionPrepOpen)
			m_MissionBindings.SetMissionPrepWindowOpen(false);
		EscapeInputRouter.ClearLayersForTests();
		m_Input?.TearDown();
		m_Input = null;
		m_Keyboard = null;
		LogAssert.ignoreFailingMessages = false;
		yield return null;
	}

	[UnityTest]
	public IEnumerator Boot_CopiesUiCanvas_SpawnsNeutrals_AndStagesPresentationRoster()
	{
		// Arena neutrals spawn on start; arena players/enemies wait for the buttons.
		for (int i = 0; i < 30 && m_Controller.NeutralSpawnCount < 20; i++)
			yield return null;
		Assert.That(m_Controller.NeutralSpawnCount, Is.EqualTo(20), "20 neutral civilians expected");
		Assert.That(m_Controller.PlayerSpawnCount, Is.EqualTo(0), "arena players must not auto-spawn");
		Assert.That(m_Controller.EnemySpawnCount, Is.EqualTo(0), "arena enemies must not auto-spawn");
		Assert.That(m_Controller.IsPickingObjective, Is.False);

		// Preset window is closed at boot; its presentation roster is lazy (spawns on U open at the staging platform).
		Assert.That(m_MissionBindings.IsMissionPrepOpen, Is.False);
		Assert.That(m_MissionSpawner.SpawnedUnits.Count, Is.EqualTo(0));
		Assert.That(m_Controller.PlayerSpawnCount, Is.EqualTo(0));
		if (m_Selection.SelectedUnitCount != 0)
		{
			List<RtsUnitMember> selectedDebug = new List<RtsUnitMember>(8);
			m_Selection.CopyValidSelectedUnits(selectedDebug);
			string details = "selectedValid=" + selectedDebug.Count;
			for (int i = 0; i < selectedDebug.Count; i++)
			{
				RtsUnitMember member = selectedDebug[i];
				UnitTeam team = member != null ? member.GetComponent<UnitTeam>() : null;
				details += " [" + (member != null ? member.name : "null") +
					" team=" + (team != null ? team.Team.ToString() : "null") +
					" pos=" + (member != null ? member.transform.position.ToString() : "null") + "]";
			}

			RtsUnitMember[] allMembers = Object.FindObjectsByType<RtsUnitMember>(FindObjectsInactive.Include, FindObjectsSortMode.None);
			details += " allMembers=" + allMembers.Length;
			for (int i = 0; i < allMembers.Length && i < 5; i++)
			{
				UnitTeam team = allMembers[i].GetComponent<UnitTeam>();
				details += " {" + allMembers[i].name + " team=" + (team != null ? team.Team.ToString() : "null") +
					" selected=" + allMembers[i].IsSelected + " pos=" + allMembers[i].transform.position + "}";
			}

			Assert.Fail("arena starts with no selected arena unit. " + details);
		}

		RtsSceneFlyCameraController flyCamera = Object.FindAnyObjectByType<RtsSceneFlyCameraController>();
		Assert.That(flyCamera, Is.Not.Null, "RTS fly camera missing");
		Assert.That(flyCamera.GetComponent<Camera>(), Is.Not.Null);
		Assert.That(m_Selection.GroundPanel, Is.Not.Null, "copied ground inventory panel missing");
		Assert.That(m_Selection.CharacterInventoryPanel, Is.Not.Null, "copied unit inventory panel missing");
	}

	[UnityTest]
	public IEnumerator SpawnButtons_SpawnTenPerClick_SelectAndOrderArenaUnits()
	{
		int count = m_Controller.SpawnPlayers10();
		yield return null;
		Assert.That(count, Is.EqualTo(10));
		Assert.That(m_Controller.PlayerSpawnCount, Is.EqualTo(10));
		Assert.That(m_Selection.SelectedUnitCount, Is.EqualTo(1), "first spawned arena player must be selected");
		RtsUnitMember selected = GetFirstSelectedMember();
		Assert.That(selected, Is.Not.Null);
		Assert.That(selected.transform.position.z, Is.GreaterThan(-30f), "selected unit must be an arena unit, not staging");

		count = m_Controller.SpawnPlayers10();
		yield return null;
		Assert.That(count, Is.EqualTo(10));
		Assert.That(m_Controller.PlayerSpawnCount, Is.EqualTo(20));

		count = m_Controller.SpawnEnemies10();
		yield return null;
		Assert.That(count, Is.EqualTo(10));
		Assert.That(m_Controller.EnemySpawnCount, Is.EqualTo(10));
		count = m_Controller.SpawnEnemies10();
		yield return null;
		Assert.That(count, Is.EqualTo(10));
		Assert.That(m_Controller.EnemySpawnCount, Is.EqualTo(20));

		yield return null;
		yield return null;
		List<UnitTeam> teams = new List<UnitTeam>(64);
		UnitTeam.CopyActive(teams);
		int arenaPlayers = 0;
		int arenaEnemies = 0;
		for (int i = 0; i < teams.Count; i++)
		{
			UnitTeam team = teams[i];
			if (team == null)
				continue;
			Vector3 position = team.transform.position;
			if (Mathf.Abs(position.x) > 31f || Mathf.Abs(position.z) > 21f)
				continue;
			UnitAIController ai = team.GetComponent<UnitAIController>();
			Assert.That(ai, Is.Not.Null, "spawned unit has no AI controller");
			if (team.Team == UnitTeamId.Player)
			{
				arenaPlayers++;
				Assert.That(ai.ControlMode, Is.EqualTo(UnitAIControlMode.Player));
			}
			else if (team.Team == UnitTeamId.Enemy)
			{
				arenaEnemies++;
				Assert.That(ai.ControlMode, Is.EqualTo(UnitAIControlMode.Enemy));
				Assert.That(ai.CurrentState, Is.Not.EqualTo(UnitAIState.Attack),
					"enemies must not auto-attack the arena center on spawn");
			}
		}

		Assert.That(arenaPlayers, Is.EqualTo(20));
		Assert.That(arenaEnemies, Is.EqualTo(20));

		// RTS order path on the selected arena player. RTS commands are delivered after the
		// unit reaction delay (0.32-0.5 s), so wait by realtime rather than by frame count.
		selected = GetFirstSelectedMember();
		var group = new List<RtsUnitMember>(1) { selected };
		int ordered = m_Selection.IssueGroupMove(group, new Vector3(0f, 0f, -10f), UnitClickToMove.MoveTier.Walk, false);
		Assert.That(ordered, Is.EqualTo(1));
		UnitNavLocomotionDriver driver = selected.GetComponent<UnitNavLocomotionDriver>();
		Assert.That(driver, Is.Not.Null);
		yield return WaitUntilRealtime(
			() => driver.HasMoveIntent,
			2f,
			"RTS move order did not reach locomotion driver");
	}

	[UnityTest]
	public IEnumerator Objective_IsSinglePersistentMarker_EnemiesApproachThenDefendCover()
	{
		m_Controller.SpawnEnemies10();
		yield return null;
		yield return null;

		m_Controller.SetPickObjectiveMode(true);
		Assert.That(m_Selection.InputBlocked, Is.True, "picking objective must block RTS selection input");
		m_Controller.SetPickObjectiveMode(false);
		Assert.That(m_Selection.InputBlocked, Is.False);

		// Enemy markers sit on z=14 (x=-13.5..13.5 step 3) with ±1.5 m spawn jitter, so every
		// enemy spawns 12+ m away from (0,0,0): all ten must actually travel into the 3.5 m
		// capture radius before they can switch to defense.
		Vector3 point = new Vector3(0f, 0f, 0f);
		Assert.That(m_Controller.SetObjectivePoint(point), Is.True);
		yield return null;
		Assert.That(m_Controller.HasObjective, Is.True);
		Assert.That(CountObjectiveMarkers(), Is.EqualTo(1), "exactly one persistent objective marker expected");
		Assert.That(CountMarkerColliders(), Is.EqualTo(0), "objective marker must not create cover/colliders");
		Assert.That(m_Controller.ApproachingEnemyCount, Is.EqualTo(10),
			"all enemies must approach the objective; none may defend on spawn");
		Assert.That(m_Controller.DefendingEnemyCount, Is.EqualTo(0),
			"no enemy may defend before actually reaching the objective");
		Assert.That(CountArenaEnemies(UnitAIState.Attack, false), Is.EqualTo(10),
			"approaching enemies must have the zone cover gate disabled");

		// Marker persists until replaced; at least three enemies must travel into the capture
		// radius and switch to defense with the zone cover gate enabled.
		float deadline = Time.realtimeSinceStartup + 30f;
		while (Time.realtimeSinceStartup < deadline && m_Controller.DefendingEnemyCount < 3)
			yield return null;
		Assert.That(m_Controller.DefendingEnemyCount, Is.GreaterThanOrEqualTo(3),
			"enemies did not reach the objective and switch to defense. " + DescribeEnemies(m_Controller));
		Assert.That(m_Controller.ApproachingEnemyCount + m_Controller.DefendingEnemyCount, Is.EqualTo(10));
		Assert.That(CountObjectiveMarkers(), Is.EqualTo(1));
		Assert.That(CountArenaEnemies(UnitAIState.Defense, true), Is.EqualTo(m_Controller.DefendingEnemyCount),
			"every defender must enable the zone cover gate");
		Assert.That(CountArenaEnemies(UnitAIState.Attack, false), Is.EqualTo(m_Controller.ApproachingEnemyCount),
			"every approaching enemy must keep the zone cover gate disabled");

		// Re-issuing the objective moves the single marker and resets the approach.
		Vector3 newPoint = new Vector3(0f, 0f, -12f);
		Assert.That(m_Controller.SetObjectivePoint(newPoint), Is.True);
		yield return null;
		Assert.That(CountObjectiveMarkers(), Is.EqualTo(1), "only one objective marker may exist");
		Transform marker = FindObjectiveMarker();
		Assert.That(marker, Is.Not.Null);
		Assert.That(marker.position.x, Is.EqualTo(newPoint.x).Within(1.0f));
		Assert.That(marker.position.z, Is.EqualTo(newPoint.z).Within(4.0f));
		Assert.That(m_Controller.ApproachingEnemyCount + m_Controller.DefendingEnemyCount, Is.EqualTo(10));
		Assert.That(m_Controller.ApproachingEnemyCount, Is.EqualTo(10),
			"enemies must re-approach after the objective moved to the opposite side");
		Assert.That(m_Controller.DefendingEnemyCount, Is.EqualTo(0),
			"no defender may remain after the objective moved");
		Assert.That(CountArenaEnemies(UnitAIState.Attack, false), Is.EqualTo(10),
			"all enemies must re-enter approach with the zone cover gate disabled");

		m_Controller.ClearObjective();
		yield return null;
		Assert.That(m_Controller.HasObjective, Is.False);
		Assert.That(CountObjectiveMarkers(), Is.EqualTo(0));
	}

	[UnityTest]
	public IEnumerator InventoryWindow_OpensOnI_AndEditsSelectedUnitInventory()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		RtsUnitMember selected = GetFirstSelectedMember();
		Assert.That(selected, Is.Not.Null);
		CharacterInventory inventory = selected.GetComponentInChildren<CharacterInventory>(true);
		Assert.That(inventory, Is.Not.Null);
		Assert.That(m_InventoryBindings.IsInventoryOpen, Is.False);

		yield return TapKey(m_Keyboard.iKey);
		Assert.That(m_InventoryBindings.IsInventoryOpen, Is.True, "I must open the copied inventory window");

		InventoryPanelView panel = m_Selection.CharacterInventoryPanel;
		Assert.That(panel, Is.Not.Null);
		Assert.That(panel.Slots.Count, Is.GreaterThanOrEqualTo(3), "unit inventory panel has no equipment/bag slots");
		InventorySlotView mainHandSlot = panel.Slots.Count > 0 ? panel.Slots[0] : null;
		Assert.That(mainHandSlot, Is.Not.Null);
		Assert.That(mainHandSlot.HasItem, Is.True, "main hand equipment slot is empty");
		Assert.That(inventory.HasMainHandEquipment, Is.True);

		// Inline weapon modification UI works on the live inventory.
		RuntimeInventoryModificationCoordinator coordinator = RuntimeInventoryModificationCoordinator.Instance;
		Assert.That(coordinator, Is.Not.Null);
		int rowsBefore = panel.SlotsContainerTransform != null ? panel.SlotsContainerTransform.childCount : 0;
		bool expanded = coordinator.TryToggleModificationPanel(mainHandSlot);
		yield return null;
		Assert.That(expanded, Is.True, "main hand weapon must support inline modification rows");
		int rowsAfter = panel.SlotsContainerTransform != null ? panel.SlotsContainerTransform.childCount : 0;
		Assert.That(rowsAfter, Is.GreaterThan(rowsBefore), "inline modification rows were not built");
		coordinator.TryToggleModificationPanel(mainHandSlot);
		yield return null;

		// Live inventory edit via the same entry point as slot double-click: unequip main hand -> bag, then re-equip.
		InventorySlotRuntimeData weaponData = mainHandSlot.Data;
		Assert.That(m_Selection.TryEquipFromCharacterBagDoubleClick(mainHandSlot), Is.True, "unequip main hand failed");
		yield return null;
		Assert.That(inventory.HasMainHandEquipment, Is.False, "main hand must be unequipped in live inventory");
		Assert.That(panel.Slots.Count, Is.GreaterThanOrEqualTo(3));

		InventorySlotView bagWeaponSlot = FindBagSlotByDefinition(panel, weaponData.Definition, 3);
		Assert.That(bagWeaponSlot, Is.Not.Null, "unequipped weapon missing from bag UI");
		Assert.That(m_Selection.TryEquipFromCharacterBagDoubleClick(bagWeaponSlot), Is.True, "re-equip main hand failed");
		yield return null;
		Assert.That(inventory.HasMainHandEquipment, Is.True, "main hand must be equipped again");

		yield return TapKey(m_Keyboard.iKey);
		Assert.That(m_InventoryBindings.IsInventoryOpen, Is.False, "I must close the inventory window");
	}

	[UnityTest]
	public IEnumerator PresetWindow_OpensOnU_UsesCopiedMissionPrepCanvas()
	{
		Assert.That(m_MissionBindings.IsMissionPrepOpen, Is.False);
		yield return TapKey(m_Keyboard.uKey);
		Assert.That(m_MissionBindings.IsMissionPrepOpen, Is.True, "U must open the copied mission prep/preset window");

		MissionPrepScreenController controller = Object.FindAnyObjectByType<MissionPrepScreenController>(FindObjectsInactive.Include);
		Assert.That(controller, Is.Not.Null);
		Assert.That(controller.enabled, Is.True);
		Assert.That(controller.PresetInventoryPanel, Is.Not.Null);
		Assert.That(controller.AvailableEquipmentPanel, Is.Not.Null);
		Assert.That(Object.FindAnyObjectByType<MissionPrepSquadBoardController>(FindObjectsInactive.Include), Is.Not.Null);

		// Opening the window lazily spawns the presentation roster (24 units + 3 vehicles) on the isolated staging platform.
		for (int i = 0; i < 120 && (!m_MissionSpawner.IsPresentationReady || m_MissionSpawner.SpawnedVehicles.Count < 3); i++)
			yield return null;
		Assert.That(m_MissionSpawner.IsPresentationReady, Is.True, "mission prep presentation roster did not initialize");
		Assert.That(m_MissionSpawner.SpawnedUnits.Count, Is.EqualTo(24));
		Assert.That(m_MissionSpawner.SpawnedVehicles.Count, Is.EqualTo(3));
		for (int i = 0; i < m_MissionSpawner.SpawnedUnits.Count; i++)
		{
			GameObject unit = m_MissionSpawner.SpawnedUnits[i];
			Assert.That(unit, Is.Not.Null);
			Assert.That(unit.transform.position.z, Is.LessThan(-700f), "presentation unit spawned inside arena");
		}

		Assert.That(m_Controller.PlayerSpawnCount, Is.EqualTo(0), "staged presentation roster must not count as arena players");

		yield return TapKey(m_Keyboard.uKey);
		Assert.That(m_MissionBindings.IsMissionPrepOpen, Is.False, "U must close the mission prep/preset window");
	}

	private IEnumerator TapKey(UnityEngine.InputSystem.Controls.ButtonControl _key)
	{
		m_Input.Press(_key);
		yield return null;
		m_Input.Release(_key);
		yield return null;
		yield return null;
	}

	private static IEnumerator WaitUntilRealtime(System.Func<bool> _condition, float _timeoutSeconds, string _failure)
	{
		float deadline = Time.realtimeSinceStartup + _timeoutSeconds;
		while (Time.realtimeSinceStartup < deadline)
		{
			if (_condition())
				yield break;
			yield return null;
		}

		Assert.Fail(_failure);
	}

	private static RtsUnitMember GetFirstSelectedMember()
	{
		RtsUnitSelectionManager selection = RtsUnitSelectionManager.Instance;
		if (selection == null)
			return null;
		List<RtsUnitMember> buffer = new List<RtsUnitMember>(8);
		selection.CopyValidSelectedUnits(buffer);
		return buffer.Count > 0 ? buffer[0] : null;
	}

	private static int CountObjectiveMarkers()
	{
		int count = 0;
		Transform[] transforms = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
		for (int i = 0; i < transforms.Length; i++)
		{
			if (transforms[i] != null && transforms[i].name == "EnemyObjectiveMarker")
				count++;
		}

		return count;
	}

	private static Transform FindObjectiveMarker()
	{
		Transform[] transforms = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
		for (int i = 0; i < transforms.Length; i++)
		{
			if (transforms[i] != null && transforms[i].name == "EnemyObjectiveMarker")
				return transforms[i];
		}

		return null;
	}

	private static int CountMarkerColliders()
	{
		Transform marker = FindObjectiveMarker();
		return marker != null ? marker.GetComponentsInChildren<Collider>(true).Length : 0;
	}

	private static int CountArenaEnemies(UnitAIState _state, bool _zoneCoverGateEnabled)
	{
		int count = 0;
		List<UnitTeam> teams = new List<UnitTeam>(64);
		UnitTeam.CopyActive(teams);
		for (int i = 0; i < teams.Count; i++)
		{
			UnitTeam team = teams[i];
			if (team == null || team.Team != UnitTeamId.Enemy)
				continue;
			Vector3 position = team.transform.position;
			if (Mathf.Abs(position.x) > 31f || Mathf.Abs(position.z) > 21f)
				continue;
			UnitAIController ai = team.GetComponent<UnitAIController>();
			if (ai == null)
				continue;
			if (ai.CurrentState == _state && ai.ZoneTacticalCoverEnabled == _zoneCoverGateEnabled)
				count++;
		}

		return count;
	}

	private static string DescribeEnemies(CoverTestArenaController _controller)
	{
		string text = "tracked(approach=" + _controller.ApproachingEnemyCount + ", defend=" + _controller.DefendingEnemyCount + ")";
		List<UnitTeam> teams = new List<UnitTeam>(64);
		UnitTeam.CopyActive(teams);
		for (int i = 0; i < teams.Count; i++)
		{
			UnitTeam team = teams[i];
			if (team == null || team.Team != UnitTeamId.Enemy)
				continue;
			Vector3 position = team.transform.position;
			if (Mathf.Abs(position.x) > 31f || Mathf.Abs(position.z) > 21f)
				continue;
			UnitAIController ai = team.GetComponent<UnitAIController>();
			if (ai == null)
				continue;
			text += " [" + ai.CurrentState + " pos=" + position.ToString("F1") +
				" zoneGate=" + ai.ZoneTacticalCoverEnabled +
				" readyZone=" + ai.HasReadyZoneTacticalDestination +
				" zoneReq=" + ai.IsZoneTacticalRequest +
				" reached=" + ai.TacticalDestinationReached + "]";
		}

		return text;
	}

	private static InventorySlotView FindBagSlotByDefinition(InventoryPanelView _panel, ItemDefinition _definition, int _leadingSlots)
	{
		if (_panel == null || _definition == null)
			return null;
		for (int i = _leadingSlots; i < _panel.Slots.Count; i++)
		{
			InventorySlotView slot = _panel.Slots[i];
			if (slot != null && slot.HasItem && slot.Data.Definition == _definition)
				return slot;
		}

		for (int i = 0; i < _panel.Slots.Count; i++)
		{
			InventorySlotView slot = _panel.Slots[i];
			if (slot != null && slot.HasItem && slot.Data.Definition == _definition)
				return slot;
		}

		return null;
	}
}
