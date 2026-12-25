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
	#endregion

	#region Private Fields
	private readonly ICoverSlotValidator m_Validator;
	private readonly List<float> m_Centers = new List<float>(16);
	private readonly List<float> m_FallbackCenters = new List<float>(16);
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

	public int ResolveFallbackSide(
		ProtectionZone _zone,
		IReadOnlyList<CoverSlot> _sideSlots,
		Vector3 _activeNormal,
		int _maxCount,
		List<CoverSlot> _destination)
	{
		if (_zone == null || _sideSlots == null || _sideSlots.Count == 0 || _destination == null || _maxCount <= 0)
			return 0;
		Vector3 activeNormal;
		if (!TryPlanar(_activeNormal, out activeNormal) && !TryPlanar(-_sideSlots[0].Facing, out activeNormal))
			return 0;
		Vector3 facing = -activeNormal;
		Vector3 lateral = Vector3.Cross(Vector3.up, activeNormal);
		if (lateral.sqrMagnitude < 0.0001f)
		{
			if (!TryPlanar(_zone.Axis, out lateral))
				lateral = Vector3.right;
		}
		else
		{
			lateral.Normalize();
		}

		if (!SupportsFallbackRows(_zone, _sideSlots))
			return 0;
		Vector3 faceCenter;
		float width;
		ResolveFallbackFace(_zone, activeNormal, out faceCenter, out width);
		faceCenter.y = 0f;
		float span0 = Mathf.Max(0f, width - 2f * CoverSlotSpec.EndCenterMargin);
		int added = 0;
		for (int row = 1; row <= CoverSlotSpec.FallbackRowCount && added < _maxCount; row++)
		{
			BuildFaceSlotCentersRaw(span0, CoverSlotSpec.FallbackStep, m_FallbackCenters);
			Vector3 rowOrigin = faceCenter + activeNormal * (CoverSlotSpec.Standoff + row * CoverSlotSpec.FallbackStep);
			rowOrigin.y = 0f;
			for (int c = 0; c < m_FallbackCenters.Count && added < _maxCount; c++)
			{
				Vector3 candidate = rowOrigin + lateral * m_FallbackCenters[c];
				candidate.y = 0f;
				if (!m_Validator.TryValidate(candidate, out Vector3 snapped))
					continue;
				if (TooCloseToExisting(snapped, _sideSlots, _destination))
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
					Capacity = _sideSlots.Count,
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

		int count = BuildFaceSlotCenters(width, m_Centers);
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

			int count = BuildFaceSlotCenters(halfLength * 2f, m_Centers);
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

	private static int BuildFaceSlotCenters(float _width, List<float> _centers)
	{
		_centers.Clear();
		if (_width < CoverSlotSpec.SlotWidth)
			return 0;
		float span = Mathf.Max(0f, _width - 2f * CoverSlotSpec.EndCenterMargin);
		return BuildFaceSlotCentersRaw(span, CoverSlotSpec.SlotStep, _centers);
	}

	private static int BuildFaceSlotCentersRaw(float _span, float _step, List<float> _centers)
	{
		_centers.Clear();
		if (_span <= 0.0001f)
		{
			_centers.Add(0f);
			return 1;
		}

		int count = Mathf.FloorToInt(_span / _step + 0.0001f) + 1;
		if (count <= 1)
		{
			_centers.Add(0f);
			return 1;
		}

		float spacing = _span / (count - 1);
		float start = -_span * 0.5f;
		for (int i = 0; i < count; i++)
			_centers.Add(start + i * spacing);
		return count;
	}

	private static bool SupportsFallbackRows(ProtectionZone _zone, IReadOnlyList<CoverSlot> _sideSlots)
	{
		if (_zone.GeometryType == ProtectionZoneType.Obstacle)
			return _zone.ProtectionHeight <= ArenaCoverSpec.StandingOverheadFireMaxHeight;
		if (_zone.GeometryType == ProtectionZoneType.Wall)
			return _zone.ProtectionHeight <= ArenaCoverSpec.StandingOverheadFireMaxHeight;
		return false;
	}

	private static void ResolveFallbackFace(
		ProtectionZone _zone,
		Vector3 _activeNormal,
		out Vector3 _faceCenter,
		out float _width)
	{
		if (_zone.GeometryType == ProtectionZoneType.Obstacle)
		{
			Vector3 axis;
			if (!TryPlanar(_zone.Axis, out axis))
				axis = Vector3.right;
			Vector3 side = Vector3.Cross(Vector3.up, axis).normalized;
			Vector3 extents = _zone.ObstacleExtents;
			float dotAxis = Vector3.Dot(_activeNormal, axis);
			float dotSide = Vector3.Dot(_activeNormal, side);
			if (Mathf.Abs(dotAxis) >= Mathf.Abs(dotSide))
			{
				float sign = dotAxis >= 0f ? 1f : -1f;
				_faceCenter = Flatten(_zone.Center + axis * (sign * Mathf.Max(0f, extents.z) * 0.5f));
				_width = Mathf.Max(0f, extents.x);
			}
			else
			{
				float sign = dotSide >= 0f ? 1f : -1f;
				_faceCenter = Flatten(_zone.Center + side * (sign * Mathf.Max(0f, extents.x) * 0.5f));
				_width = Mathf.Max(0f, extents.z);
			}

			return;
		}

		_faceCenter = Flatten(_zone.Center);
		_width = Mathf.Max(0f, _zone.Width);
	}

	private static bool TooCloseToExisting(Vector3 _candidate, IReadOnlyList<CoverSlot> _sideSlots, List<CoverSlot> _destination)
	{
		float minDistance = CoverSlotSpec.FallbackStep - 0.001f;
		float minSqr = minDistance * minDistance;
		for (int i = 0; i < _sideSlots.Count; i++)
		{
			if (PlanarSqr(_candidate, _sideSlots[i].Anchor) < minSqr)
				return true;
		}

		int zoneId = _sideSlots[0].ZoneId;
		for (int i = 0; i < _destination.Count; i++)
		{
			if (_destination[i].ZoneId != zoneId)
				continue;
			if (PlanarSqr(_candidate, _destination[i].Anchor) < minSqr)
				return true;
		}

		return false;
	}

	private static Vector3 Flatten(Vector3 _value)
	{
		_value.y = 0f;
		return _value;
	}

	private static float PlanarSqr(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return dx * dx + dz * dz;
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
