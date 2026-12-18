using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Отключает отрисовку (CanvasRenderer.cull) ячеек и заголовков списка вне видимой области ScrollRect.
/// Иерархия, раскладка и индексы не меняются; обновление только по скроллу/repaint/включению панели.
/// </summary>
[DisallowMultipleComponent]
public sealed class InventoryScrollViewportCuller : MonoBehaviour
{
	#region Constants
	private const float c_BufferRows = 2f;
	#endregion

	#region Private Fields
	private InventoryPanelView m_Panel;
	private ScrollRect m_Scroll;
	private RectTransform m_Viewport;
	private RectTransform m_Content;
	private bool m_Subscribed;
	private bool m_CullingEnabled;
	private int m_RefreshCount;
	private int m_VisibleChildCount;
	#endregion

	#region Public Properties
	public bool CullingEnabled => m_CullingEnabled;
	public int RefreshCount => m_RefreshCount;
	public int VisibleChildCount => m_VisibleChildCount;
	#endregion

	#region Public Methods
	public static InventoryScrollViewportCuller EnsureOn(InventoryPanelView _panel)
	{
		if (_panel == null)
			return null;

		InventoryScrollViewportCuller culler = _panel.GetComponent<InventoryScrollViewportCuller>();
		if (culler == null)
			culler = _panel.gameObject.AddComponent<InventoryScrollViewportCuller>();

		culler.Bind(_panel);
		return culler;
	}

	public void SetCullingEnabled(bool _enabled)
	{
		m_CullingEnabled = _enabled;
		ResolveReferences();
		ApplySubscriptionState();
		if (_enabled)
			RefreshNow();
		else
			ResetCulling();
	}

	public void RefreshNow()
	{
		if (!m_CullingEnabled || !isActiveAndEnabled || m_Content == null || m_Viewport == null)
			return;

		m_RefreshCount++;

		Rect viewportRect = m_Viewport.rect;
		Vector3 viewportMinWorld = m_Viewport.TransformPoint(
			new Vector3(viewportRect.xMin, viewportRect.yMin, 0f));
		Vector3 viewportMaxWorld = m_Viewport.TransformPoint(
			new Vector3(viewportRect.xMax, viewportRect.yMax, 0f));
		Vector3 viewportMinLocal = m_Content.InverseTransformPoint(viewportMinWorld);
		Vector3 viewportMaxLocal = m_Content.InverseTransformPoint(viewportMaxWorld);
		float windowMinY = Mathf.Min(viewportMinLocal.y, viewportMaxLocal.y);
		float windowMaxY = Mathf.Max(viewportMinLocal.y, viewportMaxLocal.y);
		float buffer = InventoryUiTheme.CellHeight * c_BufferRows;

		int visibleCount = 0;
		int childCount = m_Content.childCount;
		for (int i = 0; i < childCount; i++)
		{
			Transform child = m_Content.GetChild(i);
			if (child == null || !child.gameObject.activeSelf)
				continue;

			RectTransform childRect = child as RectTransform;
			if (childRect == null)
				continue;

			Rect rect = childRect.rect;
			Vector3 childMinWorld = childRect.TransformPoint(new Vector3(rect.xMin, rect.yMin, 0f));
			Vector3 childMaxWorld = childRect.TransformPoint(new Vector3(rect.xMax, rect.yMax, 0f));
			Vector3 childMinLocal = m_Content.InverseTransformPoint(childMinWorld);
			Vector3 childMaxLocal = m_Content.InverseTransformPoint(childMaxWorld);
			float itemMinY = Mathf.Min(childMinLocal.y, childMaxLocal.y);
			float itemMaxY = Mathf.Max(childMinLocal.y, childMaxLocal.y);
			bool isVisible = InventoryScrollCullMath.IntersectsVerticalWindow(
				itemMinY,
				itemMaxY,
				windowMinY,
				windowMaxY,
				buffer);
			if (isVisible)
				visibleCount++;

			bool culled = !isVisible;
			if (child.TryGetComponent(out InventorySlotView slot))
				slot.SetVisualsCulled(culled);
			else if (child.TryGetComponent(out InventoryPanelSectionHeader header))
				header.SetVisualsCulled(culled);
		}

		m_VisibleChildCount = visibleCount;
	}

	public void ResetCulling()
	{
		if (m_Content == null)
			return;

		for (int i = 0; i < m_Content.childCount; i++)
		{
			Transform child = m_Content.GetChild(i);
			if (child == null)
				continue;

			if (child.TryGetComponent(out InventorySlotView slot))
				slot.SetVisualsCulled(false);
			else if (child.TryGetComponent(out InventoryPanelSectionHeader header))
				header.SetVisualsCulled(false);
		}

		m_VisibleChildCount = 0;
	}
	#endregion

	#region Unity Lifecycle
	private void OnEnable()
	{
		ResolveReferences();
		ApplySubscriptionState();
		if (m_CullingEnabled)
			RefreshNow();
	}

	private void OnDisable()
	{
		Unsubscribe();
	}

	private void OnDestroy()
	{
		Unsubscribe();
	}
	#endregion

	#region Private Methods
	private void Bind(InventoryPanelView _panel)
	{
		m_Panel = _panel;
		ResolveReferences();
		ApplySubscriptionState();
		if (m_CullingEnabled)
			RefreshNow();
	}

	private void ApplySubscriptionState()
	{
		if (m_CullingEnabled && isActiveAndEnabled && m_Scroll != null)
			Subscribe();
		else
			Unsubscribe();
	}

	private void ResolveReferences()
	{
		m_Scroll = null;
		if (m_Panel != null)
		{
			if (!m_Panel.TryGetComponent(out m_Scroll))
				m_Scroll = m_Panel.GetComponentInParent<ScrollRect>();
			if (m_Scroll == null)
				m_Scroll = m_Panel.GetComponentInChildren<ScrollRect>(true);
			m_Content = m_Panel.SlotsContainerTransform as RectTransform;
		}

		if (m_Scroll == null)
		{
			m_Viewport = null;
			return;
		}

		m_Viewport = m_Scroll.viewport != null
			? m_Scroll.viewport
			: m_Scroll.transform as RectTransform;
		if (m_Content == null)
			m_Content = m_Scroll.content;
	}

	private void Subscribe()
	{
		if (m_Subscribed || m_Scroll == null || !isActiveAndEnabled)
			return;

		m_Scroll.onValueChanged.AddListener(HandleScrollChanged);
		m_Subscribed = true;
	}

	private void Unsubscribe()
	{
		if (!m_Subscribed)
			return;

		if (m_Scroll != null)
			m_Scroll.onValueChanged.RemoveListener(HandleScrollChanged);
		m_Subscribed = false;
	}

	private void HandleScrollChanged(Vector2 _normalizedPosition)
	{
		RefreshNow();
	}
	#endregion
}

/// <summary>
/// Общий переключатель CanvasRenderer.cull для визуальных элементов ячейки/заголовка.
/// </summary>
public static class InventoryVisualCullUtility
{
	public static void SetCulled(CanvasRenderer[] _renderers, ref bool _state, bool _culled)
	{
		if (_state == _culled)
			return;

		_state = _culled;
		if (_renderers == null)
			return;

		for (int i = 0; i < _renderers.Length; i++)
		{
			if (_renderers[i] != null)
				_renderers[i].cull = _culled;
		}
	}
}
