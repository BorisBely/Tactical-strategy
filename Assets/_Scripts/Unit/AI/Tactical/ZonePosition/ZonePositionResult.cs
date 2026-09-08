using System;
using UnityEngine;

/// <summary>
/// #13.2D immutable solve result. Owner of DesiredPosition / DesiredFacing / ExposureMode.
/// Not bake, not Destination, not Occupied, not a log record.
/// </summary>
public readonly struct ZonePositionResult : IEquatable<ZonePositionResult>
{
	#region Public Fields
	public readonly ZonePositionStatus Status;
	public readonly ZonePositionFailureReason Reason;
	public readonly ZoneExposureMode ExposureMode;
	public readonly ZoneExposureReason ExposureReason;
	#endregion

	#region Private Fields
	private readonly Vector3 m_DesiredPosition;
	private readonly Vector3 m_DesiredFacing;
	#endregion

	#region Constructors
	private ZonePositionResult(
		ZonePositionStatus _status,
		ZonePositionFailureReason _reason,
		ZoneExposureMode _exposureMode,
		ZoneExposureReason _exposureReason,
		Vector3 _desiredPosition,
		Vector3 _desiredFacing)
	{
		Status = _status;
		Reason = _reason;
		ExposureMode = _exposureMode;
		ExposureReason = _exposureReason;
		m_DesiredPosition = _desiredPosition;
		m_DesiredFacing = _desiredFacing;
	}
	#endregion

	#region Public Properties
	public bool HasDesiredPosition => Status == ZonePositionStatus.Success;

	public bool HasDesiredFacing => Status == ZonePositionStatus.Success;

	/// <summary>
	/// World stance for this unit in this zone under this ThreatDirection.
	/// Valid only on Success. Not zone center, CoverPoint, mission point, or Nav destination.
	/// </summary>
	public Vector3 DesiredPosition => HasDesiredPosition ? m_DesiredPosition : Vector3.zero;

	/// <summary>
	/// World-space facing. Valid only on Success. Not implicitly ThreatDirection.
	/// </summary>
	public Vector3 DesiredFacing => HasDesiredFacing ? m_DesiredFacing : Vector3.zero;
	#endregion

	#region Public Methods
	public static ZonePositionResult Success(
		Vector3 _desiredPosition,
		Vector3 _desiredFacing,
		ZoneExposureMode _exposureMode)
	{
		ZoneExposureMode mode = _exposureMode;
		if (mode == ZoneExposureMode.None)
			mode = ZoneExposureMode.Hidden;
		return new ZonePositionResult(
			ZonePositionStatus.Success,
			ZonePositionFailureReason.None,
			mode,
			ZoneExposureReason.None,
			_desiredPosition,
			_desiredFacing);
	}

	public ZonePositionResult WithFacing(Vector3 _desiredFacing)
	{
		if (Status != ZonePositionStatus.Success)
			return this;
		return new ZonePositionResult(
			ZonePositionStatus.Success,
			ZonePositionFailureReason.None,
			ExposureMode,
			ExposureReason,
			DesiredPosition,
			_desiredFacing);
	}

	public ZonePositionResult WithExposure(ZoneExposureMode _exposureMode, ZoneExposureReason _exposureReason)
	{
		if (Status != ZonePositionStatus.Success)
			return this;
		ZoneExposureMode mode = _exposureMode;
		if (mode == ZoneExposureMode.None)
			mode = ZoneExposureMode.Hidden;
		return new ZonePositionResult(
			ZonePositionStatus.Success,
			ZonePositionFailureReason.None,
			mode,
			_exposureReason,
			DesiredPosition,
			DesiredFacing);
	}

	public static ZonePositionResult NoPosition(ZonePositionFailureReason _reason)
	{
		ZonePositionFailureReason reason = _reason;
		if (reason == ZonePositionFailureReason.None)
			reason = ZonePositionFailureReason.NoCandidatePosition;
		return new ZonePositionResult(
			ZonePositionStatus.NoPosition,
			reason,
			ZoneExposureMode.None,
			ZoneExposureReason.None,
			Vector3.zero,
			Vector3.zero);
	}

	public bool Equals(ZonePositionResult _other)
	{
		return Status == _other.Status &&
		       Reason == _other.Reason &&
		       ExposureMode == _other.ExposureMode &&
		       ExposureReason == _other.ExposureReason &&
		       DesiredPosition == _other.DesiredPosition &&
		       DesiredFacing == _other.DesiredFacing;
	}

	public override bool Equals(object _obj)
	{
		return _obj is ZonePositionResult other && Equals(other);
	}

	public override int GetHashCode()
	{
		unchecked
		{
			int hash = (int)Status;
			hash = (hash * 397) ^ (int)Reason;
			hash = (hash * 397) ^ (int)ExposureMode;
			hash = (hash * 397) ^ (int)ExposureReason;
			hash = (hash * 397) ^ DesiredPosition.GetHashCode();
			hash = (hash * 397) ^ DesiredFacing.GetHashCode();
			return hash;
		}
	}

	public static bool operator ==(ZonePositionResult _left, ZonePositionResult _right)
	{
		return _left.Equals(_right);
	}

	public static bool operator !=(ZonePositionResult _left, ZonePositionResult _right)
	{
		return !_left.Equals(_right);
	}
	#endregion
}
