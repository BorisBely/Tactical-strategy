using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Slot lifecycle, preview session, committed cache and group assignment contract (stage 2).
/// </summary>
public sealed class CoverSlotRegistryAndAssignmentTests
{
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
	public void Registry_PreviewExpiresOnRead_WhenTtlPassed()
	{
		var registry = new CoverSlotRegistry();
		Assert.That(registry.TryPreview(2501, 7, 1, 10f, 2f), Is.True);
		Assert.That(registry.GetState(2501, 11.9f), Is.EqualTo(CoverSlotState.Preview));
		Assert.That(registry.GetState(2501, 12.1f), Is.EqualTo(CoverSlotState.Free), "expired preview reads as Free");
		Assert.That(registry.TryGetOwner(2501, 12.1f, out _, out _), Is.False);
		Assert.That(registry.CountState(CoverSlotState.Preview, 12.1f), Is.EqualTo(0));
		Assert.That(registry.SweepExpired(12.1f), Is.EqualTo(1));
	}

	[Test]
	public void Registry_PreviewTtl_IsSweptExplicitly()
	{
		var registry = new CoverSlotRegistry();
		Assert.That(registry.TryPreview(2001, 7, 1, 10f, 2f), Is.True);
		Assert.That(registry.SweepExpired(11.9f), Is.EqualTo(0));
		Assert.That(registry.GetState(2001, 11.9f), Is.EqualTo(CoverSlotState.Preview));
		Assert.That(registry.SweepExpired(12.1f), Is.EqualTo(1));
		Assert.That(registry.GetState(2001, 12.1f), Is.EqualTo(CoverSlotState.Free));
	}

	[Test]
	public void Registry_ReleasePreviewSession_KeepsReservedState()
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
	public void Preview_AssignsNearestSlotsInOrder_ThenLocalFallback()
	{
		CoverSlotService service = BuildTwoSlotWallService(out List<CoverSlot> candidates);
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = new List<CoverAssignmentRequest>
		{
			new CoverAssignmentRequest { UnitId = 101, ProfileSignature = 1, EndPoint = new Vector3(0f, 0f, 0.9f) },
			new CoverAssignmentRequest { UnitId = 102, ProfileSignature = 2, EndPoint = new Vector3(0f, 0f, 0.9f) },
			new CoverAssignmentRequest { UnitId = 103, ProfileSignature = 3, EndPoint = new Vector3(0f, 0f, 0.9f) }
		};
		var results = new List<CoverAssignmentResult>(4);

		int assigned = assignments.BuildPreview(requests, candidates, 1, 0f, 2f, results);

		Assert.That(assigned, Is.EqualTo(3), "every selected unit gets a slot or a local fallback");
		Assert.That(results.Count, Is.EqualTo(3));
		Assert.That(results[0].HasSlot, Is.True);
		Assert.That(results[1].HasSlot, Is.True);
		Assert.That(results[2].HasSlot, Is.True);
		Assert.That(results[0].IsFallback, Is.False);
		Assert.That(results[1].IsFallback, Is.False);
		Assert.That(results[2].IsFallback, Is.True, "third unit overflows to a local fallback");
		Assert.That(results[0].SlotId, Is.Not.EqualTo(results[1].SlotId));
		Assert.That(results[2].ZoneId, Is.EqualTo(10));
		Assert.That(registry.GetState(results[0].SlotId, 0f), Is.EqualTo(CoverSlotState.Preview));
		Assert.That(registry.GetState(results[1].SlotId, 0f), Is.EqualTo(CoverSlotState.Preview));
		Assert.That(registry.GetState(results[2].SlotId, 0f), Is.EqualTo(CoverSlotState.Preview));

		assignments.ReleasePreview();
		Assert.That(registry.CountState(CoverSlotState.Preview, 0f), Is.EqualTo(0));
	}

