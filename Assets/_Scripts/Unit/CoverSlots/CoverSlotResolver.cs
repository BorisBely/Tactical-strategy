using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Deterministic cover slot geometry: ProtectionZone -> Peek/Hide slots (stage 2).
/// Pure geometry + injected stance validator; no Unity lifecycle, no per-frame work.
/// </summary>
public sealed class CoverSlotResolver
{
	#region Constants
	private const int c_SlotIdZoneScale = 1000;
	private const int c_FallbackOrdinalBase = 500;
	private const float c_FallbackOverlapFactor = 0.75f;
	#endregion

	#region Private Fields
	private readonly ICoverSlotValidator m_Validator;
	private readonly List<float> m_Centers = new List<float>(8);
	#endregion

	#region Public Properties
	public ICoverSlotValidator Validator => m_Validator;
	#endregion

	#region Public Constructors
	public CoverSlotResolver(ICoverSlotValidator _validator)
	{
		m_Validator = _validator ?? NullCoverSlotValidator.Instance;
	}
	#endregion

	#region Public Methods
	public int ResolveZone(ProtectionZone _zone, List<CoverSlot> _destination)
	{
		if (_zone == null || _destination == null)
			return 0;

		int before = _destination.Count;
		switch (_zone.GeometryType)
		{
			case ProtectionZoneType.Wall:
				ResolveWall(_zone, _destination);
				break;
			case ProtectionZoneType.Edge:
				ResolveEdge(_zone, _destination);
				break;
			case ProtectionZoneType.Corner:
				ResolveCorner(_zone, _destination);
				break;
			case ProtectionZoneType.Obstacle:
				ResolveObstacle(_zone, _destination);
				break;
			case ProtectionZoneType.Opening:
				ResolveOpening(_zone, _destination);
				break;
			case ProtectionZoneType.Window:
				ResolveWindow(_zone, _destination);
				break;
		}

		int added = _destination.Count - before;
		for (int i = before; i < _destination.Count; i++)
		{
			CoverSlot slot = _destination[i];
			int ordinal = i - before;
			slot.SlotOrdinal = ordinal;
			slot.Capacity = added;
			if (!slot.IsFallback)
				slot.SlotId = slot.ZoneId * c_SlotIdZoneScale + ordinal;
			_destination[i] = slot;
		}

		return added;
	}

	public int ResolveFallback(ProtectionZone _zone, IReadOnlyList<CoverSlot> _zoneSlots, int _maxCount, List<CoverSlot> _destination)
	{
		if (_zone == null || _zoneSlots == null || _zoneSlots.Count == 0 || _destination == null || _maxCount <= 0)
			return 0;

		CoverSlot reference = _zoneSlots[0];
		if (!TryPlanar(reference.Facing, out Vector3 facing))
			return 0;
		Vector3 right = Vector3.Cross(Vector3.up, facing);
		Vector3 baseAnchor = reference.Anchor;
		bool tangent = UsesTangentFallback(_zone.GeometryType);
		int added = 0;
		int attempts = 0;
		int maxRing = Mathf.Max(1, Mathf.CeilToInt(CoverSlotSpec.FallbackMaxRadius / CoverSlotSpec.FallbackStep));
		int maxAttempts = Mathf.Min(_maxCount * 4, maxRing * 2);
		while (added < _maxCount && attempts < maxAttempts)
		{
			attempts++;
			float side = (attempts & 1) == 1 ? 1f : -1f;
			int ring = (attempts + 1) / 2;
			Vector3 candidate = tangent
				? baseAnchor + right * (side * ring * CoverSlotSpec.FallbackStep)
				: baseAnchor - facing * (ring * CoverSlotSpec.FallbackStep * 0.75f) + right * (side * ring * CoverSlotSpec.FallbackStep * 0.5f);
			candidate.y = baseAnchor.y;
			if (!m_Validator.TryValidate(candidate, out Vector3 snapped))
				continue;
			if (TooCloseToZone(snapped, _zoneSlots, _destination))
				continue;

			int ordinal = c_FallbackOrdinalBase + added;
			_destination.Add(new CoverSlot
			{
				SlotId = _zone.ZoneId * c_SlotIdZoneScale + ordinal,
				ZoneId = _zone.ZoneId,
				ZoneType = _zone.GeometryType,
				GeometryVersion = _zone.GeometryVersion,
				Anchor = snapped,
				Facing = facing,
				ProtectionHeight = 0f,
				SlotOrdinal = ordinal,
				Capacity = _zoneSlots.Count,
				IsFallback = true,
				Peek = BuildPeek(snapped, facing, CoverPeekKind.None, CoverStance.Standing),
				Hide = new CoverHideState
				{
					Position = snapped,
					Stance = CoverStance.Crouch,
					PoseId = CoverPoseIds.HideCrouch,
					HidePoseId = CoverPoseIds.HideCrouch,
					Direction = facing,
					Exposure = CoverExposure.Exposed
				}
			});
			added++;
		}

		return added;
	}
	#endregion

