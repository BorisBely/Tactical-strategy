using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Slot lifecycle, preview session, committed cache and revision-4 group occupancy contract.
/// </summary>
public sealed class CoverSlotRegistryAndAssignmentTests
{
	private static readonly Vector3 ClickOrigin = new Vector3(0f, 0f, 2.0f);

	[Test]
	public void Registry_PreviewReserveOccupyRelease_Transitions()
	{
		var registry = new CoverSlotRegistry();
		const int slot = 1001;
		const int owner = 5;

		Assert.That(registry.GetState(slot, 0f), Is.EqualTo(CoverSlotState.Free));
		Assert.That(registry.TryPreview(slot, owner, 3, 1f, 2f), Is.True);
		Assert.That(registry.GetState(slot, 1f), Is.EqualTo(CoverSlotState.Preview));
		Assert.That(registry.TryPreview(slot, 99, 3, 1f, 2f), Is.False, "another unit must not steal a preview slot");
		Assert.That(registry.TryReserve(slot, owner, 3, 1f), Is.True, "Preview -> Reserved by the same owner");
		Assert.That(registry.GetState(slot, 1f), Is.EqualTo(CoverSlotState.Reserved));
		Assert.That(registry.TryOccupy(slot, owner, 3), Is.True, "Reserved -> Occupied");
		Assert.That(registry.GetState(slot, 1f), Is.EqualTo(CoverSlotState.Occupied));
		Assert.That(registry.Release(slot, 99), Is.False, "only the owner releases");
		Assert.That(registry.Release(slot, owner), Is.True);
		Assert.That(registry.GetState(slot, 1f), Is.EqualTo(CoverSlotState.Free));
	}

	[Test]
	public void Registry_PreviewExpiresOnRead_AndCanBeTakenByAnotherOwner()
	{
		var registry = new CoverSlotRegistry();
		Assert.That(registry.TryPreview(2501, 7, 1, 10f, 2f), Is.True);
		Assert.That(registry.GetState(2501, 11.9f), Is.EqualTo(CoverSlotState.Preview));
		Assert.That(registry.GetState(2501, 12.1f), Is.EqualTo(CoverSlotState.Free), "expired preview reads as Free");
		Assert.That(registry.TryPreview(2501, 8, 1, 12.1f, 2f), Is.True, "expired preview must not block a new owner");
		Assert.That(registry.TryGetOwner(2501, 12.1f, out int owner, out _), Is.True);
		Assert.That(owner, Is.EqualTo(8));
	}

	[Test]
	public void Registry_PreviewTtl_IsSweptExplicitly()
	{
		var registry = new CoverSlotRegistry();
		Assert.That(registry.TryPreview(2001, 7, 1, 10f, 2f), Is.True);
		Assert.That(registry.SweepExpired(11.9f), Is.EqualTo(0));
		Assert.That(registry.SweepExpired(12.1f), Is.EqualTo(1));
		Assert.That(registry.GetState(2001, 12.1f), Is.EqualTo(CoverSlotState.Free));
	}

	[Test]
	public void Registry_ReleaseAllPreviews_KeepsReservedState()
	{
		var registry = new CoverSlotRegistry();
		Assert.That(registry.TryPreview(3001, 8, 1, 0f, 5f), Is.True);
		Assert.That(registry.TryReserve(3001, 8, 1, 0f), Is.True);
		Assert.That(registry.ReleaseAllPreviews(), Is.EqualTo(0));
		Assert.That(registry.GetState(3001, 0f), Is.EqualTo(CoverSlotState.Reserved));
	}

	[Test]
	public void Registry_InvalidateVersion_ReleasesOldGeometry()
	{
		var registry = new CoverSlotRegistry();
		registry.TryReserve(4001, 1, 2, 0f);
		registry.TryReserve(4002, 2, 2, 0f);
		registry.TryReserve(4003, 3, 2, 0f);
		Assert.That(registry.InvalidateVersion(3), Is.EqualTo(3));
		Assert.That(registry.CountState(CoverSlotState.Reserved, 0f), Is.EqualTo(0));
	}

	[Test]
	public void ClickRadius_IsTwoMetersPerStartedPair()
	{
		Assert.That(CoverSystemSettings.ClickSearchRadius(0), Is.EqualTo(0f));
		Assert.That(CoverSystemSettings.ClickSearchRadius(1), Is.EqualTo(2f));
		Assert.That(CoverSystemSettings.ClickSearchRadius(2), Is.EqualTo(2f));
		Assert.That(CoverSystemSettings.ClickSearchRadius(3), Is.EqualTo(4f));
		Assert.That(CoverSystemSettings.ClickSearchRadius(4), Is.EqualTo(4f));
		Assert.That(CoverSystemSettings.ClickSearchRadius(5), Is.EqualTo(6f));
		Assert.That(CoverSystemSettings.ClickSearchRadius(6), Is.EqualTo(6f));
		Assert.That(CoverSystemSettings.ClickSearchRadius(10), Is.EqualTo(10f));
		Assert.That(CoverSystemSettings.ClickSearchRadius(24), Is.EqualTo(24f));
		Assert.That(CoverSystemSettings.DragSearchRadius(new Vector3(0f, 0f, 0f), new Vector3(3f, 0f, 4f)), Is.EqualTo(5f).Within(0.001f));
		Assert.That(CoverSystemSettings.DragSearchRadius(new Vector3(1f, 0f, 1f), new Vector3(1f, 5f, 1f)), Is.EqualTo(0f).Within(0.001f));
	}

	[Test]
	public void CollectCoverSideSlots_ReturnsAllCoversInRadius_AndExcludesOutside()
	{
		var service = BuildService(
			CoverWall(10, new Vector3(-2.2f, 0f, 0f), 2f),
			CoverWall(11, new Vector3(2.2f, 0f, 0f), 2f),
			CoverWall(12, new Vector3(20f, 0f, 0f), 2f));
		var slots = new List<CoverSlot>(32);

		int count = service.CollectCoverSideSlots(new Vector3(0f, 0f, 2f), 4f, new Vector3(0f, 0f, 2f), slots);

		Assert.That(count, Is.EqualTo(4), "both covers in radius contribute two slots each; the far cover is excluded");
		var zoneIds = new HashSet<int>();
		for (int i = 0; i < slots.Count; i++)
			zoneIds.Add(slots[i].ZoneId);
		Assert.That(zoneIds.SetEquals(new[] { 10, 11 }), Is.True);
	}

