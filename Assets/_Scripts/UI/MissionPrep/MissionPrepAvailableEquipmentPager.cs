using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Компактная навигация по страницам списка доступного снаряжения.
/// Ограничивает количество одновременно живых ячеек, чтобы открытие U-окна
/// не активировало сотни Graphic/TMP-объектов.
/// </summary>
[DisallowMultipleComponent]
public sealed class MissionPrepAvailableEquipmentPager : MonoBehaviour
{
	private const string c_PagerObjectName = "AvailableEquipmentPager";
	private const float c_ViewportBottomReserve = 24f;

	private MissionPrepLoadoutCoordinator m_Coordinator;
	private Button m_PreviousButton;
	private Button m_NextButton;
	private TMP_Text m_PageLabel;

	public static MissionPrepAvailableEquipmentPager EnsureOn(MissionPrepLoadoutCoordinator _coordinator)
	{
		if (_coordinator == null || _coordinator.AvailableEquipmentPanel == null)
			return null;

		Transform panelTransform = _coordinator.AvailableEquipmentPanel.transform;
		Transform host = panelTransform.parent != null ? panelTransform.parent : panelTransform;

		MissionPrepAvailableEquipmentPager pager = host.GetComponentInChildren<MissionPrepAvailableEquipmentPager>(true);
		if (pager == null)
		{
			Transform existing = host.Find(c_PagerObjectName);
			GameObject pagerGo = existing != null
				? existing.gameObject
				: new GameObject(c_PagerObjectName, typeof(RectTransform));
			if (existing == null)
				pagerGo.transform.SetParent(host, false);

			pager = pagerGo.GetComponent<MissionPrepAvailableEquipmentPager>();
			if (pager == null)
				pager = pagerGo.AddComponent<MissionPrepAvailableEquipmentPager>();
		}

		pager.Bind(_coordinator);
		return pager;
	}

	private void Bind(MissionPrepLoadoutCoordinator _coordinator)
	{
		if (m_Coordinator == _coordinator && m_PageLabel != null)
		{
			Refresh();
			return;
		}

		if (m_Coordinator != null)
			m_Coordinator.AvailableEquipmentPageStateChanged -= Refresh;

		m_Coordinator = _coordinator;
		EnsureUi();

		if (m_Coordinator != null)
			m_Coordinator.AvailableEquipmentPageStateChanged += Refresh;

		Refresh();
	}

	private void OnDestroy()
	{
		if (m_Coordinator != null)
			m_Coordinator.AvailableEquipmentPageStateChanged -= Refresh;
	}

	private void EnsureUi()
	{
		if (m_PageLabel != null)
			return;

		RectTransform rootRect = transform as RectTransform;
		rootRect.anchorMin = new Vector2(1f, 0f);
		rootRect.anchorMax = new Vector2(1f, 0f);
		rootRect.pivot = new Vector2(1f, 0f);
		rootRect.anchoredPosition = new Vector2(-4f, 4f);
		rootRect.sizeDelta = new Vector2(200f, 28f);

		Image background = GetComponent<Image>();
		if (background == null)
			background = gameObject.AddComponent<Image>();
		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(background);
		background.color = new Color(0.07f, 0.07f, 0.07f, 0.86f);
		background.raycastTarget = false;

		HorizontalLayoutGroup layout = GetComponent<HorizontalLayoutGroup>();
		if (layout == null)
			layout = gameObject.AddComponent<HorizontalLayoutGroup>();
		layout.spacing = 2f;
		layout.padding = new RectOffset(2, 2, 2, 2);
		layout.childAlignment = TextAnchor.MiddleRight;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = false;
		layout.childForceExpandHeight = false;

		m_PreviousButton = CreateButton("PrevPage", "<", () => m_Coordinator?.ChangeAvailableEquipmentPage(-1));
		m_NextButton = CreateButton("NextPage", ">", () => m_Coordinator?.ChangeAvailableEquipmentPage(1));

		GameObject labelGo = new GameObject("PageLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
		labelGo.transform.SetParent(transform, false);
		LayoutElement labelLayout = labelGo.AddComponent<LayoutElement>();
		labelLayout.preferredWidth = 56f;
		labelLayout.preferredHeight = 22f;

		m_PageLabel = labelGo.GetComponent<TextMeshProUGUI>();
		m_PageLabel.fontSize = 11f;
		m_PageLabel.alignment = TextAlignmentOptions.Midline;
		m_PageLabel.color = InventoryUiTheme.PrimaryText;
		m_PageLabel.text = "1 / 1";
		m_PageLabel.raycastTarget = false;

		transform.SetAsLastSibling();
		ReserveViewportBottom();
	}

	private Button CreateButton(string _name, string _label, UnityEngine.Events.UnityAction _onClick)
	{
		GameObject go = new GameObject(_name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
		go.transform.SetParent(transform, false);

		LayoutElement layout = go.AddComponent<LayoutElement>();
		layout.preferredWidth = 28f;
		layout.preferredHeight = 22f;

		Image image = go.GetComponent<Image>();
		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(image);
		image.color = InventoryUiTheme.CellBackground;

		GameObject labelGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
		labelGo.transform.SetParent(go.transform, false);
		RectTransform labelRect = labelGo.transform as RectTransform;
		labelRect.anchorMin = Vector2.zero;
		labelRect.anchorMax = Vector2.one;
		labelRect.offsetMin = Vector2.zero;
		labelRect.offsetMax = Vector2.zero;

		TextMeshProUGUI text = labelGo.GetComponent<TextMeshProUGUI>();
		text.fontSize = 12f;
		text.alignment = TextAlignmentOptions.Midline;
		text.color = InventoryUiTheme.PrimaryText;
		text.raycastTarget = false;
		text.text = _label;

		Button button = go.GetComponent<Button>();
		button.targetGraphic = image;
		ColorBlock colors = button.colors;
		colors.highlightedColor = InventoryUiTheme.CellHover;
		colors.pressedColor = InventoryUiTheme.UnitCellSelected;
		button.colors = colors;
		button.onClick.AddListener(_onClick);
		return button;
	}

	private void ReserveViewportBottom()
	{
		if (m_Coordinator == null || m_Coordinator.AvailableEquipmentPanel == null)
			return;

		ScrollRect scroll = m_Coordinator.AvailableEquipmentPanel.GetComponent<ScrollRect>();
		if (scroll == null)
			scroll = m_Coordinator.AvailableEquipmentPanel.GetComponentInChildren<ScrollRect>(true);
		if (scroll == null || scroll.viewport == null)
			return;

		Vector2 offsetMin = scroll.viewport.offsetMin;
		if (offsetMin.y < c_ViewportBottomReserve)
		{
			offsetMin.y = c_ViewportBottomReserve;
			scroll.viewport.offsetMin = offsetMin;
		}
	}

	private void Refresh()
	{
		if (m_Coordinator == null || m_PageLabel == null)
			return;

		int pageCount = Mathf.Max(1, m_Coordinator.AvailableEquipmentPageCount);
		int pageIndex = Mathf.Clamp(m_Coordinator.AvailableEquipmentPageIndex, 0, pageCount - 1);
		bool visible = pageCount > 1;

		if (gameObject.activeSelf != visible)
			gameObject.SetActive(visible);

		m_PageLabel.text = (pageIndex + 1) + " / " + pageCount;

		if (m_PreviousButton != null)
			m_PreviousButton.interactable = pageIndex > 0;
		if (m_NextButton != null)
			m_NextButton.interactable = pageIndex < pageCount - 1;
	}
}
