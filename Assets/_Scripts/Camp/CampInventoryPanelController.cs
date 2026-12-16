using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class CampInventoryPanelController : MonoBehaviour
{
	#region Nested Types
	private enum CampInventoryViewMode
	{
		Unit = 0,
		Vehicle = 1
	}
	#endregion

	#region Serialized Fields
	[SerializeField] private GameProfileService m_ProfileService;
	[SerializeField] private GameDataCatalog m_Catalog;
	[SerializeField] private CampInventoryEditService m_EditService;
	[SerializeField] private CampRosterService m_Roster;
	[SerializeField] private bool m_BuildRuntimeUi = true;
	#endregion

	#region Private Fields
	private GameObject m_CanvasObject;
	private RectTransform m_EquipmentContent;
	private RectTransform m_BagContent;
	private RectTransform m_UnplacedContent;
	private RectTransform m_TransferRoot;
	private GameObject m_TooltipRoot;
	private TextMeshProUGUI m_TitleText;
	private TextMeshProUGUI m_StatusText;
	private TextMeshProUGUI m_TooltipText;
	private TextMeshProUGUI m_TransferTargetLabel;
	private TextMeshProUGUI m_ToggleVehicleLabel;
	private TextMeshProUGUI m_NextVehicleLabel;
	private TextMeshProUGUI m_TransferCycleLabel;
	private Button m_ToggleVehicleButton;
	private Button m_NextVehicleButton;
	private Button m_TransferCycleButton;
	private CampInventoryViewMode m_Mode = CampInventoryViewMode.Unit;
	private GameObject m_Unit;
	private CharacterInventory m_Inventory;
	private CharacterInventory m_SubscribedInventory;
	private GameObject m_Vehicle;
	private VehicleInventory m_VehicleInventory;
	private VehicleInventory m_SubscribedVehicleInventory;
	private bool m_UiBuilt;
	private bool m_IsOpen;
	private int m_BagRowCount;
	private int m_UnplacedRowCount;
	private int m_TransferTargetIndex;
	private readonly List<GameObject> m_TransferTargets = new List<GameObject>();
	private string m_ActionMessage = string.Empty;
	private GameObject m_DragGhost;
	private bool m_HasDragPayload;
	private int m_DragEndedFrame = -1;
	private CampInventoryDragKind m_DragKind;
	private int m_DragBagIndex;
	private EquipmentSlotType m_DragEquipmentSlot;
	private string m_DragUnplacedItemId;
	private string m_DragLabel;
	#endregion

	#region Public Properties
	public bool IsOpen => m_IsOpen;
	public bool IsUiBuilt => m_UiBuilt;
	public int BagRowCount => m_BagRowCount;
	public int UnplacedRowCount => m_UnplacedRowCount;
	public GameObject ShownUnit => m_Unit;
	public CharacterInventory ShownInventory => m_Inventory;
	public GameObject ShownVehicle => m_Vehicle;
	public VehicleInventory ShownVehicleInventory => m_VehicleInventory;
	public bool IsVehicleMode => m_Mode == CampInventoryViewMode.Vehicle;
	public string CurrentTooltipText => m_TooltipText != null ? m_TooltipText.text : string.Empty;
	public bool IsTooltipVisible => m_TooltipRoot != null && m_TooltipRoot.activeSelf;
	public GameObject TransferTarget => ResolveCurrentTransferTarget();
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		ResolveReferences();
		if (m_BuildRuntimeUi)
			BuildRuntimeUi();
	}

	private void Update()
	{
		if (m_HasDragPayload && m_DragEndedFrame >= 0 && Time.frameCount > m_DragEndedFrame + 1)
			ClearDragPayload();
	}

	private void OnDisable()
	{
		CancelDrag();
		HideTooltip();
	}

	private void OnDestroy()
	{
		Unsubscribe();
		CancelDrag();
	}
	#endregion

	#region Public Methods
	public void Configure(
		GameProfileService _profileService,
		GameDataCatalog _catalog,
		CampInventoryEditService _editService,
		CampRosterService _roster = null)
	{
		m_ProfileService = _profileService;
		m_Catalog = _catalog;
		m_EditService = _editService;
		m_Roster = _roster;
	}

	public bool Show(GameObject _unit)
	{
		if (_unit == null)
			return false;

		ResolveReferences();
		BuildRuntimeUi();
		if (m_CanvasObject == null)
			return false;

		Unsubscribe();
		CancelDrag();
		HideTooltip();
		m_Mode = CampInventoryViewMode.Unit;
		m_Unit = _unit;
		m_Inventory = _unit.GetComponentInChildren<CharacterInventory>(true);
		m_Vehicle = null;
		m_VehicleInventory = null;
		m_TransferTargetIndex = 0;
		if (m_Inventory != null)
		{
			m_Inventory.InventoryChanged += HandleInventoryChanged;
			m_SubscribedInventory = m_Inventory;
		}

		m_IsOpen = true;
		m_ActionMessage = string.Empty;
		m_CanvasObject.SetActive(true);
		Refresh();
		return true;
	}

	public bool ShowVehicle(GameObject _vehicle)
	{
		if (_vehicle == null)
			return false;

		ResolveReferences();
		BuildRuntimeUi();
		if (m_CanvasObject == null)
			return false;

		Unsubscribe();
		CancelDrag();
		HideTooltip();
		m_Mode = CampInventoryViewMode.Vehicle;
		m_Vehicle = _vehicle;
		m_VehicleInventory = _vehicle.GetComponentInChildren<VehicleInventory>(true);
		if (m_VehicleInventory != null)
		{
			m_VehicleInventory.SetExchangeModificationAllowed(true);
			m_VehicleInventory.InventoryChanged += HandleVehicleInventoryChanged;
			m_SubscribedVehicleInventory = m_VehicleInventory;
		}

		m_IsOpen = true;
		m_ActionMessage = string.Empty;
		m_CanvasObject.SetActive(true);
		Refresh();
		return true;
	}

	public void Hide()
	{
		Unsubscribe();
		CancelDrag();
		HideTooltip();
		m_Mode = CampInventoryViewMode.Unit;
		m_Unit = null;
		m_Inventory = null;
		m_Vehicle = null;
		m_VehicleInventory = null;
		m_IsOpen = false;
		m_ActionMessage = string.Empty;
		if (m_CanvasObject != null)
			m_CanvasObject.SetActive(false);
	}

	public void Refresh()
	{
		if (!m_UiBuilt)
			return;

		HideTooltip();
		UpdateTitle();

		if (m_Mode == CampInventoryViewMode.Vehicle)
		{
			RebuildVehicleEquipmentRows();
			RebuildVehicleBagRows();
		}
		else
		{
			RebuildUnitEquipmentRows();
			RebuildUnitBagRows();
		}

		RebuildUnplacedRows();
		UpdateStatusText();
		RefreshModeButtons();
		UpdateTransferUi();
	}

	public bool EquipBagItem(int _bagIndex)
	{
		if (!TryGetEditService(out string unavailableMessage))
		{
			ApplyActionResult(false, unavailableMessage);
			return false;
		}

		bool changed;
		string message;
		if (m_Mode == CampInventoryViewMode.Vehicle)
			changed = m_EditService.TryEquipVehicleBagItem(m_Vehicle, _bagIndex, EquipmentSlotType.None, true, out message);
		else
			changed = m_EditService.TryEquipBagItem(m_Unit, _bagIndex, out message);

		ApplyActionResult(changed, message);
		return changed;
	}

	public bool EquipBagItemToSlot(int _bagIndex, EquipmentSlotType _slot)
	{
		if (!TryGetEditService(out string unavailableMessage))
		{
			ApplyActionResult(false, unavailableMessage);
			return false;
		}

		bool changed;
		string message;
		if (m_Mode == CampInventoryViewMode.Vehicle)
			changed = m_EditService.TryEquipVehicleBagItem(m_Vehicle, _bagIndex, _slot, false, out message);
		else
			changed = m_EditService.TryEquipBagItemToSlot(m_Unit, _bagIndex, _slot, out message);

		ApplyActionResult(changed, message);
		return changed;
	}

	public bool UnequipSlotToBag(EquipmentSlotType _slot)
	{
		if (!TryGetEditService(out string unavailableMessage))
		{
			ApplyActionResult(false, unavailableMessage);
			return false;
		}

		bool changed;
		string message;
		if (m_Mode == CampInventoryViewMode.Vehicle)
			changed = m_EditService.TryUnequipVehicleSlotToBag(m_Vehicle, _slot, out message);
		else
			changed = m_EditService.TryUnequipSlotToBag(m_Unit, _slot, out message);

		ApplyActionResult(changed, message);
		return changed;
	}

	public bool MoveBagItemToUnplaced(int _bagIndex)
	{
		if (!TryGetEditService(out string unavailableMessage))
		{
			ApplyActionResult(false, unavailableMessage);
			return false;
		}

		bool changed;
		string message;
		if (m_Mode == CampInventoryViewMode.Vehicle)
			changed = m_EditService.TryMoveVehicleBagItemToUnplaced(m_Vehicle, _bagIndex, out message);
		else
			changed = m_EditService.TryMoveBagItemToUnplaced(m_Unit, _bagIndex, out message);

		ApplyActionResult(changed, message);
		return changed;
	}

	public bool MoveEquipmentToUnplaced(EquipmentSlotType _slot)
	{
		if (!TryGetEditService(out string unavailableMessage))
		{
			ApplyActionResult(false, unavailableMessage);
			return false;
		}

		bool changed;
		string message;
		if (m_Mode == CampInventoryViewMode.Vehicle)
			changed = m_EditService.TryMoveVehicleEquipmentToUnplaced(m_Vehicle, _slot, out message);
		else
			changed = m_EditService.TryMoveEquipmentToUnplaced(m_Unit, _slot, out message);

		ApplyActionResult(changed, message);
		return changed;
	}

	public bool ReturnUnplacedItemToBag(string _itemInstanceId)
	{
		if (!TryGetEditService(out string unavailableMessage))
		{
			ApplyActionResult(false, unavailableMessage);
			return false;
		}

		bool changed;
		string message;
		if (m_Mode == CampInventoryViewMode.Vehicle)
			changed = m_EditService.TryReturnUnplacedToVehicleBag(m_Vehicle, _itemInstanceId, out message);
		else
			changed = m_EditService.TryReturnUnplacedToBag(m_Unit, _itemInstanceId, out message);

		ApplyActionResult(changed, message);
		return changed;
	}

	public bool ReturnUnplacedItemToSlot(string _itemInstanceId, EquipmentSlotType _slot)
	{
		if (!TryGetEditService(out string unavailableMessage))
		{
			ApplyActionResult(false, unavailableMessage);
			return false;
		}

		bool changed;
		string message;
		if (m_Mode == CampInventoryViewMode.Vehicle)
			changed = m_EditService.TryReturnUnplacedToVehicleSlot(m_Vehicle, _itemInstanceId, _slot, out message);
		else
			changed = m_EditService.TryReturnUnplacedToSlot(m_Unit, _itemInstanceId, _slot, out message);

		ApplyActionResult(changed, message);
		return changed;
	}

	public bool TransferBagItemToTarget(int _bagIndex)
	{
		if (m_Mode == CampInventoryViewMode.Vehicle)
		{
			ApplyActionResult(false, "Передача недоступна для техники.");
			return false;
		}
		if (!TryGetEditService(out string unavailableMessage))
		{
			ApplyActionResult(false, unavailableMessage);
			return false;
		}

		GameObject target = ResolveCurrentTransferTarget();
		if (target == null)
		{
			ApplyActionResult(false, "Нет другого юнита для передачи.");
			return false;
		}

		bool changed = m_EditService.TryTransferBagItemToUnit(m_Unit, target, _bagIndex, out string message);
		ApplyActionResult(changed, message);
		return changed;
	}

	public bool TransferEquipmentToTarget(EquipmentSlotType _slot)
	{
		if (m_Mode == CampInventoryViewMode.Vehicle)
		{
			ApplyActionResult(false, "Передача недоступна для техники.");
			return false;
		}
		if (!TryGetEditService(out string unavailableMessage))
		{
			ApplyActionResult(false, unavailableMessage);
			return false;
		}

		GameObject target = ResolveCurrentTransferTarget();
		if (target == null)
		{
			ApplyActionResult(false, "Нет другого юнита для передачи.");
			return false;
		}

		bool changed = m_EditService.TryTransferEquipmentToUnit(m_Unit, target, _slot, out string message);
		ApplyActionResult(changed, message);
		return changed;
	}

	public void CycleTransferTarget()
	{
		RebuildTransferTargets();
		if (m_TransferTargets.Count == 0)
		{
			m_TransferTargetIndex = -1;
			UpdateTransferUi();
			return;
		}

		m_TransferTargetIndex = m_TransferTargetIndex < 0
			? 0
			: (m_TransferTargetIndex + 1) % m_TransferTargets.Count;
		UpdateTransferUi();
	}

	public void ToggleVehicleMode()
	{
		if (m_Mode == CampInventoryViewMode.Vehicle)
		{
			if (m_Unit != null)
				Show(m_Unit);
			else
				ApplyActionResult(false, "Нет выбранного юнита для возврата.");
			return;
		}

		ResolveReferences();
		if (m_Roster == null || m_Roster.Vehicles.Count == 0)
		{
			ApplyActionResult(false, "В лагере нет техники.");
			return;
		}

		for (int i = 0; i < m_Roster.Vehicles.Count; i++)
		{
			if (m_Roster.Vehicles[i] != null)
			{
				ShowVehicle(m_Roster.Vehicles[i]);
				return;
			}
		}

		ApplyActionResult(false, "В лагере нет техники.");
	}

	public void NextVehicleMode()
	{
		if (m_Mode != CampInventoryViewMode.Vehicle)
			return;
		ResolveReferences();
		if (m_Roster == null || m_Roster.Vehicles.Count == 0)
			return;

		int currentIndex = -1;
		for (int i = 0; i < m_Roster.Vehicles.Count; i++)
		{
			if (m_Roster.Vehicles[i] == m_Vehicle)
			{
				currentIndex = i;
				break;
			}
		}

		for (int step = 1; step <= m_Roster.Vehicles.Count; step++)
		{
			int nextIndex = ((currentIndex < 0 ? -1 : currentIndex) + step + m_Roster.Vehicles.Count) % m_Roster.Vehicles.Count;
			GameObject candidate = m_Roster.Vehicles[nextIndex];
			if (candidate != null)
			{
				ShowVehicle(candidate);
				return;
			}
		}
	}

	public void ShowTooltip(string _text, Vector2 _screenPosition)
	{
		if (m_TooltipRoot == null || string.IsNullOrWhiteSpace(_text))
			return;

		if (m_TooltipText != null)
			m_TooltipText.text = _text;
		m_TooltipRoot.SetActive(true);
		m_TooltipRoot.transform.SetAsLastSibling();
		UpdateTooltipPosition(_screenPosition);
	}

	public void HideTooltip()
	{
		if (m_TooltipRoot != null)
			m_TooltipRoot.SetActive(false);
	}

	public void BuildRuntimeUi()
	{
		if (m_UiBuilt || !m_BuildRuntimeUi)
			return;

		EnsureEventSystem();

		m_CanvasObject = new GameObject("CampInventoryCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
		m_CanvasObject.transform.SetParent(transform, false);
		Canvas canvas = m_CanvasObject.GetComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = 121;
		CanvasScaler scaler = m_CanvasObject.GetComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1920f, 1080f);
		scaler.matchWidthOrHeight = 0.5f;

		RectTransform panel = CreateUiObject("Panel", m_CanvasObject.transform);
		Stretch(panel, new Vector2(0.02f, 0.04f), new Vector2(0.72f, 0.96f), Vector2.zero, Vector2.zero);
		Image panelImage = panel.gameObject.AddComponent<Image>();
		panelImage.color = new Color(0.07f, 0.08f, 0.07f, 0.96f);

		m_TitleText = CreateText(panel, "Title", "Инвентарь", 28f, TextAlignmentOptions.Left, Color.white);
		RectTransform titleRect = m_TitleText.rectTransform;
		titleRect.anchorMin = new Vector2(0f, 1f);
		titleRect.anchorMax = new Vector2(0.65f, 1f);
		titleRect.pivot = new Vector2(0.5f, 1f);
		titleRect.anchoredPosition = new Vector2(0f, -10f);
		titleRect.sizeDelta = new Vector2(-24f, 40f);

		m_ToggleVehicleButton = CreateSmallButton(panel, "ToggleVehicleButton", "Инвентарь техники", out m_ToggleVehicleLabel);
		RectTransform toggleRect = m_ToggleVehicleButton.GetComponent<RectTransform>();
		toggleRect.anchorMin = new Vector2(0.66f, 1f);
		toggleRect.anchorMax = new Vector2(0.83f, 1f);
		toggleRect.pivot = new Vector2(0.5f, 1f);
		toggleRect.anchoredPosition = new Vector2(0f, -14f);
		toggleRect.sizeDelta = new Vector2(-4f, 36f);
		m_ToggleVehicleButton.onClick.AddListener(HandleToggleVehicleClicked);

		m_NextVehicleButton = CreateSmallButton(panel, "NextVehicleButton", "Следующая машина", out m_NextVehicleLabel);
		RectTransform nextRect = m_NextVehicleButton.GetComponent<RectTransform>();
		nextRect.anchorMin = new Vector2(0.83f, 1f);
		nextRect.anchorMax = new Vector2(0.995f, 1f);
		nextRect.pivot = new Vector2(0.5f, 1f);
		nextRect.anchoredPosition = new Vector2(0f, -14f);
		nextRect.sizeDelta = new Vector2(-4f, 36f);
		m_NextVehicleButton.onClick.AddListener(HandleNextVehicleClicked);

		TextMeshProUGUI equipmentHeader = CreateText(panel, "EquipmentHeader", "Экипировка — клик: в сумку", 20f, TextAlignmentOptions.Left, Color.white);
		RectTransform equipmentHeaderRect = equipmentHeader.rectTransform;
		equipmentHeaderRect.anchorMin = new Vector2(0f, 1f);
		equipmentHeaderRect.anchorMax = new Vector2(0.5f, 1f);
		equipmentHeaderRect.pivot = new Vector2(0.5f, 1f);
		equipmentHeaderRect.anchoredPosition = new Vector2(0f, -58f);
		equipmentHeaderRect.sizeDelta = new Vector2(-24f, 30f);

		m_EquipmentContent = CreateScrollView(
			panel, "EquipmentScroll", new Vector2(0f, 0.72f), new Vector2(0.5f, 1f),
			new Vector2(12f, 0f), new Vector2(-6f, -92f), out _);

		TextMeshProUGUI bagHeader = CreateText(panel, "BagHeader", "Сумка — клик: экипировать", 20f, TextAlignmentOptions.Left, Color.white);
		RectTransform bagHeaderRect = bagHeader.rectTransform;
		bagHeaderRect.anchorMin = new Vector2(0f, 0.72f);
		bagHeaderRect.anchorMax = new Vector2(0.5f, 0.72f);
		bagHeaderRect.pivot = new Vector2(0.5f, 1f);
		bagHeaderRect.anchoredPosition = new Vector2(0f, -2f);
		bagHeaderRect.sizeDelta = new Vector2(-18f, 28f);

		m_BagContent = CreateScrollView(
			panel, "BagScroll", new Vector2(0f, 0f), new Vector2(0.5f, 0.68f),
			new Vector2(12f, 42f), new Vector2(-6f, 0f), out RectTransform bagRoot);
		AddDropSurface(bagRoot, CampInventoryDropKind.Bag, EquipmentSlotType.None);

		TextMeshProUGUI arsenalHeader = CreateText(panel, "ArsenalHeader", "Арсенал (не размещено)", 22f, TextAlignmentOptions.Left, Color.white);
		RectTransform arsenalHeaderRect = arsenalHeader.rectTransform;
		arsenalHeaderRect.anchorMin = new Vector2(0.5f, 1f);
		arsenalHeaderRect.anchorMax = new Vector2(1f, 1f);
		arsenalHeaderRect.pivot = new Vector2(0.5f, 1f);
		arsenalHeaderRect.anchoredPosition = new Vector2(0f, -58f);
		arsenalHeaderRect.sizeDelta = new Vector2(-24f, 30f);

		TextMeshProUGUI arsenalHint = CreateText(
			panel, "ArsenalHint", "Клик — вернуть в инвентарь. Сюда можно перетащить вещи.", 15f,
			TextAlignmentOptions.Left, new Color(0.72f, 0.78f, 0.68f, 1f));
		RectTransform arsenalHintRect = arsenalHint.rectTransform;
		arsenalHintRect.anchorMin = new Vector2(0.5f, 1f);
		arsenalHintRect.anchorMax = new Vector2(1f, 1f);
		arsenalHintRect.pivot = new Vector2(0.5f, 1f);
		arsenalHintRect.anchoredPosition = new Vector2(0f, -88f);
		arsenalHintRect.sizeDelta = new Vector2(-24f, 26f);

		m_UnplacedContent = CreateScrollView(
			panel, "ArsenalScroll", new Vector2(0.5f, 0.42f), new Vector2(1f, 1f),
			new Vector2(12f, 0f), new Vector2(-12f, -120f), out RectTransform arsenalRoot);
		AddDropSurface(arsenalRoot, CampInventoryDropKind.Unplaced, EquipmentSlotType.None);

		TextMeshProUGUI transferHeader = CreateText(panel, "TransferHeader", "Передача юниту", 20f, TextAlignmentOptions.Left, Color.white);
		RectTransform transferHeaderRect = transferHeader.rectTransform;
		transferHeaderRect.anchorMin = new Vector2(0.5f, 0.42f);
		transferHeaderRect.anchorMax = new Vector2(1f, 0.42f);
		transferHeaderRect.pivot = new Vector2(0.5f, 1f);
		transferHeaderRect.anchoredPosition = new Vector2(0f, -4f);
		transferHeaderRect.sizeDelta = new Vector2(-24f, 28f);

		m_TransferRoot = CreateUiObject("TransferSurface", panel);
		Stretch(m_TransferRoot, new Vector2(0.5f, 0.08f), new Vector2(1f, 0.40f), new Vector2(12f, 0f), new Vector2(-12f, 0f));
		Image transferImage = m_TransferRoot.gameObject.AddComponent<Image>();
		transferImage.color = new Color(0.1f, 0.12f, 0.1f, 0.95f);
		transferImage.raycastTarget = true;
		CampInventoryDropZone transferZone = m_TransferRoot.gameObject.AddComponent<CampInventoryDropZone>();
		transferZone.Configure(this, CampInventoryDropKind.TransferTarget, EquipmentSlotType.None);

		m_TransferTargetLabel = CreateText(m_TransferRoot, "TargetLabel", string.Empty, 17f, TextAlignmentOptions.TopLeft, new Color(0.92f, 0.94f, 0.9f, 1f));
		Stretch(m_TransferTargetLabel.rectTransform, new Vector2(0f, 0.36f), Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, -8f));
		m_TransferTargetLabel.enableWordWrapping = true;

		m_TransferCycleButton = CreateSmallButton(m_TransferRoot, "CycleTargetButton", "Сменить юнита", out m_TransferCycleLabel);
		RectTransform cycleRect = m_TransferCycleButton.GetComponent<RectTransform>();
		cycleRect.anchorMin = new Vector2(0.05f, 0f);
		cycleRect.anchorMax = new Vector2(0.95f, 0f);
		cycleRect.pivot = new Vector2(0.5f, 0f);
		cycleRect.anchoredPosition = new Vector2(0f, 10f);
		cycleRect.sizeDelta = new Vector2(0f, 34f);
		m_TransferCycleButton.onClick.AddListener(HandleCycleTransferClicked);

		m_StatusText = CreateText(panel, "Status", string.Empty, 17f, TextAlignmentOptions.BottomLeft, new Color(0.8f, 0.86f, 0.72f, 1f));
		RectTransform statusRect = m_StatusText.rectTransform;
		statusRect.anchorMin = new Vector2(0f, 0f);
		statusRect.anchorMax = new Vector2(1f, 0f);
		statusRect.pivot = new Vector2(0.5f, 0f);
		statusRect.offsetMin = new Vector2(14f, 8f);
		statusRect.offsetMax = new Vector2(-14f, 38f);

		RectTransform tooltip = CreateUiObject("Tooltip", m_CanvasObject.transform);
		tooltip.anchorMin = Vector2.zero;
		tooltip.anchorMax = Vector2.zero;
		tooltip.pivot = Vector2.zero;
		tooltip.sizeDelta = new Vector2(440f, 130f);
		Image tooltipBackground = tooltip.gameObject.AddComponent<Image>();
		tooltipBackground.color = new Color(0.06f, 0.07f, 0.06f, 0.96f);
		tooltipBackground.raycastTarget = false;
		m_TooltipText = CreateText(tooltip, "TooltipText", string.Empty, 15f, TextAlignmentOptions.TopLeft, new Color(0.94f, 0.95f, 0.9f, 1f));
		Stretch(m_TooltipText.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 8f), new Vector2(-10f, -8f));
		m_TooltipText.enableWordWrapping = true;
		m_TooltipRoot = tooltip.gameObject;
		m_TooltipRoot.SetActive(false);

		m_UiBuilt = true;
		m_CanvasObject.SetActive(false);
	}
	#endregion

	#region Drag And Drop
	public void BeginRowDrag(CampInventoryRowView _row)
	{
		if (_row == null || (m_Mode == CampInventoryViewMode.Vehicle ? m_Vehicle == null : m_Unit == null))
			return;

		m_HasDragPayload = true;
		m_DragEndedFrame = -1;
		m_DragKind = _row.Kind;
		m_DragBagIndex = _row.BagIndex;
		m_DragEquipmentSlot = _row.EquipmentSlot;
		m_DragUnplacedItemId = _row.UnplacedItemId;
		m_DragLabel = _row.Label;
		CreateDragGhost();
	}

	public void UpdateDragGhost(Vector2 _screenPosition)
	{
		if (m_DragGhost == null || m_CanvasObject == null)
			return;

		RectTransform canvasRect = m_CanvasObject.GetComponent<RectTransform>();
		RectTransform ghostRect = m_DragGhost.GetComponent<RectTransform>();
		if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, _screenPosition, null, out Vector2 localPoint))
			ghostRect.anchoredPosition = localPoint + new Vector2(18f, -18f);
	}

	public void OnRowDragEnded()
	{
		DestroyDragGhost();
		if (m_HasDragPayload)
			m_DragEndedFrame = Time.frameCount;
	}

	public void HandleRowClicked(CampInventoryRowView _row)
	{
		if (_row == null)
			return;

		switch (_row.Kind)
		{
			case CampInventoryDragKind.Equipment:
				UnequipSlotToBag(_row.EquipmentSlot);
				break;
			case CampInventoryDragKind.Bag:
				EquipBagItem(_row.BagIndex);
				break;
			case CampInventoryDragKind.Unplaced:
				ReturnUnplacedItemToBag(_row.UnplacedItemId);
				break;
		}
	}

	public void HandleDrop(CampInventoryDropZone _zone)
	{
		if (_zone == null)
			return;
		if (!m_HasDragPayload)
		{
			ApplyActionResult(false, "Нет перетаскиваемого предмета.");
			return;
		}

		CampInventoryDragKind sourceKind = m_DragKind;
		int sourceBagIndex = m_DragBagIndex;
		EquipmentSlotType sourceSlot = m_DragEquipmentSlot;
		string sourceUnplacedId = m_DragUnplacedItemId;
		ClearDragPayload();
		DestroyDragGhost();

		switch (_zone.Kind)
		{
			case CampInventoryDropKind.Equipment:
				if (sourceKind == CampInventoryDragKind.Bag)
					EquipBagItemToSlot(sourceBagIndex, _zone.EquipmentSlot);
				else if (sourceKind == CampInventoryDragKind.Unplaced)
					ReturnUnplacedItemToSlot(sourceUnplacedId, _zone.EquipmentSlot);
				else if (sourceKind == CampInventoryDragKind.Equipment)
					ApplyActionResult(false, "Предметы экипировки нельзя перетаскивать между слотами.");
				else
					ApplyActionResult(false, "Перетащите предмет из сумки или арсенала.");
				break;
			case CampInventoryDropKind.Bag:
				if (sourceKind == CampInventoryDragKind.Equipment)
					UnequipSlotToBag(sourceSlot);
				else if (sourceKind == CampInventoryDragKind.Unplaced)
					ReturnUnplacedItemToBag(sourceUnplacedId);
				else if (sourceKind == CampInventoryDragKind.Bag)
					ApplyActionResult(false, "Предмет уже находится в сумке.");
				else
					ApplyActionResult(false, "Перетащите предмет из слота или арсенала.");
				break;
			case CampInventoryDropKind.Unplaced:
				if (sourceKind == CampInventoryDragKind.Bag)
					MoveBagItemToUnplaced(sourceBagIndex);
				else if (sourceKind == CampInventoryDragKind.Equipment)
					MoveEquipmentToUnplaced(sourceSlot);
				else if (sourceKind == CampInventoryDragKind.Unplaced)
					ApplyActionResult(false, "Предмет уже находится в арсенале.");
				else
					ApplyActionResult(false, "Перетащите предмет из сумки или слота.");
				break;
			case CampInventoryDropKind.TransferTarget:
				if (sourceKind == CampInventoryDragKind.Bag)
					TransferBagItemToTarget(sourceBagIndex);
				else if (sourceKind == CampInventoryDragKind.Equipment)
					TransferEquipmentToTarget(sourceSlot);
				else
					ApplyActionResult(false, "Передать можно только предмет из сумки или слота экипировки.");
				break;
		}
	}

	private void CreateDragGhost()
	{
		DestroyDragGhost();
		if (m_CanvasObject == null)
			return;

		RectTransform ghost = CreateUiObject("CampInventoryDragGhost", m_CanvasObject.transform);
		ghost.anchorMin = new Vector2(0.5f, 0.5f);
		ghost.anchorMax = new Vector2(0.5f, 0.5f);
		ghost.pivot = new Vector2(0f, 1f);
		ghost.sizeDelta = new Vector2(420f, 36f);
		Image background = ghost.gameObject.AddComponent<Image>();
		background.color = new Color(0.15f, 0.2f, 0.15f, 0.94f);
		background.raycastTarget = false;

		TextMeshProUGUI label = CreateText(ghost, "Label", "Перетаскивание: " + (m_DragLabel ?? "предмет"), 17f, TextAlignmentOptions.Left, Color.white);
		Stretch(label.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, 0f));
		label.enableWordWrapping = false;
		ghost.SetAsLastSibling();
		m_DragGhost = ghost.gameObject;
	}

	private void DestroyDragGhost()
	{
		if (m_DragGhost == null)
			return;

		if (Application.isPlaying)
			Destroy(m_DragGhost);
		else
			DestroyImmediate(m_DragGhost);
		m_DragGhost = null;
	}

	private void ClearDragPayload()
	{
		m_HasDragPayload = false;
		m_DragEndedFrame = -1;
		m_DragKind = CampInventoryDragKind.None;
		m_DragBagIndex = -1;
		m_DragEquipmentSlot = EquipmentSlotType.None;
		m_DragUnplacedItemId = null;
		m_DragLabel = null;
	}

	private void CancelDrag()
	{
		DestroyDragGhost();
		ClearDragPayload();
	}
	#endregion

	#region Refresh
	private void UpdateTitle()
	{
		if (m_TitleText == null)
			return;

		if (m_Mode == CampInventoryViewMode.Vehicle)
		{
			string vehicleName = m_Vehicle != null ? m_Vehicle.name : "—";
			m_TitleText.text = $"Техника: {vehicleName}";
			return;
		}

		UnitRosterDisplayState roster = m_Unit != null
			? m_Unit.GetComponentInChildren<UnitRosterDisplayState>(true)
			: null;
		string name = roster != null && !string.IsNullOrWhiteSpace(roster.DisplayName)
			? roster.DisplayName
			: (m_Unit != null ? m_Unit.name : "—");
		m_TitleText.text = $"Инвентарь: {name}";
	}

	private void RebuildUnitEquipmentRows()
	{
		ClearChildren(m_EquipmentContent);
		if (m_Inventory == null)
			return;

		const string hint = "Клик — снять в сумку; перетащите в арсенал, сумку или на цель передачи.";
		AddEquipmentRow(EquipmentSlotType.MainHand, "Основное оружие", m_Inventory.MainHandEquipment, hint);
		AddEquipmentRow(EquipmentSlotType.Head, "Голова", m_Inventory.HeadEquipment, hint);
		AddEquipmentRow(EquipmentSlotType.Back, "Спина", m_Inventory.BackEquipment, hint);
	}

	private void RebuildVehicleEquipmentRows()
	{
		ClearChildren(m_EquipmentContent);
		if (m_VehicleInventory == null)
			return;

		const string hint = "Клик — снять в багаж техники; перетащите в арсенал или багаж.";
		AddEquipmentRow(EquipmentSlotType.MainHand, "Орудие", m_VehicleInventory.TurretWeapon, hint);
		AddEquipmentRow(EquipmentSlotType.Head, "Лобовой щит", m_VehicleInventory.FrontalShield, hint);
		AddEquipmentRow(EquipmentSlotType.Back, "Круговой щит", m_VehicleInventory.SurroundShield, hint);
	}

	private void AddEquipmentRow(EquipmentSlotType _slotType, string _label, InventorySlotRuntimeData _slot, string _hint)
	{
		string label = _slot.IsEmpty
			? $"{_label}: — пусто —"
			: $"{_label}: {DescribeSlot(_slot)}";
		RectTransform row = CreateRow(m_EquipmentContent, label, out _);
		var rowView = row.gameObject.AddComponent<CampInventoryRowView>();
		rowView.Configure(this, CampInventoryDragKind.Equipment, -1, _slotType, null, label, !_slot.IsEmpty, BuildSlotTooltip(_slot, _hint));
		var dropZone = row.gameObject.AddComponent<CampInventoryDropZone>();
		dropZone.Configure(this, CampInventoryDropKind.Equipment, _slotType);
	}

	private void RebuildUnitBagRows()
	{
		if (m_Inventory == null)
		{
			ClearChildren(m_BagContent);
			m_BagRowCount = 0;
			return;
		}

		RebuildBagRowsInternal(m_Inventory.BagItems, "Клик — экипировать; перетащите в слот, арсенал или на цель передачи.");
	}

	private void RebuildVehicleBagRows()
	{
		if (m_VehicleInventory == null)
		{
			ClearChildren(m_BagContent);
			m_BagRowCount = 0;
			return;
		}

		RebuildBagRowsInternal(m_VehicleInventory.BagItems, "Клик — установить на технику; перетащите в слот или арсенал.");
	}

	private void RebuildBagRowsInternal(IReadOnlyList<InventorySlotRuntimeData> _bag, string _hint)
	{
		ClearChildren(m_BagContent);
		m_BagRowCount = 0;
		if (_bag != null)
		{
			for (int i = 0; i < _bag.Count; i++)
			{
				InventorySlotRuntimeData slot = _bag[i];
				string label = $"{i + 1:00}. {DescribeSlot(slot)}";
				RectTransform row = CreateRow(m_BagContent, label, out _);
				var rowView = row.gameObject.AddComponent<CampInventoryRowView>();
				rowView.Configure(this, CampInventoryDragKind.Bag, i, EquipmentSlotType.None, null, label, true, BuildSlotTooltip(slot, _hint));
				m_BagRowCount++;
			}
		}

		if (m_BagRowCount == 0)
		{
			RectTransform emptyRow = CreateRow(m_BagContent, "Сумка пуста", out _);
			var emptyView = emptyRow.gameObject.AddComponent<CampInventoryRowView>();
			emptyView.Configure(this, CampInventoryDragKind.None, -1, EquipmentSlotType.None, null, "Сумка пуста", false, "В этой области пока нет предметов.");
		}
	}

	private void RebuildUnplacedRows()
	{
		ClearChildren(m_UnplacedContent);
		m_UnplacedRowCount = 0;
		ProfileSaveData profile = ResolveActiveProfile();
		List<ItemInstanceData> unplaced = profile != null ? profile.unplacedItems : null;
		if (unplaced != null)
		{
			var serializer = new ProfileItemStateSerializer(ResolveCatalog());
			for (int i = 0; i < unplaced.Count; i++)
			{
				ItemInstanceData item = unplaced[i];
				if (item == null)
					continue;

				string itemId = item.itemInstanceId;
				string label;
				string tooltip;
				if (serializer.TryRestoreSlot(item, out InventorySlotRuntimeData slot, true))
				{
					label = $"{m_UnplacedRowCount + 1:00}. {DescribeSlot(slot)}";
					tooltip = BuildSlotTooltip(slot, "Клик — вернуть в инвентарь; перетащите в слот или сумку.");
				}
				else
				{
					label = $"{m_UnplacedRowCount + 1:00}. {item.definitionId} (не найден в каталоге)";
					tooltip = "Предмет отсутствует в каталоге данных и не может быть возвращён до восстановления.";
				}

				RectTransform row = CreateRow(m_UnplacedContent, label, out _);
				var rowView = row.gameObject.AddComponent<CampInventoryRowView>();
				rowView.Configure(
					this,
					CampInventoryDragKind.Unplaced,
					-1,
					EquipmentSlotType.None,
					itemId,
					label,
					!string.IsNullOrWhiteSpace(itemId),
					tooltip);
				m_UnplacedRowCount++;
			}
		}

		if (m_UnplacedRowCount == 0)
		{
			RectTransform emptyRow = CreateRow(m_UnplacedContent, "Арсенал пуст", out _);
			var emptyView = emptyRow.gameObject.AddComponent<CampInventoryRowView>();
			emptyView.Configure(this, CampInventoryDragKind.None, -1, EquipmentSlotType.None, null, "Арсенал пуст", false, "Сюда попадают предметы, заменённые в шаблоне или убранные из инвентаря.");
		}
	}

	private void UpdateStatusText()
	{
		if (m_StatusText == null)
			return;

		string weight;
		if (m_Mode == CampInventoryViewMode.Vehicle)
		{
			weight = m_VehicleInventory != null
				? $"Вес техники: {m_VehicleInventory.CargoWeightKg:F1} / {m_VehicleInventory.MaxCargoWeightKg:F1} кг"
				: "У машины нет VehicleInventory.";
			if (m_VehicleInventory != null && m_VehicleInventory.IsBagOverweight)
				weight += " (перегруз)";
		}
		else
		{
			weight = m_Inventory != null
				? $"Вес: {m_Inventory.CargoWeightKg:F1} / {m_Inventory.MaxBagWeightKg:F1} кг"
				: "У юнита нет CharacterInventory.";
			if (m_Inventory != null && m_Inventory.IsBagOverweight)
				weight += " (перегруз)";
		}

		m_StatusText.text = string.IsNullOrWhiteSpace(m_ActionMessage)
			? weight
			: weight + "   |   " + m_ActionMessage;
	}

	private void RefreshModeButtons()
	{
		ResolveReferences();
		bool vehicle = m_Mode == CampInventoryViewMode.Vehicle;
		if (m_ToggleVehicleLabel != null)
			m_ToggleVehicleLabel.text = vehicle ? "К инвентарю юнита" : "Инвентарь техники";
		if (m_ToggleVehicleButton != null)
			m_ToggleVehicleButton.interactable = vehicle
				? m_Unit != null
				: m_Roster != null && m_Roster.Vehicles.Count > 0;
		if (m_NextVehicleButton != null)
			m_NextVehicleButton.interactable = vehicle && m_Roster != null && m_Roster.Vehicles.Count > 1;
		if (m_NextVehicleLabel != null)
		{
			int count = m_Roster != null ? m_Roster.Vehicles.Count : 0;
			int index = vehicle ? FindVehicleIndex() : -1;
			m_NextVehicleLabel.text = vehicle && index >= 0
				? $"Машина {index + 1}/{count}"
				: "Следующая машина";
		}
	}

	private int FindVehicleIndex()
	{
		if (m_Roster == null || m_Vehicle == null)
			return -1;
		for (int i = 0; i < m_Roster.Vehicles.Count; i++)
		{
			if (m_Roster.Vehicles[i] == m_Vehicle)
				return i;
		}
		return -1;
	}

	private void UpdateTransferUi()
	{
		bool unitMode = m_Mode == CampInventoryViewMode.Unit;
		if (m_TransferRoot != null)
			m_TransferRoot.gameObject.SetActive(unitMode);
		if (!unitMode)
			return;

		RebuildTransferTargets();
		GameObject target = ResolveCurrentTransferTarget();
		if (m_TransferTargetLabel != null)
		{
			m_TransferTargetLabel.text = target == null
				? "Нет другого юнита для передачи."
				: $"Цель: <b>{GetUnitDisplayName(target)}</b>\nПеретащите предмет сюда или смените цель.";
		}
		if (m_TransferCycleButton != null)
			m_TransferCycleButton.interactable = m_TransferTargets.Count > 0;
	}

	private void RebuildTransferTargets()
	{
		m_TransferTargets.Clear();
		ResolveReferences();
		if (m_Roster == null)
		{
			m_TransferTargetIndex = -1;
			return;
		}

		IReadOnlyList<GameObject> units = m_Roster.Units;
		for (int i = 0; i < units.Count; i++)
		{
			GameObject unit = units[i];
			if (unit != null && unit != m_Unit)
				m_TransferTargets.Add(unit);
		}

		if (m_TransferTargets.Count == 0)
		{
			m_TransferTargetIndex = -1;
			return;
		}
		if (m_TransferTargetIndex < 0 || m_TransferTargetIndex >= m_TransferTargets.Count)
			m_TransferTargetIndex = 0;
	}

	private GameObject ResolveCurrentTransferTarget()
	{
		RebuildTransferTargets();
		if (m_TransferTargets.Count == 0 || m_TransferTargetIndex < 0 || m_TransferTargetIndex >= m_TransferTargets.Count)
			return null;
		return m_TransferTargets[m_TransferTargetIndex];
	}

	private void ApplyActionResult(bool _changed, string _message)
	{
		m_ActionMessage = _message ?? string.Empty;
		if (_changed)
			Refresh();
		else
			UpdateStatusText();
	}

	private static string DescribeSlot(InventorySlotRuntimeData _slot)
	{
		if (_slot.IsEmpty)
			return "—";
		if (_slot.Definition == null)
			return string.IsNullOrWhiteSpace(_slot.DisplayName) ? "Предмет" : _slot.DisplayName;

		string name = _slot.Definition.GetLocalizedDisplayName();
		ItemInstanceState state = _slot.InstanceState;
		if (state == null)
			return name;

		if (state.WeaponState != null)
		{
			WeaponRuntimeState weapon = state.WeaponState;
			int capacity = weapon.CurrentMagazine != null && weapon.CurrentMagazine.Definition != null
				? weapon.CurrentMagazine.Definition.Capacity
				: 0;
			return $"{name} ({weapon.CurrentAmmoCount}/{capacity}{(weapon.HasRoundInChamber ? ", патрон в патроннике" : string.Empty)})";
		}
		if (state.MagazineState != null)
			return $"{name} ({state.MagazineState.CurrentAmmoCount})";
		if (state.AmmoContainerState != null)
			return $"{name} ({state.AmmoContainerState.CurrentAmmoCount})";
		if (state.MedkitState != null)
			return $"{name} ({state.MedkitState.CurrentResourcePoints})";
		if (state.RocketLauncherState != null)
			return $"{name} ({(state.RocketLauncherState.IsLoaded ? "заряжен" : "пуст")})";

		return name;
	}

	private static string BuildSlotTooltip(InventorySlotRuntimeData _slot, string _hint)
	{
		if (_slot.IsEmpty)
			return string.IsNullOrWhiteSpace(_hint) ? "Пустой слот." : "Пустой слот.\n" + _hint;

		ItemDefinition definition = _slot.Definition;
		string name = definition != null
			? definition.GetLocalizedDisplayName()
			: (string.IsNullOrWhiteSpace(_slot.DisplayName) ? "Предмет" : _slot.DisplayName);

		var builder = new StringBuilder();
		builder.Append("<b>").Append(name).AppendLine("</b>");
		if (definition != null)
		{
			string description = definition.GetLocalizedDescription();
			if (!string.IsNullOrWhiteSpace(description))
				builder.AppendLine(description);
			builder.AppendLine($"Тип: {GetSlotTypeLabel(definition)} · вес: {definition.WeightKg:F1} кг");
		}
		builder.Append("Состояние: ").AppendLine(DescribeSlot(_slot));
		if (!string.IsNullOrWhiteSpace(_slot.OriginTemplateEntryId))
			builder.AppendLine("Из шаблона: " + _slot.OriginTemplateEntryId);
		if (!string.IsNullOrWhiteSpace(_hint))
			builder.AppendLine().Append(_hint);
		return builder.ToString().TrimEnd();
	}

	private static string GetSlotTypeLabel(ItemDefinition _definition)
	{
		if (_definition == null)
			return "Предмет";
		if (_definition.IsUnresolvedPlaceholder)
			return "Нет в каталоге";
		switch (_definition.EquipmentSlot)
		{
			case EquipmentSlotType.MainHand:
				return "Основное оружие";
			case EquipmentSlotType.Head:
				return "Голова";
			case EquipmentSlotType.Back:
				return "Спина";
			default:
				return "Предмет сумки";
		}
	}
	#endregion

	#region Actions
	private bool TryGetEditService(out string _message)
	{
		ResolveReferences();
		if (m_EditService == null)
		{
			_message = "Сервис инвентаря недоступен.";
			return false;
		}
		if (m_Mode == CampInventoryViewMode.Vehicle)
		{
			if (m_Vehicle == null || m_VehicleInventory == null)
			{
				_message = "Инвентарь техники недоступен.";
				return false;
			}
		}
		else if (m_Unit == null)
		{
			_message = "Юнит не выбран.";
			return false;
		}

		_message = null;
		return true;
	}

	private void HandleInventoryChanged(CharacterInventory _)
	{
		if (m_IsOpen && m_Mode == CampInventoryViewMode.Unit)
			Refresh();
	}

	private void HandleVehicleInventoryChanged(VehicleInventory _)
	{
		if (m_IsOpen && m_Mode == CampInventoryViewMode.Vehicle)
			Refresh();
	}

	private void Unsubscribe()
	{
		if (m_SubscribedInventory != null)
		{
			m_SubscribedInventory.InventoryChanged -= HandleInventoryChanged;
			m_SubscribedInventory = null;
		}
		if (m_SubscribedVehicleInventory != null)
		{
			m_SubscribedVehicleInventory.InventoryChanged -= HandleVehicleInventoryChanged;
			m_SubscribedVehicleInventory = null;
		}
	}

	private void HandleToggleVehicleClicked()
	{
		ToggleVehicleMode();
	}

	private void HandleNextVehicleClicked()
	{
		NextVehicleMode();
	}

	private void HandleCycleTransferClicked()
	{
		CycleTransferTarget();
	}
	#endregion

	#region UI Helpers
	private static void EnsureEventSystem()
	{
		if (EventSystem.current != null)
			return;

		EventSystem existing = FindAnyObjectByType<EventSystem>(FindObjectsInactive.Include);
		if (existing != null)
			return;

		new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
	}

	private void AddDropSurface(RectTransform _root, CampInventoryDropKind _kind, EquipmentSlotType _slot)
	{
		Image image = _root.gameObject.AddComponent<Image>();
		image.color = new Color(0f, 0f, 0f, 0.01f);
		image.raycastTarget = true;
		CampInventoryDropZone zone = _root.gameObject.AddComponent<CampInventoryDropZone>();
		zone.Configure(this, _kind, _slot);
	}

	private static RectTransform CreateScrollView(
		RectTransform _parent,
		string _name,
		Vector2 _anchorMin,
		Vector2 _anchorMax,
		Vector2 _offsetMin,
		Vector2 _offsetMax,
		out RectTransform _root)
	{
		_root = CreateUiObject(_name, _parent);
		Stretch(_root, _anchorMin, _anchorMax, _offsetMin, _offsetMax);

		ScrollRect scrollRect = _root.gameObject.AddComponent<ScrollRect>();
		scrollRect.horizontal = false;
		scrollRect.vertical = true;
		scrollRect.movementType = ScrollRect.MovementType.Clamped;
		scrollRect.scrollSensitivity = 30f;

		RectTransform viewport = CreateUiObject("Viewport", _root);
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

	private static Button CreateSmallButton(Transform _parent, string _name, string _label, out TextMeshProUGUI _labelText)
	{
		RectTransform rect = CreateUiObject(_name, _parent);
		Image image = rect.gameObject.AddComponent<Image>();
		image.color = new Color(0.2f, 0.23f, 0.2f, 1f);
		Button button = rect.gameObject.AddComponent<Button>();
		button.targetGraphic = image;
		_labelText = CreateText(rect, "Label", _label, 15f, TextAlignmentOptions.Center, new Color(0.95f, 0.96f, 0.92f, 1f));
		Stretch(_labelText.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 0f), new Vector2(-6f, 0f));
		_labelText.enableWordWrapping = false;
		return button;
	}

	private static RectTransform CreateRow(Transform _parent, string _label, out TextMeshProUGUI _labelText)
	{
		RectTransform row = CreateUiObject("Row", _parent);
		row.sizeDelta = new Vector2(0f, 38f);
		LayoutElement layout = row.gameObject.AddComponent<LayoutElement>();
		layout.preferredHeight = 38f;
		layout.minHeight = 38f;
		layout.flexibleWidth = 1f;

		Image image = row.gameObject.AddComponent<Image>();
		image.color = new Color(0.2f, 0.23f, 0.2f, 1f);
		image.raycastTarget = true;

		_labelText = CreateText(row, "Label", _label, 18f, TextAlignmentOptions.Left, new Color(0.95f, 0.96f, 0.92f, 1f));
		Stretch(_labelText.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, 0f));
		_labelText.enableWordWrapping = false;
		return row;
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

	private void UpdateTooltipPosition(Vector2 _screenPosition)
	{
		if (m_CanvasObject == null || m_TooltipRoot == null)
			return;

		RectTransform canvasRect = m_CanvasObject.GetComponent<RectTransform>();
		RectTransform tooltipRect = m_TooltipRoot.GetComponent<RectTransform>();
		if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, _screenPosition, null, out Vector2 localPoint))
			tooltipRect.anchoredPosition = localPoint + new Vector2(18f, 18f);
	}

	private static string GetUnitDisplayName(GameObject _unit)
	{
		if (_unit == null)
			return "—";
		UnitRosterDisplayState roster = _unit.GetComponentInChildren<UnitRosterDisplayState>(true);
		return roster != null && !string.IsNullOrWhiteSpace(roster.DisplayName)
			? roster.DisplayName
			: _unit.name;
	}
	#endregion

	#region Private Methods
	private ProfileSaveData ResolveActiveProfile()
	{
		ResolveReferences();
		return m_ProfileService != null ? m_ProfileService.ActiveProfile : null;
	}

	private GameDataCatalog ResolveCatalog()
	{
		if (m_Catalog == null && m_ProfileService != null)
			m_Catalog = m_ProfileService.Catalog;
		return m_Catalog;
	}

	private void ResolveReferences()
	{
		if (m_ProfileService == null)
			m_ProfileService = GameProfileService.Instance;
		if (m_ProfileService == null)
			m_ProfileService = FindAnyObjectByType<GameProfileService>(FindObjectsInactive.Include);
		if (m_Catalog == null && m_ProfileService != null)
			m_Catalog = m_ProfileService.Catalog;
		if (m_Roster == null)
			m_Roster = CampRosterService.Instance;
		if (m_Roster == null)
			m_Roster = FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		if (m_EditService == null)
			m_EditService = GetComponent<CampInventoryEditService>();
		if (m_EditService == null)
			m_EditService = FindAnyObjectByType<CampInventoryEditService>(FindObjectsInactive.Include);
		if (m_EditService == null)
			m_EditService = gameObject.AddComponent<CampInventoryEditService>();
	}
	#endregion
}
