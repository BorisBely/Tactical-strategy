/// <summary>Visual / IK weapon hold pose (gameplay-facing pose identity).</summary>
public enum WeaponPoseState
{
	/// <summary>«Не готов» — peaceful carry. Base relaxed body, no WeaponHold hands layer.</summary>
	NotReady = 0,
	/// <summary>Combat weapon down. Base aim body, LowReady hands animation.</summary>
	LowReady = 1,
	/// <summary>Weapon raised, fire forbidden. Base aim body, HighReady hands animation.</summary>
	HighReady = 2,
	/// <summary>Sights / full aim. Base aim body, Aiming hands animation, aim layer + AimPitch.</summary>
	Aiming = 3,
	/// <summary>From the hip. Base aim body, HipFire hands animation, aim layer active; vertical aim like Aiming.</summary>
	HipFire = 4,
}

/// <summary>Pose classification used by fire, aim, animator, base-clip and Auto AI paths.</summary>
public static class WeaponPoseStateExtensions
{
	public static bool IsPeacefulCarryPose(this WeaponPoseState _pose) =>
		_pose == WeaponPoseState.NotReady;

	/// <summary>Combat raised poses used by run/sprint/turn suppression (LowReady is "already down").</summary>
	public static bool IsCombatPose(this WeaponPoseState _pose)
	{
		switch (_pose)
		{
			case WeaponPoseState.HighReady:
			case WeaponPoseState.Aiming:
				return true;
			default:
				return false;
		}
	}

	/// <summary>Poses allowed to accumulate aim progress. Trigger pull uses <see cref="CanShootFromPose"/>.</summary>
	public static bool CanFireFromPose(this WeaponPoseState _pose)
	{
		switch (_pose)
		{
			case WeaponPoseState.HipFire:
			case WeaponPoseState.Aiming:
				return true;
			default:
				return false;
		}
	}

	/// <summary>Trigger pull is allowed only from HipFire / Aiming.</summary>
	public static bool CanShootFromPose(this WeaponPoseState _pose)
	{
		switch (_pose)
		{
			case WeaponPoseState.HipFire:
			case WeaponPoseState.Aiming:
				return true;
			default:
				return false;
		}
	}

	/// <summary>Hip-fire hold (idle or moving; body base is the same aim base).</summary>
	public static bool IsHipFireHold(this WeaponPoseState _pose) =>
		_pose == WeaponPoseState.HipFire;

	public static bool CanAccumulateAimFromPose(this WeaponPoseState _pose) =>
		_pose.CanFireFromPose();

	/// <summary>Relaxed idle/body: NotReady only. All combat states use the aim base.</summary>
	public static bool UsesRelaxedStandIdle(this WeaponPoseState _pose) =>
		_pose == WeaponPoseState.NotReady;

	/// <summary>Vehicle seat clip: Seat_Aim for all combat states, Seat_relax for NotReady.</summary>
	public static bool UsesVehicleSeatAimClip(this WeaponPoseState _pose) =>
		!_pose.IsPeacefulCarryPose();

	/// <summary>
	/// Armed combat base (LowReady / HighReady / Aiming / HipFire).
	/// Drives animator <c>WeaponReady</c> (aim locomotion/idle branch) and <c>WeaponStandIdle</c>.
	/// This is not the fire gate — see <see cref="CanShootFromPose"/>.
	/// </summary>
	public static bool IsArmedCombatPose(this WeaponPoseState _pose) =>
		_pose != WeaponPoseState.NotReady;

	/// <summary>
	/// Raised toward a threat sector (HighReady / Aiming / HipFire).
	/// Used by body/spine facing. Not the fire gate.
	/// </summary>
	public static bool IsWeaponRaised(this WeaponPoseState _pose) =>
		_pose == WeaponPoseState.HighReady
		|| _pose == WeaponPoseState.Aiming
		|| _pose == WeaponPoseState.HipFire;

	/// <summary>Full right/left hand grip hold. NotReady keeps the weaker peaceful weight.</summary>
	public static bool UsesFullGripHold(this WeaponPoseState _pose) =>
		!_pose.IsPeacefulCarryPose();
}

/// <summary>Player / AI selection mode. Auto resolves to a <see cref="WeaponPoseState"/> from baked caps.</summary>
public enum WeaponPoseMode
{
	LowReady = 0,
	HighReady = 1,
	Aiming = 2,
	HipFire = 3,
	Auto = 4,
}

public static class WeaponPoseModeExtensions
{
	/// <summary>Manual E cycle: LowReady → HighReady → Aiming → HipFire → LowReady.</summary>
	public static bool IsManualCombatMode(this WeaponPoseMode _mode)
	{
		switch (_mode)
		{
			case WeaponPoseMode.LowReady:
			case WeaponPoseMode.HighReady:
			case WeaponPoseMode.Aiming:
			case WeaponPoseMode.HipFire:
				return true;
			default:
				return false;
		}
	}
}
