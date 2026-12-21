using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Single runtime orchestrator for vision: drives every registered UnitVision observer
/// through one Update/LateUpdate loop, owns the spatial grid, per-observer state and
/// probe/link tables. UnitVision is a thin facade over this service.
/// </summary>
[DisallowMultipleComponent]
public sealed class VisionService : MonoBehaviour
{
	#region Static State
	private static VisionService s_Instance;
	private static readonly Dictionary<UnitVision, VisionObserverState> s_States =
		new Dictionary<UnitVision, VisionObserverState>(128);
	private static readonly List<VisionObserverState> s_Order = new List<VisionObserverState>(128);
	private static readonly VisionSpatialGrid s_Grid = new VisionSpatialGrid();
	private static readonly VisionOccluderGrid s_OccluderGrid = new VisionOccluderGrid();
	#endregion

	#region Public Properties
	public static VisionSpatialGrid Grid => s_Grid;
	public static VisionOccluderGrid OccluderGrid => s_OccluderGrid;
	public static int ObserverCount
	{
		get
		{
			PruneDestroyed();
			return s_Order.Count;
		}
	}
	#endregion

	#region Unity Hooks
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		s_Instance = null;
		s_States.Clear();
		s_Order.Clear();
		s_Grid.Clear();
		s_OccluderGrid.Clear();
		TacticalTransparency.ClearCache();
	}
	#endregion

	#region Registration
	public static void Register(UnitVision _vision)
	{
		if (_vision == null)
			return;

		if (s_States.TryGetValue(_vision, out VisionObserverState existing) && existing != null)
		{
			UpdateGridRegistration(existing);
			return;
		}

		var state = new VisionObserverState(_vision);
		s_States[_vision] = state;
		s_Order.Add(state);
		UpdateGridRegistration(state);
		state.SyncChecker();
		RuntimeSchedulerHost.Ensure(ref s_Instance, "VisionService");
	}

	public static void Unregister(UnitVision _vision)
	{
		if (_vision == null)
			return;

		if (s_States.TryGetValue(_vision, out VisionObserverState state))
		{
			s_States.Remove(_vision);
			if (state != null)
			{
				int linkCount = state.Links.Count;
				if (linkCount > 0)
				{
					VisionServiceTelemetry.LinksRemoved += linkCount;
					VisionServiceTelemetry.ActiveLinks = Mathf.Max(0, VisionServiceTelemetry.ActiveLinks - linkCount);
				}

				s_Order.Remove(state);
			}
		}

		s_Grid.Unregister(_vision);
		PruneDestroyed();
		if (s_Order.Count == 0)
			RuntimeSchedulerHost.Release(ref s_Instance);
	}

	public static void ResetForTests()
	{
		s_States.Clear();
		s_Order.Clear();
		s_Grid.Clear();
		s_OccluderGrid.Clear();
		VisionDynamicOccluder.OnGridCleared();
		TacticalTransparency.ClearCache();
		RuntimeSchedulerHost.Release(ref s_Instance);
	}

	public static long ComputeCorridorStamp(Vector3 _from, Vector3 _to, int _excludedOccluderId = 0)
	{
		return s_OccluderGrid.ComputeCorridorStamp(_from, _to, _excludedOccluderId);
	}

	public static void NotifyBodyVersionChanged(UnitVision _target)
	{
		if (_target == null)
			return;
		Transform targetTransform = _target.transform;
		for (int i = 0; i < s_Order.Count; i++)
		{
			VisionObserverState state = s_Order[i];
			if (state != null)
				state.InvalidateLinksTo(targetTransform, VisionLinkDirtyReason.TargetBodyVersion);
		}
	}

	public static void NotifyObserverVersionChanged(UnitVision _observer)
	{
		VisionObserverState state = GetState(_observer);
		if (state != null)
			state.InvalidateAllLinks(VisionLinkDirtyReason.ObserverVersion);
	}

	public static void NotifyUnitRegistered(UnitVisionRegistry _registry, UnitVision _unit, UnitTeamId _team)
	{
		if (_unit == null)
			return;
		s_Grid.Register(_unit, _team, _registry);
		if (s_States.TryGetValue(_unit, out VisionObserverState state) && state != null)
			UpdateGridRegistration(state);
	}

	public static void NotifyUnitUnregistered(UnitVision _unit)
	{
		if (_unit == null)
			return;
		s_Grid.Unregister(_unit);
	}

	private static void UpdateGridRegistration(VisionObserverState _state)
	{
		if (_state == null)
			return;
		UnitVision facade = _state.Facade;
		if (facade == null)
			return;
		UnitTeam team = facade.TeamComponent;
		if (team != null)
			s_Grid.Register(facade, team.Team, facade.RegistryInternal);
		s_Grid.UpdateCell(facade);
	}

	public static void QueryAllOpponents(
		UnitVisionRegistry _registry,
		UnitTeamId _viewerTeam,
		List<UnitVision> _results)
	{
		s_Grid.QueryAllOpponents(_registry, _viewerTeam, _results);
	}

	public static void QueryOpponentsWithin(
		UnitVisionRegistry _registry,
		UnitTeamId _viewerTeam,
		Vector3 _origin,
		float _radiusMeters,
		List<UnitVision> _results)
	{
		s_Grid.QueryOpponentsWithin(_registry, _viewerTeam, _origin, _radiusMeters, _results);
	}
	#endregion

	#region Facade API
	public static VisionObserverState GetState(UnitVision _vision)
	{
		if (_vision == null)
			return null;
		return s_States.TryGetValue(_vision, out VisionObserverState state) ? state : null;
	}

	public static VisionScanTier GetCurrentScanTier(UnitVision _vision)
	{
		VisionObserverState state = GetState(_vision);
		return state != null ? state.CurrentScanTierInternal : VisionScanTier.RangeFov;
	}

	public static VisionFrequencyBand GetCurrentFrequencyBand(UnitVision _vision)
	{
		VisionObserverState state = GetState(_vision);
		return state != null ? state.CurrentFrequencyBandInternal : VisionFrequencyBand.Normal;
	}

	public static string GetLastLosBlocker(UnitVision _vision)
	{
		VisionObserverState state = GetState(_vision);
		return state != null && state.VisibilityChecker != null
			? state.VisibilityChecker.LastLosBlocker
			: null;
	}

	public static VisibilityChecker.CheapExposureSample GetLastCheapExposure(UnitVision _vision)
	{
		VisionObserverState state = GetState(_vision);
		return state != null && state.VisibilityChecker != null
			? state.VisibilityChecker.LastCheapExposure
			: default;
	}

	public static List<(Vector3 from, Vector3 to, bool hitTarget)> GetDebugRays(UnitVision _vision)
	{
		VisionObserverState state = GetState(_vision);
		return state != null ? state.DebugRays : null;
	}

	public static void RequestImmediateScan(UnitVision _vision)
	{
		if (_vision == null)
			return;
		_vision.ResolveRegistryIfNeededInternal();
		VisionObserverState state = GetState(_vision);
		if (state == null && _vision.isActiveAndEnabled)
		{
			Register(_vision);
			state = GetState(_vision);
		}

		state?.RequestImmediateScan();
	}

	public static void DeferNextScan(UnitVision _vision)
	{
		GetState(_vision)?.DeferNextScan();
	}

	public static void ClearLinks(UnitVision _vision)
	{
		GetState(_vision)?.ClearLinks();
	}

	public static void NotifyProfileChanged(UnitVision _vision)
	{
		GetState(_vision)?.NotifyProfileChanged();
	}

	public static void SyncChecker(UnitVision _vision)
	{
		GetState(_vision)?.SyncChecker();
	}
	#endregion

	#region Unity Lifecycle
	private void OnDestroy()
	{
		if (s_Instance != this)
			return;
		s_Instance = null;
		s_States.Clear();
		s_Order.Clear();
		s_Grid.Clear();
		s_OccluderGrid.Clear();
		VisionDynamicOccluder.OnGridCleared();
		TacticalTransparency.ClearCache();
	}

	private void Update()
	{
		if (s_Instance != this)
			return;
		if (PerformanceIsolation.DisablePerception || PerformanceIsolation.DisableVision)
			return;

		PerfDiagCpu.Begin(PerfDiagBucket.VisionUpdate);
		PerfDiagAlloc.Begin(PerfDiagBucket.VisionUpdate);
		try
		{
			float deltaTime = Time.deltaTime;
			for (int i = s_Order.Count - 1; i >= 0; i--)
			{
				if (i >= s_Order.Count)
					continue;
				VisionObserverState state = s_Order[i];
				UnitVision facade = state != null ? state.Facade : null;
				if (state == null || facade == null)
				{
					RemoveStateAt(i);
					continue;
				}

				if (!facade.isActiveAndEnabled)
					continue;
				if (!UnitLifeStateMath.AllowsPerception(UnitLifeStateMath.Resolve(facade)))
					continue;
				if (facade.RegistryInternal == null || facade.TeamComponent == null)
					continue;

				s_Grid.UpdateCell(facade);
				state.Tick(deltaTime);
			}
		}
		finally
		{
			PerfDiagAlloc.End();
			PerfDiagCpu.End();
		}
	}

	private void LateUpdate()
	{
		if (s_Instance != this)
			return;
		if (PerformanceIsolation.DisablePerception || PerformanceIsolation.DisableVision)
			return;

		PerfDiagCpu.Begin(PerfDiagBucket.VisionOccluderTrack);
		try
		{
			VisionDynamicOccluder.TickBudgeted(VisionServiceBudgetSettings.MaxOccluderChecksPerFrame);
		}
		finally
		{
			PerfDiagCpu.End();
		}

		PerfDiagCpu.Begin(PerfDiagBucket.VisionLateDetail);
		PerfDiagAlloc.Begin(PerfDiagBucket.VisionLateDetail);
		try
		{
			if (Application.isPlaying && !PerformanceIsolation.SkipVisionScans)
			{
				for (int i = s_Order.Count - 1; i >= 0; i--)
				{
					if (i >= s_Order.Count)
						continue;
					VisionObserverState state = s_Order[i];
					UnitVision facade = state != null ? state.Facade : null;
					if (state == null || facade == null)
					{
						RemoveStateAt(i);
						continue;
					}

					if (!facade.isActiveAndEnabled)
						continue;
					if (!UnitLifeStateMath.AllowsPerception(UnitLifeStateMath.Resolve(facade)))
						continue;

					state.TickLate();
				}
			}

			if (Application.isPlaying)
			{
				for (int i = 0; i < s_Order.Count; i++)
				{
					VisionObserverState state = s_Order[i];
					UnitVision facade = state != null ? state.Facade : null;
					if (facade == null || !facade.isActiveAndEnabled)
						continue;
					if (!UnitLifeStateMath.AllowsPerception(UnitLifeStateMath.Resolve(facade)))
						continue;
					facade.DrawEyeLookDebugRayForServiceInternal();
				}
			}
		}
		finally
		{
			PerfDiagAlloc.End();
			PerfDiagCpu.End();
		}
	}
	#endregion

	#region Private Methods
	private static void RemoveStateAt(int _index)
	{
		if (_index < 0 || _index >= s_Order.Count)
			return;
		VisionObserverState state = s_Order[_index];
		if (state != null)
		{
			UnitVision facade = state.Facade;
			if (facade != null)
				s_States.Remove(facade);
		}

		s_Order.RemoveAt(_index);
	}

	private static void PruneDestroyed()
	{
		for (int i = s_Order.Count - 1; i >= 0; i--)
		{
			VisionObserverState state = s_Order[i];
			if (state == null)
			{
				s_Order.RemoveAt(i);
				continue;
			}

			UnitVision facade = state.Facade;
			if (facade == null)
			{
				s_Order.RemoveAt(i);
				continue;
			}

			if (!s_States.ContainsKey(facade))
				s_Order.RemoveAt(i);
		}
	}
	#endregion
}