	[Test]
	public void BuildOrderPlan_LocalPriority_FillsNearCoverBeforeFarCover()
	{
		var service = BuildService(
			CoverWall(10, new Vector3(0f, 0f, 0f), 2f),
			CoverWall(11, new Vector3(0f, 0f, -4f), 2f));
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = BuildRequests(3, new Vector3(0f, 0f, 1f));
		var results = new List<CoverAssignmentResult>(4);

		int assigned = assignments.BuildOrderPlan(requests, ClickOrigin, 8f, new Vector3(0f, 0f, 1f), 1, 0f, 2f, results);

		Assert.That(assigned, Is.EqualTo(3));
		AssertSplit(results, 10, 2, "near cover is filled to capacity first");
		AssertSplit(results, 11, 1, "only the remaining unit goes to the far cover");
	}

	[Test]
	public void BuildOrderPlan_LocalPriority_WaterFillsWithinNearBand()
	{
		var service = BuildService(
			CoverWall(10, new Vector3(-2f, 0f, 0f), 2.5f),
			CoverWall(11, new Vector3(2f, 0f, 0f), 2.5f),
			CoverWall(12, new Vector3(0f, 0f, -5f), 2.5f));
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = BuildRequests(2, new Vector3(0f, 0f, 1f));
		var results = new List<CoverAssignmentResult>(4);

		assignments.BuildOrderPlan(requests, ClickOrigin, 8f, new Vector3(0f, 0f, 1f), 1, 0f, 2f, results);

		AssertSplit(results, 10, 1);
		AssertSplit(results, 11, 1);
		AssertSplit(results, 12, 0, "far cover stays untouched while near band has capacity");
	}

	[Test]
	public void BuildOrderPlan_LocalPriority_KeepsOwnCommittedSlotOnRepeat()
	{
		var service = BuildService(
			CoverWall(10, new Vector3(0f, 0f, 0f), 2f),
			CoverWall(11, new Vector3(0f, 0f, -4f), 2f));
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = new List<CoverAssignmentRequest>
		{
			new CoverAssignmentRequest
			{
				UnitId = 501,
				ProfileSignature = 1,
				StartPoint = new Vector3(0f, 0f, -2.8f),
				EndPoint = new Vector3(0f, 0f, -2.8f)
			}
		};
		var results = new List<CoverAssignmentResult>(2);
		Vector3 farClick = new Vector3(0f, 0f, -4f);
		assignments.BuildOrderPlan(requests, farClick, 8f, new Vector3(0f, 0f, -2.8f), 1, 0f, 2f, results);
		Assert.That(results[0].HasSlot, Is.True);
		Assert.That(results[0].ZoneId, Is.EqualTo(11), "initial order takes the far cover near the order point");
		int ownSlot = results[0].SlotId;
		Assert.That(assignments.CommitPreview(results, 1, 1f), Is.EqualTo(1));

		assignments.BuildOrderPlan(requests, farClick, 8f, new Vector3(0f, 0f, -2.8f), 1, 2f, 2f, results);
		Assert.That(results[0].HasSlot, Is.True);
		Assert.That(results[0].SlotId, Is.EqualTo(ownSlot),
			"repeat order keeps the unit's own committed slot even when a nearer free cover exists");
	}

	[Test]
	public void BuildOrderPlan_ExplicitOpeningIntent_UsesClickedSideNotUnitsSide()
	{
		var service = BuildService(Opening(41));
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = BuildRequests(1, new Vector3(0f, 0f, 1f));
		var results = new List<CoverAssignmentResult>(2);
		var intent = new CoverPlanIntent
		{
			ExplicitZoneId = 41,
			ExplicitApproachDirection = new Vector3(0f, 0f, -1f)
		};

		assignments.BuildOrderPlan(requests, new Vector3(0f, 0f, -1f), 3f, new Vector3(0f, 0f, 1f), 1, 0f, 2f, results, intent);

		Assert.That(results[0].HasSlot, Is.True);
		Assert.That(results[0].Slot.Anchor.z, Is.EqualTo(-CoverSlotSpec.Standoff).Within(0.001f),
			"clicked door/window side overrides the units-side approach");
	}

	[Test]
	public void BuildOrderPlan_ExplicitOpeningIntent_PathRejectionDoesNotFlipToOppositeSide()
	{
		var service = BuildService(Opening(41));
		var registry = new CoverSlotRegistry();
		var probe = new SideRejectingPathProbe { BlockedMaxZ = 0f };
		var assignments = new CoverAssignmentService(registry, service, probe);
		var requests = BuildRequests(1, new Vector3(0f, 0f, 1f));
		var results = new List<CoverAssignmentResult>(2);
		var intent = new CoverPlanIntent
		{
			ExplicitZoneId = 41,
			ExplicitApproachDirection = new Vector3(0f, 0f, -1f)
		};

		int assigned = assignments.BuildOrderPlan(requests, new Vector3(0f, 0f, -1f), 3f, new Vector3(0f, 0f, 1f), 1, 0f, 2f, results, intent);

		Assert.That(assigned, Is.EqualTo(0), "clicked opening side rejected by path must not silently use opposite side");
		Assert.That(results[0].HasSlot, Is.False);
	}

	private sealed class SideRejectingPathProbe : ICoverPathProbe
	{
		public float BlockedMaxZ;

		public bool TryGetLength(Vector3 _from, Vector3 _to, out float _length)
		{
			if (_to.z <= BlockedMaxZ)
			{
				_length = 20f;
				return true;
			}

			float dx = _from.x - _to.x;
			float dz = _from.z - _to.z;
			_length = Mathf.Sqrt(dx * dx + dz * dz);
			return true;
		}
	}

	[Test]
	public void BuildOrderPlan_WaterFilling_SplitsEvenlyAcrossTwoCovers()
	{
		var service = BuildService(
			CoverWall(10, new Vector3(-2f, 0f, 0f), 2.5f),
			CoverWall(11, new Vector3(2f, 0f, 0f), 2.5f));
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = BuildRequests(6, new Vector3(0f, 0f, 1f));
		var results = new List<CoverAssignmentResult>(8);

		int assigned = assignments.BuildOrderPlan(requests, ClickOrigin, 4f, ClickOrigin, 1, 0f, 2f, results);

		Assert.That(assigned, Is.EqualTo(6));
		AssertSplit(results, 10, 3);
		AssertSplit(results, 11, 3);
		Assert.That(registry.CountState(CoverSlotState.Preview, 0f), Is.EqualTo(6));
		assignments.ReleasePreview();
		Assert.That(registry.CountState(CoverSlotState.Preview, 0f), Is.EqualTo(0));
	}

