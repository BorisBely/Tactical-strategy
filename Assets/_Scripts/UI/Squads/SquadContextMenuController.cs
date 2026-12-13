using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class SquadContextMenuItem
{
	public string Label;
	public bool Enabled = true;
	public string Reason;
	public Action Action;
}

[DisallowMultipleComponent]
public sealed class SquadContextMenuController : MonoBehaviour
{
	private const int c_MenuSortingOrder = 32600;
	private const float c_ItemHeight = 24f;
	private const float c_MenuWidth = 220f;

	private static SquadContextMenuController s_Instance;

	private Canvas m_Canvas;
	private RectTransform m_Root;
	private bool m_Visible;

	public static bool IsVisible => s_Instance != null && s_Instance.m_Visible;

	public static bool IsScreenPointOverMenu(Vector2 _screenPoint)
	{
		return s_Instance != null && s_Instance.m_Visible && s_Instance.IsScreenPointOverMenuInternal(_screenPoint);
	}

	public static void Show(Vector2 _screenPosition, IReadOnlyList<SquadContextMenuItem> _items)
	{
		if (_items == null || _items.Count == 0)
			return;

		SquadContextMenuController instance = EnsureInstance();
		if (instance == null)
			return;

		instance.ShowInternal(_screenPosition, _items);
	}

	public static void Hide()
	{
		s_Instance?.HideInternal();
	}

	public static bool TryClickItem(string _labelPrefix)
	{
		if (s_Instance == null || !s_Instance.m_Visible || s_Instance.m_Root == null)
			return false;

		Button[] buttons = s_Instance.m_Root.GetComponentsInChildren<Button>(true);
		for (int i = 0; i < buttons.Length; i++)
		{
			Button button = buttons[i];
			if (button == null || !button.interactable)
				continue;

			TMP_Text text = button.GetComponentInChildren<TMP_Text>(true);
			if (text == null || string.IsNullOrEmpty(text.text))
				continue;

			if (!text.text.StartsWith(_labelPrefix, StringComparison.Ordinal))
				continue;

			button.onClick.Invoke();
			return true;
		}

		return false;
	}

	private static SquadContextMenuController EnsureInstance()
	{
		if (s_Instance != null)
			return s_Instance;

		GameObject gameObject = new GameObject(nameof(SquadContextMenuController));
		s_Instance = gameObject.AddComponent<SquadContextMenuController>();
		return s_Instance;
	}

	private void Awake()
	{
		if (s_Instance != null && s_Instance != this)
		{
			Destroy(gameObject);
			return;
		}

		s_Instance = this;
		BuildCanvas();
		HideInternal();
	}

	private void OnDestroy()
	{
		if (s_Instance == this)
			s_Instance = null;
	}

	private void Update()
	{
		if (!m_Visible)
			return;

		Mouse mouse = Mouse.current;
		if (mouse == null)
			return;

		if (mouse.leftButton.wasPressedThisFrame
		    && !IsScreenPointOverMenuInternal(mouse.position.ReadValue()))
		{
			HideInternal();
		}
	}

	private void BuildCanvas()
	{
		GameObject canvasObject = new GameObject("SquadContextMenuCanvas", typeof(RectTransform));
		canvasObject.transform.SetParent(transform, false);
		m_Canvas = canvasObject.AddComponent<Canvas>();
		m_Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		m_Canvas.sortingOrder = c_MenuSortingOrder;
		canvasObject.AddComponent<GraphicRaycaster>();

		GameObject rootObject = new GameObject("MenuRoot", typeof(RectTransform));
		rootObject.transform.SetParent(canvasObject.transform, false);
		m_Root = rootObject.transform as RectTransform;
		m_Root.anchorMin = new Vector2(0f, 1f);
		m_Root.anchorMax = new Vector2(0f, 1f);
		m_Root.pivot = new Vector2(0f, 1f);
		m_Root.sizeDelta = new Vector2(c_MenuWidth, 0f);

		Image background = rootObject.AddComponent<Image>();
		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(background);
		background.color = new Color(0.08f, 0.08f, 0.08f, 0.97f);

		VerticalLayoutGroup layout = rootObject.AddComponent<VerticalLayoutGroup>();
		layout.spacing = 1f;
		layout.padding = new RectOffset(3, 3, 3, 3);
		layout.childControlWidth = true;
		layout.childControlHeight = false;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;

		ContentSizeFitter fitter = rootObject.AddComponent<ContentSizeFitter>();
		fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
		fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
	}

