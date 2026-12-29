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
	public IEnumerator Arena_RuntimeClusters_GroupMultiZoneCornerCovers()
	{
		List<CoverSlot> slots = LoadSlots();
		var zonesByCluster = new Dictionary<int, HashSet<int>>();
		bool cornerClusterFound = false;
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			if (slot.ClusterId <= 0)
				continue;
			if (!zonesByCluster.TryGetValue(slot.ClusterId, out HashSet<int> zones))
			{
				zones = new HashSet<int>();
				zonesByCluster[slot.ClusterId] = zones;
			}
			zones.Add(slot.ZoneId);
			if (slot.ZoneType == ProtectionZoneType.Corner)
				cornerClusterFound = true;
		}

		Assert.That(cornerClusterFound, Is.True, "arena corner slots must belong to a runtime cover cluster");
		int multiZoneClusters = 0;
		bool multiZoneCornerCluster = false;
		foreach (KeyValuePair<int, HashSet<int>> pair in zonesByCluster)
		{
			if (pair.Value.Count < 2)
				continue;
			multiZoneClusters++;
		}

		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			if (slot.ZoneType != ProtectionZoneType.Corner || slot.ClusterId <= 0)
				continue;
			if (zonesByCluster.TryGetValue(slot.ClusterId, out HashSet<int> zones) && zones.Count >= 2)
			{
				multiZoneCornerCluster = true;
				break;
			}
		}

		Assert.That(multiZoneClusters, Is.GreaterThan(0), "physical multi-zone covers must share a cluster id");
		Assert.That(multiZoneCornerCluster, Is.True, "a corner piece with several zones must be one cover cluster");
		yield return null;
	}

	[UnityTest]
	public IEnumerator ArenaSlots_CoverAllPeekKinds_AndAreOnNavMesh()
	{
		List<CoverSlot> slots = LoadSlots();
		Assert.That(slots.Count, Is.GreaterThan(200), "arena must resolve a substantial slot set");
		int secondCover = 0;
		int overTop = 0;
		int sideLeft = 0;
		int sideRight = 0;
		int window = 0;
		int direct = 0;
		int openingSideSlots = 0;
		int openingCenteredSlots = 0;
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			bool openingLike = slot.ZoneType == ProtectionZoneType.Opening || slot.ZoneType == ProtectionZoneType.Window;
			if (openingLike && (slot.Peek.Kind == CoverPeekKind.SideLeft || slot.Peek.Kind == CoverPeekKind.SideRight))
				openingSideSlots++;
			if (openingLike && (slot.Peek.Kind == CoverPeekKind.DirectStanding || slot.Peek.Kind == CoverPeekKind.Window))
				openingCenteredSlots++;
			Assert.That(slot.SlotId, Is.GreaterThan(0), "CopyAllSlots returns real slots only");
			Assert.That(slot.Capacity, Is.GreaterThanOrEqualTo(1));
			Assert.That(slot.SlotOrdinal, Is.GreaterThanOrEqualTo(0));
			Assert.That(slot.SlotOrdinal, Is.LessThan(slot.Capacity));
			Assert.That(slot.Hide.Exposure, Is.EqualTo(CoverExposure.Hidden));
			Assert.That(slot.Hide.Stance, Is.EqualTo(CoverStance.Crouch));
			Assert.That(slot.Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouch), "ordinary crouch hide for every slot");
			Assert.That(slot.Peek.Position.y, Is.EqualTo(0f).Within(0.05f));
			Assert.That(Mathf.Abs(slot.Peek.Position.x), Is.LessThanOrEqualTo(ArenaCoverSpec.ArenaPlayableHalfX + 0.5f));
			Assert.That(Mathf.Abs(slot.Peek.Position.z), Is.LessThanOrEqualTo(ArenaCoverSpec.ArenaPlayableHalfZ + 0.5f));
			Assert.That(NavMesh.SamplePosition(slot.Peek.Position, out _, 0.6f, NavMesh.AllAreas), Is.True,
				"slot peek position must be on NavMesh: " + slot.Peek.Position);
			if (slot.Peek.Kind == CoverPeekKind.DirectStanding)
			{
				Assert.That(slot.Peek.Stance, Is.EqualTo(CoverStance.Standing));
				Assert.That(slot.Peek.PoseId, Is.EqualTo(CoverPoseIds.DirectStanding));
			}
			switch (slot.Peek.Kind)
			{
				case CoverPeekKind.OverTop: overTop++; break;
				case CoverPeekKind.SideLeft: sideLeft++; break;
				case CoverPeekKind.SideRight: sideRight++; break;
				case CoverPeekKind.Window: window++; break;
				case CoverPeekKind.DirectStanding: direct++; break;
			}
			if (IsSecondCoverSlot(slot))
				secondCover++;
		}

		Debug.Log("[CoverDemo] slots=" + slots.Count + " secondCover=" + secondCover +
			" overTop=" + overTop + " sideL=" + sideLeft + " sideR=" + sideRight + " window=" + window + " direct=" + direct);
		Assert.That(secondCover, Is.GreaterThan(0), "second cover (1.25) default peek is DirectStanding");
		Assert.That(overTop, Is.GreaterThan(0), "OverTop slots expected on standing cover");
		Assert.That(sideLeft + sideRight, Is.GreaterThan(0), "side peek slots expected on corners/tall walls");
		Assert.That(openingSideSlots, Is.GreaterThan(0), "doors/windows must expose side-jamb slots");
		Assert.That(openingCenteredSlots, Is.Zero, "centered Opening/Window slots are retired");
		Assert.That(window, Is.Zero, "Window peek slots are retired in the active path");
		Assert.That(direct, Is.GreaterThan(0), "Standing Aiming slots expected above second covers");
		yield return null;
	}

	[UnityTest]
	public IEnumerator Hover_OnePlayer_ShowsGhostAtPeekSlot_CachesRepeat_AndClearsAway()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;

		CoverSlot target = FindStableSlot(CoverPeekKind.DirectStanding, 1);
		RtsUnitMember selected = GetSingleSelectedMember();
		Assert.That(selected, Is.Not.Null, "spawn selects the first arena player");
		int unitId = selected.GetEntityId().GetHashCode();
		PlaceUnitNear(selected, target.Peek.Position + (-target.Facing) * 1.0f);

		bool shown = m_Demo.EvaluateHover(target.Peek.Position);
		Assert.That(shown, Is.True, "hover near a cover slot with a selected unit must show a ghost");
		Assert.That(m_Demo.LastResultCount, Is.EqualTo(1));
		CoverAssignmentResult result = m_Demo.Results[0];
		Assert.That(result.HasSlot, Is.True);
		Assert.That(result.UnitId, Is.EqualTo(unitId));
		Assert.That(result.Slot.Peek.Kind, Is.EqualTo(CoverPeekKind.DirectStanding));
		Assert.That(result.Slot.Peek.Stance, Is.EqualTo(CoverStance.Standing));
		Assert.That(result.Slot.Peek.PoseId, Is.EqualTo(CoverPoseIds.DirectStanding));
		Assert.That(m_Demo.ActiveGhostCount, Is.EqualTo(1));

		UnitCoverGhostVisual ghost = m_Demo.Ghosts.ActiveVisuals[0];
		Assert.That(ghost.Root, Is.Not.Null);
		Assert.That(ghost.Root.activeSelf, Is.True);
		Assert.That(Vector3.Distance(ghost.LastPosition, result.Slot.Peek.Position), Is.LessThan(0.01f));
		Assert.That(ghost.LastPeekKind, Is.EqualTo(result.Slot.Peek.Kind));
		Assert.That(ghost.LastStance, Is.EqualTo(result.Slot.Peek.Stance));
		Assert.That(ghost.HideApplied, Is.False);
		int holdLayer = ghost.Animator.GetLayerIndex(UnitEquippedWeaponPose.WeaponHoldLayerName);
		Assert.That(holdLayer, Is.GreaterThanOrEqualTo(0), "ghost keeps the WeaponHold layer");
		Assert.That(ghost.Animator.GetLayerWeight(holdLayer), Is.EqualTo(1f).Within(0.001f));
		Assert.That(ghost.Animator.GetCurrentAnimatorStateInfo(holdLayer).IsName(UnitEquippedWeaponPose.AimingStateName), Is.True,
			"second cover default peek ghost must play Aiming");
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

		CoverSlot target = FindStableSlot(CoverPeekKind.DirectStanding, 2);
		PlaceUnitNear(first, target.Peek.Position + (-target.Facing) * 1.0f);
		PlaceUnitNear(second, target.Peek.Position + (-target.Facing) * 1.3f + target.Facing * 0.2f);
		bool shown = m_Demo.EvaluateHover(target.Peek.Position);
		Assert.That(shown, Is.True);
		Assert.That(m_Demo.LastResultCount, Is.EqualTo(2), "each selected unit gets its own assignment");
		Assert.That(m_Demo.Results[0].HasSlot, Is.True);
		Assert.That(m_Demo.Results[1].HasSlot, Is.True);
		Assert.That(m_Demo.Results[0].SlotId, Is.Not.EqualTo(m_Demo.Results[1].SlotId));
		Assert.That(m_Demo.ActiveGhostCount, Is.EqualTo(2), "one ghost per selected unit");
		Assert.That(m_Demo.Results[0].ZoneId, Is.GreaterThan(0));
		Assert.That(m_Demo.Results[1].ZoneId, Is.GreaterThan(0));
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
	public IEnumerator Hover_FarUnit_StillFindsCover_WhenRelativeBudgetFits()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;
		List<CoverSlot> slots = LoadSlots();
		CoverSlot target = FindSlot(slots, CoverPeekKind.DirectStanding, 1);
		RtsUnitMember selected = GetSingleSelectedMember();
		Assert.That(selected, Is.Not.Null);
		Vector3 far = target.Peek.Position + new Vector3(0f, 0f, 15f);
		if (NavMesh.SamplePosition(far, out NavMeshHit hit, 4f, NavMesh.AllAreas))
			far = hit.position;
		selected.transform.position = far;
		Physics.SyncTransforms();
		yield return null;

		bool shown = m_Demo.EvaluateHover(target.Peek.Position);
		Assert.That(shown, Is.True, "unit travel distance is not capped by 2 x click radius");
		Assert.That(m_Demo.LastResultCount, Is.EqualTo(1));
		CoverAssignmentResult result = m_Demo.Results[0];
		Assert.That(result.HasSlot, Is.True);
		Assert.That(m_Demo.ActiveGhostCount, Is.EqualTo(1));
		yield return null;
	}

	[UnityTest]
	public IEnumerator Hover_InteriorCover_GroupUsesOnlyRealSlotsInRadius_NoFallbackRows()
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
			if (!IsSecondCoverSlot(slot) || slot.ZoneType != ProtectionZoneType.Wall || slot.Capacity != 3)
				continue;
			if (Mathf.Abs(slot.Peek.Position.x) > 20f || Mathf.Abs(slot.Peek.Position.z) > 20f)
				continue;
			target = slot;
			found = true;
			break;
		}

		Assert.That(found, Is.True, "interior second cover (1.25) with 3 slots expected");
		Vector3 outward = -target.Facing;
		outward.y = 0f;
		outward.Normalize();
		Vector3 lateral = Vector3.Cross(Vector3.up, outward);
		for (int i = 0; i < players.Count; i++)
		{
			Vector3 desired = target.Peek.Position + outward * (1.2f + (i % 2) * 0.6f) + lateral * ((i / 2 - 2) * 0.8f);
			PlaceUnitNear(players[i], desired);
		}

		m_Demo.EvaluateHover(target.Peek.Position);
		Assert.That(m_Demo.LastResultCount, Is.EqualTo(10));
		var usedSlots = new HashSet<int>();
		int assigned = 0;
		for (int i = 0; i < m_Demo.Results.Count; i++)
		{
			CoverAssignmentResult result = m_Demo.Results[i];
			if (!result.HasSlot)
				continue;
			assigned++;
			Assert.That(result.SlotId, Is.GreaterThan(0), "assigned position is always a real slot");
			Assert.That(usedSlots.Add(result.SlotId), Is.True, "no two units share a slot");
			Assert.That(result.Slot.ZoneId, Is.GreaterThan(0));
		}

		Assert.That(assigned, Is.GreaterThanOrEqualTo(3), "at least the target cover slots are filled");
		Assert.That(m_Demo.ActiveGhostCount, Is.EqualTo(m_Demo.LastResultCount),
			"every selected unit keeps a ghost: assigned on a real slot, unassigned on the old formation point");
		yield return null;
	}

	[UnityTest]
	public IEnumerator Hover_MixedPlan_ShowsGhostForUnassignedUnitToo()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;
		List<RtsUnitMember> players = GetArenaPlayers();
		Assert.That(players.Count, Is.GreaterThanOrEqualTo(2));
		List<CoverSlot> slots = LoadSlots();
		var probe = new List<CoverSlot>(8);
		CoverSlot target = default;
		bool found = false;
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			if (slot.ZoneType != ProtectionZoneType.Wall || slot.Capacity != 1)
				continue;
			Vector3 outward = -slot.Facing;
			outward.y = 0f;
			if (outward.sqrMagnitude < 0.0001f)
				continue;
			outward.Normalize();
			int count = m_World.CoverSlots.CollectCoverSideSlots(
				slot.Peek.Position,
				CoverSystemSettings.ClickSearchRadius(2),
				slot.Peek.Position + outward * 1.2f,
				probe);
			if (count == 1 && probe[0].SlotId == slot.SlotId)
			{
				target = slot;
				found = true;
				break;
			}
		}

		Assert.That(found, Is.True, "isolated one-slot cover expected for mixed plan test");
		var selection = new List<RtsUnitMember>(2) { players[0], players[1] };
		m_Selection.SetSelection(selection);
		yield return null;
		yield return null;
		Vector3 outwardFinal = -target.Facing;
		outwardFinal.y = 0f;
		outwardFinal.Normalize();
		Vector3 lateral = Vector3.Cross(Vector3.up, outwardFinal);
		PlaceUnitNear(players[0], target.Peek.Position + outwardFinal * 1.0f);
		PlaceUnitNear(players[1], target.Peek.Position + outwardFinal * 1.3f + lateral * 0.2f);
		Assert.That(m_Demo.EvaluateHover(target.Peek.Position), Is.True);
		Assert.That(m_Demo.LastResultCount, Is.EqualTo(2));
		int assigned = 0;
		int flatGhosts = 0;
		for (int i = 0; i < m_Demo.Results.Count; i++)
		{
			if (m_Demo.Results[i].HasSlot)
				assigned++;
		}

		Assert.That(assigned, Is.EqualTo(1), "one-slot cover fits exactly one unit");
		Assert.That(m_Demo.ActiveGhostCount, Is.EqualTo(2),
			"unassigned unit still shows its ghost on the old formation point");
		IReadOnlyList<UnitCoverGhostVisual> active = m_Demo.Ghosts.ActiveVisuals;
		for (int i = 0; i < active.Count; i++)
		{
			if (active[i].LastPeekKind == CoverPeekKind.None)
				flatGhosts++;
			AssertNoGameplayComponents(active[i].Root);
		}

		Assert.That(flatGhosts, Is.EqualTo(1), "exactly one ghost is the flat unassigned formation ghost");
		yield return null;
	}

	[UnityTest]
	public IEnumerator Hover_NearFootprintSnap_FindsCoverWithinThreeMeters()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;
		CoverSlot target = default;
		bool found = false;
		List<CoverSlot> slots = LoadSlots();
		var candidates = new List<CoverSlot>(32);
		for (int i = 0; i < slots.Count && !found; i++)
		{
			CoverSlot slot = slots[i];
			if (!IsSecondCoverSlot(slot) || slot.Capacity < 1)
				continue;
			if (Mathf.Abs(slot.Peek.Position.x) > 20f || Mathf.Abs(slot.Peek.Position.z) > 20f)
				continue;
			candidates.Clear();
			m_World.CoverSlots.QuerySlotsNear(slot.Peek.Position, 3f, candidates);
			if (candidates.Count == 0 || candidates[0].SlotId != slot.SlotId)
				continue;
			target = slot;
			found = true;
		}

		Assert.That(found, Is.True, "stable interior second cover (1.25) expected for footprint snap test");
		RtsUnitMember selected = GetSingleSelectedMember();
		Assert.That(selected, Is.Not.Null);
		Vector3 outward = -target.Facing;
		outward.y = 0f;
		outward.Normalize();
		PlaceUnitNear(selected, target.Peek.Position + outward * 1.0f);
		Vector3 nearCursor = target.Peek.Position + outward * 1.8f;
		Assert.That(m_Demo.EvaluateHover(nearCursor), Is.True,
			"hover within 3 m of the cover footprint snaps to the footprint and finds cover");
		Assert.That(m_Demo.Results[0].HasSlot, Is.True);
		yield return null;
	}

	[UnityTest]
	public IEnumerator Hover_ExplicitOpeningHint_UsesClickedSide()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;
		var zones = new List<ProtectionZone>(64);
		m_World.CoverSlots.CopyZones(zones);
		ProtectionZone opening = null;
		OpeningChoice choice = default;
		for (int i = 0; i < zones.Count && opening == null; i++)
		{
			ProtectionZone zone = zones[i];
			if (zone.GeometryType != ProtectionZoneType.Opening && zone.GeometryType != ProtectionZoneType.Window)
				continue;
			if (m_World.CoverSlots.CountSlotsForZone(zone.ZoneId) < 2)
				continue;
			Vector3 normal = zone.SurfaceNormal;
			normal.y = 0f;
			if (normal.sqrMagnitude < 0.0001f)
				continue;
			normal.Normalize();
			opening = zone;
			choice = new OpeningChoice { Normal = normal };
		}

		Assert.That(opening, Is.Not.Null, "arena must contain an Opening or Window zone with both sides");
		RtsUnitMember selected = GetSingleSelectedMember();
		Assert.That(selected, Is.Not.Null);
		Vector3 unitSide = opening.Center - choice.Normal * 1.4f;
		PlaceUnitNear(selected, unitSide);
		Vector3 hintPoint = opening.Center + choice.Normal * 0.05f;
		Assert.That(m_Demo.EvaluateHover(opening.Center, true, hintPoint, choice.Normal), Is.True);
		CoverAssignmentResult result = m_Demo.Results[0];
		Assert.That(result.HasSlot, Is.True);
		Assert.That(Vector3.Dot(result.Slot.Anchor - opening.Center, choice.Normal), Is.GreaterThan(0.05f),
			"clicked door/window side must override the units-side approach");
		yield return null;
	}

	[UnityTest]
	public IEnumerator Hover_SimpleClick_SelectsSideByUnitApproach_NotCursorSide()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;
		List<CoverSlot> slots = LoadSlots();
		CoverSlot target = default;
		bool found = false;
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			if (!IsSecondCoverSlot(slot) || slot.ZoneType != ProtectionZoneType.Wall || slot.Capacity != 3)
				continue;
			if (Mathf.Abs(slot.Peek.Position.x) > 20f || Mathf.Abs(slot.Peek.Position.z) > 20f)
				continue;
			target = slot;
			found = true;
			break;
		}

		Assert.That(found, Is.True, "clustered second-cover wall expected");
		RtsUnitMember selected = GetSingleSelectedMember();
		Assert.That(selected, Is.Not.Null);
		Vector3 outward = -target.Facing;
		outward.y = 0f;
		outward.Normalize();
		PlaceUnitNear(selected, target.Peek.Position + outward * 1.0f);
		Vector3 oppositeCursor = target.Peek.Position + target.Facing * 2.0f;
		Assert.That(m_Demo.EvaluateHover(oppositeCursor), Is.True,
			"cover in radius must be found even when cursor is on the opposite side");
		CoverAssignmentResult result = m_Demo.Results[0];
		Assert.That(result.HasSlot, Is.True);
		Assert.That(Vector3.Dot(result.Slot.Peek.Direction, target.Peek.Direction), Is.GreaterThan(0.5f),
			"simple click/hover uses the units' approach side, not the cursor side");
		yield return null;
	}

	[UnityTest]
	public IEnumerator SecondCoverGhost_DefaultPeek_UsesStandingAiming()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;

		CoverSlot target = FindStableSlot(CoverPeekKind.DirectStanding, 1);
		Assert.That(target.Peek.Kind, Is.EqualTo(CoverPeekKind.DirectStanding));
		Assert.That(target.Peek.Stance, Is.EqualTo(CoverStance.Standing));
		Assert.That(target.Peek.PoseId, Is.EqualTo(CoverPoseIds.DirectStanding));
		Assert.That(target.Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouch));
		RtsUnitMember selected = GetSingleSelectedMember();
		Assert.That(selected, Is.Not.Null);
		PlaceUnitNear(selected, target.Peek.Position + (-target.Facing) * 1.0f);
		Assert.That(m_Demo.EvaluateHover(target.Peek.Position), Is.True);
		Assert.That(m_Demo.ActiveGhostCount, Is.EqualTo(1));

		UnitCoverGhostVisual ghost = m_Demo.Ghosts.ActiveVisuals[0];
		Assert.That(ghost.HideApplied, Is.False);
		Assert.That(ghost.LastPeekKind, Is.EqualTo(CoverPeekKind.DirectStanding));
		Assert.That(ghost.LastStance, Is.EqualTo(CoverStance.Standing));
		int holdLayer = ghost.Animator.GetLayerIndex(UnitEquippedWeaponPose.WeaponHoldLayerName);
		Assert.That(holdLayer, Is.GreaterThanOrEqualTo(0));
		Assert.That(ghost.Animator.GetCurrentAnimatorStateInfo(holdLayer).IsName(UnitEquippedWeaponPose.AimingStateName), Is.True,
			"second cover default peek ghost must play Aiming");
		yield return null;
	}

	[UnityTest]
	public IEnumerator HideLayerToggle_ShowsHighReadyHideState()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;

		CoverSlot target = FindStableSlot(CoverPeekKind.DirectStanding, 1);
		Assert.That(target.Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouch), "second cover Hide uses ordinary crouch");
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
		Assert.That(ghost.LastHidePoseId, Is.EqualTo(CoverPoseIds.HideCrouch));
		Assert.That(Vector3.Distance(ghost.LastPosition, target.Hide.Position), Is.LessThan(0.01f));
		Assert.That(ghost.Animator, Is.Not.Null);
		int hideLayer = ghost.Animator.GetLayerIndex(CoverHidePose.LayerName);
		Assert.That(hideLayer, Is.GreaterThanOrEqualTo(0));
		Assert.That(ghost.Animator.GetLayerWeight(hideLayer), Is.EqualTo(0f).Within(0.001f),
			"ordinary Hide does not use the overhead CoverHide layer");
		Assert.That(ghost.Animator.GetLayerWeight(0), Is.EqualTo(1f).Within(0.001f), "Base Layer stays active for Hide pose");
		int armsLayer = ghost.Animator.GetLayerIndex(CoverHidePose.ArmsLayerName);
		Assert.That(armsLayer, Is.GreaterThanOrEqualTo(0), "ghost animator has no CoverHideArms layer");
		Assert.That(ghost.Animator.GetLayerWeight(armsLayer), Is.EqualTo(1f).Within(0.001f),
			"ghost Hide must show HighReady arms over the body");
		Assert.That(ghost.Animator.GetCurrentAnimatorStateInfo(armsLayer).IsName(CoverHidePose.ArmsCrouchHighReadyStateName),
			Is.True, "ghost Hide arms must use Crouch_HighReady");

		m_Demo.SetHideLayer(false);
		Assert.That(m_Demo.HideLayerEnabled, Is.False);
		Assert.That(ghost.HideApplied, Is.False);
		Assert.That(Vector3.Distance(ghost.LastPosition, target.Peek.Position), Is.LessThan(0.01f));
		Assert.That(ghost.Animator.GetLayerWeight(hideLayer), Is.EqualTo(0f).Within(0.001f), "CoverHide layer weight reset after toggle off");
		Assert.That(ghost.Animator.GetLayerWeight(armsLayer), Is.EqualTo(0f).Within(0.001f), "CoverHideArms weight reset after toggle off");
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
	public IEnumerator RightMouseClick_FarGroundPoint_DoesNotReserveOrOccupyCoverSlots()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;

		List<CoverSlot> slots = LoadSlots();
		CoverSlot target = FindSlot(slots, CoverPeekKind.DirectStanding, 1);
		RtsUnitMember selected = GetSingleSelectedMember();
		Assert.That(selected, Is.Not.Null);
		PlaceUnitNear(selected, target.Peek.Position + (-target.Facing) * 1.0f);
		Assert.That(m_Demo.EvaluateHover(target.Peek.Position), Is.True);
		Assert.That(m_Demo.ActiveGhostCount, Is.EqualTo(1));
		Assert.That(m_World.CoverAssignments.CommitmentCount, Is.EqualTo(0));

		Camera cam = Camera.main;
		Assert.That(cam, Is.Not.Null);
		m_Input.Set(m_Mouse.position, cam.WorldToScreenPoint(new Vector3(200f, 0f, 200f)));
		yield return null;
		m_Input.Press(m_Mouse.rightButton);
		yield return null;
		m_Input.Release(m_Mouse.rightButton);
		yield return null;
		yield return null;

		Assert.That(m_World.CoverSlotRegistry.CountState(CoverSlotState.Reserved, Time.time), Is.EqualTo(0),
			"a far ground point with no covers in radius keeps zero reservations");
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
			if (!IsSecondCoverSlot(slot) || slot.ZoneType != ProtectionZoneType.Wall || slot.Capacity != 3)
				continue;
			if (Mathf.Abs(slot.Peek.Position.x) > 20f || Mathf.Abs(slot.Peek.Position.z) > 20f)
				continue;
			target = slot;
			found = true;
			break;
		}

		Assert.That(found, Is.True, "interior second cover (1.25) with 3 slots expected");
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
			for (int i = 0; i < m_Demo.Results.Count; i++)
			{
				CoverAssignmentResult result = m_Demo.Results[i];
				if (result.HasSlot)
					hasSlot++;
			}

			int activeGhosts = m_Demo.ActiveGhostCount;
			long cacheTotalBefore = System.GC.GetTotalMemory(false);
			m_Demo.EvaluateHover(clickPoint);
			long cacheTotalAfter = System.GC.GetTotalMemory(false);
			long cacheHeapDelta = cacheTotalAfter - cacheTotalBefore;
			Debug.Log("[CoverHoverPerf] N=" + n + " evalMs=" + watch.Elapsed.TotalMilliseconds.ToString("F2") +
				" coldHeapDelta=" + (totalAfter - totalBefore) +
				" results=" + results + " hasSlot=" + hasSlot +
				" activeGhosts=" + activeGhosts + " poolVisuals=" + m_Demo.GhostVisualCount +
				" createdDuring=" + createdDuring + " createdTotal=" + m_Demo.GhostCreatedCount +
				" cacheRepeatHeapDelta=" + cacheHeapDelta);
			Assert.That(results, Is.EqualTo(n), "every selected unit gets a result");
			Assert.That(activeGhosts, Is.EqualTo(results), "every selected unit gets a ghost (slot or old formation point)");
			Assert.That(hasSlot, Is.GreaterThan(0));
			var usedSlots = new HashSet<int>();
			for (int gi = 0; gi < m_Demo.Results.Count; gi++)
			{
				CoverAssignmentResult current = m_Demo.Results[gi];
				if (!current.HasSlot)
					continue;
				Assert.That(usedSlots.Add(current.SlotId), Is.True, "no two units share a slot: N=" + n);
				for (int gj = gi + 1; gj < m_Demo.Results.Count; gj++)
				{
					CoverAssignmentResult other = m_Demo.Results[gj];
					if (!other.HasSlot)
						continue;
					Vector3 a = current.Slot.Peek.Position;
					Vector3 b = other.Slot.Peek.Position;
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

	[UnityTest]
	public IEnumerator RightMouseClick_NearCover_ReservesSlotsForSelectedGroup()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;
		List<RtsUnitMember> players = GetArenaPlayers();
		Assert.That(players.Count, Is.GreaterThanOrEqualTo(2));
		var selection = new List<RtsUnitMember>(2) { players[0], players[1] };
		m_Selection.SetSelection(selection);
		yield return null;
		CoverSlot target = FindStableSlot(CoverPeekKind.DirectStanding, 2);
		Vector3 outward = -target.Facing;
		outward.y = 0f;
		outward.Normalize();
		Vector3 lateral = Vector3.Cross(Vector3.up, outward);
		PlaceUnitNear(players[0], target.Peek.Position + outward * 1.0f + lateral * 0.2f);
		PlaceUnitNear(players[1], target.Peek.Position + outward * 1.2f - lateral * 0.2f);
		Vector3 clickPoint = target.Peek.Position + outward * 0.1f;
		clickPoint.y = 0f;
		Camera cam = Camera.main;
		Assert.That(cam, Is.Not.Null);
		m_Input.Set(m_Mouse.position, cam.WorldToScreenPoint(clickPoint));
		yield return null;
		m_Input.Press(m_Mouse.rightButton);
		yield return null;
		m_Input.Release(m_Mouse.rightButton);
		bool allOccupied = false;
		var slotIds = new HashSet<int>();
		for (int wait = 0; wait < 100 && !allOccupied; wait++)
		{
			yield return new WaitForSecondsRealtime(0.05f);
			allOccupied = m_World.CoverAssignments.CommitmentCount == 2;
			for (int i = 0; i < selection.Count && allOccupied; i++)
			{
				int unitId = selection[i].GetEntityId().GetHashCode();
				if (!m_World.CoverAssignments.TryGetAssignment(unitId, out UnitCoverAssignment assignment))
				{
					allOccupied = false;
					break;
				}
				if (m_World.CoverSlotRegistry.GetState(assignment.SlotId, Time.time) != CoverSlotState.Occupied)
					allOccupied = false;
			}
		}

		Assert.That(m_World.CoverAssignments.CommitmentCount, Is.EqualTo(2),
			"two selected units near a cover reserve two slots with dynamic click radius 2 m");
		slotIds.Clear();
		for (int i = 0; i < selection.Count; i++)
		{
			int unitId = selection[i].GetEntityId().GetHashCode();
			Assert.That(m_World.CoverAssignments.TryGetAssignment(unitId, out UnitCoverAssignment assignment), Is.True,
				"selected unit must get a cover assignment");
			Assert.That(slotIds.Add(assignment.SlotId), Is.True, "units must occupy distinct slots");
			CoverSlotState state = m_World.CoverSlotRegistry.GetState(assignment.SlotId, Time.time);
			Assert.That(state, Is.EqualTo(CoverSlotState.Occupied), "arrived unit must occupy its committed slot");
			CoverSlot assignedSlot;
			Assert.That(m_World.CoverSlots.TryGetSlot(assignment.SlotId, out assignedSlot), Is.True);
			Assert.That(selection[i].TryGetCurrentStance(out LocomotionStance stance), Is.True);
			LocomotionStance expected = assignedSlot.Peek.Stance == CoverStance.Crouch
				? LocomotionStance.Crouch
				: LocomotionStance.Standing;
			Assert.That(stance, Is.EqualTo(expected), "arrival stance must match the slot Peek stance");
		}
	}

	[UnityTest]
	public IEnumerator RightMouseClick_MixedPlan_ShowsGhostForUnassignedUnitToo()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;
		List<RtsUnitMember> players = GetArenaPlayers();
		Assert.That(players.Count, Is.GreaterThanOrEqualTo(2));
		Camera cam = Camera.main;
		Assert.That(cam, Is.Not.Null);
		var probe = new List<CoverSlot>(8);
		var slots = LoadSlots();
		CoverSlot target = default;
		bool found = false;
		Vector3 outward = Vector3.zero;
		for (int i = 0; i < slots.Count && !found; i++)
		{
			CoverSlot slot = slots[i];
			if (slot.ZoneType != ProtectionZoneType.Wall || slot.Capacity != 1)
				continue;
			Vector3 o = -slot.Facing;
			o.y = 0f;
			if (o.sqrMagnitude < 0.0001f)
				continue;
			o.Normalize();
			int count = m_World.CoverSlots.CollectCoverSideSlots(
				slot.Peek.Position,
				CoverSystemSettings.ClickSearchRadius(2),
				slot.Peek.Position + o * 1.2f,
				probe);
			if (count != 1 || probe[0].SlotId != slot.SlotId)
				continue;
			Vector3 click = slot.Peek.Position + o * 0.1f;
			click.y = 0f;
			if (!IsComfortablyOnScreen(cam.WorldToScreenPoint(click)))
				continue;
			target = slot;
			outward = o;
			found = true;
		}

		Assert.That(found, Is.True, "visible isolated one-slot cover expected");
		var selection = new List<RtsUnitMember>(2) { players[0], players[1] };
		m_Selection.SetSelection(selection);
		yield return null;
		yield return null;
		Vector3 lateral = Vector3.Cross(Vector3.up, outward);
		PlaceUnitNear(players[0], target.Peek.Position + outward * 1.0f);
		PlaceUnitNear(players[1], target.Peek.Position + outward * 1.3f + lateral * 0.2f);
		Vector3 clickPoint = target.Peek.Position + outward * 0.1f;
		clickPoint.y = 0f;
		m_Input.Set(m_Mouse.position, cam.WorldToScreenPoint(clickPoint));
		yield return null;
		m_Input.Press(m_Mouse.rightButton);
		yield return null;
		Assert.That(m_Selection.CoverPreviewGhostCount, Is.EqualTo(2),
			"manager preview shows a flat ghost for the unassigned unit too");
		Assert.That(m_World.CoverSlotRegistry.CountState(CoverSlotState.Preview, Time.time), Is.EqualTo(1));
		m_Input.Release(m_Mouse.rightButton);
		bool committed = false;
		for (int wait = 0; wait < 40 && !committed; wait++)
		{
			yield return new WaitForSecondsRealtime(0.05f);
			committed = m_World.CoverAssignments.CommitmentCount == 1;
		}

		Assert.That(m_World.CoverAssignments.CommitmentCount, Is.EqualTo(1),
			"one-slot cover commits exactly one unit, the second stays on the old point");
		m_World.CoverAssignments.ReleaseAll();
		for (int i = 0; i < selection.Count; i++)
			selection[i].HardStop();
		m_Selection.SetSelection(new List<RtsUnitMember>(0));
		yield return null;
	}

	[UnityTest]
	public IEnumerator RightMouseClick_NearCover_ToggleOff_LeavesSlotsFree()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;
		m_World.SetCoverOccupationEnabled(false);
		List<RtsUnitMember> players = GetArenaPlayers();
		Assert.That(players.Count, Is.GreaterThanOrEqualTo(2));
		var selection = new List<RtsUnitMember>(2) { players[0], players[1] };
		m_Selection.SetSelection(selection);
		yield return null;
		CoverSlot target = FindStableSlot(CoverPeekKind.DirectStanding, 2);
		Vector3 outward = -target.Facing;
		outward.y = 0f;
		outward.Normalize();
		Vector3 lateral = Vector3.Cross(Vector3.up, outward);
		PlaceUnitNear(players[0], target.Peek.Position + outward * 1.0f + lateral * 0.2f);
		PlaceUnitNear(players[1], target.Peek.Position + outward * 1.2f - lateral * 0.2f);
		Vector3 clickPoint = target.Peek.Position + outward * 0.1f;
		clickPoint.y = 0f;
		Camera cam = Camera.main;
		Assert.That(cam, Is.Not.Null);
		m_Input.Set(m_Mouse.position, cam.WorldToScreenPoint(clickPoint));
		yield return null;
		m_Input.Press(m_Mouse.rightButton);
		yield return null;
		m_Input.Release(m_Mouse.rightButton);
		yield return new WaitForSecondsRealtime(1.2f);

		Assert.That(m_World.CoverAssignments.CommitmentCount, Is.EqualTo(0), "toggle OFF keeps old behavior without cover slots");
		Assert.That(m_World.CoverSlotRegistry.CountState(CoverSlotState.Reserved, Time.time), Is.EqualTo(0));
		Assert.That(m_World.CoverSlotRegistry.CountState(CoverSlotState.Occupied, Time.time), Is.EqualTo(0));
	}

	[UnityTest]
	public IEnumerator RightMouseDrag_ExpandsRadiusAndAssignsCoverForGroup()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;
		List<RtsUnitMember> players = GetArenaPlayers();
		Assert.That(players.Count, Is.GreaterThanOrEqualTo(2));
		var selection = new List<RtsUnitMember>(2) { players[0], players[1] };
		m_Selection.SetSelection(selection);
		yield return null;
		Camera cam = Camera.main;
		Assert.That(cam, Is.Not.Null);
		Assert.That(
			TryFindVisibleDragSetup(cam, out CoverSlot target, out Vector3 anchor, out Vector3 dragPoint),
			Is.True,
			"need an interior cover with anchor and drag point inside the camera viewport");
		Vector3 outward = -target.Facing;
		outward.y = 0f;
		outward.Normalize();
		Vector3 lateral = Vector3.Cross(Vector3.up, outward);
		PlaceUnitNear(players[0], target.Peek.Position + outward * 1.0f + lateral * 0.2f);
		PlaceUnitNear(players[1], target.Peek.Position + outward * 1.2f - lateral * 0.2f);
		Vector3 anchorScreen = cam.WorldToScreenPoint(anchor);
		m_Input.Set(m_Mouse.position, anchorScreen);
		yield return null;
		m_Input.Press(m_Mouse.rightButton);
		yield return null;
		for (int step = 1; step <= 3; step++)
		{
			float t = step / 3f;
			Vector3 stepWorld = Vector3.Lerp(anchor, dragPoint, t);
			m_Input.Set(m_Mouse.position, cam.WorldToScreenPoint(stepWorld));
			yield return null;
			yield return null;
		}

		Assert.That(m_World.CoverSlotRegistry.CountState(CoverSlotState.Preview, Time.time), Is.GreaterThan(0),
			"drag radius grows smoothly with cursor distance and previews cover slots");
		m_Input.Release(m_Mouse.rightButton);
		yield return new WaitForSecondsRealtime(1.2f);

		Assert.That(m_World.CoverAssignments.CommitmentCount, Is.EqualTo(2),
			"drag radius 3.5 m covers the wall beyond the 2 m click radius");
	}

	[UnityTest]
	public IEnumerator RightMouseClick_NearCover_StanceCommandReleasesSlots()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;
		List<RtsUnitMember> players = GetArenaPlayers();
		Assert.That(players.Count, Is.GreaterThanOrEqualTo(2));
		var selection = new List<RtsUnitMember>(2) { players[0], players[1] };
		m_Selection.SetSelection(selection);
		yield return null;
		CoverSlot target = FindStableSlot(CoverPeekKind.DirectStanding, 2);
		Vector3 outward = -target.Facing;
		outward.y = 0f;
		outward.Normalize();
		Vector3 lateral = Vector3.Cross(Vector3.up, outward);
		PlaceUnitNear(players[0], target.Peek.Position + outward * 1.0f + lateral * 0.2f);
		PlaceUnitNear(players[1], target.Peek.Position + outward * 1.2f - lateral * 0.2f);
		Vector3 clickPoint = target.Peek.Position + outward * 0.1f;
		clickPoint.y = 0f;
		Camera cam = Camera.main;
		Assert.That(cam, Is.Not.Null);
		m_Input.Set(m_Mouse.position, cam.WorldToScreenPoint(clickPoint));
		yield return null;
		m_Input.Press(m_Mouse.rightButton);
		yield return null;
		m_Input.Release(m_Mouse.rightButton);
		yield return new WaitForSecondsRealtime(1.2f);
		Assert.That(m_World.CoverAssignments.CommitmentCount, Is.EqualTo(2));

		m_Selection.CommandSelectedStanding();
		yield return null;

		Assert.That(m_World.CoverAssignments.CommitmentCount, Is.EqualTo(0), "manual Z/C stance releases cover slots");
		Assert.That(m_World.CoverSlotRegistry.CountState(CoverSlotState.Reserved, Time.time), Is.EqualTo(0));
		Assert.That(m_World.CoverSlotRegistry.CountState(CoverSlotState.Occupied, Time.time), Is.EqualTo(0));
	}

	[UnityTest]
	public IEnumerator RightMouseClick_SmallGroupsFarFromCover_FindSlotsAndGhosts()
	{
		m_Controller.SpawnPlayers10();
		yield return null;
		yield return null;
		List<RtsUnitMember> players = GetArenaPlayers();
		Assert.That(players.Count, Is.GreaterThanOrEqualTo(3));
		Camera cam = Camera.main;
		Assert.That(cam, Is.Not.Null, "main camera required");
		Assert.That(
			TryFindVisibleDragSetup(cam, out CoverSlot target, out _, out _),
			Is.True,
			"need a visible interior cover for the small-group click test");
		Vector3 outward = -target.Facing;
		outward.y = 0f;
		outward.Normalize();
		Vector3 lateral = Vector3.Cross(Vector3.up, outward);
		Vector3 clickPoint = target.Peek.Position + outward * 1.0f;
		clickPoint.y = 0f;
		Vector3 clickScreen = cam.WorldToScreenPoint(clickPoint);
		Assert.That(IsComfortablyOnScreen(clickScreen), Is.True,
			"small-group click point must be inside the viewport: " + clickScreen);

		int[] counts = { 1, 2, 3 };
		for (int c = 0; c < counts.Length; c++)
		{
			int count = counts[c];
			var selection = new List<RtsUnitMember>(count);
			for (int i = 0; i < count; i++)
				selection.Add(players[i]);
			m_Selection.SetSelection(selection);
			yield return null;
			for (int i = 0; i < count; i++)
			{
				Vector3 far = clickPoint + outward * 8.0f + lateral * ((i - (count - 1) * 0.5f) * 0.6f);
				PlaceUnitNear(selection[i], far);
			}
			m_Input.Set(m_Mouse.position, clickScreen);
			yield return null;
			m_Input.Press(m_Mouse.rightButton);
			yield return null;
			Assert.That(m_Selection.HasCoverPreviewPlan, Is.True, "cover preview plan must start for N=" + count);
			Assert.That(m_Selection.CoverPreviewGhostCount, Is.EqualTo(count),
				"every selected unit must have a ghost, even before slots are found: N=" + count);
			Assert.That(m_World.CoverSlotRegistry.CountState(CoverSlotState.Preview, Time.time), Is.GreaterThan(0),
				"units far from the cover still find slots when the relative path budget fits: N=" + count);
			m_Input.Release(m_Mouse.rightButton);
			bool committed = false;
			for (int wait = 0; wait < 40 && !committed; wait++)
			{
				yield return new WaitForSecondsRealtime(0.05f);
				committed = m_World.CoverAssignments.CommitmentCount == count;
			}
			Assert.That(m_World.CoverAssignments.CommitmentCount, Is.EqualTo(count),
				"small group far from cover must reserve one slot per unit: N=" + count);

			m_World.CoverAssignments.ReleaseAll();
			for (int i = 0; i < count; i++)
				selection[i].HardStop();
			m_Selection.SetSelection(new List<RtsUnitMember>(0));
			yield return null;
			yield return null;
		}
	}

	private List<CoverSlot> LoadSlots()
	{
		var slots = new List<CoverSlot>(1024);
		m_World.CoverSlots.CopyAllSlots(slots);
		return slots;
	}

	private bool TryFindVisibleDragSetup(
		Camera _cam,
		out CoverSlot _target,
		out Vector3 _anchor,
		out Vector3 _dragPoint)
	{
		_target = default;
		_anchor = default;
		_dragPoint = default;
		List<CoverSlot> slots = LoadSlots();
		var candidates = new List<CoverSlot>(32);
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			if (!IsSecondCoverSlot(slot) || slot.Capacity < 2)
				continue;
			if (Mathf.Abs(slot.Peek.Position.x) > 20f || Mathf.Abs(slot.Peek.Position.z) > 20f)
				continue;
			m_World.CoverSlots.QuerySlotsNear(slot.Peek.Position, 3f, candidates);
			if (candidates.Count == 0 || candidates[0].SlotId != slot.SlotId)
				continue;
			Vector3 outward = -slot.Facing;
			outward.y = 0f;
			outward.Normalize();
			Vector3 lateral = Vector3.Cross(Vector3.up, outward);
			Vector3 anchor = slot.Peek.Position + outward * 2.5f;
			anchor.y = 0f;
			for (int side = -1; side <= 1; side += 2)
			{
				Vector3 drag = anchor + lateral * (side * 3.5f);
				drag.y = 0f;
				Vector3 anchorScreen = _cam.WorldToScreenPoint(anchor);
				Vector3 dragScreen = _cam.WorldToScreenPoint(drag);
				if (!IsComfortablyOnScreen(anchorScreen) || !IsComfortablyOnScreen(dragScreen))
					continue;
				_target = slot;
				_anchor = anchor;
				_dragPoint = drag;
				return true;
			}
		}

		return false;
	}

	private static bool IsComfortablyOnScreen(Vector3 _screenPoint)
	{
		if (_screenPoint.z <= 0f)
			return false;
		if (_screenPoint.x < 40f || _screenPoint.x > Screen.width - 40f)
			return false;
		if (_screenPoint.y < 60f || _screenPoint.y > Screen.height - 60f)
			return false;
		if (_screenPoint.x > Screen.width - 360f && _screenPoint.y > Screen.height - 320f)
			return false;
		return true;
	}

	private struct OpeningChoice
	{
		public Vector3 Normal;
	}

	private CoverSlot FindStableSlot(CoverPeekKind _kind, int _minCapacity)
	{
		List<CoverSlot> slots = LoadSlots();
		var candidates = new List<CoverSlot>(32);
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			if (!MatchesPeekKind(slot, _kind) || slot.Capacity < _minCapacity)
				continue;
			m_World.CoverSlots.QuerySlotsNear(slot.Peek.Position, 3f, candidates);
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
			if (MatchesPeekKind(slot, _kind) && slot.Capacity >= _minCapacity)
				return slot;
		}

		Assert.Fail("No slot found: kind=" + _kind + " capacity>=" + _minCapacity);
		return default;
	}

	private static bool IsSecondCoverSlot(CoverSlot _slot)
	{
		return _slot.Peek.Kind == CoverPeekKind.DirectStanding &&
		       _slot.Peek.Stance == CoverStance.Standing &&
		       _slot.Hide.HidePoseId == CoverPoseIds.HideCrouch &&
		       _slot.ProtectionHeight >= ArenaCoverSpec.CrouchHideMinHeight &&
		       _slot.ProtectionHeight <= ArenaCoverSpec.StandingAimFireCoverMaxHeight;
	}

	private static bool MatchesPeekKind(CoverSlot _slot, CoverPeekKind _kind)
	{
		if (_kind == CoverPeekKind.DirectStanding)
			return IsSecondCoverSlot(_slot);
		return _slot.Peek.Kind == _kind;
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
		NavMeshAgent agent = _member.GetComponent<NavMeshAgent>();
		if (agent != null && agent.enabled && agent.isOnNavMesh)
		{
			agent.Warp(position);
			agent.ResetPath();
		}
		else
		{
			_member.transform.position = position;
		}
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