	[Test]
	public void BuildOrderPlan_WaterFilling_RespectsCapacity_2And6_Gives2And4()
	{
		var service = BuildService(
			CoverWall(10, new Vector3(-2.5f, 0f, 0f), 2.0f),
			CoverWall(11, new Vector3(2.5f, 0f, 0f), 5.0f));
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = BuildRequests(6, new Vector3(0f, 0f, 1f));
		var results = new List<CoverAssignmentResult>(8);

		assignments.BuildOrderPlan(requests, ClickOrigin, 4f, ClickOrigin, 1, 0f, 2f, results);

		AssertSplit(results, 10, 2);
		AssertSplit(results, 11, 4);
	}

	[Test]
	public void BuildOrderPlan_WaterFilling_ThreeCovers_Splits3_3_2()
	{
		var service = BuildService(
			CoverWall(10, new Vector3(-3f, 0f, 0f), 2.5f),
			CoverWall(11, new Vector3(0f, 0f, -0.2f), 2.5f),
			CoverWall(12, new Vector3(3f, 0f, 0f), 2.5f));
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = BuildRequests(8, new Vector3(0f, 0f, 1f));
		var results = new List<CoverAssignmentResult>(8);

		assignments.BuildOrderPlan(requests, ClickOrigin, 5f, ClickOrigin, 1, 0f, 2f, results);

		AssertSplit(results, 10, 3);
		AssertSplit(results, 11, 3);
		AssertSplit(results, 12, 2);
	}

	[Test]
	public void BuildOrderPlan_Excess_StaysOnOldPoint_NoFallbackOrOrdinary()
	{
		var service = BuildService(CoverWall(10, new Vector3(0f, 0f, 0f), 2f));
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = BuildRequests(5, new Vector3(0f, 0f, 1f));
		var results = new List<CoverAssignmentResult>(8);

		int assigned = assignments.BuildOrderPlan(requests, ClickOrigin, 3f, ClickOrigin, 1, 0f, 2f, results);

		Assert.That(assigned, Is.EqualTo(2), "two-slot cover takes only two units");
		Assert.That(results.Count, Is.EqualTo(5), "result exists for every selected unit");
		int hasSlot = 0;
		int noSlot = 0;
		for (int i = 0; i < results.Count; i++)
		{
			if (results[i].HasSlot)
				hasSlot++;
			else
				noSlot++;
		}

		Assert.That(hasSlot, Is.EqualTo(2));
		Assert.That(noSlot, Is.EqualTo(3), "excess units stay on old formation points");
		Assert.That(registry.CountState(CoverSlotState.Preview, 0f), Is.EqualTo(2));
	}

	[Test]
	public void BuildOrderPlan_NoCoversInRadius_ReturnsNoSlots()
	{
		var service = BuildService(CoverWall(10, new Vector3(30f, 0f, 30f), 3f));
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = BuildRequests(2, new Vector3(0f, 0f, 1f));
		var results = new List<CoverAssignmentResult>(4);

		int assigned = assignments.BuildOrderPlan(requests, ClickOrigin, 2f, ClickOrigin, 1, 0f, 2f, results);

		Assert.That(assigned, Is.EqualTo(0));
		Assert.That(results[0].HasSlot, Is.False);
		Assert.That(results[1].HasSlot, Is.False);
		Assert.That(registry.CountState(CoverSlotState.Preview, 0f), Is.EqualTo(0));
	}

	[Test]
	public void BuildOrderPlan_Obstacle_ChoosesApproachSide()
	{
		var service = BuildService(Obstacle(40, new Vector3(0f, 0f, 0f), 1f, 1f));
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = BuildRequests(1, new Vector3(0f, 0f, 1.2f));
		var results = new List<CoverAssignmentResult>(2);

		assignments.BuildOrderPlan(requests, new Vector3(0f, 0f, 2f), 3f, new Vector3(0f, 0f, 2f), 1, 0f, 2f, results);
		Assert.That(results[0].HasSlot, Is.True);
		Assert.That(results[0].Slot.Anchor.z, Is.GreaterThan(0.9f), "approach from +z uses the +z face");
		Assert.That(registry.CountState(CoverSlotState.Preview, 0f), Is.EqualTo(1));

		assignments.ReleasePreview();
		results.Clear();
		assignments.BuildOrderPlan(requests, new Vector3(0f, 0f, -2f), 3f, new Vector3(0f, 0f, -2f), 1, 0f, 2f, results);
		Assert.That(results[0].HasSlot, Is.True);
		Assert.That(results[0].Slot.Anchor.z, Is.LessThan(-0.9f), "approach from -z uses the -z face");
	}

	[Test]
	public void BuildOrderPlan_Opening_ChoosesApproachSide()
	{
		var service = BuildService(Opening(41));
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = BuildRequests(1, new Vector3(0f, 0f, 1f));
		var results = new List<CoverAssignmentResult>(2);

		assignments.BuildOrderPlan(requests, new Vector3(0f, 0f, 1f), 3f, new Vector3(0f, 0f, 1f), 1, 0f, 2f, results);
		Assert.That(results[0].HasSlot, Is.True);
		Assert.That(results[0].Slot.Anchor.z, Is.EqualTo(CoverSlotSpec.Standoff).Within(0.001f));
		assignments.ReleasePreview();
		results.Clear();
		assignments.BuildOrderPlan(requests, new Vector3(0f, 0f, -1f), 3f, new Vector3(0f, 0f, -1f), 1, 0f, 2f, results);
		Assert.That(results[0].HasSlot, Is.True);
		Assert.That(results[0].Slot.Anchor.z, Is.EqualTo(-CoverSlotSpec.Standoff).Within(0.001f));
	}

	[Test]
	public void BuildOrderPlan_PathGate_RejectsDetourAndLeavesOldPoint()
	{
		var service = BuildService(CoverWall(10, new Vector3(0f, 0f, 0f), 2f));
		var registry = new CoverSlotRegistry();
		var probe = new ScriptedPathProbe();
		var assignments = new CoverAssignmentService(registry, service, probe);
		var requests = BuildRequests(1, new Vector3(0f, 0f, 1f));
		var results = new List<CoverAssignmentResult>(2);
		probe.PathOverride = 20f;

		int assigned = assignments.BuildOrderPlan(requests, ClickOrigin, 3f, ClickOrigin, 1, 0f, 2f, results);

		Assert.That(assigned, Is.EqualTo(0), "detour/path over budget must not claim cover");
		Assert.That(results[0].HasSlot, Is.False);
		Assert.That(registry.CountState(CoverSlotState.Preview, 0f), Is.EqualTo(0));
	}

