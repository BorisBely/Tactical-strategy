/// <summary>
/// Pure run/sprint fast-move readiness state. No Unity objects, no allocations, no Update.
/// The ready layer owns the snapshot; the locomotion driver sends begin/end events.
/// </summary>
public enum FastMovePolicyDecision
{
	None = 0,
	Begin,
	Keep,
	NormalizeToWalk,
	Skipped,
}

public enum FastMoveEndDecision
{
	None = 0,
	Restore,
	Clear,
}

public enum FastMoveExitReason
{
	None = 0,
	Arrived,
	WalkOrder,
	Exhausted,
	HardStop,
	RouteWait,
	PendingCancelled,
	StanceChange,
	BlockingAction,
	PlayerReady,
	PlayerFire,
	WeaponChanged,
	Life,
	Mount,
}

public struct FastMoveEndResult
{
	public FastMoveEndDecision Decision;
	public WeaponPoseMode RestoreMode;
	public bool RestorePeacefulNotReady;
	public FastMoveExitReason Reason;
}

/// <summary>
/// Snapshot + idempotent enter/exit rules for run/sprint. A single instance lives inside
/// <see cref="UnitWeaponReadyHandsLayer"/>. All methods are O(1) and allocation-free.
/// </summary>
public struct FastMoveReadyPolicy
{
	public bool IsActive;
	public bool HasSnapshot;
	public WeaponPoseMode SavedWantedMode;
	public bool SavedPeacefulNotReady;
	public FastMoveExitReason LastExitReason;
	public int BeginCount;
	public int ExitRestoreCount;
	public int ClearCount;
	public int PlayerInterruptCount;

	public FastMovePolicyDecision Begin(
		WeaponPoseMode _wantedMode,
		bool _peacefulNotReady,
		bool _hasWeapon,
		bool _isAlive,
		bool _isMounted,
		bool _isExhausted)
	{
		if (_isExhausted)
			return FastMovePolicyDecision.NormalizeToWalk;
		if (!_isAlive || _isMounted)
			return FastMovePolicyDecision.Skipped;
		if (!_hasWeapon)
			return IsActive ? FastMovePolicyDecision.Keep : FastMovePolicyDecision.Skipped;

		if (IsActive)
			return FastMovePolicyDecision.Keep;

		IsActive = true;
		HasSnapshot = true;
		SavedWantedMode = _wantedMode;
		SavedPeacefulNotReady = _peacefulNotReady;
		BeginCount++;
		return FastMovePolicyDecision.Begin;
	}

	public FastMovePolicyDecision Keep()
	{
		return IsActive ? FastMovePolicyDecision.Keep : FastMovePolicyDecision.None;
	}

	public FastMoveEndResult End(FastMoveExitReason _reason)
	{
		var result = new FastMoveEndResult
		{
			Decision = FastMoveEndDecision.None,
			Reason = _reason,
		};

		if (!IsActive)
			return result;

		LastExitReason = _reason;
		bool restore = ShouldRestore(_reason);
		if (restore && HasSnapshot)
		{
			result.Decision = FastMoveEndDecision.Restore;
			result.RestoreMode = SavedWantedMode;
			result.RestorePeacefulNotReady = SavedPeacefulNotReady;
			ExitRestoreCount++;
			if (IsPlayerInterrupt(_reason))
				PlayerInterruptCount++;
		}
		else
		{
			result.Decision = FastMoveEndDecision.Clear;
			ClearCount++;
			if (IsPlayerInterrupt(_reason))
				PlayerInterruptCount++;
		}

		IsActive = false;
		HasSnapshot = false;
		SavedWantedMode = WeaponPoseMode.Auto;
		SavedPeacefulNotReady = false;
		return result;
	}

	public void Reset()
	{
		this = default;
	}

	public static bool ShouldRestore(FastMoveExitReason _reason)
	{
		switch (_reason)
		{
			case FastMoveExitReason.Arrived:
			case FastMoveExitReason.WalkOrder:
			case FastMoveExitReason.Exhausted:
			case FastMoveExitReason.HardStop:
			case FastMoveExitReason.RouteWait:
			case FastMoveExitReason.PendingCancelled:
			case FastMoveExitReason.StanceChange:
				return true;
			default:
				return false;
		}
	}

	public static bool IsPlayerInterrupt(FastMoveExitReason _reason)
	{
		return _reason == FastMoveExitReason.PlayerReady ||
		       _reason == FastMoveExitReason.PlayerFire;
	}
}

/// <summary>
/// Shared priority of the fast-lock overlay: run/sprint forces NotReady above prone,
/// peaceful carry, proximity and the Aim Chain pose.
/// </summary>
public static class FastMovePoseOverlay
{
	public static WeaponPoseState Resolve(
		bool _fastLocked,
		bool _prone,
		bool _peacefulNotReady,
		bool _proximityBlocked,
		WeaponPoseState _policyPose,
		WeaponPoseState _peacefulHoldPose)
	{
		if (_fastLocked)
			return WeaponPoseState.NotReady;
		if (_prone)
			return WeaponPoseState.Aiming;
		if (_peacefulNotReady)
			return _peacefulHoldPose;
		if (_proximityBlocked)
			return WeaponPoseState.HighReady;
		return _policyPose;
	}
}
