using UnityEngine;

/// <summary>ARCH.2.13.4–2.13.8: per-unit unified performance LOD hub.</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(2)]
public sealed class UnitPerformanceLOD : MonoBehaviour
{
	#region Private Fields
	private UnitPerformanceImportance m_Importance = UnitPerformanceImportance.Far;
	private UnitPerformanceLodDirtyKind m_Dirty;
	private bool m_ImmediateThreatOverride;
	private bool m_Selected;
	private bool m_CombatRelevantOverride;
	private bool m_Visible = true;
	private bool m_Moving;
	private bool m_ActiveWeapon;
	private float m_DistanceMeters;
	private float m_LastChangeTime;
	private float m_LastEvalTime;
	private UnitAIController m_Ai;
	private UnitHealth m_Health;
	private static Camera s_CachedCamera;
	#endregion

	#region Public Properties
	/// <summary>Phase 5: shared LOD frame — distance/visibility measured here (5 Hz)
	/// and reused by Presentation/HUD/VisualLod instead of three own measurements.</summary>
	public float DistanceMeters => m_DistanceMeters;
	public bool IsVisible => m_Visible;
	public UnitPerformanceImportance Importance => m_Importance;
	public UnitPerformanceImportance EffectiveImportance =>
		m_ImmediateThreatOverride ? UnitPerformanceImportance.Critical : m_Importance;
	public bool IsSelected => m_Selected;
	public bool IsRegistered { get; private set; }
	public UnitPerformanceLodDirtyKind PendingDirty => m_Dirty;
	#endregion

	#region Public Methods
	public static UnitPerformanceLOD Ensure(GameObject _root)
	{
		if (_root == null)
			return null;
		if (!_root.TryGetComponent(out UnitPerformanceLOD lod))
			lod = _root.AddComponent<UnitPerformanceLOD>();
		return lod;
	}

	public static void ResetForTests()
	{
		UnitPerformanceLodScheduler.ResetForTests();
		InvalidateCameraCache();
	}

	public static void InvalidateCameraCache() => s_CachedCamera = null;

	public void RegisterWithScheduler()
	{
		if (IsRegistered)
			return;
		UnitPerformanceLodScheduler.Register(this);
		IsRegistered = true;
	}

	public void UnregisterFromScheduler()
	{
		if (!IsRegistered)
			return;
		UnitPerformanceLodScheduler.Unregister(this);
		IsRegistered = false;
	}

	public void MarkDirty(UnitPerformanceLodDirtyKind _kind)
	{
		if (_kind == UnitPerformanceLodDirtyKind.None)
			return;
		m_Dirty |= _kind;
	}

	public void SetCombatRelevant(bool _relevant) => m_CombatRelevantOverride = _relevant;

	public void NotifySelectionChanged(bool _selected)
	{
		if (m_Selected == _selected)
			return;
		m_Selected = _selected;
		MarkDirty(UnitPerformanceLodDirtyKind.Selection | UnitPerformanceLodDirtyKind.Visibility);
		EvaluateNow();
	}

	public void NotifyImmediateThreat(bool _active)
	{
		if (m_ImmediateThreatOverride == _active)
			return;
		m_ImmediateThreatOverride = _active;
		if (_active)
			UnitPerformanceLodPerfRollup.RecordOverride();
		MarkDirty(UnitPerformanceLodDirtyKind.Threat);
		EvaluateNow();
	}

	public void NotifyCombatChanged() => MarkDirty(UnitPerformanceLodDirtyKind.Combat);

	public void EvaluateNow() => EvaluateInternal(true);

	public void EvaluateIfDue(bool _forceDistancePass)
	{
		if (!_forceDistancePass && m_Dirty == UnitPerformanceLodDirtyKind.None)
		{
			float interval = UnitPerformanceLodScheduler.DistanceEvalIntervalSeconds;
			if (Time.time - m_LastEvalTime < interval)
				return;
		}

		EvaluateInternal(_forceDistancePass);
	}

	public UnitPerformanceLodInput BuildInput()
	{
		return new UnitPerformanceLodInput
		{
			Selected = m_Selected,
			CombatRelevant = ResolveCombatRelevant(),
			ImmediateThreat = m_ImmediateThreatOverride,
			Visible = m_Visible,
			Moving = m_Moving,
			ActiveWeapon = m_ActiveWeapon,
			DistanceToPlayerMeters = m_DistanceMeters
		};
	}
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		m_LastChangeTime = -UnitPerformanceLodPolicy.MinDwellSeconds;
		CacheComponents();
	}

	private void OnEnable()
	{
		CacheComponents();
		RegisterWithScheduler();
		EvaluateNow();
	}

	private void OnDisable() => UnregisterFromScheduler();
	#endregion

	#region Internal
	internal void EvaluateInternal(bool _force)
	{
		m_LastEvalTime = Time.time;
		UnitPerformanceLodDirtyKind consumed = m_Dirty;
		if (consumed != UnitPerformanceLodDirtyKind.None)
			UnitPerformanceLodPerfRollup.RecordCoalesced();
		m_Dirty = UnitPerformanceLodDirtyKind.None;

		GatherSignals();
		UnitPerformanceLodInput input = BuildInput();
		UnitPerformanceImportance target = UnitPerformanceLodPolicy.ResolveTarget(in input);
		target = UnitPerformanceLodPolicy.ApplyDistanceHysteresis(target, m_Importance, m_DistanceMeters);

		UnitPerformanceLodPerfRollup.RecordEvaluation();
		if (target == m_Importance)
			return;

		float dwell = Time.time - m_LastChangeTime;
		if (!UnitPerformanceLodPolicy.CanTransition(m_Importance, target, dwell))
		{
			UnitPerformanceLodPerfRollup.RecordThrashSuppressed();
			return;
		}

		m_Importance = target;
		m_LastChangeTime = Time.time;
		UnitPerformanceLodPerfRollup.RecordChange(target);
	}

	private void GatherSignals()
	{
		if (m_Health != null && m_Health.IsDead)
		{
			m_DistanceMeters = 999f;
			m_Visible = false;
			return;
		}

		Camera cam = ResolveCamera();
		m_DistanceMeters = cam != null
			? Vector3.Distance(cam.transform.position, transform.position)
			: 0f;
		m_Visible = IsVisibleToCamera(cam, transform.position);
		m_Moving = TryGetComponent(out UnitNavLocomotionDriver nav) && nav.IsMovingForPresentation;
		m_ActiveWeapon = TryGetComponent(out UnitEquipment eq) && eq.EquippedDefinition != null;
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

	private void CacheComponents()
	{
		if (m_Ai == null)
			m_Ai = GetComponent<UnitAIController>();
		if (m_Health == null)
			m_Health = GetComponent<UnitHealth>();
	}

	private static Camera ResolveCamera()
	{
		if (s_CachedCamera != null && s_CachedCamera.isActiveAndEnabled)
			return s_CachedCamera;

		Camera main = Camera.main;
		if (main != null && main.isActiveAndEnabled)
		{
			s_CachedCamera = main;
			return main;
		}

		Camera[] cameras = Camera.allCameras;
		for (int i = 0; i < cameras.Length; i++)
		{
			Camera cam = cameras[i];
			if (cam != null && cam.isActiveAndEnabled)
			{
				s_CachedCamera = cam;
				return cam;
			}
		}

		s_CachedCamera = null;
		return null;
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