	[Test]
	public void BuildOrderPlan_PathRejection_DoesNotReduceCapacityForOtherUnit()
	{
		var service = BuildService(CoverWall(10, new Vector3(0f, 0f, 0f), 2f));
		var registry = new CoverSlotRegistry();
		var probe = new PerStartPathProbe { BlockedStart = new Vector3(0f, 0f, -5f), BlockedPath = 20f };
		var assignments = new CoverAssignmentService(registry, service, probe);
		var requests = new List<CoverAssignmentRequest>
		{
			new CoverAssignmentRequest { UnitId = 801, ProfileSignature = 1, StartPoint = new Vector3(0f, 0f, -5f), EndPoint = new Vector3(0f, 0f, 1f) },
			new CoverAssignmentRequest { UnitId = 802, ProfileSignature = 1, StartPoint = new Vector3(0f, 0f, 1f), EndPoint = new Vector3(0f, 0f, 1f) },
			new CoverAssignmentRequest { UnitId = 803, ProfileSignature = 1, StartPoint = new Vector3(0f, 0f, 1f), EndPoint = new Vector3(0f, 0f, 1f) }
		};
		var results = new List<CoverAssignmentResult>(4);

		int assigned = assignments.BuildOrderPlan(requests, ClickOrigin, 3f, ClickOrigin, 1, 0f, 2f, results);

		Assert.That(assigned, Is.EqualTo(2), "blocked unit must not consume capacity from others");
		Assert.That(results[0].HasSlot, Is.False);
		Assert.That(results[1].HasSlot, Is.True);
		Assert.That(results[2].HasSlot, Is.True);
		Assert.That(registry.CountState(CoverSlotState.Preview, 0f), Is.EqualTo(2));
	}

	[Test]
	public void BuildOrderPlan_PathGate_RejectsPathLongerThanBaseAllowance()
	{
		var service = BuildService(CoverWall(10, new Vector3(6f, 0f, 0f), 2f));
		var registry = new CoverSlotRegistry();
		var probe = new DetourPathProbe { ExtraDetour = 4.5f };
		var assignments = new CoverAssignmentService(registry, service, probe);
		var requests = new List<CoverAssignmentRequest>
		{
			new CoverAssignmentRequest
			{
				UnitId = 812,
				ProfileSignature = 1,
				StartPoint = new Vector3(1f, 0f, 0.45f),
				EndPoint = new Vector3(1f, 0f, 0.45f)
			}
		};
		var results = new List<CoverAssignmentResult>(2);

		int assigned = assignments.BuildOrderPlan(requests, new Vector3(6f, 0f, 2f), 4f, new Vector3(6f, 0f, 2f), 1, 0f, 2f, results);

		Assert.That(assigned, Is.EqualTo(0), "path must stay within base point path + max(4, R + 2)");
		Assert.That(results[0].HasSlot, Is.False);
	}

	[Test]
	public void BuildOrderPlan_FarUnit_TakesCover_WhenRelativeBudgetFits()
	{
		var service = BuildService(CoverWall(10, new Vector3(0f, 0f, 0f), 2f));
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = new List<CoverAssignmentRequest>
		{
			new CoverAssignmentRequest { UnitId = 811, ProfileSignature = 1, StartPoint = new Vector3(0f, 0f, 10f), EndPoint = new Vector3(0f, 0f, 1f) }
		};
		var results = new List<CoverAssignmentResult>(2);

		int assigned = assignments.BuildOrderPlan(requests, ClickOrigin, 2f, ClickOrigin, 1, 0f, 2f, results);

		Assert.That(assigned, Is.EqualTo(1), "unit travel distance is not capped by 2 x click radius");
		Assert.That(results[0].HasSlot, Is.True);
	}

	[Test]
	public void BuildOrderPlan_DeterministicTieBetweenCovers_PrefersLowerZoneId()
	{
		var service = BuildService(
			CoverWall(10, new Vector3(-2f, 0f, 0f), 2.5f),
			CoverWall(11, new Vector3(2f, 0f, 0f), 2.5f));
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = BuildRequests(3, new Vector3(0f, 0f, 1f));
		var results = new List<CoverAssignmentResult>(4);

		assignments.BuildOrderPlan(requests, ClickOrigin, 4f, ClickOrigin, 1, 0f, 2f, results);

		Assert.That(results[0].HasSlot && results[1].HasSlot && results[2].HasSlot, Is.True);
		Assert.That(results[0].ZoneId, Is.EqualTo(10));
		Assert.That(results[1].ZoneId, Is.EqualTo(11));
		Assert.That(results[2].ZoneId, Is.EqualTo(10), "after 1+1 the tie goes to the lower ZoneId");
	}

	[Test]
	public void BuildOrderPlan_OwnCommittedSlots_AreReusedAndCanSwapOnCommit()
	{
		var service = BuildService(CoverWall(10, new Vector3(0f, 0f, 0f), 2f));
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var candidates = new List<CoverSlot>(4);
		service.CollectCoverSideSlots(ClickOrigin, 2f, ClickOrigin, candidates);
		Assert.That(candidates.Count, Is.EqualTo(2));
		CoverSlot slotA = candidates[0];
		CoverSlot slotB = candidates[1];
		var requests = new List<CoverAssignmentRequest>
		{
			new CoverAssignmentRequest
			{
				UnitId = 301,
				ProfileSignature = 5,
				StartPoint = new Vector3(0f, 0f, 1f),
				EndPoint = slotA.Peek.Position
			}
		};
		var results = new List<CoverAssignmentResult>(2);

		assignments.BuildOrderPlan(requests, ClickOrigin, 2f, ClickOrigin, 5, 0f, 2f, results);
		int firstSlot = results[0].SlotId;
		Assert.That(firstSlot, Is.EqualTo(slotA.SlotId));
		Assert.That(assignments.CommitPreview(results, 5, 1f), Is.EqualTo(1));
		Assert.That(registry.GetState(firstSlot, 1f), Is.EqualTo(CoverSlotState.Reserved));

		assignments.BuildOrderPlan(requests, ClickOrigin, 2f, ClickOrigin, 5, 2f, 2f, results);
		Assert.That(results[0].HasSlot, Is.True);
		Assert.That(results[0].SlotId, Is.EqualTo(firstSlot), "repeat order by the same unit keeps its own committed slot");
		Assert.That(registry.GetState(firstSlot, 2f), Is.EqualTo(CoverSlotState.Reserved), "preview leaves own commitment reserved");
		Assert.That(assignments.TryGetAssignment(requests[0].UnitId, out UnitCoverAssignment assignment), Is.True);
		Assert.That(assignment.SlotId, Is.EqualTo(firstSlot), "preview does not replace committed cache");
		assignments.ReleasePreview();
		Assert.That(registry.GetState(firstSlot, 2f), Is.EqualTo(CoverSlotState.Reserved));

		CoverAssignmentRequest moved = requests[0];
		moved.EndPoint = slotB.Peek.Position;
		requests[0] = moved;
		assignments.BuildOrderPlan(requests, ClickOrigin, 2f, ClickOrigin, 5, 3f, 2f, results);
		int newSlot = results[0].SlotId;
		Assert.That(newSlot, Is.EqualTo(slotB.SlotId), "base point near the other slot selects it");
		Assert.That(assignments.CommitPreview(results, 5, 3f), Is.EqualTo(1));
		Assert.That(registry.GetState(firstSlot, 3f), Is.EqualTo(CoverSlotState.Free), "new order releases the old slot");
		Assert.That(registry.GetState(newSlot, 3f), Is.EqualTo(CoverSlotState.Reserved));
		Assert.That(assignments.TryGetAssignment(requests[0].UnitId, out assignment), Is.True);
		Assert.That(assignment.SlotId, Is.EqualTo(newSlot));
	}

