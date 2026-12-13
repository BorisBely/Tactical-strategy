using UnityEngine;

public enum AICombatWeaponKind
{
	None = 0,
	Primary = 1,
	FragGrenade = 2,
	RocketLauncher = 3
}

public enum AICombatWeaponDenyReason
{
	None = 0,
	NotEnemy = 1,
	NoTarget = 2,
	TargetNotVisible = 3,
	TargetDead = 4,
	ActionNotEngage = 5,
	Busy = 6,
	InVehicleOrTurret = 7,
	NoPrimaryAmmo = 8,
	NoGrenade = 9,
	GrenadeOutOfRange = 10,
	GrenadeSelfUnsafe = 11,
	GrenadeArcUnsafe = 12,
	GrenadeBlastUnsafe = 13,
	GrenadeCooldown = 14,
	GrenadeTargetLimit = 15,
	NoRocket = 16,
	RocketOutOfRange = 17,
	RocketBallistics = 18,
	RocketBackblastUnsafe = 19,
	RocketBlastUnsafe = 20,
	RocketCooldown = 21,
	RetreatOrFlee = 22,
	Timeout = 23
}

/// <summary>
/// Структурный снимок для чистой политики. Никакого Physics, Unity API и строк.
/// </summary>
public struct AICombatWeaponContext
{
	public bool IsAutonomousEnemy;
	public bool ActionAllowsEngage;
	public bool IsBusy;
	public bool InVehicleOrTurret;
	public bool TargetAlive;
	public bool TargetVisible;
	public bool TargetIsVehicle;
	public float TargetDistanceSqr;
	public float PrimaryEffectiveRangeSqr;
	public bool PrimaryCanFire;
	public bool PrimaryCanReload;
	public int FragGrenadeCount;
	public bool GrenadeThrowRangeValid;
	public bool GrenadeSelfSafe;
	public bool GrenadeArcSafe;
	public bool GrenadeBlastSafe;
	public bool GrenadeCooldownReady;
	public int GrenadesUsedOnTarget;
	public int GrenadeTargetLimit;
	public int VisibleHostilesNearTarget;
	public bool SingleGrenadeChancePassed;
	public bool RocketAvailable;
	public bool RocketRangeValid;
	public bool RocketBallisticsReachable;
	public bool RocketBackblastSafe;
	public bool RocketBlastSafe;
	public bool RocketCooldownReady;
	public bool PlanAlreadyActive;
}

public struct AICombatWeaponDecision
{
	public AICombatWeaponKind Kind;
	public AICombatWeaponDenyReason Reason;
}

/// <summary>
/// Зафиксированный план альтернативного действия. Строк в горячем пути нет.
/// </summary>
public struct AICombatWeaponPlan
{
	public AICombatWeaponKind Kind;
	public AICombatWeaponDenyReason Reason;
	public Transform Target;
	public EntityId TargetId;
	public Vector3 AimPoint;
	public bool HasAimPoint;
	public ItemDefinition GrenadeDefinition;
	public int LauncherBagIndex;
	public float CreatedAt;
	public float Deadline;
	public int Attempts;
}
