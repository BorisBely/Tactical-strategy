using System;
#pragma warning disable CS0414
using System.Collections;
#pragma warning disable CS0414
using System.Collections.Generic;
#pragma warning disable CS0414
using UnityEngine;
#pragma warning disable CS0414
using UnityEngine.EventSystems;
#pragma warning disable CS0414
using UnityEngine.InputSystem;
#pragma warning disable CS0414

/// <summary>
/// RTS-выбор юнитов: одиночный ЛКМ, ctrl-toggle, box selection и групповые команды.
/// Инвентарь всегда привязан к последнему юниту в текущем выделении.
/// Клавиши (без UI): F стоп, E: LowReady→HighReady→PreAim→Aiming→PointAim, Ctrl+E: NotReady toggle, O: наблюдать, Z/C стойки, T зарядка магазина, R перезарядка, V режим огня.
/// На RTS-юнитах прямой клавиатурный ввод readiness layer отключён — см. <see cref="RtsUnitMember.ApplyDirectInputState"/>.
/// </summary>
[DisallowMultipleComponent]
public sealed partial class RtsUnitSelectionManager : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private Camera m_SelectionCamera;
	[SerializeField] private LayerMask m_SelectionRaycastMask = ~0;
	[SerializeField] private LayerMask m_CommandGroundMask = ~0;
	[SerializeField] private bool m_BlockPointerOverUi = true;
	[SerializeField, Min(2f)] private float m_BoxSelectionMinDragPixels = 12f;
	[SerializeField, Min(0.05f)] private float m_DoubleRightClickSeconds = 0.28f;
	[Tooltip("Window between the second and third accepted RMB click for Run → Sprint.")]
	[SerializeField, Min(0.05f)] private float m_TripleRightClickSeconds = 0.35f;
	[Tooltip("Hold this key with RMB (any click count) to order Sprint directly.")]
	[SerializeField] private Key m_SprintModifierKey = Key.X;
	[SerializeField, Min(1f)] private float m_QuickRotateDragThresholdPixels = 90f;
	[SerializeField, Min(1f)] private float m_InPlaceFacingDragThresholdPixels = 5f;
	[SerializeField, Min(1f)] private float m_RouteMenuDragThresholdPixels = 15f;
	[Header("Path Waypoint Hover")]
	[SerializeField, Min(0.05f)] private float m_PathHoverDelay = 0.2f;
	[SerializeField, Min(5f)] private float m_PathHoverThresholdPixels = 30f;
	[SerializeField, Min(5f)] private float m_ArrowHoverThresholdPixels = 20f;
	[SerializeField, Min(0.05f)] private float m_RouteEditHandleSize = 0.2f;
	[SerializeField, Min(5f)] private float m_RouteEditHandleHitPixels = 24f;
	[SerializeField, Min(5f)] private float m_RouteVertexSnapPixels = 40f;
	[SerializeField, Min(20f)] private float m_ArrowDeleteButtonSize = 26f;
	[SerializeField, Min(16f)] private float m_WaitPointIconSize = 22f;
	[SerializeField, Min(0f)] private float m_WaitPointIconScreenOffsetY = 28f;
	[SerializeField] private bool m_SelectFirstPlayerUnitOnStart = true;

	[Header("Draw Route")]
	[Tooltip("Минимальный сдвиг мыши (пиксели) для активации режима рисования маршрута.")]
	[SerializeField, Min(2f)] private float m_DrawRouteActivationPixels = 5f;
	[Tooltip("Минимальная дистанция (метры) между точками семплирования при рисовании.")]
	[SerializeField, Min(0.1f)] private float m_DrawRouteSampleMinDistance = 0.5f;
	[Tooltip("Эпсилон для упрощения линии (Douglas-Peucker). Больше = меньше точек.")]
	[SerializeField, Min(0.05f)] private float m_DrawRouteSimplificationEpsilon = 0.4f;
	[Tooltip("Минимальное количество waypoint-ов после упрощения (без учёта стартовой точки).")]
	[SerializeField, Min(1)] private int m_DrawRouteMinWaypoints = 1;
	[Tooltip("Дистанция (метры) для детекта стирания при обратном движении вдоль маршрута.")]
	[SerializeField, Min(0.1f)] private float m_DrawRouteEraseDistance = 0.8f;
	[Tooltip("Сколько последних точек пропускать при поиске стирания (защита от ложных срабатываний у кончика).")]
	[SerializeField, Min(1)] private int m_DrawRouteEraseLookback = 3;
	[Tooltip("Максимальная длина (метры) от конца линии, в которой ищется откат назад для стирания.")]
	[SerializeField, Min(0.5f)] private float m_DrawRouteEraseBacktrackDistance = 8f;

	[Header("Formation Spacing")]
	[Tooltip("Базовый интервал между юнитами в формации (метры).")]
	[SerializeField, Min(0.1f)] private float m_FormationLineSpacing = 2f;
	[Tooltip("Минимальный интервал шеренги при регулировке колёсиком.")]
	[SerializeField, Min(0.1f)] private float m_FormationLineSpacingMin = 0.5f;
	[Tooltip("Максимальный интервал шеренги при регулировке колёсиком.")]
	[SerializeField, Min(0.1f)] private float m_FormationLineSpacingMax = 10f;
	[Tooltip("Шаг изменения интервала колёсиком мыши.")]
	[SerializeField, Min(0.05f)] private float m_FormationLineSpacingStep = 0.25f;
	[Tooltip("Минимальный множитель скорости для синхронизации формации.")]
	[SerializeField, Range(0.1f, 1f)] private float m_FormationSyncMinSpeedMultiplier = 0.35f;
	[Tooltip("Интервал пересчёта FormationSpeedMultiplier для активных групп (сек).")]
	[SerializeField, Range(0.05f, 1f)] private float m_FormationSyncUpdateInterval = 0.25f;
	[Tooltip("Базовый радиус NavMesh-поиска для одного слота формации.")]
	[SerializeField, Min(0.05f)] private float m_FormationSlotSampleRadius = 0.5f;
	[Tooltip("Запас между диаметром агентов при расчёте минимального интервала.")]
	[SerializeField, Min(0f)] private float m_FormationSpacingSafetyMargin = 0.2f;
	[Tooltip("Сколько раз можно уменьшить фронт, если строй не помещается на NavMesh.")]
	[SerializeField, Range(0, 8)] private int m_FormationMaxFrontageReduction = 3;
	[Header("Formation Organic")]
	[Tooltip("Сила органических смещений строя. 0 — строгая сетка, 1 — рассыпной строй.")]
	[SerializeField, Range(0f, 1f)] private float m_FormationOrganicStrength = 1f;
	[Tooltip("Порог мёртвой зоны синхронизации темпа, метры.")]
	[SerializeField, Min(0f)] private float m_GroupSyncDeadzoneMeters = 0.75f;
	[Tooltip("Период в начале марша, когда синхронизация скорости не применяется.")]
	[SerializeField, Min(0f)] private float m_GroupSyncStartGraceSeconds = 1.5f;
	[Tooltip("Дистанция до слота, с которой синхронизация отключается и включается обычное торможение.")]
	[SerializeField, Min(0.25f)] private float m_GroupSyncFinishDistanceMeters = 3f;
	[Tooltip("Максимальное боковое отклонение от референсного пути для участия в синхронизации.")]
	[SerializeField, Min(0.5f)] private float m_GroupSyncMaxLateralDistanceMeters = 4f;
	[Tooltip("Насколько сильно опережение уменьшает скорость (на метр сверх мёртвой зоны).")]
	[SerializeField, Range(0f, 1f)] private float m_GroupSyncProgressGain = 0.15f;
	[Tooltip("Скорость сглаживания множителя темпа, 1/с.")]
	[SerializeField, Min(0.01f)] private float m_GroupSyncBlendPerSecond = 2f;
	[Tooltip("Сколько секунд без прогресса считать юнита застрявшим.")]
	[SerializeField, Min(0.5f)] private float m_GroupSyncStuckSeconds = 3f;
	[Tooltip("Пауза перед повтором запроса пути.")]
	[SerializeField, Min(0.25f)] private float m_GroupSyncRecoveryRetrySeconds = 1f;
	[Tooltip("Сколько повторов запроса пути делать перед отсоединением юнита от группы.")]
	[SerializeField, Range(0, 5)] private int m_GroupSyncMaxRecoveryAttempts = 2;
	[Tooltip("Порог сдвига курсора, ниже которого предпросмотр не пересчитывается.")]
	[SerializeField, Min(0.01f)] private float m_GroupPreviewAnchorThreshold = 0.15f;
	[Tooltip("Порог угла фронта для пересчёта предпросмотра.")]
	[SerializeField, Min(0.01f)] private float m_GroupPreviewForwardThresholdDegrees = 5f;

	[Header("Destination Markers")]
	[SerializeField] private GameObject m_DestinationMarkerPrefab;
	[Tooltip("Маркер вдоль пути (каждые N метров).")]
	[SerializeField] private GameObject m_PathMarkerPrefab;

	[Header("Inventory UI")]
	[SerializeField] private InventoryScreenBindings m_InventoryBindings;
	[SerializeField] private InventoryPanelView m_GroundPanel;
	[SerializeField] private InventoryPanelView m_CharacterInventoryPanel;

	[Header("Grenade Throw")]
	[SerializeField] private GrenadeThrowData m_GrenadeThrowData;
	[SerializeField, Min(0.1f)] private float m_GrenadeOrderDeleteButtonSize = 26f;
	[SerializeField, Min(0.05f)] private float m_GrenadeOrderHoverDelay = 0.2f;
	[SerializeField] private GameObject m_GrenadeAimMarkerPrefab;

	[Header("Runtime Debug")]
	[SerializeField] private List<RtsUnitMember> m_SelectedUnits = new List<RtsUnitMember>(16);
	#endregion

	#region Private Fields
	private Vector2 m_LeftMouseDownScreen;
	private bool m_IsDraggingSelection;
	private bool m_LeftMouseStartedOverUi;
	private bool m_InputBlocked;
	private float m_LastRightClickTime = -1f;
	private Coroutine m_ExchangeApproachCoroutine;
	private bool m_IsPreviewingMove;
	private bool m_IsAwaitingDoubleClick;
	private bool m_PreviewCancelled;
	private bool m_PreviewPending;
	private float m_PreviewPendingTime;
	private Vector3 m_PreviewCenterPoint;
	private List<Vector3> m_PreviewOffsets;
	private Vector3 m_LastWalkCenter;
	private List<Vector3> m_LastWalkOffsets;
	private UnitClickToMove.MoveTier m_PreviewMoveTier = UnitClickToMove.MoveTier.Walk;
	private MoveClickTier m_ClickSequenceTier;
	private bool m_ClickSequenceHasAnchor;
	private Vector3 m_ClickSequenceAnchor;
	private float m_ClickSequenceSecondTime = -1f;
	private int m_ClickSequenceUnitCount;
	private List<Vector3> m_ClickSequenceOffsets;
	private List<Vector3> m_ClickSequenceDestinations;
	private bool m_IsQuickRotateFacing;
	private bool m_HasMoveFacingSet;
	private bool m_HasFormationFacingSet;
	private bool m_PreviewCtrlFormationFacingLatched;
	private bool m_PreviewShiftEnqueueLatched;
	private bool m_PreviewPlanLatched;
	private bool m_RmbStartedOnSelectedUnit;
	private bool m_IsInPlaceFacingPreview;
	private Vector2 m_RmbDownMousePos;
	private List<float> m_PreviewFacingAngles;
	private Vector3? m_PreviewFormationForwardOverride;
	private GroupFormationFacingMode m_PreviewGroupFormationFacingMode = GroupFormationFacingMode.TurnOnArrival;
	private float m_PreviewFormationManualFacingAngle;
	private Vector3? m_PreviewFormationManualLookPoint;
	private float m_CurrentFormationSpacing;
	private int m_CurrentFormationFrontage;
	private int m_NextGroupMoveOrderId = 1;
	private readonly GroupMovePreview m_GroupMovePreview = new GroupMovePreview();
	private readonly List<Vector3> m_FormationLocalSlotScratch = new List<Vector3>(16);
	private readonly List<Vector3> m_FormationWorldSlotScratch = new List<Vector3>(16);
	private readonly List<GroupSlotResolveStatus> m_FormationStatusScratch = new List<GroupSlotResolveStatus>(16);
	private readonly List<Vector3> m_FormationUnitPositionScratch = new List<Vector3>(16);
	private readonly List<Vector3> m_FormationPreviousSlotScratch = new List<Vector3>(16);
	private readonly List<int> m_FormationPreviousUnitToSlotScratch = new List<int>(16);
	private int[] m_FormationUnitToSlotScratch = new int[16];
	private Coroutine m_PendingWalkCoroutine;
	private readonly List<GameObject> m_DirectionMarkers = new List<GameObject>();
	private readonly List<GameObject> m_PreviewDestinationMarkers = new List<GameObject>();
	private TacticalWorld m_CoverWorld;
	private UnitCoverGhostPool m_CoverGhostPool;
	private readonly List<CoverAssignmentRequest> m_CoverRequests = new List<CoverAssignmentRequest>(16);
	private readonly List<CoverAssignmentResult> m_CoverResults = new List<CoverAssignmentResult>(16);
	private readonly List<CoverSlot> m_CoverProbeScratch = new List<CoverSlot>(16);
	private readonly List<Vector3> m_CoverBaseDestinations = new List<Vector3>(16);
	private readonly List<Vector3> m_CoverDestinations = new List<Vector3>(16);
	private readonly List<float> m_CoverFacingAngles = new List<float>(16);
	private readonly List<UnitCoverGhostVisual> m_CoverGhostVisuals = new List<UnitCoverGhostVisual>(16);
	private readonly RaycastHit[] m_CoverCommandHits = new RaycastHit[16];
	private CoverAssignmentService m_CoverPlanAssignments;
	private int m_CoverPreviewSessionToken;
	private bool m_CoverPlanActive;
	private bool m_CoverPlanHasAssignment;
	private bool m_CoverGestureActive;
	private bool m_CoverDragCapable;
	private bool m_CoverGestureLocked;
	private float m_CoverSearchRadius;
	private float m_CoverClickRadius;
	private Vector3 m_CoverClickPoint;
	private Vector3 m_CoverDragAnchor;
	private Vector3 m_CoverFormationCenter;
	private Vector3 m_CoverDragLastCursorPoint;
	private Vector3 m_CoverApproachPoint;
	private CoverPlanIntent m_CoverClickIntent;
	private CoverPlanIntent m_CoverPlanIntent;
	private const int c_CoverCommandRayMask = (1 << 0) | (1 << 9) | (1 << 11);
	private GameObject m_MovePreviewFacingArrow;
	private bool m_IsHoveringPathSegment;
	private float m_PathHoverStartTime;
	private int m_HoveredUnitIndex = -1;
	private int m_HoveredSegmentIndex = -1;
	private Vector3 m_HoveredSegmentWorldPoint;
	private float m_HoveredSegmentFacingAngle;
	private bool m_IsEditingWaypointFacing;
	private bool m_IsMenuDrivenFacingEdit;
	private bool m_IsRouteMenuPending;
	private Vector2 m_RouteMenuDownScreen;
	private int m_RouteMenuUnitIndex = -1;
	private int m_RouteMenuSegmentIndex = -1;
	private Vector3 m_RouteMenuWorldPoint;
	private bool m_IsWaypointFacingLookLocked;
	private Vector3 m_WaypointFacingLockedLookPoint;
	private int m_HoveredArrowUnitIndex = -1;
	private RtsUnitMember.FacingArrowDescriptor m_HoveredFacingArrow;
	private float m_ArrowHoverStartTime;
	private bool m_IsArrowDeleteButtonVisible;
	private Rect m_ArrowDeleteButtonScreenRect;
	private bool m_IsRouteEditMode;
	private GameObject m_RouteEditHandle;
	private bool m_IsDraggingRoute;
	private int m_RouteEditWaypointIndex = -1;
	private RouteEditTargetKind m_RouteEditTargetKind;
	private int m_RouteEditVertexIndex = -1;
	private readonly List<RtsUnitMember.FacingArrowDescriptor> m_FacingArrowPickBuffer = new List<RtsUnitMember.FacingArrowDescriptor>(16);
	private readonly List<RtsUnitMember.WaitPointDescriptor> m_WaitPointPickBuffer = new List<RtsUnitMember.WaitPointDescriptor>(16);
	private readonly List<Rect> m_WaitPointIconScreenRects = new List<Rect>(16);
	private readonly List<int> m_WaitPointIconUnitIndices = new List<int>(16);
	private readonly List<int> m_WaitPointIconWaypointIndices = new List<int>(16);
	private static GUIStyle s_ArrowDeleteButtonGuiStyle;
	private static GUIStyle s_WaitPointIconGuiStyle;
	private const float c_WaitPointIconWorldYOffset = 0.03f;
	private int m_EditingUnitIndex = -1;
	private int m_EditingSegmentIndex = -1;
	private float m_EditingWaypointAngle;
	private Vector3 m_EditingWaypointAnchor;
	private RtsUnitMember.FacingArrowMode m_EditingWaypointMode;
	private Vector3 m_EditingWaypointLookPoint;
	private RtsUnitMember m_PendingExchangePlayerUnit;
	private RtsUnitMember m_PendingExchangePartnerUnit;
	private static RtsUnitSelectionManager s_Instance;
	private static GUIStyle s_RtsHintsGuiStyle;
	private static GUIStyle s_TransientMessageGuiStyle;
	private static string s_TransientMessage;
	private static float s_TransientMessageUntilUnscaledTime = -1f;

	private bool m_IsGrenadeThrowMode;
	private bool m_IsRouteGrenadePlanning;
	private Vector3 m_RouteGrenadePlanningOrigin;
	private int m_RouteGrenadePlanningUnitIndex = -1;
	private int m_RouteGrenadePlanningSegmentIndex = -1;
	private GrenadeType m_SelectedGrenadeType = GrenadeType.Fragmentation;
	private GrenadeAimMarkerController m_GrenadeAimMarker;
	private UnitGrenadeThrowController m_ActiveThrowController;
	private bool m_IsGrenadeOrderDeleteButtonVisible;
	private Rect m_GrenadeOrderDeleteButtonScreenRect;
	private int m_HoveredGrenadeOrderUnitIndex = -1;
	private int m_HoveredGrenadeOrderIndex = -1;
	private RouteOrderMarkerKind m_HoveredRouteOrderKind = RouteOrderMarkerKind.Grenade;
	private float m_GrenadeOrderHoverStartTime;
	private static GUIStyle s_GrenadeOrderDeleteButtonGuiStyle;
	private static GUIStyle s_RouteOrderMarkerGuiStyle;

	private bool m_IsRocketAimMode;
	private bool m_IsRouteRocketPlanning;
	private Vector3 m_RouteRocketPlanningOrigin;
	private int m_RouteRocketPlanningUnitIndex = -1;
	private int m_RouteRocketPlanningSegmentIndex = -1;
	private UnitRocketLauncherOrderController m_ActiveRocketController;
	private RocketLauncherAimMarkerController m_RocketAimMarker;
	private Collider[] m_RocketAimIgnoreColliders;

	private enum RouteOrderMarkerKind
	{
		Grenade = 0,
		Reload = 1,
		Locomotion = 2,
		Refill = 3,
		RocketLauncher = 4,
	}

	private bool m_IsRotateToPointMode;
	private GameObject m_RotateToPointAimMarker;
	private readonly List<LineRenderer> m_RotateToPointPreviewArrows = new List<LineRenderer>();
	private readonly List<RtsUnitMember> m_RotateToPointValidUnits = new List<RtsUnitMember>(16);
	private Material m_RotateToPointPreviewArrowMaterial;
	private static readonly Color s_RotateToPointArrowColor = new Color(1f, 0.85f, 0.2f, 0.95f);

	private Transform m_PriorityTargetTransform;
	private GameObject m_PriorityTargetMarker;

	private bool m_IsDrawingRoute;
	private int m_DrawRouteUnitIndex = -1;
	private Vector2 m_DrawRouteStartScreen;
	private readonly List<Vector3> m_DrawRoutePoints = new List<Vector3>(128);
	private Vector3 m_LastDrawSamplePoint;
	private LineRenderer m_DrawRoutePreviewLine;
	private static Material s_DrawRoutePreviewMaterial;

	private enum RouteEditTargetKind
	{
		SegmentPoint,
		WaypointVertex,
	}

	private enum RouteVertexRole
	{
		First,
		Corner,
		End,
	}

	private enum GroupFormationFacingMode
	{
		TurnOnArrival,
		HoldToEnd,
		LookAtPoint,
	}
	#endregion

	#region Public Events
	public event Action SelectionChanged;
	#endregion

	#region Public Properties
	public static RtsUnitSelectionManager Instance => s_Instance;
	public int SelectedUnitCount => m_SelectedUnits != null ? m_SelectedUnits.Count : 0;
	public bool IsMovePreviewing =>
		m_IsPreviewingMove || m_PreviewPending || m_IsAwaitingDoubleClick || m_CoverPlanActive;
	public int CoverPreviewGhostCount => m_CoverGhostVisuals.Count;
	public bool HasCoverPreviewPlan => m_CoverPlanActive;
	public float CoverPreviewSearchRadius => m_CoverSearchRadius;
	public Vector3 CoverPreviewClickPoint => m_CoverClickPoint;
	public int CoverPreviewAssignedCount
	{
		get
		{
			int count = 0;
			for (int i = 0; i < m_CoverResults.Count; i++)
			{
				if (m_CoverResults[i].HasSlot)
					count++;
			}
			return count;
		}
	}
	public bool HasSelectedUnits => SelectedUnitCount > 0;
	public bool HasAnySelection => HasSelectedUnits || HasSelectedVehicle;
	public bool ShouldPinActiveExchangeInventory =>
		InventoryExchangeController.Instance.IsActive && SelectedUnitCount > 0;
	public InventoryPanelView GroundPanel => m_GroundPanel;
	public InventoryPanelView CharacterInventoryPanel => m_CharacterInventoryPanel;
	public bool IsExchangeActive => InventoryExchangeController.Instance.IsActive;
	public bool InputBlocked => m_InputBlocked;
	public bool HasPendingExchangeApproach =>
		m_PendingExchangePlayerUnit != null && m_PendingExchangePartnerUnit != null;

	public bool ShouldSuppressCameraInput =>
		m_IsQuickRotateFacing || m_IsEditingWaypointFacing || m_IsDrawingRoute;
	#endregion

	#region Public Methods
	public bool TryGetFirstSelectedPlayerCombatStats(out UnitCombatStats _combatStats)
	{
		_combatStats = null;
		if (m_SelectedUnits == null || m_SelectedUnits.Count == 0)
			return false;

		for (int i = 0; i < m_SelectedUnits.Count; i++)
		{
			RtsUnitMember unit = m_SelectedUnits[i];
			if (unit == null || !unit.IsPlayerSelectable)
				continue;

			_combatStats = unit.GetComponent<UnitCombatStats>();
			if (_combatStats == null)
				_combatStats = unit.GetComponentInChildren<UnitCombatStats>(true);
			if (_combatStats != null)
				return true;
		}

		return false;
	}

	public int CollectSelectedPlayerCombatStats(List<UnitCombatStats> _buffer)
	{
		if (_buffer == null || m_SelectedUnits == null || m_SelectedUnits.Count == 0)
			return 0;

		for (int i = 0; i < m_SelectedUnits.Count; i++)
		{
			RtsUnitMember unit = m_SelectedUnits[i];
			if (unit == null || !unit.IsPlayerSelectable)
				continue;

			UnitCombatStats combatStats = unit.GetComponent<UnitCombatStats>();
			if (combatStats == null)
				combatStats = unit.GetComponentInChildren<UnitCombatStats>(true);
			if (combatStats == null || _buffer.Contains(combatStats))
				continue;

			_buffer.Add(combatStats);
		}

		return _buffer.Count;
	}
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		s_Instance = this;
		m_CurrentFormationSpacing = m_FormationLineSpacing;

		if (m_InventoryBindings != null)
			m_InventoryBindings.SetSelectionManager(this);

		ClearSelectionVisualsOnly();
	}

	private void OnDestroy()
	{
		if (FallenUnitInteractionMenuController.Instance != null)
			FallenUnitInteractionMenuController.Instance.ActionClicked -= HandleFallenUnitMenuAction;

		if (RouteInteractionMenuController.Instance != null)
			RouteInteractionMenuController.Instance.ActionClicked -= HandleRouteInteractionMenuAction;

		UnsubscribeVehicleMenus();

		if (m_RouteEditHandle != null)
			Destroy(m_RouteEditHandle);

		DestroyDrawRoutePreviewLine();
		ClearRotateToPointVisuals();
		if (m_RotateToPointPreviewArrowMaterial != null)
		{
			Destroy(m_RotateToPointPreviewArrowMaterial);
			m_RotateToPointPreviewArrowMaterial = null;
		}
		ClearPriorityTarget();
		DestroyPriorityTargetMarker();
		EscapeInputRouter.Remove(this);

		if (s_Instance == this)
			s_Instance = null;
	}

	private void Start()
	{
		FallenUnitInteractionMenuController.Instance.ActionClicked += HandleFallenUnitMenuAction;
		RouteInteractionMenuController.Instance.ActionClicked += HandleRouteInteractionMenuAction;
		SubscribeVehicleMenus();

		if (m_SelectFirstPlayerUnitOnStart)
		{
			TrySelectFirstPlayerUnit();
			StartCoroutine(CoEnsurePlayerUnitSelectedAfterSpawn());
		}
		else
			SyncActiveInventoryToSelection();
	}

	/// <summary>Повторный выбор после спавна юнитов (если <see cref="Start"/> отработал раньше спавнера).</summary>
	public void EnsurePlayerUnitSelected()
	{
		if (SelectedUnitCount > 0)
			return;

		TrySelectFirstPlayerUnit();
	}

	private void Update()
	{
		PerfDiagCpu.Begin(PerfDiagBucket.RtsSelection);
		try
		{
			UpdateUnguarded();
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	private void UpdateUnguarded()
	{
		if (PauseMenuController.IsPaused)
			return;

		if (m_InputBlocked)
		{
			UpdateGroupMoveSessions();
			UpdatePriorityTargetMarkerIfNeeded();
			return;
		}

		m_FKeyConsumedThisFrame = false;

		bool tacticalPick = TacticalDebugOrderSession.IsPicking ||
		                    TacticalDebugOrderSession.DidConsumeLeftClickThisFrame;
		bool commandPointPending = TacticalDebugOrderSession.IsCommandPointPending ||
		                           TacticalDebugOrderSession.DidConsumeRightClickThisFrame;

		if (m_IsRocketAimMode)
		{
			UpdateRocketAimAiming();
			HandleRocketAimInput();
			return;
		}

		if (m_IsGrenadeThrowMode)
		{
			UpdateGrenadeThrowAiming();
			HandleGrenadeThrowInput();
			return;
		}

		if (m_IsRotateToPointMode)
		{
			HandleRotateToPointInput();
			return;
		}

		if (!tacticalPick)
			HandleLeftMouseSelection();
		UpdatePathInteractions();
		if (!tacticalPick && !commandPointPending)
			HandleRightMouseCommand();
		UpdatePreviewCtrlFormationLatch();
		UpdatePreviewShiftEnqueueLatch();
		UpdatePreviewPlanLatch();
		HandleKeyboardCommands();
		UpdateGroupMoveSessions();
		UpdateGrenadeOrderHover();
		UpdatePriorityTargetMarkerIfNeeded();
	}

	private void OnGUI()
	{
		if (PerformanceIsolation.DisableRuntimeImgui)
			return;
		PerfDiagWork.OnGuiCalls++;
		if (m_IsDraggingSelection)
		{
			Rect rect = GetSelectionRect(m_LeftMouseDownScreen, Mouse.current != null ? Mouse.current.position.ReadValue() : m_LeftMouseDownScreen);
			DrawScreenRect(rect, new Color(0.2f, 0.7f, 1f, 0.15f));
			DrawScreenRectBorder(rect, 1f, new Color(0.2f, 0.7f, 1f, 0.95f));
		}

		DrawArrowDeleteButtonIfAny();
		DrawWaitPointIconsIfAny();
		DrawRouteOrderMarkersIfAny();
		DrawGrenadeOrderDeleteButtonIfAny();
		DrawGrenadeThrowModeIndicator();
		DrawRocketAimModeIndicator();
		DrawTransientMessageIfAny();
	}
	#endregion

	#region Public Methods
	public void SetInputBlocked(bool _blocked)
	{
		m_InputBlocked = _blocked;
		if (!_blocked)
			return;

		m_IsDraggingSelection = false;
		m_LeftMouseStartedOverUi = false;
		m_IsAwaitingDoubleClick = false;
		m_PreviewPending = false;
		if (m_IsPreviewingMove)
			CancelMovePreview();
		CancelDrawRoute();
		if (m_IsRouteEditMode)
			ClearRouteEditMode();
		if (m_IsEditingWaypointFacing)
			CancelWaypointFacingEdit();
		if (m_IsRouteMenuPending)
			ClearPendingRouteMenu();
	}

	public void ConfigureCamp(Camera _selectionCamera, int _selectionMask, int _commandGroundMask)
	{
		m_SelectionCamera = _selectionCamera;
		m_SelectionRaycastMask = _selectionMask;
		m_CommandGroundMask = _commandGroundMask;
		m_BlockPointerOverUi = true;
		m_SelectFirstPlayerUnitOnStart = false;
	}

	public void ClearSelection()
	{
		ClearAllPathInteractions();
		ClearSelectedVehicle();
		SetSelection(new List<RtsUnitMember>(0));
	}

	public bool IsUnitSelected(RtsUnitMember _unit)
	{
		return _unit != null && m_SelectedUnits != null && m_SelectedUnits.Contains(_unit);
	}

	public void CopyValidSelectedUnits(List<RtsUnitMember> _buffer)
	{
		if (_buffer == null)
			return;

		_buffer.Clear();
		if (m_SelectedUnits == null)
			return;

		for (int i = 0; i < m_SelectedUnits.Count; i++)
		{
			RtsUnitMember unit = m_SelectedUnits[i];
			if (unit != null && UnitFallenStateUtility.IsRtsControllable(unit))
				_buffer.Add(unit);
		}
	}

	/// <summary>
	/// Stage 2.2a: programmatic group move with formation offsets (test seam,
	/// no mouse required). Returns the number of units that received an order.
	/// </summary>
	public int IssueGroupMove(
		List<RtsUnitMember> _units,
		Vector3 _point,
		UnitClickToMove.MoveTier _tier = UnitClickToMove.MoveTier.Walk,
		bool _enqueue = false,
		int _waitGroup = 0)
	{
		if (_units == null)
			return 0;

		List<RtsUnitMember> valid = new List<RtsUnitMember>(_units.Count);
		for (int i = 0; i < _units.Count; i++)
		{
			RtsUnitMember unit = _units[i];
			if (unit != null && UnitFallenStateUtility.IsRtsControllable(unit) && !valid.Contains(unit))
				valid.Add(unit);
		}

		if (valid.Count == 0)
			return 0;

		FormationLayoutUtility.FormationBuildResult built =
			BuildFormationLayout(valid, _point, null, _forceRebuildBindings: true);

		List<Vector3> offsets = built.Offsets != null
			? new List<Vector3>(built.Offsets)
			: new List<Vector3>();
		List<Vector3> resolved = new List<Vector3>(valid.Count);
		for (int i = 0; i < valid.Count; i++)
		{
			if (m_GroupMovePreview.IsBuilt && i < m_GroupMovePreview.SlotWorldDestinations.Count)
			{
				resolved.Add(m_GroupMovePreview.SlotWorldDestinations[i]);
				continue;
			}

			Vector3 offset = i < offsets.Count ? offsets[i] : Vector3.zero;
			resolved.Add(ResolveFormationDestination(_point, offset));
		}

		GroupMoveOrder? order = BuildGroupMoveOrderForCommit(valid, _point, _tier, null);
		if (_enqueue && order.HasValue)
		{
			ShiftEnqueueMoveOrders(
				valid,
				offsets,
				_point,
				null,
				_tier,
				_waitGroup,
				RtsUnitMember.FacingArrowMode.TurnOverDistance,
				null,
				false,
				null,
				false,
				resolved,
				order);
			return valid.Count;
		}

		int issued = 0;
		for (int i = 0; i < valid.Count; i++)
		{
			Vector3 dest = i < resolved.Count
				? resolved[i]
				: _point;
			// Same two-call sequence as ExecuteWalkOrder: route metadata first,
			// then the driver order.
			valid[i].SetDestinationDirect(dest, _tier);
			valid[i].IssueMoveOrder(dest, _tier);
			issued++;
		}

		if (order.HasValue)
		{
			Vector3 forward = FormationLayoutUtility.ResolveFormationForward(valid, _point, null);
			int frontage = m_GroupMovePreview.EffectiveFrontage > 0
				? m_GroupMovePreview.EffectiveFrontage
				: GroupFormationLayout.ResolveCompactFrontage(valid.Count);
			StartGroupMoveSession(
				valid,
				_point,
				forward,
				frontage,
				ResolveCurrentFormationSpacing(valid),
				_tier,
				offsets,
				resolved,
				order);
		}

		return issued;
	}

	public void CommandSelectedStanding()
	{
		CommandSelectedStance(LocomotionStance.Standing);
	}

	public void CommandSelectedCrouch()
	{
		CommandSelectedStance(LocomotionStance.Crouch);
	}

	public void CommandSelectedProne()
	{
		if (!LocomotionProneFeature.Enabled)
			return;
		CommandSelectedStance(LocomotionStance.Prone);
	}

	public void CommandSelectedReady()
	{
		SetSelectedReady(true);
	}

	public void CommandSelectedNotReady()
	{
		ToggleSelectedPeacefulNotReady();
	}

	public void ToggleSelectedReady()
	{
		ForEachSelectedUnitWithGroupStagger((_unit, _stagger) =>
		{
			if (_unit.RequestPlayerCombatInterrupt(FastMoveExitReason.PlayerReady))
				return;
			_unit.CycleCombatPose(_stagger);
		});
	}

	public void ToggleSelectedPeacefulNotReady()
	{
		ForEachSelectedUnitWithGroupStagger((_unit, _stagger) =>
		{
			UnitWeaponReadyHandsLayer readyHands = _unit.GetComponent<UnitWeaponReadyHandsLayer>();
			if (readyHands != null && readyHands.IsPeacefulNotReady &&
			    _unit.RequestPlayerCombatInterrupt(FastMoveExitReason.PlayerReady))
				return;
			_unit.TogglePeacefulNotReady(_stagger);
		});
	}

	public void SetSelectedPeacefulCarryPose(WeaponPoseState _pose)
	{
		ForEachSelectedUnitWithGroupStagger((_unit, _stagger) => _unit.SetPeacefulCarryPose(_pose, _stagger));
	}

	public void SetSelectedWeaponPoseMode(WeaponPoseMode _mode)
	{
		ForEachSelectedUnitWithGroupStagger((_unit, _stagger) =>
		{
			if (_unit.RequestPlayerCombatInterrupt(FastMoveExitReason.PlayerReady))
				return;
			_unit.SetWeaponPoseModeWanted(_mode, _stagger);
		});
	}

	public void ToggleSelectedObservation()
	{
		ForEachSelectedUnitWithGroupStagger((_unit, _stagger) =>
		{
			UnitWeaponReadyHandsLayer readyHands = _unit.GetComponent<UnitWeaponReadyHandsLayer>();
			readyHands?.ToggleObservation();
		});
	}

	public UnitWeaponReadyHandsLayer GetPrimarySelectedReadyHands()
	{
		List<RtsUnitMember> valid = GetValidSelectedUnits();
		if (valid == null || valid.Count == 0 || valid[0] == null)
			return null;
		return valid[0].GetComponent<UnitWeaponReadyHandsLayer>();
	}

	public UnitSpineLean GetPrimarySelectedSpineLean()
	{
		List<RtsUnitMember> valid = GetValidSelectedUnits();
		if (valid == null || valid.Count == 0 || valid[0] == null)
			return null;
		return valid[0].GetComponent<UnitSpineLean>();
	}

	/// <summary>Отладка peek: цикл 0 → 1 → 2 → 3 → 0 на стороне _side (−1 влево, +1 вправо).</summary>
	public void CycleSelectedSpineLean(int _side)
	{
		List<RtsUnitMember> valid = GetValidSelectedUnits();
		if (valid == null || valid.Count == 0)
		{
			Debug.LogWarning("[SpineLean] нет выбранного юнита.");
			return;
		}

		for (int i = 0; i < valid.Count; i++)
		{
			RtsUnitMember unit = valid[i];
			if (unit == null)
				continue;

			UnitSpineLean lean = unit.GetComponent<UnitSpineLean>();
			if (lean == null)
			{
				Debug.LogWarning($"[SpineLean] {unit.name}: UnitSpineLean отсутствует.", unit);
				continue;
			}

			if (!lean.isActiveAndEnabled)
			{
				Debug.LogWarning($"[SpineLean] {unit.name}: UnitSpineLean был выключен — включаю.", unit);
				lean.enabled = true;
			}

			lean.CycleLeanSide(_side);
		}
	}

	/// <summary>Совместимость: −1 влево / +1 вправо квантуется к уровню через SetLeanTarget.</summary>
	public void ToggleSelectedSpineLean(float _lean01)
	{
		CycleSelectedSpineLean(_lean01 < 0f ? -1 : 1);
	}

	public void ConfigureInventoryPanels(InventoryPanelView _groundPanel, InventoryPanelView _characterInventoryPanel)
	{
		m_GroundPanel = _groundPanel;
		m_CharacterInventoryPanel = _characterInventoryPanel;
	}

	public bool TryMoveGroundSlotToCharacter(int _groundSlotIndex)
	{
		CharacterInventory inventory = GetActiveInventory();
		if (inventory == null || m_GroundPanel == null || m_CharacterInventoryPanel == null)
			return false;

		var groundSlots = m_GroundPanel.Slots;
		if (_groundSlotIndex < 0 || _groundSlotIndex >= groundSlots.Count)
			return false;

		InventorySlotView slot = groundSlots[_groundSlotIndex];
		if (!slot.TryTakeItem(out InventorySlotRuntimeData data))
			return false;

		InventorySlotRuntimeData forInventory = data;
		forInventory.WorldSource = null;

		if (!inventory.TryAdd(forInventory))
		{
			slot.SetItem(data);
			return false;
		}

		InventoryWindowAudioUtility.TryPlayInventoryAddSoundFromSlot(inventory, forInventory);

		if (data.WorldSource != null)
			data.WorldSource.OnTransferredToCharacterInventory();

		m_GroundPanel.NotifyGroundSlotItemTakenAway(slot);
		inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
		return true;
	}

	public bool TryMoveCharacterSlotToGround(int _characterSlotIndex)
	{
		CharacterInventory inventory = GetActiveInventory();
		if (inventory == null || m_GroundPanel == null || m_CharacterInventoryPanel == null)
			return false;

		InventorySlotRuntimeData data;
		if (_characterSlotIndex == -1)
		{
			if (!inventory.TryRemoveMainHandEquipment(out data))
				return false;
		}
		else
		{
			if (!inventory.TryRemoveBagAt(_characterSlotIndex, out data))
				return false;
		}

		return TryCompleteCharacterToGroundTransfer(inventory, data, null, _characterSlotIndex == -1);
	}

	public bool TryQuickTransferCtrlClick(InventorySlotView _slot)
	{
		if (_slot == null || !_slot.HasItem)
			return false;

		CharacterInventory inventory = GetActiveInventory();
		if (inventory == null || m_GroundPanel == null || m_CharacterInventoryPanel == null)
			return false;

		bool fromGround = IsSlotOnPanel(_slot, m_GroundPanel);
		bool fromChar = IsSlotOnPanel(_slot, m_CharacterInventoryPanel);
		Debug.Log($"[VehicleInv] Ctrl+click fromGround={fromGround} fromChar={fromChar} exchangeActive={IsExchangeActive} hasVehiclePartner={GetPartnerVehicleInventory() != null} item={_slot.Data.Definition?.name ?? "??"}");

		if (fromGround)
			return TryQuickTransferGroundToCharacterInternal(inventory, _slot);

		if (fromChar)
			return TryQuickTransferCharacterToGroundInternal(inventory, _slot);

		return false;
	}

	public bool TryResolveCharacterInventorySlot(
		InventorySlotView _slot,
		CharacterInventory _inventory,
		out bool _isMainHand,
		out int _bagIndex)
	{
		return TryResolveCharacterInventorySlot(_slot, _inventory, out _isMainHand, out bool _, out bool _, out _bagIndex);
	}

	public bool TryResolveCharacterInventorySlot(
		InventorySlotView _slot,
		CharacterInventory _inventory,
		out bool _isMainHand,
		out bool _isHead,
		out int _bagIndex)
	{
		return TryResolveCharacterInventorySlot(_slot, _inventory, out _isMainHand, out _isHead, out bool _, out _bagIndex);
	}

	public bool TryResolveCharacterInventorySlot(
		InventorySlotView _slot,
		CharacterInventory _inventory,
		out bool _isMainHand,
		out bool _isHead,
		out bool _isBack,
		out int _bagIndex)
	{
		return TryResolveInventorySlotOnPanel(
			_slot,
			m_CharacterInventoryPanel,
			_inventory,
			out _isMainHand,
			out _isHead,
			out _isBack,
			out _bagIndex);
	}

	public bool TryResolvePartnerInventorySlot(
		InventorySlotView _slot,
		CharacterInventory _inventory,
		out bool _isMainHand,
		out bool _isHead,
		out bool _isBack,
		out int _bagIndex)
	{
		return TryResolveInventorySlotOnPanel(
			_slot,
			m_GroundPanel,
			_inventory,
			out _isMainHand,
			out _isHead,
			out _isBack,
			out _bagIndex);
	}

	public bool TryResolveInventorySlotOnPanel(
		InventorySlotView _slot,
		InventoryPanelView _panel,
		CharacterInventory _inventory,
		out bool _isMainHand,
		out bool _isHead,
		out bool _isBack,
		out int _bagIndex)
	{
		_isMainHand = false;
		_isHead = false;
		_isBack = false;
		_bagIndex = -1;

		if (_panel == null || _slot == null || _inventory == null || !_slot.HasItem)
			return false;

		if (!IsSlotOnPanel(_slot, _panel))
			return false;

		int slotIndex = _panel.GetInventorySlotListIndex(_slot);
		if (slotIndex < 0)
			return false;

		int lead = _panel.LeadingEquipmentSlotCount;
		if (slotIndex < lead)
		{
			if (slotIndex == 0)
			{
				_isMainHand = true;
				return _inventory.HasMainHandEquipment;
			}

			if (slotIndex == 1)
			{
				_isHead = true;
				return _inventory.HasHeadEquipment;
			}

			if (slotIndex == 2)
			{
				_isBack = true;
				return _inventory.HasBackEquipment;
			}

			return false;
		}

		_bagIndex = slotIndex - lead;
		return _bagIndex >= 0 && _bagIndex < _inventory.BagCount;
	}

	/// <summary>С земли на панель персонажа: сначала экипировка (слот оружия), иначе — в сумку.</summary>
	public bool TryRouteGroundDragOnCharacterPanel(
		InventoryGroundToCharacterDrag _drag,
		Vector2 _screenPosition,
		Camera _eventCamera,
		bool _requireActiveDrag = true)
	{
		if (_drag == null || (_requireActiveDrag && !_drag.WasDraggingThisFrame))
			return false;

		InventorySlotView slot = _drag.SlotView;
		RuntimeInventoryModificationCoordinator coordinator = RuntimeInventoryModificationCoordinator.Instance;
		if (slot != null && WeaponEquipUtility.CanEquipToMainHand(slot.Data) && coordinator != null &&
		    coordinator.IsScreenPointOverCharacterMainHandSlot(_screenPosition, _eventCamera) &&
		    coordinator.TryEquipWeaponDragToMainHand())
			return true;

		if (slot != null && HelmetEquipUtility.CanEquipToHead(slot.Data) && coordinator != null &&
		    coordinator.IsScreenPointOverCharacterHeadSlot(_screenPosition, _eventCamera) &&
		    coordinator.TryEquipHelmetDragToHead())
			return true;

		if (slot != null && BackpackEquipUtility.CanEquipToBack(slot.Data) && coordinator != null &&
		    coordinator.IsScreenPointOverCharacterBackSlot(_screenPosition, _eventCamera) &&
		    coordinator.TryEquipBackpackDragToBack())
			return true;

		return TryAcceptDraggedGroundSlot(_drag, _requireActiveDrag);
	}

	/// <summary>С панели персонажа: снять оружие в сумку или экипировать из сумки в слот оружия.</summary>
	public bool TryRouteCharacterDragOnCharacterPanel(
		InventoryCharacterToGroundDrag _drag,
		Vector2 _screenPosition,
		Camera _eventCamera,
		bool _requireActiveDrag = true)
	{
		if (_drag == null || (_requireActiveDrag && !_drag.WasDraggingThisFrame))
			return false;

		if (InventoryScreenBindings.Instance != null && InventoryScreenBindings.Instance.IsVehicleInventoryActive)
			return TryRouteVehicleDragOnCharacterPanel(_drag, _screenPosition, _eventCamera, _requireActiveDrag);

		RuntimeInventoryModificationCoordinator coordinator = RuntimeInventoryModificationCoordinator.Instance;
		if (coordinator == null)
			return false;

		if (_drag.CapturedFromMainHandEquipmentSlot)
		{
			if (!coordinator.IsScreenPointOverCharacterPanel(_screenPosition, _eventCamera))
				return false;

			if (coordinator.IsScreenPointOverCharacterMainHandSlot(_screenPosition, _eventCamera))
				return false;

			return TryAcceptMainHandDragToBag(_drag);
		}

		if (_drag.CapturedFromHeadEquipmentSlot)
		{
			if (!coordinator.IsScreenPointOverCharacterPanel(_screenPosition, _eventCamera))
				return false;

			if (coordinator.IsScreenPointOverCharacterHeadSlot(_screenPosition, _eventCamera))
				return false;

			return TryAcceptHeadDragToBag(_drag);
		}

		if (_drag.CapturedFromBackEquipmentSlot)
		{
			if (!coordinator.IsScreenPointOverCharacterPanel(_screenPosition, _eventCamera))
				return false;

			if (coordinator.IsScreenPointOverCharacterBackSlot(_screenPosition, _eventCamera))
				return false;

			return TryAcceptBackDragToBag(_drag);
		}

		if (coordinator.IsScreenPointOverCharacterMainHandSlot(_screenPosition, _eventCamera))
			return coordinator.TryEquipWeaponDragToMainHand();

		if (coordinator.IsScreenPointOverCharacterHeadSlot(_screenPosition, _eventCamera))
			return coordinator.TryEquipHelmetDragToHead();

		if (coordinator.IsScreenPointOverCharacterBackSlot(_screenPosition, _eventCamera))
			return coordinator.TryEquipBackpackDragToBack();

		return false;
	}

	/// <summary>Снять экипированное оружие в сумку (drag на панель инвентаря, не на землю).</summary>
	public bool TryAcceptMainHandDragToBag(InventoryCharacterToGroundDrag _drag)
	{
		if (_drag == null || !_drag.CapturedFromMainHandEquipmentSlot)
			return false;

		CharacterInventory inventory = GetActiveInventory();
		if (inventory == null || m_CharacterInventoryPanel == null)
			return false;

		if (!inventory.TryUnequipMainHandToBag())
			return false;

		DestroyDetachedDragSlotIfNeeded(_drag.SlotView, m_CharacterInventoryPanel);
		inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
		RuntimeInventoryModificationCoordinator.Instance?.ScheduleRefreshInlineModificationRowsAfterDrag();
		return true;
	}

	/// <summary>Снять экипированный шлем в сумку (drag на панель инвентаря, не на землю).</summary>
	public bool TryAcceptHeadDragToBag(InventoryCharacterToGroundDrag _drag)
	{
		if (_drag == null || !_drag.CapturedFromHeadEquipmentSlot)
			return false;

		CharacterInventory inventory = GetActiveInventory();
		if (inventory == null || m_CharacterInventoryPanel == null)
			return false;

		if (!inventory.TryUnequipHeadToBag())
			return false;

		DestroyDetachedDragSlotIfNeeded(_drag.SlotView, m_CharacterInventoryPanel);
		inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
		RuntimeInventoryModificationCoordinator.Instance?.ScheduleRefreshInlineModificationRowsAfterDrag();
		return true;
	}

	/// <summary>Снять экипированный рюкзак в сумку (drag на панель инвентаря, не на землю).</summary>
	public bool TryAcceptBackDragToBag(InventoryCharacterToGroundDrag _drag)
	{
		if (_drag == null || !_drag.CapturedFromBackEquipmentSlot)
			return false;

		CharacterInventory inventory = GetActiveInventory();
		if (inventory == null || m_CharacterInventoryPanel == null)
			return false;

		if (!inventory.TryUnequipBackToBag())
			return false;

		DestroyDetachedDragSlotIfNeeded(_drag.SlotView, m_CharacterInventoryPanel);
		inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
		RuntimeInventoryModificationCoordinator.Instance?.ScheduleRefreshInlineModificationRowsAfterDrag();
		return true;
	}

	public bool TryAcceptDraggedGroundSlot(InventoryGroundToCharacterDrag _drag, bool _requireActiveDrag = true)
	{
		if (_drag == null || (_requireActiveDrag && !_drag.WasDraggingThisFrame))
			return false;

		if (IsExchangeActive)
			return TryAcceptPartnerDragToPlayerBag(_drag, _requireActiveDrag);

		CharacterInventory inventory = GetActiveInventory();
		InventorySlotView slot = _drag.SlotView;
		if (inventory == null || m_CharacterInventoryPanel == null || slot == null || !slot.HasItem)
			return false;

		InventorySlotRuntimeData data = slot.Data;
		InventorySlotRuntimeData forInventory = data;
		forInventory.WorldSource = null;

		if (!inventory.TryAdd(forInventory))
			return false;

		InventoryWindowAudioUtility.TryPlayInventoryAddSoundFromSlot(inventory, forInventory);

		if (data.WorldSource != null)
			data.WorldSource.OnTransferredToCharacterInventory();

		slot.SetItem(forInventory);
		if (!m_CharacterInventoryPanel.AdoptDraggedSlot(slot))
		{
			if (inventory.BagCount > 0)
				inventory.TryRemoveBagAt(inventory.BagCount - 1, out _);
			return false;
		}

		RuntimeInventoryModificationCoordinator.Instance?.ScheduleRefreshInlineModificationRowsAfterDrag();
		return true;
	}

	public bool TryAcceptDraggedCharacterSlot(InventoryCharacterToGroundDrag _drag)
	{
		if (_drag == null || !_drag.WasDraggingThisFrame)
			return false;

		CharacterInventory inventory = GetActiveInventory();
		InventorySlotView slot = _drag.SlotView;
		if (inventory == null || m_GroundPanel == null || m_CharacterInventoryPanel == null || slot == null || !slot.HasItem)
			return false;

		InventorySlotRuntimeData data;
		if (_drag.CapturedFromMainHandEquipmentSlot)
		{
			if (!inventory.TryRemoveMainHandEquipment(out data))
				return false;
		}
		else if (_drag.CapturedFromHeadEquipmentSlot)
		{
			if (!inventory.TryRemoveHeadEquipment(out data))
				return false;
		}
		else if (_drag.CapturedFromBackEquipmentSlot)
		{
			if (!inventory.TryRemoveBackEquipment(out data))
				return false;
		}
		else
		{
			int bagIndex = _drag.CapturedBagIndex;
			if (bagIndex < 0 || bagIndex >= inventory.BagCount)
				return false;
			if (!inventory.TryRemoveBagAt(bagIndex, out data))
				return false;
		}

		if (IsExchangeActive)
			return TryCompleteCharacterToPartnerTransfer(
				inventory,
				data,
				slot,
				_drag.CapturedFromMainHandEquipmentSlot,
				_drag.CapturedFromHeadEquipmentSlot,
				_drag.CapturedFromBackEquipmentSlot);

		return TryCompleteCharacterToGroundTransfer(
			inventory,
			data,
			slot,
			_drag.CapturedFromMainHandEquipmentSlot,
			_drag.CapturedFromHeadEquipmentSlot,
			_drag.CapturedFromBackEquipmentSlot);
	}

	/// <summary>Выброс из панели персонажа за пределы окон инвентаря (в мир / на «землю»).</summary>
	public bool TryDropCharacterDragOutsidePanels(InventoryCharacterToGroundDrag _drag)
	{
		if (_drag == null)
			return false;

		if (InventoryScreenBindings.Instance != null &&
		    InventoryScreenBindings.Instance.IsVehicleInventoryActive)
			return false;

		CharacterInventory inventory = GetActiveInventory();
		InventorySlotView slot = _drag.SlotView;
		if (inventory == null || m_CharacterInventoryPanel == null || slot == null || !slot.HasItem)
			return false;

		InventorySlotRuntimeData data;
		if (_drag.CapturedFromMainHandEquipmentSlot)
		{
			if (!inventory.TryRemoveMainHandEquipment(out data))
				return false;
		}
		else if (_drag.CapturedFromHeadEquipmentSlot)
		{
			if (!inventory.TryRemoveHeadEquipment(out data))
				return false;
		}
		else if (_drag.CapturedFromBackEquipmentSlot)
		{
			if (!inventory.TryRemoveBackEquipment(out data))
				return false;
		}
		else
		{
			int bagIndex = _drag.CapturedBagIndex;
			if (bagIndex < 0 || bagIndex >= inventory.BagCount)
				return false;

			if (!inventory.TryRemoveBagAt(bagIndex, out data))
				return false;
		}

		return TryCompleteCharacterToWorldDrop(
			inventory,
			data,
			slot,
			_drag.CapturedFromMainHandEquipmentSlot,
			_drag.CapturedFromHeadEquipmentSlot,
			_drag.CapturedFromBackEquipmentSlot);
	}

	/// <summary>Выброс предмета партнёра за пределы окон инвентаря во время обмена.</summary>
	public bool TryDropPartnerDragOutsidePanels(InventoryGroundToCharacterDrag _drag)
	{
		if (!IsExchangeActive || _drag == null)
			return false;

		CharacterInventory partner = GetPartnerInventory();
		InventorySlotView slot = _drag.SlotView;
		if (partner == null || m_GroundPanel == null || slot == null || !slot.HasItem)
			return false;

		if (!TryRemovePartnerItemByGroundSlotIndex(
			    _drag.CapturedGroundSlotIndex,
			    slot,
			    partner,
			    out InventorySlotRuntimeData data,
			    out bool isMainHand,
			    out bool isHead,
			    out bool isBack))
			return false;

		return TryCompletePartnerToWorldDrop(partner, data, slot, isMainHand, isHead, isBack);
	}

	public bool TryEquipFromCharacterBagDoubleClick(InventorySlotView _slot)
	{
		if (_slot == null || !_slot.HasItem)
		{
			Debug.Log($"{nameof(RtsUnitSelectionManager)}.{nameof(TryEquipFromCharacterBagDoubleClick)}: слот null или пустой.");
			return false;
		}

		if (TryEquipFromVehicleInventoryDoubleClick(_slot))
			return true;

		CharacterInventory inventory = GetActiveInventory();
		if (inventory == null || m_CharacterInventoryPanel == null)
		{
			Debug.Log(
				$"{nameof(RtsUnitSelectionManager)}.{nameof(TryEquipFromCharacterBagDoubleClick)}: inventory={(inventory != null ? inventory.name : "null")}, CharacterInventoryPanel={(m_CharacterInventoryPanel != null ? m_CharacterInventoryPanel.name : "null")}.");
			return false;
		}

		if (!TryResolveCharacterInventorySlot(_slot, inventory, out bool isMainHand, out bool isHead, out bool isBack, out int bagIndex))
		{
			Debug.Log(
				$"{nameof(RtsUnitSelectionManager)}.{nameof(TryEquipFromCharacterBagDoubleClick)}: не удалось сопоставить слот UI с инвентарём (панель / Content / LeadingEquipmentSlotCount). Слот '{_slot.name}'.");
			return false;
		}

		Debug.Log(
			$"{nameof(TryEquipFromCharacterBagDoubleClick)}: isMainHand={isMainHand}, bagIndex={bagIndex}, item={_slot.Data.Definition?.name ?? _slot.Data.DisplayName}");

		if (isMainHand)
		{
			if (!inventory.TryUnequipMainHandToBag())
			{
				Debug.Log($"{nameof(TryEquipFromCharacterBagDoubleClick)}: TryUnequipMainHandToBag failed.");
				return false;
			}

			inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
			RuntimeInventoryModificationCoordinator.Instance?.ClearModificationUiSelection();
			return true;
		}

		if (isHead)
		{
			if (!inventory.TryUnequipHeadToBag())
			{
				Debug.Log($"{nameof(TryEquipFromCharacterBagDoubleClick)}: TryUnequipHeadToBag failed.");
				return false;
			}

			inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
			RuntimeInventoryModificationCoordinator.Instance?.ClearModificationUiSelection();
			return true;
		}

		if (isBack)
		{
			if (!inventory.TryUnequipBackToBag())
			{
				Debug.Log($"{nameof(TryEquipFromCharacterBagDoubleClick)}: TryUnequipBackToBag failed.");
				return false;
			}

			inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
			RuntimeInventoryModificationCoordinator.Instance?.ClearModificationUiSelection();
			return true;
		}

		InventorySlotRuntimeData data = _slot.Data;
		if (data.Definition == null || !data.Definition.IsEquipment)
		{
			Debug.Log(
				$"{nameof(TryEquipFromCharacterBagDoubleClick)}: предмет не Equipment (Definition={data.Definition?.name ?? "null"}, IsEquipment={data.Definition != null && data.Definition.IsEquipment}).");
			return false;
		}

		if (HelmetEquipUtility.CanEquipToHead(data))
		{
			if (inventory.HasHeadEquipment && inventory.HeadEquipment.Definition == data.Definition)
			{
				if (!inventory.TryUnequipHeadToBag())
					return false;
				inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
				RuntimeInventoryModificationCoordinator.Instance?.ClearModificationUiSelection();
				return true;
			}

			UnitHeadEquipment headEquipment = inventory.GetComponentInChildren<UnitHeadEquipment>(true);
			if (headEquipment == null)
			{
				Debug.LogWarning($"{nameof(RtsUnitSelectionManager)}: на юните с {nameof(CharacterInventory)} нет {nameof(UnitHeadEquipment)}.", this);
				return false;
			}

			UnitIndividualTraits traits = inventory.GetComponentInChildren<UnitIndividualTraits>(true);
			UnitCharacterAppearance appearance = inventory.GetComponentInChildren<UnitCharacterAppearance>(true);
			if (!inventory.TryMoveBagItemToHead(bagIndex, headEquipment, traits, appearance))
				return false;

			inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
			RuntimeInventoryModificationCoordinator.Instance?.ClearModificationUiSelection();
			return true;
		}

		if (BackpackEquipUtility.CanEquipToBack(data))
		{
			if (inventory.HasBackEquipment && inventory.BackEquipment.Definition == data.Definition)
			{
				if (!inventory.TryUnequipBackToBag())
					return false;
				inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
				RuntimeInventoryModificationCoordinator.Instance?.ClearModificationUiSelection();
				return true;
			}

			UnitBackEquipment backEquipment = inventory.GetComponentInChildren<UnitBackEquipment>(true);
			if (backEquipment == null)
			{
				Debug.LogWarning($"{nameof(RtsUnitSelectionManager)}: на юните с {nameof(CharacterInventory)} нет {nameof(UnitBackEquipment)}.", this);
				return false;
			}

			if (!inventory.TryMoveBagItemToBack(bagIndex, backEquipment))
				return false;

			inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
			RuntimeInventoryModificationCoordinator.Instance?.ClearModificationUiSelection();
			return true;
		}

		if (!WeaponEquipUtility.CanEquipToMainHand(data))
			return false;

		if (inventory.HasMainHandEquipment && inventory.MainHandEquipment.Definition == data.Definition)
		{
			if (!inventory.TryUnequipMainHandToBag())
				return false;
			inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
			RuntimeInventoryModificationCoordinator.Instance?.ClearModificationUiSelection();
			return true;
		}

		UnitEquipment equipment = inventory.GetComponentInChildren<UnitEquipment>(true);
		if (equipment == null)
		{
			Debug.LogWarning($"{nameof(RtsUnitSelectionManager)}: на юните с {nameof(CharacterInventory)} нет {nameof(UnitEquipment)}.", this);
			return false;
		}

		if (!inventory.TryMoveBagItemToMainHand(bagIndex, equipment))
		{
			Debug.Log(
				$"{nameof(TryEquipFromCharacterBagDoubleClick)}: TryMoveBagItemToMainHand failed (bagIndex={bagIndex}, BagCount={inventory.BagCount}).");
			return false;
		}

		inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
		RuntimeInventoryModificationCoordinator.Instance?.ClearModificationUiSelection();
		return true;
	}

	/// <summary>Экипировать оружие из сумки в основную руку (drag на слот экипировки).</summary>
	public bool TryEquipCharacterBagWeaponToMainHand(int _bagIndex, InventorySlotView _slotView)
	{
		CharacterInventory inventory = GetActiveInventory();
		if (inventory == null || m_CharacterInventoryPanel == null || _bagIndex < 0 || _bagIndex >= inventory.BagCount)
			return false;

		UnitEquipment equipment = inventory.GetComponentInChildren<UnitEquipment>(true);
		if (equipment == null)
			return false;

		if (!inventory.TryMoveBagItemToMainHand(_bagIndex, equipment))
			return false;

		DestroyDetachedDragSlotIfNeeded(_slotView, m_CharacterInventoryPanel);
		inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
		return true;
	}

	/// <summary>Экипировать шлем из сумки в слот головы (drag на слот экипировки).</summary>
	public bool TryEquipCharacterBagHelmetToHead(int _bagIndex, InventorySlotView _slotView)
	{
		CharacterInventory inventory = GetActiveInventory();
		if (inventory == null || m_CharacterInventoryPanel == null || _bagIndex < 0 || _bagIndex >= inventory.BagCount)
			return false;

		UnitHeadEquipment headEquipment = inventory.GetComponentInChildren<UnitHeadEquipment>(true);
		if (headEquipment == null)
			return false;

		UnitIndividualTraits traits = inventory.GetComponentInChildren<UnitIndividualTraits>(true);
		UnitCharacterAppearance appearance = inventory.GetComponentInChildren<UnitCharacterAppearance>(true);

		if (!inventory.TryMoveBagItemToHead(_bagIndex, headEquipment, traits, appearance))
			return false;

		DestroyDetachedDragSlotIfNeeded(_slotView, m_CharacterInventoryPanel);
		inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
		return true;
	}

	/// <summary>Экипировать рюкзак из сумки в слот спины (drag на слот экипировки).</summary>
	public bool TryEquipCharacterBagBackpackToBack(int _bagIndex, InventorySlotView _slotView)
	{
		CharacterInventory inventory = GetActiveInventory();
		if (inventory == null || m_CharacterInventoryPanel == null || _bagIndex < 0 || _bagIndex >= inventory.BagCount)
			return false;

		UnitBackEquipment backEquipment = inventory.GetComponentInChildren<UnitBackEquipment>(true);
		if (backEquipment == null)
			return false;

		if (!inventory.TryMoveBagItemToBack(_bagIndex, backEquipment))
			return false;

		DestroyDetachedDragSlotIfNeeded(_slotView, m_CharacterInventoryPanel);
		inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
		return true;
	}

	/// <summary>Экипировать оружие с панели земли в основную руку (drag или двойной клик).</summary>
	public bool TryEquipGroundWeaponToMainHand(InventorySlotView _slotView, int _groundSlotIndex = -1)
	{
		if (m_GroundPanel == null)
			return false;

		InventorySlotView slot = _slotView;
		if ((slot == null || !slot.HasItem) && _groundSlotIndex >= 0 && _groundSlotIndex < m_GroundPanel.Slots.Count)
			slot = m_GroundPanel.Slots[_groundSlotIndex];

		if (slot == null || !slot.HasItem || !WeaponEquipUtility.CanEquipToMainHand(slot.Data))
			return false;

		CharacterInventory inventory = GetActiveInventory();
		if (inventory == null || m_CharacterInventoryPanel == null)
			return false;

		if (IsExchangeActive)
			return TryEquipPartnerItemToPlayerMainHand(slot, _slotView, _groundSlotIndex);

		UnitEquipment equipment = inventory.GetComponentInChildren<UnitEquipment>(true);
		if (equipment == null)
			return false;

		if (!slot.TryTakeItem(out InventorySlotRuntimeData taken))
			return false;

		InventorySlotRuntimeData forEquip = taken;
		forEquip.WorldSource = null;

		if (!inventory.TryEquipExternalItemToMainHand(forEquip, equipment))
		{
			slot.SetItem(taken);
			if (taken.WorldSource != null)
				taken.WorldSource.ApplyInventorySlotData(taken);
			return false;
		}

		if (taken.WorldSource != null)
			taken.WorldSource.OnTransferredToCharacterInventory();

		m_GroundPanel.NotifyGroundSlotItemTakenAway(slot);
		DestroyDetachedDragSlotIfNeeded(_slotView, m_GroundPanel);
		inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
		return true;
	}

	/// <summary>Экипировать шлем с панели земли в слот головы.</summary>
	public bool TryEquipGroundHelmetToHead(InventorySlotView _slotView, int _groundSlotIndex = -1)
	{
		if (m_GroundPanel == null)
			return false;

		InventorySlotView slot = _slotView;
		if ((slot == null || !slot.HasItem) && _groundSlotIndex >= 0 && _groundSlotIndex < m_GroundPanel.Slots.Count)
			slot = m_GroundPanel.Slots[_groundSlotIndex];

		if (slot == null || !slot.HasItem || !HelmetEquipUtility.CanEquipToHead(slot.Data))
			return false;

		CharacterInventory inventory = GetActiveInventory();
		if (inventory == null || m_CharacterInventoryPanel == null)
			return false;

		if (IsExchangeActive)
			return TryEquipPartnerItemToPlayerHead(slot, _slotView, _groundSlotIndex);

		UnitHeadEquipment headEquipment = inventory.GetComponentInChildren<UnitHeadEquipment>(true);
		if (headEquipment == null)
			return false;

		UnitIndividualTraits traits = inventory.GetComponentInChildren<UnitIndividualTraits>(true);
		UnitCharacterAppearance appearance = inventory.GetComponentInChildren<UnitCharacterAppearance>(true);

		if (!slot.TryTakeItem(out InventorySlotRuntimeData taken))
			return false;

		InventorySlotRuntimeData forEquip = taken;
		forEquip.WorldSource = null;

		if (!inventory.TryEquipExternalItemToHead(forEquip, headEquipment, traits, appearance))
		{
			slot.SetItem(taken);
			if (taken.WorldSource != null)
				taken.WorldSource.ApplyInventorySlotData(taken);
			return false;
		}

		if (taken.WorldSource != null)
			taken.WorldSource.OnTransferredToCharacterInventory();

		m_GroundPanel.NotifyGroundSlotItemTakenAway(slot);
		DestroyDetachedDragSlotIfNeeded(_slotView, m_GroundPanel);
		inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
		return true;
	}

	/// <summary>Экипировать рюкзак с панели земли в слот спины.</summary>
	public bool TryEquipGroundBackpackToBack(InventorySlotView _slotView, int _groundSlotIndex = -1)
	{
		if (m_GroundPanel == null)
			return false;

		InventorySlotView slot = _slotView;
		if ((slot == null || !slot.HasItem) && _groundSlotIndex >= 0 && _groundSlotIndex < m_GroundPanel.Slots.Count)
			slot = m_GroundPanel.Slots[_groundSlotIndex];

		if (slot == null || !slot.HasItem || !BackpackEquipUtility.CanEquipToBack(slot.Data))
			return false;

		CharacterInventory inventory = GetActiveInventory();
		if (inventory == null || m_CharacterInventoryPanel == null)
			return false;

		if (IsExchangeActive)
			return TryEquipPartnerItemToPlayerBack(slot, _slotView, _groundSlotIndex);

		UnitBackEquipment backEquipment = inventory.GetComponentInChildren<UnitBackEquipment>(true);
		if (backEquipment == null)
			return false;

		if (!slot.TryTakeItem(out InventorySlotRuntimeData taken))
			return false;

		InventorySlotRuntimeData forEquip = taken;
		forEquip.WorldSource = null;

		if (!inventory.TryEquipExternalItemToBack(forEquip, backEquipment))
		{
			slot.SetItem(taken);
			if (taken.WorldSource != null)
				taken.WorldSource.ApplyInventorySlotData(taken);
			return false;
		}

		if (taken.WorldSource != null)
			taken.WorldSource.OnTransferredToCharacterInventory();

		m_GroundPanel.NotifyGroundSlotItemTakenAway(slot);
		DestroyDetachedDragSlotIfNeeded(_slotView, m_GroundPanel);
		inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
		return true;
	}

	/// <summary>Двойной клик по оружию на панели земли — экипировка в основную руку.</summary>
	public bool TryEquipFromGroundDoubleClick(InventorySlotView _slot)
	{
		if (_slot == null || !_slot.HasItem || m_GroundPanel == null)
			return false;

		if (_slot.GetComponentInParent<InventoryPanelView>() != m_GroundPanel)
			return false;

		if (!TryEquipGroundWeaponToMainHand(_slot) && !TryEquipGroundHelmetToHead(_slot) &&
		    !TryEquipGroundBackpackToBack(_slot))
			return false;

		RuntimeInventoryModificationCoordinator.Instance?.ClearModificationUiSelection();
		return true;
	}

	/// <summary>С панели партнёра на панель персонажа: экипировка или сумка.</summary>
	public bool TryRouteGroundDragOnPartnerPanel(
		InventoryGroundToCharacterDrag _drag,
		Vector2 _screenPosition,
		Camera _eventCamera,
		bool _requireActiveDrag = true)
	{
		if (!IsExchangeActive || _drag == null || (_requireActiveDrag && !_drag.WasDraggingThisFrame))
			return false;

		RuntimeInventoryModificationCoordinator coordinator = RuntimeInventoryModificationCoordinator.Instance;
		InventorySlotView slot = _drag.SlotView;

		if (slot != null && WeaponEquipUtility.CanEquipToMainHand(slot.Data) && coordinator != null &&
		    coordinator.IsScreenPointOverPartnerMainHandSlot(_screenPosition, _eventCamera) &&
		    coordinator.TryEquipWeaponDragToPartnerMainHand())
			return true;

		if (slot != null && HelmetEquipUtility.CanEquipToHead(slot.Data) && coordinator != null &&
		    coordinator.IsScreenPointOverPartnerHeadSlot(_screenPosition, _eventCamera) &&
		    coordinator.TryEquipHelmetDragToPartnerHead())
			return true;

		if (slot != null && BackpackEquipUtility.CanEquipToBack(slot.Data) && coordinator != null &&
		    coordinator.IsScreenPointOverPartnerBackSlot(_screenPosition, _eventCamera) &&
		    coordinator.TryEquipBackpackDragToPartnerBack())
			return true;

		return TryAcceptPartnerEquipmentDragToPartnerBag(_drag, _requireActiveDrag);
	}

	/// <summary>С панели персонажа на панель партнёра: экипировка или сумка.</summary>
	public bool TryRouteCharacterDragOnPartnerPanel(
		InventoryCharacterToGroundDrag _drag,
		Vector2 _screenPosition,
		Camera _eventCamera,
		bool _requireActiveDrag = true)
	{
		if (!IsExchangeActive || _drag == null || (_requireActiveDrag && !_drag.WasDraggingThisFrame))
			return false;

		RuntimeInventoryModificationCoordinator coordinator = RuntimeInventoryModificationCoordinator.Instance;
		if (coordinator == null)
			return false;

		if (_drag.CapturedFromMainHandEquipmentSlot)
		{
			if (coordinator.IsScreenPointOverPartnerMainHandSlot(_screenPosition, _eventCamera))
				return coordinator.TryEquipWeaponDragToPartnerMainHand();

			if (!coordinator.IsScreenPointOverGroundPanel(_screenPosition, _eventCamera))
				return false;

			return TryAcceptPlayerMainHandDragToPartnerBag(_drag);
		}

		if (_drag.CapturedFromHeadEquipmentSlot)
		{
			if (coordinator.IsScreenPointOverPartnerHeadSlot(_screenPosition, _eventCamera))
				return coordinator.TryEquipHelmetDragToPartnerHead();

			if (!coordinator.IsScreenPointOverGroundPanel(_screenPosition, _eventCamera))
				return false;

			return TryAcceptPlayerHeadDragToPartnerBag(_drag);
		}

		if (_drag.CapturedFromBackEquipmentSlot)
		{
			if (coordinator.IsScreenPointOverPartnerBackSlot(_screenPosition, _eventCamera))
				return coordinator.TryEquipBackpackDragToPartnerBack();

			if (!coordinator.IsScreenPointOverGroundPanel(_screenPosition, _eventCamera))
				return false;

			return TryAcceptPlayerBackDragToPartnerBag(_drag);
		}

		if (coordinator.IsScreenPointOverPartnerMainHandSlot(_screenPosition, _eventCamera))
			return coordinator.TryEquipWeaponDragToPartnerMainHand();

		if (coordinator.IsScreenPointOverPartnerHeadSlot(_screenPosition, _eventCamera))
			return coordinator.TryEquipHelmetDragToPartnerHead();

		if (coordinator.IsScreenPointOverPartnerBackSlot(_screenPosition, _eventCamera))
			return coordinator.TryEquipBackpackDragToPartnerBack();

		return TryAcceptDraggedCharacterSlot(_drag);
	}

	public bool TryEquipPlayerBagWeaponToPartnerMainHand(int _bagIndex, InventorySlotView _slotView)
	{
		CharacterInventory player = GetActiveInventory();
		CharacterInventory partner = GetPartnerInventory();
		if (player == null || partner == null || m_GroundPanel == null || _bagIndex < 0 || _bagIndex >= player.BagCount)
			return false;

		UnitEquipment equipment = partner.GetComponentInChildren<UnitEquipment>(true);
		if (equipment == null)
			return false;

		if (!player.TryRemoveBagAt(_bagIndex, out InventorySlotRuntimeData picked))
			return false;

		picked.WorldSource = null;
		if (!partner.TryEquipExternalItemToMainHand(picked, equipment))
		{
			player.TryAdd(picked);
			return false;
		}

		DestroyDetachedDragSlotIfNeeded(_slotView, m_CharacterInventoryPanel);
		RepaintExchangePanels();
		return true;
	}

	public bool TryEquipPlayerBagHelmetToPartnerHead(int _bagIndex, InventorySlotView _slotView)
	{
		CharacterInventory player = GetActiveInventory();
		CharacterInventory partner = GetPartnerInventory();
		if (player == null || partner == null || m_GroundPanel == null || _bagIndex < 0 || _bagIndex >= player.BagCount)
			return false;

		UnitHeadEquipment headEquipment = partner.GetComponentInChildren<UnitHeadEquipment>(true);
		if (headEquipment == null)
			return false;

		UnitIndividualTraits traits = partner.GetComponentInChildren<UnitIndividualTraits>(true);
		UnitCharacterAppearance appearance = partner.GetComponentInChildren<UnitCharacterAppearance>(true);

		if (!player.TryRemoveBagAt(_bagIndex, out InventorySlotRuntimeData picked))
			return false;

		picked.WorldSource = null;
		if (!partner.TryEquipExternalItemToHead(picked, headEquipment, traits, appearance))
		{
			player.TryAdd(picked);
			return false;
		}

		DestroyDetachedDragSlotIfNeeded(_slotView, m_CharacterInventoryPanel);
		RepaintExchangePanels();
		return true;
	}

	public bool TryEquipPlayerBagBackpackToPartnerBack(int _bagIndex, InventorySlotView _slotView)
	{
		CharacterInventory player = GetActiveInventory();
		CharacterInventory partner = GetPartnerInventory();
		if (player == null || partner == null || m_GroundPanel == null || _bagIndex < 0 || _bagIndex >= player.BagCount)
			return false;

		UnitBackEquipment backEquipment = partner.GetComponentInChildren<UnitBackEquipment>(true);
		if (backEquipment == null)
			return false;

		if (!player.TryRemoveBagAt(_bagIndex, out InventorySlotRuntimeData picked))
			return false;

		picked.WorldSource = null;
		if (!partner.TryEquipExternalItemToBack(picked, backEquipment))
		{
			player.TryAdd(picked);
			return false;
		}

		DestroyDetachedDragSlotIfNeeded(_slotView, m_CharacterInventoryPanel);
		RepaintExchangePanels();
		return true;
	}

	public bool TryEquipPlayerMainHandToPartnerMainHand(InventorySlotView _slotView)
	{
		CharacterInventory player = GetActiveInventory();
		CharacterInventory partner = GetPartnerInventory();
		if (player == null || partner == null || !player.HasMainHandEquipment)
			return false;

		UnitEquipment equipment = partner.GetComponentInChildren<UnitEquipment>(true);
		if (equipment == null)
			return false;

		if (!player.TryRemoveMainHandEquipment(out InventorySlotRuntimeData picked))
			return false;

		picked.WorldSource = null;
		if (!partner.TryEquipExternalItemToMainHand(picked, equipment))
		{
			player.TryEquipExternalItemToMainHand(picked, player.GetComponentInChildren<UnitEquipment>(true));
			RepaintExchangePanels();
			return false;
		}

		DestroyDetachedDragSlotIfNeeded(_slotView, m_CharacterInventoryPanel);
		RepaintExchangePanels();
		return true;
	}

	public bool TryEquipPlayerHeadToPartnerHead(InventorySlotView _slotView)
	{
		CharacterInventory player = GetActiveInventory();
		CharacterInventory partner = GetPartnerInventory();
		if (player == null || partner == null || !player.HasHeadEquipment)
			return false;

		UnitHeadEquipment headEquipment = partner.GetComponentInChildren<UnitHeadEquipment>(true);
		if (headEquipment == null)
			return false;

		UnitIndividualTraits traits = partner.GetComponentInChildren<UnitIndividualTraits>(true);
		UnitCharacterAppearance appearance = partner.GetComponentInChildren<UnitCharacterAppearance>(true);

		if (!player.TryRemoveHeadEquipment(out InventorySlotRuntimeData picked))
			return false;

		picked.WorldSource = null;
		if (!partner.TryEquipExternalItemToHead(picked, headEquipment, traits, appearance))
		{
			player.TryEquipExternalItemToHead(
				picked,
				player.GetComponentInChildren<UnitHeadEquipment>(true),
				player.GetComponentInChildren<UnitIndividualTraits>(true),
				player.GetComponentInChildren<UnitCharacterAppearance>(true));
			RepaintExchangePanels();
			return false;
		}

		DestroyDetachedDragSlotIfNeeded(_slotView, m_CharacterInventoryPanel);
		RepaintExchangePanels();
		return true;
	}

	public bool TryEquipPlayerBackToPartnerBack(InventorySlotView _slotView)
	{
		CharacterInventory player = GetActiveInventory();
		CharacterInventory partner = GetPartnerInventory();
		if (player == null || partner == null || !player.HasBackEquipment)
			return false;

		UnitBackEquipment backEquipment = partner.GetComponentInChildren<UnitBackEquipment>(true);
		if (backEquipment == null)
			return false;

		if (!player.TryRemoveBackEquipment(out InventorySlotRuntimeData picked))
			return false;

		picked.WorldSource = null;
		if (!partner.TryEquipExternalItemToBack(picked, backEquipment))
		{
			player.TryEquipExternalItemToBack(picked, player.GetComponentInChildren<UnitBackEquipment>(true));
			RepaintExchangePanels();
			return false;
		}

		DestroyDetachedDragSlotIfNeeded(_slotView, m_CharacterInventoryPanel);
		RepaintExchangePanels();
		return true;
	}

	public bool TryEquipPartnerBagWeaponToPartnerMainHand(int _groundSlotIndex, InventorySlotView _slotView)
	{
		CharacterInventory partner = GetPartnerInventory();
		if (partner == null || m_GroundPanel == null)
			return false;

		if (!TryGetPartnerBagIndexFromGroundSlotIndex(_groundSlotIndex, out int bagIndex))
			return false;

		UnitEquipment equipment = partner.GetComponentInChildren<UnitEquipment>(true);
		if (equipment == null)
			return false;

		if (!partner.TryMoveBagItemToMainHand(bagIndex, equipment))
			return false;

		DestroyDetachedDragSlotIfNeeded(_slotView, m_GroundPanel);
		RepaintExchangePanels();
		return true;
	}

	public bool TryEquipPartnerBagHelmetToPartnerHead(int _groundSlotIndex, InventorySlotView _slotView)
	{
		CharacterInventory partner = GetPartnerInventory();
		if (partner == null || m_GroundPanel == null)
			return false;

		if (!TryGetPartnerBagIndexFromGroundSlotIndex(_groundSlotIndex, out int bagIndex))
			return false;

		UnitHeadEquipment headEquipment = partner.GetComponentInChildren<UnitHeadEquipment>(true);
		if (headEquipment == null)
			return false;

		UnitIndividualTraits traits = partner.GetComponentInChildren<UnitIndividualTraits>(true);
		UnitCharacterAppearance appearance = partner.GetComponentInChildren<UnitCharacterAppearance>(true);

		if (!partner.TryMoveBagItemToHead(bagIndex, headEquipment, traits, appearance))
			return false;

		DestroyDetachedDragSlotIfNeeded(_slotView, m_GroundPanel);
		RepaintExchangePanels();
		return true;
	}

	public bool TryEquipPartnerBagBackpackToPartnerBack(int _groundSlotIndex, InventorySlotView _slotView)
	{
		CharacterInventory partner = GetPartnerInventory();
		if (partner == null || m_GroundPanel == null)
			return false;

		if (!TryGetPartnerBagIndexFromGroundSlotIndex(_groundSlotIndex, out int bagIndex))
			return false;

		UnitBackEquipment backEquipment = partner.GetComponentInChildren<UnitBackEquipment>(true);
		if (backEquipment == null)
			return false;

		if (!partner.TryMoveBagItemToBack(bagIndex, backEquipment))
			return false;

		DestroyDetachedDragSlotIfNeeded(_slotView, m_GroundPanel);
		RepaintExchangePanels();
		return true;
	}

	public void CommandSelectedManualMagazineLoading()
	{
		CommandSelectedManualMagazineLoadingInternal();
	}

	public void CommandSelectedWeaponReload()
	{
		CommandSelectedWeaponReloadInternal();
	}

	public void CommandSelectedCycleWeaponFireMode()
	{
		CommandSelectedCycleWeaponFireModeInternal();
	}

	public void CommandSelectedCycleWeaponAimMode()
	{
		CommandSelectedCycleWeaponAimModeInternal();
	}

	public void CommandSelectedCrouchToggle()
	{
		if (m_SelectedUnits.Count == 0)
			return;
		CommandSelectedStance(GetNextCTargetStance());
	}

	public void CommandSelectedRocketLauncher()
	{
		if (m_SelectedUnits == null || m_SelectedUnits.Count == 0)
			return;

		if (m_IsRocketAimMode)
		{
			CancelRocketAim();
			return;
		}

		UnitRocketLauncherOrderController primary = null;
		for (int i = 0; i < m_SelectedUnits.Count; i++)
		{
			UnitRocketLauncherOrderController candidate = ResolveRocketController(m_SelectedUnits[i]);
			if (candidate != null && candidate.HasAnyRocketLauncher())
			{
				primary = candidate;
				break;
			}
		}

		if (primary == null)
		{
			ShowTransientMessage("Нет гранатомёта у выделенного юнита");
			return;
		}

		// Пустой РПГ-7: сразу перезарядка, без режима прицеливания и без клика.
		if (primary.NeedsReloadBeforeFirstShot(out bool hasRocketForReload))
		{
			if (!hasRocketForReload)
			{
				ShowTransientMessage("РПГ-7 пуст: нет ракеты в сумке");
				return;
			}

			if (m_IsPreviewingMove)
				CancelMovePreview();
			if (m_IsRotateToPointMode)
				ExitRotateToPointMode();

			if (!primary.TryStartReloadOrder(out RocketLauncherOrderDeny reloadDeny))
			{
				ShowTransientMessage(reloadDeny == RocketLauncherOrderDeny.Busy
					? "Юнит занят"
					: "Не удалось начать перезарядку гранатомёта");
			}

			return;
		}

		TryEnterRocketAimMode();
	}

	public bool TryGetPrimarySelectedRocketLauncherController(out UnitRocketLauncherOrderController _controller)
	{
		_controller = null;
		if (m_SelectedUnits == null || m_SelectedUnits.Count == 0)
			return false;

		RtsUnitMember unit = m_SelectedUnits[0];
		if (unit == null)
			return false;

		_controller = unit.GetComponent<UnitRocketLauncherOrderController>();
		if (_controller == null)
			_controller = unit.GetComponentInChildren<UnitRocketLauncherOrderController>();

		return _controller != null;
	}

	public void EnterGrenadeThrowMode()
	{
		if (m_SelectedUnits.Count == 0)
			return;
		TryEnterGrenadeThrowMode();
	}

	public void CycleGrenadeThrowTypePublic()
	{
		if (m_IsGrenadeThrowMode)
			CycleGrenadeThrowType();
		else
			TryEnterGrenadeThrowMode();
	}

	#endregion

	#region Private Methods - Route Interaction Menu
	private void BeginPendingRouteMenu(int _unitIndex, int _segmentIndex, Vector3 _worldPoint, Vector2 _screenPos)
	{
		m_IsRouteMenuPending = true;
		m_RouteMenuDownScreen = _screenPos;
		m_RouteMenuUnitIndex = _unitIndex;
		m_RouteMenuSegmentIndex = _segmentIndex;
		m_RouteMenuWorldPoint = _worldPoint;
	}

	private void ClearPendingRouteMenu()
	{
		m_IsRouteMenuPending = false;
		m_RouteMenuUnitIndex = -1;
		m_RouteMenuSegmentIndex = -1;
	}

	private void UpdatePendingRouteMenuGesture()
	{
		if (Mouse.current == null)
		{
			ClearPendingRouteMenu();
			return;
		}

		Vector2 current = Mouse.current.position.ReadValue();
		float dragPixels = (current - m_RouteMenuDownScreen).magnitude;

		if (Mouse.current.rightButton.isPressed && dragPixels >= m_RouteMenuDragThresholdPixels)
		{
			int unitIndex = m_RouteMenuUnitIndex;
			int segmentIndex = m_RouteMenuSegmentIndex;
			Vector3 worldPoint = m_RouteMenuWorldPoint;
			ClearPendingRouteMenu();
			BeginWaypointFacingEdit(
				unitIndex,
				segmentIndex,
				worldPoint,
				ResolveWaypointFacingModeFromModifiers(),
				_menuDriven: false);
			return;
		}

		if (!Mouse.current.rightButton.wasReleasedThisFrame)
			return;

		int pendingUnit = m_RouteMenuUnitIndex;
		int pendingSegment = m_RouteMenuSegmentIndex;
		Vector3 pendingWorld = m_RouteMenuWorldPoint;
		Vector2 pendingScreen = m_RouteMenuDownScreen;
		ClearPendingRouteMenu();

		if (dragPixels < m_RouteMenuDragThresholdPixels)
			ShowRouteInteractionMenu(pendingUnit, pendingSegment, pendingWorld, pendingScreen);
		else
		{
			BeginWaypointFacingEdit(
				pendingUnit,
				pendingSegment,
				pendingWorld,
				ResolveWaypointFacingModeFromModifiers(),
				_menuDriven: false);
		}
	}

	private void ShowRouteInteractionMenu(int _unitIndex, int _segmentIndex, Vector3 _worldPoint, Vector2 _screenPos)
	{
		if (_unitIndex < 0 || _unitIndex >= m_SelectedUnits.Count)
			return;

		RtsUnitMember unit = m_SelectedUnits[_unitIndex];
		if (unit == null)
			return;

		var items = BuildRouteMenuItems(unit);
		RouteInteractionMenuController.Instance.ShowForRoute(unit, _segmentIndex, _worldPoint, _screenPos, items);
	}

	private List<RouteInteractionMenuController.RouteMenuItemDefinition> BuildRouteMenuItems(RtsUnitMember _unit)
	{
		var items = new List<RouteInteractionMenuController.RouteMenuItemDefinition>(8)
		{
			new RouteInteractionMenuController.RouteMenuItemDefinition
			{
				Label = "Перезарядка",
				Action = RouteInteractionMenuAction.Reload
			},
		};

		RouteInteractionMenuController.RouteMenuItemDefinition grenadeItem = BuildGrenadeMenuItem(_unit);
		if (grenadeItem != null)
			items.Add(grenadeItem);

		RouteInteractionMenuController.RouteMenuItemDefinition rocketItem = BuildRocketLauncherMenuItem(_unit);
		if (rocketItem != null)
			items.Add(rocketItem);

		items.Add(BuildLocomotionMenuItem());
		items.Add(BuildFacingMenuItem());
		items.Add(new RouteInteractionMenuController.RouteMenuItemDefinition
		{
			Label = "Пополнить магазины",
			Action = RouteInteractionMenuAction.MagazineRefill
		});
		items.Add(new RouteInteractionMenuController.RouteMenuItemDefinition
		{
			Label = "Остановка",
			Action = RouteInteractionMenuAction.WaitPoint
		});
		return items;
	}

	private RouteInteractionMenuController.RouteMenuItemDefinition BuildGrenadeMenuItem(RtsUnitMember _unit)
	{
		UnitGrenadeThrowController throwController = _unit.GetComponent<UnitGrenadeThrowController>();
		if (throwController == null)
			return null;

		List<ItemDefinition> grenades = throwController.GetAvailableGrenadesFiltered(
			_unit.GetGrenadeOrderCountByType(GrenadeType.Fragmentation),
			_unit.GetGrenadeOrderCountByType(GrenadeType.Flash),
			_unit.GetGrenadeOrderCountByType(GrenadeType.Smoke));

		var children = new List<RouteInteractionMenuController.RouteMenuItemDefinition>();
		var addedTypes = new HashSet<GrenadeType>();
		for (int i = 0; i < grenades.Count; i++)
		{
			ItemDefinition def = grenades[i];
			if (def == null || addedTypes.Contains(def.GrenadeType))
				continue;

			addedTypes.Add(def.GrenadeType);
			string label = def.GetLocalizedDisplayName();
			if (string.IsNullOrWhiteSpace(label))
				label = def.GrenadeType.ToString();

			children.Add(new RouteInteractionMenuController.RouteMenuItemDefinition
			{
				Label = label,
				Action = RouteInteractionMenuAction.Grenade,
				Payload = def.GrenadeType
			});
		}

		if (children.Count == 0)
			return null;

		return new RouteInteractionMenuController.RouteMenuItemDefinition
		{
			Label = "Граната",
			Action = RouteInteractionMenuAction.Grenade,
			HasSubmenu = true,
			Children = children
		};
	}

	private RouteInteractionMenuController.RouteMenuItemDefinition BuildRocketLauncherMenuItem(RtsUnitMember _unit)
	{
		CharacterInventory inventory = _unit.GetComponent<CharacterInventory>();
		UnitRocketLauncherOrderController rocketController = _unit.GetComponent<UnitRocketLauncherOrderController>();
		if (inventory == null || rocketController == null || !rocketController.HasAnyRocketLauncher())
			return null;

		var launchers = new List<(int BagIndex, InventorySlotRuntimeData Slot)>();
		for (int i = 0; i < inventory.BagCount; i++)
		{
			InventorySlotRuntimeData slot = inventory.BagItems[i];
			if (slot.IsEmpty || slot.Definition == null || !slot.Definition.IsRocketLauncher)
				continue;
			launchers.Add((i, slot));
		}

		if (launchers.Count == 0)
			return null;

		if (launchers.Count == 1)
		{
			return new RouteInteractionMenuController.RouteMenuItemDefinition
			{
				Label = ResolveRocketLauncherRouteMenuLabel(rocketController, launchers[0].Slot, null),
				Action = RouteInteractionMenuAction.RocketLauncher,
				Payload = launchers[0].BagIndex
			};
		}

		var item = new RouteInteractionMenuController.RouteMenuItemDefinition
		{
			Label = "Гранатомёт",
			Action = RouteInteractionMenuAction.RocketLauncher,
			HasSubmenu = true,
			Children = new List<RouteInteractionMenuController.RouteMenuItemDefinition>(launchers.Count)
		};

		for (int i = 0; i < launchers.Count; i++)
		{
			InventorySlotRuntimeData slot = launchers[i].Slot;
			string name = slot.Definition != null ? slot.Definition.GetLocalizedDisplayName() : "Гранатомёт";
			string suffix = $" #{launchers[i].BagIndex + 1}";
			item.Children.Add(new RouteInteractionMenuController.RouteMenuItemDefinition
			{
				Label = ResolveRocketLauncherRouteMenuLabel(rocketController, slot, name + suffix),
				Action = RouteInteractionMenuAction.RocketLauncher,
				Payload = launchers[i].BagIndex
			});
		}

		return item;
	}

	/// <summary>
	/// Same wording as the action panel: reload vs fire.
	/// </summary>
	private static string ResolveRocketLauncherRouteMenuLabel(
		UnitRocketLauncherOrderController _controller,
		InventorySlotRuntimeData _slot,
		string _namedLauncherLabel)
	{
		bool needsReload = false;
		if (_controller != null && _namedLauncherLabel == null)
		{
			needsReload = _controller.ShouldShowReloadButtonLabel();
		}
		else if (_slot.InstanceState != null && _slot.Definition != null)
		{
			_slot.InstanceState.EnsureRocketLauncherState(_slot.Definition);
			bool loaded = _slot.InstanceState.RocketLauncherState != null &&
			              _slot.InstanceState.RocketLauncherState.IsLoaded;
			needsReload = !loaded && _slot.Definition.RocketLauncherType == RocketLauncherType.Rpg7;
		}

		if (_namedLauncherLabel == null)
			return needsReload ? "Зарядить гранатомёт" : "Гранатомёт";

		return needsReload ? $"Зарядить {_namedLauncherLabel}" : _namedLauncherLabel;
	}

	private static RouteInteractionMenuController.RouteMenuItemDefinition BuildLocomotionMenuItem()
	{
		return new RouteInteractionMenuController.RouteMenuItemDefinition
		{
			Label = "Режим движения",
			Action = RouteInteractionMenuAction.Locomotion,
			HasSubmenu = true,
			Children = new List<RouteInteractionMenuController.RouteMenuItemDefinition>
			{
				new RouteInteractionMenuController.RouteMenuItemDefinition
				{
					Label = "Бег",
					Action = RouteInteractionMenuAction.Locomotion,
					Payload = new LocomotionRouteOrder
					{
						MoveTier = UnitClickToMove.MoveTier.Run,
						Stance = LocomotionStance.Standing
					}
				},
				new RouteInteractionMenuController.RouteMenuItemDefinition
				{
					Label = "Спринт",
					Action = RouteInteractionMenuAction.Locomotion,
					Payload = new LocomotionRouteOrder
					{
						MoveTier = UnitClickToMove.MoveTier.Sprint,
						Stance = LocomotionStance.Standing
					}
				},
				new RouteInteractionMenuController.RouteMenuItemDefinition
				{
					Label = "Шаг",
					Action = RouteInteractionMenuAction.Locomotion,
					Payload = new LocomotionRouteOrder
					{
						MoveTier = UnitClickToMove.MoveTier.Walk,
						Stance = LocomotionStance.Standing
					}
				},
				new RouteInteractionMenuController.RouteMenuItemDefinition
				{
					Label = "Присед",
					Action = RouteInteractionMenuAction.Locomotion,
					Payload = new LocomotionRouteOrder
					{
						MoveTier = UnitClickToMove.MoveTier.Walk,
						Stance = LocomotionStance.Crouch
					}
				}
			}
		};
	}

	private static RouteInteractionMenuController.RouteMenuItemDefinition BuildFacingMenuItem()
	{
		return new RouteInteractionMenuController.RouteMenuItemDefinition
		{
			Label = "Поворот",
			Action = RouteInteractionMenuAction.Facing,
			HasSubmenu = true,
			Children = new List<RouteInteractionMenuController.RouteMenuItemDefinition>
			{
				new RouteInteractionMenuController.RouteMenuItemDefinition
				{
					Label = "Поворот",
					Action = RouteInteractionMenuAction.Facing,
					Payload = RtsUnitMember.FacingArrowMode.TurnOverDistance
				},
				new RouteInteractionMenuController.RouteMenuItemDefinition
				{
					Label = "Пост.поворот",
					Action = RouteInteractionMenuAction.Facing,
					Payload = RtsUnitMember.FacingArrowMode.HoldToEnd
				},
				new RouteInteractionMenuController.RouteMenuItemDefinition
				{
					Label = "В точку",
					Action = RouteInteractionMenuAction.Facing,
					Payload = RtsUnitMember.FacingArrowMode.LookAtPoint
				}
			}
		};
	}

	private void HandleRouteInteractionMenuAction(
		RouteInteractionMenuAction _action,
		RtsUnitMember _unit,
		int _segmentIndex,
		Vector3 _worldPoint,
		object _payload)
	{
		if (_unit == null)
			return;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		RouteMovementDebug.LogManager(
			$"MENU_ACTION action={_action} unit={_unit.name} seg={_segmentIndex} " +
			$"point=({_worldPoint.x:F1},{_worldPoint.z:F1}) payload={_payload}");
#endif

		int unitIndex = m_SelectedUnits.IndexOf(_unit);
		if (unitIndex < 0)
			unitIndex = 0;

		_unit.TryComputeRouteSegmentT(_segmentIndex, _worldPoint, out float segmentT);

		switch (_action)
		{
			case RouteInteractionMenuAction.Reload:
				_unit.AddReloadOrder(new ReloadRouteOrder
				{
					RouteSegmentIndex = _segmentIndex,
					RouteSegmentT = segmentT,
					WaypointPosition = _worldPoint
				});
				break;

			case RouteInteractionMenuAction.Grenade:
				if (_payload is GrenadeType grenadeType)
					BeginRouteGrenadePlanningFromMenu(_unit, unitIndex, _segmentIndex, _worldPoint, grenadeType);
				break;

			case RouteInteractionMenuAction.RocketLauncher:
			{
				int rocketBagIndex = _payload is int bagIndexPayload ? bagIndexPayload : -1;
				if (!TryQueueRouteRocketReloadOnly(_unit, rocketBagIndex, _segmentIndex, segmentT, _worldPoint))
					BeginRouteRocketPlanningFromMenu(_unit, unitIndex, _segmentIndex, _worldPoint);
				break;
			}

			case RouteInteractionMenuAction.Locomotion:
				if (_payload is LocomotionRouteOrder locomotionTemplate)
				{
					locomotionTemplate.RouteSegmentIndex = _segmentIndex;
					locomotionTemplate.RouteSegmentT = segmentT;
					locomotionTemplate.WaypointPosition = _worldPoint;
					_unit.AddLocomotionOrder(locomotionTemplate);
				}
				break;

			case RouteInteractionMenuAction.Facing:
				if (_payload is RtsUnitMember.FacingArrowMode facingMode)
				{
					BeginWaypointFacingEdit(unitIndex, _segmentIndex, _worldPoint, facingMode, _menuDriven: true);
				}
				break;

			case RouteInteractionMenuAction.MagazineRefill:
				_unit.AddRefillOrder(new MagazineRefillRouteOrder
				{
					RouteSegmentIndex = _segmentIndex,
					RouteSegmentT = segmentT,
					WaypointPosition = _worldPoint
				});
				break;

			case RouteInteractionMenuAction.WaitPoint:
			{
				int waitGroup = _unit.GetNextAutoWaitGroup();
				_unit.TrySetWaitAtRouteSegment(_segmentIndex, segmentT, waitGroup);
				break;
			}
		}
	}

	private void BeginRouteGrenadePlanningFromMenu(
		RtsUnitMember _unit,
		int _unitIndex,
		int _segmentIndex,
		Vector3 _worldPoint,
		GrenadeType _type)
	{		UnitGrenadeThrowController controller = _unit.GetComponent<UnitGrenadeThrowController>();
		if (controller == null || !controller.CanStartThrow())
			return;

		if (!controller.SetSelectedType(_type))
			return;

		if (m_IsPreviewingMove)
			CancelMovePreview();
		if (m_IsRotateToPointMode)
			ExitRotateToPointMode();

		m_ActiveThrowController = controller;
		m_SelectedGrenadeType = _type;
		m_IsGrenadeThrowMode = true;
		m_IsRouteGrenadePlanning = true;
		m_RouteGrenadePlanningOrigin = _worldPoint;
		m_RouteGrenadePlanningUnitIndex = _unitIndex;
		m_RouteGrenadePlanningSegmentIndex = _segmentIndex;
		controller.BeginAiming();
		EnsureGrenadeAimMarker();
		if (m_GrenadeAimMarker != null)
			m_GrenadeAimMarker.SetThrowController(controller);
		ShowGrenadeAimMarker();
		PushAimModeEscapeLayer();
	}

	private bool TryQueueRouteRocketReloadOnly(
		RtsUnitMember _unit,
		int _bagIndex,
		int _segmentIndex,
		float _segmentT,
		Vector3 _worldPoint)
	{
		if (_unit == null || _bagIndex < 0)
			return false;

		CharacterInventory inventory = _unit.CharacterInventory;
		UnitRocketLauncherOrderController controller = ResolveRocketController(_unit);
		if (inventory == null || controller == null || _bagIndex >= inventory.BagCount)
			return false;

		InventorySlotRuntimeData slot = inventory.BagItems[_bagIndex];
		if (slot.IsEmpty || slot.Definition == null ||
		    slot.Definition.RocketLauncherType != RocketLauncherType.Rpg7 ||
		    RocketLauncherVisualUtility.ResolveIsLoaded(slot))
			return false;

		if (!controller.CanReloadLauncher(_bagIndex))
		{
			ShowTransientMessage("РПГ-7 пуст: нет ракеты в сумке");
			return true;
		}

		if (m_IsPreviewingMove)
			CancelMovePreview();
		if (m_IsRotateToPointMode)
			ExitRotateToPointMode();

		_unit.AddRocketLauncherOrder(new RocketLauncherRouteOrder
		{
			BagIndex = _bagIndex,
			LauncherInstance = slot.InstanceState,
			RouteSegmentIndex = _segmentIndex,
			RouteSegmentT = _segmentT,
			WaypointPosition = _worldPoint,
			HasTargetPosition = false
		});
		return true;
	}

	private void BeginRouteRocketPlanningFromMenu(
		RtsUnitMember _unit,
		int _unitIndex,
		int _segmentIndex,
		Vector3 _worldPoint)
	{
		UnitRocketLauncherOrderController controller = ResolveRocketController(_unit);
		if (controller == null || !controller.HasAnyRocketLauncher())
			return;

		if (m_IsPreviewingMove)
			CancelMovePreview();
		if (m_IsRotateToPointMode)
			ExitRotateToPointMode();

		m_ActiveRocketController = controller;
		m_IsRouteRocketPlanning = true;
		m_RouteRocketPlanningUnitIndex = _unitIndex;
		m_RouteRocketPlanningSegmentIndex = _segmentIndex;
		BeginRocketAimMode(_worldPoint);
	}
	#endregion

	#region Private Methods
	private void HandleFallenUnitMenuAction(FallenUnitInteractionMenuAction _action, RtsUnitMember _targetUnit)
	{
		if (_targetUnit == null)
			return;

		if (_action == FallenUnitInteractionMenuAction.FirstAid)
		{
			UnitSelfStabilizationController selfStabilization = _targetUnit.GetComponent<UnitSelfStabilizationController>();
			selfStabilization?.RequestSelfStabilization();
			return;
		}

		if (_action == FallenUnitInteractionMenuAction.ReleaseCarry)
		{
			if (!TryGetExactlyOneControllablePlayerUnit(out RtsUnitMember playerUnit))
				return;

			playerUnit.GetComponent<UnitFiremanCarryController>()?.RequestRelease();
			return;
		}

		if (_action == FallenUnitInteractionMenuAction.Stabilize)
		{

			if (!TryGetExactlyOneControllablePlayerUnit(out RtsUnitMember playerUnit))
			{
				Debug.LogWarning($"[RtsUnitSelection] Stabilize rejected: need exactly one controllable player unit.");
				return;
			}

			if (_targetUnit == null)
			{
				Debug.LogWarning("[RtsUnitSelection] Stabilize rejected: menu target is null.");
				return;
			}

			if (ReferenceEquals(_targetUnit, playerUnit))
			{
				Debug.LogWarning($"[RtsUnitSelection] Stabilize rejected: menu target is the same unit as helper.");
				return;
			}

			UnitStabilizeOtherController stabilizeController = playerUnit.GetComponent<UnitStabilizeOtherController>();
			if (stabilizeController == null)
			{
				Debug.LogError($"[RtsUnitSelection] Stabilize failed: '{playerUnit.name}' has no {nameof(UnitStabilizeOtherController)}.", playerUnit);
				return;
			}

			stabilizeController.RequestStabilizeOther(_targetUnit);
			return;
		}

		if (_action == FallenUnitInteractionMenuAction.Lift)
		{

			if (!TryGetExactlyOneControllablePlayerUnit(out RtsUnitMember playerUnit))
			{
				Debug.LogWarning($"[RtsUnitSelection] Lift rejected: need exactly one controllable player unit.");
				return;
			}

			if (_targetUnit == null)
			{
				Debug.LogWarning("[RtsUnitSelection] Lift rejected: menu target is null.");
				return;
			}

			if (ReferenceEquals(_targetUnit, playerUnit))
			{
				Debug.LogWarning($"[RtsUnitSelection] Lift rejected: menu target is the same unit.");
				return;
			}

			UnitFiremanCarryController carryController = playerUnit.GetComponent<UnitFiremanCarryController>();
			if (carryController == null)
			{
				Debug.LogError($"[RtsUnitSelection] Lift failed: '{playerUnit.name}' has no {nameof(UnitFiremanCarryController)}.", playerUnit);
				return;
			}

			carryController.RequestLift(_targetUnit);
			return;
		}

		if (_action != FallenUnitInteractionMenuAction.Exchange)
			return;

		if (!TryGetExactlyOneControllablePlayerUnit(out RtsUnitMember exchangePlayerUnit))
		{
			Debug.LogWarning("[RtsUnitSelection] Exchange rejected: need exactly one controllable player unit.");
			return;
		}

		if (ReferenceEquals(_targetUnit, exchangePlayerUnit))
			return;

		if (m_ExchangeApproachCoroutine != null)
			StopCoroutine(m_ExchangeApproachCoroutine);

		m_PendingExchangePlayerUnit = exchangePlayerUnit;
		m_PendingExchangePartnerUnit = _targetUnit;
		m_ExchangeApproachCoroutine = StartCoroutine(CoApproachAndBeginExchange(exchangePlayerUnit, _targetUnit));
	}

	private void ClearPendingExchangeApproach()
	{
		m_PendingExchangePlayerUnit = null;
		m_PendingExchangePartnerUnit = null;
	}

	private IEnumerator CoApproachAndBeginExchange(RtsUnitMember _playerUnit, RtsUnitMember _partnerUnit)
	{
		const float c_MaxApproachSeconds = 45f;

		if (_playerUnit == null || _partnerUnit == null)
		{
			m_ExchangeApproachCoroutine = null;
			ClearPendingExchangeApproach();
			yield break;
		}

		// Sync fallen partner root before first approach — ragdoll can leave root at impact point.
		TrySyncFallenPartnerRoot(_partnerUnit);

		Vector3 partnerFocus = UnitFallenApproachUtility.ResolveApproachFocusPosition(_partnerUnit.transform);
		float distance = UnitFallenApproachUtility.HorizontalDistance(_playerUnit.transform.position, partnerFocus);
		if (distance > UnitFallenApproachUtility.ArriveDistanceMeters)
		{
			Vector3 approachPoint = UnitFallenApproachUtility.ComputeNavMeshApproachPoint(
				_playerUnit.transform, _partnerUnit.transform, UnitFallenApproachUtility.StandoffMeters);
			_playerUnit.IssueMoveOrder(approachPoint, UnitClickToMove.MoveTier.Run);

			float elapsed = 0f;
			float nextRetargetTime = UnitFallenApproachUtility.RetargetIntervalSeconds;
			float stuckSeconds = 0f;
			float bestDistance = distance;
			Vector3 lastPosition = _playerUnit.transform.position;
			Vector3 lastApproachPoint = approachPoint;

			while (elapsed < c_MaxApproachSeconds)
			{
				if (_playerUnit == null || _partnerUnit == null)
				{
					m_ExchangeApproachCoroutine = null;
					ClearPendingExchangeApproach();
					yield break;
				}

				if (elapsed >= nextRetargetTime)
				{
					TrySyncFallenPartnerRoot(_partnerUnit);
					approachPoint = UnitFallenApproachUtility.ComputeNavMeshApproachPoint(
						_playerUnit.transform, _partnerUnit.transform, UnitFallenApproachUtility.StandoffMeters);
					if (UnitFallenApproachUtility.ShouldRetargetApproach(lastApproachPoint, approachPoint))
					{
						_playerUnit.IssueMoveOrder(approachPoint, UnitClickToMove.MoveTier.Run);
						lastApproachPoint = approachPoint;
					}

					nextRetargetTime += UnitFallenApproachUtility.RetargetIntervalSeconds;
				}

				Vector3 currentPosition = _playerUnit.transform.position;
				partnerFocus = UnitFallenApproachUtility.ResolveApproachFocusPosition(_partnerUnit.transform);
				distance = UnitFallenApproachUtility.HorizontalDistance(currentPosition, partnerFocus);
				float moved = UnitFallenApproachUtility.HorizontalDistance(currentPosition, lastPosition);
				lastPosition = currentPosition;
				stuckSeconds = UnitFallenApproachUtility.UpdateStuckSeconds(
					stuckSeconds, distance, ref bestDistance, moved);

				if (UnitFallenApproachUtility.HasArrivedOrStuckCloseEnough(distance, stuckSeconds) ||
				    UnitFallenApproachUtility.ShouldAbortApproach(distance, stuckSeconds))
					break;

				elapsed += Time.deltaTime;
				yield return null;
			}
		}

		_playerUnit.HardStop();
		TrySyncFallenPartnerRoot(_partnerUnit);

		partnerFocus = UnitFallenApproachUtility.ResolveApproachFocusPosition(_partnerUnit.transform);
		distance = UnitFallenApproachUtility.HorizontalDistance(_playerUnit.transform.position, partnerFocus);
		if (UnitFallenApproachUtility.IsWithinInteractRange(distance))
			InventoryExchangeController.Instance.TryBeginExchange(_partnerUnit, _playerUnit);

		m_ExchangeApproachCoroutine = null;
		ClearPendingExchangeApproach();
	}

	private static void TrySyncFallenPartnerRoot(RtsUnitMember _partnerUnit)
	{
		if (_partnerUnit == null)
			return;
		if (!_partnerUnit.TryGetComponent(out UnitRagdollController ragdoll) || ragdoll == null)
			return;
		if (!ragdoll.IsRagdollActive)
			return;
		ragdoll.SyncRootTransformToRootBone();
	}

	private static float HorizontalDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}

	private static void DestroyDetachedDragSlotIfNeeded(InventorySlotView _slotView, InventoryPanelView _panel)
	{
		if (_slotView == null || !Application.isPlaying)
			return;

		if (_slotView.GetComponentInParent<InventoryPanelView>() == _panel)
			return;

		if (_slotView.IsRuntimeSpawned && _panel != null)
			EditorSelectionGuard.DestroyRuntimeSpawnedSlot(_slotView.gameObject, _panel.transform);
		else
			Destroy(_slotView.gameObject);
	}

	/// <summary>
	/// После дропа на землю: runtime-ячейку уничтожить; персистентный EquipSlot вернуть в Content юнита.
	/// </summary>
	private void ReturnOrDestroyDraggedCharacterSlotAfterGroundTransfer(InventorySlotView _slotView)
	{
		if (_slotView == null || !Application.isPlaying)
			return;

		if (_slotView.IsRuntimeSpawned)
		{
			EditorSelectionGuard.DestroyRuntimeSpawnedSlot(
				_slotView.gameObject,
				m_CharacterInventoryPanel != null ? m_CharacterInventoryPanel.transform : transform);
			return;
		}

		Transform content = m_CharacterInventoryPanel != null
			? m_CharacterInventoryPanel.SlotsContainerTransform
			: null;
		if (content == null)
			return;

		_slotView.Clear();
		_slotView.transform.SetParent(content, false);
	}

	private CharacterInventory GetActiveInventory()
	{
		if (m_InventoryBindings != null)
		{
			CharacterInventory inventory = m_InventoryBindings.GetActiveCharacterInventoryForUi();
			if (inventory != null)
				return inventory;
		}

		return TryGetActiveCharacterInventoryForUi();
	}

	private CharacterInventory GetPartnerInventory()
	{
		return InventoryExchangeController.Instance.PartnerInventory;
	}

	private VehicleInventory GetPartnerVehicleInventory()
	{
		return InventoryExchangeController.Instance.PartnerVehicleInventory;
	}

	private void RepaintExchangePanels()
	{
		InventoryExchangeController.Instance.RepaintBothExchangePanels();
	}

	private static bool TryRemoveFromInventorySlot(
		CharacterInventory _inventory,
		bool _isMainHand,
		bool _isHead,
		bool _isBack,
		int _bagIndex,
		out InventorySlotRuntimeData _removed)
	{
		if (_isMainHand)
			return _inventory.TryRemoveMainHandEquipment(out _removed);

		if (_isHead)
			return _inventory.TryRemoveHeadEquipment(out _removed);

		if (_isBack)
			return _inventory.TryRemoveBackEquipment(out _removed);

		return _inventory.TryRemoveBagAt(_bagIndex, out _removed);
	}

	private static void TryRestoreToInventorySlot(
		CharacterInventory _inventory,
		bool _isMainHand,
		bool _isHead,
		bool _isBack,
		InventorySlotRuntimeData _data)
	{
		_inventory.RestoreAfterFailedDrop(_isMainHand, _isHead, _isBack, _data);
	}

	private bool TryRemovePartnerItemByGroundSlotIndex(
		int _groundSlotIndex,
		InventorySlotView _slotOrNull,
		CharacterInventory _partner,
		out InventorySlotRuntimeData _removed,
		out bool _isMainHand,
		out bool _isHead,
		out bool _isBack)
	{
		_isMainHand = false;
		_isHead = false;
		_isBack = false;
		_removed = default;

		if (_partner == null || m_GroundPanel == null)
			return false;

		if (_groundSlotIndex >= 0)
		{
			int lead = m_GroundPanel.LeadingEquipmentSlotCount;
			if (_groundSlotIndex < lead)
			{
				if (_groundSlotIndex == 0)
				{
					_isMainHand = true;
					return TryRemoveFromInventorySlot(_partner, true, false, false, -1, out _removed);
				}

				if (_groundSlotIndex == 1)
				{
					_isHead = true;
					return TryRemoveFromInventorySlot(_partner, false, true, false, -1, out _removed);
				}

				if (_groundSlotIndex == 2)
				{
					_isBack = true;
					return TryRemoveFromInventorySlot(_partner, false, false, true, -1, out _removed);
				}

				return false;
			}

			int bagIndex = _groundSlotIndex - lead;
			return TryRemoveFromInventorySlot(_partner, false, false, false, bagIndex, out _removed);
		}

		if (_slotOrNull == null ||
		    !TryResolvePartnerInventorySlot(_slotOrNull, _partner, out _isMainHand, out _isHead, out _isBack, out int resolvedBagIndex))
			return false;

		return TryRemoveFromInventorySlot(_partner, _isMainHand, _isHead, _isBack, resolvedBagIndex, out _removed);
	}

	private bool TryGetPartnerBagIndexFromGroundSlotIndex(int _groundSlotIndex, out int _bagIndex)
	{
		_bagIndex = -1;
		if (m_GroundPanel == null || _groundSlotIndex < 0)
			return false;

		int lead = m_GroundPanel.LeadingEquipmentSlotCount;
		if (_groundSlotIndex < lead)
			return false;

		_bagIndex = _groundSlotIndex - lead;
		return true;
	}

	private bool TryAcceptPartnerDragToPlayerBag(InventoryGroundToCharacterDrag _drag, bool _requireActiveDrag)
	{
		if (_drag == null || (_requireActiveDrag && !_drag.WasDraggingThisFrame))
			return false;

		CharacterInventory player = GetActiveInventory();
		InventorySlotView slot = _drag.SlotView;
		if (player == null || m_CharacterInventoryPanel == null || slot == null || !slot.HasItem)
			return false;

		int groundSlotIndex = _drag.CapturedGroundSlotIndex;

		VehicleInventory vehicle = GetPartnerVehicleInventory();
		if (vehicle != null)
			return TryAcceptVehicleDragToPlayerBag(_drag, player, vehicle, slot, groundSlotIndex);

		CharacterInventory partner = GetPartnerInventory();
		if (partner == null)
			return false;

		if (!TryRemovePartnerItemByGroundSlotIndex(
			    groundSlotIndex,
			    slot,
			    partner,
			    out InventorySlotRuntimeData data,
			    out bool isMainHand,
			    out bool isHead,
			    out bool isBack))
			return false;

		InventorySlotRuntimeData forInventory = data;
		forInventory.WorldSource = null;

		if (!player.TryAdd(forInventory))
		{
			TryRestoreToInventorySlot(partner, isMainHand, isHead, isBack, data);
			RepaintExchangePanels();
			return false;
		}

		InventoryWindowAudioUtility.TryPlayInventoryAddSoundFromSlot(player, forInventory);

		DestroyDetachedDragSlotIfNeeded(slot, m_GroundPanel);
		RepaintExchangePanels();
		RuntimeInventoryModificationCoordinator.Instance?.ScheduleRefreshInlineModificationRowsAfterDrag();
		return true;
	}

	private bool TryAcceptVehicleDragToPlayerBag(
		InventoryGroundToCharacterDrag _drag,
		CharacterInventory _player,
		VehicleInventory _vehicle,
		InventorySlotView _slot,
		int _groundSlotIndex)
	{
		if (_slot == null || !_slot.HasItem)
			return false;

		InventorySlotRuntimeData data = _slot.Data;
		int lead = m_GroundPanel != null ? Mathf.Max(0, m_GroundPanel.LeadingEquipmentSlotCount) : VehicleInventory.LeadingEquipmentSlotCount;

		bool isWeaponSlot = _groundSlotIndex == 0 && _groundSlotIndex < lead;
		bool isFrontalSlot = _groundSlotIndex == 1 && _groundSlotIndex < lead;
		bool isSurroundSlot = _groundSlotIndex == 2 && _groundSlotIndex < lead;
		int bagIndex = _groundSlotIndex >= lead ? _groundSlotIndex - lead : -1;

		Debug.Log($"[VehicleInv] Drag to player: groundSlotIndex={_groundSlotIndex} lead={lead} isWeapon={isWeaponSlot} isFrontal={isFrontalSlot} isSurround={isSurroundSlot} bagIndex={bagIndex} item={data.Definition?.name} weight={data.Definition?.WeightKg} playerBagW={_player.BagWeightKg:F1} playerMax={_player.MaxBagWeightKg:F1}");

		if (isWeaponSlot)
		{
			if (!_vehicle.TryRemoveEquipment(VehicleEquipmentSlotId.TurretWeapon, out data))
			{
				Debug.Log("[VehicleInv] Drag: TryRemoveEquipment TurretWeapon failed");
				return false;
			}
		}
		else if (isFrontalSlot)
		{
			if (!_vehicle.TryRemoveEquipment(VehicleEquipmentSlotId.FrontalShield, out data))
			{
				Debug.Log("[VehicleInv] Drag: TryRemoveEquipment FrontalShield failed");
				return false;
			}
		}
		else if (isSurroundSlot)
		{
			if (!_vehicle.TryRemoveEquipment(VehicleEquipmentSlotId.SurroundShield, out data))
			{
				Debug.Log("[VehicleInv] Drag: TryRemoveEquipment SurroundShield failed");
				return false;
			}
		}
		else if (!_vehicle.TryRemoveBagAt(bagIndex, out data))
		{
			Debug.Log($"[VehicleInv] Drag: TryRemoveBagAt {bagIndex} failed, bagCount={_vehicle.BagCount}");
			return false;
		}

		data.WorldSource = null;
		if (!_player.TryAdd(data))
		{
			Debug.Log($"[VehicleInv] Drag: player.TryAdd FAILED for {data.Definition?.name} (weight={data.Definition?.WeightKg}) — restoring to vehicle");
			if (isWeaponSlot)
				_vehicle.TryEquipExternal(data, VehicleEquipmentSlotId.TurretWeapon);
			else if (isFrontalSlot)
				_vehicle.TryEquipExternal(data, VehicleEquipmentSlotId.FrontalShield);
			else if (isSurroundSlot)
				_vehicle.TryEquipExternal(data, VehicleEquipmentSlotId.SurroundShield);
			else
				_vehicle.TryAdd(data);
			RepaintExchangePanels();
			return false;
		}

		Debug.Log($"[VehicleInv] Drag SUCCESS: {data.Definition?.name} to player");
		DestroyDetachedDragSlotIfNeeded(_slot, m_GroundPanel);
		RepaintExchangePanels();
		RuntimeInventoryModificationCoordinator.Instance?.ScheduleRefreshInlineModificationRowsAfterDrag();
		return true;
	}

	private bool TryEquipPartnerItemToPlayerMainHand(InventorySlotView _slot, InventorySlotView _slotView, int _groundSlotIndex = -1)
	{
		CharacterInventory player = GetActiveInventory();
		CharacterInventory partner = GetPartnerInventory();
		if (player == null || partner == null)
			return false;

		if (!TryRemovePartnerItemByGroundSlotIndex(
			    _groundSlotIndex,
			    _slot,
			    partner,
			    out InventorySlotRuntimeData taken,
			    out bool isMainHand,
			    out bool isHead,
			    out bool isBack))
			return false;

		UnitEquipment equipment = player.GetComponentInChildren<UnitEquipment>(true);
		if (equipment == null)
		{
			TryRestoreToInventorySlot(partner, isMainHand, isHead, isBack, taken);
			RepaintExchangePanels();
			return false;
		}

		taken.WorldSource = null;
		if (!player.TryEquipExternalItemToMainHand(taken, equipment))
		{
			TryRestoreToInventorySlot(partner, isMainHand, isHead, isBack, taken);
			RepaintExchangePanels();
			return false;
		}

		DestroyDetachedDragSlotIfNeeded(_slotView, m_GroundPanel);
		RepaintExchangePanels();
		return true;
	}

	private bool TryEquipPartnerItemToPlayerHead(InventorySlotView _slot, InventorySlotView _slotView, int _groundSlotIndex = -1)
	{
		CharacterInventory player = GetActiveInventory();
		CharacterInventory partner = GetPartnerInventory();
		if (player == null || partner == null)
			return false;

		if (!TryRemovePartnerItemByGroundSlotIndex(
			    _groundSlotIndex,
			    _slot,
			    partner,
			    out InventorySlotRuntimeData taken,
			    out bool isMainHand,
			    out bool isHead,
			    out bool isBack))
			return false;

		UnitHeadEquipment headEquipment = player.GetComponentInChildren<UnitHeadEquipment>(true);
		UnitIndividualTraits traits = player.GetComponentInChildren<UnitIndividualTraits>(true);
		UnitCharacterAppearance appearance = player.GetComponentInChildren<UnitCharacterAppearance>(true);
		if (headEquipment == null)
		{
			TryRestoreToInventorySlot(partner, isMainHand, isHead, isBack, taken);
			RepaintExchangePanels();
			return false;
		}

		taken.WorldSource = null;
		if (!player.TryEquipExternalItemToHead(taken, headEquipment, traits, appearance))
		{
			TryRestoreToInventorySlot(partner, isMainHand, isHead, isBack, taken);
			RepaintExchangePanels();
			return false;
		}

		DestroyDetachedDragSlotIfNeeded(_slotView, m_GroundPanel);
		RepaintExchangePanels();
		return true;
	}

	private bool TryEquipPartnerItemToPlayerBack(InventorySlotView _slot, InventorySlotView _slotView, int _groundSlotIndex = -1)
	{
		CharacterInventory player = GetActiveInventory();
		CharacterInventory partner = GetPartnerInventory();
		if (player == null || partner == null)
			return false;

		if (!TryRemovePartnerItemByGroundSlotIndex(
			    _groundSlotIndex,
			    _slot,
			    partner,
			    out InventorySlotRuntimeData taken,
			    out bool isMainHand,
			    out bool isHead,
			    out bool isBack))
			return false;

		UnitBackEquipment backEquipment = player.GetComponentInChildren<UnitBackEquipment>(true);
		if (backEquipment == null)
		{
			TryRestoreToInventorySlot(partner, isMainHand, isHead, isBack, taken);
			RepaintExchangePanels();
			return false;
		}

		taken.WorldSource = null;
		if (!player.TryEquipExternalItemToBack(taken, backEquipment))
		{
			TryRestoreToInventorySlot(partner, isMainHand, isHead, isBack, taken);
			RepaintExchangePanels();
			return false;
		}

		DestroyDetachedDragSlotIfNeeded(_slotView, m_GroundPanel);
		RepaintExchangePanels();
		return true;
	}

	private bool TryCompleteCharacterToPartnerTransfer(
		CharacterInventory _playerInventory,
		InventorySlotRuntimeData _data,
		InventorySlotView _adoptExistingSlotOrNull,
		bool _removedFromMainHandSlot,
		bool _removedFromHeadSlot = false,
		bool _removedFromBackSlot = false)
	{
		CharacterInventory partner = GetPartnerInventory();
		if (partner == null || m_GroundPanel == null)
		{
			_playerInventory.RestoreAfterFailedDrop(_removedFromMainHandSlot, _removedFromHeadSlot, _removedFromBackSlot, _data);
			_playerInventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
			return false;
		}

		InventorySlotRuntimeData forPartner = _data;
		forPartner.WorldSource = null;

		if (!partner.TryAdd(forPartner))
		{
			_playerInventory.RestoreAfterFailedDrop(_removedFromMainHandSlot, _removedFromHeadSlot, _removedFromBackSlot, _data);
			_playerInventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
			return false;
		}

		DestroyDetachedDragSlotIfNeeded(_adoptExistingSlotOrNull, m_CharacterInventoryPanel);
		RepaintExchangePanels();
		RuntimeInventoryModificationCoordinator.Instance?.ScheduleRefreshInlineModificationRowsAfterDrag();
		return true;
	}

	private bool TryAcceptPartnerEquipmentDragToPartnerBag(InventoryGroundToCharacterDrag _drag, bool _requireActiveDrag)
	{
		if (_drag == null || (_requireActiveDrag && !_drag.WasDraggingThisFrame))
			return false;

		CharacterInventory partner = GetPartnerInventory();
		InventorySlotView slot = _drag.SlotView;
		if (partner == null || m_GroundPanel == null || slot == null || !slot.HasItem)
			return false;

		int groundSlotIndex = _drag.CapturedGroundSlotIndex;
		int lead = m_GroundPanel.LeadingEquipmentSlotCount;
		if (groundSlotIndex < 0 || groundSlotIndex >= lead)
			return false;

		bool success = groundSlotIndex switch
		{
			0 => partner.TryUnequipMainHandToBag(),
			1 => partner.TryUnequipHeadToBag(),
			2 => partner.TryUnequipBackToBag(),
			_ => false
		};

		if (!success)
			return false;

		DestroyDetachedDragSlotIfNeeded(slot, m_GroundPanel);
		RepaintExchangePanels();
		RuntimeInventoryModificationCoordinator.Instance?.ScheduleRefreshInlineModificationRowsAfterDrag();
		return true;
	}

	private bool TryAcceptPlayerMainHandDragToPartnerBag(InventoryCharacterToGroundDrag _drag)
	{
		CharacterInventory player = GetActiveInventory();
		if (player == null || !player.TryUnequipMainHandToBag())
			return false;

		DestroyDetachedDragSlotIfNeeded(_drag.SlotView, m_CharacterInventoryPanel);
		RepaintExchangePanels();
		RuntimeInventoryModificationCoordinator.Instance?.ScheduleRefreshInlineModificationRowsAfterDrag();
		return true;
	}

	private bool TryAcceptPlayerHeadDragToPartnerBag(InventoryCharacterToGroundDrag _drag)
	{
		CharacterInventory player = GetActiveInventory();
		if (player == null || !player.TryUnequipHeadToBag())
			return false;

		DestroyDetachedDragSlotIfNeeded(_drag.SlotView, m_CharacterInventoryPanel);
		RepaintExchangePanels();
		RuntimeInventoryModificationCoordinator.Instance?.ScheduleRefreshInlineModificationRowsAfterDrag();
		return true;
	}

	private bool TryAcceptPlayerBackDragToPartnerBag(InventoryCharacterToGroundDrag _drag)
	{
		CharacterInventory player = GetActiveInventory();
		if (player == null || !player.TryUnequipBackToBag())
			return false;

		DestroyDetachedDragSlotIfNeeded(_drag.SlotView, m_CharacterInventoryPanel);
		RepaintExchangePanels();
		RuntimeInventoryModificationCoordinator.Instance?.ScheduleRefreshInlineModificationRowsAfterDrag();
		return true;
	}

	private void HandleLeftMouseSelection()
	{
		if (Mouse.current == null || m_SelectionCamera == null)
			return;

		if (m_IsDrawingRoute)
		{
			if (Mouse.current.leftButton.wasReleasedThisFrame)
			{
				CommitDrawRoute();
			}
			else
			{
				UpdateDrawRoute();
			}
			return;
		}

		if (Mouse.current.leftButton.wasPressedThisFrame)
		{
			if (IsPointerOverWaitPointIcon(out int waitUnitIndex, out int waitWaypointIndex))
			{
				m_LeftMouseDownScreen = Mouse.current.position.ReadValue();
				m_IsDraggingSelection = false;
				m_LeftMouseStartedOverUi = true;
				CycleWaitPointIcon(waitUnitIndex, waitWaypointIndex);
				return;
			}

			if (IsPointerOverArrowDeleteButton())
			{
				m_LeftMouseDownScreen = Mouse.current.position.ReadValue();
				m_IsDraggingSelection = false;
				m_LeftMouseStartedOverUi = true;
				if (m_IsPreviewingMove)
					CancelMovePreview();
				RemoveHoveredFacingArrow();
				return;
			}

			// Alt+LMB wait point must win over route-handle drag (handle appears after path hover).
			if (IsAltHeld() && !IsPointerOverUi() && TryPlaceWaitPointFromRouteClick())
			{
				m_LeftMouseDownScreen = Mouse.current.position.ReadValue();
				m_IsDraggingSelection = false;
				m_LeftMouseStartedOverUi = true;
				return;
			}

			if (TryBeginRouteDragOnPress())
				return;

			if (!IsPointerOverUi() && TryDetectDrawRouteStart())
			{
				m_LeftMouseDownScreen = Mouse.current.position.ReadValue();
				m_IsDraggingSelection = false;
				m_LeftMouseStartedOverUi = true;
				return;
			}
		}

		if (m_IsDraggingRoute)
		{
			if (Mouse.current.leftButton.wasReleasedThisFrame)
				EndRouteDrag();
			return;
		}

		if (m_IsEditingWaypointFacing)
		{
			if (m_IsMenuDrivenFacingEdit)
			{
				if (Mouse.current.leftButton.wasPressedThisFrame)
					EndWaypointFacingEdit();
				return;
			}

			if (Mouse.current.leftButton.wasPressedThisFrame)
				LockWaypointFacingToLookAtPoint();
			return;
		}

		if (m_IsRouteEditMode)
			return;

		if (m_DrawRouteUnitIndex >= 0 && !m_IsDrawingRoute)
		{
			if (Mouse.current.leftButton.wasReleasedThisFrame)
			{
				m_DrawRouteUnitIndex = -1;
				m_LeftMouseStartedOverUi = false;
			}
			else if (Mouse.current.leftButton.isPressed)
			{
				Vector2 current = Mouse.current.position.ReadValue();
				if ((current - m_DrawRouteStartScreen).sqrMagnitude >= m_DrawRouteActivationPixels * m_DrawRouteActivationPixels)
				{
					m_IsDraggingSelection = false;
					EnterDrawRouteMode(m_DrawRouteUnitIndex);
					return;
				}
				return;
			}
		}

		if (Mouse.current.leftButton.wasPressedThisFrame)
		{
			m_LeftMouseDownScreen = Mouse.current.position.ReadValue();
			m_IsDraggingSelection = false;
			m_LeftMouseStartedOverUi = IsPointerOverUi();
			return;
		}

		if (m_LeftMouseStartedOverUi)
		{
			if (Mouse.current.leftButton.wasReleasedThisFrame)
				m_LeftMouseStartedOverUi = false;
			m_IsDraggingSelection = false;
			return;
		}

		if (Mouse.current.leftButton.isPressed)
		{
			if (IsPointerOverUi())
			{
				m_IsDraggingSelection = false;
				return;
			}

			Vector2 current = Mouse.current.position.ReadValue();
			if ((current - m_LeftMouseDownScreen).sqrMagnitude >= m_BoxSelectionMinDragPixels * m_BoxSelectionMinDragPixels)
				m_IsDraggingSelection = true;
			return;
		}

		if (!Mouse.current.leftButton.wasReleasedThisFrame)
			return;

		if (VehicleInteractionMenuController.DidConsumeLeftClickThisFrame)
		{
			m_IsDraggingSelection = false;
			m_LeftMouseStartedOverUi = false;
			return;
		}

		if (IsPointerOverWaitPointIcon(out _, out _))
		{
			m_IsDraggingSelection = false;
			m_LeftMouseStartedOverUi = false;
			return;
		}

		if (IsPointerOverArrowDeleteButton())
		{
			m_IsDraggingSelection = false;
			m_LeftMouseStartedOverUi = false;
			return;
		}

		if (m_LeftMouseStartedOverUi || IsPointerOverUi())
		{
			m_IsDraggingSelection = false;
			m_LeftMouseStartedOverUi = false;
			return;
		}

		bool ctrlPressed = IsCtrlPressed();
		if (m_IsDraggingSelection)
			HandleBoxSelection(ctrlPressed);
		else
			HandleSingleClickSelection(ctrlPressed);

		m_IsDraggingSelection = false;
		m_LeftMouseStartedOverUi = false;
	}

	private void HandleSingleClickSelection(bool _ctrlPressed)
	{
		Vector2 mousePosition = Mouse.current.position.ReadValue();
		if (SquadContextMenuController.IsVisible)
		{
			if (SquadContextMenuController.IsScreenPointOverMenu(mousePosition))
				return;

			SquadContextMenuController.Hide();
			return;
		}

		FallenUnitInteractionMenuController menu = FallenUnitInteractionMenuController.Instance;
		if (menu != null && menu.IsVisible && menu.IsScreenPointOverMenu(mousePosition))
			return;

		if (VehicleInteractionMenuController.Instance != null &&
		    VehicleInteractionMenuController.Instance.IsVisible &&
		    VehicleInteractionMenuController.Instance.IsScreenPointOverMenu(mousePosition))
			return;

		Ray ray = m_SelectionCamera.ScreenPointToRay(mousePosition);

		// Машина важнее земли: RaycastAll, иначе луч часто бьёт terrain раньше коллайдера.
		if (TryRaycastVehicle(ray, out VehicleController hitVehicle, out _))
		{
			FallenUnitInteractionMenuController.Instance?.HideImmediate();
			VehicleInteractionMenuController.Instance?.HideImmediate();
			HandleVehicleLeftClick(hitVehicle, _ctrlPressed);
			return;
		}

		if (!Physics.Raycast(ray, out RaycastHit hit, 1000f, m_SelectionRaycastMask, QueryTriggerInteraction.Collide))
		{
			FallenUnitInteractionMenuController.Instance?.HideImmediate();
			VehicleInteractionMenuController.Instance?.HideImmediate();

			// Промах во время ожидания двойного клика посадки — не сбрасываем выделенных юнитов.
			if (m_VehicleClickCommitCoroutine != null || m_PendingBoardUnits.Count > 0)
			{
				StopVehicleClickCommit();
				m_PendingBoardUnits.Clear();
				m_LastVehicleLeftClick = null;
				m_LastVehicleLeftClickTime = -1f;
				return;
			}

			if (!_ctrlPressed)
				ClearSelection();
			return;
		}

		RtsUnitMember unit = hit.collider.GetComponentInParent<RtsUnitMember>();
		RtsUnitMember fallenTarget = ResolveFallenUnitFromRay(ray, hit);
		if (unit == null || !UnitFallenStateUtility.IsRtsControllable(unit))
		{
			if (fallenTarget != null)
				return;

			FallenUnitInteractionMenuController.Instance?.HideImmediate();
			VehicleInteractionMenuController.Instance?.HideImmediate();
			if (!_ctrlPressed)
				ClearSelection();
			return;
		}

		// Второй клик часто попадает в коллайдер выделенного юнита у машины — не срываем посадку.
		if (TryConsumePendingVehicleBoardDoubleClick(_ctrlPressed))
		{
			FallenUnitInteractionMenuController.Instance?.HideImmediate();
			VehicleInteractionMenuController.Instance?.HideImmediate();
			return;
		}

		FallenUnitInteractionMenuController.Instance?.HideImmediate();
		VehicleInteractionMenuController.Instance?.HideImmediate();
		StopVehicleClickCommit();
		m_PendingBoardUnits.Clear();
		ClearSelectedVehicle();

		if (_ctrlPressed)
			ToggleUnitSelection(unit);
		else
			SetSelection(new List<RtsUnitMember> { unit });
	}

	private bool TryShowSelectedUnitFirstAidMenu(RtsUnitMember _unit, Vector2 _screenPosition)
	{
		if (_unit == null || m_SelectedUnits.Count != 1 || m_SelectedUnits[0] != _unit)
			return false;

		if (!TryGetControllablePlayerUnit(_unit, out RtsUnitMember controllable))
			return false;

		UnitHealth health = controllable.GetComponent<UnitHealth>();
		if (health == null || health.IsDead || !health.HasUnstabilizedInjuries)
			return false;

		UnitSelfStabilizationController selfStabilization = controllable.GetComponent<UnitSelfStabilizationController>();
		if (selfStabilization == null || !selfStabilization.CanRequestSelfStabilization())
			return false;

		FallenUnitInteractionMenuController.Instance.ShowFirstAidForUnit(controllable, _screenPosition);
		return true;
	}

	private bool TryShowFallenUnitInteractionMenu(Ray _ray, RaycastHit _primaryHit, Vector2 _screenPosition)
	{
		if (!TryGetExactlyOneControllablePlayerUnit(out RtsUnitMember controllerUnit))
		{
			Debug.LogWarning($"[RtsUnitSelection] TryShowFallenMenu: no exactly-one controllable player unit (selectedCount={SelectedUnitCount})");
			return false;
		}

		RtsUnitMember targetUnit = ResolveFallenUnitFromRay(_ray, _primaryHit);
		if (targetUnit == null || targetUnit == controllerUnit)
			return false;

		if (MissionPrepSquadSpawner.IsMissionPrepPresentationMember(targetUnit))
			return false;

		bool canStabilize = false;
		UnitStabilizeOtherController stabilizeController = controllerUnit.GetComponent<UnitStabilizeOtherController>();
		if (stabilizeController != null)
			canStabilize = stabilizeController.CanStabilizeOther(targetUnit);

		FallenUnitInteractionMenuController.Instance.ShowForUnit(targetUnit, _screenPosition, canStabilize);
		return true;
	}

	private bool TryShowCarryReleaseMenu(RaycastHit _unitHit, Vector2 _screenPosition)
	{
		if (!TryGetExactlyOneControllablePlayerUnit(out RtsUnitMember playerUnit))
			return false;

		UnitFiremanCarryController carryController = playerUnit.GetComponent<UnitFiremanCarryController>();
		if (carryController == null || !carryController.IsCarryingFallen)
			return false;

		RtsUnitMember clickedUnit = _unitHit.collider.GetComponentInParent<RtsUnitMember>();
		if (clickedUnit == null)
			return false;

		RtsUnitMember carriedVictim = carryController.CarriedVictim;
		if (clickedUnit != playerUnit && clickedUnit != carriedVictim)
			return false;

		FallenUnitInteractionMenuController.Instance.ShowReleaseForCarryingUnit(
			carriedVictim != null ? carriedVictim : playerUnit,
			_screenPosition);
		return true;
	}

	private bool TryGetExactlyOneControllablePlayerUnit(out RtsUnitMember _unit)
	{
		_unit = null;
		if (SelectedUnitCount != 1)
			return false;

		return TryGetControllablePlayerUnit(m_SelectedUnits[0], out _unit);
	}

	private RtsUnitMember ResolveFallenUnitFromRay(Ray _ray, RaycastHit _primaryHit)
	{
		RtsUnitMember primary = ResolveFallenUnitFromHit(_primaryHit);
		if (primary != null)
			return primary;

		RaycastHit[] hits = Physics.RaycastAll(_ray, 1000f, m_SelectionRaycastMask, QueryTriggerInteraction.Collide);
		System.Array.Sort(hits, (_a, _b) => _a.distance.CompareTo(_b.distance));
		for (int i = 0; i < hits.Length; i++)
		{
			RtsUnitMember fallen = ResolveFallenUnitFromHit(hits[i]);
			if (fallen != null)
				return fallen;
		}

		return null;
	}

	private bool TryGetControllablePlayerUnit(out RtsUnitMember _unit)
	{
		_unit = null;

		for (int i = 0; i < m_SelectedUnits.Count; i++)
		{
			if (TryGetControllablePlayerUnit(m_SelectedUnits[i], out _unit))
				return true;
		}

		IReadOnlyList<RtsUnitMember> instances = RtsUnitMember.Instances;
		for (int i = 0; i < instances.Count; i++)
		{
			RtsUnitMember candidate = instances[i];
			if (candidate == null || !candidate.IsSelected)
				continue;

			if (TryGetControllablePlayerUnit(candidate, out _unit))
				return true;
		}

		return TryGetControllablePlayerUnit(FindSoloConsciousPlayerUnit(), out _unit);
	}

	private static RtsUnitMember ResolveFallenUnitFromHit(RaycastHit _hit)
	{
		if (_hit.collider == null)
			return null;

		UnitConsciousness consciousness = _hit.collider.GetComponentInParent<UnitConsciousness>();
		if (consciousness != null && !consciousness.CanAct)
		{
			RtsUnitMember member = consciousness.GetComponentInChildren<RtsUnitMember>(true);
			if (member != null)
				return member;
		}

		RtsUnitMember fromMember = _hit.collider.GetComponentInParent<RtsUnitMember>();
		if (fromMember != null && IsFallenUnit(fromMember))
			return fromMember;

		UnitRagdollController ragdoll = _hit.collider.GetComponentInParent<UnitRagdollController>();
		if (ragdoll != null && ragdoll.IsRagdollActive)
		{
			RtsUnitMember ragdollMember = ragdoll.GetComponentInChildren<RtsUnitMember>(true);
			if (ragdollMember != null)
				return ragdollMember;
		}

		return null;
	}

	private static bool TryGetControllablePlayerUnit(RtsUnitMember _unit, out RtsUnitMember _controllable)
	{
		_controllable = null;
		if (!UnitFallenStateUtility.IsRtsControllable(_unit))
			return false;

		_controllable = _unit;
		return true;
	}

	private static RtsUnitMember FindSoloConsciousPlayerUnit()
	{
		RtsUnitMember found = null;
		int count = 0;
		IReadOnlyList<RtsUnitMember> instances = RtsUnitMember.Instances;
		for (int i = 0; i < instances.Count; i++)
		{
			if (!TryGetControllablePlayerUnit(instances[i], out RtsUnitMember controllable))
				continue;

			count++;
			found = controllable;
			if (count > 1)
				return null;
		}

		return found;
	}

	private IEnumerator CoEnsurePlayerUnitSelectedAfterSpawn()
	{
		for (int frame = 0; frame < 5 && SelectedUnitCount == 0; frame++)
		{
			yield return null;
			TrySelectFirstPlayerUnit();
		}
	}

	private static bool IsFallenUnit(RtsUnitMember _unit)
	{
		return UnitFallenStateUtility.IsFallenOrDead(_unit);
	}

	private void HandleBoxSelection(bool _ctrlPressed)
	{
		Rect selectionRect = GetSelectionRect(m_LeftMouseDownScreen, Mouse.current.position.ReadValue());
		List<RtsUnitMember> inRect = new List<RtsUnitMember>(32);
		IReadOnlyList<RtsUnitMember> units = RtsUnitMember.Instances;
		for (int i = 0; i < units.Count; i++)
		{
			RtsUnitMember unit = units[i];
			if (unit == null || !UnitFallenStateUtility.IsRtsControllable(unit))
				continue;
			if (!unit.TryGetSelectionBounds(out Bounds bounds))
				continue;

			Vector3 screenPoint = m_SelectionCamera.WorldToScreenPoint(bounds.center);
			if (screenPoint.z < 0f)
				continue;

			Vector2 guiPoint = new Vector2(screenPoint.x, Screen.height - screenPoint.y);
			if (selectionRect.Contains(guiPoint))
				inRect.Add(unit);
		}

		if (_ctrlPressed)
		{
			for (int i = 0; i < inRect.Count; i++)
				ToggleUnitSelection(inRect[i], refreshAfterToggle: false);
			RefreshSelectionState();
			return;
		}

		SetSelection(inRect);
	}

	private bool IsMovePreviewBlockingPathInteractions()
	{
		return m_IsPreviewingMove &&
		       Mouse.current != null &&
		       Mouse.current.rightButton.isPressed;
	}

	private void UpdatePathInteractions()
	{
		if (m_IsEditingWaypointFacing)
		{
			ClearArrowHover();
			ClearRouteEditMode();
			ClearPathSegmentHover();
			return;
		}

		if (m_IsDrawingRoute)
		{
			ClearAllPathInteractions();
			return;
		}

		if (IsMovePreviewBlockingPathInteractions())
		{
			ClearAllPathInteractions();
			return;
		}

		if (m_SelectionCamera == null || m_SelectedUnits.Count == 0 || Mouse.current == null)
		{
			ClearAllPathInteractions();
			return;
		}

		if (IsPointerOverUi() && !m_IsDraggingRoute)
		{
			ClearAllPathInteractions();
			return;
		}

		if (m_IsDraggingRoute)
		{
			ClearArrowHover();
			UpdateRouteDrag();
			return;
		}

		Vector2 mouseScreen = Mouse.current.position.ReadValue();

		if (TryPickFacingArrow(mouseScreen, out int arrowUnitIndex, out RtsUnitMember.FacingArrowDescriptor facingArrow))
		{
			ClearRouteEditMode();
			ClearPathSegmentHover();
			UpdateArrowHover(arrowUnitIndex, facingArrow);
			return;
		}

		ClearArrowHover();

		if (TryPickRouteEditTarget(
			    mouseScreen,
			    out int routeUnitIndex,
			    out RouteEditTargetKind routeTargetKind,
			    out int routeSegmentIndex,
			    out int routeVertexIndex,
			    out Vector3 routeWorldPoint))
		{
			if (routeTargetKind == RouteEditTargetKind.SegmentPoint &&
			    routeUnitIndex >= 0 && routeUnitIndex < m_SelectedUnits.Count)
			{
				RtsUnitMember hoveredUnit = m_SelectedUnits[routeUnitIndex];
				if (hoveredUnit != null)
					hoveredUnit.TryAdjustPointForFacingArrowSpacing(
						routeSegmentIndex,
						ref routeWorldPoint,
						m_SelectionCamera);
			}

			if (m_IsRouteEditMode && m_HoveredUnitIndex == routeUnitIndex)
			{
				m_RouteEditTargetKind = routeTargetKind;
				m_RouteEditVertexIndex = routeVertexIndex;
				m_HoveredSegmentIndex = routeSegmentIndex;
				m_HoveredSegmentWorldPoint = routeWorldPoint;
				m_IsHoveringPathSegment = true;
				UpdateRouteEditHandle(routeWorldPoint);
				return;
			}

			if (m_IsRouteEditMode)
				ClearRouteEditMode();

			if (m_HoveredUnitIndex == routeUnitIndex &&
			    m_HoveredSegmentIndex == routeSegmentIndex)
			{
				m_RouteEditTargetKind = routeTargetKind;
				m_RouteEditVertexIndex = routeVertexIndex;
				m_HoveredSegmentWorldPoint = routeWorldPoint;
				if (!m_IsRouteEditMode &&
				    Time.unscaledTime - m_PathHoverStartTime >= m_PathHoverDelay)
				{
					EnterRouteEditMode(
						routeUnitIndex,
						routeTargetKind,
						routeSegmentIndex,
						routeVertexIndex,
						routeWorldPoint);
				}
			}
			else
			{
				ClearPathSegmentHover();
				m_HoveredUnitIndex = routeUnitIndex;
				m_HoveredSegmentIndex = routeSegmentIndex;
				m_RouteEditTargetKind = routeTargetKind;
				m_RouteEditVertexIndex = routeVertexIndex;
				m_HoveredSegmentWorldPoint = routeWorldPoint;
				m_PathHoverStartTime = Time.unscaledTime;
			}

			return;
		}

		if (m_IsRouteEditMode)
		{
			if (Mouse.current != null && Mouse.current.leftButton.isPressed)
				return;
			ClearRouteEditMode();
			ClearPathSegmentHover();
			return;
		}

		ClearPathSegmentHover();
	}

	private bool TryPickFacingArrow(
		Vector2 _mouseScreen,
		out int _unitIndex,
		out RtsUnitMember.FacingArrowDescriptor _descriptor)
	{
		_unitIndex = -1;
		_descriptor = default;
		float thresholdSqr = m_ArrowHoverThresholdPixels * m_ArrowHoverThresholdPixels;
		float bestDistSqr = thresholdSqr;

		for (int unitIndex = 0; unitIndex < m_SelectedUnits.Count; unitIndex++)
		{
			RtsUnitMember unit = m_SelectedUnits[unitIndex];
			if (unit == null)
				continue;

			m_FacingArrowPickBuffer.Clear();
			unit.CollectFacingArrowDescriptors(m_FacingArrowPickBuffer);
			for (int i = 0; i < m_FacingArrowPickBuffer.Count; i++)
			{
				RtsUnitMember.FacingArrowDescriptor descriptor = m_FacingArrowPickBuffer[i];
				RtsUnitMember.GetFacingArrowShaftEndpoints(
					descriptor.Anchor,
					descriptor.Angle,
					descriptor.Mode,
					descriptor.LookPoint,
					descriptor.HasLookPoint,
					out Vector3 shaftStart,
					out Vector3 shaftEnd);
				Vector2 startScreen = m_SelectionCamera.WorldToScreenPoint(shaftStart);
				Vector2 endScreen = m_SelectionCamera.WorldToScreenPoint(shaftEnd);
				float distSqr = DistPointToSegmentSqr(_mouseScreen, startScreen, endScreen, out _, out _);
				if (distSqr < bestDistSqr)
				{
					bestDistSqr = distSqr;
					_unitIndex = unitIndex;
					_descriptor = descriptor;
				}
			}
		}

		return _unitIndex >= 0;
	}

	private bool TryPickRouteEditTarget(
		Vector2 _mouseScreen,
		out int _unitIndex,
		out RouteEditTargetKind _targetKind,
		out int _segmentIndex,
		out int _vertexIndex,
		out Vector3 _worldPoint)
	{
		_unitIndex = -1;
		_targetKind = RouteEditTargetKind.SegmentPoint;
		_segmentIndex = -1;
		_vertexIndex = -1;
		_worldPoint = Vector3.zero;

		if (TryPickRouteVertex(_mouseScreen, out _unitIndex, out _vertexIndex, out _worldPoint))
		{
			_targetKind = RouteEditTargetKind.WaypointVertex;
			_segmentIndex = _vertexIndex;
			return true;
		}

		if (!TryPickRouteSegment(_mouseScreen, out _unitIndex, out _segmentIndex, out _worldPoint))
			return false;

		_targetKind = RouteEditTargetKind.SegmentPoint;
		_vertexIndex = -1;
		return true;
	}

	private bool TryPickRouteVertex(
		Vector2 _mouseScreen,
		out int _unitIndex,
		out int _vertexIndex,
		out Vector3 _worldPoint)
	{
		_unitIndex = -1;
		_vertexIndex = -1;
		_worldPoint = Vector3.zero;

		float bestDistSqr = float.MaxValue;

		for (int unitIndex = 0; unitIndex < m_SelectedUnits.Count; unitIndex++)
		{
			RtsUnitMember unit = m_SelectedUnits[unitIndex];
			if (unit == null || unit.WaypointCount == 0)
				continue;

			for (int waypointIndex = 0; waypointIndex < unit.WaypointCount; waypointIndex++)
			{
				Vector3 waypointWorld = unit.GetWaypointWorld(waypointIndex);
				Vector2 waypointScreen = m_SelectionCamera.WorldToScreenPoint(waypointWorld);
				RouteVertexRole role = ResolveRouteVertexRole(unit, waypointIndex);
				float snapRadius = m_RouteVertexSnapPixels * role switch
				{
					RouteVertexRole.End => 1.25f,
					RouteVertexRole.Corner => 1.15f,
					RouteVertexRole.First => 1.15f,
					_ => 1f,
				};
				float snapRadiusSqr = snapRadius * snapRadius;
				float distSqr = (_mouseScreen - waypointScreen).sqrMagnitude;
				if (distSqr >= snapRadiusSqr || distSqr >= bestDistSqr)
					continue;

				bestDistSqr = distSqr;
				_unitIndex = unitIndex;
				_vertexIndex = waypointIndex;
				_worldPoint = waypointWorld;
			}
		}

		return _unitIndex >= 0;
	}

	private bool TryPickRouteSegment(
		Vector2 _mouseScreen,
		out int _unitIndex,
		out int _segmentIndex,
		out Vector3 _worldPoint)
	{
		_unitIndex = -1;
		_segmentIndex = -1;
		_worldPoint = Vector3.zero;

		float thresholdSqr = m_PathHoverThresholdPixels * m_PathHoverThresholdPixels;
		float bestDistSqr = thresholdSqr;

		bool hasMouseWorld = false;
		Vector3 mouseWorld = Vector3.zero;
		Ray mouseRay = m_SelectionCamera.ScreenPointToRay(_mouseScreen);
		if (Physics.Raycast(mouseRay, out RaycastHit mouseHit, 2000f, m_CommandGroundMask, QueryTriggerInteraction.Ignore))
		{
			mouseWorld = mouseHit.point;
			hasMouseWorld = true;
		}

		for (int unitIndex = 0; unitIndex < m_SelectedUnits.Count; unitIndex++)
		{
			RtsUnitMember unit = m_SelectedUnits[unitIndex];
			if (unit == null || unit.WaypointCount == 0)
				continue;

			for (int segmentIndex = 0; segmentIndex < unit.WaypointCount; segmentIndex++)
			{
				if (!unit.TryPickRouteSegment(
					    m_SelectionCamera,
					    segmentIndex,
					    _mouseScreen,
					    m_PathHoverThresholdPixels,
					    hasMouseWorld,
					    mouseWorld,
					    out Vector3 worldPoint,
					    out _,
					    out float screenDistSqr))
					continue;

				if (screenDistSqr >= bestDistSqr)
					continue;

				bestDistSqr = screenDistSqr;
				_unitIndex = unitIndex;
				_segmentIndex = segmentIndex;
				_worldPoint = worldPoint;
			}
		}

		return _unitIndex >= 0;
	}

	private void UpdateArrowHover(int _unitIndex, RtsUnitMember.FacingArrowDescriptor _descriptor)
	{
		if (m_HoveredArrowUnitIndex == _unitIndex &&
		    m_HoveredFacingArrow.SegmentIndex == _descriptor.SegmentIndex &&
		    m_HoveredFacingArrow.ArrowIndex == _descriptor.ArrowIndex &&
		    m_HoveredFacingArrow.IsActiveSegment == _descriptor.IsActiveSegment)
		{
			if (Time.unscaledTime - m_ArrowHoverStartTime >= m_PathHoverDelay)
				ShowArrowDeleteButton(_unitIndex, _descriptor);
			return;
		}

		ClearArrowHover();
		m_HoveredArrowUnitIndex = _unitIndex;
		m_HoveredFacingArrow = _descriptor;
		m_ArrowHoverStartTime = Time.unscaledTime;
	}

	private void ShowArrowDeleteButton(int _unitIndex, RtsUnitMember.FacingArrowDescriptor _descriptor)
	{
		m_IsArrowDeleteButtonVisible = true;

		RtsUnitMember.GetFacingArrowShaftEndpoints(
			_descriptor.Anchor,
			_descriptor.Angle,
			_descriptor.Mode,
			_descriptor.LookPoint,
			_descriptor.HasLookPoint,
			out _,
			out Vector3 arrowTip);
		Vector3 screenPoint = m_SelectionCamera.WorldToScreenPoint(arrowTip);
		float buttonSize = m_ArrowDeleteButtonSize;
		m_ArrowDeleteButtonScreenRect = new Rect(
			screenPoint.x - buttonSize * 0.5f,
			Screen.height - screenPoint.y + 6f,
			buttonSize,
			buttonSize);
	}

	private void ClearArrowHover()
	{
		m_HoveredArrowUnitIndex = -1;
		m_HoveredFacingArrow = default;
		m_ArrowHoverStartTime = 0f;
		m_IsArrowDeleteButtonVisible = false;
	}

	private void EnterRouteEditMode(
		int _unitIndex,
		RouteEditTargetKind _targetKind,
		int _segmentIndex,
		int _vertexIndex,
		Vector3 _worldPoint)
	{
		m_IsRouteEditMode = true;
		m_IsHoveringPathSegment = true;
		m_HoveredUnitIndex = _unitIndex;
		m_HoveredSegmentIndex = _segmentIndex;
		m_RouteEditTargetKind = _targetKind;
		m_RouteEditVertexIndex = _vertexIndex;
		m_HoveredSegmentWorldPoint = _worldPoint;
		m_RouteEditWaypointIndex = -1;
		EnsureRouteEditHandle();
		UpdateRouteEditHandle(_worldPoint);
	}

	private void EnsureRouteEditHandle()
	{
		if (m_RouteEditHandle != null)
			return;

		m_RouteEditHandle = GameObject.CreatePrimitive(PrimitiveType.Sphere);
		m_RouteEditHandle.name = "RouteEditHandle";
		Collider handleCollider = m_RouteEditHandle.GetComponent<Collider>();
		if (handleCollider != null)
			Destroy(handleCollider);

		if (m_RouteEditHandle.TryGetComponent<Renderer>(out Renderer renderer))
		{
			renderer.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
			renderer.sharedMaterial.color = new Color(0.75f, 0.75f, 0.75f, 0.8f);
		}

		m_RouteEditHandle.transform.localScale = Vector3.one * m_RouteEditHandleSize;
	}

	private void UpdateRouteEditHandle(Vector3 _worldPoint)
	{
		if (m_RouteEditHandle == null)
			return;

		Vector3 handlePoint = _worldPoint;
		handlePoint.y += 0.08f;
		m_RouteEditHandle.transform.position = handlePoint;
		m_RouteEditHandle.SetActive(true);
		m_HoveredSegmentWorldPoint = _worldPoint;

		RtsUnitMember unit = null;
		if (m_HoveredUnitIndex >= 0 && m_HoveredUnitIndex < m_SelectedUnits.Count)
			unit = m_SelectedUnits[m_HoveredUnitIndex];

		ApplyRouteEditHandleVisual();
	}

	private void ApplyRouteEditHandleVisual()
	{
		if (m_RouteEditHandle == null)
			return;

		m_RouteEditHandle.transform.localScale = Vector3.one * m_RouteEditHandleSize;

		if (m_RouteEditHandle.TryGetComponent<Renderer>(out Renderer renderer) && renderer.sharedMaterial != null)
			renderer.sharedMaterial.color = new Color(0.75f, 0.75f, 0.75f, 0.8f);
	}

	private static RouteVertexRole ResolveRouteVertexRole(RtsUnitMember _unit, int _vertexIndex)
	{
		if (_unit == null || _vertexIndex < 0)
			return RouteVertexRole.First;

		int waypointCount = _unit.WaypointCount;
		if (_vertexIndex >= waypointCount - 1)
			return RouteVertexRole.End;
		if (_vertexIndex > 0)
			return RouteVertexRole.Corner;
		return RouteVertexRole.First;
	}

	private void ClearRouteEditMode()
	{
		ClearSelectedUnitsRoutePathVisualEditing();
		m_IsRouteEditMode = false;
		m_IsDraggingRoute = false;
		m_RouteEditWaypointIndex = -1;
		m_RouteEditTargetKind = RouteEditTargetKind.SegmentPoint;
		m_RouteEditVertexIndex = -1;

		if (m_RouteEditHandle != null)
			m_RouteEditHandle.SetActive(false);
	}

	private void ClearSelectedUnitsRoutePathVisualEditing()
	{
		for (int i = 0; i < m_SelectedUnits.Count; i++)
			m_SelectedUnits[i]?.SetRoutePathVisualEditing(false);
	}

	private void ClearPathSegmentHover()
	{
		m_IsHoveringPathSegment = false;
		m_HoveredUnitIndex = -1;
		m_HoveredSegmentIndex = -1;
		m_RouteEditTargetKind = RouteEditTargetKind.SegmentPoint;
		m_RouteEditVertexIndex = -1;
		m_PathHoverStartTime = 0f;
	}

	private void ClearAllPathInteractions()
	{
		CancelWaypointFacingEdit();
		ClearArrowHover();
		ClearRouteEditMode();
		ClearPathSegmentHover();
	}

	/// <summary>Сбрасывает зависшее редактирование маршрута (ПКМ-стрелка, move preview) без применения facing.</summary>
	public void CancelRouteEditInputState()
	{
		CancelWaypointFacingEdit();
		CancelDrawRoute();
		if (m_IsPreviewingMove || m_PreviewPending || m_IsAwaitingDoubleClick)
			CancelMovePreview();
		ClearAllPathInteractions();
	}

	/// <summary>
	/// Отменяет все активные pointer-жесты RTS (ПКМ preview, facing, LMB box-select, route drag)
	/// без выдачи команд. Вызывается при входе в меню-паузу, чтобы не терять release-события.
	/// </summary>
	public void AbortActivePointerGestures()
	{
		CancelRouteEditInputState();
		CancelDrawRoute();
		m_IsDraggingSelection = false;
		m_LeftMouseStartedOverUi = false;
	}

	private static GameObject CreateFacingDirectionMarker(Color _color)
	{
		GameObject arrowGo = new GameObject("FacingLine");
		LineRenderer lr = arrowGo.AddComponent<LineRenderer>();
		lr.positionCount = 2;
		lr.useWorldSpace = true;
		lr.startWidth = 0.03f;
		lr.endWidth = 0.03f;
		lr.material = new Material(Shader.Find("Sprites/Default"));
		lr.startColor = _color;
		lr.endColor = _color;
		return arrowGo;
	}

	private void CancelWaypointFacingEdit()
	{
		if (!m_IsEditingWaypointFacing)
			return;

		m_IsEditingWaypointFacing = false;
		m_IsMenuDrivenFacingEdit = false;
		m_EditingUnitIndex = -1;
		m_EditingSegmentIndex = -1;
		m_PreviewFacingAngles = null;

		for (int i = 0; i < m_DirectionMarkers.Count; i++)
		{
			if (m_DirectionMarkers[i] != null)
				Destroy(m_DirectionMarkers[i]);
		}

		m_DirectionMarkers.Clear();
	}

	private bool IsPointerOverArrowDeleteButton()
	{
		if (!m_IsArrowDeleteButtonVisible || Mouse.current == null)
			return false;

		Vector2 mousePosition = Mouse.current.position.ReadValue();
		Vector2 guiMouse = new Vector2(mousePosition.x, Screen.height - mousePosition.y);
		return m_ArrowDeleteButtonScreenRect.Contains(guiMouse);
	}

	private void RemoveHoveredFacingArrow()
	{
		if (m_HoveredArrowUnitIndex < 0 ||
		    m_HoveredArrowUnitIndex >= m_SelectedUnits.Count)
		{
			ClearArrowHover();
			return;
		}

		RtsUnitMember unit = m_SelectedUnits[m_HoveredArrowUnitIndex];
		if (unit != null)
		{
			unit.TryRemoveFacingArrow(
				m_HoveredFacingArrow.SegmentIndex,
				m_HoveredFacingArrow.ArrowIndex);
		}

		ClearArrowHover();
	}

	private bool TryBeginRouteDragOnPress()
	{
		if (Mouse.current == null || m_SelectionCamera == null)
			return false;

		if (IsAltHeld())
			return false;

		Vector2 mouseScreen = Mouse.current.position.ReadValue();
		if (TryPickFacingArrow(mouseScreen, out _, out _))
			return false;

		if (!m_IsRouteEditMode)
		{
			if (m_HoveredUnitIndex < 0 || m_HoveredUnitIndex >= m_SelectedUnits.Count)
				return false;

			EnterRouteEditMode(
				m_HoveredUnitIndex,
				m_RouteEditTargetKind,
				m_HoveredSegmentIndex,
				m_RouteEditVertexIndex,
				m_HoveredSegmentWorldPoint);
		}

		if (m_HoveredUnitIndex < 0 || m_HoveredUnitIndex >= m_SelectedUnits.Count)
			return false;
		if (!IsPointerOverRouteHandle())
			return false;

		if (m_IsPreviewingMove)
			CancelMovePreview();

		RtsUnitMember unit = m_SelectedUnits[m_HoveredUnitIndex];
		if (unit == null)
			return false;

		if (m_RouteEditWaypointIndex < 0)
		{
			if (m_RouteEditTargetKind == RouteEditTargetKind.WaypointVertex && m_RouteEditVertexIndex >= 0)
			{
				m_RouteEditWaypointIndex = m_RouteEditVertexIndex;
			}
			else if (!unit.TryInsertRouteWaypointAtSegment(m_HoveredSegmentIndex, m_HoveredSegmentWorldPoint))
			{
				return false;
			}
			else
			{
				m_RouteEditWaypointIndex = m_HoveredSegmentIndex;
			}
		}

		unit.SetRoutePathVisualEditing(true, m_RouteEditWaypointIndex);

		ClearArrowHover();
		m_IsDraggingRoute = true;
		UpdateRouteDrag();
		return true;
	}

	private bool IsPointerOverRouteHandle()
	{
		if (m_RouteEditHandle == null || !m_RouteEditHandle.activeSelf || Mouse.current == null)
			return false;

		Vector2 mouseScreen = Mouse.current.position.ReadValue();
		Vector3 handleScreen = m_SelectionCamera.WorldToScreenPoint(m_RouteEditHandle.transform.position);
		if (handleScreen.z <= 0f)
			return false;
		float hitRadius = m_RouteEditHandleHitPixels;
		Vector2 delta = mouseScreen - new Vector2(handleScreen.x, handleScreen.y);
		return delta.sqrMagnitude <= hitRadius * hitRadius;
	}

	private void UpdateRouteDrag()
	{
		if (!m_IsDraggingRoute || Mouse.current == null || m_SelectionCamera == null)
			return;
		if (m_HoveredUnitIndex < 0 || m_HoveredUnitIndex >= m_SelectedUnits.Count)
			return;
		if (m_RouteEditWaypointIndex < 0)
			return;

		RtsUnitMember unit = m_SelectedUnits[m_HoveredUnitIndex];
		if (unit == null)
			return;

		Ray ray = m_SelectionCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
		if (!Physics.Raycast(ray, out RaycastHit hit, 2000f, m_CommandGroundMask, QueryTriggerInteraction.Ignore))
			return;

		unit.UpdateRouteEditWaypoint(m_RouteEditWaypointIndex, hit.point);
		m_RouteEditTargetKind = RouteEditTargetKind.WaypointVertex;
		m_RouteEditVertexIndex = m_RouteEditWaypointIndex;
		UpdateRouteEditHandle(unit.GetWaypointWorld(m_RouteEditWaypointIndex));
	}

	private void EndRouteDrag()
	{
		int editedWaypointIndex = m_RouteEditWaypointIndex;
		m_IsDraggingRoute = false;
		m_RouteEditWaypointIndex = -1;
		ClearSelectedUnitsRoutePathVisualEditing();

		if (editedWaypointIndex < 0 ||
		    m_HoveredUnitIndex < 0 ||
		    m_HoveredUnitIndex >= m_SelectedUnits.Count)
			return;

		RtsUnitMember unit = m_SelectedUnits[m_HoveredUnitIndex];
		if (unit != null && editedWaypointIndex < unit.WaypointCount)
		{
			m_RouteEditTargetKind = RouteEditTargetKind.WaypointVertex;
			m_RouteEditVertexIndex = editedWaypointIndex;
			UpdateRouteEditHandle(unit.GetWaypointWorld(editedWaypointIndex));
		}
	}

	#region Draw Route

	private bool TryDetectDrawRouteStart()
	{
		if (m_SelectedUnits.Count == 0 || m_SelectionCamera == null)
			return false;

		Ray ray = m_SelectionCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
		if (!Physics.Raycast(ray, out RaycastHit hit, 1000f, m_SelectionRaycastMask, QueryTriggerInteraction.Collide))
			return false;

		RtsUnitMember hitUnit = hit.collider.GetComponentInParent<RtsUnitMember>();
		if (hitUnit == null || !UnitFallenStateUtility.IsRtsControllable(hitUnit))
			return false;

		int unitIndex = m_SelectedUnits.IndexOf(hitUnit);
		if (unitIndex < 0)
			return false;

		m_DrawRouteUnitIndex = unitIndex;
		m_DrawRouteStartScreen = Mouse.current.position.ReadValue();
		m_IsDrawingRoute = false;
		return true;
	}

	private void EnterDrawRouteMode(int _unitIndex)
	{
		if (_unitIndex < 0 || _unitIndex >= m_SelectedUnits.Count)
			return;

		m_IsDrawingRoute = true;
		m_DrawRouteUnitIndex = _unitIndex;
		m_DrawRoutePoints.Clear();

		RtsUnitMember unit = m_SelectedUnits[_unitIndex];
		if (unit != null)
		{
			Vector3 startPos = unit.transform.position;
			m_DrawRoutePoints.Add(startPos);
			m_LastDrawSamplePoint = startPos;
		}

		EnsureDrawRoutePreviewLine();
		UpdateDrawRoutePreviewLine();
	}

	private void UpdateDrawRoute()
	{
		if (Mouse.current == null || m_SelectionCamera == null)
			return;

		Ray ray = m_SelectionCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
		if (!Physics.Raycast(ray, out RaycastHit hit, 2000f, m_CommandGroundMask, QueryTriggerInteraction.Ignore))
			return;

		Vector3 worldPoint = hit.point;

		if (TryApplyDrawRouteErase(worldPoint))
			return;

		if (m_DrawRoutePoints.Count > 0)
		{
			float dist = Vector3.Distance(worldPoint, m_LastDrawSamplePoint);
			if (dist < m_DrawRouteSampleMinDistance)
				return;
		}

		m_DrawRoutePoints.Add(worldPoint);
		m_LastDrawSamplePoint = worldPoint;
		UpdateDrawRoutePreviewLine();
	}

	private bool TryApplyDrawRouteErase(Vector3 _worldPoint)
	{
		int eraseIndex = TryFindDrawRouteErasePoint(_worldPoint);
		if (eraseIndex < 0)
			return false;

		int newCount = eraseIndex + 1;
		if (newCount < m_DrawRoutePoints.Count)
		{
			m_DrawRoutePoints.RemoveRange(newCount, m_DrawRoutePoints.Count - newCount);
			if (m_DrawRoutePoints.Count > 0)
				m_LastDrawSamplePoint = m_DrawRoutePoints[m_DrawRoutePoints.Count - 1];
			UpdateDrawRoutePreviewLine();
		}

		return true;
	}

	private int TryFindDrawRouteErasePoint(Vector3 _worldPoint)
	{
		int count = m_DrawRoutePoints.Count;
		int lastSearchIndex = count - m_DrawRouteEraseLookback - 1;
		if (lastSearchIndex < 0)
			return -1;

		float eraseDistSqr = m_DrawRouteEraseDistance * m_DrawRouteEraseDistance;
		float traveledFromTip = 0f;

		for (int i = lastSearchIndex; i >= 0; i--)
		{
			if (i < lastSearchIndex)
			{
				traveledFromTip += Vector3.Distance(m_DrawRoutePoints[i + 1], m_DrawRoutePoints[i]);
				if (traveledFromTip > m_DrawRouteEraseBacktrackDistance)
					break;
			}

			if ((m_DrawRoutePoints[i] - _worldPoint).sqrMagnitude <= eraseDistSqr)
				return i;

			if (i < lastSearchIndex)
			{
				float segDistSqr = DistPointToSegmentSqrXZ(
					_worldPoint,
					m_DrawRoutePoints[i],
					m_DrawRoutePoints[i + 1],
					out _,
					out float tOnSeg);
				if (segDistSqr <= eraseDistSqr && tOnSeg <= 0.85f)
					return i;
			}
		}

		return -1;
	}

	private static float DistPointToSegmentSqrXZ(
		Vector3 _point,
		Vector3 _segmentStart,
		Vector3 _segmentEnd,
		out Vector3 _closest,
		out float _t)
	{
		Vector2 point = new Vector2(_point.x, _point.z);
		Vector2 segStart = new Vector2(_segmentStart.x, _segmentStart.z);
		Vector2 segEnd = new Vector2(_segmentEnd.x, _segmentEnd.z);
		float distSqr = DistPointToSegmentSqr(point, segStart, segEnd, out Vector2 closest2, out _t);
		_closest = new Vector3(closest2.x, Mathf.Lerp(_segmentStart.y, _segmentEnd.y, _t), closest2.y);
		return distSqr;
	}

	private void CommitDrawRoute()
	{
		m_IsDrawingRoute = false;

		if (m_DrawRouteUnitIndex < 0 || m_DrawRouteUnitIndex >= m_SelectedUnits.Count)
		{
			CancelDrawRoute();
			return;
		}

		List<Vector3> simplified = SimplifyLine(m_DrawRoutePoints, m_DrawRouteSimplificationEpsilon);

		if (simplified.Count < m_DrawRouteMinWaypoints + 1)
		{
			CancelDrawRoute();
			return;
		}

		RtsUnitMember drawTargetUnit = m_SelectedUnits[m_DrawRouteUnitIndex];
		List<RtsUnitMember> validUnits = GetValidSelectedUnits();

		bool shiftHeld = IsShiftHeld();
		bool altHeld = IsAltHeld();

		if (!shiftHeld)
		{
			for (int i = 0; i < validUnits.Count; i++)
			{
				if (validUnits[i] == drawTargetUnit)
					continue;
				validUnits[i].ClearWaypoints();
			}
			drawTargetUnit.ClearWaypoints();
		}

		Vector3[] simplifiedArr = simplified.ToArray();

		for (int waypointIndex = 1; waypointIndex < simplifiedArr.Length; waypointIndex++)
		{
			Vector3 dest = simplifiedArr[waypointIndex];
			UnitClickToMove.MoveTier tier = UnitClickToMove.MoveTier.Walk;
			bool isFirstWaypoint = waypointIndex == 1;

			for (int unitIdx = 0; unitIdx < validUnits.Count; unitIdx++)
			{
				Vector3 offset = Vector3.zero;
				if (validUnits.Count > 1 && unitIdx != m_DrawRouteUnitIndex)
				{
					offset = validUnits[unitIdx].transform.position - drawTargetUnit.transform.position;
					offset.y = 0f;
				}

				int waitGroup = (altHeld && isFirstWaypoint)
					? validUnits[unitIdx].GetNextAutoWaitGroup()
					: 0;

				validUnits[unitIdx].EnqueueWaypoint(
					dest + offset,
					tier,
					null,
					RtsUnitMember.FacingArrowMode.TurnOverDistance,
					waitGroup,
					null,
					false,
					0f,
					null,
					_waitAtSegmentStart: altHeld && isFirstWaypoint);
			}
		}

		DestroyDrawRoutePreviewLine();
		m_DrawRoutePoints.Clear();
		m_DrawRouteUnitIndex = -1;
	}

	private void CancelDrawRoute()
	{
		m_IsDrawingRoute = false;
		m_DrawRouteUnitIndex = -1;
		m_DrawRoutePoints.Clear();
		DestroyDrawRoutePreviewLine();
	}

	private static List<Vector3> SimplifyLine(List<Vector3> _points, float _epsilon)
	{
		List<Vector3> result = new List<Vector3>(_points.Count);
		if (_points.Count == 0)
			return result;

		result.Add(_points[0]);
		DouglasPeuckerRecursive(_points, 0, _points.Count - 1, _epsilon, result);
		result.Add(_points[_points.Count - 1]);

		Vector3 lastDistinct = result[0];
		for (int i = result.Count - 1; i >= 1; i--)
		{
			if (Vector3.Distance(result[i], lastDistinct) < 0.1f)
				result.RemoveAt(i);
			else
				lastDistinct = result[i];
		}

		return result;
	}

	private static void DouglasPeuckerRecursive(List<Vector3> _points, int _start, int _end, float _epsilon, List<Vector3> _output)
	{
		if (_end <= _start + 1)
			return;

		float maxDistSq = 0f;
		int maxIndex = _start;

		Vector3 lineStart = _points[_start];
		Vector3 lineEnd = _points[_end];
		Vector3 lineDir = lineEnd - lineStart;
		float lineLenSq = lineDir.sqrMagnitude;

		if (lineLenSq < 1e-6f)
		{
			float midDistSq = 0f;
			int midIndex = _start;
			for (int i = _start + 1; i < _end; i++)
			{
				float d = (_points[i] - lineStart).sqrMagnitude;
				if (d > midDistSq)
				{
					midDistSq = d;
					midIndex = i;
				}
			}

			if (midDistSq > _epsilon * _epsilon)
			{
				DouglasPeuckerRecursive(_points, _start, midIndex, _epsilon, _output);
				_output.Add(_points[midIndex]);
				DouglasPeuckerRecursive(_points, midIndex, _end, _epsilon, _output);
			}
			return;
		}

		for (int i = _start + 1; i < _end; i++)
		{
			float t = Vector3.Dot(_points[i] - lineStart, lineDir) / lineLenSq;
			t = Mathf.Clamp01(t);
			Vector3 projection = lineStart + t * lineDir;
			float dSq = (_points[i] - projection).sqrMagnitude;
			if (dSq > maxDistSq)
			{
				maxDistSq = dSq;
				maxIndex = i;
			}
		}

		if (maxDistSq > _epsilon * _epsilon)
		{
			DouglasPeuckerRecursive(_points, _start, maxIndex, _epsilon, _output);
			_output.Add(_points[maxIndex]);
			DouglasPeuckerRecursive(_points, maxIndex, _end, _epsilon, _output);
		}
	}

	private void EnsureDrawRoutePreviewLine()
	{
		if (m_DrawRoutePreviewLine != null)
			return;

		GameObject previewGo = new GameObject("DrawRoutePreviewLine");
		m_DrawRoutePreviewLine = previewGo.AddComponent<LineRenderer>();
		m_DrawRoutePreviewLine.positionCount = 0;
		m_DrawRoutePreviewLine.useWorldSpace = true;
		m_DrawRoutePreviewLine.startWidth = 0.08f;
		m_DrawRoutePreviewLine.endWidth = 0.08f;
		m_DrawRoutePreviewLine.startColor = new Color(0.75f, 0.75f, 0.75f, 0.9f);
		m_DrawRoutePreviewLine.endColor = new Color(0.75f, 0.75f, 0.75f, 0.9f);

		if (s_DrawRoutePreviewMaterial == null)
			s_DrawRoutePreviewMaterial = new Material(Shader.Find("Sprites/Default"));
		m_DrawRoutePreviewLine.sharedMaterial = s_DrawRoutePreviewMaterial;
	}

	private void UpdateDrawRoutePreviewLine()
	{
		if (m_DrawRoutePreviewLine == null)
			return;

		if (m_DrawRoutePoints.Count < 2)
		{
			m_DrawRoutePreviewLine.positionCount = 0;
			return;
		}

		ApplyDrawRoutePreviewLineStyle();
		m_DrawRoutePreviewLine.positionCount = m_DrawRoutePoints.Count;
		for (int i = 0; i < m_DrawRoutePoints.Count; i++)
			m_DrawRoutePreviewLine.SetPosition(i, m_DrawRoutePoints[i] + Vector3.up * 0.04f);
	}

	private void ApplyDrawRoutePreviewLineStyle()
	{
		if (m_DrawRoutePreviewLine == null)
			return;

		Color color = new Color(0.75f, 0.75f, 0.75f, 0.9f);
		float width = 0.08f;
		if (m_DrawRouteUnitIndex >= 0 && m_DrawRouteUnitIndex < m_SelectedUnits.Count)
		{
			RtsUnitMember unit = m_SelectedUnits[m_DrawRouteUnitIndex];
			if (unit != null &&
			    unit.TryGetCurrentStance(out LocomotionStance stance) &&
			    stance == LocomotionStance.Crouch)
			{
				color = new Color(0.35f, 0.85f, 1f, 0.9f);
				width = 0.06f;
			}
		}

		m_DrawRoutePreviewLine.startWidth = width;
		m_DrawRoutePreviewLine.endWidth = width;
		m_DrawRoutePreviewLine.startColor = color;
		m_DrawRoutePreviewLine.endColor = color;
	}

	private void DestroyDrawRoutePreviewLine()
	{
		if (m_DrawRoutePreviewLine != null)
		{
			if (m_DrawRoutePreviewLine.gameObject != null)
				Destroy(m_DrawRoutePreviewLine.gameObject);
			m_DrawRoutePreviewLine = null;
		}
	}

	#endregion

	private void DrawArrowDeleteButtonIfAny()
	{
		if (!m_IsArrowDeleteButtonVisible)
			return;

		if (s_ArrowDeleteButtonGuiStyle == null)
		{
			s_ArrowDeleteButtonGuiStyle = new GUIStyle(GUI.skin.button)
			{
				fontSize = 14,
				fontStyle = FontStyle.Bold,
				alignment = TextAnchor.MiddleCenter
			};
			s_ArrowDeleteButtonGuiStyle.normal.textColor = Color.white;
		}

		if (GUI.Button(m_ArrowDeleteButtonScreenRect, "X", s_ArrowDeleteButtonGuiStyle))
		{
			RemoveHoveredFacingArrow();
			m_LeftMouseStartedOverUi = true;
		}
	}

	private Rect BuildWaitPointIconScreenRect(Vector3 _worldPosition, float _iconSize, out bool _isVisible)
	{
		_isVisible = false;
		if (m_SelectionCamera == null)
			return default;

		Vector3 iconWorld = _worldPosition + Vector3.up * c_WaitPointIconWorldYOffset;
		Vector3 screenPoint = m_SelectionCamera.WorldToScreenPoint(iconWorld);
		if (screenPoint.z <= 0f)
			return default;

		_isVisible = true;
		return new Rect(
			screenPoint.x - _iconSize * 0.5f,
			Screen.height - screenPoint.y - _iconSize * 0.5f + m_WaitPointIconScreenOffsetY,
			_iconSize,
			_iconSize);
	}

	private void DrawWaitPointIconsIfAny()
	{
		m_WaitPointIconScreenRects.Clear();
		m_WaitPointIconUnitIndices.Clear();
		m_WaitPointIconWaypointIndices.Clear();

		if (m_SelectionCamera == null || m_SelectedUnits.Count == 0)
			return;

		if (s_WaitPointIconGuiStyle == null)
		{
			s_WaitPointIconGuiStyle = new GUIStyle(GUI.skin.box)
			{
				fontSize = 13,
				fontStyle = FontStyle.Bold,
				alignment = TextAnchor.MiddleCenter
			};
			s_WaitPointIconGuiStyle.normal.textColor = Color.white;
		}

		float iconSize = m_WaitPointIconSize;
		for (int unitIndex = 0; unitIndex < m_SelectedUnits.Count; unitIndex++)
		{
			RtsUnitMember unit = m_SelectedUnits[unitIndex];
			if (unit == null)
				continue;

			m_WaitPointPickBuffer.Clear();
			unit.CollectWaitPointDescriptors(m_WaitPointPickBuffer);
			for (int i = 0; i < m_WaitPointPickBuffer.Count; i++)
			{
				RtsUnitMember.WaitPointDescriptor descriptor = m_WaitPointPickBuffer[i];
				Rect iconRect = BuildWaitPointIconScreenRect(descriptor.WorldPosition, iconSize, out bool isVisible);
				if (!isVisible)
					continue;

				m_WaitPointIconScreenRects.Add(iconRect);
				m_WaitPointIconUnitIndices.Add(unitIndex);
				m_WaitPointIconWaypointIndices.Add(descriptor.WaypointIndex);

				Color previousColor = GUI.backgroundColor;
				GUI.backgroundColor = new Color(0.85f, 0.55f, 0.15f, 0.95f);
				GUI.Box(iconRect, descriptor.WaitGroup.ToString(), s_WaitPointIconGuiStyle);
				GUI.backgroundColor = previousColor;
			}
		}
	}

	private bool IsPointerOverWaitPointIcon(out int _unitIndex, out int _waypointIndex)
	{
		_unitIndex = -1;
		_waypointIndex = -1;
		if (Mouse.current == null || m_SelectionCamera == null || m_SelectedUnits.Count == 0)
			return false;

		Vector2 mousePosition = Mouse.current.position.ReadValue();
		Vector2 guiMouse = new Vector2(mousePosition.x, Screen.height - mousePosition.y);
		float iconSize = m_WaitPointIconSize;
		float bestDistSqr = float.MaxValue;

		for (int unitIndex = 0; unitIndex < m_SelectedUnits.Count; unitIndex++)
		{
			RtsUnitMember unit = m_SelectedUnits[unitIndex];
			if (unit == null)
				continue;

			m_WaitPointPickBuffer.Clear();
			unit.CollectWaitPointDescriptors(m_WaitPointPickBuffer);
			for (int i = 0; i < m_WaitPointPickBuffer.Count; i++)
			{
				RtsUnitMember.WaitPointDescriptor descriptor = m_WaitPointPickBuffer[i];
				Rect iconRect = BuildWaitPointIconScreenRect(descriptor.WorldPosition, iconSize, out bool isVisible);
				if (!isVisible)
					continue;

				if (!iconRect.Contains(guiMouse))
					continue;

				float distSqr = (guiMouse - iconRect.center).sqrMagnitude;
				if (distSqr >= bestDistSqr)
					continue;

				bestDistSqr = distSqr;
				_unitIndex = unitIndex;
				_waypointIndex = descriptor.WaypointIndex;
			}
		}

		return _unitIndex >= 0;
	}

	private void CycleWaitPointIcon(int _unitIndex, int _waypointIndex)
	{
		if (_unitIndex < 0 || _unitIndex >= m_SelectedUnits.Count)
			return;

		RtsUnitMember unit = m_SelectedUnits[_unitIndex];
		unit?.TryCycleWaitGroupForWaypoint(_waypointIndex);
	}

	private void RemoveWaitPointIcon(int _unitIndex, int _waypointIndex)
	{
		if (_unitIndex < 0 || _unitIndex >= m_SelectedUnits.Count)
			return;

		RtsUnitMember unit = m_SelectedUnits[_unitIndex];
		unit?.TryRemoveWaitPointAtWaypoint(_waypointIndex);
	}

	private bool TryPlaceWaitPointFromRouteClick()
	{
		if (Mouse.current == null || m_SelectionCamera == null || m_SelectedUnits.Count == 0)
			return false;

		if (!TryResolveUnitIndexForWaitPlacement(out int unitIndex))
			return false;

		return TryPlaceWaitPointForUnit(unitIndex);
	}

	private bool TryPlaceWaitPointForRouteTarget(
		int _unitIndex,
		RouteEditTargetKind _targetKind,
		int _segmentIndex,
		int _vertexIndex,
		Vector3 _worldPoint)
	{
		return TryPlaceWaitPointForUnit(_unitIndex);
	}

	/// <summary>
	/// Alt: wait at route start (segment 0, t=0). Alt+Shift: wait at end of first leg / start of next segment.
	/// </summary>
	private bool TryPlaceWaitPointForUnit(int _unitIndex)
	{
		if (_unitIndex < 0 || _unitIndex >= m_SelectedUnits.Count)
			return false;

		RtsUnitMember unit = m_SelectedUnits[_unitIndex];
		if (unit == null || unit.WaypointCount == 0)
			return false;

		int waitGroup = unit.GetNextAutoWaitGroup();
		bool shiftHeld = IsShiftHeld();
		float segmentT = shiftHeld ? 1f : 0f;

		return unit.TrySetWaitAtRouteSegment(0, segmentT, waitGroup);
	}

	private bool TryResolveUnitIndexForWaitPlacement(out int _unitIndex)
	{
		_unitIndex = -1;

		if (m_IsHoveringPathSegment &&
		    m_HoveredUnitIndex >= 0 &&
		    m_HoveredUnitIndex < m_SelectedUnits.Count)
		{
			_unitIndex = m_HoveredUnitIndex;
			return true;
		}

		Vector2 mouseScreen = Mouse.current.position.ReadValue();

		if (TryPickRouteSegment(mouseScreen, out _unitIndex, out _, out _))
			return true;

		if (TryPickRouteVertex(mouseScreen, out _unitIndex, out _, out _))
			return true;

		return false;
	}

	private void ContinueSelectedRouteWaitGroup(int _waitGroup)
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		RouteMovementDebug.LogManager($"WAIT_CONTINUE_ALL group={_waitGroup}");
#endif
		IReadOnlyList<RtsUnitMember> instances = RtsUnitMember.Instances;
		for (int i = 0; i < instances.Count; i++)
		{
			RtsUnitMember unit = instances[i];
			if (unit == null || !unit.IsPlayerSelectable)
				continue;

			unit.TryContinueRouteWaitGroup(_waitGroup);
		}
	}

	private void UpdatePathHover()
	{
		UpdatePathInteractions();
	}

	private static float DistPointToSegmentSqr(Vector2 _p, Vector2 _a, Vector2 _b, out Vector2 _closest, out float _t)
	{
		Vector2 ab = _b - _a;
		float lenSqr = ab.sqrMagnitude;
		if (lenSqr < 0.0001f)
		{
			_closest = _a;
			_t = 0f;
			return (_p - _a).sqrMagnitude;
		}

		float t = Mathf.Clamp01(Vector2.Dot(_p - _a, ab) / lenSqr);
		_closest = _a + t * ab;
		_t = t;
		return (_p - _closest).sqrMagnitude;
	}

	private static Vector3 ClosestPointOnLineSegment(Vector3 _p, Vector3 _a, Vector3 _b)
	{
		Vector3 ab = _b - _a;
		float abSqr = ab.sqrMagnitude;
		if (abSqr < 1e-9f)
			return _a;

		float t = Mathf.Clamp01(Vector3.Dot(_p - _a, ab) / abSqr);
		return _a + ab * t;
	}

	private static Color GetFacingArrowColor(RtsUnitMember.FacingArrowMode _mode)
	{
		return _mode switch
		{
			RtsUnitMember.FacingArrowMode.HoldToEnd => new Color(0.2f, 0.7f, 1f, 0.95f),
			RtsUnitMember.FacingArrowMode.LookAtPoint => new Color(0.3f, 0.95f, 0.3f, 0.95f),
			_ => new Color(1f, 0.85f, 0.2f, 0.95f),
		};
	}

	private void HandleRightMouseCommand()
	{
		if (Mouse.current == null || m_SelectionCamera == null)
			return;

		if (m_IsDrawingRoute)
			return;

		if (m_IsEditingWaypointFacing)
		{
			if (m_IsMenuDrivenFacingEdit)
			{
				if (Keyboard.current != null &&
				    Keyboard.current.fKey.wasPressedThisFrame)
				{
					CancelWaypointFacingEdit();
					m_FKeyConsumedThisFrame = true;
					return;
				}

				if (Mouse.current.rightButton.wasPressedThisFrame)
				{
					CancelWaypointFacingEdit();
					return;
				}

				if (m_SelectedUnits.Count > 0)
					UpdateWaypointFacingEdit();
				return;
			}

			if (!Mouse.current.rightButton.isPressed)
				EndWaypointFacingEdit();
			else if (m_SelectedUnits.Count > 0)
				UpdateWaypointFacingEdit();
			return;
		}

		if (m_IsRouteMenuPending)
		{
			UpdatePendingRouteMenuGesture();
			return;
		}

		if (Mouse.current.rightButton.wasReleasedThisFrame && m_IsPreviewingMove)
		{
			HandleRightMouseUp();
			return;
		}

		if (m_SelectedUnits.Count == 0)
		{
			if (m_IsPreviewingMove || m_PreviewPending || m_IsAwaitingDoubleClick)
				CancelMovePreview();

			if (m_SelectedVehicle != null)
				HandleSelectedVehicleRightMouse();
			return;
		}

		RouteInteractionMenuController routeMenu = RouteInteractionMenuController.Instance;
		if (routeMenu != null && routeMenu.IsVisible)
		{
			Vector2 menuMouse = Mouse.current.position.ReadValue();
			if (routeMenu.IsScreenPointOverMenu(menuMouse))
				return;
		}

		if (VehicleInteractionMenuController.Instance != null &&
		    VehicleInteractionMenuController.Instance.IsVisible &&
		    VehicleInteractionMenuController.Instance.IsScreenPointOverMenu(Mouse.current.position.ReadValue()))
			return;

		if (IsPointerOverUi())
			return;

		bool wasPressed = Mouse.current.rightButton.wasPressedThisFrame;
		bool wasReleased = Mouse.current.rightButton.wasReleasedThisFrame;

		if (wasPressed)
			HandleRightMouseDown();

		if (wasReleased)
			HandleRightMouseUp();

		if (m_IsPreviewingMove && Mouse.current.rightButton.isPressed)
		{
			bool handledFormationScroll = HandleFormationScroll();

			if (TryYieldMovePreviewToPathInteraction())
				return;

			if (IsPathInteractionBlockingMovePreview() && !handledFormationScroll)
				return;

			if (CanPreviewMoveFacing())
			{
				Vector2 mousePos = Mouse.current.position.ReadValue();
				float facingDragThreshold = GetMoveFacingDragThresholdPixels();
				bool movedPastThreshold = (mousePos - m_RmbDownMousePos).magnitude >= facingDragThreshold;
				bool coverDragPotential = false;
				if (m_CoverDragCapable && !IsCoverGestureSuppressedByQueueModifiers())
				{
					if (m_CoverGestureLocked)
					{
						coverDragPotential = true;
					}
					else if (movedPastThreshold &&
					         TryResolveGroundClickPoint(mousePos, out Vector3 dragPoint))
					{
						Vector3 dragDelta = dragPoint - m_CoverDragAnchor;
						dragDelta.y = 0f;
						float radius = Mathf.Max(m_CoverClickRadius, dragDelta.magnitude);
						coverDragPotential = HasCoverCandidateInDragRadius(dragPoint, radius);
					}
				}

				if (coverDragPotential && m_IsQuickRotateFacing)
					ExitMoveFacingMode();

				if (!m_IsQuickRotateFacing && movedPastThreshold && !coverDragPotential)
					EnterQuickRotateMode();

				if (m_IsQuickRotateFacing)
				{
					UpdateQuickRotateMode();
					return;
				}
			}

			if (m_IsInPlaceFacingPreview)
				return;

			if (m_IsQuickRotateFacing)
				ExitMoveFacingMode();

			UpdateMovePreview();
		}
	}

	private bool IsPathInteractionBlockingMovePreview()
	{
		if (m_IsDraggingRoute || m_IsRouteEditMode)
			return true;
		if (m_HoveredArrowUnitIndex >= 0)
			return true;
		if (m_IsHoveringPathSegment)
			return true;
		return false;
	}

	private bool TryYieldMovePreviewToPathInteraction()
	{
		if (!m_IsPreviewingMove || m_IsQuickRotateFacing || IsAltHeld())
			return false;

		if (m_IsHoveringPathSegment &&
		    m_HoveredUnitIndex >= 0 &&
		    Time.unscaledTime - m_PathHoverStartTime >= m_PathHoverDelay)
		{
			// RMB click/drag on segment is handled by route menu pending gesture.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			TraceInput(
				"CANCEL_PATH_HOVER",
				$"unitIndex={m_HoveredUnitIndex} segment={m_HoveredSegmentIndex}");
#endif
			CancelMovePreview();
			return true;
		}

		return false;
	}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
	private static string ModifiersDebug()
	{
		return
			$"shift={(IsShiftHeld() ? 1 : 0)} alt={(IsAltHeld() ? 1 : 0)} " +
			$"ctrl={(IsCtrlPressed() ? 1 : 0)} ctrlShift={(IsCtrlShiftHeld() ? 1 : 0)}";
	}

	private void TraceInput(string _event, string _detail = null)
	{
		if (!MovementTrace.ShouldWrite(UnitActionLog.RouteInput))
			return;
		string suffix = string.IsNullOrEmpty(_detail) ? string.Empty : " " + _detail;
		MovementTrace.LogManager(
			UnitActionLog.RouteInput,
			$"INPUT {_event}{suffix} {ModifiersDebug()} " +
			$"shiftLatch={(m_PreviewShiftEnqueueLatched ? 1 : 0)} " +
			$"planLatch={(m_PreviewPlanLatched ? 1 : 0)} " +
			$"ctrlFormationLatch={(m_PreviewCtrlFormationFacingLatched ? 1 : 0)} " +
			$"preview={(m_IsPreviewingMove ? 1 : 0)} awaitingDouble={(m_IsAwaitingDoubleClick ? 1 : 0)}");
	}
#endif

	private static bool IsShiftHeld()
	{
		return Keyboard.current != null &&
		       (Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed);
	}

	private static bool IsAltHeld()
	{
		return Keyboard.current != null &&
		       (Keyboard.current.leftAltKey.isPressed || Keyboard.current.rightAltKey.isPressed);
	}


	private void HandleRightMouseDown()
	{
		Vector2 mousePosition = Mouse.current.position.ReadValue();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		TraceInput("RMB_DOWN", $"mouse={mousePosition.ToString("F0")}");
#endif
		if (SquadContextMenuController.IsVisible)
		{
			if (SquadContextMenuController.IsScreenPointOverMenu(mousePosition))
				return;

			SquadContextMenuController.Hide();
			return;
		}

		FallenUnitInteractionMenuController menu = FallenUnitInteractionMenuController.Instance;
		if (menu != null && menu.IsVisible && menu.IsScreenPointOverMenu(mousePosition))
			return;

		RouteInteractionMenuController routeMenu = RouteInteractionMenuController.Instance;
		if (routeMenu != null && routeMenu.IsVisible && routeMenu.IsScreenPointOverMenu(mousePosition))
			return;

		if (VehicleInteractionMenuController.Instance != null &&
		    VehicleInteractionMenuController.Instance.IsScreenPointOverMenu(mousePosition))
			return;

		if (IsPointerOverWaitPointIcon(out int waitUnitIndex, out int waitWaypointIndex))
		{
			RemoveWaitPointIcon(waitUnitIndex, waitWaypointIndex);
			return;
		}

		if (m_IsAwaitingDoubleClick)
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			TraceInput(
				"DOUBLE_CLICK_PROMOTE",
				$"prevOffsets={m_PreviewOffsets?.Count ?? 0} prevCenter={m_PreviewCenterPoint} " +
				$"prevTier={m_PreviewMoveTier}");
#endif
			if (TryPromoteAwaitingDoubleClick(mousePosition))
				return;

			// A second click on another point starts a fresh Walk sequence.
			StopPendingWalkCoroutine();
			m_IsAwaitingDoubleClick = false;
			ResetClickSequence();
		}

		if (m_IsDraggingRoute)
			return;

		if (m_HoveredArrowUnitIndex >= 0)
			return;

		Ray ray = m_SelectionCamera.ScreenPointToRay(mousePosition);

		if (TryHandleVehicleContextMenu(ray, mousePosition))
			return;

		bool hasUnitHit = TryRaycastAnyUnit(ray, out RaycastHit unitHit);
		RtsUnitMember clickedUnit = hasUnitHit
			? unitHit.collider.GetComponentInParent<RtsUnitMember>()
			: null;
		bool clickedSelectedUnit = clickedUnit != null && m_SelectedUnits.Contains(clickedUnit);

		if (clickedUnit != null && IsEnemyUnit(clickedUnit))
		{
			Transform targetTransform = clickedUnit.transform;
			if (m_PriorityTargetTransform == targetTransform)
				ClearPriorityTarget();
			else if (UnitConsciousness.IsTargetableTarget(targetTransform))
				SetPriorityTarget(targetTransform);
			return;
		}

		if (!hasUnitHit)
		{
			if (Physics.Raycast(ray, out RaycastHit targetHit, 2000f, m_SelectionRaycastMask, QueryTriggerInteraction.Collide))
			{
				ShootingRangeTarget rangeTarget = targetHit.collider.GetComponentInParent<ShootingRangeTarget>();
				if (rangeTarget != null && rangeTarget.IsAvailableForTargeting)
				{
					Transform targetTransform = rangeTarget.transform;
					if (m_PriorityTargetTransform == targetTransform)
						ClearPriorityTarget();
					else
						SetPriorityTarget(targetTransform);
					return;
				}
			}
		}

		if (!IsAltHeld() && m_IsHoveringPathSegment && m_SelectedUnits.Count > 0 && !clickedSelectedUnit)
		{
			BeginPendingRouteMenu(m_HoveredUnitIndex, m_HoveredSegmentIndex, m_HoveredSegmentWorldPoint, mousePosition);
			return;
		}

		if (m_IsRouteEditMode)
		{
			return;
		}

		Vector3? unitForcedGroundPoint = null;

		if (hasUnitHit)
		{
			if (TryShowCarryReleaseMenu(unitHit, mousePosition))
				return;

			if (TryShowFallenUnitInteractionMenu(ray, unitHit, mousePosition))
				return;

			if (TryShowSelectedUnitFirstAidMenu(clickedUnit, mousePosition))
				return;

			if (clickedUnit != null && m_SelectedUnits.Contains(clickedUnit))
			{
				float distToUnitCenter = new Vector3(
					unitHit.point.x - clickedUnit.transform.position.x,
					0f,
					unitHit.point.z - clickedUnit.transform.position.z).magnitude;
				if (distToUnitCenter < 0.3f)
				{
					List<RtsUnitMember> unitsForPoint = GetValidSelectedUnits();
					if (unitsForPoint.Count >= 2)
					{
						Vector3 avg = Vector3.zero;
						for (int i = 0; i < unitsForPoint.Count; i++)
							avg += unitsForPoint[i].transform.position;
						avg /= unitsForPoint.Count;
						avg.y = 0f;
						unitForcedGroundPoint = avg;
					}
					else
					{
						Vector3 pos = clickedUnit.transform.position;
						pos.y = 0f;
						unitForcedGroundPoint = pos;
					}
				}
			}
		}

		FallenUnitInteractionMenuController.Instance?.HideImmediate();

		Vector3 hitPoint;
		bool hasGroundHit = Physics.Raycast(
			ray,
			out RaycastHit hit,
			2000f,
			m_CommandGroundMask,
			QueryTriggerInteraction.Ignore);
		if (unitForcedGroundPoint.HasValue)
			hitPoint = unitForcedGroundPoint.Value;
		else if (!hasGroundHit)
		{
			return;
		}
		else
			hitPoint = hit.point;

		HandleReadyGroundMoveClick(
			hitPoint,
			mousePosition,
			unitForcedGroundPoint.HasValue);
	}

	private bool TryPromoteAwaitingDoubleClick(Vector2 _mouseDownScreen)
	{
		if (!m_ClickSequenceHasAnchor)
		{
			PromotePreviewToTier(UnitClickToMove.MoveTier.Run, _mouseDownScreen, _isSecondClick: true);
			return true;
		}

		if (GetValidSelectedUnits().Count != m_ClickSequenceUnitCount)
			return false;

		if (!TryResolveGroundClickPoint(_mouseDownScreen, out Vector3 point))
		{
			PromotePreviewToTier(UnitClickToMove.MoveTier.Run, _mouseDownScreen, _isSecondClick: true);
			return true;
		}

		if (!MoveClickTierPolicy.IsSamePoint(point, m_ClickSequenceAnchor))
			return false;
		if (!AreClickSequenceDestinationsConsistent())
			return false;

		UnitClickToMove.MoveTier tier = IsSprintModifierHeld()
			? UnitClickToMove.MoveTier.Sprint
			: UnitClickToMove.MoveTier.Run;
		PromotePreviewToTier(tier, _mouseDownScreen, _isSecondClick: true);
		return true;
	}

	private void PromotePreviewToTier(
		UnitClickToMove.MoveTier _tier,
		Vector2 _mouseDownScreen,
		bool _isSecondClick)
	{
		StopPendingWalkCoroutine();
		m_IsAwaitingDoubleClick = false;
		m_PreviewMoveTier = _tier;
		m_IsPreviewingMove = true;
		m_PreviewCancelled = false;
		m_HasMoveFacingSet = false;
		m_IsQuickRotateFacing = false;
		m_PreviewShiftEnqueueLatched |= IsShiftHeld();
		m_RmbDownMousePos = _mouseDownScreen;
		m_LastRightClickTime = -1f;

		BeginMovePreviewForUnits();
		ApplyPreviewPathLines();

		m_ClickSequenceTier = ToClickPolicyTier(_tier);
		if (_isSecondClick)
			m_ClickSequenceSecondTime = Time.unscaledTime;
	}

	private void HandleReadyGroundMoveClick(
		Vector3 _hitPoint,
		Vector2 _mouseDownScreen,
		bool _rmbStartedOnSelectedUnit)
	{
		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		if (validUnits.Count == 0)
			return;

		bool modifier = IsSprintModifierHeld();
		bool hasSequence = m_ClickSequenceHasAnchor;
		bool unitCountMatches = hasSequence && validUnits.Count == m_ClickSequenceUnitCount;
		bool samePoint = hasSequence &&
		                 MoveClickTierPolicy.IsSamePoint(_hitPoint, m_ClickSequenceAnchor) &&
		                 AreClickSequenceDestinationsConsistent();
		bool tripleWindow = IsTripleClickWindow();

		var input = new MoveClickTierInput
		{
			HasSequence = hasSequence,
			CurrentTier = m_ClickSequenceTier,
			IsSecondClickWindow = false,
			IsTripleClickWindow = tripleWindow,
			SamePoint = samePoint,
			UnitCountMatches = unitCountMatches,
			SprintModifierHeld = modifier,
		};

		MoveClickDecision decision = MoveClickTierPolicy.Resolve(in input);

		if (decision == MoveClickDecision.PromoteToSprint)
		{
			bool reuseSequence = hasSequence && samePoint && unitCountMatches;
			if (m_IsPreviewingMove && reuseSequence)
			{
				PromotePreviewToTier(UnitClickToMove.MoveTier.Sprint, _mouseDownScreen, _isSecondClick: false);
				return;
			}

			Vector3 center = reuseSequence ? m_ClickSequenceAnchor : _hitPoint;
			List<Vector3> offsets = reuseSequence ? m_ClickSequenceOffsets : null;
			StartMovePreview(
				center,
				_mouseDownScreen,
				!reuseSequence && _rmbStartedOnSelectedUnit,
				UnitClickToMove.MoveTier.Sprint,
				offsets);
			BeginClickSequence(
				m_PreviewCenterPoint,
				validUnits.Count,
				MoveClickTier.Sprint,
				_preserveSecondTime: reuseSequence && !modifier);
			return;
		}

		if (decision == MoveClickDecision.KeepSprint)
			return;

		ResetClickSequence();
		UnitClickToMove.MoveTier tier = modifier
			? UnitClickToMove.MoveTier.Sprint
			: UnitClickToMove.MoveTier.Walk;
		StartMovePreview(_hitPoint, _mouseDownScreen, _rmbStartedOnSelectedUnit, tier);
		BeginClickSequence(m_PreviewCenterPoint, validUnits.Count, ToClickPolicyTier(tier));
	}

	private bool TryResolveGroundClickPoint(Vector2 _screenPoint, out Vector3 _point)
	{
		_point = default;
		if (m_SelectionCamera == null)
			return false;

		Ray ray = m_SelectionCamera.ScreenPointToRay(_screenPoint);
		if (Physics.Raycast(
			    ray,
			    out RaycastHit hit,
			    2000f,
			    m_CommandGroundMask,
			    QueryTriggerInteraction.Ignore))
		{
			_point = hit.point;
			return true;
		}

		return false;
	}

	private bool TryResolveCoverSearchCenter(
		Vector2 _screenPoint,
		Vector3 _groundPoint,
		out Vector3 _center,
		out CoverPlanIntent _intent)
	{
		_center = _groundPoint;
		_intent = default;
		if (m_SelectionCamera == null)
			return false;
		bool hasCoverServices = TryGetCoverServices(out _, out CoverSlotService slots, out _);
		Ray ray = m_SelectionCamera.ScreenPointToRay(_screenPoint);
		float groundDistance = Vector3.Distance(m_SelectionCamera.transform.position, _groundPoint);
		int count = Physics.RaycastNonAlloc(
			ray,
			m_CoverCommandHits,
			500f,
			c_CoverCommandRayMask,
			QueryTriggerInteraction.Ignore);
		float bestDistance = float.MaxValue;
		RaycastHit bestHit = default;
		bool found = false;
		int limit = Mathf.Min(count, m_CoverCommandHits.Length);
		for (int i = 0; i < limit; i++)
		{
			RaycastHit hit = m_CoverCommandHits[i];
			Collider collider = hit.collider;
			if (collider == null || collider.isTrigger)
				continue;
			if (PhysicsCoverGeometrySource.IsCharacterOrVehicle(collider))
				continue;
			if (hit.distance >= bestDistance)
				continue;
			bestDistance = hit.distance;
			bestHit = hit;
			found = true;
		}

		if (found && bestDistance <= groundDistance + 0.05f)
		{
			_center = bestHit.point;
			_center.y = 0f;
			if (hasCoverServices && slots != null)
				slots.TryResolveOpeningIntent(bestHit.point, bestHit.normal, bestHit.collider, out _intent);
			return true;
		}

		if (hasCoverServices &&
		    slots != null &&
		    slots.TrySnapToCoverFootprint(_groundPoint, CoverSystemSettings.HoverFootprintSnapRadius, out Vector3 snapped))
		{
			_center = snapped;
			_center.y = 0f;
			return true;
		}

		return false;
	}

	private bool IsSprintModifierHeld()
	{
		return Keyboard.current != null && Keyboard.current[m_SprintModifierKey].isPressed;
	}

	private bool IsTripleClickWindow()
	{
		return m_ClickSequenceHasAnchor &&
		       m_ClickSequenceSecondTime >= 0f &&
		       Time.unscaledTime - m_ClickSequenceSecondTime <= m_TripleRightClickSeconds;
	}

	private void BeginClickSequence(
		Vector3 _center,
		int _unitCount,
		MoveClickTier _tier,
		bool _preserveSecondTime = false)
	{
		m_ClickSequenceHasAnchor = true;
		m_ClickSequenceAnchor = _center;
		m_ClickSequenceUnitCount = _unitCount;
		m_ClickSequenceTier = _tier;
		if (!_preserveSecondTime)
			m_ClickSequenceSecondTime = -1f;
		CacheClickSequenceFromPreview(_center);
	}

	private void UpdateClickSequenceAfterCommit(
		Vector3 _center,
		List<Vector3> _offsets,
		UnitClickToMove.MoveTier _tier)
	{
		bool sameAnchor = m_ClickSequenceHasAnchor &&
		                  MoveClickTierPolicy.IsSamePoint(_center, m_ClickSequenceAnchor);
		if (!sameAnchor)
		{
			ResetClickSequence();
			m_ClickSequenceHasAnchor = true;
			m_ClickSequenceAnchor = _center;
		}

		m_ClickSequenceTier = ToClickPolicyTier(_tier);
		m_ClickSequenceUnitCount = GetValidSelectedUnits().Count;
		m_ClickSequenceAnchor = _center;
		m_ClickSequenceOffsets = _offsets != null ? new List<Vector3>(_offsets) : null;
		m_ClickSequenceDestinations = BuildClickSequenceDestinations(_center, m_ClickSequenceOffsets);

		if (_tier == UnitClickToMove.MoveTier.Walk)
			m_ClickSequenceSecondTime = -1f;
		else if (_tier == UnitClickToMove.MoveTier.Run && m_ClickSequenceSecondTime < 0f)
			m_ClickSequenceSecondTime = Time.unscaledTime;
	}

	private void CacheClickSequenceFromPreview(Vector3 _center)
	{
		m_ClickSequenceOffsets = m_PreviewOffsets != null
			? new List<Vector3>(m_PreviewOffsets)
			: null;
		m_ClickSequenceDestinations = BuildClickSequenceDestinations(_center, m_ClickSequenceOffsets);
	}

	private List<Vector3> BuildClickSequenceDestinations(Vector3 _center, List<Vector3> _offsets)
	{
		if (_offsets == null || _offsets.Count == 0)
			return null;

		var destinations = new List<Vector3>(_offsets.Count);
		for (int i = 0; i < _offsets.Count; i++)
			destinations.Add(ResolveFormationDestination(_center, _offsets[i]));
		return destinations;
	}

	private bool AreClickSequenceDestinationsConsistent()
	{
		if (m_ClickSequenceDestinations == null || m_ClickSequenceOffsets == null)
			return true;

		List<Vector3> candidate =
			BuildClickSequenceDestinations(m_ClickSequenceAnchor, m_ClickSequenceOffsets);
		return MoveClickTierPolicy.AreDestinationsNear(m_ClickSequenceDestinations, candidate);
	}

	private void ResetClickSequence()
	{
		m_ClickSequenceTier = MoveClickTier.None;
		m_ClickSequenceHasAnchor = false;
		m_ClickSequenceAnchor = default;
		m_ClickSequenceSecondTime = -1f;
		m_ClickSequenceUnitCount = 0;
		m_ClickSequenceOffsets = null;
		m_ClickSequenceDestinations = null;
	}

	private static MoveClickTier ToClickPolicyTier(UnitClickToMove.MoveTier _tier)
	{
		switch (_tier)
		{
			case UnitClickToMove.MoveTier.Run:
				return MoveClickTier.Run;
			case UnitClickToMove.MoveTier.Sprint:
				return MoveClickTier.Sprint;
			case UnitClickToMove.MoveTier.Walk:
				return MoveClickTier.Walk;
			default:
				return MoveClickTier.None;
		}
	}

	private void BeginAwaitingDoubleClickForRun()
	{
		m_IsAwaitingDoubleClick = true;
		StopPendingWalkCoroutine();
		m_PendingWalkCoroutine = StartCoroutine(PendingWalkAfterDelay());
	}

	private IEnumerator PendingWalkAfterDelay()
	{
		yield return new WaitForSecondsRealtime(m_DoubleRightClickSeconds);
		m_PendingWalkCoroutine = null;

		if (!m_IsAwaitingDoubleClick)
			yield break;

		m_IsAwaitingDoubleClick = false;
		CommitMovePreviewOrder();
	}

	private void StopPendingWalkCoroutine()
	{
		if (m_PendingWalkCoroutine == null)
			return;

		StopCoroutine(m_PendingWalkCoroutine);
		m_PendingWalkCoroutine = null;
	}

	private void CommitMovePreviewOrder()
	{
		List<Vector3> offsets = m_PreviewOffsets;
		Vector3 center = m_PreviewCenterPoint;
		if (offsets == null || offsets.Count == 0)
		{
			ClearPreviewMarkers();
			return;
		}

		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		for (int i = 0; i < validUnits.Count; i++)
			validUnits[i]?.ClearQueuedArrivalStance();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		TraceInput(
			"COMMIT_PREVIEW",
			$"units={validUnits.Count} center={center} offsets={offsets.Count} tier={m_PreviewMoveTier}");
#endif
		bool isGroup = validUnits.Count >= 2;
		bool hasGroupFormationFacing = isGroup
		                                 && (m_PreviewFormationForwardOverride.HasValue || m_HasFormationFacingSet);
		bool isGroupCtrlFormationSector = isGroup
		                                  && hasGroupFormationFacing
		                                  && IsPreviewCtrlFormationFacingActive();

		FormationLayoutUtility.FormationBuildResult rebuiltFormation = default;
		bool hasRebuiltFormation = false;
		if (isGroup && hasGroupFormationFacing)
		{
			rebuiltFormation =
				BuildFormationLayout(validUnits, center, m_PreviewFormationForwardOverride, _forceRebuildBindings: true);
			offsets = rebuiltFormation.Offsets;
			m_PreviewOffsets = offsets;
			hasRebuiltFormation = true;
		}
		else if (isGroup && (!m_GroupMovePreview.IsBuilt || m_GroupMovePreview.UnitCount != validUnits.Count))
		{
			rebuiltFormation = BuildFormationLayout(validUnits, center, m_PreviewFormationForwardOverride);
			offsets = rebuiltFormation.Offsets;
			m_PreviewOffsets = offsets;
		}

		if (isGroup && m_GroupMovePreview.IsBuilt && !m_GroupMovePreview.AreAllSlotsResolved())
		{
			ShowTransientMessage("Формация недоступна: часть точек вне NavMesh");
			ClearPreviewMarkers();
			return;
		}

		bool shiftEnqueue = m_PreviewShiftEnqueueLatched;
		bool planEnqueue = m_PreviewPlanLatched || IsAltHeld();
		bool useCoverPlan = m_CoverPlanActive && !shiftEnqueue && !planEnqueue && !m_IsInPlaceFacingPreview;
		if (useCoverPlan && validUnits.Count > 0)
			RefreshCoverPlan(validUnits, m_CoverClickPoint, m_CoverApproachPoint, m_CoverSearchRadius, m_CoverPlanIntent);
		if (useCoverPlan && m_CoverPlanAssignments != null && m_CoverWorld != null)
			m_CoverPlanAssignments.CommitPreview(m_CoverResults, m_CoverWorld.GeometryVersion, Time.time);
		else if (!useCoverPlan && !m_IsInPlaceFacingPreview)
			ReleaseCoverAssignmentsForUnits(validUnits);

		List<Vector3> resolvedDestinations = null;
		if (useCoverPlan && m_CoverDestinations.Count == validUnits.Count)
			resolvedDestinations = new List<Vector3>(m_CoverDestinations);
		else if (isGroup && m_GroupMovePreview.IsBuilt && m_GroupMovePreview.UnitCount == validUnits.Count)
			resolvedDestinations = new List<Vector3>(m_GroupMovePreview.SlotWorldDestinations);

		bool allowArrivalFormationFacing = hasRebuiltFormation
		                                   && rebuiltFormation.FacingAngles != null
		                                   && rebuiltFormation.FacingAngles.Count > 0;

		bool useMoveFacing = (m_HasMoveFacingSet || m_IsQuickRotateFacing)
		                     && (!isGroup || m_IsInPlaceFacingPreview);
		RtsUnitMember.FacingArrowMode? facingMode = useMoveFacing
			? (IsPreviewCtrlFormationFacingActive()
				? RtsUnitMember.FacingArrowMode.HoldToEnd
				: RtsUnitMember.FacingArrowMode.TurnOverDistance)
			: null;
		List<float> facingAngles = useMoveFacing ? m_PreviewFacingAngles : null;
		if (!useMoveFacing && useCoverPlan && m_CoverPlanHasAssignment &&
		    m_CoverFacingAngles.Count == validUnits.Count)
		{
			facingAngles = new List<float>(m_CoverFacingAngles);
			if (!facingMode.HasValue)
				facingMode = RtsUnitMember.FacingArrowMode.TurnOnArrival;
		}
		List<float> formationFacingAngles = allowArrivalFormationFacing
			? new List<float>(rebuiltFormation.FacingAngles)
			: null;

		Vector3? formationForwardOverride = m_PreviewFormationForwardOverride;
		UnitClickToMove.MoveTier moveTier = m_PreviewMoveTier;
		bool startedOnSelectedUnit = m_RmbStartedOnSelectedUnit;

		if (shiftEnqueue && hasGroupFormationFacing && IsPreviewCtrlFormationFacingActive())
			isGroupCtrlFormationSector = true;

		float? formationCtrlBaseYaw = isGroupCtrlFormationSector
			? ResolveFormationCtrlBaseYaw(formationForwardOverride, m_PreviewFormationManualFacingAngle)
			: null;

		if (isGroupCtrlFormationSector && formationCtrlBaseYaw.HasValue)
		{
			facingAngles = BuildUniformFacingAngles(validUnits.Count, formationCtrlBaseYaw.Value);
			facingMode = RtsUnitMember.FacingArrowMode.HoldToEnd;
		}

		if (isGroup && isGroupCtrlFormationSector
		    && ShouldForceWalkForGroupFormationFacing(validUnits)
		    && moveTier != UnitClickToMove.MoveTier.Run && moveTier != UnitClickToMove.MoveTier.Sprint)
			moveTier = UnitClickToMove.MoveTier.Walk;

		m_LastWalkCenter = center;
		m_LastWalkOffsets = new List<Vector3>(offsets);

		ClearNotReadyFormationFacingForUnits(validUnits);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		TraceInput(
			"COMMIT_BRANCH",
			$"shiftEnqueue={(shiftEnqueue ? 1 : 0)} planEnqueue={(planEnqueue ? 1 : 0)} " +
			$"isGroup={(isGroup ? 1 : 0)} tier={moveTier} facingMode={facingMode} " +
			$"facingAngles={facingAngles?.Count ?? 0} formationFacing={formationFacingAngles?.Count ?? 0} " +
			$"groupCtrlFacing={(isGroupCtrlFormationSector ? 1 : 0)}");
#endif

		GroupMoveOrder? groupOrder = BuildGroupMoveOrderForCommit(
			validUnits,
			center,
			moveTier,
			formationForwardOverride);

		ExecuteWalkOrder(
			offsets,
			center,
			facingAngles,
			planEnqueue ? -1 : 0,
			facingMode,
			formationFacingAngles,
			moveTier,
			startedOnSelectedUnit,
			formationForwardOverride,
			isGroupCtrlFormationSector,
			formationCtrlBaseYaw,
			allowArrivalFormationFacing,
			shiftEnqueue || planEnqueue,
			resolvedDestinations,
			groupOrder);

		if (useCoverPlan && m_CoverPlanHasAssignment)
		{
			for (int i = 0; i < validUnits.Count && i < m_CoverResults.Count; i++)
			{
				RtsUnitMember unit = validUnits[i];
				if (unit == null || !m_CoverResults[i].HasSlot)
					continue;
				unit.QueueArrivalStance(ToLocomotionStance(m_CoverResults[i].Slot.Peek.Stance));
			}
		}

		if (isGroup && !shiftEnqueue && !planEnqueue && !m_IsInPlaceFacingPreview && m_GroupMovePreview.IsBuilt)
		{
			bool anyActiveRoute = false;
			for (int i = 0; i < validUnits.Count; i++)
			{
				RtsUnitMember unit = validUnits[i];
				if (unit != null && (unit.HasGroupMoveTarget || unit.HasActiveDestination || unit.WaypointCount > 0))
				{
					anyActiveRoute = true;
					break;
				}
			}

			if (anyActiveRoute)
			{
				Vector3 sessionForward = FormationLayoutUtility.ResolveFormationForward(
					validUnits,
					center,
					m_PreviewFormationForwardOverride.HasValue ? m_PreviewFormationForwardOverride : (Vector3?)null);
				int frontage = m_GroupMovePreview.EffectiveFrontage > 0
					? m_GroupMovePreview.EffectiveFrontage
					: GroupFormationLayout.ResolveCompactFrontage(validUnits.Count);
				StartGroupMoveSession(
					validUnits,
					center,
					sessionForward,
					frontage,
					m_GroupMovePreview.Spacing,
					moveTier,
					m_GroupMovePreview.LocalOffsets,
					resolvedDestinations ?? m_GroupMovePreview.SlotWorldDestinations,
					groupOrder);
			}
		}

		UpdateClickSequenceAfterCommit(center, offsets, moveTier);
		ClearPreviewMarkers(_clearFormationFacing: false);
	}

	private void StartMovePreview(
		Vector3 _centerPoint,
		Vector2 _mouseDownScreen,
		bool _rmbStartedOnSelectedUnit,
		UnitClickToMove.MoveTier _moveTier,
		List<Vector3> _prebuiltOffsets = null)
	{
		StopPendingWalkCoroutine();
		m_IsAwaitingDoubleClick = false;
		ClearPreviewMarkers(_clearFormationFacing: false);

		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		if (validUnits.Count == 0)
			return;

		if (_rmbStartedOnSelectedUnit && validUnits.Count >= 2)
		{
			for (int i = 0; i < validUnits.Count; i++)
				validUnits[i]?.TryFinalizeIdleNearDestination();
		}

		m_PreviewPending = false;
		m_PreviewCancelled = false;
		m_HasMoveFacingSet = false;
		m_HasFormationFacingSet = false;
		m_PreviewCtrlFormationFacingLatched = IsCtrlPressed();
		m_PreviewShiftEnqueueLatched = IsShiftHeld();
		m_PreviewPlanLatched = IsAltHeld();
		m_PreviewFormationForwardOverride = null;
		m_PreviewGroupFormationFacingMode = GroupFormationFacingMode.TurnOnArrival;
		m_PreviewFormationManualFacingAngle = 0f;
		m_PreviewFormationManualLookPoint = null;
		m_PreviewMoveTier = _moveTier;
		m_RmbStartedOnSelectedUnit = _rmbStartedOnSelectedUnit;
		m_IsPreviewingMove = true;
		m_PreviewCenterPoint = _centerPoint;
		m_RmbDownMousePos = _mouseDownScreen;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		TraceInput(
			"PREVIEW_START",
			$"units={validUnits.Count} center={_centerPoint} tier={_moveTier} " +
			$"startedOnSelected={(_rmbStartedOnSelectedUnit ? 1 : 0)}");
#endif

		if (validUnits.Count >= 2 && m_CurrentFormationSpacing <= 0f)
			m_CurrentFormationSpacing = m_FormationLineSpacing;

		if (_prebuiltOffsets != null && _prebuiltOffsets.Count > 0)
		{
			m_PreviewOffsets = new List<Vector3>(_prebuiltOffsets);
			if (validUnits.Count >= 2)
				BuildFormationLayout(validUnits, _centerPoint, null, _forceRebuildBindings: true);
		}
		else if (validUnits.Count == 1)
		{
			m_GroupMovePreview.Reset();
			m_PreviewOffsets = new List<Vector3> { Vector3.zero };
		}
		else if (_rmbStartedOnSelectedUnit && IsGroupIdleForInPlaceFacing(validUnits))
		{
			m_PreviewOffsets = BuildCurrentPositionOffsets(validUnits, _centerPoint);
		}
		else
		{
			FormationLayoutUtility.FormationBuildResult built =
				BuildFormationLayout(validUnits, _centerPoint, null, _forceRebuildBindings: true);
			m_PreviewOffsets = built.Offsets;
		}

		if (!_rmbStartedOnSelectedUnit && !IsCoverGestureSuppressedByQueueModifiers())
		{
			Vector3 searchCenter = _centerPoint;
			CoverPlanIntent clickIntent = default;
			if (TryResolveCoverSearchCenter(_mouseDownScreen, _centerPoint, out Vector3 coverCenter, out clickIntent))
				searchCenter = coverCenter;
			m_CoverClickRadius = CoverSystemSettings.ClickSearchRadius(validUnits.Count);
			m_CoverDragAnchor = _centerPoint;
			m_CoverFormationCenter = _centerPoint;
			m_CoverDragCapable = true;
			m_CoverClickIntent = clickIntent;
			Vector3 groupApproach = ResolveGroupApproachPoint(validUnits, _centerPoint);
			RefreshCoverPlan(validUnits, searchCenter, groupApproach, m_CoverClickRadius, clickIntent);
			m_CoverGestureLocked = m_CoverGestureActive;
			m_CoverDragLastCursorPoint = _centerPoint;
		}

		BeginMovePreviewForUnits();
		ApplyPreviewPathLines();

		m_IsInPlaceFacingPreview = _rmbStartedOnSelectedUnit
		                           && IsInPlaceFacingPreviewContext(validUnits, _centerPoint, m_PreviewOffsets);
		if (m_IsInPlaceFacingPreview)
		{
			for (int i = 0; i < validUnits.Count; i++)
				validUnits[i]?.TryFinalizeIdleNearDestination();
		}
	}

	private void BeginMovePreviewForUnits()
	{
		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		for (int i = 0; i < validUnits.Count; i++)
			validUnits[i]?.BeginMovePreviewVisual();
	}

	private void EndMovePreviewForUnits()
	{
		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		for (int i = 0; i < validUnits.Count; i++)
			validUnits[i]?.EndMovePreviewVisual();
	}

	private void ApplyPreviewPathLines()
	{
		if (m_PreviewOffsets == null)
			return;

		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		bool appendToExistingRoute = m_PreviewShiftEnqueueLatched || IsShiftHeld() || m_PreviewPlanLatched || IsAltHeld();
		for (int i = 0; i < validUnits.Count && i < m_PreviewOffsets.Count; i++)
		{
			validUnits[i].SetPreviewAppendToExistingRoute(appendToExistingRoute);
			validUnits[i].SetPreviewMoveTier(m_PreviewMoveTier);
			validUnits[i].SetPreviewLine(ResolvePreviewDestination(validUnits, i));
		}

		UpdateMovePreviewVisuals();
	}

	private void ShowPreviewMarkers()
	{
		m_PreviewPending = false;

		if (m_PreviewCancelled || m_PreviewOffsets == null)
			return;

		m_IsPreviewingMove = true;
		ApplyPreviewPathLines();
	}

	private void UpdateMovePreview()
	{
		if (m_PreviewCancelled)
			return;

		Ray ray = m_SelectionCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
		if (!Physics.Raycast(ray, out RaycastHit hit, 2000f, m_CommandGroundMask, QueryTriggerInteraction.Ignore))
			return;

		float anchorThreshold = Mathf.Max(0.01f, m_GroupPreviewAnchorThreshold);
		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		if (validUnits.Count == 0)
			return;

		if (m_CoverDragCapable && !IsCoverGestureSuppressedByQueueModifiers())
		{
			Vector3 dragDelta = hit.point - m_CoverDragAnchor;
			dragDelta.y = 0f;
			float dragLen = dragDelta.magnitude;
			bool coverGesture = m_CoverGestureLocked;
			if (!coverGesture && dragLen > anchorThreshold * 0.5f)
			{
				float probeRadius = Mathf.Max(m_CoverClickRadius, dragLen);
				coverGesture = HasCoverCandidateInDragRadius(hit.point, probeRadius);
			}

			if (coverGesture)
			{
				if (m_CoverGestureLocked &&
				    (hit.point - m_CoverDragLastCursorPoint).sqrMagnitude < 0.0001f)
					return;
				m_CoverDragLastCursorPoint = hit.point;
				if (!m_CoverGestureLocked)
				{
					m_CoverGestureLocked = true;
					m_IsQuickRotateFacing = false;
					m_PreviewCenterPoint = m_CoverFormationCenter;
					if (validUnits.Count >= 2)
					{
						FormationLayoutUtility.FormationBuildResult rebuilt =
							BuildFormationLayout(validUnits, m_PreviewCenterPoint, null, _forceRebuildBindings: true);
						m_PreviewOffsets = rebuilt.Offsets;
					}
					else
					{
						m_GroupMovePreview.Reset();
						m_PreviewOffsets = new List<Vector3>(1) { Vector3.zero };
					}
				}

				float radius = Mathf.Max(m_CoverClickRadius, dragLen);
				bool dragActive = dragLen > anchorThreshold * 0.5f;
				Vector3 approach = dragActive ? hit.point : m_CoverDragAnchor;
				RefreshCoverPlan(validUnits, m_CoverClickPoint, approach, radius, dragActive ? default : m_CoverClickIntent);
				m_PreviewCenterPoint = m_CoverFormationCenter;
				ApplyPreviewPathLines();
				return;
			}
		}

		Vector3 delta = hit.point - m_PreviewCenterPoint;
		delta.y = 0f;
		if (delta.sqrMagnitude < anchorThreshold * anchorThreshold * 0.25f)
			return;

		m_PreviewCenterPoint = hit.point;

		bool isGroupPreview = validUnits.Count >= 2;
		int revisionBefore = m_GroupMovePreview.Revision;
		FormationLayoutUtility.FormationBuildResult built =
			BuildFormationLayout(validUnits, m_PreviewCenterPoint, null);
		m_PreviewOffsets = built.Offsets;

		if (m_CoverPlanActive)
			ApplyFlatOldPointCoverPlan(validUnits);

		if (!isGroupPreview || m_GroupMovePreview.Revision != revisionBefore)
		{
			bool appendToExistingRoute = m_PreviewShiftEnqueueLatched || IsShiftHeld() || m_PreviewPlanLatched || IsAltHeld();
			for (int i = 0; i < validUnits.Count && i < m_PreviewOffsets.Count; i++)
			{
				validUnits[i].SetPreviewAppendToExistingRoute(appendToExistingRoute);
				validUnits[i].SetPreviewMoveTier(m_PreviewMoveTier);
				validUnits[i].SetPreviewLine(ResolvePreviewDestination(validUnits, i));
			}
		}

		UpdateMovePreviewVisuals(validUnits);
	}

	private void UpdateMovePreviewVisuals() => UpdateMovePreviewVisuals(GetValidSelectedUnits());

	// Stage 1.1.#6: UpdateMovePreview passes its already-queried list so the
	// per-frame preview path allocates once instead of twice. Other (event)
	// callers keep the parameterless overload.
	private void UpdateMovePreviewVisuals(List<RtsUnitMember> _validUnits)
	{
		if (!m_IsPreviewingMove || m_PreviewOffsets == null)
			return;

		List<RtsUnitMember> validUnits = _validUnits;
		EnsurePreviewDestinationMarkers(validUnits.Count);

		for (int i = 0; i < validUnits.Count && i < m_PreviewOffsets.Count; i++)
		{
			Vector3 dest = ResolvePreviewDestination(validUnits, i);
			if (i < m_PreviewDestinationMarkers.Count && m_PreviewDestinationMarkers[i] != null)
			{
				m_PreviewDestinationMarkers[i].transform.position = dest;
				ApplyPreviewMarkerValidity(i);
			}
		}

		for (int i = validUnits.Count; i < m_PreviewDestinationMarkers.Count; i++)
		{
			if (m_PreviewDestinationMarkers[i] != null)
				m_PreviewDestinationMarkers[i].SetActive(false);
		}

		if (m_CoverPlanActive)
		{
			for (int i = 0; i < m_PreviewDestinationMarkers.Count; i++)
			{
				if (m_PreviewDestinationMarkers[i] != null)
					m_PreviewDestinationMarkers[i].SetActive(false);
			}
		}

		ApplyCoverPreviewGhosts(validUnits);

		if (!m_IsQuickRotateFacing)
		{
			if (validUnits.Count >= 2 && m_PreviewFormationForwardOverride.HasValue)
			{
				RtsUnitMember.FacingArrowMode previewMode = IsPreviewCtrlFormationFacingActive()
					? RtsUnitMember.FacingArrowMode.HoldToEnd
					: RtsUnitMember.FacingArrowMode.TurnOnArrival;
				SetMovePreviewFacingArrow(
					m_PreviewCenterPoint,
					m_PreviewFormationForwardOverride.Value,
					true,
					GetFacingArrowColor(previewMode),
					previewMode,
					null);
				return;
			}

			SetMovePreviewFacingArrowVisible(false);
			return;
		}

		if (validUnits.Count == 1 || m_IsInPlaceFacingPreview)
		{
			Vector3 dest = m_IsInPlaceFacingPreview
				? ResolveFormationDestination(m_PreviewCenterPoint, Vector3.zero)
				: ResolvePreviewDestination(validUnits, 0);
			float angle = m_PreviewFacingAngles != null && m_PreviewFacingAngles.Count > 0
				? m_PreviewFacingAngles[0]
				: 0f;
			Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
			RtsUnitMember.FacingArrowMode previewMode = ResolveMovePreviewFacingModeFromModifiers();
			SetMovePreviewFacingArrow(
				dest,
				dir,
				true,
				GetFacingArrowColor(previewMode),
				previewMode);
			return;
		}

		if (m_PreviewFormationForwardOverride.HasValue)
		{
			RtsUnitMember.FacingArrowMode previewMode = m_PreviewGroupFormationFacingMode switch
			{
				GroupFormationFacingMode.HoldToEnd => RtsUnitMember.FacingArrowMode.HoldToEnd,
				GroupFormationFacingMode.LookAtPoint => RtsUnitMember.FacingArrowMode.LookAtPoint,
				_ => RtsUnitMember.FacingArrowMode.TurnOnArrival,
			};
			Color previewColor = GetFacingArrowColor(previewMode);
			Vector3? lookPoint = m_PreviewGroupFormationFacingMode == GroupFormationFacingMode.LookAtPoint
				? m_PreviewFormationManualLookPoint
				: null;
			SetMovePreviewFacingArrow(
				m_PreviewCenterPoint,
				m_PreviewFormationForwardOverride.Value,
				true,
				previewColor,
				previewMode,
				lookPoint);
			return;
		}

		Vector3 forward = FormationLayoutUtility.ResolveFormationForward(
			validUnits,
			m_PreviewCenterPoint,
			null);
		SetMovePreviewFacingArrow(m_PreviewCenterPoint, forward, true);
	}

	private bool TryGetCoverServices(
		out TacticalWorld _world,
		out CoverSlotService _slots,
		out CoverAssignmentService _assignments)
	{
		if (m_CoverWorld == null)
			m_CoverWorld = TacticalWorld.Find(null);
		_world = m_CoverWorld;
		if (_world == null || !_world.CoverOccupationEnabled)
		{
			_slots = null;
			_assignments = null;
			return false;
		}

		_slots = _world.CoverSlots;
		_assignments = _world.CoverAssignments;
		return _slots != null && _assignments != null;
	}

	private void ReleaseCoverPlanData()
	{
		if (m_CoverPlanAssignments != null)
			m_CoverPlanAssignments.ReleasePreview(m_CoverPreviewSessionToken);
		m_CoverPlanAssignments = null;
		m_CoverPreviewSessionToken = 0;
		m_CoverPlanActive = false;
		m_CoverPlanHasAssignment = false;
		m_CoverGestureActive = false;
		m_CoverSearchRadius = 0f;
		m_CoverRequests.Clear();
		m_CoverResults.Clear();
		m_CoverBaseDestinations.Clear();
		m_CoverDestinations.Clear();
		m_CoverFacingAngles.Clear();
	}

	private void ResetCoverPlanState()
	{
		ReleaseCoverPlanData();
		m_CoverDragCapable = false;
		m_CoverGestureLocked = false;
		m_CoverClickRadius = 0f;
		m_CoverClickPoint = default;
		m_CoverDragAnchor = default;
		m_CoverFormationCenter = default;
		m_CoverApproachPoint = default;
		m_CoverClickIntent = default;
		m_CoverPlanIntent = default;
		m_CoverDragLastCursorPoint = default;
	}

	private void ClearCoverPlan()
	{
		ResetCoverPlanState();
		HideCoverPreviewGhosts();
	}

	private void HideCoverPreviewGhosts()
	{
		if (m_CoverGhostPool != null)
			m_CoverGhostPool.HideAll();
		m_CoverGhostVisuals.Clear();
	}

	private bool HasCoverCandidateInDragRadius(Vector3 _cursorPoint, float _radius)
	{
		if (_radius <= 0f)
			return false;
		if (!TryGetCoverServices(out _, out CoverSlotService slots, out _))
			return false;
		m_CoverProbeScratch.Clear();
		slots.CollectCoverSideSlots(m_CoverClickPoint, _radius, _cursorPoint, m_CoverProbeScratch);
		return m_CoverProbeScratch.Count > 0;
	}

	private bool IsCoverGestureSuppressedByQueueModifiers()
	{
		return m_PreviewShiftEnqueueLatched || m_PreviewPlanLatched;
	}

	private void ReleaseCoverAssignmentForUnit(RtsUnitMember _unit)
	{
		if (_unit == null)
			return;
		if (m_CoverWorld == null)
			m_CoverWorld = TacticalWorld.Find(null);
		if (m_CoverWorld == null)
			return;
		CoverAssignmentService assignments = m_CoverWorld.CoverAssignments;
		if (assignments != null)
			assignments.ReleaseUnit(ResolveSessionUnitId(_unit));
	}

	private void ReleaseCoverAssignmentsForUnits(List<RtsUnitMember> _units)
	{
		if (_units == null)
			return;
		for (int i = 0; i < _units.Count; i++)
			ReleaseCoverAssignmentForUnit(_units[i]);
	}

	private static Vector3 ResolveGroupApproachPoint(List<RtsUnitMember> _units, Vector3 _fallback)
	{
		if (_units == null || _units.Count == 0)
			return _fallback;
		Vector3 sum = Vector3.zero;
		int count = 0;
		for (int i = 0; i < _units.Count; i++)
		{
			if (_units[i] == null)
				continue;
			sum += _units[i].transform.position;
			count++;
		}
		if (count == 0)
			return _fallback;
		Vector3 average = sum / count;
		float dx = average.x - _fallback.x;
		float dz = average.z - _fallback.z;
		if (dx * dx + dz * dz < 0.04f)
			return average;
		return average;
	}

	private static Vector3 ResolveNearestUnitPoint(List<RtsUnitMember> _units, Vector3 _point)
	{
		if (_units == null || _units.Count == 0)
			return _point;
		bool found = false;
		Vector3 best = _point;
		float bestSqr = float.MaxValue;
		for (int i = 0; i < _units.Count; i++)
		{
			if (_units[i] == null)
				continue;
			Vector3 position = _units[i].transform.position;
			float dx = position.x - _point.x;
			float dz = position.z - _point.z;
			float sqr = dx * dx + dz * dz;
			if (sqr >= bestSqr)
				continue;
			bestSqr = sqr;
			best = position;
			found = true;
		}

		return found ? best : _point;
	}

	private bool RefreshCoverPlan(
		List<RtsUnitMember> _validUnits,
		Vector3 _clickPoint,
		Vector3 _approachPoint,
		float _searchRadius,
		CoverPlanIntent _intent)
	{
		ReleaseCoverPlanData();
		if (_validUnits == null || _validUnits.Count == 0)
			return false;
		if (!TryGetCoverServices(out TacticalWorld world, out CoverSlotService slots, out CoverAssignmentService assignments))
			return false;
		if (_searchRadius <= 0f)
			return false;

		CollectCoverBaseDestinations(_validUnits);
		m_CoverRequests.Clear();
		for (int i = 0; i < _validUnits.Count; i++)
		{
			RtsUnitMember member = _validUnits[i];
			if (member == null)
				continue;
			CoverAppearanceSignature signature = CoverAppearanceSignature.Compute(member.gameObject);
			int unitId = ResolveSessionUnitId(member);
			if (assignments.TryGetAssignment(unitId, out _) &&
			    !assignments.IsAssignmentValid(unitId, slots.GeometryVersion, signature.Hash))
				assignments.ReleaseUnit(unitId);
			m_CoverRequests.Add(new CoverAssignmentRequest
			{
				UnitId = unitId,
				ProfileSignature = signature.Hash,
				StartPoint = member.transform.position,
				EndPoint = i < m_CoverBaseDestinations.Count ? m_CoverBaseDestinations[i] : _clickPoint
			});
		}

		if (m_CoverRequests.Count == 0)
			return false;
		m_CoverPlanAssignments = assignments;
		assignments.BuildOrderPlan(
			m_CoverRequests,
			_clickPoint,
			_searchRadius,
			_approachPoint,
			slots.GeometryVersion,
			Time.time,
			CoverSlotSpec.PreviewTtlSeconds,
			m_CoverResults,
			_intent,
			ResolveNearestUnitPoint(_validUnits, _clickPoint));
		m_CoverPreviewSessionToken = assignments.PreviewSessionToken;
		m_CoverPlanActive = true;
		m_CoverPlanHasAssignment = false;
		m_CoverGestureActive = assignments.CandidateCount > 0;
		m_CoverSearchRadius = _searchRadius;
		m_CoverClickPoint = _clickPoint;
		m_CoverApproachPoint = _approachPoint;
		m_CoverPlanIntent = _intent;

		Vector3 forward = FormationLayoutUtility.ResolveFormationForward(_validUnits, m_PreviewCenterPoint, null);
		float fallbackYaw = FormationLayoutUtility.ResolveFormationForwardYawDegrees(forward);
		m_CoverDestinations.Clear();
		m_CoverFacingAngles.Clear();
		for (int i = 0; i < _validUnits.Count; i++)
		{
			Vector3 baseDestination = i < m_CoverBaseDestinations.Count ? m_CoverBaseDestinations[i] : m_PreviewCenterPoint;
			float yaw = m_GroupMovePreview.IsBuilt && i < m_GroupMovePreview.FacingAngles.Count
				? m_GroupMovePreview.FacingAngles[i]
				: fallbackYaw;
			bool hasSlot = i < m_CoverResults.Count && m_CoverResults[i].HasSlot;
			if (hasSlot)
			{
				CoverSlot slot = m_CoverResults[i].Slot;
				m_CoverDestinations.Add(slot.Peek.Position);
				m_CoverFacingAngles.Add(DirectionYaw(slot.Peek.Direction));
				m_CoverPlanHasAssignment = true;
			}
			else
			{
				m_CoverDestinations.Add(baseDestination);
				m_CoverFacingAngles.Add(yaw);
			}
		}

		return true;
	}

	private void ApplyFlatOldPointCoverPlan(List<RtsUnitMember> _validUnits)
	{
		if (!m_CoverPlanActive || _validUnits == null)
			return;
		if (m_CoverPlanAssignments != null)
			m_CoverPlanAssignments.ReleasePreview(m_CoverPreviewSessionToken);
		m_CoverPreviewSessionToken = 0;
		m_CoverRequests.Clear();
		m_CoverResults.Clear();
		m_CoverPlanHasAssignment = false;
		m_CoverGestureActive = false;
		m_CoverSearchRadius = 0f;
		CollectCoverBaseDestinations(_validUnits);
		Vector3 forward = FormationLayoutUtility.ResolveFormationForward(_validUnits, m_PreviewCenterPoint, null);
		float fallbackYaw = FormationLayoutUtility.ResolveFormationForwardYawDegrees(forward);
		m_CoverDestinations.Clear();
		m_CoverFacingAngles.Clear();
		for (int i = 0; i < _validUnits.Count; i++)
		{
			Vector3 baseDestination = i < m_CoverBaseDestinations.Count ? m_CoverBaseDestinations[i] : m_PreviewCenterPoint;
			float yaw = m_GroupMovePreview.IsBuilt && i < m_GroupMovePreview.FacingAngles.Count
				? m_GroupMovePreview.FacingAngles[i]
				: fallbackYaw;
			if (m_IsQuickRotateFacing && m_PreviewFacingAngles != null && i < m_PreviewFacingAngles.Count)
				yaw = m_PreviewFacingAngles[i];
			m_CoverDestinations.Add(baseDestination);
			m_CoverFacingAngles.Add(yaw);
		}
	}

	private void CollectCoverBaseDestinations(List<RtsUnitMember> _validUnits)
	{
		m_CoverBaseDestinations.Clear();
		for (int i = 0; i < _validUnits.Count; i++)
		{
			if (_validUnits.Count >= 2 && m_GroupMovePreview.IsBuilt && i < m_GroupMovePreview.SlotWorldDestinations.Count)
			{
				m_CoverBaseDestinations.Add(m_GroupMovePreview.SlotWorldDestinations[i]);
				continue;
			}

			Vector3 offset = m_PreviewOffsets != null && i < m_PreviewOffsets.Count
				? m_PreviewOffsets[i]
				: Vector3.zero;
			m_CoverBaseDestinations.Add(ResolveFormationDestination(m_PreviewCenterPoint, offset));
		}
	}

	private void ApplyCoverPreviewGhosts(List<RtsUnitMember> _validUnits)
	{
		if (!m_CoverPlanActive || _validUnits == null)
		{
			HideCoverPreviewGhosts();
			return;
		}

		if (m_CoverGhostPool == null)
		{
			m_CoverGhostPool = new UnitCoverGhostPool();
			m_CoverGhostPool.SetParent(transform);
		}

		int count = Mathf.Min(_validUnits.Count, m_CoverDestinations.Count);
		for (int i = 0; i < count; i++)
		{
			RtsUnitMember member = _validUnits[i];
			UnitCoverGhostVisual ghost = i < m_CoverGhostVisuals.Count ? m_CoverGhostVisuals[i] : null;
			if (member == null)
			{
				if (ghost != null)
					m_CoverGhostPool.Hide(ghost);
				if (i < m_CoverGhostVisuals.Count)
					m_CoverGhostVisuals[i] = null;
				continue;
			}

			CoverAppearanceSignature signature = CoverAppearanceSignature.Compute(member.gameObject);
			if (ghost != null && (ghost.Root == null || ghost.SignatureHash != signature.Hash))
			{
				m_CoverGhostPool.Hide(ghost);
				ghost = null;
			}
			if (ghost == null)
			{
				ghost = m_CoverGhostPool.Acquire(signature.Hash, member.transform);
				if (i < m_CoverGhostVisuals.Count)
					m_CoverGhostVisuals[i] = ghost;
				else
					m_CoverGhostVisuals.Add(ghost);
			}
			if (ghost == null)
				continue;
			Vector3 position = m_CoverDestinations[i];
			float yaw = i < m_CoverFacingAngles.Count ? m_CoverFacingAngles[i] : 0f;
			Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
			bool hasSlot = i < m_CoverResults.Count && m_CoverResults[i].HasSlot;
			CoverPeekState peekState = hasSlot
				? m_CoverResults[i].Slot.Peek
				: BuildFlatPeekState(position, rotation * Vector3.forward);
			CoverHideState hideState = hasSlot
				? m_CoverResults[i].Slot.Hide
				: BuildFlatHideState(position, rotation * Vector3.forward);
			ghost.Show(position, rotation, peekState, hideState, false);
		}

		for (int i = count; i < m_CoverGhostVisuals.Count; i++)
		{
			if (m_CoverGhostVisuals[i] != null)
				m_CoverGhostPool.Hide(m_CoverGhostVisuals[i]);
		}
		if (m_CoverGhostVisuals.Count > count)
			m_CoverGhostVisuals.RemoveRange(count, m_CoverGhostVisuals.Count - count);
	}

	private static CoverPeekState BuildFlatPeekState(Vector3 _position, Vector3 _direction)
	{
		Vector3 direction = _direction;
		direction.y = 0f;
		if (direction.sqrMagnitude < 0.0001f)
			direction = Vector3.forward;
		else
			direction.Normalize();
		return new CoverPeekState
		{
			Position = _position,
			Stance = CoverStance.Standing,
			PoseId = CoverPoseIds.DirectStanding,
			Kind = CoverPeekKind.None,
			Direction = direction,
			ObservationPoint = _position + Vector3.up * CoverSlotSpec.StandingEyeHeight,
			MuzzlePoint = _position + direction * CoverSlotSpec.MuzzleForwardOffset +
			               Vector3.up * ArenaCoverSpec.StandAimingMuzzleHeight
		};
	}

	private static CoverHideState BuildFlatHideState(Vector3 _position, Vector3 _direction)
	{
		return new CoverHideState
		{
			Position = _position,
			Stance = CoverStance.Crouch,
			PoseId = CoverPoseIds.HideCrouch,
			HidePoseId = CoverPoseIds.HideCrouch,
			Direction = _direction,
			Exposure = CoverExposure.Exposed
		};
	}

	private static float DirectionYaw(Vector3 _direction)
	{
		Vector3 flat = _direction;
		flat.y = 0f;
		if (flat.sqrMagnitude < 0.0001f)
			return 0f;
		return Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
	}

	private static LocomotionStance ToLocomotionStance(CoverStance _stance)
	{
		return _stance == CoverStance.Crouch ? LocomotionStance.Crouch : LocomotionStance.Standing;
	}

	private Vector3 ResolvePreviewDestination(List<RtsUnitMember> _validUnits, int _index)
	{
		if (m_CoverPlanActive && _index >= 0 && _index < m_CoverDestinations.Count)
			return m_CoverDestinations[_index];
		if (m_GroupMovePreview.IsBuilt &&
		    _index >= 0 &&
		    _index < m_GroupMovePreview.SlotWorldDestinations.Count)
			return m_GroupMovePreview.SlotWorldDestinations[_index];

		if (m_PreviewOffsets != null && _index >= 0 && _index < m_PreviewOffsets.Count)
			return ResolveFormationDestination(m_PreviewCenterPoint, m_PreviewOffsets[_index]);

		return m_PreviewCenterPoint;
	}

	private void ApplyPreviewMarkerValidity(int _index)
	{
		if (_index < 0 || _index >= m_PreviewDestinationMarkers.Count)
			return;

		GameObject marker = m_PreviewDestinationMarkers[_index];
		if (marker == null)
			return;

		bool valid = true;
		if (m_GroupMovePreview.TryGetSlotStatus(_index, out GroupSlotResolveStatus status))
			valid = status != GroupSlotResolveStatus.Failed;

		Renderer markerRenderer = marker.GetComponentInChildren<Renderer>();
		if (markerRenderer == null)
			return;

		markerRenderer.material.color = valid
			? new Color(0.2f, 0.85f, 1f, 0.55f)
			: new Color(1f, 0.25f, 0.2f, 0.8f);
	}

	private void EnsurePreviewDestinationMarkers(int _count)
	{
		while (m_PreviewDestinationMarkers.Count < _count)
		{
			GameObject marker = CreatePreviewDestinationMarker();
			m_PreviewDestinationMarkers.Add(marker);
		}

		for (int i = 0; i < m_PreviewDestinationMarkers.Count; i++)
		{
			if (m_PreviewDestinationMarkers[i] == null)
				continue;

			bool active = i < _count;
			m_PreviewDestinationMarkers[i].SetActive(active);
		}
	}

	private GameObject CreatePreviewDestinationMarker()
	{
		GameObject marker = m_DestinationMarkerPrefab != null
			? Instantiate(m_DestinationMarkerPrefab)
			: null;

		if (marker == null)
		{
			marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
			marker.name = "MovePreviewDestinationMarker";
			marker.transform.localScale = new Vector3(0.55f, 0.02f, 0.55f);
			Renderer renderer = marker.GetComponent<Renderer>();
			if (renderer != null)
			{
				renderer.material = new Material(Shader.Find("Sprites/Default"));
				renderer.material.color = new Color(0.2f, 0.85f, 1f, 0.55f);
			}
		}

		Collider[] colliders = marker.GetComponentsInChildren<Collider>();
		for (int i = 0; i < colliders.Length; i++)
			Destroy(colliders[i]);

		return marker;
	}

	private void EnsureMovePreviewFacingArrow()
	{
		if (m_MovePreviewFacingArrow != null)
			return;

		m_MovePreviewFacingArrow = new GameObject("MovePreviewFacingArrow");
		LineRenderer lr = m_MovePreviewFacingArrow.AddComponent<LineRenderer>();
		lr.positionCount = 2;
		lr.startWidth = 0.03f;
		lr.endWidth = 0.03f;
		lr.material = new Material(Shader.Find("Sprites/Default"));
		lr.startColor = new Color(1f, 0.85f, 0.2f, 0.95f);
		lr.endColor = new Color(1f, 0.85f, 0.2f, 0.95f);
		lr.enabled = false;
	}

	private void SetMovePreviewFacingArrow(
		Vector3 _anchor,
		Vector3 _direction,
		bool _visible,
		Color? _color = null,
		RtsUnitMember.FacingArrowMode _mode = RtsUnitMember.FacingArrowMode.TurnOverDistance,
		Vector3? _lookPoint = null)
	{
		EnsureMovePreviewFacingArrow();
		if (m_MovePreviewFacingArrow == null)
			return;

		LineRenderer lr = m_MovePreviewFacingArrow.GetComponent<LineRenderer>();
		if (lr == null)
			return;

		lr.enabled = _visible;
		if (!_visible)
			return;

		Color arrowColor = _color ?? new Color(1f, 0.85f, 0.2f, 0.95f);
		lr.startColor = arrowColor;
		lr.endColor = arrowColor;

		Vector3 dir = _direction.sqrMagnitude > 0.0001f ? _direction.normalized : Vector3.forward;
		Vector3 yOffset = Vector3.up * 0.05f;
		Vector3 shaftStart = _anchor + dir * 0.15f + yOffset;
		Vector3 tip = _mode == RtsUnitMember.FacingArrowMode.LookAtPoint && _lookPoint.HasValue
			? _lookPoint.Value + yOffset
			: _anchor + dir * 2.5f + yOffset;
		lr.SetPosition(0, shaftStart);
		lr.SetPosition(1, tip);
	}

	private void SetMovePreviewFacingArrowVisible(bool _visible)
	{
		if (m_MovePreviewFacingArrow == null)
			return;

		LineRenderer lr = m_MovePreviewFacingArrow.GetComponent<LineRenderer>();
		if (lr != null)
			lr.enabled = _visible;
	}

	private void ClearMovePreviewVisuals()
	{
		HideCoverPreviewGhosts();
		for (int i = 0; i < m_PreviewDestinationMarkers.Count; i++)
		{
			if (m_PreviewDestinationMarkers[i] != null)
				Destroy(m_PreviewDestinationMarkers[i]);
		}
		m_PreviewDestinationMarkers.Clear();

		if (m_MovePreviewFacingArrow != null)
		{
			Destroy(m_MovePreviewFacingArrow);
			m_MovePreviewFacingArrow = null;
		}
	}

	private bool HandleFormationScroll()
	{
		if (Mouse.current == null)
			return false;

		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		if (validUnits.Count < 2)
			return false;

		Vector2 scroll = Mouse.current.scroll.ReadValue();
		if (Mathf.Approximately(scroll.y, 0f))
			return false;

		float scrollStep = Mathf.Abs(scroll.y) > 1f ? Mathf.Sign(scroll.y) : scroll.y;
		bool spacingMode = Keyboard.current != null && Keyboard.current.wKey.isPressed;

		if (spacingMode)
		{
			float minimum = ResolveMinimumFormationSpacing(validUnits);
			float maximum = Mathf.Max(minimum, m_FormationLineSpacingMax);
			m_CurrentFormationSpacing = Mathf.Clamp(
				m_CurrentFormationSpacing + scrollStep * m_FormationLineSpacingStep,
				minimum,
				maximum);
		}
		else
		{
			int count = validUnits.Count;
			int current = ResolveCurrentFormationFrontage(count);
			int next = Mathf.Clamp(current + (scrollStep > 0f ? 1 : -1), 1, count);
			m_CurrentFormationFrontage = next;
		}

		FormationLayoutUtility.FormationBuildResult built =
			BuildFormationLayout(validUnits, m_PreviewCenterPoint, m_PreviewFormationForwardOverride);
		m_PreviewOffsets = built.Offsets;
		ApplyPreviewPathLines();

		int effectiveFrontage = m_GroupMovePreview.EffectiveFrontage > 0
			? m_GroupMovePreview.EffectiveFrontage
			: m_CurrentFormationFrontage;
		int rows = GroupFormationLayout.ResolveRowCount(validUnits.Count, effectiveFrontage);
		ShowTransientMessage(
			$"Фронт: {effectiveFrontage}   Рядов: {rows}   Интервал: {ResolveCurrentFormationSpacing(validUnits):F2} м");

		return true;
	}

	private bool CanPreviewMoveFacing()
	{
		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		return validUnits.Count >= 1;
	}

	private void EnterMoveFacingMode()
	{
		if (!CanPreviewMoveFacing())
			return;

		m_IsQuickRotateFacing = true;

		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		if (m_IsInPlaceFacingPreview)
		{
			if (m_PreviewFacingAngles == null)
				m_PreviewFacingAngles = new List<float>(validUnits.Count);
			while (m_PreviewFacingAngles.Count < validUnits.Count)
				m_PreviewFacingAngles.Add(0f);
		}
		else if (validUnits.Count == 1 && m_PreviewFacingAngles == null)
		{
			m_PreviewFacingAngles = new List<float>(1) { 0f };
		}

		UpdateQuickRotateMode();
	}

	private void ExitMoveFacingMode()
	{
		if (!m_IsQuickRotateFacing)
			return;

		m_IsQuickRotateFacing = false;
		SetMovePreviewFacingArrowVisible(false);

		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		if ((validUnits.Count < 2 || m_IsInPlaceFacingPreview) &&
		    m_PreviewFacingAngles != null && m_PreviewFacingAngles.Count > 0)
			m_HasMoveFacingSet = true;

		UpdateMovePreviewVisuals();
	}

	private void EnterQuickRotateMode()
	{
		m_PreviewPending = false;
		m_IsPreviewingMove = true;
		ClearAllPathInteractions();
		EnterMoveFacingMode();
	}

	private void UpdateQuickRotateMode()
	{
		if (m_PreviewOffsets == null)
			return;

		Ray ray = m_SelectionCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
		if (!Physics.Raycast(ray, out RaycastHit hit, 2000f, m_CommandGroundMask, QueryTriggerInteraction.Ignore))
			return;

		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		if (validUnits.Count == 0)
			return;

		if (m_IsInPlaceFacingPreview)
		{
			if (m_PreviewFacingAngles == null)
				m_PreviewFacingAngles = new List<float>(validUnits.Count);
			while (m_PreviewFacingAngles.Count < validUnits.Count)
				m_PreviewFacingAngles.Add(0f);

			Vector3 anchor = m_PreviewCenterPoint;
			Vector3 toCursor = hit.point - anchor;
			toCursor.y = 0f;
			float angle;
			if (toCursor.sqrMagnitude > 0.05f)
				angle = Mathf.Atan2(toCursor.x, toCursor.z) * Mathf.Rad2Deg;
			else
				angle = ScreenDragToWorldYaw(Mouse.current.position.ReadValue() - m_RmbDownMousePos, anchor);

			for (int i = 0; i < validUnits.Count; i++)
				m_PreviewFacingAngles[i] = angle;

			ApplyPreviewPathLines();
			return;
		}

		if (validUnits.Count == 1)
		{
			if (m_PreviewFacingAngles == null)
				m_PreviewFacingAngles = new List<float>(1) { 0f };

			Vector3 dest = ResolveFormationDestination(m_PreviewCenterPoint, m_PreviewOffsets[0]);
			Vector3 toCursor = hit.point - dest;
			toCursor.y = 0f;
			float angle;
			if (toCursor.sqrMagnitude > 0.05f)
				angle = Mathf.Atan2(toCursor.x, toCursor.z) * Mathf.Rad2Deg;
			else
				angle = ScreenDragToWorldYaw(Mouse.current.position.ReadValue() - m_RmbDownMousePos, dest);
			m_PreviewFacingAngles[0] = angle;
			if (IsCtrlPressed() || IsCtrlShiftHeld())
				m_PreviewCtrlFormationFacingLatched = true;
			ApplyPreviewPathLines();
			return;
		}

		Vector3 toFormationCursor = hit.point - m_PreviewCenterPoint;
		toFormationCursor.y = 0f;
		if (toFormationCursor.sqrMagnitude < 0.01f)
			return;

		Vector3 formationForward = toFormationCursor.normalized;
		m_PreviewFormationForwardOverride = formationForward;
		m_PreviewGroupFormationFacingMode = ResolveFormationGroupFacingModeFromModifiers();
		if (IsCtrlPressed() || IsCtrlShiftHeld())
			m_PreviewCtrlFormationFacingLatched = true;
		m_PreviewFormationManualFacingAngle = Mathf.Atan2(formationForward.x, formationForward.z) * Mathf.Rad2Deg;
		m_PreviewFormationManualLookPoint = hit.point;

		FormationLayoutUtility.FormationBuildResult built =
			BuildFormationLayout(validUnits, m_PreviewCenterPoint, formationForward, _forceRebuildBindings: false);
		m_PreviewOffsets = built.Offsets;
		ApplyPreviewPathLines();
		UpdateMovePreviewVisuals();
	}

	private GroupFormationFacingMode ResolveFormationGroupFacingModeFromModifiers()
	{
		if (IsCtrlPressed() || IsCtrlShiftHeld())
			return GroupFormationFacingMode.HoldToEnd;
		return GroupFormationFacingMode.TurnOnArrival;
	}

	private static bool ShouldForceWalkForGroupFormationFacing(List<RtsUnitMember> _units)
	{
		if (_units == null || _units.Count < 2)
			return false;

		for (int i = 0; i < _units.Count; i++)
		{
			if (_units[i] != null && _units[i].WantsReady)
				return true;
		}

		return false;
	}

	private RtsUnitMember.FacingArrowMode ResolveMovePreviewFacingModeFromModifiers()
	{
		if (IsCtrlPressed() || IsCtrlShiftHeld())
			return RtsUnitMember.FacingArrowMode.HoldToEnd;
		return RtsUnitMember.FacingArrowMode.TurnOverDistance;
	}

	private RtsUnitMember.FacingArrowMode ResolveWaypointFacingModeFromModifiers()
	{
		if (IsCtrlPressed())
			return RtsUnitMember.FacingArrowMode.HoldToEnd;
		return RtsUnitMember.FacingArrowMode.TurnOverDistance;
	}

	private void BeginWaypointFacingEdit(int _unitIndex, int _segmentIndex)
	{
		BeginWaypointFacingEdit(
			_unitIndex,
			_segmentIndex,
			m_HoveredSegmentWorldPoint,
			ResolveWaypointFacingModeFromModifiers(),
			_menuDriven: false);
	}

	private void BeginWaypointFacingEdit(
		int _unitIndex,
		int _segmentIndex,
		Vector3 _anchorWorld,
		RtsUnitMember.FacingArrowMode _mode,
		bool _menuDriven)
	{
		m_IsEditingWaypointFacing = true;
		m_IsMenuDrivenFacingEdit = _menuDriven;
		m_IsWaypointFacingLookLocked = false;
		m_EditingUnitIndex = _unitIndex;
		m_EditingSegmentIndex = _segmentIndex;
		m_EditingWaypointAnchor = _anchorWorld;
		m_EditingWaypointMode = _mode;

		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		if (validUnits.Count == 0)
		{
			EndWaypointFacingEdit();
			return;
		}

		if (_unitIndex >= 0 && _unitIndex < m_SelectedUnits.Count)
		{
			Vector3 anchor = m_EditingWaypointAnchor;
			RtsUnitMember hoveredUnit = m_SelectedUnits[_unitIndex];
			if (hoveredUnit != null)
			{
				hoveredUnit.TryAdjustPointForFacingArrowSpacing(
					_segmentIndex,
					ref anchor,
					m_SelectionCamera);
				m_EditingWaypointAnchor = anchor;
			}
		}

		if (m_DirectionMarkers.Count == 0)
			m_DirectionMarkers.Add(CreateFacingDirectionMarker(GetFacingArrowColor(m_EditingWaypointMode)));

		m_PreviewFacingAngles = new List<float>(1) { 0f };
		UpdateWaypointFacingEdit();
	}

	private void UpdateWaypointFacingEdit()
	{
		if (!m_IsEditingWaypointFacing)
			return;

		Vector3 anchor = m_EditingWaypointAnchor;
		Vector3 yOffset = Vector3.up * 0.05f;
		Color arrowColor;

		if (m_IsWaypointFacingLookLocked)
		{
			arrowColor = GetFacingArrowColor(m_EditingWaypointMode);

			if (m_DirectionMarkers.Count > 0 && m_DirectionMarkers[0] != null)
			{
				Vector3 toLook = m_WaypointFacingLockedLookPoint - anchor;
				toLook.y = 0f;
				Vector3 dir = toLook.sqrMagnitude > 0.01f ? toLook.normalized : Vector3.forward;
				Vector3 shaftStart = anchor + yOffset + dir * 0.15f;
				Vector3 tip = m_EditingWaypointMode == RtsUnitMember.FacingArrowMode.LookAtPoint
					? m_WaypointFacingLockedLookPoint + yOffset
					: anchor + yOffset + dir * 2.5f;
				LineRenderer lr = m_DirectionMarkers[0].GetComponent<LineRenderer>();
				if (lr != null)
				{
					lr.startColor = arrowColor;
					lr.endColor = arrowColor;
					lr.enabled = true;
					lr.SetPosition(0, shaftStart);
					lr.SetPosition(1, tip);
				}
			}

			return;
		}

		if (!m_IsMenuDrivenFacingEdit)
			m_EditingWaypointMode = ResolveWaypointFacingModeFromModifiers();
		arrowColor = GetFacingArrowColor(m_EditingWaypointMode);

		Ray ray = m_SelectionCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
		if (!Physics.Raycast(ray, out RaycastHit hit, 2000f, m_CommandGroundMask, QueryTriggerInteraction.Ignore))
		{
			if (m_DirectionMarkers.Count > 0 && m_DirectionMarkers[0] != null)
			{
				LineRenderer lr = m_DirectionMarkers[0].GetComponent<LineRenderer>();
				if (lr != null)
				{
					lr.startColor = arrowColor;
					lr.endColor = arrowColor;
				}
			}

			return;
		}

		Vector3 toCursor = hit.point - anchor;
		toCursor.y = 0f;

		float angle = toCursor.sqrMagnitude > 0.01f
			? Mathf.Atan2(toCursor.x, toCursor.z) * Mathf.Rad2Deg
			: 0f;
		m_EditingWaypointAngle = angle;
		m_EditingWaypointLookPoint = hit.point;

		if (m_DirectionMarkers.Count > 0 && m_DirectionMarkers[0] != null)
		{
			Vector3 dir = toCursor.sqrMagnitude > 0.01f ? toCursor.normalized : Vector3.forward;
			Vector3 shaftStart = anchor + yOffset + dir * 0.15f;
			Vector3 tip = m_EditingWaypointMode == RtsUnitMember.FacingArrowMode.LookAtPoint && toCursor.sqrMagnitude > 0.01f
				? hit.point + yOffset
				: anchor + yOffset + dir * 2.5f;
			LineRenderer lr = m_DirectionMarkers[0].GetComponent<LineRenderer>();
			if (lr != null)
			{
				lr.startColor = arrowColor;
				lr.endColor = arrowColor;
				lr.enabled = true;
				lr.SetPosition(0, shaftStart);
				lr.SetPosition(1, tip);
			}
		}
	}

	private void LockWaypointFacingToLookAtPoint()
	{
		if (IsPointerOverUi())
			return;

		Ray ray = m_SelectionCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
		if (!Physics.Raycast(ray, out RaycastHit hit, 2000f, m_CommandGroundMask, QueryTriggerInteraction.Ignore))
			return;

		m_IsWaypointFacingLookLocked = true;
		m_WaypointFacingLockedLookPoint = hit.point;
		m_EditingWaypointMode = IsCtrlPressed()
			? RtsUnitMember.FacingArrowMode.HoldToEnd
			: RtsUnitMember.FacingArrowMode.LookAtPoint;
		m_EditingWaypointLookPoint = hit.point;

		Vector3 toLook = hit.point - m_EditingWaypointAnchor;
		toLook.y = 0f;
		m_EditingWaypointAngle = toLook.sqrMagnitude > 0.01f
			? Mathf.Atan2(toLook.x, toLook.z) * Mathf.Rad2Deg
			: 0f;

		UpdateWaypointFacingEdit();
	}

	private void EndWaypointFacingEdit()
	{
		m_IsEditingWaypointFacing = false;
		m_IsMenuDrivenFacingEdit = false;
		int unitIndex = m_EditingUnitIndex;
		int segmentIndex = m_EditingSegmentIndex;
		float angle = m_EditingWaypointAngle;
		Vector3 anchor = m_EditingWaypointAnchor;
		Vector3 lookPoint = m_EditingWaypointLookPoint;
		RtsUnitMember.FacingArrowMode mode = m_EditingWaypointMode;
		bool wasLocked = m_IsWaypointFacingLookLocked;
		m_IsWaypointFacingLookLocked = false;
		m_EditingUnitIndex = -1;
		m_EditingSegmentIndex = -1;

		if (wasLocked)
		{
			Vector3 toLook = m_WaypointFacingLockedLookPoint - anchor;
			toLook.y = 0f;
			angle = toLook.sqrMagnitude > 0.01f
				? Mathf.Atan2(toLook.x, toLook.z) * Mathf.Rad2Deg
				: 0f;
			if (mode == RtsUnitMember.FacingArrowMode.LookAtPoint)
				lookPoint = m_WaypointFacingLockedLookPoint;
		}

		for (int i = 0; i < m_DirectionMarkers.Count; i++)
		{
			if (m_DirectionMarkers[i] != null)
				Destroy(m_DirectionMarkers[i]);
		}
		m_DirectionMarkers.Clear();
		m_PreviewFacingAngles = null;

		if (segmentIndex < 0)
			return;

		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		for (int i = 0; i < validUnits.Count; i++)
		{
			if (validUnits[i] == null || validUnits[i].WaypointCount <= segmentIndex)
				continue;

			Vector3? lookPointArg = mode == RtsUnitMember.FacingArrowMode.LookAtPoint
				? lookPoint
				: null;
			bool forceReady = mode == RtsUnitMember.FacingArrowMode.HoldToEnd;
			validUnits[i].SetWaypointFacing(
				segmentIndex,
				angle,
				anchor,
				mode,
				lookPointArg,
				_forceReadyOnActivation: forceReady,
				_activateAtSegmentStart: false);
		}

		ClearAllPathInteractions();
	}

	private void UpdateGroupMoveSessions()
	{
		GroupMoveSessionRegistry.TickAll(Time.time, BuildGroupMoveSyncConfig());
	}

	private GroupMoveSyncConfig BuildGroupMoveSyncConfig()
	{
		return new GroupMoveSyncConfig
		{
			UpdateInterval = Mathf.Max(0.05f, m_FormationSyncUpdateInterval),
			MinSpeedMultiplier = Mathf.Clamp01(m_FormationSyncMinSpeedMultiplier),
			DeadzoneMeters = Mathf.Max(0f, m_GroupSyncDeadzoneMeters),
			StartGraceSeconds = Mathf.Max(0f, m_GroupSyncStartGraceSeconds),
			FinishDistanceMeters = Mathf.Max(0.25f, m_GroupSyncFinishDistanceMeters),
			MaxLateralDistanceMeters = Mathf.Max(0.5f, m_GroupSyncMaxLateralDistanceMeters),
			ProgressGainPerMeter = Mathf.Max(0f, m_GroupSyncProgressGain),
			MultiplierBlendPerSecond = Mathf.Max(0.01f, m_GroupSyncBlendPerSecond),
			StuckSeconds = Mathf.Max(0.5f, m_GroupSyncStuckSeconds),
			RecoveryRetrySeconds = Mathf.Max(0.25f, m_GroupSyncRecoveryRetrySeconds),
			MaxRecoveryAttempts = Mathf.Max(0, m_GroupSyncMaxRecoveryAttempts),
		};
	}

	private GroupMoveOrder? BuildGroupMoveOrderForCommit(
		List<RtsUnitMember> _units,
		Vector3 _center,
		UnitClickToMove.MoveTier _moveTier,
		Vector3? _formationForwardOverride)
	{
		if (_units == null || _units.Count < 2)
			return null;
		if (!m_GroupMovePreview.IsBuilt || m_GroupMovePreview.UnitCount != _units.Count)
			return null;

		int count = _units.Count;
		var memberIds = new int[count];
		for (int i = 0; i < count; i++)
			memberIds[i] = ResolveSessionUnitId(_units[i]);

		Vector3 forward = FormationLayoutUtility.ResolveFormationForward(
			_units,
			_center,
			_formationForwardOverride);
		int frontage = m_GroupMovePreview.EffectiveFrontage > 0
			? m_GroupMovePreview.EffectiveFrontage
			: GroupFormationLayout.ResolveCompactFrontage(count);

		return new GroupMoveOrder(
			m_NextGroupMoveOrderId++,
			_center,
			forward,
			count,
			frontage,
			m_GroupMovePreview.Spacing,
			_moveTier,
			memberIds);
	}

	private void StartGroupMoveSession(
		List<RtsUnitMember> _units,
		Vector3 _center,
		Vector3 _forward,
		int _frontage,
		float _spacing,
		UnitClickToMove.MoveTier _moveTier,
		IReadOnlyList<Vector3> _localOffsets,
		IReadOnlyList<Vector3> _resolvedDestinations,
		GroupMoveOrder? _order = null)
	{
		if (_units == null || _units.Count < 2)
			return;
		if (_localOffsets == null || _resolvedDestinations == null)
			return;

		int count = Mathf.Min(_units.Count, Mathf.Min(_localOffsets.Count, _resolvedDestinations.Count));
		if (count < 2)
			return;

		Vector3 centroid = Vector3.zero;
		int memberCount = 0;
		for (int i = 0; i < count; i++)
		{
			RtsUnitMember unit = _units[i];
			if (unit == null)
				continue;

			centroid += unit.transform.position;
			memberCount++;
		}

		if (memberCount < 2)
			return;

		centroid /= memberCount;
		GroupMoveOrder order = _order ?? new GroupMoveOrder(
			m_NextGroupMoveOrderId++,
			_center,
			_forward,
			count,
			_frontage,
			_spacing,
			_moveTier,
			new int[0]);

		var session = new GroupMoveSession(order, centroid, GetGroupAreaMask(_units), Time.time);
		for (int i = 0; i < count; i++)
		{
			RtsUnitMember unit = _units[i];
			if (unit == null)
				continue;

			int slot = m_GroupMovePreview.UnitToSlot.Count > i ? m_GroupMovePreview.UnitToSlot[i] : i;
			session.AddMember(unit, slot, _localOffsets[i], _resolvedDestinations[i]);
		}

		if (session.Members.Count < 2)
		{
			session.Complete();
			return;
		}

		GroupMoveSessionRegistry.Register(session);
	}

	private void HandleRightMouseUp()
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		TraceInput(
			"RMB_UP",
			$"previewing={(m_IsPreviewingMove ? 1 : 0)} cancelled={(m_PreviewCancelled ? 1 : 0)} " +
			$"offsets={m_PreviewOffsets?.Count ?? 0} tier={m_PreviewMoveTier}");
#endif
		if (!m_IsPreviewingMove)
		{
			m_LastRightClickTime = Time.unscaledTime;
			return;
		}

		m_PreviewPending = false;
		m_IsPreviewingMove = false;
		m_LastRightClickTime = Time.unscaledTime;

		if (m_PreviewCancelled)
		{
			ClearPreviewMarkers();
			return;
		}

		if (m_PreviewOffsets == null || m_PreviewOffsets.Count == 0)
		{
			ClearPreviewMarkers();
			return;
		}

		if (m_PreviewPlanLatched || IsAltHeld())
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			TraceInput("COMMIT_ALT");
#endif
			PreserveFormationFacingSetFromQuickRotate();
			CommitMovePreviewOrder();
			return;
		}

		if (m_PreviewMoveTier == UnitClickToMove.MoveTier.Run ||
		    m_PreviewMoveTier == UnitClickToMove.MoveTier.Sprint)
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			TraceInput(m_PreviewMoveTier == UnitClickToMove.MoveTier.Sprint
				? "COMMIT_SPRINT"
				: "COMMIT_RUN");
#endif
			PreserveFormationFacingSetFromQuickRotate();
			CommitMovePreviewOrder();
			return;
		}

		if (m_IsQuickRotateFacing && m_RmbStartedOnSelectedUnit &&
		    (GetValidSelectedUnits().Count == 1 || m_IsInPlaceFacingPreview))
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			TraceInput("COMMIT_INPLACE_FACING");
#endif
			CommitMovePreviewOrder();
			return;
		}

		PreserveFormationFacingSetFromQuickRotate();

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		TraceInput("AWAIT_DOUBLE_CLICK");
#endif
		BeginAwaitingDoubleClickForRun();
	}

	private void PreserveFormationFacingSetFromQuickRotate()
	{
		if (!m_IsQuickRotateFacing)
			return;

		if (!m_IsInPlaceFacingPreview)
		{
			List<RtsUnitMember> validUnits = GetValidSelectedUnits();
			if (validUnits.Count >= 2 && m_PreviewFormationForwardOverride.HasValue)
			{
				m_HasFormationFacingSet = true;
				if (IsPreviewCtrlFormationFacingActive())
					m_PreviewCtrlFormationFacingLatched = true;
			}
		}

		ExitMoveFacingMode();
	}

	private void ExecuteWalkOrder(
		List<Vector3> _offsets,
		Vector3 _center,
		List<float> _facingAngles,
		int _waitGroup = 0,
		RtsUnitMember.FacingArrowMode? _facingMode = null,
		List<float> _formationFacingAngles = null,
		UnitClickToMove.MoveTier _moveTier = UnitClickToMove.MoveTier.Walk,
		bool _rmbStartedOnSelectedUnit = false,
		Vector3? _formationForwardOverride = null,
		bool _isGroupCtrlFormationFacing = false,
		float? _formationCtrlBaseYaw = null,
		bool _allowNotReadyArrivalFormationFacing = false,
		bool _shiftEnqueue = false,
		List<Vector3> _resolvedDestinations = null,
		GroupMoveOrder? _groupOrder = null)
	{
		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		if (validUnits.Count == 0)
			return;

		bool altWaitEnqueue = _waitGroup < 0;
		bool enqueue = _shiftEnqueue || altWaitEnqueue;
		bool useWait = _waitGroup != 0;
		bool isGroup = validUnits.Count >= 2;
		bool isRunTier = _moveTier == UnitClickToMove.MoveTier.Run || _moveTier == UnitClickToMove.MoveTier.Sprint;
		RtsUnitMember.FacingArrowMode facingMode = _facingMode ?? RtsUnitMember.FacingArrowMode.TurnOverDistance;
		List<float> facingAngles = _facingAngles;
		List<float> formationFacingAngles = _formationFacingAngles;
		bool allowArrivalFormationFacing = _allowNotReadyArrivalFormationFacing;

		if (isGroup && _isGroupCtrlFormationFacing)
			ForceReadyForGroupManualFormationFacing(validUnits);

		// HoldToEnd: держать взгляд с начала сегмента (одиночка с Ctrl или группа с Ctrl-формацией).
		bool holdFacingForEntireSegment = facingMode == RtsUnitMember.FacingArrowMode.HoldToEnd
		                                  && facingAngles != null
		                                  && (!isGroup || _isGroupCtrlFormationFacing);

		if (enqueue)
		{
			ShiftEnqueueMoveOrders(
				validUnits,
				_offsets,
				_center,
				facingAngles,
				_moveTier,
				_waitGroup,
				facingMode,
				null,
				holdFacingForEntireSegment,
				formationFacingAngles,
				allowArrivalFormationFacing,
				_resolvedDestinations,
				_groupOrder);
			ApplyFormationFacingStateAfterMoveOrderSetup(
				validUnits,
				_isGroupCtrlFormationFacing,
				facingMode,
				isRunTier);
			return;
		}

		if (useWait && !enqueue)
		{
			for (int i = 0; i < validUnits.Count && i < _offsets.Count; i++)
			{
				int waitGroup = _waitGroup > 0 ? _waitGroup : 1;
				Vector3 dest = ResolveOrderDestination(_resolvedDestinations, i, _center, _offsets[i]);
				float? facing = (facingAngles != null && i < facingAngles.Count)
					? facingAngles[i]
					: (float?)null;
				RtsUnitMember.FacingArrowMode waitFacingMode = facingMode;
				bool waitActivateAtSegmentStart = holdFacingForEntireSegment;
				if (facing.HasValue && isGroup && !_isGroupCtrlFormationFacing && !allowArrivalFormationFacing &&
				    waitFacingMode != RtsUnitMember.FacingArrowMode.HoldToEnd &&
				    waitFacingMode != RtsUnitMember.FacingArrowMode.LookAtPoint)
				{
					waitFacingMode = RtsUnitMember.FacingArrowMode.TurnOnArrival;
					waitActivateAtSegmentStart = false;
				}
				if (!facing.HasValue &&
				    !allowArrivalFormationFacing &&
				    TryResolveArrivalFormationFacing(
					    validUnits[i],
					    i,
					    formationFacingAngles,
					    allowArrivalFormationFacing,
					    out float arrivalFacingAngle))
				{
					facing = arrivalFacingAngle;
					waitFacingMode = RtsUnitMember.FacingArrowMode.TurnOnArrival;
				}

				float stagger = isGroup && validUnits.Count > 6
					? ResolveUnitGroupCommandStaggerDelay(validUnits[i])
					: 0f;
				validUnits[i].IssueDirectMoveOrderWithWait(
					dest,
					_moveTier,
					facing,
					waitFacingMode,
					waitGroup,
					null,
					waitActivateAtSegmentStart,
					_groupStaggerDelaySeconds: stagger);
			}

			ApplyFormationFacingStateAfterMoveOrderSetup(
				validUnits,
				_isGroupCtrlFormationFacing,
				facingMode,
				isRunTier);
			ApplyFormationSlotArrivalYawToUnits(validUnits, formationFacingAngles, allowArrivalFormationFacing);
			return;
		}

		if (isRunTier && isGroup)
		{
			bool allUpgraded = validUnits.Count > 0;
			for (int i = 0; i < validUnits.Count; i++)
			{
				Vector3 dest = i < _offsets.Count
					? ResolveOrderDestination(_resolvedDestinations, i, _center, _offsets[i])
					: ResolveFormationDestination(_center, Vector3.zero);
				if (!validUnits[i].TryUpgradeMoveTargetToTier(dest, _moveTier))
				{
					allUpgraded = false;
					break;
				}
			}

			if (allUpgraded)
			{
				return;
			}
		}

		if (isRunTier && !isGroup && validUnits.Count == 1 && _offsets.Count > 0)
		{
			Vector3 dest = ResolveOrderDestination(_resolvedDestinations, 0, _center, _offsets[0]);
			if (validUnits[0].TryUpgradeMoveTargetToTier(dest, _moveTier))
				return;
		}

		for (int i = 0; i < validUnits.Count; i++)
			validUnits[i].ClearWaypoints();

		bool[] inPlaceFacing = new bool[validUnits.Count];
		bool[] hasFormationSlotArrivalYaw = new bool[validUnits.Count];
		bool forceInPlace = _rmbStartedOnSelectedUnit &&
		                    (validUnits.Count == 1
			                    ? IsInPlaceFacingPreviewContext(validUnits, _center, _offsets)
			                    : IsGroupIdleForInPlaceFacing(validUnits));
		for (int i = 0; i < validUnits.Count && i < _offsets.Count; i++)
		{
			Vector3 dest = ResolveOrderDestination(_resolvedDestinations, i, _center, _offsets[i]);
			bool hasFacing = facingAngles != null && i < facingAngles.Count;
			hasFormationSlotArrivalYaw[i] = allowArrivalFormationFacing &&
			                                formationFacingAngles != null &&
			                                i < formationFacingAngles.Count;
			bool coverAssigned = m_CoverPlanActive && i < m_CoverResults.Count && m_CoverResults[i].HasSlot;
			inPlaceFacing[i] = hasFacing && !coverAssigned &&
			                   (forceInPlace || IsNearMoveDestination(validUnits[i].transform.position, dest));

			if (inPlaceFacing[i])
			{
				float stagger = isGroup && validUnits.Count > 6
					? ResolveUnitGroupCommandStaggerDelay(validUnits[i])
					: 0f;
				Vector3? inPlaceLookPoint = facingMode == RtsUnitMember.FacingArrowMode.LookAtPoint
					? m_PreviewFormationManualLookPoint
					: null;
				validUnits[i].IssueInPlaceFacingOrder(
					facingAngles[i],
					facingMode,
					stagger,
					_lookPoint: inPlaceLookPoint);
				continue;
			}

			// Arrival facing must live in an RtsUnitMember route command. A direct
			// SetDestinationDirect order carries no waypoint, so SetWaypointFacing would
			// silently drop the committed arrow and the unit would never turn to it.
			if (!hasFacing && !hasFormationSlotArrivalYaw[i])
				validUnits[i].SetDestinationDirect(dest, _moveTier);
		}

		ApplyFormationFacingStateAfterMoveOrderSetup(
			validUnits,
			_isGroupCtrlFormationFacing,
			facingMode,
			isRunTier);

		for (int i = 0; i < validUnits.Count && i < _offsets.Count; i++)
		{
			if (inPlaceFacing[i])
				continue;

			Vector3 dest = ResolveOrderDestination(_resolvedDestinations, i, _center, _offsets[i]);
			bool hasFacing = facingAngles != null && i < facingAngles.Count;
			float moveStagger = isGroup && validUnits.Count > 6
				? ResolveUnitGroupCommandStaggerDelay(validUnits[i])
				: 0f;

			if (hasFacing || hasFormationSlotArrivalYaw[i])
			{
				// Resets a stale in-place facing turn so the queued route command starts
				// immediately and its arrow keeps a valid waypoint binding.
				validUnits[i].SetDestinationDirect(dest, _moveTier);

				RtsUnitMember.FacingArrowMode waypointFacingMode = facingMode;
				bool waypointActivateAtSegmentStart = holdFacingForEntireSegment;
				if (hasFacing && isGroup && !_isGroupCtrlFormationFacing && !allowArrivalFormationFacing &&
				    waypointFacingMode != RtsUnitMember.FacingArrowMode.HoldToEnd &&
				    waypointFacingMode != RtsUnitMember.FacingArrowMode.LookAtPoint)
				{
					waypointFacingMode = RtsUnitMember.FacingArrowMode.TurnOnArrival;
					waypointActivateAtSegmentStart = false;
				}

				float? formationSlotYaw = hasFormationSlotArrivalYaw[i]
					? formationFacingAngles[i]
					: (float?)null;
				validUnits[i].EnqueueWaypoint(
					dest,
					_moveTier,
					hasFacing ? facingAngles[i] : (float?)null,
					waypointFacingMode,
					0,
					null,
					waypointActivateAtSegmentStart,
					moveStagger,
					formationSlotYaw);
				continue;
			}

			validUnits[i].IssueMoveOrder(dest, _moveTier, moveStagger);
		}
	}

	private static bool IsNearMoveDestination(Vector3 _from, Vector3 _to, float _epsilon = 0.75f)
	{
		return (Flatten(_to) - Flatten(_from)).sqrMagnitude <= _epsilon * _epsilon;
	}

	private static Vector3 Flatten(Vector3 _value)
	{
		_value.y = 0f;
		return _value;
	}

	private void ShiftEnqueueMoveOrders(List<RtsUnitMember> _units, List<Vector3> _offsets,
		Vector3 _center, List<float> _facingAngles, UnitClickToMove.MoveTier _tier, int _waitGroup = 0,
		RtsUnitMember.FacingArrowMode _facingMode = RtsUnitMember.FacingArrowMode.TurnOverDistance,
		Vector3? _lookPoint = null,
		bool _activateAtSegmentStart = false,
		List<float> _formationFacingAngles = null,
		bool _allowArrivalFormationFacing = false,
		List<Vector3> _resolvedDestinations = null,
		GroupMoveOrder? _groupOrder = null)
	{
		bool useGroupStagger = _units.Count > 6;
		for (int i = 0; i < _units.Count && i < _offsets.Count; i++)
		{
			Vector3 dest = ResolveOrderDestination(_resolvedDestinations, i, _center, _offsets[i]);
			if ((_tier == UnitClickToMove.MoveTier.Run || _tier == UnitClickToMove.MoveTier.Sprint) &&
			    _waitGroup >= 0 &&
			    _units[i].TryUpgradeMoveTargetToTier(dest, _tier))
			{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
				MovementTrace.Log(
					_units[i],
					UnitActionLog.RouteQueue,
					$"SHIFT_RUN_UPGRADE_CONSUME dest={dest} wait={_waitGroup}");
#endif
				continue;
			}

			int waitGroup = _waitGroup;
			bool waitAtSegmentStart = false;
			if (_waitGroup < 0)
			{
				waitGroup = _units[i].GetNextPlanWaitGroup();
				waitAtSegmentStart = waitGroup >= 1;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
				if (waitGroup == 0)
				{
					MovementTrace.Log(
						_units[i],
						UnitActionLog.RouteWait,
						$"WAIT_CAP planEnqueue=1 action=noneWaitGroup dest={dest}");
				}
#endif
			}

			float? facing = (_facingAngles != null && i < _facingAngles.Count)
				? _facingAngles[i]
				: (float?)null;
			RtsUnitMember.FacingArrowMode facingMode = _facingMode;
			Vector3? lookPoint = _lookPoint;
			bool activateAtSegmentStart = _activateAtSegmentStart;
			if (facing.HasValue && _units.Count >= 2 && !_activateAtSegmentStart && !_allowArrivalFormationFacing
			    && _facingMode != RtsUnitMember.FacingArrowMode.HoldToEnd
			    && _facingMode != RtsUnitMember.FacingArrowMode.LookAtPoint)
			{
				facingMode = RtsUnitMember.FacingArrowMode.TurnOnArrival;
				lookPoint = null;
				activateAtSegmentStart = false;
			}
			if (!facing.HasValue &&
			    !_allowArrivalFormationFacing &&
			    TryResolveArrivalFormationFacing(
				    _units[i],
				    i,
				    _formationFacingAngles,
				    _allowArrivalFormationFacing,
				    out float arrivalFacingAngle))
			{
				facing = arrivalFacingAngle;
				facingMode = RtsUnitMember.FacingArrowMode.TurnOnArrival;
			}

			float? formationSlotYaw = null;
			if (_allowArrivalFormationFacing
			    && _formationFacingAngles != null
			    && i < _formationFacingAngles.Count)
				formationSlotYaw = _formationFacingAngles[i];

			GroupMoveQueuedContext groupContext = default;
			if (_groupOrder.HasValue && m_GroupMovePreview.IsBuilt)
			{
				Vector3 localOffset = i < m_GroupMovePreview.LocalOffsets.Count
					? m_GroupMovePreview.LocalOffsets[i]
					: _offsets[i];
				int slot = i < m_GroupMovePreview.UnitToSlot.Count
					? m_GroupMovePreview.UnitToSlot[i]
					: i;
				groupContext = new GroupMoveQueuedContext(_groupOrder.Value, slot, localOffset, dest);
			}

			_units[i].EnqueueWaypoint(
				dest,
				_tier,
				facing,
				facingMode,
				waitGroup,
				lookPoint,
				activateAtSegmentStart,
				useGroupStagger ? ResolveUnitGroupCommandStaggerDelay(_units[i]) : 0f,
				formationSlotYaw,
				waitAtSegmentStart,
				groupContext);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			MovementTrace.Log(
				_units[i],
				UnitActionLog.RouteInput,
				$"SHIFT_ENQUEUE dest={dest} tier={_tier} wait={waitGroup} waitAtStart={(waitAtSegmentStart ? 1 : 0)} " +
				$"facing={(facing.HasValue ? facing.Value.ToString("F1") : "none")} mode={facingMode} " +
				$"activateAtStart={(activateAtSegmentStart ? 1 : 0)} " +
				$"slotYaw={(formationSlotYaw.HasValue ? formationSlotYaw.Value.ToString("F1") : "none")} " +
				$"groupStagger={(useGroupStagger ? 1 : 0)}");
#endif
		}
	}

	private void CancelMovePreview()
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		TraceInput("CANCEL_PREVIEW");
#endif
		if (!m_IsPreviewingMove && !m_PreviewPending && !m_IsAwaitingDoubleClick)
			return;

		StopPendingWalkCoroutine();
		m_IsAwaitingDoubleClick = false;
		m_PreviewPending = false;
		m_IsPreviewingMove = false;
		m_PreviewCancelled = true;
		ClearPreviewMarkers(_clearFormationFacing: false);
	}

	private void ClearPreviewMarkers(bool _clearFormationFacing = true)
	{
		StopPendingWalkCoroutine();
		m_IsAwaitingDoubleClick = false;

		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		for (int i = 0; i < validUnits.Count; i++)
		{
			RtsUnitMember unit = validUnits[i];
			if (unit == null)
				continue;
			// Не трогаем юнита с отложенной командой (in-place facing и т.п.):
			// ClearWaypoints → CancelPendingCommand отменял поворот на месте сразу после commit.
			if (!unit.HasActiveDestination &&
			    !unit.HasQueuedCommands &&
			    !unit.HasWantedFacing &&
			    !unit.HasPendingRtsCommand)
				unit.ClearWaypoints();
			if (_clearFormationFacing)
				unit.ClearFormationFacing();
		}

		for (int i = 0; i < m_DirectionMarkers.Count; i++)
		{
			if (m_DirectionMarkers[i] != null)
				Destroy(m_DirectionMarkers[i]);
		}
		m_DirectionMarkers.Clear();

		ClearMovePreviewVisuals();
		EndMovePreviewForUnits();
		ClearCoverPlan();

		m_IsQuickRotateFacing = false;
		m_HasMoveFacingSet = false;
		m_HasFormationFacingSet = false;
		m_PreviewCtrlFormationFacingLatched = false;
		m_PreviewShiftEnqueueLatched = false;
		m_PreviewPlanLatched = false;
		m_RmbStartedOnSelectedUnit = false;
		m_IsInPlaceFacingPreview = false;
		m_PreviewFacingAngles = null;
		m_PreviewFormationForwardOverride = null;
		m_PreviewGroupFormationFacingMode = GroupFormationFacingMode.TurnOnArrival;
		m_PreviewFormationManualFacingAngle = 0f;
		m_PreviewFormationManualLookPoint = null;
		m_PreviewOffsets = null;
		m_PreviewMoveTier = UnitClickToMove.MoveTier.Walk;
		InvalidateFormationPreviewBindings();
	}

	private List<RtsUnitMember> GetValidSelectedUnits()
	{
		List<RtsUnitMember> validUnits = new List<RtsUnitMember>(m_SelectedUnits.Count);
		for (int i = 0; i < m_SelectedUnits.Count; i++)
		{
			RtsUnitMember unit = m_SelectedUnits[i];
			if (unit != null && UnitFallenStateUtility.IsRtsControllable(unit))
				validUnits.Add(unit);
		}
		return validUnits;
	}

	public void NotifyUnitBecameNonControllable(RtsUnitMember _unit)
	{
		if (_unit == null)
			return;
		ReleaseCoverAssignmentForUnit(_unit);
		if (!m_SelectedUnits.Contains(_unit))
			return;

		_unit.SetSelected(false);
		m_SelectedUnits.Remove(_unit);
		RefreshSelectionState();
	}

	private bool TryRaycastAnyUnit(Ray _ray, out RaycastHit _hit)
	{
		return Physics.Raycast(_ray, out _hit, 2000f, m_SelectionRaycastMask, QueryTriggerInteraction.Collide) &&
		       _hit.collider != null &&
		       _hit.collider.GetComponentInParent<RtsUnitMember>() != null;
	}

	private void HandleKeyboardCommands()
	{
		if (Keyboard.current == null)
			return;

		if (GameInputGate.ShouldBlockGameplayInput())
			return;

		if (m_IsDrawingRoute)
		{
			if (Keyboard.current.fKey.wasPressedThisFrame)
				CancelDrawRoute();
			return;
		}

		if (Keyboard.current.f1Key.wasPressedThisFrame)
		{
			ContinueSelectedRouteWaitGroup(1);
			return;
		}

		if (Keyboard.current.f2Key.wasPressedThisFrame)
		{
			ContinueSelectedRouteWaitGroup(2);
			return;
		}

		if (Keyboard.current.f3Key.wasPressedThisFrame)
		{
			ContinueSelectedRouteWaitGroup(3);
			return;
		}

		HandleVehicleKeyboardCommands();

		if (!HasSelectedUnits)
			return;

		if (Keyboard.current.fKey.wasPressedThisFrame && !m_FKeyConsumedThisFrame)
		{
			if (m_IsGrenadeThrowMode)
			{
				CancelGrenadeThrow();
				return;
			}

			if (m_IsPreviewingMove || m_IsAwaitingDoubleClick)
				CancelMovePreview();
			else
				CommandSelectedHardStop();
			return;
		}

		if (Keyboard.current.gKey.wasPressedThisFrame)
		{
			if (m_IsGrenadeThrowMode)
				CycleGrenadeThrowType();
			else
				TryEnterGrenadeThrowMode();
			return;
		}

		if (Keyboard.current.hKey.wasPressedThisFrame)
		{
			CommandSelectedRocketLauncher();
			return;
		}

		if (Keyboard.current.oKey.wasPressedThisFrame)
		{
			ToggleSelectedObservation();
			return;
		}

		if (Keyboard.current.qKey.wasPressedThisFrame)
		{
			ToggleRotateToPointMode();
			return;
		}

		if (Keyboard.current.eKey.wasPressedThisFrame)
		{
			if (!m_VehicleEKeyConsumed)
			{
				if (IsCtrlPressed())
					ToggleSelectedPeacefulNotReady();
				else
					ToggleSelectedReady();
			}

			m_VehicleEKeyConsumed = false;
			if (m_IsPreviewingMove)
				UpdateMovePreviewVisuals();
			return;
		}

		if (Keyboard.current.zKey.wasPressedThisFrame)
		{
			if (LocomotionProneFeature.Enabled)
				CommandSelectedStance(GetNextZTargetStance());
			return;
		}

		if (Keyboard.current.cKey.wasPressedThisFrame)
		{
			CommandSelectedStance(GetNextCTargetStance());
			return;
		}

		if (Keyboard.current.tKey.wasPressedThisFrame)
		{
			CommandSelectedManualMagazineLoading();
			return;
		}

		if (Keyboard.current.rKey.wasPressedThisFrame)
		{
			CommandSelectedWeaponReload();
			return;
		}

		if (Keyboard.current.bKey.wasPressedThisFrame)
		{
			CommandSelectedCycleWeaponAimMode();
			return;
		}

		if (Keyboard.current.vKey.wasPressedThisFrame)
			CommandSelectedCycleWeaponFireMode();
	}

	private void CommandSelectedStance(LocomotionStance _stance)
	{
		if (_stance == LocomotionStance.Prone && !LocomotionProneFeature.Enabled)
			return;

		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		for (int i = 0; i < validUnits.Count; i++)
			ReleaseCoverAssignmentForUnit(validUnits[i]);
		ForEachSelectedUnitWithGroupStagger((_unit, _stagger) => _unit.RequestStance(_stance, _stagger));
	}

	private void SetSelectedReady(bool _ready)
	{
		ForEachSelectedUnitWithGroupStagger((_unit, _stagger) =>
		{
			UnitWeaponReadyHandsLayer readyHands = _unit.GetComponent<UnitWeaponReadyHandsLayer>();
			if (readyHands != null && readyHands.IsPeacefulNotReady)
				return;
			if (_ready && _unit.RequestPlayerCombatInterrupt(FastMoveExitReason.PlayerReady))
				return;
			_unit.SetReadyWanted(_ready, _stagger);
		});
	}

	private void CommandSelectedHardStop()
	{
		for (int i = 0; i < m_SelectedUnits.Count; i++)
		{
			RtsUnitMember unit = m_SelectedUnits[i];
			if (unit == null)
				continue;

			unit.HardStop();
		}

		if (m_SelectedVehicle != null)
			m_SelectedVehicle.HardStop();
	}

	private void CommandSelectedManualMagazineLoadingInternal()
	{
		if (TryQueueRouteOrderFromKeyboardHover(RouteInteractionMenuAction.MagazineRefill))
			return;

		ForEachSelectedUnitWithGroupStagger((_unit, _stagger) => _unit.StartManualMagazineLoading(_stagger));
	}

	private void CommandSelectedWeaponReloadInternal()
	{
		if (HasSelectedVehicle && m_SelectedVehicle != null && m_SelectedVehicle.IsGunnerOnTurret)
		{
			CommandSelectedVehicleGunnerReload();
			return;
		}

		if (TryQueueRouteOrderFromKeyboardHover(RouteInteractionMenuAction.Reload))
			return;

		ForEachSelectedUnitWithGroupStagger((_unit, _stagger) => _unit.StartWeaponReload(_stagger));
	}

	private void CommandSelectedCycleWeaponFireModeInternal()
	{
		ForEachSelectedUnitWithGroupStagger((_unit, _stagger) => _unit.CycleWeaponFireMode(_stagger));
	}

	private void CommandSelectedCycleWeaponAimModeInternal()
	{
		ForEachSelectedUnitWithGroupStagger((_unit, _stagger) => _unit.CycleWeaponFireDisciplineMode(_stagger));
	}

	private void ForEachSelectedUnitWithGroupStagger(Action<RtsUnitMember, float> _action)
	{
		if (_action == null)
			return;

		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		bool useGroupStagger = validUnits.Count >= 2;
		for (int i = 0; i < validUnits.Count; i++)
		{
			RtsUnitMember unit = validUnits[i];
			if (unit == null)
				continue;

			float stagger = useGroupStagger ? ResolveUnitGroupCommandStaggerDelay(unit) : 0f;
			_action(unit, stagger);
		}
	}

	private static float ResolveUnitGroupCommandStaggerDelay(RtsUnitMember _unit)
	{
		if (_unit == null)
			return 0f;

		UnitCombatStats combatStats = _unit.GetComponent<UnitCombatStats>();
		return combatStats != null ? combatStats.GetCommandVisionStaggerDelaySeconds() : 0f;
	}

	private Vector3 ResolveFormationDestination(Vector3 _center, Vector3 _offset)
	{
		int areaMask = GetGroupAreaMask(null);
		if (GroupDestinationResolver.TryResolveSlot(
			    _center + _offset,
			    areaMask,
			    m_FormationSlotSampleRadius,
			    0f,
			    null,
			    Vector3.right,
			    Vector3.forward,
			    out Vector3 resolved,
			    out _))
			return resolved;

		return _center + _offset;
	}

	private Vector3 ResolveOrderDestination(
		List<Vector3> _resolvedDestinations,
		int _index,
		Vector3 _center,
		Vector3 _offset)
	{
		if (_resolvedDestinations != null && _index >= 0 && _index < _resolvedDestinations.Count)
			return _resolvedDestinations[_index];

		return ResolveFormationDestination(_center, _offset);
	}

	private FormationLayoutUtility.FormationBuildResult BuildFormationLayout(
		List<RtsUnitMember> _units,
		Vector3 _centerPoint,
		Vector3? _formationForwardOverride,
		bool _forceRebuildBindings = false)
	{
		if (_units == null || _units.Count == 0)
			return new FormationLayoutUtility.FormationBuildResult(new List<Vector3>(), new List<float>());

		if (_units.Count == 1)
		{
			m_GroupMovePreview.Reset();
			return new FormationLayoutUtility.FormationBuildResult(new List<Vector3> { Vector3.zero }, new List<float>());
		}

		float spacing = ResolveCurrentFormationSpacing(_units);
		Vector3 forward = FormationLayoutUtility.ResolveFormationForward(_units, _centerPoint, _formationForwardOverride);

		return BuildFrontageFormationLayout(
			_units,
			_centerPoint,
			forward,
			spacing,
			_forceRebuildBindings);
	}

	private FormationLayoutUtility.FormationBuildResult BuildFrontageFormationLayout(
		List<RtsUnitMember> _units,
		Vector3 _centerPoint,
		Vector3 _forward,
		float _spacing,
		bool _forceRebuild)
	{
		int count = _units.Count;
		int frontage = ResolveCurrentFormationFrontage(count);
		bool cacheMatches = !_forceRebuild &&
		                    m_GroupMovePreview.Matches(
			                    count,
			                    frontage,
			                    _spacing,
			                    _centerPoint,
			                    _forward,
			                    false,
			                    m_GroupPreviewAnchorThreshold,
			                    m_GroupPreviewForwardThresholdDegrees,
			                    m_FormationOrganicStrength);
		if (cacheMatches)
		{
			return new FormationLayoutUtility.FormationBuildResult(
				m_GroupMovePreview.LocalOffsets,
				m_GroupMovePreview.FacingAngles);
		}

		bool hadPreview = m_GroupMovePreview.IsBuilt;
		int oldFrontage = m_GroupMovePreview.Frontage;
		bool sameMembers = hadPreview && m_GroupMovePreview.UnitCount == count && HasSamePreviewMembers(_units);

		m_FormationPreviousSlotScratch.Clear();
		m_FormationPreviousUnitToSlotScratch.Clear();
		if (sameMembers)
		{
			m_FormationPreviousSlotScratch.AddRange(m_GroupMovePreview.SlotWorldDestinations);
			m_FormationPreviousUnitToSlotScratch.AddRange(m_GroupMovePreview.UnitToSlot);
		}

		float sampleRadius = Mathf.Clamp(_spacing * 0.25f, 0.25f, 0.75f);
		GroupLayoutResolution resolution = GroupDestinationResolver.ResolveLayout(
			count,
			frontage,
			_spacing,
			_centerPoint,
			_forward,
			GetGroupAreaMask(_units),
			sampleRadius,
			m_FormationMaxFrontageReduction,
			m_FormationLocalSlotScratch,
			m_FormationWorldSlotScratch,
			m_FormationStatusScratch,
			m_FormationOrganicStrength);

		EnsureUnitToSlotScratch(count);
		bool frontageChanged = oldFrontage != frontage ||
		                       resolution.EffectiveFrontage != frontage;
		if (sameMembers &&
		    frontageChanged &&
		    m_FormationWorldSlotScratch.Count > 0 &&
		    m_FormationPreviousSlotScratch.Count == count)
		{
			GroupSlotAssignment.ReassignToNewSlots(
				m_FormationPreviousSlotScratch,
				m_FormationWorldSlotScratch,
				m_FormationPreviousUnitToSlotScratch,
				_forward,
				m_FormationUnitToSlotScratch);
		}
		else if (sameMembers && HasValidPreviousMapping(m_FormationWorldSlotScratch.Count, count))
		{
			for (int i = 0; i < count; i++)
				m_FormationUnitToSlotScratch[i] = m_FormationPreviousUnitToSlotScratch[i];
		}
		else
		{
			m_FormationUnitPositionScratch.Clear();
			for (int i = 0; i < count; i++)
				m_FormationUnitPositionScratch.Add(_units[i] != null ? _units[i].transform.position : _centerPoint);

			GroupSlotAssignment.AssignInitial(
				m_FormationUnitPositionScratch,
				m_FormationWorldSlotScratch,
				_forward,
				m_FormationUnitToSlotScratch);
		}

		m_GroupMovePreview.Reset();
		m_GroupMovePreview.IsBuilt = true;
		m_GroupMovePreview.UseLegacyLayout = false;
		m_GroupMovePreview.UnitCount = count;
		m_GroupMovePreview.Frontage = frontage;
		m_GroupMovePreview.EffectiveFrontage = resolution.EffectiveFrontage;
		m_GroupMovePreview.OrganicStrength = m_FormationOrganicStrength;
		m_GroupMovePreview.Spacing = _spacing;
		m_GroupMovePreview.Anchor = _centerPoint;
		m_GroupMovePreview.Forward = _forward;
		m_GroupMovePreview.HasUnresolvedSlots = resolution.HasFailures;
		m_GroupMovePreview.Revision++;

		float facingAngle = FormationLayoutUtility.ResolveFormationForwardYawDegrees(_forward);
		for (int i = 0; i < count; i++)
		{
			int slot = ResolveAssignedSlot(m_FormationUnitToSlotScratch[i], m_FormationLocalSlotScratch.Count);
			Vector3 local = slot < m_FormationLocalSlotScratch.Count
				? m_FormationLocalSlotScratch[slot]
				: Vector3.zero;
			Vector3 world = slot < m_FormationWorldSlotScratch.Count
				? m_FormationWorldSlotScratch[slot]
				: _centerPoint + local;
			GroupSlotResolveStatus status = slot < m_FormationStatusScratch.Count
				? m_FormationStatusScratch[slot]
				: GroupSlotResolveStatus.Failed;

			m_GroupMovePreview.LocalOffsets.Add(local);
			m_GroupMovePreview.SlotWorldDestinations.Add(world);
			m_GroupMovePreview.SlotStatuses.Add(status);
			m_GroupMovePreview.FacingAngles.Add(facingAngle);
			m_GroupMovePreview.UnitToSlot.Add(slot);
			m_GroupMovePreview.MemberIds.Add(ResolveSessionUnitId(_units[i]));
		}

		return new FormationLayoutUtility.FormationBuildResult(
			m_GroupMovePreview.LocalOffsets,
			m_GroupMovePreview.FacingAngles);
	}

	private static int ResolveSessionUnitId(RtsUnitMember _unit)
	{
		return _unit != null ? _unit.GetEntityId().GetHashCode() : 0;
	}

	private bool HasSamePreviewMembers(List<RtsUnitMember> _units)
	{
		if (m_GroupMovePreview.MemberIds.Count != _units.Count)
			return false;

		for (int i = 0; i < _units.Count; i++)
		{
			int id = ResolveSessionUnitId(_units[i]);
			if (m_GroupMovePreview.MemberIds[i] != id)
				return false;
		}

		return true;
	}

	private bool HasValidPreviousMapping(int _slotCount, int _unitCount)
	{
		if (m_FormationPreviousUnitToSlotScratch.Count < _unitCount)
			return false;

		for (int i = 0; i < _unitCount; i++)
		{
			int slot = m_FormationPreviousUnitToSlotScratch[i];
			if (slot < 0 || slot >= _slotCount)
				return false;
		}

		return true;
	}

	private void EnsureUnitToSlotScratch(int _count)
	{
		if (m_FormationUnitToSlotScratch.Length < _count)
			m_FormationUnitToSlotScratch = new int[Mathf.NextPowerOfTwo(_count)];
	}

	private static int ResolveAssignedSlot(int _slot, int _slotCount)
	{
		if (_slotCount <= 0)
			return 0;
		if (_slot < 0)
			return 0;
		return _slot < _slotCount ? _slot : _slotCount - 1;
	}

	private float ResolveCurrentFormationSpacing(List<RtsUnitMember> _units)
	{
		float spacing = m_CurrentFormationSpacing > 0f ? m_CurrentFormationSpacing : m_FormationLineSpacing;
		float minimum = ResolveMinimumFormationSpacing(_units);
		float maximum = Mathf.Max(minimum, m_FormationLineSpacingMax);
		spacing = Mathf.Clamp(spacing, minimum, maximum);
		m_CurrentFormationSpacing = spacing;
		return spacing;
	}

	private float ResolveMinimumFormationSpacing(List<RtsUnitMember> _units)
	{
		float maxRadius = 0.5f;
		if (_units != null)
		{
			for (int i = 0; i < _units.Count; i++)
			{
				if (_units[i] != null)
					maxRadius = Mathf.Max(maxRadius, _units[i].AgentRadius);
			}
		}

		return Mathf.Max(
			m_FormationLineSpacingMin,
			2f * maxRadius + Mathf.Max(0f, m_FormationSpacingSafetyMargin));
	}

	private int ResolveCurrentFormationFrontage(int _unitCount)
	{
		int frontage = m_CurrentFormationFrontage;
		if (frontage <= 0 || frontage > _unitCount)
			frontage = GroupFormationLayout.ResolveCompactFrontage(_unitCount);

		m_CurrentFormationFrontage = Mathf.Clamp(frontage, 1, Mathf.Max(1, _unitCount));
		return m_CurrentFormationFrontage;
	}

	private int GetGroupAreaMask(List<RtsUnitMember> _units)
	{
		if (_units != null)
		{
			for (int i = 0; i < _units.Count; i++)
			{
				if (_units[i] != null)
					return _units[i].AgentAreaMask;
			}
		}

		for (int i = 0; i < m_SelectedUnits.Count; i++)
		{
			if (m_SelectedUnits[i] != null)
				return m_SelectedUnits[i].AgentAreaMask;
		}

		return UnityEngine.AI.NavMesh.AllAreas;
	}

	private void InvalidateFormationPreviewBindings()
	{
		m_GroupMovePreview.Reset();
	}

	private static void ApplyFormationSlotArrivalYawToUnits(
		List<RtsUnitMember> _units,
		List<float> _formationFacingAngles,
		bool _applyFormationSlotArrival)
	{
		if (_units == null)
			return;

		for (int i = 0; i < _units.Count; i++)
			_units[i]?.ClearPendingFormationSlotArrivalYaw();

		if (!_applyFormationSlotArrival || _formationFacingAngles == null)
			return;

		for (int i = 0; i < _units.Count && i < _formationFacingAngles.Count; i++)
		{
			RtsUnitMember unit = _units[i];
			if (unit == null)
				continue;

			unit.SetPendingFormationSlotArrivalYaw(_formationFacingAngles[i]);
		}
	}

	private static void ApplyFormationFacingStateAfterMoveOrderSetup(
		List<RtsUnitMember> _units,
		bool _isGroupCtrlFormationFacing,
		RtsUnitMember.FacingArrowMode _facingMode,
		bool _isRunTier)
	{
		if (_units == null || _units.Count == 0)
			return;

		if (_isRunTier || _facingMode == RtsUnitMember.FacingArrowMode.TurnOnArrival)
			return;

		if (_isGroupCtrlFormationFacing)
			ClearNotReadyFormationFacingForUnits(_units);
	}

	private bool IsPreviewCtrlFormationFacingActive()
	{
		return m_PreviewCtrlFormationFacingLatched || IsCtrlPressed() || IsCtrlShiftHeld();
	}

	private void UpdatePreviewShiftEnqueueLatch()
	{
		if (!IsShiftHeld() || !m_IsPreviewingMove)
			return;

		m_PreviewShiftEnqueueLatched = true;
	}

	private void UpdatePreviewPlanLatch()
	{
		if (!IsAltHeld() || !m_IsPreviewingMove)
			return;

		m_PreviewPlanLatched = true;
	}

	private void UpdatePreviewCtrlFormationLatch()
	{
		if (!IsPreviewCtrlFormationFacingActive())
			return;

		if (!m_IsPreviewingMove && !m_IsAwaitingDoubleClick)
			return;

		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		if (validUnits.Count <= 0)
			return;

		bool hasFacingContext = m_IsQuickRotateFacing
		                        || m_HasMoveFacingSet
		                        || m_PreviewFormationForwardOverride.HasValue
		                        || m_HasFormationFacingSet;
		if (!hasFacingContext)
			return;

		bool wasLatched = m_PreviewCtrlFormationFacingLatched;
		m_PreviewCtrlFormationFacingLatched = true;
		if (validUnits.Count >= 2)
			m_PreviewGroupFormationFacingMode = ResolveFormationGroupFacingModeFromModifiers();

		if (!wasLatched && (m_IsPreviewingMove || m_PreviewFormationForwardOverride.HasValue || m_IsQuickRotateFacing))
			UpdateMovePreviewVisuals();
	}

	private static float? ResolveFormationCtrlBaseYaw(Vector3? _formationForwardOverride, float _manualFacingAngle)
	{
		if (_formationForwardOverride.HasValue)
			return FormationLayoutUtility.ResolveFormationForwardYawDegrees(_formationForwardOverride.Value);

		return _manualFacingAngle;
	}

	private static List<float> BuildUniformFacingAngles(int _count, float _angle)
	{
		var angles = new List<float>(_count);
		for (int i = 0; i < _count; i++)
			angles.Add(_angle);
		return angles;
	}

	private static void ForceReadyForGroupManualFormationFacing(List<RtsUnitMember> _units)
	{
		if (_units == null)
			return;

		bool useGroupStagger = _units.Count >= 2;
		for (int i = 0; i < _units.Count; i++)
		{
			RtsUnitMember unit = _units[i];
			if (unit == null || unit.WantsReady)
				continue;

			float stagger = useGroupStagger ? ResolveUnitGroupCommandStaggerDelay(unit) : 0f;
			unit.SetReadyWanted(true, stagger);
		}
	}

	private static void ClearNotReadyFormationFacingForUnits(List<RtsUnitMember> _units)
	{
		if (_units == null)
			return;

		for (int i = 0; i < _units.Count; i++)
		{
			RtsUnitMember unit = _units[i];
			if (unit == null || unit.WantsReady)
				continue;

			unit.ClearFormationFacing();
		}
	}

	private static bool TryResolveArrivalFormationFacing(
		RtsUnitMember _unit,
		int _unitIndex,
		List<float> _formationFacingAngles,
		bool _allowArrivalFormationFacing,
		out float _facingAngle)
	{
		_facingAngle = 0f;
		if (!_allowArrivalFormationFacing || _unit == null)
			return false;
		if (_formationFacingAngles == null || _unitIndex < 0 || _unitIndex >= _formationFacingAngles.Count)
			return false;

		_facingAngle = _formationFacingAngles[_unitIndex];
		return true;
	}

	private LocomotionStance GetNextZTargetStance()
	{
		for (int i = 0; i < m_SelectedUnits.Count; i++)
		{
			RtsUnitMember unit = m_SelectedUnits[i];
			if (unit == null || !unit.TryGetCurrentStance(out LocomotionStance stance))
				continue;
			if (stance != LocomotionStance.Prone)
				return LocomotionStance.Prone;
		}

		return LocomotionStance.Standing;
	}

	private LocomotionStance GetNextCTargetStance()
	{
		bool hasProne = false;
		bool hasNonCrouch = false;

		for (int i = 0; i < m_SelectedUnits.Count; i++)
		{
			RtsUnitMember unit = m_SelectedUnits[i];
			if (unit == null || !unit.TryGetCurrentStance(out LocomotionStance stance))
				continue;

			if (stance == LocomotionStance.Prone)
				hasProne = true;
			if (stance != LocomotionStance.Crouch)
				hasNonCrouch = true;
		}

		if (hasProne)
			return LocomotionStance.Crouch;

		return hasNonCrouch ? LocomotionStance.Crouch : LocomotionStance.Standing;
	}

	private void ToggleUnitSelection(RtsUnitMember _unit, bool refreshAfterToggle = true)
	{
		if (_unit == null || MissionPrepSquadSpawner.IsMissionPrepPresentationMember(_unit))
			return;
		if (!m_SelectedUnits.Contains(_unit) && !UnitFallenStateUtility.IsRtsControllable(_unit))
			return;

		if (m_SelectedUnits.Contains(_unit))
			m_SelectedUnits.Remove(_unit);
		else
			m_SelectedUnits.Add(_unit);

		if (refreshAfterToggle)
			RefreshSelectionState();
	}

	/// <summary>Stage 2.2a: programmatic selection (test seam, no mouse required).</summary>
	public void SetSelection(List<RtsUnitMember> _units)
	{
		ClearAllPathInteractions();
		ClearSelectionVisualsOnly();
		if (_units != null && _units.Count > 0)
			ClearSelectedVehicle();
		m_SelectedUnits.Clear();

		if (_units == null)
		{
			RefreshSelectionState();
			return;
		}

		for (int i = 0; i < _units.Count; i++)
		{
			RtsUnitMember unit = _units[i];
			if (unit == null || !UnitFallenStateUtility.IsRtsControllable(unit))
				continue;
			if (m_SelectedUnits.Contains(unit))
				continue;
			m_SelectedUnits.Add(unit);
		}

		RefreshSelectionState();
	}

	private void RefreshSelectionState()
	{
		ClearSelectionVisualsOnly();

		for (int i = 0; i < m_SelectedUnits.Count; i++)
		{
			RtsUnitMember unit = m_SelectedUnits[i];
			if (unit == null)
				continue;
			unit.SetSelected(true);
		}

		m_SelectedUnits.RemoveAll(_unit =>
			_unit == null || !UnitFallenStateUtility.IsRtsControllable(_unit));

		m_CurrentFormationFrontage = 0;
		InvalidateFormationPreviewBindings();
		PrepareSoloSelectedUnitState();
		SyncActiveInventoryToSelection();
		SelectionChanged?.Invoke();
		RefreshPriorityTargetOnSelectionChange();
	}

	private void PrepareSoloSelectedUnitState()
	{
		if (m_SelectedUnits.Count != 1)
			return;

		RtsUnitMember unit = m_SelectedUnits[0];
		if (unit == null)
			return;

		unit.TryFinalizeIdleNearDestination();
		unit.ClearFormationSync();
		unit.ClearFormationFacing();

		if (!m_IsPreviewingMove)
			InvalidateFormationPreviewBindings();
	}

	private float GetMoveFacingDragThresholdPixels()
	{
		if (m_IsInPlaceFacingPreview)
			return m_InPlaceFacingDragThresholdPixels;

		return m_QuickRotateDragThresholdPixels;
	}

	private static bool IsGroupIdleForInPlaceFacing(List<RtsUnitMember> _units)
	{
		if (_units == null || _units.Count < 2)
			return false;

		for (int i = 0; i < _units.Count; i++)
		{
			RtsUnitMember unit = _units[i];
			if (unit == null)
				return false;
			if (unit.HasQueuedCommands)
				return false;

			UnityEngine.AI.NavMeshAgent agent = unit.GetComponent<UnityEngine.AI.NavMeshAgent>();
			if (agent != null && agent.enabled)
			{
				Vector3 velocity = agent.velocity;
				velocity.y = 0f;
				if (velocity.sqrMagnitude > 0.01f)
					return false;
				continue;
			}

			if (unit.HasActiveMovementIntent)
				return false;
		}

		return true;
	}

	private static List<Vector3> BuildCurrentPositionOffsets(List<RtsUnitMember> _units, Vector3 _center)
	{
		var offsets = new List<Vector3>(_units.Count);
		for (int i = 0; i < _units.Count; i++)
		{
			Vector3 pos = _units[i].transform.position;
			pos.y = _center.y;
			offsets.Add(pos - _center);
		}

		return offsets;
	}

	private bool IsInPlaceFacingPreviewContext(
		List<RtsUnitMember> _units,
		Vector3 _center,
		List<Vector3> _offsets)
	{
		if (_units == null || _offsets == null || _units.Count == 0 || _offsets.Count < _units.Count)
			return false;

		for (int i = 0; i < _units.Count; i++)
		{
			RtsUnitMember unit = _units[i];
			if (unit == null)
				return false;

			Vector3 dest = ResolveFormationDestination(_center, _offsets[i]);
			if (!IsNearMoveDestination(unit.transform.position, dest))
				return false;
		}

		return true;
	}

	private float ScreenDragToWorldYaw(Vector2 _screenDelta, Vector3 _worldAnchor)
	{
		if (_screenDelta.sqrMagnitude < 0.0001f || m_SelectionCamera == null)
			return 0f;

		Vector3 anchorScreen = m_SelectionCamera.WorldToScreenPoint(_worldAnchor);
		Vector3 fromScreen = new Vector3(anchorScreen.x, anchorScreen.y, anchorScreen.z);
		Vector3 toScreen = fromScreen + new Vector3(_screenDelta.x, _screenDelta.y, 0f);

		Ray fromRay = m_SelectionCamera.ScreenPointToRay(fromScreen);
		Ray toRay = m_SelectionCamera.ScreenPointToRay(toScreen);
		Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, _worldAnchor.y, 0f));

		if (!groundPlane.Raycast(fromRay, out float enterFrom) || !groundPlane.Raycast(toRay, out float enterTo))
			return 0f;

		Vector3 fromWorld = fromRay.GetPoint(enterFrom);
		Vector3 toWorld = toRay.GetPoint(enterTo);
		Vector3 direction = toWorld - fromWorld;
		direction.y = 0f;
		if (direction.sqrMagnitude < 0.0001f)
			return 0f;

		return Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
	}

	private void ClearSelectionVisualsOnly()
	{
		IReadOnlyList<RtsUnitMember> units = RtsUnitMember.Instances;
		for (int i = 0; i < units.Count; i++)
		{
			RtsUnitMember unit = units[i];
			if (unit != null)
				unit.SetSelected(false);
		}
	}

	private void SyncActiveInventoryToSelection()
	{
		if (m_InventoryBindings != null)
			m_InventoryBindings.SetSelectionManager(this);

		if (m_InventoryBindings == null)
			return;

		CharacterInventory inventory = TryGetActiveCharacterInventoryForUi();
		if (inventory != null)
		{
			m_InventoryBindings.SetActiveCharacterInventory(inventory);
			return;
		}

		if (m_SelectedVehicle != null && m_SelectedVehicle.Inventory != null)
		{
			m_InventoryBindings.SetActiveVehicleInventory(m_SelectedVehicle.Inventory);
			return;
		}

		m_InventoryBindings.SetActiveCharacterInventory(null);
	}

	/// <summary>Синхронизировать <see cref="InventoryScreenBindings.ActiveCharacterInventory"/> с текущим выделением RTS.</summary>
	public void SyncActiveInventoryForUi()
	{
		SyncActiveInventoryToSelection();
	}

	public CharacterInventory TryGetActiveCharacterInventoryForUi()
	{
		InventoryExchangeController exchange = InventoryExchangeController.Instance;
		if (exchange.IsActive && exchange.PlayerInventory != null && ShouldPinActiveExchangeInventory)
			return exchange.PlayerInventory;

		if (m_PendingExchangePlayerUnit != null)
		{
			CharacterInventory pendingInventory = m_PendingExchangePlayerUnit.CharacterInventory;
			if (pendingInventory != null)
				return pendingInventory;

			if (m_PendingExchangePlayerUnit.TryGetComponent(out pendingInventory))
				return pendingInventory;

			return m_PendingExchangePlayerUnit.GetComponentInChildren<CharacterInventory>(true);
		}

		for (int i = m_SelectedUnits.Count - 1; i >= 0; i--)
		{
			RtsUnitMember unit = m_SelectedUnits[i];
			if (unit == null)
				continue;

			CharacterInventory inventory = unit.CharacterInventory;
			if (inventory != null)
				return inventory;
		}

		return null;
	}

	private static bool IsSlotOnPanel(InventorySlotView _slot, InventoryPanelView _panel)
	{
		if (_panel == null)
			return false;

		var slots = _panel.Slots;
		for (int i = 0; i < slots.Count; i++)
		{
			if (slots[i] == _slot)
				return true;
		}

		return false;
	}

	private bool TryQuickTransferGroundToCharacterInternal(CharacterInventory _inventory, InventorySlotView _slot)
	{
		if (IsExchangeActive)
		{
			VehicleInventory vehiclePartner = GetPartnerVehicleInventory();
			if (vehiclePartner != null)
				return TryQuickTransferVehicleToCharacter(_inventory, _slot, vehiclePartner);

			CharacterInventory partner = GetPartnerInventory();
			if (partner == null)
				return false;

			if (!TryRemovePartnerItemByGroundSlotIndex(
				    -1,
				    _slot,
				    partner,
				    out InventorySlotRuntimeData data,
				    out bool isMainHand,
				    out bool isHead,
				    out bool isBack))
				return false;

			InventorySlotRuntimeData forPlayer = data;
			forPlayer.WorldSource = null;

			if (!_inventory.TryAdd(forPlayer))
			{
				TryRestoreToInventorySlot(partner, isMainHand, isHead, isBack, data);
				RepaintExchangePanels();
				return false;
			}

			InventoryWindowAudioUtility.TryPlayInventoryAddSoundFromSlot(_inventory, forPlayer);

			RepaintExchangePanels();
			return true;
		}

		if (!_slot.TryTakeItem(out InventorySlotRuntimeData dataNormal))
			return false;

		InventorySlotRuntimeData forInventory = dataNormal;
		forInventory.WorldSource = null;

		if (!_inventory.TryAdd(forInventory))
		{
			_slot.SetItem(dataNormal);
			return false;
		}

		InventoryWindowAudioUtility.TryPlayInventoryAddSoundFromSlot(_inventory, forInventory);

		if (dataNormal.WorldSource != null)
			dataNormal.WorldSource.OnTransferredToCharacterInventory();

		m_GroundPanel.NotifyGroundSlotItemTakenAway(_slot);
		_inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
		return true;
	}

	private bool TryQuickTransferVehicleToCharacter(
		CharacterInventory _player,
		InventorySlotView _slot,
		VehicleInventory _vehicle)
	{
		if (!TryResolveVehicleInventorySlot(_slot, _vehicle, out bool isWeapon, out bool isFrontal, out bool isSurround, out int bagIndex))
		{
			Debug.Log($"[VehicleInv] TryQuickTransferVehicleToCharacter: RESOLVE FAILED for slot with item={_slot.Data.Definition?.name}");
			return false;
		}

		Debug.Log($"[VehicleInv] TryQuickTransferVehicleToCharacter: resolved isWeapon={isWeapon} isFrontal={isFrontal} isSurround={isSurround} bagIndex={bagIndex}");

		InventorySlotRuntimeData data;
		if (isWeapon)
		{
			if (!_vehicle.TryRemoveEquipment(VehicleEquipmentSlotId.TurretWeapon, out data))
			{
				Debug.Log($"[VehicleInv] TryRemoveEquipment TurretWeapon failed");
				return false;
			}
		}
		else if (isFrontal)
		{
			if (!_vehicle.TryRemoveEquipment(VehicleEquipmentSlotId.FrontalShield, out data))
			{
				Debug.Log($"[VehicleInv] TryRemoveEquipment FrontalShield failed");
				return false;
			}
		}
		else if (isSurround)
		{
			if (!_vehicle.TryRemoveEquipment(VehicleEquipmentSlotId.SurroundShield, out data))
			{
				Debug.Log($"[VehicleInv] TryRemoveEquipment SurroundShield failed");
				return false;
			}
		}
		else if (!_vehicle.TryRemoveBagAt(bagIndex, out data))
		{
			Debug.Log($"[VehicleInv] TryRemoveBagAt {bagIndex} failed, bagCount={_vehicle.BagCount}");
			return false;
		}

		Debug.Log($"[VehicleInv] Transferring {data.Definition?.name} weight={data.Definition?.WeightKg} to player (bagWeight={_player.BagWeightKg:F1} max={_player.MaxBagWeightKg:F1})");

		data.WorldSource = null;
		if (!_player.TryAdd(data))
		{
			Debug.Log($"[VehicleInv] Player.TryAdd failed — restoring to vehicle");
			if (isWeapon)
				_vehicle.TryEquipExternal(data, VehicleEquipmentSlotId.TurretWeapon);
			else if (isFrontal)
				_vehicle.TryEquipExternal(data, VehicleEquipmentSlotId.FrontalShield);
			else if (isSurround)
				_vehicle.TryEquipExternal(data, VehicleEquipmentSlotId.SurroundShield);
			else
				_vehicle.TryAdd(data);
			RepaintExchangePanels();
			return false;
		}

		Debug.Log($"[VehicleInv] Transfer SUCCESS: {data.Definition?.name} to player");
		RepaintExchangePanels();
		return true;
	}

	private bool TryQuickTransferCharacterToVehicle(
		CharacterInventory _player,
		InventorySlotRuntimeData _data,
		bool _wasMainHand,
		bool _wasHead)
	{
		VehicleInventory vehicle = GetPartnerVehicleInventory();
		if (vehicle == null)
			return false;

		_data.WorldSource = null;
		if (_data.Definition != null && _data.Definition.IsTurretWeapon && !vehicle.HasTurretWeapon)
		{
			if (vehicle.TryEquipExternal(_data, VehicleEquipmentSlotId.TurretWeapon))
			{
				RepaintExchangePanels();
				return true;
			}
		}
		else if (_data.Definition != null && _data.Definition.IsTurretFrontalShield && vehicle.HasTurretWeapon &&
		         !vehicle.HasFrontalShield)
		{
			if (vehicle.TryEquipExternal(_data, VehicleEquipmentSlotId.FrontalShield))
			{
				RepaintExchangePanels();
				return true;
			}
		}
		else if (_data.Definition != null && _data.Definition.IsTurretSurroundShield && !vehicle.HasSurroundShield)
		{
			if (vehicle.TryEquipExternal(_data, VehicleEquipmentSlotId.SurroundShield))
			{
				RepaintExchangePanels();
				return true;
			}
		}

		if (vehicle.TryAdd(_data))
		{
			RepaintExchangePanels();
			return true;
		}

		_player.RestoreAfterFailedDrop(_wasMainHand, _wasHead, false, _data);
		RepaintExchangePanels();
		return false;
	}

	private bool TryQuickTransferCharacterToGroundInternal(CharacterInventory _inventory, InventorySlotView _slot)
	{
		if (!TryResolveCharacterInventorySlot(_slot, _inventory, out bool isMainHand, out bool isHead, out int bagIndex))
			return false;

		InventorySlotRuntimeData data;
		if (isMainHand)
		{
			if (!_inventory.TryRemoveMainHandEquipment(out data))
				return false;
		}
		else if (isHead)
		{
			if (!_inventory.TryRemoveHeadEquipment(out data))
				return false;
		}
		else
		{
			if (!_inventory.TryRemoveBagAt(bagIndex, out data))
				return false;
		}

		if (IsExchangeActive)
		{
			if (GetPartnerVehicleInventory() != null)
				return TryQuickTransferCharacterToVehicle(_inventory, data, isMainHand, isHead);
			return TryCompleteCharacterToPartnerTransfer(_inventory, data, null, isMainHand, isHead);
		}

		return TryCompleteCharacterToGroundTransfer(_inventory, data, null, isMainHand, isHead);
	}

	private static WorldPickupItem SpawnDropWorldPickup(CharacterInventory _inventory, InventorySlotRuntimeData _data)
	{
		ItemDefinition definition = _data.Definition;
		if (definition == null)
			return null;

		_inventory.GetDropWorldPose(out Vector3 position, out Quaternion rotation);
		position += new Vector3(UnityEngine.Random.Range(-0.12f, 0.12f), 0.08f, UnityEngine.Random.Range(-0.12f, 0.12f));
		rotation *= Quaternion.Euler(0f, UnityEngine.Random.Range(-18f, 18f), 0f);
		// Не использовать Instantiate<GameObject>: у битой ссылки на префаб (неверный fileID в .asset) generic бросает InvalidCastException.
		UnityEngine.Object prefabObj = definition.DropWorldPrefab;
		if (prefabObj == null)
			return null;
		UnityEngine.Object instanceObj = UnityEngine.Object.Instantiate(prefabObj, position, rotation);
		GameObject go = instanceObj as GameObject;
		if (go == null && instanceObj is Component instanceComp)
			go = instanceComp.gameObject;
		if (go == null)
			return null;
		PrepareDroppedWorldPickupPhysics(go);
		WorldPickupItem pickup = go.GetComponent<WorldPickupItem>();
		if (pickup == null)
		{
			Destroy(go);
			return null;
		}

		pickup.ConfigureForDroppedFromInventory(_data);
		return pickup;
	}

	private static void PrepareDroppedWorldPickupPhysics(GameObject _root)
	{
		if (_root == null)
			return;

		Rigidbody[] bodies = _root.GetComponentsInChildren<Rigidbody>(true);
		for (int i = 0; i < bodies.Length; i++)
		{
			Rigidbody rb = bodies[i];
			if (rb == null)
				continue;

			rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
			rb.linearVelocity = Vector3.zero;
			rb.angularVelocity = Vector3.zero;
		}
	}

	/// <summary>
	/// Добавить предмет на панель «земля»: UI-ячейка и при наличии <see cref="ItemDefinition.DropWorldPrefab"/> — лут в мире.
	/// Используется при выбросе из сумки и при снятии модулей с оружия.
	/// </summary>
	public bool TryPlaceItemOnGroundPanel(CharacterInventory _inventory, InventorySlotRuntimeData _data)
	{
		if (m_GroundPanel == null || _data.IsEmpty)
			return false;

		if (!TryBuildGroundSlotData(_inventory, _data, out InventorySlotRuntimeData groundData, out WorldPickupItem spawned))
			return false;

		if (!m_GroundPanel.TryAdd(groundData))
		{
			if (spawned != null)
				Destroy(spawned.gameObject);
			return false;
		}

		FinalizeGroundPanelPlacement(spawned);
		InventoryWindowAudioUtility.TryPlayInventoryRemoveSoundFromSlot(_inventory, _data, spawned);
		return true;
	}

	private bool TryCompleteCharacterToGroundTransfer(
		CharacterInventory _inventory,
		InventorySlotRuntimeData _data,
		InventorySlotView _adoptExistingSlotOrNull,
		bool _removedFromMainHandSlot,
		bool _removedFromHeadSlot = false,
		bool _removedFromBackSlot = false)
	{
		if (!TryBuildGroundSlotData(_inventory, _data, out InventorySlotRuntimeData groundData, out WorldPickupItem spawned))
		{
			_inventory.RestoreAfterFailedDrop(_removedFromMainHandSlot, _removedFromHeadSlot, _removedFromBackSlot, _data);
			_inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
			return false;
		}

		// Всегда новая runtime-строка на земле. Не adopt'ить EquipSlot_* — иначе остаётся «Пусто (рюкзак)».
		bool placed = m_GroundPanel.TryAdd(groundData);
		if (!placed)
		{
			_inventory.RestoreAfterFailedDrop(_removedFromMainHandSlot, _removedFromHeadSlot, _removedFromBackSlot, _data);
			_inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
			if (spawned != null)
				Destroy(spawned.gameObject);
			return false;
		}

		ReturnOrDestroyDraggedCharacterSlotAfterGroundTransfer(_adoptExistingSlotOrNull);
		FinalizeGroundPanelPlacement(spawned);
		InventoryWindowAudioUtility.TryPlayRemoveSoundFromSlot(_data, _inventory, spawned, _removedFromMainHandSlot);
		_inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
		RuntimeInventoryModificationCoordinator.Instance?.ScheduleRefreshInlineModificationRowsAfterDrag();
		return true;
	}

	private bool TryCompleteCharacterToWorldDrop(
		CharacterInventory _inventory,
		InventorySlotRuntimeData _data,
		InventorySlotView _adoptExistingSlotOrNull,
		bool _removedFromMainHandSlot,
		bool _removedFromHeadSlot = false,
		bool _removedFromBackSlot = false)
	{
		if (!IsExchangeActive)
		{
			return TryCompleteCharacterToGroundTransfer(
				_inventory,
				_data,
				_adoptExistingSlotOrNull,
				_removedFromMainHandSlot,
				_removedFromHeadSlot,
				_removedFromBackSlot);
		}

		if (!TryBuildGroundSlotData(_inventory, _data, out _, out WorldPickupItem spawned))
		{
			_inventory.RestoreAfterFailedDrop(_removedFromMainHandSlot, _removedFromHeadSlot, _removedFromBackSlot, _data);
			_inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
			return false;
		}

		if (spawned == null)
		{
			_inventory.RestoreAfterFailedDrop(_removedFromMainHandSlot, _removedFromHeadSlot, _removedFromBackSlot, _data);
			_inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
			return false;
		}

		DestroyDetachedDragSlotIfNeeded(_adoptExistingSlotOrNull, m_CharacterInventoryPanel);
		_inventory.RepaintInventoryPanel(m_CharacterInventoryPanel);
		RuntimeInventoryModificationCoordinator.Instance?.ScheduleRefreshInlineModificationRowsAfterDrag();
		return true;
	}

	private bool TryCompletePartnerToWorldDrop(
		CharacterInventory _partnerInventory,
		InventorySlotRuntimeData _data,
		InventorySlotView _adoptExistingSlotOrNull,
		bool _removedFromMainHandSlot,
		bool _removedFromHeadSlot = false,
		bool _removedFromBackSlot = false)
	{
		if (!TryBuildGroundSlotData(_partnerInventory, _data, out _, out WorldPickupItem spawned))
		{
			TryRestoreToInventorySlot(_partnerInventory, _removedFromMainHandSlot, _removedFromHeadSlot, _removedFromBackSlot, _data);
			RepaintExchangePanels();
			return false;
		}

		if (spawned == null)
		{
			TryRestoreToInventorySlot(_partnerInventory, _removedFromMainHandSlot, _removedFromHeadSlot, _removedFromBackSlot, _data);
			RepaintExchangePanels();
			return false;
		}

		InventoryWindowAudioUtility.TryPlayRemoveSoundFromSlot(_data, _partnerInventory, spawned, _removedFromMainHandSlot);
		DestroyDetachedDragSlotIfNeeded(_adoptExistingSlotOrNull, m_GroundPanel);
		RepaintExchangePanels();
		RuntimeInventoryModificationCoordinator.Instance?.ScheduleRefreshInlineModificationRowsAfterDrag();
		return true;
	}

	private static bool TryBuildGroundSlotData(
		CharacterInventory _inventory,
		InventorySlotRuntimeData _data,
		out InventorySlotRuntimeData _groundData,
		out WorldPickupItem _spawned)
	{
		_spawned = null;
		_groundData = _data;
		ItemDefinition definition = _data.Definition;
		if (definition == null || definition.DropWorldPrefab == null)
		{
			_groundData.WorldSource = null;
			return true;
		}

		if (_inventory == null)
			return false;

		_spawned = SpawnDropWorldPickup(_inventory, _data);
		if (_spawned == null)
			return false;

		_groundData.WorldSource = _spawned;
		return true;
	}

	private void FinalizeGroundPanelPlacement(WorldPickupItem _spawned)
	{
		if (_spawned != null)
		{
			_spawned.RegisterListedInGroundUi();
			RegisterSpawnedPickupWithZone(_spawned);
		}

		m_GroundPanel.RebuildContentLayout();
		RuntimeInventoryModificationCoordinator.Instance?.EnsureGroundPanelUiHooks();
		RuntimeInventoryModificationCoordinator.Instance?.OnGroundPanelRepopulated();
	}

	private static void RegisterSpawnedPickupWithZone(WorldPickupItem _spawned)
	{
		if (_spawned == null)
			return;

		CharacterInventory inventory = InventoryScreenBindings.Instance != null
			? InventoryScreenBindings.Instance.GetActiveCharacterInventoryForUi()
			: null;
		if (inventory == null)
			return;

		InventoryPickupZone zone = inventory.GetComponentInChildren<InventoryPickupZone>(true);
		zone?.RegisterPickupOverlap(_spawned);
	}

	private void TrySelectFirstPlayerUnit()
	{
		IReadOnlyList<RtsUnitMember> units = RtsUnitMember.Instances;
		for (int i = 0; i < units.Count; i++)
		{
			RtsUnitMember unit = units[i];
			if (unit == null || !UnitFallenStateUtility.IsRtsControllable(unit))
				continue;

			SetSelection(new List<RtsUnitMember> { unit });
			return;
		}

		SyncActiveInventoryToSelection();
	}

	private bool IsPointerOverUi()
	{
		return m_BlockPointerOverUi && UiPointerUtility.IsPointerOverUi();
	}

	private static bool IsCtrlPressed()
	{
		return Keyboard.current != null &&
		       (Keyboard.current.leftCtrlKey.isPressed || Keyboard.current.rightCtrlKey.isPressed);
	}

	private static bool IsCtrlShiftHeld()
	{
		return IsCtrlPressed() && IsShiftHeld();
	}


	private static void ShowTransientMessage(string _message, float _durationSeconds = 3f)
	{
		if (string.IsNullOrWhiteSpace(_message))
			return;

		s_TransientMessage = _message;
		s_TransientMessageUntilUnscaledTime = Time.unscaledTime + Mathf.Max(0.5f, _durationSeconds);
	}

	private static void DrawTransientMessageIfAny()
	{
		if (string.IsNullOrEmpty(s_TransientMessage) || Time.unscaledTime > s_TransientMessageUntilUnscaledTime)
			return;

		if (s_TransientMessageGuiStyle == null)
		{
			s_TransientMessageGuiStyle = new GUIStyle(GUI.skin.box)
			{
				fontSize = 15,
				alignment = TextAnchor.MiddleCenter,
				wordWrap = true
			};
			s_TransientMessageGuiStyle.normal.textColor = new Color(1f, 0.92f, 0.55f, 1f);
		}

		const float pad = 12f;
		const float height = 42f;
		float width = Mathf.Min(560f, Screen.width - pad * 2f);
		float y = Screen.height * 0.22f;
		GUI.Box(new Rect((Screen.width - width) * 0.5f, y, width, height), s_TransientMessage, s_TransientMessageGuiStyle);
	}

	private static Rect GetSelectionRect(Vector2 _start, Vector2 _end)
	{
		Vector2 topLeft = Vector2.Min(_start, _end);
		Vector2 bottomRight = Vector2.Max(_start, _end);
		return Rect.MinMaxRect(topLeft.x, Screen.height - bottomRight.y, bottomRight.x, Screen.height - topLeft.y);
	}

	private static void DrawScreenRect(Rect _rect, Color _color)
	{
		GUI.color = _color;
		GUI.DrawTexture(_rect, Texture2D.whiteTexture);
		GUI.color = Color.white;
	}

	private static void DrawScreenRectBorder(Rect _rect, float _thickness, Color _color)
	{
		DrawScreenRect(new Rect(_rect.xMin, _rect.yMin, _rect.width, _thickness), _color);
		DrawScreenRect(new Rect(_rect.xMin, _rect.yMax - _thickness, _rect.width, _thickness), _color);
		DrawScreenRect(new Rect(_rect.xMin, _rect.yMin, _thickness, _rect.height), _color);
		DrawScreenRect(new Rect(_rect.xMax - _thickness, _rect.yMin, _thickness, _rect.height), _color);
	}
	#endregion

	#region Grenade Throw
	private void TryEnterGrenadeThrowMode()
	{
		if (m_SelectedUnits.Count == 0)
			return;

		if (TryGetHoveredRoutePlacement(
			    out RtsUnitMember hoverUnit,
			    out int hoverUnitIndex,
			    out int hoverSegmentIndex,
			    out Vector3 hoverWorldPoint))
		{
			UnitGrenadeThrowController hoverController = hoverUnit.GetComponent<UnitGrenadeThrowController>();
			if (hoverController == null || !hoverController.CanStartThrow())
				return;

			GrenadeType hoverType = hoverController.SelectedType;
			if (!hoverController.SetSelectedType(hoverType))
			{
				if (!hoverController.CycleSelectedType())
					return;
				hoverType = hoverController.SelectedType;
			}

			BeginRouteGrenadePlanningFromMenu(
				hoverUnit,
				hoverUnitIndex,
				hoverSegmentIndex,
				hoverWorldPoint,
				hoverType);
			return;
		}

		UnitGrenadeThrowController controller = GetPrimaryThrowController();
		if (controller == null || !controller.CanStartThrow())
			return;

		m_ActiveThrowController = controller;
		m_IsGrenadeThrowMode = true;
		m_SelectedGrenadeType = controller.SelectedType;

		if (!controller.SetSelectedType(m_SelectedGrenadeType))
		{
			if (!controller.CycleSelectedType())
			{
				m_IsGrenadeThrowMode = false;
				m_ActiveThrowController = null;
				return;
			}

			m_SelectedGrenadeType = controller.SelectedType;
		}

		m_IsRouteGrenadePlanning = false;
		m_RouteGrenadePlanningOrigin = controller.transform.position;
		m_RouteGrenadePlanningUnitIndex = -1;
		m_RouteGrenadePlanningSegmentIndex = -1;

		controller.BeginAiming();
		EnsureGrenadeAimMarker();
		if (m_GrenadeAimMarker != null)
			m_GrenadeAimMarker.SetThrowController(controller);
		ShowGrenadeAimMarker();
		PushAimModeEscapeLayer();
	}

	private void CycleGrenadeThrowType()
	{
		if (m_ActiveThrowController == null)
			return;

		if (m_ActiveThrowController.CycleSelectedType())
			m_SelectedGrenadeType = m_ActiveThrowController.SelectedType;
	}

	private void ConfirmGrenadeThrow()
	{
		if (m_ActiveThrowController == null)
			return;

		if (m_IsRouteGrenadePlanning)
		{
			if (m_RouteGrenadePlanningUnitIndex < 0 || m_RouteGrenadePlanningUnitIndex >= m_SelectedUnits.Count)
			{
				CancelGrenadeThrow();
				return;
			}

			RtsUnitMember unit = m_SelectedUnits[m_RouteGrenadePlanningUnitIndex];
			if (unit != null)
			{
				if (!TryResolveGrenadeAimTarget(out Vector3 targetPos))
				{
					CancelGrenadeThrow();
					return;
				}

				float segmentT = 1f;
				unit.TryComputeRouteSegmentT(m_RouteGrenadePlanningSegmentIndex, m_RouteGrenadePlanningOrigin, out segmentT);
				GrenadeRouteOrder order = new GrenadeRouteOrder
				{
					Type = m_SelectedGrenadeType,
					TargetPosition = targetPos,
					RouteWaypointIndex = m_RouteGrenadePlanningSegmentIndex,
					RouteSegmentT = segmentT,
					WaypointPosition = m_RouteGrenadePlanningOrigin
				};
				unit.AddGrenadeOrder(order);
			}

			m_ActiveThrowController.CancelAiming();
		}
		else
		{
			m_ActiveThrowController.ConfirmThrow(false);
		}

		HideGrenadeAimMarker();
		m_IsGrenadeThrowMode = false;
		m_IsRouteGrenadePlanning = false;
		m_ActiveThrowController = null;
		EscapeInputRouter.Remove(this);
	}

	private bool TryResolveGrenadeAimTarget(out Vector3 _targetWorld)
	{
		_targetWorld = Vector3.zero;

		if (m_GrenadeAimMarker != null && m_GrenadeAimMarker.HasValidAimTarget)
		{
			_targetWorld = m_GrenadeAimMarker.LastAimWorldPosition;
			return true;
		}

		if (m_GrenadeAimMarker != null)
		{
			Vector3 markerPos = m_GrenadeAimMarker.MarkerWorldPosition;
			if (markerPos.sqrMagnitude > 0.0001f)
			{
				_targetWorld = markerPos;
				return true;
			}
		}

		// Last resort: sample cursor now so a click without a prior aim frame still works.
		Camera cam = m_SelectionCamera != null ? m_SelectionCamera : Camera.main;
		if (cam == null || Mouse.current == null)
			return false;

		Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
		if (Physics.Raycast(ray, out RaycastHit hit, 500f))
		{
			_targetWorld = hit.point;
			return true;
		}

		Plane groundPlane = new Plane(Vector3.up, Vector3.zero);
		if (groundPlane.Raycast(ray, out float enter))
		{
			_targetWorld = ray.GetPoint(enter);
			return true;
		}

		return false;
	}

	private void CancelGrenadeThrow()
	{
		if (m_ActiveThrowController != null)
			m_ActiveThrowController.CancelAiming();

		HideGrenadeAimMarker();
		m_IsGrenadeThrowMode = false;
		m_IsRouteGrenadePlanning = false;
		m_ActiveThrowController = null;
		EscapeInputRouter.Remove(this);
	}

	#region Rocket Launcher Aim
	private void TryEnterRocketAimMode()
	{
		if (TryGetHoveredRoutePlacement(
			    out RtsUnitMember hoverUnit,
			    out int hoverUnitIndex,
			    out int hoverSegmentIndex,
			    out Vector3 hoverWorldPoint))
		{
			UnitRocketLauncherOrderController hoverController = ResolveRocketController(hoverUnit);
			if (hoverController == null || !hoverController.HasAnyRocketLauncher())
				return;

			m_ActiveRocketController = hoverController;
			m_IsRouteRocketPlanning = true;
			m_RouteRocketPlanningUnitIndex = hoverUnitIndex;
			m_RouteRocketPlanningSegmentIndex = hoverSegmentIndex;
			BeginRocketAimMode(hoverWorldPoint);
			return;
		}

		UnitRocketLauncherOrderController controller = null;
		for (int i = 0; i < m_SelectedUnits.Count; i++)
		{
			UnitRocketLauncherOrderController candidate = ResolveRocketController(m_SelectedUnits[i]);
			if (candidate != null && candidate.HasAnyRocketLauncher())
			{
				controller = candidate;
				break;
			}
		}

		if (controller == null)
		{
			ShowTransientMessage("Нет гранатомёта или ракеты у выделенного юнита");
			return;
		}

		m_ActiveRocketController = controller;
		m_IsRouteRocketPlanning = false;
		m_RouteRocketPlanningUnitIndex = -1;
		m_RouteRocketPlanningSegmentIndex = -1;
		BeginRocketAimMode(controller.transform.position + Vector3.up * 1.4f);
	}

	private void BeginRocketAimMode(Vector3 _origin)
	{
		if (m_IsPreviewingMove)
			CancelMovePreview();
		if (m_IsRotateToPointMode)
			ExitRotateToPointMode();

		m_IsRocketAimMode = true;
		m_RouteRocketPlanningOrigin = _origin;
		m_RocketAimIgnoreColliders = m_ActiveRocketController != null
			? m_ActiveRocketController.GetComponentsInChildren<Collider>(true)
			: null;
		EnsureRocketAimMarker();
		if (m_RocketAimMarker != null)
			m_RocketAimMarker.SetController(m_ActiveRocketController);
		ShowRocketAimMarker();
		PushAimModeEscapeLayer();
	}

	private static UnitRocketLauncherOrderController ResolveRocketController(RtsUnitMember _unit)
	{
		if (_unit == null)
			return null;
		UnitRocketLauncherOrderController controller = _unit.GetComponent<UnitRocketLauncherOrderController>();
		if (controller == null)
			controller = _unit.GetComponentInChildren<UnitRocketLauncherOrderController>();
		return controller;
	}

	private void UpdateRocketAimAiming()
	{
		if (m_ActiveRocketController == null || m_RocketAimMarker == null)
			return;

		RocketLauncherData data = m_ActiveRocketController.Data;
		RocketLauncherType type = m_ActiveRocketController.ResolveOrderPreviewLauncherType();
		UnitVision vision = m_ActiveRocketController.GetComponentInParent<UnitVision>();
		float maxRange = vision != null ? vision.ResolvedMaxRange : 500f;
		Vector3 origin = m_IsRouteRocketPlanning
			? m_RouteRocketPlanningOrigin + Vector3.up * 1.4f
			: m_ActiveRocketController.transform.position +
			  Vector3.up * 1.4f +
			  m_ActiveRocketController.transform.forward * 0.5f;

		m_RocketAimMarker.SetColor(data != null ? data.AimMarkerColor : new Color(1f, 0.55f, 0.1f, 0.95f));
		m_RocketAimMarker.UpdateAiming(origin, data, type, maxRange, m_RocketAimIgnoreColliders);
	}

	private void HandleRocketAimInput()
	{
		if (Mouse.current == null)
			return;

		if (Keyboard.current != null &&
		    (Keyboard.current.fKey.wasPressedThisFrame ||
		     Keyboard.current.hKey.wasPressedThisFrame))
		{
			CancelRocketAim();
			return;
		}

		if (Mouse.current.rightButton.wasPressedThisFrame)
		{
			CancelRocketAim();
			return;
		}

		if (Mouse.current.leftButton.wasReleasedThisFrame && !IsPointerOverUi())
			ConfirmRocketAim();
	}

	private void ConfirmRocketAim()
	{
		if (m_ActiveRocketController == null || m_RocketAimMarker == null)
		{
			CancelRocketAim();
			return;
		}

		if (!m_RocketAimMarker.HasValidAimTarget)
		{
			ShowTransientMessage("Точка вне досягаемости гранатомёта");
			return;
		}

		Vector3 targetPoint = m_RocketAimMarker.LastAimWorldPosition;
		if (m_IsRouteRocketPlanning)
		{
			if (m_RouteRocketPlanningUnitIndex >= 0 &&
			    m_RouteRocketPlanningUnitIndex < m_SelectedUnits.Count)
			{
				RtsUnitMember unit = m_SelectedUnits[m_RouteRocketPlanningUnitIndex];
				if (unit != null &&
				    m_ActiveRocketController.TryGetBestLauncherBagIndex(out int bagIndex))
				{
					float segmentT = 1f;
					unit.TryComputeRouteSegmentT(
						m_RouteRocketPlanningSegmentIndex,
						m_RouteRocketPlanningOrigin,
						out segmentT);
					ItemInstanceState launcherInstance = null;
					CharacterInventory inventory = unit.CharacterInventory;
					if (inventory != null && bagIndex >= 0 && bagIndex < inventory.BagCount)
						launcherInstance = inventory.BagItems[bagIndex].InstanceState;
					unit.AddRocketLauncherOrder(new RocketLauncherRouteOrder
					{
						BagIndex = bagIndex,
						LauncherInstance = launcherInstance,
						RouteSegmentIndex = m_RouteRocketPlanningSegmentIndex,
						RouteSegmentT = segmentT,
						WaypointPosition = m_RouteRocketPlanningOrigin,
						TargetPosition = targetPoint,
						HasTargetPosition = true
					});
				}
			}
		}
		else
		{
			if (!m_ActiveRocketController.TryStartManualPointOrder(targetPoint, out RocketLauncherOrderDeny deny))
			{
				ShowTransientMessage(deny == RocketLauncherOrderDeny.NoRocket
					? "Нет заряженной ракеты или ракеты в сумке"
					: "Не удалось начать приказ РПГ");
			}
		}

		CancelRocketAim();
	}

	private void CancelRocketAim()
	{
		HideRocketAimMarker();
		m_IsRocketAimMode = false;
		m_IsRouteRocketPlanning = false;
		m_ActiveRocketController = null;
		m_RocketAimIgnoreColliders = null;
		EscapeInputRouter.Remove(this);
	}

	private void EnsureRocketAimMarker()
	{
		if (m_RocketAimMarker != null)
			return;

		GameObject markerGo = new GameObject("RocketAimMarkerController");
		m_RocketAimMarker = markerGo.AddComponent<RocketLauncherAimMarkerController>();
		m_RocketAimMarker.Initialize(
			m_SelectionCamera,
			m_ActiveRocketController,
			m_GrenadeAimMarkerPrefab);
	}

	private void ShowRocketAimMarker()
	{
		m_RocketAimMarker?.Show();
	}

	private void HideRocketAimMarker()
	{
		m_RocketAimMarker?.Hide();
	}

	private void DrawRocketAimModeIndicator()
	{
		if (!m_IsRocketAimMode)
			return;

		if (s_RtsHintsGuiStyle == null)
		{
			s_RtsHintsGuiStyle = new GUIStyle(GUI.skin.box)
			{
				fontSize = 16,
				fontStyle = FontStyle.Bold,
				alignment = TextAnchor.MiddleCenter
			};
			s_RtsHintsGuiStyle.normal.textColor = Color.white;
		}

		float width = Mathf.Min(620f, Screen.width - 24f);
		float x = (Screen.width - width) * 0.5f;
		GUI.backgroundColor = new Color(1f, 0.55f, 0.1f, 0.5f);
		GUI.Box(new Rect(x, 8f, width, 30f), "ГРАНАТОМЁТ: выбор точки", s_RtsHintsGuiStyle);
		s_RtsHintsGuiStyle.fontSize = 13;
		GUI.Box(new Rect(x, 40f, width, 22f),
			"ЛКМ — выстрел по любой точке  |  ПКМ / F / Esc / H — отмена",
			s_RtsHintsGuiStyle);
		GUI.backgroundColor = Color.white;
	}
	#endregion

	#region Escape Routing
	private void PushAimModeEscapeLayer()
	{
		EscapeInputRouter.Push(this, HandleAimModeEscape);
	}

	private bool HandleAimModeEscape()
	{
		if (!m_IsGrenadeThrowMode && !m_IsRocketAimMode)
		{
			EscapeInputRouter.Remove(this);
			return false;
		}

		if (m_IsGrenadeThrowMode)
			CancelGrenadeThrow();
		else
			CancelRocketAim();

		return true;
	}
	#endregion

	public void ToggleRotateToPointMode()
	{
		if (m_IsRotateToPointMode)
		{
			ExitRotateToPointMode();
			return;
		}

		EnterRotateToPointMode();
	}

	private void EnterRotateToPointMode()
	{
		if (m_SelectedUnits.Count == 0)
			return;

		if (m_IsGrenadeThrowMode)
			CancelGrenadeThrow();
		if (m_IsPreviewingMove)
			CancelMovePreview();

		ClearRotateToPointVisuals();
		m_IsRotateToPointMode = true;
		EnsureRotateToPointAimMarker();
		UpdateRotateToPointAimVisualsFromCursor();
	}

	private void ExitRotateToPointMode()
	{
		m_IsRotateToPointMode = false;
		ClearRotateToPointVisuals();
	}

	private void HandleRotateToPointInput()
	{
		if (Mouse.current == null || m_SelectionCamera == null)
			return;

		Vector2 mousePosition = Mouse.current.position.ReadValue();
		Ray ray = m_SelectionCamera.ScreenPointToRay(mousePosition);
		bool hitGround = Physics.Raycast(ray, out RaycastHit hit, 2000f, m_CommandGroundMask, QueryTriggerInteraction.Ignore);

		if (Keyboard.current != null &&
		    (Keyboard.current.qKey.wasPressedThisFrame ||
		     Keyboard.current.fKey.wasPressedThisFrame))
		{
			ExitRotateToPointMode();
			return;
		}

		if (hitGround)
			UpdateRotateToPointAimVisuals(hit.point);

		if (Mouse.current.leftButton.wasPressedThisFrame && !IsPointerOverUi() && hitGround)
		{
			CommandSelectedRotateToPoint(hit.point);
			m_LeftMouseDownScreen = Mouse.current.position.ReadValue();
			m_LeftMouseStartedOverUi = true;
			ExitRotateToPointMode();
		}
	}

	private void EnsureRotateToPointAimMarker()
	{
		if (m_RotateToPointAimMarker != null)
			return;

		m_RotateToPointAimMarker = CreateRotateToPointMarkerInternal();
		if (m_RotateToPointAimMarker != null)
			m_RotateToPointAimMarker.SetActive(false);
	}

	private void UpdateRotateToPointAimVisualsFromCursor()
	{
		if (Mouse.current == null || m_SelectionCamera == null)
			return;

		Ray ray = m_SelectionCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
		if (Physics.Raycast(ray, out RaycastHit hit, 2000f, m_CommandGroundMask, QueryTriggerInteraction.Ignore))
			UpdateRotateToPointAimVisuals(hit.point);
	}

	private void UpdateRotateToPointAimVisuals(Vector3 _worldPoint)
	{
		if (m_RotateToPointAimMarker != null)
		{
			m_RotateToPointAimMarker.SetActive(true);
			m_RotateToPointAimMarker.transform.position = _worldPoint + Vector3.up * 0.05f;
		}

		List<RtsUnitMember> validUnits = RefreshRotateToPointValidUnits();
		EnsureRotateToPointPreviewArrows(validUnits.Count);

		for (int i = 0; i < m_RotateToPointPreviewArrows.Count; i++)
		{
			LineRenderer line = m_RotateToPointPreviewArrows[i];
			if (line == null)
				continue;

			if (i >= validUnits.Count || validUnits[i] == null)
			{
				line.enabled = false;
				continue;
			}

			Vector3 anchor = validUnits[i].transform.position;
			Vector3 toPoint = _worldPoint - anchor;
			toPoint.y = 0f;
			if (toPoint.sqrMagnitude < 0.0001f)
			{
				line.enabled = false;
				continue;
			}

			float angle = Mathf.Atan2(toPoint.x, toPoint.z) * Mathf.Rad2Deg;
			RtsUnitMember.GetFacingArrowShaftEndpoints(
				anchor,
				angle,
				RtsUnitMember.FacingArrowMode.TurnOverDistance,
				Vector3.zero,
				false,
				out Vector3 shaftStart,
				out Vector3 shaftEnd);

			line.startColor = s_RotateToPointArrowColor;
			line.endColor = s_RotateToPointArrowColor;
			line.enabled = true;
			line.SetPosition(0, shaftStart);
			line.SetPosition(1, shaftEnd);
		}
	}

	private List<RtsUnitMember> RefreshRotateToPointValidUnits()
	{
		m_RotateToPointValidUnits.Clear();
		for (int i = 0; i < m_SelectedUnits.Count; i++)
		{
			RtsUnitMember unit = m_SelectedUnits[i];
			if (unit != null && UnitFallenStateUtility.IsRtsControllable(unit))
				m_RotateToPointValidUnits.Add(unit);
		}

		return m_RotateToPointValidUnits;
	}

	private void EnsureRotateToPointPreviewArrows(int _count)
	{
		while (m_RotateToPointPreviewArrows.Count < _count)
		{
			GameObject go = new GameObject("RotateToPointPreviewArrow");
			go.transform.SetParent(transform, false);
			LineRenderer line = go.AddComponent<LineRenderer>();
			line.positionCount = 2;
			line.startWidth = 0.02f;
			line.endWidth = 0.02f;
			line.sharedMaterial = ResolveRotateToPointPreviewArrowMaterial();
			line.startColor = s_RotateToPointArrowColor;
			line.endColor = s_RotateToPointArrowColor;
			line.enabled = false;
			m_RotateToPointPreviewArrows.Add(line);
		}
	}

	private Material ResolveRotateToPointPreviewArrowMaterial()
	{
		if (m_RotateToPointPreviewArrowMaterial != null)
			return m_RotateToPointPreviewArrowMaterial;

		Shader shader = Shader.Find("Sprites/Default");
		if (shader != null)
			m_RotateToPointPreviewArrowMaterial = new Material(shader);
		return m_RotateToPointPreviewArrowMaterial;
	}

	private GameObject CreateRotateToPointMarkerInternal()
	{
		GameObject marker = m_DestinationMarkerPrefab != null
			? Instantiate(m_DestinationMarkerPrefab)
			: null;

		if (marker == null)
		{
			marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
			marker.name = "RotateToPointMarker";
			marker.transform.localScale = new Vector3(0.55f, 0.02f, 0.55f);
			Renderer renderer = marker.GetComponent<Renderer>();
			if (renderer != null)
			{
				renderer.material = new Material(Shader.Find("Sprites/Default"));
				renderer.material.color = new Color(1f, 0.65f, 0.1f, 0.85f);
			}
		}

		Collider[] colliders = marker.GetComponentsInChildren<Collider>();
		for (int i = 0; i < colliders.Length; i++)
			Destroy(colliders[i]);

		return marker;
	}

	private void ClearRotateToPointVisuals()
	{
		if (m_RotateToPointAimMarker != null)
		{
			Destroy(m_RotateToPointAimMarker);
			m_RotateToPointAimMarker = null;
		}

		for (int i = 0; i < m_RotateToPointPreviewArrows.Count; i++)
		{
			if (m_RotateToPointPreviewArrows[i] != null)
				Destroy(m_RotateToPointPreviewArrows[i].gameObject);
		}
		m_RotateToPointPreviewArrows.Clear();
	}

	private void CommandSelectedRotateToPoint(Vector3 _worldPoint)
	{
		List<RtsUnitMember> validUnits = GetValidSelectedUnits();
		bool isGroup = validUnits.Count >= 2;

		for (int i = 0; i < validUnits.Count; i++)
		{
			RtsUnitMember unit = validUnits[i];
			if (unit == null)
				continue;

			Vector3 toPoint = _worldPoint - unit.transform.position;
			toPoint.y = 0f;
			if (toPoint.sqrMagnitude < 0.0001f)
				continue;

			float angle = Mathf.Atan2(toPoint.x, toPoint.z) * Mathf.Rad2Deg;
			float stagger = isGroup ? ResolveUnitGroupCommandStaggerDelay(unit) : 0f;
			unit.IssueYellowFacingCheckOrder(angle, stagger, _showFacingIndicator: true);
		}
	}

	private void SetPriorityTarget(Transform _target)
	{
		if (_target == null)
		{
			ClearPriorityTarget();
			return;
		}

		Transform previous = m_PriorityTargetTransform;
		m_PriorityTargetTransform = _target;

		if (previous != null && previous != _target)
			DestroyPriorityTargetMarker();

		CreatePriorityTargetMarker();

		ApplyPriorityTargetToSelectedUnits();
	}

	private void ClearPriorityTarget()
	{
		if (m_PriorityTargetTransform != null)
		{
			ClearPriorityTargetFromSelectedUnits();
			DestroyPriorityTargetMarker();
			m_PriorityTargetTransform = null;
		}
	}

	private void CreatePriorityTargetMarker()
	{
		if (m_PriorityTargetTransform == null)
			return;

		DestroyPriorityTargetMarker();

		m_PriorityTargetMarker = m_DestinationMarkerPrefab != null
			? Instantiate(m_DestinationMarkerPrefab)
			: null;

		if (m_PriorityTargetMarker == null)
		{
			m_PriorityTargetMarker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
			m_PriorityTargetMarker.name = "PriorityTargetMarker";
			m_PriorityTargetMarker.transform.localScale = new Vector3(0.55f, 0.02f, 0.55f);
			Renderer renderer = m_PriorityTargetMarker.GetComponent<Renderer>();
			if (renderer != null)
			{
				renderer.material = new Material(Shader.Find("Sprites/Default"));
				renderer.material.color = new Color(1f, 0.12f, 0.08f, 0.9f);
			}
		}

		Collider[] colliders = m_PriorityTargetMarker.GetComponentsInChildren<Collider>();
		for (int i = 0; i < colliders.Length; i++)
			Destroy(colliders[i]);

		UpdatePriorityTargetMarkerPosition();
	}

	private void UpdatePriorityTargetMarkerPosition()
	{
		if (m_PriorityTargetTransform == null || m_PriorityTargetMarker == null)
			return;

		m_PriorityTargetMarker.transform.position =
			m_PriorityTargetTransform.position + Vector3.up * 2.5f;
	}

	private void UpdatePriorityTargetMarkerIfNeeded()
	{
		if (m_PriorityTargetTransform == null ||
		    m_PriorityTargetTransform.gameObject == null)
		{
			ClearPriorityTarget();
			return;
		}

		UpdatePriorityTargetMarkerPosition();
	}

	private void DestroyPriorityTargetMarker()
	{
		if (m_PriorityTargetMarker != null)
		{
			Destroy(m_PriorityTargetMarker);
			m_PriorityTargetMarker = null;
		}
	}

	private void ApplyPriorityTargetToSelectedUnits()
	{
		if (m_PriorityTargetTransform == null)
			return;

		for (int i = 0; i < m_SelectedUnits.Count; i++)
		{
			RtsUnitMember unit = m_SelectedUnits[i];
			if (unit == null)
				continue;

			TargetSelector selector = unit.GetComponent<TargetSelector>();
			UnitVision vision = unit.GetComponent<UnitVision>();
			if (selector != null)
			{
				selector.ForcedPriorityTarget = m_PriorityTargetTransform;
				selector.ClearSelectionAndNotifyIfHadTarget();
				vision?.RequestImmediateScan();
			}
		}
	}

	private void ClearPriorityTargetFromSelectedUnits()
	{
		for (int i = 0; i < m_SelectedUnits.Count; i++)
		{
			RtsUnitMember unit = m_SelectedUnits[i];
			if (unit == null)
				continue;

			TargetSelector selector = unit.GetComponent<TargetSelector>();
			if (selector != null)
				selector.ForcedPriorityTarget = null;
		}
	}

	private void RefreshPriorityTargetOnSelectionChange()
	{
		if (m_PriorityTargetTransform != null)
			ApplyPriorityTargetToSelectedUnits();
	}

	private static bool IsEnemyUnit(RtsUnitMember _unit)
	{
		if (_unit == null)
			return false;

		UnitTeam unitTeam = _unit.GetComponent<UnitTeam>();
		return unitTeam != null && unitTeam.Team == UnitTeamId.Enemy;
	}

	private void HandleGrenadeThrowInput()
	{
		if (Mouse.current == null)
			return;

		if (Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame)
		{
			CycleGrenadeThrowType();
			return;
		}

		if (Keyboard.current != null &&
		    Keyboard.current.fKey.wasPressedThisFrame)
		{
			CancelGrenadeThrow();
			return;
		}

		if (Mouse.current.leftButton.wasReleasedThisFrame && !IsPointerOverUi())
		{
			ConfirmGrenadeThrow();
			return;
		}

		if (Mouse.current.rightButton.wasPressedThisFrame)
		{
			CancelGrenadeThrow();
			return;
		}
	}

	private void UpdateGrenadeThrowAiming()
	{
		if (m_ActiveThrowController == null || m_GrenadeAimMarker == null)
			return;

		Color color = m_GrenadeThrowData != null
			? m_GrenadeThrowData.GetMarkerColor(m_SelectedGrenadeType)
			: Color.white;

		m_GrenadeAimMarker.SetColor(color);

		float releaseHeight = m_GrenadeThrowData != null ? m_GrenadeThrowData.ReleaseHeight : 1.5f;
		float arcHeight = m_GrenadeThrowData != null ? m_GrenadeThrowData.ArcHeight : 3f;
		float minRange = m_GrenadeThrowData != null ? m_GrenadeThrowData.MinRange : 5f;
		float maxRange = m_GrenadeThrowData != null ? m_GrenadeThrowData.MaxRange : 35f;

		Vector3 throwerPos = m_IsRouteGrenadePlanning
			? m_RouteGrenadePlanningOrigin
			: m_ActiveThrowController.transform.position;

		m_GrenadeAimMarker.UpdateAiming(
			throwerPos,
			releaseHeight,
			arcHeight,
			minRange,
			maxRange);
	}

	private UnitGrenadeThrowController GetPrimaryThrowController()
	{
		for (int i = 0; i < m_SelectedUnits.Count; i++)
		{
			RtsUnitMember unit = m_SelectedUnits[i];
			if (unit == null)
				continue;

			UnitGrenadeThrowController controller = unit.GetComponent<UnitGrenadeThrowController>();
			if (controller != null && controller.CanStartThrow())
				return controller;
		}

		return null;
	}

	private void EnsureGrenadeAimMarker()
	{
		if (m_GrenadeAimMarker != null)
			return;

		GameObject markerGo = new GameObject("GrenadeAimMarkerController");
		m_GrenadeAimMarker = markerGo.AddComponent<GrenadeAimMarkerController>();
		m_GrenadeAimMarker.Initialize(m_SelectionCamera, m_ActiveThrowController, m_GrenadeAimMarkerPrefab);
	}

	private void ShowGrenadeAimMarker()
	{
		if (m_GrenadeAimMarker != null)
			m_GrenadeAimMarker.Show();
	}

	private void HideGrenadeAimMarker()
	{
		if (m_GrenadeAimMarker != null)
			m_GrenadeAimMarker.Hide();
	}

	private bool IsTacticalPauseActive()
	{
		return GamePauseState.IsTacticalPaused;
	}

	private bool IsCursorOverRouteSegment()
	{
		return m_IsHoveringPathSegment;
	}

	/// <summary>
	/// True when the route edit marker is visible under the cursor (after hover delay).
	/// Keyboard hotkeys can queue the same route orders as the RMB menu at this point.
	/// </summary>
	private bool TryGetHoveredRoutePlacement(
		out RtsUnitMember _unit,
		out int _unitIndex,
		out int _segmentIndex,
		out Vector3 _worldPoint)
	{
		_unit = null;
		_unitIndex = -1;
		_segmentIndex = -1;
		_worldPoint = default;

		if (!m_IsHoveringPathSegment)
			return false;
		if (m_HoveredUnitIndex < 0 || m_HoveredUnitIndex >= m_SelectedUnits.Count)
			return false;
		if (m_HoveredSegmentIndex < 0)
			return false;

		_unit = m_SelectedUnits[m_HoveredUnitIndex];
		if (_unit == null)
			return false;

		_unitIndex = m_HoveredUnitIndex;
		_segmentIndex = m_HoveredSegmentIndex;
		_worldPoint = m_HoveredSegmentWorldPoint;
		return true;
	}

	/// <summary>
	/// Places a route-menu order at the hovered marker without opening the menu.
	/// Returns false when the cursor is not on a route marker (caller should run the immediate command).
	/// </summary>
	private bool TryQueueRouteOrderFromKeyboardHover(RouteInteractionMenuAction _action)
	{
		if (!TryGetHoveredRoutePlacement(
			    out RtsUnitMember unit,
			    out _,
			    out int segmentIndex,
			    out Vector3 worldPoint))
			return false;

		object payload = null;
		switch (_action)
		{
			case RouteInteractionMenuAction.RocketLauncher:
			{
				UnitRocketLauncherOrderController rocketController =
					unit.GetComponent<UnitRocketLauncherOrderController>();
				if (rocketController == null)
					rocketController = unit.GetComponentInChildren<UnitRocketLauncherOrderController>();
				if (rocketController == null ||
				    !rocketController.TryGetBestLauncherBagIndex(out int bagIndex))
					return true; // hover consumed, nothing to queue
				payload = bagIndex;
				break;
			}

			case RouteInteractionMenuAction.Reload:
			case RouteInteractionMenuAction.MagazineRefill:
				break;

			default:
				return false;
		}

		HandleRouteInteractionMenuAction(_action, unit, segmentIndex, worldPoint, payload);
		return true;
	}

	private void UpdateGrenadeOrderHover()
	{
		if (m_SelectedUnits.Count == 0 || Mouse.current == null || m_SelectionCamera == null)
		{
			ClearGrenadeOrderHover();
			return;
		}

		Vector2 mousePos = Mouse.current.position.ReadValue();
		Vector2 guiMouse = new Vector2(mousePos.x, Screen.height - mousePos.y);

		for (int ui = 0; ui < m_SelectedUnits.Count; ui++)
		{
			RtsUnitMember unit = m_SelectedUnits[ui];
			if (unit == null)
				continue;

			if (TryHoverRouteOrder(unit, ui, RouteOrderMarkerKind.Grenade, unit.GrenadeOrderCount, unit.TryGetGrenadeOrderWorldPosition, guiMouse))
				return;
			if (TryHoverRouteOrder(unit, ui, RouteOrderMarkerKind.Reload, unit.ReloadOrderCount, unit.TryGetReloadOrderWorldPosition, guiMouse))
				return;
			if (TryHoverRouteOrder(unit, ui, RouteOrderMarkerKind.Locomotion, unit.LocomotionOrderCount, unit.TryGetLocomotionOrderWorldPosition, guiMouse))
				return;
			if (TryHoverRouteOrder(unit, ui, RouteOrderMarkerKind.Refill, unit.RefillOrderCount, unit.TryGetRefillOrderWorldPosition, guiMouse))
				return;
			if (TryHoverRouteOrder(unit, ui, RouteOrderMarkerKind.RocketLauncher, unit.RocketLauncherOrderCount, unit.TryGetRocketLauncherOrderWorldPosition, guiMouse))
				return;
		}

		ClearGrenadeOrderHover();
	}

	private delegate bool TryGetRouteOrderWorldPositionDelegate(int _index, out Vector3 _worldPos);

	private bool TryHoverRouteOrder(
		RtsUnitMember _unit,
		int _unitIndex,
		RouteOrderMarkerKind _kind,
		int _count,
		TryGetRouteOrderWorldPositionDelegate _tryGetWorldPos,
		Vector2 _guiMouse)
	{
		for (int oi = 0; oi < _count; oi++)
		{
			if (!_tryGetWorldPos(oi, out Vector3 worldPos))
				continue;

			Vector3 screenPos = m_SelectionCamera.WorldToScreenPoint(worldPos);
			if (screenPos.z < 0f)
				continue;

			Vector2 guiPos = new Vector2(screenPos.x, Screen.height - screenPos.y);
			if (Vector2.Distance(_guiMouse, guiPos) >= m_PathHoverThresholdPixels)
				continue;

			if (m_HoveredGrenadeOrderUnitIndex != _unitIndex ||
			    m_HoveredGrenadeOrderIndex != oi ||
			    m_HoveredRouteOrderKind != _kind)
			{
				m_HoveredGrenadeOrderUnitIndex = _unitIndex;
				m_HoveredGrenadeOrderIndex = oi;
				m_HoveredRouteOrderKind = _kind;
				m_GrenadeOrderHoverStartTime = Time.unscaledTime;
				m_IsGrenadeOrderDeleteButtonVisible = false;
			}

			if (!m_IsGrenadeOrderDeleteButtonVisible &&
			    Time.unscaledTime - m_GrenadeOrderHoverStartTime >= m_GrenadeOrderHoverDelay)
			{
				m_IsGrenadeOrderDeleteButtonVisible = true;
				float buttonX = screenPos.x - m_GrenadeOrderDeleteButtonSize * 0.5f;
				float buttonY = Screen.height - screenPos.y - m_GrenadeOrderDeleteButtonSize - 10f;
				m_GrenadeOrderDeleteButtonScreenRect = new Rect(buttonX, buttonY, m_GrenadeOrderDeleteButtonSize, m_GrenadeOrderDeleteButtonSize);
			}

			return true;
		}

		return false;
	}

	private void ClearGrenadeOrderHover()
	{
		m_HoveredGrenadeOrderUnitIndex = -1;
		m_HoveredGrenadeOrderIndex = -1;
		m_HoveredRouteOrderKind = RouteOrderMarkerKind.Grenade;
		m_IsGrenadeOrderDeleteButtonVisible = false;
	}

	private void DrawRouteOrderMarkersIfAny()
	{
		if (m_SelectedUnits.Count == 0 || m_SelectionCamera == null)
			return;

		if (s_RouteOrderMarkerGuiStyle == null)
		{
			s_RouteOrderMarkerGuiStyle = new GUIStyle(GUI.skin.box)
			{
				fontSize = 11,
				alignment = TextAnchor.MiddleCenter,
				fontStyle = FontStyle.Bold
			};
			s_RouteOrderMarkerGuiStyle.normal.textColor = Color.white;
		}

		for (int ui = 0; ui < m_SelectedUnits.Count; ui++)
		{
			RtsUnitMember unit = m_SelectedUnits[ui];
			if (unit == null)
				continue;

			DrawRouteOrderMarkerSet(unit.GrenadeOrderCount, unit.TryGetGrenadeOrderWorldPosition, "G", new Color(0.85f, 0.35f, 0.15f, 0.9f));
			DrawRouteOrderMarkerSet(unit.ReloadOrderCount, unit.TryGetReloadOrderWorldPosition, "R", new Color(0.2f, 0.85f, 0.7f, 0.9f));
			DrawRouteOrderMarkerSet(unit.LocomotionOrderCount, unit.TryGetLocomotionOrderWorldPosition, "M", new Color(0.35f, 0.75f, 1f, 0.9f));
			DrawRouteOrderMarkerSet(unit.RefillOrderCount, unit.TryGetRefillOrderWorldPosition, "A", new Color(1f, 0.55f, 0.15f, 0.9f));
			DrawRouteOrderMarkerSet(unit.RocketLauncherOrderCount, unit.TryGetRocketLauncherOrderWorldPosition, "H", new Color(0.75f, 0.25f, 0.9f, 0.9f));
		}
	}

	private void DrawRouteOrderMarkerSet(
		int _count,
		TryGetRouteOrderWorldPositionDelegate _tryGetWorldPos,
		string _label,
		Color _color)
	{
		const float size = 18f;
		for (int i = 0; i < _count; i++)
		{
			if (!_tryGetWorldPos(i, out Vector3 worldPos))
				continue;

			Vector3 screenPos = m_SelectionCamera.WorldToScreenPoint(worldPos + Vector3.up * 0.05f);
			if (screenPos.z < 0f)
				continue;

			Rect rect = new Rect(screenPos.x - size * 0.5f, Screen.height - screenPos.y - size * 0.5f, size, size);
			Color previous = GUI.color;
			GUI.color = _color;
			GUI.Box(rect, _label, s_RouteOrderMarkerGuiStyle);
			GUI.color = previous;
		}
	}

	private void DrawGrenadeOrderDeleteButtonIfAny()
	{
		if (!m_IsGrenadeOrderDeleteButtonVisible)
			return;

		if (s_GrenadeOrderDeleteButtonGuiStyle == null)
		{
			s_GrenadeOrderDeleteButtonGuiStyle = new GUIStyle(GUI.skin.button)
			{
				fontSize = 14,
				fontStyle = FontStyle.Bold,
				alignment = TextAnchor.MiddleCenter
			};
			s_GrenadeOrderDeleteButtonGuiStyle.normal.textColor = Color.red;
		}

		if (GUI.Button(m_GrenadeOrderDeleteButtonScreenRect, "X", s_GrenadeOrderDeleteButtonGuiStyle))
		{
			RemoveHoveredRouteOrder();
			m_IsGrenadeOrderDeleteButtonVisible = false;
		}
	}

	private void RemoveHoveredRouteOrder()
	{
		if (m_HoveredGrenadeOrderUnitIndex < 0 || m_HoveredGrenadeOrderIndex < 0)
			return;

		if (m_HoveredGrenadeOrderUnitIndex >= m_SelectedUnits.Count)
			return;

		RtsUnitMember unit = m_SelectedUnits[m_HoveredGrenadeOrderUnitIndex];
		if (unit != null)
		{
			switch (m_HoveredRouteOrderKind)
			{
				case RouteOrderMarkerKind.Grenade:
					unit.TryRemoveGrenadeOrder(m_HoveredGrenadeOrderIndex);
					break;
				case RouteOrderMarkerKind.Reload:
					unit.TryRemoveReloadOrder(m_HoveredGrenadeOrderIndex);
					break;
				case RouteOrderMarkerKind.Locomotion:
					unit.TryRemoveLocomotionOrder(m_HoveredGrenadeOrderIndex);
					break;
				case RouteOrderMarkerKind.Refill:
					unit.TryRemoveRefillOrder(m_HoveredGrenadeOrderIndex);
					break;
				case RouteOrderMarkerKind.RocketLauncher:
					unit.TryRemoveRocketLauncherOrder(m_HoveredGrenadeOrderIndex);
					break;
			}
		}

		ClearGrenadeOrderHover();
	}

	private bool IsPointerOverGrenadeOrderDeleteButton()
	{
		if (!m_IsGrenadeOrderDeleteButtonVisible)
			return false;

		if (Mouse.current == null)
			return false;

		Vector2 pos = Mouse.current.position.ReadValue();
		return m_GrenadeOrderDeleteButtonScreenRect.Contains(new Vector2(pos.x, Screen.height - pos.y));
	}

	private void DrawGrenadeThrowModeIndicator()
	{
		if (!m_IsGrenadeThrowMode)
			return;

		if (s_RtsHintsGuiStyle == null)
		{
			s_RtsHintsGuiStyle = new GUIStyle(GUI.skin.box)
			{
				fontSize = 16,
				fontStyle = FontStyle.Bold,
				alignment = TextAnchor.MiddleCenter
			};
			s_RtsHintsGuiStyle.normal.textColor = Color.white;
		}

		int fragCount = m_ActiveThrowController != null ? m_ActiveThrowController.GetGrenadeCount(GrenadeType.Fragmentation) : 0;
		int flashCount = m_ActiveThrowController != null ? m_ActiveThrowController.GetGrenadeCount(GrenadeType.Flash) : 0;
		int smokeCount = m_ActiveThrowController != null ? m_ActiveThrowController.GetGrenadeCount(GrenadeType.Smoke) : 0;

		string typeName = m_SelectedGrenadeType switch
		{
			GrenadeType.Fragmentation => $"Осколочная [{fragCount}]",
			GrenadeType.Flash => $"Светошумовая [{flashCount}]",
			GrenadeType.Smoke => $"Дымовая [{smokeCount}]",
			_ => "Граната"
		};

		string allCounts = $"В наличии: Оск={fragCount}  Дым={smokeCount}  Свет={flashCount}";
		string controls = "G — сменить тип  |  ЛКМ — бросить  |  ПКМ / F / Esc — отмена";

		Color bgColor = m_GrenadeThrowData != null ? m_GrenadeThrowData.GetMarkerColor(m_SelectedGrenadeType) : Color.yellow;
		bgColor.a = 0.5f;

		float width = Mathf.Min(620f, Screen.width - 24f);
		float x = (Screen.width - width) * 0.5f;

		GUI.backgroundColor = bgColor;
		GUI.Box(new Rect(x, 8f, width, 30f), $"БРОСОК ГРАНАТЫ: {typeName}", s_RtsHintsGuiStyle);

		s_RtsHintsGuiStyle.fontSize = 13;
		GUI.Box(new Rect(x, 40f, width, 22f), allCounts, s_RtsHintsGuiStyle);
		GUI.Box(new Rect(x, 64f, width, 22f), controls, s_RtsHintsGuiStyle);

		GUI.backgroundColor = Color.white;
	}
	#endregion
}
