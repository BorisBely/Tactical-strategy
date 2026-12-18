using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

public sealed partial class PauseMenuController
{
	#region Private Fields
	private Canvas m_Canvas;
	private GameObject m_RootPanel;
	private RectTransform m_ContentPanel;
	private TextMeshProUGUI m_TitleText;

	private GameObject m_MainBody;
	private TextMeshProUGUI m_HelpTitleText;
	private TextMeshProUGUI m_HelpLeftText;
	private TextMeshProUGUI m_HelpRightText;
	private TextMeshProUGUI m_StatusText;
	private Button m_ContinueButton;
	private Button m_SaveButton;
	private Button m_LoadButton;
	private Button m_NewGameButton;
	private Button m_SettingsButton;
	private Button m_ExitButton;
	private TextMeshProUGUI m_ContinueLabel;
	private TextMeshProUGUI m_SaveLabel;
	private TextMeshProUGUI m_LoadLabel;
	private TextMeshProUGUI m_NewGameLabel;
	private TextMeshProUGUI m_SettingsLabel;
	private TextMeshProUGUI m_ExitLabel;

	private GameObject m_SlotsBody;
	private TextMeshProUGUI m_SlotsSubtitleText;
	private TextMeshProUGUI m_SlotsEmptyText;
	private TextMeshProUGUI m_SlotsStatusText;
	private ScrollRect m_SlotScrollRect;
	private RectTransform m_SlotRowsRoot;
	private Button m_BackButton;
	private TextMeshProUGUI m_BackLabel;

	private GameObject m_SettingsBody;
	private TextMeshProUGUI m_SettingsText;
	private Button m_SettingsBackButton;
	private TextMeshProUGUI m_SettingsBackLabel;

	private GameObject m_ConfirmLayer;
	private TextMeshProUGUI m_ConfirmTitleText;
	private TextMeshProUGUI m_ConfirmBodyText;
	private Button m_ConfirmAcceptButton;
	private Button m_ConfirmCancelButton;
	private TextMeshProUGUI m_ConfirmAcceptLabel;
	private TextMeshProUGUI m_ConfirmCancelLabel;
	private string m_ConfirmTitleKey;
	private string m_ConfirmTitleFallback;
	private string m_ConfirmAcceptKey;
	private string m_ConfirmAcceptFallback;
	private string m_ConfirmBody;

	private readonly List<GameObject> m_SlotRowObjects = new List<GameObject>();
	private readonly List<Button> m_SlotRowButtons = new List<Button>();
	private readonly List<Button> m_SlotDeleteButtons = new List<Button>();
	private string m_StatusOverride;
	private bool m_StatusOverrideIsError;
	private string m_SlotsStatusOverride;
	private bool m_SlotsStatusError;
	#endregion

	#region UI Construction
	private void BuildUiIfNeeded()
	{
		if (m_RootPanel != null)
			return;

		m_Canvas = gameObject.GetComponent<Canvas>();
		if (m_Canvas == null)
			m_Canvas = gameObject.AddComponent<Canvas>();
		m_Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		m_Canvas.sortingOrder = 1000;

		CanvasScaler scaler = gameObject.GetComponent<CanvasScaler>();
		if (scaler == null)
			scaler = gameObject.AddComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1920f, 1080f);
		scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
		scaler.matchWidthOrHeight = 0.5f;

		if (gameObject.GetComponent<GraphicRaycaster>() == null)
			gameObject.AddComponent<GraphicRaycaster>();

		m_RootPanel = CreatePanel("PausePanel", transform);
		Stretch(m_RootPanel.transform as RectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
		Image background = m_RootPanel.GetComponent<Image>();
		background.color = new Color(0f, 0f, 0f, 0.72f);
		background.raycastTarget = true;

		m_ContentPanel = CreateRectTransform("Content", m_RootPanel.transform);
		m_ContentPanel.anchorMin = new Vector2(0.5f, 0.5f);
		m_ContentPanel.anchorMax = new Vector2(0.5f, 0.5f);
		m_ContentPanel.pivot = new Vector2(0.5f, 0.5f);
		m_ContentPanel.sizeDelta = new Vector2(1320f, 760f);
		Image contentBackground = m_ContentPanel.gameObject.AddComponent<Image>();
		contentBackground.color = new Color(0.055f, 0.065f, 0.075f, 0.95f);
		contentBackground.raycastTarget = true;

		m_TitleText = CreateText("Title", m_ContentPanel, 42f, FontStyles.Bold, TextAlignmentOptions.Left, Color.white);
		RectTransform titleRect = m_TitleText.rectTransform;
		Stretch(titleRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(26f, -84f), new Vector2(-26f, -14f));

		BuildMainBody();
		BuildSlotsBody();
		BuildSettingsBody();
		BuildConfirmLayer();

		RefreshTexts();
		m_RootPanel.SetActive(false);
	}

