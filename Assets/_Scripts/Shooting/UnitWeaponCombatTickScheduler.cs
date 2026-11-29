using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// PERF-ARCH.2.5 / 2.14: global sweep for active weapon combat processors (aim, recoil, discipline, reload).
/// Inactive units are not invoked — not merely early-return in Update.
/// Phase 1+2: each client ticks on its own cadence by unit importance
/// (near 20 Hz, normal ~12 Hz, far/low 8 Hz — see <see cref="PerformanceLodCombatAdapter"/>),
/// with its own measured dt. All client math is dt-scaled, no formula changes.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(56)]
public sealed class UnitWeaponCombatTickScheduler : MonoBehaviour
{
	#region Constants
	private const float DefaultTickIntervalSeconds = 0.05f;
	private const float MaxTickDeltaSeconds = 0.25f;
	private const int MaxClientsPerSweep = 32;
	#endregion

	#region Private Types
	private sealed class CombatTickEntry
	{
		public UnitPerformanceLOD Lod;
		public float NextDue;
		public float LastTick = -1f;
	}
	#endregion

	#region Private Fields
	private static UnitWeaponCombatTickScheduler s_Instance;
	private static readonly RuntimeSchedulerRegistry<IUnitWeaponCombatTick> s_Registry =
		new RuntimeSchedulerRegistry<IUnitWeaponCombatTick>();
	private static readonly Dictionary<IUnitWeaponCombatTick, CombatTickEntry> s_Entries =
		new Dictionary<IUnitWeaponCombatTick, CombatTickEntry>();
	private static int s_SweepCursor;
	#endregion

	#region Public Properties
	public static int ActiveCount => s_Registry.Count;
	#endregion

	#region Public Methods
	public static void Activate(IUnitWeaponCombatTick _client)
	{
		if (!s_Registry.TryRegister(_client, () => PerfDiagWork.WeaponSchedulerRegistered++))
			return;
		Component component = _client as Component;
		UnitPerformanceLOD lod = component != null ? component.GetComponent<UnitPerformanceLOD>() : null;
		s_Entries[_client] = new CombatTickEntry { Lod = lod, NextDue = Time.time, LastTick = -1f };
		RuntimeSchedulerHost.Ensure(ref s_Instance, "UnitWeaponCombatTickScheduler");
	}

	public static void Deactivate(IUnitWeaponCombatTick _client)
	{
		if (!s_Registry.TryUnregister(_client, () => PerfDiagWork.WeaponSchedulerUnregistered++))
			return;
		s_Entries.Remove(_client);
		TryRelease();
	}

	public static void ResetForTests()
	{
		s_Registry.Clear();
		s_Entries.Clear();
		RuntimeSchedulerHost.Release(ref s_Instance);
	}

	/// <summary>EditMode / tests: one full sweep without waiting for LateUpdate. Ignores tiers.</summary>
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
		RunTieredSweepNow();
	}

	/// <summary>
	/// Ticks due clients of the registry, at most <see cref="MaxClientsPerSweep"/>
	/// per sweep (overflow stays due for the next frames). Round-robin start offset
	/// keeps it fair when capped. Removal mid-sweep is tolerated: a client ticked
	/// twice gets ~zero dt the second time, a skipped one stays due.
	/// </summary>
	private static void RunTieredSweepNow()
	{
		List<IUnitWeaponCombatTick> clients = s_Registry.Clients;
		int count = clients.Count;
		if (count <= 0)
			return;

		float now = Time.time;
		int processed = 0;
		int start = count > 0 ? s_SweepCursor % count : 0;
		for (int n = 0; n < count && processed < MaxClientsPerSweep; n++)
		{
			int i = (start + n) % count;
			if (i >= clients.Count)
				continue;
			IUnitWeaponCombatTick client = clients[i];
			if (client == null)
			{
				PerfDiagWork.WeaponSchedulerSkipped++;
				continue;
			}

			CombatTickEntry entry;
			if (!s_Entries.TryGetValue(client, out entry) || entry == null)
			{
				entry = new CombatTickEntry { NextDue = now, LastTick = -1f };
				s_Entries[client] = entry;
			}

			if (now < entry.NextDue)
				continue;

			UnitPerformanceImportance importance = entry.Lod != null
				? entry.Lod.Importance
				: UnitPerformanceImportance.High;
			float interval = PerformanceLodCombatAdapter.TickIntervalSeconds(importance);
			float tickDt = entry.LastTick < 0f
				? Time.deltaTime
				: Mathf.Min(now - entry.LastTick, MaxTickDeltaSeconds);
			entry.LastTick = now;
			entry.NextDue = now + interval;
			processed++;
			PerfDiagWork.WeaponSchedulerTicks++;

			client.RunWeaponCombatTick(tickDt);
			PerfDiagWork.WeaponSchedulerExecuted++;
		}

		s_SweepCursor = (start + processed) % System.Math.Max(1, count);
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
