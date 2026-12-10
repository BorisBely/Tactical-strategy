using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Click-pin и hover-preview фильтры категорий для панели доступного снаряжения пресета.
/// Hover начинается только с кнопок; пока курсор в колонке (кнопки, зазор, список) — preview держится.
/// </summary>
[DisallowMultipleComponent]
public sealed class MissionPrepAvailableEquipmentCategoryFilter : MonoBehaviour
{
	#region Serializable Types
	[Serializable]
	public sealed class CategoryButton
	{
		[SerializeField] private Button m_Button;
		[SerializeField] private MissionPrepAvailableEquipmentFilterCategory m_Category;
		[SerializeField] private Graphic m_TargetGraphic;

		public Button Button => m_Button;
		public MissionPrepAvailableEquipmentFilterCategory Category => m_Category;
		public Graphic TargetGraphic => m_TargetGraphic != null
			? m_TargetGraphic
			: m_Button != null ? m_Button.targetGraphic : null;
	}
	#endregion

	#region Constants
	private const int c_OutsideHoldGraceFrames = 3;
	#endregion

	#region Serialized Fields
	[SerializeField] private CategoryButton[] m_Buttons = Array.Empty<CategoryButton>();
	[SerializeField] private RectTransform m_ButtonsRow;
	[SerializeField] private RectTransform m_ListZone;
	[SerializeField] private RectTransform m_HoldZone;
	[SerializeField] private MissionPrepLoadoutCoordinator m_Coordinator;

	#endregion

	#region Private Fields
	private MissionPrepAvailableEquipmentFilterCategory? m_PinnedCategory;
	private MissionPrepAvailableEquipmentFilterCategory? m_HoverCategory;
	private MissionPrepAvailableEquipmentFilterCategory? m_LastPaintedCategory;
	private bool m_LastPaintedHadFilter;
	private bool m_ListenersBound;
	private int m_OutsideHoldFrames;
	private Vector2 m_LastPointerPosition;
	private bool m_LastPointerPositionValid;
	private bool m_LastPointerInside;
	private static readonly List<RaycastResult> s_RaycastBuffer = new List<RaycastResult>(16);
	#endregion

