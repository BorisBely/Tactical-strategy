/// <summary>
/// Чистая политика выбора оружия. Без Physics, Unity API, строк, LINQ и поиска компонентов.
/// </summary>
public static class AICombatWeaponPolicy
{
	public static AICombatWeaponDecision Evaluate(in AICombatWeaponContext _context)
	{
		if (_context.PlanAlreadyActive)
			return new AICombatWeaponDecision { Kind = AICombatWeaponKind.None, Reason = AICombatWeaponDenyReason.None };

		if (!_context.IsAutonomousEnemy)
			return Deny(AICombatWeaponDenyReason.NotEnemy);
		if (!_context.ActionAllowsEngage)
			return Deny(AICombatWeaponDenyReason.ActionNotEngage);
		if (!_context.TargetAlive)
			return Deny(AICombatWeaponDenyReason.TargetDead);
		if (!_context.TargetVisible)
			return Deny(AICombatWeaponDenyReason.TargetNotVisible);
		if (_context.IsBusy)
			return Deny(AICombatWeaponDenyReason.Busy);
		if (_context.InVehicleOrTurret)
			return Deny(AICombatWeaponDenyReason.InVehicleOrTurret);

		bool grenadeValid = IsGrenadeValid(in _context);
		bool rocketValid = IsRocketValid(in _context);
		bool primarySuitable = (_context.PrimaryCanFire || _context.PrimaryCanReload) &&
		                       _context.TargetDistanceSqr <= _context.PrimaryEffectiveRangeSqr;

		if (_context.TargetIsVehicle && rocketValid)
			return Choose(AICombatWeaponKind.RocketLauncher);

		bool grenadeCluster = grenadeValid && _context.VisibleHostilesNearTarget >= 2;
		if (grenadeCluster)
			return Choose(AICombatWeaponKind.FragGrenade);

		if (primarySuitable)
		{
			if (grenadeValid && _context.SingleGrenadeChancePassed)
				return Choose(AICombatWeaponKind.FragGrenade);
			return Choose(AICombatWeaponKind.Primary);
		}

		if (rocketValid)
			return Choose(AICombatWeaponKind.RocketLauncher);

		if (grenadeValid)
			return Choose(AICombatWeaponKind.FragGrenade);

		if (_context.PrimaryCanFire || _context.PrimaryCanReload)
			return Choose(AICombatWeaponKind.Primary);

		if (_context.FragGrenadeCount <= 0 && !_context.RocketAvailable)
			return Deny(AICombatWeaponDenyReason.NoPrimaryAmmo);

		return Deny(AICombatWeaponDenyReason.GrenadeCooldown);
	}

	private static bool IsGrenadeValid(in AICombatWeaponContext _context)
	{
		if (_context.FragGrenadeCount <= 0)
			return false;
		if (!_context.GrenadeThrowRangeValid)
			return false;
		if (!_context.GrenadeSelfSafe || !_context.GrenadeArcSafe || !_context.GrenadeBlastSafe)
			return false;
		if (!_context.GrenadeCooldownReady)
			return false;
		if (_context.GrenadesUsedOnTarget >= _context.GrenadeTargetLimit)
			return false;
		return true;
	}

	private static bool IsRocketValid(in AICombatWeaponContext _context)
	{
		return _context.RocketAvailable &&
		       _context.RocketRangeValid &&
		       _context.RocketBallisticsReachable &&
		       _context.RocketBackblastSafe &&
		       _context.RocketBlastSafe &&
		       _context.RocketCooldownReady;
	}

	private static AICombatWeaponDecision Choose(AICombatWeaponKind _kind)
	{
		return new AICombatWeaponDecision { Kind = _kind, Reason = AICombatWeaponDenyReason.None };
	}

	private static AICombatWeaponDecision Deny(AICombatWeaponDenyReason _reason)
	{
		return new AICombatWeaponDecision { Kind = AICombatWeaponKind.None, Reason = _reason };
	}
}
