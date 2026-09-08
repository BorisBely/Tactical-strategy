using UnityEngine;

/// <summary>
/// #13.2F.2 reservation phase. Same names as cover slot lifecycle.
/// Occupied here is zone-board phase only — not CoverOccupancyBoard.
/// </summary>
public enum ZoneReservationPhase
{
	None = 0,
	Reserved = 1,
	Approaching = 2,
	Acquired = 3,
	Occupied = 4,
	Released = 5
}

/// <summary>
/// Why a zone reservation was granted, denied, or released.
/// CandidateId is not a reason and not a key.
/// </summary>
public enum ZoneReservationReason
{
	None = 0,
	Granted = 1,
	Idempotent = 2,
	DeniedInvalidRequest = 3,
	DeniedNoDesiredPosition = 4,
	DeniedOverlap = 5,
	Released = 6,
	GeometryInvalid = 7,
	DestinationVersionChanged = 8,
	Death = 9,
	Unconscious = 10,
	CommandChanged = 11,
	PathInvalid = 12,
	Timeout = 13,
	RequestInvalid = 14,
	DeniedNoSpace = 15,
	OccupancyRejected = 16
}

/// <summary>
/// Runtime footprint around DesiredPosition. Disk in XZ, not a baked CandidateId,
/// not the whole ProtectionZone, not SurfaceSlot_N.
/// </summary>
public readonly struct ZoneReservationFootprint
{
	#region Public Fields
	public readonly Vector3 Center;
	public readonly float Radius;
	#endregion

	#region Constructors
	public ZoneReservationFootprint(Vector3 _center, float _radius)
	{
		Center = _center;
		Radius = Mathf.Max(0f, _radius);
	}
	#endregion

	#region Public Methods
	public bool Overlaps(in ZoneReservationFootprint _other)
	{
		float combined = Radius + _other.Radius;
		return CoverSpatialMath.PlanarDistanceSqr(Center, _other.Center) <= combined * combined;
	}
	#endregion
}

/// <summary>
/// #13.2F.2 request. DesiredPosition is where the unit wants to stand.
/// Footprint is the interval to protect from conflict. They are not identical.
/// </summary>
public readonly struct ZoneReservationRequest
{
	#region Public Fields
	public readonly int UnitId;
	public readonly int ZoneId;
	public readonly int GeometryVersion;
	public readonly int DestinationVersion;
	public readonly Vector3 DesiredPosition;
	public readonly bool HasDesiredPosition;
	public readonly float FootprintRadius;
	public readonly int Sequence;
	#endregion

	#region Constructors
	public ZoneReservationRequest(
		int _unitId,
		int _zoneId,
		int _geometryVersion,
		int _destinationVersion,
		Vector3 _desiredPosition,
		bool _hasDesiredPosition,
		float _footprintRadius = 0f,
		int _sequence = 0)
	{
		UnitId = _unitId;
		ZoneId = _zoneId;
		GeometryVersion = _geometryVersion;
		DestinationVersion = _destinationVersion;
		DesiredPosition = _desiredPosition;
		HasDesiredPosition = _hasDesiredPosition;
		FootprintRadius = _footprintRadius;
		Sequence = _sequence;
	}
	#endregion

	#region Public Properties
	public bool IsStructurallyValid => UnitId != 0 && ZoneId != 0;
	#endregion

	#region Public Methods
	public static ZoneReservationRequest Valid(
		int _unitId,
		int _zoneId,
		int _geometryVersion,
		int _destinationVersion,
		Vector3 _desiredPosition,
		float _footprintRadius = 0f,
		int _sequence = 0)
	{
		return new ZoneReservationRequest(
			_unitId,
			_zoneId,
			_geometryVersion,
			_destinationVersion,
			_desiredPosition,
			true,
			_footprintRadius,
			_sequence);
	}

	public ZoneReservationFootprint ToFootprint(float _defaultRadius)
	{
		float radius = FootprintRadius > 0f ? FootprintRadius : _defaultRadius;
		return new ZoneReservationFootprint(DesiredPosition, radius);
	}
	#endregion
}

/// <summary>
/// #13.2F.2 grant / deny payload. No CandidateId. Does not create Destination or Move.
/// </summary>
public readonly struct ZoneReservationResult
{
	#region Public Fields
	public readonly bool Granted;
	public readonly int ReservationId;
	public readonly int UnitId;
	public readonly int ZoneId;
	public readonly int GeometryVersion;
	public readonly int DestinationVersion;
	public readonly Vector3 DesiredPosition;
	public readonly ZoneReservationFootprint Footprint;
	public readonly ZoneReservationReason Reason;
	public readonly ZoneReservationPhase Phase;
	public readonly int OwnerUnitId;
	public readonly int Sequence;
	#endregion

	#region Constructors
	public ZoneReservationResult(
		bool _granted,
		int _reservationId,
		int _unitId,
		int _zoneId,
		int _geometryVersion,
		int _destinationVersion,
		Vector3 _desiredPosition,
		ZoneReservationFootprint _footprint,
		ZoneReservationReason _reason,
		ZoneReservationPhase _phase,
		int _ownerUnitId,
		int _sequence)
	{
		Granted = _granted;
		ReservationId = _reservationId;
		UnitId = _unitId;
		ZoneId = _zoneId;
		GeometryVersion = _geometryVersion;
		DestinationVersion = _destinationVersion;
		DesiredPosition = _desiredPosition;
		Footprint = _footprint;
		Reason = _reason;
		Phase = _phase;
		OwnerUnitId = _ownerUnitId;
		Sequence = _sequence;
	}
	#endregion

	#region Public Properties
	public bool Denied => !Granted;
	#endregion
}
