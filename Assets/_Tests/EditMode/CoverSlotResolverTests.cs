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

	private sealed class RejectOpenApproachValidator : ICoverSlotValidator, ICoverSlotOpenApproachValidator
	{
		public bool TryValidate(Vector3 _position, out Vector3 _snapped)
		{
			_snapped = _position;
			return true;
		}

		public bool TryValidateOpenApproach(Vector3 _position, Vector3 _outwardNormal)
		{
			return false;
		}
	}

	private sealed class SnapAwayApproachValidator : ICoverSlotValidator, ICoverSlotOpenApproachValidator
	{
		public Vector3 LastApproachPosition;

		public bool TryValidate(Vector3 _position, out Vector3 _snapped)
		{
			_snapped = _position + Vector3.forward * 500f;
			return true;
		}

		public bool TryValidateOpenApproach(Vector3 _position, Vector3 _outwardNormal)
		{
			LastApproachPosition = _position;
			return _position.z < 2f;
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
	public void BelowHideBandWalls_GiveNoSlots()
	{
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		Assert.That(resolver.ResolveZone(Wall(10, 0.80f, 3f), slots), Is.EqualTo(0),
			"low 0.80 fence is removed from the active model and gives no slots");
		slots.Clear();
		Assert.That(resolver.ResolveZone(Wall(11, 1.0f, 3f), slots), Is.EqualTo(0),
			"forbidden band below the crouch hide height gives no slots");
		slots.Clear();
		Assert.That(resolver.ResolveZone(Wall(12, ArenaCoverSpec.CrouchHideMinHeight - 0.01f, 3f), slots), Is.EqualTo(0));
	}

	[Test]
	public void SecondCoverWall_ThreeMeters_GivesThreeSlots_DirectStanding_AndRegularCrouchHide()
	{
		var zone = Wall(10, ArenaCoverSpec.StandingAimCoverHeight, 3f);
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(zone, slots);

		Assert.That(added, Is.EqualTo(3), "3 m second cover with 0.80 m step fills its length with three slots");
		Assert.That(slots[0].Anchor.x, Is.EqualTo(-1.05f).Within(0.001f));
		Assert.That(slots[1].Anchor.x, Is.EqualTo(0f).Within(0.001f));
		Assert.That(slots[2].Anchor.x, Is.EqualTo(1.05f).Within(0.001f));
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			Assert.That(slot.ZoneId, Is.EqualTo(10));
			Assert.That(slot.SlotId, Is.EqualTo(10 * 1000 + i));
			Assert.That(slot.SlotOrdinal, Is.EqualTo(i));
			Assert.That(slot.Capacity, Is.EqualTo(3));
			Assert.That(slot.Anchor.z, Is.EqualTo(CoverSlotSpec.Standoff).Within(0.001f));
			Assert.That(slot.Facing.z, Is.EqualTo(-1f).Within(0.001f));
			Assert.That(slot.Peek.Kind, Is.EqualTo(CoverPeekKind.DirectStanding));
			Assert.That(slot.Peek.Stance, Is.EqualTo(CoverStance.Standing));
			Assert.That(slot.Peek.PoseId, Is.EqualTo(CoverPoseIds.DirectStanding));
			Assert.That(slot.Peek.Position, Is.EqualTo(slot.Anchor));
			Assert.That(slot.Peek.Direction.z, Is.EqualTo(-1f).Within(0.001f));
			Assert.That(slot.Peek.ObservationPoint.y, Is.EqualTo(CoverSlotSpec.StandingEyeHeight).Within(0.001f));
			Assert.That(slot.Peek.MuzzlePoint.y, Is.EqualTo(ArenaCoverSpec.StandAimingMuzzleHeight).Within(0.001f));
			Assert.That(slot.Anchor.z - slot.Peek.MuzzlePoint.z, Is.EqualTo(CoverSlotSpec.MuzzleForwardOffset).Within(0.001f),
				"standing aim muzzle uses the slot forward offset");
			Assert.That(slot.Peek.MuzzlePoint.z, Is.LessThan(slot.Anchor.z), "muzzle must point past the cover");
			Assert.That(slot.Hide.Position, Is.EqualTo(slot.Anchor));
			Assert.That(slot.Hide.Stance, Is.EqualTo(CoverStance.Crouch));
			Assert.That(slot.Hide.PoseId, Is.EqualTo(CoverPoseIds.HideCrouch));
			Assert.That(slot.Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouch));
			Assert.That(slot.Hide.Exposure, Is.EqualTo(CoverExposure.Hidden));
			Assert.That(ArenaCoverSpec.SupportsStandingHideOverheadFire(slot.ProtectionHeight), Is.True,
				"second-cover band supports blind hide + overhead fire");
		}
	}

	[Test]
	public void StandingFence_GivesOverTopStanding_AndRegularCrouchHide()
	{
		var zone = Wall(11, ArenaCoverSpec.StandingFenceHeight, 3f);
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(zone, slots);

		Assert.That(added, Is.EqualTo(3));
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
	public void SecondCover_GivesDirectStandingAim_AndRegularCrouchHide()
	{
		var zone = Wall(13, ArenaCoverSpec.StandingAimCoverHeight, 3f);
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(zone, slots);

		Assert.That(added, Is.EqualTo(3));
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			Assert.That(slot.Peek.Kind, Is.EqualTo(CoverPeekKind.DirectStanding));
			Assert.That(slot.Peek.Stance, Is.EqualTo(CoverStance.Standing));
			Assert.That(slot.Peek.PoseId, Is.EqualTo(CoverPoseIds.DirectStanding));
			Assert.That(slot.Peek.ObservationPoint.y, Is.EqualTo(CoverSlotSpec.StandingEyeHeight).Within(0.001f));
			Assert.That(slot.Peek.MuzzlePoint.y, Is.EqualTo(ArenaCoverSpec.StandAimingMuzzleHeight).Within(0.001f));
			Assert.That(slot.Peek.MuzzlePoint.y, Is.GreaterThan(ArenaCoverSpec.StandingAimCoverHeight + ArenaCoverSpec.FireClearanceMeters - 0.001f));
			Assert.That(slot.Hide.Stance, Is.EqualTo(CoverStance.Crouch));
			Assert.That(slot.Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouch),
				"second cover hides with ordinary crouch");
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
		float radius = 0.35f + CoverSlotSpec.CornerAnchorExtra;
		Assert.That(slots[0].Anchor.x, Is.EqualTo(0f).Within(0.001f));
		Assert.That(slots[0].Anchor.z, Is.EqualTo(radius).Within(0.001f));
		float angle = CoverSlotSpec.CornerPeekYawDegrees * Mathf.Deg2Rad;
		Assert.That(slots[0].Peek.Position.x, Is.EqualTo(radius * Mathf.Sin(angle)).Within(0.001f));
		Assert.That(slots[0].Peek.Position.z, Is.EqualTo(radius * Mathf.Cos(angle)).Within(0.001f));
		Assert.That(slots[0].Peek.Direction.x, Is.GreaterThan(0f), "side peek turns toward the chosen shoulder");
		Assert.That(slots[0].Hide.Exposure, Is.EqualTo(CoverExposure.Hidden));
		Assert.That(slots[0].Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouch));
	}

	[Test]
	public void Corner_ApproachSide_SelectsMatchingShoulder()
	{
		var zone = CornerZone(32);
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		Assert.That(resolver.ResolveCornerForApproach(zone, new Vector3(1f, 0f, 0f), slots), Is.EqualTo(1));
		Assert.That(slots[0].Peek.Kind, Is.EqualTo(CoverPeekKind.SideRight));
		Assert.That(resolver.ResolveCornerForApproach(zone, new Vector3(-1f, 0f, 0f), slots), Is.EqualTo(1));
		Assert.That(slots[0].Peek.Kind, Is.EqualTo(CoverPeekKind.SideLeft));
		Assert.That(slots[0].Peek.Direction.x, Is.LessThan(0f), "left approach turns toward the left shoulder");
	}

	[Test]
	public void Corner_RightInvalid_FallsBackToLeftSide()
	{
		var zone = CornerZone(31);
		float radius = 0.35f + CoverSlotSpec.CornerAnchorExtra;
		float angle = CoverSlotSpec.CornerPeekYawDegrees * Mathf.Deg2Rad;
		Vector3 rejectedRightPeek = new Vector3(radius * Mathf.Sin(angle), 0f, radius * Mathf.Cos(angle));
		var resolver = new CoverSlotResolver(new RejectValidator(rejectedRightPeek));
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(zone, slots);

		Assert.That(added, Is.EqualTo(1));
		Assert.That(slots[0].Peek.Kind, Is.EqualTo(CoverPeekKind.SideLeft));
		Assert.That(slots[0].Peek.Position.x, Is.EqualTo(-radius * Mathf.Sin(angle)).Within(0.001f));
	}

	[Test]
	public void Window_GivesSideJambSlots_OnBothFaces()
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

		Assert.That(added, Is.EqualTo(4), "Window creates left/right side-jamb slots on each face, no centered slot");
		AssertSideJambSlots(slots, 0.6f);
	}

	[Test]
	public void Opening_GivesSideJambSlots_FacingThroughOpening()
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

		Assert.That(added, Is.EqualTo(4), "Opening creates left/right side-jamb slots on each face, no centered slot");
		AssertSideJambSlots(slots, 0.8f);
		Assert.That(slots[0].SlotId, Is.EqualTo(50 * 1000));
		Assert.That(slots[3].SlotId, Is.EqualTo(50 * 1000 + 3));
	}

	private static void AssertSideJambSlots(List<CoverSlot> _slots, float _halfWidth)
	{
		for (int i = 0; i < _slots.Count; i++)
		{
			CoverSlot slot = _slots[i];
			Assert.That(slot.Peek.Kind == CoverPeekKind.SideLeft || slot.Peek.Kind == CoverPeekKind.SideRight, Is.True,
				"opening/window slot must be a side-jamb peek, not centered");
			Assert.That(slot.Peek.Stance, Is.EqualTo(CoverStance.Standing));
			Assert.That(slot.Hide.Exposure, Is.EqualTo(CoverExposure.Hidden));
			Assert.That(slot.Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouch));
			Assert.That(Mathf.Abs(slot.Anchor.z), Is.EqualTo(CoverSlotSpec.Standoff).Within(0.001f));
			Assert.That(Mathf.Abs(slot.Anchor.x), Is.EqualTo(_halfWidth + CoverSlotSpec.TallWallEndInset).Within(0.001f),
				"hide/root sits inside the adjacent wall segment beside the jamb");
			Assert.That(Mathf.Abs(slot.Peek.Position.x), Is.EqualTo(_halfWidth - CoverSlotSpec.TallWallEndPeekOffset + CoverSlotSpec.TallWallEndInset).Within(0.001f),
				"peek shifts through the jamb into the opening");
			Assert.That(Mathf.Abs(slot.Peek.Position.x), Is.LessThan(Mathf.Abs(slot.Anchor.x)),
				"peek point is closer to the opening center than the hide point");
			Assert.That(Mathf.Abs(slot.Facing.z), Is.EqualTo(1f).Within(0.001f));
		}

		int plusFaceLeft = 0;
		int plusFaceRight = 0;
		int minusFaceLeft = 0;
		int minusFaceRight = 0;
		for (int i = 0; i < _slots.Count; i++)
		{
			CoverSlot slot = _slots[i];
			bool plusFace = slot.Facing.z < 0f;
			bool leftJamb = slot.Anchor.x < 0f;
			if (plusFace && leftJamb)
			{
				plusFaceLeft++;
				Assert.That(slot.Peek.Kind, Is.EqualTo(CoverPeekKind.SideLeft));
			}
			else if (plusFace)
			{
				plusFaceRight++;
				Assert.That(slot.Peek.Kind, Is.EqualTo(CoverPeekKind.SideRight));
			}
			else if (leftJamb)
			{
				minusFaceLeft++;
				Assert.That(slot.Peek.Kind, Is.EqualTo(CoverPeekKind.SideRight));
			}
			else
			{
				minusFaceRight++;
				Assert.That(slot.Peek.Kind, Is.EqualTo(CoverPeekKind.SideLeft));
			}
		}

		Assert.That(plusFaceLeft, Is.EqualTo(1));
		Assert.That(plusFaceRight, Is.EqualTo(1));
		Assert.That(minusFaceLeft, Is.EqualTo(1));
		Assert.That(minusFaceRight, Is.EqualTo(1));
	}

	[Test]
	public void Opening_WithoutCanPeek_GivesNoSlots()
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
			Capabilities = ProtectionCapabilities.CanStepLeft | ProtectionCapabilities.CanStepRight
		};
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		Assert.That(resolver.ResolveZone(zone, slots), Is.EqualTo(0));
	}

	[Test]
	public void Obstacle_SecondCoverCrate_GivesFourSingleSlots_DirectStanding()
	{
		var zone = new ProtectionZone
		{
			ZoneId = 61,
			GeometryType = ProtectionZoneType.Obstacle,
			Center = Vector3.zero,
			Axis = Vector3.forward,
			Width = 1.0f,
			Depth = 0.65f,
			ProtectionHeight = ArenaCoverSpec.StandingAimCoverHeight,
			ObstacleExtents = new Vector3(1.0f, ArenaCoverSpec.StandingAimCoverHeight, 1.0f),
			Capabilities = ProtectionCapabilities.CanPeek
		};
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(zone, slots);

		Assert.That(added, Is.EqualTo(4), "1 m second-cover crate gives one centered slot per face");
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			Assert.That(slot.Capacity, Is.EqualTo(4));
			Assert.That(slot.Peek.Kind, Is.EqualTo(CoverPeekKind.DirectStanding));
			Assert.That(slot.Peek.Stance, Is.EqualTo(CoverStance.Standing));
			Assert.That(slot.Peek.PoseId, Is.EqualTo(CoverPoseIds.DirectStanding));
			Assert.That(slot.Anchor.x + slot.Anchor.z, Is.Not.EqualTo(0f).Within(0.001f));
			Assert.That(Mathf.Max(Mathf.Abs(slot.Anchor.x), Mathf.Abs(slot.Anchor.z)), Is.GreaterThanOrEqualTo(0.95f));
			Assert.That(slot.Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouch));
		}
	}

	[Test]
	public void Obstacle_SecondCoverCrate_GivesSidesWithOutwardFacing()
	{
		var zone = new ProtectionZone
		{
			ZoneId = 60,
			GeometryType = ProtectionZoneType.Obstacle,
			Center = Vector3.zero,
			Axis = Vector3.forward,
			Width = 1.2f,
			Depth = 0.65f,
			ProtectionHeight = ArenaCoverSpec.StandingAimCoverHeight,
			ObstacleExtents = new Vector3(1.0f, ArenaCoverSpec.StandingAimCoverHeight, 1.2f),
			Capabilities = ProtectionCapabilities.CanPeek
		};
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(zone, slots);

		Assert.That(added, Is.EqualTo(4), "1.0x1.2 crate gives one slot per face (long sides 1.2 and narrow ends 1.0)");
		int longSides = 0;
		int narrowEnds = 0;
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			Assert.That(slot.Peek.Kind, Is.EqualTo(CoverPeekKind.DirectStanding));
			Assert.That(slot.Peek.Stance, Is.EqualTo(CoverStance.Standing));
			Assert.That(slot.Peek.PoseId, Is.EqualTo(CoverPoseIds.DirectStanding));
			if (Mathf.Abs(slot.Anchor.x) > 0.5f)
			{
				longSides++;
				Assert.That(Mathf.Abs(slot.Anchor.x), Is.EqualTo(0.5f + CoverSlotSpec.Standoff).Within(0.001f));
				Assert.That(slot.Facing.x * slot.Anchor.x, Is.LessThan(0f), "facing must point toward the box from the chosen side");
			}
			else
			{
				narrowEnds++;
				Assert.That(Mathf.Abs(slot.Anchor.z), Is.EqualTo(0.6f + CoverSlotSpec.Standoff).Within(0.001f));
				Assert.That(slot.Facing.z * slot.Anchor.z, Is.LessThan(0f), "facing must point toward the box from the chosen side");
			}

			Assert.That(slot.Hide.Exposure, Is.EqualTo(CoverExposure.Hidden));
			Assert.That(slot.Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouch));
		}

		Assert.That(longSides, Is.EqualTo(2));
		Assert.That(narrowEnds, Is.EqualTo(2));
	}

	[Test]
	public void OpenApproachBlocked_RejectsWallAndObstacleSlots()
	{
		var resolver = new CoverSlotResolver(new RejectOpenApproachValidator());
		var slots = new List<CoverSlot>();
		Assert.That(resolver.ResolveZone(Wall(90, ArenaCoverSpec.StandingAimCoverHeight, 3f), slots), Is.EqualTo(0),
			"cover must not expose slots facing a wall/dead pocket");
		var obstacle = new ProtectionZone
		{
			ZoneId = 91,
			GeometryType = ProtectionZoneType.Obstacle,
			Center = Vector3.zero,
			Axis = Vector3.forward,
			Width = 1.0f,
			Depth = 0.65f,
			ProtectionHeight = ArenaCoverSpec.StandingAimCoverHeight,
			ObstacleExtents = new Vector3(1.0f, ArenaCoverSpec.StandingAimCoverHeight, 1.0f),
			Capabilities = ProtectionCapabilities.CanPeek
		};
		Assert.That(resolver.ResolveZone(obstacle, slots), Is.EqualTo(0),
			"crate faces without open approach must be dropped too");
		slots.Clear();
		Assert.That(resolver.ResolveZone(CornerZone(92), slots), Is.EqualTo(1),
			"corner side-peek slots are validated by corner-sector rules, not face open approach");
		slots.Clear();
		Assert.That(resolver.ResolveZone(Wall(93, ArenaCoverSpec.TallWallHeight, 6f), slots), Is.EqualTo(2),
			"tall wall keeps only end side-peek slots regardless of face open approach");
	}

	[Test]
	public void OpenApproach_UsesUnsnappedAnchor_NotNavMeshSnappedPoint()
	{
		var validator = new SnapAwayApproachValidator();
		var resolver = new CoverSlotResolver(validator);
		var slots = new List<CoverSlot>();
		Assert.That(resolver.ResolveZone(Wall(94, ArenaCoverSpec.StandingAimCoverHeight, 3f), slots), Is.EqualTo(3));
		Assert.That(validator.LastApproachPosition.z, Is.LessThan(2f),
			"approach validation must use the true cover-face anchor, not the NavMesh-snapped slot position");
		Assert.That(slots[0].Anchor.z, Is.GreaterThan(400f), "snapped result remains the slot position");
	}

	[Test]
	public void PhysicsOpenApproach_RejectsWallWithinDepth_AndAcceptsOpenSide()
	{
		GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
		wall.transform.position = new Vector3(0f, 1f, 0.55f);
		wall.transform.localScale = new Vector3(2f, 2f, 0.4f);
		Physics.SyncTransforms();
		try
		{
			var validator = new PhysicsCoverSlotValidator();
			Assert.That(validator.TryValidateOpenApproach(Vector3.zero, Vector3.forward), Is.False,
				"probe must reject a near blocker in the whole [face..1.8 m] approach band (0.4 m wall at 0.8 m from face)");
			Assert.That(validator.TryValidateOpenApproach(Vector3.zero, Vector3.back), Is.True,
				"open side stays valid");
			wall.transform.position = new Vector3(0f, 1f, 1.7f);
			wall.transform.localScale = new Vector3(2f, 2f, 0.2f);
			Physics.SyncTransforms();
			Assert.That(validator.TryValidateOpenApproach(Vector3.zero, Vector3.forward), Is.True,
				"blocker beyond OpenApproachDepth stays clear");
		}
		finally
		{
			Object.DestroyImmediate(wall);
			Physics.SyncTransforms();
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
		float tooLow = ArenaCoverSpec.CrouchHideMinHeight - 0.05f;
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		Assert.That(resolver.ResolveZone(Wall(80, tooLow, 3f), slots), Is.EqualTo(0),
			"a cover that cannot hide the unit must not produce player slots");
	}

	[Test]
	public void HeightBands_LowRejected_SecondCoverDirectStanding_ThenOverTop()
	{
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		Assert.That(resolver.ResolveZone(Wall(81, 0.80f, 3f), slots), Is.EqualTo(0), "low 0.80 cover gives no slots");
		slots.Clear();
		Assert.That(resolver.ResolveZone(Wall(82, 1.0f, 3f), slots), Is.EqualTo(0), "forbidden band 1.0 gives no slots");
		slots.Clear();

		float secondCover = ArenaCoverSpec.StandingAimCoverHeight;
		Assert.That(ArenaCoverSpec.IsStandingAimFireable(secondCover), Is.True);
		int added = resolver.ResolveZone(Wall(83, secondCover, 3f), slots);
		Assert.That(added, Is.EqualTo(3));
		Assert.That(slots[0].Peek.Kind, Is.EqualTo(CoverPeekKind.DirectStanding), "standing aim clears the 1.25 second cover directly");
		Assert.That(slots[0].Peek.Stance, Is.EqualTo(CoverStance.Standing));
		Assert.That(slots[0].Peek.PoseId, Is.EqualTo(CoverPoseIds.DirectStanding));
		Assert.That(slots[0].Peek.MuzzlePoint.y, Is.EqualTo(ArenaCoverSpec.StandAimingMuzzleHeight).Within(0.001f));
		Assert.That(slots[0].Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouch));

		slots.Clear();
		float standingOverheadHeight = 1.5f;
		Assert.That(standingOverheadHeight, Is.GreaterThan(ArenaCoverSpec.StandingAimFireCoverMaxHeight));
		added = resolver.ResolveZone(Wall(84, standingOverheadHeight, 3f), slots);
		Assert.That(added, Is.EqualTo(3));
		Assert.That(slots[0].Peek.Kind, Is.EqualTo(CoverPeekKind.OverTop));
		Assert.That(slots[0].Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouch));
	}

	[Test]
	public void NarrowTallWall_GivesSingleCenteredSidePeekSlot()
	{
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(Wall(83, ArenaCoverSpec.TallWallHeight, 1.0f), slots);
		Assert.That(added, Is.EqualTo(1), "1 m tall column face gives one centered side-peek slot, not two end slots");
		Assert.That(slots[0].Peek.Kind, Is.EqualTo(CoverPeekKind.SideRight));
		Assert.That(slots[0].Anchor.x, Is.EqualTo(0f).Within(0.001f));
		Assert.That(slots[0].Peek.Direction.x, Is.LessThan(0f), "right-side peek turns toward the unit's right (world -X when facing -Z)");
	}

	[Test]
	public void ThinTallWall_BelowSingleSlotWidth_GivesNoSlots()
	{
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		Assert.That(resolver.ResolveZone(Wall(84, ArenaCoverSpec.TallWallHeight, 0.6f), slots), Is.EqualTo(0));
	}

	[Test]
	public void TallObstacle_OneMeterColumn_GivesFourCenteredSidePeekSlots()
	{
		var zone = new ProtectionZone
		{
			ZoneId = 62,
			GeometryType = ProtectionZoneType.Obstacle,
			Center = Vector3.zero,
			Axis = Vector3.forward,
			Width = 1.0f,
			Depth = 0.65f,
			ProtectionHeight = ArenaCoverSpec.TallWallHeight,
			ObstacleExtents = new Vector3(1.0f, ArenaCoverSpec.TallWallHeight, 1.0f),
			Capabilities = ProtectionCapabilities.CanPeek
		};
		var resolver = new CoverSlotResolver(NullCoverSlotValidator.Instance);
		var slots = new List<CoverSlot>();
		int added = resolver.ResolveZone(zone, slots);

		Assert.That(added, Is.EqualTo(4), "1 m tall column gives one centered side-peek slot per face");
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			Assert.That(slot.Peek.Kind == CoverPeekKind.SideLeft || slot.Peek.Kind == CoverPeekKind.SideRight, Is.True);
			Assert.That(slot.Peek.Kind, Is.Not.EqualTo(CoverPeekKind.OverTop));
			Assert.That(Mathf.Abs(slot.Anchor.x) + Mathf.Abs(slot.Anchor.z), Is.EqualTo(1.0f * 0.5f + CoverSlotSpec.Standoff).Within(0.001f));
			Assert.That(Mathf.Min(Mathf.Abs(slot.Anchor.x), Mathf.Abs(slot.Anchor.z)), Is.EqualTo(0f).Within(0.001f),
				"anchor must be centered on the face, not at its end");
			Assert.That(PlanarDistance(slot.Peek.Position, slot.Anchor), Is.EqualTo(CoverSlotSpec.SidePeekOffset).Within(0.001f));
			Assert.That(slot.Hide.Exposure, Is.EqualTo(CoverExposure.Hidden));
		}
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
