using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// RTS-обёртка над существующими компонентами юнита:
/// регистрация в списке selectable-юнитов, групповые команды и состояние выделения.
/// </summary>
[DisallowMultipleComponent]
public sealed class RtsUnitMember : MonoBehaviour
{
	#region Constants
	#endregion

	#region Private Fields
	[SerializeField] private UnitTeam m_Team;
	[SerializeField] private UnitClickToMove m_ClickToMove;
	[SerializeField] private UnitNavLocomotionDriver m_LocomotionDriver;
	[SerializeField] private UnitAnimatorStance m_Stance;
	[SerializeField] private UnitWeaponReadyHandsLayer m_ReadyHands;
	[SerializeField] private UnitWeaponFireController m_FireController;
	private UnitBusyState m_BusyState;
	[SerializeField] private UnitMagazineLoadingController m_MagazineLoadingController;
	[SerializeField] private UnitWeaponReloadController m_WeaponReloadController;
	[SerializeField] private UnitSelfStabilizationController m_SelfStabilizationController;
	[SerializeField] private UnitStabilizeOtherController m_StabilizeOtherController;
	[SerializeField] private UnitFiremanCarryController m_FiremanCarryController;
	[SerializeField] private UnitWeaponRuntime m_WeaponRuntime;
	[SerializeField] private UnitEquipment m_UnitEquipment;
	[SerializeField] private Animator m_Animator;
	[SerializeField] private CharacterInventory m_CharacterInventory;
	[SerializeField] private Collider m_SelectionCollider;
	[SerializeField] private GameObject m_SelectionVisualRoot;
	[SerializeField] private bool m_DisableDirectInputForRts = true;
	private UnitConsciousness m_Consciousness;
	private UnitHealth m_Health;
	[Header("Selection Name Label")]
	[SerializeField] private GameObject m_SelectionNameLabelRoot;
	[SerializeField] private TextMeshProUGUI m_SelectionNameText;
	[SerializeField, Min(0.1f)] private float m_SelectionLabelHeight = 2.2f;
	[Header("Animator Variation")]
	[SerializeField, Range(0.85f, 1.15f)] private float m_MoveAnimatorSpeedMin = 0.97f;
	[SerializeField, Range(0.85f, 1.15f)] private float m_MoveAnimatorSpeedMax = 1.03f;
	[SerializeField] private float m_RuntimeMoveAnimatorSpeed = 1f;
	[SerializeField] 	private bool m_IsSelected;
	[Header("Route Corner Smoothing")]
	[SerializeField] private bool m_EnableRouteCornerSmoothing = true;
	[SerializeField, Min(0.1f)] private float m_CornerSmoothingMaxRadius = 2.5f;
	[SerializeField, Range(0.05f, 0.49f)] private float m_CornerSmoothingSegmentFraction = 0.35f;
	[SerializeField, Range(5f, 175f)] private float m_CornerSmoothingMinAngle = 12f;
	[SerializeField, Range(2, 24)] private int m_CornerSmoothingMaxSamples = 12;
	[SerializeField, Min(0.1f)] private float m_CornerSmoothingNavMeshSampleRadius = 1.5f;
	[SerializeField] private bool m_EnableCornerSmoothingMovement;
	[SerializeField, Min(0.2f)] private float m_ContinuousRouteLookaheadDistance = 0.6f;

	private static Material s_PathLineMaterial;
	private static readonly Vector3 s_PathLineYOffset = Vector3.up * 0.03f;
	private const float c_PathLineWalkWidth = 0.06f;
	private const float c_PathLineCrouchWidth = 0.045f;
	private const float c_PathLineRunWidth = 0.085f;
	private const float c_PathLineSprintWidth = 0.105f;
	private const float c_PathLinePreviewWidthScale = 0.67f;
	private const float c_PathLinePreviewAlpha = 0.35f;
	private const float c_PathLineNormalAlpha = 0.8f;
	private static readonly List<RtsUnitMember> s_Instances = new List<RtsUnitMember>(128);
	private Coroutine m_PendingCommandCoroutine;
	private int m_PendingCommandVersion;
	private UnitCombatStats m_CombatStats;
	private UnitRosterDisplayState m_RosterDisplay;
	private Transform m_CachedCameraTransform;
	private readonly List<LineRenderer> m_PathSegmentLines = new List<LineRenderer>(8);
	private UnitClickToMove.MoveTier m_PreviewMoveTier = UnitClickToMove.MoveTier.Walk;
	private bool m_PreviewAppendsToExistingRoute;
	private bool m_SuppressLiveAgentRoutePathVisual;
	private int m_RouteEditDragWaypointIndex = -1;
	private bool m_HasActiveDestination;
	private bool m_IsMovePreviewVisualActive;
	private Vector3? m_MovePreviewDestination;
	private UnitClickToMove.MoveTier m_ActiveMoveTier = UnitClickToMove.MoveTier.Walk;
	private LocomotionStance m_ActiveRouteStance = LocomotionStance.Standing;
	private bool m_HasQueuedArrivalStance;
	private LocomotionStance m_QueuedArrivalStance = LocomotionStance.Standing;
	private Vector3 m_ActiveRouteSegmentStart;
	private float m_DestinationSetTime = -1f;
	private bool m_HasWantedFacing;
	private float m_WantedFacingAngle;
	private bool m_IsRotatingToFacing;
	private float m_FacingRotateVelocity;
	private bool m_FacingSuppressedReady;
	private bool m_FacingAutoRestoreReady;
	private FacingArrowMode m_FacingTurnMode;
	private float m_FacingTurnTargetAngle;
	private Vector3 m_FacingLookPoint;
	private GroupMoveSession m_GroupMoveSession;
	private NavMeshAgent m_CachedNavAgent;
	private bool m_HasPendingFormationSlotArrivalYaw;
	private float m_PendingFormationSlotArrivalYaw;
	private bool m_RouteMarchEngaged;
	private float m_RouteSegmentLength;
	private readonly List<Vector3> m_Waypoints = new List<Vector3>();
	private float m_NextWaypointCheckTime;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
	private float m_RouteDebugNextStateLogTime;
	private bool m_RouteDebugLastSuppressEarlyStop;
	private float m_FacingArrowDebugNextPendingLogTime;
	private float m_RouteDebugNextAnimLingerTime;
	private float m_WaitGateEnterTime;
	private readonly HashSet<int> m_FacingArrowMissReportedKeys = new HashSet<int>();
	private readonly HashSet<int> m_FacingArrowVisualDriftReportedKeys = new HashSet<int>();
#endif
	private readonly List<Vector3> m_SmoothingSubtargets = new List<Vector3>(16);
	private int m_SmoothingSubtargetIndex;
	private bool m_IsExecutingSmoothingArc;
	private bool m_PreferContinuousNextMoveOrder;
	private bool m_StagingPreciseMovement;
	private UnitClickToMove.MoveTier m_SmoothingMoveTier = UnitClickToMove.MoveTier.Walk;
	private readonly List<Vector3> m_RawRoutePoints = new List<Vector3>(32);
	private readonly List<Vector3> m_SmoothedRoutePoints = new List<Vector3>(64);
	private readonly List<Vector3> m_CornerArcSamples = new List<Vector3>(16);
	private NavMeshPath m_ReusableNavMeshPath;
	private readonly List<Vector3> m_RouteSegmentPolylineBuffer = new List<Vector3>(32);
	private readonly List<GrenadeRouteOrder> m_GrenadeOrders = new List<GrenadeRouteOrder>();
	private readonly List<ReloadRouteOrder> m_ReloadOrders = new List<ReloadRouteOrder>();
	private readonly List<LocomotionRouteOrder> m_LocomotionOrders = new List<LocomotionRouteOrder>();
	private readonly List<MagazineRefillRouteOrder> m_RefillOrders = new List<MagazineRefillRouteOrder>();
	private readonly List<RocketLauncherRouteOrder> m_RocketLauncherOrders = new List<RocketLauncherRouteOrder>();
	private bool m_IsExecutingGrenadeOrder;
	private bool m_IsExecutingRouteOrder;
	private Coroutine m_RouteReloadWaitCoroutine;
	private GrenadeRouteOrder m_PendingGrenadeOrder;
	private UnitGrenadeThrowController m_GrenadeThrowController;
	private UnitRocketLauncherOrderController m_RocketLauncherOrderController;

	public enum FacingArrowMode
	{
		TurnOverDistance,
		HoldToEnd,
		LookAtPoint,
		/// <summary>Поворот на месте только после полной остановки в точке назначения.</summary>
		TurnOnArrival,
	}

	public enum ArrowPriorityPhase
	{
		None,
		Turning,
		YellowReturning,
		BlueHold,
		GreenHold,
	}

	public readonly struct WaitPointDescriptor
	{
		public WaitPointDescriptor(int _waypointIndex, bool _isActiveWaypoint, Vector3 _worldPosition, int _waitGroup)
		{
			WaypointIndex = _waypointIndex;
			IsActiveWaypoint = _isActiveWaypoint;
			WorldPosition = _worldPosition;
			WaitGroup = _waitGroup;
		}

		public int WaypointIndex { get; }
		public bool IsActiveWaypoint { get; }
		public Vector3 WorldPosition { get; }
		public int WaitGroup { get; }
	}

	public readonly struct FacingArrowDescriptor
	{
		public FacingArrowDescriptor(
			int _segmentIndex,
			int _arrowIndex,
			bool _isActiveSegment,
			Vector3 _anchor,
			float _angle,
			FacingArrowMode _mode,
			Vector3 _lookPoint,
			bool _hasLookPoint)
		{
			SegmentIndex = _segmentIndex;
			ArrowIndex = _arrowIndex;
			IsActiveSegment = _isActiveSegment;
			Anchor = _anchor;
			Angle = _angle;
			Mode = _mode;
			LookPoint = _lookPoint;
			HasLookPoint = _hasLookPoint;
		}

		public int SegmentIndex { get; }
		public int ArrowIndex { get; }
		public bool IsActiveSegment { get; }
		public Vector3 Anchor { get; }
		public float Angle { get; }
		public FacingArrowMode Mode { get; }
		public Vector3 LookPoint { get; }
		public bool HasLookPoint { get; }
	}

	#endregion

	#region Private Types
	private struct QueuedCommand
	{
		public int CommandId;
		public Vector3 Destination;
		public UnitClickToMove.MoveTier MoveTier;
		public LocomotionStance RouteStance;
		public List<FacingArrow> FacingArrows;
		public int WaitGroup;
		public bool WaitIconAtWaypoint;
		public bool HasWaitRouteBinding;
		public int WaitRouteSegmentIndex;
		public float WaitRouteSegmentT;
		public bool HasPendingFormationSlotArrivalYaw;
		public float PendingFormationSlotArrivalYaw;
		public GroupMoveQueuedContext GroupMoveContext;
	}

	private struct FacingArrow
	{
		public int ArrowId;
		public float Angle;
		public FacingArrowMode Mode;
		public bool ForceReadyOnActivation;
		public bool ActivateAtSegmentStart;
		public bool HasLookPoint;
		public int RouteSegmentIndex;
		public float RouteSegmentT;
		public Vector3 LookOffsetFromAnchor;
		public Vector3 LookPointWorld;
		public Vector3 AnchorWorld;
		public float LastScanUnitT;
		public bool HasLastScanUnitT;
	}

	private struct FacingArrowVisualSource
	{
		public LineRenderer Line;
		public bool IsActiveSegment;
		public int CommandIndex;
		public int ArrowIndex;
	}
	#endregion

	#region Public Properties

	private readonly List<QueuedCommand> m_CommandQueue = new List<QueuedCommand>();
	private int m_NextCommandId;
	private static int s_NextArrowId;

	private static readonly Color s_FacingArrowColor = new Color(1f, 0.85f, 0.2f, 0.95f);
	private static readonly Color s_FacingArrowHoldColor = new Color(0.2f, 0.7f, 1f, 0.95f);
	private static readonly Color s_FacingArrowLookColor = new Color(0.3f, 0.95f, 0.3f, 0.95f);
	private static readonly Vector3 s_FacingArrowYOffset = Vector3.up * 0.05f;
	private readonly List<FacingArrowVisualSource> m_FacingArrowVisuals = new List<FacingArrowVisualSource>();
	private bool m_FacingArrowsDirty;
	private RtsRouteState m_RouteState;
	private bool m_RouteStateEventsWired;
	private readonly RtsRoutePresentationDirty m_PresentationDirty = new RtsRoutePresentationDirty();
	public RtsRouteState RouteState => m_RouteState;
#if UNITY_INCLUDE_TESTS || UNITY_EDITOR
	internal int TestWaypointMaintenanceTicks { get; private set; }
#endif
	private List<FacingArrow> m_ActiveFacingArrows;
	private int m_LastFacingArrowScanFrame = -1;
	private bool m_YellowBodyFacingHold;
	private int m_FacingArrowAheadScanFrame = -1;
	private bool m_FacingArrowAheadInLookahead;
	private float m_FacingArrowAheadLookahead;
	private bool m_DeferredAdvanceAfterArrowTurn;
	private float m_DeferredAdvanceStartTime;
	private int m_ActiveWaitGroup;
	private bool m_IsWaitingAtRouteGate;
	/// <summary>Wait group to enter after arriving at the current active destination (not before walking there).</summary>
	private int m_ActiveDestinationWaitGroup;
	private bool m_ActiveDestinationWaitHasRouteBinding;
	private int m_ActiveDestinationWaitSegmentIndex;
	private float m_ActiveDestinationWaitSegmentT;
	private Vector3 m_WaitGateWorldPosition;
	private const float c_WaitBindingReachRadius = 0.35f;
	/// <summary>Anchor reach tolerance (0 m + nav mesh slop). Arrows activate only at the waypoint, not early.</summary>
	private const float c_FacingArrowActivationReachRadius = c_WaitBindingReachRadius;
	/// <summary>Safety net: never let an unfinished blue/green turn block the route forever.</summary>
	private const float c_DeferredAdvanceTimeoutSeconds = 3f;
	private const float c_FacingArrowShaftStartOffset = 0.15f;
	private const float c_FacingArrowFixedLength = 2f;
	/// <summary>Screen-space min gap between facing-arrow anchors (camera-distance independent).</summary>
	private const float c_FacingArrowMinSpacingPixels = 28f;
	/// <summary>Screen-space snap-to-anchor radius (≈ half of min spacing).</summary>
	private const float c_FacingArrowSnapPixels = 14f;
	private const float c_FacingArrowMinSpacingWorldMin = 0.05f;
	private const float c_FacingArrowMinSpacingWorldMax = 1.5f;
	private static bool s_EnableArrowSpacingConstraint = true;

	private ArrowPriorityPhase m_ArrowPriorityPhase;
	private bool m_ArrowHoldBoundToRoute;
	private bool m_ArrowTurnScanRequested;
	private bool m_HasOldTargetAngle;
	private float m_OldTargetAngle;
	private bool m_YellowDeferredActive;
	private float m_YellowArrowAngle;
	private Vector3 m_YellowArrowWorldPos;
	private FacingArrowMode m_ActiveArrowPriorityMode;
	private UnitVision m_CachedVision;
	private TargetSelector m_CachedTargetSelector;
	private const float c_ArrowFullTurnThresholdDegrees = 5f;
	private const float c_YellowArrowMaxWanderDistance = 5f;
	private FacingArrow? m_PersistentFacingIndicator;
	private Color m_PersistentFacingIndicatorColor;
	private Coroutine m_FacingIndicatorClearCoroutine;
	private bool m_PendingShowFacingIndicatorAfterTurn;
	private float m_PendingFacingIndicatorAngle;
	private System.Action m_OnFacingTurnReached;
	#endregion

	#region Public Properties
	public const float FacingIndicatorDurationSeconds = 2f;
	public static IReadOnlyList<RtsUnitMember> Instances => s_Instances;
	public CharacterInventory CharacterInventory => m_CharacterInventory;
	public bool IsSelected => m_IsSelected;
	public bool IsPlayerSelectable => m_Team != null && m_Team.Team == UnitTeamId.Player;
	public bool WantsReady => m_ReadyHands != null && m_ReadyHands.WantsReady;
	public bool HasQueuedCommands => m_CommandQueue.Count > 0;
	/// <summary>Diagnostics/tests: how many times the blue hold phase started.</summary>
	public int BlueHoldStartCount { get; private set; }
	/// <summary>Diagnostics/tests: how many times the green hold phase started.</summary>
	public int GreenHoldStartCount { get; private set; }
	public bool HasActiveDestination => m_HasActiveDestination;
	public bool HasWantedFacing => m_HasWantedFacing;
	/// <summary>Отложенная RTS-команда (reaction delay / group stagger) ещё не выполнена.</summary>
	public bool HasPendingRtsCommand => m_PendingCommandCoroutine != null;
	public bool IsRotatingToRouteFacing => m_IsRotatingToFacing;

	/// <summary>
	/// A fast route still has a segment ahead or is in a facing/smoothing hand-off.
	/// A momentary zero-speed frame at that point must not end fast-lock or restore the pose.
	/// </summary>
	public bool ShouldHoldFastMoveThroughRouteTransition
	{
		get
		{
			if (m_IsWaitingAtRouteGate)
				return false;
			if (m_IsRotatingToFacing || m_IsExecutingSmoothingArc || m_DeferredAdvanceAfterArrowTurn)
				return true;
			if (!m_HasActiveDestination)
				return m_CommandQueue.Count > 0 && IsRunOrSprintMoveTier(m_CommandQueue[0].MoveTier);
			if (!IsRunOrSprintMoveTier(m_ActiveMoveTier))
				return false;
			if (m_Waypoints.Count > 0 && !IsNearDestination(transform.position, m_Waypoints[0], 0.75f))
				return true;
			return m_CommandQueue.Count > 0 || m_Waypoints.Count > 1;
		}
	}

	/// <summary>
	/// Route facing is allowed to own the root right now. Unlike <see cref="IsRotatingToRouteFacing"/>
	/// this excludes deferred Run/Sprint intent and route facing that yielded to a combat target.
	/// </summary>
	public bool IsRouteFacingEffectivelyApplied =>
		m_IsRotatingToFacing &&
		!ShouldYieldRouteFacingToCombatTarget &&
		!ShouldDeferRouteFacingOverride();

	/// <summary>An explicit arrival-facing command exists; the driver must not invent its own settle.</summary>
	public bool HasArrivalFacingIntent =>
		HasExplicitLookDirection || m_HasPendingFormationSlotArrivalYaw;

	/// <summary>Любая стрелка / ручной facing / маршрутный facing — звук не должен перебивать взгляд.</summary>
	public bool HasExplicitLookDirection
	{
		get
		{
			if (m_HasWantedFacing)
				return true;
			if (m_ArrowPriorityPhase != ArrowPriorityPhase.None)
				return true;
			if (m_ActiveFacingArrows != null && m_ActiveFacingArrows.Count > 0)
				return true;
			for (int i = 0; i < m_CommandQueue.Count; i++)
			{
				List<FacingArrow> arrows = m_CommandQueue[i].FacingArrows;
				if (arrows != null && arrows.Count > 0)
					return true;
			}
			if (m_PersistentFacingIndicator.HasValue)
				return true;
			if (m_IsRotatingToFacing)
				return true;
			if (m_ClickToMove != null && m_ClickToMove.OverrideFacingAngle.HasValue)
				return true;
			if (m_LocomotionDriver != null && m_LocomotionDriver.OverrideFacingAngle.HasValue)
				return true;

			return false;
		}
	}

	/// <summary>
	/// Синяя/зелёная hold-стрелка явно держит взгляд по сегменту и не уступает цели.
	/// Жёлтый разворот, leftover OverrideFacingAngle и wanted-facing уступают только реально
	/// engageable цели или ракетному aiming/firing; одно лишь поднятое оружие не блокирует поворот.
	/// </summary>
	public bool ShouldYieldRouteFacingToCombatTarget
	{
		get
		{
			if (m_ArrowPriorityPhase == ArrowPriorityPhase.BlueHold ||
			    m_ArrowPriorityPhase == ArrowPriorityPhase.GreenHold)
				return false;

			TargetSelector selector = ResolveCachedTargetSelector();
			if (selector == null || selector.SelectedTarget == null)
				return false;

			if (selector.GetEngageableSelectedTarget() != null)
				return true;

			return m_RocketLauncherOrderController != null &&
			       m_RocketLauncherOrderController.IsBusy &&
			       (m_RocketLauncherOrderController.CurrentPhase == RocketLauncherOrderPhase.Aiming ||
			        m_RocketLauncherOrderController.CurrentPhase == RocketLauncherOrderPhase.Firing);
		}
	}
	public bool IsWaitingAtRouteGate => m_IsWaitingAtRouteGate;
	public int ActiveWaitGroup => m_ActiveWaitGroup;

	/// <summary>Количество приказов на бросок гранаты на маршруте.</summary>
	public int GrenadeOrderCount => m_GrenadeOrders.Count;
	public int ReloadOrderCount => m_ReloadOrders.Count;
	public int LocomotionOrderCount => m_LocomotionOrders.Count;
	public int RefillOrderCount => m_RefillOrders.Count;
	public int RocketLauncherOrderCount => m_RocketLauncherOrders.Count;
	public bool IsExecutingRouteOrder => m_IsExecutingRouteOrder || m_IsExecutingGrenadeOrder;

	/// <summary>
	/// Угол слота формации для поворота после полной остановки. Не влияет на марш.
	/// </summary>
	public void SetPendingFormationSlotArrivalYaw(float _yawDegrees)
	{
		m_HasPendingFormationSlotArrivalYaw = true;
		m_PendingFormationSlotArrivalYaw = _yawDegrees;
	}

	public void ClearPendingFormationSlotArrivalYaw()
	{
		m_HasPendingFormationSlotArrivalYaw = false;
	}
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (m_Team == null)
			m_Team = GetComponent<UnitTeam>();
		if (m_ClickToMove == null)
			m_ClickToMove = GetComponent<UnitClickToMove>();
		if (m_LocomotionDriver == null)
			m_LocomotionDriver = GetComponent<UnitNavLocomotionDriver>();
		if (m_Stance == null)
			m_Stance = GetComponent<UnitAnimatorStance>();
		if (m_ReadyHands == null)
			m_ReadyHands = GetComponent<UnitWeaponReadyHandsLayer>();
		if (m_FireController == null)
			m_FireController = GetComponent<UnitWeaponFireController>();
		if (m_MagazineLoadingController == null)
			m_MagazineLoadingController = GetComponent<UnitMagazineLoadingController>();
		if (m_WeaponReloadController == null)
			m_WeaponReloadController = GetComponent<UnitWeaponReloadController>();
		if (m_SelfStabilizationController == null)
			m_SelfStabilizationController = GetComponent<UnitSelfStabilizationController>();
		if (m_WeaponRuntime == null)
			m_WeaponRuntime = GetComponent<UnitWeaponRuntime>();
		if (m_UnitEquipment == null)
			m_UnitEquipment = GetComponent<UnitEquipment>();
		if (m_Animator == null)
			m_Animator = GetComponentInChildren<Animator>();
		if (m_CharacterInventory == null)
			m_CharacterInventory = GetComponent<CharacterInventory>();
		if (m_SelectionCollider == null)
			m_SelectionCollider = GetComponent<Collider>();
		if (m_CombatStats == null)
			m_CombatStats = GetComponent<UnitCombatStats>();

		m_RuntimeMoveAnimatorSpeed = UnityEngine.Random.Range(
			Mathf.Min(m_MoveAnimatorSpeedMin, m_MoveAnimatorSpeedMax),
			Mathf.Max(m_MoveAnimatorSpeedMin, m_MoveAnimatorSpeedMax));

		if (m_DisableDirectInputForRts)
			ApplyDirectInputState(false);

		EnsurePathLineMaterial();

		if (m_RouteState == null)
			m_RouteState = GetComponent<RtsRouteState>();
		if (m_RouteState == null)
			m_RouteState = gameObject.AddComponent<RtsRouteState>();
		WireRouteStateEvents();
	}

	private void EnsurePathLineMaterial()
	{
		if (s_PathLineMaterial != null)
			return;

		s_PathLineMaterial = new Material(Shader.Find("Sprites/Default"));
		s_PathLineMaterial.hideFlags = HideFlags.HideAndDontSave;
	}

	private struct RouteSegmentVisualStyle
	{
		public Color Color;
		public float Width;
	}

	private static RouteSegmentVisualStyle GetRouteSegmentVisualStyle(
		UnitClickToMove.MoveTier _moveTier,
		LocomotionStance _stance,
		bool _preview)
	{
		float alpha = _preview ? c_PathLinePreviewAlpha : c_PathLineNormalAlpha;
		float widthScale = _preview ? c_PathLinePreviewWidthScale : 1f;

		if (_moveTier == UnitClickToMove.MoveTier.Sprint)
		{
			return new RouteSegmentVisualStyle
			{
				Color = new Color(1f, 0.32f, 0.05f, alpha),
				Width = c_PathLineSprintWidth * widthScale,
			};
		}

		bool isRun = _moveTier == UnitClickToMove.MoveTier.Run;
		if (isRun)
		{
			return new RouteSegmentVisualStyle
			{
				Color = new Color(1f, 0.65f, 0.1f, alpha),
				Width = c_PathLineRunWidth * widthScale,
			};
		}

		if (_stance == LocomotionStance.Crouch)
		{
			return new RouteSegmentVisualStyle
			{
				Color = new Color(0.35f, 0.85f, 1f, alpha),
				Width = c_PathLineCrouchWidth * widthScale,
			};
		}

		return new RouteSegmentVisualStyle
		{
			Color = new Color(0.75f, 0.75f, 0.75f, alpha),
			Width = c_PathLineWalkWidth * widthScale,
		};
	}

	private LocomotionStance ResolveDefaultRouteStance(UnitClickToMove.MoveTier _moveTier)
	{
		if (_moveTier == UnitClickToMove.MoveTier.Run || _moveTier == UnitClickToMove.MoveTier.Sprint)
			return LocomotionStance.Standing;
		if (m_Stance != null && m_Stance.CurrentStance == LocomotionStance.Crouch)
			return LocomotionStance.Crouch;
		return LocomotionStance.Standing;
	}

	private LocomotionStance ResolveRouteStanceForWaypointInsert(int _segmentIndex)
	{
		if (m_HasActiveDestination)
		{
			if (_segmentIndex == 0)
				return ResolveDefaultRouteStance(m_ActiveMoveTier);

			int previousQueueIndex = _segmentIndex - 2;
			if (previousQueueIndex >= 0 && previousQueueIndex < m_CommandQueue.Count)
				return m_CommandQueue[previousQueueIndex].RouteStance;

			int queueIndex = _segmentIndex - 1;
			if (queueIndex >= 0 && queueIndex < m_CommandQueue.Count)
				return m_CommandQueue[queueIndex].RouteStance;
		}
		else if (_segmentIndex > 0 && _segmentIndex - 1 < m_CommandQueue.Count)
		{
			return m_CommandQueue[_segmentIndex - 1].RouteStance;
		}

		return ResolveDefaultRouteStance(UnitClickToMove.MoveTier.Walk);
	}

	private void ResolveRouteStyleForSegment(
		int _segmentIndex,
		out UnitClickToMove.MoveTier _moveTier,
		out LocomotionStance _routeStance)
	{
		if (m_HasActiveDestination && _segmentIndex == 0)
		{
			_moveTier = m_ActiveMoveTier;
			_routeStance = m_ActiveRouteStance;
			return;
		}

		int queueIndex = m_HasActiveDestination ? _segmentIndex - 1 : _segmentIndex;
		if (queueIndex >= 0 && queueIndex < m_CommandQueue.Count)
		{
			QueuedCommand cmd = m_CommandQueue[queueIndex];
			_moveTier = cmd.MoveTier;
			_routeStance = cmd.RouteStance;
			return;
		}

		_moveTier = m_ActiveMoveTier;
		_routeStance = m_ActiveRouteStance;
	}

	private LineRenderer GetOrCreatePathSegmentLine(int _index)
	{
		while (m_PathSegmentLines.Count <= _index)
		{
			GameObject lineGo = new GameObject($"PathSegmentLine_{m_PathSegmentLines.Count}");
			lineGo.transform.SetParent(transform, false);
			LineRenderer line = lineGo.AddComponent<LineRenderer>();
			line.useWorldSpace = true;
			line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			line.receiveShadows = false;
			line.sharedMaterial = s_PathLineMaterial;
			m_PathSegmentLines.Add(line);
		}

		return m_PathSegmentLines[_index];
	}

	private void HideUnusedPathSegmentLines(int _usedCount)
	{
		for (int i = _usedCount; i < m_PathSegmentLines.Count; i++)
		{
			LineRenderer line = m_PathSegmentLines[i];
			if (line == null)
				continue;

			line.positionCount = 0;
			line.enabled = false;
		}
	}

	private void ClearPathSegmentLineGeometry()
	{
		for (int i = 0; i < m_PathSegmentLines.Count; i++)
		{
			LineRenderer line = m_PathSegmentLines[i];
			if (line == null)
				continue;

			line.positionCount = 0;
			line.enabled = false;
		}
	}

	private void SetPathSegmentLinesSelected(bool _selected)
	{
		for (int i = 0; i < m_PathSegmentLines.Count; i++)
		{
			LineRenderer line = m_PathSegmentLines[i];
			if (line != null)
				line.enabled = _selected && line.positionCount >= 2;
		}
	}

	private bool TryBuildRouteSegmentPolyline(Vector3 _start, Vector3 _end, List<Vector3> _output)
	{
		_output.Clear();
		if (TryAppendCalculatedNavMeshPath(_start, _end, _output))
			return _output.Count >= 2;

		AppendStraightSegmentFallback(_start, _end, _output);
		return _output.Count >= 2;
	}

	private void ApplyPathSegmentLine(
		int _lineIndex,
		IReadOnlyList<Vector3> _worldPoints,
		UnitClickToMove.MoveTier _moveTier,
		LocomotionStance _routeStance,
		bool _preview)
	{
		LineRenderer line = GetOrCreatePathSegmentLine(_lineIndex);
		if (_worldPoints == null || _worldPoints.Count < 2)
		{
			line.positionCount = 0;
			line.enabled = false;
			return;
		}

		RouteSegmentVisualStyle style = GetRouteSegmentVisualStyle(_moveTier, _routeStance, _preview);
		line.positionCount = _worldPoints.Count;
		for (int i = 0; i < _worldPoints.Count; i++)
			line.SetPosition(i, _worldPoints[i] + s_PathLineYOffset);
		line.startWidth = style.Width;
		line.endWidth = style.Width;
		line.startColor = style.Color;
		line.endColor = style.Color;
		line.enabled = m_IsSelected;
	}

	private bool ShouldUseLiveAgentPathForRouteVisual(bool _requested)
	{
		return _requested && !m_SuppressLiveAgentRoutePathVisual;
	}

	public void SetRoutePathVisualEditing(bool _editing, int _dragWaypointIndex = -1)
	{
		if (_editing)
		{
			if (m_SuppressLiveAgentRoutePathVisual && m_RouteEditDragWaypointIndex == _dragWaypointIndex)
				return;

			m_SuppressLiveAgentRoutePathVisual = true;
			m_RouteEditDragWaypointIndex = _dragWaypointIndex;
			RebuildPathLine();
			return;
		}

		if (!m_SuppressLiveAgentRoutePathVisual)
			return;

		m_SuppressLiveAgentRoutePathVisual = false;
		m_RouteEditDragWaypointIndex = -1;
		RebuildPathLine();

		// While held on a route wait (e.g. segment-start), keep the unit stopped.
		// Re-issuing nav here used to walk them to the edited destination and leave the wait at the end.
		if (m_IsWaitingAtRouteGate)
			return;

		if (m_HasActiveDestination && m_Waypoints.Count > 0)
		{
			ClearSmoothingArcState();
			m_DestinationSetTime = Time.time;
			IssueMoveOrderForCurrentWaypoint(m_Waypoints[0], m_ActiveMoveTier);
		}
	}

	private bool ShouldSuppressRouteArrivalDuringEdit()
	{
		return m_SuppressLiveAgentRoutePathVisual && m_RouteEditDragWaypointIndex == 0;
	}

	private void RefreshPathSegmentLines(bool _useLiveAgentPathForActiveLeg)
	{
		EnsurePathLineMaterial();
		bool useLiveAgentPath = ShouldUseLiveAgentPathForRouteVisual(_useLiveAgentPathForActiveLeg);

		if (UnitFallenStateUtility.IsFallenOrDead(this))
		{
			ClearPathSegmentLineGeometry();
			return;
		}

		int lineIndex = 0;

		if (m_IsMovePreviewVisualActive)
		{
			if (m_PreviewAppendsToExistingRoute)
			{
				for (int seg = 0; seg < m_Waypoints.Count; seg++)
				{
					if (!CollectRouteSegmentPolyline(seg, m_RouteSegmentPolylineBuffer, useLiveAgentPath))
						continue;

					ResolveRouteStyleForSegment(seg, out UnitClickToMove.MoveTier tier, out LocomotionStance stance);
					ApplyPathSegmentLine(lineIndex++, m_RouteSegmentPolylineBuffer, tier, stance, _preview: false);
				}
			}

			if (m_MovePreviewDestination.HasValue)
			{
				Vector3 previewStart = m_PreviewAppendsToExistingRoute && m_Waypoints.Count > 0
					? m_Waypoints[m_Waypoints.Count - 1]
					: transform.position;
				m_RouteSegmentPolylineBuffer.Clear();
				m_RouteSegmentPolylineBuffer.Add(previewStart);
				m_RouteSegmentPolylineBuffer.Add(m_MovePreviewDestination.Value);
				LocomotionStance previewStance = ResolveDefaultRouteStance(m_PreviewMoveTier);
				ApplyPathSegmentLine(
					lineIndex++,
					m_RouteSegmentPolylineBuffer,
					m_PreviewMoveTier,
					previewStance,
					_preview: true);
			}

			HideUnusedPathSegmentLines(lineIndex);
			SetPathSegmentLinesSelected(m_IsSelected);
			return;
		}

		if (m_Waypoints.Count == 0)
		{
			ClearPathSegmentLineGeometry();
			return;
		}

		for (int seg = 0; seg < m_Waypoints.Count; seg++)
		{
			if (!CollectRouteSegmentPolyline(seg, m_RouteSegmentPolylineBuffer, useLiveAgentPath))
				continue;

			ResolveRouteStyleForSegment(seg, out UnitClickToMove.MoveTier tier, out LocomotionStance stance);
			ApplyPathSegmentLine(lineIndex++, m_RouteSegmentPolylineBuffer, tier, stance, _preview: false);
		}

		HideUnusedPathSegmentLines(lineIndex);
		SetPathSegmentLinesSelected(m_IsSelected);
	}

	private void RebuildPathLine()
	{
		if (m_IsMovePreviewVisualActive)
		{
			RefreshMovePreviewPathLine();
			return;
		}

		if (m_Waypoints.Count == 0)
		{
			ClearPathSegmentLineGeometry();
			return;
		}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteDebugEvent(
			$"PATH_REBUILD segments={m_Waypoints.Count} preview={m_IsMovePreviewVisualActive} {BuildRouteDebugSnapshot()}");
#endif
		RefreshPathSegmentLines(_useLiveAgentPathForActiveLeg: true);
	}

	private void OnEnable()
	{
		if (!s_Instances.Contains(this))
			s_Instances.Add(this);
		UnitPersistentId.EnsureFor(gameObject);
		SubscribeCoverEquipmentListener();
		SetSelected(false);
		ApplyAnimatorSpeedVariation();
		SubscribeFallenStateListeners();
		ApplyFallenRtsIsolationIfNeeded();
		RefreshRouteMaintenanceRegistration();
	}

	private void OnDisable()
	{
		RtsRouteMaintenanceScheduler.UnregisterRoute(this);
		RtsRouteMaintenanceScheduler.UnregisterSelected(this);
		UnsubscribeFallenStateListeners();
		if (m_UnitEquipment != null)
			m_UnitEquipment.EquipmentChanged -= HandleCoverEquipmentChanged;
		if (m_GroupMoveSession != null)
			m_GroupMoveSession.RemoveMember(this);
		CancelPendingCommand();
		ClearWaypoints();
		m_HasQueuedArrivalStance = false;
		ResetAnimatorSpeed();
		s_Instances.Remove(this);
		SetSelected(false);
	}

	private void SubscribeCoverEquipmentListener()
	{
		if (m_UnitEquipment == null)
			m_UnitEquipment = GetComponent<UnitEquipment>();
		if (m_UnitEquipment != null)
		{
			m_UnitEquipment.EquipmentChanged -= HandleCoverEquipmentChanged;
			m_UnitEquipment.EquipmentChanged += HandleCoverEquipmentChanged;
		}
	}

	private void HandleCoverEquipmentChanged()
	{
		TacticalWorld world = TacticalWorld.Find(null);
		if (world == null)
			return;
		CoverAssignmentService assignments = world.CoverAssignments;
		if (assignments == null)
			return;
		CoverAppearanceSignature signature = CoverAppearanceSignature.Compute(gameObject);
		assignments.InvalidateOnProfile(GetEntityId().GetHashCode(), signature.Hash);
	}

	private void SubscribeFallenStateListeners()
	{
		if (m_Consciousness == null)
			m_Consciousness = GetComponentInChildren<UnitConsciousness>(true);
		if (m_Health == null)
			m_Health = GetComponentInChildren<UnitHealth>(true);

		if (m_Consciousness != null)
			m_Consciousness.ConsciousnessChanged += HandleFallenStateChangedForRts;
		if (m_Health != null)
			m_Health.Changed += HandleFallenStateChangedForRts;
	}

	private void UnsubscribeFallenStateListeners()
	{
		if (m_Consciousness != null)
			m_Consciousness.ConsciousnessChanged -= HandleFallenStateChangedForRts;
		if (m_Health != null)
			m_Health.Changed -= HandleFallenStateChangedForRts;
	}

	private void HandleFallenStateChangedForRts(bool _isConscious)
	{
		ApplyFallenRtsIsolationIfNeeded();
	}

	private void HandleFallenStateChangedForRts()
	{
		ApplyFallenRtsIsolationIfNeeded();
	}

	private void ApplyFallenRtsIsolationIfNeeded()
	{
		if (!UnitFallenStateUtility.IsFallenOrDead(this))
			return;

		ClearWaypoints();
		RtsUnitSelectionManager.Instance?.NotifyUnitBecameNonControllable(this);
	}

	/// <summary>
	/// PERF-ARCH.2.8: periodic route maintenance (~5 Hz via <see cref="RtsRouteMaintenanceScheduler"/>).
	/// No per-frame Update — inactive members register out and do zero work.
	/// </summary>
	internal void RunRouteMaintenanceTick(float _dt)
	{
		using (InfantryProfilerMarkers.NavRtsMember.Auto())
		{
			PerfDiagCpu.Begin(PerfDiagBucket.NavRtsMember);
			try
			{
				PerfDiagWork.RtsRouteEvaluations++;
				TryResolveDeferredArrowTurnTimeout();
				UpdateContinuousRouteLocomotionFlags();
				UpdateRouteMarchEngaged();
				UpdateActiveRouteOrders();
				TryTriggerActiveDestinationWaitBinding();
				if (!PerformanceIsolation.SkipNavPathQuery)
				{
					PerfDiagWork.RtsWaypointTicks++;
#if UNITY_INCLUDE_TESTS || UNITY_EDITOR
					TestWaypointMaintenanceTicks++;
#endif
					RunWaypointPathQuerySampled();
				}

				TryRemoveArrivedDestination();
				if (!PerformanceIsolation.DisableNavFacing && NeedsFacingMaintenance())
					RunRtsFacingMaintenanceTick();
				RefreshPresentationIfDirty();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
				UpdateRouteDebugPeriodicState();
#endif
			}
			finally
			{
				PerfDiagCpu.End();
			}
		}
	}

	/// <summary>Selected-unit presentation only (billboard + animator speed).</summary>
	internal void RunSelectionPresentationTick()
	{
		PerfDiagWork.RtsPresentationUpdates++;
		ApplyAnimatorSpeedVariation();
		UpdateSelectionLabelBillboard();
		if (m_HasActiveDestination && m_Waypoints.Count > 0)
			m_PresentationDirty.MarkPathLine();
	}

	private bool NeedsRouteMaintenanceRegistration()
	{
		if (PerformanceIsolation.DisableNavigation || PerformanceIsolation.DisableRtsUnitMember)
			return false;

		return m_HasActiveDestination || HasQueuedCommands || m_IsRotatingToFacing ||
		       m_IsWaitingAtRouteGate || HasPendingRtsCommand || m_IsExecutingGrenadeOrder || m_IsExecutingRouteOrder ||
		       m_YellowDeferredActive || m_FacingArrowsDirty || m_PersistentFacingIndicator.HasValue ||
		       (m_ArrowPriorityPhase == ArrowPriorityPhase.Turning &&
		        m_ActiveArrowPriorityMode == FacingArrowMode.TurnOverDistance);
	}

	private bool NeedsFacingMaintenance()
	{
		return m_IsRotatingToFacing || m_FacingArrowsDirty ||
		       m_PersistentFacingIndicator.HasValue ||
		       m_ArrowPriorityPhase != ArrowPriorityPhase.None ||
		       (m_HasActiveDestination && m_ActiveFacingArrows != null && m_ActiveFacingArrows.Count > 0);
	}

	private void RefreshPresentationIfDirty()
	{
		if (m_PresentationDirty.ConsumePathLineDirty())
			RefreshPathLineIfNeeded();

		if (m_PresentationDirty.ConsumeFacingArrowsDirty())
			SyncFacingArrows();

		if (m_HasActiveDestination)
			UpdateActiveFacingArrows();
	}

	private void RefreshPathLineIfNeeded()
	{
		if (m_IsMovePreviewVisualActive)
		{
			RefreshMovePreviewPathLine();
			return;
		}

		if (m_Waypoints.Count == 0)
			return;

		RefreshPathSegmentLines(_useLiveAgentPathForActiveLeg: true);
	}

	private void NotifyRouteLifecycleChanged()
	{
		if (m_RouteState == null)
		{
			m_RouteState = GetComponent<RtsRouteState>();
			if (m_RouteState == null)
				m_RouteState = gameObject.AddComponent<RtsRouteState>();
			WireRouteStateEvents();
		}

		bool routeActive = m_HasActiveDestination || m_Waypoints.Count > 0 || m_CommandQueue.Count > 0;
		Vector3 destination = m_HasActiveDestination && m_Waypoints.Count > 0 ? m_Waypoints[0] : default;
		m_RouteState?.Publish(routeActive, m_IsWaitingAtRouteGate, destination, m_Waypoints.Count, m_CommandQueue.Count);
		RefreshRouteMaintenanceRegistration();
	}

	private void RefreshRouteMaintenanceRegistration()
	{
		if (NeedsRouteMaintenanceRegistration())
			RtsRouteMaintenanceScheduler.RegisterRoute(this);
		else
			RtsRouteMaintenanceScheduler.UnregisterRoute(this);
	}

	private void WireRouteStateEvents()
	{
		if (m_RouteState == null || m_RouteStateEventsWired)
			return;

		m_RouteStateEventsWired = true;
		m_RouteState.RouteChanged += HandleRouteStateRouteChanged;
		m_RouteState.WaypointChanged += HandleRouteStateWaypointChanged;
	}

	private void HandleRouteStateRouteChanged()
	{
		m_PresentationDirty.OnRouteChanged();
		PerfDiagWork.RtsRouteChanges++;
		UpdateContinuousRouteLocomotionFlags();
	}

	private void HandleRouteStateWaypointChanged()
	{
		m_PresentationDirty.OnWaypointChanged();
		PerfDiagWork.RtsWaypointChanges++;
	}

	private void RunWaypointPathQuerySampled()
	{
		using (InfantryProfilerMarkers.NavPathQuery.Auto())
		{
			PerfDiagCpu.Begin(PerfDiagBucket.NavPathQuery);
			try
			{
				TryAdvanceWaypointEarly();
			}
			finally
			{
				PerfDiagCpu.End();
			}
		}
	}

	private void RunRtsFacingMaintenanceTick()
	{
		using (InfantryProfilerMarkers.NavFacing.Auto())
		{
			PerfDiagCpu.Begin(PerfDiagBucket.NavFacing);
			try
			{
				UpdateArrowPriority();
				if (m_FacingArrowsDirty)
					SyncFacingArrows();
				UpdateFacingArrows();
				UpdateFacingRotation();
				PerfDiagWork.NoteNavFacingUpdate();
			}
			finally
			{
				PerfDiagCpu.End();
			}
		}
	}

	private void TryAdvanceWaypointEarly()
	{
		if (ShouldSuppressRouteArrivalDuringEdit())
			return;
		if (m_IsExecutingGrenadeOrder || m_IsExecutingRouteOrder)
			return;
		if (!m_HasActiveDestination)
			return;
		if (m_IsRotatingToFacing)
			return;
		if (m_ArrowPriorityPhase == ArrowPriorityPhase.Turning)
			return;
		if (m_IsWaitingAtRouteGate)
			return;
		// Wait points must be reached fully — no early cutover into the gate.
		if (m_ActiveDestinationWaitGroup >= 1)
			return;
		if (m_IsExecutingSmoothingArc)
			return;

		bool isIntermediate = IsIntermediateRouteSegment();
		if (!isIntermediate && Time.time < m_NextWaypointCheckTime)
			return;
		if (!isIntermediate)
			m_NextWaypointCheckTime = Time.time + 0.2f;

		if (!isIntermediate &&
		    m_DestinationSetTime >= 0f && Time.time - m_DestinationSetTime < 0.3f)
			return;

		if (m_DestinationSetTime >= 0f && Time.time - m_DestinationSetTime < 0.15f)
			return;

		PerfDiagWork.NoteNavPathQuery();

		// Crossing must be evaluated before a look-ahead cut removes the leg.
		if (TryActivateClosestFacingArrowInRange())
			return;

		NavMeshAgent agent = GetComponent<NavMeshAgent>();
		if (agent == null || !agent.isOnNavMesh || agent.pathPending)
			return;
		if (!agent.hasPath)
			return;

		float advanceDistance = isIntermediate ? m_ContinuousRouteLookaheadDistance : 0.2f;
		if (agent.remainingDistance > advanceDistance)
			return;

		if (HasPendingFacingArrowAtActiveWaypoint())
			return;

		if (HasPendingFacingArrowAheadInLookahead(m_ContinuousRouteLookaheadDistance))
			return;

		if (m_EnableRouteCornerSmoothing && m_Waypoints.Count >= 2)
		{
			Vector3 corner = m_Waypoints[0];
			float cornerProximity = m_ContinuousRouteLookaheadDistance + 0.25f;
			if (!IsNearDestination(transform.position, corner, cornerProximity))
				return;

			if (TryBeginSmoothingArcMovement(m_ActiveMoveTier))
				return;
		}

		if (m_CommandQueue.Count == 0)
			return;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteDebugEvent($"EARLY_ADVANCE rem={agent.remainingDistance:F2} intermediate={isIntermediate} {BuildRouteDebugSnapshot()}");
#endif
		TryAdvanceRouteQueue("earlyAdvance");
	}

	/// <summary>
	/// Early cutover would remove the waypoint before the 5 Hz arrow check can reach
	/// the 0.35 m activation radius. If an arrow is bound to this waypoint, let the
	/// unit arrive normally so the arrow fires at the point, then the queue advances.
	/// </summary>
	private bool HasPendingFacingArrowAtActiveWaypoint()
	{
		if (m_ActiveFacingArrows == null || m_ActiveFacingArrows.Count == 0)
			return false;
		if (m_Waypoints.Count == 0)
			return false;

		Vector3 waypoint = m_Waypoints[0];
		for (int i = 0; i < m_ActiveFacingArrows.Count; i++)
		{
			FacingArrow arrow = m_ActiveFacingArrows[i];
			if (arrow.RouteSegmentIndex != 0)
				continue;
			if (arrow.Mode == FacingArrowMode.TurnOnArrival)
				return true;
			if (arrow.ActivateAtSegmentStart)
				continue;
			if (!TryResolveFacingArrowAnchorForActivation(arrow, out Vector3 anchor))
				continue;
			if (IsNearDestination(anchor, waypoint, c_FacingArrowActivationReachRadius))
				return true;
		}

		return false;
	}

	/// <summary>
	/// Look-ahead cut must not swallow an arrow that is still ahead of the unit.
	/// The unit keeps walking until the arrow is crossed, then the normal turn runs.
	/// </summary>
	private bool HasPendingFacingArrowAheadInLookahead(float _lookahead)
	{
		if (m_ActiveFacingArrows == null || m_ActiveFacingArrows.Count == 0)
			return false;
		if (m_FacingArrowAheadScanFrame == Time.frameCount &&
		    Mathf.Abs(m_FacingArrowAheadLookahead - _lookahead) <= 0.001f)
			return m_FacingArrowAheadInLookahead;

		Vector3 unitPos = transform.position;
		float reach = Mathf.Max(0f, _lookahead) + c_FacingArrowActivationReachRadius;
		for (int i = 0; i < m_ActiveFacingArrows.Count; i++)
		{
			FacingArrow arrow = m_ActiveFacingArrows[i];
			if (arrow.Mode == FacingArrowMode.TurnOnArrival)
				continue;
			if (!TryResolveFacingArrowAnchorForActivation(arrow, out Vector3 anchor))
				continue;
			if (!TryGetRouteSegmentProgressForUnit(arrow.RouteSegmentIndex, unitPos, out float unitT))
				continue;
			if (arrow.RouteSegmentT <= unitT + 0.001f)
				continue;
			if (IsNearDestination(unitPos, anchor, reach))
				return true;
		}

		return false;
	}

	private void TryResolveDeferredArrowTurnTimeout()
	{
		if (!m_DeferredAdvanceAfterArrowTurn)
			return;
		if (Time.time - m_DeferredAdvanceStartTime < c_DeferredAdvanceTimeoutSeconds)
			return;

		m_DeferredAdvanceAfterArrowTurn = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		MovementTrace.Log(
			this,
			UnitActionLog.RouteArrow,
			$"ARROW_TURN_TIMEOUT mode={m_ActiveArrowPriorityMode} phase={m_ArrowPriorityPhase} " +
			$"elapsed={Time.time - m_DeferredAdvanceStartTime:F2} advancingQueue=1 {BuildRouteDebugSnapshot()}",
			_timeline: true);
#endif
		TryAdvanceRouteQueue("arrowTurnTimeout");
	}

	private void DropUnactivatedActiveFacingArrows(string _reason)
	{
		if (m_ActiveFacingArrows == null || m_ActiveFacingArrows.Count == 0)
			return;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		for (int i = 0; i < m_ActiveFacingArrows.Count; i++)
		{
			FacingArrow arrow = m_ActiveFacingArrows[i];
			MovementTrace.Log(
				this,
				UnitActionLog.RouteArrow,
				$"ARROW_DROP reason={_reason} arrowId={arrow.ArrowId} {FormatFacingArrowShort(arrow)} " +
				$"anchor={FormatRoutePoint(arrow.AnchorWorld)}");
		}
#endif

		m_ActiveFacingArrows.Clear();
		MarkFacingArrowsDirty();
	}

	private void AdvanceSmoothingArc()
	{
		m_SmoothingSubtargetIndex++;
		if (m_SmoothingSubtargetIndex < m_SmoothingSubtargets.Count)
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteDebugEvent(
				$"ARC_SUBTARGET {m_SmoothingSubtargetIndex}/{m_SmoothingSubtargets.Count} {BuildRouteDebugSnapshot()}");
#endif
			m_DestinationSetTime = Time.time;
			IssueRouteMoveOrder(m_SmoothingSubtargets[m_SmoothingSubtargetIndex], m_SmoothingMoveTier, _continuous: true);
			return;
		}

		CompleteSmoothingArcAndContinueQueue();
	}

	private void CompleteSmoothingArcAndContinueQueue()
	{
		ClearSmoothingArcState();
		m_PreferContinuousNextMoveOrder = true;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteDebugEvent($"ARC_COMPLETE {BuildRouteDebugSnapshot()}");
#endif

		TryAdvanceRouteQueue("smoothingArc");
	}

	private void ClearSmoothingArcState()
	{
		m_IsExecutingSmoothingArc = false;
		m_SmoothingSubtargets.Clear();
		m_SmoothingSubtargetIndex = 0;
	}

	private void ResetContinuousRouteLocomotionFlags()
	{
		if (m_ClickToMove != null)
			m_ClickToMove.SuppressEarlyArrivalStop = m_StagingPreciseMovement;
		if (m_LocomotionDriver != null)
			m_LocomotionDriver.SuppressEarlyArrivalStop = m_StagingPreciseMovement;
	}

	private void RefreshMovePreviewPathLine()
	{
		if (!m_IsMovePreviewVisualActive)
			return;

		RefreshPathSegmentLines(_useLiveAgentPathForActiveLeg: true);
	}

	private void UpdateFacingRotation()
	{
		if (!m_IsRotatingToFacing)
			return;

		if (ShouldYieldRouteFacingToCombatTarget)
			return;

		if (ShouldDeferRouteFacingOverride())
			return;

		float resolvedWantedYaw = UnitHorizontalFacingUtility.ResolveHorizontalFacingBodyYaw(
			transform,
			m_UnitEquipment,
			m_ReadyHands,
			m_WantedFacingAngle);

		ApplyLocomotionFacingOverride(resolvedWantedYaw, "RouteInPlaceFacing");
		float error = Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, resolvedWantedYaw));
		HandleFacingTurnReady(error);

		if (error < 0.5f)
		{
			ClearFacingOverride("RouteInPlaceFacing.complete");
			m_IsRotatingToFacing = false;
			m_HasWantedFacing = false;
			RefreshRouteMaintenanceRegistration();
			if (m_FacingSuppressedReady)
			{
				if (m_FacingAutoRestoreReady)
					m_ReadyHands?.TryRestoreReadyAfterTurn(false);

				m_FacingSuppressedReady = false;
				m_FacingAutoRestoreReady = false;
			}

			TryAdvanceRouteQueue("facingDone");
		}
	}

	private void HandleFacingTurnReady(float _angleDegrees)
	{
		if (m_ReadyHands == null)
			return;

		if (_angleDegrees > 90f)
		{
			if (!m_FacingSuppressedReady)
			{
				m_FacingAutoRestoreReady = m_ReadyHands.SuppressReadyForTurnIfNeeded();
				m_FacingSuppressedReady = true;
			}
		}
		else if (_angleDegrees < 20f && m_FacingSuppressedReady)
		{
			if (m_FacingAutoRestoreReady)
				m_ReadyHands.TryRestoreReadyAfterTurn(false);

			m_FacingSuppressedReady = false;
			m_FacingAutoRestoreReady = false;
		}
	}

	private void TryRemoveArrivedDestination()
	{
		if (ShouldSuppressRouteArrivalDuringEdit())
			return;
		if (m_IsExecutingGrenadeOrder || m_IsExecutingRouteOrder)
			return;

		if (!m_HasActiveDestination)
			return;
		if (m_IsWaitingAtRouteGate)
			return;

		bool isIntermediate = IsIntermediateRouteSegment();
		float arrivalGrace = isIntermediate ? 0.2f : 0.5f;
		if (m_DestinationSetTime >= 0f && Time.time - m_DestinationSetTime < arrivalGrace)
			return;

		NavMeshAgent agent = GetComponent<NavMeshAgent>();
		if (agent == null || !agent.isOnNavMesh)
			return;
		if (agent.pathPending)
			return;

		if (m_IsExecutingSmoothingArc)
		{
			if (!m_IsRotatingToFacing && HasReachedCurrentSmoothingSubtarget(agent))
				AdvanceSmoothingArc();
			return;
		}

		if (!HasReachedActiveDestination(agent))
			return;

		bool finalCoverArrival = !isIntermediate && m_Waypoints.Count <= 1 && m_CommandQueue.Count == 0;
		if (finalCoverArrival)
			TryFinalizeCoverArrival();

		// The 5 Hz maintenance tick can miss the small activation window on the
		// arrival frame. Activate a pending waypoint facing arrow here before the
		// waypoint is removed and its arrow binding is shifted.
		TryActivateClosestFacingArrowInRange(_force: true);

		if (TryActivateFormationSlotArrivalFacing())
			return;

		if (TryActivateTurnOnArrivalFacing())
			return;

		if (m_ArrowPriorityPhase == ArrowPriorityPhase.Turning &&
		    (m_ActiveArrowPriorityMode == FacingArrowMode.HoldToEnd ||
		     m_ActiveArrowPriorityMode == FacingArrowMode.LookAtPoint))
		{
			if (!m_DeferredAdvanceAfterArrowTurn)
			{
				m_DeferredAdvanceAfterArrowTurn = true;
				m_DeferredAdvanceStartTime = Time.time;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
				MovementTrace.Log(
					this,
					UnitActionLog.RouteArrow,
					$"ARROW_TURN_DEFER mode={m_ActiveArrowPriorityMode} wp={FormatRoutePoint(m_Waypoints.Count > 0 ? m_Waypoints[0] : transform.position)}");
#endif
			}

			return;
		}

		if (ShouldClearFacingOnLegArrival())
		{
			if (m_HasWantedFacing)
			{
				if (m_IsRotatingToFacing)
				{
					m_FacingRotateVelocity = 0f;
					m_FacingSuppressedReady = false;
				}
				else
				{
					ClearFacingOverride();
				}

				m_HasWantedFacing = false;
				m_ActiveFacingArrows = null;
				MarkFacingArrowsDirty();
			}
		}

		if (!m_IsRotatingToFacing)
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteDebugEvent($"ARRIVED fullStop intermediate={isIntermediate} {BuildRouteDebugSnapshot()}");
#endif
			TryAdvanceRouteQueue("fullArrival");
		}

		if (!m_HasActiveDestination && m_Waypoints.Count == 0 && m_CommandQueue.Count == 0)
		{
			// Do not cancel a first-frame arrival facing turn. The route may advance
			// before the arrow-priority turn has had a chance to finish.
			bool facingTurnActive =
				m_ArrowPriorityPhase == ArrowPriorityPhase.Turning ||
				m_YellowDeferredActive ||
				IsBodyFacingArrowTurn;
			if (!facingTurnActive)
				ResetActiveArrowFacingHold();
			ResetActiveMoveTierWhenIdle();
			ClearPathSegmentLineGeometry();
		}
	}
	#endregion

	#region Public Methods
	public void SetSelected(bool _selected)
	{
		m_IsSelected = _selected;
		if (m_SelectionVisualRoot != null)
			m_SelectionVisualRoot.SetActive(false);

		if (_selected)
		{
			m_RosterDisplay = UnitRosterDisplayState.GetOrCreate(gameObject);
			EnsureSelectionNameLabel();
			RefreshSelectionNameLabel();
			MarkFacingArrowsDirty();
			m_PresentationDirty.OnSelectionChanged();
			RtsRouteMaintenanceScheduler.RegisterSelected(this);
		}
		else
		{
			RtsRouteMaintenanceScheduler.UnregisterSelected(this);
		}

		SetPathSegmentLinesSelected(_selected);

		if (m_SelectionNameLabelRoot != null)
			m_SelectionNameLabelRoot.SetActive(_selected);
	}

	public void IssueMoveOrder(Vector3 _worldPosition, UnitClickToMove.MoveTier _moveTier, float _groupStaggerDelaySeconds = 0f)
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		if (UnitFallenStateUtility.IsFallenOrDead(this))
			LogRouteDebugEvent($"MOVE_ORDER_BLOCKED fallen dest={FormatRoutePoint(_worldPosition)}");
#endif
		IssueRouteMoveOrder(_worldPosition, DowngradeTierForInjury(_moveTier), _continuous: false, _groupStaggerDelaySeconds);
	}

	public void BeginActiveRouteMovement(UnitClickToMove.MoveTier _moveTier)
	{
		if (!m_HasActiveDestination || m_Waypoints.Count == 0)
			return;

		_moveTier = DowngradeTierForInjury(_moveTier);
		m_ActiveMoveTier = _moveTier;
		m_ActiveRouteStance = ResolveDefaultRouteStance(_moveTier);
		IssueMoveOrderForCurrentWaypoint(m_Waypoints[0], _moveTier);
	}

	private void IssueRouteMoveOrder(
		Vector3 _worldPosition,
		UnitClickToMove.MoveTier _moveTier,
		bool _continuous,
		float _groupStaggerDelaySeconds = 0f)
	{
		if (UnitFallenStateUtility.IsFallenOrDead(this))
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteDebugEvent($"NAV_BLOCKED fallen dest={FormatRoutePoint(_worldPosition)}");
#endif
			return;
		}

		ScheduleRtsCommand(
			() => IssueRouteMoveOrderImmediate(
				_worldPosition,
				ResolveScheduledNavTier(_worldPosition, _moveTier),
				_continuous),
			_groupStaggerDelaySeconds);
	}

	private UnitClickToMove.MoveTier DowngradeTierForInjury(UnitClickToMove.MoveTier _tier)
	{
		if (_tier == UnitClickToMove.MoveTier.Walk)
			return _tier;

		if (m_Health == null)
			m_Health = GetComponentInChildren<UnitHealth>(true);
		if (m_Health == null || !m_Health.HasInjuries)
			return _tier;

		UnitInjuryEffectsController effects = GetComponent<UnitInjuryEffectsController>();
		if (effects != null && effects.CurrentEffects.NoSprint)
			return UnitClickToMove.MoveTier.Walk;

		return _tier;
	}

	private UnitClickToMove.MoveTier ResolveScheduledNavTier(
		Vector3 _destination,
		UnitClickToMove.MoveTier _requestedTier)
	{
		_requestedTier = DowngradeTierForInjury(_requestedTier);
		if (!m_HasActiveDestination || m_Waypoints.Count == 0)
			return _requestedTier;
		if (!IsNearDestination(m_Waypoints[0], _destination, 0.75f))
			return _requestedTier;

		UnitClickToMove.MoveTier currentTier = m_IsExecutingSmoothingArc
			? m_SmoothingMoveTier
			: m_ActiveMoveTier;

		return MoveTierRank(currentTier) > MoveTierRank(_requestedTier)
			? currentTier
			: _requestedTier;
	}

	private void IssueRouteMoveOrderImmediate(
		Vector3 _worldPosition,
		UnitClickToMove.MoveTier _moveTier,
		bool _continuous)
	{

		_moveTier = DowngradeTierForInjury(_moveTier);
		VehicleBoardController.NotifyUnitMoveOrderIssued(this, _worldPosition);

		UnitSelfStabilizationController selfStabilization = ResolveSelfStabilizationController();
		if (selfStabilization != null &&
		    (selfStabilization.IsSelfHealing || selfStabilization.IsHealPresentationActive))
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteDebugEvent("NAV_BLOCKED selfHeal");
#endif
			return;
		}

		UnitStabilizeOtherController stabilizeOther = ResolveStabilizeOtherController();
		if (stabilizeOther != null && stabilizeOther.HasActiveSession)
			stabilizeOther.StopStabilizeOther();

		if (_moveTier == UnitClickToMove.MoveTier.Run || _moveTier == UnitClickToMove.MoveTier.Sprint)
		{
			m_MagazineLoadingController?.StopLoading();
			m_WeaponReloadController?.StopReload();
		}

		bool isRunOrSprint = _moveTier == UnitClickToMove.MoveTier.Run || _moveTier == UnitClickToMove.MoveTier.Sprint;
		UnitStamina stamina = GetComponent<UnitStamina>();
		if (stamina == null)
			stamina = GetComponentInParent<UnitStamina>();
		if (isRunOrSprint && stamina != null && stamina.IsExhausted)
			_moveTier = UnitClickToMove.MoveTier.Walk;

		isRunOrSprint = _moveTier == UnitClickToMove.MoveTier.Run || _moveTier == UnitClickToMove.MoveTier.Sprint;
		SyncActiveLegMoveTierForNavOrder(_worldPosition, _moveTier);

		bool preserveFacingOverride = ShouldPreserveFacingOverrideForNavOrder();
		if (isRunOrSprint && !preserveFacingOverride)
			ClearFacingOverride();

		if (!WantsReady && !preserveFacingOverride)
			ClearFacingOverride();

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteDebugEvent(
			$"NAV_ORDER mode={(_continuous ? "continuous" : "reset")} tier={_moveTier} dest={FormatRoutePoint(_worldPosition)} {BuildRouteDebugSnapshot()}");
#endif

		bool issued = false;
		if (m_LocomotionDriver != null)
		{
			UnitNavLocomotionDriver.MoveTier navTier = _moveTier switch
			{
				UnitClickToMove.MoveTier.Run => UnitNavLocomotionDriver.MoveTier.Run,
				UnitClickToMove.MoveTier.Sprint => UnitNavLocomotionDriver.MoveTier.Sprint,
				_ => UnitNavLocomotionDriver.MoveTier.Walk
			};
			issued = _continuous
				? m_LocomotionDriver.IssueNavOrderContinuous(_worldPosition, navTier)
				: m_LocomotionDriver.IssueNavOrder(_worldPosition, navTier);
		}
		else if (m_ClickToMove != null)
		{
			issued = _continuous
				? m_ClickToMove.IssueNavOrderContinuous(_worldPosition, _moveTier)
				: m_ClickToMove.IssueNavOrder(_worldPosition, _moveTier);
		}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		if (!issued)
		{
			LogRouteDebugEvent(
				$"NAV_ORDER_FAILED mode={(_continuous ? "continuous" : "reset")} tier={_moveTier} dest={FormatRoutePoint(_worldPosition)} {BuildRouteDebugSnapshot()}");
		}
#endif
	}

	public void QueueArrivalStance(LocomotionStance _stance)
	{
		m_HasQueuedArrivalStance = true;
		m_QueuedArrivalStance = _stance;
	}

	public void ClearQueuedArrivalStance()
	{
		m_HasQueuedArrivalStance = false;
	}

	private void TryFinalizeCoverArrival()
	{
		TacticalWorld arrivalWorld = TacticalWorld.Find(null);
		if (arrivalWorld != null)
		{
			CoverAssignmentService arrivalAssignments = arrivalWorld.CoverAssignments;
			if (arrivalAssignments != null)
				arrivalAssignments.TryOccupy(GetEntityId().GetHashCode(), Time.time);
		}

		if (m_HasQueuedArrivalStance)
		{
			m_HasQueuedArrivalStance = false;
			if (m_Stance != null)
				m_Stance.RequestStance(m_QueuedArrivalStance);
		}
	}

	public void BeginMovePreviewVisual()
	{
		m_IsMovePreviewVisualActive = true;
		m_MovePreviewDestination = null;
		m_PreviewAppendsToExistingRoute = false;
	}

	public void EndMovePreviewVisual()
	{
		if (!m_IsMovePreviewVisualActive)
			return;

		m_IsMovePreviewVisualActive = false;
		m_MovePreviewDestination = null;
		m_PreviewAppendsToExistingRoute = false;
		if (m_Waypoints.Count > 0)
			RebuildPathLine();
		else
			ClearPathSegmentLineGeometry();
	}

	public void SetPreviewMoveTier(UnitClickToMove.MoveTier _moveTier)
	{
		m_PreviewMoveTier = _moveTier;
		if (m_IsMovePreviewVisualActive)
			RefreshMovePreviewPathLine();
	}

	public void SetPreviewAppendToExistingRoute(bool _append)
	{
		m_PreviewAppendsToExistingRoute = _append;
		if (m_IsMovePreviewVisualActive)
			RefreshMovePreviewPathLine();
	}

	public void SetPreviewLine(Vector3 _dest)
	{
		if (UnitFallenStateUtility.IsFallenOrDead(this))
		{
			ClearPathSegmentLineGeometry();
			return;
		}

		if (!m_IsMovePreviewVisualActive)
			BeginMovePreviewVisual();

		m_MovePreviewDestination = _dest;
		RefreshMovePreviewPathLine();
	}

	public void SetDestinationDirect(Vector3 _dest, UnitClickToMove.MoveTier _moveTier = UnitClickToMove.MoveTier.Walk)
	{

		ResetActiveArrowFacingHold();
		ClearSmoothingArcState();
		ClearRouteWaitState("SetDestinationDirect");
		m_ActiveMoveTier = _moveTier;
		m_ActiveRouteStance = ResolveDefaultRouteStance(_moveTier);
		m_ActiveRouteSegmentStart = transform.position;
		m_RouteMarchEngaged = false;
		m_RouteSegmentLength = (FlattenToGround(_dest) - FlattenToGround(transform.position)).magnitude;
		m_DestinationSetTime = Time.time;
		m_IsRotatingToFacing = false;
		m_ActiveFacingArrows = null;
		MarkFacingArrowsDirty();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteDebugEvent($"ROUTE_SET_DIRECT tier={_moveTier} dest={FormatRoutePoint(_dest)} {BuildRouteDebugSnapshot()}");
#endif
	}

	public int GetNextAutoWaitGroup()
	{
		int maxGroup = 0;
		for (int i = 0; i < m_CommandQueue.Count; i++)
		{
			if (m_CommandQueue[i].WaitGroup > maxGroup)
				maxGroup = m_CommandQueue[i].WaitGroup;
		}

		if (m_ActiveDestinationWaitGroup > maxGroup)
			maxGroup = m_ActiveDestinationWaitGroup;

		if (m_IsWaitingAtRouteGate && m_ActiveWaitGroup > maxGroup)
			maxGroup = m_ActiveWaitGroup;

		if (maxGroup >= 3)
			return 3;
		if (maxGroup <= 0)
			return 1;
		return maxGroup + 1;
	}

	public int GetNextPlanWaitGroup()
	{
		int maxGroup = 0;
		for (int i = 0; i < m_CommandQueue.Count; i++)
		{
			if (m_CommandQueue[i].WaitGroup > maxGroup)
				maxGroup = m_CommandQueue[i].WaitGroup;
		}

		if (m_ActiveDestinationWaitGroup > maxGroup)
			maxGroup = m_ActiveDestinationWaitGroup;

		if (m_IsWaitingAtRouteGate && m_ActiveWaitGroup > maxGroup)
			maxGroup = m_ActiveWaitGroup;

		if (maxGroup >= 3)
			return 0;

		return maxGroup + 1;
	}

	public void IssueDirectMoveOrderWithWait(
		Vector3 _dest,
		UnitClickToMove.MoveTier _tier,
		float? _facing,
		FacingArrowMode _mode,
		int _waitGroup,
		Vector3? _lookPoint = null,
		bool _activateAtSegmentStart = false,
		float _groupStaggerDelaySeconds = 0f)
	{
		if (_facing.HasValue && !float.IsNaN(_facing.Value))
			ResetArrowHoldForNewRouteArrow("IssueDirectMoveOrderWithWait.facing");

		CancelPendingCommand();
		ClearWaypoints();

		m_Waypoints.Add(_dest);

		var cmd = new QueuedCommand
		{
			CommandId = AllocateCommandId(),
			Destination = _dest,
			MoveTier = _tier,
			RouteStance = ResolveDefaultRouteStance(_tier),
			FacingArrows = new List<FacingArrow>(),
		};

		if (_facing.HasValue && !float.IsNaN(_facing.Value))
		{
			bool hasLookPoint = _mode == FacingArrowMode.LookAtPoint && _lookPoint.HasValue;
			cmd.FacingArrows.Add(BindFacingArrowToRouteSegment(new FacingArrow
			{
				Angle = _facing.Value,
				Mode = _mode,
				ForceReadyOnActivation = ResolveForceReadyOnFacingActivation(_mode, _activateAtSegmentStart, false),
				ActivateAtSegmentStart = _activateAtSegmentStart,
				HasLookPoint = hasLookPoint,
			}, 0, _dest, hasLookPoint ? _lookPoint : null));
		}

		AssignWaitMetadata(ref cmd, _waitGroup, _iconAtWaypoint: false);

		m_CommandQueue.Add(cmd);
		if (cmd.WaitGroup >= 1)
		{
			cmd = m_CommandQueue[0];
			BindWaitHoldToRoute(ref cmd, 0, 0f);
			m_CommandQueue[0] = cmd;
		}
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		MovementTrace.Log(
			this,
			UnitActionLog.RouteQueue,
			$"ENQUEUE_DIRECT {FormatCommandDebug(m_CommandQueue[m_CommandQueue.Count - 1])}",
			_timeline: true);
#endif
		RebuildPathLine();
		MarkFacingArrowsDirty();
		TryStartNextQueuedCommand(_groupStaggerDelaySeconds);
		NotifyRouteLifecycleChanged();
	}

	public void EnqueueWaypoint(
		Vector3 _dest,
		UnitClickToMove.MoveTier _tier,
		float? _facing,
		FacingArrowMode _mode = FacingArrowMode.TurnOverDistance,
		int _waitGroup = 0,
		Vector3? _lookPoint = null,
		bool _activateAtSegmentStart = false,
		float _groupStaggerDelaySeconds = 0f,
		float? _formationSlotArrivalYaw = null,
		bool _waitAtSegmentStart = false,
		GroupMoveQueuedContext _groupMoveContext = default)
	{
		if (_facing.HasValue && !float.IsNaN(_facing.Value))
			ResetArrowHoldForNewRouteArrow("EnqueueWaypoint.facing");

		m_Waypoints.Add(_dest);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteDebugEvent($"ROUTE_ENQUEUE tier={_tier} dest={FormatRoutePoint(_dest)} wait={_waitGroup} {BuildRouteDebugSnapshot()}");
#endif

		int commandIndex = m_CommandQueue.Count;
		var cmd = new QueuedCommand
		{
			CommandId = AllocateCommandId(),
			Destination = _dest,
			MoveTier = _tier,
			RouteStance = ResolveDefaultRouteStance(_tier),
			FacingArrows = new List<FacingArrow>(),
			HasPendingFormationSlotArrivalYaw = _formationSlotArrivalYaw.HasValue,
			PendingFormationSlotArrivalYaw = _formationSlotArrivalYaw ?? 0f,
			GroupMoveContext = _groupMoveContext,
		};
		
		if (_facing.HasValue && !float.IsNaN(_facing.Value))
		{
			int waypointIndex = m_Waypoints.Count - 1;
			bool hasLookPoint = _mode == FacingArrowMode.LookAtPoint && _lookPoint.HasValue;
			cmd.FacingArrows.Add(BindFacingArrowToRouteSegment(new FacingArrow
			{
				Angle = _facing.Value,
				Mode = _mode,
				ForceReadyOnActivation = ResolveForceReadyOnFacingActivation(_mode, _activateAtSegmentStart, false),
				ActivateAtSegmentStart = _activateAtSegmentStart,
				HasLookPoint = hasLookPoint,
			}, waypointIndex, m_Waypoints[waypointIndex], hasLookPoint ? _lookPoint : null));
		}

		AssignWaitMetadata(ref cmd, _waitGroup, _iconAtWaypoint: false);
		
		m_CommandQueue.Add(cmd);
		if (cmd.WaitGroup >= 1)
		{
			cmd = m_CommandQueue[commandIndex];
			float bindT = _waitAtSegmentStart ? 0f : 1f;
			BindWaitHoldToRoute(ref cmd, commandIndex, bindT);
			m_CommandQueue[commandIndex] = cmd;
		}
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		MovementTrace.Log(
			this,
			UnitActionLog.RouteQueue,
			$"ENQUEUE {FormatCommandDebug(m_CommandQueue[commandIndex])}",
			_timeline: true);
#endif

		if (m_IsMovePreviewVisualActive)
			RefreshMovePreviewPathLine();
		else
			RebuildPathLine();

		bool isIdle = !m_HasActiveDestination && !m_IsRotatingToFacing && !m_IsWaitingAtRouteGate;
		if (isIdle)
			TryStartNextQueuedCommand(_groupStaggerDelaySeconds);

		MarkFacingArrowsDirty();
		NotifyRouteLifecycleChanged();
	}

	/// <summary>
	/// Upgrades an existing walk command to run when double-clicking the same destination (shift queue).
	/// Avoids adding a duplicate waypoint that would briefly switch to run and back to walk.
	/// </summary>
	public bool TryUpgradeMoveTargetToRun(Vector3 _destination, float _destinationEpsilon = 0.75f)
	{
		return TryUpgradeMoveTargetToTier(
			_destination,
			UnitClickToMove.MoveTier.Run,
			_destinationEpsilon);
	}

	/// <summary>
	/// Tier-only change for an existing route point. Never resets the NavMesh path or adds a
	/// waypoint; updates the active leg, smoothing tier, queued command and group context.
	/// </summary>
	public bool TryUpgradeMoveTargetToTier(
		Vector3 _destination,
		UnitClickToMove.MoveTier _tier,
		float _destinationEpsilon = 0.75f,
		bool _allowDowngrade = false)
	{
		if (m_Waypoints.Count == 0)
			return false;

		if (IsRunOrSprintMoveTier(_tier) &&
		    TryGetComponent(out UnitStamina stamina) && stamina.IsExhausted)
			return false;
		if (IsRunOrSprintMoveTier(_tier) && GetComponentInParent<UnitStamina>() is UnitStamina parentStamina &&
		    parentStamina.IsExhausted)
			return false;

		for (int waypointIndex = m_Waypoints.Count - 1; waypointIndex >= 0; waypointIndex--)
		{
			if (!IsNearDestination(m_Waypoints[waypointIndex], _destination, _destinationEpsilon))
				continue;

			if (m_HasActiveDestination && waypointIndex == 0)
			{
				int rank = MoveTierRank(m_ActiveMoveTier);
				int targetRank = MoveTierRank(_tier);
				if (m_ActiveMoveTier == _tier || (!_allowDowngrade && rank > targetRank))
					return true;
				if (m_LocomotionDriver == null)
					return false;

				ApplyTierOnlyToActiveRoute(_tier);
				RebuildPathLine();
				MarkFacingArrowsDirty();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
				LogRouteDebugEvent(
					$"TIER_UPGRADE active tier={_tier} dest={FormatRoutePoint(m_Waypoints[0])} {BuildRouteDebugSnapshot()}");
#endif
				return true;
			}

			int commandIndex = m_HasActiveDestination ? waypointIndex - 1 : waypointIndex;
			if (commandIndex < 0 || commandIndex >= m_CommandQueue.Count)
				return false;

			QueuedCommand cmd = m_CommandQueue[commandIndex];
			int queuedRank = MoveTierRank(cmd.MoveTier);
			int queuedTargetRank = MoveTierRank(_tier);
			if (cmd.MoveTier == _tier || (!_allowDowngrade && queuedRank > queuedTargetRank))
				return true;

			SetQueuedCommandTier(commandIndex, _tier, LocomotionStance.Standing);
			RebuildPathLine();
			MarkFacingArrowsDirty();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteDebugEvent(
				$"TIER_UPGRADE queued index={commandIndex} tier={_tier} dest={FormatRoutePoint(_destination)} {BuildRouteDebugSnapshot()}");
#endif
			return true;
		}

		return false;
	}

	private void ApplyTierOnlyToActiveRoute(UnitClickToMove.MoveTier _tier)
	{
		m_ActiveMoveTier = _tier;
		if (m_IsExecutingSmoothingArc)
			m_SmoothingMoveTier = _tier;
		m_ActiveRouteStance = LocomotionStance.Standing;

		if (m_LocomotionDriver != null)
			m_LocomotionDriver.SetMoveTier(NavMoveTierBridge.ToDriver(_tier));

		TryUpdateActiveGroupSessionTier(_tier);
	}

	private void TryUpdateActiveGroupSessionTier(UnitClickToMove.MoveTier _tier)
	{
		GroupMoveSession session = m_GroupMoveSession;
		if (session == null || m_Waypoints.Count == 0)
			return;

		int index = session.Members.IndexOf(this);
		if (index < 0 || index >= session.ResolvedDestinations.Count)
			return;
		if (!IsNearDestination(session.ResolvedDestinations[index], m_Waypoints[0], 0.75f))
			return;

		session.SetMoveTier(_tier);
	}

	private void SetQueuedCommandTier(
		int _index,
		UnitClickToMove.MoveTier _tier,
		LocomotionStance _stance)
	{
		QueuedCommand cmd = m_CommandQueue[_index];
		cmd.MoveTier = _tier;
		cmd.RouteStance = _stance;

		if (cmd.GroupMoveContext.HasValue)
		{
			GroupMoveOrder order = cmd.GroupMoveContext.Order.WithMoveTier(_tier);
			cmd.GroupMoveContext = cmd.GroupMoveContext.WithOrder(order);
			QueuedGroupMoveCoordinator.SetOrderTier(order.OrderId, _tier);
		}

		m_CommandQueue[_index] = cmd;
	}

	private static int MoveTierRank(UnitClickToMove.MoveTier _tier)
	{
		switch (_tier)
		{
			case UnitClickToMove.MoveTier.Sprint:
				return 2;
			case UnitClickToMove.MoveTier.Run:
				return 1;
			default:
				return 0;
		}
	}

	public int WaypointCount => m_Waypoints.Count;

	/// <summary>
	/// Собирает NavMesh-полилинию логического сегмента маршрута (0 = юнит→wp0, i = wp[i-1]→wp[i]).
	/// </summary>
	public bool CollectRouteSegmentPolyline(int _segmentIndex, List<Vector3> _output, bool _useLiveAgentPathForActiveLeg = true)
	{
		_output.Clear();
		if (_segmentIndex < 0 || _segmentIndex >= m_Waypoints.Count)
			return false;

		bool isActiveLeg = _segmentIndex == 0 && m_HasActiveDestination && _useLiveAgentPathForActiveLeg;
		Vector3 segStart = _segmentIndex == 0
			? ResolveRouteSegmentStartForPolyline(isActiveLeg)
			: m_Waypoints[_segmentIndex - 1];
		Vector3 segEnd = m_Waypoints[_segmentIndex];

		if (isActiveLeg && TryAppendActiveAgentPathPolyline(_output))
			return _output.Count >= 2;

		if (TryAppendCalculatedNavMeshPath(segStart, segEnd, _output))
			return _output.Count >= 2;

		AppendStraightSegmentFallback(segStart, segEnd, _output);
		return _output.Count >= 2;
	}

	/// <summary>
	/// Выбор точки на видимой NavMesh-полилинии сегмента (для hover/insert/edit).
	/// </summary>
	public bool TryPickRouteSegment(
		Camera _camera,
		int _segmentIndex,
		Vector2 _mouseScreen,
		float _thresholdPixels,
		bool _hasMouseWorld,
		Vector3 _mouseWorld,
		out Vector3 _worldPoint,
		out float _segmentT,
		out float _screenDistSqr)
	{
		_worldPoint = Vector3.zero;
		_segmentT = 0f;
		_screenDistSqr = float.MaxValue;
		if (_camera == null || !CollectRouteSegmentPolyline(_segmentIndex, m_RouteSegmentPolylineBuffer))
			return false;

		float thresholdSqr = _thresholdPixels * _thresholdPixels;
		float bestDistSqr = thresholdSqr;
		bool found = false;
		Vector3 bestWorld = Vector3.zero;

		for (int i = 1; i < m_RouteSegmentPolylineBuffer.Count; i++)
		{
			Vector3 segmentStart = m_RouteSegmentPolylineBuffer[i - 1];
			Vector3 segmentEnd = m_RouteSegmentPolylineBuffer[i];
			Vector2 startScreen = _camera.WorldToScreenPoint(segmentStart);
			Vector2 endScreen = _camera.WorldToScreenPoint(segmentEnd);
			float distSqr = DistPointToSegmentSqrScreen(
				_mouseScreen,
				startScreen,
				endScreen,
				out Vector2 closestScreen,
				out _);

			if (distSqr >= bestDistSqr)
				continue;

			bestDistSqr = distSqr;
			found = true;
			if (_hasMouseWorld)
			{
				bestWorld = ClosestPointOnLineSegment3D(_mouseWorld, segmentStart, segmentEnd);
			}
			else
			{
				Vector2 segmentScreen = endScreen - startScreen;
				float segmentScreenLenSqr = segmentScreen.sqrMagnitude;
				float t = segmentScreenLenSqr > 0.0001f
					? Vector2.Dot(closestScreen - startScreen, segmentScreen) / segmentScreenLenSqr
					: 0f;
				bestWorld = Vector3.Lerp(segmentStart, segmentEnd, Mathf.Clamp01(t));
			}
		}

		if (!found)
			return false;

		_worldPoint = bestWorld;
		_segmentT = ComputeRouteSegmentTAlongPolyline(m_RouteSegmentPolylineBuffer, bestWorld);
		_screenDistSqr = bestDistSqr;
		return true;
	}

	/// <summary>
	/// Оценка оставшегося маршрута: NavMesh до активной точки + длины следующих сегментов очереди.
	/// Без аллокаций; используется для непрерывной синхронизации скорости формации.
	/// </summary>
	public float GetTotalRouteRemainingDistance()
	{
		if (m_Waypoints.Count == 0 && !m_HasActiveDestination)
			return 0f;

		float total = 0f;
		NavMeshAgent agent = GetComponent<NavMeshAgent>();

		if (m_IsExecutingSmoothingArc && m_SmoothingSubtargets.Count > 0 &&
		    m_SmoothingSubtargetIndex >= 0 && m_SmoothingSubtargetIndex < m_SmoothingSubtargets.Count)
		{
			Vector3 subtarget = m_SmoothingSubtargets[m_SmoothingSubtargetIndex];
			if (agent != null && agent.isOnNavMesh && agent.hasPath && !agent.pathPending &&
			    !float.IsPositiveInfinity(agent.remainingDistance))
				total += agent.remainingDistance;
			else
				total += PlanarDistance(transform.position, subtarget);

			for (int i = m_SmoothingSubtargetIndex + 1; i < m_SmoothingSubtargets.Count; i++)
				total += PlanarDistance(m_SmoothingSubtargets[i - 1], m_SmoothingSubtargets[i]);
		}
		else if (m_HasActiveDestination)
		{
			if (agent != null && agent.isOnNavMesh && agent.hasPath && !agent.pathPending &&
			    !float.IsPositiveInfinity(agent.remainingDistance))
				total += agent.remainingDistance;
			else if (m_Waypoints.Count > 0)
				total += PlanarDistance(transform.position, m_Waypoints[0]);
		}
		else if (m_Waypoints.Count > 0)
		{
			total += GetNavMeshSegmentLengthOrPlanar(transform.position, m_Waypoints[0]);
		}

		for (int i = 0; i < m_Waypoints.Count - 1; i++)
			total += GetNavMeshSegmentLengthOrPlanar(m_Waypoints[i], m_Waypoints[i + 1]);

		return total;
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}

	public Vector3 GetWaypointWorld(int _index)
	{
		return _index >= 0 && _index < m_Waypoints.Count ? m_Waypoints[_index] : Vector3.zero;
	}

	public float GetWaypointFacing(int _index, out FacingArrowMode _mode)
	{
		_mode = FacingArrowMode.TurnOverDistance;
		int cmdIndex = _index;
		if (m_HasActiveDestination)
		{
			if (cmdIndex == 0)
			{
				if (m_ActiveFacingArrows != null && m_ActiveFacingArrows.Count > 0)
				{
					_mode = m_ActiveFacingArrows[m_ActiveFacingArrows.Count - 1].Mode;
					return m_ActiveFacingArrows[m_ActiveFacingArrows.Count - 1].Angle;
				}
				return float.NaN;
			}
			cmdIndex--;
		}
		if (cmdIndex < 0 || cmdIndex >= m_CommandQueue.Count)
			return float.NaN;
		
		var arrows = m_CommandQueue[cmdIndex].FacingArrows;
		if (arrows == null || arrows.Count == 0)
			return float.NaN;
		_mode = arrows[arrows.Count - 1].Mode;
		return arrows[arrows.Count - 1].Angle;
	}

	public void CollectFacingArrowDescriptors(List<FacingArrowDescriptor> _output)
	{
		if (_output == null)
			return;

		_output.Clear();

		if (m_HasActiveDestination && m_ActiveFacingArrows != null)
		{
			for (int i = 0; i < m_ActiveFacingArrows.Count; i++)
			{
				FacingArrow arrow = m_ActiveFacingArrows[i];
				Vector3 anchor = ResolveFacingArrowAnchor(arrow, _isActiveSegment: true);
				Vector3 lookPoint = arrow.HasLookPoint ? ResolveFacingArrowLookPoint(arrow, _isActiveSegment: true) : Vector3.zero;
				_output.Add(new FacingArrowDescriptor(
					0,
					i,
					true,
					anchor,
					arrow.Angle,
					arrow.Mode,
					lookPoint,
					arrow.HasLookPoint));
			}
		}

		for (int commandIndex = 0; commandIndex < m_CommandQueue.Count; commandIndex++)
		{
			List<FacingArrow> arrows = m_CommandQueue[commandIndex].FacingArrows;
			if (arrows == null || arrows.Count == 0)
				continue;

			int segmentIndex = m_HasActiveDestination ? commandIndex + 1 : commandIndex;
			for (int arrowIndex = 0; arrowIndex < arrows.Count; arrowIndex++)
			{
				FacingArrow arrow = arrows[arrowIndex];
				Vector3 anchor = ResolveFacingArrowAnchor(arrow);
				Vector3 lookPoint = arrow.HasLookPoint ? ResolveFacingArrowLookPoint(arrow) : Vector3.zero;
				_output.Add(new FacingArrowDescriptor(
					segmentIndex,
					arrowIndex,
					false,
					anchor,
					arrow.Angle,
					arrow.Mode,
					lookPoint,
					arrow.HasLookPoint));
			}
		}
	}

	public bool TryAdjustPointForFacingArrowSpacing(int _segmentIndex, ref Vector3 _worldPoint, Camera _camera = null)
	{
		if (!s_EnableArrowSpacingConstraint)
			return false;

		Camera camera = _camera != null ? _camera : Camera.main;
		bool adjusted = false;
		Vector3 bestAdjusted = _worldPoint;
		float bestDistSqr = float.MaxValue;

		if (m_HasActiveDestination && _segmentIndex == 0 && m_ActiveFacingArrows != null)
		{
			for (int i = 0; i < m_ActiveFacingArrows.Count; i++)
			{
				Vector3 anchor = ResolveFacingArrowAnchor(m_ActiveFacingArrows[i], _isActiveSegment: true);
				if (ComputeFacingArrowExclusionAdjustment(
					    camera, anchor, _worldPoint, out Vector3 candidate, ref bestDistSqr))
				{
					bestAdjusted = candidate;
					adjusted = true;
				}
			}
		}

		int commandIndex = m_HasActiveDestination ? _segmentIndex - 1 : _segmentIndex;
		if (commandIndex >= 0 && commandIndex < m_CommandQueue.Count)
		{
			List<FacingArrow> arrows = m_CommandQueue[commandIndex].FacingArrows;
			if (arrows != null)
			{
				for (int i = 0; i < arrows.Count; i++)
				{
					Vector3 anchor = ResolveFacingArrowAnchor(arrows[i]);
					if (ComputeFacingArrowExclusionAdjustment(
						    camera, anchor, _worldPoint, out Vector3 candidate, ref bestDistSqr))
					{
						bestAdjusted = candidate;
						adjusted = true;
					}
				}
			}
		}

		if (adjusted)
			_worldPoint = bestAdjusted;

		return adjusted;
	}

	private static bool ComputeFacingArrowExclusionAdjustment(
		Camera _camera,
		Vector3 _arrowAnchor,
		Vector3 _cursorPoint,
		out Vector3 _adjusted,
		ref float _bestDistSqr)
	{
		_adjusted = _cursorPoint;
		ResolveFacingArrowSpacingWorldRadii(
			_camera,
			_arrowAnchor,
			out float minSpacing,
			out float snapRadius);

		Vector3 toCursor = _cursorPoint - _arrowAnchor;
		toCursor.y = 0f;
		float dist = toCursor.magnitude;

		if (dist >= minSpacing)
			return false;

		Vector3 dir = dist > 0.001f ? toCursor / dist : Vector3.forward;

		if (dist < snapRadius)
			_adjusted = _arrowAnchor;
		else
			_adjusted = _arrowAnchor + dir * minSpacing;

		float sqrDist = (_adjusted - _cursorPoint).sqrMagnitude;
		if (sqrDist >= _bestDistSqr)
			return false;

		_bestDistSqr = sqrDist;
		return true;
	}

	private static void ResolveFacingArrowSpacingWorldRadii(
		Camera _camera,
		Vector3 _worldAnchor,
		out float _minSpacing,
		out float _snapRadius)
	{
		float metersPerPixel = EstimateMetersPerPixel(_camera, _worldAnchor);
		_minSpacing = Mathf.Clamp(
			c_FacingArrowMinSpacingPixels * metersPerPixel,
			c_FacingArrowMinSpacingWorldMin,
			c_FacingArrowMinSpacingWorldMax);
		_snapRadius = Mathf.Clamp(
			c_FacingArrowSnapPixels * metersPerPixel,
			c_FacingArrowMinSpacingWorldMin * 0.5f,
			_minSpacing * 0.5f);
	}

	private static float EstimateMetersPerPixel(Camera _camera, Vector3 _worldPoint)
	{
		if (_camera == null)
			return c_FacingArrowMinSpacingWorldMin / Mathf.Max(1f, c_FacingArrowMinSpacingPixels);

		Vector3 screen = _camera.WorldToScreenPoint(_worldPoint);
		if (screen.z <= 0.01f)
			return c_FacingArrowMinSpacingWorldMin / Mathf.Max(1f, c_FacingArrowMinSpacingPixels);

		// Horizontal pixel → world meters on the ground plane through the anchor.
		const float samplePixels = 16f;
		Ray centerRay = _camera.ScreenPointToRay(screen);
		Ray offsetRay = _camera.ScreenPointToRay(screen + new Vector3(samplePixels, 0f, 0f));
		Plane groundPlane = new Plane(Vector3.up, _worldPoint);
		if (!groundPlane.Raycast(centerRay, out float centerDist) ||
		    !groundPlane.Raycast(offsetRay, out float offsetDist))
		{
			float depth = Mathf.Abs(screen.z);
			float frustumHeight = 2f * depth * Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
			return frustumHeight / Mathf.Max(1f, _camera.pixelHeight);
		}

		Vector3 centerHit = centerRay.GetPoint(centerDist);
		Vector3 offsetHit = offsetRay.GetPoint(offsetDist);
		centerHit.y = 0f;
		offsetHit.y = 0f;
		return (offsetHit - centerHit).magnitude / samplePixels;
	}

	public bool TryRemoveFacingArrow(int _segmentIndex, int _arrowIndex)
	{
		if (_arrowIndex < 0)
			return false;

		if (m_HasActiveDestination && _segmentIndex == 0)
		{
			if (m_ActiveFacingArrows == null || _arrowIndex >= m_ActiveFacingArrows.Count)
				return false;

			m_ActiveFacingArrows.RemoveAt(_arrowIndex);
			if (m_ActiveFacingArrows.Count == 0)
				m_ActiveFacingArrows = null;

			MarkFacingArrowsDirty();
			return true;
		}

		int commandIndex = m_HasActiveDestination ? _segmentIndex - 1 : _segmentIndex;
		if (commandIndex < 0 || commandIndex >= m_CommandQueue.Count)
			return false;

		QueuedCommand cmd = m_CommandQueue[commandIndex];
		if (cmd.FacingArrows == null || _arrowIndex >= cmd.FacingArrows.Count)
			return false;

		cmd.FacingArrows.RemoveAt(_arrowIndex);
		m_CommandQueue[commandIndex] = cmd;
		MarkFacingArrowsDirty();
		return true;
	}

	public void CollectWaitPointDescriptors(List<WaitPointDescriptor> _output)
	{
		if (_output == null)
			return;

		_output.Clear();
		EnsureWaitRouteBindings();

		if (m_IsWaitingAtRouteGate && m_ActiveWaitGroup >= 1)
		{
			_output.Add(new WaitPointDescriptor(
				-1,
				true,
				m_WaitGateWorldPosition,
				m_ActiveWaitGroup));
		}
		else if (m_HasActiveDestination &&
		         m_ActiveDestinationWaitGroup >= 1)
		{
			_output.Add(new WaitPointDescriptor(
				0,
				true,
				ResolveActiveDestinationWaitIconWorldPosition(),
				m_ActiveDestinationWaitGroup));
		}

		for (int commandIndex = 0; commandIndex < m_CommandQueue.Count; commandIndex++)
		{
			QueuedCommand cmd = m_CommandQueue[commandIndex];
			int waitGroup = cmd.WaitGroup;
			if (waitGroup < 1)
				continue;

			int waypointIndex = m_HasActiveDestination ? commandIndex + 1 : commandIndex;
			if (waypointIndex < 0 || waypointIndex >= m_Waypoints.Count)
				continue;

			_output.Add(new WaitPointDescriptor(
				waypointIndex,
				false,
				ResolveWaitHoldWorldPosition(commandIndex, cmd),
				waitGroup));
		}
	}

	private Vector3 ResolveWaitHoldWorldPosition(int _commandIndex, in QueuedCommand _command)
	{
		if (_command.HasWaitRouteBinding)
			return ResolveWaitBindingWorldPosition(_command.WaitRouteSegmentIndex, _command.WaitRouteSegmentT, _command.Destination);

		if (_command.WaitIconAtWaypoint)
		{
			int waypointIndex = m_HasActiveDestination ? _commandIndex + 1 : _commandIndex;
			if (waypointIndex >= 0 && waypointIndex < m_Waypoints.Count)
				return m_Waypoints[waypointIndex];
		}

		return ComputeAutoWaitHoldWorldPosition(_commandIndex);
	}

	private Vector3 ResolveActiveDestinationWaitIconWorldPosition()
	{
		if (!m_ActiveDestinationWaitHasRouteBinding)
			return m_Waypoints.Count > 0 ? m_Waypoints[0] : transform.position;

		Vector3 holdDestination = m_Waypoints.Count > 0 ? m_Waypoints[0] : transform.position;
		return ResolveWaitBindingWorldPosition(
			m_ActiveDestinationWaitSegmentIndex,
			m_ActiveDestinationWaitSegmentT,
			holdDestination);
	}

	/// <summary>Maps wait binding to the same world point used for arrival logic.</summary>
	private Vector3 ResolveWaitBindingWorldPosition(int _segmentIndex, float _segmentT, Vector3 _holdDestination)
	{
		if (TryGetRouteSegmentEndpoints(
			    _segmentIndex,
			    _useActiveSegmentStart: _segmentIndex == 0 && m_HasActiveDestination,
			    out Vector3 segmentStart,
			    out Vector3 segmentEnd))
			return Vector3.Lerp(segmentStart, segmentEnd, Mathf.Clamp01(_segmentT));

		return _holdDestination;
	}

	private Vector3 ResolveRouteSegmentPoint(int _segmentIndex, float _segmentT)
	{
		if (TryGetRouteSegmentEndpoints(
			    _segmentIndex,
			    _useActiveSegmentStart: _segmentIndex == 0 && m_HasActiveDestination,
			    out Vector3 segmentStart,
			    out Vector3 segmentEnd))
			return Vector3.Lerp(segmentStart, segmentEnd, _segmentT);

		return transform.position;
	}

	private void BindWaitHoldToRoute(ref QueuedCommand _command, int _commandIndex, float _segmentT = 1f)
	{
		if (_command.WaitIconAtWaypoint)
		{
			int waypointIndex = m_HasActiveDestination ? _commandIndex + 1 : _commandIndex;
			if (waypointIndex < 0 || waypointIndex >= m_Waypoints.Count)
				return;

			BindRouteVertexToSegment(
				waypointIndex,
				out _command.WaitRouteSegmentIndex,
				out _command.WaitRouteSegmentT);
			_command.HasWaitRouteBinding = true;
			return;
		}

		int waitSegmentIndex = m_HasActiveDestination ? _commandIndex + 1 : _commandIndex;
		if (!TryGetRouteSegmentEndpoints(waitSegmentIndex, out _, out _))
			return;

		_command.HasWaitRouteBinding = true;
		_command.WaitRouteSegmentIndex = waitSegmentIndex;
		_command.WaitRouteSegmentT = Mathf.Clamp01(_segmentT);
	}

	private void BindRouteVertexToSegment(int _waypointIndex, out int _segmentIndex, out float _segmentT)
	{
		if (_waypointIndex < m_Waypoints.Count - 1)
		{
			_segmentIndex = _waypointIndex + 1;
			_segmentT = 0f;
			return;
		}

		_segmentIndex = Mathf.Max(0, _waypointIndex);
		_segmentT = 1f;
	}

	private void EnsureWaitRouteBindings()
	{
		for (int commandIndex = 0; commandIndex < m_CommandQueue.Count; commandIndex++)
		{
			QueuedCommand cmd = m_CommandQueue[commandIndex];
			if (cmd.WaitGroup >= 1 && !cmd.HasWaitRouteBinding)
			{
				BindWaitHoldToRoute(ref cmd, commandIndex);
				m_CommandQueue[commandIndex] = cmd;
			}
		}
	}

	private void ShiftWaitHoldSegmentsForWaypointInsert(int _insertSegmentIndex, float _insertSegmentT)
	{
		EnsureWaitRouteBindings();

		for (int commandIndex = 0; commandIndex < m_CommandQueue.Count; commandIndex++)
		{
			QueuedCommand cmd = m_CommandQueue[commandIndex];
			if (!cmd.HasWaitRouteBinding)
				continue;

			RemapRouteSegmentBindingForInsert(
				ref cmd.WaitRouteSegmentIndex,
				ref cmd.WaitRouteSegmentT,
				_insertSegmentIndex,
				_insertSegmentT);
			m_CommandQueue[commandIndex] = cmd;
		}
	}

	private void ShiftWaitHoldSegmentsAfterWaypointRemoved(int _removedWaypointIndex)
	{
		EnsureWaitRouteBindings();

		for (int commandIndex = 0; commandIndex < m_CommandQueue.Count; commandIndex++)
		{
			QueuedCommand cmd = m_CommandQueue[commandIndex];
			if (!cmd.HasWaitRouteBinding)
				continue;

			RemapRouteSegmentBindingForRemove(ref cmd.WaitRouteSegmentIndex, ref cmd.WaitRouteSegmentT, _removedWaypointIndex);
			m_CommandQueue[commandIndex] = cmd;
		}
	}

	private static void RemapRouteSegmentBindingForInsert(
		ref int _segmentIndex,
		ref float _segmentT,
		int _insertSegmentIndex,
		float _insertSegmentT)
	{
		if (_segmentIndex < _insertSegmentIndex)
			return;

		if (_segmentIndex > _insertSegmentIndex)
		{
			_segmentIndex++;
			return;
		}

		float clampedInsertT = Mathf.Clamp(_insertSegmentT, 0.0001f, 0.9999f);
		if (_segmentT <= _insertSegmentT)
		{
			_segmentT = _segmentT / clampedInsertT;
			return;
		}

		_segmentIndex = _insertSegmentIndex + 1;
		_segmentT = (_segmentT - _insertSegmentT) / (1f - clampedInsertT);
	}

	private static void RemapRouteSegmentBindingForRemove(
		ref int _segmentIndex,
		ref float _segmentT,
		int _removedWaypointIndex)
	{
		if (_segmentIndex > _removedWaypointIndex + 1)
		{
			_segmentIndex--;
			return;
		}

		if (_segmentIndex == _removedWaypointIndex + 1)
			_segmentIndex = Mathf.Max(0, _removedWaypointIndex);
	}

	private Vector3 ResolveRouteSegmentStartForPolyline(bool _useCurrentUnitPositionForActiveLeg = false)
	{
		if (!m_HasActiveDestination || _useCurrentUnitPositionForActiveLeg)
			return transform.position;

		if (m_ActiveRouteSegmentStart == Vector3.zero)
			m_ActiveRouteSegmentStart = transform.position;

		return m_ActiveRouteSegmentStart;
	}

	private Vector3 ResolveFacingArrowAnchor(in FacingArrow _arrow, bool _isActiveSegment = false)
	{
		if (_arrow.AnchorWorld != Vector3.zero)
			return _arrow.AnchorWorld;

		bool useActiveSegmentStart = _isActiveSegment && m_HasActiveDestination;
		if (CollectRouteSegmentPolyline(_arrow.RouteSegmentIndex, m_RouteSegmentPolylineBuffer, _useLiveAgentPathForActiveLeg: false) &&
		    m_RouteSegmentPolylineBuffer.Count >= 2)
			return EvaluatePolylineAtT(m_RouteSegmentPolylineBuffer, _arrow.RouteSegmentT);

		if (TryGetRouteSegmentEndpoints(_arrow.RouteSegmentIndex, useActiveSegmentStart, out Vector3 segmentStart, out Vector3 segmentEnd))
			return Vector3.Lerp(segmentStart, segmentEnd, _arrow.RouteSegmentT);

		return transform.position;
	}

	private bool TryEvaluateFacingArrowAnchorFromLogicalRoute(
		in FacingArrow _arrow,
		bool _isActiveSegment,
		out Vector3 _anchorWorld)
	{
		_anchorWorld = default;
		bool useActiveSegmentStart = _isActiveSegment && m_HasActiveDestination;
		if (CollectRouteSegmentPolyline(_arrow.RouteSegmentIndex, m_RouteSegmentPolylineBuffer, _useLiveAgentPathForActiveLeg: false) &&
		    m_RouteSegmentPolylineBuffer.Count >= 2)
		{
			_anchorWorld = EvaluatePolylineAtT(m_RouteSegmentPolylineBuffer, _arrow.RouteSegmentT);
			return true;
		}

		if (TryGetRouteSegmentEndpoints(
			    _arrow.RouteSegmentIndex,
			    useActiveSegmentStart,
			    out Vector3 segmentStart,
			    out Vector3 segmentEnd))
		{
			_anchorWorld = Vector3.Lerp(segmentStart, segmentEnd, _arrow.RouteSegmentT);
			return true;
		}

		return false;
	}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
	private void LogFacingArrowVisualAnchorDriftIfAny(in FacingArrow _arrow, bool _isActiveSegment)
	{
		if (!FacingArrowDebug.VisualDriftOutputActive || _arrow.AnchorWorld == Vector3.zero)
			return;

		int driftKey = BuildFacingArrowVisualDriftKey(_arrow);
		if (!m_FacingArrowVisualDriftReportedKeys.Add(driftKey))
			return;

		if (!TryEvaluateFacingArrowAnchorFromLogicalRoute(_arrow, _isActiveSegment, out Vector3 polylineAnchor))
			return;

		float dx = polylineAnchor.x - _arrow.AnchorWorld.x;
		float dz = polylineAnchor.z - _arrow.AnchorWorld.z;
		float drift = Mathf.Sqrt(dx * dx + dz * dz);
		if (drift < FacingArrowDebug.VisualDriftLogMinMeters)
			return;

		FacingArrowDebug.Log(
			this,
			$"VISUAL_DRIFT {FormatFacingArrowShort(_arrow)} fixed={FormatRoutePoint(_arrow.AnchorWorld)} " +
			$"polyline={FormatRoutePoint(polylineAnchor)} drift={drift:F2}m activeSeg={_isActiveSegment} " +
			$"legStart={FormatRoutePoint(ResolveRouteSegmentStartForPolyline())}");
	}
#endif

	private Vector3 ResolveFacingArrowLookPoint(in FacingArrow _arrow, bool _isActiveSegment = false)
	{
		if (!_arrow.HasLookPoint)
			return Vector3.zero;

		// Точка на земле фиксирована в world space; offset от anchor на маршруте устаревает при движении юнита.
		if (_arrow.LookPointWorld != Vector3.zero)
			return _arrow.LookPointWorld;

		return ResolveFacingArrowAnchor(_arrow, _isActiveSegment) + _arrow.LookOffsetFromAnchor;
	}

	private bool TryGetRouteSegmentEndpoints(int _segmentIndex, out Vector3 _start, out Vector3 _end)
	{
		return TryGetRouteSegmentEndpoints(_segmentIndex, _useActiveSegmentStart: false, out _start, out _end);
	}

	private bool TryGetRouteSegmentEndpoints(
		int _segmentIndex,
		bool _useActiveSegmentStart,
		out Vector3 _start,
		out Vector3 _end)
	{
		_start = Vector3.zero;
		_end = Vector3.zero;
		if (m_Waypoints.Count == 0)
			return false;

		if (_segmentIndex == 0)
		{
			_start = _useActiveSegmentStart && m_HasActiveDestination
				? ResolveRouteSegmentStartForPolyline()
				: transform.position;
			_end = m_Waypoints[0];
			return true;
		}

		if (_segmentIndex < 1 || _segmentIndex >= m_Waypoints.Count)
			return false;

		_start = m_Waypoints[_segmentIndex - 1];
		_end = m_Waypoints[_segmentIndex];
		return true;
	}

	private static float ComputeRouteSegmentT(Vector3 _point, Vector3 _start, Vector3 _end)
	{
		Vector3 segment = _end - _start;
		segment.y = 0f;
		if (segment.sqrMagnitude < 0.0001f)
			return 0f;

		Vector3 toPoint = _point - _start;
		toPoint.y = 0f;
		return Mathf.Clamp01(Vector3.Dot(toPoint, segment) / segment.sqrMagnitude);
	}

	private static int AllocateArrowId() => ++s_NextArrowId;
	private int AllocateCommandId() => ++m_NextCommandId;

	private FacingArrow BindFacingArrowToRouteSegment(
		FacingArrow _arrow,
		int _segmentIndex,
		Vector3 _anchorWorld,
		Vector3? _lookPointWorld = null,
		bool _useActiveSegmentStart = false)
	{
		if (_arrow.ArrowId == 0)
			_arrow.ArrowId = AllocateArrowId();
		_arrow.HasLastScanUnitT = false;
		_arrow.LastScanUnitT = 0f;
		_arrow.RouteSegmentIndex = _segmentIndex;
		_arrow.AnchorWorld = _anchorWorld;
		if (CollectRouteSegmentPolyline(_segmentIndex, m_RouteSegmentPolylineBuffer, _useLiveAgentPathForActiveLeg: false) &&
		    m_RouteSegmentPolylineBuffer.Count >= 2)
			_arrow.RouteSegmentT = ComputeRouteSegmentTAlongPolyline(m_RouteSegmentPolylineBuffer, _anchorWorld);
		else if (TryGetRouteSegmentEndpoints(_segmentIndex, _useActiveSegmentStart, out Vector3 segmentStart, out Vector3 segmentEnd))
			_arrow.RouteSegmentT = ComputeRouteSegmentT(_anchorWorld, segmentStart, segmentEnd);
		else
			_arrow.RouteSegmentT = 0f;

		if (_arrow.HasLookPoint && _lookPointWorld.HasValue)
		{
			Vector3 anchor = ResolveFacingArrowAnchor(_arrow, _useActiveSegmentStart);
			_arrow.LookPointWorld = _lookPointWorld.Value;
			_arrow.LookOffsetFromAnchor = _lookPointWorld.Value - anchor;
		}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		MovementTrace.Log(
			this,
			UnitActionLog.RouteArrow,
			$"ARROW_CREATE arrowId={_arrow.ArrowId} {FormatFacingArrowShort(_arrow)} " +
			$"anchor={FormatRoutePoint(_arrow.AnchorWorld)} activateAtStart={(_arrow.ActivateAtSegmentStart ? 1 : 0)}");
#endif

		return _arrow;
	}

	private bool TryGetFacingArrow(bool _isActiveSegment, int _commandIndex, int _arrowIndex, out FacingArrow _arrow)
	{
		_arrow = default;
		if (_isActiveSegment)
		{
			if (m_ActiveFacingArrows == null || _arrowIndex < 0 || _arrowIndex >= m_ActiveFacingArrows.Count)
				return false;

			_arrow = m_ActiveFacingArrows[_arrowIndex];
			return true;
		}

		if (_commandIndex < 0 || _commandIndex >= m_CommandQueue.Count)
			return false;

		List<FacingArrow> arrows = m_CommandQueue[_commandIndex].FacingArrows;
		if (arrows == null || _arrowIndex < 0 || _arrowIndex >= arrows.Count)
			return false;

		_arrow = arrows[_arrowIndex];
		return true;
	}

	public bool TryCycleWaitGroupForWaypoint(int _waypointIndex)
	{
		if (_waypointIndex < 0 && m_IsWaitingAtRouteGate && m_ActiveWaitGroup >= 1)
		{
			m_ActiveWaitGroup = m_ActiveWaitGroup >= 3 ? 1 : m_ActiveWaitGroup + 1;
			MarkFacingArrowsDirty();
			return true;
		}

		if (!TryGetWaitGroupForWaypoint(_waypointIndex, out int currentGroup))
			return TrySetWaitGroupForWaypoint(_waypointIndex, 1, _manualPlacement: false);

		int nextGroup = currentGroup >= 3 ? 1 : currentGroup + 1;
		return TrySetWaitGroupForWaypoint(_waypointIndex, nextGroup, _preserveWaitHoldPosition: true);
	}

	public bool TryRemoveWaitPointAtWaypoint(int _waypointIndex)
	{
		if (_waypointIndex < 0 && m_IsWaitingAtRouteGate)
		{
			ResumeAfterWaitGroupRemoved();
			MarkFacingArrowsDirty();
			return true;
		}

		if (!TryGetWaitGroupForWaypoint(_waypointIndex, out _))
			return false;

		if (!TrySetWaitGroupForWaypoint(_waypointIndex, 0))
			return false;

		return true;
	}

	#region Route Orders
	public void AddGrenadeOrder(GrenadeRouteOrder _order)
	{
		m_GrenadeOrders.Add(_order);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteOrderEvent(
			$"ORDER_QUEUED grenade type={_order.Type} seg={_order.RouteWaypointIndex} t={_order.RouteSegmentT:F3} " +
			$"anchor={FormatRoutePoint(_order.WaypointPosition)} target={FormatRoutePoint(_order.TargetPosition)}");
#endif
	}

	public void AddReloadOrder(ReloadRouteOrder _order)
	{
		m_ReloadOrders.Add(_order);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteOrderEvent(
			$"ORDER_QUEUED reload seg={_order.RouteSegmentIndex} t={_order.RouteSegmentT:F3} " +
			$"anchor={FormatRoutePoint(_order.WaypointPosition)}");
#endif
	}

	public void AddLocomotionOrder(LocomotionRouteOrder _order)
	{
		m_LocomotionOrders.Add(_order);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteOrderEvent(
			$"ORDER_QUEUED locomotion tier={_order.MoveTier} stance={_order.Stance} " +
			$"seg={_order.RouteSegmentIndex} t={_order.RouteSegmentT:F3} " +
			$"anchor={FormatRoutePoint(_order.WaypointPosition)}");
#endif
	}

	public void AddRefillOrder(MagazineRefillRouteOrder _order)
	{
		m_RefillOrders.Add(_order);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteOrderEvent(
			$"ORDER_QUEUED refill seg={_order.RouteSegmentIndex} t={_order.RouteSegmentT:F3} " +
			$"anchor={FormatRoutePoint(_order.WaypointPosition)}");
#endif
	}

	public void AddRocketLauncherOrder(RocketLauncherRouteOrder _order)
	{
		m_RocketLauncherOrders.Add(_order);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteOrderEvent(
			$"ORDER_QUEUED rocket bag={_order.BagIndex} seg={_order.RouteSegmentIndex} t={_order.RouteSegmentT:F3} " +
			$"anchor={FormatRoutePoint(_order.WaypointPosition)}");
#endif
	}

	public bool TryRemoveGrenadeOrder(int _index)
	{
		if (_index < 0 || _index >= m_GrenadeOrders.Count)
			return false;
		m_GrenadeOrders.RemoveAt(_index);
		return true;
	}

	public bool TryRemoveReloadOrder(int _index)
	{
		if (_index < 0 || _index >= m_ReloadOrders.Count)
			return false;
		m_ReloadOrders.RemoveAt(_index);
		return true;
	}

	public bool TryRemoveLocomotionOrder(int _index)
	{
		if (_index < 0 || _index >= m_LocomotionOrders.Count)
			return false;
		m_LocomotionOrders.RemoveAt(_index);
		return true;
	}

	public bool TryRemoveRefillOrder(int _index)
	{
		if (_index < 0 || _index >= m_RefillOrders.Count)
			return false;
		m_RefillOrders.RemoveAt(_index);
		return true;
	}

	public bool TryRemoveRocketLauncherOrder(int _index)
	{
		if (_index < 0 || _index >= m_RocketLauncherOrders.Count)
			return false;
		m_RocketLauncherOrders.RemoveAt(_index);
		return true;
	}

	public bool TryGetGrenadeOrderWorldPosition(int _index, out Vector3 _worldPos)
	{
		if (_index < 0 || _index >= m_GrenadeOrders.Count)
		{
			_worldPos = Vector3.zero;
			return false;
		}

		_worldPos = m_GrenadeOrders[_index].WaypointPosition;
		return true;
	}

	public bool TryGetReloadOrderWorldPosition(int _index, out Vector3 _worldPos)
	{
		if (_index < 0 || _index >= m_ReloadOrders.Count)
		{
			_worldPos = Vector3.zero;
			return false;
		}

		_worldPos = m_ReloadOrders[_index].WaypointPosition;
		return true;
	}

	public bool TryGetLocomotionOrderWorldPosition(int _index, out Vector3 _worldPos)
	{
		if (_index < 0 || _index >= m_LocomotionOrders.Count)
		{
			_worldPos = Vector3.zero;
			return false;
		}

		_worldPos = m_LocomotionOrders[_index].WaypointPosition;
		return true;
	}

	public bool TryGetRefillOrderWorldPosition(int _index, out Vector3 _worldPos)
	{
		if (_index < 0 || _index >= m_RefillOrders.Count)
		{
			_worldPos = Vector3.zero;
			return false;
		}

		_worldPos = m_RefillOrders[_index].WaypointPosition;
		return true;
	}

	public bool TryGetRocketLauncherOrderWorldPosition(int _index, out Vector3 _worldPos)
	{
		if (_index < 0 || _index >= m_RocketLauncherOrders.Count)
		{
			_worldPos = Vector3.zero;
			return false;
		}

		_worldPos = m_RocketLauncherOrders[_index].WaypointPosition;
		return true;
	}

	public int GetGrenadeOrderCountByType(GrenadeType _type)
	{
		int count = 0;
		for (int i = 0; i < m_GrenadeOrders.Count; i++)
		{
			if (m_GrenadeOrders[i].Type == _type)
				count++;
		}

		return count;
	}

	public bool HasGrenadeOrderAtWaypoint(int _waypointIndex)
	{
		for (int i = 0; i < m_GrenadeOrders.Count; i++)
		{
			if (m_GrenadeOrders[i].RouteWaypointIndex == _waypointIndex)
				return true;
		}

		return false;
	}

	public bool TryGetGrenadeOrderForWaypoint(int _waypointIndex, out GrenadeRouteOrder _order)
	{
		for (int i = 0; i < m_GrenadeOrders.Count; i++)
		{
			if (m_GrenadeOrders[i].RouteWaypointIndex == _waypointIndex)
			{
				_order = m_GrenadeOrders[i];
				return true;
			}
		}

		_order = default;
		return false;
	}

	public void ClearGrenadeOrders() => m_GrenadeOrders.Clear();

	public void ClearAllRouteOrders()
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		if (m_GrenadeOrders.Count > 0 || m_ReloadOrders.Count > 0 || m_LocomotionOrders.Count > 0 ||
		    m_RefillOrders.Count > 0 || m_RocketLauncherOrders.Count > 0 ||
		    m_IsExecutingGrenadeOrder || m_IsExecutingRouteOrder)
		{
			LogRouteOrderEvent("ORDER_CLEAR_ALL");
		}
#endif
		m_GrenadeOrders.Clear();
		m_ReloadOrders.Clear();
		m_LocomotionOrders.Clear();
		m_RefillOrders.Clear();
		m_RocketLauncherOrders.Clear();
		m_IsExecutingGrenadeOrder = false;
		m_IsExecutingRouteOrder = false;
	}

	public bool IsExecutingGrenadeOrder => m_IsExecutingGrenadeOrder;

	public bool TryComputeRouteSegmentT(int _segmentIndex, Vector3 _worldPoint, out float _segmentT)
	{
		_segmentT = 1f;
		if (_segmentIndex < 0 || _segmentIndex >= m_Waypoints.Count)
			return false;

		bool useLiveAgent = m_HasActiveDestination && _segmentIndex == 0;
		if (CollectRouteSegmentPolyline(_segmentIndex, m_RouteSegmentPolylineBuffer, useLiveAgent) &&
		    m_RouteSegmentPolylineBuffer.Count >= 2)
		{
			_segmentT = ComputeRouteSegmentTAlongPolyline(m_RouteSegmentPolylineBuffer, _worldPoint);
			return true;
		}

		if (TryGetRouteSegmentEndpoints(
			    _segmentIndex,
			    _useActiveSegmentStart: useLiveAgent,
			    out Vector3 segmentStart,
			    out Vector3 segmentEnd))
		{
			_segmentT = ComputeRouteSegmentT(_worldPoint, segmentStart, segmentEnd);
			return true;
		}

		return false;
	}

	private void UpdateActiveRouteOrders()
	{
		if (m_IsExecutingGrenadeOrder || m_IsExecutingRouteOrder)
			return;
		if (!m_HasActiveDestination)
			return;
		if (m_IsWaitingAtRouteGate)
			return;

		Vector3 unitPos = transform.position;

		if (TryActivateReachedGrenadeOrder(unitPos))
			return;
		if (TryActivateReachedRocketLauncherOrder(unitPos))
			return;
		if (TryActivateReachedReloadOrder(unitPos))
			return;
		if (TryActivateReachedRefillOrder(unitPos))
			return;
		TryActivateReachedLocomotionOrder(unitPos);
	}

	private static bool HasReachedRouteOrderAnchor(Vector3 _unitPos, Vector3 _anchorWorld)
	{
		float dx = _unitPos.x - _anchorWorld.x;
		float dz = _unitPos.z - _anchorWorld.z;
		return dx * dx + dz * dz <= c_FacingArrowActivationReachRadius * c_FacingArrowActivationReachRadius;
	}

	private void StopAgentForRouteOrder(string _reason)
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteMoveEvent($"STOP reason={_reason}");
#endif
		if (m_LocomotionDriver != null)
			m_LocomotionDriver.HardStop();
	}

	private void ResumeRouteAfterOrder(string _reason)
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteOrderEvent($"ORDER_DONE reason={_reason}");
#endif
		m_IsExecutingRouteOrder = false;
		m_IsExecutingGrenadeOrder = false;
		ResumeAgentAfterRouteGate("orderDone:" + _reason);

		if (m_HasActiveDestination && m_Waypoints.Count > 0)
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteMoveEvent($"MOVE_RESUME afterOrder={_reason} dest={FormatRoutePointSafe(m_Waypoints[0])}");
#endif
			IssueMoveOrderForCurrentWaypoint(m_Waypoints[0], m_ActiveMoveTier);
		}
		else
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteMoveEvent($"MOVE_RESUME_ADVANCE afterOrder={_reason}");
#endif
			TryAdvanceRouteQueue("afterOrder");
		}
	}

	private static string FormatRoutePointSafe(Vector3 _point)
	{
		return $"({_point.x:F1},{_point.z:F1})";
	}

	private bool TryActivateReachedGrenadeOrder(Vector3 _unitPos)
	{
		for (int i = 0; i < m_GrenadeOrders.Count; i++)
		{
			GrenadeRouteOrder order = m_GrenadeOrders[i];
			if (order.RouteWaypointIndex != 0)
				continue;
			if (!HasReachedRouteOrderAnchor(_unitPos, order.WaypointPosition))
				continue;

			return TryStartGrenadeOrderAtIndex(i);
		}

		return false;
	}

	private bool TryActivateReachedReloadOrder(Vector3 _unitPos)
	{
		for (int i = 0; i < m_ReloadOrders.Count; i++)
		{
			ReloadRouteOrder order = m_ReloadOrders[i];
			if (order.RouteSegmentIndex != 0)
				continue;
			if (!HasReachedRouteOrderAnchor(_unitPos, order.WaypointPosition))
				continue;

			m_ReloadOrders.RemoveAt(i);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteOrderEvent(
				$"ORDER_EXEC reload anchor={FormatRoutePointSafe(order.WaypointPosition)}");
#endif
			EndRouteRunForBlockingOrder("reloadOrder");
			m_IsExecutingRouteOrder = true;
			StopAgentForRouteOrder("reloadOrder");
			StartWeaponReload();
			if (m_RouteReloadWaitCoroutine != null)
				StopCoroutine(m_RouteReloadWaitCoroutine);
			m_RouteReloadWaitCoroutine = StartCoroutine(CoWaitReloadThenResume());
			return true;
		}

		return false;
	}

	private bool TryActivateReachedRefillOrder(Vector3 _unitPos)
	{
		for (int i = 0; i < m_RefillOrders.Count; i++)
		{
			MagazineRefillRouteOrder order = m_RefillOrders[i];
			if (order.RouteSegmentIndex != 0)
				continue;
			if (!HasReachedRouteOrderAnchor(_unitPos, order.WaypointPosition))
				continue;

			m_RefillOrders.RemoveAt(i);
			if (m_MagazineLoadingController == null)
				m_MagazineLoadingController = GetComponent<UnitMagazineLoadingController>();

			EndRouteRunForBlockingOrder("refillOrder");
			m_IsExecutingRouteOrder = true;
			StopAgentForRouteOrder("refillOrder");
			if (m_MagazineLoadingController == null || !m_MagazineLoadingController.TryStartLoadingAllMagazines())
			{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
				LogRouteOrderEvent(
					$"ORDER_SKIP refill reason=cannotStartLoadAll anchor={FormatRoutePointSafe(order.WaypointPosition)}");
#endif
				ResumeRouteAfterOrder("refillSkipped");
				return true;
			}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteOrderEvent(
				$"ORDER_EXEC refill anchor={FormatRoutePointSafe(order.WaypointPosition)}");
#endif
			m_MagazineLoadingController.AllMagazinesLoadingCompleted += OnRefillRouteOrderCompleted;
			return true;
		}

		return false;
	}

	private void OnRefillRouteOrderCompleted()
	{
		if (m_MagazineLoadingController != null)
			m_MagazineLoadingController.AllMagazinesLoadingCompleted -= OnRefillRouteOrderCompleted;

		if (!m_IsExecutingRouteOrder)
			return;

		ResumeRouteAfterOrder("refillCompleted");
	}

	private bool TryActivateReachedLocomotionOrder(Vector3 _unitPos)
	{
		for (int i = 0; i < m_LocomotionOrders.Count; i++)
		{
			LocomotionRouteOrder order = m_LocomotionOrders[i];
			if (order.RouteSegmentIndex != 0)
				continue;
			if (!HasReachedOrPassedRouteOrder(_unitPos, order.RouteSegmentIndex, order.RouteSegmentT, order.WaypointPosition))
				continue;

			m_LocomotionOrders.RemoveAt(i);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteOrderEvent(
				$"ORDER_EXEC locomotion tier={order.MoveTier} stance={order.Stance} " +
				$"anchor={FormatRoutePointSafe(order.WaypointPosition)}");
#endif
			ApplyLocomotionRouteOrder(order);
			return true;
		}

		return false;
	}

	/// <summary>
	/// Reach by planar radius OR by having marched past the order's segment T
	/// (nav path / green-arrow strafe often miss the visual polyline anchor).
	/// </summary>
	private bool HasReachedOrPassedRouteOrder(
		Vector3 _unitPos,
		int _segmentIndex,
		float _orderSegmentT,
		Vector3 _anchorWorld)
	{
		if (HasReachedRouteOrderAnchor(_unitPos, _anchorWorld))
			return true;

		if (_segmentIndex != 0 || !m_HasActiveDestination)
			return false;

		if (!TryGetRouteSegmentProgressForUnit(0, _unitPos, out float unitT))
			return false;

		const float passedSlack = 0.02f;
		return unitT + passedSlack >= _orderSegmentT;
	}

	private void ApplyLocomotionRouteOrder(in LocomotionRouteOrder _order)
	{
		bool tierOnlyActive = m_HasActiveDestination &&
		                      m_Waypoints.Count > 0 &&
		                      m_LocomotionDriver != null &&
		                      m_ActiveRouteStance == _order.Stance;

		if (tierOnlyActive)
		{
			ApplyTierOnlyToActiveRoute(_order.MoveTier);
			PropagateLocomotionToRemainingRoute(_order.MoveTier, _order.Stance);
			RebuildPathLine();
			return;
		}

		m_ActiveMoveTier = _order.MoveTier;
		m_ActiveRouteStance = _order.Stance;
		// Stance must be immediate: ScheduleRtsCommand cancels any prior pending command,
		// so RequestStance() + IssueMoveOrder() used to drop crouch every time.
		ApplyStanceImmediate(_order.Stance);
		PropagateLocomotionToRemainingRoute(_order.MoveTier, _order.Stance);
		RebuildPathLine();

		if (m_HasActiveDestination && m_Waypoints.Count > 0)
			IssueMoveOrderForCurrentWaypoint(m_Waypoints[0], m_ActiveMoveTier);
	}

	/// <summary>
	/// Route-menu Run is sticky until the next blocking route order. Orders that cannot run
	/// (grenade/rocket/reload/refill/wait/facing) must still execute — permanently switch the
	/// rest of the route to Walk instead of skipping them or only pausing run.
	/// </summary>
	private void EndRouteRunForBlockingOrder(
		string _reason,
		FastMoveExitReason _fastReason = FastMoveExitReason.BlockingAction)
	{
		bool lockActive = m_ReadyHands != null && m_ReadyHands.IsFastMoveReadyLocked;
		if (!IsRunOrSprintMoveTier(m_ActiveMoveTier) &&
		    !IsActiveRunOrSprintMovement &&
		    !lockActive)
			return;

		bool hasRemainingRoute = m_HasActiveDestination || m_Waypoints.Count > 0 || m_CommandQueue.Count > 0;

		m_ActiveMoveTier = UnitClickToMove.MoveTier.Walk;
		if (m_IsExecutingSmoothingArc)
			m_SmoothingMoveTier = UnitClickToMove.MoveTier.Walk;

		if (m_ActiveRouteStance != LocomotionStance.Crouch)
			m_ActiveRouteStance = LocomotionStance.Standing;

		if (hasRemainingRoute)
			PropagateLocomotionToRemainingRoute(UnitClickToMove.MoveTier.Walk, m_ActiveRouteStance);

		m_GroupMoveSession?.SetMoveTier(UnitClickToMove.MoveTier.Walk);

		if (m_ClickToMove != null)
			m_ClickToMove.ForceWalkMoveMode(_fastReason);
		else if (m_LocomotionDriver != null)
			m_LocomotionDriver.ForceWalkMoveMode(_fastReason);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteOrderEvent(
			$"RUN_END reason={_reason} fastReason={_fastReason} sticky=false remainingRoute={hasRemainingRoute}");
#endif
		RebuildPathLine();
	}

	/// <summary>
	/// Route locomotion is sticky from the trigger point onward until another loco order
	/// or <see cref="EndRouteRunForBlockingOrder"/>. Without propagation, the next DEQUEUE
	/// resets tier/stance from the original waypoint command.
	/// </summary>
	private void PropagateLocomotionToRemainingRoute(
		UnitClickToMove.MoveTier _moveTier,
		LocomotionStance _stance)
	{
		for (int i = 0; i < m_CommandQueue.Count; i++)
			SetQueuedCommandTier(i, _moveTier, _stance);
	}

	private void ApplyStanceImmediate(LocomotionStance _stance)
	{
		if (_stance == LocomotionStance.Prone && !LocomotionProneFeature.Enabled)
			return;

		if (_stance == LocomotionStance.Prone)
			m_MagazineLoadingController?.StopLoading();

		if (m_Stance != null)
			m_Stance.RequestStance(_stance);
	}

	private bool TryActivateReachedRocketLauncherOrder(Vector3 _unitPos)
	{
		for (int i = 0; i < m_RocketLauncherOrders.Count; i++)
		{
			RocketLauncherRouteOrder order = m_RocketLauncherOrders[i];
			if (order.RouteSegmentIndex != 0)
				continue;
			if (!HasReachedRouteOrderAnchor(_unitPos, order.WaypointPosition))
				continue;

			m_RocketLauncherOrders.RemoveAt(i);
			if (m_RocketLauncherOrderController == null)
				m_RocketLauncherOrderController = GetComponent<UnitRocketLauncherOrderController>();

			EndRouteRunForBlockingOrder("rocketOrder");
			m_IsExecutingRouteOrder = true;
			StopAgentForRouteOrder("rocketOrder");

			int bagIndex = ResolveRocketLauncherBagIndex(order);
			bool started = false;
			if (m_RocketLauncherOrderController != null && bagIndex >= 0)
			{
				started = order.HasTargetPosition
					? m_RocketLauncherOrderController.TryStartOrderAtPoint(
						bagIndex,
						order.TargetPosition,
						out _)
					: m_RocketLauncherOrderController.TryStartReloadOrder(bagIndex, out _);
			}

			if (!started)
			{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
				LogRouteOrderEvent(
					$"ORDER_SKIP rocket reason=cannotStart bagResolved={bagIndex} " +
					$"orderedBag={order.BagIndex} anchor={FormatRoutePointSafe(order.WaypointPosition)}");
#endif
				ResumeRouteAfterOrder("rocketSkipped");
				return true;
			}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteOrderEvent(
				$"ORDER_EXEC rocket bag={bagIndex} anchor={FormatRoutePointSafe(order.WaypointPosition)}");
#endif
			m_RocketLauncherOrderController.OrderStateChanged += OnRocketLauncherRouteOrderStateChanged;
			return true;
		}

		return false;
	}

	private int ResolveRocketLauncherBagIndex(in RocketLauncherRouteOrder _order)
	{
		if (m_CharacterInventory == null)
			m_CharacterInventory = GetComponent<CharacterInventory>();
		if (m_CharacterInventory == null)
			return -1;

		if (_order.LauncherInstance != null)
		{
			for (int i = 0; i < m_CharacterInventory.BagCount; i++)
			{
				InventorySlotRuntimeData slot = m_CharacterInventory.BagItems[i];
				if (!slot.IsEmpty && ReferenceEquals(slot.InstanceState, _order.LauncherInstance))
					return i;
			}
		}

		if (_order.BagIndex >= 0 && _order.BagIndex < m_CharacterInventory.BagCount)
		{
			InventorySlotRuntimeData slot = m_CharacterInventory.BagItems[_order.BagIndex];
			if (!slot.IsEmpty && slot.Definition != null && slot.Definition.IsRocketLauncher)
				return _order.BagIndex;
		}

		return -1;
	}

	private void OnRocketLauncherRouteOrderStateChanged()
	{
		if (m_RocketLauncherOrderController == null)
			return;
		if (m_RocketLauncherOrderController.IsBusy)
			return;

		m_RocketLauncherOrderController.OrderStateChanged -= OnRocketLauncherRouteOrderStateChanged;
		if (!m_IsExecutingRouteOrder)
			return;

		ResumeRouteAfterOrder("rocketCompleted");
	}

	private IEnumerator CoWaitReloadThenResume()
	{
		if (m_WeaponReloadController == null)
			m_WeaponReloadController = GetComponent<UnitWeaponReloadController>();

		float timeout = 12f;
		float elapsed = 0f;
		while (elapsed < timeout)
		{
			elapsed += Time.deltaTime;
			if (m_WeaponReloadController == null || !m_WeaponReloadController.IsReloadBusy)
				break;
			yield return null;
		}

		m_RouteReloadWaitCoroutine = null;
		ResumeRouteAfterOrder(elapsed >= timeout ? "reloadTimeout" : "reloadCompleted");
	}

	public bool TryStartGrenadeOrderAtWaypoint()
	{
		for (int i = 0; i < m_GrenadeOrders.Count; i++)
		{
			if (m_GrenadeOrders[i].RouteWaypointIndex != 0)
				continue;
			return TryStartGrenadeOrderAtIndex(i);
		}

		return false;
	}

	private bool TryStartGrenadeOrderAtIndex(int _index)
	{
		if (m_IsExecutingGrenadeOrder || m_IsExecutingRouteOrder)
			return false;
		if (_index < 0 || _index >= m_GrenadeOrders.Count)
			return false;

		GrenadeRouteOrder order = m_GrenadeOrders[_index];

		if (m_GrenadeThrowController == null)
			m_GrenadeThrowController = GetComponent<UnitGrenadeThrowController>();
		if (m_GrenadeThrowController == null || !m_GrenadeThrowController.CanStartThrow())
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteOrderEvent(
				$"ORDER_SKIP grenade reason=cannotStartThrow type={order.Type} " +
				$"anchor={FormatRoutePointSafe(order.WaypointPosition)}");
#endif
			m_GrenadeOrders.RemoveAt(_index);
			return false;
		}

		if (!m_GrenadeThrowController.SetSelectedType(order.Type))
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteOrderEvent(
				$"ORDER_SKIP grenade reason=typeUnavailable type={order.Type} " +
				$"anchor={FormatRoutePointSafe(order.WaypointPosition)}");
#endif
			m_GrenadeOrders.RemoveAt(_index);
			return false;
		}

		m_IsExecutingGrenadeOrder = true;
		m_PendingGrenadeOrder = order;
		m_GrenadeOrders.RemoveAt(_index);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteOrderEvent(
			$"ORDER_EXEC grenade type={order.Type} target={FormatRoutePointSafe(order.TargetPosition)} " +
			$"anchor={FormatRoutePointSafe(order.WaypointPosition)}");
#endif
		EndRouteRunForBlockingOrder("grenadeOrder");
		StopAgentForRouteOrder("grenadeOrder");

		m_GrenadeThrowController.BeginAiming();
		m_GrenadeThrowController.SetTargetPosition(order.TargetPosition);
		m_GrenadeThrowController.ThrowCompleted += OnGrenadeThrowCompleted;
		m_GrenadeThrowController.ConfirmThrow(false);

		return true;
	}

	private void OnGrenadeThrowCompleted()
	{
		if (m_GrenadeThrowController != null)
			m_GrenadeThrowController.ThrowCompleted -= OnGrenadeThrowCompleted;

		if (!m_IsExecutingGrenadeOrder)
			return;

		m_IsExecutingGrenadeOrder = false;
		ResumeRouteAfterOrder("grenadeCompleted");
	}

	private void ShiftRouteOrdersAfterWaypointRemoved(int _removedWaypointIndex)
	{
		ShiftGrenadeOrdersAfterWaypointRemoved();
		ShiftOrderListSegmentsForRemove(m_ReloadOrders, _removedWaypointIndex);
		ShiftOrderListSegmentsForRemove(m_LocomotionOrders, _removedWaypointIndex);
		ShiftOrderListSegmentsForRemove(m_RefillOrders, _removedWaypointIndex);
		ShiftOrderListSegmentsForRemove(m_RocketLauncherOrders, _removedWaypointIndex);
	}

	private void ShiftRouteOrdersForWaypointInsert(int _insertSegmentIndex, float _insertSegmentT)
	{
		for (int i = 0; i < m_GrenadeOrders.Count; i++)
		{
			GrenadeRouteOrder order = m_GrenadeOrders[i];
			int segmentIndex = order.RouteWaypointIndex;
			float segmentT = order.RouteSegmentT;
			RemapRouteSegmentBindingForInsert(ref segmentIndex, ref segmentT, _insertSegmentIndex, _insertSegmentT);
			order.RouteWaypointIndex = segmentIndex;
			order.RouteSegmentT = segmentT;
			m_GrenadeOrders[i] = order;
		}

		ShiftOrderListSegmentsForInsert(m_ReloadOrders, _insertSegmentIndex, _insertSegmentT);
		ShiftOrderListSegmentsForInsert(m_LocomotionOrders, _insertSegmentIndex, _insertSegmentT);
		ShiftOrderListSegmentsForInsert(m_RefillOrders, _insertSegmentIndex, _insertSegmentT);
		ShiftOrderListSegmentsForInsert(m_RocketLauncherOrders, _insertSegmentIndex, _insertSegmentT);
	}

	private void ShiftOrderListSegmentsForRemove(List<ReloadRouteOrder> _orders, int _removedWaypointIndex)
	{
		for (int i = _orders.Count - 1; i >= 0; i--)
		{
			ReloadRouteOrder order = _orders[i];
			if (_removedWaypointIndex == 0)
			{
				int prevSeg = order.RouteSegmentIndex;
				order.RouteSegmentIndex--;
				if (order.RouteSegmentIndex < 0)
				{
					int salvageIndex = order.RouteSegmentIndex;
					if (TrySalvageOrderOntoNextLeg(order.WaypointPosition, ref salvageIndex))
					{
						order.RouteSegmentIndex = salvageIndex;
						_orders[i] = order;
						continue;
					}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
					LogRouteOrderEvent(
						$"ORDER_DROPPED reload reason=segmentAdvanceMissed prevSeg={prevSeg} " +
						$"anchor={FormatRoutePointSafe(order.WaypointPosition)}");
#endif
					_orders.RemoveAt(i);
					continue;
				}

				_orders[i] = order;
				continue;
			}

			int segmentIndex = order.RouteSegmentIndex;
			float segmentT = order.RouteSegmentT;
			RemapRouteSegmentBindingForRemove(ref segmentIndex, ref segmentT, _removedWaypointIndex);
			if (segmentIndex < 0)
			{
				_orders.RemoveAt(i);
				continue;
			}

			order.RouteSegmentIndex = segmentIndex;
			order.RouteSegmentT = segmentT;
			_orders[i] = order;
		}
	}

	private void ShiftOrderListSegmentsForRemove(List<LocomotionRouteOrder> _orders, int _removedWaypointIndex)
	{
		for (int i = _orders.Count - 1; i >= 0; i--)
		{
			LocomotionRouteOrder order = _orders[i];
			if (_removedWaypointIndex == 0)
			{
				int prevSeg = order.RouteSegmentIndex;
				order.RouteSegmentIndex--;
				if (order.RouteSegmentIndex < 0)
				{
					int salvageIndex = order.RouteSegmentIndex;
					if (TrySalvageOrderOntoNextLeg(order.WaypointPosition, ref salvageIndex))
					{
						order.RouteSegmentIndex = salvageIndex;
						_orders[i] = order;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
						LogRouteOrderEvent(
							$"ORDER_SALVAGE locomotion reason=nextLegAnchor prevSeg={prevSeg} " +
							$"anchor={FormatRoutePointSafe(order.WaypointPosition)}");
#endif
						continue;
					}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
					LogRouteOrderEvent(
						$"ORDER_DROPPED locomotion reason=segmentAdvanceMissed prevSeg={prevSeg} " +
						$"anchor={FormatRoutePointSafe(order.WaypointPosition)}");
#endif
					_orders.RemoveAt(i);
					continue;
				}

				_orders[i] = order;
				continue;
			}

			int segmentIndex = order.RouteSegmentIndex;
			float segmentT = order.RouteSegmentT;
			RemapRouteSegmentBindingForRemove(ref segmentIndex, ref segmentT, _removedWaypointIndex);
			if (segmentIndex < 0)
			{
				_orders.RemoveAt(i);
				continue;
			}

			order.RouteSegmentIndex = segmentIndex;
			order.RouteSegmentT = segmentT;
			_orders[i] = order;
		}
	}

	private void ShiftOrderListSegmentsForRemove(List<MagazineRefillRouteOrder> _orders, int _removedWaypointIndex)
	{
		for (int i = _orders.Count - 1; i >= 0; i--)
		{
			MagazineRefillRouteOrder order = _orders[i];
			if (_removedWaypointIndex == 0)
			{
				int prevSeg = order.RouteSegmentIndex;
				order.RouteSegmentIndex--;
				if (order.RouteSegmentIndex < 0)
				{
					int salvageIndex = order.RouteSegmentIndex;
					if (TrySalvageOrderOntoNextLeg(order.WaypointPosition, ref salvageIndex))
					{
						order.RouteSegmentIndex = salvageIndex;
						_orders[i] = order;
						continue;
					}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
					LogRouteOrderEvent(
						$"ORDER_DROPPED refill reason=segmentAdvanceMissed prevSeg={prevSeg} " +
						$"anchor={FormatRoutePointSafe(order.WaypointPosition)}");
#endif
					_orders.RemoveAt(i);
					continue;
				}

				_orders[i] = order;
				continue;
			}

			int segmentIndex = order.RouteSegmentIndex;
			float segmentT = order.RouteSegmentT;
			RemapRouteSegmentBindingForRemove(ref segmentIndex, ref segmentT, _removedWaypointIndex);
			if (segmentIndex < 0)
			{
				_orders.RemoveAt(i);
				continue;
			}

			order.RouteSegmentIndex = segmentIndex;
			order.RouteSegmentT = segmentT;
			_orders[i] = order;
		}
	}

	private void ShiftOrderListSegmentsForRemove(List<RocketLauncherRouteOrder> _orders, int _removedWaypointIndex)
	{
		for (int i = _orders.Count - 1; i >= 0; i--)
		{
			RocketLauncherRouteOrder order = _orders[i];
			if (_removedWaypointIndex == 0)
			{
				int prevSeg = order.RouteSegmentIndex;
				order.RouteSegmentIndex--;
				if (order.RouteSegmentIndex < 0)
				{
					int salvageIndex = order.RouteSegmentIndex;
					if (TrySalvageOrderOntoNextLeg(order.WaypointPosition, ref salvageIndex))
					{
						order.RouteSegmentIndex = salvageIndex;
						_orders[i] = order;
						continue;
					}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
					LogRouteOrderEvent(
						$"ORDER_DROPPED rocket reason=segmentAdvanceMissed prevSeg={prevSeg} " +
						$"anchor={FormatRoutePointSafe(order.WaypointPosition)}");
#endif
					_orders.RemoveAt(i);
					continue;
				}

				_orders[i] = order;
				continue;
			}

			int segmentIndex = order.RouteSegmentIndex;
			float segmentT = order.RouteSegmentT;
			RemapRouteSegmentBindingForRemove(ref segmentIndex, ref segmentT, _removedWaypointIndex);
			if (segmentIndex < 0)
			{
				_orders.RemoveAt(i);
				continue;
			}

			order.RouteSegmentIndex = segmentIndex;
			order.RouteSegmentT = segmentT;
			_orders[i] = order;
		}
	}

	private void ShiftOrderListSegmentsForInsert(List<ReloadRouteOrder> _orders, int _insertSegmentIndex, float _insertSegmentT)
	{
		for (int i = 0; i < _orders.Count; i++)
		{
			ReloadRouteOrder order = _orders[i];
			int segmentIndex = order.RouteSegmentIndex;
			float segmentT = order.RouteSegmentT;
			RemapRouteSegmentBindingForInsert(ref segmentIndex, ref segmentT, _insertSegmentIndex, _insertSegmentT);
			order.RouteSegmentIndex = segmentIndex;
			order.RouteSegmentT = segmentT;
			_orders[i] = order;
		}
	}

	private void ShiftOrderListSegmentsForInsert(List<LocomotionRouteOrder> _orders, int _insertSegmentIndex, float _insertSegmentT)
	{
		for (int i = 0; i < _orders.Count; i++)
		{
			LocomotionRouteOrder order = _orders[i];
			int segmentIndex = order.RouteSegmentIndex;
			float segmentT = order.RouteSegmentT;
			RemapRouteSegmentBindingForInsert(ref segmentIndex, ref segmentT, _insertSegmentIndex, _insertSegmentT);
			order.RouteSegmentIndex = segmentIndex;
			order.RouteSegmentT = segmentT;
			_orders[i] = order;
		}
	}

	private void ShiftOrderListSegmentsForInsert(List<MagazineRefillRouteOrder> _orders, int _insertSegmentIndex, float _insertSegmentT)
	{
		for (int i = 0; i < _orders.Count; i++)
		{
			MagazineRefillRouteOrder order = _orders[i];
			int segmentIndex = order.RouteSegmentIndex;
			float segmentT = order.RouteSegmentT;
			RemapRouteSegmentBindingForInsert(ref segmentIndex, ref segmentT, _insertSegmentIndex, _insertSegmentT);
			order.RouteSegmentIndex = segmentIndex;
			order.RouteSegmentT = segmentT;
			_orders[i] = order;
		}
	}

	private void ShiftOrderListSegmentsForInsert(List<RocketLauncherRouteOrder> _orders, int _insertSegmentIndex, float _insertSegmentT)
	{
		for (int i = 0; i < _orders.Count; i++)
		{
			RocketLauncherRouteOrder order = _orders[i];
			int segmentIndex = order.RouteSegmentIndex;
			float segmentT = order.RouteSegmentT;
			RemapRouteSegmentBindingForInsert(ref segmentIndex, ref segmentT, _insertSegmentIndex, _insertSegmentT);
			order.RouteSegmentIndex = segmentIndex;
			order.RouteSegmentT = segmentT;
			_orders[i] = order;
		}
	}
	#endregion

	public bool TryContinueRouteWaitGroup(int _waitGroup)
	{
		int normalizedGroup = NormalizeWaitGroup(_waitGroup);
		if (normalizedGroup < 1)
			return false;

		bool changed = false;

		if (m_IsWaitingAtRouteGate && m_ActiveWaitGroup == normalizedGroup)
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteWaitEvent($"WAIT_CONTINUE group={normalizedGroup} reason=TryContinueRouteWaitGroup");
#endif
			m_IsWaitingAtRouteGate = false;
			m_ActiveWaitGroup = 0;
			ResumeAgentAfterRouteGate("waitContinue:" + normalizedGroup);
			if (m_HasActiveDestination && m_Waypoints.Count > 0)
			{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
				LogRouteMoveEvent($"MOVE_START reason=waitContinue group={normalizedGroup}");
#endif
				IssueMoveOrderForCurrentWaypoint(m_Waypoints[0], m_ActiveMoveTier);
			}
			else
			{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
				LogRouteMoveEvent($"MOVE_START reason=waitContinueDequeue group={normalizedGroup}");
#endif
				TryStartNextQueuedCommand();
			}
			changed = true;
		}

		if (m_ActiveDestinationWaitGroup == normalizedGroup)
		{
			m_ActiveDestinationWaitGroup = 0;
			changed = true;
		}

		for (int i = 0; i < m_CommandQueue.Count; i++)
		{
			QueuedCommand cmd = m_CommandQueue[i];
			if (cmd.WaitGroup != normalizedGroup)
				continue;

			cmd.WaitGroup = 0;
			cmd.WaitIconAtWaypoint = false;
			cmd.HasWaitRouteBinding = false;
			m_CommandQueue[i] = cmd;
			changed = true;
		}

		if (changed)
			MarkFacingArrowsDirty();

		return changed;
	}

	/// <summary>
	/// Places a wait marker on a route segment by logical index (0 = first leg) and param t (0 = start, 1 = end).
	/// </summary>
	public bool TrySetWaitAtRouteSegment(int _segmentIndex, float _segmentT, int _waitGroup)
	{
		if (m_Waypoints.Count == 0)
			return false;

		int normalizedWait = NormalizeWaitGroup(_waitGroup);
		if (normalizedWait < 1)
			return false;

		_segmentIndex = Mathf.Clamp(_segmentIndex, 0, m_Waypoints.Count - 1);
		_segmentT = Mathf.Clamp01(_segmentT);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteWaitEvent(
			$"WAIT_PLACE seg={_segmentIndex} t={_segmentT:F3} group={normalizedWait}");
#endif

		if (_segmentIndex == 0 && _segmentT <= 0.001f)
			return InsertWaitHoldAtRouteStart(normalizedWait);

		int endWaypointIndex = _segmentIndex;

		if (m_HasActiveDestination && endWaypointIndex == 0)
		{
			m_ActiveDestinationWaitGroup = normalizedWait;
			m_ActiveDestinationWaitHasRouteBinding = true;
			m_ActiveDestinationWaitSegmentIndex = 0;
			m_ActiveDestinationWaitSegmentT = _segmentT;
			MarkFacingArrowsDirty();
			return true;
		}

		int commandIndex = m_HasActiveDestination ? endWaypointIndex - 1 : endWaypointIndex;
		if (commandIndex < 0 || commandIndex >= m_CommandQueue.Count)
			return false;

		QueuedCommand cmd = m_CommandQueue[commandIndex];
		AssignWaitMetadata(ref cmd, normalizedWait, _iconAtWaypoint: false);
		cmd.HasWaitRouteBinding = true;
		cmd.WaitRouteSegmentIndex = endWaypointIndex;
		cmd.WaitRouteSegmentT = _segmentT;
		m_CommandQueue[commandIndex] = cmd;
		MarkFacingArrowsDirty();
		return true;
	}

	private bool InsertWaitHoldAtRouteStart(int _waitGroup)
	{
		if (m_Waypoints.Count == 0)
			return false;

		Vector3 routeStart = ResolveRouteSegmentPoint(0, 0f);
		TrySampleNavMeshPoint(routeStart, out routeStart);

		if (m_HasActiveDestination)
		{
			float distToStartSqr = (FlattenToGround(transform.position) - FlattenToGround(routeStart)).sqrMagnitude;
			if (distToStartSqr <= 0.35f * 0.35f)
			{
				EnterWaitAfterArrival(_waitGroup, routeStart);
				return true;
			}

			return TryInsertRouteWaypointAtSegment(0, routeStart, _waitGroup, 0f);
		}

		if (m_CommandQueue.Count > 0 &&
		    m_CommandQueue[0].WaitGroup >= 1 &&
		    m_CommandQueue[0].HasWaitRouteBinding &&
		    m_CommandQueue[0].WaitRouteSegmentIndex == 0 &&
		    m_CommandQueue[0].WaitRouteSegmentT <= 0.001f &&
		    (FlattenToGround(m_CommandQueue[0].Destination) - FlattenToGround(routeStart)).sqrMagnitude <= 0.15f * 0.15f)
			return true;

		UnitClickToMove.MoveTier tier = m_CommandQueue.Count > 0
			? m_CommandQueue[0].MoveTier
			: UnitClickToMove.MoveTier.Walk;

		m_Waypoints.Insert(0, routeStart);

		var holdCommand = new QueuedCommand
		{
			CommandId = AllocateCommandId(),
			Destination = routeStart,
			MoveTier = tier,
			RouteStance = m_CommandQueue.Count > 0 ? m_CommandQueue[0].RouteStance : ResolveDefaultRouteStance(tier),
			FacingArrows = new List<FacingArrow>(),
		};
		AssignWaitMetadata(ref holdCommand, _waitGroup, _iconAtWaypoint: false);
		holdCommand.HasWaitRouteBinding = true;
		holdCommand.WaitRouteSegmentIndex = 0;
		holdCommand.WaitRouteSegmentT = 0f;

		ShiftFacingArrowSegmentsForWaypointInsert(0, 0f);
		ShiftWaitHoldSegmentsForWaypointInsert(0, 0f);
		ShiftRouteOrdersForWaypointInsert(0, 0f);
		m_CommandQueue.Insert(0, holdCommand);
		RebuildPathLine();
		MarkFacingArrowsDirty();
		return true;
	}

	public bool TryInsertRouteWaypointAtSegment(int _segmentIndex, Vector3 _worldPoint, int _waitGroup = 0)
	{
		return TryInsertRouteWaypointAtSegment(_segmentIndex, _worldPoint, _waitGroup, null);
	}

	public bool TryInsertRouteWaypointAtSegment(
		int _segmentIndex,
		Vector3 _worldPoint,
		int _waitGroup,
		float? _forcedInsertSegmentT)
	{
		if (_segmentIndex < 0 || _segmentIndex > m_Waypoints.Count || m_Waypoints.Count == 0)
			return false;

		Vector3 sampledPoint = _worldPoint;
		TrySampleNavMeshPoint(_worldPoint, out sampledPoint);

		UnitClickToMove.MoveTier tier = ResolveMoveTierForWaypointInsert(_segmentIndex);
		float insertSegmentT = _forcedInsertSegmentT ?? 1f;
		if (!_forcedInsertSegmentT.HasValue)
		{
			bool useLiveAgent = m_HasActiveDestination && _segmentIndex == 0;
			if (CollectRouteSegmentPolyline(_segmentIndex, m_RouteSegmentPolylineBuffer, useLiveAgent))
				insertSegmentT = ComputeRouteSegmentTAlongPolyline(m_RouteSegmentPolylineBuffer, _worldPoint);
			else if (TryGetRouteSegmentEndpoints(_segmentIndex, out Vector3 insertSegmentStart, out Vector3 insertSegmentEnd))
				insertSegmentT = ComputeRouteSegmentT(_worldPoint, insertSegmentStart, insertSegmentEnd);
		}
		else if (TryGetRouteSegmentEndpoints(
			         _segmentIndex,
			         _useActiveSegmentStart: m_HasActiveDestination && _segmentIndex == 0,
			         out Vector3 forcedStart,
			         out Vector3 forcedEnd))
		{
			sampledPoint = Vector3.Lerp(forcedStart, forcedEnd, Mathf.Clamp01(insertSegmentT));
			TrySampleNavMeshPoint(sampledPoint, out sampledPoint);
		}

		ShiftFacingArrowSegmentsForWaypointInsert(_segmentIndex, insertSegmentT);
		ShiftWaitHoldSegmentsForWaypointInsert(_segmentIndex, insertSegmentT);
		ShiftRouteOrdersForWaypointInsert(_segmentIndex, insertSegmentT);

		int normalizedWait = NormalizeWaitGroup(_waitGroup);

		if (m_HasActiveDestination && _segmentIndex == 0)
		{
			Vector3 previousActiveDestination = m_Waypoints[0];
			int preservedArrivalWait = m_ActiveDestinationWaitGroup;
			bool preservedBinding = m_ActiveDestinationWaitHasRouteBinding;
			int preservedSegmentIndex = m_ActiveDestinationWaitSegmentIndex;
			float preservedSegmentT = m_ActiveDestinationWaitSegmentT;
			m_Waypoints.Insert(0, sampledPoint);

			var promoteCommand = new QueuedCommand
			{
				CommandId = AllocateCommandId(),
				Destination = previousActiveDestination,
				MoveTier = m_ActiveMoveTier,
				RouteStance = m_ActiveRouteStance,
				FacingArrows = m_ActiveFacingArrows != null
					? new List<FacingArrow>(m_ActiveFacingArrows)
					: new List<FacingArrow>(),
			};
			AssignWaitMetadata(ref promoteCommand, preservedArrivalWait, _iconAtWaypoint: true);
			if (preservedArrivalWait >= 1)
			{
				if (preservedBinding)
				{
					promoteCommand.HasWaitRouteBinding = true;
					promoteCommand.WaitRouteSegmentIndex = preservedSegmentIndex;
					promoteCommand.WaitRouteSegmentT = preservedSegmentT;
				}
				else
				{
					BindWaitHoldToRoute(ref promoteCommand, 0);
				}
			}

			m_CommandQueue.Insert(0, promoteCommand);
			m_ActiveFacingArrows = null;
			ClearSmoothingArcState();
			m_ActiveDestinationWaitGroup = normalizedWait;
			m_ActiveDestinationWaitHasRouteBinding = normalizedWait >= 1;
			m_ActiveDestinationWaitSegmentIndex = _segmentIndex;
			m_ActiveDestinationWaitSegmentT = insertSegmentT;
			m_ActiveRouteSegmentStart = transform.position;
			m_HasActiveDestination = true;
			IssueMoveOrderForCurrentWaypoint(sampledPoint, m_ActiveMoveTier);
			RebindFacingArrowsAfterRouteTopologyChange();
			RebuildPathLine();
			MarkFacingArrowsDirty();
			return true;
		}

		m_Waypoints.Insert(_segmentIndex, sampledPoint);

		var insertCommand = new QueuedCommand
		{
			CommandId = AllocateCommandId(),
			Destination = sampledPoint,
			MoveTier = tier,
			RouteStance = ResolveRouteStanceForWaypointInsert(_segmentIndex),
			FacingArrows = new List<FacingArrow>(),
		};
		AssignWaitMetadata(ref insertCommand, normalizedWait, _iconAtWaypoint: true);

		if (m_HasActiveDestination)
		{
			int insertCommandIndex = _segmentIndex - 1;
			if (normalizedWait >= 1)
				BindWaitHoldToRoute(ref insertCommand, insertCommandIndex);
			m_CommandQueue.Insert(insertCommandIndex, insertCommand);
		}
		else
		{
			if (normalizedWait >= 1)
				BindWaitHoldToRoute(ref insertCommand, _segmentIndex);
			m_CommandQueue.Insert(_segmentIndex, insertCommand);
		}

		RebindFacingArrowsAfterRouteTopologyChange();
		RebuildPathLine();
		MarkFacingArrowsDirty();
		return true;
	}

	public void UpdateRouteEditWaypoint(int _waypointIndex, Vector3 _worldPoint)
	{
		if (_waypointIndex < 0 || _waypointIndex >= m_Waypoints.Count)
			return;

		Vector3 sampledPoint = _worldPoint;
		TrySampleNavMeshPoint(_worldPoint, out sampledPoint);
		m_Waypoints[_waypointIndex] = sampledPoint;
		SyncCommandDestinationForWaypointIndex(_waypointIndex, sampledPoint);
		RefreshFacingArrowBindingsAfterWaypointEdit(_waypointIndex);
		RebuildPathLine();
		MarkFacingArrowsDirty();

		if (m_HasActiveDestination &&
		    _waypointIndex == 0 &&
		    !m_SuppressLiveAgentRoutePathVisual &&
		    !m_IsWaitingAtRouteGate)
		{
			ClearSmoothingArcState();
			IssueMoveOrderForCurrentWaypoint(sampledPoint, m_ActiveMoveTier);
		}
	}

	private void RefreshFacingArrowBindingsAfterWaypointEdit(int _waypointIndex)
	{
		if (m_HasActiveDestination && _waypointIndex == 0 && m_ActiveFacingArrows != null)
		{
			for (int i = 0; i < m_ActiveFacingArrows.Count; i++)
			{
				FacingArrow arrow = m_ActiveFacingArrows[i];
				if (arrow.RouteSegmentIndex != _waypointIndex)
					continue;

				arrow.AnchorWorld = Vector3.zero;
				Vector3 reboundAnchor = ResolveFacingArrowAnchor(arrow, _isActiveSegment: true);
				Vector3? lookPoint = arrow.HasLookPoint ? ResolveFacingArrowLookPoint(arrow, _isActiveSegment: true) : null;
				m_ActiveFacingArrows[i] = BindFacingArrowToRouteSegment(
					arrow,
					_waypointIndex,
					reboundAnchor,
					lookPoint,
					_useActiveSegmentStart: true);
			}
		}

		int commandIndex = m_HasActiveDestination ? _waypointIndex - 1 : _waypointIndex;
		if (commandIndex < 0 || commandIndex >= m_CommandQueue.Count)
			return;

		QueuedCommand cmd = m_CommandQueue[commandIndex];
		if (cmd.FacingArrows == null || cmd.FacingArrows.Count == 0)
			return;

		for (int i = 0; i < cmd.FacingArrows.Count; i++)
		{
			FacingArrow arrow = cmd.FacingArrows[i];
			if (arrow.RouteSegmentIndex != _waypointIndex)
				continue;

			Vector3 reboundAnchor = ResolveFacingArrowAnchor(arrow, _isActiveSegment: false);
			Vector3? lookPoint = arrow.HasLookPoint ? ResolveFacingArrowLookPoint(arrow, _isActiveSegment: false) : null;
			cmd.FacingArrows[i] = BindFacingArrowToRouteSegment(
				arrow,
				_waypointIndex,
				reboundAnchor,
				lookPoint,
				_useActiveSegmentStart: false);
		}

		m_CommandQueue[commandIndex] = cmd;
	}

	private static bool ResolveForceReadyOnFacingActivation(
		FacingArrowMode _mode,
		bool _activateAtSegmentStart,
		bool _explicitForceReady)
	{
		if (_mode == FacingArrowMode.TurnOnArrival)
			return _explicitForceReady;

		// Жёлтая / синяя / зелёная стрелки всегда требуют high ready при активации.
		return true;
	}

	public void SetWaypointFacing(
		int _index,
		float _angle,
		Vector3 _anchor,
		FacingArrowMode _mode = FacingArrowMode.TurnOverDistance,
		Vector3? _lookPoint = null,
		bool _forceReadyOnActivation = true,
		bool _activateAtSegmentStart = false)
	{
		ResetArrowHoldForNewRouteArrow("SetWaypointFacing");

		bool hasLookPoint = _mode == FacingArrowMode.LookAtPoint && _lookPoint.HasValue;
		bool bindToActiveSegment = m_HasActiveDestination && _index == 0;
		Vector3 bindAnchor = _activateAtSegmentStart && bindToActiveSegment
			? transform.position
			: _anchor;
		var facingArrow = BindFacingArrowToRouteSegment(new FacingArrow
		{
			Angle = _angle,
			Mode = _mode,
			ForceReadyOnActivation = ResolveForceReadyOnFacingActivation(_mode, _activateAtSegmentStart, _forceReadyOnActivation),
			ActivateAtSegmentStart = _activateAtSegmentStart,
			HasLookPoint = hasLookPoint,
		}, _index, bindAnchor, hasLookPoint ? _lookPoint : null, bindToActiveSegment || _activateAtSegmentStart);

		int cmdIndex = _index;
		if (m_HasActiveDestination)
		{
			if (cmdIndex == 0)
			{
				AddFacingArrowToActiveSegment(facingArrow);
				return;
			}
			cmdIndex--;
		}
		if (cmdIndex < 0 || cmdIndex >= m_CommandQueue.Count)
			return;
		
		var cmd = m_CommandQueue[cmdIndex];
		if (cmd.FacingArrows == null)
			cmd.FacingArrows = new List<FacingArrow>();
		
		cmd.FacingArrows.Add(facingArrow);
		m_CommandQueue[cmdIndex] = cmd;
		MarkFacingArrowsDirty();
	}
	
	private void AddFacingArrowToActiveSegment(FacingArrow _arrow)
	{
		ResetArrowHoldForNewRouteArrow("AddFacingArrow.activeSegment");

		if (m_ActiveFacingArrows == null)
			m_ActiveFacingArrows = new List<FacingArrow>();
		
		m_ActiveFacingArrows.Add(_arrow);

		MarkFacingArrowsDirty();

		if (_arrow.ActivateAtSegmentStart && m_HasActiveDestination)
			TryActivateSegmentStartFacingArrows();
		else
			TryActivateClosestFacingArrowInRange();

		MarkFacingArrowsDirty();
	}

	public LineRenderer PathLine => m_PathSegmentLines.Count > 0 ? m_PathSegmentLines[0] : null;

	public void ClearWaypoints()
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		if (m_Waypoints.Count > 0 || m_CommandQueue.Count > 0 || m_IsWaitingAtRouteGate ||
		    m_GrenadeOrders.Count > 0 || m_ReloadOrders.Count > 0 || m_LocomotionOrders.Count > 0 ||
		    m_RefillOrders.Count > 0 || m_RocketLauncherOrders.Count > 0)
		{
			LogRouteMoveEvent(
				$"ROUTE_CLEAR reason=ClearWaypoints gate={m_IsWaitingAtRouteGate} " +
				$"wp={m_Waypoints.Count} q={m_CommandQueue.Count} {BuildRouteOrderQueueSnapshot()}");
		}
#endif
		CancelPendingCommand();
		ResetActiveArrowFacingHold();
		ClearSmoothingArcState();
		ClearRouteWaitState("ClearWaypoints");

		ResetContinuousRouteLocomotionFlags();
		m_CommandQueue.Clear();
		m_Waypoints.Clear();
		ClearFacingArrows();
		m_ActiveFacingArrows = null;
		ClearPathSegmentLineGeometry();
		m_HasActiveDestination = false;
		m_SuppressLiveAgentRoutePathVisual = false;
		m_RouteEditDragWaypointIndex = -1;
		ClearGroupMoveSession();
		ClearPendingFormationSlotArrivalYaw();
		m_RouteMarchEngaged = false;
		ClearAllRouteOrders();
		NotifyRouteLifecycleChanged();
	}

	/// <summary>Заглушка для совместимости с менеджером выделения.</summary>
	public void ClearFormationFacing()
	{
	}

	/// <summary>
	/// Завершает «застрявший» приказ у точки назначения (после формации и т.п.):
	/// активирует TurnOnArrival или снимает destination/стрелки, если юнит уже стоит на месте.
	/// </summary>
	public void TryFinalizeIdleNearDestination()
	{
		if (m_IsWaitingAtRouteGate || m_IsExecutingSmoothingArc)
			return;
		if (!m_HasActiveDestination || m_Waypoints.Count == 0)
			return;

		NavMeshAgent agent = GetComponent<NavMeshAgent>();
		if (agent == null || !agent.isOnNavMesh || agent.pathPending)
			return;

		Vector3 velocity = agent.velocity;
		velocity.y = 0f;
		if (velocity.sqrMagnitude > 0.01f)
			return;
		if (!IsNearDestination(transform.position, m_Waypoints[0], 0.75f))
			return;

		if (m_Waypoints.Count <= 1 && m_CommandQueue.Count == 0)
			TryFinalizeCoverArrival();

		TryActivateClosestFacingArrowInRange(_force: true);
		if (m_ArrowPriorityPhase == ArrowPriorityPhase.Turning &&
		    (m_ActiveArrowPriorityMode == FacingArrowMode.HoldToEnd ||
		     m_ActiveArrowPriorityMode == FacingArrowMode.LookAtPoint))
		{
			m_DeferredAdvanceAfterArrowTurn = true;
			m_DeferredAdvanceStartTime = Time.time;
			return;
		}

		if (TryActivateFormationSlotArrivalFacing())
			return;

		if (TryActivateTurnOnArrivalFacing())
			return;

		if (ShouldClearFacingOnLegArrival())
		{
			if (m_HasWantedFacing)
			{
				if (!m_IsRotatingToFacing)
					ClearFacingOverride();
				m_HasWantedFacing = false;
				m_ActiveFacingArrows = null;
				MarkFacingArrowsDirty();
			}
		}

		if (!m_IsRotatingToFacing)
			TryAdvanceRouteQueue("finalizeIdle");

		if (!m_HasActiveDestination && m_Waypoints.Count == 0 && m_CommandQueue.Count == 0)
			TryFinalizeCoverArrival();

		if (!m_HasActiveDestination && m_Waypoints.Count == 0 && m_CommandQueue.Count == 0)
		{
			bool facingTurnActive =
				m_ArrowPriorityPhase == ArrowPriorityPhase.Turning ||
				m_YellowDeferredActive ||
				IsBodyFacingArrowTurn;
			if (!facingTurnActive)
				ResetActiveArrowFacingHold();
			ResetActiveMoveTierWhenIdle();
			ClearPathSegmentLineGeometry();
		}
	}

	public void SetWantedFacingAngle(float _angle)
	{
		m_HasWantedFacing = true;
		m_WantedFacingAngle = _angle;
		// Как TurnOnArrival / formation slot: крутим на месте через UpdateFacingRotation,
		// а не только OverrideFacingAngle (его глушит engage / idle-ветка locomotion).
		m_IsRotatingToFacing = true;
		m_FacingRotateVelocity = 0f;
		RefreshRouteMaintenanceRegistration();

		if (ShouldDeferRouteFacingOverride())
		{
			ClearFacingOverride();
			return;
		}

		ApplyLocomotionFacingOverride(_angle, "IssueInPlaceFacingOrder");
	}


	public void IssueInPlaceFacingOrder(
		float _angle,
		FacingArrowMode _mode = FacingArrowMode.TurnOverDistance,
		float _groupStaggerDelaySeconds = 0f,
		bool _showFacingIndicator = false,
		Vector3? _lookPoint = null)
	{
		// Латчим intent сразу: иначе ClearPreviewMarkers → ClearWaypoints → CancelPendingCommand
		// успевает отменить отложенную команду до reaction delay.
		m_HasWantedFacing = true;
		m_WantedFacingAngle = _angle;

		ScheduleRtsCommand(() =>
		{
			ResetActiveArrowFacingHold();
			ClearSmoothingArcState();
			ClearRouteWaitState("IssueInPlaceFacingOrder");
			ResetContinuousRouteLocomotionFlags();
			m_CommandQueue.Clear();
			m_Waypoints.Clear();
			m_ActiveFacingArrows = null;
			m_HasActiveDestination = false;
			ClearPathSegmentLineGeometry();

			if (m_ClickToMove != null)
				m_ClickToMove.HardStop();
			else if (m_LocomotionDriver != null)
				m_LocomotionDriver.HardStop();

			if (_mode == FacingArrowMode.TurnOnArrival)
			{
				SetWantedFacingAngle(_angle);
				if (_showFacingIndicator)
					SetFacingIndicator(_angle, s_FacingArrowColor);
				return;
			}

			m_HasWantedFacing = false;
			bool hasLookPoint = _mode == FacingArrowMode.LookAtPoint && _lookPoint.HasValue;
			var arrow = new FacingArrow
			{
				Angle = _angle,
				Mode = _mode,
				HasLookPoint = hasLookPoint,
				LookPointWorld = hasLookPoint ? _lookPoint.Value : Vector3.zero,
			};

			StartFacingTurn(arrow, transform.position, _isActiveSegment: false);
			m_ArrowHoldBoundToRoute = false;

			if (_showFacingIndicator && _mode == FacingArrowMode.TurnOverDistance)
				SetFacingIndicatorDuringTurn(_angle, GetFacingArrowColor(_mode));
		}, _groupStaggerDelaySeconds);
	}

	/// <summary>
	/// Q / rotate-to-point: тот же сценарий, что у жёлтой стрелки на маршруте
	/// (доворот → скан → sector/return/hold). Маршрут и движение не сбрасываются.
	/// Индикатор-стрелка видна с начала доворота; callback — после фактического доворота.
	/// </summary>
	public void IssueYellowFacingCheckOrder(
		float _angle,
		float _groupStaggerDelaySeconds = 0f,
		bool _showFacingIndicator = false,
		System.Action _onFacingTurnReached = null)
	{
		ScheduleRtsCommand(() =>
		{
			var arrow = new FacingArrow
			{
				Angle = _angle,
				Mode = FacingArrowMode.TurnOverDistance,
			};
			StartFacingTurn(arrow, transform.position, _isActiveSegment: true);

			if (_showFacingIndicator)
				SetFacingIndicatorDuringTurn(_angle, s_FacingArrowColor);

			m_PendingShowFacingIndicatorAfterTurn = _showFacingIndicator;
			m_PendingFacingIndicatorAngle = _angle;
			m_OnFacingTurnReached = _onFacingTurnReached;
		}, _groupStaggerDelaySeconds);
	}

	public bool HasActiveMovementIntent => HasActiveLocomotionMovement();

	public bool AllowsInMovementManualFacingOverride =>
		m_ArrowPriorityPhase == ArrowPriorityPhase.Turning ||
		m_ArrowPriorityPhase == ArrowPriorityPhase.YellowReturning ||
		m_ArrowPriorityPhase == ArrowPriorityPhase.BlueHold ||
			m_ArrowPriorityPhase == ArrowPriorityPhase.GreenHold;

	[System.Obsolete("Use CurrentArrowPriorityPhase instead.")]
	public bool IsBlueGreenHolding =>
		m_ArrowPriorityPhase == ArrowPriorityPhase.BlueHold ||
		m_ArrowPriorityPhase == ArrowPriorityPhase.GreenHold;

	public ArrowPriorityPhase CurrentArrowPriorityPhase => m_ArrowPriorityPhase;

	/// <summary>
	/// A yellow TurnOverDistance route arrow is an explicit body-facing order. During its
	/// turn and while its final heading is held, the arrow angle is the root/body yaw,
	/// not the compensated barrel yaw.
	/// </summary>
	public bool IsBodyFacingArrowTurn => m_YellowBodyFacingHold;

	public bool IsReturningToSavedTarget => m_ArrowPriorityPhase == ArrowPriorityPhase.YellowReturning;

	/// <summary>Ручной facing (стрелки, override, wanted facing) — ствол должен совпадать с заданным yaw.</summary>
	public bool IsManualBarrelFacingActive
	{
		get
		{
			if (ShouldYieldRouteFacingToCombatTarget)
				return false;

			if (m_ArrowPriorityPhase == ArrowPriorityPhase.Turning ||
			    m_ArrowPriorityPhase == ArrowPriorityPhase.BlueHold ||
			    m_ArrowPriorityPhase == ArrowPriorityPhase.GreenHold ||
			    m_ArrowPriorityPhase == ArrowPriorityPhase.YellowReturning)
				return true;

			if (m_ClickToMove != null && m_ClickToMove.OverrideFacingAngle.HasValue)
				return true;
			if (m_LocomotionDriver != null && m_LocomotionDriver.OverrideFacingAngle.HasValue)
				return true;
			if (m_IsRotatingToFacing || m_HasWantedFacing)
				return true;

			return false;
		}
	}

	public void SetFacingIndicator(float _angle, Color _color)
	{
		if (m_FacingIndicatorClearCoroutine != null)
			StopCoroutine(m_FacingIndicatorClearCoroutine);

		m_PersistentFacingIndicator = new FacingArrow
		{
			Angle = _angle,
			Mode = FacingArrowMode.TurnOverDistance,
		};
		m_PersistentFacingIndicatorColor = _color;
		MarkFacingArrowsDirty();
		RefreshRouteMaintenanceRegistration();
		m_FacingIndicatorClearCoroutine = StartCoroutine(ClearFacingIndicatorAfter(FacingIndicatorDurationSeconds));
	}

	private void SetFacingIndicatorDuringTurn(float _angle, Color _color)
	{
		if (m_FacingIndicatorClearCoroutine != null)
		{
			StopCoroutine(m_FacingIndicatorClearCoroutine);
			m_FacingIndicatorClearCoroutine = null;
		}

		m_PersistentFacingIndicator = new FacingArrow
		{
			Angle = _angle,
			Mode = FacingArrowMode.TurnOverDistance,
		};
		m_PersistentFacingIndicatorColor = _color;
		MarkFacingArrowsDirty();
		RefreshRouteMaintenanceRegistration();
	}

	public void ClearFacingIndicator()
	{
		if (m_FacingIndicatorClearCoroutine != null)
		{
			StopCoroutine(m_FacingIndicatorClearCoroutine);
			m_FacingIndicatorClearCoroutine = null;
		}
		m_PersistentFacingIndicator = null;
		MarkFacingArrowsDirty();
		RefreshRouteMaintenanceRegistration();
	}

	private System.Collections.IEnumerator ClearFacingIndicatorAfter(float _seconds)
	{
		yield return new WaitForSeconds(_seconds);
		m_PersistentFacingIndicator = null;
		m_FacingIndicatorClearCoroutine = null;
		MarkFacingArrowsDirty();
		RefreshRouteMaintenanceRegistration();
	}

	public float? YellowRememberedAngle =>
		m_YellowDeferredActive ? m_YellowArrowAngle : (float?)null;

	public Vector3 YellowArrowWorldPos => m_YellowArrowWorldPos;

	public bool IsActiveRunOrSprintMovement
	{
		get
		{
			UnitClickToMove.MoveTier activeTier = m_IsExecutingSmoothingArc
				? m_SmoothingMoveTier
				: m_ActiveMoveTier;
			return IsRunOrSprintMoveTier(activeTier);
		}
	}

	public UnitClickToMove.MoveTier ActiveMoveTierForDiagnostics => m_ActiveMoveTier;
	public UnitClickToMove.MoveTier SmoothingMoveTierForDiagnostics => m_SmoothingMoveTier;
	public int QueuedCommandCountForDiagnostics => m_CommandQueue.Count;

	public UnitClickToMove.MoveTier GetQueuedCommandTierForDiagnostics(int _index)
	{
		return _index >= 0 && _index < m_CommandQueue.Count
			? m_CommandQueue[_index].MoveTier
			: UnitClickToMove.MoveTier.Walk;
	}

	private void ClearFacingOverride(string _reason = "unspecified")
	{
		m_YellowBodyFacingHold = false;
		if (m_ClickToMove != null)
			m_ClickToMove.OverrideFacingAngle = null;
		if (m_LocomotionDriver != null)
			m_LocomotionDriver.OverrideFacingAngle = null;
	}

	public void SetReadyWanted(bool _ready, float _groupStaggerDelaySeconds = 0f)
	{
		ScheduleRtsCommand(() =>
		{
			UnitFiremanCarryController firemanCarry = ResolveFiremanCarryController();
			if (_ready && firemanCarry != null && firemanCarry.IsCarryingFallen)
				return;

			if (TryGetComponent(out UnitVehicleMountState mount) && mount.IsMounted)
			{
				VehiclePassengerState passengerState = VehiclePassengerState.GetOrAdd(gameObject);
				if (passengerState.IsFireCapable)
					passengerState.SetWantsReady(_ready);
				return;
			}

			if (m_ReadyHands != null)
				m_ReadyHands.SetReadyWanted(_ready);

			if (_ready)
				DowngradeActiveMovementTierForReady();
		}, _groupStaggerDelaySeconds);
	}

	public void TogglePeacefulNotReady(float _groupStaggerDelaySeconds = 0f)
	{
		ScheduleRtsCommand(() => m_ReadyHands?.TogglePeacefulNotReady(), _groupStaggerDelaySeconds);
	}

	public void SetPeacefulCarryPose(WeaponPoseState _pose, float _groupStaggerDelaySeconds = 0f)
	{
		ScheduleRtsCommand(() => m_ReadyHands?.SetPeacefulCarryPose(_pose), _groupStaggerDelaySeconds);
	}

	public void CycleCombatPose(float _groupStaggerDelaySeconds = 0f)
	{
		ScheduleRtsCommand(() =>
		{
			UnitFiremanCarryController firemanCarry = ResolveFiremanCarryController();
			if (firemanCarry != null && firemanCarry.IsCarryingFallen)
				return;

			if (m_ReadyHands == null)
				return;
			m_ReadyHands.CycleCombatPose();
			if (m_ReadyHands.WantedMode.IsManualCombatMode() &&
			    m_ReadyHands.WantedMode != WeaponPoseMode.LowReady)
				DowngradeActiveMovementTierForReady();
		}, _groupStaggerDelaySeconds);
	}

	public void SetWeaponPoseModeWanted(WeaponPoseMode _mode, float _groupStaggerDelaySeconds = 0f)
	{
		ScheduleRtsCommand(() =>
		{
			if (m_ReadyHands == null)
				return;
			m_ReadyHands.SetPoseModeWanted(_mode, true);
			if (_mode != WeaponPoseMode.LowReady && _mode != WeaponPoseMode.Auto)
				DowngradeActiveMovementTierForReady();
		}, _groupStaggerDelaySeconds);
	}

	private void DowngradeActiveMovementTierForReady()
	{
		if (!IsRunOrSprintMoveTier(m_ActiveMoveTier))
			return;

		m_ActiveMoveTier = UnitClickToMove.MoveTier.Walk;
		if (m_IsExecutingSmoothingArc)
			m_SmoothingMoveTier = UnitClickToMove.MoveTier.Walk;

		if (m_ClickToMove != null)
			m_ClickToMove.ForceWalkMoveMode();
		else if (m_LocomotionDriver != null)
			m_LocomotionDriver.ForceWalkMoveMode();
	}

	/// <summary>
	/// Explicit RTS player ready/fire command. Clears the fast-lock snapshot, converts the
	/// whole remaining route and group session to Walk, then lets the Aim Chain own the pose
	/// starting from HipFire. Automatic systems must never call this.
	/// </summary>
	public bool RequestPlayerCombatInterrupt(FastMoveExitReason _reason)
	{
		if (m_ReadyHands == null || !m_ReadyHands.IsWeaponEquipped())
			return false;
		if (UnitFallenStateUtility.IsFallenOrDead(this))
			return false;
		if (UnitVehicleMountState.IsUnitMounted(this))
			return false;
		if (IsHardBusyForCombatInterrupt())
			return false;
		if (!m_ReadyHands.IsFastMoveReadyLocked)
			return false;

		m_ReadyHands.PlayerInterruptFastMove(_reason);

		m_ActiveMoveTier = UnitClickToMove.MoveTier.Walk;
		if (m_IsExecutingSmoothingArc)
			m_SmoothingMoveTier = UnitClickToMove.MoveTier.Walk;
		m_ActiveRouteStance = LocomotionStance.Standing;
		PropagateLocomotionToRemainingRoute(UnitClickToMove.MoveTier.Walk, LocomotionStance.Standing);

		if (m_GroupMoveSession != null)
		{
			var members = m_GroupMoveSession.Members;
			for (int i = 0; i < members.Count; i++)
			{
				RtsUnitMember member = members[i];
				if (member != null && !ReferenceEquals(member, this))
					member.ConvertRouteToWalkForGroupFastInterrupt(_reason);
			}
		}

		m_GroupMoveSession?.SetMoveTier(UnitClickToMove.MoveTier.Walk);

		if (m_LocomotionDriver != null)
			m_LocomotionDriver.ForceWalkMoveMode(_reason);
		else if (m_ClickToMove != null)
			m_ClickToMove.ForceWalkMoveMode(_reason);

		m_FireController?.StopFiring();
		m_ReadyHands.SetPoseModeWanted(WeaponPoseMode.HipFire, false);

		RebuildPathLine();
		MarkFacingArrowsDirty();
		return true;
	}

	private bool IsHardBusyForCombatInterrupt()
	{
		if (m_BusyState == null)
			m_BusyState = GetComponent<UnitBusyState>();
		if (m_BusyState == null)
			m_BusyState = GetComponentInParent<UnitBusyState>();
		if (m_BusyState == null)
			return false;

		const UnitBusyState.BusyReason mask =
			UnitBusyState.BusyReason.StanceTransition |
			UnitBusyState.BusyReason.Reload |
			UnitBusyState.BusyReason.Throw |
			UnitBusyState.BusyReason.RocketLauncher |
			UnitBusyState.BusyReason.SelfStabilization |
			UnitBusyState.BusyReason.StabilizeOther |
			UnitBusyState.BusyReason.CarryingFallen |
			UnitBusyState.BusyReason.DraggingFallen;

		return (m_BusyState.Reasons & mask) != 0;
	}

	/// <summary>
	/// Group-wide part of a player interrupt: every session member drops to Walk and clears
	/// its fast snapshot. Only the explicitly commanded member raises HipFire afterwards.
	/// </summary>
	private void ConvertRouteToWalkForGroupFastInterrupt(FastMoveExitReason _reason)
	{
		m_ReadyHands?.ClearFastMoveWithoutRestore(_reason);

		m_ActiveMoveTier = UnitClickToMove.MoveTier.Walk;
		if (m_IsExecutingSmoothingArc)
			m_SmoothingMoveTier = UnitClickToMove.MoveTier.Walk;
		m_ActiveRouteStance = LocomotionStance.Standing;
		PropagateLocomotionToRemainingRoute(UnitClickToMove.MoveTier.Walk, LocomotionStance.Standing);

		if (m_LocomotionDriver != null)
			m_LocomotionDriver.ForceWalkMoveMode(_reason);
		else if (m_ClickToMove != null)
			m_ClickToMove.ForceWalkMoveMode(_reason);

		RebuildPathLine();
		MarkFacingArrowsDirty();
	}

	public void RequestStance(LocomotionStance _stance, float _groupStaggerDelaySeconds = 0f)
	{
		if (_stance == LocomotionStance.Prone && !LocomotionProneFeature.Enabled)
			return;

		m_HasQueuedArrivalStance = false;
		ScheduleRtsCommand(() =>
		{
			if (_stance != LocomotionStance.Standing &&
			    IsActiveRunOrSprintMovement &&
			    (m_Stance == null || m_Stance.CurrentStance != _stance))
				EndRouteRunForBlockingOrder("stanceChange", FastMoveExitReason.StanceChange);

			if (_stance == LocomotionStance.Prone)
				m_MagazineLoadingController?.StopLoading();

			if (m_Stance != null)
				m_Stance.RequestStance(_stance);
		}, _groupStaggerDelaySeconds);
	}

	public void HardStop()
	{
		ScheduleRtsCommand(() =>
		{
			// Layered F while a route is active: first cancel grenade/reload/refill/rocket, keep the route.
			if (TryCancelActiveRouteSideActionAndResume())
				return;

			UnitSelfStabilizationController selfStabilization = ResolveSelfStabilizationController();
			selfStabilization?.StopSelfStabilization();

			UnitStabilizeOtherController stabilizeOther = ResolveStabilizeOtherController();
			stabilizeOther?.StopStabilizeOther();

			UnitFiremanCarryController firemanCarry = ResolveFiremanCarryController();
			firemanCarry?.RequestRelease();

			AbortActiveRouteSideActionsWithoutResume();
			m_MagazineLoadingController?.StopAllLoading();
			m_WeaponReloadController?.StopReload();
			m_FireController?.StopFiring();

			m_HasQueuedArrivalStance = false;
			ClearWaypoints();

			if (m_ClickToMove != null)
			{
				m_ClickToMove.HardStop();
				return;
			}

			if (m_LocomotionDriver != null)
				m_LocomotionDriver.HardStop();
		}, _immediate: true);
	}

	private bool HasActiveRoutePlan =>
		m_HasActiveDestination ||
		m_Waypoints.Count > 0 ||
		m_CommandQueue.Count > 0 ||
		m_IsWaitingAtRouteGate;

	/// <summary>
	/// First F layer: stop a non-movement route action (reload, refill, grenade, rocket) and resume the route.
	/// Returns false when there is no such action (caller should hard-stop the whole route).
	/// </summary>
	private bool TryCancelActiveRouteSideActionAndResume()
	{
		if (!HasActiveRoutePlan)
			return false;

		if (m_RocketLauncherOrderController == null)
			m_RocketLauncherOrderController = GetComponent<UnitRocketLauncherOrderController>();
		if (m_WeaponReloadController == null)
			m_WeaponReloadController = GetComponent<UnitWeaponReloadController>();
		if (m_MagazineLoadingController == null)
			m_MagazineLoadingController = GetComponent<UnitMagazineLoadingController>();
		if (m_GrenadeThrowController == null)
			m_GrenadeThrowController = GetComponent<UnitGrenadeThrowController>();

		bool rocketBusy = m_IsExecutingRouteOrder &&
		                  m_RocketLauncherOrderController != null &&
		                  m_RocketLauncherOrderController.IsBusy;
		if (rocketBusy)
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteOrderEvent("ORDER_CANCEL reason=hardStopLayer rocket");
#endif
			// FinishOrder → OrderStateChanged → ResumeRouteAfterOrder.
			m_RocketLauncherOrderController.CancelOrder(true);
			return true;
		}

		bool cancelledBlockingOrder = false;

		if (m_IsExecutingGrenadeOrder)
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteOrderEvent("ORDER_CANCEL reason=hardStopLayer grenade");
#endif
			if (m_GrenadeThrowController != null)
			{
				m_GrenadeThrowController.ThrowCompleted -= OnGrenadeThrowCompleted;
				m_GrenadeThrowController.CancelThrow();
			}

			m_IsExecutingGrenadeOrder = false;
			cancelledBlockingOrder = true;
		}

		bool magazineBusy = m_MagazineLoadingController != null &&
		                    (m_MagazineLoadingController.IsLoadingMagazine ||
		                     m_MagazineLoadingController.IsLoadingAllMagazines);
		if (magazineBusy)
		{
			bool routeOwnedRefill = m_IsExecutingRouteOrder;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteOrderEvent("ORDER_CANCEL reason=hardStopLayer refill");
#endif
			m_MagazineLoadingController.AllMagazinesLoadingCompleted -= OnRefillRouteOrderCompleted;
			m_MagazineLoadingController.StopAllLoading();
			if (routeOwnedRefill)
				cancelledBlockingOrder = true;
			else if (!cancelledBlockingOrder)
				return true;
		}

		bool reloadBusy = m_WeaponReloadController != null && m_WeaponReloadController.IsReloadBusy;
		if (reloadBusy)
		{
			bool routeOwnedReload = m_IsExecutingRouteOrder;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteOrderEvent("ORDER_CANCEL reason=hardStopLayer reload");
#endif
			if (m_RouteReloadWaitCoroutine != null)
			{
				StopCoroutine(m_RouteReloadWaitCoroutine);
				m_RouteReloadWaitCoroutine = null;
			}

			m_WeaponReloadController.StopReload();
			if (routeOwnedReload)
				cancelledBlockingOrder = true;
			else if (!cancelledBlockingOrder)
				return true;
		}

		if (!cancelledBlockingOrder)
			return false;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteMoveEvent("MOVE_RESUME afterOrder=hardStopCancelSideAction");
#endif
		ResumeRouteAfterOrder("hardStopCancelSideAction");
		return true;
	}

	private void AbortActiveRouteSideActionsWithoutResume()
	{
		if (m_RouteReloadWaitCoroutine != null)
		{
			StopCoroutine(m_RouteReloadWaitCoroutine);
			m_RouteReloadWaitCoroutine = null;
		}

		if (m_GrenadeThrowController == null)
			m_GrenadeThrowController = GetComponent<UnitGrenadeThrowController>();
		if (m_IsExecutingGrenadeOrder && m_GrenadeThrowController != null)
		{
			m_GrenadeThrowController.ThrowCompleted -= OnGrenadeThrowCompleted;
			m_GrenadeThrowController.CancelThrow();
		}

		m_IsExecutingGrenadeOrder = false;

		if (m_RocketLauncherOrderController == null)
			m_RocketLauncherOrderController = GetComponent<UnitRocketLauncherOrderController>();
		if (m_RocketLauncherOrderController != null && m_RocketLauncherOrderController.IsBusy)
		{
			// Prevent ResumeRouteAfterOrder from re-issuing move after ClearWaypoints.
			m_IsExecutingRouteOrder = false;
			m_RocketLauncherOrderController.OrderStateChanged -= OnRocketLauncherRouteOrderStateChanged;
			m_RocketLauncherOrderController.CancelOrder(true);
		}

		if (m_MagazineLoadingController != null)
			m_MagazineLoadingController.AllMagazinesLoadingCompleted -= OnRefillRouteOrderCompleted;

		m_IsExecutingRouteOrder = false;
	}

	/// <summary>
	/// Vehicle boarding owns the pose. Mount state can be added at runtime, so the mount
	/// path clears the fast snapshot explicitly instead of relying on the ready-layer event.
	/// </summary>
	public void ClearFastMoveForVehicleMount()
	{
		m_ReadyHands?.ClearFastMoveWithoutRestore(FastMoveExitReason.Mount);
	}

	public void StartFiring()
	{
		ScheduleRtsCommand(() =>
		{
			RequestPlayerCombatInterrupt(FastMoveExitReason.PlayerFire);
			if (m_FireController != null)
				m_FireController.StartFiring();
		});
	}

	public void StopFiring()
	{
		ScheduleRtsCommand(() =>
		{
			if (m_FireController != null)
				m_FireController.StopFiring();
		});
	}

	public WeaponShotAttemptResult TryFireSingleShot()
	{
		WeaponShotAttemptResult result = WeaponShotAttemptResult.NoWeapon;
		ScheduleRtsCommand(() =>
		{
			RequestPlayerCombatInterrupt(FastMoveExitReason.PlayerFire);
			if (m_FireController != null)
				result = m_FireController.TryFireSingleShot();
		});

		return result;
	}

	public void StartManualMagazineLoading(float _groupStaggerDelaySeconds = 0f)
	{
		ScheduleRtsCommand(() =>
		{
			if (m_MagazineLoadingController == null)
				return;

			m_MagazineLoadingController.TryStartLoadingMagazineFromAmmoBoxes();
		}, _groupStaggerDelaySeconds);
	}

	public void StartWeaponReload(float _groupStaggerDelaySeconds = 0f)
	{
		ScheduleRtsCommand(() =>
		{
			if (TryGetComponent(out UnitVehicleTurretReloadEvents turretReload) &&
			    turretReload.TryStartReloadFromGunner())
				return;

			if (m_WeaponReloadController == null)
				return;

			m_WeaponReloadController.TryStartReload();
		}, _groupStaggerDelaySeconds);
	}

	/// <summary>Следующий доступный режим огня по <see cref="WeaponDefinition.AvailableFireModes"/>.</summary>
	public void CycleWeaponFireMode(float _groupStaggerDelaySeconds = 0f)
	{
		ScheduleRtsCommand(() =>
		{
			m_FireController?.ResetBurstStateForFireModeChange();

			if (m_WeaponRuntime == null || m_WeaponRuntime.RuntimeState == null)
			{
				Debug.LogWarning($"{name}: смена режима огня — нет состояния оружия.", this);
				return;
			}

			WeaponFireMode before = m_WeaponRuntime.RuntimeState.SelectedFireMode;
			if (!m_WeaponRuntime.TryCycleToNextFireMode())
			{
				Debug.Log($"{name}: режим огня не изменён (один доступный режим или нет экипированного оружия). Сейчас: {before}.", this);
				return;
			}

			WeaponFireMode after = m_WeaponRuntime.RuntimeState.SelectedFireMode;
			WeaponFireMode effectiveAfter = m_FireController != null
				? m_FireController.ResolveEffectiveFireMode()
				: after;
			string afterLabel = after == WeaponFireMode.Auto
				? $"{WeaponFireModeUtility.GetDisplayName(after)}→{WeaponFireModeUtility.GetDisplayName(effectiveAfter)}"
				: WeaponFireModeUtility.GetDisplayName(after);
			string disciplineLabel = WeaponFireDisciplineModeUtility.GetDisplayName(m_WeaponRuntime.SelectedFireDisciplineMode);
			Debug.Log(
				$"{name}: режим огня {WeaponFireModeUtility.GetDisplayName(before)} → {afterLabel}. " +
				$"Дисциплина сейчас: {disciplineLabel}. " +
				"FullAuto = длинные очереди по дисциплине; Semi/Burst/Auto = обычные серии, паузы и порог прицела.",
				this);
			PlayFireModeSwitchSound();
		}, _groupStaggerDelaySeconds);
	}

	/// <summary>
	/// Следующий режим огневой дисциплины: экономный → точный → подавляющий → авто.
	/// Режимы прицеливания больше не выбираются вручную — их заменяет дисциплина.
	/// </summary>
	public void CycleWeaponAimMode(float _groupStaggerDelaySeconds = 0f)
	{
		CycleWeaponFireDisciplineMode(_groupStaggerDelaySeconds);
	}

	/// <summary>Следующий режим огневой дисциплины юнита.</summary>
	public void CycleWeaponFireDisciplineMode(float _groupStaggerDelaySeconds = 0f)
	{
		ScheduleRtsCommand(() =>
		{
			if (m_WeaponRuntime == null)
			{
				Debug.LogWarning($"{name}: смена огневой дисциплины — нет runtime оружия.", this);
				return;
			}

			WeaponFireDisciplineMode before = m_WeaponRuntime.SelectedFireDisciplineMode;
			if (!m_WeaponRuntime.TryCycleToNextFireDisciplineMode(out WeaponFireDisciplineMode after))
			{
				Debug.Log($"{name}: огневая дисциплина не изменена. Сейчас: {before}.", this);
				return;
			}

			m_FireController?.ResetBurstStateForFireModeChange();

			Debug.Log(
				$"{name}: огневая дисциплина {WeaponFireDisciplineModeUtility.GetDisplayName(before)} → " +
				$"{WeaponFireDisciplineModeUtility.GetDisplayName(after)}. " +
				"Взаимодействие: режим огня (Semi/Burst/FullAuto/Auto) задаёт, что разрешено оружию; " +
				"дисциплина задаёт длину серий, паузы и порог прицела. " +
				"Ручной выбор дисциплины действует несколько секунд, затем юнит снова сам выбирает режим (Auto).",
				this);
			PlayFireModeSwitchSound();
		}, _groupStaggerDelaySeconds);
	}

	private void PlayFireModeSwitchSound()
	{
		WeaponDefinition weaponDefinition = m_WeaponRuntime != null ? m_WeaponRuntime.CurrentWeaponDefinition : null;
		if (weaponDefinition == null || !weaponDefinition.TryPickFireModeSwitchSound(out AudioClip clip))
			return;

		Vector3 position = transform.position + Vector3.up * 1.35f;
		if (m_UnitEquipment != null && m_UnitEquipment.MainWeaponRoot != null)
			position = m_UnitEquipment.MainWeaponRoot.position;

		UnitNonFireAudioUtility.PlayAtPoint(
			clip,
			position,
			weaponDefinition.FireModeSwitchSoundVolume,
			40f);
	}

	public bool TryGetCurrentStance(out LocomotionStance _stance)
	{
		if (m_Stance == null)
		{
			_stance = LocomotionStance.Standing;
			return false;
		}

		_stance = m_Stance.CurrentStance;
		return true;
	}

	public bool TryGetSelectionBounds(out Bounds _bounds)
	{
		if (m_SelectionCollider != null)
		{
			_bounds = m_SelectionCollider.bounds;
			return true;
		}

		_bounds = new Bounds(transform.position, Vector3.one);
		return true;
	}

	public void ApplyDirectInputState(bool _enabled)
	{
		if (m_ClickToMove != null)
			m_ClickToMove.SetDirectInputEnabled(_enabled);
		if (m_Stance != null)
			m_Stance.SetKeyboardInputEnabled(_enabled);
		if (m_ReadyHands != null)
			m_ReadyHands.SetKeyboardInputEnabled(_enabled);
	}

	public void ClearCommandQueue()
	{
		ResetActiveArrowFacingHold();
		ClearSmoothingArcState();
		m_CommandQueue.Clear();
		if (m_HasActiveDestination && m_Waypoints.Count > 0)
			m_Waypoints.RemoveRange(1, m_Waypoints.Count - 1);
		if (m_IsWaitingAtRouteGate)
			ClearRouteWaitState("ClearCommandQueue");
		MarkFacingArrowsDirty();
		NotifyRouteLifecycleChanged();
	}

	#endregion

	#region Private Methods
	private UnitSelfStabilizationController ResolveSelfStabilizationController()
	{
		if (m_SelfStabilizationController == null)
			m_SelfStabilizationController = GetComponent<UnitSelfStabilizationController>();

		return m_SelfStabilizationController;
	}

	private UnitStabilizeOtherController ResolveStabilizeOtherController()
	{
		if (m_StabilizeOtherController == null)
			m_StabilizeOtherController = GetComponent<UnitStabilizeOtherController>();

		return m_StabilizeOtherController;
	}

	private UnitFiremanCarryController ResolveFiremanCarryController()
	{
		if (m_FiremanCarryController == null)
			m_FiremanCarryController = GetComponent<UnitFiremanCarryController>();

		return m_FiremanCarryController;
	}

	private void DequeueAndExecuteNextCommand(float _groupStaggerDelaySeconds = 0f)
	{
		bool persistFacingTurn = ShouldPersistFacingTurnAcrossQueuedCommand();
		if (!persistFacingTurn)
			ClearFacingTurn();

		ClearSmoothingArcState();
		if (m_CommandQueue.Count == 0)
			return;

		QueuedCommand cmd = m_CommandQueue[0];
		m_CommandQueue.RemoveAt(0);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteDebugEvent($"DEQUEUE tier={cmd.MoveTier} dest={FormatRoutePoint(cmd.Destination)} wait={cmd.WaitGroup} {BuildRouteDebugSnapshot()}");
		if (m_ActiveFacingArrows != null && m_ActiveFacingArrows.Count > 0)
		{
			string active = FormatFacingArrowListDebug(m_ActiveFacingArrows);
			MovementTrace.Log(
				this,
				UnitActionLog.RouteArrow,
				$"DEQUEUE_OVERWRITE_ACTIVE count={m_ActiveFacingArrows.Count} {active}");
		}

		MovementTrace.Log(this, UnitActionLog.RouteQueue, $"DEQUEUE {FormatCommandDebug(cmd)}", _timeline: true);
#endif

		m_ActiveFacingArrows = cmd.FacingArrows != null && cmd.FacingArrows.Count > 0
			? new List<FacingArrow>(cmd.FacingArrows) 
			: null;

		if (m_ActiveFacingArrows != null && m_ActiveFacingArrows.Count > 0 && persistFacingTurn)
		{
			ResetActiveArrowFacingHold();
			persistFacingTurn = false;
		}
		
		if (m_ActiveFacingArrows != null &&
		    HasReadyForcingFacingArrow(m_ActiveFacingArrows) &&
		    !IsRunOrSprintMoveTier(cmd.MoveTier) &&
		    m_ReadyHands != null &&
		    m_ReadyHands.IsWeaponEquipped() &&
		    !m_ReadyHands.WantsReady)
			m_ReadyHands.SetReadyWanted(true, false);

		if (!persistFacingTurn)
		{
			ClearFacingOverride();
			m_HasWantedFacing = false;
		}

		m_HasActiveDestination = true;
		m_ActiveDestinationWaitGroup = NormalizeWaitGroup(cmd.WaitGroup);
		if (cmd.WaitGroup >= 1 && cmd.HasWaitRouteBinding)
		{
			m_ActiveDestinationWaitHasRouteBinding = true;
			m_ActiveDestinationWaitSegmentIndex = cmd.WaitRouteSegmentIndex;
			m_ActiveDestinationWaitSegmentT = cmd.WaitRouteSegmentT;
		}
		else
		{
			m_ActiveDestinationWaitHasRouteBinding = false;
		}

		m_ActiveMoveTier = cmd.MoveTier;
		m_ActiveRouteStance = cmd.RouteStance;
		m_ActiveRouteSegmentStart = transform.position;
		m_RouteMarchEngaged = false;
		m_RouteSegmentLength = (FlattenToGround(cmd.Destination) - FlattenToGround(transform.position)).magnitude;
		m_DestinationSetTime = Time.time;
		ApplyFormationSlotPendingFromCommand(cmd);

		if (cmd.GroupMoveContext.HasValue)
			QueuedGroupMoveCoordinator.Activate(this, cmd.GroupMoveContext);

		if (TryEnterActiveDestinationSegmentStartWaitImmediate())
		{
			TryActivateSegmentStartFacingArrows();
			RebindFacingArrowsAfterRouteTopologyChange();
			MarkFacingArrowsDirty();
			RebuildPathLine();
			NotifyRouteLifecycleChanged();
			return;
		}

		IssueMoveOrderForCurrentWaypoint(cmd.Destination, cmd.MoveTier, _groupStaggerDelaySeconds);

		TryActivateSegmentStartFacingArrows();
		RebindFacingArrowsAfterRouteTopologyChange();

		MarkFacingArrowsDirty();
		RebuildPathLine();
		NotifyRouteLifecycleChanged();
	}

	private void ApplyFormationSlotPendingFromCommand(QueuedCommand _cmd)
	{
		if (_cmd.HasPendingFormationSlotArrivalYaw)
			SetPendingFormationSlotArrivalYaw(_cmd.PendingFormationSlotArrivalYaw);
		else
			ClearPendingFormationSlotArrivalYaw();
	}

	private void TryActivateSegmentStartFacingArrows()
	{
		if (!m_HasActiveDestination || m_ActiveFacingArrows == null || m_ActiveFacingArrows.Count == 0)
			return;

		for (int i = m_ActiveFacingArrows.Count - 1; i >= 0; i--)
		{
			FacingArrow arrow = m_ActiveFacingArrows[i];
			if (!arrow.ActivateAtSegmentStart)
				continue;

			Vector3? lookWorld = arrow.HasLookPoint
				? ResolveFacingArrowLookPoint(arrow, _isActiveSegment: true)
				: (Vector3?)null;

			m_ActiveFacingArrows.RemoveAt(i);

			FacingArrow rebound = BindFacingArrowToRouteSegment(
				arrow,
				0,
				transform.position,
				lookWorld,
				_useActiveSegmentStart: true);
			rebound.ActivateAtSegmentStart = false;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
			if (FacingArrowDebug.ActivationOutputActive)
			{
				FacingArrowDebug.Log(
					this,
					$"SEGMENT_START {FormatFacingArrowShort(rebound)} anchor={FormatRoutePoint(rebound.AnchorWorld)}");
			}
#endif

			StartFacingTurn(rebound, transform.position, _isActiveSegment: true);
		}
	}

	private void IssueMoveOrderForCurrentWaypoint(
		Vector3 _logicalDestination,
		UnitClickToMove.MoveTier _moveTier,
		float _groupStaggerDelaySeconds = 0f)
	{
		// Safety net: wait-gate must only resume via TryContinueRouteWaitGroup (clears gate first).
		if (m_IsWaitingAtRouteGate)
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteMoveEvent(
				$"MOVE_BLOCKED reason=waitGate dest={FormatRoutePoint(_logicalDestination)}");
#endif
			return;
		}

		if (TryBeginSmoothingArcMovement(_moveTier))
			return;

		bool continuous = m_PreferContinuousNextMoveOrder || ShouldUseContinuousRouteMovement();
		m_PreferContinuousNextMoveOrder = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteMoveEvent(
			$"MOVE_START tier={_moveTier} continuous={continuous} dest={FormatRoutePoint(_logicalDestination)} " +
			$"gate={m_IsWaitingAtRouteGate} execO={m_IsExecutingRouteOrder}");
		if (!continuous && HasRouteAfterCurrentSegment())
		{
			NavMeshAgent agent = GetComponent<NavMeshAgent>();
			float speed = agent != null
				? new Vector3(agent.velocity.x, 0f, agent.velocity.z).magnitude
				: 0f;
			LogRouteDebugEvent(
				$"CONTINUOUS_SKIPPED speed={speed:F2} dest={FormatRoutePoint(_logicalDestination)} {BuildRouteDebugSnapshot()}");
		}
#endif
		IssueRouteMoveOrder(_logicalDestination, _moveTier, continuous, _groupStaggerDelaySeconds);
	}

	private bool ShouldUseContinuousRouteMovement()
	{
		if (!m_HasActiveDestination)
			return false;
		if (m_IsWaitingAtRouteGate)
			return false;
		return HasRouteAfterCurrentSegment();
	}

	private bool HasRouteAfterCurrentSegment()
	{
		if (m_IsExecutingSmoothingArc && m_SmoothingSubtargetIndex < m_SmoothingSubtargets.Count - 1)
			return true;
		if (m_CommandQueue.Count > 0)
			return true;
		return m_Waypoints.Count > 1;
	}

	private bool IsIntermediateRouteSegment()
	{
		if (m_IsExecutingSmoothingArc)
		{
			if (m_SmoothingSubtargetIndex < m_SmoothingSubtargets.Count - 1)
				return true;

			return m_CommandQueue.Count > 0 || m_Waypoints.Count > 1;
		}

		return m_CommandQueue.Count > 0 || m_Waypoints.Count > 1;
	}

	/// <summary>Staging slot shifts can be shorter than the early-arrival slack; do not cut the move short.</summary>
	public void SetStagingPreciseMovement(bool _enabled)
	{
		m_StagingPreciseMovement = _enabled;
		UpdateContinuousRouteLocomotionFlags();
	}

	private void UpdateContinuousRouteLocomotionFlags()
	{
		// Arrival-wait destinations need a real stop so HasReachedActiveDestination can fire.
		bool suppressEarlyStop = m_StagingPreciseMovement || (IsIntermediateRouteSegment() && m_ActiveDestinationWaitGroup < 1);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		if (suppressEarlyStop != m_RouteDebugLastSuppressEarlyStop)
		{
			m_RouteDebugLastSuppressEarlyStop = suppressEarlyStop;
			LogRouteDebugEvent(
				$"SUPPRESS_EARLY_STOP={(suppressEarlyStop ? "on" : "off")} intermediate={suppressEarlyStop} {BuildRouteDebugSnapshot()}");
		}
#endif
		if (m_ClickToMove != null)
			m_ClickToMove.SuppressEarlyArrivalStop = suppressEarlyStop;
		if (m_LocomotionDriver != null)
			m_LocomotionDriver.SuppressEarlyArrivalStop = suppressEarlyStop;
	}

	private static bool IsNearDestination(Vector3 _a, Vector3 _b, float _epsilon)
	{
		Vector3 flatA = FlattenToGround(_a);
		Vector3 flatB = FlattenToGround(_b);
		return (flatB - flatA).sqrMagnitude <= _epsilon * _epsilon;
	}

	private bool HasReachedActiveDestination(NavMeshAgent _agent)
	{
		if (_agent == null)
			return false;

		Vector3 velocity = _agent.velocity;
		velocity.y = 0f;
		if (velocity.sqrMagnitude > 0.01f)
			return false;

		if (!_agent.hasPath)
		{
			if (!m_HasActiveDestination || m_Waypoints.Count == 0)
				return true;

			return IsNearDestination(transform.position, m_Waypoints[0], 0.2f);
		}

		if (float.IsPositiveInfinity(_agent.remainingDistance) || _agent.remainingDistance > 0.2f)
			return false;

		if (m_Waypoints.Count == 0)
			return true;

		return IsNearDestination(transform.position, m_Waypoints[0], 0.2f);
	}

	private void UpdateRouteMarchEngaged()
	{
		if (m_RouteMarchEngaged || !m_HasActiveDestination || m_Waypoints.Count == 0)
			return;

		Vector3 marched = FlattenToGround(transform.position) - FlattenToGround(m_ActiveRouteSegmentStart);
		if (marched.sqrMagnitude > 1f)
		{
			m_RouteMarchEngaged = true;
			return;
		}

		NavMeshAgent agent = GetComponent<NavMeshAgent>();
		if (agent != null && agent.enabled && agent.isOnNavMesh && agent.hasPath
		    && !float.IsPositiveInfinity(agent.remainingDistance) && agent.remainingDistance > 1.5f)
			m_RouteMarchEngaged = true;
	}

	private bool HasEngagedRouteMarch()
	{
		if (m_RouteSegmentLength <= 0.75f)
			return true;

		return m_RouteMarchEngaged;
	}

	private bool HasReachedCurrentSmoothingSubtarget(NavMeshAgent _agent)
	{
		if (!m_IsExecutingSmoothingArc || m_SmoothingSubtargets.Count == 0)
			return false;
		if (m_SmoothingSubtargetIndex < 0 || m_SmoothingSubtargetIndex >= m_SmoothingSubtargets.Count)
			return false;

		if (m_DestinationSetTime >= 0f && Time.time - m_DestinationSetTime < 0.25f)
			return false;

		Vector3 target = m_SmoothingSubtargets[m_SmoothingSubtargetIndex];
		if (!IsNearDestination(transform.position, target, 0.35f))
			return false;

		if (_agent != null && _agent.hasPath && !float.IsPositiveInfinity(_agent.remainingDistance) &&
		    _agent.remainingDistance > 0.25f)
			return false;

		Vector3 velocity = _agent != null ? _agent.velocity : Vector3.zero;
		velocity.y = 0f;
		return velocity.sqrMagnitude <= 0.0025f;
	}

	private static bool IsRunOrSprintMoveTier(UnitClickToMove.MoveTier _tier)
	{
		return _tier == UnitClickToMove.MoveTier.Run || _tier == UnitClickToMove.MoveTier.Sprint;
	}

	private void SyncActiveLegMoveTierForNavOrder(Vector3 _worldPosition, UnitClickToMove.MoveTier _moveTier)
	{
		if (!m_HasActiveDestination || m_Waypoints.Count == 0)
			return;
		if (!IsNearDestination(_worldPosition, m_Waypoints[0], 0.75f))
			return;

		bool tierChanged = m_ActiveMoveTier != _moveTier;
		m_ActiveMoveTier = _moveTier;

		// Run/Sprint always stand. Do not overwrite Crouch with ResolveDefaultRouteStance —
		// that wiped route locomotion crouch orders on every re-issue.
		if (IsRunOrSprintMoveTier(_moveTier))
			m_ActiveRouteStance = LocomotionStance.Standing;

		if (tierChanged)
			RebuildPathLine();
	}

	private bool ShouldPreserveFacingOverrideForNavOrder()
	{
		if (m_ArrowPriorityPhase != ArrowPriorityPhase.None)
			return true;
		if (m_YellowDeferredActive)
			return true;
		if (m_PersistentFacingIndicator.HasValue)
			return true;

		return false;
	}

	private void ResetActiveMoveTierWhenIdle()
	{
		if (m_HasActiveDestination || m_Waypoints.Count > 0 || m_CommandQueue.Count > 0)
			return;
		if (m_IsWaitingAtRouteGate || m_IsExecutingSmoothingArc)
			return;

		if (IsRunOrSprintMoveTier(m_ActiveMoveTier))
		{
			m_ActiveMoveTier = UnitClickToMove.MoveTier.Walk;
			m_ActiveRouteStance = LocomotionStance.Standing;
		}
	}

	private void TransitionActiveMovementToWalk()
	{
		if (!IsRunOrSprintMoveTier(m_ActiveMoveTier) && !IsActiveRunOrSprintMovement)
			return;

		DowngradeMovementToWalkForArrowFacing();
		ClearFacingOverride();
	}

	/// <summary>Walk/sprint → walk для стрелочного facing; override не трогаем.</summary>
	private void DowngradeMovementToWalkForArrowFacing()
	{
		if (!IsRunOrSprintMoveTier(m_ActiveMoveTier) && !IsActiveRunOrSprintMovement)
			return;

		m_ActiveMoveTier = UnitClickToMove.MoveTier.Walk;

		if (m_IsExecutingSmoothingArc)
			m_SmoothingMoveTier = UnitClickToMove.MoveTier.Walk;

		if (m_ClickToMove != null)
			m_ClickToMove.ForceWalkMoveMode();
		if (m_LocomotionDriver != null)
			m_LocomotionDriver.ForceWalkMoveMode();
	}

	private bool IsWeaponReloadBusy()
	{
		if (TryGetComponent(out UnitVehicleTurretReloadEvents turretReload) && turretReload.IsReloadBusy)
			return true;

		if (m_WeaponReloadController == null)
			m_WeaponReloadController = GetComponent<UnitWeaponReloadController>();
		return m_WeaponReloadController != null && m_WeaponReloadController.IsReloadBusy;
	}

	private void ApplyReadyForArrowActivation()
	{
		UnitFiremanCarryController firemanCarry = ResolveFiremanCarryController();
		if (firemanCarry != null && firemanCarry.IsCarryingFallen)
			return;
		if (IsWeaponReloadBusy())
			return;

		if (m_ReadyHands != null &&
		    m_ReadyHands.IsWeaponEquipped() &&
		    !m_ReadyHands.WantsReady)
			m_ReadyHands.SetReadyWanted(true, false);
	}

	private void PrepareLocomotionForArrowFacing()
	{
		// Keep intentional route Run/Sprint under green/blue hold (strafe + facing override).
		if (!IsRunOrSprintMoveTier(m_ActiveMoveTier) && !IsActiveRunOrSprintMovement)
			DowngradeMovementToWalkForArrowFacing();
		ApplyReadyForArrowActivation();
	}

	private void EnforceArrowPriorityLocomotionConstraints()
	{
		if (m_ArrowPriorityPhase == ArrowPriorityPhase.None)
			return;

		// Route locomotion Run/Sprint must not be force-walked every frame while GreenHold/BlueHold
		// is active — that made mid-route "Бег" appear ignored under a green arrow.
		if (IsRunOrSprintMoveTier(m_ActiveMoveTier) || IsActiveRunOrSprintMovement)
		{
			ApplyReadyForArrowActivation();
			return;
		}

		PrepareLocomotionForArrowFacing();
	}

	private bool ShouldDeferRouteFacingOverride()
	{
		if (!m_HasActiveDestination)
			return false;

		// Run/Sprint deferral exists to keep movement-facing while actually moving.
		// Once the unit has stopped, an arrival/in-place facing order must be allowed
		// to rotate the root even if the segment was ordered as Run/Sprint.
		if (!IsPhysicallyMoving())
			return false;

		UnitClickToMove.MoveTier activeTier = m_IsExecutingSmoothingArc
			? m_SmoothingMoveTier
			: m_ActiveMoveTier;
		return IsRunOrSprintMoveTier(activeTier);
	}

	private bool TryBeginSmoothingArcMovement(UnitClickToMove.MoveTier _moveTier)
	{
		if (!m_EnableCornerSmoothingMovement || !m_EnableRouteCornerSmoothing || m_Waypoints.Count < 2)
			return false;

		if (m_GroupMoveSession != null && m_GroupMoveSession.Members.Count > 1)
			return false;

		Vector3 previousPoint = transform.position;
		Vector3 corner = m_Waypoints[0];
		Vector3 nextPoint = m_Waypoints[1];

		float distToCorner = (FlattenToGround(transform.position - corner)).magnitude;
		if (distToCorner > m_ContinuousRouteLookaheadDistance + 0.25f)
			return false;

		if (!TryBuildMovementSubtargets(previousPoint, corner, nextPoint, m_SmoothingSubtargets))
			return false;

		m_IsExecutingSmoothingArc = true;
		m_SmoothingMoveTier = _moveTier;
		m_SmoothingSubtargetIndex = 0;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteDebugEvent(
			$"ARC_BEGIN samples={m_SmoothingSubtargets.Count} corner={FormatRoutePoint(corner)} next={FormatRoutePoint(nextPoint)} {BuildRouteDebugSnapshot()}");
#endif
		IssueRouteMoveOrder(m_SmoothingSubtargets[0], _moveTier, ShouldUseContinuousRouteMovement());
		return true;
	}

	private void UpdateActiveFacingArrows()
	{
		if (!m_HasActiveDestination || m_ActiveFacingArrows == null || m_ActiveFacingArrows.Count == 0)
		{
			if (m_HasActiveDestination &&
			    m_HasWantedFacing &&
			    m_ActiveFacingArrows == null)
			{
				ClearFacingOverride();
				m_HasWantedFacing = false;
			}
			return;
		}

		if (TryActivateClosestFacingArrowInRange())
			return;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogPendingFacingArrowsThrottled();
		LogMissedFacingArrowsIfAny();
#endif

		if (m_HasWantedFacing)
		{
			ClearFacingOverride();
			m_HasWantedFacing = false;
		}
	}

	private bool TryActivateClosestFacingArrowInRange(bool _force = false)
	{
		if (!m_HasActiveDestination || m_ActiveFacingArrows == null || m_ActiveFacingArrows.Count == 0)
			return false;
		if (m_ArrowPriorityPhase == ArrowPriorityPhase.Turning || m_IsRotatingToFacing)
			return false;
		if (!_force && m_LastFacingArrowScanFrame == Time.frameCount)
			return false;

		m_LastFacingArrowScanFrame = Time.frameCount;
		Vector3 unitPos = transform.position;
		int bestIndex = -1;
		int bestSegmentIndex = int.MaxValue;
		float bestSegmentT = float.MaxValue;
		bool bestCrossed = false;
		float bestPrevT = 0f;
		bool bestHadPrevT = false;
		bool scanHasArrowAhead = false;

		for (int i = 0; i < m_ActiveFacingArrows.Count; i++)
		{
			FacingArrow arrow = m_ActiveFacingArrows[i];
			if (arrow.Mode == FacingArrowMode.TurnOnArrival)
				continue;

			float arrowT = Mathf.Clamp01(arrow.RouteSegmentT);
			bool hasUnitT = TryGetRouteSegmentProgressForUnit(arrow.RouteSegmentIndex, unitPos, out float unitT);
			bool hadPrevT = arrow.HasLastScanUnitT;
			float prevT = arrow.LastScanUnitT;
			bool crossed = false;
			if (hasUnitT)
			{
				crossed = hadPrevT
					? prevT < arrowT && unitT >= arrowT
					: unitT >= arrowT;
				arrow.LastScanUnitT = unitT;
				arrow.HasLastScanUnitT = true;
				m_ActiveFacingArrows[i] = arrow;
			}

			bool reached = EvaluateFacingArrowReach(
				arrow,
				unitPos,
				out Vector3 scanAnchor,
				out float scanDist,
				out string scanReason,
				unitT,
				hasUnitT);

			if (hasUnitT &&
			    unitT + 0.001f < arrowT &&
			    IsNearDestination(
				    unitPos,
				    scanAnchor,
				    m_ContinuousRouteLookaheadDistance + c_FacingArrowActivationReachRadius))
			{
				scanHasArrowAhead = true;
			}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
			if (MovementTrace.ShouldWrite(UnitActionLog.RouteArrow) &&
			    (crossed || scanDist <= 1f))
			{
				MovementTrace.Log(
					this,
					UnitActionLog.RouteArrow,
					$"ARROW_SCAN #{i} arrowId={arrow.ArrowId} {FormatFacingArrowShort(arrow)} " +
					$"unitT={(hasUnitT ? unitT.ToString("F3") : "n/a")} " +
					$"prevT={(hadPrevT ? prevT.ToString("F3") : "n/a")} crossed={crossed} " +
					$"reached={reached} dist={scanDist:F2} anchor={FormatRoutePoint(scanAnchor)} " +
					$"reason={scanReason}");
			}
#endif

			if (!reached && !crossed)
				continue;

			int segmentIndex = arrow.RouteSegmentIndex;
			float segmentT = arrow.RouteSegmentT;
			if (bestIndex < 0 ||
			    segmentIndex < bestSegmentIndex ||
			    (segmentIndex == bestSegmentIndex && segmentT < bestSegmentT))
			{
				bestIndex = i;
				bestSegmentIndex = segmentIndex;
				bestSegmentT = segmentT;
				bestCrossed = crossed;
				bestPrevT = prevT;
				bestHadPrevT = hadPrevT;
			}
		}

		m_FacingArrowAheadInLookahead = scanHasArrowAhead;
		m_FacingArrowAheadLookahead = m_ContinuousRouteLookaheadDistance;
		m_FacingArrowAheadScanFrame = Time.frameCount;

		if (bestIndex < 0)
			return false;

		FacingArrow activatedArrow = m_ActiveFacingArrows[bestIndex];

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		EvaluateFacingArrowReach(
			activatedArrow,
			unitPos,
			out Vector3 activatedAnchor,
			out float activatedDist,
			out float activatedUnitT,
			out bool activatedHasUnitT,
			out string activatedReachReason);
		if (FacingArrowDebug.ActivationOutputActive)
		{
			FacingArrowDebug.Log(
				this,
				$"ACTIVATED #{bestIndex} arrowId={activatedArrow.ArrowId} {FormatFacingArrowShort(activatedArrow)} " +
				$"reach={activatedReachReason} dist={activatedDist:F2} crossed={bestCrossed} " +
				$"prevT={(bestHadPrevT ? bestPrevT.ToString("F3") : "n/a")} " +
				$"unitT={(activatedHasUnitT ? activatedUnitT.ToString("F3") : "n/a")} " +
				$"anchor={FormatRoutePoint(activatedAnchor)} pos={FormatRoutePoint(unitPos)} " +
				$"priorPhase={m_ArrowPriorityPhase}");
		}
#endif

		if (activatedArrow.Mode != FacingArrowMode.TurnOnArrival)
			m_ActiveFacingArrows.RemoveAt(bestIndex);

		StartFacingTurn(activatedArrow, unitPos, _isActiveSegment: true, _logActivation: false);
		MarkFacingArrowsDirty();
		return true;
	}

	private bool HasReachedFacingArrowAnchor(in FacingArrow _arrow, Vector3 _unitPos, out Vector3 _anchorWorld)
	{
		return EvaluateFacingArrowReach(
			_arrow,
			_unitPos,
			out _anchorWorld,
			out _,
			out _,
			out _,
			out _);
	}

	private bool EvaluateFacingArrowReach(
		in FacingArrow _arrow,
		Vector3 _unitPos,
		out Vector3 _anchorWorld,
		out float _planarDist,
		out float _unitSegmentT,
		out bool _hasUnitSegmentT,
		out string _reachReason)
	{
		_hasUnitSegmentT = TryGetRouteSegmentProgressForUnit(
			_arrow.RouteSegmentIndex,
			_unitPos,
			out _unitSegmentT);
		return EvaluateFacingArrowReach(
			_arrow,
			_unitPos,
			out _anchorWorld,
			out _planarDist,
			out _reachReason,
			_unitSegmentT,
			_hasUnitSegmentT);
	}

	private bool EvaluateFacingArrowReach(
		in FacingArrow _arrow,
		Vector3 _unitPos,
		out Vector3 _anchorWorld,
		out float _planarDist,
		out string _reachReason,
		float _unitSegmentT,
		bool _hasUnitSegmentT)
	{
		_anchorWorld = default;
		_planarDist = float.MaxValue;
		_reachReason = "invalidAnchor";

		if (!TryResolveFacingArrowAnchorForActivation(_arrow, out _anchorWorld))
			return false;

		float dx = _unitPos.x - _anchorWorld.x;
		float dz = _unitPos.z - _anchorWorld.z;
		_planarDist = Mathf.Sqrt(dx * dx + dz * dz);

		if (_planarDist <= c_FacingArrowActivationReachRadius)
		{
			_reachReason = "distance";
			return true;
		}

		_reachReason = _hasUnitSegmentT
			? $"waiting dist={_planarDist:F2}/{c_FacingArrowActivationReachRadius:F2} unitT={_unitSegmentT:F3} arrowT={_arrow.RouteSegmentT:F3}"
			: $"waiting dist={_planarDist:F2}/{c_FacingArrowActivationReachRadius:F2} unitT=n/a arrowT={_arrow.RouteSegmentT:F3}";
		return false;
	}

	private bool TryGetRouteSegmentProgressForUnit(int _segmentIndex, Vector3 _unitWorld, out float _segmentT)
	{
		_segmentT = 0f;
		if (!IsFacingArrowSegmentBindingValid(_segmentIndex))
			return false;

		if (CollectRouteSegmentPolyline(_segmentIndex, m_RouteSegmentPolylineBuffer, _useLiveAgentPathForActiveLeg: false) &&
		    m_RouteSegmentPolylineBuffer.Count >= 2)
		{
			_segmentT = ComputeRouteSegmentTAlongPolyline(m_RouteSegmentPolylineBuffer, _unitWorld);
			return true;
		}

		bool useActiveSegmentStart = _segmentIndex == 0 && m_HasActiveDestination;
		if (TryGetRouteSegmentEndpoints(
			    _segmentIndex,
			    useActiveSegmentStart,
			    out Vector3 segmentStart,
			    out Vector3 segmentEnd))
		{
			_segmentT = ComputeRouteSegmentT(_unitWorld, segmentStart, segmentEnd);
			return true;
		}

		return false;
	}

	private void StartFacingTurn(
		FacingArrow _arrow,
		Vector3 _unitPos,
		bool _isActiveSegment = false,
		bool _logActivation = true)
	{
		if (_arrow.ArrowId == 0)
			_arrow.ArrowId = AllocateArrowId();
		bool preserveYellowTargetMemory = _arrow.Mode == FacingArrowMode.TurnOverDistance;
		ResetActiveArrowFacingHold(_clearYellowTargetMemory: !preserveYellowTargetMemory);
		m_YellowBodyFacingHold =
			_arrow.Mode == FacingArrowMode.TurnOverDistance &&
			(m_HasActiveDestination || m_Waypoints.Count > 0);
		m_ArrowHoldBoundToRoute =
			m_HasActiveDestination || m_CommandQueue.Count > 0 || m_Waypoints.Count > 0;

		// Facing (incl. green LookAt) cannot stay in route-menu Run — permanent Walk for remaining route.
		if (_arrow.Mode != FacingArrowMode.TurnOnArrival)
			EndRouteRunForBlockingOrder("facingArrow:" + _arrow.Mode, FastMoveExitReason.WalkOrder);

		if (_arrow.Mode != FacingArrowMode.TurnOnArrival)
			PrepareLocomotionForArrowFacing();

		ResolveCachedTargetSelector();
		if (!m_HasOldTargetAngle &&
		    m_CachedTargetSelector != null &&
		    m_CachedTargetSelector.GetEngageableSelectedTarget() != null)
		{
			Vector3 toTarget = m_CachedTargetSelector.SelectedTarget.position - transform.position;
			toTarget.y = 0f;
			if (toTarget.sqrMagnitude > 0.01f)
			{
				m_HasOldTargetAngle = true;
				m_OldTargetAngle = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;
			}
		}

		if (_arrow.Mode == FacingArrowMode.HoldToEnd || _arrow.Mode == FacingArrowMode.LookAtPoint)
		{
			if (_arrow.Mode == FacingArrowMode.LookAtPoint && _arrow.HasLookPoint && _arrow.LookPointWorld == Vector3.zero)
			{
				_arrow.LookPointWorld = ResolveFacingArrowLookPoint(_arrow, _isActiveSegment);
			}

			m_PersistentFacingIndicator = _arrow;
			m_PersistentFacingIndicatorColor = GetFacingArrowColor(_arrow.Mode);
		}

		m_ArrowPriorityPhase = ArrowPriorityPhase.Turning;
		m_ArrowTurnScanRequested = false;
		m_ActiveArrowPriorityMode = _arrow.Mode;
		m_YellowDeferredActive = false;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		if (_logActivation && FacingArrowDebug.ActivationOutputActive)
		{
			FacingArrowDebug.Log(
				this,
				$"START_TURN {FormatFacingArrowShort(_arrow)} pos={FormatRoutePoint(_unitPos)} activeSegment={_isActiveSegment}");
		}
#endif

		if (_arrow.Mode == FacingArrowMode.TurnOverDistance)
		{
			m_YellowArrowWorldPos = _unitPos;
			m_YellowArrowAngle = _arrow.Angle;
		}

		switch (_arrow.Mode)
		{
			case FacingArrowMode.TurnOverDistance:
				m_FacingTurnMode = FacingArrowMode.TurnOverDistance;
				m_FacingTurnTargetAngle = _arrow.Angle;
				break;

			case FacingArrowMode.HoldToEnd:
				m_FacingTurnMode = FacingArrowMode.HoldToEnd;
				m_FacingTurnTargetAngle = _arrow.Angle;
				break;

			case FacingArrowMode.LookAtPoint:
				m_FacingTurnMode = FacingArrowMode.LookAtPoint;
				m_FacingTurnTargetAngle = _arrow.Angle;
				m_FacingLookPoint = _arrow.HasLookPoint
					? ResolveFacingArrowLookPoint(_arrow, _isActiveSegment)
					: ResolveFacingArrowAnchor(_arrow, _isActiveSegment) +
					  Quaternion.Euler(0f, _arrow.Angle, 0f) * Vector3.forward * c_FacingArrowFixedLength;
				break;

			case FacingArrowMode.TurnOnArrival:
				break;
		}
	}

	private bool IsFinalRouteStopForArrivalFacing()
	{
		if (m_IsWaitingAtRouteGate)
			return false;
		if (m_CommandQueue.Count > 0)
			return false;
		if (m_IsExecutingSmoothingArc)
			return false;

		return m_Waypoints.Count <= 1;
	}

	private bool IsCurrentSegmentStopForArrivalFacing()
	{
		if (m_IsWaitingAtRouteGate || m_IsExecutingSmoothingArc)
			return false;
		if (!m_HasActiveDestination || m_Waypoints.Count == 0)
			return false;

		return true;
	}

	private bool HasPendingTurnOnArrivalFacing()
	{
		if (m_ActiveFacingArrows == null || m_ActiveFacingArrows.Count == 0)
			return false;

		for (int i = 0; i < m_ActiveFacingArrows.Count; i++)
		{
			if (m_ActiveFacingArrows[i].Mode == FacingArrowMode.TurnOnArrival)
				return true;
		}

		return false;
	}

	private bool TryActivateFormationSlotArrivalFacing()
	{
		if (m_IsRotatingToFacing || m_HasWantedFacing)
			return false;
		if (!IsCurrentSegmentStopForArrivalFacing())
			return false;
		if (IsPhysicallyMoving())
			return false;
		if (!m_HasPendingFormationSlotArrivalYaw)
			return false;
		if (!HasEngagedRouteMarch())
			return false;
		if (HasManualRouteFacingActive())
			return false;
		if (m_GroupMoveSession == null || m_GroupMoveSession.Members.Count < 2)
			return false;

		float yaw = m_PendingFormationSlotArrivalYaw;
		m_HasPendingFormationSlotArrivalYaw = false;

		ClearFacingTurn();
		ClearFacingOverride("FormationSlotArrival.activate");
		StopNavAgentForArrivalFacing();
		m_HasWantedFacing = true;
		m_WantedFacingAngle = yaw;
		m_IsRotatingToFacing = true;
		RefreshRouteMaintenanceRegistration();
		return true;
	}

	private bool TryActivateTurnOnArrivalFacing()
	{
		if (m_IsRotatingToFacing || m_HasWantedFacing)
			return false;
		if (!IsCurrentSegmentStopForArrivalFacing())
			return false;
		if (IsPhysicallyMoving())
			return false;
		if (m_ActiveFacingArrows == null || m_ActiveFacingArrows.Count == 0)
			return false;

		for (int i = 0; i < m_ActiveFacingArrows.Count; i++)
		{
			if (m_ActiveFacingArrows[i].Mode != FacingArrowMode.TurnOnArrival)
				continue;

			FacingArrow arrow = m_ActiveFacingArrows[i];
			m_ActiveFacingArrows.RemoveAt(i);
			MarkFacingArrowsDirty();

			ClearFacingTurn();
			ClearFacingOverride("TurnOnArrival.activate");
			StopNavAgentForArrivalFacing();
			m_HasWantedFacing = true;
			m_WantedFacingAngle = arrow.Angle;
			m_IsRotatingToFacing = true;
			RefreshRouteMaintenanceRegistration();
			return true;
		}

		return false;
	}

	private void StopNavAgentForArrivalFacing()
	{
		if (m_LocomotionDriver == null)
			return;

		bool keepFastMove = IsRunOrSprintMoveTier(m_ActiveMoveTier) &&
		                    (m_CommandQueue.Count > 0 || m_Waypoints.Count > 1);
		if (keepFastMove)
			m_LocomotionDriver.PauseNavForRouteTransition();
		else
			m_LocomotionDriver.HardStop();
	}

	private void UpdateArrowPriority()
	{
		EnforceArrowPriorityLocomotionConstraints();

		switch (m_ArrowPriorityPhase)
		{
			case ArrowPriorityPhase.Turning:
				UpdateTurningPhase();
				break;

			case ArrowPriorityPhase.YellowReturning:
				UpdateYellowReturningPhase();
				break;

			case ArrowPriorityPhase.BlueHold:
				UpdateBlueHoldPhase();
				break;

			case ArrowPriorityPhase.GreenHold:
				UpdateGreenHoldPhase();
				break;
		}

		UpdateYellowDeferredMonitor();
		ClearRouteBoundArrowHoldIfRouteEnded();
	}

	private void ClearRouteBoundArrowHoldIfRouteEnded()
	{
		if (!m_ArrowHoldBoundToRoute)
			return;
		if (m_ArrowPriorityPhase != ArrowPriorityPhase.BlueHold &&
		    m_ArrowPriorityPhase != ArrowPriorityPhase.GreenHold &&
		    m_ArrowPriorityPhase != ArrowPriorityPhase.YellowReturning)
			return;
		if (m_HasActiveDestination || m_CommandQueue.Count > 0 || m_Waypoints.Count > 0)
			return;
		if (m_ArrowPriorityPhase == ArrowPriorityPhase.Turning)
			return;

		ResetActiveArrowFacingHold();
		RefreshRouteMaintenanceRegistration();
	}

	private void UpdateTurningPhase()
	{
		float centerAngle = GetArrowCenterAngle();
		ApplyLocomotionFacingOverride(centerAngle, "ArrowPriority.turning");

		bool turnReached = IsBodyFacingArrowTurn
			? Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, centerAngle)) <= c_ArrowFullTurnThresholdDegrees
			: IsFacingAngleReached(centerAngle);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		if (MovementTrace.ShouldWrite(UnitActionLog.RouteArrow))
		{
			string dbgBarrel = UnitHorizontalFacingUtility.TryGetBodyBarrelYawOffset(
				transform,
				m_UnitEquipment,
				out float dbgOff)
				? (transform.eulerAngles.y + dbgOff).ToString("F1")
				: "n/a";
			MovementTrace.Log(
				this,
				UnitActionLog.RouteArrow,
				$"ARROW_TURN_TICK mode={m_ActiveArrowPriorityMode} center={centerAngle:F1} " +
				$"body={transform.eulerAngles.y:F1} barrel={dbgBarrel} " +
				$"bodyFacing={IsBodyFacingArrowTurn} reached={turnReached}");
		}
#endif
		if (!turnReached)
			return;

		NotifyFacingTurnReachedIfPending();

		if (!m_ArrowTurnScanRequested)
		{
			ResolveCachedVision();
			m_CachedVision?.RequestImmediateScan();
			m_ArrowTurnScanRequested = true;
		}

		switch (m_ActiveArrowPriorityMode)
		{
			case FacingArrowMode.TurnOverDistance:
				CompleteYellowArrowPostScan();
				break;

			case FacingArrowMode.HoldToEnd:
#if UNITY_EDITOR || DEVELOPMENT_BUILD
				if (FacingArrowDebug.PhaseOutputActive)
					FacingArrowDebug.Log(this, $"PHASE Turning->BlueHold angle={m_FacingTurnTargetAngle:F1}");
				if (MovementTrace.ShouldWrite(UnitActionLog.RouteHold))
				{
					MovementTrace.Log(
						this,
						UnitActionLog.RouteHold,
						$"HOLD_START mode=blue angle={m_FacingTurnTargetAngle:F1} " +
						$"target={TargetSelectorDebugName()} ignoredTarget=1");
				}
#endif
				BlueHoldStartCount++;
				m_ArrowPriorityPhase = ArrowPriorityPhase.BlueHold;
				break;

			case FacingArrowMode.LookAtPoint:
#if UNITY_EDITOR || DEVELOPMENT_BUILD
				if (FacingArrowDebug.PhaseOutputActive)
					FacingArrowDebug.Log(this, $"PHASE Turning->GreenHold look={FormatRoutePoint(m_FacingLookPoint)}");
				if (MovementTrace.ShouldWrite(UnitActionLog.RouteHold))
				{
					MovementTrace.Log(
						this,
						UnitActionLog.RouteHold,
						$"HOLD_START mode=green look={FormatRoutePoint(m_FacingLookPoint)} " +
						$"target={TargetSelectorDebugName()} ignoredTarget=1");
				}
#endif
				GreenHoldStartCount++;
				m_ArrowPriorityPhase = ArrowPriorityPhase.GreenHold;
				break;
		}

		if (m_DeferredAdvanceAfterArrowTurn &&
		    (m_ArrowPriorityPhase == ArrowPriorityPhase.BlueHold ||
		     m_ArrowPriorityPhase == ArrowPriorityPhase.GreenHold))
		{
			m_DeferredAdvanceAfterArrowTurn = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			MovementTrace.Log(
				this,
				UnitActionLog.RouteArrow,
				$"ARROW_TURN_DONE mode={m_ActiveArrowPriorityMode} advancingQueue=1");
#endif
			TryAdvanceRouteQueue("arrowTurnDone");
		}
	}

	private void NotifyFacingTurnReachedIfPending()
	{
		if (m_PendingShowFacingIndicatorAfterTurn)
		{
			m_PendingShowFacingIndicatorAfterTurn = false;
			SetFacingIndicator(m_PendingFacingIndicatorAngle, s_FacingArrowColor);
		}

		System.Action callback = m_OnFacingTurnReached;
		m_OnFacingTurnReached = null;
		callback?.Invoke();
	}

	private void ClearPendingFacingTurnReached()
	{
		m_PendingShowFacingIndicatorAfterTurn = false;
		m_PendingFacingIndicatorAngle = 0f;
		m_OnFacingTurnReached = null;
	}

	private void CompleteYellowArrowPostScan()
	{
		ResolveCachedVision();
		bool hasTargetInArrowSector = HasTargetInYellowArrowScanSector();

		if (hasTargetInArrowSector)
		{
			ClearOldTargetAngle("postScan.sectorHit");
			m_YellowDeferredActive = true;
			FinishArrowPriorityTurning(_clearOverride: true);
			RefreshRouteMaintenanceRegistration();
			return;
		}

		if (m_HasOldTargetAngle)
		{
			m_YellowBodyFacingHold = false;
			m_ArrowPriorityPhase = ArrowPriorityPhase.YellowReturning;
			ApplyLocomotionFacingOverride(m_OldTargetAngle, "Yellow.returnOldTarget");
			RefreshRouteMaintenanceRegistration();
			return;
		}

		bool atRouteEnd =
			(!m_HasActiveDestination &&
			 m_Waypoints.Count == 0 &&
			 m_CommandQueue.Count == 0) ||
			IsFinalRouteStopForArrivalFacing();
		if (HasActiveMovementIntent && !atRouteEnd)
			ClearFacingOverride("Yellow.movingNoTarget");
		else
			ApplyLocomotionFacingOverride(
				m_YellowArrowAngle,
				atRouteEnd ? "Yellow.routeEndHold" : "Yellow.standingHold");

		ClearOldTargetAngle("postScan.fallback");
		FinishArrowPriorityTurning(_clearOverride: false);
		RefreshRouteMaintenanceRegistration();
	}

	private bool HasTargetInYellowArrowScanSector()
	{
		if (m_CachedVision == null)
			return false;

		float halfFov = m_CachedVision.ResolveHalfFovDegreesForScan();
		return m_CachedVision.TryFindTargetInDirection(m_YellowArrowAngle, halfFov, out _);
	}

	private void FinishArrowPriorityTurning(bool _clearOverride)
	{
		m_ArrowTurnScanRequested = false;
		m_ArrowPriorityPhase = ArrowPriorityPhase.None;

		if (_clearOverride)
			ClearFacingOverride("ArrowPriority.finishTurning");
	}

	private void UpdateYellowReturningPhase()
	{
		if (!m_HasOldTargetAngle)
		{
			ClearFacingOverride("YellowReturning.noOldTarget");
			m_ArrowPriorityPhase = ArrowPriorityPhase.None;
			RefreshRouteMaintenanceRegistration();
			return;
		}

		ResolveCachedTargetSelector();
		if (m_CachedTargetSelector != null &&
		    m_CachedTargetSelector.GetEngageableSelectedTarget() != null)
		{
			ClearOldTargetAngle("yellowReturning.targetVisible");
			m_YellowDeferredActive = true;
			ClearFacingOverride("YellowReturning.targetAcquired");
			m_ArrowPriorityPhase = ArrowPriorityPhase.None;
			RefreshRouteMaintenanceRegistration();
			return;
		}

		// Держим угол старой цели на ходу, пока цель снова не попадёт в зрение или маршрут не сбросит память.
		ApplyLocomotionFacingOverride(m_OldTargetAngle, "YellowReturning.toOldTarget");
	}

	private void UpdateYellowDeferredMonitor()
	{
		if (!m_YellowDeferredActive || m_ArrowPriorityPhase != ArrowPriorityPhase.None)
			return;

		if (!IsNearYellowArrowPosition())
		{
			m_YellowDeferredActive = false;
			RefreshRouteMaintenanceRegistration();
			return;
		}

		ResolveCachedTargetSelector();
		if (m_CachedTargetSelector != null &&
		    m_CachedTargetSelector.GetEngageableSelectedTarget() != null)
			return;

		if (!HasActiveMovementIntent)
			return;

		BeginYellowDeferredTurn();
	}

	private void BeginYellowDeferredTurn()
	{
		ClearOldTargetAngle("deferred.rescan");
		EndRouteRunForBlockingOrder("facingArrow:YellowDeferred", FastMoveExitReason.WalkOrder);
		PrepareLocomotionForArrowFacing();
		m_ActiveArrowPriorityMode = FacingArrowMode.TurnOverDistance;
		m_FacingTurnMode = FacingArrowMode.TurnOverDistance;
		m_FacingTurnTargetAngle = m_YellowArrowAngle;
		m_ArrowPriorityPhase = ArrowPriorityPhase.Turning;
		m_ArrowTurnScanRequested = false;
	}

	private void UpdateBlueHoldPhase()
	{
		// Blue arrow is an explicit order: a selected combat target must not steal it.
		ApplyLocomotionFacingOverride(m_FacingTurnTargetAngle, "BlueHold.lookCenter");
	}

	private void UpdateGreenHoldPhase()
	{
		// Green arrow is an explicit order: a selected combat target must not steal it.
		Vector3 unitPos = transform.position;
		Vector3 toLook = m_FacingLookPoint - unitPos;
		toLook.y = 0f;
		if (toLook.sqrMagnitude < 0.01f)
		{
			ApplyLocomotionFacingOverride(m_FacingTurnTargetAngle, "GreenHold.keepLastAngle");
			return;
		}

		float centerAngle = Mathf.Atan2(toLook.x, toLook.z) * Mathf.Rad2Deg;
		ApplyLocomotionFacingOverride(centerAngle, "GreenHold.lookCenter");
	}

	private void ClearArrowPriorityState()
	{
		m_ArrowPriorityPhase = ArrowPriorityPhase.None;
		m_ArrowHoldBoundToRoute = false;
		m_ArrowTurnScanRequested = false;
		m_YellowDeferredActive = false;
		m_YellowArrowWorldPos = default;
		m_YellowArrowAngle = 0f;
		m_ActiveArrowPriorityMode = FacingArrowMode.TurnOverDistance;
	}

	/// <summary>
	/// Полный сброс BlueHold/GreenHold/Turning/YellowReturning и связанного manual facing override.
	/// </summary>
	private void ResetActiveArrowFacingHold(bool _clearYellowTargetMemory = true)
	{
		m_DeferredAdvanceAfterArrowTurn = false;
		m_YellowBodyFacingHold = false;
		ClearArrowPriorityState();
		if (_clearYellowTargetMemory)
			ClearOldTargetAngle("reset.hold");
		m_FacingTurnMode = FacingArrowMode.TurnOverDistance;
		m_FacingRotateVelocity = 0f;
		m_FacingSuppressedReady = false;
		m_FacingAutoRestoreReady = false;
		m_HasWantedFacing = false;
		ClearPendingFacingTurnReached();
		ClearFacingIndicator();
		ClearFacingOverride();
	}

	private void ClearOldTargetAngle(string _reason = null)
	{
		if (!m_HasOldTargetAngle)
			return;

		m_HasOldTargetAngle = false;
		m_OldTargetAngle = 0f;
	}

	private bool IsArrowPriorityBlockingReactivation()
	{
		return m_ArrowPriorityPhase == ArrowPriorityPhase.Turning ||
		       m_ArrowPriorityPhase == ArrowPriorityPhase.BlueHold ||
		       m_ArrowPriorityPhase == ArrowPriorityPhase.GreenHold ||
		       m_ArrowPriorityPhase == ArrowPriorityPhase.YellowReturning;
	}

	private bool HasActiveArrowPriorityHold()
	{
		if (IsArrowPriorityBlockingReactivation())
			return true;

		if (m_YellowDeferredActive)
			return true;

		if (m_PersistentFacingIndicator.HasValue)
		{
			FacingArrowMode mode = m_PersistentFacingIndicator.Value.Mode;
			if (mode == FacingArrowMode.HoldToEnd || mode == FacingArrowMode.LookAtPoint)
				return true;
		}

		return false;
	}

	private void ResetArrowHoldForNewRouteArrow(string _reason)
	{
		if (!HasActiveArrowPriorityHold())
			return;

		ResetActiveArrowFacingHold();
	}

	private float GetArrowCenterAngle()
	{
		if (m_FacingTurnMode == FacingArrowMode.LookAtPoint)
		{
			Vector3 toLook = m_FacingLookPoint - transform.position;
			toLook.y = 0f;
			if (toLook.sqrMagnitude > 0.01f)
				return Mathf.Atan2(toLook.x, toLook.z) * Mathf.Rad2Deg;
			return m_FacingTurnTargetAngle;
		}

		return m_FacingTurnTargetAngle;
	}

	private bool IsFacingAngleReached(float _targetBarrelYaw)
	{
		if (m_UnitEquipment == null)
			m_UnitEquipment = GetComponent<UnitEquipment>();
		if (m_ReadyHands == null)
			m_ReadyHands = GetComponent<UnitWeaponReadyHandsLayer>();

		return UnitHorizontalFacingUtility.IsBarrelYawReached(
			transform,
			m_UnitEquipment,
			m_ReadyHands,
			_targetBarrelYaw,
			c_ArrowFullTurnThresholdDegrees);
	}

	private UnitVision ResolveCachedVision()
	{
		if (m_CachedVision == null)
			m_CachedVision = GetComponent<UnitVision>();
		return m_CachedVision;
	}

	private TargetSelector ResolveCachedTargetSelector()
	{
		if (m_CachedTargetSelector == null)
			m_CachedTargetSelector = GetComponent<TargetSelector>();
		return m_CachedTargetSelector;
	}

	private bool IsNearYellowArrowPosition()
	{
		float dx = transform.position.x - m_YellowArrowWorldPos.x;
		float dz = transform.position.z - m_YellowArrowWorldPos.z;
		return dx * dx + dz * dz <= c_YellowArrowMaxWanderDistance * c_YellowArrowMaxWanderDistance;
	}

	private void ClearFacingTurn(bool _preserveHeadingOnArrival = false)
	{
		ArrowPriorityPhase phase = m_ArrowPriorityPhase;
		FacingArrowMode turnMode = m_FacingTurnMode;
		float targetAngle = m_FacingTurnTargetAngle;

		m_FacingTurnMode = FacingArrowMode.TurnOverDistance;

		if (phase == ArrowPriorityPhase.BlueHold ||
		    phase == ArrowPriorityPhase.GreenHold ||
		    phase == ArrowPriorityPhase.Turning ||
		    phase == ArrowPriorityPhase.YellowReturning)
		{
			if (turnMode == FacingArrowMode.LookAtPoint)
			{
				Vector3 toLook = m_FacingLookPoint - transform.position;
				toLook.y = 0f;
				if (toLook.sqrMagnitude > 0.01f)
				{
					float angle = Mathf.Atan2(toLook.x, toLook.z) * Mathf.Rad2Deg;
					ApplyLocomotionFacingOverride(angle, "FacingTurn.priorityPreserve");
				}
			}
			else
			{
				ApplyLocomotionFacingOverride(targetAngle, "FacingTurn.priorityPreserve");
			}

			return;
		}

		if (_preserveHeadingOnArrival)
			ApplyLocomotionFacingOverride(targetAngle, "FacingTurn.arrivalPreserve");
		else
			ClearFacingOverride();
		m_HasWantedFacing = false;
		m_FacingRotateVelocity = 0f;
		m_FacingSuppressedReady = false;
		m_FacingAutoRestoreReady = false;
	}

	private float GetEffectiveRotateSpeed()
	{
		if (m_ClickToMove != null)
			return m_ClickToMove.RotateSpeed;
		if (m_LocomotionDriver != null)
			return m_LocomotionDriver.RotateSpeed;
		return 6f;
	}

	private void ApplyLocomotionFacingOverride(float _angle, string _reason)
	{
		// _angle — world yaw линии огня (ствол) в high ready; компенсация корня в locomotion driver.
		if (m_ClickToMove != null)
			m_ClickToMove.OverrideFacingAngle = _angle;
		if (m_LocomotionDriver != null)
			m_LocomotionDriver.OverrideFacingAngle = _angle;
	}

	private bool HasActiveLocomotionMovement()
	{
		if (m_HasActiveDestination)
			return true;

		if (IsExecutingMoveOrder())
			return true;

		NavMeshAgent agent = GetComponent<NavMeshAgent>();
		if (agent != null && agent.enabled)
		{
			Vector3 velocity = agent.velocity;
			velocity.y = 0f;
			if (velocity.sqrMagnitude > 0.01f)
				return true;
		}

		return false;
	}

	private static bool HasReadyForcingFacingArrow(List<FacingArrow> _arrows)
	{
		if (_arrows == null)
			return false;

		for (int i = 0; i < _arrows.Count; i++)
		{
			if (_arrows[i].ForceReadyOnActivation)
				return true;
		}

		return false;
	}

	private bool ShouldPersistFacingTurnAcrossQueuedCommand()
	{
		return m_ArrowPriorityPhase == ArrowPriorityPhase.BlueHold ||
		       m_ArrowPriorityPhase == ArrowPriorityPhase.GreenHold;
	}

	private bool ShouldClearFacingOnLegArrival()
	{
		if (m_IsRotatingToFacing)
			return false;

		if (m_ArrowPriorityPhase == ArrowPriorityPhase.BlueHold ||
		    m_ArrowPriorityPhase == ArrowPriorityPhase.GreenHold ||
		    m_ArrowPriorityPhase == ArrowPriorityPhase.Turning ||
		    m_ArrowPriorityPhase == ArrowPriorityPhase.YellowReturning)
			return false;

		return m_HasWantedFacing;
	}

	private void MarkFacingArrowsDirty()
	{
		m_FacingArrowsDirty = true;
		m_PresentationDirty.MarkFacingArrows();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		m_FacingArrowMissReportedKeys.Clear();
		m_FacingArrowVisualDriftReportedKeys.Clear();
#endif
	}

	private void SyncFacingArrows()
	{
		if (!m_FacingArrowsDirty)
			return;
		m_FacingArrowsDirty = false;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		int activeCount = m_ActiveFacingArrows != null ? m_ActiveFacingArrows.Count : 0;
		int queuedCount = 0;
		for (int commandIndex = 0; commandIndex < m_CommandQueue.Count; commandIndex++)
		{
			if (m_CommandQueue[commandIndex].FacingArrows != null)
				queuedCount += m_CommandQueue[commandIndex].FacingArrows.Count;
		}
#endif

		for (int i = 0; i < m_FacingArrowVisuals.Count; i++)
		{
			if (m_FacingArrowVisuals[i].Line != null)
				Destroy(m_FacingArrowVisuals[i].Line.gameObject);
		}
		m_FacingArrowVisuals.Clear();

		if (m_ActiveFacingArrows != null)
		{
			for (int i = 0; i < m_ActiveFacingArrows.Count; i++)
				CreateFacingArrowVisual(_isActiveSegment: true, _commandIndex: 0, _arrowIndex: i);
		}

		for (int commandIndex = 0; commandIndex < m_CommandQueue.Count; commandIndex++)
		{
			if (m_CommandQueue[commandIndex].FacingArrows == null)
				continue;

			for (int arrowIndex = 0; arrowIndex < m_CommandQueue[commandIndex].FacingArrows.Count; arrowIndex++)
				CreateFacingArrowVisual(_isActiveSegment: false, commandIndex, arrowIndex);
		}

		if (m_PersistentFacingIndicator.HasValue)
		{
			CreatePersistentFacingArrowVisual(m_PersistentFacingIndicator.Value, m_PersistentFacingIndicatorColor);
		}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		if (FacingArrowDebug.VisualSyncOutputActive &&
		    (activeCount > 0 || queuedCount > 0 || m_PersistentFacingIndicator.HasValue))
		{
			FacingArrowDebug.Log(
				this,
				$"VISUAL_SYNC rebuilt active={activeCount} queued={queuedCount} wp={m_Waypoints.Count} " +
				$"hasDest={m_HasActiveDestination} legStart={FormatRoutePoint(m_ActiveRouteSegmentStart)}");
		}
#endif

		RefreshRouteMaintenanceRegistration();
	}

	public static void GetFacingArrowShaftEndpoints(
		Vector3 _anchor,
		float _angle,
		FacingArrowMode _mode,
		Vector3 _lookPoint,
		bool _hasLookPoint,
		out Vector3 _shaftStart,
		out Vector3 _shaftEnd)
	{
		if (_mode == FacingArrowMode.LookAtPoint && _hasLookPoint)
		{
			Vector3 toLook = _lookPoint - _anchor;
			toLook.y = 0f;
			if (toLook.sqrMagnitude > 0.0001f)
			{
				Vector3 dirToLook = toLook.normalized;
				_shaftStart = _anchor + dirToLook * c_FacingArrowShaftStartOffset + s_FacingArrowYOffset;
			}
			else
				_shaftStart = _anchor + s_FacingArrowYOffset;

			_shaftEnd = _lookPoint + s_FacingArrowYOffset;
			return;
		}

		Vector3 dir = Quaternion.Euler(0f, _angle, 0f) * Vector3.forward;
		_shaftStart = _anchor + dir * c_FacingArrowShaftStartOffset + s_FacingArrowYOffset;
		_shaftEnd = _anchor + dir * c_FacingArrowFixedLength + s_FacingArrowYOffset;
	}

	private void CreateFacingArrowVisual(bool _isActiveSegment, int _commandIndex, int _arrowIndex)
	{
		if (s_PathLineMaterial == null)
			return;
		if (!TryGetFacingArrow(_isActiveSegment, _commandIndex, _arrowIndex, out FacingArrow arrow))
			return;

		Vector3 anchor = ResolveFacingArrowAnchor(arrow, _isActiveSegment);
		Vector3 lookPoint = arrow.HasLookPoint ? ResolveFacingArrowLookPoint(arrow, _isActiveSegment) : Vector3.zero;
		Color arrowColor = GetFacingArrowColor(arrow.Mode);
		GetFacingArrowShaftEndpoints(
			anchor,
			arrow.Angle,
			arrow.Mode,
			lookPoint,
			arrow.HasLookPoint,
			out Vector3 shaftStart,
			out Vector3 shaftEnd);

		GameObject go = new GameObject("FacingArrow");
		go.transform.SetParent(transform, false);
		LineRenderer lr = go.AddComponent<LineRenderer>();
		lr.positionCount = 2;
		lr.startWidth = 0.02f;
		lr.endWidth = 0.02f;
		lr.sharedMaterial = s_PathLineMaterial;
		lr.startColor = arrowColor;
		lr.endColor = arrowColor;
		lr.enabled = m_IsSelected;
		lr.SetPosition(0, shaftStart);
		lr.SetPosition(1, shaftEnd);

		m_FacingArrowVisuals.Add(new FacingArrowVisualSource
		{
			Line = lr,
			IsActiveSegment = _isActiveSegment,
			CommandIndex = _commandIndex,
			ArrowIndex = _arrowIndex,
		});
	}
	private void CreatePersistentFacingArrowVisual(FacingArrow _arrow, Color _color)
	{
		if (s_PathLineMaterial == null)
			return;

		Vector3 anchor = transform.position;
		Vector3 lookPoint = _arrow.HasLookPoint
			? ResolveFacingArrowLookPoint(_arrow, _isActiveSegment: false)
			: Vector3.zero;
		GetFacingArrowShaftEndpoints(
			anchor,
			_arrow.Angle,
			_arrow.Mode,
			lookPoint,
			_arrow.HasLookPoint,
			out Vector3 shaftStart,
			out Vector3 shaftEnd);

		GameObject go = new GameObject("FacingArrow.Persistent");
		go.transform.SetParent(transform, false);
		LineRenderer lr = go.AddComponent<LineRenderer>();
		lr.positionCount = 2;
		lr.startWidth = 0.02f;
		lr.endWidth = 0.02f;
		lr.sharedMaterial = s_PathLineMaterial;
		lr.startColor = _color;
		lr.endColor = _color;
		lr.enabled = m_IsSelected;
		lr.SetPosition(0, shaftStart);
		lr.SetPosition(1, shaftEnd);

		m_FacingArrowVisuals.Add(new FacingArrowVisualSource
		{
			Line = lr,
			IsActiveSegment = false,
			CommandIndex = -1,
			ArrowIndex = -1,
		});
	}

	private static Color GetFacingArrowColor(FacingArrowMode _mode)
	{
		return _mode switch
		{
			FacingArrowMode.HoldToEnd => s_FacingArrowHoldColor,
			FacingArrowMode.LookAtPoint => s_FacingArrowLookColor,
			_ => s_FacingArrowColor,
		};
	}

	private void UpdateFacingArrows()
	{
		for (int i = 0; i < m_FacingArrowVisuals.Count; i++)
		{
			FacingArrowVisualSource source = m_FacingArrowVisuals[i];
			LineRenderer line = source.Line;
			if (line == null)
				continue;

			if (source.CommandIndex < 0 && m_PersistentFacingIndicator.HasValue)
			{
				line.enabled = m_IsSelected;
				FacingArrow pa = m_PersistentFacingIndicator.Value;
				Vector3 paAnchor = transform.position;
				Vector3 paLook = pa.HasLookPoint
					? (m_ArrowPriorityPhase == ArrowPriorityPhase.GreenHold
						? m_FacingLookPoint
						: ResolveFacingArrowLookPoint(pa, _isActiveSegment: false))
					: Vector3.zero;
				GetFacingArrowShaftEndpoints(
					paAnchor,
					pa.Angle,
					pa.Mode,
					paLook,
					pa.HasLookPoint,
					out Vector3 paShaftStart,
					out Vector3 paShaftEnd);
				line.startColor = m_PersistentFacingIndicatorColor;
				line.endColor = m_PersistentFacingIndicatorColor;
				line.SetPosition(0, paShaftStart);
				line.SetPosition(1, paShaftEnd);
				continue;
			}

			if (!TryGetFacingArrow(source.IsActiveSegment, source.CommandIndex, source.ArrowIndex, out FacingArrow arrow))
				continue;

			line.enabled = m_IsSelected;

			Vector3 anchor = ResolveFacingArrowAnchor(arrow, source.IsActiveSegment);
			Vector3 lookPoint = arrow.HasLookPoint ? ResolveFacingArrowLookPoint(arrow, source.IsActiveSegment) : Vector3.zero;
			GetFacingArrowShaftEndpoints(
				anchor,
				arrow.Angle,
				arrow.Mode,
				lookPoint,
				arrow.HasLookPoint,
				out Vector3 shaftStart,
				out Vector3 shaftEnd);
			line.SetPosition(0, shaftStart);
			line.SetPosition(1, shaftEnd);
		}
	}

	private void ClearFacingArrows()
	{
		for (int i = 0; i < m_FacingArrowVisuals.Count; i++)
		{
			if (m_FacingArrowVisuals[i].Line != null)
				Destroy(m_FacingArrowVisuals[i].Line.gameObject);
		}
		m_FacingArrowVisuals.Clear();
		m_FacingArrowsDirty = false;
	}

	private bool HasManualRouteFacingActive()
	{
		if (HasNonArrivalFacingArrows(m_ActiveFacingArrows))
			return true;
		if (m_HasWantedFacing)
			return true;
		return false;
	}

	private static bool HasNonArrivalFacingArrows(List<FacingArrow> _arrows)
	{
		if (_arrows == null)
			return false;

		for (int i = 0; i < _arrows.Count; i++)
		{
			if (_arrows[i].Mode != FacingArrowMode.TurnOnArrival)
				return true;
		}

		return false;
	}

	private bool IsPhysicallyMoving()
	{
		NavMeshAgent agent = GetComponent<NavMeshAgent>();
		if (agent != null && agent.enabled && agent.isOnNavMesh)
		{
			Vector3 velocity = new Vector3(agent.velocity.x, 0f, agent.velocity.z);
			if (velocity.sqrMagnitude > 0.01f)
				return true;
		}

		return false;
	}

	private void ScheduleRtsCommand(Action _command, float _groupStaggerDelaySeconds = 0f, bool _immediate = false)
	{
		if (_command == null)
			return;

		m_PendingCommandVersion++;
		int version = m_PendingCommandVersion;

		if (m_PendingCommandCoroutine != null)
			StopCoroutine(m_PendingCommandCoroutine);

		if (_immediate)
		{
			m_PendingCommandCoroutine = null;
			_command();
			return;
		}

		float totalDelay = ResolveCommandReactionDelaySeconds() + Mathf.Max(0f, _groupStaggerDelaySeconds);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		if (totalDelay > 0f)
		{
			LogRouteDebugEvent($"CMD_SCHEDULED delay={totalDelay:F2}s version={version}");
		}
#endif
		if (totalDelay <= 0f)
		{
			m_PendingCommandCoroutine = null;
			_command();
			return;
		}

		m_PendingCommandCoroutine = StartCoroutine(ExecutePendingRtsCommandRoutine(version, totalDelay, _command));
		RefreshRouteMaintenanceRegistration();
	}

	private float ResolveCommandReactionDelaySeconds()
	{
		if (m_CombatStats == null)
			m_CombatStats = GetComponent<UnitCombatStats>();

		return m_CombatStats != null ? m_CombatStats.GetReactionDelaySeconds() : 0.35f;
	}

	private IEnumerator ExecutePendingRtsCommandRoutine(int _version, float _delaySeconds, Action _command)
	{
		yield return new WaitForSecondsRealtime(_delaySeconds);

		if (_version != m_PendingCommandVersion)
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteDebugEvent($"CMD_CANCELLED staleVersion={_version} current={m_PendingCommandVersion}");
#endif
			yield break;
		}

		m_PendingCommandCoroutine = null;
		_command?.Invoke();
	}

	private void CancelPendingCommand()
	{
		m_PendingCommandVersion++;
		if (m_PendingCommandCoroutine == null)
			return;

		StopCoroutine(m_PendingCommandCoroutine);
		m_PendingCommandCoroutine = null;
		RefreshRouteMaintenanceRegistration();
	}

	private void EnsureSelectionNameLabel()
	{
		if (m_SelectionNameLabelRoot == null)
		{
			m_SelectionNameLabelRoot = new GameObject("SelectionNameLabel", typeof(RectTransform));
			RectTransform rt = m_SelectionNameLabelRoot.GetComponent<RectTransform>();
			rt.SetParent(transform, false);
			rt.sizeDelta = new Vector2(2f, 0.5f);

			Canvas canvas = m_SelectionNameLabelRoot.AddComponent<Canvas>();
			canvas.renderMode = RenderMode.WorldSpace;
			canvas.sortingOrder = 31500;
		}

		if (m_SelectionNameLabelRoot.TryGetComponent(out UnityEngine.UI.GraphicRaycaster legacyRaycaster))
			Destroy(legacyRaycaster);

		if (m_SelectionNameText == null)
		{
			GameObject textGo = new GameObject("NameText", typeof(RectTransform));
			RectTransform textRt = textGo.GetComponent<RectTransform>();
			textRt.SetParent(m_SelectionNameLabelRoot.transform, false);
			textRt.anchorMin = Vector2.zero;
			textRt.anchorMax = Vector2.one;
			textRt.offsetMin = Vector2.zero;
			textRt.offsetMax = Vector2.zero;

			m_SelectionNameText = textGo.AddComponent<TextMeshProUGUI>();
			m_SelectionNameText.raycastTarget = false;
			m_SelectionNameText.fontSize = 0.15f;
			m_SelectionNameText.alignment = TextAlignmentOptions.Center;
			m_SelectionNameText.color = Color.white;
			m_SelectionNameText.outlineWidth = 0.35f;
			m_SelectionNameText.outlineColor = Color.black;
			m_SelectionNameText.fontStyle = FontStyles.Bold;
		}
		else
		{
			m_SelectionNameText.raycastTarget = false;
		}
	}

	private void RefreshSelectionNameLabel()
	{
		if (m_SelectionNameText == null)
			return;

		if (m_RosterDisplay == null)
			m_RosterDisplay = UnitRosterDisplayState.GetOrCreate(gameObject);

		m_SelectionNameText.text = m_RosterDisplay != null ? m_RosterDisplay.FullName : gameObject.name;
	}

	private void UpdateSelectionLabelBillboard()
	{
		if (m_SelectionNameLabelRoot == null || !m_SelectionNameLabelRoot.activeSelf)
			return;

		if (m_CachedCameraTransform == null)
		{
			Camera cam = Camera.main;
			if (cam != null)
				m_CachedCameraTransform = cam.transform;
			else
				return;
		}

		Transform labelTransform = m_SelectionNameLabelRoot.transform;
		Vector3 worldPos = transform.position + Vector3.up * m_SelectionLabelHeight;
		labelTransform.position = worldPos;
		labelTransform.rotation = m_CachedCameraTransform.rotation;
	}

	private void ApplyAnimatorSpeedVariation()
	{
		if (m_Animator == null)
			return;

		float playbackSync = 1f;
		if (m_LocomotionDriver != null)
			playbackSync = m_LocomotionDriver.AnimatorPlaybackSpeedMultiplier;
		else if (m_ClickToMove != null)
			playbackSync = m_ClickToMove.AnimatorPlaybackSpeedMultiplier;

		m_Animator.speed = IsExecutingMoveOrder()
			? m_RuntimeMoveAnimatorSpeed * playbackSync
			: 1f;
	}

	private bool IsExecutingMoveOrder()
	{
		if (m_LocomotionDriver != null)
			return m_LocomotionDriver.HasMoveIntent;
		if (m_ClickToMove != null)
			return m_ClickToMove.HasMoveIntent;

		return false;
	}

	private void ResetAnimatorSpeed()
	{
		if (m_Animator != null)
			m_Animator.speed = 1f;
	}

	#region Route Corner Smoothing
	private UnitClickToMove.MoveTier ResolveMoveTierForWaypointInsert(int _segmentIndex)
	{
		if (m_HasActiveDestination)
		{
			if (_segmentIndex == 0)
				return m_ActiveMoveTier;

			int previousQueueIndex = _segmentIndex - 2;
			if (previousQueueIndex >= 0 && previousQueueIndex < m_CommandQueue.Count)
				return m_CommandQueue[previousQueueIndex].MoveTier;

			int queueIndex = _segmentIndex - 1;
			if (queueIndex >= 0 && queueIndex < m_CommandQueue.Count)
				return m_CommandQueue[queueIndex].MoveTier;
		}
		else if (_segmentIndex > 0 && _segmentIndex - 1 < m_CommandQueue.Count)
		{
			return m_CommandQueue[_segmentIndex - 1].MoveTier;
		}
		else if (_segmentIndex < m_CommandQueue.Count)
		{
			return m_CommandQueue[_segmentIndex].MoveTier;
		}

		return UnitClickToMove.MoveTier.Walk;
	}

	private void SyncCommandDestinationForWaypointIndex(int _waypointIndex, Vector3 _destination)
	{
		if (m_HasActiveDestination)
		{
			if (_waypointIndex == 0)
				return;

			int queueIndex = _waypointIndex - 1;
			if (queueIndex < 0 || queueIndex >= m_CommandQueue.Count)
				return;

			QueuedCommand cmd = m_CommandQueue[queueIndex];
			cmd.Destination = _destination;
			m_CommandQueue[queueIndex] = cmd;
			return;
		}

		if (_waypointIndex < 0 || _waypointIndex >= m_CommandQueue.Count)
			return;

		QueuedCommand queuedCommand = m_CommandQueue[_waypointIndex];
		queuedCommand.Destination = _destination;
		m_CommandQueue[_waypointIndex] = queuedCommand;
	}

	private static int NormalizeWaitGroup(int _waitGroup)
	{
		if (_waitGroup < 1)
			return 0;
		if (_waitGroup > 3)
			return 3;
		return _waitGroup;
	}

	private Vector3 ComputeAutoWaitHoldWorldPosition(int _commandIndex)
	{
		if (_commandIndex <= 0 && !m_HasActiveDestination)
			return transform.position;

		int holdWaypointIndex = m_HasActiveDestination ? _commandIndex : _commandIndex - 1;
		if (holdWaypointIndex >= 0 && holdWaypointIndex < m_Waypoints.Count)
			return m_Waypoints[holdWaypointIndex];

		return transform.position;
	}

	private void AssignWaitMetadata(
		ref QueuedCommand _command,
		int _waitGroup,
		bool _iconAtWaypoint,
		bool _preserveIconPlacement = false)
	{
		int normalizedGroup = NormalizeWaitGroup(_waitGroup);
		_command.WaitGroup = normalizedGroup;
		if (normalizedGroup < 1)
		{
			_command.WaitIconAtWaypoint = false;
			_command.HasWaitRouteBinding = false;
			return;
		}

		if (!_preserveIconPlacement)
			_command.WaitIconAtWaypoint = _iconAtWaypoint;
	}

	private void ClearRouteWaitState(string _reason = "unspecified")
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		if (m_IsWaitingAtRouteGate || m_ActiveWaitGroup >= 1 || m_ActiveDestinationWaitGroup >= 1)
		{
			LogRouteWaitEvent(
				$"WAIT_CLEAR reason={_reason} wasGate={m_IsWaitingAtRouteGate} " +
				$"wg={m_ActiveWaitGroup} arriveWait={m_ActiveDestinationWaitGroup}");
		}
#endif
		bool wasWaiting = m_IsWaitingAtRouteGate;
		m_ActiveWaitGroup = 0;
		m_IsWaitingAtRouteGate = false;
		m_ActiveDestinationWaitGroup = 0;
		m_ActiveDestinationWaitHasRouteBinding = false;
		if (wasWaiting)
			ResumeAgentAfterRouteGate("waitCleared:" + _reason);
		else
			ResumeAgentAfterRouteGate(_reason);
		NotifyRouteLifecycleChanged();
	}

	private bool TryGetWaitGroupForWaypoint(int _waypointIndex, out int _waitGroup)
	{
		_waitGroup = 0;

		if (_waypointIndex < 0)
		{
			if (!m_IsWaitingAtRouteGate || m_ActiveWaitGroup < 1)
				return false;
			_waitGroup = m_ActiveWaitGroup;
			return true;
		}

		if (_waypointIndex >= m_Waypoints.Count)
			return false;

		if (m_HasActiveDestination && _waypointIndex == 0)
		{
			_waitGroup = m_ActiveDestinationWaitGroup;
			return _waitGroup >= 1;
		}

		int commandIndex = m_HasActiveDestination ? _waypointIndex - 1 : _waypointIndex;
		if (commandIndex < 0 || commandIndex >= m_CommandQueue.Count)
			return false;

		_waitGroup = m_CommandQueue[commandIndex].WaitGroup;
		return _waitGroup >= 1;
	}

	public bool TrySetWaitGroupForWaypoint(
		int _waypointIndex,
		int _waitGroup,
		bool _preserveWaitHoldPosition = false,
		bool _manualPlacement = true)
	{
		if (_waypointIndex < 0 || _waypointIndex >= m_Waypoints.Count)
			return false;

		int normalizedGroup = NormalizeWaitGroup(_waitGroup);

		if (m_HasActiveDestination && _waypointIndex == 0)
		{
			m_ActiveDestinationWaitGroup = normalizedGroup;
			m_ActiveDestinationWaitHasRouteBinding = normalizedGroup >= 1;
			m_ActiveDestinationWaitSegmentIndex = 0;
			m_ActiveDestinationWaitSegmentT = 1f;
			MarkFacingArrowsDirty();
			return true;
		}

		int commandIndex = m_HasActiveDestination ? _waypointIndex - 1 : _waypointIndex;
		if (commandIndex < 0 || commandIndex >= m_CommandQueue.Count)
			return false;

		QueuedCommand cmd = m_CommandQueue[commandIndex];
		AssignWaitMetadata(
			ref cmd,
			normalizedGroup,
			_iconAtWaypoint: _manualPlacement,
			_preserveIconPlacement: _preserveWaitHoldPosition);
		if (normalizedGroup >= 1 && !_preserveWaitHoldPosition)
			BindWaitHoldToRoute(ref cmd, commandIndex);
		m_CommandQueue[commandIndex] = cmd;

		return true;
	}

	private void TryAdvanceRouteQueue(string _reason = "unspecified")
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		float advanceDistance = m_Waypoints.Count > 0
			? PlanarDistance(transform.position, m_Waypoints[0])
			: -1f;
		MovementTrace.Log(
			this,
			UnitActionLog.RouteAdvance,
			$"LEG_ADVANCE reason={_reason} dist={advanceDistance:F2} " +
			$"wp={FormatRoutePoint(m_Waypoints.Count > 0 ? m_Waypoints[0] : transform.position)} " +
			$"activeArrows={m_ActiveFacingArrows?.Count ?? 0} {BuildRouteDebugSnapshot()}",
			_timeline: true);
		LogRouteDebugEvent($"ADVANCE_QUEUE reason={_reason} {BuildRouteDebugSnapshot()}");
#endif
		// Early-advance can skip the last meters of a leg — flush orders already passed on seg 0.
		FlushPassedRouteOrdersBeforeSegmentAdvance();
		// Reach-gate handles mid-segment orders; on segment advance only remap bindings.
		ShiftRouteOrdersAfterWaypointRemoved(0);

		int arrivalWaitGroup = m_ActiveDestinationWaitGroup;
		Vector3 arrivalWaitIconPos = ResolveActiveDestinationWaitIconWorldPosition();
		bool waitAtSegmentEnd = arrivalWaitGroup >= 1 &&
		                        (!m_ActiveDestinationWaitHasRouteBinding ||
		                         IsWaitBindingAtSegmentEnd(m_ActiveDestinationWaitSegmentT));

		m_ActiveDestinationWaitGroup = 0;
		m_ActiveDestinationWaitHasRouteBinding = false;

		if (m_Waypoints.Count > 0)
		{
			DropUnactivatedActiveFacingArrows("legAdvance");
			ShiftFacingArrowSegmentsAfterWaypointRemoved(0);
			ShiftWaitHoldSegmentsAfterWaypointRemoved(0);
			m_Waypoints.RemoveAt(0);
		}

		// Rebind while the completed leg is still marked active and uses stale legStart.
		m_HasActiveDestination = false;
		RebindFacingArrowsAfterRouteTopologyChange();
		RebuildPathLine();
		ClearSmoothingArcState();

		if (arrivalWaitGroup >= 1 && waitAtSegmentEnd)
		{
			EnterWaitAfterArrival(arrivalWaitGroup, arrivalWaitIconPos);
			NotifyRouteLifecycleChanged();
			return;
		}

		TryStartNextQueuedCommand();
		NotifyRouteLifecycleChanged();
	}

	/// <summary>
	/// Applies route orders on the completed active leg that the unit has already marched past
	/// (common with early-advance look-ahead skipping the final reach radius).
	/// </summary>
	private void FlushPassedRouteOrdersBeforeSegmentAdvance()
	{
		if (!m_HasActiveDestination || m_Waypoints.Count == 0)
			return;

		Vector3 unitPos = transform.position;
		if (!TryGetRouteSegmentProgressForUnit(0, unitPos, out float unitT))
			unitT = 1f;

		const float passedSlack = 0.02f;

		for (int i = m_LocomotionOrders.Count - 1; i >= 0; i--)
		{
			LocomotionRouteOrder order = m_LocomotionOrders[i];
			if (order.RouteSegmentIndex != 0)
				continue;
			if (unitT + passedSlack < order.RouteSegmentT &&
			    !HasReachedRouteOrderAnchor(unitPos, order.WaypointPosition))
				continue;

			m_LocomotionOrders.RemoveAt(i);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteOrderEvent(
				$"ORDER_EXEC locomotion reason=flushPassedAdvance tier={order.MoveTier} stance={order.Stance} " +
				$"anchor={FormatRoutePointSafe(order.WaypointPosition)} unitT={unitT:F3} orderT={order.RouteSegmentT:F3}");
#endif
			ApplyLocomotionRouteOrder(order);
		}
	}

	/// <summary>
	/// When an order would fall off the completed leg, keep it if its anchor clearly belongs
	/// to the next remaining leg (mis-indexed / early-advance edge), otherwise drop.
	/// </summary>
	private bool TrySalvageOrderOntoNextLeg(Vector3 _anchorWorld, ref int _segmentIndex)
	{
		if (_segmentIndex >= 0)
			return false;
		if (m_Waypoints.Count < 2)
			return false;

		Vector3 completedDest = m_Waypoints[0];
		Vector3 nextDest = m_Waypoints[1];
		float tOnNext = ComputeRouteSegmentT(_anchorWorld, completedDest, nextDest);
		if (tOnNext < -0.05f || tOnNext > 1.05f)
			return false;

		float distToNextSeg = DistancePointToSegmentXZ(_anchorWorld, completedDest, nextDest);
		Vector3 legStart = ResolveRouteSegmentStartForPolyline(_useCurrentUnitPositionForActiveLeg: true);
		float distToCompletedSeg = DistancePointToSegmentXZ(_anchorWorld, legStart, completedDest);

		// Anchor is on / nearer the upcoming leg — keep as new active segment 0.
		if (distToNextSeg > distToCompletedSeg + 0.35f)
			return false;

		_segmentIndex = 0;
		return true;
	}

	private static float DistancePointToSegmentXZ(Vector3 _point, Vector3 _segA, Vector3 _segB)
	{
		Vector2 p = new Vector2(_point.x, _point.z);
		Vector2 a = new Vector2(_segA.x, _segA.z);
		Vector2 b = new Vector2(_segB.x, _segB.z);
		Vector2 ab = b - a;
		float abSqr = ab.sqrMagnitude;
		if (abSqr < 0.0001f)
			return Vector2.Distance(p, a);

		float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / abSqr);
		Vector2 closest = a + ab * t;
		return Vector2.Distance(p, closest);
	}

	private void ShiftGrenadeOrdersAfterWaypointRemoved()
	{
		for (int i = m_GrenadeOrders.Count - 1; i >= 0; i--)
		{
			GrenadeRouteOrder order = m_GrenadeOrders[i];
			int prevSeg = order.RouteWaypointIndex;
			order.RouteWaypointIndex--;
			if (order.RouteWaypointIndex < 0)
			{
				int salvageIndex = order.RouteWaypointIndex;
				if (TrySalvageOrderOntoNextLeg(order.WaypointPosition, ref salvageIndex))
				{
					order.RouteWaypointIndex = salvageIndex;
					m_GrenadeOrders[i] = order;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
					LogRouteOrderEvent(
						$"ORDER_SALVAGE grenade reason=nextLegAnchor prevSeg={prevSeg} " +
						$"anchor={FormatRoutePointSafe(order.WaypointPosition)}");
#endif
					continue;
				}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
				LogRouteOrderEvent(
					$"ORDER_DROPPED grenade reason=segmentAdvanceMissed prevSeg={prevSeg} " +
					$"anchor={FormatRoutePointSafe(order.WaypointPosition)}");
#endif
				m_GrenadeOrders.RemoveAt(i);
			}
			else
				m_GrenadeOrders[i] = order;
		}
	}

	private void ShiftFacingArrowSegmentsAfterWaypointRemoved(int _removedWaypointIndex)
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		int remappedCount = 0;
#endif
		if (m_ActiveFacingArrows != null)
		{
			for (int i = 0; i < m_ActiveFacingArrows.Count; i++)
			{
				FacingArrow before = m_ActiveFacingArrows[i];
				m_ActiveFacingArrows[i] = RemapFacingArrowSegmentForRemove(before, _removedWaypointIndex);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
				if (before.RouteSegmentIndex != m_ActiveFacingArrows[i].RouteSegmentIndex)
				{
					remappedCount++;
					MovementTrace.Log(
						this,
						UnitActionLog.RouteArrow,
						$"ARROW_REMAP remove removedWaypoint={_removedWaypointIndex} arrowId={before.ArrowId} " +
						$"seg {before.RouteSegmentIndex}->{m_ActiveFacingArrows[i].RouteSegmentIndex} " +
						$"t {before.RouteSegmentT:F3}->{m_ActiveFacingArrows[i].RouteSegmentT:F3} " +
						$"anchor={FormatRoutePoint(before.AnchorWorld)}");
				}
#endif
			}
		}

		for (int commandIndex = 0; commandIndex < m_CommandQueue.Count; commandIndex++)
		{
			QueuedCommand cmd = m_CommandQueue[commandIndex];
			if (cmd.FacingArrows == null)
				continue;

			for (int arrowIndex = 0; arrowIndex < cmd.FacingArrows.Count; arrowIndex++)
			{
				FacingArrow before = cmd.FacingArrows[arrowIndex];
				cmd.FacingArrows[arrowIndex] = RemapFacingArrowSegmentForRemove(before, _removedWaypointIndex);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
				if (before.RouteSegmentIndex != cmd.FacingArrows[arrowIndex].RouteSegmentIndex)
				{
					remappedCount++;
					MovementTrace.Log(
						this,
						UnitActionLog.RouteArrow,
						$"ARROW_REMAP remove removedWaypoint={_removedWaypointIndex} arrowId={before.ArrowId} " +
						$"cmd={cmd.CommandId} seg {before.RouteSegmentIndex}->{cmd.FacingArrows[arrowIndex].RouteSegmentIndex} " +
						$"t {before.RouteSegmentT:F3}->{cmd.FacingArrows[arrowIndex].RouteSegmentT:F3} " +
						$"anchor={FormatRoutePoint(before.AnchorWorld)}");
				}
#endif
			}

			m_CommandQueue[commandIndex] = cmd;
		}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		if (FacingArrowDebug.VisualTopologyOutputActive && remappedCount > 0)
		{
			FacingArrowDebug.Log(
				this,
				$"VISUAL_REMAP removedWaypoint={_removedWaypointIndex} remapped={remappedCount} " +
				$"anchorsPreserved=true wpAfter={Mathf.Max(0, m_Waypoints.Count - 1)}");
		}
#endif

		MarkFacingArrowsDirty();
	}

	private void ShiftFacingArrowSegmentsForWaypointInsert(int _insertSegmentIndex, float _insertSegmentT)
	{
		if (m_ActiveFacingArrows != null)
		{
			for (int i = 0; i < m_ActiveFacingArrows.Count; i++)
				m_ActiveFacingArrows[i] = RemapFacingArrowSegmentForInsert(m_ActiveFacingArrows[i], _insertSegmentIndex, _insertSegmentT);
		}

		for (int commandIndex = 0; commandIndex < m_CommandQueue.Count; commandIndex++)
		{
			QueuedCommand cmd = m_CommandQueue[commandIndex];
			if (cmd.FacingArrows == null)
				continue;

			for (int arrowIndex = 0; arrowIndex < cmd.FacingArrows.Count; arrowIndex++)
				cmd.FacingArrows[arrowIndex] = RemapFacingArrowSegmentForInsert(cmd.FacingArrows[arrowIndex], _insertSegmentIndex, _insertSegmentT);

			m_CommandQueue[commandIndex] = cmd;
		}

		MarkFacingArrowsDirty();
	}

	private static FacingArrow RemapFacingArrowSegmentForInsert(
		FacingArrow _arrow,
		int _insertSegmentIndex,
		float _insertSegmentT)
	{
		RemapRouteSegmentBindingForInsert(
			ref _arrow.RouteSegmentIndex,
			ref _arrow.RouteSegmentT,
			_insertSegmentIndex,
			_insertSegmentT);
		return _arrow;
	}

	private static FacingArrow RemapFacingArrowSegmentForRemove(FacingArrow _arrow, int _removedWaypointIndex)
	{
		RemapRouteSegmentBindingForRemove(
			ref _arrow.RouteSegmentIndex,
			ref _arrow.RouteSegmentT,
			_removedWaypointIndex);
		return _arrow;
	}

	private bool IsFacingArrowSegmentBindingValid(int _segmentIndex)
	{
		return _segmentIndex >= 0 && _segmentIndex < m_Waypoints.Count;
	}

	private bool TryResolveFacingArrowAnchorForActivation(in FacingArrow _arrow, out Vector3 _anchorWorld)
	{
		_anchorWorld = default;
		if (!IsFacingArrowSegmentBindingValid(_arrow.RouteSegmentIndex))
			return false;

		if (_arrow.AnchorWorld != Vector3.zero)
		{
			_anchorWorld = _arrow.AnchorWorld;
			return true;
		}

		if (CollectRouteSegmentPolyline(_arrow.RouteSegmentIndex, m_RouteSegmentPolylineBuffer, _useLiveAgentPathForActiveLeg: false) &&
		    m_RouteSegmentPolylineBuffer.Count >= 2)
		{
			_anchorWorld = EvaluatePolylineAtT(m_RouteSegmentPolylineBuffer, _arrow.RouteSegmentT);
			return true;
		}

		bool useActiveSegmentStart = _arrow.RouteSegmentIndex == 0 && m_HasActiveDestination;
		if (TryGetRouteSegmentEndpoints(
			    _arrow.RouteSegmentIndex,
			    useActiveSegmentStart,
			    out Vector3 segmentStart,
			    out Vector3 segmentEnd))
		{
			_anchorWorld = Vector3.Lerp(segmentStart, segmentEnd, _arrow.RouteSegmentT);
			return true;
		}

		return false;
	}

	private void RebindFacingArrowsAfterRouteTopologyChange()
	{
		if (m_ActiveFacingArrows != null)
		{
			for (int i = 0; i < m_ActiveFacingArrows.Count; i++)
			{
				FacingArrow arrow = m_ActiveFacingArrows[i];
				if (!IsFacingArrowSegmentBindingValid(arrow.RouteSegmentIndex))
					continue;

				RefreshFacingArrowRouteBinding(ref arrow, _useActiveSegmentStart: true);
				m_ActiveFacingArrows[i] = arrow;
			}
		}

		for (int commandIndex = 0; commandIndex < m_CommandQueue.Count; commandIndex++)
		{
			QueuedCommand cmd = m_CommandQueue[commandIndex];
			if (cmd.FacingArrows == null || cmd.FacingArrows.Count == 0)
				continue;

			for (int arrowIndex = 0; arrowIndex < cmd.FacingArrows.Count; arrowIndex++)
			{
				FacingArrow arrow = cmd.FacingArrows[arrowIndex];
				if (!IsFacingArrowSegmentBindingValid(arrow.RouteSegmentIndex))
					continue;

				RefreshFacingArrowRouteBinding(ref arrow, _useActiveSegmentStart: false);
				cmd.FacingArrows[arrowIndex] = arrow;
			}

			m_CommandQueue[commandIndex] = cmd;
		}

		MarkFacingArrowsDirty();
	}

	private void RefreshFacingArrowRouteBinding(ref FacingArrow _arrow, bool _useActiveSegmentStart)
	{
		Vector3 anchorWorld = _arrow.AnchorWorld;
		float previousSegmentT = _arrow.RouteSegmentT;
		if (CollectRouteSegmentPolyline(_arrow.RouteSegmentIndex, m_RouteSegmentPolylineBuffer, _useLiveAgentPathForActiveLeg: false) &&
		    m_RouteSegmentPolylineBuffer.Count >= 2)
		{
			if (anchorWorld != Vector3.zero)
				_arrow.RouteSegmentT = ComputeRouteSegmentTAlongPolyline(m_RouteSegmentPolylineBuffer, anchorWorld);
			else
				anchorWorld = EvaluatePolylineAtT(m_RouteSegmentPolylineBuffer, _arrow.RouteSegmentT);
		}
		else if (TryGetRouteSegmentEndpoints(
			         _arrow.RouteSegmentIndex,
			         _useActiveSegmentStart,
			         out Vector3 segmentStart,
			         out Vector3 segmentEnd))
		{
			if (anchorWorld != Vector3.zero)
				_arrow.RouteSegmentT = ComputeRouteSegmentT(anchorWorld, segmentStart, segmentEnd);
			else
				anchorWorld = Vector3.Lerp(segmentStart, segmentEnd, _arrow.RouteSegmentT);
		}

		_arrow.AnchorWorld = anchorWorld;
		_arrow.HasLastScanUnitT = false;
		_arrow.LastScanUnitT = 0f;
		if (_arrow.HasLookPoint && _arrow.LookPointWorld != Vector3.zero)
			_arrow.LookOffsetFromAnchor = _arrow.LookPointWorld - anchorWorld;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		if (FacingArrowDebug.VisualTopologyOutputActive &&
		    anchorWorld != Vector3.zero &&
		    Mathf.Abs(previousSegmentT - _arrow.RouteSegmentT) > 0.01f)
		{
			FacingArrowDebug.Log(
				this,
				$"VISUAL_REBIND {FormatFacingArrowShort(_arrow)} anchor={FormatRoutePoint(anchorWorld)} " +
				$"t {previousSegmentT:F3}->{_arrow.RouteSegmentT:F3} activeSegStart={_useActiveSegmentStart} " +
				$"hasDest={m_HasActiveDestination} legStart={FormatRoutePoint(ResolveRouteSegmentStartForPolyline())}");
		}

		if (FacingArrowDebug.VisualDriftOutputActive && anchorWorld != Vector3.zero)
			LogFacingArrowVisualAnchorDriftIfAny(_arrow, _useActiveSegmentStart);
#endif
	}

	private void TryStartNextQueuedCommand(float _groupStaggerDelaySeconds = 0f)
	{
		if (m_CommandQueue.Count == 0)
			return;
		if (m_IsWaitingAtRouteGate)
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogRouteDebugEvent($"QUEUE_BLOCKED waitGate group={m_ActiveWaitGroup} {BuildRouteDebugSnapshot()}");
#endif
			return;
		}

		// Wait groups are evaluated on arrival (see TryAdvanceRouteQueue), not before departure.
		DequeueAndExecuteNextCommand(_groupStaggerDelaySeconds);
	}

	private void EnterWaitAfterArrival(int _waitGroup, Vector3 _iconWorldPosition)
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteWaitEvent(
			$"WAIT_ENTER mode=afterArrival group={_waitGroup} icon={FormatRoutePointSafe(_iconWorldPosition)}");
#endif
		EndRouteRunForBlockingOrder("waitAfterArrival", FastMoveExitReason.RouteWait);
		m_IsWaitingAtRouteGate = true;
		m_WaitGateEnterTime = Time.time;
		m_ActiveWaitGroup = NormalizeWaitGroup(_waitGroup);
		m_WaitGateWorldPosition = _iconWorldPosition;
		m_HasActiveDestination = false;
		m_ActiveDestinationWaitGroup = 0;
		m_ActiveDestinationWaitHasRouteBinding = false;
		ClearSmoothingArcState();
		ResetContinuousRouteLocomotionFlags();

		if (m_LocomotionDriver != null)
			m_LocomotionDriver.HardStop();

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteMoveEvent($"STOP reason=waitAfterArrival group={_waitGroup}");
		MovementTrace.Log(
			this,
			UnitActionLog.RouteAnim,
			$"WAIT_STOP mode=afterArrival group={_waitGroup} {BuildRouteDebugSnapshot()}");
		ScheduleWaitAnimTrace(_waitGroup, "afterArrival");
#endif
		MarkFacingArrowsDirty();
		NotifyRouteLifecycleChanged();
	}

	/// <summary>Pause on a wait binding without completing the active leg (segment-start waits).</summary>
	private void EnterWaitAtRouteBinding(int _waitGroup, Vector3 _worldPosition)
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteWaitEvent(
			$"WAIT_ENTER mode=routeBinding group={_waitGroup} pos={FormatRoutePointSafe(_worldPosition)} " +
			$"seg={m_ActiveDestinationWaitSegmentIndex} t={m_ActiveDestinationWaitSegmentT:F3}");
#endif
		EndRouteRunForBlockingOrder("waitRouteBinding", FastMoveExitReason.RouteWait);
		m_IsWaitingAtRouteGate = true;
		m_WaitGateEnterTime = Time.time;
		m_ActiveWaitGroup = NormalizeWaitGroup(_waitGroup);
		m_WaitGateWorldPosition = _worldPosition;
		m_ActiveDestinationWaitGroup = 0;
		m_ActiveDestinationWaitHasRouteBinding = false;
		ClearSmoothingArcState();
		ResetContinuousRouteLocomotionFlags();

		if (m_LocomotionDriver != null)
			m_LocomotionDriver.HardStop();

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteMoveEvent($"STOP reason=waitRouteBinding group={_waitGroup}");
		MovementTrace.Log(
			this,
			UnitActionLog.RouteAnim,
			$"WAIT_STOP mode=routeBinding group={_waitGroup} {BuildRouteDebugSnapshot()}");
		ScheduleWaitAnimTrace(_waitGroup, "routeBinding");
#endif
		MarkFacingArrowsDirty();
		NotifyRouteLifecycleChanged();
	}

	private static bool IsWaitBindingAtSegmentEnd(float _segmentT)
	{
		return _segmentT >= 0.999f;
	}

	private static bool IsWaitBindingAtSegmentStart(float _segmentT)
	{
		return _segmentT <= 0.001f;
	}

	private bool TryEnterActiveDestinationSegmentStartWaitImmediate()
	{
		if (m_ActiveDestinationWaitGroup < 1 ||
		    !m_ActiveDestinationWaitHasRouteBinding ||
		    !IsWaitBindingAtSegmentStart(m_ActiveDestinationWaitSegmentT))
			return false;

		Vector3 waitPos = ResolveActiveDestinationWaitIconWorldPosition();
		if (!IsNearDestination(transform.position, waitPos, c_WaitBindingReachRadius))
			return false;

		EnterWaitAtRouteBinding(m_ActiveDestinationWaitGroup, waitPos);
		return true;
	}

	/// <summary>
	/// Fires wait on segment-start OR mid-segment bindings. End-of-leg waits still enter via
	/// <see cref="TryAdvanceRouteQueue"/> / arrival so we do not double-stop at the destination.
	/// </summary>
	private void TryTriggerActiveDestinationWaitBinding()
	{
		if (ShouldSuppressRouteArrivalDuringEdit())
			return;
		if (!m_HasActiveDestination ||
		    m_IsWaitingAtRouteGate ||
		    m_IsExecutingGrenadeOrder ||
		    m_IsExecutingRouteOrder ||
		    m_IsExecutingSmoothingArc ||
		    m_ActiveDestinationWaitGroup < 1 ||
		    !m_ActiveDestinationWaitHasRouteBinding)
			return;

		// Segment-end waits: handled on full arrival / advance (TryAdvanceRouteQueue).
		if (IsWaitBindingAtSegmentEnd(m_ActiveDestinationWaitSegmentT))
			return;

		if (m_DestinationSetTime >= 0f && Time.time - m_DestinationSetTime < 0.05f)
			return;

		Vector3 unitPos = transform.position;
		Vector3 waitPos = ResolveActiveDestinationWaitIconWorldPosition();
		bool reached = IsNearDestination(unitPos, waitPos, c_WaitBindingReachRadius);
		if (!reached &&
		    TryGetRouteSegmentProgressForUnit(0, unitPos, out float unitT))
		{
			const float passedSlack = 0.02f;
			reached = unitT + passedSlack >= m_ActiveDestinationWaitSegmentT;
		}

		if (!reached)
			return;

		EnterWaitAtRouteBinding(m_ActiveDestinationWaitGroup, waitPos);
	}

	private void ResumeAgentAfterRouteGate(string _reason = "unspecified")
	{
		if (m_LocomotionDriver != null)
		{
			NavMeshAgent agent = m_LocomotionDriver.GetComponent<NavMeshAgent>();
			if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh && agent.isStopped)
			{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
				LogRouteMoveEvent($"AGENT_UNSTOP reason={_reason}");
#endif
			}

			m_LocomotionDriver.ResumeLocomotion();
		}
	}

	private void ResumeAfterWaitGroupRemoved()
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		LogRouteWaitEvent($"WAIT_RESUME_REMOVED {BuildRouteDebugSnapshot()}");
#endif
		m_IsWaitingAtRouteGate = false;
		m_ActiveWaitGroup = 0;
		ResumeAgentAfterRouteGate("waitGroupRemoved");
		TryStartNextQueuedCommand();
	}

	private bool IsAtFirstWaypoint()
	{
		if (m_Waypoints.Count == 0)
			return true;

		float dx = transform.position.x - m_Waypoints[0].x;
		float dz = transform.position.z - m_Waypoints[0].z;
		return dx * dx + dz * dz < 0.25f;
	}

	private void BuildNavMeshRoutePoints(
		List<Vector3> _output,
		bool includeUnitStart,
		Vector3? previewDestination,
		bool useLiveAgentPathForActiveLeg)
	{
		_output.Clear();
		if (m_Waypoints.Count == 0 && !previewDestination.HasValue)
			return;

		BuildRawRoutePoints(m_RawRoutePoints, includeUnitStart, previewDestination);
		if (m_RawRoutePoints.Count < 2)
		{
			if (m_RawRoutePoints.Count == 1)
				_output.Add(m_RawRoutePoints[0]);
			return;
		}

		for (int i = 0; i < m_RawRoutePoints.Count - 1; i++)
		{
			Vector3 segStart = m_RawRoutePoints[i];
			Vector3 segEnd = m_RawRoutePoints[i + 1];
			bool isActiveLeg = i == 0 && includeUnitStart && m_HasActiveDestination && useLiveAgentPathForActiveLeg;

			if (isActiveLeg && TryAppendActiveAgentPathPolyline(_output))
				continue;

			if (!TryAppendCalculatedNavMeshPath(segStart, segEnd, _output))
				AppendStraightSegmentFallback(segStart, segEnd, _output);
		}
	}

	private bool TryAppendActiveAgentPathPolyline(List<Vector3> _output)
	{
		NavMeshAgent agent = GetComponent<NavMeshAgent>();
		if (agent == null || !agent.isOnNavMesh || agent.pathPending || !agent.hasPath)
			return false;
		if (!m_HasActiveDestination || m_Waypoints.Count == 0)
			return false;

		Vector3 expectedDestination = m_Waypoints[0];
		Vector3 agentDestination = agent.destination;
		float destDx = agentDestination.x - expectedDestination.x;
		float destDz = agentDestination.z - expectedDestination.z;
		if (destDx * destDx + destDz * destDz > 0.36f)
			return false;

		NavMeshPath path = agent.path;
		if (path.status != NavMeshPathStatus.PathComplete && path.status != NavMeshPathStatus.PathPartial)
			return false;

		Vector3[] corners = path.corners;
		if (corners == null || corners.Length < 2)
			return false;

		_output.Add(transform.position);
		int startCorner = FindFirstPathCornerAheadOfUnit(corners, transform.position, expectedDestination);
		for (int i = startCorner; i < corners.Length; i++)
		{
			if (_output.Count > 0)
			{
				Vector3 last = _output[_output.Count - 1];
				Vector3 next = corners[i];
				if ((next - last).sqrMagnitude < 0.0001f)
					continue;
			}

			_output.Add(corners[i]);
		}

		return _output.Count >= 2;
	}

	private static int FindFirstPathCornerAheadOfUnit(Vector3[] _corners, Vector3 _unitWorld, Vector3 _destinationWorld)
	{
		if (_corners == null || _corners.Length == 0)
			return 0;

		Vector3 flatUnit = FlattenToGround(_unitWorld);
		Vector3 flatDest = FlattenToGround(_destinationWorld);
		Vector3 toDest = flatDest - flatUnit;
		if (toDest.sqrMagnitude < 0.0001f)
			return _corners.Length - 1;

		toDest.Normalize();
		for (int i = 0; i < _corners.Length; i++)
		{
			Vector3 toCorner = FlattenToGround(_corners[i]) - flatUnit;
			if (toCorner.sqrMagnitude < 0.04f)
				continue;

			if (Vector3.Dot(toCorner, toDest) >= -0.1f)
				return i;
		}

		return _corners.Length - 1;
	}

	private bool TryAppendCalculatedNavMeshPath(Vector3 _start, Vector3 _end, List<Vector3> _output)
	{
		if (!TrySampleNavMeshPoint(_start, out Vector3 sampledStart))
			sampledStart = _start;
		if (!TrySampleNavMeshPoint(_end, out Vector3 sampledEnd))
			sampledEnd = _end;

		if (m_ReusableNavMeshPath == null)
			m_ReusableNavMeshPath = new NavMeshPath();

		if (!NavMesh.CalculatePath(sampledStart, sampledEnd, NavMesh.AllAreas, m_ReusableNavMeshPath))
			return false;
		if (m_ReusableNavMeshPath.status != NavMeshPathStatus.PathComplete)
			return false;

		Vector3[] corners = m_ReusableNavMeshPath.corners;
		if (corners == null || corners.Length < 2)
			return false;

		AppendPathCornersDeduped(_output, corners);
		return true;
	}

	private static void AppendPathCornersDeduped(List<Vector3> _output, Vector3[] _corners)
	{
		for (int i = 0; i < _corners.Length; i++)
		{
			if (_output.Count > 0 && (_output[_output.Count - 1] - _corners[i]).sqrMagnitude < 0.0001f)
				continue;

			_output.Add(_corners[i]);
		}
	}

	private static void AppendStraightSegmentFallback(Vector3 _start, Vector3 _end, List<Vector3> _output)
	{
		if (_output.Count == 0 || (_output[_output.Count - 1] - _start).sqrMagnitude > 0.0001f)
			_output.Add(_start);
		if ((_output[_output.Count - 1] - _end).sqrMagnitude > 0.0001f)
			_output.Add(_end);
	}

	private float GetNavMeshSegmentLengthOrPlanar(Vector3 _start, Vector3 _end)
	{
		m_RouteSegmentPolylineBuffer.Clear();
		if (TryAppendCalculatedNavMeshPath(_start, _end, m_RouteSegmentPolylineBuffer) &&
		    m_RouteSegmentPolylineBuffer.Count >= 2)
			return ComputePolylineLength(m_RouteSegmentPolylineBuffer);

		return PlanarDistance(_start, _end);
	}

	private static float ComputePolylineLength(IReadOnlyList<Vector3> _polyline)
	{
		float total = 0f;
		for (int i = 1; i < _polyline.Count; i++)
			total += PlanarDistance(_polyline[i - 1], _polyline[i]);
		return total;
	}

	private static float ComputeRouteSegmentTAlongPolyline(IReadOnlyList<Vector3> _polyline, Vector3 _point)
	{
		if (_polyline == null || _polyline.Count < 2)
			return 0f;

		float totalLength = ComputePolylineLength(_polyline);
		if (totalLength < 0.001f)
			return 0f;

		float bestDistSqr = float.MaxValue;
		float bestAccumulated = 0f;
		float accumulated = 0f;

		for (int i = 1; i < _polyline.Count; i++)
		{
			Vector3 segmentStart = _polyline[i - 1];
			Vector3 segmentEnd = _polyline[i];
			float segmentLength = PlanarDistance(segmentStart, segmentEnd);
			Vector3 closest = ClosestPointOnLineSegment3D(_point, segmentStart, segmentEnd);
			Vector3 planarClosest = FlattenToGround(closest);
			Vector3 planarPoint = FlattenToGround(_point);
			float distSqr = (planarPoint - planarClosest).sqrMagnitude;
			if (distSqr < bestDistSqr)
			{
				bestDistSqr = distSqr;
				float segmentT = segmentLength > 0.001f
					? PlanarDistance(segmentStart, closest) / segmentLength
					: 0f;
				bestAccumulated = accumulated + segmentT * segmentLength;
			}

			accumulated += segmentLength;
		}

		return Mathf.Clamp01(bestAccumulated / totalLength);
	}

	private static Vector3 EvaluatePolylineAtT(IReadOnlyList<Vector3> _polyline, float _t)
	{
		if (_polyline == null || _polyline.Count == 0)
			return Vector3.zero;
		if (_polyline.Count == 1)
			return _polyline[0];

		float totalLength = ComputePolylineLength(_polyline);
		if (totalLength < 0.001f)
			return _polyline[0];

		float targetDistance = Mathf.Clamp01(_t) * totalLength;
		float accumulated = 0f;
		for (int i = 1; i < _polyline.Count; i++)
		{
			Vector3 segmentStart = _polyline[i - 1];
			Vector3 segmentEnd = _polyline[i];
			float segmentLength = PlanarDistance(segmentStart, segmentEnd);
			if (accumulated + segmentLength >= targetDistance)
			{
				float segmentT = segmentLength > 0.001f
					? (targetDistance - accumulated) / segmentLength
					: 0f;
				return Vector3.Lerp(segmentStart, segmentEnd, segmentT);
			}

			accumulated += segmentLength;
		}

		return _polyline[_polyline.Count - 1];
	}

	private static Vector3 ClosestPointOnLineSegment3D(Vector3 _point, Vector3 _start, Vector3 _end)
	{
		Vector3 segment = _end - _start;
		float segmentSqr = segment.sqrMagnitude;
		if (segmentSqr < 1e-9f)
			return _start;

		float t = Mathf.Clamp01(Vector3.Dot(_point - _start, segment) / segmentSqr);
		return _start + segment * t;
	}

	private static float DistPointToSegmentSqrScreen(
		Vector2 _point,
		Vector2 _segmentStart,
		Vector2 _segmentEnd,
		out Vector2 _closest,
		out float _t)
	{
		Vector2 segment = _segmentEnd - _segmentStart;
		float segmentLenSqr = segment.sqrMagnitude;
		if (segmentLenSqr < 0.0001f)
		{
			_closest = _segmentStart;
			_t = 0f;
			return (_point - _segmentStart).sqrMagnitude;
		}

		_t = Mathf.Clamp01(Vector2.Dot(_point - _segmentStart, segment) / segmentLenSqr);
		_closest = _segmentStart + segment * _t;
		return (_point - _closest).sqrMagnitude;
	}

	private void BuildRawRoutePoints(List<Vector3> _output, bool includeUnitStart, Vector3? previewDestination)
	{
		_output.Clear();
		if (m_Waypoints.Count == 0 && !previewDestination.HasValue)
			return;

		if (includeUnitStart || m_Waypoints.Count == 0)
			_output.Add(transform.position);

		for (int i = 0; i < m_Waypoints.Count; i++)
			_output.Add(m_Waypoints[i]);

		if (previewDestination.HasValue)
			_output.Add(previewDestination.Value);
	}

	private void BuildSmoothedPathPoints(IReadOnlyList<Vector3> _rawPoints, List<Vector3> _output)
	{
		_output.Clear();
		int count = _rawPoints.Count;
		if (count == 0)
			return;

		if (!m_EnableRouteCornerSmoothing || count < 3)
		{
			for (int i = 0; i < count; i++)
				_output.Add(_rawPoints[i]);
			return;
		}

		Vector3 approachPoint = _rawPoints[0];
		_output.Add(approachPoint);

		for (int i = 1; i < count - 1; i++)
		{
			Vector3 corner = _rawPoints[i];
			Vector3 nextPoint = _rawPoints[i + 1];
			if (!TryGetCornerArcPoints(approachPoint, corner, nextPoint, out Vector3 enter, out Vector3 exit))
			{
				_output.Add(corner);
				approachPoint = corner;
				continue;
			}

			_output.Add(enter);
			for (int s = 0; s < m_CornerArcSamples.Count; s++)
				_output.Add(m_CornerArcSamples[s]);
			approachPoint = exit;
		}

		Vector3 finalPoint = _rawPoints[count - 1];
		if (_output.Count == 0 || (_output[_output.Count - 1] - finalPoint).sqrMagnitude > 0.0001f)
			_output.Add(finalPoint);
	}

	private bool TryBuildMovementSubtargets(Vector3 _previousPoint, Vector3 _corner, Vector3 _nextPoint, List<Vector3> _subtargets)
	{
		_subtargets.Clear();
		if (!TryGetCornerArcPoints(_previousPoint, _corner, _nextPoint, out Vector3 enter, out Vector3 exit))
			return false;

		if (!TrySampleNavMeshPoint(enter, out Vector3 sampledEnter))
			return false;

		_subtargets.Add(sampledEnter);
		for (int i = 0; i < m_CornerArcSamples.Count; i++)
		{
			if (!TrySampleNavMeshPoint(m_CornerArcSamples[i], out Vector3 sampledArcPoint))
				return false;

			if ((_subtargets[_subtargets.Count - 1] - sampledArcPoint).sqrMagnitude > 0.01f)
				_subtargets.Add(sampledArcPoint);
		}

		if (!TrySampleNavMeshPoint(exit, out Vector3 sampledExit))
			return false;

		if ((_subtargets[_subtargets.Count - 1] - sampledExit).sqrMagnitude > 0.01f)
			_subtargets.Add(sampledExit);

		return _subtargets.Count >= 2;
	}

	private bool TryGetCornerArcPoints(
		Vector3 _previousPoint,
		Vector3 _corner,
		Vector3 _nextPoint,
		out Vector3 _enter,
		out Vector3 _exit)
	{
		_enter = _corner;
		_exit = _corner;
		m_CornerArcSamples.Clear();

		Vector3 incoming = FlattenToGround(_corner - _previousPoint);
		Vector3 outgoing = FlattenToGround(_nextPoint - _corner);
		float incomingLength = incoming.magnitude;
		float outgoingLength = outgoing.magnitude;
		if (incomingLength < 0.05f || outgoingLength < 0.05f)
			return false;

		Vector3 incomingDirection = incoming / incomingLength;
		Vector3 outgoingDirection = outgoing / outgoingLength;
		float turnAngle = Vector3.Angle(incomingDirection, outgoingDirection);
		if (turnAngle < m_CornerSmoothingMinAngle)
			return false;

		float halfAngleRad = turnAngle * 0.5f * Mathf.Deg2Rad;
		if (halfAngleRad < 0.001f)
			return false;

		float maxTangentLength = m_CornerSmoothingMaxRadius / Mathf.Tan(halfAngleRad);
		float tangentLength = Mathf.Min(
			incomingLength * m_CornerSmoothingSegmentFraction,
			outgoingLength * m_CornerSmoothingSegmentFraction,
			maxTangentLength,
			m_CornerSmoothingMaxRadius);
		if (tangentLength < 0.05f)
			return false;

		_enter = _corner - incomingDirection * tangentLength;
		_exit = _corner + outgoingDirection * tangentLength;
		_enter.y = _corner.y;
		_exit.y = _corner.y;

		int sampleCount = Mathf.Clamp(Mathf.CeilToInt(turnAngle / 15f), 2, m_CornerSmoothingMaxSamples);
		for (int i = 1; i <= sampleCount; i++)
		{
			float t = i / (float)(sampleCount + 1);
			Vector3 sample = EvaluateQuadraticBezier(_enter, _corner, _exit, t);
			m_CornerArcSamples.Add(sample);
		}

		m_CornerArcSamples.Add(_exit);
		return true;
	}

	private bool TrySampleNavMeshPoint(Vector3 _point, out Vector3 _sampledPoint)
	{
		if (NavMesh.SamplePosition(_point, out NavMeshHit hit, m_CornerSmoothingNavMeshSampleRadius, NavMesh.AllAreas))
		{
			_sampledPoint = hit.position;
			return true;
		}

		_sampledPoint = _point;
		return false;
	}

	private static Vector3 EvaluateQuadraticBezier(Vector3 _start, Vector3 _control, Vector3 _end, float _t)
	{
		float oneMinusT = 1f - _t;
		return oneMinusT * oneMinusT * _start + 2f * oneMinusT * _t * _control + _t * _t * _end;
	}

	private static Vector3 FlattenToGround(Vector3 _vector)
	{
		_vector.y = 0f;
		return _vector;
	}
	#endregion
	#endregion

	public GroupMoveSession ActiveGroupMoveSession => m_GroupMoveSession;

	internal void AttachGroupMoveSession(GroupMoveSession _session)
	{
		m_GroupMoveSession = _session;
	}

	internal void DetachGroupMoveSession()
	{
		if (m_GroupMoveSession != null)
		{
			GroupMoveSession session = m_GroupMoveSession;
			m_GroupMoveSession = null;
			session.RemoveMember(this);
		}

		AssignFormationSpeedMultiplier(1f);
	}

	public void ClearGroupMoveSession()
	{
		if (m_GroupMoveSession != null)
		{
			GroupMoveSession session = m_GroupMoveSession;
			m_GroupMoveSession = null;
			session.RemoveMember(this);
		}

		AssignFormationSpeedMultiplier(1f);
	}

	public void ClearFormationSync()
	{
		ClearGroupMoveSession();
	}

	public void AssignFormationSpeedMultiplier(float _multiplier)
	{
		float clamped = Mathf.Clamp(_multiplier, 0f, 1f);
		if (m_ClickToMove != null)
			m_ClickToMove.FormationSpeedMultiplier = clamped;
		else if (m_LocomotionDriver != null)
			m_LocomotionDriver.FormationSpeedMultiplier = clamped;
	}

	public NavMeshAgent CachedNavAgent
	{
		get
		{
			if (m_CachedNavAgent == null)
				m_CachedNavAgent = GetComponent<NavMeshAgent>();
			return m_CachedNavAgent;
		}
	}

	public bool HasGroupNavAgent => CachedNavAgent != null;
	public bool GroupNavPathPending => CachedNavAgent != null && CachedNavAgent.pathPending;
	public bool GroupNavPathInvalid => CachedNavAgent != null && CachedNavAgent.pathStatus == NavMeshPathStatus.PathInvalid;
	public bool GroupNavPathPartial => CachedNavAgent != null && CachedNavAgent.pathStatus == NavMeshPathStatus.PathPartial;
	public bool GroupNavOnOffMeshLink => CachedNavAgent != null && CachedNavAgent.isOnOffMeshLink;
	public bool GroupNavHasPath => CachedNavAgent != null && CachedNavAgent.hasPath;

	public bool HasGroupMoveTarget
	{
		get
		{
			NavMeshAgent agent = CachedNavAgent;
			return agent != null && !agent.isStopped && (agent.hasPath || agent.pathPending);
		}
	}

	public float GroupNavPlanarSpeed
	{
		get
		{
			NavMeshAgent agent = CachedNavAgent;
			if (agent == null)
				return 0f;
			Vector3 velocity = agent.velocity;
			velocity.y = 0f;
			return velocity.magnitude;
		}
	}

	public Vector3 GroupNavDestination => CachedNavAgent != null ? CachedNavAgent.destination : transform.position;

	public float GroupNavRemainingDistance
	{
		get
		{
			NavMeshAgent agent = CachedNavAgent;
			if (agent == null || !agent.hasPath || float.IsPositiveInfinity(agent.remainingDistance))
				return float.PositiveInfinity;
			return agent.remainingDistance;
		}
	}

	public int AgentAreaMask => CachedNavAgent != null ? CachedNavAgent.areaMask : NavMesh.AllAreas;
	public float AgentRadius => CachedNavAgent != null ? CachedNavAgent.radius : 0.5f;

	public void ReissueGroupMove(Vector3 _destination, UnitClickToMove.MoveTier _moveTier)
	{
		if (UnitFallenStateUtility.IsFallenOrDead(this))
			return;

		IssueRouteMoveOrder(_destination, _moveTier, _continuous: true);
	}


#if UNITY_EDITOR || DEVELOPMENT_BUILD
	[Header("Route Movement Debug")]
	[SerializeField] private bool m_DrawRouteMovementDebug;

	private void LogRouteOrderEvent(string _message)
	{
		RouteMovementDebug.LogOrder(this, $"{_message} {BuildRouteOrderQueueSnapshot()} {BuildRouteDebugSnapshot()}");
	}

	private void LogRouteWaitEvent(string _message)
	{
		RouteMovementDebug.LogWait(this, $"{_message} {BuildRouteDebugSnapshot()}");
	}

	private void LogRouteMoveEvent(string _message)
	{
		RouteMovementDebug.LogMove(this, $"{_message} {BuildRouteDebugSnapshot()}");
	}

	private string BuildRouteOrderQueueSnapshot()
	{
		return
			$"orders[g={m_GrenadeOrders.Count} r={m_ReloadOrders.Count} m={m_LocomotionOrders.Count} " +
			$"a={m_RefillOrders.Count} h={m_RocketLauncherOrders.Count} " +
			$"execG={m_IsExecutingGrenadeOrder} execO={m_IsExecutingRouteOrder}]";
	}

	private static string FormatFacingArrowListDebug(List<FacingArrow> _arrows)
	{
		if (_arrows == null || _arrows.Count == 0)
			return "none";

		var parts = new List<string>(_arrows.Count);
		for (int i = 0; i < _arrows.Count; i++)
			parts.Add(FormatFacingArrowShort(_arrows[i]));
		return string.Join(" | ", parts);
	}

	private string FormatCommandDebug(in QueuedCommand _cmd)
	{
		string arrows = "none";
		if (_cmd.FacingArrows != null && _cmd.FacingArrows.Count > 0)
		{
			var parts = new List<string>(_cmd.FacingArrows.Count);
			for (int i = 0; i < _cmd.FacingArrows.Count; i++)
				parts.Add(FormatFacingArrowShort(_cmd.FacingArrows[i]));
			arrows = string.Join(" | ", parts);
		}

		return
			$"cmd={_cmd.CommandId} tier={_cmd.MoveTier} dest={FormatRoutePoint(_cmd.Destination)} " +
			$"wait={_cmd.WaitGroup} waitBind={_cmd.HasWaitRouteBinding} " +
			$"waitSeg={_cmd.WaitRouteSegmentIndex} waitT={_cmd.WaitRouteSegmentT:F3} " +
			$"slotYaw={(_cmd.HasPendingFormationSlotArrivalYaw ? _cmd.PendingFormationSlotArrivalYaw.ToString("F1") : "none")} " +
			$"arrows=[{arrows}]";
	}

	internal void NotifyRouteDebugEarlyStop(float _remainingDistance)
	{
		LogRouteDebugEvent($"EARLY_STOP rem={_remainingDistance:F2} {BuildRouteDebugSnapshot()}");
	}

	private void LogRouteDebugEvent(string _event)
	{
		RouteMovementDebug.Log(this, _event);
	}

	private void ScheduleWaitAnimTrace(int _waitGroup, string _mode)
	{
		if (!MovementTrace.ShouldWrite(UnitActionLog.RouteAnim) || !isActiveAndEnabled)
			return;
		StartCoroutine(CoLogWaitAnimAfterDelay(_waitGroup, _mode));
	}

	private System.Collections.IEnumerator CoLogWaitAnimAfterDelay(int _waitGroup, string _mode)
	{
		yield return new WaitForSecondsRealtime(0.35f);
		if (!m_IsWaitingAtRouteGate || !MovementTrace.ShouldWrite(UnitActionLog.RouteAnim))
			yield break;

		MovementTrace.Log(
			this,
			UnitActionLog.RouteAnim,
			$"WAIT_ANIM_350MS mode={_mode} group={_waitGroup} {BuildRouteDebugSnapshot()}");
	}

	private void UpdateRouteDebugPeriodicState()
	{
		if (!RouteMovementDebug.LoggingEnabled &&
		    !MovementTrace.AnyFileOutput &&
		    !MovementTrace.DrawOnGuiForSelected &&
		    !m_DrawRouteMovementDebug)
			return;
		if (m_Waypoints.Count == 0 && m_CommandQueue.Count == 0 && !m_HasActiveDestination &&
		    !m_IsWaitingAtRouteGate)
			return;

		NavMeshAgent agent = GetComponent<NavMeshAgent>();
		float speed = agent != null
			? new Vector3(agent.velocity.x, 0f, agent.velocity.z).magnitude
			: 0f;
		bool stuckCandidate = m_HasActiveDestination &&
		                      !m_IsWaitingAtRouteGate &&
		                      !m_IsRotatingToFacing &&
		                      !m_IsExecutingSmoothingArc &&
		                      m_DestinationSetTime >= 0f &&
		                      Time.time - m_DestinationSetTime >= 0.35f &&
		                      agent != null &&
		                      agent.isOnNavMesh &&
		                      !agent.pathPending &&
		                      !agent.hasPath &&
		                      speed < 0.15f;

		bool animLinger =
			m_IsWaitingAtRouteGate &&
			Time.time - m_WaitGateEnterTime >= 0.5f &&
			speed < 0.05f &&
			m_LocomotionDriver != null &&
			m_LocomotionDriver.DebugAnimatorNavSpeed > 0.05f;
		if (animLinger && Time.time >= m_RouteDebugNextAnimLingerTime)
		{
			m_RouteDebugNextAnimLingerTime = Time.time + 1f;
			MovementTrace.Log(
				this,
				UnitActionLog.RouteAnim,
				$"ANIM_LINGER gate={m_IsWaitingAtRouteGate} {BuildRouteDebugSnapshot()}");
		}

		string prefix = animLinger ? "ANIM?" : stuckCandidate ? "STUCK?" : "STATE";
		RouteMovementDebug.LogThrottled(
			this,
			ref m_RouteDebugNextStateLogTime,
			$"{prefix} {BuildRouteDebugSnapshot()}");
	}

	private string BuildRouteDebugSnapshot()
	{
		bool traceDetail =
			m_DrawRouteMovementDebug ||
			MovementTrace.DrawOnGuiForSelected ||
			RouteMovementDebug.LoggingEnabled ||
			MovementTrace.AnyFileOutput;
		NavMeshAgent agent = GetComponent<NavMeshAgent>();
		float remaining = -1f;
		float speed = 0f;
		bool hasPath = false;
		bool isStopped = false;
		bool pathPending = false;
		if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
		{
			hasPath = agent.hasPath;
			isStopped = agent.isStopped;
			pathPending = agent.pathPending;
			speed = new Vector3(agent.velocity.x, 0f, agent.velocity.z).magnitude;
			if (hasPath && !float.IsPositiveInfinity(agent.remainingDistance))
				remaining = agent.remainingDistance;
		}

		bool suppressEarly = m_ClickToMove != null
			? m_ClickToMove.SuppressEarlyArrivalStop
			: m_LocomotionDriver != null && m_LocomotionDriver.SuppressEarlyArrivalStop;

		string syncInfo = m_GroupMoveSession != null
			? $"syncMembers={m_GroupMoveSession.Members.Count}"
			: "sync=none";

		string savedWanted = "none";
		if (m_ReadyHands != null && m_ReadyHands.HasFastMoveSnapshot)
		{
			savedWanted = m_ReadyHands.SavedPeacefulNotReadyForFastMove
				? "NotReady+peaceful"
				: m_ReadyHands.SavedWantedModeForFastMove.ToString();
		}

		string fastInfo = m_ReadyHands != null
			? $"fastLock={m_ReadyHands.IsFastMoveReadyLocked} savedWanted={savedWanted} " +
			  $"lastFastExit={m_ReadyHands.LastFastMoveExitReason} " +
			  $"fireGate={(m_ReadyHands.IsWeaponReadyToFire() ? "ok" : "deny")}"
			: "fastLock=n/a";

		string groupTier = m_GroupMoveSession != null
			? $"groupTier={m_GroupMoveSession.Order.MoveTier} sync={(m_GroupMoveSession.IsCohesionSyncEnabled ? "on" : "off")}"
			: "groupTier=none";

		float playback = m_LocomotionDriver != null
			? m_LocomotionDriver.AnimatorPlaybackSpeedMultiplier
			: 1f;

		string wp0 = m_Waypoints.Count > 0 ? FormatRoutePoint(m_Waypoints[0]) : "none";
		string wp1 = m_Waypoints.Count > 1 ? FormatRoutePoint(m_Waypoints[1]) : "none";
		string arrowInfo;
		if (m_ActiveFacingArrows != null && m_ActiveFacingArrows.Count > 0)
		{
			arrowInfo = traceDetail
				? $" pendingArrows={m_ActiveFacingArrows.Count} arrowPhase={m_ArrowPriorityPhase} " +
				  $"pending=[{FormatFacingArrowListDebug(m_ActiveFacingArrows)}]"
				: $" pendingArrows={m_ActiveFacingArrows.Count} arrowPhase={m_ArrowPriorityPhase}";
		}
		else
		{
			arrowInfo = $" arrowPhase={m_ArrowPriorityPhase}";
		}

		float bodyYaw = transform.eulerAngles.y;
		float moveYaw = float.NaN;
		if (agent != null && speed > 0.05f)
		{
			Vector3 velocity = agent.velocity;
			velocity.y = 0f;
			moveYaw = Mathf.Atan2(velocity.x, velocity.z) * Mathf.Rad2Deg;
		}

		string driverInfo = traceDetail ? "driver=none" : "driver=off";
		if (traceDetail && m_LocomotionDriver != null)
		{
			driverInfo =
				$"driverFace={m_LocomotionDriver.DebugFacingMode} " +
				$"faceDetail={m_LocomotionDriver.DebugFacingDetail} " +
				$"smooth={m_LocomotionDriver.DebugSmoothedNavSpeed:F2} " +
				$"pushed={m_LocomotionDriver.DebugLastPushedNavSpeed:F2} " +
				$"animNav={m_LocomotionDriver.DebugAnimatorNavSpeed:F2} " +
				$"shouldPush={(m_LocomotionDriver.DebugShouldRunAnimatorPush ? 1 : 0)}";
		}

		return
			$"wp={m_Waypoints.Count} q={m_CommandQueue.Count} active={m_HasActiveDestination} " +
			$"gate={m_IsWaitingAtRouteGate} wg={m_ActiveWaitGroup} arriveWait={m_ActiveDestinationWaitGroup} " +
			$"{BuildRouteOrderQueueSnapshot()} " +
			$"intermediate={IsIntermediateRouteSegment()} suppressEarly={suppressEarly} " +
			$"tier={m_ActiveMoveTier} smoothTier={m_SmoothingMoveTier} previewTier={m_PreviewMoveTier} " +
			$"{fastInfo} {groupTier} playback={playback:F2} " +
			$"{syncInfo}{arrowInfo} rem={remaining:F2} spd={speed:F2} hasPath={hasPath} stopped={isStopped} pending={pathPending} " +
			$"yaw={bodyYaw:F1} moveYaw={(float.IsNaN(moveYaw) ? "-" : moveYaw.ToString("F1"))} {driverInfo} " +
			$"arc={m_IsExecutingSmoothingArc} rotate={m_IsRotatingToFacing} wp0={wp0} wp1={wp1}";
	}

	private void LogPendingFacingArrowsThrottled()
	{
		if (!FacingArrowDebug.PendingOutputActive ||
		    m_ActiveFacingArrows == null ||
		    m_ActiveFacingArrows.Count == 0)
			return;

		Vector3 unitPos = transform.position;
		string details = BuildPendingFacingArrowsDebugDetails(unitPos);
		FacingArrowDebug.LogThrottled(
			this,
			ref m_FacingArrowDebugNextPendingLogTime,
			$"PENDING phase={m_ArrowPriorityPhase} {details}");
	}

	private string BuildPendingFacingArrowsDebugDetails(Vector3 _unitPos)
	{
		var parts = new List<string>(m_ActiveFacingArrows.Count);
		for (int i = 0; i < m_ActiveFacingArrows.Count; i++)
		{
			FacingArrow arrow = m_ActiveFacingArrows[i];
			if (arrow.Mode == FacingArrowMode.TurnOnArrival)
			{
				parts.Add($"#{i} arrival seg={arrow.RouteSegmentIndex} t={arrow.RouteSegmentT:F3}");
				continue;
			}

			bool reached = EvaluateFacingArrowReach(
				arrow,
				_unitPos,
				out Vector3 anchor,
				out float dist,
				out float unitT,
				out bool hasUnitT,
				out string reachReason);
			parts.Add(
				$"#{i} {FormatFacingArrowShort(arrow)} reached={reached} {reachReason} " +
				$"anchor={FormatRoutePoint(anchor)}");
		}

		return string.Join(" | ", parts);
	}

	private void LogMissedFacingArrowsIfAny()
	{
		if (!FacingArrowDebug.MissedOutputActive ||
		    m_ActiveFacingArrows == null ||
		    m_ActiveFacingArrows.Count == 0)
			return;

		Vector3 unitPos = transform.position;
		float slack = FacingArrowDebug.MissedArrowRouteTSlack;

		for (int i = 0; i < m_ActiveFacingArrows.Count; i++)
		{
			FacingArrow arrow = m_ActiveFacingArrows[i];
			if (arrow.Mode == FacingArrowMode.TurnOnArrival)
				continue;

			if (!TryGetRouteSegmentProgressForUnit(arrow.RouteSegmentIndex, unitPos, out float unitT))
			{
				LogMissedFacingArrowOnce(
					arrow,
					i,
					$"MISSED #{i} {FormatFacingArrowShort(arrow)} reason=noUnitSegmentProgress " +
					$"arrowSeg={arrow.RouteSegmentIndex} arrowT={arrow.RouteSegmentT:F3}");
				continue;
			}

			if (unitT <= arrow.RouteSegmentT + slack)
				continue;

			if (EvaluateFacingArrowReach(
				    arrow,
				    unitPos,
				    out Vector3 anchor,
				    out float dist,
				    out _,
				    out _,
				    out string reachReason))
				continue;

			LogMissedFacingArrowOnce(
				arrow,
				i,
				$"MISSED #{i} {FormatFacingArrowShort(arrow)} unitT={unitT:F3} arrowT={arrow.RouteSegmentT:F3} " +
				$"dist={dist:F2}/{c_FacingArrowActivationReachRadius:F2} anchor={FormatRoutePoint(anchor)} " +
				$"{reachReason} phase={m_ArrowPriorityPhase}");
		}
	}

	private void LogMissedFacingArrowOnce(in FacingArrow _arrow, int _listIndex, string _message)
	{
		int key = BuildFacingArrowDebugKey(_arrow, _listIndex);
		if (!m_FacingArrowMissReportedKeys.Add(key))
			return;

		FacingArrowDebug.Log(this, _message);
	}

	private static int BuildFacingArrowDebugKey(in FacingArrow _arrow, int _listIndex)
	{
		return _listIndex * 1000000
		       + (_arrow.RouteSegmentIndex + 1) * 10000
		       + Mathf.RoundToInt(Mathf.Clamp01(_arrow.RouteSegmentT) * 9999f)
		       + (int)_arrow.Mode * 100000;
	}

	private static int BuildFacingArrowVisualDriftKey(in FacingArrow _arrow)
	{
		return (_arrow.RouteSegmentIndex + 1) * 100000
		       + (int)_arrow.Mode * 10000
		       + Mathf.RoundToInt(_arrow.AnchorWorld.x * 10f)
		       + Mathf.RoundToInt(_arrow.AnchorWorld.z * 10f) * 1000;
	}

	private string TargetSelectorDebugName()
	{
		ResolveCachedTargetSelector();
		return m_CachedTargetSelector != null && m_CachedTargetSelector.SelectedTarget != null
			? m_CachedTargetSelector.SelectedTarget.name
			: "none";
	}

	private static string FormatFacingArrowShort(in FacingArrow _arrow)
	{
		string mode = _arrow.Mode switch
		{
			FacingArrowMode.HoldToEnd => "blue",
			FacingArrowMode.LookAtPoint => "green",
			FacingArrowMode.TurnOnArrival => "arrival",
			_ => "yellow",
		};
		return $"{mode} seg={_arrow.RouteSegmentIndex} t={_arrow.RouteSegmentT:F3} angle={_arrow.Angle:F0}";
	}

	private static string FormatRoutePoint(Vector3 _point)
	{
		return $"({_point.x:F1},{_point.z:F1})";
	}

	private void OnGUI()
	{
		if ((!m_DrawRouteMovementDebug && !MovementTrace.DrawOnGuiForSelected) || !m_IsSelected)
			return;

		DrawRouteMovementDebugPanel();
	}

	private void DrawRouteMovementDebugPanel()
	{
		int panelRow = 0;
		for (int i = 0; i < s_Instances.Count; i++)
		{
			RtsUnitMember member = s_Instances[i];
			if (member == null ||
			    (!member.m_DrawRouteMovementDebug && !MovementTrace.DrawOnGuiForSelected) ||
			    !member.m_IsSelected)
				continue;
			if (member == this)
				break;
			panelRow++;
		}

		GUI.Box(
			new Rect(10f, 10f + panelRow * 130f, 420f, 120f),
			$"{name}\n{BuildRouteDebugSnapshot()}");
	}
#endif
}
