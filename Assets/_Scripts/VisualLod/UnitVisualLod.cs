using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Один чек дистанции на юнит. Прячет мелкий декор, аттачи тела, предметы в руках, модули оружия, holster, бороду.
/// Тело / шлем / ствол в руках / магазин в стволе / волосы / шапки / рюкзак не трогает.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(50)]
public sealed class UnitVisualLod : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private VisualLodPolicy m_Policy;
	[SerializeField] private UnitCharacterBodyDecorations m_BodyDecorations;
	[SerializeField] private UnitInventoryBodyDecorations m_InventoryDecorations;
	[SerializeField] private UnitCharacterHeadAppearance m_HeadAppearance;
	[SerializeField] private UnitBackWeaponHolsterVisuals m_Holster;
	[SerializeField] private UnitBodyMeshSelector m_BodyMeshSelector;
	[SerializeField] private UnitEquipment m_Equipment;
	[SerializeField] private UnitMagazineLoadingController m_MagazineLoading;
	[SerializeField] private UnitWeaponReloadController m_WeaponReload;
	[SerializeField] private UnitStabilizeOtherController m_StabilizeOther;
	[SerializeField] private UnitSelfStabilizationController m_SelfStabilization;
	[SerializeField] private UnitRocketLauncherOrderController m_RocketLauncherOrder;
	#endregion

	#region Private Fields
	private float m_NextCheckTime;
	private float m_LastDistanceMeters = -1f;
	private bool m_IsApplying;
	private UnitPerformanceLOD m_PerfLod;
	private SkinnedMeshRenderer[] m_SkinnedRenderers;
	private ShadowCastingMode[] m_BaseShadowModes;
	private bool m_ShadowCacheReady;
	private bool m_ShadowsHidden;
	#endregion

	#region Public Properties
	public VisualLodPolicy Policy => m_Policy;
	public float LastDistanceMeters => m_LastDistanceMeters;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		ResolveConsumers();
		if (m_Policy != null)
			VisualLod.RegisterPolicy(m_Policy);
		m_Holster?.SetDrivenByUnitVisualLod(true);
	}

	private void OnEnable()
	{
		ResolveConsumers();
		if (m_Policy != null)
			VisualLod.RegisterPolicy(m_Policy);
		m_Holster?.SetDrivenByUnitVisualLod(true);
		ApplyNow();
	}

	private void Start()
	{
		// Phase 5: spawn jitter so same-frame-spawned units don't resolve LOD synchronously.
		float interval = m_Policy != null
			? m_Policy.CheckIntervalSeconds
			: VisualLodPolicy.DefaultCheckIntervalSeconds;
		m_NextCheckTime = Time.unscaledTime + Random.Range(0f, Mathf.Max(0.05f, interval));
		ApplyNow();
	}

	private void OnDisable()
	{
		m_Holster?.SetDrivenByUnitVisualLod(false);
	}

	private void LateUpdate()
	{
		PerfDiagCpu.Begin(PerfDiagBucket.VisualLod);
		try
		{
			LateUpdateUnguarded();
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	private void LateUpdateUnguarded()
	{
		float interval = m_Policy != null
			? m_Policy.CheckIntervalSeconds
			: VisualLodPolicy.DefaultCheckIntervalSeconds;
		if (Time.unscaledTime < m_NextCheckTime)
			return;

		m_NextCheckTime = Time.unscaledTime + Mathf.Max(0.05f, interval);
		ApplyNow();
	}
	#endregion

	#region Public Methods
	public void ApplyNow()
	{
		if (m_IsApplying)
			return;

		m_IsApplying = true;
		try
		{
			ResolveConsumers();

			// Phase 5: prefer the shared LOD frame over a fourth own measurement.
			if (m_PerfLod != null)
			{
				ApplyDistance(m_PerfLod.DistanceMeters, false);
				return;
			}

			if (!VisualLod.TryGetViewerDistance(transform.position, out float distance))
			{
				ApplyDistance(0f, true);
				return;
			}

			ApplyDistance(distance, false);
		}
		finally
		{
			m_IsApplying = false;
		}
	}
	#endregion

	#region Private Methods
	private void ApplyDistance(float _distanceMeters, bool _forceVisible)
	{
		m_LastDistanceMeters = _distanceMeters;

		float hysteresis = m_Policy != null
			? m_Policy.ShowHysteresis
			: VisualLodPolicy.DefaultShowHysteresis;

		m_BodyDecorations?.ApplyVisualLod(_distanceMeters, m_Policy, _forceVisible, hysteresis);
		m_InventoryDecorations?.ApplyVisualLod(_distanceMeters, m_Policy, _forceVisible, hysteresis);
		m_HeadAppearance?.ApplyVisualLod(_distanceMeters, m_Policy, _forceVisible, hysteresis);
		m_BodyMeshSelector?.ApplyVisualLod(_distanceMeters, m_Policy, _forceVisible, hysteresis);
		m_MagazineLoading?.ApplyVisualLod(_distanceMeters, m_Policy, _forceVisible, hysteresis);
		m_WeaponReload?.ApplyVisualLod(_distanceMeters, m_Policy, _forceVisible, hysteresis);
		m_StabilizeOther?.ApplyVisualLod(_distanceMeters, m_Policy, _forceVisible, hysteresis);
		m_SelfStabilization?.ApplyVisualLod(_distanceMeters, m_Policy, _forceVisible, hysteresis);
		m_RocketLauncherOrder?.ApplyVisualLod(_distanceMeters, m_Policy, _forceVisible, hysteresis);

		if (m_Equipment != null && !m_Equipment.IsOperatingVehicleTurret)
			m_Equipment.EquippedWeapon?.ApplyVisualLod(_distanceMeters, m_Policy, _forceVisible, hysteresis);

		float holsterHide = m_Policy != null
			? m_Policy.HolsterHideMeters
			: VisualLodPolicy.DefaultHolsterHideMeters;
		m_Holster?.ApplyCameraDistanceLod(_distanceMeters, holsterHide, hysteresis, _forceVisible);
		ApplyShadowCasterLod(_distanceMeters, _forceVisible, hysteresis);
	}

	private void ApplyShadowCasterLod(float _distanceMeters, bool _forceVisible, float _hysteresis)
	{
		if (!m_ShadowCacheReady)
			CacheShadowRenderers();
		if (m_SkinnedRenderers == null || m_SkinnedRenderers.Length == 0)
			return;

		float hide = m_Policy != null
			? m_Policy.ShadowCasterHideMeters
			: VisualLodPolicy.DefaultShadowCasterHideMeters;
		bool visible = _forceVisible || VisualLodMath.ShouldBeVisible(
			_distanceMeters,
			hide,
			!m_ShadowsHidden,
			_hysteresis);
		bool hideNow = !visible;
		if (hideNow == m_ShadowsHidden)
			return;

		m_ShadowsHidden = hideNow;
		for (int i = 0; i < m_SkinnedRenderers.Length; i++)
		{
			SkinnedMeshRenderer renderer = m_SkinnedRenderers[i];
			if (renderer == null)
				continue;
			renderer.shadowCastingMode = hideNow
				? ShadowCastingMode.Off
				: m_BaseShadowModes[i];
		}
	}

	private void CacheShadowRenderers()
	{
		m_SkinnedRenderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
		m_BaseShadowModes = new ShadowCastingMode[m_SkinnedRenderers.Length];
		for (int i = 0; i < m_SkinnedRenderers.Length; i++)
		{
			SkinnedMeshRenderer renderer = m_SkinnedRenderers[i];
			m_BaseShadowModes[i] = renderer != null
				? renderer.shadowCastingMode
				: ShadowCastingMode.Off;
		}

		m_ShadowCacheReady = true;
		m_ShadowsHidden = false;
	}

	private void ResolveConsumers()
	{
		if (m_BodyDecorations == null)
			TryGetComponent(out m_BodyDecorations);
		if (m_InventoryDecorations == null)
			TryGetComponent(out m_InventoryDecorations);
		if (m_HeadAppearance == null)
			TryGetComponent(out m_HeadAppearance);
		if (m_Holster == null)
			TryGetComponent(out m_Holster);
		if (m_BodyMeshSelector == null)
			TryGetComponent(out m_BodyMeshSelector);
		if (m_Equipment == null)
			TryGetComponent(out m_Equipment);
		if (m_Equipment == null)
			m_Equipment = GetComponentInChildren<UnitEquipment>(true);
		if (m_MagazineLoading == null)
			TryGetComponent(out m_MagazineLoading);
		if (m_WeaponReload == null)
			TryGetComponent(out m_WeaponReload);
		if (m_StabilizeOther == null)
			TryGetComponent(out m_StabilizeOther);
		if (m_SelfStabilization == null)
			TryGetComponent(out m_SelfStabilization);
		if (m_RocketLauncherOrder == null)
			TryGetComponent(out m_RocketLauncherOrder);
		if (m_PerfLod == null)
			TryGetComponent(out m_PerfLod);
	}
	#endregion
}
