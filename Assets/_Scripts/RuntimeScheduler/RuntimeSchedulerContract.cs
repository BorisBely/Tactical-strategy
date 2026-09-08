/// <summary>
/// PERF-ARCH.2.14: documented scheduling contract — mechanics only, no domain semantics.
/// </summary>
public interface IScheduledRuntimeDomain
{
	void RegisterDomainClient(object _client);
	void UnregisterDomainClient(object _client);
}

/// <summary>
/// PERF-ARCH.2.14 scheduling mechanics template (not a master scheduler):
/// Domain Event / Dirty → Registration → Budget/Cadence/Stagger → Execute(callback) → Telemetry.
/// </summary>
public static class RuntimeSchedulerContract
{
	public const string Pattern =
		"WHY=domain events/dirty | WHEN=scheduler infrastructure | WHAT=domain implementation";
}