	[Test]
	public void Preview_SkipsOccupiedSlot_AndDoesNotSearchOtherCovers()
	{
		CoverSlotService service = BuildTwoSlotWallService(out List<CoverSlot> candidates);
		var registry = new CoverSlotRegistry();
		Assert.That(registry.TryOccupy(candidates[0].SlotId, 500, 1), Is.True);
		var assignments = new CoverAssignmentService(registry, service);
		var requests = new List<CoverAssignmentRequest>
		{
			new CoverAssignmentRequest { UnitId = 201, ProfileSignature = 1, EndPoint = new Vector3(0f, 0f, 0.9f) }
		};
		var results = new List<CoverAssignmentResult>(2);
		assignments.BuildPreview(requests, candidates, 1, 0f, 2f, results);

		Assert.That(results[0].HasSlot, Is.True);
		Assert.That(results[0].SlotId, Is.EqualTo(candidates[1].SlotId), "free slot of the same cover must be used");

		var empty = new List<CoverSlot>();
		assignments.BuildPreview(requests, empty, 1, 0f, 2f, results);
		Assert.That(results.Count, Is.EqualTo(1), "result still present for every selected unit");
		Assert.That(results[0].HasSlot, Is.False, "no candidates => no global cover search");
	}

	[Test]
	public void Commit_PersistsAssignment_AndPreviewDoesNotReplaceIt()
	{
		CoverSlotService service = BuildTwoSlotWallService(out List<CoverSlot> candidates);
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = new List<CoverAssignmentRequest>
		{
			new CoverAssignmentRequest { UnitId = 301, ProfileSignature = 11, EndPoint = new Vector3(0f, 0f, 0.9f) }
		};
		var results = new List<CoverAssignmentResult>(2);
		assignments.BuildPreview(requests, candidates, 5, 0f, 2f, results);
		int committedSlot = results[0].SlotId;
		Assert.That(assignments.CommitPreview(results, 5, 1f), Is.EqualTo(1));
		Assert.That(assignments.TryGetAssignment(301, out UnitCoverAssignment assignment), Is.True);
		Assert.That(assignment.SlotId, Is.EqualTo(committedSlot));
		Assert.That(registry.GetState(committedSlot, 1f), Is.EqualTo(CoverSlotState.Reserved));

		assignments.BuildPreview(requests, candidates, 5, 2f, 2f, results);
		Assert.That(results[0].HasSlot, Is.True);
		Assert.That(results[0].SlotId, Is.Not.EqualTo(committedSlot), "hover preview skips the committed slot");
		Assert.That(assignments.TryGetAssignment(301, out assignment), Is.True);
		Assert.That(assignment.SlotId, Is.EqualTo(committedSlot), "preview does not replace committed cache");
		assignments.ReleasePreview();
		Assert.That(registry.GetState(committedSlot, 2f), Is.EqualTo(CoverSlotState.Reserved));
		Assert.That(assignments.TryGetAssignment(301, out assignment), Is.True);

		Assert.That(assignments.IsAssignmentValid(301, 5, 11), Is.True);
		Assert.That(assignments.IsAssignmentValid(301, 6, 11), Is.False);
		Assert.That(assignments.IsAssignmentValid(301, 5, 12), Is.False);
	}

	[Test]
	public void Commitment_InvalidatedByProfileGeometryOrderAndOccupies()
	{
		CoverSlotService service = BuildTwoSlotWallService(out List<CoverSlot> candidates);
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = new List<CoverAssignmentRequest>
		{
			new CoverAssignmentRequest { UnitId = 401, ProfileSignature = 21, EndPoint = new Vector3(0f, 0f, 0.9f) },
			new CoverAssignmentRequest { UnitId = 402, ProfileSignature = 22, EndPoint = new Vector3(0f, 0f, 0.9f) }
		};
		var results = new List<CoverAssignmentResult>(2);
		assignments.BuildPreview(requests, candidates, 7, 0f, 2f, results);
		Assert.That(assignments.CommitPreview(results, 7, 0f), Is.EqualTo(2));

		Assert.That(assignments.InvalidateOnProfile(401, 21), Is.EqualTo(0), "same profile stays valid");
		Assert.That(assignments.InvalidateOnProfile(401, 99), Is.EqualTo(1), "equipment change invalidates");
		Assert.That(assignments.TryGetAssignment(401, out _), Is.False);
		Assert.That(registry.GetState(results[0].SlotId, 0f), Is.EqualTo(CoverSlotState.Free));

		Assert.That(assignments.TryOccupy(402, 1f), Is.True);
		Assert.That(registry.GetState(results[1].SlotId, 1f), Is.EqualTo(CoverSlotState.Occupied));

		Assert.That(assignments.InvalidateOnGeometry(8), Is.EqualTo(1), "re-bake invalidates old geometry");
		Assert.That(registry.GetState(results[1].SlotId, 1f), Is.EqualTo(CoverSlotState.Free));
		Assert.That(assignments.CommitmentCount, Is.EqualTo(0));

		assignments.CommitPreview(results, 7, 0f);
		assignments.ReleaseUnit(401);
		Assert.That(assignments.TryGetAssignment(401, out _), Is.False);
		Assert.That(registry.GetState(results[0].SlotId, 0f), Is.EqualTo(CoverSlotState.Free));
	}

