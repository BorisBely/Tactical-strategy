using UnityEngine;

/// <summary>
/// Канонические пороги визуального LOD: мелкий декор юнита, модули оружия и combat VFX.
/// Крупное тело / ствол режет Unity Mesh LOD, не этот ассет.
/// </summary>
[CreateAssetMenu(fileName = "VisualLodPolicy", menuName = "Polygone/Visual Lod/Policy")]
public sealed class VisualLodPolicy : ScriptableObject
{
	#region Constants
	public const string AssetPath = "Assets/GameData/VisualLod/VisualLodPolicy.asset";

	public const float DefaultGlassesHideMeters = 18f;
	public const float DefaultRadioHideMeters = 22f;
	public const float DefaultAttachedGrenadeHideMeters = 22f;
	public const float DefaultBeardHideMeters = 22f;
	public const float DefaultBodyAttachmentHideMeters = 22f;
	public const float DefaultHandPropHideMeters = 22f;
	public const float DefaultWalkieHideMeters = 28f;
	public const float DefaultGrenadePouchHideMeters = 28f;
	public const float DefaultMag12HideMeters = 28f;
	public const float DefaultSidePouchHideMeters = 32f;
	public const float DefaultChestPouchHideMeters = 32f;
	public const float DefaultWeaponModuleHideMeters = 32f;
	public const float DefaultMagPouchHideMeters = 35f;
	public const float DefaultHolsterHideMeters = 45f;
	public const float DefaultShadowCasterHideMeters = 50f;
	public const float DefaultMuzzleFlashMaxMeters = 50f;
	public const float DefaultImpactFxMaxMeters = 30f;
	public const float DefaultBulletFlightMaxMeters = 40f;
	public const float DefaultDecalMaxMeters = 20f;
	public const float DefaultHybridPhysicalShellMaxMeters = 12f;
	public const float DefaultEffectNearQualityMeters = 15f;
	public const float DefaultEffectMidQualityMeters = 35f;
	public const float DefaultCheckIntervalSeconds = 0.2f;
	public const float DefaultShowHysteresis = VisualLodMath.DefaultShowHysteresis;
	#endregion

	#region Serialized Fields
	[Header("Tiny — unreadable past close inspect")]
	[SerializeField, Min(1f)] private float m_GlassesHideMeters = DefaultGlassesHideMeters;

	[Header("Small props")]
	[SerializeField, Min(1f)] private float m_RadioHideMeters = DefaultRadioHideMeters;
	[SerializeField, Min(1f)] private float m_AttachedGrenadeHideMeters = DefaultAttachedGrenadeHideMeters;
	[SerializeField, Min(1f)] private float m_BeardHideMeters = DefaultBeardHideMeters;

	[Header("Medium-small gear")]
	[SerializeField, Min(1f)] private float m_WalkieHideMeters = DefaultWalkieHideMeters;
	[SerializeField, Min(1f)] private float m_GrenadePouchHideMeters = DefaultGrenadePouchHideMeters;
	[SerializeField, Min(1f)] private float m_Mag12HideMeters = DefaultMag12HideMeters;

	[Header("Silhouette pouches")]
	[SerializeField, Min(1f)] private float m_SidePouchHideMeters = DefaultSidePouchHideMeters;
	[SerializeField, Min(1f)] private float m_ChestPouchHideMeters = DefaultChestPouchHideMeters;
	[SerializeField, Min(1f)] private float m_MagPouchHideMeters = DefaultMagPouchHideMeters;

	[Header("Prefab body attachments / hand props")]
	[SerializeField, Min(1f)] private float m_BodyAttachmentHideMeters = DefaultBodyAttachmentHideMeters;
	[SerializeField, Min(1f)] private float m_HandPropHideMeters = DefaultHandPropHideMeters;
	[SerializeField, Min(1f)] private float m_WeaponModuleHideMeters = DefaultWeaponModuleHideMeters;

	[Header("Already-lodded large extras")]
	[SerializeField, Min(1f)] private float m_HolsterHideMeters = DefaultHolsterHideMeters;
	[Tooltip("Far units stop casting the expensive main-light shadow pass.")]
	[SerializeField, Min(1f)] private float m_ShadowCasterHideMeters = DefaultShadowCasterHideMeters;

	[Header("Combat VFX (canonical; WeaponVfxProfile is fallback)")]
	[SerializeField, Min(0f)] private float m_MuzzleFlashMaxMeters = DefaultMuzzleFlashMaxMeters;
	[SerializeField, Min(0f)] private float m_ImpactFxMaxMeters = DefaultImpactFxMaxMeters;
	[SerializeField, Min(0f)] private float m_BulletFlightMaxMeters = DefaultBulletFlightMaxMeters;
	[SerializeField, Min(0f)] private float m_DecalMaxMeters = DefaultDecalMaxMeters;
	[SerializeField, Min(0f)] private float m_HybridPhysicalShellMaxMeters = DefaultHybridPhysicalShellMaxMeters;
	[SerializeField, Min(0f)] private float m_EffectNearQualityMeters = DefaultEffectNearQualityMeters;
	[SerializeField, Min(0f)] private float m_EffectMidQualityMeters = DefaultEffectMidQualityMeters;

	[Header("Scheduler")]
	[SerializeField, Min(0.05f)] private float m_CheckIntervalSeconds = DefaultCheckIntervalSeconds;
	[SerializeField, Min(1f)] private float m_ShowHysteresis = DefaultShowHysteresis;
	#endregion

	#region Public Properties
	public float GlassesHideMeters => m_GlassesHideMeters;
	public float RadioHideMeters => m_RadioHideMeters;
	public float AttachedGrenadeHideMeters => m_AttachedGrenadeHideMeters;
	public float BeardHideMeters => m_BeardHideMeters;
	public float BodyAttachmentHideMeters => m_BodyAttachmentHideMeters;
	public float HandPropHideMeters => m_HandPropHideMeters;
	public float WeaponModuleHideMeters => m_WeaponModuleHideMeters;
	public float WalkieHideMeters => m_WalkieHideMeters;
	public float GrenadePouchHideMeters => m_GrenadePouchHideMeters;
	public float Mag12HideMeters => m_Mag12HideMeters;
	public float SidePouchHideMeters => m_SidePouchHideMeters;
	public float ChestPouchHideMeters => m_ChestPouchHideMeters;
	public float MagPouchHideMeters => m_MagPouchHideMeters;
	public float HolsterHideMeters => m_HolsterHideMeters;
	public float ShadowCasterHideMeters => m_ShadowCasterHideMeters;
	public float MuzzleFlashMaxMeters => m_MuzzleFlashMaxMeters;
	public float ImpactFxMaxMeters => m_ImpactFxMaxMeters;
	public float BulletFlightMaxMeters => m_BulletFlightMaxMeters;
	public float DecalMaxMeters => m_DecalMaxMeters;
	public float HybridPhysicalShellMaxMeters => m_HybridPhysicalShellMaxMeters;
	public float EffectNearQualityMeters => m_EffectNearQualityMeters;
	public float EffectMidQualityMeters => m_EffectMidQualityMeters;
	public float CheckIntervalSeconds => m_CheckIntervalSeconds;
	public float ShowHysteresis => m_ShowHysteresis;
	#endregion
}