	#region Zone Resolvers
	private void ResolveWall(ProtectionZone _zone, List<CoverSlot> _destination)
	{
		if (!TryPlanar(_zone.SurfaceNormal, out Vector3 normal) || !TryPlanar(_zone.Axis, out Vector3 axis))
			return;
		float height = _zone.ProtectionHeight;
		if (!TryResolveHidePose(height, out bool useLowHide))
			return;

		bool low = ArenaCoverSpec.IsCrouchFireable(height);
		bool tall = !low && height > ArenaCoverSpec.StandingOverheadFireMaxHeight;
		float width = Mathf.Max(0f, _zone.Width);
		if (tall)
		{
			ResolveTallWallEnds(_zone, normal, axis, useLowHide, _destination);
			return;
		}

		if (!TryBuildSlotInterval(width, out float tMin, out float tMax))
			return;
		int count = BuildSlotCenters(tMin, tMax, m_Centers);
		if (count == 0)
			return;

		float offset = ZonePositionSurfaceMath.OutsideOffset(CoverSlotSpec.Standoff, _zone.Depth);
		Vector3 lineOrigin = _zone.Center + normal * offset;
		lineOrigin.y = 0f;
		Vector3 facing = -normal;
		CoverPeekKind kind = ClassifyWallPeek(height, out CoverStance stance);
		for (int i = 0; i < m_Centers.Count; i++)
		{
			Vector3 anchor = lineOrigin + axis * m_Centers[i];
			if (!m_Validator.TryValidate(anchor, out Vector3 snapped))
				continue;
			_destination.Add(CreateSlot(_zone, snapped, facing, kind, stance, snapped, facing, useLowHide));
		}
	}

	private void ResolveTallWallEnds(ProtectionZone _zone, Vector3 _normal, Vector3 _axis, bool _useLowHide, List<CoverSlot> _destination)
	{
		Vector3 facing = -_normal;
		Vector3 right = Vector3.Cross(Vector3.up, facing);
		float offset = ZonePositionSurfaceMath.OutsideOffset(CoverSlotSpec.Standoff, _zone.Depth);
		Vector3 lineOrigin = _zone.Center + _normal * offset;
		lineOrigin.y = 0f;
		if (_zone.Width >= CoverSlotSpec.TallWallEndMinWidth)
		{
			float anchorT = Mathf.Max(0f, _zone.Width * 0.5f - CoverSlotSpec.TallWallEndInset);
			for (int end = 0; end < 2; end++)
			{
				float sign = end == 0 ? -1f : 1f;
				Vector3 endDir = _axis * sign;
				Vector3 anchor = lineOrigin + _axis * (anchorT * sign);
				if (!m_Validator.TryValidate(anchor, out Vector3 snapped))
					continue;
				Vector3 peekCandidate = snapped + endDir * CoverSlotSpec.TallWallEndPeekOffset;
				if (!m_Validator.TryValidate(peekCandidate, out Vector3 peekPos))
					continue;
				float sideSign = Vector3.Dot(right, endDir) >= 0f ? 1f : -1f;
				CoverPeekKind kind = sideSign >= 0f ? CoverPeekKind.SideRight : CoverPeekKind.SideLeft;
				Vector3 direction = RotatePlanar(facing, sideSign * CoverSlotSpec.SidePeekYawDegrees);
				_destination.Add(CreateSlot(_zone, snapped, facing, kind, CoverStance.Standing, peekPos, direction, _useLowHide));
			}

			return;
		}

		if (_zone.Width >= CoverSlotSpec.TallWallSingleSlotMinWidth && m_Validator.TryValidate(lineOrigin, out Vector3 centerAnchor))
		{
			if (TryAddSidePeek(_zone, centerAnchor, facing, right, 1f, _useLowHide, _destination))
				return;
			TryAddSidePeek(_zone, centerAnchor, facing, right, -1f, _useLowHide, _destination);
		}
	}