	private void ShowInternal(Vector2 _screenPosition, IReadOnlyList<SquadContextMenuItem> _items)
	{
		ClearItems();

		for (int i = 0; i < _items.Count; i++)
		{
			SquadContextMenuItem item = _items[i];
			if (item == null)
				continue;

			string label = item.Label ?? string.Empty;
			if (!item.Enabled && !string.IsNullOrEmpty(item.Reason))
				label += " — " + item.Reason;

			GameObject buttonObject = new GameObject("Item", typeof(RectTransform));
			buttonObject.transform.SetParent(m_Root, false);

			Image image = buttonObject.AddComponent<Image>();
			InventorySlotUiUtility.EnsureImageCanRenderSolidColor(image);
			image.color = item.Enabled
				? InventoryUiTheme.CellBackground
				: new Color(0.12f, 0.12f, 0.12f, 0.9f);

			Button button = buttonObject.AddComponent<Button>();
			button.targetGraphic = image;
			button.interactable = item.Enabled;
			SquadContextMenuItem captured = item;
			button.onClick.AddListener(() =>
			{
				HideInternal();
				captured.Action?.Invoke();
			});

			LayoutElement layout = buttonObject.AddComponent<LayoutElement>();
			layout.preferredHeight = c_ItemHeight;
			layout.minHeight = c_ItemHeight;

			GameObject textObject = new GameObject("Text", typeof(RectTransform));
			textObject.transform.SetParent(buttonObject.transform, false);
			TextMeshProUGUI text = textObject.AddComponent<TextMeshProUGUI>();
			text.text = label;
			text.fontSize = 10f;
			text.alignment = TextAlignmentOptions.MidlineLeft;
			text.color = item.Enabled ? InventoryUiTheme.PrimaryText : InventoryUiTheme.SectionHeaderText;
			text.raycastTarget = false;
			text.enableWordWrapping = false;
			text.overflowMode = TextOverflowModes.Ellipsis;

			RectTransform textRect = textObject.transform as RectTransform;
			textRect.anchorMin = Vector2.zero;
			textRect.anchorMax = Vector2.one;
			textRect.offsetMin = new Vector2(7f, 0f);
			textRect.offsetMax = new Vector2(-7f, 0f);
		}

		m_Root.gameObject.SetActive(true);
		m_Root.position = _screenPosition;
		m_Visible = true;
		Canvas.ForceUpdateCanvases();
		ClampToScreen();
		EscapeInputRouter.Push(this, HandleEscapeBack);
	}

	private void ClampToScreen()
	{
		if (m_Root == null)
			return;

		Vector3[] corners = new Vector3[4];
		m_Root.GetWorldCorners(corners);

		float minX = corners[0].x;
		float maxX = corners[2].x;
		float minY = corners[0].y;
		float maxY = corners[2].y;
		float dx = 0f;
		float dy = 0f;

		if (maxX > Screen.width - 4f)
			dx = Screen.width - 4f - maxX;
		if (minX + dx < 4f)
			dx += 4f - (minX + dx);
		if (minY < 4f)
			dy = 4f - minY;
		if (maxY + dy > Screen.height - 4f)
			dy += Screen.height - 4f - (maxY + dy);

		m_Root.position += new Vector3(dx, dy, 0f);
	}

	private void HideInternal()
	{
		m_Visible = false;
		EscapeInputRouter.Remove(this);
		if (m_Root != null)
			m_Root.gameObject.SetActive(false);
	}

	private bool HandleEscapeBack()
	{
		if (!m_Visible)
			return false;

		HideInternal();
		return true;
	}

	private void ClearItems()
	{
		if (m_Root == null)
			return;

		for (int i = m_Root.childCount - 1; i >= 0; i--)
		{
			GameObject child = m_Root.GetChild(i).gameObject;
			child.SetActive(false);
			Destroy(child);
		}
	}

	private bool IsScreenPointOverMenuInternal(Vector2 _screenPoint)
	{
		return m_Root != null
		       && m_Root.gameObject.activeInHierarchy
		       && RectTransformUtility.RectangleContainsScreenPoint(m_Root, _screenPoint, null);
	}
}

[DisallowMultipleComponent]
public sealed class SquadContextMenuTrigger : MonoBehaviour,
	UnityEngine.EventSystems.IPointerClickHandler
{
	private Action<Vector2> m_OnRightClick;

	public void Configure(Action<Vector2> _onRightClick)
	{
		m_OnRightClick = _onRightClick;
	}

	public void OnPointerClick(UnityEngine.EventSystems.PointerEventData _eventData)
	{
		if (_eventData == null || _eventData.button != UnityEngine.EventSystems.PointerEventData.InputButton.Right)
			return;

		m_OnRightClick?.Invoke(_eventData.position);
	}
}
