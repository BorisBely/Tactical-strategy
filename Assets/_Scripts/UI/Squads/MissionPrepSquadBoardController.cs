using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MissionPrepSquadBoardController : MonoBehaviour
{
	private const float c_SubgroupWidth = 96f;
	private const float c_UnitWidth = 44f;
	private const float c_UnitHeight = 44f;
	private const float c_UnitCellHeight = c_UnitHeight;
	private const float c_UnitSpacing = 2f;
	private const float c_SquadIconSize = 56f;
	private const float c_SquadIconTopOffset = 23f;
	private const float c_SquadHeaderHeight = 24f;
	private const float c_RowPlankWidth = 18f;
	private const float c_GroupPlateHeight = 18f;
	private const float c_CardVehicleRowHeight = 34f;
	private const float c_DoubleClickSeconds = 0.3f;

	public static readonly Color SquadCellIdleColor = new Color(0.18f, 0.31f, 0.23f, 1f);
	public static readonly Color SquadCellBackgroundColor = new Color(0.08f, 0.14f, 0.10f, 1f);
	public static readonly Color SquadCellSelectedColor = InventoryUiTheme.UnitCellSelected;
	public static readonly Color SquadCardSelectedColor = InventoryUiTheme.UnitCellSelected;

	private MissionPrepScreenController m_Screen;
	private MissionPrepSquadSpawner m_Spawner;
	private SquadSystem m_System;
	private ScrollRect m_MissionScroll;
	private RectTransform m_MissionContent;
	private RectTransform m_BaseContent;
	private RectTransform m_CardList;
	private GameObject m_InspectorPanel;
	private bool m_InspectorSuppressed;
	private string m_ReserveSearchText;
	private readonly HashSet<UnitId> m_ReserveSelection = new HashSet<UnitId>();
	private readonly List<UnitId> m_ReserveSelectionSnapshot = new List<UnitId>(24);
	private readonly List<MissionPrepUnitCellView> m_SubscribedCells = new List<MissionPrepUnitCellView>(24);
	private UnitId m_ReserveAnchor;
	private TMP_Text m_InspectorText;
	private Button m_ActionButton;
	private Button m_DeploymentButton;
	private readonly Dictionary<SquadId, RectTransform> m_CardById = new Dictionary<SquadId, RectTransform>(8);
	private readonly List<CardSelectorView> m_CardSelectors = new List<CardSelectorView>(64);
	private readonly List<Image> m_CompatibleHighlightOverlays = new List<Image>(16);
	private readonly List<MissionPrepVehicleRosterBlock> m_AutoExpandedVehicleBlocks =
		new List<MissionPrepVehicleRosterBlock>(2);
	private GameObject m_CreateSquadCard;
	private Button m_CreateSquadButton;
	private GameObject m_SubgroupRemoveButton;
	private int m_BuiltCardCount;
	private int m_LastBoardRefreshFrame = -1;
	private int m_LastBoardSignature;
	private bool m_LastScreenOpen;
	private bool m_Subscribed;

	private EditorSelectionKind m_EditorKind;
	private SquadId m_EditorSquad;
	private SubgroupId m_EditorSubgroup;
	private int m_EditorRow = -1;
	private UnitId m_EditorUnit;
	private UnitId m_LastClickedUnit;
	private float m_LastClickTime = -1f;
	private SquadId m_LastClickedSquad;
	private float m_LastSquadClickTime = -1f;
	private VehicleId m_LastClickedVehicle;
	private float m_LastVehicleClickTime = -1f;

	private bool m_HasHoveredSelector;
	private CardSelectorKind m_HoveredSelectorKind;
	private SquadId m_HoveredSelectorSquad;
	private SubgroupId m_HoveredSelectorSubgroup;
	private int m_HoveredSelectorRow = -1;
	private UnitId m_HoveredSelectorUnit;

	public bool IsInitialized { get; private set; }
	public int BuiltCardCount => m_BuiltCardCount;
	public int ReserveSelectionCount => m_ReserveSelection.Count;
	public MissionPrepSquadBoardDropZone MissionColumnDropZone { get; private set; }

	public bool TryGetCardRoot(SquadId _squadId, out RectTransform _root)
	{
		_root = null;
		return m_CardById.TryGetValue(_squadId, out _root) && _root != null;
	}

	public void SetReserveSearch(string _text)
	{
		m_ReserveSearchText = _text ?? string.Empty;
		SyncReserveCells();
	}

	private void Start()
	{
		Initialize();
	}

	private void OnEnable()
	{
		if (IsInitialized)
			Subscribe();
	}

	private void OnDisable()
	{
		Unsubscribe();
	}

	private void OnDestroy()
	{
		Unsubscribe();
		SquadBoardDragContext.Reset();
		if (m_Screen != null)
			m_Screen.UnitEquipmentOpened -= HandleEquipmentOpened;
	}

	private void Update()
	{
		if (!IsInitialized || m_System == null)
			return;

		bool open = MissionPrepScreenBindings.Instance != null
		            && MissionPrepScreenBindings.Instance.IsMissionPrepOpen;

		if (open && !m_LastScreenOpen)
			SyncBoardOnOpen();

		m_LastScreenOpen = open;
		if (!open)
		{
			HideSubgroupRemoveButton();
			return;
		}

		UpdateSubgroupRemoveButtonDismissal();

		if (GameInputGate.ShouldBlockGameplayInput())
			return;

		Keyboard keyboard = Keyboard.current;
		if (keyboard == null)
			return;

		if (keyboard.ctrlKey.isPressed && keyboard.zKey.wasPressedThisFrame
		    && !keyboard.shiftKey.isPressed)
		{
			HandleUndo();
			return;
		}

		if (keyboard.ctrlKey.isPressed
		    && (keyboard.yKey.wasPressedThisFrame || keyboard.shiftKey.isPressed && keyboard.zKey.wasPressedThisFrame))
		{
			HandleRedo();
		}
	}

	/// <summary>
	/// Повторное открытие окна: полный rebuild нужен только если состав отрядов
	/// изменился, пока окно было закрыто. Иначе хватает обновления выделения.
	/// </summary>
	private void SyncBoardOnOpen()
	{
		if (m_BuiltCardCount == 0 && m_System.Repository.Order.Count > 0)
		{
			RefreshBoard();
			return;
		}

		if (m_LastBoardSignature != ComputeBoardSignature())
		{
			RefreshBoard();
			return;
		}

		RefreshInspector();
		ApplyCardSelectionVisuals();
	}

	private int ComputeBoardSignature()
	{
		if (m_System == null)
			return 0;

		SquadRepository repository = m_System.Repository;
		unchecked
		{
			int hash = 17;
			hash = hash * 31 + repository.Order.Count;

			for (int i = 0; i < repository.Order.Count; i++)
			{
				SquadId squadId = repository.Order[i];
				SquadDefinition squad = repository.GetSquad(squadId);
				hash = hash * 31 + squadId.GetHashCode();
				if (squad == null)
					continue;

				hash = hash * 31 + squad.UnitCount;
				hash = hash * 31 + squad.Subgroups.Count;
				hash = hash * 31 + (squad.AssignedVehicle.HasValue
					? squad.AssignedVehicle.Value.GetHashCode()
					: 0);
				hash = hash * 31 + (squad.PassengerSquadId.HasValue
					? squad.PassengerSquadId.Value.GetHashCode()
					: 0);
				hash = hash * 31 + (squad.TransportHostSquadId.HasValue
					? squad.TransportHostSquadId.Value.GetHashCode()
					: 0);
				if (squad.AssignedVehicle.HasValue)
					hash = hash * 31 + m_System.Repository.VehicleSeats.CountVehicle(squad.AssignedVehicle.Value);

				for (int s = 0; s < squad.Subgroups.Count; s++)
				{
					SubgroupDefinition subgroup = squad.Subgroups[s];
					if (subgroup == null)
						continue;

					hash = hash * 31 + subgroup.Id.GetHashCode();
					hash = hash * 31 + subgroup.UnitCount;
					IReadOnlyList<UnitId> units = subgroup.UnitIds;
					for (int u = 0; u < units.Count; u++)
						hash = hash * 31 + units[u].GetHashCode();
				}
			}

			if (m_Spawner != null)
			{
				IReadOnlyList<MissionPrepUnitCellView> cells = m_Spawner.UnitCells;
				hash = hash * 31 + cells.Count;
				for (int i = 0; i < cells.Count; i++)
				{
					MissionPrepUnitCellView cell = cells[i];
					hash = hash * 31 + (IsUnitDead(cell != null ? cell.BoundUnitRoot : null) ? 1 : 0);
				}
			}

			return hash;
		}
	}

	public void CreateSquadDraft()
	{
		if (m_System == null || !CanCreateSquad())
			return;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.CreateSquad(Array.Empty<UnitId>()));

		if (result.IsSuccess && result.AffectedSquads.Count > 0)
			SelectSquad(result.AffectedSquads[0]);

		ApplyResult(result);
	}

	private bool CanCreateSquad()
	{
		if (m_System == null)
			return false;

		int maxSquads = m_System.Rules.MaxSquads;
		return maxSquads <= 0 || m_System.Repository.Count < maxSquads;
	}

	private void RefreshCreateSquadAvailability()
	{
		if (m_CreateSquadButton != null)
			m_CreateSquadButton.interactable = CanCreateSquad();
	}

	private bool TryCreateSquadFromCell(MissionPrepUnitCellView _cell)
	{
		if (m_System == null || !CanCreateSquad())
			return false;

		if (_cell != null && _cell.BoundVehicle != null)
		{
			VehicleId vehicleId = VehiclePersistentId.EnsureFor(_cell.BoundVehicle.gameObject);
			return TryCreateSquadFromVehicle(vehicleId);
		}

		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		return TryCreateSquadFromUnits(units);
	}

	private bool TryCreateSquadFromVehicle(VehicleId _vehicleId)
	{
		if (m_System == null || _vehicleId.IsEmpty || !CanCreateSquad())
			return false;

		if (IsVehicleAlreadyInMission(_vehicleId))
			return true;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.CreateSquad(Array.Empty<UnitId>(), 0, _vehicleId));

		if (result.IsSuccess && result.AffectedSquads.Count > 0)
			SelectSquad(result.AffectedSquads[0]);

		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private bool TryCreateSquadFromUnit(UnitId _unitId)
	{
		if (_unitId.IsEmpty)
			return false;

		return TryCreateSquadFromUnits(new List<UnitId> { _unitId });
	}

	private bool TryCreateSquadFromUnits(List<UnitId> _units)
	{
		if (m_System == null || _units == null || _units.Count == 0 || !CanCreateSquad())
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.CreateSquad(_units));

		if (result.IsSuccess && result.AffectedSquads.Count > 0)
			SelectSquad(result.AffectedSquads[0]);

		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private bool IsVehicleAlreadyInMission(VehicleId _vehicleId)
	{
		if (m_System == null || _vehicleId.IsEmpty)
			return false;

		return m_System.MissionRoster.ContainsVehicle(_vehicleId)
		       || m_System.Repository.TryGetSquadForVehicle(_vehicleId, out _);
	}

	private SquadDropPreviewState PreviewCreateSquadFromCell(MissionPrepUnitCellView _cell)
	{
		if (m_System == null || !CanCreateSquad())
			return SquadDropPreviewState.Invalid;

		if (_cell != null && _cell.BoundVehicle != null)
		{
			VehicleId vehicleId = VehiclePersistentId.EnsureFor(_cell.BoundVehicle.gameObject);
			return PreviewCreateSquadFromVehicle(vehicleId);
		}

		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		if (units.Count == 0)
			return SquadDropPreviewState.Invalid;

		return PreviewRequest(units, SquadOperationRequest.CreateSquad(units));
	}

	private SquadDropPreviewState PreviewCreateSquadFromUnit(UnitId _unitId)
	{
		if (m_System == null || _unitId.IsEmpty || !CanCreateSquad())
			return SquadDropPreviewState.Invalid;

		return PreviewUnitRequest(
			_unitId,
			SquadOperationRequest.CreateSquad(new[] { _unitId }));
	}

	private SquadDropPreviewState PreviewCreateSquadFromVehicle(VehicleId _vehicleId)
	{
		if (m_System == null || _vehicleId.IsEmpty || IsVehicleAlreadyInMission(_vehicleId) || !CanCreateSquad())
			return SquadDropPreviewState.Invalid;

		SquadOperationRequest request =
			SquadOperationRequest.CreateSquad(Array.Empty<UnitId>(), 0, _vehicleId);
		SquadOperationPreview preview = m_System.Commands.Preview(request);
		ShowPreviewHint(request, preview);
		return ToPreviewState(preview);
	}

	public void RefreshBoard()
	{
		if (!IsInitialized || m_System == null || m_CardList == null)
			return;

		HideSubgroupRemoveButton();
		ResetHoveredSelector();
		ClearCompatibleTargets();
		ClearChildren(m_CardList);
		m_CreateSquadCard = null;
		m_CardSelectors.Clear();
		m_CardById.Clear();
		m_BuiltCardCount = 0;

		SquadRepository repository = m_System.Repository;
		for (int i = 0; i < repository.Order.Count; i++)
		{
			SquadDefinition squad = repository.GetSquad(repository.Order[i]);
			if (squad == null || squad.TransportHostSquadId.HasValue)
				continue;

			BuildSquadCard(squad);
			m_BuiltCardCount++;
		}

		EnsureCreateSquadCard();
		RefreshBoardAuxiliary();
	}

	private void SyncCards(IReadOnlyList<SquadId> _affectedSquads)
	{
		if (!IsInitialized || m_System == null || m_CardList == null)
			return;

		if (_affectedSquads == null || _affectedSquads.Count == 0)
		{
			RefreshBoard();
			return;
		}

		ResetHoveredSelector();
		SquadRepository repository = m_System.Repository;
		for (int i = 0; i < _affectedSquads.Count; i++)
		{
			SquadId squadId = _affectedSquads[i];
			if (repository.TryGetTransportHost(squadId, out SquadId hostId))
			{
				RefreshBoard();
				return;
			}

			if (repository.TryGetPassengerSquad(squadId, out _))
			{
				RefreshBoard();
				return;
			}

			RemoveCard(squadId);

			SquadDefinition squad = repository.GetSquad(squadId);
			if (squad != null && !squad.TransportHostSquadId.HasValue)
				BuildSquadCard(squad);
		}

		List<SquadId> stale = null;
		foreach (KeyValuePair<SquadId, RectTransform> pair in m_CardById)
		{
			if (repository.GetSquad(pair.Key) != null)
				continue;

			if (stale == null)
				stale = new List<SquadId>(2);
			stale.Add(pair.Key);
		}

		if (stale != null)
		{
			for (int i = 0; i < stale.Count; i++)
				RemoveCard(stale[i]);
		}

		ApplyCardOrder();
		EnsureCreateSquadCard();
		m_BuiltCardCount = m_CardById.Count;
		RefreshBoardAuxiliary();
	}

	private void RefreshBoardAuxiliary()
	{
		PruneInvalidSeatAssignments();
		NormalizeMissionColumnContent();
		SyncReserveCellSubscriptions();
		UpdateReserveHighlights();
		SyncCardListOrder();
		RefreshInspector();

		SyncReserveCells();
		ApplyCardSelectionVisuals();

		if (m_CardList != null)
			LayoutRebuilder.ForceRebuildLayoutImmediate(m_CardList);
		if (m_MissionContent != null)
			LayoutRebuilder.ForceRebuildLayoutImmediate(m_MissionContent);

		m_LastBoardSignature = ComputeBoardSignature();
		RefreshCreateSquadAvailability();
	}

	private void ApplyCardOrder()
	{
		SquadRepository repository = m_System.Repository;
		for (int i = 0; i < repository.Order.Count; i++)
		{
			SquadId squadId = repository.Order[i];
			SquadDefinition squad = repository.GetSquad(squadId);
			if (squad != null && squad.TransportHostSquadId.HasValue)
				continue;

			if (m_CardById.TryGetValue(squadId, out RectTransform card) && card != null)
				card.SetSiblingIndex(i);
		}
	}

	private void SyncCardListOrder()
	{
		if (m_CardList == null)
			return;

		if (m_CreateSquadCard != null)
			m_CreateSquadCard.transform.SetAsLastSibling();
	}

	private void RemoveCard(SquadId _squadId)
	{
		if (!m_CardById.TryGetValue(_squadId, out RectTransform card))
			return;

		List<SquadId> nested = null;
		foreach (KeyValuePair<SquadId, RectTransform> pair in m_CardById)
		{
			if (pair.Key == _squadId || pair.Value == null || card == null)
				continue;

			if (pair.Value.IsChildOf(card))
			{
				nested ??= new List<SquadId>(2);
				nested.Add(pair.Key);
			}
		}

		m_CardById.Remove(_squadId);
		if (nested != null)
		{
			for (int i = 0; i < nested.Count; i++)
				m_CardById.Remove(nested[i]);
		}

		if (card == null)
			return;

		card.gameObject.SetActive(false);
		card.SetParent(null, false);
		Destroy(card.gameObject);
	}

	private void Initialize()
	{
		if (IsInitialized)
			return;

		m_Screen = GetComponent<MissionPrepScreenController>();
		m_Spawner = FindAnyObjectByType<MissionPrepSquadSpawner>(FindObjectsInactive.Include);
		m_System = SquadSystem.EnsureExists();

		if (m_Screen == null || m_Spawner == null || m_System == null)
		{
			Debug.LogWarning($"{nameof(MissionPrepSquadBoardController)} on {name}: missing screen, spawner or SquadSystem.", this);
			return;
		}

		m_System.MissionRoster.SyncWithRepository(m_System.Repository);

		m_MissionScroll = FindDeepComponent<ScrollRect>(transform, "PrepUnitListScroll");
		m_MissionContent = m_MissionScroll != null ? m_MissionScroll.content as RectTransform : null;
		m_BaseContent = FindScrollContent("PrepVehicleListScroll");

		if (m_MissionScroll == null || m_MissionContent == null)
		{
			Debug.LogWarning($"{nameof(MissionPrepSquadBoardController)} on {name}: mission column scroll not found.", this);
			return;
		}

		DisableLegacyDropZones();
		ReparentMissionCellsToBase();
		BuildBoardUi();
		Subscribe();

		if (m_Screen != null)
			m_Screen.UnitEquipmentOpened += HandleEquipmentOpened;

		IsInitialized = true;
		RefreshBoard();
	}

	private void DisableLegacyDropZones()
	{
		MissionPrepRosterColumnDropZone[] rosterZones =
			GetComponentsInChildren<MissionPrepRosterColumnDropZone>(true);
		for (int i = 0; i < rosterZones.Length; i++)
		{
			if (rosterZones[i] != null)
				Destroy(rosterZones[i]);
		}

		MissionPrepRosterColumnDropZone[] parentRosterZones =
			GetComponentsInParent<MissionPrepRosterColumnDropZone>(true);
		for (int i = 0; i < parentRosterZones.Length; i++)
		{
			if (parentRosterZones[i] != null)
				Destroy(parentRosterZones[i]);
		}

		MissionPrepUnitUnassignDropZone[] unassignZones =
			GetComponentsInChildren<MissionPrepUnitUnassignDropZone>(true);
		for (int i = 0; i < unassignZones.Length; i++)
		{
			if (unassignZones[i] != null)
				Destroy(unassignZones[i]);
		}

		MissionPrepUnitUnassignDropZone[] parentUnassignZones =
			GetComponentsInParent<MissionPrepUnitUnassignDropZone>(true);
		for (int i = 0; i < parentUnassignZones.Length; i++)
		{
			if (parentUnassignZones[i] != null)
				Destroy(parentUnassignZones[i]);
		}
	}

	private void ReparentMissionCellsToBase()
	{
		for (int i = m_MissionContent.childCount - 1; i >= 0; i--)
		{
			Transform child = m_MissionContent.GetChild(i);
			MissionPrepUnitCellView cell = child.GetComponent<MissionPrepUnitCellView>();
			if (cell != null && m_BaseContent != null)
			{
				cell.transform.SetParent(m_BaseContent, false);
				continue;
			}

			child.gameObject.SetActive(false);
			Destroy(child.gameObject);
		}
	}

	private void NormalizeMissionColumnContent()
	{
		if (m_MissionContent == null || m_CardList == null || m_BaseContent == null)
			return;

		MissionPrepUnitCellView[] cells =
			m_MissionContent.GetComponentsInChildren<MissionPrepUnitCellView>(true);
		for (int i = 0; i < cells.Length; i++)
		{
			MissionPrepUnitCellView cell = cells[i];
			if (cell == null || cell.transform.IsChildOf(m_CardList))
				continue;

			cell.transform.SetParent(m_BaseContent, false);
		}
	}

	private void BuildBoardUi()
	{
		VerticalLayoutGroup contentLayout = m_MissionContent.GetComponent<VerticalLayoutGroup>();
		if (contentLayout == null)
			contentLayout = m_MissionContent.gameObject.AddComponent<VerticalLayoutGroup>();
		contentLayout.spacing = 6f;
		contentLayout.padding = new RectOffset(4, 4, 4, 4);
		contentLayout.childAlignment = TextAnchor.UpperCenter;
		contentLayout.childControlWidth = true;
		contentLayout.childControlHeight = false;
		contentLayout.childForceExpandWidth = true;
		contentLayout.childForceExpandHeight = false;

		ContentSizeFitter contentFitter = m_MissionContent.GetComponent<ContentSizeFitter>();
		if (contentFitter == null)
			contentFitter = m_MissionContent.gameObject.AddComponent<ContentSizeFitter>();
		contentFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
		contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		GameObject list = new GameObject("SquadCards", typeof(RectTransform));
		list.transform.SetParent(m_MissionContent, false);
		m_CardList = list.transform as RectTransform;
		VerticalLayoutGroup listLayout = list.AddComponent<VerticalLayoutGroup>();
		listLayout.spacing = 6f;
		listLayout.padding = new RectOffset(0, 0, 0, 0);
		listLayout.childAlignment = TextAnchor.UpperCenter;
		listLayout.childControlWidth = true;
		listLayout.childControlHeight = false;
		listLayout.childForceExpandWidth = true;
		listLayout.childForceExpandHeight = false;
		SetLayout(list, -1f, -1f, true, false);
		ContentSizeFitter listFitter = list.AddComponent<ContentSizeFitter>();
		listFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
		listFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		BuildBaseColumnDropZone();
		BuildMissionColumnDropZone();
		BuildInspectorPanel();
	}

	private void BuildMissionColumnDropZone()
	{
		if (m_MissionScroll == null)
			return;

		RectTransform viewport = m_MissionScroll.viewport;
		GameObject host = viewport != null ? viewport.gameObject : m_MissionScroll.gameObject;
		MissionPrepSquadBoardDropZone zone = host.GetComponent<MissionPrepSquadBoardDropZone>();
		if (zone == null)
			zone = host.AddComponent<MissionPrepSquadBoardDropZone>();

		zone.Configure(
			TryCreateSquadFromCell,
			TryCreateSquadFromUnit,
			null,
			PreviewCreateSquadFromCell,
			PreviewCreateSquadFromUnit,
			null,
			null,
			_useHighlightOverlay: false);

		MissionColumnDropZone = zone;
	}

	private void BuildBaseColumnDropZone()
	{
		if (m_BaseContent == null)
			return;

		ScrollRect baseScroll = m_BaseContent.GetComponentInParent<ScrollRect>();
		ConfigureBaseColumnDropZone(baseScroll != null ? baseScroll.gameObject : m_BaseContent.gameObject);
		ConfigureBaseColumnDropZone(m_BaseContent.gameObject);
	}

	private void ConfigureBaseColumnDropZone(GameObject _host)
	{
		if (_host == null)
			return;

		MissionPrepSquadBoardDropZone zone = _host.GetComponent<MissionPrepSquadBoardDropZone>();
		if (zone == null)
			zone = _host.AddComponent<MissionPrepSquadBoardDropZone>();

		zone.Configure(
			TryDropCellToReserve,
			HandleDropUnitToReserve,
			_cell => _cell != null && _cell.transform.IsChildOf(m_BaseContent),
			PreviewCellToReserve,
			_unitId => PreviewUnitRequest(
				_unitId,
				SquadOperationRequest.RemoveUnitsFromMission(new[] { _unitId })));
	}

	private void EnsureCreateSquadCard()
	{
		if (m_CardList == null)
			return;

		if (m_CreateSquadCard == null)
		{
			GameObject card = SquadUiPrefabs.Instantiate(SquadUiPrefabs.MissionPrepCard, m_CardList);
			if (card == null)
				card = CreateBackground("CreateSquadCard", m_CardList, InventoryUiTheme.PanelBackground);
			card.name = "CreateSquadCard";

			VerticalLayoutGroup layout = card.GetComponent<VerticalLayoutGroup>();
			if (layout == null)
				layout = card.AddComponent<VerticalLayoutGroup>();
			layout.spacing = 3f;
			layout.padding = new RectOffset(4, 4, 4, 4);
			layout.childControlWidth = true;
			layout.childControlHeight = false;
			layout.childForceExpandWidth = true;
			layout.childForceExpandHeight = false;
			layout.childAlignment = TextAnchor.MiddleCenter;

			ContentSizeFitter fitter = card.GetComponent<ContentSizeFitter>();
			if (fitter == null)
				fitter = card.AddComponent<ContentSizeFitter>();
			fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
			fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
			SetLayout(card, -1f, -1f, true, false);

			Image image = card.GetComponent<Image>();
			if (image == null)
				image = card.AddComponent<Image>();
			InventorySlotUiUtility.EnsureImageCanRenderSolidColor(image);
			image.color = InventoryUiTheme.PanelBackground;

			Button button = card.AddComponent<Button>();
			button.targetGraphic = image;
			ApplyBoardButtonTint(button);
			button.onClick.AddListener(CreateSquadDraft);
			m_CreateSquadButton = button;

			TMP_Text label = CreateText(
				card.transform,
				"Создать отряд",
				12f,
				TextAlignmentOptions.Midline,
				InventoryUiTheme.SectionHeaderText,
				true);
			LayoutElement labelLayout = label.GetComponent<LayoutElement>();
			if (labelLayout != null)
				labelLayout.preferredHeight = 26f;

			MissionPrepSquadBoardDropZone dropZone = card.GetComponent<MissionPrepSquadBoardDropZone>();
			if (dropZone == null)
				dropZone = card.AddComponent<MissionPrepSquadBoardDropZone>();
			dropZone.Configure(
				TryCreateSquadFromCell,
				TryCreateSquadFromUnit,
				null,
				PreviewCreateSquadFromCell,
				PreviewCreateSquadFromUnit);
			dropZone.SetTargetRole(SquadBoardDropTargetRole.CreateSquad);

			m_CreateSquadCard = card;
		}

		m_CreateSquadCard.transform.SetAsLastSibling();
		RefreshCreateSquadAvailability();
	}

	private void BuildInspectorPanel()
	{
		Transform equipmentPanel = FindDeepChild(transform, "PrepPresetEquipmentPanel");
		Transform content = equipmentPanel != null
			? FindDeepChild(equipmentPanel, "ColumnContent")
			: null;

		if (content == null)
			return;

		GameObject panel = CreateBackground(
			"SquadInspectorPanel",
			content,
			InventoryUiTheme.TitleBar);
		m_InspectorPanel = panel;
		RectTransform rect = panel.transform as RectTransform;
		rect.anchorMin = new Vector2(0f, 1f);
		rect.anchorMax = new Vector2(1f, 1f);
		rect.pivot = new Vector2(0.5f, 1f);
		rect.anchoredPosition = Vector2.zero;
		rect.sizeDelta = new Vector2(0f, 96f);

		LayoutElement layoutElement = panel.AddComponent<LayoutElement>();
		layoutElement.ignoreLayout = true;
		layoutElement.preferredHeight = 96f;

		VerticalLayoutGroup layout = panel.AddComponent<VerticalLayoutGroup>();
		layout.spacing = 4f;
		layout.padding = new RectOffset(6, 6, 6, 6);
		layout.childControlWidth = true;
		layout.childControlHeight = false;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;

		m_InspectorText = CreateText(
			panel.transform,
			string.Empty,
			11f,
			TextAlignmentOptions.MidlineLeft,
			InventoryUiTheme.PrimaryText,
			true);
		m_InspectorText.enableWordWrapping = true;
		m_InspectorText.overflowMode = TextOverflowModes.Ellipsis;
		LayoutElement textLayout = m_InspectorText.GetComponent<LayoutElement>();
		if (textLayout != null)
			textLayout.preferredHeight = 38f;

		RectTransform actions = CreateRow("InspectorActions", panel.transform, 24f);
		actions.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
		m_DeploymentButton = CreateButton(actions, "Старт", HandleDeploymentClicked, 118f, 22f);
		m_DeploymentButton.gameObject.SetActive(false);
		m_ActionButton = CreateButton(actions, "Расформировать", HandleActionClicked, 126f, 22f);
		m_ActionButton.gameObject.SetActive(false);

		panel.transform.SetAsLastSibling();
	}
	private void SyncReserveCellSubscriptions()
	{
		if (m_Spawner == null)
			return;

		IReadOnlyList<MissionPrepUnitCellView> cells = m_Spawner.UnitCells;
		IReadOnlyList<MissionPrepUnitCellView> vehicleCells = m_Spawner.VehicleCells;
		int total = cells.Count + vehicleCells.Count;
		bool same = m_SubscribedCells.Count == total;
		if (same)
		{
			int index = 0;
			for (int i = 0; i < cells.Count; i++, index++)
			{
				if (m_SubscribedCells[index] != cells[i])
				{
					same = false;
					break;
				}
			}

			if (same)
			{
				for (int i = 0; i < vehicleCells.Count; i++, index++)
				{
					if (m_SubscribedCells[index] != vehicleCells[i])
					{
						same = false;
						break;
					}
				}
			}
		}

		if (same)
			return;

		for (int i = 0; i < m_SubscribedCells.Count; i++)
		{
			MissionPrepUnitCellView cell = m_SubscribedCells[i];
			if (cell == null)
				continue;

			cell.Clicked -= HandleReserveCellClicked;
			cell.DoubleClicked -= HandleReserveCellDoubleClicked;
		}

		m_SubscribedCells.Clear();
		for (int i = 0; i < cells.Count; i++)
		{
			MissionPrepUnitCellView cell = cells[i];
			if (cell == null)
				continue;

			cell.Clicked += HandleReserveCellClicked;
			cell.DoubleClicked += HandleReserveCellDoubleClicked;
			m_SubscribedCells.Add(cell);
		}

		for (int i = 0; i < vehicleCells.Count; i++)
		{
			MissionPrepUnitCellView cell = vehicleCells[i];
			if (cell == null)
				continue;

			cell.DoubleClicked += HandleReserveCellDoubleClicked;
			m_SubscribedCells.Add(cell);
		}
	}

	private void HandleReserveCellDoubleClicked(MissionPrepUnitCellView _cell)
	{
		if (_cell == null)
			return;

		if (_cell.IsVehicleCell)
		{
			if (_cell.BoundVehicle == null)
				return;
			VehicleId vehicleId = VehiclePersistentId.EnsureFor(_cell.BoundVehicle.gameObject);
			if (!vehicleId.IsEmpty)
				RequestParkingPreview(vehicleId);
			return;
		}

		if (_cell.BoundUnitRoot == null)
			return;
		UnitId unitId = UnitPersistentId.EnsureFor(_cell.BoundUnitRoot);
		if (!unitId.IsEmpty)
			RequestUnitPreview(unitId);
	}

	private void HandleReserveCellClicked(MissionPrepUnitCellView _cell)
	{
		if (_cell == null || _cell.IsVehicleCell || _cell.IsInsideSeatSlot || _cell.BoundUnitRoot == null)
			return;

		UnitId unitId = UnitPersistentId.EnsureFor(_cell.BoundUnitRoot);
		if (unitId.IsEmpty || m_System == null || m_System.MissionRoster.ContainsUnit(unitId))
			return;

		Keyboard keyboard = Keyboard.current;
		bool ctrl = keyboard != null && keyboard.ctrlKey.isPressed;
		bool shift = keyboard != null && keyboard.shiftKey.isPressed;

		if (shift && !m_ReserveAnchor.IsEmpty)
		{
			SelectReserveRange(m_ReserveAnchor, unitId);
		}
		else if (ctrl)
		{
			if (!m_ReserveSelection.Add(unitId))
				m_ReserveSelection.Remove(unitId);
			m_ReserveAnchor = unitId;
		}
		else
		{
			m_ReserveSelection.Clear();
			m_ReserveSelection.Add(unitId);
			m_ReserveAnchor = unitId;
		}

		UpdateReserveHighlights();
	}

	private void SelectReserveRange(UnitId _anchor, UnitId _target)
	{
		if (m_Spawner == null)
			return;

		IReadOnlyList<MissionPrepUnitCellView> cells = m_Spawner.UnitCells;
		int start = -1;
		int end = -1;

		for (int i = 0; i < cells.Count; i++)
		{
			MissionPrepUnitCellView cell = cells[i];
			if (cell == null || cell.IsVehicleCell || cell.BoundUnitRoot == null)
				continue;

			UnitId unitId = UnitPersistentId.EnsureFor(cell.BoundUnitRoot);
			if (unitId == _anchor)
				start = i;
			if (unitId == _target)
				end = i;
		}

		if (start < 0 || end < 0)
			return;

		int from = Mathf.Min(start, end);
		int to = Mathf.Max(start, end);
		for (int i = from; i <= to; i++)
		{
			MissionPrepUnitCellView cell = cells[i];
			if (cell == null || cell.IsVehicleCell || cell.BoundUnitRoot == null)
				continue;

			UnitId unitId = UnitPersistentId.EnsureFor(cell.BoundUnitRoot);
			if (!unitId.IsEmpty && !m_System.MissionRoster.ContainsUnit(unitId))
				m_ReserveSelection.Add(unitId);
		}
	}

	private void UpdateReserveHighlights()
	{
		if (m_Spawner == null)
			return;

		IReadOnlyList<MissionPrepUnitCellView> cells = m_Spawner.UnitCells;
		m_ReserveSelectionSnapshot.Clear();
		m_ReserveSelectionSnapshot.AddRange(m_ReserveSelection);
		for (int i = 0; i < cells.Count; i++)
		{
			MissionPrepUnitCellView cell = cells[i];
			if (cell == null || cell.IsVehicleCell || cell.IsInsideSeatSlot || cell.BoundUnitRoot == null)
				continue;

			UnitId unitId = UnitPersistentId.EnsureFor(cell.BoundUnitRoot);
			if (unitId.IsEmpty || m_System.MissionRoster.ContainsUnit(unitId))
				m_ReserveSelection.Remove(unitId);

			MissionPrepSquadReserveDragPayload payload = cell.GetComponent<MissionPrepSquadReserveDragPayload>();
			if (payload == null)
				payload = cell.gameObject.AddComponent<MissionPrepSquadReserveDragPayload>();
			payload.SetSelection(m_ReserveSelectionSnapshot);

			SetReserveHighlight(cell, m_ReserveSelection.Contains(unitId));
		}
	}

	private void SetReserveHighlight(MissionPrepUnitCellView _cell, bool _active)
	{
		if (_cell == null)
			return;

		Transform existing = _cell.transform.Find("SquadReserveSelected");
		if (existing == null)
		{
			if (!_active)
				return;

			GameObject overlay = new GameObject("SquadReserveSelected", typeof(RectTransform), typeof(Image));
			overlay.transform.SetParent(_cell.transform, false);
			RectTransform rect = overlay.transform as RectTransform;
			rect.anchorMin = Vector2.zero;
			rect.anchorMax = Vector2.one;
			rect.offsetMin = Vector2.zero;
			rect.offsetMax = Vector2.zero;
			rect.SetAsFirstSibling();
			LayoutElement layout = overlay.AddComponent<LayoutElement>();
			layout.ignoreLayout = true;

			Image image = overlay.GetComponent<Image>();
			InventorySlotUiUtility.EnsureImageCanRenderSolidColor(image);
			image.color = new Color(0.32f, 0.55f, 0.38f, 0.24f);
			image.raycastTarget = false;
			existing = overlay.transform;
		}

		if (existing.gameObject.activeSelf != _active)
			existing.gameObject.SetActive(_active);
	}

	private void BuildSquadCard(SquadDefinition _squad, bool _nested = false, Transform _parent = null)
	{
		Transform parent = _parent != null ? _parent : m_CardList;
		GameObject card = SquadUiPrefabs.Instantiate(SquadUiPrefabs.MissionPrepCard, parent);
		if (card == null)
			card = CreateBackground("SquadCard_" + _squad.DisplayNumber, parent, InventoryUiTheme.PanelBackground);
		card.name = "SquadCard_" + _squad.DisplayNumber;

		Image cardImage = card.GetComponent<Image>();
		if (cardImage == null)
			cardImage = card.AddComponent<Image>();
		cardImage.color = InventoryUiTheme.PanelBackground;
		cardImage.raycastTarget = true;

		Outline cardOutline = cardImage.GetComponent<Outline>();
		if (cardOutline == null)
			cardOutline = cardImage.gameObject.AddComponent<Outline>();
		cardOutline.effectDistance = new Vector2(2f, -2f);
		cardOutline.effectColor = new Color(1f, 1f, 1f, 0f);
		cardOutline.useGraphicAlpha = true;

		Button cardSelectButton = card.GetComponent<Button>();
		if (cardSelectButton == null)
			cardSelectButton = card.AddComponent<Button>();
		cardSelectButton.targetGraphic = cardImage;
		ApplyBoardButtonTint(cardSelectButton);
		SquadId cardSquadId = _squad.Id;
		cardSelectButton.onClick.AddListener(() =>
		{
			SquadCardDrag drag = card.GetComponent<SquadCardDrag>();
			if (drag != null && drag.ConsumeSuppressedClick())
				return;

			bool doubleClick = RegisterSquadClick(cardSquadId);
			SelectSquad(cardSquadId);
			if (doubleClick)
				RequestSquadPreview(cardSquadId);
		});

		VerticalLayoutGroup layout = card.GetComponent<VerticalLayoutGroup>();
		if (layout == null)
			layout = card.AddComponent<VerticalLayoutGroup>();
		layout.spacing = 4f;
		layout.padding = new RectOffset(4, 4, 4, 4);
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.UpperLeft;
		SetLayout(card, -1f, -1f, true, false);

		ContentSizeFitter fitter = card.GetComponent<ContentSizeFitter>();
		if (fitter == null)
			fitter = card.AddComponent<ContentSizeFitter>();
		fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
		fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		SquadId squadId = _squad.Id;
		SquadContextMenuTrigger cardMenu = card.AddComponent<SquadContextMenuTrigger>();
		cardMenu.Configure(position => ShowSquadMenu(squadId, position));

		// Root owns whole-card dragging. Unit and subgroup children still receive
		// their more specific drag handlers first through EventSystem bubbling.
		if (!_nested)
		{
			SquadCardDrag cardDrag = card.AddComponent<SquadCardDrag>();
			cardDrag.Configure(squadId, card.transform as RectTransform);
		}

		MissionPrepSquadBoardDropZone cardZone = card.GetComponent<MissionPrepSquadBoardDropZone>();
		if (cardZone == null)
			cardZone = card.AddComponent<MissionPrepSquadBoardDropZone>();
		cardZone.Configure(
			_cell => TryDropCellToSquad(_cell, squadId),
			_unitId => TryDropUnitToSquad(_unitId, squadId),
			null,
			_cell => PreviewCellToSquad(_cell, squadId),
			_unitId => PreviewUnitRequest(
				_unitId,
				SquadOperationRequest.MoveUnits(new[] { _unitId }, squadId)),
			_subgroupId => TryDropSubgroupToSquad(_subgroupId, squadId),
			_subgroupId => PreviewSubgroupToSquad(_subgroupId, squadId));

		BuildSquadCardHeader(card.transform, _squad);

		GameObject body = CreateBackground("SquadCardBody", card.transform, new Color(0f, 0f, 0f, 0f));
		HorizontalLayoutGroup bodyLayout = body.AddComponent<HorizontalLayoutGroup>();
		bodyLayout.spacing = 4f;
		bodyLayout.padding = new RectOffset(0, 0, 0, 0);
		bodyLayout.childControlWidth = true;
		bodyLayout.childControlHeight = true;
		bodyLayout.childForceExpandWidth = false;
		bodyLayout.childForceExpandHeight = false;
		bodyLayout.childAlignment = TextAnchor.UpperLeft;
		SetLayout(body, -1f, -1f, true, false);

		MissionPrepSquadBoardDropZone bodyZone = body.AddComponent<MissionPrepSquadBoardDropZone>();
		bodyZone.Configure(
			_cell => TryDropCellToSquad(_cell, squadId),
			_unitId => TryDropUnitToSquad(_unitId, squadId),
			null,
			_cell => PreviewCellToSquad(_cell, squadId),
			_unitId => PreviewUnitRequest(
				_unitId,
				SquadOperationRequest.MoveUnits(new[] { _unitId }, squadId)),
			_subgroupId => TryDropSubgroupToSquad(_subgroupId, squadId),
			_subgroupId => PreviewSubgroupToSquad(_subgroupId, squadId));

		GameObject iconColumn = new GameObject("SquadIconColumn", typeof(RectTransform));
		iconColumn.transform.SetParent(body.transform, false);
		VerticalLayoutGroup iconColumnLayout = iconColumn.AddComponent<VerticalLayoutGroup>();
		iconColumnLayout.spacing = 0f;
		iconColumnLayout.padding = new RectOffset(0, 0, Mathf.RoundToInt(c_SquadIconTopOffset), 0);
		iconColumnLayout.childControlWidth = true;
		iconColumnLayout.childControlHeight = true;
		iconColumnLayout.childForceExpandWidth = true;
		iconColumnLayout.childForceExpandHeight = false;
		iconColumnLayout.childAlignment = TextAnchor.UpperCenter;
		SetLayout(iconColumn, c_SquadIconSize, -1f, false, false);

		BuildSquadIcon(iconColumn.transform, _squad);

		GameObject rowsGo = new GameObject("SquadRows", typeof(RectTransform));
		rowsGo.transform.SetParent(body.transform, false);
		VerticalLayoutGroup rowsLayout = rowsGo.AddComponent<VerticalLayoutGroup>();
		rowsLayout.spacing = 4f;
		rowsLayout.padding = new RectOffset(0, 0, 0, 0);
		rowsLayout.childControlWidth = true;
		rowsLayout.childControlHeight = true;
		rowsLayout.childForceExpandWidth = true;
		rowsLayout.childForceExpandHeight = false;
		rowsLayout.childAlignment = TextAnchor.UpperLeft;
		LayoutElement rowsElement = rowsGo.AddComponent<LayoutElement>();
		rowsElement.flexibleWidth = 1f;

		SquadCardProjection projection = SquadLayoutProjector.Project(_squad, m_System.Rules);

		for (int i = 0; i < projection.Rows.Count; i++)
		{
			SquadRowProjection row = projection.Rows[i];
			RectTransform rowRect = CreateRow("Row_" + row.RowIndex, rowsGo.transform, -1f);
			HorizontalLayoutGroup rowLayout = rowRect.GetComponent<HorizontalLayoutGroup>();
			rowLayout.childForceExpandWidth = false;
			rowLayout.childForceExpandHeight = false;
			rowLayout.childControlHeight = true;
			rowLayout.childAlignment = TextAnchor.UpperLeft;

			if (row.HasLabel)
				CreateRowPlank(rowRect, _squad, row);

			for (int j = 0; j < row.Subgroups.Count; j++)
				BuildSubgroupBlock(rowRect, _squad, row.Subgroups[j], row.RowIndex);

			int rowInsertIndex = ResolveRowInsertIndex(_squad, row);
			if (CanAddSubgroup(_squad))
			{
				Button rowAdd = CreatePlusButton(
					rowRect,
					c_SubgroupWidth,
					() => AddSubgroup(_squad.Id, rowInsertIndex),
					true);
				rowAdd.gameObject.name = "AddRowSubgroupButton";
				LayoutElement addLayout = rowAdd.GetComponent<LayoutElement>();
				if (addLayout != null)
				{
					addLayout.preferredWidth = c_SubgroupWidth;
					addLayout.minWidth = c_SubgroupWidth;
					addLayout.flexibleWidth = 0f;
					addLayout.preferredHeight = c_SubgroupWidth;
					addLayout.minHeight = c_SubgroupWidth;
					addLayout.flexibleHeight = 0f;
				}

				Image addImage = rowAdd.GetComponent<Image>();
				if (addImage != null)
					addImage.color = new Color(SquadCellIdleColor.r, SquadCellIdleColor.g, SquadCellIdleColor.b, 0.05f);

				ConfigureAddSubgroupDropTarget(rowAdd, _squad, rowInsertIndex);
			}
		}

		if (projection.Rows.Count == 0)
			BuildEmptySubgroupAddControl(rowsGo.transform, _squad);

		if (!_nested)
		{
			BuildSquadVehicleBlock(card.transform, _squad);
			BuildTransportCell(card.transform, _squad);
		}

		m_CardById[_squad.Id] = card.transform as RectTransform;
	}

	private void BuildSquadCardHeader(Transform _parent, SquadDefinition _squad)
	{
		GameObject header = CreateBackground("SquadCardHeader", _parent, InventoryUiTheme.TitleBar);
		SetLayout(header, -1f, c_SquadHeaderHeight, true, false);

		HorizontalLayoutGroup layout = header.AddComponent<HorizontalLayoutGroup>();
		layout.spacing = 6f;
		layout.padding = new RectOffset(6, 6, 2, 2);
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = false;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.MiddleLeft;

		string title = !string.IsNullOrWhiteSpace(_squad.DisplayName)
			? _squad.DisplayName
			: $"Отряд {_squad.DisplayNumber}";
		CreateText(
			header.transform,
			title,
			11f,
			TextAlignmentOptions.MidlineLeft,
			InventoryUiTheme.PrimaryText,
			true);
	}

	private void BuildSquadIcon(Transform _parent, SquadDefinition _squad)
	{
		GameObject iconGo = CreateBackground("SquadIcon", _parent, SquadCellIdleColor);
		SetLayout(iconGo, c_SquadIconSize, c_SquadIconSize, false, false);

		Button button = iconGo.AddComponent<Button>();
		button.targetGraphic = iconGo.GetComponent<Image>();
		ApplyBoardButtonTint(button);
		SquadId iconSquadId = _squad.Id;
		button.onClick.AddListener(() =>
		{
			SquadCardDrag drag = iconGo.GetComponentInParent<SquadCardDrag>();
			if (drag != null && drag.ConsumeSuppressedClick())
				return;

			bool doubleClick = RegisterSquadClick(iconSquadId);
			SelectSquad(iconSquadId);
			if (doubleClick)
				RequestSquadPreview(iconSquadId);
		});

		CreateTextStretch(
			iconGo.transform,
			_squad.DisplayNumber.ToString(),
			16f,
			TextAlignmentOptions.Midline,
			InventoryUiTheme.PrimaryText);

		SquadContextMenuTrigger menu = iconGo.AddComponent<SquadContextMenuTrigger>();
		menu.Configure(position => ShowSquadMenu(_squad.Id, position));
		AddCardSelector(CardSelectorKind.SquadIcon, _squad.Id, default, -1, default, button);
	}

	private void CreateRowPlank(Transform _parent, SquadDefinition _squad, SquadRowProjection _row)
	{
		Button button = CreateButton(
			_parent,
			_row.Label,
			() => SelectRow(_squad.Id, _row.RowIndex),
			c_RowPlankWidth,
			22f);
		LayoutElement layout = button.GetComponent<LayoutElement>();
		if (layout != null)
		{
			layout.preferredHeight = 0f;
			layout.minHeight = 22f;
			layout.flexibleHeight = 1f;
		}

		AddCardSelector(CardSelectorKind.Row, _squad.Id, default, _row.RowIndex, default, button);
	}

	private void BuildSubgroupBlock(
		Transform _parent,
		SquadDefinition _squad,
		SquadSubgroupProjection _subgroup,
		int _rowIndex)
	{
		GameObject block = SquadUiPrefabs.Instantiate(SquadUiPrefabs.MissionPrepSubgroup, _parent);
		if (block == null)
			block = CreateBackground("Subgroup_" + _subgroup.DisplayNumber, _parent, InventoryUiTheme.UnitCellNormal);
		block.name = "Subgroup_" + _subgroup.DisplayNumber;

		Image blockImage = block.GetComponent<Image>();
		if (blockImage == null)
			blockImage = block.AddComponent<Image>();
		blockImage.color = SquadCellBackgroundColor;

		SetLayout(block, c_SubgroupWidth, -1f, false, false);
		VerticalLayoutGroup layout = block.GetComponent<VerticalLayoutGroup>();
		if (layout == null)
			layout = block.AddComponent<VerticalLayoutGroup>();
		layout.spacing = 2f;
		layout.padding = new RectOffset(3, 3, 3, 3);
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.UpperCenter;

		SquadId squadId = _squad.Id;
		SubgroupId subgroupId = _subgroup.Id;
		SquadContextMenuTrigger subgroupMenu = block.AddComponent<SquadContextMenuTrigger>();
		subgroupMenu.Configure(position => ShowSubgroupRemoveButton(squadId, subgroupId, block.transform as RectTransform));
		MissionPrepSquadBoardDropZone blockZone = block.AddComponent<MissionPrepSquadBoardDropZone>();
		blockZone.Configure(
			_cell => TryDropCellToSubgroup(_cell, squadId, subgroupId),
			_unitId => TryDropUnitToSubgroup(_unitId, squadId, subgroupId),
			null,
			_cell => PreviewCellToSubgroup(_cell, squadId, subgroupId),
			_unitId => PreviewUnitRequest(
				_unitId,
				SquadOperationRequest.MoveUnits(new[] { _unitId }, squadId, subgroupId)));

		Button plate = CreateButton(
			block.transform,
			_subgroup.DisplayNumber.ToString(),
			null,
			22f,
			c_GroupPlateHeight);
		plate.onClick.AddListener(() =>
		{
			SquadSubgroupDrag drag = plate.GetComponent<SquadSubgroupDrag>();
			if (drag != null && drag.ConsumeSuppressedClick())
				return;

			SelectSubgroup(squadId, subgroupId);
		});

		Image plateImage = plate.GetComponent<Image>();
		if (plateImage != null)
			plateImage.color = SquadCellIdleColor;

		SquadSubgroupDrag plateDrag = plate.gameObject.AddComponent<SquadSubgroupDrag>();
		plateDrag.Configure(squadId, subgroupId, block.transform as RectTransform);

		SquadContextMenuTrigger plateMenu = plate.gameObject.AddComponent<SquadContextMenuTrigger>();
		plateMenu.Configure(position => ShowSubgroupRemoveButton(squadId, subgroupId, block.transform as RectTransform));

		plate.transform.SetAsFirstSibling();
		LayoutElement plateLayout = plate.GetComponent<LayoutElement>();
		if (plateLayout != null)
		{
			plateLayout.preferredWidth = 0f;
			plateLayout.minWidth = 0f;
			plateLayout.flexibleWidth = 1f;
			plateLayout.preferredHeight = c_GroupPlateHeight;
			plateLayout.minHeight = c_GroupPlateHeight;
			plateLayout.flexibleHeight = 0f;
		}
		AddCardSelector(CardSelectorKind.Group, squadId, subgroupId, _rowIndex, default, plate);
		CreateSubgroupRemoveButton(block.transform, squadId, subgroupId);

		Transform gridTransform = block.transform.Find("Grid");
		GameObject gridGo = gridTransform != null
			? gridTransform.gameObject
			: new GameObject("Grid", typeof(RectTransform));
		if (gridTransform == null)
			gridGo.transform.SetParent(block.transform, false);

		GridLayoutGroup grid = gridGo.GetComponent<GridLayoutGroup>();
		if (grid == null)
			grid = gridGo.AddComponent<GridLayoutGroup>();
		grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
		grid.constraintCount = Mathf.Max(1, _subgroup.GridColumns);
		grid.cellSize = new Vector2(c_UnitWidth, c_UnitCellHeight);
		grid.spacing = new Vector2(c_UnitSpacing, c_UnitSpacing);
		grid.padding = new RectOffset(0, 0, 0, 0);
		grid.childAlignment = TextAnchor.UpperLeft;

		int maxRows = Mathf.Max(
			1,
			Mathf.CeilToInt(m_System.Rules.MaxUnitsPerSubgroup / (float)grid.constraintCount));
		int rows = Mathf.Max(maxRows, _subgroup.GridRows);
		SetLayout(
			gridGo,
			-1f,
			rows * c_UnitCellHeight + Mathf.Max(0, rows - 1) * c_UnitSpacing,
			true,
			false);

		int groupCapacity = m_System.Rules.MaxUnitsPerSubgroup;
		int groupEmpty = Mathf.Max(0, groupCapacity - _subgroup.UnitIds.Count);
		bool squadHasRoom = _squad.UnitCount < GetEffectiveMaxUnits(_squad);
		int allowedEmpty = groupEmpty > 0 && squadHasRoom ? 1 : 0;

		int slotCount = _subgroup.UnitIds.Count + allowedEmpty;
		for (int slot = 0; slot < slotCount; slot++)
		{
			if (slot < _subgroup.UnitIds.Count)
				CreateUnitButton(gridGo.transform, _squad, _subgroup, _subgroup.UnitIds[slot], _rowIndex);
			else
				CreateEmptySlot(gridGo.transform, _squad, _subgroup);
		}

		Transform removeButton = block.transform.Find("SubgroupRemoveButton");
		if (removeButton != null)
			removeButton.SetAsLastSibling();
	}

	private void CreateSubgroupRemoveButton(Transform _block, SquadId _squadId, SubgroupId _subgroupId)
	{
		Button remove = CreateButton(_block, "×", null, 16f, 16f);
		remove.gameObject.name = "SubgroupRemoveButton";

		LayoutElement layout = remove.GetComponent<LayoutElement>();
		if (layout != null)
			layout.ignoreLayout = true;

		RectTransform rect = remove.transform as RectTransform;
		if (rect != null)
		{
			rect.anchorMin = new Vector2(1f, 1f);
			rect.anchorMax = new Vector2(1f, 1f);
			rect.pivot = new Vector2(1f, 1f);
			rect.anchoredPosition = new Vector2(-1f, -1f);
			rect.sizeDelta = new Vector2(16f, 16f);
		}

		Image image = remove.GetComponent<Image>();
		if (image != null)
		{
			image.color = SquadCellIdleColor;
			image.raycastTarget = true;
		}

		TMP_Text label = remove.GetComponentInChildren<TMP_Text>(true);
		if (label != null)
		{
			label.fontSize = 13f;
			label.color = InventoryUiTheme.PrimaryText;
		}

		remove.onClick.AddListener(() => HandleClearSubgroup(_squadId, _subgroupId));
		remove.gameObject.SetActive(false);
	}

	private void CreateUnitButton(
		Transform _parent,
		SquadDefinition _squad,
		SquadSubgroupProjection _subgroup,
		UnitId _unitId,
		int _rowIndex)
	{
		GameObject buttonGo = SquadUiPrefabs.Instantiate(SquadUiPrefabs.MissionPrepUnit, _parent);
		if (buttonGo == null)
			buttonGo = CreateBackground("UnitButton", _parent, SquadCellIdleColor);
		buttonGo.name = "UnitButton";

		Image buttonImage = buttonGo.GetComponent<Image>();
		if (buttonImage == null)
			buttonImage = buttonGo.AddComponent<Image>();
		buttonImage.color = SquadCellIdleColor;

		Button button = buttonGo.GetComponent<Button>();
		if (button == null)
			button = buttonGo.AddComponent<Button>();
		button.targetGraphic = buttonImage;
		ApplyBoardButtonTint(button);

		SquadId squadId = _squad.Id;
		SubgroupId subgroupId = _subgroup.Id;
		UnitId unitId = _unitId;

		button.onClick.AddListener(() =>
		{
			SquadBoardUnitDrag drag = buttonGo.GetComponent<SquadBoardUnitDrag>();
			if (drag != null && drag.ConsumeSuppressedClick())
				return;

			bool doubleClick = RegisterUnitClick(unitId);
			HandleUnitClicked(unitId, squadId, subgroupId, doubleClick);
			if (doubleClick)
				RequestUnitPreview(unitId);
		});

		SquadBoardUnitDrag unitDrag = buttonGo.AddComponent<SquadBoardUnitDrag>();
		unitDrag.Configure(this, unitId);

		SquadContextMenuTrigger unitMenu = buttonGo.AddComponent<SquadContextMenuTrigger>();
		unitMenu.Configure(position => ShowUnitMenu(unitId, squadId, subgroupId, position));

		UnitId targetUnitId = _unitId;
		MissionPrepSquadBoardDropZone cellZone = buttonGo.AddComponent<MissionPrepSquadBoardDropZone>();
		cellZone.Configure(
			_cell => TryDropCellOntoUnit(_cell, squadId, subgroupId),
			_draggedUnitId => TryDropUnitOntoUnit(_draggedUnitId, targetUnitId),
			null,
			_cell => PreviewCellOntoUnit(_cell, squadId, subgroupId),
			_draggedUnitId => PreviewSwapUnit(_draggedUnitId, targetUnitId));
		cellZone.SetTargetRole(SquadBoardDropTargetRole.UnitSlot);

		CreateUnitNameLabel(buttonGo, unitId);
		AddCardSelector(CardSelectorKind.Unit, squadId, subgroupId, _rowIndex, unitId, button);
	}

	public const float UnitCellCallsignFontSize = 10f;

	public static string FitUnitCallsign(string _callsign, TextMeshProUGUI _label, float _maxWidth)
	{
		if (string.IsNullOrWhiteSpace(_callsign))
			return string.Empty;

		string full = _callsign.Trim();
		if (_label == null || _maxWidth <= 0f)
			return full;

		if (_label.font == null)
			_label.font = TMP_Settings.defaultFontAsset;

		if (_label.GetPreferredValues(full, 0f, 0f).x <= _maxWidth)
			return full;

		for (int length = full.Length - 1; length >= 1; length--)
		{
			string candidate = full.Substring(0, length).TrimEnd() + ".";
			if (_label.GetPreferredValues(candidate, 0f, 0f).x <= _maxWidth)
				return candidate;
		}

		return ".";
	}

	private void CreateUnitNameLabel(GameObject _cell, UnitId _unitId)
	{
		string displayName = ResolveUnitName(_unitId);
		GameObject textGo = new GameObject("UnitName", typeof(RectTransform));
		textGo.transform.SetParent(_cell.transform, false);
		TextMeshProUGUI text = textGo.AddComponent<TextMeshProUGUI>();
		text.fontSize = UnitCellCallsignFontSize;
		text.enableAutoSizing = false;
		text.alignment = TextAlignmentOptions.Bottom;
		text.color = InventoryUiTheme.PrimaryText;
		text.raycastTarget = false;
		text.enableWordWrapping = false;
		text.overflowMode = TextOverflowModes.Truncate;
		text.text = FitUnitCallsign(displayName, text, c_UnitWidth - 5f);

		RectTransform textRect = textGo.transform as RectTransform;
		textRect.anchorMin = new Vector2(0f, 0f);
		textRect.anchorMax = new Vector2(1f, 0f);
		textRect.pivot = new Vector2(0.5f, 0f);
		textRect.anchoredPosition = Vector2.zero;
		textRect.sizeDelta = new Vector2(-4f, 14f);

		UiDescriptionHover hover = _cell.AddComponent<UiDescriptionHover>();
		hover.Configure(
			displayName,
			BuildUnitHoverDescription(_unitId, displayName),
			_cell.transform as RectTransform);
	}

	private static string BuildUnitHoverDescription(UnitId _unitId, string _callsign)
	{
		if (!UnitPersistentId.TryResolve(_unitId, out GameObject unitRoot) || unitRoot == null)
			return string.Empty;

		List<string> parts = new List<string>(3);
		string fullName = UnitCellDisplayBinder.ResolveUnitName(unitRoot);
		if (!string.IsNullOrWhiteSpace(fullName)
		    && !string.Equals(fullName, _callsign, StringComparison.OrdinalIgnoreCase))
			parts.Add(fullName);

		string rank = UnitCellDisplayBinder.ResolveRankName(unitRoot);
		if (!string.IsNullOrWhiteSpace(rank))
			parts.Add(rank);

		string preset = UnitCellDisplayBinder.ResolvePresetName(unitRoot);
		if (!string.IsNullOrWhiteSpace(preset))
			parts.Add(preset);

		return string.Join(" · ", parts);
	}

	private void CreateEmptySlot(Transform _parent, SquadDefinition _squad, SquadSubgroupProjection _subgroup)
	{
		GameObject slot = CreateBackground("EmptySlot", _parent, new Color(1f, 1f, 1f, 0.06f));
		GameObject plus = new GameObject("Plus", typeof(RectTransform));
		plus.transform.SetParent(slot.transform, false);

		RectTransform plusRect = plus.transform as RectTransform;
		plusRect.anchorMin = Vector2.zero;
		plusRect.anchorMax = Vector2.one;
		plusRect.offsetMin = Vector2.zero;
		plusRect.offsetMax = Vector2.zero;

		TextMeshProUGUI plusText = plus.AddComponent<TextMeshProUGUI>();
		plusText.text = "+";
		plusText.fontSize = 16f;
		plusText.alignment = TextAlignmentOptions.Midline;
		plusText.color = InventoryUiTheme.SectionHeaderText;
		plusText.raycastTarget = false;

		SquadId squadId = _squad.Id;
		SubgroupId subgroupId = _subgroup.Id;
		MissionPrepSquadBoardDropZone zone = slot.AddComponent<MissionPrepSquadBoardDropZone>();
		zone.Configure(
			_cell => TryDropCellToSubgroup(_cell, squadId, subgroupId),
			_unitId => TryDropUnitToSubgroup(_unitId, squadId, subgroupId),
			null,
			_cell => PreviewCellToSubgroup(_cell, squadId, subgroupId),
			_unitId => PreviewUnitRequest(
				_unitId,
				SquadOperationRequest.MoveUnits(new[] { _unitId }, squadId, subgroupId)));
		zone.SetTargetRole(SquadBoardDropTargetRole.UnitSlot);
	}

	private void BuildEmptySubgroupAddControl(Transform _parent, SquadDefinition _squad)
	{
		GameObject row = new GameObject("AddSubgroupRow", typeof(RectTransform));
		row.transform.SetParent(_parent, false);

		HorizontalLayoutGroup layout = row.AddComponent<HorizontalLayoutGroup>();
		layout.spacing = 0f;
		layout.padding = new RectOffset(0, 0, 0, 0);
		layout.childControlWidth = false;
		layout.childControlHeight = false;
		layout.childForceExpandWidth = false;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.MiddleLeft;
		SetLayout(row, -1f, c_SubgroupWidth, true, false);

		if (!CanAddSubgroup(_squad))
			return;

		Button plus = CreatePlusButton(
			row.transform,
			c_SubgroupWidth,
			() => AddSubgroup(_squad.Id),
			true);
		Image plusImage = plus.GetComponent<Image>();
		if (plusImage != null)
			plusImage.color = new Color(SquadCellIdleColor.r, SquadCellIdleColor.g, SquadCellIdleColor.b, 0.05f);
		plus.gameObject.name = "AddSubgroupButton";
		ConfigureAddSubgroupDropTarget(plus, _squad, _squad.SubgroupCount);
	}

	private void ConfigureAddSubgroupDropTarget(
		Button _plus,
		SquadDefinition _squad,
		int _insertIndex)
	{
		if (_plus == null || _squad == null)
			return;

		SquadId squadId = _squad.Id;
		MissionPrepSquadBoardDropZone addZone = _plus.GetComponent<MissionPrepSquadBoardDropZone>();
		if (addZone == null)
			addZone = _plus.gameObject.AddComponent<MissionPrepSquadBoardDropZone>();

		addZone.Configure(
			_cell => TryDropCellToNewSubgroup(_cell, squadId, _insertIndex),
			_unitId => TryDropUnitToNewSubgroup(_unitId, squadId, _insertIndex),
			null,
			_cell => PreviewCellToNewSubgroup(_cell, squadId, _insertIndex),
			_unitId => PreviewUnitRequest(
				_unitId,
				SquadOperationRequest.MoveUnitsToNewSubgroup(
					new[] { _unitId },
					squadId,
					_insertIndex)));
		addZone.SetTargetRole(SquadBoardDropTargetRole.AddSubgroup);
	}

	private static int ResolveRowInsertIndex(SquadDefinition _squad, SquadRowProjection _row)
	{
		if (_squad == null || _row == null || _row.Subgroups.Count == 0)
			return _squad != null ? _squad.SubgroupCount : -1;

		SubgroupId lastId = _row.Subgroups[_row.Subgroups.Count - 1].Id;
		int index = _squad.IndexOfSubgroup(lastId);
		return index >= 0 ? index + 1 : _squad.SubgroupCount;
	}

	private bool CanAddSubgroup(SquadDefinition _squad)
	{
		if (_squad == null || m_System == null)
			return false;

		return _squad.SubgroupCount < m_System.Rules.MaxSubgroupsPerSquad
		       && _squad.UnitCount < GetEffectiveMaxUnits(_squad);
	}

	private int GetEffectiveMaxUnits(SquadDefinition _squad)
	{
		if (_squad == null || m_System == null)
			return 0;

		int limit = m_System.Rules.MaxUnitsPerSquad;
		VehicleId vehicleId = default;
		int otherSquadUnits = 0;

		if (_squad.AssignedVehicle.HasValue)
		{
			vehicleId = _squad.AssignedVehicle.Value;
			if (m_System.Repository.TryGetPassengerSquad(_squad.Id, out SquadId guestId))
			{
				SquadDefinition guest = m_System.Repository.GetSquad(guestId);
				if (guest != null)
					otherSquadUnits = guest.UnitCount;
			}
		}
		else if (_squad.TransportHostSquadId.HasValue)
		{
			SquadDefinition host = m_System.Repository.GetSquad(_squad.TransportHostSquadId.Value);
			if (host != null && host.AssignedVehicle.HasValue)
			{
				vehicleId = host.AssignedVehicle.Value;
				otherSquadUnits = host.UnitCount;
			}
		}

		if (vehicleId.IsEmpty
		    || !m_System.Validation.TryGetVehicleCapacity(vehicleId, out int capacity))
		{
			return limit;
		}

		return Mathf.Clamp(capacity - otherSquadUnits, 0, limit);
	}

	private void AddSubgroup(SquadId _squadId, int _insertIndex = -1)
	{
		if (m_System == null)
			return;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.AddSubgroup(_squadId, _insertIndex));
		if (result.IsSuccess)
			SelectSquad(_squadId);

		ApplyResult(result);
	}

	private void BuildTransportCell(Transform _parent, SquadDefinition _squad)
	{
		if (_parent == null || m_System == null || !_squad.AssignedVehicle.HasValue)
			return;

		GameObject cell = CreateBackground("SquadTransportCell", _parent, InventoryUiTheme.CellBackground);
		SetLayout(cell, -1f, -1f, true, false);
		VerticalLayoutGroup layout = cell.AddComponent<VerticalLayoutGroup>();
		layout.spacing = 2f;
		layout.padding = new RectOffset(4, 4, 3, 3);
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.UpperLeft;

		ContentSizeFitter fitter = cell.AddComponent<ContentSizeFitter>();
		fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
		fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		CreateText(
			cell.transform,
			"Транспорт",
			10f,
			TextAlignmentOptions.MidlineLeft,
			InventoryUiTheme.SectionHeaderText,
			true);

		GameObject content = new GameObject("TransportContent", typeof(RectTransform));
		content.transform.SetParent(cell.transform, false);
		VerticalLayoutGroup contentLayout = content.AddComponent<VerticalLayoutGroup>();
		contentLayout.spacing = 2f;
		contentLayout.padding = new RectOffset(0, 0, 0, 0);
		contentLayout.childControlWidth = true;
		contentLayout.childControlHeight = true;
		contentLayout.childForceExpandWidth = true;
		contentLayout.childForceExpandHeight = false;
		contentLayout.childAlignment = TextAnchor.UpperLeft;
		SetLayout(content, -1f, -1f, true, false);

		SquadId hostId = _squad.Id;
		MissionPrepTransportDropZone zone = cell.AddComponent<MissionPrepTransportDropZone>();
		zone.Configure(
			_guestId => TryAttachTransport(hostId, _guestId),
			_guestId => PreviewAttachTransport(hostId, _guestId));

		if (m_System.Repository.TryGetPassengerSquad(hostId, out SquadId guestId))
		{
			SquadDefinition guest = m_System.Repository.GetSquad(guestId);
			if (guest != null)
			{
				BuildSquadCard(guest, true, content.transform);
				return;
			}
		}

		CreateText(
			content.transform,
			"Перетащите сюда карточку отряда",
			10f,
			TextAlignmentOptions.Midline,
			InventoryUiTheme.SectionHeaderText,
			true);
	}

	private bool TryAttachTransport(SquadId _hostSquadId, SquadId _guestSquadId)
	{
		if (m_System == null)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.AttachTransport(_hostSquadId, _guestSquadId));
		ApplyResult(result);
		if (result.IsSuccess)
			RefreshBoard();
		return result.IsSuccess || result.IsNoOp;
	}

	private bool PreviewAttachTransport(SquadId _hostSquadId, SquadId _guestSquadId)
	{
		if (m_System == null)
			return false;

		SquadOperationRequest request =
			SquadOperationRequest.AttachTransport(_hostSquadId, _guestSquadId);
		SquadOperationPreview preview = m_System.Commands.Preview(request);
		ShowPreviewHint(request, preview);
		return preview.CanApply || preview.Status == SquadOperationStatus.NoOp;
	}

	private void BuildSquadVehicleBlock(Transform _parent, SquadDefinition _squad)
	{
		VehicleController vehicle = ResolveSquadVehicle(_squad);
		if (vehicle == null)
		{
			GameObject dropRow = CreateBackground(
				"SquadVehicleDrop",
				_parent,
				new Color(1f, 1f, 1f, 0.03f));

			HorizontalLayoutGroup dropLayout = dropRow.AddComponent<HorizontalLayoutGroup>();
			dropLayout.spacing = 6f;
			dropLayout.padding = new RectOffset(0, 6, 0, 0);
			dropLayout.childControlWidth = true;
			dropLayout.childControlHeight = true;
			dropLayout.childForceExpandWidth = false;
			dropLayout.childForceExpandHeight = false;
			dropLayout.childAlignment = TextAnchor.MiddleLeft;
			SetLayout(dropRow, -1f, c_CardVehicleRowHeight, true, false);

			Button plus = CreatePlusButton(dropRow.transform, c_CardVehicleRowHeight, null, true);
			plus.gameObject.name = "AddVehicleButton";
			CreateText(
				dropRow.transform,
				"Машина · перетащите из резерва",
				10f,
				TextAlignmentOptions.MidlineLeft,
				InventoryUiTheme.SectionHeaderText,
				true);

			MissionPrepSquadBoardDropZone zone = dropRow.AddComponent<MissionPrepSquadBoardDropZone>();
			zone.Configure(
				_cell => TryDropCellToSquadVehicle(_cell, _squad.Id),
				null,
				null,
				_cell => PreviewCellVehicle(_cell, _squad.Id),
				null);
			zone.SetTargetRole(SquadBoardDropTargetRole.VehicleSlot);
			return;
		}

		GameObject row = CreateBackground("SquadVehicleRow", _parent, InventoryUiTheme.CellBackground);
		SetLayout(row, -1f, c_CardVehicleRowHeight, true, false);
		HorizontalLayoutGroup rowLayout = row.AddComponent<HorizontalLayoutGroup>();
		rowLayout.spacing = 4f;
		rowLayout.padding = new RectOffset(6, 6, 2, 2);
		rowLayout.childControlWidth = true;
		rowLayout.childControlHeight = true;
		rowLayout.childForceExpandWidth = false;
		rowLayout.childForceExpandHeight = false;
		rowLayout.childAlignment = TextAnchor.MiddleLeft;

		GameObject icon = CreateBackground("VehicleIcon", row.transform, InventoryUiTheme.TitleBar);
		SetLayout(icon, 20f, 20f, false, false);

		CreateText(
			row.transform,
			VehicleCellDisplayBinder.ResolveVehicleName(vehicle),
			11f,
			TextAlignmentOptions.MidlineLeft,
			InventoryUiTheme.PrimaryText,
			true);

		CreateText(
			row.transform,
			VehicleCellDisplayBinder.ResolveSeatSummary(vehicle),
			10f,
			TextAlignmentOptions.MidlineRight,
			InventoryUiTheme.SectionHeaderText,
			false,
			52f);

		TMP_Text arrow = CreateText(
			row.transform,
			"▸",
			12f,
			TextAlignmentOptions.Midline,
			InventoryUiTheme.SectionHeaderText,
			false,
			14f);

		Button removeVehicle = CreateButton(
			row.transform,
			"×",
			() => ExecuteMenuRequest(SquadOperationRequest.UnassignVehicle(_squad.Id)),
			18f,
			18f);
		removeVehicle.gameObject.name = "RemoveVehicleButton";

		MissionPrepSquadBoardDropZone vehicleZone = row.AddComponent<MissionPrepSquadBoardDropZone>();
		vehicleZone.Configure(
			_cell => TryDropCellToSquadVehicle(_cell, _squad.Id),
			null,
			null,
			_cell => PreviewCellVehicle(_cell, _squad.Id),
			null);
		vehicleZone.SetTargetRole(SquadBoardDropTargetRole.VehicleSlot);

		MissionPrepVehicleRosterBlock group = row.AddComponent<MissionPrepVehicleRosterBlock>();
		group.SetVehicle(vehicle);
		group.AddMember(row.transform as RectTransform);

		List<VehicleSeatLayout.SeatBinding> seats = new List<VehicleSeatLayout.SeatBinding>(8);
		if (vehicle.Seats != null)
			vehicle.Seats.CollectConfiguredBoardingSeats(seats);
		float width = ResolveCardVehicleWidth();

		SquadId vehicleSquadId = _squad.Id;
		VehicleId rowVehicleId = VehiclePersistentId.EnsureFor(vehicle.gameObject);
		Button button = row.AddComponent<Button>();
		button.targetGraphic = row.GetComponent<Image>();
		ApplyBoardButtonTint(button);
		button.onClick.AddListener(() =>
		{
			SquadCardDrag drag = row.GetComponentInParent<SquadCardDrag>();
			if (drag != null && drag.ConsumeSuppressedClick())
				return;

			bool doubleClick = RegisterVehicleClick(rowVehicleId);
			if (doubleClick)
			{
				RequestSquadVehiclePreview(vehicleSquadId, rowVehicleId);
				return;
			}

			group.ToggleExpanded();
			arrow.text = group.IsExpanded ? "▾" : "▸";
			if (m_CardList != null)
				LayoutRebuilder.ForceRebuildLayoutImmediate(m_CardList);
			if (m_MissionContent != null)
				LayoutRebuilder.ForceRebuildLayoutImmediate(m_MissionContent);
		});

		SquadContextMenuTrigger menu = row.AddComponent<SquadContextMenuTrigger>();
		menu.Configure(position => ShowSquadMenu(_squad.Id, position));

		InventoryPanelSectionHeader boardingHeader = InventoryPanelSectionHeader.Ensure(
			_parent,
			"SquadBoardingHeader",
			"mission_prep.section.boarding",
			"Посадочные места");
		if (boardingHeader != null)
			group.AddCollapsibleMember(boardingHeader.transform as RectTransform);

		CreateCardVehicleSeats(_parent, group, vehicle, seats, width);
		group.SetExpanded(false);
	}

	private void CreateCardVehicleSeats(
		Transform _parent,
		MissionPrepVehicleRosterBlock _group,
		VehicleController _vehicle,
		List<VehicleSeatLayout.SeatBinding> _seats,
		float _width)
	{
		if (_parent == null || _group == null || _vehicle == null || _seats == null)
			return;

		for (int i = 0; i < _seats.Count; i++)
		{
			GameObject seatGo = new GameObject($"SquadSeat_{i}", typeof(RectTransform));
			seatGo.transform.SetParent(_parent, false);
			MissionPrepVehicleSeatSlotView seat = seatGo.AddComponent<MissionPrepVehicleSeatSlotView>();
			seat.Configure(
				_vehicle,
				_seats[i].SeatId,
				m_Spawner.VehicleAssignments,
				m_Spawner.UnitCellPrefab,
				HandleSeatUnitClicked,
				_width);
			_group.AddCollapsibleMember(seatGo.transform as RectTransform);
		}
	}

	private VehicleController ResolveSquadVehicle(SquadDefinition _squad)
	{
		if (_squad == null || !_squad.AssignedVehicle.HasValue)
			return null;

		return VehiclePersistentId.TryResolve(_squad.AssignedVehicle.Value, out VehicleController vehicle)
			? vehicle
			: null;
	}

	private float ResolveCardVehicleWidth()
	{
		float width = m_MissionContent != null ? m_MissionContent.rect.width - 16f : 0f;
		return width >= 280f ? width : 360f;
	}

	private void HandleSeatUnitClicked(MissionPrepUnitCellView _cell)
	{
		if (_cell == null || _cell.BoundUnitRoot == null || m_System == null)
			return;

		UnitId unitId = UnitPersistentId.EnsureFor(_cell.BoundUnitRoot);
		if (unitId.IsEmpty)
			return;

		bool doubleClick = RegisterUnitClick(unitId);
		if (m_System.Repository.TryGetMembership(unitId, out SquadMembership membership))
			HandleUnitClicked(unitId, membership.SquadId, membership.SubgroupId, false);
		if (doubleClick)
			RequestUnitPreview(unitId);
	}

	private void HandleUnitClicked(
		UnitId _unitId,
		SquadId _squadId,
		SubgroupId _subgroupId,
		bool _openEquipment)
	{
		m_EditorKind = EditorSelectionKind.Unit;
		m_EditorSquad = _squadId;
		m_EditorSubgroup = _subgroupId;
		m_EditorRow = -1;
		m_EditorUnit = _unitId;

		m_InspectorSuppressed = _openEquipment;
		RefreshInspector();
		ApplyCardSelectionVisuals();

		if (!UnitPersistentId.TryResolve(_unitId, out GameObject unitRoot) || unitRoot == null)
			return;

		m_Screen?.SelectUnitForEditing(unitRoot);
	}

	private void ShowUnitMenu(
		UnitId _unitId,
		SquadId _squadId,
		SubgroupId _subgroupId,
		Vector2 _screenPosition)
	{
		if (m_System == null)
			return;

		HideSubgroupRemoveButton();

		SquadOperationRequest removeFromMission =
			SquadOperationRequest.RemoveUnitsFromMission(new[] { _unitId });
		SquadOperationRequest disband = SquadOperationRequest.DisbandSquad(_squadId);

		List<SquadContextMenuItem> items = new List<SquadContextMenuItem>(3)
		{
			BuildMenuAction("В резерв", removeFromMission, () => ExecuteMenuRequest(removeFromMission)),
			BuildMenuAction("Расформировать отряд", disband, () => ExecuteMenuRequest(disband)),
			BuildEquipmentItem(_unitId)
		};

		SquadContextMenuController.Show(_screenPosition, items);
	}

	private void ShowSubgroupRemoveButton(
		SquadId _squadId,
		SubgroupId _subgroupId,
		RectTransform _block)
	{
		if (m_System == null || _block == null)
			return;

		SquadDefinition squad = m_System.Repository.GetSquad(_squadId);
		SubgroupDefinition subgroup = squad != null ? squad.FindSubgroup(_subgroupId) : null;
		if (subgroup == null || subgroup.UnitCount == 0)
			return;

		SquadContextMenuController.Hide();
		HideSubgroupRemoveButton();
		Transform existing = _block.Find("SubgroupRemoveButton");
		if (existing == null)
			return;

		existing.SetAsLastSibling();
		existing.gameObject.SetActive(true);
		m_SubgroupRemoveButton = existing.gameObject;
	}

	private void HideSubgroupRemoveButton()
	{
		if (m_SubgroupRemoveButton != null)
			m_SubgroupRemoveButton.SetActive(false);

		m_SubgroupRemoveButton = null;
	}

	private void UpdateSubgroupRemoveButtonDismissal()
	{
		if (m_SubgroupRemoveButton == null)
			return;

		if (!m_SubgroupRemoveButton.activeInHierarchy)
		{
			m_SubgroupRemoveButton = null;
			return;
		}

		Mouse mouse = Mouse.current;
		if (mouse == null || !mouse.leftButton.wasPressedThisFrame)
			return;

		RectTransform rect = m_SubgroupRemoveButton.transform as RectTransform;
		if (rect == null
		    || !RectTransformUtility.RectangleContainsScreenPoint(rect, mouse.position.ReadValue(), null))
		{
			HideSubgroupRemoveButton();
		}
	}

	private void ShowSquadMenu(SquadId _squadId, Vector2 _screenPosition)
	{
		if (m_System == null)
			return;

		HideSubgroupRemoveButton();
		SquadDefinition squad = m_System.Repository.GetSquad(_squadId);
		if (squad == null)
			return;

		List<SquadContextMenuItem> items = new List<SquadContextMenuItem>(6);
		SquadOperationRequest numberUp = SquadOperationRequest.SetIdentity(
			_squadId,
			squad.DisplayNumber + 1,
			squad.DisplayName);
		items.Add(BuildMenuAction(
			"Номер +1",
			numberUp,
			() => ExecuteMenuRequest(numberUp)));

		if (squad.DisplayNumber > 1)
		{
			SquadOperationRequest numberDown = SquadOperationRequest.SetIdentity(
				_squadId,
				squad.DisplayNumber - 1,
				squad.DisplayName);
			items.Add(BuildMenuAction(
				"Номер −1",
				numberDown,
				() => ExecuteMenuRequest(numberDown)));
		}

		SquadOperationRequest disband = SquadOperationRequest.DisbandSquad(_squadId);
		items.Add(BuildMenuAction(
			"Расформировать",
			disband,
			() => ExecuteMenuRequest(disband)));

		if (squad.AssignedVehicle.HasValue)
		{
			SquadOperationRequest unassign = SquadOperationRequest.UnassignVehicle(_squadId);
			items.Add(BuildMenuAction(
				"Открепить машину",
				unassign,
				() => ExecuteMenuRequest(unassign)));
		}

		if (squad.TransportHostSquadId.HasValue)
		{
			SquadOperationRequest detach = SquadOperationRequest.DetachTransport(_squadId);
			items.Add(BuildMenuAction(
				"Открепить от транспорта",
				detach,
				() => ExecuteMenuRequest(detach)));
		}

		SquadContextMenuController.Show(_screenPosition, items);
	}

	private SquadContextMenuItem BuildMenuAction(
		string _label,
		SquadOperationRequest _request,
		Action _action)
	{
		SquadOperationPreview preview = m_System.Commands.Preview(_request);
		return new SquadContextMenuItem
		{
			Label = _label,
			Enabled = preview.CanApply,
			Reason = preview.CanApply ? null : SquadValidationText.First(preview.Validation),
			Action = _action
		};
	}

	private SquadContextMenuItem BuildEquipmentItem(UnitId _unitId)
	{
		return new SquadContextMenuItem
		{
			Label = "Открыть снаряжение",
			Enabled = m_Screen != null,
			Reason = m_Screen != null ? null : "недоступно",
			Action = () => OpenUnitEquipment(_unitId)
		};
	}

	private void OpenUnitEquipment(UnitId _unitId)
	{
		if (m_Screen == null
		    || !UnitPersistentId.TryResolve(_unitId, out GameObject unitRoot)
		    || unitRoot == null)
		{
			return;
		}

		m_InspectorSuppressed = true;
		m_Screen.SelectUnitForEditing(unitRoot);
	}

	private void ExecuteMenuRequest(SquadOperationRequest _request)
	{
		if (m_System == null)
			return;

		SquadOperationResult result = m_System.Commands.Execute(_request);
		ApplyResult(result);
	}

	private static List<UnitId> CollectSquadUnits(SquadDefinition _squad)
	{
		List<UnitId> units = new List<UnitId>(_squad.UnitCount);
		for (int i = 0; i < _squad.Subgroups.Count; i++)
		{
			SubgroupDefinition subgroup = _squad.Subgroups[i];
			for (int j = 0; j < subgroup.UnitIds.Count; j++)
				units.Add(subgroup.UnitIds[j]);
		}

		return units;
	}

	private void SelectSquad(SquadId _squadId)
	{
		m_InspectorSuppressed = false;
		m_EditorKind = EditorSelectionKind.Squad;
		m_EditorSquad = _squadId;
		m_EditorSubgroup = default;
		m_EditorRow = -1;
		m_EditorUnit = default;
		RefreshInspector();
		ApplyCardSelectionVisuals();
	}

	private void SelectSubgroup(SquadId _squadId, SubgroupId _subgroupId)
	{
		m_InspectorSuppressed = false;
		m_EditorKind = EditorSelectionKind.Subgroup;
		m_EditorSquad = _squadId;
		m_EditorSubgroup = _subgroupId;
		m_EditorRow = -1;
		m_EditorUnit = default;
		RefreshInspector();
		ApplyCardSelectionVisuals();
	}

	private void SelectRow(SquadId _squadId, int _rowIndex)
	{
		m_InspectorSuppressed = false;
		m_EditorKind = EditorSelectionKind.Row;
		m_EditorSquad = _squadId;
		m_EditorSubgroup = default;
		m_EditorRow = _rowIndex;
		m_EditorUnit = default;
		RefreshInspector();
		ApplyCardSelectionVisuals();
	}

	private bool RegisterUnitClick(UnitId _unitId)
	{
		bool doubleClick = _unitId == m_LastClickedUnit
		                   && Time.unscaledTime - m_LastClickTime <= c_DoubleClickSeconds;
		m_LastClickedUnit = _unitId;
		m_LastClickTime = doubleClick ? -1f : Time.unscaledTime;
		return doubleClick;
	}

	private bool RegisterSquadClick(SquadId _squadId)
	{
		bool doubleClick = _squadId == m_LastClickedSquad
		                   && Time.unscaledTime - m_LastSquadClickTime <= c_DoubleClickSeconds;
		m_LastClickedSquad = _squadId;
		m_LastSquadClickTime = doubleClick ? -1f : Time.unscaledTime;
		return doubleClick;
	}

	private bool RegisterVehicleClick(VehicleId _vehicleId)
	{
		bool doubleClick = _vehicleId == m_LastClickedVehicle
		                   && Time.unscaledTime - m_LastVehicleClickTime <= c_DoubleClickSeconds;
		m_LastClickedVehicle = _vehicleId;
		m_LastVehicleClickTime = doubleClick ? -1f : Time.unscaledTime;
		return doubleClick;
	}

	private static void RequestSquadPreview(SquadId _squadId)
	{
		CampSquadPreviewBridge.Instance?.RequestSquad(_squadId);
	}

	private static void RequestSquadVehiclePreview(SquadId _squadId, VehicleId _vehicleId)
	{
		CampSquadPreviewBridge.Instance?.RequestSquadVehicle(_squadId, _vehicleId);
	}

	private static void RequestUnitPreview(UnitId _unitId)
	{
		CampSquadPreviewBridge.Instance?.RequestUnit(_unitId);
	}

	private static void RequestParkingPreview(VehicleId _vehicleId)
	{
		CampSquadPreviewBridge.Instance?.RequestParkingVehicle(_vehicleId);
	}

	private void AddCardSelector(
		CardSelectorKind _kind,
		SquadId _squadId,
		SubgroupId _subgroupId,
		int _rowIndex,
		UnitId _unitId,
		Button _button)
	{
		if (_button == null)
			return;

		Image image = _button.targetGraphic as Image;
		if (image == null)
			image = _button.GetComponent<Image>();
		if (image == null)
			return;

		m_CardSelectors.Add(new CardSelectorView
		{
			Kind = _kind,
			SquadId = _squadId,
			SubgroupId = _subgroupId,
			RowIndex = _rowIndex,
			UnitId = _unitId,
			Button = _button,
			Image = image,
			NormalColor = image.color
		});
		AddSelectorHover(_button, _kind, _squadId, _subgroupId, _rowIndex, _unitId);
	}

	private void AddSelectorHover(
		Button _button,
		CardSelectorKind _kind,
		SquadId _squadId,
		SubgroupId _subgroupId,
		int _rowIndex,
		UnitId _unitId)
	{
		if (_button == null)
			return;

		SelectorHoverRelay relay = _button.gameObject.GetComponent<SelectorHoverRelay>();
		if (relay == null)
			relay = _button.gameObject.AddComponent<SelectorHoverRelay>();
		relay.Initialize(this, _kind, _squadId, _subgroupId, _rowIndex, _unitId);
	}

	private void SetSelectorHover(
		CardSelectorKind _kind,
		SquadId _squadId,
		SubgroupId _subgroupId,
		int _rowIndex,
		UnitId _unitId,
		bool _hovered)
	{
		if (_hovered)
		{
			m_HasHoveredSelector = true;
			m_HoveredSelectorKind = _kind;
			m_HoveredSelectorSquad = _squadId;
			m_HoveredSelectorSubgroup = _subgroupId;
			m_HoveredSelectorRow = _rowIndex;
			m_HoveredSelectorUnit = _unitId;
		}
		else
		{
			if (!m_HasHoveredSelector
			    || m_HoveredSelectorKind != _kind
			    || m_HoveredSelectorSquad != _squadId
			    || m_HoveredSelectorSubgroup != _subgroupId
			    || m_HoveredSelectorRow != _rowIndex
			    || m_HoveredSelectorUnit != _unitId)
			{
				return;
			}

			m_HasHoveredSelector = false;
			m_HoveredSelectorRow = -1;
			m_HoveredSelectorUnit = default;
		}

		ApplyCardSelectionVisuals();
	}

	private void ResetHoveredSelector()
	{
		m_HasHoveredSelector = false;
		m_HoveredSelectorKind = default;
		m_HoveredSelectorSquad = default;
		m_HoveredSelectorSubgroup = default;
		m_HoveredSelectorRow = -1;
		m_HoveredSelectorUnit = default;
	}

	private void ApplyCardSelectionVisuals()
	{
		for (int i = m_CardSelectors.Count - 1; i >= 0; i--)
		{
			CardSelectorView view = m_CardSelectors[i];
			if (view == null || view.Button == null || view.Image == null)
			{
				m_CardSelectors.RemoveAt(i);
				continue;
			}

			Color targetColor = ResolveSelectorColor(view);
			if (view.Image.color != targetColor)
				view.Image.color = targetColor;
		}

		ApplySquadCardHighlight();
	}

	private Color ResolveSelectorColor(CardSelectorView _view)
	{
		if (IsSelectorSelected(_view))
			return SquadCellSelectedColor;

		if (IsSelectorHovered(_view))
			return Color.Lerp(_view.NormalColor, Color.white, 0.14f);

		return _view.NormalColor;
	}

	private bool IsSelectorSelected(CardSelectorView _view)
	{
		switch (_view.Kind)
		{
			case CardSelectorKind.Row:
				return m_EditorKind == EditorSelectionKind.Row
				       && m_EditorSquad == _view.SquadId
				       && m_EditorRow == _view.RowIndex;

			case CardSelectorKind.Group:
				return m_EditorKind == EditorSelectionKind.Subgroup
				       && m_EditorSquad == _view.SquadId
				       && m_EditorSubgroup == _view.SubgroupId;

			case CardSelectorKind.Unit:
				return m_EditorKind == EditorSelectionKind.Unit
				       && m_EditorSquad == _view.SquadId
				       && m_EditorUnit == _view.UnitId;

			default:
				return false;
		}
	}

	private bool IsSelectorHovered(CardSelectorView _view)
	{
		return m_HasHoveredSelector
		       && m_HoveredSelectorKind == _view.Kind
		       && m_HoveredSelectorSquad == _view.SquadId
		       && m_HoveredSelectorSubgroup == _view.SubgroupId
		       && m_HoveredSelectorRow == _view.RowIndex
		       && m_HoveredSelectorUnit == _view.UnitId;
	}

	private void ApplySquadCardHighlight()
	{
		bool squadSelected = m_EditorKind == EditorSelectionKind.Squad;

		foreach (KeyValuePair<SquadId, RectTransform> pair in m_CardById)
		{
			if (pair.Value == null)
				continue;

			Image cardImage = pair.Value.GetComponent<Image>();
			if (cardImage != null)
			{
				cardImage.color = squadSelected && pair.Key == m_EditorSquad
					? SquadCardSelectedColor
					: InventoryUiTheme.PanelBackground;
			}

			Outline outline = pair.Value.GetComponent<Outline>();
			if (outline != null)
				outline.effectColor = new Color(1f, 1f, 1f, 0f);
		}
	}

	private bool TryDropCellToSquad(MissionPrepUnitCellView _cell, SquadId _squadId)
	{
		if (_cell != null && _cell.BoundVehicle != null)
			return TryDropCellToSquadVehicle(_cell, _squadId);

		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		if (units.Count == 0 || m_System == null)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.MoveUnits(units, _squadId));
		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private bool TryDropCellToSubgroup(MissionPrepUnitCellView _cell, SquadId _squadId, SubgroupId _subgroupId)
	{
		if (_cell == null || _cell.BoundVehicle != null || m_System == null)
			return false;

		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		if (units.Count == 0)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.MoveUnits(units, _squadId, _subgroupId));
		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private bool TryDropCellToNewSubgroup(
		MissionPrepUnitCellView _cell,
		SquadId _squadId,
		int _insertIndex = -1)
	{
		if (_cell == null || _cell.BoundVehicle != null || m_System == null)
			return false;

		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		if (units.Count == 0)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			units.Count == 1
				? SquadOperationRequest.MoveUnitsToNewSubgroup(units, _squadId, _insertIndex)
				: SquadOperationRequest.MoveUnits(units, _squadId, default, _insertIndex));
		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private bool TryDropCellToReserve(MissionPrepUnitCellView _cell)
	{
		if (m_System == null)
			return false;

		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		if (units.Count == 0)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.RemoveUnitsFromMission(units));
		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private bool TryDropCellToSquadVehicle(MissionPrepUnitCellView _cell, SquadId _squadId)
	{
		if (_cell == null || _cell.BoundVehicle == null || m_System == null)
			return false;

		VehicleId vehicleId = VehiclePersistentId.EnsureFor(_cell.BoundVehicle.gameObject);
		if (vehicleId.IsEmpty)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.AssignVehicle(_squadId, vehicleId));

		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private void HandleDeploymentClicked()
	{
		if (m_System == null || m_EditorKind != EditorSelectionKind.Squad)
			return;

		SquadDefinition squad = m_System.Repository.GetSquad(m_EditorSquad);
		if (squad == null)
			return;

		DeploymentMode next = NextDeploymentMode(squad.Deployment);
		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.SetDeployment(squad.Id, next));

		ApplyResult(result);
	}

	private static DeploymentMode NextDeploymentMode(DeploymentMode _mode)
	{
		switch (_mode)
		{
			case DeploymentMode.MissionDefault:
				return DeploymentMode.NearVehicle;

			case DeploymentMode.NearVehicle:
				return DeploymentMode.Embarked;

			case DeploymentMode.Embarked:
				return DeploymentMode.DeploymentPoint;

			default:
				return DeploymentMode.MissionDefault;
		}
	}

	private static string ResolveDeploymentLabel(DeploymentMode _mode)
	{
		switch (_mode)
		{
			case DeploymentMode.NearVehicle:
				return "Старт: у машины";

			case DeploymentMode.Embarked:
				return "Старт: в машине";

			case DeploymentMode.DeploymentPoint:
				return "Старт: точка";

			default:
				return "Старт: по миссии";
		}
	}

	private SquadDropPreviewState PreviewUnitRequest(UnitId _unitId, SquadOperationRequest _request)
	{
		if (m_System == null || _unitId.IsEmpty)
			return SquadDropPreviewState.Invalid;

		SquadOperationPreview preview = m_System.Commands.Preview(_request);
		ShowPreviewHint(_request, preview);
		return ToPreviewState(preview);
	}

	private SquadDropPreviewState PreviewCellToReserve(MissionPrepUnitCellView _cell)
	{
		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		if (units.Count == 0)
			return SquadDropPreviewState.Invalid;

		return PreviewRequest(units, SquadOperationRequest.RemoveUnitsFromMission(units));
	}

	private SquadDropPreviewState PreviewCellRequest(MissionPrepUnitCellView _cell, SquadOperationRequest _request)
	{
		UnitId unitId = ResolveCellUnitId(_cell);
		if (unitId.IsEmpty)
			return SquadDropPreviewState.Invalid;

		return PreviewUnitRequest(unitId, _request);
	}

	private SquadDropPreviewState PreviewCellToSquad(MissionPrepUnitCellView _cell, SquadId _squadId)
	{
		if (_cell != null && _cell.BoundVehicle != null)
			return PreviewCellVehicle(_cell, _squadId);

		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		if (units.Count == 0)
			return SquadDropPreviewState.Invalid;

		return PreviewRequest(units, SquadOperationRequest.MoveUnits(units, _squadId));
	}

	private SquadDropPreviewState PreviewCellToSubgroup(
		MissionPrepUnitCellView _cell,
		SquadId _squadId,
		SubgroupId _subgroupId)
	{
		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		if (units.Count == 0)
			return SquadDropPreviewState.Invalid;

		return PreviewRequest(
			units,
			SquadOperationRequest.MoveUnits(units, _squadId, _subgroupId));
	}

	private bool TryDropCellOntoUnit(
		MissionPrepUnitCellView _cell,
		SquadId _squadId,
		SubgroupId _subgroupId)
	{
		if (_cell == null || _cell.BoundVehicle != null || !IsSingleCellUnit(_cell))
			return false;

		return TryDropCellToSubgroup(_cell, _squadId, _subgroupId);
	}

	private SquadDropPreviewState PreviewCellOntoUnit(
		MissionPrepUnitCellView _cell,
		SquadId _squadId,
		SubgroupId _subgroupId)
	{
		if (_cell == null || _cell.BoundVehicle != null || !IsSingleCellUnit(_cell))
			return SquadDropPreviewState.Invalid;

		return PreviewCellToSubgroup(_cell, _squadId, _subgroupId);
	}

	private static bool IsSingleCellUnit(MissionPrepUnitCellView _cell)
	{
		UnitId unitId = ResolveCellUnitId(_cell);
		if (unitId.IsEmpty)
			return false;

		IMissionPrepUnitDragPayload payload = _cell.GetComponent<IMissionPrepUnitDragPayload>();
		return payload == null || payload.ResolveCount(unitId) == 1;
	}

	private bool TryDropUnitOntoUnit(UnitId _draggedUnitId, UnitId _targetUnitId)
	{
		if (m_System == null
		    || _draggedUnitId.IsEmpty
		    || _targetUnitId.IsEmpty
		    || _draggedUnitId == _targetUnitId)
		{
			return false;
		}

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.SwapUnits(_draggedUnitId, _targetUnitId));
		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private SquadDropPreviewState PreviewSwapUnit(UnitId _draggedUnitId, UnitId _targetUnitId)
	{
		if (m_System == null
		    || _draggedUnitId.IsEmpty
		    || _targetUnitId.IsEmpty
		    || _draggedUnitId == _targetUnitId
		    || !m_System.Repository.TryGetMembership(_draggedUnitId, out _)
		    || !m_System.Repository.TryGetMembership(_targetUnitId, out _))
		{
			return SquadDropPreviewState.Invalid;
		}

		return PreviewRequest(
			new[] { _draggedUnitId },
			SquadOperationRequest.SwapUnits(_draggedUnitId, _targetUnitId));
	}

	private SquadDropPreviewState PreviewCellToNewSubgroup(
		MissionPrepUnitCellView _cell,
		SquadId _squadId,
		int _insertIndex = -1)
	{
		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		if (units.Count == 0)
			return SquadDropPreviewState.Invalid;

		return PreviewRequest(
			units,
			units.Count == 1
				? SquadOperationRequest.MoveUnitsToNewSubgroup(units, _squadId, _insertIndex)
				: SquadOperationRequest.MoveUnits(units, _squadId, default, _insertIndex));
	}

	private SquadDropPreviewState PreviewRequest(
		IReadOnlyList<UnitId> _units,
		SquadOperationRequest _request)
	{
		if (m_System == null || _units == null || _units.Count == 0)
			return SquadDropPreviewState.Invalid;

		SquadOperationPreview preview = m_System.Commands.Preview(_request);
		ShowPreviewHint(_request, preview);
		return ToPreviewState(preview);
	}

	private static SquadDropPreviewState ToPreviewState(SquadOperationPreview _preview)
	{
		if (_preview == null)
			return SquadDropPreviewState.Invalid;
		if (_preview.Status == SquadOperationStatus.NoOp)
			return SquadDropPreviewState.NoOp;
		return _preview.CanApply ? SquadDropPreviewState.Valid : SquadDropPreviewState.Invalid;
	}

	private SquadDropPreviewState PreviewCellVehicle(MissionPrepUnitCellView _cell, SquadId _squadId)
	{
		if (m_System == null || _cell == null || _cell.BoundVehicle == null)
			return SquadDropPreviewState.Invalid;

		VehicleId vehicleId = VehiclePersistentId.EnsureFor(_cell.BoundVehicle.gameObject);
		if (vehicleId.IsEmpty)
			return SquadDropPreviewState.Invalid;

		SquadOperationRequest request = SquadOperationRequest.AssignVehicle(_squadId, vehicleId);
		SquadOperationPreview preview = m_System.Commands.Preview(request);
		ShowPreviewHint(request, preview);
		return ToPreviewState(preview);
	}

	private void ShowPreviewHint(
		SquadOperationRequest _request,
		SquadOperationPreview _preview)
	{
		if (m_System == null || SquadBoardDragContext.IsUnitOrVehicleCellDragActive)
			return;

		SquadDragHintController.ShowAtMouse(
			SquadDragHintController.DescribeRequest(
				m_System.Repository,
				m_System.Rules,
				_request,
				_preview));
	}

	private bool TryDropUnitToSquad(UnitId _unitId, SquadId _squadId)
	{
		return ExecuteUnitMove(_unitId, SquadOperationRequest.MoveUnits(new[] { _unitId }, _squadId));
	}

	private bool TryDropUnitToSubgroup(UnitId _unitId, SquadId _squadId, SubgroupId _subgroupId)
	{
		return ExecuteUnitMove(
			_unitId,
			SquadOperationRequest.MoveUnits(new[] { _unitId }, _squadId, _subgroupId));
	}

	private bool TryDropUnitToNewSubgroup(UnitId _unitId, SquadId _squadId, int _insertIndex = -1)
	{
		return ExecuteUnitMove(
			_unitId,
			SquadOperationRequest.MoveUnitsToNewSubgroup(new[] { _unitId }, _squadId, _insertIndex));
	}

	private bool TryDropSubgroupToSquad(SubgroupId _subgroupId, SquadId _squadId)
	{
		if (m_System == null)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.MoveSubgroup(_subgroupId, _squadId));
		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private SquadDropPreviewState PreviewSubgroupToSquad(SubgroupId _subgroupId, SquadId _squadId)
	{
		if (m_System == null)
			return SquadDropPreviewState.Invalid;

		SquadOperationRequest request =
			SquadOperationRequest.MoveSubgroup(_subgroupId, _squadId);
		SquadOperationPreview preview = m_System.Commands.Preview(request);
		ShowPreviewHint(request, preview);
		return ToPreviewState(preview);
	}

	private bool HandleDropUnitToReserve(UnitId _unitId)
	{
		if (m_System == null)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.RemoveUnitsFromMission(new[] { _unitId }));

		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private bool ExecuteUnitMove(UnitId _unitId, SquadOperationRequest _request)
	{
		if (m_System == null || _unitId.IsEmpty)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(_request);
		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private void HandleDisbandSquad(SquadId _squadId)
	{
		if (m_System == null)
			return;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.DisbandSquad(_squadId));

		if (m_EditorKind == EditorSelectionKind.Squad && m_EditorSquad == _squadId)
			ClearEditorSelection();

		ApplyResult(result);
	}

	private void HandleClearSubgroup(SquadId _squadId, SubgroupId _subgroupId)
	{
		if (m_System == null)
			return;

		SquadDefinition squad = m_System.Repository.GetSquad(_squadId);
		SubgroupDefinition subgroup = squad != null ? squad.FindSubgroup(_subgroupId) : null;
		if (subgroup == null || subgroup.UnitCount == 0)
			return;

		List<UnitId> units = new List<UnitId>(subgroup.UnitIds);
		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.RemoveUnitsFromMission(units));

		if (result.IsSuccess && m_EditorKind == EditorSelectionKind.Subgroup && m_EditorSubgroup == _subgroupId)
			SelectSquad(_squadId);

		ApplyResult(result);
	}

	private void HandleActionClicked()
	{
		switch (m_EditorKind)
		{
			case EditorSelectionKind.Squad:
				HandleDisbandSquad(m_EditorSquad);
				break;

			case EditorSelectionKind.Subgroup:
				HandleClearSubgroup(m_EditorSquad, m_EditorSubgroup);
				break;

			case EditorSelectionKind.Unit:
				if (!m_EditorUnit.IsEmpty && HandleRemoveUnitFromSquad(m_EditorUnit))
					SelectSquad(m_EditorSquad);
				break;
		}
	}

	private bool HandleRemoveUnitFromSquad(UnitId _unitId)
	{
		if (m_System == null)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.RemoveUnitsFromMission(new[] { _unitId }));

		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private void HandleUndo()
	{
		if (m_System == null)
			return;

		SquadOperationResult result = m_System.Commands.Undo();
		if (result.IsSuccess)
			ValidateEditorSelection();

		ApplyResult(result);
	}

	private void HandleRedo()
	{
		if (m_System == null)
			return;

		SquadOperationResult result = m_System.Commands.Redo();
		if (result.IsSuccess)
			ValidateEditorSelection();

		ApplyResult(result);
	}

	private void HandleSquadChanged(SquadChangedEvent _event)
	{
		if (_event.Kind == SquadChangeKind.DeploymentChanged)
		{
			RefreshInspector();
			ApplyCardSelectionVisuals();
			m_LastBoardRefreshFrame = Time.frameCount;
			return;
		}

		if (_event.Kind == SquadChangeKind.MissionRosterChanged
		    && !_event.FromHistory
		    && _event.AffectedSquads.Count == 0)
		{
			RefreshBoardAuxiliary();
			m_LastBoardRefreshFrame = Time.frameCount;
			return;
		}

		SyncCards(_event.AffectedSquads);
		m_LastBoardRefreshFrame = Time.frameCount;
	}

	private void HandleUnitAvailabilityChanged(UnitId _unitId, bool _available)
	{
		RefreshInspector();
	}

	private void ApplyResult(SquadOperationResult _result)
	{
		if (_result == null)
			return;

		if (_result.IsSuccess)
		{
			m_ReserveSelection.Clear();
			m_ReserveAnchor = default;
			UpdateReserveHighlights();
			ApplyCardSelectionVisuals();
		}

		if (m_LastBoardRefreshFrame != Time.frameCount)
			RefreshBoardAuxiliary();
	}

	private void RefreshInspector()
	{
		if (m_InspectorText == null)
			return;

		ValidateEditorSelection();

		if (m_InspectorPanel != null)
			m_InspectorPanel.SetActive(m_EditorKind != EditorSelectionKind.None && !m_InspectorSuppressed);

		if (m_DeploymentButton != null)
			m_DeploymentButton.gameObject.SetActive(false);

		switch (m_EditorKind)
		{
			case EditorSelectionKind.None:
				m_InspectorText.text = "Выберите отряд, подгруппу или бойца";
				if (m_ActionButton != null)
					m_ActionButton.gameObject.SetActive(false);
				break;

			case EditorSelectionKind.Squad:
			{
				SquadDefinition squad = m_System.Repository.GetSquad(m_EditorSquad);
				m_InspectorText.text = squad != null
					? $"Отряд {squad.DisplayNumber}: {squad.UnitCount} бойцов, {squad.SubgroupCount} подгрупп{DescribeTransport(squad)}"
					: string.Empty;
				SetActionButton("Расформировать", true);
				SetDeploymentButton(squad);
				break;
			}

			case EditorSelectionKind.Row:
			{
				SquadDefinition squad = m_System.Repository.GetSquad(m_EditorSquad);
				if (squad != null)
				{
					SquadCardProjection projection = SquadLayoutProjector.Project(squad, m_System.Rules);
					SquadRowProjection row = null;
					for (int i = 0; i < projection.Rows.Count; i++)
					{
						if (projection.Rows[i].RowIndex == m_EditorRow)
						{
							row = projection.Rows[i];
							break;
						}
					}

					if (row != null)
					{
						int count = 0;
						for (int i = 0; i < row.Subgroups.Count; i++)
							count += row.Subgroups[i].UnitIds.Count;

						m_InspectorText.text =
							$"Отряд {squad.DisplayNumber} · ряд {row.Label}: {count} бойцов";
						SetActionButton(string.Empty, false);
						break;
					}
				}

				m_InspectorText.text = string.Empty;
				SetActionButton(string.Empty, false);
				break;
			}

			case EditorSelectionKind.Subgroup:
			{
				SquadDefinition squad = m_System.Repository.GetSquad(m_EditorSquad);
				SubgroupDefinition subgroup = squad != null ? squad.FindSubgroup(m_EditorSubgroup) : null;
				if (squad != null && subgroup != null)
				{
					int index = squad.IndexOfSubgroup(m_EditorSubgroup) + 1;
					m_InspectorText.text =
						$"Отряд {squad.DisplayNumber} · подгруппа {index}: {subgroup.UnitCount} бойцов";
					SetActionButton("В резерв", true);
				}
				else
				{
					m_InspectorText.text = string.Empty;
					SetActionButton(string.Empty, false);
				}

				break;
			}

			case EditorSelectionKind.Unit:
			{
				SquadDefinition squad = m_System.Repository.GetSquad(m_EditorSquad);
				SubgroupDefinition subgroup = squad != null ? squad.FindSubgroup(m_EditorSubgroup) : null;
				if (squad != null && subgroup != null && subgroup.Contains(m_EditorUnit))
				{
					m_InspectorText.text =
						$"Отряд {squad.DisplayNumber} · {ResolveUnitName(m_EditorUnit)}";
					SetActionButton("В резерв", true);
				}
				else
				{
					m_InspectorText.text = string.Empty;
					SetActionButton(string.Empty, false);
				}

				break;
			}
		}
	}

	private string DescribeTransport(SquadDefinition _squad)
	{
		if (_squad == null || m_System == null)
			return string.Empty;

		if (_squad.TransportHostSquadId.HasValue)
		{
			SquadDefinition host = m_System.Repository.GetSquad(_squad.TransportHostSquadId.Value);
			return host != null
				? $" · в транспорте отряда {host.DisplayNumber}"
				: " · в транспорте";
		}

		if (!_squad.AssignedVehicle.HasValue)
			return string.Empty;

		VehicleId vehicleId = _squad.AssignedVehicle.Value;
		int seated = m_System.Repository.VehicleSeats.CountVehicle(vehicleId);
		int capacity = 0;
		m_System.Validation.TryGetVehicleCapacity(vehicleId, out capacity);
		string text = $" · машина: {seated}/{capacity}";
		if (m_System.Repository.TryGetPassengerSquad(_squad.Id, out SquadId guestId))
		{
			SquadDefinition guest = m_System.Repository.GetSquad(guestId);
			if (guest != null)
				text += $", пассажир: отряд {guest.DisplayNumber}";
		}

		return text;
	}

	private void SetDeploymentButton(SquadDefinition _squad)
	{
		if (m_DeploymentButton == null || _squad == null)
			return;

		m_DeploymentButton.gameObject.SetActive(true);
		TMP_Text label = m_DeploymentButton.GetComponentInChildren<TMP_Text>(true);
		if (label != null)
			label.text = ResolveDeploymentLabel(_squad.Deployment);
	}

	private void SetActionButton(string _label, bool _visible)
	{
		if (m_ActionButton == null)
			return;

		m_ActionButton.gameObject.SetActive(_visible);
		if (!_visible)
			return;

		TMP_Text label = m_ActionButton.GetComponentInChildren<TMP_Text>(true);
		if (label != null)
			label.text = _label;
	}

	private void ValidateEditorSelection()
	{
		if (m_System == null)
			return;

		if (m_EditorKind == EditorSelectionKind.None)
			return;

		SquadDefinition squad = m_System.Repository.GetSquad(m_EditorSquad);
		if (squad == null)
		{
			ClearEditorSelection();
			return;
		}

		if (m_EditorKind == EditorSelectionKind.Squad)
			return;

		if (m_EditorKind == EditorSelectionKind.Row)
		{
			SquadCardProjection projection = SquadLayoutProjector.Project(squad, m_System.Rules);
			bool rowExists = false;
			for (int i = 0; i < projection.Rows.Count; i++)
			{
				if (projection.Rows[i].RowIndex == m_EditorRow)
				{
					rowExists = true;
					break;
				}
			}

			if (!rowExists)
				SelectSquad(m_EditorSquad);
			return;
		}

		SubgroupDefinition subgroup = squad.FindSubgroup(m_EditorSubgroup);
		if (subgroup == null)
		{
			SelectSquad(m_EditorSquad);
			return;
		}

		if (m_EditorKind == EditorSelectionKind.Unit && !subgroup.Contains(m_EditorUnit))
			SelectSubgroup(m_EditorSquad, m_EditorSubgroup);
	}

	private void HandleEquipmentOpened()
	{
		m_InspectorSuppressed = true;
		SetInspectorPanelVisible(false);
	}

	private void SetInspectorPanelVisible(bool _visible)
	{
		if (m_InspectorPanel != null)
			m_InspectorPanel.SetActive(_visible);
	}
	private void ClearEditorSelection()
	{
		m_EditorKind = EditorSelectionKind.None;
		m_EditorSquad = default;
		m_EditorSubgroup = default;
		m_EditorRow = -1;
		m_EditorUnit = default;
		ApplyCardSelectionVisuals();
	}

	private void PruneInvalidSeatAssignments()
	{
		if (m_Spawner == null || m_System == null)
			return;

		m_Spawner.VehicleAssignments.Prune((_vehicle, _unitRoot) =>
		{
			if (_vehicle == null || _unitRoot == null)
				return false;

			VehicleId vehicleId = VehiclePersistentId.EnsureFor(_vehicle.gameObject);
			if (vehicleId.IsEmpty
			    || !m_System.Repository.TryGetSquadForVehicle(vehicleId, out SquadId squadId))
				return false;

			UnitId unitId = UnitPersistentId.EnsureFor(_unitRoot);
			if (unitId.IsEmpty
			    || !m_System.Repository.TryGetMembership(unitId, out SquadMembership membership))
			{
				return false;
			}

			if (membership.SquadId == squadId)
				return true;

			return m_System.Repository.TryGetPassengerSquad(squadId, out SquadId passengerId)
			       && membership.SquadId == passengerId;
		});
	}

	private void SyncReserveCells()
	{
		if (m_Spawner == null || m_System == null)
			return;

		IReadOnlyList<MissionPrepUnitCellView> cells = m_Spawner.UnitCells;
		for (int i = 0; i < cells.Count; i++)
		{
			MissionPrepUnitCellView cell = cells[i];
			if (cell == null || cell.IsInsideSeatSlot || cell.BoundUnitRoot == null)
				continue;

			UnitId unitId = UnitPersistentId.EnsureFor(cell.BoundUnitRoot);
			bool inMission = m_System.MissionRoster.ContainsUnit(unitId);
			bool assigned = m_Spawner.VehicleAssignments.TryGetUnitAssignment(
				cell.BoundUnitRoot,
				out _,
				out _);
			bool dead = IsUnitDead(cell.BoundUnitRoot);

			bool matchesFilter = MatchesReserveFilter(cell);
			MissionPrepSquadReserveState state = cell.GetComponent<MissionPrepSquadReserveState>();
			if (state == null)
				state = cell.gameObject.AddComponent<MissionPrepSquadReserveState>();
			state.Hidden = inMission || dead || !matchesFilter;

			bool shouldShow = !inMission && !assigned && !dead && matchesFilter;
			if (cell.gameObject.activeSelf != shouldShow)
				cell.gameObject.SetActive(shouldShow);
		}

		ApplyVehicleReserveFilter();

		if (m_BaseContent != null)
			LayoutRebuilder.ForceRebuildLayoutImmediate(m_BaseContent);
	}

	private bool MatchesReserveFilter(MissionPrepUnitCellView _cell)
	{
		if (_cell == null)
			return false;

		string search = m_ReserveSearchText;
		if (string.IsNullOrWhiteSpace(search))
			return true;

		string name = _cell.UnitNameText != null ? _cell.UnitNameText.text : string.Empty;
		if (string.IsNullOrWhiteSpace(name))
			name = _cell.name;

		return name.IndexOf(search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
	}

	private void ApplyVehicleReserveFilter()
	{
		if (m_Spawner == null)
			return;

		IReadOnlyList<MissionPrepUnitCellView> vehicles = m_Spawner.VehicleCells;
		for (int i = 0; i < vehicles.Count; i++)
		{
			MissionPrepUnitCellView cell = vehicles[i];
			if (cell == null)
				continue;

			bool inMission = false;
			bool assignedToSquad = false;
			if (cell.BoundVehicle != null && m_System != null)
			{
				VehicleId vehicleId = VehiclePersistentId.EnsureFor(cell.BoundVehicle.gameObject);
				inMission = m_System.MissionRoster.ContainsVehicle(vehicleId);
				assignedToSquad = m_System.Repository.TryGetSquadForVehicle(vehicleId, out _);
			}

			bool show = !assignedToSquad && !inMission && MatchesReserveFilter(cell);
			MissionPrepVehicleRosterBlock block = cell.GetComponent<MissionPrepVehicleRosterBlock>();
			if (block == null)
				block = cell.GetComponentInParent<MissionPrepVehicleRosterBlock>();

			if (block != null)
				block.SetVisible(show);
			else if (cell.gameObject.activeSelf != show)
				cell.gameObject.SetActive(show);
		}
	}

	private static bool IsUnitDead(GameObject _unitRoot)
	{
		if (_unitRoot == null)
			return false;

		UnitHealth health = _unitRoot.GetComponentInChildren<UnitHealth>(true);
		return health != null && health.IsDead;
	}

	private static void ResolveCellUnits(MissionPrepUnitCellView _cell, List<UnitId> _buffer)
	{
		if (_buffer == null)
			return;

		_buffer.Clear();
		UnitId cellUnitId = ResolveCellUnitId(_cell);
		if (cellUnitId.IsEmpty)
			return;

		IMissionPrepUnitDragPayload payload = _cell != null
			? _cell.GetComponent<IMissionPrepUnitDragPayload>()
			: null;

		if (payload != null)
		{
			payload.CopyUnits(cellUnitId, _buffer);
			return;
		}

		_buffer.Add(cellUnitId);
	}
	private static UnitId ResolveCellUnitId(MissionPrepUnitCellView _cell)
	{
		if (_cell == null || _cell.BoundUnitRoot == null)
			return UnitId.Empty;

		return UnitPersistentId.EnsureFor(_cell.BoundUnitRoot);
	}

	private string ResolveUnitName(UnitId _unitId)
	{
		MissionPrepUnitCellView cell = FindCell(_unitId);
		if (cell != null && cell.UnitNameText != null && !string.IsNullOrWhiteSpace(cell.UnitNameText.text))
			return cell.UnitNameText.text;

		if (UnitPersistentId.TryResolve(_unitId, out GameObject unitRoot) && unitRoot != null)
		{
			UnitRosterDisplayState state = unitRoot.GetComponent<UnitRosterDisplayState>();
			if (state == null)
				state = unitRoot.GetComponentInChildren<UnitRosterDisplayState>(true);
			if (state != null && !string.IsNullOrWhiteSpace(state.DisplayName))
				return state.DisplayName;
		}

		return "Боец";
	}

	private MissionPrepUnitCellView FindCell(UnitId _unitId)
	{
		if (m_Spawner == null)
			return null;

		IReadOnlyList<MissionPrepUnitCellView> cells = m_Spawner.UnitCells;
		for (int i = 0; i < cells.Count; i++)
		{
			MissionPrepUnitCellView cell = cells[i];
			if (cell == null || cell.IsInsideSeatSlot || cell.BoundUnitRoot == null)
				continue;

			if (UnitPersistentId.EnsureFor(cell.BoundUnitRoot) == _unitId)
				return cell;
		}

		return null;
	}

	private static string DescribeFirstIssue(SquadValidationResult _validation, SquadValidationSeverity _severity)
	{
		for (int i = 0; i < _validation.Issues.Count; i++)
		{
			if (_validation.Issues[i].Severity == _severity)
				return DescribeIssue(_validation.Issues[i]);
		}

		return "Операция отклонена";
	}

	private static string DescribeIssue(SquadValidationIssue _issue)
	{
		switch (_issue.Code)
		{
			case SquadValidationCode.EmptyDraft:
				return "Пустой черновик отряда";

			case SquadValidationCode.EmptySubgroup:
				return "Пустая подгруппа";

			case SquadValidationCode.DuplicateDisplayNumber:
				return "Номер отряда уже занят";

			case SquadValidationCode.SubgroupUnitCapacityExceeded:
				return $"В подгруппе будет {_issue.ActualValue} из {_issue.LimitValue}";

			case SquadValidationCode.SubgroupLimitExceeded:
				return $"Лимит подгрупп/бойцов: {_issue.ActualValue} из {_issue.LimitValue}";

			case SquadValidationCode.SquadUnitLimitExceeded:
				return $"В отряде будет {_issue.ActualValue} из {_issue.LimitValue}";

			case SquadValidationCode.SquadLimitExceeded:
				return $"Лимит отрядов: {_issue.ActualValue} из {_issue.LimitValue}";

			case SquadValidationCode.UnitInMultiplePlaces:
				return "Боец уже находится в другом отряде";

			case SquadValidationCode.VehicleAssignedToMultipleSquads:
				return "Машина уже закреплена за другим отрядом";

			case SquadValidationCode.DeploymentRequiresVehicle:
				return "Для этого развёртывания нужна машина";

			case SquadValidationCode.MissingDeploymentPoint:
				return "Не назначена точка развёртывания";

			case SquadValidationCode.NotEnoughVehicleSeats:
				return $"Мест {_issue.LimitValue}, бойцов {_issue.ActualValue}";

			case SquadValidationCode.EmbarkedCapacityExceeded:
				return $"В машине {_issue.LimitValue} мест на {_issue.ActualValue} бойцов";

			case SquadValidationCode.InvalidRequest:
				return "Некорректная операция";

			case SquadValidationCode.UnitIsInVehicle:
				return "Сначала высадите бойца";

			case SquadValidationCode.UnitUnavailable:
				return "Боец недоступен";

			case SquadValidationCode.TargetSquadMissing:
				return "Целевой отряд не найден";

			case SquadValidationCode.TargetSubgroupMissing:
				return "Целевая подгруппа не найдена";

			case SquadValidationCode.SourceSquadMissing:
				return "Исходный отряд не найден";

			case SquadValidationCode.BattleSquadCreationDisabled:
				return "Создание отрядов в бою запрещено";

			case SquadValidationCode.BattleReorganizationDisabled:
				return "Реорганизация в бою запрещена";

			case SquadValidationCode.VehicleReassignmentBlocked:
				return "Сначала освободите машину";

			case SquadValidationCode.VehicleAssignedToSquad:
				return "Сначала открепите машину от отряда";

			case SquadValidationCode.UnitNotInSquad:
				return "Боец может быть на миссии только в отряде";

			case SquadValidationCode.VehicleNotAssignedToSquad:
				return "Машина может быть на миссии только в отряде";

			case SquadValidationCode.MissionInvariantViolation:
				return "Нарушен состав миссии";

			case SquadValidationCode.UndoUnavailable:
				return "Нечего отменять";

			case SquadValidationCode.RedoUnavailable:
				return "Нечего повторять";

			default:
				return SquadValidationText.Describe(_issue);
		}
	}

	private void Subscribe()
	{
		if (m_Subscribed || m_System == null)
			return;

		m_System.Commands.SquadChanged += HandleSquadChanged;
		m_System.UnitAvailabilityChanged += HandleUnitAvailabilityChanged;
		SquadBoardDragContext.Changed += HandleBoardDragContextChanged;
		if (m_Spawner != null)
			m_Spawner.VehicleAssignments.Changed += HandleCardVehicleAssignmentsChanged;
		m_Subscribed = true;
	}

	private void Unsubscribe()
	{
		if (!m_Subscribed || m_System == null)
			return;

		ClearCompatibleTargets();
		m_System.Commands.SquadChanged -= HandleSquadChanged;
		m_System.UnitAvailabilityChanged -= HandleUnitAvailabilityChanged;
		SquadBoardDragContext.Changed -= HandleBoardDragContextChanged;
		if (m_Spawner != null)
			m_Spawner.VehicleAssignments.Changed -= HandleCardVehicleAssignmentsChanged;
		m_Subscribed = false;
	}

	private void HandleBoardDragContextChanged()
	{
		RefreshCompatibleTargets();
	}

	private void ClearCompatibleTargets()
	{
		for (int i = 0; i < m_CompatibleHighlightOverlays.Count; i++)
		{
			Image overlay = m_CompatibleHighlightOverlays[i];
			if (overlay != null)
				SquadCompatibleHighlightVisual.Apply(overlay, false);
		}

		m_CompatibleHighlightOverlays.Clear();

		bool collapsedAny = false;
		for (int i = 0; i < m_AutoExpandedVehicleBlocks.Count; i++)
		{
			MissionPrepVehicleRosterBlock block = m_AutoExpandedVehicleBlocks[i];
			if (block == null)
				continue;

			if (block.IsExpanded)
				block.SetExpanded(false);
			collapsedAny = true;
		}

		m_AutoExpandedVehicleBlocks.Clear();
		SquadBoardDragContext.ClearAllowedTargets();
		if (collapsedAny && m_MissionContent != null)
			LayoutRebuilder.ForceRebuildLayoutImmediate(m_MissionContent);
	}

	private void RefreshCompatibleTargets()
	{
		ClearCompatibleTargets();
		SquadDragHintController.Hide();
		if (m_System == null || m_MissionContent == null || !SquadBoardDragContext.IsUnitOrVehicleCellDragActive)
			return;

		List<UnityEngine.Object> allowed = new List<UnityEngine.Object>(16);
		MissionPrepSquadBoardDropZone[] zones =
			m_MissionContent.GetComponentsInChildren<MissionPrepSquadBoardDropZone>(true);

		if (SquadBoardDragContext.Kind == SquadBoardDragKind.VehicleCell)
		{
			MissionPrepUnitCellView cell = SquadBoardDragContext.SourceCell;
			if (cell != null)
			{
				for (int i = 0; i < zones.Length; i++)
				{
					MissionPrepSquadBoardDropZone zone = zones[i];
					if (zone == null)
						continue;

					SquadBoardDropTargetRole role = zone.TargetRole;
					if (role != SquadBoardDropTargetRole.CreateSquad
					    && role != SquadBoardDropTargetRole.VehicleSlot)
					{
						continue;
					}

					if (zone.PreviewCellState(cell) != SquadDropPreviewState.Valid)
						continue;

					AddCompatibleTarget(zone, zone.transform, allowed);
				}

				AddMissionColumnFreeAreaTarget(true, cell, default, allowed);
			}
		}
		else
		{
			MissionPrepUnitCellView cell = SquadBoardDragContext.SourceCell;
			UnitId unitId = SquadBoardDragContext.SourceUnitId;
			bool cellDrag = SquadBoardDragContext.Kind == SquadBoardDragKind.UnitCell;
			for (int i = 0; i < zones.Length; i++)
			{
				MissionPrepSquadBoardDropZone zone = zones[i];
				if (zone == null)
					continue;

				SquadBoardDropTargetRole role = zone.TargetRole;
				if (role != SquadBoardDropTargetRole.UnitSlot
				    && role != SquadBoardDropTargetRole.AddSubgroup
				    && role != SquadBoardDropTargetRole.CreateSquad)
				{
					continue;
				}

				SquadDropPreviewState state = cellDrag
					? (cell != null ? zone.PreviewCellState(cell) : SquadDropPreviewState.Invalid)
					: zone.PreviewUnitState(unitId);
				if (state != SquadDropPreviewState.Valid)
					continue;

				AddCompatibleTarget(zone, zone.transform, allowed);
			}

			if (SquadBoardDragContext.Kind == SquadBoardDragKind.SquadUnit)
				HighlightSquadVehicleSeats(allowed);

			AddMissionColumnFreeAreaTarget(cellDrag, cell, unitId, allowed);
		}

		SquadBoardDragContext.SetAllowedTargets(allowed);
	}

	private void AddMissionColumnFreeAreaTarget(
		bool _cellDrag,
		MissionPrepUnitCellView _cell,
		UnitId _unitId,
		List<UnityEngine.Object> _allowed)
	{
		if (MissionColumnDropZone == null || _allowed == null)
			return;

		SquadDropPreviewState state = _cellDrag
			? (_cell != null ? MissionColumnDropZone.PreviewCellState(_cell) : SquadDropPreviewState.Invalid)
			: MissionColumnDropZone.PreviewUnitState(_unitId);
		if (state != SquadDropPreviewState.Valid)
			return;

		if (!_allowed.Contains(MissionColumnDropZone))
			_allowed.Add(MissionColumnDropZone);
	}

	private void AddCompatibleTarget(
		UnityEngine.Object _target,
		Transform _visualHost,
		List<UnityEngine.Object> _allowed)
	{
		if (_target == null || _visualHost == null)
			return;

		Image overlay = SquadCompatibleHighlightVisual.Ensure(_visualHost);
		if (overlay == null)
			return;

		SquadCompatibleHighlightVisual.Apply(overlay, true);
		m_CompatibleHighlightOverlays.Add(overlay);
		if (!_allowed.Contains(_target))
			_allowed.Add(_target);
	}

	private void HighlightSquadVehicleSeats(List<UnityEngine.Object> _allowed)
	{
		if (m_System == null)
			return;

		UnitId sourceUnitId = SquadBoardDragContext.SourceUnitId;
		if (sourceUnitId.IsEmpty)
			return;

		SquadRepository repository = m_System.Repository;
		if (!repository.TryGetMembership(sourceUnitId, out SquadMembership membership))
			return;

		SquadDefinition squad = repository.GetSquad(membership.SquadId);
		if (squad == null || !squad.AssignedVehicle.HasValue)
			return;

		VehicleController vehicle = ResolveSquadVehicle(squad);
		if (vehicle == null)
			return;

		if (!TryGetCardRoot(squad.Id, out RectTransform cardRoot))
			return;

		if (!UnitPersistentId.TryResolve(sourceUnitId, out GameObject unitRoot) || unitRoot == null)
			return;

		MissionPrepVehicleSeatSlotView[] seats =
			cardRoot.GetComponentsInChildren<MissionPrepVehicleSeatSlotView>(true);
		if (seats == null || seats.Length == 0)
			return;

		MissionPrepVehicleRosterBlock block =
			cardRoot.GetComponentInChildren<MissionPrepVehicleRosterBlock>(true);
		bool expandedForDrag = false;
		if (block != null && !block.IsExpanded)
		{
			block.SetExpanded(true);
			m_AutoExpandedVehicleBlocks.Add(block);
			expandedForDrag = true;
		}

		for (int i = 0; i < seats.Length; i++)
		{
			MissionPrepVehicleSeatSlotView seat = seats[i];
			if (seat == null || seat.Vehicle != vehicle || seat.IsOccupied)
				continue;

			if (!seat.CanAcceptUnitPreview(unitRoot))
				continue;

			AddCompatibleTarget(seat, seat.transform, _allowed);
		}

		if (expandedForDrag && m_MissionContent != null)
			LayoutRebuilder.ForceRebuildLayoutImmediate(m_MissionContent);
	}

	private void HandleCardVehicleAssignmentsChanged()
	{
		if (m_CardList == null)
			return;

		MissionPrepVehicleSeatSlotView[] seats =
			m_CardList.GetComponentsInChildren<MissionPrepVehicleSeatSlotView>(true);
		for (int i = 0; i < seats.Length; i++)
		{
			if (seats[i] != null)
				seats[i].Refresh();
		}
	}

	private static RectTransform CreateRow(string _name, Transform _parent, float _height)
	{
		GameObject row = new GameObject(_name, typeof(RectTransform));
		row.transform.SetParent(_parent, false);
		HorizontalLayoutGroup layout = row.AddComponent<HorizontalLayoutGroup>();
		layout.spacing = 4f;
		layout.padding = new RectOffset(0, 0, 0, 0);
		layout.childAlignment = TextAnchor.MiddleLeft;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		SetLayout(row, -1f, _height, true, false);
		return row.transform as RectTransform;
	}

	private static GameObject CreateBackground(string _name, Transform _parent, Color _color)
	{
		GameObject gameObject = new GameObject(_name, typeof(RectTransform));
		gameObject.transform.SetParent(_parent, false);
		Image image = gameObject.AddComponent<Image>();
		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(image);
		image.color = _color;
		image.raycastTarget = true;
		return gameObject;
	}

	private static GameObject CreateDropArea(string _name, Transform _parent, string _label, float _height)
	{
		GameObject area = CreateBackground(_name, _parent, new Color(1f, 1f, 1f, 0.05f));
		SetLayout(area, -1f, _height, true, false);
		CreateTextStretch(area.transform, _label, 11f, TextAlignmentOptions.Midline, InventoryUiTheme.SectionHeaderText);
		return area;
	}

	private static Button CreatePlusButton(
		Transform _parent,
		float _size,
		Action _onClick,
		bool _interactable = true)
	{
		GameObject gameObject = CreateBackground("AddButton", _parent, InventoryUiTheme.CellBackground);
		SetLayout(gameObject, _size, _size, false, false);
		RectTransform rect = gameObject.transform as RectTransform;
		if (rect != null)
			rect.sizeDelta = new Vector2(_size, _size);

		Button button = gameObject.AddComponent<Button>();
		button.targetGraphic = gameObject.GetComponent<Image>();
		button.interactable = _interactable;
		ApplyBoardButtonTint(button);

		if (_onClick != null)
		{
			button.onClick.AddListener(() =>
			{
				SquadCardDrag drag = button.GetComponentInParent<SquadCardDrag>();
				if (drag != null && drag.ConsumeSuppressedClick())
					return;

				_onClick();
			});
		}

		CreateTextStretch(
			gameObject.transform,
			"+",
			Mathf.Max(12f, _size * 0.6f),
			TextAlignmentOptions.Midline,
			_interactable ? InventoryUiTheme.PrimaryText : InventoryUiTheme.SectionHeaderText);
		return button;
	}

	private static Button CreateButton(
		Transform _parent,
		string _label,
		Action _onClick,
		float _width,
		float _height)
	{
		GameObject gameObject = CreateBackground(_label + "Button", _parent, InventoryUiTheme.CellBackground);
		SetLayout(gameObject, _width, _height, false, false);

		Button button = gameObject.AddComponent<Button>();
		button.targetGraphic = gameObject.GetComponent<Image>();
		ApplyBoardButtonTint(button);

		if (_onClick != null)
		{
			button.onClick.AddListener(() =>
			{
				SquadCardDrag drag = button.GetComponentInParent<SquadCardDrag>();
				if (drag != null && drag.ConsumeSuppressedClick())
					return;

				_onClick();
			});
		}

		CreateTextStretch(gameObject.transform, _label, 11f, TextAlignmentOptions.Midline, InventoryUiTheme.PrimaryText);
		return button;
	}

	private static void ApplyBoardButtonTint(Button _button)
	{
		if (_button == null)
			return;

		ColorBlock colors = _button.colors;
		colors.normalColor = Color.white;
		colors.highlightedColor = Color.white;
		colors.selectedColor = Color.white;
		colors.pressedColor = new Color(0.88f, 0.88f, 0.88f, 1f);
		colors.disabledColor = new Color(1f, 1f, 1f, 0.5f);
		_button.colors = colors;
	}

	private static TMP_Text CreateText(
		Transform _parent,
		string _text,
		float _size,
		TextAlignmentOptions _alignment,
		Color _color,
		bool _flexibleWidth,
		float _width = -1f)
	{
		GameObject gameObject = new GameObject("Text", typeof(RectTransform));
		gameObject.transform.SetParent(_parent, false);
		TextMeshProUGUI text = gameObject.AddComponent<TextMeshProUGUI>();
		text.text = _text;
		text.fontSize = _size;
		text.alignment = _alignment;
		text.color = _color;
		text.raycastTarget = false;
		text.enableWordWrapping = false;
		text.overflowMode = TextOverflowModes.Ellipsis;

		LayoutElement layout = gameObject.AddComponent<LayoutElement>();
		if (_width > 0f)
		{
			layout.preferredWidth = _width;
			layout.minWidth = _width;
		}

		layout.flexibleWidth = _flexibleWidth ? 1f : 0f;
		layout.preferredHeight = _size + 4f;
		return text;
	}

	private static void CreateTextStretch(
		Transform _parent,
		string _text,
		float _size,
		TextAlignmentOptions _alignment,
		Color _color)
	{
		GameObject gameObject = new GameObject("Text", typeof(RectTransform));
		gameObject.transform.SetParent(_parent, false);
		TextMeshProUGUI text = gameObject.AddComponent<TextMeshProUGUI>();
		text.text = _text;
		text.fontSize = _size;
		text.alignment = _alignment;
		text.color = _color;
		text.raycastTarget = false;
		text.enableWordWrapping = false;
		text.overflowMode = TextOverflowModes.Ellipsis;

		RectTransform rect = gameObject.transform as RectTransform;
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = new Vector2(3f, 0f);
		rect.offsetMax = new Vector2(-3f, 0f);
	}

	private static void SetLayout(
		GameObject _gameObject,
		float _width,
		float _height,
		bool _flexibleWidth,
		bool _flexibleHeight)
	{
		LayoutElement layout = _gameObject.GetComponent<LayoutElement>();
		if (layout == null)
			layout = _gameObject.AddComponent<LayoutElement>();

		if (_width > 0f)
		{
			layout.preferredWidth = _width;
			layout.minWidth = _width;
		}

		if (_height > 0f)
		{
			layout.preferredHeight = _height;
			layout.minHeight = _height;
		}

		layout.flexibleWidth = _flexibleWidth ? 1f : 0f;
		layout.flexibleHeight = _flexibleHeight ? 1f : 0f;
	}

	private void ClearChildren(Transform _parent)
	{
		for (int i = _parent.childCount - 1; i >= 0; i--)
		{
			GameObject child = _parent.GetChild(i).gameObject;
			child.SetActive(false);
			Destroy(child);
		}
	}

	private static ScrollRect FindScroll(string _rootName, Transform _root)
	{
		Transform found = FindDeepChild(_root, _rootName);
		if (found == null)
			return null;

		ScrollRect scroll = found.GetComponent<ScrollRect>();
		return scroll != null ? scroll : found.GetComponentInChildren<ScrollRect>(true);
	}

	private RectTransform FindScrollContent(string _rootName)
	{
		ScrollRect scroll = FindScroll(_rootName, transform);
		return scroll != null ? scroll.content as RectTransform : null;
	}

	private static T FindDeepComponent<T>(Transform _root, string _name) where T : Component
	{
		Transform found = FindDeepChild(_root, _name);
		return found != null ? found.GetComponent<T>() : null;
	}

	private static Transform FindDeepChild(Transform _parent, string _name)
	{
		if (_parent == null)
			return null;

		if (_parent.name == _name)
			return _parent;

		for (int i = 0; i < _parent.childCount; i++)
		{
			Transform found = FindDeepChild(_parent.GetChild(i), _name);
			if (found != null)
				return found;
		}

		return null;
	}

	private enum EditorSelectionKind
	{
		None,
		Squad,
		Row,
		Subgroup,
		Unit
	}

	private enum CardSelectorKind
	{
		SquadIcon,
		Row,
		Group,
		Unit
	}

	private sealed class SelectorHoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
	{
		private MissionPrepSquadBoardController m_Owner;
		private CardSelectorKind m_Kind;
		private SquadId m_SquadId;
		private SubgroupId m_SubgroupId;
		private int m_RowIndex;
		private UnitId m_UnitId;

		public void Initialize(
			MissionPrepSquadBoardController _owner,
			CardSelectorKind _kind,
			SquadId _squadId,
			SubgroupId _subgroupId,
			int _rowIndex,
			UnitId _unitId)
		{
			m_Owner = _owner;
			m_Kind = _kind;
			m_SquadId = _squadId;
			m_SubgroupId = _subgroupId;
			m_RowIndex = _rowIndex;
			m_UnitId = _unitId;
		}

		public void OnPointerEnter(PointerEventData _eventData)
		{
			if (m_Owner == null || (_eventData != null && _eventData.dragging))
				return;

			m_Owner.SetSelectorHover(m_Kind, m_SquadId, m_SubgroupId, m_RowIndex, m_UnitId, true);
		}

		public void OnPointerExit(PointerEventData _eventData)
		{
			if (m_Owner != null)
				m_Owner.SetSelectorHover(m_Kind, m_SquadId, m_SubgroupId, m_RowIndex, m_UnitId, false);
		}
	}

	private sealed class CardSelectorView
	{
		public CardSelectorKind Kind;
		public SquadId SquadId;
		public SubgroupId SubgroupId;
		public int RowIndex;
		public UnitId UnitId;
		public Button Button;
		public Image Image;
		public Color NormalColor;
	}
}