	private void ResolveEdge(ProtectionZone _zone, List<CoverSlot> _destination)
	{
		if (!TryPlanar(_zone.SurfaceNormal, out Vector3 normal))
			return;
		float height = _zone.ProtectionHeight;
		if (!TryResolveHidePose(height, out bool useLowHide))
			return;
		float offset = ZonePositionSurfaceMath.OutsideOffset(CoverSlotSpec.Standoff, _zone.Depth);
		Vector3 anchor = _zone.Center + normal * offset;
		anchor.y = 0f;
		if (!m_Validator.TryValidate(anchor, out Vector3 snapped))
			return;
		Vector3 facing = -normal;
		Vector3 right = Vector3.Cross(Vector3.up, facing);

		if (ArenaCoverSpec.IsCrouchFireable(height))
		{
			_destination.Add(CreateSlot(_zone, snapped, facing, CoverPeekKind.CrouchOver, CoverStance.Crouch, snapped, facing, useLowHide));
			return;
		}

		float sidePref = 1f;
		if (TryPlanar(_zone.EdgeDirection, out Vector3 edgeDir))
			sidePref = Vector3.Dot(right, -edgeDir) >= 0f ? 1f : -1f;
		if (TryAddSidePeek(_zone, snapped, facing, right, sidePref, useLowHide, _destination))
			return;
		TryAddSidePeek(_zone, snapped, facing, right, -sidePref, useLowHide, _destination);
	}

	private void ResolveCorner(ProtectionZone _zone, List<CoverSlot> _destination)
	{
		if (!ZonePositionCornerMath.TryCreateDomain(_zone, out CornerPositionDomain domain))
			return;
		if (!TryResolveHidePose(_zone.ProtectionHeight, out bool useLowHide))
			return;
		if (!ZonePositionCornerMath.TryBuildUnitRadius(in domain, CoverSlotSpec.CapsuleRadius, CoverSlotSpec.ClearanceMeters,
			    out float radiusMin, out float radiusMax))
			return;
		float radius = Mathf.Clamp(radiusMin + CoverSlotSpec.CornerAnchorExtra, radiusMin, radiusMax);
		Vector3 facing = domain.Facing;
		Vector3 anchor = domain.Point(radius, 0f);
		if (!m_Validator.TryValidate(anchor, out Vector3 snapped))
			return;
		float peekAngle = Mathf.Min(CoverSlotSpec.CornerPeekYawDegrees, domain.HalfAngleDegrees);
		Vector3 rightPoint = domain.Point(radius, peekAngle);
		if (m_Validator.TryValidate(rightPoint, out Vector3 rightSnapped))
		{
			Vector3 direction = PlanarDirection(rightSnapped - domain.Vertex, facing);
			_destination.Add(CreateSlot(_zone, snapped, facing, CoverPeekKind.SideRight, CoverStance.Standing, rightSnapped, direction, useLowHide));
			return;
		}

		Vector3 leftPoint = domain.Point(radius, -peekAngle);
		if (m_Validator.TryValidate(leftPoint, out Vector3 leftSnapped))
		{
			Vector3 direction = PlanarDirection(leftSnapped - domain.Vertex, facing);
			_destination.Add(CreateSlot(_zone, snapped, facing, CoverPeekKind.SideLeft, CoverStance.Standing, leftSnapped, direction, useLowHide));
		}
	}

