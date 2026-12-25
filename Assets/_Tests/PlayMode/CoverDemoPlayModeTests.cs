using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// Stage 2 cover demo PlayMode checks in CoverTestArena: new slot path flag, slot contract on the
/// map, hover ghosts (one/two units, different weapons), Hide layer, cache, idle zero work,
/// no RMB cover orders, no gameplay components on ghosts.
/// </summary>
[Category("Long")]
public sealed class CoverDemoPlayModeTests
{
	private const string c_ScenePath = "Assets/Scenes/Tests/CoverTestArena.unity";

	private InputTestFixture m_Input;
	private Keyboard m_Keyboard;
	private Mouse m_Mouse;
	private CoverTestArenaController m_Controller;
	private CoverDemoController m_Demo;
	private RtsUnitSelectionManager m_Selection;
	private TacticalWorld m_World;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		LogAssert.ignoreFailingMessages = true;
		EscapeInputRouter.ClearLayersForTests();
		m_Input = new InputTestFixture();
		m_Input.Setup();
		m_Keyboard = InputSystem.AddDevice<Keyboard>();
		m_Mouse = InputSystem.AddDevice<Mouse>();

		SceneManager.LoadScene(c_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;
		yield return null;

		m_Controller = Object.FindAnyObjectByType<CoverTestArenaController>();
		m_Selection = RtsUnitSelectionManager.Instance;
		m_World = TacticalWorld.Find(null);
		Assert.That(m_Controller, Is.Not.Null, "CoverTestArenaController missing");
		Assert.That(m_Selection, Is.Not.Null, "RtsUnitSelectionManager missing");
		Assert.That(m_World, Is.Not.Null, "TacticalWorld missing");

		for (int i = 0; i < 30; i++)
		{
			m_Demo = m_Controller.CoverDemo;
			if (m_Demo != null && m_Demo.IsInitialized)
				break;
			yield return null;
		}

		Assert.That(m_Demo, Is.Not.Null, "CoverDemoController missing");
		Assert.That(m_Demo.IsInitialized, Is.True, "CoverDemoController not initialized");
	}

	[UnityTearDown]
	public IEnumerator TearDown()
	{
		if (m_Demo != null)
			m_Demo.ClearPreview();
		EscapeInputRouter.ClearLayersForTests();
		m_Input?.TearDown();
		m_Input = null;
		m_Keyboard = null;
		m_Mouse = null;
		LogAssert.ignoreFailingMessages = false;
		yield return null;
	}

	[UnityTest]
	public IEnumerator Boot_DemoEnablesNewCoverSlots_NoGhosts_NoSelection_HideLayerOff()
	{
		Assert.That(m_World.UseNewCoverSlots, Is.True, "demo arena enables UseNewCoverSlots");
		Assert.That(m_World.CoverSlots, Is.Not.Null);
		Assert.That(m_World.CoverSlotRegistry, Is.Not.Null);
		Assert.That(m_World.CoverAssignments, Is.Not.Null);
		Assert.That(m_World.CoverSlots.GeometryVersion, Is.EqualTo(m_World.GeometryVersion));
		Assert.That(m_World.ZoneCount, Is.GreaterThan(0));
		Assert.That(m_Demo.ActiveGhostCount, Is.EqualTo(0));
		Assert.That(m_Demo.GhostCreatedCount, Is.EqualTo(0));
		Assert.That(m_Demo.HideLayerEnabled, Is.False, "Hide layer is off by default");
		Assert.That(m_Demo.DemoEnabled, Is.True);
		Assert.That(m_Selection.SelectedUnitCount, Is.EqualTo(0), "arena boot keeps no selected arena unit");
		yield return null;
	}

