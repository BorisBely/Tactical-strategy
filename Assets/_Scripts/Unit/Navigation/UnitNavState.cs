using System;
using UnityEngine;

/// <summary>PERF-ARCH.2.6.3: shared navigation state + change events. Written by <see cref="UnitNavLocomotionDriver"/>.</summary>
[DisallowMultipleComponent]
public sealed class UnitNavState : MonoBehaviour
{
	#region Types
	public enum MovementMode
	{
		Idle,
		Moving,
		Pending
	}
	#endregion

	#region Events
	public event Action DestinationChanged;
	public event Action MovementStateChanged;
	public event Action MoveTierChanged;
	public event Action StanceChanged;
	public event Action FacingChanged;
	public event Action ArrivalChanged;
	#endregion

	#region Public Properties
	public Vector3 Destination { get; private set; }
	public MovementMode Mode { get; private set; } = MovementMode.Idle;
	public UnitNavLocomotionDriver.MoveTier MoveTier { get; private set; } = UnitNavLocomotionDriver.MoveTier.Walk;
	public LocomotionStance Stance { get; private set; } = LocomotionStance.Standing;
	public bool IsMoving { get; private set; }
	public bool IsArrived { get; private set; } = true;
	public float? DesiredFacing { get; private set; }
	#endregion

	#region Internal API (Driver-owned)
	internal void SetDestination(Vector3 _destination)
	{
		if ((Destination - _destination).sqrMagnitude < 1e-8f)
			return;

		Destination = _destination;
		DestinationChanged?.Invoke();
	}

	internal void SetMoveTier(UnitNavLocomotionDriver.MoveTier _tier)
	{
		if (MoveTier == _tier)
			return;

		MoveTier = _tier;
		MoveTierChanged?.Invoke();
	}

	internal void SetStance(LocomotionStance _stance)
	{
		if (Stance == _stance)
			return;

		Stance = _stance;
		StanceChanged?.Invoke();
	}

	internal void SetMovementMode(MovementMode _mode, bool _isMoving)
	{
		bool modeChanged = Mode != _mode;
		bool movingChanged = IsMoving != _isMoving;
		if (!modeChanged && !movingChanged)
			return;

		Mode = _mode;
		IsMoving = _isMoving;
		MovementStateChanged?.Invoke();
	}

	internal void SetArrived(bool _arrived)
	{
		if (IsArrived == _arrived)
			return;

		IsArrived = _arrived;
		ArrivalChanged?.Invoke();
		if (_arrived)
			SetMovementMode(MovementMode.Idle, false);
	}

	internal void SetDesiredFacing(float? _yawDegrees)
	{
		if (DesiredFacing.HasValue == _yawDegrees.HasValue &&
		    (!_yawDegrees.HasValue || Mathf.Abs(DesiredFacing.Value - _yawDegrees.Value) < 0.01f))
			return;

		DesiredFacing = _yawDegrees;
		FacingChanged?.Invoke();
	}
	#endregion
}