	private void ResolveObstacle(ProtectionZone _zone, List<CoverSlot> _destination)
	{
		if (!ZonePositionObstacleMath.TryCreateDomain(_zone, out ObstaclePositionDomain domain))
			return;
		float height = _zone.ProtectionHeight > 0.05f ? _zone.ProtectionHeight : domain.Height;
		if (!TryResolveHidePose(height, out bool useLowHide))
			return;

		bool low = ArenaCoverSpec.IsCrouchFireable(height);
		bool tall = !low && height > ArenaCoverSpec.StandingOverheadFireMaxHeight;
		float standoff = ZonePositionObstacleMath.OutsideOffset(CoverSlotSpec.Standoff);
		for (int face = 0; face < 4; face++)
		{
			Vector3 normal;
			Vector3 tangent;
			Vector3 faceCenter;
			float halfLength;
			switch (face)
			{
				case 0:
					normal = domain.Axis;
					tangent = domain.Side;
					faceCenter = domain.Center + domain.Axis * domain.HalfAlong;
					halfLength = domain.HalfAcross;
					break;
				case 1:
					normal = domain.Side;
					tangent = domain.Axis;
					faceCenter = domain.Center + domain.Side * domain.HalfAcross;
					halfLength = domain.HalfAlong;
					break;
				case 2:
					normal = -domain.Axis;
					tangent = domain.Side;
					faceCenter = domain.Center - domain.Axis * domain.HalfAlong;
					halfLength = domain.HalfAcross;
					break;
				default:
					normal = -domain.Side;
					tangent = domain.Axis;
					faceCenter = domain.Center - domain.Side * domain.HalfAcross;
					halfLength = domain.HalfAlong;
					break;
			}

			Vector3 facing = -normal;
			if (tall)
			{
				ResolveTallObstacleFace(_zone, facing, faceCenter, tangent, halfLength, standoff, useLowHide, _destination);
				continue;
			}

			if (!TryBuildSlotInterval(halfLength * 2f, out float tMin, out float tMax))
				continue;
			int count = BuildSlotCenters(tMin, tMax, m_Centers);
			if (count == 0)
				continue;
			Vector3 lineOrigin = faceCenter + normal * standoff;
			lineOrigin.y = 0f;
			CoverPeekKind kind = ClassifyWallPeek(height, out CoverStance stance);
			for (int i = 0; i < m_Centers.Count; i++)
			{
				Vector3 anchor = lineOrigin + tangent * m_Centers[i];
				if (!m_Validator.TryValidate(anchor, out Vector3 snapped))
					continue;
				_destination.Add(CreateSlot(_zone, snapped, facing, kind, stance, snapped, facing, useLowHide));
			}
		}
	}

	private void ResolveTallObstacleFace(
		ProtectionZone _zone,
		Vector3 _facing,
		Vector3 _faceCenter,
		Vector3 _tangent,
		float _halfLength,
		float _standoff,
		bool _useLowHide,
		List<CoverSlot> _destination)
	{
		float width = _halfLength * 2f;
		if (width < CoverSlotSpec.TallWallSingleSlotMinWidth)
			return;
		Vector3 right = Vector3.Cross(Vector3.up, _facing);
		if (width < CoverSlotSpec.TallWallEndMinWidth)
		{
			Vector3 centerLine = _faceCenter - _facing * _standoff;
			centerLine.y = 0f;
			if (m_Validator.TryValidate(centerLine, out Vector3 centerAnchor))
			{
				if (TryAddSidePeek(_zone, centerAnchor, _facing, right, 1f, _useLowHide, _destination))
					return;
				TryAddSidePeek(_zone, centerAnchor, _facing, right, -1f, _useLowHide, _destination);
			}

			return;
		}

		Vector3 lineOrigin = _faceCenter;
		lineOrigin.y = 0f;
		float anchorT = Mathf.Max(0f, _halfLength - CoverSlotSpec.TallWallEndInset);
		for (int end = 0; end < 2; end++)
		{
			float sign = end == 0 ? -1f : 1f;
			Vector3 endDir = _tangent * sign;
			Vector3 anchor = lineOrigin + endDir * anchorT;
			Vector3 normal = -_facing;
			Vector3 outer = anchor + normal * _standoff;
			outer.y = 0f;
			if (!m_Validator.TryValidate(outer, out Vector3 snapped))
				continue;
			Vector3 peekCandidate = snapped + endDir * CoverSlotSpec.TallWallEndPeekOffset;
			if (!m_Validator.TryValidate(peekCandidate, out Vector3 peekPos))
				continue;
			float sideSign = Vector3.Dot(right, endDir) >= 0f ? 1f : -1f;
			CoverPeekKind kind = sideSign >= 0f ? CoverPeekKind.SideRight : CoverPeekKind.SideLeft;
			Vector3 direction = RotatePlanar(_facing, sideSign * CoverSlotSpec.SidePeekYawDegrees);
			_destination.Add(CreateSlot(_zone, snapped, _facing, kind, CoverStance.Standing, peekPos, direction, _useLowHide));
		}
	}