	[UnityTest]
	public IEnumerator ArenaSlots_CoverAllPeekKinds_AndAreOnNavMesh()
	{
		List<CoverSlot> slots = LoadSlots();
		Assert.That(slots.Count, Is.GreaterThan(200), "arena must resolve a substantial slot set");
		int crouchOver = 0;
		int overTop = 0;
		int sideLeft = 0;
		int sideRight = 0;
		int window = 0;
		int direct = 0;
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			Assert.That(slot.IsFallback, Is.False, "CopyAllSlots returns real slots only");
			Assert.That(slot.Capacity, Is.GreaterThanOrEqualTo(1));
			Assert.That(slot.SlotOrdinal, Is.GreaterThanOrEqualTo(0));
			Assert.That(slot.SlotOrdinal, Is.LessThan(slot.Capacity));
			Assert.That(slot.Hide.Exposure, Is.EqualTo(CoverExposure.Hidden));
			Assert.That(slot.Hide.Stance, Is.EqualTo(CoverStance.Crouch));
			Assert.That(slot.Peek.Position.y, Is.EqualTo(0f).Within(0.05f));
			Assert.That(Mathf.Abs(slot.Peek.Position.x), Is.LessThanOrEqualTo(ArenaCoverSpec.ArenaPlayableHalfX + 0.5f));
			Assert.That(Mathf.Abs(slot.Peek.Position.z), Is.LessThanOrEqualTo(ArenaCoverSpec.ArenaPlayableHalfZ + 0.5f));
			Assert.That(NavMesh.SamplePosition(slot.Peek.Position, out _, 0.6f, NavMesh.AllAreas), Is.True,
				"slot peek position must be on NavMesh: " + slot.Peek.Position);
			switch (slot.Peek.Kind)
			{
				case CoverPeekKind.CrouchOver: crouchOver++; break;
				case CoverPeekKind.OverTop: overTop++; break;
				case CoverPeekKind.SideLeft: sideLeft++; break;
				case CoverPeekKind.SideRight: sideRight++; break;
				case CoverPeekKind.Window: window++; break;
				case CoverPeekKind.DirectStanding: direct++; break;
			}
		}

