using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class CampPresetScreenController : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private CampRosterService m_Roster;
	[SerializeField] private CampSelectionService m_Selection;
	[SerializeField] private CampUnitLoadoutService m_LoadoutService;
	[SerializeField] private EquipmentTemplateLibrary m_TemplateLibrary;
	[SerializeField] private GameDataCatalog m_Catalog;
	[SerializeField] private GameProfileService m_ProfileService;
	[SerializeField] private CampTemplateStore m_TemplateStore;
	[SerializeField] private CampTemplateEditService m_TemplateEditService;
	[SerializeField] private AvailableEquipmentLibrary m_AvailableEquipmentLibrary;
	[SerializeField] private bool m_BuildRuntimeUi = true;
	[SerializeField] private bool m_LogActions = true;
	#endregion

	#region Private Fields
	private GameObject m_CanvasObject;
	private RectTransform m_UnitContent;
	private RectTransform m_TemplateContent;
	private RectTransform m_AvailableContent;
	private TextMeshProUGUI m_DetailsText;
	private TextMeshProUGUI m_StatusText;
	private TextMeshProUGUI m_UnitHeaderText;
	private TextMeshProUGUI m_TemplateHeaderText;
	private TextMeshProUGUI m_ArmorButtonText;
	private TextMeshProUGUI m_CamouflageButtonText;
	private TextMeshProUGUI m_RemoveBagButtonText;
	private TextMeshProUGUI m_ClearBagButtonText;
	private Button m_ArmorButton;
	private Button m_CamouflageButton;
	private Button m_RemoveBagButton;
	private Button m_ClearBagButton;
	private bool m_UiBuilt;
	private bool m_IsOpen;
	private int m_UnitRowCount;
	private int m_TemplateRowCount;
	private int m_AvailableRowCount;
	#endregion

	#region Public Properties
	public bool IsOpen => m_IsOpen;
	public bool IsUiBuilt => m_UiBuilt;
	public int UnitRowCount => m_UnitRowCount;
	public int TemplateRowCount => m_TemplateRowCount;
	public int AvailableRowCount => m_AvailableRowCount;
	public CampSelectionService Selection => m_Selection;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		ResolveReferences();
		if (m_BuildRuntimeUi)
			BuildRuntimeUi();
	}

	private void OnDestroy()
	{
		EscapeInputRouter.Remove(this);
	}
	#endregion

	#region Public Methods
	public void Configure(
		CampRosterService _roster,
		CampSelectionService _selection,
		CampUnitLoadoutService _loadoutService,
		EquipmentTemplateLibrary _templateLibrary,
		GameDataCatalog _catalog,
		CampTemplateStore _templateStore = null,
		CampTemplateEditService _templateEditService = null,
		AvailableEquipmentLibrary _availableEquipmentLibrary = null,
		GameProfileService _profileService = null)
	{
		m_Roster = _roster;
		m_Selection = _selection;
		m_LoadoutService = _loadoutService;
		m_TemplateLibrary = _templateLibrary;
		m_Catalog = _catalog;
		m_TemplateStore = _templateStore;
		m_TemplateEditService = _templateEditService;
		m_AvailableEquipmentLibrary = _availableEquipmentLibrary;
		m_ProfileService = _profileService;
	}

	public void Toggle()
	{
		if (m_IsOpen)
			Hide();
		else
			Show();
	}

	public void Show()
	{
		ResolveReferences();
		BuildRuntimeUi();
		if (m_CanvasObject == null)
			return;

		m_IsOpen = true;
		m_CanvasObject.SetActive(true);

		if (m_Selection != null && !m_Selection.HasSelection && m_Roster != null && m_Roster.Units.Count > 0)
			m_Selection.Select(m_Roster.Units[0]);

		Refresh();
		EscapeInputRouter.Push(this, HandleEscape);
	}

	public void Hide()
	{
		m_IsOpen = false;
		if (m_CanvasObject != null)
			m_CanvasObject.SetActive(false);
		EscapeInputRouter.Remove(this);
	}

	public void Refresh()
	{
		if (!m_UiBuilt)
			return;

		RebuildUnitRows();
		RebuildTemplateRows();
		RebuildAvailableRows();
		RefreshDetails();
		RefreshEditButtons();
	}

	public void BuildRuntimeUi()
	{
		if (m_UiBuilt || !m_BuildRuntimeUi)
			return;

		EnsureEventSystem();

		m_CanvasObject = new GameObject("CampPresetCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
		m_CanvasObject.transform.SetParent(transform, false);
		Canvas canvas = m_CanvasObject.GetComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = 120;
		CanvasScaler scaler = m_CanvasObject.GetComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1920f, 1080f);
		scaler.matchWidthOrHeight = 0.5f;

		RectTransform panel = CreateUiObject("Panel", m_CanvasObject.transform);
		Stretch(panel, new Vector2(0.02f, 0.04f), new Vector2(0.72f, 0.96f), Vector2.zero, Vector2.zero);
		Image panelImage = panel.gameObject.AddComponent<Image>();
		panelImage.color = new Color(0.07f, 0.08f, 0.07f, 0.94f);

		RectTransform unitColumn = CreateColumn(panel, "UnitsColumn", new Vector2(0f, 0f), new Vector2(0.26f, 1f));
		RectTransform templateColumn = CreateColumn(panel, "TemplatesColumn", new Vector2(0.26f, 0f), new Vector2(0.50f, 1f));
		RectTransform availableColumn = CreateColumn(panel, "AvailableColumn", new Vector2(0.50f, 0f), new Vector2(0.76f, 1f));
		RectTransform detailColumn = CreateColumn(panel, "DetailsColumn", new Vector2(0.76f, 0f), new Vector2(1f, 1f));

		m_UnitHeaderText = CreateText(unitColumn, "UnitsHeader", "Юниты лагеря", 26, TextAlignmentOptions.Left, Color.white);
		RectTransform unitHeaderRect = m_UnitHeaderText.rectTransform;
		unitHeaderRect.anchorMin = new Vector2(0f, 1f);
		unitHeaderRect.anchorMax = new Vector2(1f, 1f);
		unitHeaderRect.pivot = new Vector2(0.5f, 1f);
		unitHeaderRect.anchoredPosition = new Vector2(0f, -8f);
		unitHeaderRect.sizeDelta = new Vector2(-16f, 36f);

		m_TemplateHeaderText = CreateText(templateColumn, "TemplatesHeader", "Шаблоны снаряжения", 26, TextAlignmentOptions.Left, Color.white);
		RectTransform templateHeaderRect = m_TemplateHeaderText.rectTransform;
		templateHeaderRect.anchorMin = new Vector2(0f, 1f);
		templateHeaderRect.anchorMax = new Vector2(1f, 1f);
		templateHeaderRect.pivot = new Vector2(0.5f, 1f);
		templateHeaderRect.anchoredPosition = new Vector2(0f, -8f);
		templateHeaderRect.sizeDelta = new Vector2(-16f, 36f);

		TextMeshProUGUI availableHeader = CreateText(availableColumn, "AvailableHeader", "Доступное снаряжение", 24, TextAlignmentOptions.Left, Color.white);
		RectTransform availableHeaderRect = availableHeader.rectTransform;
		availableHeaderRect.anchorMin = new Vector2(0f, 1f);
		availableHeaderRect.anchorMax = new Vector2(1f, 1f);
		availableHeaderRect.pivot = new Vector2(0.5f, 1f);
		availableHeaderRect.anchoredPosition = new Vector2(0f, -8f);
		availableHeaderRect.sizeDelta = new Vector2(-16f, 36f);

		m_UnitContent = CreateScrollView(unitColumn, "UnitsScroll", new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(8f, 8f), new Vector2(-8f, -48f));
		m_TemplateContent = CreateScrollView(templateColumn, "TemplatesScroll", new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(8f, 8f), new Vector2(-8f, -48f));
		m_AvailableContent = CreateScrollView(availableColumn, "AvailableScroll", new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(8f, 8f), new Vector2(-8f, -48f));

		TextMeshProUGUI detailsHeader = CreateText(detailColumn, "DetailsHeader", "Выбранный юнит", 26, TextAlignmentOptions.Left, Color.white);
		RectTransform detailsHeaderRect = detailsHeader.rectTransform;
		detailsHeaderRect.anchorMin = new Vector2(0f, 1f);
		detailsHeaderRect.anchorMax = new Vector2(1f, 1f);
		detailsHeaderRect.pivot = new Vector2(0.5f, 1f);
		detailsHeaderRect.anchoredPosition = new Vector2(0f, -8f);
		detailsHeaderRect.sizeDelta = new Vector2(-16f, 36f);

		m_DetailsText = CreateText(detailColumn, "DetailsText", "Выберите юнита.", 20, TextAlignmentOptions.TopLeft, new Color(0.92f, 0.94f, 0.9f, 1f));
		RectTransform detailsRect = m_DetailsText.rectTransform;
		detailsRect.anchorMin = new Vector2(0f, 0f);
		detailsRect.anchorMax = new Vector2(1f, 1f);
		detailsRect.offsetMin = new Vector2(12f, 8f);
		detailsRect.offsetMax = new Vector2(-12f, -48f);
		detailsRect.anchorMin = new Vector2(0f, 0.44f);
		m_DetailsText.enableWordWrapping = true;

		RectTransform editContainer = CreateUiObject("EditButtons", detailColumn);
		Stretch(editContainer, new Vector2(0f, 0f), new Vector2(1f, 0.42f), new Vector2(12f, 38f), new Vector2(-12f, 0f));
		VerticalLayoutGroup editLayout = editContainer.gameObject.AddComponent<VerticalLayoutGroup>();
		editLayout.childAlignment = TextAnchor.UpperLeft;
		editLayout.spacing = 4f;
		editLayout.padding = new RectOffset(0, 0, 0, 0);
		editLayout.childControlWidth = true;
		editLayout.childControlHeight = false;
		editLayout.childForceExpandWidth = true;
		editLayout.childForceExpandHeight = false;

		m_ArmorButton = CreateRowButton(editContainer, "Броня", out m_ArmorButtonText);
		m_ArmorButton.onClick.AddListener(HandleCycleArmor);
		m_CamouflageButton = CreateRowButton(editContainer, "Камуфляж", out m_CamouflageButtonText);
		m_CamouflageButton.onClick.AddListener(HandleCycleCamouflage);
		m_RemoveBagButton = CreateRowButton(editContainer, "Убрать последний предмет", out m_RemoveBagButtonText);
		m_RemoveBagButton.onClick.AddListener(HandleRemoveLastBagItem);
		m_ClearBagButton = CreateRowButton(editContainer, "Очистить сумку", out m_ClearBagButtonText);
		m_ClearBagButton.onClick.AddListener(HandleClearBag);

		m_StatusText = CreateText(detailColumn, "StatusText", string.Empty, 18, TextAlignmentOptions.BottomLeft, new Color(0.8f, 0.86f, 0.72f, 1f));
		RectTransform statusRect = m_StatusText.rectTransform;
		statusRect.anchorMin = new Vector2(0f, 0f);
		statusRect.anchorMax = new Vector2(1f, 0f);
		statusRect.pivot = new Vector2(0.5f, 0f);
		statusRect.offsetMin = new Vector2(12f, 4f);
		statusRect.offsetMax = new Vector2(-12f, 36f);

		m_UiBuilt = true;
		m_CanvasObject.SetActive(false);
	}
	#endregion

	#region UI Building
	private static void EnsureEventSystem()
	{
		if (EventSystem.current != null)
			return;

		EventSystem existing = FindAnyObjectByType<EventSystem>(FindObjectsInactive.Include);
		if (existing != null)
			return;

		var eventSystemObject = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
		eventSystemObject.transform.position = Vector3.zero;
	}

	private static RectTransform CreateColumn(RectTransform _panel, string _name, Vector2 _anchorMin, Vector2 _anchorMax)
	{
		RectTransform column = CreateUiObject(_name, _panel);
		Stretch(column, _anchorMin, _anchorMax, new Vector2(8f, 8f), new Vector2(-8f, -8f));
		Image image = column.gameObject.AddComponent<Image>();
		image.color = new Color(0.11f, 0.13f, 0.11f, 0.95f);
		return column;
	}

	private static RectTransform CreateScrollView(
		RectTransform _parent,
		string _name,
		Vector2 _anchorMin,
		Vector2 _anchorMax,
		Vector2 _offsetMin,
		Vector2 _offsetMax)
	{
		RectTransform root = CreateUiObject(_name, _parent);
		Stretch(root, _anchorMin, _anchorMax, _offsetMin, _offsetMax);

		ScrollRect scrollRect = root.gameObject.AddComponent<ScrollRect>();
		scrollRect.horizontal = false;
		scrollRect.vertical = true;
		scrollRect.movementType = ScrollRect.MovementType.Clamped;
		scrollRect.scrollSensitivity = 30f;

		RectTransform viewport = CreateUiObject("Viewport", root);
		Stretch(viewport, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
		viewport.gameObject.AddComponent<RectMask2D>();

		RectTransform content = CreateUiObject("Content", viewport);
		content.anchorMin = new Vector2(0f, 1f);
		content.anchorMax = new Vector2(1f, 1f);
		content.pivot = new Vector2(0.5f, 1f);
		content.anchoredPosition = Vector2.zero;
		content.sizeDelta = Vector2.zero;

		VerticalLayoutGroup layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
		layout.childAlignment = TextAnchor.UpperLeft;
		layout.spacing = 4f;
		layout.padding = new RectOffset(4, 4, 4, 4);
		layout.childControlWidth = true;
		layout.childControlHeight = false;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;

		ContentSizeFitter fitter = content.gameObject.AddComponent<ContentSizeFitter>();
		fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		scrollRect.viewport = viewport;
		scrollRect.content = content;
		return content;
	}

	private static RectTransform CreateUiObject(string _name, Transform _parent)
	{
		var gameObject = new GameObject(_name, typeof(RectTransform));
		gameObject.transform.SetParent(_parent, false);
		return gameObject.GetComponent<RectTransform>();
	}

	private static void Stretch(RectTransform _rect, Vector2 _anchorMin, Vector2 _anchorMax, Vector2 _offsetMin, Vector2 _offsetMax)
	{
		_rect.anchorMin = _anchorMin;
		_rect.anchorMax = _anchorMax;
		_rect.offsetMin = _offsetMin;
		_rect.offsetMax = _offsetMax;
	}

	private static TextMeshProUGUI CreateText(
		Transform _parent,
		string _name,
		string _text,
		float _fontSize,
		TextAlignmentOptions _alignment,
		Color _color)
	{
		RectTransform rect = CreateUiObject(_name, _parent);
		TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
		if (TMP_Settings.defaultFontAsset != null)
			text.font = TMP_Settings.defaultFontAsset;
		text.text = _text;
		text.fontSize = _fontSize;
		text.alignment = _alignment;
		text.color = _color;
		text.raycastTarget = false;
		return text;
	}

	private static Button CreateRowButton(Transform _parent, string _label, out TextMeshProUGUI _labelText)
	{
		RectTransform row = CreateUiObject("Row", _parent);
		row.sizeDelta = new Vector2(0f, 38f);
		LayoutElement layout = row.gameObject.AddComponent<LayoutElement>();
		layout.preferredHeight = 38f;
		layout.minHeight = 38f;
		layout.flexibleWidth = 1f;

		Image image = row.gameObject.AddComponent<Image>();
		image.color = new Color(0.2f, 0.23f, 0.2f, 1f);

		Button button = row.gameObject.AddComponent<Button>();
		button.targetGraphic = image;
		ColorBlock colors = button.colors;
		colors.normalColor = new Color(0.2f, 0.23f, 0.2f, 1f);
		colors.highlightedColor = new Color(0.28f, 0.33f, 0.27f, 1f);
		colors.pressedColor = new Color(0.34f, 0.42f, 0.34f, 1f);
		colors.selectedColor = new Color(0.24f, 0.3f, 0.24f, 1f);
		colors.colorMultiplier = 1f;
		button.colors = colors;

		_labelText = CreateText(row, "Label", _label, 18f, TextAlignmentOptions.Left, new Color(0.95f, 0.96f, 0.92f, 1f));
		RectTransform labelRect = _labelText.rectTransform;
		Stretch(labelRect, Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, 0f));
		_labelText.enableWordWrapping = false;
		return button;
	}
	#endregion

	#region Refresh
	private void RebuildUnitRows()
	{
		ClearChildren(m_UnitContent);
		m_UnitRowCount = 0;
		if (m_Roster == null)
			return;

		IReadOnlyList<GameObject> units = m_Roster.Units;
		for (int i = 0; i < units.Count; i++)
		{
			GameObject unit = units[i];
			if (unit == null)
				continue;

			string label = BuildUnitLabel(unit);
			Button button = CreateRowButton(m_UnitContent, label, out TextMeshProUGUI _);
			GameObject capturedUnit = unit;
			button.onClick.AddListener(() => HandleUnitClicked(capturedUnit));
			m_UnitRowCount++;
		}
	}

	private void RebuildTemplateRows()
	{
		ClearChildren(m_TemplateContent);
		m_TemplateRowCount = 0;

		IReadOnlyList<EquipmentTemplateDefinition> templates = GetTemplates();
		for (int i = 0; i < templates.Count; i++)
		{
			EquipmentTemplateDefinition template = templates[i];
			if (template == null)
				continue;

			string label = string.IsNullOrWhiteSpace(template.DisplayName)
				? template.TemplateId
				: template.DisplayName;
			Button button = CreateRowButton(m_TemplateContent, label, out TextMeshProUGUI _);
			EquipmentTemplateDefinition capturedTemplate = template;
			button.onClick.AddListener(() => HandleTemplateClicked(capturedTemplate));
			m_TemplateRowCount++;
		}
	}

	private void RebuildAvailableRows()
	{
		ClearChildren(m_AvailableContent);
		m_AvailableRowCount = 0;

		List<ItemDefinition> items = CollectAvailableItems();
		for (int i = 0; i < items.Count; i++)
		{
			ItemDefinition item = items[i];
			if (item == null)
				continue;

			string label = BuildAvailableItemLabel(item);
			Button button = CreateRowButton(m_AvailableContent, label, out TextMeshProUGUI _);
			ItemDefinition capturedItem = item;
			button.onClick.AddListener(() => HandleAvailableItemClicked(capturedItem));
			m_AvailableRowCount++;
		}
	}

	private void HandleUnitClicked(GameObject _unit)
	{
		if (m_Selection != null)
			m_Selection.Select(_unit);
		RefreshDetails();
		RefreshEditButtons();
		if (m_LogActions)
			Debug.Log($"CampPresetScreenController: selected unit '{_unit.name}'.", _unit);
	}

	private void HandleAvailableItemClicked(ItemDefinition _item)
	{
		GameObject unit = m_Selection != null ? m_Selection.SelectedUnit : null;
		if (unit == null)
		{
			SetStatus("Сначала выберите юнита.");
			return;
		}

		if (m_TemplateEditService == null)
		{
			SetStatus("Редактор шаблонов недоступен.");
			return;
		}

		bool changed = m_TemplateEditService.ApplyAvailableItem(unit, _item);
		SetStatus(changed
			? $"Шаблон изменён: {_item.GetLocalizedDisplayName()}."
			: "Не удалось изменить шаблон (предмет уже установлен или слот не поддерживается).");
		if (changed)
		{
			Refresh();
			if (m_LogActions)
				Debug.Log($"CampPresetScreenController: applied available item '{_item.name}' to template of '{unit.name}'.", unit);
		}
	}

	private void HandleCycleArmor()
	{
		RunTemplateEdit(_unit => m_TemplateEditService.CycleArmor(_unit), "Броня шаблона изменена.");
	}

	private void HandleCycleCamouflage()
	{
		RunTemplateEdit(_unit => m_TemplateEditService.CycleCamouflage(_unit), "Камуфляж шаблона изменён.");
	}

	private void HandleRemoveLastBagItem()
	{
		RunTemplateEdit(_unit => m_TemplateEditService.RemoveLastBagItem(_unit), "Последний предмет сумки удалён из шаблона.");
	}

	private void HandleClearBag()
	{
		RunTemplateEdit(_unit => m_TemplateEditService.ClearBag(_unit), "Сумка шаблона очищена.");
	}

	private void RunTemplateEdit(Func<GameObject, bool> _edit, string _successMessage)
	{
		GameObject unit = m_Selection != null ? m_Selection.SelectedUnit : null;
		if (unit == null)
		{
			SetStatus("Сначала выберите юнита.");
			return;
		}

		if (m_TemplateEditService == null || _edit == null)
		{
			SetStatus("Редактор шаблонов недоступен.");
			return;
		}

		bool changed = _edit(unit);
		SetStatus(changed ? _successMessage : "Не удалось изменить шаблон.");
		if (changed)
		{
			Refresh();
			if (m_LogActions)
				Debug.Log("CampPresetScreenController: " + _successMessage, unit);
		}
	}

	private void HandleTemplateClicked(EquipmentTemplateDefinition _template)
	{
		GameObject unit = m_Selection != null ? m_Selection.SelectedUnit : null;
		if (unit == null)
		{
			SetStatus("Сначала выберите юнита.");
			return;
		}

		CampUnitTemplateState templateState = unit.GetComponent<CampUnitTemplateState>();
		if (templateState != null &&
		    string.Equals(templateState.TemplateId, _template.TemplateId, StringComparison.Ordinal) &&
		    !templateState.HasManualOverrides)
		{
			SetStatus($"Шаблон «{_template.DisplayName}» уже назначен.");
			return;
		}

		bool applied = m_LoadoutService != null && m_LoadoutService.ApplyTemplate(unit, _template);
		SetStatus(applied
			? $"Шаблон «{_template.DisplayName}» применён."
			: "Не удалось применить шаблон.");
		if (applied)
		{
			Refresh();
			if (m_LogActions)
				Debug.Log($"CampPresetScreenController: applied template '{_template.TemplateId}' to '{unit.name}'.", unit);
		}
	}

	private void RefreshDetails()
	{
		if (m_DetailsText == null)
			return;

		GameObject unit = m_Selection != null ? m_Selection.SelectedUnit : null;
		if (unit == null)
		{
			m_DetailsText.text = "Выберите юнита в списке слева.";
			return;
		}

		UnitRosterDisplayState rosterState = unit.GetComponentInChildren<UnitRosterDisplayState>(true);
		string displayName = rosterState != null && !string.IsNullOrWhiteSpace(rosterState.DisplayName)
			? rosterState.DisplayName
			: unit.name;
		CampUnitTemplateState templateState = unit.GetComponent<CampUnitTemplateState>();
		string templateId = templateState != null ? templateState.TemplateId : null;
		EquipmentTemplateDefinition template = FindTemplate(templateId);
		string templateName = template != null ? template.DisplayName : (templateId ?? "—");

		CharacterInventory inventory = unit.GetComponentInChildren<CharacterInventory>(true);
		string weaponName = "—";
		int bagCount = 0;
		if (inventory != null)
		{
			bagCount = inventory.BagCount;
			if (inventory.MainHandEquipment.Definition != null)
				weaponName = inventory.MainHandEquipment.Definition.GetLocalizedDisplayName();
		}

		m_DetailsText.text =
			$"<b>{displayName}</b>\n" +
			$"Шаблон: {templateName}\n" +
			$"Оружие: {weaponName}\n" +
			$"Предметов в сумке: {bagCount}";
	}

	private static string BuildUnitLabel(GameObject _unit)
	{
		UnitRosterDisplayState roster = _unit.GetComponentInChildren<UnitRosterDisplayState>(true);
		string name = roster != null && !string.IsNullOrWhiteSpace(roster.DisplayName)
			? roster.DisplayName
			: _unit.name;
		CampUnitTemplateState templateState = _unit.GetComponent<CampUnitTemplateState>();
		string templateSuffix = templateState != null && !string.IsNullOrWhiteSpace(templateState.TemplateId)
			? "  ·  " + templateState.TemplateId
			: string.Empty;
		return name + templateSuffix;
	}

	private EquipmentTemplateDefinition FindTemplate(string _templateId)
	{
		if (string.IsNullOrWhiteSpace(_templateId))
			return null;

		if (m_TemplateStore != null && m_TemplateStore.TryGetTemplate(_templateId, out EquipmentTemplateDefinition storedTemplate))
			return storedTemplate;
		if (m_TemplateLibrary != null && m_TemplateLibrary.TryGetTemplate(_templateId, out EquipmentTemplateDefinition libraryTemplate))
			return libraryTemplate;
		return null;
	}

	private IReadOnlyList<EquipmentTemplateDefinition> GetTemplates()
	{
		if (m_TemplateStore != null)
		{
			IReadOnlyList<EquipmentTemplateDefinition> stored = m_TemplateStore.Templates;
			if (stored != null && stored.Count > 0)
				return stored;
		}

		if (m_TemplateLibrary != null)
			return m_TemplateLibrary.Templates;
		return Array.Empty<EquipmentTemplateDefinition>();
	}

	private List<ItemDefinition> CollectAvailableItems()
	{
		var items = new List<ItemDefinition>();
		var seen = new HashSet<ItemDefinition>();
		ProfileSaveData profile = ResolveActiveProfile();
		if (profile != null && profile.availableEquipmentDefinitionIds != null && m_Catalog != null)
		{
			for (int i = 0; i < profile.availableEquipmentDefinitionIds.Count; i++)
			{
				string definitionId = profile.availableEquipmentDefinitionIds[i];
				if (string.IsNullOrWhiteSpace(definitionId))
					continue;
				if (m_Catalog.TryGetItem(definitionId, out ItemDefinition item) && item != null && seen.Add(item))
					items.Add(item);
			}
		}

		if (m_AvailableEquipmentLibrary != null)
		{
			IReadOnlyList<AvailableEquipmentLibrary.Entry> entries = m_AvailableEquipmentLibrary.Items;
			for (int i = 0; i < entries.Count; i++)
			{
				AvailableEquipmentLibrary.Entry entry = entries[i];
				if (entry == null || entry.IsEmpty || entry.Definition == null)
					continue;
				if (seen.Add(entry.Definition))
					items.Add(entry.Definition);
			}
		}

		return items;
	}

	private ProfileSaveData ResolveActiveProfile()
	{
		if (m_ProfileService == null)
			m_ProfileService = GameProfileService.Instance;
		if (m_ProfileService == null)
			m_ProfileService = FindAnyObjectByType<GameProfileService>(FindObjectsInactive.Include);
		return m_ProfileService != null ? m_ProfileService.ActiveProfile : null;
	}

	private static string BuildAvailableItemLabel(ItemDefinition _item)
	{
		string slotLabel;
		switch (_item.EquipmentSlot)
		{
			case EquipmentSlotType.MainHand:
				slotLabel = "Оружие";
				break;
			case EquipmentSlotType.Head:
				slotLabel = "Голова";
				break;
			case EquipmentSlotType.Back:
				slotLabel = "Спина";
				break;
			default:
				slotLabel = "Сумка";
				break;
		}

		return $"[{slotLabel}] {_item.GetLocalizedDisplayName()}";
	}

	private void RefreshEditButtons()
	{
		if (m_ArmorButton == null || m_CamouflageButton == null || m_RemoveBagButton == null || m_ClearBagButton == null)
			return;

		GameObject unit = m_Selection != null ? m_Selection.SelectedUnit : null;
		EquipmentTemplateDefinition template = null;
		if (unit != null)
		{
			CampUnitTemplateState state = unit.GetComponent<CampUnitTemplateState>();
			if (state != null)
				template = FindTemplate(state.TemplateId);
		}

		bool canEdit = template != null && m_TemplateEditService != null;
		m_ArmorButton.interactable = canEdit;
		m_CamouflageButton.interactable = canEdit;
		m_RemoveBagButton.interactable = canEdit && template.BagCount > 0;
		m_ClearBagButton.interactable = canEdit && template.BagCount > 0;

		m_ArmorButtonText.text = template != null
			? "Броня: " + (template.ArmorVisualIndex == MissionPrepUnitArmorVisualController.HeavyArmorIndex ? "тяжёлая" : "лёгкая")
			: "Броня: —";
		UnitCamouflagePattern pattern = template != null
			? UnitCamouflagePatternUtility.FromIndex(template.CamouflageIndex)
			: UnitCamouflagePattern.Desert;
		m_CamouflageButtonText.text = template != null
			? "Камуфляж: " + UnitCamouflagePatternUtility.GetLocalizedLabel(pattern)
			: "Камуфляж: —";
		m_RemoveBagButtonText.text = template != null
			? $"Убрать последний предмет (в сумке {template.BagCount})"
			: "Убрать последний предмет";
		m_ClearBagButtonText.text = "Очистить сумку";
	}

	private void SetStatus(string _message)
	{
		if (m_StatusText != null)
			m_StatusText.text = _message ?? string.Empty;
	}

	private static void ClearChildren(Transform _parent)
	{
		if (_parent == null)
			return;

		for (int i = _parent.childCount - 1; i >= 0; i--)
		{
			GameObject child = _parent.GetChild(i).gameObject;
			if (Application.isPlaying)
				Destroy(child);
			else
				DestroyImmediate(child);
		}
	}
	#endregion

	#region Private Methods
	private void ResolveReferences()
	{
		if (m_Roster == null)
			m_Roster = CampRosterService.Instance;
		if (m_Roster == null)
			m_Roster = FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		if (m_Selection == null)
			m_Selection = CampSelectionService.EnsureExists();
		if (m_LoadoutService == null)
			m_LoadoutService = GetComponent<CampUnitLoadoutService>();
		if (m_LoadoutService == null)
			m_LoadoutService = FindAnyObjectByType<CampUnitLoadoutService>(FindObjectsInactive.Include);
		if (m_LoadoutService == null)
			m_LoadoutService = gameObject.AddComponent<CampUnitLoadoutService>();
		if (m_ProfileService == null)
			m_ProfileService = GameProfileService.Instance;
		if (m_ProfileService == null)
			m_ProfileService = FindAnyObjectByType<GameProfileService>(FindObjectsInactive.Include);
		if (m_TemplateStore == null)
			m_TemplateStore = GetComponent<CampTemplateStore>();
		if (m_TemplateStore == null)
			m_TemplateStore = FindAnyObjectByType<CampTemplateStore>(FindObjectsInactive.Include);
		if (m_TemplateEditService == null)
			m_TemplateEditService = GetComponent<CampTemplateEditService>();
		if (m_TemplateEditService == null)
			m_TemplateEditService = FindAnyObjectByType<CampTemplateEditService>(FindObjectsInactive.Include);
		if (m_Catalog == null && m_ProfileService != null)
			m_Catalog = m_ProfileService.Catalog;
	}

	private bool HandleEscape()
	{
		if (!m_IsOpen)
			return false;

		Hide();
		return true;
	}
	#endregion
}
