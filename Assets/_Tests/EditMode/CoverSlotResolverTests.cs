using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Geometry contract of the new CoverSlot resolver: types, PeekKind priority, stance, Hide pose,
/// right side tie-break, slot counts/capacity and local fallbacks.
/// </summary>
public sealed class CoverSlotResolverTests
{
	private sealed class RejectValidator : ICoverSlotValidator
	{
		private readonly Vector3 m_RejectedPoint;
		private readonly bool m_RejectAll;

		public RejectValidator(Vector3 _rejectedPoint, bool _rejectAll = false)
		{
			m_RejectedPoint = _rejectedPoint;
			m_RejectAll = _rejectAll;
		}

		public bool TryValidate(Vector3 _position, out Vector3 _snapped)
		{
			_snapped = _position;
			if (m_RejectAll)
				return false;
			return (_position - m_RejectedPoint).sqrMagnitude > 0.0001f;
		}
	}

	private static ProtectionZone Wall(int _zoneId, float _height, float _width)
	{
		return new ProtectionZone
		{
			ZoneId = _zoneId,
			GeometryType = ProtectionZoneType.Wall,
			Center = Vector3.zero,
			Axis = Vector3.right,
			Width = _width,
			Depth = 0.65f,
			ProtectionHeight = _height,
			SurfaceNormal = Vector3.forward
		};
	}

