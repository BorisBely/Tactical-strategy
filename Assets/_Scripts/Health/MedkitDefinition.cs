using System;
using UnityEngine;

/// <summary>
/// Данные аптечки: ёмкость ресурса и множитель стоимости лечения.
/// Стоимость конкретной травмы берётся из InjuryCatalog.
/// </summary>
[CreateAssetMenu(fileName = "MedkitDefinition", menuName = "Polygone/Health/Medkit Definition", order = 20)]
public sealed class MedkitDefinition : ScriptableObject
{
	#region Serialized Fields
	[Header("Capacity")]
	[Tooltip("Полный запас ресурса аптечки. IFAK в Tarkov ≈ 300 HP.")]
	[SerializeField, Min(1)] private int m_MaxResourcePoints = 300;

	[Header("Treatment Cost")]
	[Tooltip("Множитель стоимости каталога для этой аптечки. 1 — базовая стоимость.")]
	[SerializeField, Min(0.01f)] private float m_TreatmentCostMultiplier = 1f;

	[Header("Heal Audio")]
	[Tooltip("Звук перевязывания на каждый цикл использования аптечки (animation event).")]
	[SerializeField] private WeaponRandomAudioClipSet m_BandageUseCycleSounds = new WeaponRandomAudioClipSet();
	[SerializeField, Range(0f, 1f)] private float m_BandageUseCycleSoundVolume = 0.85f;
	[SerializeField, Min(1f)] private float m_BandageUseCycleSoundMaxDistance = 25f;
	#endregion

	#region Public Properties
	public int MaxResourcePoints => m_MaxResourcePoints;
	public float TreatmentCostMultiplier => Mathf.Max(0.01f, m_TreatmentCostMultiplier);
	#endregion

	#region Public Methods
	public int GetInjuryTreatCost(in InjuryUiEntry _injury)
	{
		int catalogCost = 0;
		if (_injury.Definition != null)
		{
			catalogCost = _injury.Definition.MedkitCost;
		}
		else if (_injury.TryResolveDefinition(out InjuryDefinition definition))
		{
			catalogCost = definition.MedkitCost;
		}

		if (catalogCost <= 0)
			catalogCost = GetFallbackCostBySortPriority(_injury.SortPriority);

		return Mathf.Max(1, Mathf.RoundToInt(catalogCost * TreatmentCostMultiplier));
	}

	public int GetFallbackCostBySortPriority(int _sortPriority)
	{
		if (_sortPriority <= 10)
			return 110;
		if (_sortPriority <= 20)
			return 80;
		if (_sortPriority <= 30)
			return 55;
		if (_sortPriority <= 40)
			return 35;
		return 25;
	}

	public bool TryPlayBandageUseCycleSound(Vector3 _position)
	{
		if (!m_BandageUseCycleSounds.TryPickClip(out AudioClip clip))
			return false;

		UnitNonFireAudioUtility.PlayAtPoint(
			clip,
			_position,
			m_BandageUseCycleSoundVolume,
			m_BandageUseCycleSoundMaxDistance);
		return true;
	}
	#endregion
}
