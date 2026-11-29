using UnityEngine;

/// <summary>ARCH.2.12.2–2.12.8: per-unit HUD hub — dirty coalescing, local LOD, apply gates.</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(3)]
public sealed class UnitHudPresentationHub : MonoBehaviour
{
	#region Private Fields
	private readonly UnitHudPresentationDirty m_Dirty = new UnitHudPresentationDirty();
	private UnitWorldCombatHud m_CombatHud;
	private UnitHealth m_Health;
	private UnitAIController m_Ai;
	private HudLodBand m_LodBand = HudLodBand.Off;
	private HudLodBand m_OverrideLodBand = HudLodBand.Full;
	private bool m_HasLodOverride;
	private bool m_IsSelected;
	private bool m_CombatRelevantOverride;
	private bool m_ForceRefresh;
	private bool m_AllowContentRefresh;
	private bool m_AllowMarkerRefresh;
	private HudDirtyKind m_ConsumedDirty;
	private float m_LastContentRefreshTime = -999f;
	private float m_LastMarkerTime = -999f;
	private float m_LastLodResolveTime;
	private static Camera s_CachedCamera;
	#endregion

	#region Public Properties
	public UnitHudPresentationDirty Dirty => m_Dirty;
	public HudLodBand LodBand => m_LodBand;
	public bool IsSelected => m_IsSelected;
	public HudDirtyKind ConsumedDirty => m_ConsumedDirty;
	public bool IsRegistered { get; private set; }
	#endregion

	#region Public Methods
	public static UnitHudPresentationHub Ensure(GameObject _root)
	{
		if (_root == null)
			return null;
		if (!_root.TryGetComponent(out UnitHudPresentationHub hub))
			hub = _root.AddComponent<UnitHudPresentationHub>();
		return hub;
	}

	public static void ResetForTests()
	{
		UnitHudScheduler.ResetForTests();
		s_CachedCamera = null;
	}

	public void RegisterWithScheduler()
	{
		if (IsRegistered)
			return;
		UnitHudScheduler.Register(this);
		IsRegistered = true;
	}

	public void UnregisterFromScheduler()
	{
		if (!IsRegistered)
			return;
		UnitHudScheduler.Unregister(this);
		IsRegistered = false;
	}

	public void Mark(HudDirtyKind _kind)
	{
		m_Dirty.Mark(_kind);
		HudPerfRollup.RecordDirtyEvent();
	}

	public void MarkAll() => Mark((HudDirtyKind)~0);

	public void SetForceRefresh(bool _force) => m_ForceRefresh = _force;

	public void SetCombatRelevant(bool _relevant) => m_CombatRelevantOverride = _relevant;

	public void SetLodOverride(HudLodBand _band, bool _enabled)
	{
		m_HasLodOverride = _enabled;
		m_OverrideLodBand = _band;
	}

	public void SetSelected(bool _selected)
	{
		if (m_IsSelected == _selected)
			return;
		m_IsSelected = _selected;
		Mark(HudDirtyKind.Selection | HudDirtyKind.Visibility);
	}

	public void PrepareFrame()
	{
		ResolveLodIfNeeded();
		m_ConsumedDirty = m_Dirty.ConsumeAll();
		if (m_ConsumedDirty != HudDirtyKind.None)
			HudPerfRollup.RecordCoalesced();

		bool alive = IsAlive();
		float now = Time.time;
		float contentInterval = HudLodPolicy.ContentRefreshIntervalSeconds(m_LodBand);
		float markerInterval = HudLodPolicy.WorldMarkerIntervalSeconds(m_LodBand);

		var refreshInput = new HudApplyPolicy.RefreshInput
		{
			Alive = alive,
			Force = m_ForceRefresh,
			Lod = m_LodBand,
			Dirty = m_ConsumedDirty,
			SecondsSinceLastRefresh = now - m_LastContentRefreshTime,
			RefreshIntervalSeconds = contentInterval
		};
		m_AllowContentRefresh = HudApplyPolicy.ShouldRefreshContent(in refreshInput);

		bool transformDirty = m_ConsumedDirty.HasFlag(HudDirtyKind.Transform) ||
		                      m_ConsumedDirty.HasFlag(HudDirtyKind.Visibility);
		var markerInput = new HudApplyPolicy.MarkerInput
		{
			Alive = alive,
			Lod = m_LodBand,
			SecondsSinceLastMarker = now - m_LastMarkerTime,
			MarkerIntervalSeconds = markerInterval,
			TransformDirty = transformDirty
		};
		m_AllowMarkerRefresh = HudApplyPolicy.ShouldUpdateWorldMarker(in markerInput);
	}