	private void BuildMainBody()
	{
		m_MainBody = CreateRectObject("MainBody", m_ContentPanel);
		Stretch(m_MainBody.transform as RectTransform, Vector2.zero, Vector2.one, new Vector2(26f, 26f), new Vector2(-26f, -96f));

		RectTransform menuColumn = CreateRectTransform("MenuColumn", m_MainBody.transform);
		Stretch(menuColumn, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(390f, 0f));
		VerticalLayoutGroup menuLayout = menuColumn.gameObject.AddComponent<VerticalLayoutGroup>();
		menuLayout.childAlignment = TextAnchor.UpperLeft;
		menuLayout.childControlWidth = true;
		menuLayout.childControlHeight = true;
		menuLayout.childForceExpandWidth = true;
		menuLayout.childForceExpandHeight = false;
		menuLayout.spacing = 10f;

		m_ContinueButton = CreateMenuButton(menuColumn, "ContinueButton", "pause.menu.continue", "Продолжить", HandleContinueClicked, out m_ContinueLabel);
		m_SaveButton = CreateMenuButton(menuColumn, "SaveButton", "pause.menu.save", "Сохранить", HandleSaveClicked, out m_SaveLabel);
		m_LoadButton = CreateMenuButton(menuColumn, "LoadButton", "pause.menu.load", "Загрузить", HandleLoadClicked, out m_LoadLabel);
		m_NewGameButton = CreateMenuButton(menuColumn, "NewGameButton", "pause.menu.new_game", "Новая игра", HandleNewGameClicked, out m_NewGameLabel);
		m_SettingsButton = CreateMenuButton(menuColumn, "SettingsButton", "pause.menu.settings", "Настройки", HandleSettingsClicked, out m_SettingsLabel);
		m_ExitButton = CreateMenuButton(menuColumn, "ExitButton", "pause.menu.exit", "Выйти из игры", HandleExitClicked, out m_ExitLabel);

		m_StatusText = CreateText("StatusText", menuColumn, 18f, FontStyles.Normal, TextAlignmentOptions.TopLeft,
			new Color(0.85f, 0.88f, 0.9f, 1f));
		m_StatusText.textWrappingMode = TextWrappingModes.Normal;
		LayoutElement statusLayout = m_StatusText.gameObject.AddComponent<LayoutElement>();
		statusLayout.preferredHeight = 118f;

		RectTransform helpColumn = CreateRectTransform("HelpColumn", m_MainBody.transform);
		Stretch(helpColumn, Vector2.zero, Vector2.one, new Vector2(418f, 0f), Vector2.zero);
		VerticalLayoutGroup helpLayout = helpColumn.gameObject.AddComponent<VerticalLayoutGroup>();
		helpLayout.childControlWidth = true;
		helpLayout.childControlHeight = true;
		helpLayout.childForceExpandWidth = true;
		helpLayout.childForceExpandHeight = false;
		helpLayout.spacing = 8f;

		m_HelpTitleText = CreateText("HelpTitle", helpColumn, 26f, FontStyles.Bold, TextAlignmentOptions.Left,
			new Color(0.75f, 0.86f, 0.93f, 1f));
		LayoutElement helpTitleLayout = m_HelpTitleText.gameObject.AddComponent<LayoutElement>();
		helpTitleLayout.preferredHeight = 38f;

		RectTransform columnsRoot = CreateRectTransform("HelpColumns", helpColumn);
		LayoutElement columnsLayoutElement = columnsRoot.gameObject.AddComponent<LayoutElement>();
		columnsLayoutElement.preferredHeight = 552f;
		HorizontalLayoutGroup columnsLayout = columnsRoot.gameObject.AddComponent<HorizontalLayoutGroup>();
		columnsLayout.childAlignment = TextAnchor.UpperLeft;
		columnsLayout.childControlWidth = true;
		columnsLayout.childControlHeight = true;
		columnsLayout.childForceExpandWidth = true;
		columnsLayout.childForceExpandHeight = true;
		columnsLayout.spacing = 22f;

		m_HelpLeftText = CreateText("HelpLeftColumn", columnsRoot, 17f, FontStyles.Normal, TextAlignmentOptions.TopLeft,
			new Color(0.9f, 0.92f, 0.94f, 1f));
		m_HelpLeftText.textWrappingMode = TextWrappingModes.Normal;
		m_HelpRightText = CreateText("HelpRightColumn", columnsRoot, 17f, FontStyles.Normal, TextAlignmentOptions.TopLeft,
			new Color(0.9f, 0.92f, 0.94f, 1f));
		m_HelpRightText.textWrappingMode = TextWrappingModes.Normal;
	}

