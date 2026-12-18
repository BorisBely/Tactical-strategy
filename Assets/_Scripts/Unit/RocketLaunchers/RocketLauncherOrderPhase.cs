/// <summary>
/// Фаза приказа гранатомёта.
/// </summary>
public enum RocketLauncherOrderPhase
{
	None = 0,
	Aiming = 1,
	Firing = 2,
	Reloading = 3
}

public enum RocketLauncherOrderResult
{
	None = 0,
	Completed = 1,
	Cancelled = 2,
	Failed = 3
}

public enum RocketLauncherOrderDeny
{
	None = 0,
	Busy = 1,
	NoLauncher = 2,
	NoRocket = 3,
	OutOfRange = 4,
	BallisticsUnreachable = 5,
	UnsafeBackblast = 6,
	InvalidPoint = 7,
	AlreadyLoaded = 8
}