		Debug.Log("[CoverDemo] slots=" + slots.Count + " crouchOver=" + crouchOver + " overTop=" + overTop +
			" sideL=" + sideLeft + " sideR=" + sideRight + " window=" + window + " direct=" + direct);
		Assert.That(crouchOver, Is.GreaterThan(0), "CrouchOver slots expected on low cover");
		Assert.That(overTop, Is.GreaterThan(0), "OverTop slots expected on standing cover");
		Assert.That(sideLeft + sideRight, Is.GreaterThan(0), "side peek slots expected on corners/tall walls");
		Assert.That(window, Is.GreaterThan(0), "Window slots expected");
		Assert.That(direct, Is.GreaterThan(0), "Opening (DirectStanding) slots expected");
		yield return null;
	}

	[UnityTest]
	public IEnumerator Hover_OnePlayer_ShowsGhostAtPeekSlot_CachesRepeat_AndClearsAway()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;

		CoverSlot target = FindStableSlot(CoverPeekKind.CrouchOver, 1);
		RtsUnitMember selected = GetSingleSelectedMember();
		Assert.That(selected, Is.Not.Null, "spawn selects the first arena player");
		int unitId = selected.GetEntityId().GetHashCode();
		PlaceUnitNear(selected, target.Peek.Position + (-target.Facing) * 1.0f);

		bool shown = m_Demo.EvaluateHover(target.Peek.Position);
		Assert.That(shown, Is.True, "hover near a cover slot with a selected unit must show a ghost");
		Assert.That(m_Demo.LastResultCount, Is.EqualTo(1));
		CoverAssignmentResult result = m_Demo.Results[0];
		Assert.That(result.HasSlot, Is.True);
		Assert.That(result.IsFallback, Is.False);
		Assert.That(result.UnitId, Is.EqualTo(unitId));
		Assert.That(result.Slot.Peek.Kind, Is.EqualTo(CoverPeekKind.CrouchOver));
		Assert.That(m_Demo.ActiveGhostCount, Is.EqualTo(1));

		UnitCoverGhostVisual ghost = m_Demo.Ghosts.ActiveVisuals[0];
		Assert.That(ghost.Root, Is.Not.Null);
		Assert.That(ghost.Root.activeSelf, Is.True);
		Assert.That(Vector3.Distance(ghost.LastPosition, result.Slot.Peek.Position), Is.LessThan(0.01f));
		Assert.That(ghost.LastPeekKind, Is.EqualTo(result.Slot.Peek.Kind));
		Assert.That(ghost.LastStance, Is.EqualTo(result.Slot.Peek.Stance));
		Assert.That(ghost.HideApplied, Is.False);
		Assert.That(ghost.Root.layer, Is.EqualTo(2), "ghost layer is excluded from selection/physics");
		AssertNoGameplayComponents(ghost.Root);
		Assert.That(ghost.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length, Is.GreaterThan(0),
			"ghost must keep the unit's visual renderers");

		Assert.That(m_World.CoverSlotRegistry.GetState(result.SlotId, Time.time), Is.EqualTo(CoverSlotState.Preview));
		Assert.That(m_World.CoverSlotRegistry.TryGetOwner(result.SlotId, Time.time, out int owner, out CoverSlotState ownerState), Is.True);
		Assert.That(owner, Is.EqualTo(unitId));
		Assert.That(ownerState, Is.EqualTo(CoverSlotState.Preview));

		int evalBefore = m_Demo.HoverEvaluationCount;
		int queryBefore = m_Demo.HoverQueryCount;
		int cacheBefore = m_Demo.HoverCacheHitCount;
		int createdBefore = m_Demo.GhostCreatedCount;
		Vector3 point = target.Peek.Position;
		long heapBefore = System.GC.GetTotalMemory(false);
		m_Demo.EvaluateHover(point);
		long heapAfter = System.GC.GetTotalMemory(false);
		Assert.That(m_Demo.HoverEvaluationCount, Is.EqualTo(evalBefore), "same-point hover must reuse the cached preview");
		Assert.That(m_Demo.HoverQueryCount, Is.EqualTo(queryBefore));
		Assert.That(m_Demo.HoverCacheHitCount, Is.EqualTo(cacheBefore + 1));
		Assert.That(m_Demo.GhostCreatedCount, Is.EqualTo(createdBefore), "ghost visual must be pooled and reused");
		Assert.That(heapAfter - heapBefore, Is.LessThanOrEqualTo(8192L), "cached hover evaluation must not grow managed heap");

		Assert.That(m_Demo.EvaluateHover(new Vector3(100f, 0f, 100f)), Is.False, "no cover near the cursor => nothing shown");
		Assert.That(m_Demo.LastResultCount, Is.EqualTo(0));
		Assert.That(m_Demo.ActiveGhostCount, Is.EqualTo(0));
		Assert.That(m_World.CoverSlotRegistry.CountState(CoverSlotState.Preview, Time.time), Is.EqualTo(0));
		Assert.That(m_World.CoverSlotRegistry.GetState(result.SlotId, Time.time), Is.EqualTo(CoverSlotState.Free));
		yield return null;
	}

	[UnityTest]
	public IEnumerator Hover_TwoUnitsWithDifferentWeapons_ProduceTwoDistinctGhosts()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;

		List<RtsUnitMember> players = GetArenaPlayers();
		Assert.That(players.Count, Is.EqualTo(10));
		RtsUnitMember first = null;
		RtsUnitMember second = null;
		for (int i = 0; i < players.Count && first == null; i++)
		{
			ItemDefinition firstWeapon = GetWeapon(players[i]);
			for (int j = i + 1; j < players.Count; j++)
			{
				ItemDefinition otherWeapon = GetWeapon(players[j]);
				if (firstWeapon == null || otherWeapon == null || firstWeapon == otherWeapon)
					continue;
				first = players[i];
				second = players[j];
				break;
			}
		}

		Assert.That(first, Is.Not.Null, "arena spawn must include units with different weapons");
		Assert.That(second, Is.Not.Null);
		m_Selection.SetSelection(new List<RtsUnitMember>(2) { first, second });
		yield return null;
		yield return null;

		CoverSlot target = FindStableSlot(CoverPeekKind.CrouchOver, 2);
		PlaceUnitNear(first, target.Peek.Position + (-target.Facing) * 1.0f);
		PlaceUnitNear(second, target.Peek.Position + (-target.Facing) * 1.3f + target.Facing * 0.2f);
		bool shown = m_Demo.EvaluateHover(target.Peek.Position);
		Assert.That(shown, Is.True);
		Assert.That(m_Demo.LastResultCount, Is.EqualTo(2), "each selected unit gets its own assignment");
		Assert.That(m_Demo.Results[0].HasSlot, Is.True);
		Assert.That(m_Demo.Results[1].HasSlot, Is.True);
		Assert.That(m_Demo.Results[0].SlotId, Is.Not.EqualTo(m_Demo.Results[1].SlotId));
		Assert.That(m_Demo.ActiveGhostCount, Is.EqualTo(2), "one ghost per selected unit");
		Assert.That(m_Demo.Results[0].ZoneId, Is.EqualTo(target.ZoneId), "both units stay on the target cover side");
		Assert.That(m_Demo.Results[1].ZoneId, Is.EqualTo(target.ZoneId), "no mixing with neighbouring covers");
		Assert.That(m_Demo.GhostCreatedCount, Is.GreaterThanOrEqualTo(2), "different weapons => separate appearance signatures");

		int firstSignature = CoverAppearanceSignature.Compute(first.gameObject).Hash;
		int secondSignature = CoverAppearanceSignature.Compute(second.gameObject).Hash;
		Assert.That(firstSignature, Is.Not.EqualTo(secondSignature));
		var hashes = new HashSet<int>();
		var expectedHashes = new HashSet<int> { firstSignature, secondSignature };
		IReadOnlyList<UnitCoverGhostVisual> active = m_Demo.Ghosts.ActiveVisuals;
		for (int i = 0; i < active.Count; i++)
		{
			UnitCoverGhostVisual ghost = active[i];
			Assert.That(ghost.Root, Is.Not.Null);
			Assert.That(ghost.Root.activeSelf, Is.True);
			AssertNoGameplayComponents(ghost.Root);
			hashes.Add(ghost.SignatureHash);
		}

		Assert.That(hashes.Count, Is.EqualTo(2), "two different weapon signatures expected");
		Assert.That(hashes.SetEquals(expectedHashes), Is.True, "ghost signatures must match the two selected units");
		yield return null;
	}

	[UnityTest]
	public IEnumerator Hover_FarUnit_GetsOrdinaryGhost_NotCoverSlot()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;
		List<CoverSlot> slots = LoadSlots();
		CoverSlot target = FindSlot(slots, CoverPeekKind.CrouchOver, 1);
		RtsUnitMember selected = GetSingleSelectedMember();
		Assert.That(selected, Is.Not.Null);
		Vector3 far = target.Peek.Position + new Vector3(0f, 0f, 15f);
		if (NavMesh.SamplePosition(far, out NavMeshHit hit, 4f, NavMesh.AllAreas))
			far = hit.position;
		selected.transform.position = far;
		Physics.SyncTransforms();
		yield return null;

		Assert.That(m_Demo.EvaluateHover(target.Peek.Position), Is.True,
			"far unit still gets a ghost at the click point");
		CoverAssignmentResult result = m_Demo.Results[0];
		Assert.That(result.HasSlot, Is.True);
		Assert.That(result.IsOrdinaryPoint, Is.True, "unit farther than 2x search radius must not line up at the wall");
		Assert.That(result.IsFallback, Is.False);
		Assert.That(m_Demo.ActiveGhostCount, Is.EqualTo(1));
		yield return null;
	}

	[UnityTest]
	public IEnumerator Hover_InteriorCover_GroupOverflow_UsesOneClickRow()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;
		List<RtsUnitMember> players = GetArenaPlayers();
		Assert.That(players.Count, Is.EqualTo(10));
		m_Selection.SetSelection(players);
		yield return null;
		yield return null;

		List<CoverSlot> slots = LoadSlots();
		CoverSlot target = default;
		bool found = false;
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			if (slot.Peek.Kind != CoverPeekKind.CrouchOver || slot.ZoneType != ProtectionZoneType.Wall || slot.Capacity != 3)
				continue;
			if (Mathf.Abs(slot.Peek.Position.x) > 20f || Mathf.Abs(slot.Peek.Position.z) > 20f)
				continue;
			target = slot;
			found = true;
			break;
		}

		Assert.That(found, Is.True, "interior low cover with 3 slots expected");
		Vector3 outward = -target.Facing;
		outward.y = 0f;
		outward.Normalize();
		Vector3 click = target.Peek.Position + outward * 1.0f;
		Vector3 lateral = Vector3.Cross(Vector3.up, outward);
		for (int i = 0; i < players.Count; i++)
		{
			Vector3 desired = click + outward * ((i % 2) * 0.6f) + lateral * ((i / 2 - 2) * 0.8f);
			PlaceUnitNear(players[i], desired);
		}

		Assert.That(m_Demo.EvaluateHover(click), Is.True);
		Assert.That(m_Demo.ActiveGhostCount, Is.EqualTo(10), "all 10 selected units get ghosts");
		int fallback = 0;
		int ordinary = 0;
		Vector3 toCover = click - target.Anchor;
		toCover.y = 0f;
		toCover.Normalize();
		for (int i = 0; i < m_Demo.Results.Count; i++)
		{
			CoverAssignmentResult result = m_Demo.Results[i];
			Assert.That(result.HasSlot, Is.True);
			if (result.IsFallback)
			{
				fallback++;
				Assert.That(result.ZoneId, Is.EqualTo(target.ZoneId), "fallback stays on the target cover side");
				Assert.That(Mathf.Abs(Vector3.Dot(Flatten(result.Slot.Peek.Position - click), toCover)), Is.LessThan(0.09f),
					"fallback is one lateral row through the click");
			}

			if (result.IsOrdinaryPoint)
				ordinary++;
		}

		Assert.That(fallback, Is.GreaterThan(0), "overflow uses one click-centered fallback row");
		Assert.That(fallback, Is.LessThanOrEqualTo(7), "one row of at most seven positions around the click");
		Assert.That(fallback + ordinary, Is.EqualTo(7), "3 cover slots + 7 click-row/ordinary positions for 10 units");
		yield return null;
	}

	[UnityTest]
	public IEnumerator HideLayerToggle_ShowsHideState_WithCrouchHideLayer()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;

		CoverSlot target = FindStableSlot(CoverPeekKind.CrouchOver, 1);
		Assert.That(target.Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouchLow), "low cover Hide uses Crouch_Hide clip");
		RtsUnitMember selected = GetSingleSelectedMember();
		Assert.That(selected, Is.Not.Null);
		PlaceUnitNear(selected, target.Peek.Position + (-target.Facing) * 1.0f);

		Assert.That(m_Demo.EvaluateHover(target.Peek.Position), Is.True);
		Assert.That(m_Demo.ActiveGhostCount, Is.EqualTo(1));
		Assert.That(m_Demo.HideLayerEnabled, Is.False);
		Assert.That(m_Demo.Ghosts.ActiveVisuals[0].HideApplied, Is.False);

		m_Demo.SetHideLayer(true);
		Assert.That(m_Demo.HideLayerEnabled, Is.True);
		Assert.That(m_Demo.ActiveGhostCount, Is.EqualTo(1));
		UnitCoverGhostVisual ghost = m_Demo.Ghosts.ActiveVisuals[0];
		Assert.That(ghost.HideApplied, Is.True);
		Assert.That(ghost.LastHidePoseId, Is.EqualTo(CoverPoseIds.HideCrouchLow));
		Assert.That(Vector3.Distance(ghost.LastPosition, target.Hide.Position), Is.LessThan(0.01f));
		Assert.That(ghost.Animator, Is.Not.Null);
		int hideLayer = ghost.Animator.GetLayerIndex(CoverHidePose.LayerName);
		Assert.That(hideLayer, Is.GreaterThanOrEqualTo(0));
		Assert.That(ghost.Animator.GetLayerWeight(hideLayer), Is.EqualTo(1f).Within(0.001f));
		Assert.That(ghost.Animator.GetLayerWeight(0), Is.EqualTo(1f).Within(0.001f), "Base Layer stays active for Hide pose");
		Assert.That(ghost.Animator.GetCurrentAnimatorStateInfo(hideLayer).IsName(CoverHidePose.StateName), Is.True,
			"ghost Hide must play the Crouch_Hide state");

		m_Demo.SetHideLayer(false);
		Assert.That(m_Demo.HideLayerEnabled, Is.False);
		Assert.That(ghost.HideApplied, Is.False);
		Assert.That(Vector3.Distance(ghost.LastPosition, target.Peek.Position), Is.LessThan(0.01f));
		Assert.That(ghost.Animator.GetLayerWeight(hideLayer), Is.EqualTo(0f).Within(0.001f), "CoverHide layer weight reset after toggle off");
		Assert.That(ghost.Animator.GetLayerWeight(0), Is.EqualTo(1f).Within(0.001f), "Base Layer weight restored after Hide toggle off");
		yield return null;
	}

	[UnityTest]
	public IEnumerator Idle_StationaryPointerAndSelection_DoesNoHoverWork()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;

		m_Input.Set(m_Mouse.position, new Vector2(Screen.width * 0.5f, Screen.height * 0.55f));
		yield return null;
		yield return null;
		yield return null;

		int eval = m_Demo.HoverEvaluationCount;
		int queries = m_Demo.HoverQueryCount;
		int cacheHits = m_Demo.HoverCacheHitCount;
		int results = m_Demo.LastResultCount;
		for (int i = 0; i < 10; i++)
			yield return null;
		Assert.That(m_Demo.HoverEvaluationCount, Is.EqualTo(eval), "stationary pointer/selection must not re-evaluate hover");
		Assert.That(m_Demo.HoverQueryCount, Is.EqualTo(queries));
		Assert.That(m_Demo.HoverCacheHitCount, Is.EqualTo(cacheHits));
		Assert.That(m_Demo.LastResultCount, Is.EqualTo(results));

		long heapBefore = System.GC.GetTotalMemory(false);
		for (int i = 0; i < 5; i++)
			m_Demo.Tick();
		long heapAfter = System.GC.GetTotalMemory(false);
		Assert.That(heapAfter - heapBefore, Is.LessThanOrEqualTo(8192L), "idle Tick early-out must not grow managed heap");
		Assert.That(m_Demo.HoverEvaluationCount, Is.EqualTo(eval));
	}

	[UnityTest]
	public IEnumerator RightMouseClick_DoesNotReserveOrOccupyCoverSlots()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;

		List<CoverSlot> slots = LoadSlots();
		CoverSlot target = FindSlot(slots, CoverPeekKind.CrouchOver, 1);
		Assert.That(m_Demo.EvaluateHover(target.Peek.Position), Is.True);
		Assert.That(m_Demo.ActiveGhostCount, Is.EqualTo(1));
		Assert.That(m_World.CoverAssignments.CommitmentCount, Is.EqualTo(0));

		Camera cam = Camera.main;
		Assert.That(cam, Is.Not.Null);
		m_Input.Set(m_Mouse.position, cam.WorldToScreenPoint(new Vector3(0f, 0f, -10f)));
		yield return null;
		m_Input.Press(m_Mouse.rightButton);
		yield return null;
		m_Input.Release(m_Mouse.rightButton);
		yield return null;
		yield return null;

		Assert.That(m_World.CoverSlotRegistry.CountState(CoverSlotState.Reserved, Time.time), Is.EqualTo(0),
			"stage 2 has no RMB cover orders: no Reserved slots");
		Assert.That(m_World.CoverSlotRegistry.CountState(CoverSlotState.Occupied, Time.time), Is.EqualTo(0));
		Assert.That(m_World.CoverAssignments.CommitmentCount, Is.EqualTo(0));
		Assert.That(m_Selection.SelectedUnitCount, Is.EqualTo(1), "RMB must not change selection");
	}

	[UnityTest]
	public IEnumerator Measure_HoverGhosts_OneTenTwentyFour()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		m_Controller.SpawnPlayers10();
		yield return null;
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;

		List<RtsUnitMember> players = GetArenaPlayers();
		Assert.That(players.Count, Is.GreaterThanOrEqualTo(24), "three player waves give 30 arena units");
		List<CoverSlot> slots = LoadSlots();
		CoverSlot target = default;
		bool found = false;
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			if (slot.Peek.Kind != CoverPeekKind.CrouchOver || slot.ZoneType != ProtectionZoneType.Wall || slot.Capacity != 3)
				continue;
			if (Mathf.Abs(slot.Peek.Position.x) > 20f || Mathf.Abs(slot.Peek.Position.z) > 20f)
				continue;
			target = slot;
			found = true;
			break;
		}

		Assert.That(found, Is.True, "interior low cover with 3 slots expected");
		Vector3 outward = -target.Facing;
		outward.y = 0f;
		outward.Normalize();
		Vector3 clickPoint = target.Peek.Position + outward * 1.0f;
		Vector3 lateral = Vector3.Cross(Vector3.up, outward);
		for (int i = 0; i < players.Count; i++)
		{
			Vector3 desired = clickPoint + outward * ((i / 7) * 0.6f) + lateral * ((i % 7 - 3) * 0.8f);
			PlaceUnitNear(players[i], desired);
		}

		Camera cam = Camera.main;
		Assert.That(cam, Is.Not.Null);
		m_Input.Set(m_Mouse.position, cam.WorldToScreenPoint(new Vector3(200f, 0f, 200f)));
		yield return null;
		yield return null;
		int[] counts = { 1, 10, 24 };
		for (int c = 0; c < counts.Length; c++)
		{
			int n = counts[c];
			var selection = new List<RtsUnitMember>(n);
			for (int i = 0; i < n; i++)
				selection.Add(players[i]);
			m_Selection.SetSelection(selection);
			yield return null;
			yield return null;
			for (int i = 0; i < n; i++)
			{
				Vector3 desired = clickPoint + outward * ((i / 7) * 0.6f) + lateral * ((i % 7 - 3) * 0.8f);
				PlaceUnitNear(players[i], desired);
			}

			m_Demo.SetHideLayer(false);
			int createdBefore = m_Demo.GhostCreatedCount;

			long totalBefore = System.GC.GetTotalMemory(false);
			var watch = System.Diagnostics.Stopwatch.StartNew();
			m_Demo.EvaluateHover(clickPoint);
			watch.Stop();
			long totalAfter = System.GC.GetTotalMemory(false);
			int createdDuring = m_Demo.GhostCreatedCount - createdBefore;
			int results = m_Demo.LastResultCount;
			int hasSlot = 0;
			int fallback = 0;
			int ordinary = 0;
			for (int i = 0; i < m_Demo.Results.Count; i++)
			{
				CoverAssignmentResult result = m_Demo.Results[i];
				if (result.HasSlot)
					hasSlot++;
				if (result.IsFallback)
					fallback++;
				if (result.IsOrdinaryPoint)
					ordinary++;
			}

			int activeGhosts = m_Demo.ActiveGhostCount;
			long cacheTotalBefore = System.GC.GetTotalMemory(false);
			m_Demo.EvaluateHover(clickPoint);
			long cacheTotalAfter = System.GC.GetTotalMemory(false);
			long cacheHeapDelta = cacheTotalAfter - cacheTotalBefore;
			Debug.Log("[CoverHoverPerf] N=" + n + " evalMs=" + watch.Elapsed.TotalMilliseconds.ToString("F2") +
				" coldHeapDelta=" + (totalAfter - totalBefore) +
				" results=" + results + " hasSlot=" + hasSlot + " fallback=" + fallback + " ordinary=" + ordinary +
				" activeGhosts=" + activeGhosts + " poolVisuals=" + m_Demo.GhostVisualCount +
				" createdDuring=" + createdDuring + " createdTotal=" + m_Demo.GhostCreatedCount +
				" cacheRepeatHeapDelta=" + cacheHeapDelta);
			Assert.That(results, Is.EqualTo(n), "every selected unit gets a result");
			Assert.That(activeGhosts, Is.EqualTo(n), "one active ghost per selected unit (slot, fallback or ordinary point)");
			Assert.That(hasSlot, Is.EqualTo(n), "every selected unit gets a position");
			for (int gi = 0; gi < m_Demo.Results.Count; gi++)
			{
				CoverAssignmentResult current = m_Demo.Results[gi];
				Assert.That(current.HasSlot, Is.True);
				for (int gj = gi + 1; gj < m_Demo.Results.Count; gj++)
				{
					Vector3 a = current.Slot.Peek.Position;
					Vector3 b = m_Demo.Results[gj].Slot.Peek.Position;
					float dx = a.x - b.x;
					float dz = a.z - b.z;
					Assert.That(Mathf.Sqrt(dx * dx + dz * dz), Is.GreaterThanOrEqualTo(0.79f),
						"ghost positions must not overlap: N=" + n);
				}
			}

			Assert.That(createdDuring, Is.GreaterThanOrEqualTo(0));
			Assert.That(cacheHeapDelta, Is.LessThanOrEqualTo(8192L), "repeat cached hover must not grow managed heap");
		}

		yield return null;
	}

	private List<CoverSlot> LoadSlots()
	{
		var slots = new List<CoverSlot>(1024);
		m_World.CoverSlots.CopyAllSlots(slots);
		return slots;
	}

	private CoverSlot FindStableSlot(CoverPeekKind _kind, int _minCapacity)
	{
		List<CoverSlot> slots = LoadSlots();
		var candidates = new List<CoverSlot>(32);
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			if (slot.IsFallback || slot.Peek.Kind != _kind || slot.Capacity < _minCapacity)
				continue;
			m_World.CoverSlots.QuerySlotsNear(slot.Peek.Position, CoverSlotSpec.HoverRadius, candidates);
			if (candidates.Count > 0 && candidates[0].SlotId == slot.SlotId)
				return slot;
		}

		Assert.Fail("No stable slot found: kind=" + _kind + " capacity>=" + _minCapacity);
		return default;
	}

	private static CoverSlot FindSlot(List<CoverSlot> _slots, CoverPeekKind _kind, int _minCapacity)
	{
		for (int i = 0; i < _slots.Count; i++)
		{
			CoverSlot slot = _slots[i];
			if (slot.Peek.Kind == _kind && slot.Capacity >= _minCapacity && !slot.IsFallback)
				return slot;
		}

		Assert.Fail("No slot found: kind=" + _kind + " capacity>=" + _minCapacity);
		return default;
	}

	private List<RtsUnitMember> GetArenaPlayers()
	{
		var result = new List<RtsUnitMember>(16);
		RtsUnitMember[] members = Object.FindObjectsByType<RtsUnitMember>(FindObjectsInactive.Exclude);
		for (int i = 0; i < members.Length; i++)
		{
			RtsUnitMember member = members[i];
			if (member == null)
				continue;
			UnitTeam team = member.GetComponent<UnitTeam>();
			if (team == null || team.Team != UnitTeamId.Player)
				continue;
			Vector3 position = member.transform.position;
			if (Mathf.Abs(position.x) > ArenaCoverSpec.ArenaPlayableHalfX ||
			    Mathf.Abs(position.z) > ArenaCoverSpec.ArenaPlayableHalfZ)
				continue;
			result.Add(member);
		}

		result.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
		return result;
	}

	private static ItemDefinition GetWeapon(RtsUnitMember _member)
	{
		UnitEquipment equipment = _member != null ? _member.GetComponentInChildren<UnitEquipment>(true) : null;
		return equipment != null ? equipment.EquippedDefinition : null;
	}

	private static RtsUnitMember GetSingleSelectedMember()
	{
		RtsUnitSelectionManager selection = RtsUnitSelectionManager.Instance;
		if (selection == null)
			return null;
		var buffer = new List<RtsUnitMember>(4);
		selection.CopyValidSelectedUnits(buffer);
		return buffer.Count == 1 ? buffer[0] : null;
	}

	private void PlaceUnitNear(RtsUnitMember _member, Vector3 _desired)
	{
		if (_member == null)
			return;
		Vector3 position = _desired;
		position.y = 0f;
		if (NavMesh.SamplePosition(position, out NavMeshHit hit, 3f, NavMesh.AllAreas))
			position = hit.position;
		_member.transform.position = position;
		Physics.SyncTransforms();
	}

	private static Vector3 Flatten(Vector3 _value)
	{
		_value.y = 0f;
		return _value;
	}

	private static void AssertNoGameplayComponents(GameObject _root)
	{
		Assert.That(_root.GetComponentsInChildren<UnitTeam>(true).Length, Is.EqualTo(0), "ghost must not have UnitTeam");
		Assert.That(_root.GetComponentsInChildren<UnitAIController>(true).Length, Is.EqualTo(0), "ghost must not have AI");
		Assert.That(_root.GetComponentsInChildren<UnitVision>(true).Length, Is.EqualTo(0), "ghost must not have vision");
		Assert.That(_root.GetComponentsInChildren<UnitHealth>(true).Length, Is.EqualTo(0), "ghost must not have health");
		Assert.That(_root.GetComponentsInChildren<NavMeshAgent>(true).Length, Is.EqualTo(0), "ghost must not have NavMeshAgent");
		Assert.That(_root.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0), "ghost must not have colliders");
		Assert.That(_root.GetComponentsInChildren<Rigidbody>(true).Length, Is.EqualTo(0), "ghost must not have rigidbodies");
		Assert.That(_root.GetComponentsInChildren<MonoBehaviour>(true).Length, Is.EqualTo(0), "ghost must not run gameplay MonoBehaviours");
		Assert.That(_root.GetComponentsInChildren<Animator>(true).Length, Is.EqualTo(1), "ghost keeps exactly one Animator for posing");
	}
}