	[Test]
	public void LowWall_ThreeMeters_GivesTwoSlots_CrouchOver_AndCrouchHide()
	{
		var zone = Wall(10, ArenaCoverSpec.LowFenceHeight, 3f);
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(zone, slots);

		Assert.That(added, Is.EqualTo(2), "3 m barrier must give exactly 2 slots");
		Assert.That(slots[0].Anchor.x, Is.EqualTo(-slots[1].Anchor.x).Within(0.001f));
		Assert.That(slots[1].Anchor.x - slots[0].Anchor.x, Is.EqualTo(CoverSlotSpec.SlotStep).Within(0.001f));
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			Assert.That(slot.ZoneId, Is.EqualTo(10));
			Assert.That(slot.SlotId, Is.EqualTo(10 * 1000 + i));
			Assert.That(slot.SlotOrdinal, Is.EqualTo(i));
			Assert.That(slot.Capacity, Is.EqualTo(2));
			Assert.That(slot.IsFallback, Is.False);
			Assert.That(slot.Anchor.z, Is.EqualTo(CoverSlotSpec.Standoff).Within(0.001f));
			Assert.That(slot.Facing.z, Is.EqualTo(-1f).Within(0.001f));
			Assert.That(slot.Peek.Kind, Is.EqualTo(CoverPeekKind.CrouchOver));
			Assert.That(slot.Peek.Stance, Is.EqualTo(CoverStance.Crouch));
			Assert.That(slot.Peek.PoseId, Is.EqualTo(CoverPoseIds.CrouchOver));
			Assert.That(slot.Peek.Position, Is.EqualTo(slot.Anchor));
			Assert.That(slot.Peek.Direction.z, Is.EqualTo(-1f).Within(0.001f));
			Assert.That(slot.Peek.ObservationPoint.y, Is.EqualTo(CoverSlotSpec.CrouchEyeHeight).Within(0.001f));
			Assert.That(slot.Peek.MuzzlePoint.y, Is.EqualTo(ArenaCoverSpec.CrouchAimingMuzzleHeight).Within(0.001f));
			Assert.That(slot.Peek.MuzzlePoint.z, Is.LessThan(slot.Anchor.z), "muzzle must point past the cover");
			Assert.That(slot.Hide.Position, Is.EqualTo(slot.Anchor));
			Assert.That(slot.Hide.Stance, Is.EqualTo(CoverStance.Crouch));
			Assert.That(slot.Hide.PoseId, Is.EqualTo(CoverPoseIds.HideCrouchLow));
			Assert.That(slot.Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouchLow));
			Assert.That(slot.Hide.Exposure, Is.EqualTo(CoverExposure.Hidden));
		}
	}

	[Test]
	public void StandingFence_GivesOverTopStanding_AndRegularCrouchHide()
	{
		var zone = Wall(11, ArenaCoverSpec.StandingFenceHeight, 3f);
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(zone, slots);

		Assert.That(added, Is.EqualTo(2));
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			Assert.That(slot.Peek.Kind, Is.EqualTo(CoverPeekKind.OverTop));
			Assert.That(slot.Peek.Stance, Is.EqualTo(CoverStance.Standing));
			Assert.That(slot.Peek.PoseId, Is.EqualTo(CoverPoseIds.OverTop));
			Assert.That(slot.Peek.ObservationPoint.y, Is.EqualTo(CoverSlotSpec.StandingEyeHeight).Within(0.001f));
			Assert.That(slot.Peek.MuzzlePoint.y, Is.EqualTo(ArenaCoverSpec.StandOverheadMuzzleHeight).Within(0.001f));
			Assert.That(slot.Hide.Stance, Is.EqualTo(CoverStance.Crouch));
			Assert.That(slot.Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouch));
			Assert.That(slot.Hide.Exposure, Is.EqualTo(CoverExposure.Hidden));
		}
	}

	[Test]
	public void TallWall_HasOnlySidePeekEndSlots_AndNoOverTop()
	{
		var zone = Wall(12, ArenaCoverSpec.TallWallHeight, 6f);
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(zone, slots);

		Assert.That(added, Is.EqualTo(2), "tall wall shows only end side-peek slots, never interior OverTop");
		for (int i = 0; i < slots.Count; i++)
			Assert.That(slots[i].Peek.Kind, Is.Not.EqualTo(CoverPeekKind.OverTop));
		Assert.That(slots[0].Anchor.x, Is.LessThan(-2f));
		Assert.That(slots[1].Anchor.x, Is.GreaterThan(2f));
		Assert.That(slots[0].Peek.Kind, Is.EqualTo(CoverPeekKind.SideRight));
		Assert.That(slots[1].Peek.Kind, Is.EqualTo(CoverPeekKind.SideLeft));
		Assert.That(slots[0].Peek.Position.x, Is.LessThan(slots[0].Anchor.x), "peek leans around the wall end");
		Assert.That(slots[1].Peek.Position.x, Is.GreaterThan(slots[1].Anchor.x), "peek leans around the wall end");
		Assert.That(slots[0].Hide.Exposure, Is.EqualTo(CoverExposure.Hidden));
	}

	[Test]
	public void Corner_BothSidesValid_PicksRightSide()
	{
		var zone = CornerZone(30);
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(zone, slots);

		Assert.That(added, Is.EqualTo(1));
		Assert.That(slots[0].Peek.Kind, Is.EqualTo(CoverPeekKind.SideRight));
		Assert.That(slots[0].Anchor.x, Is.EqualTo(0f).Within(0.001f));
		Assert.That(slots[0].Anchor.z, Is.EqualTo(0.8f).Within(0.001f));
		Assert.That(slots[0].Peek.Position.x, Is.EqualTo(CoverSlotSpec.SidePeekOffset).Within(0.001f));
		Assert.That(slots[0].Hide.Exposure, Is.EqualTo(CoverExposure.Hidden));
		Assert.That(slots[0].Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouch));
	}

	[Test]
	public void Corner_RightInvalid_FallsBackToLeftSide()
	{
		var zone = CornerZone(31);
		Vector3 rejectedRightPeek = new Vector3(CoverSlotSpec.SidePeekOffset, 0f, 0.8f);
		var resolver = new CoverSlotResolver(new RejectValidator(rejectedRightPeek));
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(zone, slots);

		Assert.That(added, Is.EqualTo(1));
		Assert.That(slots[0].Peek.Kind, Is.EqualTo(CoverPeekKind.SideLeft));
		Assert.That(slots[0].Peek.Position.x, Is.EqualTo(-CoverSlotSpec.SidePeekOffset).Within(0.001f));
	}

	[Test]
	public void Window_StandingSingleSlot_WithWindowPeek()
	{
		var zone = new ProtectionZone
		{
			ZoneId = 40,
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
			Capabilities = ProtectionCapabilities.CanObserveThrough | ProtectionCapabilities.CanPeek
		};
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(zone, slots);

		Assert.That(added, Is.EqualTo(1));
		CoverSlot slot = slots[0];
		Assert.That(slot.Peek.Kind, Is.EqualTo(CoverPeekKind.Window));
		Assert.That(slot.Peek.Stance, Is.EqualTo(CoverStance.Standing));
		Assert.That(slot.Peek.PoseId, Is.EqualTo(CoverPoseIds.Window));
		Assert.That(slot.Anchor, Is.EqualTo(slot.Peek.Position));
		Assert.That(slot.Anchor.z, Is.EqualTo(CoverSlotSpec.Standoff).Within(0.001f));
		Assert.That(slot.Facing.z, Is.EqualTo(-1f).Within(0.001f));
		Assert.That(slot.Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouch));
	}

	[Test]
	public void Opening_GivesTwoJambSlots_NotInDoorwayCenter()
	{
		var zone = new ProtectionZone
		{
			ZoneId = 50,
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
			Capabilities = ProtectionCapabilities.CanStepLeft | ProtectionCapabilities.CanStepRight | ProtectionCapabilities.CanPeek
		};
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(zone, slots);

		Assert.That(added, Is.EqualTo(2));
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			Assert.That(slot.Peek.Kind, Is.EqualTo(CoverPeekKind.DirectStanding));
			Assert.That(slot.Peek.Stance, Is.EqualTo(CoverStance.Standing));
			Assert.That(Mathf.Abs(slot.Anchor.x), Is.GreaterThan(0.8f), "slot must stand beside the jamb, not in the doorway");
			Assert.That(slot.Anchor.z, Is.EqualTo(CoverSlotSpec.Standoff).Within(0.001f));
			Assert.That(slot.Peek.Direction.z, Is.EqualTo(-1f).Within(0.001f));
			Assert.That(slot.Hide.Exposure, Is.EqualTo(CoverExposure.Hidden));
		}

		Assert.That(slots[0].Anchor.x, Is.LessThan(0f));
		Assert.That(slots[1].Anchor.x, Is.GreaterThan(0f));
	}

	[Test]
	public void Opening_RespectsCapabilities_LeftJambOnly()
	{
		var zone = new ProtectionZone
		{
			ZoneId = 51,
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
			Capabilities = ProtectionCapabilities.CanStepLeft | ProtectionCapabilities.CanPeek
		};
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(zone, slots);

		Assert.That(added, Is.EqualTo(1), "opening without CanStepRight must not produce a right-jamb slot");
		Assert.That(slots[0].Anchor.x, Is.LessThan(0f));
	}

	[Test]
	public void Obstacle_LowCrate_GivesSidesWithOutwardFacing_AndCrouchOver()
	{
		var zone = new ProtectionZone
		{
			ZoneId = 60,
			GeometryType = ProtectionZoneType.Obstacle,
			Center = Vector3.zero,
			Axis = Vector3.forward,
			Width = 1.2f,
			Depth = 0.65f,
			ProtectionHeight = ArenaCoverSpec.LowFenceHeight,
			ObstacleExtents = new Vector3(1.0f, ArenaCoverSpec.LowFenceHeight, 1.2f),
			Capabilities = ProtectionCapabilities.CanPeek
		};
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(zone, slots);

		Assert.That(added, Is.EqualTo(2), "low 1.0x1.2 crate gives one slot per long side");
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			Assert.That(slot.Peek.Kind, Is.EqualTo(CoverPeekKind.CrouchOver));
			Assert.That(slot.Peek.Stance, Is.EqualTo(CoverStance.Crouch));
			Assert.That(Mathf.Abs(slot.Anchor.x), Is.EqualTo(0.5f + CoverSlotSpec.Standoff).Within(0.001f));
			Assert.That(slot.Anchor.z, Is.EqualTo(0f).Within(0.001f));
			Assert.That(slot.Facing.x * slot.Anchor.x, Is.LessThan(0f), "facing must point toward the box from the chosen side");
			Assert.That(slot.Hide.Exposure, Is.EqualTo(CoverExposure.Hidden));
			Assert.That(slot.Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouchLow));
		}
	}

	[Test]
	public void InvalidValidator_RejectsAllSlots()
	{
		var resolver = new CoverSlotResolver(new RejectValidator(Vector3.zero, true));
		var slots = new List<CoverSlot>();
		Assert.That(resolver.ResolveZone(Wall(70, ArenaCoverSpec.StandingFenceHeight, 3f), slots), Is.EqualTo(0));
		Assert.That(resolver.ResolveZone(CornerZone(71), slots), Is.EqualTo(0));
	}

	[Test]
	public void CoverTooLowForAnyHidePose_GivesNoSlots()
	{
		float tooLow = ArenaCoverSpec.CrouchHideCoverMinHeight - 0.05f;
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		Assert.That(resolver.ResolveZone(Wall(80, tooLow, 3f), slots), Is.EqualTo(0),
			"a cover that cannot hide the unit must not produce player slots");
	}

	[Test]
	public void MidHeightCover_UsesOverTop_AndLowCrouchHide()
	{
		float midHeight = 1.0f;
		Assert.That(ArenaCoverSpec.IsCrouchFireable(midHeight), Is.False);
		Assert.That(midHeight, Is.LessThan(ArenaCoverSpec.CrouchHideMinHeight));
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(Wall(81, midHeight, 3f), slots);

		Assert.That(added, Is.EqualTo(2));
		Assert.That(slots[0].Peek.Kind, Is.EqualTo(CoverPeekKind.OverTop));
		Assert.That(slots[0].Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouchLow));
	}

	[Test]
	public void Fallback_GeneratesLocalPositionsAlongWall_WithoutOverlappingSlots()
	{
		var zone = Wall(90, ArenaCoverSpec.LowFenceHeight, 3f);
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		resolver.ResolveZone(zone, slots);
		var fallbacks = new List<CoverSlot>();
		int added = resolver.ResolveFallback(zone, slots, 4, fallbacks);

		Assert.That(added, Is.EqualTo(4));
		float minDistance = CoverSlotSpec.FallbackStep * 0.75f;
		for (int i = 0; i < fallbacks.Count; i++)
		{
			CoverSlot fallback = fallbacks[i];
			Assert.That(fallback.IsFallback, Is.True);
			Assert.That(fallback.ZoneId, Is.EqualTo(zone.ZoneId));
			Assert.That(fallback.ZoneType, Is.EqualTo(ProtectionZoneType.Wall));
			Assert.That(fallback.Peek.Kind, Is.EqualTo(CoverPeekKind.None));
			Assert.That(fallback.Hide.Exposure, Is.EqualTo(CoverExposure.Exposed));
			Assert.That(fallback.Anchor.z, Is.EqualTo(CoverSlotSpec.Standoff).Within(0.001f));
			Assert.That(fallback.SlotId, Is.EqualTo(zone.ZoneId * 1000 + 500 + i));
			for (int s = 0; s < slots.Count; s++)
				Assert.That(PlanarDistance(fallback.Anchor, slots[s].Anchor), Is.GreaterThanOrEqualTo(minDistance - 0.001f));
			for (int other = 0; other < i; other++)
				Assert.That(PlanarDistance(fallback.Anchor, fallbacks[other].Anchor), Is.GreaterThanOrEqualTo(minDistance - 0.001f));
		}
	}

	[Test]
	public void Fallback_NoLocalPlace_ReturnsZero()
	{
		var zone = Wall(91, ArenaCoverSpec.LowFenceHeight, 3f);
		var slots = new List<CoverSlot>();
		new CoverSlotResolver(NullCoverSlotValidator.Instance).ResolveZone(zone, slots);
		var fallbacks = new List<CoverSlot>();
		int added = new CoverSlotResolver(new RejectValidator(Vector3.zero, true)).ResolveFallback(zone, slots, 4, fallbacks);
		Assert.That(added, Is.EqualTo(0));
	}

	private static ProtectionZone CornerZone(int _zoneId)
	{
		return new ProtectionZone
		{
			ZoneId = _zoneId,
			GeometryType = ProtectionZoneType.Corner,
			Center = Vector3.zero,
			Axis = Vector3.forward,
			Width = 1.8f,
			Depth = 0.6f,
			ProtectionHeight = ArenaCoverSpec.TallWallHeight,
			SurfaceNormal = Vector3.forward,
			Capabilities = ProtectionCapabilities.CanPeek,
			CornerFacing = Vector3.forward,
			CornerNormalA = Vector3.left,
			CornerNormalB = Vector3.right,
			CornerDirectionA = new Vector3(0.70710678f, 0f, 0.70710678f),
			CornerDirectionB = new Vector3(-0.70710678f, 0f, 0.70710678f),
			CornerVertex = Vector3.zero,
			CornerMinRadius = 0.3f,
			CornerMaxRadius = 0.9f,
			CornerHalfAngleDegrees = 45f,
			CornerOrientation = CoverCornerOrientation.Inner
		};
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}
}