	[Test]
	public void CommitPreview_SecondOrder_ReleasesOldSlot()
	{
		CoverSlotService service = BuildTwoSlotWallService(out List<CoverSlot> candidates);
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = new List<CoverAssignmentRequest>
		{
			new CoverAssignmentRequest { UnitId = 601, ProfileSignature = 31, EndPoint = new Vector3(0f, 0f, 0.9f) }
		};
		var results = new List<CoverAssignmentResult>(2);
		assignments.BuildPreview(requests, candidates, 1, 0f, 2f, results);
		int firstSlot = results[0].SlotId;
		Assert.That(assignments.CommitPreview(results, 1, 0f), Is.EqualTo(1));

		assignments.BuildPreview(requests, candidates, 1, 2f, 2f, results);
		int secondSlot = results[0].SlotId;
		Assert.That(secondSlot, Is.Not.EqualTo(firstSlot));
		Assert.That(assignments.CommitPreview(results, 1, 2f), Is.EqualTo(1));

		Assert.That(registry.GetState(firstSlot, 2f), Is.EqualTo(CoverSlotState.Free), "new order releases the old slot");
		Assert.That(assignments.TryGetAssignment(601, out UnitCoverAssignment assignment), Is.True);
		Assert.That(assignment.SlotId, Is.EqualTo(secondSlot));
		Assert.That(assignments.CommitmentCount, Is.EqualTo(1));
	}

	[Test]
	public void Commit_SkipsFallbacks()
	{
		CoverSlotService service = BuildTwoSlotWallService(out List<CoverSlot> candidates);
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = new List<CoverAssignmentRequest>(3)
		{
			new CoverAssignmentRequest { UnitId = 501, ProfileSignature = 1, EndPoint = new Vector3(0f, 0f, 0.9f) },
			new CoverAssignmentRequest { UnitId = 502, ProfileSignature = 1, EndPoint = new Vector3(0f, 0f, 0.9f) },
			new CoverAssignmentRequest { UnitId = 503, ProfileSignature = 1, EndPoint = new Vector3(0f, 0f, 0.9f) }
		};
		var results = new List<CoverAssignmentResult>(4);
		assignments.BuildPreview(requests, candidates, 1, 0f, 2f, results);
		Assert.That(results[2].IsFallback, Is.True);
		Assert.That(assignments.CommitPreview(results, 1, 0f), Is.EqualTo(2), "fallback is not a committed cover slot");
		Assert.That(assignments.CommitmentCount, Is.EqualTo(2));
	}

	[Test]
	public void Preview_FollowsCandidateOrder_PrimaryZoneBeforeCloserSecondary()
	{
		CoverSlotService service = BuildTwoSlotWallService(out List<CoverSlot> candidates);
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		CoverSlot secondary = SyntheticSlot(20, 20000, new Vector3(0f, 0f, 0.45f), CoverPeekKind.Window);
		var ordered = new List<CoverSlot> { candidates[0], secondary };
		var requests = new List<CoverAssignmentRequest>
		{
			new CoverAssignmentRequest { UnitId = 701, ProfileSignature = 1, EndPoint = new Vector3(0f, 0f, 0.45f) }
		};
		var results = new List<CoverAssignmentResult>(2);

		assignments.BuildPreview(requests, ordered, 1, 0f, 2f, results);

		Assert.That(results[0].HasSlot, Is.True);
		Assert.That(results[0].IsFallback, Is.False);
		Assert.That(results[0].ZoneId, Is.EqualTo(10), "primary candidate list order must beat a nearer secondary slot");
		Assert.That(results[0].SlotId, Is.EqualTo(candidates[0].SlotId));
	}