	#region Public Properties
	/// <summary>Эффективная категория: hover preview имеет приоритет над click-pin.</summary>
	public bool TryGetEffectiveCategory(out MissionPrepAvailableEquipmentFilterCategory _category)
	{
		if (m_HoverCategory.HasValue)
		{
			_category = m_HoverCategory.Value;
			return true;
		}

		if (m_PinnedCategory.HasValue)
		{
			_category = m_PinnedCategory.Value;
			return true;
		}

		_category = default;
		return false;
	}
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		TryResolveReferences();
		RefreshButtonLabels();
		BindButtonListeners();
		EnsureButtonPointerHooks();
		ApplyButtonVisuals();
	}

	private void OnEnable()
	{
		LocalizationManager.LanguageChanged += HandleLanguageChanged;
		RefreshButtonLabels();
		BindButtonListeners();
		ApplyButtonVisuals();
	}

	private void OnDisable()
	{
		LocalizationManager.LanguageChanged -= HandleLanguageChanged;
		UnbindButtonListeners();
	}

	private void HandleLanguageChanged()
	{
		RefreshButtonLabels();
	}

	private void LateUpdate()
	{
		if (!m_HoverCategory.HasValue)
		{
			m_OutsideHoldFrames = 0;
			return;
		}

		Vector2 pointerPosition = ResolvePointerScreenPosition();
		if (!m_LastPointerPositionValid || pointerPosition != m_LastPointerPosition)
		{
			m_LastPointerPosition = pointerPosition;
			m_LastPointerPositionValid = true;
			m_LastPointerInside = IsPointerOverFilterZone(pointerPosition);
		}

		if (m_LastPointerInside)
		{
			m_OutsideHoldFrames = 0;
			return;
		}

		m_OutsideHoldFrames++;
		if (m_OutsideHoldFrames < c_OutsideHoldGraceFrames)
			return;

		ClearHoverPreview();
	}
	#endregion

	#region Public Methods
	public void NotifyCategoryButtonPointerEnter(MissionPrepAvailableEquipmentFilterCategory _category)
	{
		if (m_HoverCategory == _category)
			return;

		m_HoverCategory = _category;
		m_OutsideHoldFrames = 0;
		m_LastPointerPositionValid = false;
		ApplyButtonVisuals();
		RequestRepaintIfNeeded();
	}

	public void HandleCategoryClicked(MissionPrepAvailableEquipmentFilterCategory _category)
	{
		if (m_PinnedCategory == _category)
			m_PinnedCategory = null;
		else
			m_PinnedCategory = _category;

		// Клик закрепляет категорию; hover больше не перекрывает pin.
		m_HoverCategory = null;
		m_OutsideHoldFrames = 0;
		ApplyButtonVisuals();
		RequestRepaintIfNeeded();
	}
	#endregion

	#region Private Methods
	private void ClearHoverPreview()
	{
		if (!m_HoverCategory.HasValue)
			return;

		m_HoverCategory = null;
		m_OutsideHoldFrames = 0;
		ApplyButtonVisuals();
		RequestRepaintIfNeeded();
	}

	private void RequestRepaintIfNeeded()
	{
		bool hasFilter = TryGetEffectiveCategory(out MissionPrepAvailableEquipmentFilterCategory category);
		if (hasFilter == m_LastPaintedHadFilter &&
		    (!hasFilter || m_LastPaintedCategory == category))
			return;

		m_LastPaintedHadFilter = hasFilter;
		m_LastPaintedCategory = hasFilter ? category : null;

		if (m_Coordinator == null)
			TryResolveReferences();

		m_Coordinator?.RepaintAvailableEquipmentPanel(_resetPage: true);
	}

	/// <summary>Сброс кэша после внешнего repaint (координатор уже перерисовал).</summary>
	public void SyncPaintedStateFromCurrent()
	{
		m_LastPaintedHadFilter = TryGetEffectiveCategory(out MissionPrepAvailableEquipmentFilterCategory category);
		m_LastPaintedCategory = m_LastPaintedHadFilter ? category : null;
	}

	private void BindButtonListeners()
	{
		if (m_ListenersBound || m_Buttons == null)
			return;

		for (int i = 0; i < m_Buttons.Length; i++)
		{
			CategoryButton binding = m_Buttons[i];
			if (binding?.Button == null)
				continue;

			MissionPrepAvailableEquipmentFilterCategory category = binding.Category;
			binding.Button.onClick.AddListener(() => HandleCategoryClicked(category));
		}

		m_ListenersBound = true;
	}

	private void UnbindButtonListeners()
	{
		if (!m_ListenersBound || m_Buttons == null)
			return;

		for (int i = 0; i < m_Buttons.Length; i++)
		{
			if (m_Buttons[i]?.Button != null)
				m_Buttons[i].Button.onClick.RemoveAllListeners();
		}

		m_ListenersBound = false;
	}

	private void EnsureButtonPointerHooks()
	{
		if (m_Buttons == null)
			return;

		for (int i = 0; i < m_Buttons.Length; i++)
		{
			CategoryButton binding = m_Buttons[i];
			if (binding?.Button == null)
				continue;

			MissionPrepAvailableEquipmentFilterButtonHook hook =
				binding.Button.GetComponent<MissionPrepAvailableEquipmentFilterButtonHook>();
			if (hook == null)
				hook = binding.Button.gameObject.AddComponent<MissionPrepAvailableEquipmentFilterButtonHook>();

			hook.Bind(this, binding.Category);
		}
	}

	private void ApplyButtonVisuals()
	{
		LayoutChrome();
		if (m_Buttons == null)
			return;

		for (int i = 0; i < m_Buttons.Length; i++)
		{
			CategoryButton binding = m_Buttons[i];
			if (binding == null)
				continue;

			Graphic graphic = binding.TargetGraphic;
			if (graphic == null)
				continue;

			bool isPinned = m_PinnedCategory == binding.Category;
			bool isPreview = m_HoverCategory == binding.Category;
			graphic.color = isPinned
				? InventoryUiTheme.UnitCellSelected
				: isPreview
					? InventoryUiTheme.CellHover
					: InventoryUiTheme.CellBackground;

			TMP_Text label = binding.Button != null
				? binding.Button.GetComponentInChildren<TMP_Text>(true)
				: null;
			if (label != null)
				label.fontStyle = isPinned || isPreview ? FontStyles.Bold : FontStyles.Normal;
		}
	}

	private void LayoutChrome()
	{
		TryResolveReferences();

		if (m_ButtonsRow != null)
		{
			m_ButtonsRow.anchorMin = new Vector2(0f, 1f);
			m_ButtonsRow.anchorMax = new Vector2(1f, 1f);
			m_ButtonsRow.pivot = new Vector2(0.5f, 1f);
			m_ButtonsRow.offsetMin = new Vector2(8f, -40f);
			m_ButtonsRow.offsetMax = new Vector2(-8f, -6f);
			m_ButtonsRow.localScale = Vector3.one;

			HorizontalLayoutGroup layout = m_ButtonsRow.GetComponent<HorizontalLayoutGroup>();
			if (layout == null)
				layout = m_ButtonsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
			layout.spacing = 4f;
			layout.padding = new RectOffset(0, 0, 0, 0);
			layout.childAlignment = TextAnchor.MiddleCenter;
			layout.childControlWidth = true;
			layout.childControlHeight = true;
			layout.childForceExpandWidth = true;
			layout.childForceExpandHeight = true;
		}

		if (m_ListZone != null)
		{
			m_ListZone.anchorMin = Vector2.zero;
			m_ListZone.anchorMax = Vector2.one;
			m_ListZone.pivot = new Vector2(0.5f, 0.5f);
			m_ListZone.offsetMin = new Vector2(8f, 0f);
			m_ListZone.offsetMax = new Vector2(-8f, -48f);
			if (m_ListZone.TryGetComponent(out Image scrollBackground))
				InventoryUiTheme.ApplyImageColor(scrollBackground, InventoryUiTheme.ScrollInset);
		}

		if (m_Buttons == null)
			return;

		for (int i = 0; i < m_Buttons.Length; i++)
		{
			Button button = m_Buttons[i]?.Button;
			if (button == null)
				continue;

			LayoutElement element = button.GetComponent<LayoutElement>();
			if (element == null)
				element = button.gameObject.AddComponent<LayoutElement>();
			element.minWidth = 0f;
			element.preferredWidth = 0f;
			element.flexibleWidth = 1f;
			element.minHeight = 0f;
			element.preferredHeight = 0f;
			element.flexibleHeight = 1f;

			if (button.targetGraphic is Image image)
			{
				InventorySlotUiUtility.EnsureImageCanRenderSolidColor(image);
				image.sprite = InventorySlotUiUtility.GetSolidUISprite();
				image.type = Image.Type.Simple;
			}

			button.transition = Selectable.Transition.ColorTint;
			ColorBlock colors = button.colors;
			colors.normalColor = Color.white;
			colors.highlightedColor = Color.white;
			colors.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
			colors.selectedColor = Color.white;
			colors.disabledColor = new Color(1f, 1f, 1f, 0.4f);
			colors.colorMultiplier = 1f;
			colors.fadeDuration = 0.06f;
			button.colors = colors;

			TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
			if (label == null)
				continue;

			label.fontSize = 11f;
			label.color = InventoryUiTheme.PrimaryText;
			label.alignment = TextAlignmentOptions.Midline;
			label.textWrappingMode = TextWrappingModes.NoWrap;
			label.overflowMode = TextOverflowModes.Ellipsis;
			label.raycastTarget = false;
			label.rectTransform.offsetMin = new Vector2(3f, 1f);
			label.rectTransform.offsetMax = new Vector2(-3f, -1f);
		}
	}

	private void RefreshButtonLabels()
	{
		if (m_Buttons == null)
			return;

		for (int i = 0; i < m_Buttons.Length; i++)
		{
			CategoryButton binding = m_Buttons[i];
			if (binding?.Button == null)
				continue;

			string key = MissionPrepAvailableEquipmentFilterClassifier.GetLocalizationKey(binding.Category);
			string fallback = GetCategoryFallbackLabel(binding.Category);

			LocalizedTextMeshProUGUI loc =
				binding.Button.GetComponentInChildren<LocalizedTextMeshProUGUI>(true);
			if (loc != null)
				loc.SetLocalizationKey(key);

			TMP_Text label = binding.Button.GetComponentInChildren<TMP_Text>(true);
			if (label == null)
				continue;

			label.text = LocalizationManager.HasInstance
				? LocalizationManager.Get(key, fallback)
				: fallback;
		}
	}

	private static string GetCategoryFallbackLabel(MissionPrepAvailableEquipmentFilterCategory _category)
	{
		return _category switch
		{
			MissionPrepAvailableEquipmentFilterCategory.Weapons => "Оружие",
			MissionPrepAvailableEquipmentFilterCategory.Mods => "Модули",
			MissionPrepAvailableEquipmentFilterCategory.Ammo => "Боеприпасы",
			MissionPrepAvailableEquipmentFilterCategory.Equipment => "Экипировка",
			MissionPrepAvailableEquipmentFilterCategory.Extra => "Доп. снаряжение",
			_ => "Доп. снаряжение"
		};
	}

	private bool IsPointerOverFilterZone(Vector2 _screenPosition)
	{
		TryResolveReferences();

		if (_screenPosition.x < 0f && _screenPosition.y < 0f)
			return false;

		if (IsAvailableCatalogDragActive())
			return true;

		Camera eventCamera = ResolveEventCamera();
		return ContainsScreenPoint(transform as RectTransform, _screenPosition, eventCamera) ||
		       ContainsScreenPoint(m_HoldZone, _screenPosition, eventCamera) ||
		       ContainsScreenPoint(m_ButtonsRow, _screenPosition, eventCamera) ||
		       ContainsScreenPoint(m_ListZone, _screenPosition, eventCamera) ||
		       IsRaycastOverThisColumn(_screenPosition);
	}

	private bool IsRaycastOverThisColumn(Vector2 _screenPosition)
	{
		if (EventSystem.current == null)
			return false;

		s_RaycastBuffer.Clear();
		var pointerData = new PointerEventData(EventSystem.current)
		{
			position = _screenPosition
		};
		EventSystem.current.RaycastAll(pointerData, s_RaycastBuffer);

		Transform panelRoot = transform;
		for (int i = 0; i < s_RaycastBuffer.Count; i++)
		{
			GameObject hit = s_RaycastBuffer[i].gameObject;
			if (hit == null)
				continue;

			Transform hitT = hit.transform;
			if (hitT == panelRoot || hitT.IsChildOf(panelRoot))
				return true;
		}

		return false;
	}

	private static bool IsAvailableCatalogDragActive()
	{
		MissionPrepModificationDragPayload payload = MissionPrepModificationDragContext.Current;
		if (!payload.HasItem)
			return false;

		return payload.SourceKind == MissionPrepModificationDragSourceKind.AvailableCatalog ||
		       payload.SourceKind == MissionPrepModificationDragSourceKind.AvailableWeapon ||
		       payload.SourceKind == MissionPrepModificationDragSourceKind.AvailableHelmet ||
		       payload.SourceKind == MissionPrepModificationDragSourceKind.AvailableBackpack;
	}

	private static bool ContainsScreenPoint(RectTransform _rect, Vector2 _screenPosition, Camera _eventCamera)
	{
		if (_rect == null || !_rect.gameObject.activeInHierarchy)
			return false;

		return RectTransformUtility.RectangleContainsScreenPoint(_rect, _screenPosition, _eventCamera);
	}

	private Camera ResolveEventCamera()
	{
		Canvas canvas = GetComponentInParent<Canvas>();
		if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
			return canvas.worldCamera;

		return null;
	}

	private static Vector2 ResolvePointerScreenPosition()
	{
		Mouse mouse = Mouse.current;
		if (mouse != null)
			return mouse.position.ReadValue();

		return new Vector2(-1f, -1f);
	}

	private void TryResolveReferences()
	{
		if (m_Coordinator == null)
			m_Coordinator = GetComponentInParent<MissionPrepLoadoutCoordinator>();
		if (m_Coordinator == null)
			m_Coordinator = FindAnyObjectByType<MissionPrepLoadoutCoordinator>();

		if (m_ButtonsRow == null)
		{
			Transform row = transform.Find("CategoryFilterRow");
			if (row == null)
				row = FindDeepChild(transform, "CategoryFilterRow");
			if (row != null)
				m_ButtonsRow = row as RectTransform;
		}

		if (m_ListZone == null)
		{
			Transform scroll = transform.Find("PrepAvailableEquipmentPanelScroll");
			if (scroll == null)
				scroll = FindDeepChild(transform, "PrepAvailableEquipmentPanelScroll");
			if (scroll == null)
				scroll = FindDeepChild(transform, "PrepAvailableScroll");
			if (scroll == null)
				scroll = FindDeepChild(transform, "Scroll View");
			if (scroll == null)
				scroll = FindDeepChild(transform, "AvailableEquipmentPanelScroll");
			if (scroll != null)
				m_ListZone = scroll as RectTransform;
		}

		if (m_HoldZone == null)
		{
			MissionPrepCollapsibleColumn column = GetComponent<MissionPrepCollapsibleColumn>();
			if (column != null && column.ContentRoot != null)
				m_HoldZone = column.ContentRoot;
			else
			{
				Transform content = transform.Find("ColumnContent");
				if (content == null)
					content = FindDeepChild(transform, "ColumnContent");
				if (content != null)
					m_HoldZone = content as RectTransform;
			}
		}
	}

	private static Transform FindDeepChild(Transform _root, string _name)
	{
		if (_root == null)
			return null;

		for (int i = 0; i < _root.childCount; i++)
		{
			Transform child = _root.GetChild(i);
			if (child != null && child.name == _name)
				return child;

			Transform nested = FindDeepChild(child, _name);
			if (nested != null)
				return nested;
		}

		return null;
	}
	#endregion
}

/// <summary>Pointer enter на кнопке категории — включает hover-preview (старт только с кнопок).</summary>
[DisallowMultipleComponent]
public sealed class MissionPrepAvailableEquipmentFilterButtonHook : MonoBehaviour, IPointerEnterHandler
{
	private MissionPrepAvailableEquipmentCategoryFilter m_Filter;
	private MissionPrepAvailableEquipmentFilterCategory m_Category;

	public void Bind(
		MissionPrepAvailableEquipmentCategoryFilter _filter,
		MissionPrepAvailableEquipmentFilterCategory _category)
	{
		m_Filter = _filter;
		m_Category = _category;
	}

	public void OnPointerEnter(PointerEventData eventData)
	{
		m_Filter?.NotifyCategoryButtonPointerEnter(m_Category);
	}
}
