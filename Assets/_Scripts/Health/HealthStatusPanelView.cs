using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class HealthStatusPanelView : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private Transform m_SlotsContainer;
	[SerializeField] private HealthStatusSlotView m_SlotPrefab;
	[SerializeField] private bool m_DestroySpawnedSlotsOnClearAll = true;
	[SerializeField, Range(5f, 80f)] private float m_ScrollSensitivity = 25f;
	#endregion

	#region Private Fields
	private readonly List<HealthStatusSlotView> m_Slots = new List<HealthStatusSlotView>();
	private readonly List<HealthStatusSlotView> m_SpawnedSlots = new List<HealthStatusSlotView>();
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		ApplyScrollSensitivity();
		NormalizeSlotsLayout();
		RefreshSlotsFromHierarchy();
	}
	#endregion

	#region Private Layout Normalization
	private void NormalizeSlotsLayout()
	{
		if (!(m_SlotsContainer is RectTransform content))
			return;

		content.anchorMin = new Vector2(0f, 1f);
		content.anchorMax = new Vector2(1f, 1f);
		content.pivot = new Vector2(0.5f, 1f);
		content.anchoredPosition = Vector2.zero;
		content.sizeDelta = new Vector2(0f, 0f);

		VerticalLayoutGroup layout = content.GetComponent<VerticalLayoutGroup>();
		if (layout != null)
		{
			layout.childControlWidth = false;
			layout.childControlHeight = false;
			layout.childForceExpandWidth = true;
			layout.childForceExpandHeight = false;
			layout.spacing = Mathf.Max(4f, layout.spacing);
		}

		ContentSizeFitter fitter = content.GetComponent<ContentSizeFitter>();
		if (fitter != null)
		{
			fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
			fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
		}
	}

	private static void NormalizeSlotRect(HealthStatusSlotView _slot)
	{
		if (_slot == null || !(_slot.transform is RectTransform rect))
			return;

		rect.anchorMin = new Vector2(0.5f, 1f);
		rect.anchorMax = new Vector2(0.5f, 1f);
		rect.pivot = new Vector2(0.5f, 1f);
		rect.sizeDelta = new Vector2(225f, 64f);
	}
	#endregion

	#region Public Methods
	public void SetRuntimeSlotPrefab(HealthStatusSlotView _slotPrefab)
	{
		if (_slotPrefab == null)
			return;

		m_SlotPrefab = _slotPrefab;
	}

	public void RefreshSlotsFromHierarchy()
	{
		m_Slots.Clear();
		Transform root = m_SlotsContainer != null ? m_SlotsContainer : transform;
		m_Slots.AddRange(root.GetComponentsInChildren<HealthStatusSlotView>(true));
		for (int i = 0; i < m_Slots.Count; i++)
			NormalizeSlotRect(m_Slots[i]);
		m_SpawnedSlots.RemoveAll(_slot => _slot == null);
		for (int i = m_SpawnedSlots.Count - 1; i >= 0; i--)
		{
			if (!m_Slots.Contains(m_SpawnedSlots[i]))
				m_SpawnedSlots.RemoveAt(i);
		}
	}

	public bool TryAdd(HealthStatusEntryData _data)
	{
		if (_data.IsEmpty)
			return false;

		if (m_SlotPrefab != null && m_SlotsContainer != null)
		{
			HealthStatusSlotView created = SpawnNewSlotFromPrefab();
			created.SetEntry(_data);
			return true;
		}

		EnsureSlotsCached();
		for (int i = 0; i < m_Slots.Count; i++)
		{
			if (m_Slots[i] != null && !m_Slots[i].HasEntry)
			{
				m_Slots[i].SetEntry(_data);
				return true;
			}
		}

		return false;
	}

	public void ClearAllSlots()
	{
		for (int i = 0; i < m_Slots.Count; i++)
		{
			if (m_Slots[i] != null)
				m_Slots[i].Clear();
		}

		if (m_DestroySpawnedSlotsOnClearAll && m_SpawnedSlots.Count > 0)
		{
			var toKill = new List<GameObject>(m_SpawnedSlots.Count);
			for (int i = 0; i < m_SpawnedSlots.Count; i++)
			{
				if (m_SpawnedSlots[i] != null)
					toKill.Add(m_SpawnedSlots[i].gameObject);
			}

			m_SpawnedSlots.Clear();
			EditorSelectionGuard.DestroyRuntimeSpawnedSlotsBatch(toKill, transform);
			RefreshSlotsFromHierarchy();
		}
	}

	public void RebuildContentLayout()
	{
		if (m_SlotsContainer is RectTransform rt)
			LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
	}

	public void ApplyHealProgressForUnit(UnitHealth _health)
	{
		EnsureSlotsCached();
		for (int i = 0; i < m_Slots.Count; i++)
		{
			if (m_Slots[i] != null)
				HealthStatusHealProgressBridge.ApplyToSlot(m_Slots[i], _health);
		}
	}
	#endregion

	#region Private Methods
	private void EnsureSlotsCached()
	{
		if (m_Slots.Count == 0)
			RefreshSlotsFromHierarchy();
	}

	private HealthStatusSlotView SpawnNewSlotFromPrefab()
	{
		HealthStatusSlotView created = Instantiate(m_SlotPrefab, m_SlotsContainer);
		created.gameObject.name = $"{m_SlotPrefab.name}_{m_SpawnedSlots.Count}";
		NormalizeSlotRect(created);
		created.Clear();
		created.MarkRuntimeSpawned();
		HealthStatusSlotUiUtility.EnsureDescriptionHover(created);
		m_SpawnedSlots.Add(created);
		m_Slots.Add(created);
		return created;
	}

	private void ApplyScrollSensitivity()
	{
		if (!TryGetComponent(out ScrollRect scrollRect))
			return;

		scrollRect.scrollSensitivity = m_ScrollSensitivity;
	}
	#endregion
}