	private void ResolveOpening(ProtectionZone _zone, List<CoverSlot> _destination)
	{
		if ((_zone.Capabilities & ProtectionCapabilities.CanPeek) == 0)
			return;
		if (!TryResolveHidePose(_zone.ProtectionHeight, out bool useLowHide))
			return;
		if (!ZonePositionOpeningMath.TryCreateDomain(_zone, out OpeningPositionDomain domain))
			return;
		if (!TryPlanar(domain.Normal, out Vector3 normal))
			return;
		float outsideOffset = ZonePositionSurfaceMath.OutsideOffset(CoverSlotSpec.Standoff, _zone.Depth);
		for (int side = 0; side < 2; side++)
		{
			int wallSideSign = side == 0 ? 1 : -1;
			Vector3 anchor = domain.Center + normal * (wallSideSign * outsideOffset);
			anchor.y = 0f;
			if (!m_Validator.TryValidate(anchor, out Vector3 snapped))
				continue;
			Vector3 facing = -normal * wallSideSign;
			facing.y = 0f;
			if (facing.sqrMagnitude < 0.0001f)
				continue;
			facing.Normalize();
			_destination.Add(CreateSlot(_zone, snapped, facing, CoverPeekKind.DirectStanding, CoverStance.Standing, snapped, facing, useLowHide));
			return;
		}
	}

	private void ResolveWindow(ProtectionZone _zone, List<CoverSlot> _destination)
	{
		if ((_zone.Capabilities & (ProtectionCapabilities.CanPeek | ProtectionCapabilities.CanObserveThrough)) == 0)
			return;
		if (!ZonePositionOpeningMath.TryCreateDomain(_zone, out OpeningPositionDomain domain))
			return;
		if (!TryResolveHidePose(_zone.ProtectionHeight, out bool useLowHide))
			return;
		float outsideOffset = ZonePositionSurfaceMath.OutsideOffset(CoverSlotSpec.Standoff, _zone.Depth);
		for (int side = 0; side < 2; side++)
		{
			int wallSideSign = side == 0 ? 1 : -1;
			Vector3 anchor = domain.Center + domain.Normal * (wallSideSign * outsideOffset);
			anchor.y = 0f;
			if (!m_Validator.TryValidate(anchor, out Vector3 snapped))
				continue;
			Vector3 facing = -domain.Normal * wallSideSign;
			facing.y = 0f;
			if (facing.sqrMagnitude < 0.0001f)
				continue;
			facing.Normalize();
			_destination.Add(CreateSlot(_zone, snapped, facing, CoverPeekKind.Window, CoverStance.Standing, snapped, facing, useLowHide));
			return;
		}
	}
	#endregion

	#region Helpers
	private bool TryAddSidePeek(
		ProtectionZone _zone,
		Vector3 _anchor,
		Vector3 _facing,
		Vector3 _right,
		float _sideSign,
		bool _useLowHide,
		List<CoverSlot> _destination)
	{
		Vector3 peekCandidate = _anchor + _right * (_sideSign * CoverSlotSpec.SidePeekOffset);
		peekCandidate.y = _anchor.y;
		if (!m_Validator.TryValidate(peekCandidate, out Vector3 peekPosition))
			return false;
		CoverPeekKind kind = _sideSign >= 0f ? CoverPeekKind.SideRight : CoverPeekKind.SideLeft;
		Vector3 direction = RotatePlanar(_facing, _sideSign * CoverSlotSpec.SidePeekYawDegrees);
		_destination.Add(CreateSlot(_zone, _anchor, _facing, kind, CoverStance.Standing, peekPosition, direction, _useLowHide));
		return true;
	}