	[Test]
	public void Preview_Fallback_UsesFirstCandidateZone_NotNearest()
	{
		CoverSlotService service = BuildTwoSlotWallService(out List<CoverSlot> candidates);
		var registry = new CoverSlotRegistry();
		CoverSlot secondary = SyntheticSlot(20, 20000, new Vector3(0f, 0f, 0.45f), CoverPeekKind.Window);
		Assert.That(registry.TryOccupy(candidates[0].SlotId, 900, 1), Is.True);
		Assert.That(registry.TryOccupy(candidates[1].SlotId, 901, 1), Is.True);
		Assert.That(registry.TryOccupy(secondary.SlotId, 902, 1), Is.True);
		var assignments = new CoverAssignmentService(registry, service);
		var ordered = new List<CoverSlot> { candidates[0], candidates[1], secondary };
		var requests = new List<CoverAssignmentRequest>
		{
			new CoverAssignmentRequest { UnitId = 702, ProfileSignature = 1, EndPoint = new Vector3(0f, 0f, 0.45f) }
		};
		var results = new List<CoverAssignmentResult>(2);

		assignments.BuildPreview(requests, ordered, 1, 0f, 2f, results);

		Assert.That(results[0].HasSlot, Is.True, "local fallback of the primary cover must be used");
		Assert.That(results[0].IsFallback, Is.True);
		Assert.That(results[0].ZoneId, Is.EqualTo(10), "fallback zone follows the candidate order, not endpoint distance");
	}

	[Test]
	public void QuerySlotsNear_SelectsSingleTargetZone_AllSideSlots()
	{
		ProtectionZone zoneA = LowWall(30, new Vector3(0f, 0f, 0f), 4f);
		ProtectionZone zoneB = LowWall(31, new Vector3(-1.55f, 0f, 1.30f), 1f);
		var records = new List<BakedProtectionZoneRecord>
		{
			BakedProtectionZoneRecord.FromZone(zoneA),
			BakedProtectionZoneRecord.FromZone(zoneB)
		};
		var service = new CoverSlotService(records, 1, NullCoverSlotValidator.Instance, new Bounds(Vector3.zero, new Vector3(40f, 4f, 40f)));
		var results = new List<CoverSlot>(8);

		service.QuerySlotsNear(new Vector3(-1.55f, 0f, 0.55f), CoverSlotSpec.HoverRadius, results);

		Assert.That(results.Count, Is.EqualTo(4), "4 m wall gives four slots with 0.80 m step; secondary zone is not mixed in");
		for (int i = 0; i < results.Count; i++)
			Assert.That(results[i].ZoneId, Is.EqualTo(30));
		Assert.That(results[0].Anchor.x, Is.EqualTo(-1.55f).Within(0.001f), "slot nearest cursor comes first");
	}

	[Test]
	public void QuerySlotsNear_Obstacle_SelectsOnlyCursorFacingSide()
	{
		var zone = new ProtectionZone
		{
			ZoneId = 40,
			GeometryType = ProtectionZoneType.Obstacle,
			Center = Vector3.zero,
			Axis = Vector3.forward,
			Width = 1.0f,
			Depth = 0.65f,
			ProtectionHeight = ArenaCoverSpec.LowFenceHeight,
			ObstacleExtents = new Vector3(1.0f, ArenaCoverSpec.LowFenceHeight, 1.0f),
			Capabilities = ProtectionCapabilities.CanPeek,
			GeometryVersion = 1
		};
		var records = new List<BakedProtectionZoneRecord> { BakedProtectionZoneRecord.FromZone(zone) };
		var service = new CoverSlotService(records, 1, NullCoverSlotValidator.Instance, new Bounds(Vector3.zero, new Vector3(40f, 4f, 40f)));
		var results = new List<CoverSlot>(8);

		service.QuerySlotsNear(new Vector3(0f, 0f, 1.2f), CoverSlotSpec.HoverRadius, results);

		Assert.That(results.Count, Is.EqualTo(1), "1 m crate uses only the face facing the cursor, not all four faces");
		Assert.That(results[0].ZoneId, Is.EqualTo(40));
		Assert.That(results[0].Anchor.z, Is.GreaterThan(0.9f));
	}