	public void TryApply()
	{
		if (m_CombatHud == null)
			CacheComponents();
		if (m_CombatHud == null)
			return;

		if (!HudLodPolicy.AllowsHud(m_LodBand) || !IsAlive())
		{
			m_CombatHud.SetHudSuppressed(true);
			return;
		}

		if (!m_AllowContentRefresh && !m_AllowMarkerRefresh)
			return;

		HudPerfRollup.RecordRefresh();
		float now = Time.time;
		bool wroteUi = m_CombatHud.ApplyScheduled(m_AllowContentRefresh, m_AllowMarkerRefresh);
		if (m_AllowContentRefresh)
			m_LastContentRefreshTime = now;

		if (m_AllowMarkerRefresh)
			m_LastMarkerTime = now;

		m_ForceRefresh = false;
	}

	public void PrepareAndApplyForTests()
	{
		PrepareFrame();
		TryApply();
	}
	#endregion

	#region Unity Lifecycle
	private void Awake() => CacheComponents();

	private void OnEnable()
	{
		CacheComponents();
		SubscribeHealth();
		RegisterWithScheduler();
	}

	private void OnDisable()
	{
		UnsubscribeHealth();
		UnregisterFromScheduler();
		if (m_CombatHud != null)
			m_CombatHud.SetHudSuppressed(true);
	}
	#endregion

	#region Private Methods
	private void CacheComponents()
	{
		if (m_CombatHud == null)
			m_CombatHud = GetComponent<UnitWorldCombatHud>();
		if (m_Health == null)
			m_Health = GetComponent<UnitHealth>();
		if (m_Ai == null)
			m_Ai = GetComponent<UnitAIController>();
	}

	private void SubscribeHealth()
	{
		if (m_Health == null)
			return;
		m_Health.Changed -= OnHealthChanged;
		m_Health.Changed += OnHealthChanged;
		m_Health.VitalsChanged -= OnHealthChanged;
		m_Health.VitalsChanged += OnHealthChanged;
	}

	private void UnsubscribeHealth()
	{
		if (m_Health == null)
			return;
		m_Health.Changed -= OnHealthChanged;
		m_Health.VitalsChanged -= OnHealthChanged;
	}

	private void OnHealthChanged() => Mark(HudDirtyKind.Health | HudDirtyKind.Status);

	private bool IsAlive() => m_Health == null || !m_Health.IsDead;

	private void ResolveLodIfNeeded()
	{
		float now = Time.time;
		if (now - m_LastLodResolveTime < 0.1f && !m_HasLodOverride && !m_IsSelected)
			return;
		m_LastLodResolveTime = now;

		if (m_HasLodOverride)
		{
			m_LodBand = m_OverrideLodBand;
			return;
		}

		UnitPerformanceLOD perfLod = UnitPerformanceLOD.Ensure(gameObject);
		if (perfLod != null)
		{
			// Phase 5: reuse the shared LOD frame (measured at 5 Hz) instead of
			// a second Camera.main + Distance + WorldToViewport per resolve.
			bool combatRelevant = ResolveCombatRelevant();
			perfLod.SetCombatRelevant(m_CombatRelevantOverride || combatRelevant);
			m_LodBand = PerformanceLodHudAdapter.ResolveBand(perfLod, m_IsSelected, perfLod.IsVisible);
			return;
		}

		Camera cam = ResolveCamera();
		float distance = cam != null
			? Vector3.Distance(cam.transform.position, transform.position)
			: 999f;
		bool visible = IsVisibleToCamera(cam, transform.position);
		bool combatRelevantFallback = ResolveCombatRelevant();

		m_LodBand = HudLodPolicy.Resolve(m_IsSelected, combatRelevantFallback, distance, visible);
	}

	private bool ResolveCombatRelevant()
	{
		if (m_CombatRelevantOverride)
			return true;
		if (m_Ai == null || !m_Ai.enabled)
			return false;
		return m_Ai.CurrentState == UnitAIState.Attack ||
		       m_Ai.CurrentState == UnitAIState.Defense ||
		       m_Ai.CurrentState == UnitAIState.Search;
	}

	private static Camera ResolveCamera()
	{
		if (s_CachedCamera == null)
			s_CachedCamera = Camera.main;
		return s_CachedCamera;
	}

	private static bool IsVisibleToCamera(Camera _camera, Vector3 _worldPosition)
	{
		if (_camera == null)
			return true;
		Vector3 viewport = _camera.WorldToViewportPoint(_worldPosition);
		if (viewport.z <= 0f)
			return false;
		return viewport.x >= -0.12f && viewport.x <= 1.12f &&
		       viewport.y >= -0.12f && viewport.y <= 1.12f;
	}
	#endregion
}