	private static CoverSlot CreateSlot(
		ProtectionZone _zone,
		Vector3 _anchor,
		Vector3 _facing,
		CoverPeekKind _kind,
		CoverStance _stance,
		Vector3 _peekPosition,
		Vector3 _peekDirection,
		bool _useLowHide)
	{
		return new CoverSlot
		{
			SlotId = _zone.ZoneId * c_SlotIdZoneScale,
			ZoneId = _zone.ZoneId,
			ZoneType = _zone.GeometryType,
			GeometryVersion = _zone.GeometryVersion,
			Anchor = _anchor,
			Facing = _facing,
			ProtectionHeight = _zone.ProtectionHeight,
			Peek = BuildPeek(_peekPosition, _peekDirection, _kind, _stance),
			Hide = BuildHide(_anchor, _facing, _useLowHide)
		};
	}

	private static CoverPeekState BuildPeek(Vector3 _position, Vector3 _direction, CoverPeekKind _kind, CoverStance _stance)
	{
		string poseId;
		float eyeHeight;
		float muzzleHeight;
		switch (_kind)
		{
			case CoverPeekKind.CrouchOver:
				poseId = CoverPoseIds.CrouchOver;
				eyeHeight = CoverSlotSpec.CrouchEyeHeight;
				muzzleHeight = ArenaCoverSpec.CrouchAimingMuzzleHeight;
				break;
			case CoverPeekKind.OverTop:
				poseId = CoverPoseIds.OverTop;
				eyeHeight = CoverSlotSpec.StandingEyeHeight;
				muzzleHeight = ArenaCoverSpec.StandOverheadMuzzleHeight;
				break;
			case CoverPeekKind.SideLeft:
				poseId = CoverPoseIds.SideLeft;
				eyeHeight = CoverSlotSpec.StandingEyeHeight;
				muzzleHeight = ArenaCoverSpec.StandAimingMuzzleHeight;
				break;
			case CoverPeekKind.SideRight:
				poseId = CoverPoseIds.SideRight;
				eyeHeight = CoverSlotSpec.StandingEyeHeight;
				muzzleHeight = ArenaCoverSpec.StandAimingMuzzleHeight;
				break;
			case CoverPeekKind.Window:
				poseId = CoverPoseIds.Window;
				eyeHeight = CoverSlotSpec.StandingEyeHeight;
				muzzleHeight = ArenaCoverSpec.StandAimingMuzzleHeight;
				break;
			default:
				poseId = CoverPoseIds.DirectStanding;
				eyeHeight = CoverSlotSpec.StandingEyeHeight;
				muzzleHeight = ArenaCoverSpec.StandAimingMuzzleHeight;
				break;
		}

		return new CoverPeekState
		{
			Position = _position,
			Stance = _stance,
			PoseId = poseId,
			Kind = _kind,
			Direction = _direction,
			ObservationPoint = _position + Vector3.up * eyeHeight,
			MuzzlePoint = _position + _direction * CoverSlotSpec.MuzzleForwardOffset + Vector3.up * muzzleHeight
		};
	}

	private static CoverHideState BuildHide(Vector3 _anchor, Vector3 _direction, bool _useLowHide)
	{
		string poseId = _useLowHide ? CoverPoseIds.HideCrouchLow : CoverPoseIds.HideCrouch;
		return new CoverHideState
		{
			Position = _anchor,
			Stance = CoverStance.Crouch,
			PoseId = poseId,
			HidePoseId = poseId,
			Direction = _direction,
			Exposure = CoverExposure.Hidden
		};
	}

	private static bool TryResolveHidePose(float _height, out bool _useLowHide)
	{
		// Low cover (0.75 m) is accepted with the current Crouch_Hide clip; measured clip top (0.926 m)
		// exceeds the low fence and is tracked as an open debt until stage 3.
		if (ArenaCoverSpec.IsCrouchFireable(_height))
		{
			_useLowHide = true;
			return true;
		}

		if (_height >= ArenaCoverSpec.CrouchHideMinHeight)
		{
			_useLowHide = false;
			return true;
		}

		if (_height >= ArenaCoverSpec.CrouchHideCoverMinHeight)
		{
			_useLowHide = true;
			return true;
		}

		_useLowHide = false;
		return false;
	}