	[Test]
	public void BuildOrderPlan_GroupRepeatOrder_KeepsAllCommittedSlots()
	{
		var service = BuildService(CoverWall(10, new Vector3(0f, 0f, 0f), 2f));
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = BuildRequests(2, new Vector3(0f, 0f, 1f));
		var results = new List<CoverAssignmentResult>(4);
		assignments.BuildOrderPlan(requests, ClickOrigin, 2f, ClickOrigin, 1, 0f, 2f, results);
		int firstA = results[0].SlotId;
		int firstB = results[1].SlotId;
		Assert.That(firstA, Is.Not.EqualTo(firstB));
		Assert.That(assignments.CommitPreview(results, 1, 1f), Is.EqualTo(2));

		assignments.BuildOrderPlan(requests, ClickOrigin, 2f, ClickOrigin, 1, 2f, 2f, results);
		Assert.That(results[0].HasSlot && results[1].HasSlot, Is.True, "repeat group order reuses own committed slots");
		Assert.That(results[0].SlotId, Is.Not.EqualTo(results[1].SlotId));
		Assert.That(assignments.CommitPreview(results, 1, 2f), Is.EqualTo(2));
		Assert.That(assignments.CommitmentCount, Is.EqualTo(2));
	}

	[Test]
	public void RuntimeClusterAssignment_GroupsZonesOfSameCornerPiece()
	{
		GameObject root = new GameObject("CornerPieceClusterTest");
		try
		{
			ArenaCoverPiece piece = root.AddComponent<ArenaCoverPiece>();
			piece.Configure(ArenaCoverPiece.Kind.Corner, ArenaCoverSpec.CornerHeight, ArenaCoverSpec.CornerWallLength, ArenaCoverSpec.WallThickness);
			GameObject armX = new GameObject("Arm_X");
			armX.transform.SetParent(root.transform, false);
			armX.transform.position = new Vector3(1.5f, 1.25f, 0f);
			BoxCollider boxX = armX.AddComponent<BoxCollider>();
			boxX.size = new Vector3(3f, 2.5f, 0.65f);
			GameObject armZ = new GameObject("Arm_Z");
			armZ.transform.SetParent(root.transform, false);
			armZ.transform.position = new Vector3(0f, 1.25f, 1.5f);
			BoxCollider boxZ = armZ.AddComponent<BoxCollider>();
			boxZ.size = new Vector3(0.65f, 2.5f, 3f);
			Physics.SyncTransforms();

			ProtectionZone zPlusX = WallWithNormal(20, new Vector3(0f, 0f, 1.5f), Vector3.forward, Vector3.right, 3f, 0);
			ProtectionZone zPlusZ = WallWithNormal(21, new Vector3(1.5f, 0f, 0f), Vector3.right, Vector3.forward, 3f, 0);
			var service = BuildService(zPlusX, zPlusZ);
			service.EnsureIndex();
			var candidates = new List<CoverSlot>(16);
			service.CollectCoverSideSlots(new Vector3(2f, 0f, 1.5f), 4f, new Vector3(5f, 0f, 1.5f), candidates);
			Assert.That(candidates.Count, Is.GreaterThan(0));
			for (int i = 0; i < candidates.Count; i++)
				Assert.That(candidates[i].ClusterId, Is.GreaterThan(0), "runtime cluster id assigned from ArenaCoverPiece");
			Assert.That(candidates[0].ClusterId, Is.EqualTo(candidates[candidates.Count - 1].ClusterId));
			for (int i = 0; i < candidates.Count; i++)
				Assert.That(candidates[i].ZoneId, Is.EqualTo(20), "approach from +x keeps the whole corner cluster on one arm");
		}
		finally
		{
			Object.DestroyImmediate(root);
		}
	}

	[Test]
	public void RuntimeClusterAssignment_DoesNotMergeNeighbouringPieces()
	{
		GameObject rootA = new GameObject("NeighbourPieceA");
		GameObject rootB = new GameObject("NeighbourPieceB");
		try
		{
			ArenaCoverPiece pieceA = rootA.AddComponent<ArenaCoverPiece>();
			pieceA.Configure(ArenaCoverPiece.Kind.StandingAimFence, ArenaCoverSpec.StandingAimCoverHeight, 1f, ArenaCoverSpec.WallThickness);
			BoxCollider boxA = rootA.AddComponent<BoxCollider>();
			boxA.size = new Vector3(1f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.WallThickness);
			rootA.transform.position = new Vector3(0f, ArenaCoverSpec.StandingAimCoverHeight * 0.5f, 0f);

			ArenaCoverPiece pieceB = rootB.AddComponent<ArenaCoverPiece>();
			pieceB.Configure(ArenaCoverPiece.Kind.StandingAimFence, ArenaCoverSpec.StandingAimCoverHeight, 1f, ArenaCoverSpec.WallThickness);
			BoxCollider boxB = rootB.AddComponent<BoxCollider>();
			boxB.size = new Vector3(1f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.WallThickness);
			rootB.transform.position = new Vector3(1.2f, ArenaCoverSpec.StandingAimCoverHeight * 0.5f, 0f);
			Physics.SyncTransforms();

			var service = BuildService(
				WallWithNormal(40, new Vector3(0f, 0f, 0f), Vector3.right, Vector3.forward, 1f, 0),
				WallWithNormal(41, new Vector3(1.2f, 0f, 0f), Vector3.right, Vector3.forward, 1f, 0));
			service.EnsureIndex();
			Assert.That(service.GetZone(40).ClusterId, Is.GreaterThan(0));
			Assert.That(service.GetZone(41).ClusterId, Is.GreaterThan(0));
			Assert.That(service.GetZone(40).ClusterId, Is.Not.EqualTo(service.GetZone(41).ClusterId),
				"each piece keeps its own cluster; nearby pieces must not merge by distance");
		}
		finally
		{
			Object.DestroyImmediate(rootA);
			Object.DestroyImmediate(rootB);
		}
	}