	[Test]
	public void QuerySlotsNear_Opening_ChoosesCursorSide()
	{
		var zone = new ProtectionZone
		{
			ZoneId = 41,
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
		var records = new List<BakedProtectionZoneRecord> { BakedProtectionZoneRecord.FromZone(zone) };
		var service = new CoverSlotService(records, 1, NullCoverSlotValidator.Instance, new Bounds(Vector3.zero, new Vector3(40f, 4f, 40f)));
		var results = new List<CoverSlot>(8);

		service.QuerySlotsNear(new Vector3(0f, 0f, 1.0f), CoverSlotSpec.HoverRadius, results);
		Assert.That(results.Count, Is.EqualTo(1));
		Assert.That(results[0].Anchor.z, Is.EqualTo(CoverSlotSpec.Standoff).Within(0.001f));
		Assert.That(results[0].Facing.z, Is.EqualTo(-1f).Within(0.001f));

		service.QuerySlotsNear(new Vector3(0f, 0f, -1.0f), CoverSlotSpec.HoverRadius, results);
		Assert.That(results.Count, Is.EqualTo(1));
		Assert.That(results[0].Anchor.z, Is.EqualTo(-CoverSlotSpec.Standoff).Within(0.001f));
		Assert.That(results[0].Facing.z, Is.EqualTo(1f).Within(0.001f));
	}

	[Test]
	public void TrySelectTargetZone_HintTop_ChoosesCameraFacingObstacleWindowAndWall()
	{
		var obstacle = new ProtectionZone
		{
			ZoneId = 42,
			GeometryType = ProtectionZoneType.Obstacle,
			Center = Vector3.zero,
			Axis = Vector3.forward,
			Width = 1.0f,
			Depth = 0.65f,
			ProtectionHeight = ArenaCoverSpec.LowFenceHeight,
			ObstacleExtents = new Vector3(1.0f, ArenaCoverSpec.LowFenceHeight, 1.0f),
			Capabilities = ProtectionCapabilities.CanPeek,
			GeometryVersion = 1
		};
		var obstacleService = new CoverSlotService(
			new List<BakedProtectionZoneRecord> { BakedProtectionZoneRecord.FromZone(obstacle) },
			1, NullCoverSlotValidator.Instance, new Bounds(Vector3.zero, new Vector3(40f, 4f, 40f)));
		var results = new List<CoverSlot>(8);
		Assert.That(obstacleService.TrySelectTargetZone(new Vector3(0f, 0f, 2f), CoverSlotSpec.HoverRadius,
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
		var windowService = new CoverSlotService(
			new List<BakedProtectionZoneRecord> { BakedProtectionZoneRecord.FromZone(windowZone) },
			1, NullCoverSlotValidator.Instance, new Bounds(Vector3.zero, new Vector3(40f, 4f, 40f)));
		Assert.That(windowService.TrySelectTargetZone(new Vector3(0f, 0f, 2f), CoverSlotSpec.HoverRadius,
			new Vector3(0f, 0f, -5f), true, new Vector3(0f, 1f, 0f), Vector3.up, out CoverSlotTarget windowTarget), Is.True);
		Assert.That(windowTarget.ActiveNormal.z, Is.EqualTo(-1f).Within(0.001f), "window top hit must use camera side");
		windowService.QueryTargetSlots(windowTarget, new Vector3(0f, 0f, 2f), results);
		Assert.That(results.Count, Is.EqualTo(1));
		Assert.That(results[0].Anchor.z, Is.EqualTo(-CoverSlotSpec.Standoff).Within(0.001f));

		var wallNear = LowWall(44, new Vector3(0f, 0f, 0.2f), 4f);
		var wallFar = LowWall(45, new Vector3(0f, 0f, -0.2f), 4f);
		wallFar.SurfaceNormal = Vector3.back;
		var wallService = new CoverSlotService(
			new List<BakedProtectionZoneRecord>
			{
				BakedProtectionZoneRecord.FromZone(wallNear),
				BakedProtectionZoneRecord.FromZone(wallFar)
			},
			1, NullCoverSlotValidator.Instance, new Bounds(Vector3.zero, new Vector3(40f, 4f, 40f)));
		Assert.That(wallService.TrySelectTargetZone(new Vector3(0f, 0f, 3f), CoverSlotSpec.HoverRadius,
			new Vector3(0f, 0f, -5f), true, new Vector3(0f, 0.75f, 0f), Vector3.up, out CoverSlotTarget wallTarget), Is.True);
		Assert.That(wallTarget.ZoneId, Is.EqualTo(45), "top hit tie between opposite wall faces must prefer camera-facing face");
		Assert.That(wallTarget.ActiveNormal.z, Is.EqualTo(-1f).Within(0.001f));
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}

	[Test]
	public void Preview_PathGate_RejectsDetour_AndFallsBackToOrdinaryPoint()
	{
		CoverSlotService service = BuildTwoSlotWallService(out List<CoverSlot> candidates);
		var registry = new CoverSlotRegistry();
		var probe = new ForcedDetourPathProbe { ClickPoint = new Vector3(0f, 0f, 0.9f), ClickPath = 20f, OtherPath = 20f };
		var assignments = new CoverAssignmentService(registry, service, probe);
		var requests = new List<CoverAssignmentRequest>
		{
			new CoverAssignmentRequest { UnitId = 710, ProfileSignature = 1, EndPoint = new Vector3(0f, 0f, 0.9f) }
		};
		var results = new List<CoverAssignmentResult>(2);

		assignments.BuildPreview(requests, candidates, 1, 0f, 2f, results);

		Assert.That(results[0].HasSlot, Is.True, "every selected unit still gets a ghost position");
		Assert.That(results[0].IsOrdinaryPoint, Is.True, "a long detour around a wall must not claim cover");
		Assert.That(results[0].IsFallback, Is.False);
		Assert.That(results[0].SlotId, Is.EqualTo(0));
		Assert.That(PlanarDistance(results[0].Slot.Peek.Position, new Vector3(0f, 0f, 0.9f)), Is.LessThan(0.1f));
		Assert.That(registry.CountState(CoverSlotState.Preview, 0f), Is.EqualTo(0));
	}

	[Test]
	public void Preview_TwentyFourUnits_AllGetSlotFallbackOrOrdinaryPoint()
	{
		CoverSlotService service = BuildTwoSlotWallService(out List<CoverSlot> candidates);
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = new List<CoverAssignmentRequest>(24);
		for (int i = 0; i < 24; i++)
		{
			requests.Add(new CoverAssignmentRequest
			{
				UnitId = 1000 + i,
				ProfileSignature = 1,
				StartPoint = new Vector3(-2f + i * 0.1f, 0f, -3f),
				EndPoint = new Vector3(0f, 0f, 0.9f)
			});
		}

		var results = new List<CoverAssignmentResult>(24);
		int assigned = assignments.BuildPreview(requests, candidates, 1, 0f, 2f, results);
		int ordinary = 0;
		int fallback = 0;
		for (int i = 0; i < results.Count; i++)
		{
			Assert.That(results[i].HasSlot, Is.True, "all selected units get a position");
			if (results[i].IsOrdinaryPoint)
				ordinary++;
			if (results[i].IsFallback)
				fallback++;
		}

		Assert.That(assigned, Is.EqualTo(24));
		Assert.That(results.Count, Is.EqualTo(24));
		Assert.That(ordinary, Is.GreaterThan(0), "small cover overflows to ordinary points instead of dropping ghosts");
		Assert.That(ordinary + fallback + 2, Is.EqualTo(24), "2 wall slots + one click-row fallback + ordinary formation");
		Assert.That(fallback, Is.LessThanOrEqualTo(7), "fallback is a single lateral row around the click");
		for (int i = 0; i < results.Count; i++)
		{
			if (results[i].IsOrdinaryPoint)
				Assert.That(results[i].Slot.Hide.Exposure, Is.EqualTo(CoverExposure.Exposed), "ordinary point is not cover Hide");
			if (results[i].IsFallback)
				Assert.That(results[i].Slot.Hide.Exposure, Is.EqualTo(CoverExposure.Exposed), "fallback point is not cover Hide");
		}
	}

	[Test]
	public void Preview_TwoPass_PathRejectedUnitDoesNotOccupySlotWithOrdinaryPoint()
	{
		CoverSlotService service = BuildTwoSlotWallService(out List<CoverSlot> candidates);
		var registry = new CoverSlotRegistry();
		var probe = new PerStartPathProbe { BlockedStart = new Vector3(0f, 0f, -5f), BlockedPath = 20f };
		var assignments = new CoverAssignmentService(registry, service, probe);
		var requests = new List<CoverAssignmentRequest>
		{
			new CoverAssignmentRequest { UnitId = 801, ProfileSignature = 1, StartPoint = new Vector3(0f, 0f, -5f), EndPoint = new Vector3(0f, 0f, 0.9f) },
			new CoverAssignmentRequest { UnitId = 802, ProfileSignature = 1, StartPoint = new Vector3(0f, 0f, 0.9f), EndPoint = new Vector3(0f, 0f, 0.9f) }
		};
		var results = new List<CoverAssignmentResult>(2);

		assignments.BuildPreview(requests, candidates, 1, 0f, 2f, results);

		Assert.That(results[0].IsOrdinaryPoint, Is.True, "unit 801 path is blocked, gets ordinary point");
		Assert.That(results[1].IsOrdinaryPoint, Is.False, "unit 802 gets a real cover slot");
		Assert.That(results[1].HasSlot, Is.True);
		Assert.That(results[0].HasSlot, Is.True);
		Assert.That(PlanarDistance(results[0].Slot.Peek.Position, results[1].Slot.Peek.Position), Is.GreaterThanOrEqualTo(0.69f),
			"ordinary point must not overlap the slot taken by the next unit");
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

	[Test]
	public void Preview_FarUnit_GetsOrdinaryPoint_NotCoverSlot()
	{
		CoverSlotService service = BuildTwoSlotWallService(out List<CoverSlot> candidates);
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		var requests = new List<CoverAssignmentRequest>
		{
			new CoverAssignmentRequest
			{
				UnitId = 811,
				ProfileSignature = 1,
				StartPoint = new Vector3(0f, 0f, 10f),
				EndPoint = new Vector3(0f, 0f, 0.9f)
			}
		};
		var results = new List<CoverAssignmentResult>(2);

		assignments.BuildPreview(requests, candidates, 1, 0f, 2f, results);

		Assert.That(results[0].HasSlot, Is.True);
		Assert.That(results[0].IsOrdinaryPoint, Is.True, "unit farther than 2x search radius must not take a cover slot");
		Assert.That(results[0].IsFallback, Is.False);
		Assert.That(results[0].SlotId, Is.EqualTo(0));
	}

	[Test]
	public void Preview_ClickRow_IsOneLateralLineFromClick()
	{
		CoverSlotService service = BuildTwoSlotWallService(out List<CoverSlot> candidates);
		var registry = new CoverSlotRegistry();
		var assignments = new CoverAssignmentService(registry, service);
		Vector3 click = new Vector3(0f, 0f, 2.2f);
		var requests = new List<CoverAssignmentRequest>(5);
		for (int i = 0; i < 5; i++)
		{
			requests.Add(new CoverAssignmentRequest
			{
				UnitId = 820 + i,
				ProfileSignature = 1,
				StartPoint = new Vector3(0f, 0f, 1.4f + i * 0.1f),
				EndPoint = click
			});
		}

		var results = new List<CoverAssignmentResult>(8);
		assignments.BuildPreview(requests, candidates, 1, 0f, 2f, results);
		int fallback = 0;
		int ordinary = 0;
		Vector3 toCover = click - candidates[0].Anchor;
		toCover.y = 0f;
		toCover.Normalize();
		for (int i = 0; i < results.Count; i++)
		{
			CoverAssignmentResult result = results[i];
			if (result.IsFallback)
			{
				fallback++;
				Vector3 pos = result.Slot.Peek.Position;
				Assert.That(Mathf.Abs(Vector3.Dot(Flatten(pos - click), toCover)), Is.LessThan(0.08f),
					"fallback must be a lateral row through the click, not rows behind cover");
				Assert.That(PlanarDistance(pos, click), Is.LessThanOrEqualTo(CoverSlotSpec.HoverRadius + 0.05f));
			}

			if (result.IsOrdinaryPoint)
				ordinary++;
		}

		Assert.That(fallback, Is.GreaterThan(0));
		Assert.That(fallback + ordinary, Is.EqualTo(3), "2 cover slots filled first; 3 units remain for click row/formation");
		Assert.That(fallback, Is.LessThanOrEqualTo(7), "one row only");
	}

	private static Vector3 Flatten(Vector3 _value)
	{
		_value.y = 0f;
		return _value;
	}

	private sealed class ForcedDetourPathProbe : ICoverPathProbe
	{
		public Vector3 ClickPoint;
		public float ClickPath;
		public float OtherPath;

		public bool TryGetLength(Vector3 _from, Vector3 _to, out float _length)
		{
			_length = (_to - ClickPoint).sqrMagnitude < 0.01f ? ClickPath : OtherPath;
			return true;
		}
	}

	private static ProtectionZone LowWall(int _zoneId, Vector3 _center, float _width = 3f)
	{
		return new ProtectionZone
		{
			ZoneId = _zoneId,
			GeometryType = ProtectionZoneType.Wall,
			Center = _center,
			Axis = Vector3.right,
			Width = _width,
			Depth = 0.65f,
			ProtectionHeight = ArenaCoverSpec.LowFenceHeight,
			SurfaceNormal = Vector3.forward,
			GeometryVersion = 1
		};
	}

	private static CoverSlot SyntheticSlot(int _zoneId, int _slotId, Vector3 _position, CoverPeekKind _kind)
	{
		return new CoverSlot
		{
			SlotId = _slotId,
			ZoneId = _zoneId,
			ZoneType = ProtectionZoneType.Wall,
			GeometryVersion = 1,
			Anchor = _position,
			Facing = Vector3.back,
			Peek = new CoverPeekState
			{
				Position = _position,
				Direction = Vector3.back,
				Kind = _kind,
				PoseId = CoverPoseIds.Window
			}
		};
	}

	private static CoverSlotService BuildTwoSlotWallService(out List<CoverSlot> _candidates)
	{
		var zone = new ProtectionZone
		{
			ZoneId = 10,
			GeometryType = ProtectionZoneType.Wall,
			Center = Vector3.zero,
			Axis = Vector3.right,
			Width = 2f,
			Depth = 0.65f,
			ProtectionHeight = ArenaCoverSpec.LowFenceHeight,
			SurfaceNormal = Vector3.forward,
			GeometryVersion = 1
		};
		var records = new List<BakedProtectionZoneRecord> { BakedProtectionZoneRecord.FromZone(zone) };
		var service = new CoverSlotService(
			records,
			1,
			NullCoverSlotValidator.Instance,
			new Bounds(Vector3.zero, new Vector3(40f, 4f, 40f)));
		_candidates = new List<CoverSlot>(4);
		service.QuerySlotsNear(new Vector3(0f, 0f, 0.9f), CoverSlotSpec.HoverRadius, _candidates);
		Assert.That(_candidates.Count, Is.EqualTo(2), "two-slot wall query");
		return service;
	}
}