	private static int BuildSlotCenters(float _tMin, float _tMax, List<float> _centers)
	{
		_centers.Clear();
		if (_tMin > _tMax)
			return 0;
		float halfSlot = CoverSlotSpec.SlotWidth * 0.5f;
		float cMin = _tMin + halfSlot;
		float cMax = _tMax - halfSlot;
		int count;
		if (cMin <= cMax)
		{
			count = 1 + Mathf.FloorToInt((cMax - cMin) / CoverSlotSpec.SlotStep + 0.0001f);
		}
		else
		{
			count = 1;
		}

		if (count <= 1)
		{
			_centers.Add((_tMin + _tMax) * 0.5f);
			return 1;
		}

		float span = cMax - cMin;
		float spacing = Mathf.Min(CoverSlotSpec.SlotStep, span / (count - 1));
		float start = (cMin + cMax) * 0.5f - spacing * (count - 1) * 0.5f;
		for (int i = 0; i < count; i++)
			_centers.Add(start + i * spacing);
		return count;
	}

	private static bool TooCloseToZone(Vector3 _candidate, IReadOnlyList<CoverSlot> _zoneSlots, List<CoverSlot> _destination)
	{
		float minDistance = CoverSlotSpec.FallbackStep * c_FallbackOverlapFactor;
		float minSqr = minDistance * minDistance;
		for (int i = 0; i < _zoneSlots.Count; i++)
		{
			if (PlanarSqr(_candidate, _zoneSlots[i].Anchor) < minSqr)
				return true;
		}

		for (int i = 0; i < _destination.Count; i++)
		{
			if (_destination[i].ZoneId != _zoneSlots[0].ZoneId)
				continue;
			if (PlanarSqr(_candidate, _destination[i].Anchor) < minSqr)
				return true;
		}

		return false;
	}

	private static float PlanarSqr(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return dx * dx + dz * dz;
	}

	private static bool UsesTangentFallback(ProtectionZoneType _type)
	{
		return _type == ProtectionZoneType.Wall || _type == ProtectionZoneType.Obstacle;
	}

	private static CoverPeekKind ClassifyWallPeek(float _height, out CoverStance _stance)
	{
		if (ArenaCoverSpec.IsCrouchFireable(_height))
		{
			_stance = CoverStance.Crouch;
			return CoverPeekKind.CrouchOver;
		}

		_stance = CoverStance.Standing;
		if (_height <= ArenaCoverSpec.StandingAimFireCoverMaxHeight)
			return CoverPeekKind.DirectStanding;
		if (_height <= ArenaCoverSpec.StandingOverheadFireMaxHeight)
			return CoverPeekKind.OverTop;
		return CoverPeekKind.None;
	}

	private static bool TryBuildSlotInterval(float _width, out float _tMin, out float _tMax)
	{
		_tMin = 0f;
		_tMax = 0f;
		if (_width <= 0f)
			return false;
		if (ZonePositionSurfaceMath.TryBuildInterval(_width, CoverSlotSpec.CapsuleRadius, CoverSlotSpec.ClearanceMeters,
			    CoverSlotSpec.EndMargin, out _tMin, out _tMax))
			return true;
		if (_width < CoverSlotSpec.SlotWidth)
			return false;
		_tMin = -_width * 0.5f;
		_tMax = _width * 0.5f;
		return true;
	}

	private static Vector3 RotatePlanar(Vector3 _direction, float _degrees)
	{
		Vector3 rotated = Quaternion.AngleAxis(_degrees, Vector3.up) * _direction;
		rotated.y = 0f;
		return rotated.sqrMagnitude < 0.0001f ? _direction : rotated.normalized;
	}

	private static Vector3 PlanarDirection(Vector3 _delta, Vector3 _fallback)
	{
		_delta.y = 0f;
		return _delta.sqrMagnitude < 0.0001f ? _fallback : _delta.normalized;
	}

	private static bool TryPlanar(Vector3 _value, out Vector3 _planar)
	{
		_planar = _value;
		_planar.y = 0f;
		if (_planar.sqrMagnitude < ZonePositionSurfaceMath.MinAxisSqr)
		{
			_planar = Vector3.zero;
			return false;
		}

		_planar.Normalize();
		return true;
	}
	#endregion
}