	[Test]
	public void CollectCoverSideSlots_IncludesCornerZoneOutsideRadius_AndFacesOutward()
	{
		Vector3 diag = new Vector3(0.70710678f, 0f, 0.70710678f);
		ProtectionZone armX = WallWithNormal(20, new Vector3(0f, 0f, 1.5f), Vector3.forward, Vector3.right, 3f, 7);
		ProtectionZone armZ = WallWithNormal(21, new Vector3(1.5f, 0f, 0f), Vector3.right, Vector3.forward, 3f, 7);
		ProtectionZone corner = CornerZoneAt(30, Vector3.zero, diag, 7);
		var service = BuildService(armX, armZ, corner);
		var candidates = new List<CoverSlot>(16);

		int count = service.CollectCoverSideSlots(new Vector3(0f, 0f, 1.5f), 0.2f, new Vector3(5f, 0f, 5f), candidates);

		Assert.That(count, Is.GreaterThan(0), "whole cluster must be included when only one arm lies inside radius");
		Assert.That(candidates[0].ZoneId, Is.EqualTo(30), "approach from the open diagonal selects the corner zone");
		Assert.That(candidates[0].ZoneType, Is.EqualTo(ProtectionZoneType.Corner));
		Vector3 outwardFromVertex = Flatten(candidates[0].Peek.Position - corner.CornerVertex).normalized;
		Assert.That(Vector3.Dot(candidates[0].Peek.Direction, outwardFromVertex), Is.GreaterThan(0.7f),
			"corner peek must look outward from the corner, not into the vertex");
		Assert.That(Vector3.Dot(candidates[0].Peek.Direction, diag), Is.GreaterThan(0.7f));
	}

	[Test]
	public void BuildOrderPlan_ClusterCorner_ChoosesOneApproachSide()
	{
		ProtectionZone zPlusX = WallWithNormal(20, new Vector3(0f, 0f, 1.5f), Vector3.forward, Vector3.right, 3f, 7);
		ProtectionZone zPlusZ = WallWithNormal(21, new Vector3(1.5f, 0f, 0f), Vector3.right, Vector3.forward, 3f, 7);
		var service = BuildService(zPlusX, zPlusZ);
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = BuildRequests(2, new Vector3(1.5f, 0f, 1.5f));
		var results = new List<CoverAssignmentResult>(4);

		assignments.BuildOrderPlan(requests, new Vector3(2f, 0f, 1.5f), 4f, new Vector3(5f, 0f, 1.5f), 1, 0f, 2f, results);

		Assert.That(results[0].HasSlot && results[1].HasSlot, Is.True);
		Assert.That(results[0].ZoneId, Is.EqualTo(20));
		Assert.That(results[1].ZoneId, Is.EqualTo(20), "both units approach the corner cluster from +x side only");
		Assert.That(results[0].SlotId, Is.Not.EqualTo(results[1].SlotId));

		assignments.ReleasePreview();
		results.Clear();
		assignments.BuildOrderPlan(requests, new Vector3(1.5f, 0f, 2f), 4f, new Vector3(1.5f, 0f, 5f), 1, 0f, 2f, results);
		Assert.That(results[0].HasSlot && results[1].HasSlot, Is.True);
		Assert.That(results[0].ZoneId, Is.EqualTo(21));
		Assert.That(results[1].ZoneId, Is.EqualTo(21), "approach from +z side switches the whole cluster to the +z side");
	}

	[Test]
	public void CommitPreview_UnitWithoutNewSlot_ReleasesOldCommitment()
	{
		var near = BuildService(CoverWall(10, new Vector3(0f, 0f, 0f), 2f));
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, near);
		var requests = BuildRequests(1, new Vector3(0f, 0f, 1f));
		var results = new List<CoverAssignmentResult>(2);
		assignments.BuildOrderPlan(requests, ClickOrigin, 2f, ClickOrigin, 1, 0f, 2f, results);
		int oldSlot = results[0].SlotId;
		Assert.That(assignments.CommitPreview(results, 1, 1f), Is.EqualTo(1));

