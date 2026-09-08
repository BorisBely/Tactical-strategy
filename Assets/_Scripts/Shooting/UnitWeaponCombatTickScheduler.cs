using UnityEngine;

/// <summary>
/// PERF-ARCH.2.5 / 2.14: global sweep for active weapon combat processors (aim, recoil, discipline, reload).
/// Inactive units are not invoked — not merely early-return in Update.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(56)]
public sealed class UnitWeaponCombatTickScheduler : MonoBehaviour
{
	#region Private Fields
	private static UnitWeaponCombatTickScheduler s_Instance;
	private static readonly RuntimeSchedulerRegistry<IUnitWeaponCombatTick> s_Registry =
		new RuntimeSchedulerRegistry<IUnitWeaponCombatTick>();
	#endregion

	#region Public Properties
	public static int ActiveCount => s_Registry.Count;
	#endregion

	#region Public Methods
	public static void Activate(IUnitWeaponCombatTick _client)
	{
		if (!s_Registry.TryRegister(_client, () => PerfDiagWork.WeaponSchedulerRegistered++))
			return;
		RuntimeSchedulerHost.Ensure(ref s_Instance, "UnitWeaponCombatTickScheduler");
	}

	public static void Deactivate(IUnitWeaponCombatTick _client)
	{
		if (!s_Registry.TryUnregister(_client, () => PerfDiagWork.WeaponSchedulerUnregistered++))
			return;
		TryRelease();
	}

	public static void ResetForTests()
	{
		s_Registry.Clear();
		RuntimeSchedulerHost.Release(ref s_Instance);
	}

	/// <summary>EditMode / tests: one sweep without waiting for LateUpdate.</summary>
	public static void RunSweepNow(float _deltaTime)
	{
		PerfDiagWork.WeaponSchedulerTicks++;
		float dt = Mathf.Max(0f, _deltaTime);
		RuntimeSweepExecutor.ExecuteReverse(
			s_Registry.Clients,
			_client => _client == null,
			_client => _client.RunWeaponCombatTick(dt),
			() => PerfDiagWork.WeaponSchedulerExecuted++,
			() => PerfDiagWork.WeaponSchedulerSkipped++);
	}
	#endregion

	#region Unity Lifecycle
	private void LateUpdate()
	{
		if (PerformanceIsolation.DisableCombatStack)
			return;
		RunSweepNow(Time.deltaTime);
	}

	private void OnDestroy()
	{
		if (s_Instance == this)
			s_Instance = null;
	}
	#endregion

	#region Private Methods
	private static void TryRelease()
	{
		if (s_Registry.Count > 0)
			return;
		RuntimeSchedulerHost.Release(ref s_Instance);
	}
	#endregion
}