	private void BuildSlotsBody()
	{
		m_SlotsBody = CreateRectObject("SlotsBody", m_ContentPanel);
		Stretch(m_SlotsBody.transform as RectTransform, Vector2.zero, Vector2.one, new Vector2(26f, 26f), new Vector2(-26f, -96f));

		m_SlotsSubtitleText = CreateText("SlotsSubtitle", m_SlotsBody.transform, 20f, FontStyles.Normal, TextAlignmentOptions.TopLeft,
			new Color(0.82f, 0.86f, 0.9f, 1f));
		Stretch(m_SlotsSubtitleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -44f), Vector2.zero);
		m_SlotsSubtitleText.textWrappingMode = TextWrappingModes.Normal;

		GameObject scrollObject = CreateRectObject("SlotScroll", m_SlotsBody.transform);
		RectTransform scrollRectTransform = scrollObject.transform as RectTransform;
		Stretch(scrollRectTransform, Vector2.zero, Vector2.one, new Vector2(0f, 104f), new Vector2(0f, -52f));
		Image scrollBackground = scrollObject.AddComponent<Image>();
		scrollBackground.color = new Color(0.1f, 0.12f, 0.14f, 0.55f);
		scrollBackground.raycastTarget = true;
		m_SlotScrollRect = scrollObject.AddComponent<ScrollRect>();
		m_SlotScrollRect.horizontal = false;
		m_SlotScrollRect.vertical = true;
		m_SlotScrollRect.movementType = ScrollRect.MovementType.Clamped;
		m_SlotScrollRect.scrollSensitivity = 40f;

		RectTransform viewport = CreateRectTransform("Viewport", scrollObject.transform);
		Stretch(viewport, Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
		viewport.gameObject.AddComponent<RectMask2D>();

		m_SlotRowsRoot = CreateRectTransform("SlotRows", viewport);
		m_SlotRowsRoot.anchorMin = new Vector2(0f, 1f);
		m_SlotRowsRoot.anchorMax = new Vector2(1f, 1f);
		m_SlotRowsRoot.pivot = new Vector2(0.5f, 1f);
		m_SlotRowsRoot.anchoredPosition = Vector2.zero;
		m_SlotRowsRoot.sizeDelta = Vector2.zero;
		VerticalLayoutGroup rowsLayout = m_SlotRowsRoot.gameObject.AddComponent<VerticalLayoutGroup>();
		rowsLayout.childControlWidth = true;
		rowsLayout.childControlHeight = true;
		rowsLayout.childForceExpandWidth = true;
		rowsLayout.childForceExpandHeight = false;
		rowsLayout.spacing = 8f;
		rowsLayout.padding = new RectOffset(8, 8, 8, 8);
		ContentSizeFitter rowsFitter = m_SlotRowsRoot.gameObject.AddComponent<ContentSizeFitter>();
		rowsFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		m_SlotScrollRect.viewport = viewport;
		m_SlotScrollRect.content = m_SlotRowsRoot;

		m_SlotsEmptyText = CreateText("SlotsEmptyText", m_SlotsBody.transform, 22f, FontStyles.Normal, TextAlignmentOptions.Center,
			new Color(0.7f, 0.74f, 0.78f, 1f));
		Stretch(m_SlotsEmptyText.rectTransform, Vector2.zero, Vector2.one, new Vector2(0f, 104f), new Vector2(0f, -52f));
		m_SlotsEmptyText.text = LocalizationManager.Get("pause.load.empty", "Сохранений нет");
		m_SlotsEmptyText.gameObject.SetActive(false);

		m_SlotsStatusText = CreateText("SlotsStatusText", m_SlotsBody.transform, 18f, FontStyles.Normal, TextAlignmentOptions.BottomLeft,
			new Color(0.9f, 0.9f, 0.9f, 1f));
		Stretch(m_SlotsStatusText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 62f), new Vector2(0f, 96f));
		m_SlotsStatusText.textWrappingMode = TextWrappingModes.Normal;