		assignments.BuildOrderPlan(requests, new Vector3(30f, 0f, 30f), 2f, new Vector3(30f, 0f, 30f), 1, 2f, 2f, results);
		Assert.That(results[0].HasSlot, Is.False);
		Assert.That(assignments.CommitPreview(results, 1, 2f), Is.EqualTo(0));
		Assert.That(registry.GetState(oldSlot, 2f), Is.EqualTo(CoverSlotState.Free));
		Assert.That(assignments.TryGetAssignment(requests[0].UnitId, out _), Is.False);
	}

	[Test]
	public void Commitment_InvalidatedByProfileGeometryOccupiesAndReleases()
	{
		var service = BuildService(CoverWall(10, new Vector3(0f, 0f, 0f), 2f));
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = BuildRequests(2, new Vector3(0f, 0f, 1f));
		CoverAssignmentRequest firstRequest = requests[0];
		CoverAssignmentRequest secondRequest = requests[1];
		firstRequest.ProfileSignature = 21;
		secondRequest.ProfileSignature = 22;
		requests[0] = firstRequest;
		requests[1] = secondRequest;
		var results = new List<CoverAssignmentResult>(4);
		assignments.BuildOrderPlan(requests, ClickOrigin, 2f, ClickOrigin, 7, 0f, 2f, results);
		Assert.That(assignments.CommitPreview(results, 7, 0f), Is.EqualTo(2));

		Assert.That(assignments.InvalidateOnProfile(requests[0].UnitId, 21), Is.EqualTo(0), "same profile stays valid");
		Assert.That(assignments.InvalidateOnProfile(requests[0].UnitId, 99), Is.EqualTo(1), "equipment change invalidates");
		Assert.That(assignments.TryGetAssignment(requests[0].UnitId, out _), Is.False);
		Assert.That(registry.GetState(results[0].SlotId, 0f), Is.EqualTo(CoverSlotState.Free));

		Assert.That(assignments.TryOccupy(requests[1].UnitId, 1f), Is.True);
		Assert.That(registry.GetState(results[1].SlotId, 1f), Is.EqualTo(CoverSlotState.Occupied));
		Assert.That(assignments.InvalidateOnGeometry(8), Is.EqualTo(1));
		Assert.That(registry.GetState(results[1].SlotId, 1f), Is.EqualTo(CoverSlotState.Free));
		Assert.That(assignments.CommitmentCount, Is.EqualTo(0));
	}

	[Test]
	public void QuerySlotsNear_SelectsSingleTargetZone_AllSideSlots()
	{
		ProtectionZone zoneA = CoverWall(30, new Vector3(0f, 0f, 0f), 4f);
		ProtectionZone zoneB = CoverWall(31, new Vector3(-1.55f, 0f, 1.30f), 1f);
		var service = BuildService(zoneA, zoneB);
		var results = new List<CoverSlot>(8);

		service.QuerySlotsNear(new Vector3(-1.55f, 0f, 0.55f), 3f, results);

		Assert.That(results.Count, Is.EqualTo(4), "4 m wall gives four slots with 0.80 m step; secondary zone is not mixed in");
		for (int i = 0; i < results.Count; i++)
			Assert.That(results[i].ZoneId, Is.EqualTo(30));
		Assert.That(results[0].Anchor.x, Is.EqualTo(-1.55f).Within(0.001f), "slot nearest cursor comes first");
	}

	[Test]
	public void QuerySlotsNear_Obstacle_SelectsOnlyCursorFacingSide()
	{
		var service = BuildService(Obstacle(40, Vector3.zero, 1f, 1f));
		var results = new List<CoverSlot>(8);

		service.QuerySlotsNear(new Vector3(0f, 0f, 1.2f), 3f, results);

		Assert.That(results.Count, Is.EqualTo(1), "1 m crate uses only the face facing the cursor, not all four faces");
		Assert.That(results[0].ZoneId, Is.EqualTo(40));
		Assert.That(results[0].Anchor.z, Is.GreaterThan(0.9f));
	}

	[Test]
	public void QuerySlotsNear_Opening_ChoosesCursorSide()
	{
		var service = BuildService(Opening(41));
		var results = new List<CoverSlot>(8);

		service.QuerySlotsNear(new Vector3(0f, 0f, 1.0f), 3f, results);
		Assert.That(results.Count, Is.EqualTo(2), "each opening face exposes left/right side-jamb slots");
		for (int i = 0; i < results.Count; i++)
		{
			Assert.That(results[i].Anchor.z, Is.EqualTo(CoverSlotSpec.Standoff).Within(0.001f));
			Assert.That(results[i].Facing.z, Is.EqualTo(-1f).Within(0.001f));
			Assert.That(results[i].Peek.Kind, Is.Not.EqualTo(CoverPeekKind.DirectStanding));
		}

		service.QuerySlotsNear(new Vector3(0f, 0f, -1.0f), 3f, results);
		Assert.That(results.Count, Is.EqualTo(2));
		for (int i = 0; i < results.Count; i++)
		{
			Assert.That(results[i].Anchor.z, Is.EqualTo(-CoverSlotSpec.Standoff).Within(0.001f));
			Assert.That(results[i].Facing.z, Is.EqualTo(1f).Within(0.001f));
		}
	}

	[Test]
	public void TrySelectTargetZone_HintTop_ChoosesCameraFacingObstacleWindowAndWall()
	{
		var obstacleService = BuildService(Obstacle(42, Vector3.zero, 1f, 1f));
		var results = new List<CoverSlot>(8);
		Assert.That(obstacleService.TrySelectTargetZone(new Vector3(0f, 0f, 2f), 3f,
			new Vector3(0f, 0f, -5f), true, new Vector3(0f, 0.75f, 0f), Vector3.up, out CoverSlotTarget obstacleTarget), Is.True);
		Assert.That(obstacleTarget.ActiveNormal.z, Is.EqualTo(-1f).Within(0.001f), "top hit must pick camera side, not ground side behind");
		obstacleService.QueryTargetSlots(obstacleTarget, new Vector3(0f, 0f, 2f), results);
		Assert.That(results.Count, Is.EqualTo(1));
		Assert.That(results[0].Anchor.z, Is.LessThan(-0.9f));

		var windowZone = new ProtectionZone
		{
			ZoneId = 43,
			GeometryType = ProtectionZoneType.Window,
			Center = Vector3.zero,
			OpeningCenter = Vector3.zero,
			Axis = Vector3.right,
			OpeningAxis = Vector3.right,
			SurfaceNormal = Vector3.forward,
			Width = 1.2f,
			OpeningWidth = 1.2f,
			LeftOffset = 0.6f,
			RightOffset = 0.6f,
			Depth = 0.65f,
			ProtectionHeight = 2f,
			WindowCenter = Vector3.zero,
			WindowAxis = Vector3.right,
			WindowWidth = 1.2f,
			HasTransparentPane = true,
			Capabilities = ProtectionCapabilities.CanObserveThrough | ProtectionCapabilities.CanPeek,
			GeometryVersion = 1
		};
		var windowService = BuildService(windowZone);
		Assert.That(windowService.TrySelectTargetZone(new Vector3(0f, 0f, 2f), 3f,
			new Vector3(0f, 0f, -5f), true, new Vector3(0f, 1f, 0f), Vector3.up, out CoverSlotTarget windowTarget), Is.True);
		Assert.That(windowTarget.ActiveNormal.z, Is.EqualTo(-1f).Within(0.001f), "window top hit must use camera side");
		windowService.QueryTargetSlots(windowTarget, new Vector3(0f, 0f, 2f), results);
		Assert.That(results.Count, Is.EqualTo(2), "window face exposes both jamb-side slots");
		for (int i = 0; i < results.Count; i++)
		{
			Assert.That(results[i].Anchor.z, Is.EqualTo(-CoverSlotSpec.Standoff).Within(0.001f));
			Assert.That(results[i].Peek.Kind == CoverPeekKind.SideLeft || results[i].Peek.Kind == CoverPeekKind.SideRight, Is.True);
		}

		ProtectionZone wallNear = CoverWall(44, new Vector3(0f, 0f, 0.2f), 4f);
		ProtectionZone wallFar = CoverWall(45, new Vector3(0f, 0f, -0.2f), 4f);
		wallFar.SurfaceNormal = Vector3.back;
		var wallService = BuildService(wallNear, wallFar);
		Assert.That(wallService.TrySelectTargetZone(new Vector3(0f, 0f, 3f), 3f,
			new Vector3(0f, 0f, -5f), true, new Vector3(0f, 0.75f, 0f), Vector3.up, out CoverSlotTarget wallTarget), Is.True);
		Assert.That(wallTarget.ZoneId, Is.EqualTo(45), "top hit tie between opposite wall faces must prefer camera-facing face");
		Assert.That(wallTarget.ActiveNormal.z, Is.EqualTo(-1f).Within(0.001f));
	}

	private static void AssertSplit(List<CoverAssignmentResult> _results, int _zoneId, int _expected, string _message = null)
	{
		int count = 0;
		for (int i = 0; i < _results.Count; i++)
		{
			if (_results[i].HasSlot && _results[i].ZoneId == _zoneId)
				count++;
		}

		Assert.That(count, Is.EqualTo(_expected), _message ?? $"zone {_zoneId} must receive {_expected} units");
	}

	private static List<CoverAssignmentRequest> BuildRequests(int _count, Vector3 _start)
	{
		var requests = new List<CoverAssignmentRequest>(_count);
		for (int i = 0; i < _count; i++)
		{
			requests.Add(new CoverAssignmentRequest
			{
				UnitId = 1000 + i,
				ProfileSignature = 1,
				StartPoint = _start + new Vector3((i % 4) * 0.25f, 0f, (i / 4) * 0.25f),
				EndPoint = _start
			});
		}

		return requests;
	}

	private static ProtectionZone CornerZoneAt(int _zoneId, Vector3 _vertex, Vector3 _facing, int _clusterId)
	{
		Vector3 forward = new Vector3(_facing.x, 0f, _facing.z).normalized;
		Vector3 shoulderA = Quaternion.Euler(0f, -45f, 0f) * forward;
		Vector3 shoulderB = Quaternion.Euler(0f, 45f, 0f) * forward;
		return new ProtectionZone
		{
			ZoneId = _zoneId,
			ClusterId = _clusterId,
			GeometryType = ProtectionZoneType.Corner,
			Center = _vertex + forward * 0.35f,
			Axis = forward,
			Width = 1.8f,
			Depth = 0.6f,
			ProtectionHeight = ArenaCoverSpec.TallWallHeight,
			SurfaceNormal = forward,
			Capabilities = ProtectionCapabilities.CanPeek,
			CornerFacing = forward,
			CornerNormalA = shoulderA,
			CornerNormalB = shoulderB,
			CornerDirectionA = shoulderA,
			CornerDirectionB = shoulderB,
			CornerVertex = _vertex,
			CornerMinRadius = 0.3f,
			CornerMaxRadius = 0.9f,
			CornerHalfAngleDegrees = 45f,
			CornerOrientation = CoverCornerOrientation.Inner
		};
	}

	private static Vector3 Flatten(Vector3 _value)
	{
		_value.y = 0f;
		return _value;
	}

	private static ProtectionZone CoverWall(int _zoneId, Vector3 _center, float _width)
	{
		return WallWithNormal(_zoneId, _center, Vector3.right, Vector3.forward, _width, 0);
	}

	private static ProtectionZone WallWithNormal(
		int _zoneId,
		Vector3 _center,
		Vector3 _axis,
		Vector3 _normal,
		float _width,
		int _clusterId)
	{
		return new ProtectionZone
		{
			ZoneId = _zoneId,
			ClusterId = _clusterId,
			GeometryType = ProtectionZoneType.Wall,
			Center = _center,
			Axis = _axis,
			Width = _width,
			Depth = 0.65f,
			ProtectionHeight = ArenaCoverSpec.StandingAimCoverHeight,
			SurfaceNormal = _normal,
			GeometryVersion = 1
		};
	}

	private static ProtectionZone Obstacle(int _zoneId, Vector3 _center, float _width, float _depth)
	{
		return new ProtectionZone
		{
			ZoneId = _zoneId,
			GeometryType = ProtectionZoneType.Obstacle,
			Center = _center,
			Axis = Vector3.forward,
			Width = _width,
			Depth = _depth,
			ProtectionHeight = ArenaCoverSpec.StandingAimCoverHeight,
			ObstacleExtents = new Vector3(_width, ArenaCoverSpec.StandingAimCoverHeight, _depth),
			Capabilities = ProtectionCapabilities.CanPeek,
			GeometryVersion = 1
		};
	}

	private static ProtectionZone Opening(int _zoneId)
	{
		return new ProtectionZone
		{
			ZoneId = _zoneId,
			GeometryType = ProtectionZoneType.Opening,
			Center = Vector3.zero,
			OpeningCenter = Vector3.zero,
			Axis = Vector3.right,
			OpeningAxis = Vector3.right,
			SurfaceNormal = Vector3.forward,
			Width = 1.6f,
			OpeningWidth = 1.6f,
			LeftOffset = 0.8f,
			RightOffset = 0.8f,
			Depth = 0.65f,
			ProtectionHeight = 2f,
			Capabilities = ProtectionCapabilities.CanStepLeft | ProtectionCapabilities.CanStepRight | ProtectionCapabilities.CanPeek,
			GeometryVersion = 1
		};
	}

	private static CoverSlotService BuildService(params ProtectionZone[] _zones)
	{
		var records = new List<BakedProtectionZoneRecord>(_zones.Length);
		for (int i = 0; i < _zones.Length; i++)
			records.Add(BakedProtectionZoneRecord.FromZone(_zones[i]));
		return new CoverSlotService(
			records,
			1,
			NullCoverSlotValidator.Instance,
			new Bounds(Vector3.zero, new Vector3(80f, 4f, 80f)));
	}

	private sealed class ScriptedPathProbe : ICoverPathProbe
	{
		public float PathOverride = -1f;

		public bool TryGetLength(Vector3 _from, Vector3 _to, out float _length)
		{
			if (PathOverride >= 0f)
			{
				_length = PathOverride;
				return true;
			}

			float dx = _from.x - _to.x;
			float dz = _from.z - _to.z;
			_length = Mathf.Sqrt(dx * dx + dz * dz);
			return true;
		}
	}

	private sealed class DetourPathProbe : ICoverPathProbe
	{
		public float ExtraDetour;

		public bool TryGetLength(Vector3 _from, Vector3 _to, out float _length)
		{
			float dx = _from.x - _to.x;
			float dz = _from.z - _to.z;
			float direct = Mathf.Sqrt(dx * dx + dz * dz);
			_length = direct < 0.01f ? 0f : direct + ExtraDetour;
			return true;
		}
	}

	private sealed class PerStartPathProbe : ICoverPathProbe
	{
		public Vector3 BlockedStart;
		public float BlockedPath;

		public bool TryGetLength(Vector3 _from, Vector3 _to, out float _length)
		{
			if ((_from - BlockedStart).sqrMagnitude < 0.01f)
			{
				_length = BlockedPath;
				return true;
			}

			float dx = _from.x - _to.x;
			float dz = _from.z - _to.z;
			_length = Mathf.Sqrt(dx * dx + dz * dz);
			return true;
		}
	}
}
