/// <summary>
/// Single source of truth for who owns the root yaw this frame.
/// Pure arbitration: no Unity API, time or component reads. The driver feeds a
/// per-frame snapshot and applies the returned mode and wake-up commands.
/// </summary>
public enum NavFacingMode
{
	Idle,
	Blocked,
	Manual,
	RunMovement,
	CombatBarrel,
	CombatTarget,
	CombatSpine,
	Alert,
	PathMovement,
	ArrivalSettle,
	CombatReleaseHold
}

public struct FacingArbiterInput
{
	public bool ExternalBlocked;
	public bool BeingDraggedOrCarried;
	public bool CarrierOrDragger;
	public bool Prone;
	public bool SelfHealing;
	public bool StabilizingOther;
	public bool HasVictimFacingOverride;
	public bool ManualFacingAllowed;
	public bool ArrowHoldActive;
	public bool RunSprintActive;
	public bool CombatGraceActive;
	public bool Engaging;
	public bool ReloadBusy;
	public bool Moving;
	public bool HasMovementDirection;
	public bool HighReadyPose;
	public bool CombatShootWalk;
	public bool SpineActive;
	public bool SpineWantsRootRecenter;
	public bool HasAlert;
	public bool ArrivalSettleActive;
	public float MoveToTargetAngleDegrees;
}

public struct FacingArbitrationResult
{
	public NavFacingMode Mode;
	public bool HighReadyTargetMode;
	public bool CancelArrivalSettle;
	public bool ResetCombatVelocity;
	public bool RestoreTurnReady;
}

public static class FacingArbiter
{
	public static FacingArbitrationResult Resolve(
		in FacingArbiterInput _input,
		bool _highReadyTargetMode,
		float _highReadyEnterAngleDegrees,
		float _highReadyReturnAngleDegrees)
	{
		var result = new FacingArbitrationResult
		{
			Mode = NavFacingMode.Idle,
			HighReadyTargetMode = false
		};

		if (_input.ExternalBlocked || _input.BeingDraggedOrCarried)
		{
			result.Mode = NavFacingMode.Blocked;
			result.CancelArrivalSettle = true;
			result.ResetCombatVelocity = true;
			return result;
		}

		if (_input.SelfHealing)
		{
			result.Mode = NavFacingMode.Idle;
			result.CancelArrivalSettle = true;
			result.ResetCombatVelocity = true;
			return result;
		}

		if (_input.StabilizingOther)
		{
			result.Mode = _input.HasVictimFacingOverride
				? NavFacingMode.Manual
				: NavFacingMode.Idle;
			result.CancelArrivalSettle = true;
			result.ResetCombatVelocity = true;
			return result;
		}

		if (_input.CarrierOrDragger || _input.Prone)
		{
			result.CancelArrivalSettle = true;
			result.ResetCombatVelocity = true;
			result.Mode = _input.HasMovementDirection
				? (_input.RunSprintActive ? NavFacingMode.RunMovement : NavFacingMode.PathMovement)
				: NavFacingMode.Idle;
			return result;
		}

		// An explicit blue/green arrow is a persistent route order and outranks
		// the short combat-release grace after a target is lost.
		if (_input.ArrowHoldActive && _input.ManualFacingAllowed)
		{
			result.Mode = NavFacingMode.Manual;
			result.CancelArrivalSettle = true;
			return result;
		}

		if (_input.CombatGraceActive && !_input.RunSprintActive)
		{
			result.Mode = NavFacingMode.CombatReleaseHold;
			result.CancelArrivalSettle = true;
			result.ResetCombatVelocity = true;
			return result;
		}

		if (_input.ManualFacingAllowed)
		{
			result.Mode = NavFacingMode.Manual;
			result.CancelArrivalSettle = true;
			return result;
		}

		if (_input.RunSprintActive)
		{
			result.CancelArrivalSettle = true;
			result.ResetCombatVelocity = true;
			result.Mode = _input.HasMovementDirection
				? NavFacingMode.RunMovement
				: NavFacingMode.Idle;
			return result;
		}

		if (_input.Engaging)
		{
			result.CancelArrivalSettle = true;

			bool highReadyTarget = false;
			if (_input.HighReadyPose && _input.Moving && _input.HasMovementDirection)
			{
				highReadyTarget = FacingArbitrationMath.ResolveHighReadyTargetMode(
					_highReadyTargetMode,
					_input.MoveToTargetAngleDegrees,
					_highReadyEnterAngleDegrees,
					_highReadyReturnAngleDegrees);
			}

			result.HighReadyTargetMode = highReadyTarget;

			if (_input.ReloadBusy && _input.Moving)
			{
				result.Mode = NavFacingMode.PathMovement;
				return result;
			}

			if (_input.CombatShootWalk)
			{
				result.Mode = NavFacingMode.CombatBarrel;
				return result;
			}

			if (_input.HighReadyPose && _input.Moving)
			{
				result.Mode = highReadyTarget
					? NavFacingMode.CombatTarget
					: NavFacingMode.PathMovement;
				return result;
			}

			if (_input.SpineActive)
			{
				result.Mode = NavFacingMode.CombatSpine;
				return result;
			}

			result.Mode = NavFacingMode.CombatTarget;
			return result;
		}

		if (_input.HasAlert)
		{
			result.Mode = NavFacingMode.Alert;
			result.CancelArrivalSettle = true;
			result.ResetCombatVelocity = true;
			return result;
		}

		if (_input.ArrivalSettleActive)
		{
			result.Mode = NavFacingMode.ArrivalSettle;
			return result;
		}

		if (_input.HasMovementDirection)
		{
			result.Mode = NavFacingMode.PathMovement;
			return result;
		}

		result.Mode = NavFacingMode.Idle;
		result.ResetCombatVelocity = true;
		result.RestoreTurnReady = true;
		return result;
	}
}