		m_BackButton = CreateButton("SlotsBackButton", m_SlotsBody.transform, () => HandleBackClicked(), out m_BackLabel);
		SetBottomLeft(m_BackButton.GetComponent<RectTransform>(), 0f, 0f, 220f, 48f);
	}

	private void BuildSettingsBody()
	{
		m_SettingsBody = CreateRectObject("SettingsBody", m_ContentPanel);
		Stretch(m_SettingsBody.transform as RectTransform, Vector2.zero, Vector2.one, new Vector2(26f, 26f), new Vector2(-26f, -96f));

		m_SettingsText = CreateText("SettingsStubText", m_SettingsBody.transform, 26f, FontStyles.Normal, TextAlignmentOptions.Center,
			new Color(0.88f, 0.9f, 0.92f, 1f));
		Stretch(m_SettingsText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 60f), new Vector2(0f, -10f));
		m_SettingsText.textWrappingMode = TextWrappingModes.Normal;

		m_SettingsBackButton = CreateButton("SettingsBackButton", m_SettingsBody.transform, () => HandleBackClicked(), out m_SettingsBackLabel);
		SetBottomLeft(m_SettingsBackButton.GetComponent<RectTransform>(), 0f, 0f, 220f, 48f);
	}

	private void BuildConfirmLayer()
	{
		GameObject confirmLayer = CreatePanel("ConfirmLayer", m_RootPanel.transform);
		Stretch(confirmLayer.transform as RectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
		Image dimmer = confirmLayer.GetComponent<Image>();
		dimmer.color = new Color(0f, 0f, 0f, 0.55f);
		dimmer.raycastTarget = true;
		m_ConfirmLayer = confirmLayer;

		RectTransform panel = CreateRectTransform("ConfirmPanel", confirmLayer.transform);
		panel.anchorMin = new Vector2(0.5f, 0.5f);
		panel.anchorMax = new Vector2(0.5f, 0.5f);
		panel.pivot = new Vector2(0.5f, 0.5f);
		panel.sizeDelta = new Vector2(700f, 340f);
		Image panelImage = panel.gameObject.AddComponent<Image>();
		panelImage.color = new Color(0.08f, 0.095f, 0.11f, 0.99f);
		panelImage.raycastTarget = true;

		m_ConfirmTitleText = CreateText("ConfirmTitle", panel, 28f, FontStyles.Bold, TextAlignmentOptions.Left, Color.white);
		Stretch(m_ConfirmTitleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -64f), new Vector2(-24f, -18f));

		m_ConfirmBodyText = CreateText("ConfirmBody", panel, 20f, FontStyles.Normal, TextAlignmentOptions.TopLeft,
			new Color(0.9f, 0.92f, 0.94f, 1f));
		Stretch(m_ConfirmBodyText.rectTransform, Vector2.zero, Vector2.one, new Vector2(24f, 86f), new Vector2(-24f, -72f));
		m_ConfirmBodyText.textWrappingMode = TextWrappingModes.Normal;

		RectTransform buttonsRow = CreateRectTransform("ConfirmButtons", panel);
		Stretch(buttonsRow, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(24f, 24f), new Vector2(-24f, 78f));
		HorizontalLayoutGroup buttonsLayout = buttonsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
		buttonsLayout.childAlignment = TextAnchor.MiddleCenter;
		buttonsLayout.childControlWidth = true;
		buttonsLayout.childControlHeight = true;
		buttonsLayout.childForceExpandWidth = true;
		buttonsLayout.childForceExpandHeight = true;
		buttonsLayout.spacing = 16f;

		m_ConfirmAcceptButton = CreateButton("ConfirmAcceptButton", buttonsRow, HandleConfirmAccept, out m_ConfirmAcceptLabel);
		Image acceptImage = m_ConfirmAcceptButton.GetComponent<Image>();
		acceptImage.color = new Color(0.34f, 0.13f, 0.12f, 0.98f);
		m_ConfirmCancelButton = CreateButton("ConfirmCancelButton", buttonsRow, HandleConfirmCancel, out m_ConfirmCancelLabel);
		Image cancelImage = m_ConfirmCancelButton.GetComponent<Image>();
		cancelImage.color = new Color(0.17f, 0.21f, 0.24f, 0.98f);

		confirmLayer.SetActive(false);
	}

	private Button CreateMenuButton(
		Transform _parent,
		string _name,
		string _labelKey,
		string _fallback,
		Action _onClick,
		out TextMeshProUGUI _label)
	{
		Button button = CreateButton(_name, _parent, _onClick, out _label);
		LayoutElement layout = button.gameObject.AddComponent<LayoutElement>();
		layout.preferredHeight = 52f;
		layout.minHeight = 52f;
		_label.text = LocalizationManager.Get(_labelKey, _fallback);
		return button;
	}

	private static Button CreateButton(string _name, Transform _parent, Action _onClick, out TextMeshProUGUI _label)
	{
		GameObject go = CreateRectObject(_name, _parent);
		Image image = go.AddComponent<Image>();
		image.color = new Color(0.16f, 0.2f, 0.24f, 0.96f);
		image.raycastTarget = true;

		Button button = go.AddComponent<Button>();
		button.targetGraphic = image;
		ColorBlock colors = button.colors;
		colors.normalColor = Color.white;
		colors.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
		colors.pressedColor = new Color(0.78f, 0.82f, 0.86f, 1f);
		colors.selectedColor = new Color(1.1f, 1.1f, 1.1f, 1f);
		colors.disabledColor = new Color(0.52f, 0.52f, 0.52f, 0.7f);
		colors.colorMultiplier = 1f;
		colors.fadeDuration = 0.08f;
		button.colors = colors;

		_label = CreateText("Label", go.transform, 20f, FontStyles.Normal, TextAlignmentOptions.Center,
			new Color(0.94f, 0.96f, 0.98f, 1f));
		Stretch(_label.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, 0f));

		button.onClick.AddListener(() => _onClick?.Invoke());
		return button;
	}

	private void AddSlotRow(
		string _title,
		string _detail,
		Action _onSelect,
		bool _showDelete,
		Action _onDelete,
		bool _deleteInteractable)
	{
		GameObject row = CreateRectObject("SlotRow", m_SlotRowsRoot);
		LayoutElement rowLayout = row.AddComponent<LayoutElement>();
		rowLayout.preferredHeight = 68f;
		rowLayout.minHeight = 68f;
		HorizontalLayoutGroup rowGroup = row.AddComponent<HorizontalLayoutGroup>();
		rowGroup.childAlignment = TextAnchor.MiddleLeft;
		rowGroup.childControlWidth = true;
		rowGroup.childControlHeight = true;
		rowGroup.childForceExpandWidth = true;
		rowGroup.childForceExpandHeight = true;
		rowGroup.spacing = 10f;

		Button selectButton = CreateButton("SlotSelectButton", row.transform, _onSelect, out TextMeshProUGUI unusedSelectLabel);
		unusedSelectLabel.gameObject.SetActive(false);
		selectButton.GetComponent<Image>().color = new Color(0.13f, 0.17f, 0.2f, 0.96f);
		LayoutElement selectLayout = selectButton.gameObject.AddComponent<LayoutElement>();
		selectLayout.flexibleWidth = 1f;
		selectLayout.preferredHeight = 64f;

		VerticalLayoutGroup selectTextLayout = selectButton.gameObject.AddComponent<VerticalLayoutGroup>();
		selectTextLayout.childAlignment = TextAnchor.MiddleLeft;
		selectTextLayout.childControlWidth = true;
		selectTextLayout.childControlHeight = true;
		selectTextLayout.childForceExpandWidth = true;
		selectTextLayout.childForceExpandHeight = false;
		selectTextLayout.spacing = 2f;
		selectTextLayout.padding = new RectOffset(16, 12, 5, 5);

		TextMeshProUGUI nameText = CreateText("SlotName", selectButton.transform, 20f, FontStyles.Bold, TextAlignmentOptions.Left,
			new Color(0.94f, 0.96f, 0.98f, 1f));
		nameText.text = _title;
		LayoutElement nameLayout = nameText.gameObject.AddComponent<LayoutElement>();
		nameLayout.preferredHeight = 25f;
		nameLayout.flexibleWidth = 1f;

		TextMeshProUGUI detailText = CreateText("SlotDetail", selectButton.transform, 15f, FontStyles.Normal, TextAlignmentOptions.Left,
			new Color(0.72f, 0.78f, 0.84f, 1f));
		detailText.text = _detail;
		detailText.textWrappingMode = TextWrappingModes.NoWrap;
		detailText.overflowMode = TextOverflowModes.Ellipsis;
		LayoutElement detailLayout = detailText.gameObject.AddComponent<LayoutElement>();
		detailLayout.preferredHeight = 20f;
		detailLayout.flexibleWidth = 1f;

		Button deleteButton = null;
		if (_showDelete)
		{
			deleteButton = CreateButton("SlotDeleteButton", row.transform, _onDelete, out TextMeshProUGUI deleteLabel);
			deleteButton.GetComponent<Image>().color = new Color(0.34f, 0.13f, 0.12f, 0.96f);
			LayoutElement deleteLayout = deleteButton.gameObject.AddComponent<LayoutElement>();
			deleteLayout.preferredWidth = 126f;
			deleteLayout.minWidth = 126f;
			deleteLayout.preferredHeight = 64f;
			deleteLabel.fontSize = 17f;
			deleteLabel.text = LocalizationManager.Get("pause.slot.delete", "Удалить");
			deleteButton.interactable = _deleteInteractable;
		}

		m_SlotRowObjects.Add(row);
		m_SlotRowButtons.Add(selectButton);
		m_SlotDeleteButtons.Add(deleteButton);
	}

	private static GameObject CreatePanel(string _name, Transform _parent)
	{
		GameObject root = CreateRectObject(_name, _parent);
		root.AddComponent<Image>();
		return root;
	}

	private static RectTransform CreateRectTransform(string _name, Transform _parent)
	{
		return (RectTransform)CreateRectObject(_name, _parent).transform;
	}

	private static GameObject CreateRectObject(string _name, Transform _parent)
	{
		GameObject go = new GameObject(_name, typeof(RectTransform));
		go.transform.SetParent(_parent, false);
		return go;
	}

	private static TextMeshProUGUI CreateText(
		string _name,
		Transform _parent,
		float _fontSize,
		FontStyles _fontStyle,
		TextAlignmentOptions _alignment,
		Color _color)
	{
		GameObject go = CreateRectObject(_name, _parent);
		TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
		if (TMP_Settings.defaultFontAsset != null)
			text.font = TMP_Settings.defaultFontAsset;
		text.fontSize = _fontSize;
		text.fontStyle = _fontStyle;
		text.alignment = _alignment;
		text.color = _color;
		text.raycastTarget = false;

		RectTransform rect = text.rectTransform;
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = Vector2.zero;
		rect.offsetMax = Vector2.zero;
		return text;
	}

	private static void Stretch(RectTransform _rect, Vector2 _anchorMin, Vector2 _anchorMax, Vector2 _offsetMin, Vector2 _offsetMax)
	{
		if (_rect == null)
			return;
		_rect.anchorMin = _anchorMin;
		_rect.anchorMax = _anchorMax;
		_rect.offsetMin = _offsetMin;
		_rect.offsetMax = _offsetMax;
	}

	private static void SetBottomLeft(RectTransform _rect, float _x, float _y, float _width, float _height)
	{
		if (_rect == null)
			return;
		_rect.anchorMin = new Vector2(0f, 0f);
		_rect.anchorMax = new Vector2(0f, 0f);
		_rect.pivot = new Vector2(0f, 0f);
		_rect.anchoredPosition = new Vector2(_x, _y);
		_rect.sizeDelta = new Vector2(_width, _height);
	}

	private static void EnsureEventSystem()
	{
		if (EventSystem.current != null)
			return;

		EventSystem existing = FindAnyObjectByType<EventSystem>(FindObjectsInactive.Include);
		if (existing != null)
		{
			if (!existing.gameObject.activeInHierarchy)
				existing.gameObject.SetActive(true);
			return;
		}

		new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
	}
	#endregion

	#region View State
	private void ApplyViewVisibility(PauseMenuView _view)
	{
		if (m_MainBody != null)
			m_MainBody.SetActive(_view == PauseMenuView.Main);
		if (m_SlotsBody != null)
			m_SlotsBody.SetActive(_view == PauseMenuView.LoadSlots || _view == PauseMenuView.NewGameSlots);
		if (m_SettingsBody != null)
			m_SettingsBody.SetActive(_view == PauseMenuView.Settings);
	}

	private void ShowMainView()
	{
		HideConfirm();
		m_ActiveView = PauseMenuView.Main;
		m_StatusOverride = null;
		m_StatusOverrideIsError = false;
		ApplyViewVisibility(m_ActiveView);
		RefreshTexts();
		RefreshMainState(null, false);
	}

	private void OpenSlotPicker(PauseMenuSlotPickerMode _mode)
	{
		HideConfirm();
		m_SlotPickerMode = _mode;
		m_ActiveView = _mode == PauseMenuSlotPickerMode.Load ? PauseMenuView.LoadSlots : PauseMenuView.NewGameSlots;
		m_SlotsStatusOverride = null;
		m_SlotsStatusError = false;
		ApplyViewVisibility(m_ActiveView);
		RefreshTexts();
		RefreshSlotPicker(null, false);
	}

	private void ShowSettingsStub()
	{
		HideConfirm();
		m_ActiveView = PauseMenuView.Settings;
		ApplyViewVisibility(m_ActiveView);
		RefreshTexts();
	}

	private void RefreshMainState(string _statusOverride, bool _isError)
	{
		if (m_StatusText == null)
			return;

		m_StatusOverride = _statusOverride;
		m_StatusOverrideIsError = _isError;

		bool canUse = m_SessionActions.CanUseProfileActions(m_ProfileService, m_CaptureService, out string reason);
		if (m_SaveButton != null)
			m_SaveButton.interactable = canUse && !ProfileRecoveryState.IsSaveBlocked;
		if (m_LoadButton != null)
			m_LoadButton.interactable = canUse;
		if (m_NewGameButton != null)
			m_NewGameButton.interactable = canUse;

		Color statusColor;
		string statusText;
		if (_statusOverride != null)
		{
			statusText = _statusOverride;
			statusColor = _isError
				? new Color(1f, 0.55f, 0.5f, 1f)
				: new Color(0.55f, 0.9f, 0.62f, 1f);
		}
		else if (!canUse)
		{
			statusText = reason;
			statusColor = new Color(0.95f, 0.8f, 0.5f, 1f);
		}
		else if (ProfileRecoveryState.IsSaveBlocked)
		{
			statusText = ProfileRecoveryState.BlockReason;
			statusColor = new Color(0.95f, 0.8f, 0.5f, 1f);
		}
		else
		{
			ProfileSaveData profile = m_ProfileService.ActiveProfile;
			string slotName = profile != null && profile.meta != null && !string.IsNullOrWhiteSpace(profile.meta.displayName)
				? profile.meta.displayName
				: LocalizationManager.Get("pause.slot.untitled", "Сохранение");
			statusText = string.Format(
				System.Globalization.CultureInfo.InvariantCulture,
				LocalizationManager.Get("pause.status.slot_prefix", "Слот: {0}"),
				slotName);
			if (m_CaptureService != null && m_CaptureService.IsDirty)
			{
				statusText += " · " + LocalizationManager.Get("pause.status.unsaved", "Есть несохранённые изменения");
			}
			statusColor = new Color(0.85f, 0.88f, 0.9f, 1f);
		}

		m_StatusText.text = statusText;
		m_StatusText.color = statusColor;
	}

	private void RefreshSlotPicker(string _statusOverride, bool _isError)
	{
		RefreshSlotRows(_statusOverride, _isError);
	}

	private void RefreshSlotRows(string _statusOverride, bool _isError)
	{
		m_SlotsStatusOverride = _statusOverride;
		m_SlotsStatusError = _isError;
		if (m_SlotsStatusText != null)
		{
			m_SlotsStatusText.text = _statusOverride ?? string.Empty;
			m_SlotsStatusText.color = _isError
				? new Color(1f, 0.55f, 0.5f, 1f)
				: new Color(0.55f, 0.9f, 0.62f, 1f);
		}

		ClearSlotRows();
		if (m_SlotsSubtitleText != null)
		{
			m_SlotsSubtitleText.text = m_SlotPickerMode == PauseMenuSlotPickerMode.Load
				? LocalizationManager.Get("pause.load.subtitle", "Выберите слот для загрузки.")
				: LocalizationManager.Get("pause.new.subtitle", "Выберите новый слот или слот для перезаписи.");
		}

		m_VisibleSlots.Clear();
		List<ProfileSlotInfo> slots = m_SessionActions.ListSlots(m_ProfileService);
		string activeId = GetActiveProfileId();

		if (m_SlotPickerMode == PauseMenuSlotPickerMode.NewGame)
		{
			string newSlotName = m_SessionActions.BuildNewSlotName(m_ProfileService);
			AddSlotRow(
				newSlotName,
				LocalizationManager.Get("pause.new.new_slot", "Новый слот"),
				RequestNewGameSlot,
				false,
				null,
				false);
		}

		for (int i = 0; i < slots.Count; i++)
		{
			ProfileSlotInfo slot = slots[i];
			m_VisibleSlots.Add(slot);
			bool isCurrent = !string.IsNullOrEmpty(activeId) &&
			                 string.Equals(slot.ProfileId, activeId, StringComparison.Ordinal);
			string detail = string.Format(
				System.Globalization.CultureInfo.InvariantCulture,
				LocalizationManager.Get("pause.slot.saved_prefix", "Сохранено: {0}"),
				m_SessionActions.FormatSavedAt(slot));
			if (isCurrent)
				detail += " · " + LocalizationManager.Get("pause.slot.current_marker", "текущий слот");
			if (slot.UsedBackup)
				detail += " · " + LocalizationManager.Get("pause.slot.backup_marker", "резервная копия");

			ProfileSlotInfo captured = slot;
			if (m_SlotPickerMode == PauseMenuSlotPickerMode.Load)
			{
				AddSlotRow(
					slot.DisplayName,
					detail,
					() => RequestLoadSlot(captured),
					!isCurrent,
					() => RequestDeleteSlot(captured),
					!isCurrent);
			}
			else
			{
				AddSlotRow(
					slot.DisplayName,
					detail,
					() => RequestOverwriteSlot(captured),
					false,
					null,
					false);
			}
		}

		bool showEmpty = m_SlotPickerMode == PauseMenuSlotPickerMode.Load && slots.Count == 0;
		if (m_SlotsEmptyText != null)
			m_SlotsEmptyText.gameObject.SetActive(showEmpty);
	}

	private void ClearSlotRows()
	{
		for (int i = 0; i < m_SlotRowObjects.Count; i++)
		{
			if (m_SlotRowObjects[i] != null)
			{
				m_SlotRowObjects[i].SetActive(false);
				Destroy(m_SlotRowObjects[i]);
			}
		}

		m_SlotRowObjects.Clear();
		m_SlotRowButtons.Clear();
		m_SlotDeleteButtons.Clear();
	}

	private void ShowConfirm(
		string _titleKey,
		string _titleFallback,
		string _body,
		string _acceptKey,
		string _acceptFallback,
		Action _onAccept)
	{
		m_ConfirmTitleKey = _titleKey;
		m_ConfirmTitleFallback = _titleFallback;
		m_ConfirmBody = _body;
		m_ConfirmAcceptKey = _acceptKey;
		m_ConfirmAcceptFallback = _acceptFallback;
		m_ConfirmAction = _onAccept;
		m_ConfirmOpen = true;

		if (m_ConfirmTitleText != null)
			m_ConfirmTitleText.text = LocalizationManager.Get(_titleKey, _titleFallback);
		if (m_ConfirmBodyText != null)
			m_ConfirmBodyText.text = _body ?? string.Empty;
		if (m_ConfirmAcceptLabel != null)
			m_ConfirmAcceptLabel.text = LocalizationManager.Get(_acceptKey, _acceptFallback);
		if (m_ConfirmCancelLabel != null)
			m_ConfirmCancelLabel.text = LocalizationManager.Get("pause.menu.cancel", "Отмена");

		if (m_ConfirmLayer != null)
		{
			m_ConfirmLayer.SetActive(true);
			m_ConfirmLayer.transform.SetAsLastSibling();
		}
	}

	private void HideConfirm()
	{
		m_ConfirmOpen = false;
		m_ConfirmAction = null;
		if (m_ConfirmLayer != null)
			m_ConfirmLayer.SetActive(false);
	}
	#endregion

	#region Text Refresh
	private void HandleLanguageChanged()
	{
		bool slotsOpen = m_ActiveView == PauseMenuView.LoadSlots || m_ActiveView == PauseMenuView.NewGameSlots;
		RefreshTexts();
		if (slotsOpen)
			RefreshSlotRows(null, false);
	}

	private void RefreshTexts()
	{
		if (m_TitleText == null)
			return;

		m_ContinueLabel.text = LocalizationManager.Get("pause.menu.continue", "Продолжить");
		m_SaveLabel.text = LocalizationManager.Get("pause.menu.save", "Сохранить");
		m_LoadLabel.text = LocalizationManager.Get("pause.menu.load", "Загрузить");
		m_NewGameLabel.text = LocalizationManager.Get("pause.menu.new_game", "Новая игра");
		m_SettingsLabel.text = LocalizationManager.Get("pause.menu.settings", "Настройки");
		m_ExitLabel.text = LocalizationManager.Get("pause.menu.exit", "Выйти из игры");
		m_BackLabel.text = LocalizationManager.Get("pause.menu.back", "Назад");
		m_SettingsBackLabel.text = LocalizationManager.Get("pause.menu.back", "Назад");
		m_ConfirmCancelLabel.text = LocalizationManager.Get("pause.menu.cancel", "Отмена");

		m_HelpTitleText.text = LocalizationManager.Get("pause.subtitle", "Управление");
		BuildHelpColumns();

		m_SettingsText.text = LocalizationManager.Get("pause.settings.stub", "Раздел настроек пока в разработке.");
		if (m_SlotsEmptyText != null)
			m_SlotsEmptyText.text = LocalizationManager.Get("pause.load.empty", "Сохранений нет");

		switch (m_ActiveView)
		{
			case PauseMenuView.LoadSlots:
				m_TitleText.text = LocalizationManager.Get("pause.load.title", "Загрузить сохранение");
				break;
			case PauseMenuView.NewGameSlots:
				m_TitleText.text = LocalizationManager.Get("pause.new.title", "Новая игра");
				break;
			case PauseMenuView.Settings:
				m_TitleText.text = LocalizationManager.Get("pause.settings.title", "Настройки");
				break;
			default:
				m_TitleText.text = LocalizationManager.Get("pause.title", "Пауза");
				break;
		}

		if (m_SlotsSubtitleText != null && (m_ActiveView == PauseMenuView.LoadSlots || m_ActiveView == PauseMenuView.NewGameSlots))
		{
			m_SlotsSubtitleText.text = m_SlotPickerMode == PauseMenuSlotPickerMode.Load
				? LocalizationManager.Get("pause.load.subtitle", "Выберите слот для загрузки.")
				: LocalizationManager.Get("pause.new.subtitle", "Выберите новый слот или слот для перезаписи.");
		}

		if (m_ConfirmTitleText != null && m_ConfirmOpen)
		{
			m_ConfirmTitleText.text = LocalizationManager.Get(m_ConfirmTitleKey, m_ConfirmTitleFallback);
			m_ConfirmBodyText.text = m_ConfirmBody ?? string.Empty;
			m_ConfirmAcceptLabel.text = LocalizationManager.Get(m_ConfirmAcceptKey, m_ConfirmAcceptFallback);
		}

		if (m_ActiveView == PauseMenuView.Main)
			RefreshMainState(null, false);
	}

	private void BuildHelpColumns()
	{
		if (m_HelpLeftText == null || m_HelpRightText == null)
			return;

		var leftBuilder = new StringBuilder(320);
		var rightBuilder = new StringBuilder(320);
		int splitIndex = (s_CommandHints.Length + 1) / 2;

		for (int i = 0; i < s_CommandHints.Length; i++)
		{
			StringBuilder targetBuilder = i < splitIndex ? leftBuilder : rightBuilder;
			targetBuilder.AppendLine(LocalizationManager.Get(s_CommandHints[i].LocalizationKey));
		}

		m_HelpLeftText.text = leftBuilder.ToString().TrimEnd();
		m_HelpRightText.text = rightBuilder.ToString().TrimEnd();
	}
	#endregion
}
