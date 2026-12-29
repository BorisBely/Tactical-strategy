using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// Cover showcase: two fixed cover stations (1 — 1.25 standing aim fence, 2 — 2.5 tall wall).
/// Every station has its own target that can be moved on a full 360-degree orbit by a slider.
/// Units keep a fixed Peek position, rotate in place to track the target, and switch Peek/Hide
/// only by manual global buttons. Peek has two modes: Aiming (default) and Blind (hide + overhead
/// fire with Crouch_WeaponHold_Overhead; only covers whose top the measured muzzle clears).
/// RTS selection/orders detach a unit from the script.
/// </summary>
[DefaultExecutionOrder(200)]
[DisallowMultipleComponent]
public sealed class CoverShowcaseController : MonoBehaviour
{
	#region Nested Types
	public sealed class UnitState
	{
		public CoverShowcaseStationSpec Spec;
		public int StationIndex;
		public bool HasSlot;
		public CoverSlot Slot;
		public int ZoneId;
		public int StationSlotCount;
		public int SelectedSideSlotCount;
		public float BayMinX;
		public float BayMaxX;
		public bool FixedPeekEnabled;
		public Vector3 FixedPeekPosition;
		public int FixedPeekLeanLevel;
		public int FixedPeekLeanSide;
		public Vector3 TargetOrbitCenter;
		public float TargetOrbitRadius;
		public float TargetAngleDegrees;
		public GameObject TargetRoot;
		public Vector3 TargetAimPoint;
		public Vector3 TargetAimLocalOffset;
		public GameObject Root;
		public RtsUnitMember Member;
		public UnitNavLocomotionDriver Driver;
		public UnitEquipment Equipment;
		public UnitAnimatorStance Stance;
		public UnitWeaponReadyHandsLayer ReadyHands;
		public UnitEquippedWeaponPose EquippedPose;
		public AnimatorHandIk HandIk;
		public UnitSpineLean SpineLean;
		public Animator Animator;
		public Transform Head;
		public UnitWeaponFireController Fire;
		public UnitWeaponReloadController Reload;
		public TargetSelector Selector;
		public UnitWeaponRuntime Runtime;
		public UnitWeaponHitscanShooting Hitscan;
		public UnitWeaponFireDisciplineController Discipline;
		public UnitBusyState Busy;
		public UnitConsciousness Consciousness;
		public UnitHealth Health;
		public NavMeshAgent Agent;
		public int HideLayerIndex = -1;
		public int ArmsLayerIndex = -1;
		public int HoldLayerIndex = -1;
		public WeaponPoseMode SavedWantedMode = WeaponPoseMode.Auto;
		public bool HasSavedWantedMode;
		public bool SupportsBlindPeek;
		public CoverBlindPoseKind BlindPoseKind;
		public CoverPeekMode EffectivePeekMode = CoverPeekMode.Aiming;
		public bool IsPeek;
		public bool IsBlindPeek => IsPeek && EffectivePeekMode == CoverPeekMode.Blind;
		public bool IsCrouchFallback;
		public bool IsCoverLeftAim;
		public bool BlindLeftSwapFailed;
		public bool IsBlindReloading;
		public bool HasCoverProtectionFrame;
		public CoverProtectionFrame CoverProtectionFrame;
		public CoverProtectionTracker CoverProtectionTracker;
		public bool CoverProtected;
		public CoverProtectionVerdict CoverProtectionVerdict;
		public bool HasCoverEdgePeekFrame;
		public CoverEdgePeekFrame CoverEdgePeekFrame;
		public CoverEdgePeekTracker CoverEdgePeekTracker;
		public bool CoverLeanNeeded;
		public CoverEdgePeekVerdict CoverEdgePeekVerdict;
		public bool FiringAllowed;
		public bool Detached;
		public bool TargetLineOfFireClear;
		public Vector3 ScriptedPosition;
		public bool HasCoverTransition;
		public bool HideLayerStatesPrepared;
		public float CoverTransitionElapsed;
		public float CoverTransitionDuration;
		public float CoverHideStartWeight;
		public float CoverHideTargetWeight;
		public float CoverArmsStartWeight;
		public float CoverArmsTargetWeight;
		public bool CoverMoveActive;
		public Vector3 CoverMoveStartPosition;
		public Vector3 CoverMoveTargetPosition;
		public Quaternion CoverMoveStartRotation;
		public Quaternion CoverMoveTargetRotation;
		public Vector3 PeekTargetPosition;
		public Vector3 PeekTargetDirection;
		public Vector3 HideTargetPosition;
		public Vector3 BlindRightPosition;
		public Vector3 BlindLeftPosition;
		public int Shots;
		public int Hits;
		public string LastTrace = "";
		public Action<WeaponShotTraceInfo> TraceHandler;
		public bool HasUnit => Root != null;
	}
	#endregion

	#region Constants
	private const int c_SpineLeanLevel = 2;
	private const float c_LabelWidth = 132f;
	private const float c_TargetLabelWidth = 124f;
	private const float c_PanelWidth = 440f;
	private const float c_TargetChestHeight = 1.2f;
	private const float c_TargetAimRefreshEpsilon = 0.0004f;
	private const float c_DetachMoveDistance = 0.65f;
	private const float c_CoverUsefulnessRefreshSeconds = 0.25f;
	private const int c_StaticMask = (1 << 0) | (1 << 9) | (1 << 11);
	private static readonly Comparison<CoverSlot> s_CandidateComparison = CompareCandidateSlots;
	#endregion

	#region Serialized Fields
	[Header("Scene references")]
	[SerializeField] private Camera m_Camera;
	[SerializeField] private TacticalWorld m_World;
	[SerializeField] private GameObject m_UnitPrefab;

	[Header("Unit loadout")]
	[SerializeField] private ItemDefinition m_Weapon;
	[SerializeField] private ItemDefinition m_Magazine;
	[SerializeField] private ItemDefinition m_Backpack;
	[SerializeField] private AmmoDefinition m_Ammo;
	[SerializeField, Min(0)] private int m_SpareMagazines = 8;

	[Header("Showcase")]
	[SerializeField] private CoverShowcaseStationSpec[] m_Stations = Array.Empty<CoverShowcaseStationSpec>();
	[SerializeField, Min(0f)] private float m_PeekHideTransitionSeconds = 0.25f;
	[SerializeField] private CoverPeekMode m_PeekMode = CoverPeekMode.Aiming;
	#endregion

	#region Private Fields
	private readonly List<UnitState> m_Units = new List<UnitState>(4);
	private readonly List<CoverSlot> m_SlotScratch = new List<CoverSlot>(16);
	private readonly List<CoverSlot> m_CandidateSlots = new List<CoverSlot>(16);
	private readonly List<Rect> m_LabelRects = new List<Rect>(12);
	private bool m_Initialized;
	private bool m_PanelExpanded = true;
	private Vector2 m_PanelScroll;
	private bool m_PeekPhase = true;
	private bool m_TargetActive;
	private int m_TotalShots;
	private int m_TargetHits;
	private int m_TargetAimRefreshFrames;
	private static bool s_PanelVisible;
	private static Rect s_PanelGuiRect;
	private static GUIStyle s_WorldLabelStyle;
	private static GUIStyle s_TargetLabelStyle;
	private static GUIStyle s_PanelStyle;
	private static GUIStyle s_TitleStyle;
	private static GUIStyle s_RowStyle;
	#endregion

	#region Public Properties
	public bool IsInitialized => m_Initialized;
	public IReadOnlyList<UnitState> Units => m_Units;
	public int StationCount => m_Stations != null ? m_Stations.Length : 0;
	public int ResolvedStationCount
	{
		get
		{
			int count = 0;
			for (int i = 0; i < m_Units.Count; i++)
				if (m_Units[i].HasSlot && m_Units[i].HasUnit)
					count++;
			return count;
		}
	}
	public int UnitCount
	{
		get
		{
			int count = 0;
			for (int i = 0; i < m_Units.Count; i++)
				if (m_Units[i].HasUnit)
					count++;
			return count;
		}
	}
	public int DetachedUnitCount
	{
		get
		{
			int count = 0;
			for (int i = 0; i < m_Units.Count; i++)
				if (m_Units[i].Detached)
					count++;
			return count;
		}
	}
	public bool IsPeekPhase => m_PeekPhase;
	public CoverPeekMode PeekMode => m_PeekMode;
	public bool IsBlindMode => m_PeekMode == CoverPeekMode.Blind;
	public bool TargetActive => m_TargetActive;
	public int TargetHitCount => m_TargetHits;
	public int TotalShots => m_TotalShots;
	public float PeekHideTransitionSeconds
	{
		get => m_PeekHideTransitionSeconds;
		set => m_PeekHideTransitionSeconds = Mathf.Max(0f, value);
	}
	public int FiringUnitCount
	{
		get
		{
			int count = 0;
			for (int i = 0; i < m_Units.Count; i++)
				if (m_Units[i].FiringAllowed)
					count++;
			return count;
		}
	}

	public static bool IsPointerOverPanelArea()
	{
		if (!s_PanelVisible || Mouse.current == null)
			return false;
		Vector2 mouse = Mouse.current.position.ReadValue();
		return s_PanelGuiRect.Contains(new Vector2(mouse.x, Screen.height - mouse.y));
	}
	#endregion

	#region Unity Lifecycle
	private void Start()
	{
		EnsureInitialized();
	}

	private void Update()
	{
		if (!m_Initialized)
			return;
		HandleKeys();
		if (m_TargetAimRefreshFrames > 0)
		{
			m_TargetAimRefreshFrames--;
			RefreshTargetAimPoints();
		}

		UpdateCoverUsefulness(Time.time, false);
		UpdateCoverEdgeLean(Time.time, false);
		AdvanceCoverTransitions(Time.deltaTime);
		UpdateTargetTracking();
		UpdateDetachStates();
		ReconcileBlindLeftWeapons();
		UpdateBlindReloadStates();
		UpdateAutomaticPeekModes();
		UpdateFiring();
	}

	private void LateUpdate()
	{
		if (!m_Initialized)
			return;
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (unit.Detached || !unit.HasUnit || !unit.HasSlot)
				continue;
			if (unit.Root != null && !unit.HasCoverTransition && !unit.CoverMoveActive)
			{
				bool atPeekPoint = UsesPeekPointForPosture(unit);
				Vector3 fixedPosition = ResolvePosturePosition(unit);
				fixedPosition.y = 0f;
				Vector3 fallback = atPeekPoint ? unit.PeekTargetDirection : unit.Slot.Hide.Direction;
				Vector3 direction = ResolveFacingDirection(unit, fallback);
				unit.Root.transform.SetPositionAndRotation(fixedPosition, Quaternion.LookRotation(direction, Vector3.up));
			}

			if (unit.ReadyHands != null && !unit.IsPeek && unit.ReadyHands.WantedMode != WeaponPoseMode.HighReady)
				unit.ReadyHands.SetPoseModeWanted(WeaponPoseMode.HighReady, false);
		}
	}

	private void OnDisable()
	{
		s_PanelVisible = false;
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (unit.Hitscan != null && unit.TraceHandler != null)
				unit.Hitscan.ShotTrace -= unit.TraceHandler;
			RestoreBlindLeftWeapon(unit);
			if (!unit.Detached)
				DisableFiring(unit);
		}
	}

	private void OnDestroy()
	{
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (unit.Hitscan != null && unit.TraceHandler != null)
				unit.Hitscan.ShotTrace -= unit.TraceHandler;
			RestoreBlindLeftWeapon(unit);
		}
	}

	private static void RestoreBlindLeftWeapon(UnitState _unit)
	{
		if (_unit == null)
			return;
		if (_unit.Equipment != null && _unit.Equipment.IsWeaponHeldInLeftHandForBlindLeft)
			_unit.Equipment.EndBlindLeftHandSwap();
		if (_unit.EquippedPose != null)
		{
			_unit.EquippedPose.SetCoverBlindLeft(false);
			_unit.EquippedPose.SetCoverLeftAim(false);
		}
		_unit.IsCoverLeftAim = false;
	}
	#endregion

	#region Public Methods
	public bool EnsureInitialized()
	{
		if (m_Initialized)
			return true;
		if (m_Stations == null || m_Stations.Length == 0)
		{
			Debug.LogError("[CoverShowcase] no stations configured", this);
			return false;
		}

		if (m_World == null)
			m_World = TacticalWorld.Find(null);
		if (m_World == null)
		{
			Debug.LogError("[CoverShowcase] TacticalWorld not found", this);
			return false;
		}

		if (m_UnitPrefab == null)
		{
			Debug.LogError("[CoverShowcase] Unit prefab not assigned", this);
			return false;
		}

		if (m_Weapon == null)
		{
			Debug.LogError("[CoverShowcase] weapon item not assigned", this);
			return false;
		}

		if (m_Camera == null)
			m_Camera = Camera.main;
		m_World.SetUseNewCoverSlots(true);
		m_World.CoverSlots.EnsureIndex();
		m_PeekHideTransitionSeconds = Mathf.Max(0f, m_PeekHideTransitionSeconds);
		m_Units.Clear();
		m_TotalShots = 0;
		m_TargetHits = 0;
		m_TargetActive = false;

		for (int i = 0; i < m_Stations.Length; i++)
		{
			CoverShowcaseStationSpec spec = m_Stations[i];
			var state = new UnitState { Spec = spec, StationIndex = i + 1 };
			m_Units.Add(state);
			if (spec == null)
			{
				Debug.LogError("[CoverShowcase] station " + (i + 1) + " spec is null");
				continue;
			}

			if (!TryResolveStationSlot(spec, state))
			{
				Debug.LogError("[CoverShowcase] station [" + spec.Number + "] " + spec.Title +
					": no valid cover slot found (zone=" + spec.ZoneType + " peek=" + spec.PeekKindFilter + ")");
				continue;
			}

			SpawnTargetForUnit(state);
		}

		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState state = m_Units[i];
			if (state.HasSlot && state.TargetRoot != null)
				SpawnStationUnit(state);
		}

		m_PeekPhase = true;
		UpdateCoverUsefulness(Time.time, true);
		UpdateCoverEdgeLean(Time.time, true);
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (unit.HasUnit && unit.HasSlot)
				ApplyPhaseToUnit(unit, true, true);
		}

		m_Initialized = true;
		m_TargetAimRefreshFrames = 8;
		return true;
	}

	/// <summary>Manual global Peek/Hide switch for all directly controlled showcase units.</summary>
	public void SetPeekPhase(bool _peek)
	{
		if (!EnsureInitialized())
		{
			m_PeekPhase = _peek;
			return;
		}

		m_PeekPhase = _peek;
		UpdateCoverUsefulness(Time.time, true);
		UpdateCoverEdgeLean(Time.time, true);
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (!unit.HasUnit || !unit.HasSlot || unit.Detached)
				continue;
			DisableFiring(unit);
			ApplyPhaseToUnit(unit, _peek, false);
		}
	}

	/// <summary>Selects Aiming (default) or Blind peek mode; Blind applies only to units whose cover supports it.</summary>
	public void SetPeekMode(CoverPeekMode _mode)
	{
		if (!EnsureInitialized())
		{
			m_PeekMode = _mode;
			return;
		}

		if (m_PeekMode == _mode)
			return;
		m_PeekMode = _mode;
		if (!m_PeekPhase)
			return;
		UpdateCoverUsefulness(Time.time, true);
		UpdateCoverEdgeLean(Time.time, true);
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (!unit.HasUnit || !unit.HasSlot || unit.Detached)
				continue;
			CoverPeekMode effective = ResolveEffectivePeekMode(unit, m_PeekMode);
			bool fallback = ResolveCrouchFallback(unit, m_PeekMode);
			if (unit.EffectivePeekMode == effective && unit.IsCrouchFallback == fallback)
				continue;
			DisableFiring(unit);
			ApplyPhaseToUnit(unit, true, false);
		}
	}

	public void TogglePeekMode()
	{
		SetPeekMode(m_PeekMode == CoverPeekMode.Aiming ? CoverPeekMode.Blind : CoverPeekMode.Aiming);
	}

	private static bool IsBlindLeftAvailable(UnitState _unit)
	{
		return _unit != null &&
		       _unit.Equipment != null && _unit.Equipment.isActiveAndEnabled &&
		       _unit.HandIk != null && _unit.HandIk.isActiveAndEnabled &&
		       _unit.EquippedPose != null && _unit.EquippedPose.isActiveAndEnabled &&
		       _unit.Animator != null && _unit.Animator.isActiveAndEnabled;
	}

	private static CoverPeekMode ResolveEffectivePeekMode(UnitState _unit, CoverPeekMode _selected)
	{
		if (_selected != CoverPeekMode.Blind || !_unit.SupportsBlindPeek || !_unit.CoverProtected)
			return CoverPeekMode.Aiming;
		if (_unit.BlindPoseKind == CoverBlindPoseKind.SideLeft &&
		    (_unit.BlindLeftSwapFailed || !IsBlindLeftAvailable(_unit)))
			return CoverPeekMode.Aiming;
		return CoverPeekMode.Blind;
	}

	private void ReconcileBlindLeftWeapons()
	{
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (unit.Equipment == null || !unit.Equipment.IsWeaponHeldInLeftHandForBlindLeft)
				continue;
			bool valid = unit.IsBlindPeek &&
			             unit.BlindPoseKind == CoverBlindPoseKind.SideLeft &&
			             unit.EquippedPose != null && unit.EquippedPose.IsCoverBlindLeft &&
			             IsBlindLeftAvailable(unit);
			if (!valid)
				RestoreBlindLeftWeapon(unit);
		}
	}

	private static bool ResolveCrouchFallback(UnitState _unit, CoverPeekMode _selected)
	{
		return _selected == CoverPeekMode.Blind &&
		       _unit.SupportsBlindPeek &&
		       _unit.BlindPoseKind == CoverBlindPoseKind.Overhead &&
		       !_unit.CoverProtected;
	}

	private static bool RequiresLeftAim(UnitState _unit)
	{
		return _unit != null && _unit.FixedPeekEnabled && _unit.FixedPeekLeanSide < 0 && _unit.CoverLeanNeeded;
	}

	private static bool ResolveLeftAim(UnitState _unit, bool _peek, bool _blind, bool _crouchFallback)
	{
		return _peek && !_blind && !_crouchFallback && RequiresLeftAim(_unit);
	}

	private static bool IsBlindSidePose(CoverBlindPoseKind _kind)
	{
		return _kind == CoverBlindPoseKind.SideRight || _kind == CoverBlindPoseKind.SideLeft;
	}

	private static string ResolveBlindStateName(UnitState _unit)
	{
		switch (_unit.BlindPoseKind)
		{
			case CoverBlindPoseKind.SideRight: return CoverHidePose.BlindRightStateName;
			case CoverBlindPoseKind.SideLeft: return CoverHidePose.BlindLeftStateName;
			default: return CoverHidePose.OverheadStateName;
		}
	}

	private static Vector3 ResolveBlindPosition(UnitState _unit)
	{
		switch (_unit.BlindPoseKind)
		{
			case CoverBlindPoseKind.SideRight: return _unit.BlindRightPosition;
			case CoverBlindPoseKind.SideLeft: return _unit.BlindLeftPosition;
			default: return _unit.HideTargetPosition;
		}
	}

	private static Vector3 ResolvePosturePosition(UnitState _unit)
	{
		if (!_unit.IsPeek || _unit.IsCrouchFallback)
			return _unit.HideTargetPosition;
		if (_unit.IsBlindPeek && IsBlindSidePose(_unit.BlindPoseKind))
			return ResolveBlindPosition(_unit);
		return _unit.PeekTargetPosition;
	}

	private static bool UsesPeekPointForPosture(UnitState _unit)
	{
		return _unit.IsPeek &&
		       !_unit.IsCrouchFallback &&
		       (!_unit.IsBlindPeek || IsBlindSidePose(_unit.BlindPoseKind));
	}

	public void SetTargetActive(bool _active)
	{
		if (!EnsureInitialized())
			return;
		if (m_TargetActive == _active)
			return;
		m_TargetActive = _active;
		if (!_active)
		{
			for (int i = 0; i < m_Units.Count; i++)
				if (!m_Units[i].Detached)
					DisableFiring(m_Units[i]);
		}
	}

	public void ToggleTargetActive()
	{
		SetTargetActive(!m_TargetActive);
	}

	/// <summary>Returns all manually detached units to their showcase slots and current manual phase.</summary>
	public void ResetToSlots()
	{
		if (!EnsureInitialized())
			return;
		UpdateCoverUsefulness(Time.time, true);
		UpdateCoverEdgeLean(Time.time, true);
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (!unit.HasUnit || !unit.HasSlot)
				continue;
			if (unit.Member != null)
				unit.Member.HardStop();
			unit.Detached = false;
			DisableFiring(unit);
			if (unit.Discipline != null)
				unit.Discipline.enabled = false;
			if (unit.Selector != null && unit.TargetRoot != null && !unit.IsPeek)
			{
				unit.Selector.SetSelectionSuppressedForDiagnostics(true);
				unit.Selector.SetSelectedTargetForDiagnostics(null, Vector3.zero);
			}
			else if (unit.Selector != null && unit.TargetRoot != null)
			{
				unit.Selector.SetSelectedTargetForDiagnostics(unit.TargetRoot.transform, unit.TargetAimPoint);
			}

			if (unit.Agent != null)
				unit.Agent.enabled = true;
			ApplyPhaseToUnit(unit, m_PeekPhase, true);
		}
	}

	public bool IsUnitPoseReadyForFire(int _index)
	{
		if (_index < 0 || _index >= m_Units.Count)
			return false;
		UnitState unit = m_Units[_index];
		return unit.HasUnit && unit.HasSlot && !unit.Detached && IsPoseReadyForFire(unit);
	}

	public void SetUnitTargetAngle(int _index, float _angleDegrees)
	{
		if (_index < 0 || _index >= m_Units.Count)
			return;
		SetStationTargetAngle(m_Units[_index], _angleDegrees);
	}
	#endregion

	#region Setup
	private UnitSpawnLoadout BuildLoadout()
	{
		int spare = Mathf.Clamp(m_SpareMagazines, 0, 24);
		var bag = new ItemDefinition[spare];
		for (int i = 0; i < spare; i++)
			bag[i] = m_Magazine;
		return new UnitSpawnLoadout(m_Weapon, null, m_Backpack, bag, Array.Empty<ItemDefinition>(), m_Ammo, -1, true);
	}

	private bool TryResolveStationSlot(CoverShowcaseStationSpec _spec, UnitState _state)
	{
		CoverSlotService slots = m_World.CoverSlots;
		if (slots == null || _spec.Anchor == null)
			return false;
		_state.BayMinX = _spec.BayMinX;
		_state.BayMaxX = _spec.BayMaxX;
		_state.FixedPeekEnabled = _spec.FixedPeekEnabled;
		_state.FixedPeekLeanLevel = _spec.FixedPeekLeanLevel;
		_state.FixedPeekLeanSide = _spec.FixedPeekLeanSide;
		_state.TargetOrbitCenter = _spec.TargetOrbitCenter;
		_state.TargetOrbitCenter.y = 0f;
		_state.TargetOrbitRadius = Mathf.Max(0.5f, _spec.TargetOrbitRadius);
		_state.TargetAngleDegrees = _spec.TargetAngleDegrees;

		Bounds bounds;
		Collider[] colliders = _spec.Anchor.GetComponentsInChildren<Collider>(true);
		if (colliders.Length == 0)
			bounds = new Bounds(_spec.Anchor.position, new Vector3(1f, 1f, 1f));
		else
		{
			bounds = colliders[0].bounds;
			for (int c = 1; c < colliders.Length; c++)
				if (colliders[c] != null)
					bounds.Encapsulate(colliders[c].bounds);
		}

		m_CandidateSlots.Clear();
		IReadOnlyList<BakedProtectionZoneRecord> records = m_World.Zones;
		int totalSlots = 0;
		Vector3 anchorPosition = _spec.Anchor.position;
		for (int r = 0; r < records.Count; r++)
		{
			ProtectionZone zone = records[r].ToZone();
			if (zone == null)
				continue;
			Vector3 center = zone.Center;
			if (_spec.ZoneCenterTolerance > 0f)
			{
				if (PlanarDistance(center, anchorPosition) > _spec.ZoneCenterTolerance)
					continue;
			}
			else
			{
				float pad = _spec.SlotSearchPadding;
				bool near = center.x >= bounds.min.x - pad && center.x <= bounds.max.x + pad &&
				            center.z >= bounds.min.z - pad && center.z <= bounds.max.z + pad;
				if (!near)
					continue;
			}

			if (_spec.RestrictZoneType && zone.GeometryType != _spec.ZoneType)
				continue;
			int count = slots.GetZoneSlots(zone.ZoneId, m_SlotScratch);
			if (count <= 0)
				continue;
			totalSlots += count;
			for (int s = 0; s < m_SlotScratch.Count; s++)
			{
				CoverSlot slot = m_SlotScratch[s];
				if (!_spec.AcceptsPeekKind(slot.Peek.Kind))
					continue;
				Vector3 direction = slot.Peek.Direction;
				direction.y = 0f;
				if (direction.sqrMagnitude < 0.0001f)
					continue;
				direction.Normalize();
				if (direction.z < 0.35f)
					continue;
				m_CandidateSlots.Add(slot);
			}
		}

		if (m_CandidateSlots.Count == 0)
			return false;
		m_CandidateSlots.Sort(s_CandidateComparison);
		CoverSlot chosen = m_CandidateSlots[0];

		Vector3 anchor = chosen.Anchor;
		anchor.y = 0f;
		Vector3 facing = chosen.Facing;
		facing.y = 0f;
		if (facing.sqrMagnitude < 0.0001f)
			facing = Vector3.forward;
		facing.Normalize();
		Vector3 right = Vector3.Cross(Vector3.up, facing);

		_state.HasSlot = true;
		_state.Slot = chosen;
		CoverBlindPoseKind blindPoseKind = CoverBlindPoseKind.None;
		if (ArenaCoverSpec.SupportsStandingHideOverheadFire(chosen.ProtectionHeight))
			blindPoseKind = CoverBlindPoseKind.Overhead;
		else if (chosen.Peek.Kind == CoverPeekKind.SideLeft &&
		         ArenaCoverSpec.SupportsStandingBlindSideFire(chosen.ProtectionHeight, chosen.Peek.Kind))
			blindPoseKind = CoverBlindPoseKind.SideLeft;
		else if (chosen.Peek.Kind == CoverPeekKind.SideRight &&
		         ArenaCoverSpec.SupportsStandingBlindSideFire(chosen.ProtectionHeight, chosen.Peek.Kind))
			blindPoseKind = CoverBlindPoseKind.SideRight;
		_state.BlindPoseKind = blindPoseKind;
		_state.SupportsBlindPeek = blindPoseKind != CoverBlindPoseKind.None;
		_state.EffectivePeekMode = CoverPeekMode.Aiming;
		_state.ZoneId = chosen.ZoneId;
		_state.StationSlotCount = totalSlots;
		_state.SelectedSideSlotCount = chosen.Capacity;
		_state.FixedPeekPosition = _spec.FixedPeekEnabled
			? new Vector3(anchor.x + right.x * _spec.FixedPeekRightOffset + facing.x * _spec.FixedPeekForwardOffset,
				0f,
				anchor.z + right.z * _spec.FixedPeekRightOffset + facing.z * _spec.FixedPeekForwardOffset)
			: chosen.Peek.Position;
		_state.FixedPeekPosition.y = 0f;
		_state.PeekTargetPosition = _state.FixedPeekPosition;
		_state.PeekTargetDirection = chosen.Peek.Direction;
		_state.HideTargetPosition = chosen.Hide.Position + _spec.HidePositionOffset;
		_state.HideTargetPosition.y = 0f;
		_state.BlindRightPosition = _state.PeekTargetPosition
		                            - right * ArenaCoverSpec.BlindRightRootInsetMeters
		                            - facing * ArenaCoverSpec.BlindRightRootBackOffsetMeters;
		_state.BlindRightPosition.y = 0f;
		_state.BlindLeftPosition = _state.PeekTargetPosition
		                           + right * ArenaCoverSpec.BlindLeftRootInsetMeters
		                           - facing * ArenaCoverSpec.BlindLeftRootBackOffsetMeters;
		_state.BlindLeftPosition.y = 0f;
		_state.BlindLeftSwapFailed = false;
		BuildCoverProtectionFrame(_state, in chosen, bounds);
		BuildCoverEdgePeekFrame(_state);
		return true;
	}

	private static void BuildCoverEdgePeekFrame(UnitState _state)
	{
		_state.HasCoverEdgePeekFrame = false;
		_state.CoverLeanNeeded = false;
		_state.CoverEdgePeekVerdict = CoverEdgePeekVerdict.InvalidFrame;
		_state.CoverEdgePeekTracker.Reset();
		if (!_state.HasCoverProtectionFrame || !_state.FixedPeekEnabled || _state.FixedPeekLeanLevel <= 0)
			return;
		int side = _state.FixedPeekLeanSide != 0 ? _state.FixedPeekLeanSide : 1;
		if (!CoverEdgePeekMath.TryBuildFrame(
			    in _state.CoverProtectionFrame,
			    _state.PeekTargetPosition,
			    CoverSlotSpec.StandingEyeHeight,
			    side,
			    out CoverEdgePeekFrame edgeFrame))
			return;
		_state.CoverEdgePeekFrame = edgeFrame;
		_state.HasCoverEdgePeekFrame = true;
	}

	private static void BuildCoverProtectionFrame(UnitState _state, in CoverSlot _slot, Bounds _bounds)
	{
		_state.HasCoverProtectionFrame = false;
		_state.CoverProtected = false;
		_state.CoverProtectionVerdict = CoverProtectionVerdict.InvalidFrame;
		_state.CoverProtectionTracker.Reset();
		Vector3 forward = _slot.Facing;
		forward.y = 0f;
		if (forward.sqrMagnitude < 0.001f)
		{
			forward = _slot.Peek.Direction;
			forward.y = 0f;
		}
		if (forward.sqrMagnitude < 0.001f)
			return;
		forward.Normalize();
		Vector3 right = Vector3.Cross(Vector3.up, forward);
		float halfWidth = Mathf.Abs(right.x) * _bounds.extents.x + Mathf.Abs(right.z) * _bounds.extents.z;
		Vector3 planePoint = _bounds.size.sqrMagnitude > 1e-6f
			? new Vector3(_bounds.center.x, 0f, _bounds.center.z)
			: _slot.Anchor + forward * CoverSlotSpec.Standoff;
		if (!CoverProtectionMath.TryBuildFrame(in _slot, _state.HideTargetPosition, planePoint, halfWidth,
			    out CoverProtectionFrame frame))
			return;
		_state.CoverProtectionFrame = frame;
		_state.HasCoverProtectionFrame = true;
	}

	private void SpawnTargetForUnit(UnitState _state)
	{
		Vector3 position = ResolveOrbitPosition(_state, _state.TargetAngleDegrees);
		Quaternion rotation = ResolveOrbitRotation(_state, position);
		GameObject target = Instantiate(m_UnitPrefab, position, rotation, transform);
		target.name = "CoverShowcaseTarget_" + _state.Spec.Number;
		target.SetActive(true);
		UnitFactionConfigurator configurator = target.GetComponent<UnitFactionConfigurator>();
		if (configurator == null)
			configurator = target.AddComponent<UnitFactionConfigurator>();
		var config = new UnitSpawnConfig(
			UnitTeamId.Enemy,
			new UnitSpawnLoadout(),
			false,
			"Target_" + _state.Spec.Number,
			MissionPrepUnitArmorVisualController.LightArmorIndex,
			1,
			0f,
			UnitBodyMeshArchetype.Insurgent);
		configurator.Configure(config);
		configurator.ApplyConfiguration();
		DisableTargetAutonomy(target);
		DamageableTarget damageable = target.GetComponent<DamageableTarget>();
		if (damageable == null)
			damageable = target.GetComponentInChildren<DamageableTarget>(true);
		if (damageable != null)
			damageable.SetInvulnerable(true);
		Animator animator = target.GetComponentInChildren<Animator>(true);
		if (animator != null)
			animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
		ForceNearPresentation(target);
		_state.TargetRoot = target;
		_state.TargetAimPoint = ResolveTargetAimPoint(target);
		_state.TargetAimLocalOffset = target.transform.InverseTransformPoint(_state.TargetAimPoint);
	}

	private static void UpdateTargetAimPoint(UnitState _unit)
	{
		if (_unit.TargetRoot != null)
			_unit.TargetAimPoint = _unit.TargetRoot.transform.TransformPoint(_unit.TargetAimLocalOffset);
	}

	private Vector3 ResolveOrbitPosition(UnitState _unit, float _angleDegrees)
	{
		float radians = _angleDegrees * Mathf.Deg2Rad;
		Vector3 center = _unit.TargetOrbitCenter;
		return new Vector3(center.x + Mathf.Sin(radians) * _unit.TargetOrbitRadius, 0f,
			center.z + Mathf.Cos(radians) * _unit.TargetOrbitRadius);
	}

	private static Quaternion ResolveOrbitRotation(UnitState _unit, Vector3 _position)
	{
		Vector3 toward = _unit.TargetOrbitCenter - _position;
		toward.y = 0f;
		if (toward.sqrMagnitude < 0.0001f)
			return Quaternion.LookRotation(Vector3.back, Vector3.up);
		return Quaternion.LookRotation(toward.normalized, Vector3.up);
	}

	private static void DisableTargetAutonomy(GameObject _root)
	{
		UnitAIController ai = _root.GetComponentInChildren<UnitAIController>(true);
		if (ai != null)
			ai.enabled = false;
		UnitEnemyScenarioController scenario = _root.GetComponentInChildren<UnitEnemyScenarioController>(true);
		if (scenario != null)
			scenario.enabled = false;
		EnemyPatrolAI patrol = _root.GetComponentInChildren<EnemyPatrolAI>(true);
		if (patrol != null)
			patrol.enabled = false;
		UnitClickToMove clickToMove = _root.GetComponentInChildren<UnitClickToMove>(true);
		if (clickToMove != null)
			clickToMove.enabled = false;
		UnitNavLocomotionDriver driver = _root.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		if (driver != null)
			driver.enabled = false;
		NavMeshAgent agent = _root.GetComponentInChildren<NavMeshAgent>(true);
		if (agent != null)
			agent.enabled = false;
		RtsUnitMember member = _root.GetComponentInChildren<RtsUnitMember>(true);
		if (member != null)
			member.enabled = false;
	}

	private Vector3 ResolveTargetAimPoint(GameObject _targetRoot)
	{
		if (_targetRoot == null)
			return Vector3.zero;
		UnitBodyHitZone[] zones = _targetRoot.GetComponentsInChildren<UnitBodyHitZone>(true);
		UnitBodyHitZone fallback = null;
		for (int i = 0; i < zones.Length; i++)
		{
			UnitBodyHitZone zone = zones[i];
			if (zone == null)
				continue;
			if (fallback == null)
				fallback = zone;
			if (zone.BodyPart != BodyPartType.Chest)
				continue;
			Collider chest = zone.GetComponent<Collider>();
			if (chest != null)
				return chest.bounds.center;
		}

		if (fallback != null)
		{
			Collider collider = fallback.GetComponent<Collider>();
			if (collider != null)
				return collider.bounds.center;
		}

		return _targetRoot.transform.position + Vector3.up * c_TargetChestHeight;
	}

	private void RefreshTargetAimPoints()
	{
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (unit.TargetRoot == null)
				continue;
			Vector3 previousPoint = unit.TargetAimPoint;
			UpdateTargetAimPoint(unit);
			Vector3 point = unit.TargetAimPoint;
			if ((point - previousPoint).sqrMagnitude < c_TargetAimRefreshEpsilon)
				continue;
			if (unit.Selector != null && unit.IsPeek && unit.EquippedPose != null &&
			    !unit.EquippedPose.IsCoverHidden)
				unit.Selector.SetSelectedTargetForDiagnostics(unit.TargetRoot.transform, unit.TargetAimPoint);
		}
	}

	private void SpawnStationUnit(UnitState _state)
	{
		CoverSlot slot = _state.Slot;
		Vector3 position = _state.PeekTargetPosition;
		position.y = 0f;
		Vector3 direction = slot.Peek.Direction;
		direction.y = 0f;
		if (direction.sqrMagnitude < 0.0001f)
			direction = Vector3.forward;
		Quaternion rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
		GameObject root = Instantiate(m_UnitPrefab, position, rotation, transform);
		root.name = "CoverUnit_" + _state.Spec.Number + "_" + _state.Spec.Title;
		root.SetActive(true);
		UnitFactionConfigurator configurator = root.GetComponent<UnitFactionConfigurator>();
		if (configurator == null)
			configurator = root.AddComponent<UnitFactionConfigurator>();
		var config = new UnitSpawnConfig(
			UnitTeamId.Player,
			BuildLoadout(),
			true,
			root.name,
			MissionPrepUnitArmorVisualController.LightArmorIndex,
			0,
			0f,
			UnitBodyMeshArchetype.Soldier);
		configurator.Configure(config);
		configurator.ApplyConfiguration();
		configurator.ActivateSpawnedControl();
		PopulateUnitState(_state, root);
		ConfigureUnitForShowcase(_state);
	}

	private void PopulateUnitState(UnitState _state, GameObject _root)
	{
		_state.Root = _root;
		_state.Member = _root.GetComponentInChildren<RtsUnitMember>(true);
		_state.Driver = _root.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		_state.Equipment = _root.GetComponentInChildren<UnitEquipment>(true);
		_state.Stance = _root.GetComponentInChildren<UnitAnimatorStance>(true);
		_state.ReadyHands = _root.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		_state.EquippedPose = _root.GetComponentInChildren<UnitEquippedWeaponPose>(true);
		_state.HandIk = _root.GetComponentInChildren<AnimatorHandIk>(true);
		_state.SpineLean = _root.GetComponentInChildren<UnitSpineLean>(true);
		_state.Animator = _root.GetComponentInChildren<Animator>(true);
		_state.Fire = _root.GetComponentInChildren<UnitWeaponFireController>(true);
		_state.Reload = _root.GetComponentInChildren<UnitWeaponReloadController>(true);
		_state.Selector = _root.GetComponentInChildren<TargetSelector>(true);
		_state.Runtime = _root.GetComponentInChildren<UnitWeaponRuntime>(true);
		_state.Hitscan = _root.GetComponentInChildren<UnitWeaponHitscanShooting>(true);
		_state.Discipline = _root.GetComponentInChildren<UnitWeaponFireDisciplineController>(true);
		_state.Busy = _root.GetComponentInChildren<UnitBusyState>(true);
		_state.Consciousness = _root.GetComponentInChildren<UnitConsciousness>(true);
		_state.Health = _root.GetComponentInChildren<UnitHealth>(true);
		_state.Agent = _root.GetComponentInChildren<NavMeshAgent>(true);
		if (_state.Animator != null)
		{
			_state.HideLayerIndex = _state.Animator.GetLayerIndex(CoverHidePose.LayerName);
			_state.ArmsLayerIndex = _state.Animator.GetLayerIndex(CoverHidePose.ArmsLayerName);
			_state.HoldLayerIndex = _state.Animator.GetLayerIndex(UnitEquippedWeaponPose.WeaponHoldLayerName);
			_state.Head = _state.Animator.GetBoneTransform(HumanBodyBones.Head);
		}
	}

	private void ConfigureUnitForShowcase(UnitState _state)
	{
		UnitAIController ai = _state.Root.GetComponentInChildren<UnitAIController>(true);
		if (ai != null)
			ai.enabled = false;
		CombatReadinessController readiness = _state.Root.GetComponentInChildren<CombatReadinessController>(true);
		if (readiness != null)
			readiness.enabled = false;

		if (_state.Hitscan != null)
		{
			UnitState captured = _state;
			_state.TraceHandler = _trace => HandleShotTrace(captured, _trace);
			_state.Hitscan.ShotTrace += _state.TraceHandler;
		}

		if (_state.Animator != null)
			_state.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
		ForceNearPresentation(_state.Root);
		if (_state.Fire != null)
		{
			_state.Fire.RequireVisibleTarget = true;
			_state.Fire.StopFiring();
		}

		if (_state.Discipline != null)
			_state.Discipline.enabled = false;
		if (_state.Driver != null)
			_state.Driver.ExternalRootFacingOwned = true;
		if (_state.Agent != null)
		{
			_state.Agent.enabled = true;
			_state.Agent.isStopped = true;
			_state.Agent.updatePosition = false;
			_state.Agent.updateRotation = false;
		}

		if (_state.Selector != null && _state.TargetRoot != null)
			_state.Selector.SetSelectedTargetForDiagnostics(_state.TargetRoot.transform, _state.TargetAimPoint);
	}

	private static void ForceNearPresentation(GameObject _root)
	{
		if (_root == null)
			return;
		UnitPresentationHub hub = _root.GetComponentInChildren<UnitPresentationHub>(true);
		if (hub == null)
			hub = UnitPresentationHub.Ensure(_root);
		if (hub != null)
		{
			hub.SetForcePresentation(true);
			hub.SetLodOverride(PresentationLodBand.Near, true);
			hub.RegisterWithScheduler();
		}

		AnimatorHandIk handIk = _root.GetComponentInChildren<AnimatorHandIk>(true);
		if (handIk == null)
			return;
		UnitPresentationHub ikHub = handIk.GetComponent<UnitPresentationHub>();
		if (ikHub == null)
			ikHub = UnitPresentationHub.Ensure(handIk.gameObject);
		if (ikHub != null)
		{
			ikHub.SetForcePresentation(true);
			ikHub.SetLodOverride(PresentationLodBand.Near, true);
			ikHub.RegisterWithScheduler();
		}
	}
	#endregion

	#region Phase, Tracking And Fire
	private static CoverStance ResolveHideStance(UnitState _unit)
	{
		return _unit.FixedPeekEnabled ? CoverStance.Standing : _unit.Slot.Hide.Stance;
	}

	private static string ResolveHideArmsState(UnitState _unit)
	{
		bool standing = _unit.FixedPeekEnabled || _unit.Slot.Hide.Stance == CoverStance.Standing;
		return standing ? CoverHidePose.ArmsHighReadyStateName : CoverHidePose.ArmsCrouchHighReadyStateName;
	}

	private void RefreshPeekTarget(UnitState _unit)
	{
		if (!_unit.HasSlot)
			return;
		_unit.PeekTargetPosition = _unit.FixedPeekEnabled ? _unit.FixedPeekPosition : _unit.Slot.Peek.Position;
		_unit.PeekTargetPosition.y = 0f;
		_unit.PeekTargetDirection = _unit.Slot.Peek.Direction;
	}

	private void SetStationTargetAngle(UnitState _unit, float _angleDegrees)
	{
		if (_unit.Detached || _unit.TargetRoot == null || _unit.Spec == null)
			return;
		float min = _unit.Spec.TargetSliderMinAngleDegrees;
		float max = _unit.Spec.TargetSliderMaxAngleDegrees;
		_unit.TargetAngleDegrees = Mathf.Clamp(_angleDegrees, min, max);
		Vector3 position = ResolveOrbitPosition(_unit, _unit.TargetAngleDegrees);
		_unit.TargetRoot.transform.SetPositionAndRotation(position, ResolveOrbitRotation(_unit, position));
		UpdateTargetAimPoint(_unit);
		if (_unit.IsPeek && _unit.Selector != null && _unit.EquippedPose != null &&
		    !_unit.EquippedPose.IsCoverHidden)
			_unit.Selector.SetSelectedTargetForDiagnostics(_unit.TargetRoot.transform, _unit.TargetAimPoint);
		m_TargetAimRefreshFrames = Mathf.Max(m_TargetAimRefreshFrames, 2);
	}

	private static Vector3 ResolveFacingDirection(UnitState _unit, Vector3 _fallback)
	{
		Vector3 direction = _fallback;
		if (_unit.Root != null && _unit.TargetRoot != null)
		{
			Vector3 toward = _unit.TargetRoot.transform.position - _unit.Root.transform.position;
			toward.y = 0f;
			if (toward.sqrMagnitude > 0.0001f)
				direction = toward;
		}

		direction.y = 0f;
		if (direction.sqrMagnitude <= 0.0001f)
			direction = Vector3.forward;
		return direction.normalized;
	}

	private void UpdateTargetTracking()
	{
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (unit.Detached || !unit.HasUnit || !unit.HasSlot || unit.Root == null)
				continue;
			bool atPeekPoint = UsesPeekPointForPosture(unit);
			Vector3 fallback = atPeekPoint ? unit.PeekTargetDirection : unit.Slot.Hide.Direction;
			Vector3 direction = ResolveFacingDirection(unit, fallback);
			if (atPeekPoint)
				unit.PeekTargetDirection = direction;
			unit.TargetLineOfFireClear = unit.IsBlindPeek
				? IsBlindTargetLineOfFireClear(unit)
				: IsTargetLineOfFireClear(unit);
			if (!unit.HasCoverTransition && !unit.CoverMoveActive)
			{
				Vector3 position = ResolvePosturePosition(unit);
				position.y = 0f;
				unit.Root.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction, Vector3.up));
			}

			ApplyPeekLean(unit, unit.IsPeek);
		}
	}

	private static bool IsTargetLineOfFireClear(UnitState _unit)
	{
		if (_unit.TargetRoot == null || _unit.Root == null)
			return false;
		Vector3 eye;
		if (_unit.Head != null)
		{
			eye = _unit.Head.position;
		}
		else
		{
			float eyeHeight = _unit.Slot.Peek.ObservationPoint.y;
			if (eyeHeight <= 0.1f)
				eyeHeight = CoverSlotSpec.StandingEyeHeight;
			Vector3 origin = _unit.Root.transform.position;
			eye = new Vector3(origin.x, eyeHeight, origin.z);
		}
		Vector3 delta = _unit.TargetAimPoint - eye;
		float distance = delta.magnitude;
		if (distance < 0.1f)
			return true;
		return !Physics.Raycast(eye, delta / distance, distance, c_StaticMask, QueryTriggerInteraction.Ignore);
	}

	private static bool IsBlindTargetLineOfFireClear(UnitState _unit)
	{
		if (_unit.TargetRoot == null || _unit.Root == null || _unit.Equipment == null)
			return false;
		EquippedWeapon weapon = _unit.Equipment.EquippedWeapon;
		Transform fireOrigin = weapon != null ? weapon.FireOriginTransform : null;
		if (fireOrigin == null)
			return false;
		Vector3 muzzle = fireOrigin.position;
		if (IsBlindSidePose(_unit.BlindPoseKind))
		{
			Vector3 chest = _unit.Root.transform.position + Vector3.up * 1.2f;
			if (Physics.Linecast(chest, muzzle, c_StaticMask, QueryTriggerInteraction.Ignore))
				return false;
		}
		else
		{
			if (_unit.Slot.ProtectionHeight > ArenaCoverSpec.StandingHideOverheadFireMaxHeight)
				return false;
			float minMuzzleY = _unit.Slot.ProtectionHeight + ArenaCoverSpec.StandingHideOverheadFireClearanceMeters;
			if (_unit.Root.transform.InverseTransformPoint(muzzle).y < minMuzzleY)
				return false;
		}
		Vector3 delta = _unit.TargetAimPoint - muzzle;
		float distance = delta.magnitude;
		if (distance < 0.1f)
			return true;
		return !Physics.Raycast(muzzle, delta / distance, distance, c_StaticMask, QueryTriggerInteraction.Ignore);
	}

	private static void ApplyPeekLean(UnitState _unit, bool _peek)
	{
		if (_unit.SpineLean == null)
			return;
		if (_peek && (_unit.IsBlindPeek || _unit.IsCrouchFallback))
		{
			_unit.SpineLean.SetLeanLevel(0, 0);
			return;
		}
		if (_peek && _unit.FixedPeekEnabled)
		{
			if (!_unit.CoverLeanNeeded)
			{
				_unit.SpineLean.SetLeanLevel(0, 0);
				return;
			}
			int side = _unit.FixedPeekLeanSide != 0 ? _unit.FixedPeekLeanSide : 1;
			_unit.SpineLean.SetLeanLevel(_unit.FixedPeekLeanLevel, side);
			return;
		}

		if (_peek && _unit.Slot.Peek.Kind == CoverPeekKind.SideLeft)
			_unit.SpineLean.SetLeanLevel(c_SpineLeanLevel, -1);
		else if (_peek && _unit.Slot.Peek.Kind == CoverPeekKind.SideRight)
			_unit.SpineLean.SetLeanLevel(c_SpineLeanLevel, 1);
		else
			_unit.SpineLean.SetLeanLevel(0, 0);
	}

	private void UpdateCoverUsefulness(float _nowSeconds, bool _forceEvaluation)
	{
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (unit.Detached || !unit.HasUnit || !unit.HasSlot || !unit.HasCoverProtectionFrame)
				continue;
			bool hasTarget = unit.TargetRoot != null;
			CoverProtectionMath.UpdateIfNeeded(
				unit.CoverProtectionFrame,
				unit.TargetAimPoint,
				hasTarget,
				_nowSeconds,
				c_CoverUsefulnessRefreshSeconds,
				CoverProtectionSettings.Default,
				ref unit.CoverProtectionTracker,
				out CoverProtectionVerdict verdict,
				_forceEvaluation);
			unit.CoverProtected = unit.CoverProtectionTracker.IsProtected;
			unit.CoverProtectionVerdict = verdict;
		}
	}

	private void UpdateCoverEdgeLean(float _nowSeconds, bool _forceEvaluation)
	{
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (unit.Detached || !unit.HasUnit || !unit.HasSlot || !unit.HasCoverEdgePeekFrame)
				continue;
			bool hasTarget = unit.TargetRoot != null;
			CoverEdgePeekMath.UpdateIfNeeded(
				unit.CoverEdgePeekFrame,
				unit.TargetAimPoint,
				hasTarget,
				_nowSeconds,
				c_CoverUsefulnessRefreshSeconds,
				CoverEdgePeekSettings.Default,
				ref unit.CoverEdgePeekTracker,
				out CoverEdgePeekVerdict verdict,
				_forceEvaluation);
			unit.CoverLeanNeeded = unit.CoverEdgePeekTracker.NeedsLean;
			unit.CoverEdgePeekVerdict = verdict;
		}
	}

	private void UpdateAutomaticPeekModes()
	{
		if (!m_PeekPhase)
			return;
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (!unit.HasUnit || !unit.HasSlot || unit.Detached || !unit.IsPeek)
				continue;
			if (unit.HasCoverTransition || unit.IsBlindReloading)
				continue;
			CoverPeekMode desired = ResolveEffectivePeekMode(unit, m_PeekMode);
			bool desiredFallback = ResolveCrouchFallback(unit, m_PeekMode);
			bool desiredLeftAim = desired != CoverPeekMode.Blind && !desiredFallback && RequiresLeftAim(unit);
			bool blindLeftBroken = unit.IsBlindPeek && unit.BlindPoseKind == CoverBlindPoseKind.SideLeft &&
			                       (unit.Equipment == null || !unit.Equipment.IsWeaponHeldInLeftHandForBlindLeft ||
			                        unit.EquippedPose == null || !unit.EquippedPose.IsCoverBlindLeft);
			if (desired == unit.EffectivePeekMode && desiredFallback == unit.IsCrouchFallback &&
			    desiredLeftAim == unit.IsCoverLeftAim && !blindLeftBroken)
				continue;
			DisableFiring(unit);
			ApplyPhaseToUnit(unit, true, false);
		}
	}

	private void ApplyPhaseToUnit(UnitState _unit, bool _peek, bool _immediate)
	{
		_unit.IsBlindReloading = false;
		_unit.IsPeek = _peek;
		if (!_peek || m_PeekMode != CoverPeekMode.Blind)
			_unit.BlindLeftSwapFailed = false;
		_unit.EffectivePeekMode = _peek ? ResolveEffectivePeekMode(_unit, m_PeekMode) : CoverPeekMode.Aiming;
		bool blind = _unit.IsBlindPeek;
		if (blind && _unit.BlindPoseKind == CoverBlindPoseKind.SideLeft)
		{
			bool swapOk = _unit.Equipment != null && _unit.Equipment.TryBeginBlindLeftHandSwap();
			if (!swapOk)
			{
				_unit.BlindLeftSwapFailed = true;
				_unit.EffectivePeekMode = CoverPeekMode.Aiming;
				blind = false;
				Debug.LogWarning("[CoverShowcase] BlindLeft swap failed for station " + _unit.Spec.Number +
				                 "; falling back to Aiming");
			}
		}
		bool blindLeft = blind && _unit.BlindPoseKind == CoverBlindPoseKind.SideLeft;
		if (!blindLeft && _unit.Equipment != null && _unit.Equipment.IsWeaponHeldInLeftHandForBlindLeft)
			_unit.Equipment.EndBlindLeftHandSwap();
		bool crouchFallback = _peek && !blind && ResolveCrouchFallback(_unit, m_PeekMode);
		_unit.IsCrouchFallback = crouchFallback;
		bool leftAim = ResolveLeftAim(_unit, _peek, blind, crouchFallback);
		_unit.IsCoverLeftAim = leftAim;
		if (_unit.Driver != null)
			_unit.Driver.ExternalRootFacingOwned = true;
		RefreshPeekTarget(_unit);
		bool hide = !_peek;
		bool animate = !_immediate && m_PeekHideTransitionSeconds > 0f && _unit.Root != null;

		if (hide)
		{
			if (_unit.Selector != null)
			{
				_unit.Selector.SetSelectionSuppressedForDiagnostics(true);
				_unit.Selector.SetSelectedTargetForDiagnostics(null, Vector3.zero);
			}
		}
		else if (_immediate)
		{
			RestorePeekSelection(_unit);
		}

		if (_unit.Stance != null)
		{
			LocomotionStance stance;
			if (hide || blind || crouchFallback)
				stance = ResolveHideStance(_unit) == CoverStance.Standing ? LocomotionStance.Standing : LocomotionStance.Crouch;
			else
				stance = _unit.Slot.Peek.Stance == CoverStance.Crouch ? LocomotionStance.Crouch : LocomotionStance.Standing;
			if (_unit.Stance.CurrentStance != stance)
				_unit.Stance.RequestStance(stance);
		}

		if (_unit.ReadyHands != null)
		{
			if (hide)
			{
				if (!_unit.HasSavedWantedMode)
				{
					_unit.SavedWantedMode = _unit.ReadyHands.WantedMode;
					_unit.HasSavedWantedMode = true;
				}

				_unit.ReadyHands.SetPoseModeWanted(WeaponPoseMode.HighReady, false);
			}
			else
			{
				_unit.HasSavedWantedMode = false;
				_unit.ReadyHands.SetPoseModeWanted(WeaponPoseMode.Aiming, false);
			}
		}

		if (_unit.EquippedPose != null)
		{
			if (hide)
			{
				_unit.EquippedPose.SetCoverBlindLeft(false);
				_unit.EquippedPose.SetCoverLeftAim(false);
				_unit.EquippedPose.SetCoverOverhead(false);
				_unit.EquippedPose.SetCoverHidden(true);
				_unit.EquippedPose.SetWeaponHoldSuppressed(
					UnitEquippedWeaponPose.WeaponHoldSuppressReason.ExternalCarry, true, _immediate);
			}
			else if (blind)
			{
				_unit.EquippedPose.SetCoverHidden(false);
				_unit.EquippedPose.SetCoverLeftAim(false);
				_unit.EquippedPose.SetCoverOverhead(true);
				_unit.EquippedPose.SetCoverBlindLeft(blindLeft);
				_unit.EquippedPose.SetWeaponHoldSuppressed(
					UnitEquippedWeaponPose.WeaponHoldSuppressReason.ExternalCarry, true, true);
			}
			else
			{
				_unit.EquippedPose.SetCoverBlindLeft(false);
				_unit.EquippedPose.SetCoverLeftAim(leftAim);
				_unit.EquippedPose.SetWeaponHoldSuppressed(
					UnitEquippedWeaponPose.WeaponHoldSuppressReason.ExternalCarry, false, _immediate);
				if (_immediate)
				{
					_unit.EquippedPose.SetCoverHidden(false);
					_unit.EquippedPose.SetCoverOverhead(false);
				}
			}
		}

		if (animate)
			BeginCoverTransition(_unit, _peek, hide, blind, leftAim);
		else
			ApplyPhaseImmediate(_unit, _peek, hide, blind, leftAim);
		ApplyPeekLean(_unit, _peek);
	}

	private void BeginCoverTransition(UnitState _unit, bool _peek, bool _hide, bool _blind, bool _leftAim)
	{
		Animator animator = _unit.Animator;
		if (_hide)
		{
			if (!_unit.HideLayerStatesPrepared)
				PrepareHideLayerStates(_unit, false, false);
		}
		else if (_blind)
		{
			PrepareHideLayerStates(_unit, true, false);
		}
		else if (_leftAim)
		{
			PrepareHideLayerStates(_unit, false, true);
		}
		_unit.CoverHideStartWeight = animator != null && _unit.HideLayerIndex >= 0
			? animator.GetLayerWeight(_unit.HideLayerIndex)
			: 0f;
		_unit.CoverArmsStartWeight = animator != null && _unit.ArmsLayerIndex >= 0
			? animator.GetLayerWeight(_unit.ArmsLayerIndex)
			: 0f;
		_unit.CoverHideTargetWeight = !_hide && (_blind || _leftAim) ? 1f : 0f;
		_unit.CoverArmsTargetWeight = _hide ? 1f : 0f;
		_unit.CoverTransitionDuration = m_PeekHideTransitionSeconds;
		_unit.CoverTransitionElapsed = 0f;
		_unit.HasCoverTransition = true;
		PrepareCoverMove(_unit, _peek);
	}

	private void ApplyPhaseImmediate(UnitState _unit, bool _peek, bool _hide, bool _blind, bool _leftAim)
	{
		if (_unit.Animator != null)
		{
			if (_unit.HideLayerIndex >= 0)
			{
				if (!_hide && _blind)
				{
					_unit.Animator.SetLayerWeight(_unit.HideLayerIndex, 1f);
					_unit.Animator.CrossFadeInFixedTime(ResolveBlindStateName(_unit), 0f, _unit.HideLayerIndex, 0f);
				}
				else if (!_hide && _leftAim)
				{
					_unit.Animator.SetLayerWeight(_unit.HideLayerIndex, 1f);
					_unit.Animator.CrossFadeInFixedTime(CoverHidePose.LeftAimStateName, 0f, _unit.HideLayerIndex, 0f);
				}
				else
				{
					_unit.Animator.SetLayerWeight(_unit.HideLayerIndex, 0f);
				}
			}

			if (_unit.ArmsLayerIndex >= 0)
			{
				if (_hide)
				{
					_unit.Animator.SetLayerWeight(_unit.ArmsLayerIndex, 1f);
					_unit.Animator.CrossFadeInFixedTime(ResolveHideArmsState(_unit), 0f, _unit.ArmsLayerIndex, 0f);
				}
				else
				{
					_unit.Animator.SetLayerWeight(_unit.ArmsLayerIndex, 0f);
				}
			}

			if (_leftAim && _unit.HoldLayerIndex >= 0)
				_unit.Animator.SetLayerWeight(_unit.HoldLayerIndex, 0f);
		}

		// Only hide prepares the CoverHideArms state; blind/leftAim set the CoverHide state directly,
		// so a later Hide transition must still crossfade the Arms layer to HighReady.
		_unit.HideLayerStatesPrepared = _hide;
		_unit.CoverHideTargetWeight = !_hide && (_blind || _leftAim) ? 1f : 0f;
		_unit.CoverArmsTargetWeight = _hide ? 1f : 0f;
		_unit.CoverTransitionElapsed = 0f;
		_unit.CoverTransitionDuration = 0f;
		_unit.HasCoverTransition = false;
		bool atPeekPoint = UsesPeekPointForPosture(_unit);
		Vector3 position = ResolvePosturePosition(_unit);
		Vector3 fallback = atPeekPoint ? _unit.Slot.Peek.Direction : _unit.Slot.Hide.Direction;
		MoveUnitTo(_unit, position, ResolveFacingDirection(_unit, fallback));
	}

	private void PrepareHideLayerStates(UnitState _unit, bool _blind, bool _leftAim)
	{
		Animator animator = _unit.Animator;
		if (animator != null)
		{
			if (_blind && _unit.HideLayerIndex >= 0)
				animator.CrossFadeInFixedTime(ResolveBlindStateName(_unit), 0f, _unit.HideLayerIndex, 0f);
			else if (_leftAim && _unit.HideLayerIndex >= 0)
				animator.CrossFadeInFixedTime(CoverHidePose.LeftAimStateName, 0f, _unit.HideLayerIndex, 0f);
			if (!_blind && !_leftAim && _unit.ArmsLayerIndex >= 0)
				animator.CrossFadeInFixedTime(ResolveHideArmsState(_unit), 0f, _unit.ArmsLayerIndex, 0f);
		}

		_unit.HideLayerStatesPrepared = true;
	}

	private void AdvanceCoverTransitions(float _deltaTime)
	{
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (!unit.HasCoverTransition)
				continue;
			if (unit.Detached)
			{
				CancelCoverTransition(unit);
				continue;
			}

			unit.CoverTransitionElapsed += _deltaTime;
			float duration = Mathf.Max(0.0001f, unit.CoverTransitionDuration);
			float t = Mathf.Clamp01(unit.CoverTransitionElapsed / duration);
			float eased = t * t * (3f - 2f * t);
			Animator animator = unit.Animator;
			if (animator != null)
			{
				if (unit.HideLayerIndex >= 0)
					animator.SetLayerWeight(unit.HideLayerIndex,
						Mathf.Lerp(unit.CoverHideStartWeight, unit.CoverHideTargetWeight, eased));
				if (unit.ArmsLayerIndex >= 0)
					animator.SetLayerWeight(unit.ArmsLayerIndex,
						Mathf.Lerp(unit.CoverArmsStartWeight, unit.CoverArmsTargetWeight, eased));
			}

			if (unit.CoverMoveActive && unit.Root != null)
			{
				unit.Root.transform.SetPositionAndRotation(
					Vector3.Lerp(unit.CoverMoveStartPosition, unit.CoverMoveTargetPosition, eased),
					Quaternion.Slerp(unit.CoverMoveStartRotation, unit.CoverMoveTargetRotation, eased));
			}

			if (t >= 1f)
				CompleteCoverTransition(unit);
		}
	}

	private void CompleteCoverTransition(UnitState _unit)
	{
		_unit.HasCoverTransition = false;
		if (_unit.Animator != null)
		{
			if (_unit.HideLayerIndex >= 0)
				_unit.Animator.SetLayerWeight(_unit.HideLayerIndex, _unit.CoverHideTargetWeight);
			if (_unit.ArmsLayerIndex >= 0)
				_unit.Animator.SetLayerWeight(_unit.ArmsLayerIndex, _unit.CoverArmsTargetWeight);
		}

		FinishCoverMove(_unit);
		if (_unit.IsBlindReloading)
		{
			if (_unit.Equipment != null && _unit.Equipment.IsWeaponHeldInLeftHandForBlindLeft)
				_unit.Equipment.EndBlindLeftHandSwap();
			if (_unit.EquippedPose != null)
			{
				_unit.EquippedPose.SetCoverBlindLeft(false);
				_unit.EquippedPose.SetCoverLeftAim(false);
				_unit.EquippedPose.SetCoverHidden(false);
				_unit.EquippedPose.SetCoverOverhead(false);
			}
			_unit.HideLayerStatesPrepared = false;
			return;
		}
		if (_unit.IsPeek)
		{
			if (_unit.EquippedPose != null)
			{
				_unit.EquippedPose.SetCoverHidden(false);
				_unit.EquippedPose.SetCoverOverhead(_unit.IsBlindPeek);
				_unit.EquippedPose.SetCoverBlindLeft(_unit.IsBlindPeek && _unit.BlindPoseKind == CoverBlindPoseKind.SideLeft);
				_unit.EquippedPose.SetCoverLeftAim(_unit.IsCoverLeftAim);
			}
			_unit.HideLayerStatesPrepared = false;
			RestorePeekSelection(_unit);
			if (_unit.ReadyHands != null)
				_unit.ReadyHands.SetPoseModeWanted(WeaponPoseMode.Aiming, false);
		}
	}

	private void CancelCoverTransition(UnitState _unit)
	{
		_unit.HasCoverTransition = false;
		_unit.CoverMoveActive = false;
	}

	private void PrepareCoverMove(UnitState _unit, bool _peek)
	{
		bool atPeekPoint = UsesPeekPointForPosture(_unit);
		Vector3 position = ResolvePosturePosition(_unit);
		Vector3 fallback = atPeekPoint ? _unit.Slot.Peek.Direction : _unit.Slot.Hide.Direction;
		Vector3 direction = ResolveFacingDirection(_unit, fallback);
		position.y = 0f;
		_unit.ScriptedPosition = position;
		Quaternion rotation = Quaternion.LookRotation(direction, Vector3.up);
		_unit.CoverMoveActive = false;
		if (_unit.Root == null)
			return;

		Vector3 startPosition = _unit.Root.transform.position;
		Quaternion startRotation = _unit.Root.transform.rotation;
		if (PlanarDistance(startPosition, position) <= 0.001f &&
		    Quaternion.Angle(startRotation, rotation) <= 0.05f)
		{
			MoveUnitTo(_unit, position, direction);
			return;
		}

		_unit.CoverMoveStartPosition = startPosition;
		_unit.CoverMoveTargetPosition = position;
		_unit.CoverMoveStartRotation = startRotation;
		_unit.CoverMoveTargetRotation = rotation;
		_unit.CoverMoveActive = true;
		if (_unit.Agent != null)
		{
			_unit.Agent.isStopped = true;
			_unit.Agent.updatePosition = false;
			_unit.Agent.updateRotation = false;
		}
	}

	private void FinishCoverMove(UnitState _unit)
	{
		if (!_unit.CoverMoveActive)
			return;
		_unit.CoverMoveActive = false;
		if (_unit.Root != null)
			_unit.Root.transform.SetPositionAndRotation(_unit.CoverMoveTargetPosition, _unit.CoverMoveTargetRotation);
	}

	private void RestorePeekSelection(UnitState _unit)
	{
		if (_unit.Selector == null)
			return;
		_unit.Selector.SetSelectionSuppressedForDiagnostics(false);
		if (_unit.TargetRoot != null)
			_unit.Selector.SetSelectedTargetForDiagnostics(_unit.TargetRoot.transform, _unit.TargetAimPoint);
	}

	private void MoveUnitTo(UnitState _unit, Vector3 _position, Vector3 _direction)
	{
		_position.y = 0f;
		_unit.ScriptedPosition = _position;
		_direction.y = 0f;
		if (_direction.sqrMagnitude < 0.0001f)
			_direction = Vector3.forward;
		Quaternion rotation = Quaternion.LookRotation(_direction.normalized, Vector3.up);
		_unit.CoverMoveActive = false;
		if (_unit.Agent != null)
		{
			_unit.Agent.enabled = true;
			_unit.Agent.isStopped = true;
			_unit.Agent.updatePosition = false;
			_unit.Agent.updateRotation = false;
		}
		if (_unit.Root != null)
			_unit.Root.transform.SetPositionAndRotation(_position, rotation);
	}
	#endregion

	#region Detach And Reset
	private void UpdateDetachStates()
	{
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (unit.Detached || !unit.HasUnit || !unit.HasSlot)
				continue;
			bool moved = !unit.HasCoverTransition &&
			             PlanarDistance(unit.Root.transform.position, unit.ScriptedPosition) > c_DetachMoveDistance;
			bool ordered = unit.Member != null && (unit.Member.HasActiveDestination || unit.Member.HasQueuedCommands);
			if (!ordered && unit.Agent != null && unit.Agent.enabled &&
			    !unit.Agent.isStopped && (unit.Agent.hasPath || unit.Agent.pathPending))
				ordered = true;
			bool stanceChanged = unit.Stance != null &&
			                     (unit.Busy == null || !unit.Busy.HasReason(UnitBusyState.BusyReason.StanceTransition)) &&
			                     unit.Stance.CurrentStance != ExpectedStance(unit, m_PeekPhase);
			if (moved || ordered || stanceChanged)
				DetachUnit(unit);
		}
	}

	private void DetachUnit(UnitState _unit)
	{
		if (_unit.Detached)
			return;
		CancelCoverTransition(_unit);
		_unit.HideLayerStatesPrepared = false;
		_unit.IsBlindReloading = false;
		_unit.IsCrouchFallback = false;
		_unit.IsCoverLeftAim = false;
		_unit.CoverLeanNeeded = false;
		_unit.Detached = true;
		if (_unit.Equipment != null && _unit.Equipment.IsWeaponHeldInLeftHandForBlindLeft)
			_unit.Equipment.EndBlindLeftHandSwap();
		DisableFiring(_unit);
		if (_unit.Fire != null)
			_unit.Fire.RequireVisibleTarget = true;
		if (_unit.Discipline != null)
			_unit.Discipline.enabled = true;
		if (_unit.Selector != null)
		{
			_unit.Selector.SetSelectionSuppressedForDiagnostics(false);
			_unit.Selector.SetSelectedTargetForDiagnostics(null, Vector3.zero);
		}
		if (_unit.EquippedPose != null)
		{
			_unit.EquippedPose.SetCoverBlindLeft(false);
			_unit.EquippedPose.SetCoverLeftAim(false);
			_unit.EquippedPose.SetCoverHidden(false);
			_unit.EquippedPose.SetCoverOverhead(false);
			_unit.EquippedPose.SetWeaponHoldSuppressed(UnitEquippedWeaponPose.WeaponHoldSuppressReason.ExternalCarry, false);
		}
		_unit.EffectivePeekMode = CoverPeekMode.Aiming;
		if (_unit.Fire != null)
			_unit.Fire.RequireBarrelAlignedToFire = true;
		if (_unit.ReadyHands != null && _unit.HasSavedWantedMode)
			_unit.ReadyHands.SetPoseModeWanted(_unit.SavedWantedMode, false);
		_unit.HasSavedWantedMode = false;
		if (_unit.Driver != null)
			_unit.Driver.ExternalRootFacingOwned = false;
		if (_unit.Agent != null)
		{
			bool resumeOrder = _unit.Agent.enabled && !_unit.Agent.isStopped &&
			                    (_unit.Agent.hasPath || _unit.Agent.pathPending);
			Vector3 resumeDestination = _unit.Agent.destination;
			_unit.Agent.updatePosition = true;
			_unit.Agent.updateRotation = true;
			_unit.Agent.enabled = true;
			if (_unit.Agent.isOnNavMesh && _unit.Root != null)
			{
				_unit.Agent.Warp(_unit.Root.transform.position);
				if (resumeOrder)
				{
					_unit.Agent.isStopped = false;
					_unit.Agent.SetDestination(resumeDestination);
				}
			}
		}
		if (_unit.Animator != null && _unit.HideLayerIndex >= 0)
			_unit.Animator.SetLayerWeight(_unit.HideLayerIndex, 0f);
		if (_unit.Animator != null && _unit.ArmsLayerIndex >= 0)
			_unit.Animator.SetLayerWeight(_unit.ArmsLayerIndex, 0f);
		if (_unit.SpineLean != null)
			_unit.SpineLean.SetLeanLevel(0, 0);
	}

	private static LocomotionStance ExpectedStance(UnitState _unit, bool _peek)
	{
		if (_peek && !_unit.IsBlindPeek && !_unit.IsCrouchFallback)
			return _unit.Slot.Peek.Stance == CoverStance.Crouch ? LocomotionStance.Crouch : LocomotionStance.Standing;
		return ResolveHideStance(_unit) == CoverStance.Standing ? LocomotionStance.Standing : LocomotionStance.Crouch;
	}
	#endregion

	#region Firing
	private void UpdateBlindReloadStates()
	{
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (!unit.HasUnit || !unit.HasSlot || unit.Detached)
				continue;
			bool reloadBusy = unit.Reload != null && unit.Reload.IsReloadBusy;
			if (!unit.IsBlindReloading)
			{
				if (!unit.IsBlindPeek || !unit.SupportsBlindPeek || unit.HasCoverTransition || !reloadBusy)
					continue;
				BeginBlindReloadPose(unit);
				continue;
			}

			if (!unit.IsBlindPeek || !unit.SupportsBlindPeek)
			{
				unit.IsBlindReloading = false;
				continue;
			}
			if (reloadBusy)
				continue;
			if (unit.HasCoverTransition)
			{
				unit.HasCoverTransition = false;
				unit.CoverMoveActive = false;
				if (unit.Animator != null)
				{
					if (unit.HideLayerIndex >= 0)
						unit.Animator.SetLayerWeight(unit.HideLayerIndex, 0f);
					if (unit.ArmsLayerIndex >= 0)
						unit.Animator.SetLayerWeight(unit.ArmsLayerIndex, 0f);
				}
				unit.HideLayerStatesPrepared = false;
			}
			unit.IsBlindReloading = false;
			ApplyPhaseToUnit(unit, true, false);
		}
	}

	private void BeginBlindReloadPose(UnitState _unit)
	{
		_unit.IsBlindReloading = true;
		if (_unit.Selector != null)
		{
			_unit.Selector.SetSelectionSuppressedForDiagnostics(true);
			_unit.Selector.SetSelectedTargetForDiagnostics(null, Vector3.zero);
		}
		if (_unit.Equipment != null && _unit.Equipment.IsWeaponHeldInLeftHandForBlindLeft)
			_unit.Equipment.EndBlindLeftHandSwap();
		if (_unit.EquippedPose != null)
		{
			_unit.EquippedPose.SetCoverBlindLeft(false);
			_unit.EquippedPose.SetCoverLeftAim(false);
			_unit.EquippedPose.SetCoverHidden(false);
			_unit.EquippedPose.SetCoverOverhead(false);
			_unit.EquippedPose.SetWeaponHoldSuppressed(
				UnitEquippedWeaponPose.WeaponHoldSuppressReason.ExternalCarry, false, false);
		}
		if (_unit.ReadyHands != null)
			_unit.ReadyHands.SetPoseModeWanted(WeaponPoseMode.HighReady, false);
		Animator animator = _unit.Animator;
		_unit.CoverHideStartWeight = animator != null && _unit.HideLayerIndex >= 0
			? animator.GetLayerWeight(_unit.HideLayerIndex)
			: 0f;
		_unit.CoverArmsStartWeight = animator != null && _unit.ArmsLayerIndex >= 0
			? animator.GetLayerWeight(_unit.ArmsLayerIndex)
			: 0f;
		_unit.CoverHideTargetWeight = 0f;
		_unit.CoverArmsTargetWeight = 0f;
		_unit.CoverTransitionDuration = m_PeekHideTransitionSeconds;
		_unit.CoverTransitionElapsed = 0f;
		_unit.HasCoverTransition = m_PeekHideTransitionSeconds > 0f;
		if (_unit.HasCoverTransition)
			return;
		if (animator != null)
		{
			if (_unit.HideLayerIndex >= 0)
				animator.SetLayerWeight(_unit.HideLayerIndex, 0f);
			if (_unit.ArmsLayerIndex >= 0)
				animator.SetLayerWeight(_unit.ArmsLayerIndex, 0f);
		}
		_unit.HideLayerStatesPrepared = false;
	}

	private void UpdateFiring()
	{
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (!unit.HasUnit || !unit.HasSlot || unit.Detached)
				continue;
			bool canFire = m_TargetActive && m_PeekPhase && IsUnitAlive(unit) && IsPoseReadyForFire(unit);
			if (canFire == unit.FiringAllowed)
				continue;
			if (canFire)
				EnableFiring(unit);
			else
				DisableFiring(unit);
		}
	}

	private void EnableFiring(UnitState _unit)
	{
		if (_unit.Fire == null)
			return;
		if (_unit.Selector != null && _unit.TargetRoot != null)
			_unit.Selector.SetSelectedTargetForDiagnostics(_unit.TargetRoot.transform, _unit.TargetAimPoint);
		if (_unit.Discipline != null && !_unit.Discipline.enabled)
			_unit.Discipline.enabled = true;
		_unit.Fire.RequireVisibleTarget = false;
		_unit.Fire.RequireBarrelAlignedToFire = true;
		_unit.Fire.StartFiring();
		_unit.FiringAllowed = true;
	}

	private void DisableFiring(UnitState _unit)
	{
		if (_unit.Fire != null)
		{
			_unit.Fire.StopFiring();
			_unit.Fire.RequireVisibleTarget = true;
			_unit.Fire.RequireBarrelAlignedToFire = true;
		}

		if (!_unit.Detached && _unit.Discipline != null && _unit.Discipline.enabled)
			_unit.Discipline.enabled = false;
		_unit.FiringAllowed = false;
	}

	private static bool IsUnitAlive(UnitState _unit)
	{
		if (_unit.Health != null && _unit.Health.IsDead)
			return false;
		if (_unit.Consciousness != null && !_unit.Consciousness.CanAct)
			return false;
		return true;
	}

	private bool IsPoseReadyForFire(UnitState _unit)
	{
		if (_unit.IsBlindPeek)
			return IsBlindPoseReadyForFire(_unit);
		return IsAimingPoseReadyForFire(_unit);
	}

	private bool IsBlindPoseReadyForFire(UnitState _unit)
	{
		if (!_unit.IsBlindPeek || !_unit.SupportsBlindPeek || !_unit.CoverProtected || _unit.IsBlindReloading)
			return false;
		if (_unit.ReadyHands == null || _unit.EquippedPose == null || _unit.Animator == null)
			return false;
		if (_unit.HasCoverTransition || _unit.EquippedPose.IsCoverHidden || !_unit.EquippedPose.IsCoverOverhead)
			return false;
		if (_unit.Reload != null && _unit.Reload.IsReloadBusy)
			return false;
		if (!_unit.EquippedPose.IsWeaponHoldSuppressed)
			return false;
		if (!_unit.TargetLineOfFireClear || _unit.TargetRoot == null || _unit.Root == null)
			return false;
		Vector3 expectedBlindPosition = ResolveBlindPosition(_unit);
		if (PlanarDistance(_unit.Root.transform.position, expectedBlindPosition) > 0.05f)
			return false;
		if (_unit.SpineLean != null &&
		    (!_unit.SpineLean.IsLeanSettled || _unit.SpineLean.CurrentLeanLevel != 0 || _unit.SpineLean.CurrentLeanSide != 0))
			return false;
		if (_unit.Busy != null && _unit.Busy.HasReason(UnitBusyState.BusyReason.StanceTransition))
			return false;
		if (_unit.Stance != null && _unit.Stance.CurrentStance != ExpectedStance(_unit, true))
			return false;
		if (_unit.Animator.IsInTransition(0))
			return false;
		if (_unit.HideLayerIndex < 0 || _unit.ArmsLayerIndex < 0 || _unit.HoldLayerIndex < 0)
			return false;
		if (_unit.Animator.IsInTransition(_unit.HideLayerIndex))
			return false;
		if (_unit.Animator.GetLayerWeight(_unit.HideLayerIndex) < 0.99f)
			return false;
		if (!_unit.Animator.GetCurrentAnimatorStateInfo(_unit.HideLayerIndex).IsName(ResolveBlindStateName(_unit)))
			return false;
		if (_unit.Animator.GetLayerWeight(_unit.ArmsLayerIndex) > 0.01f)
			return false;
		if (_unit.Animator.GetLayerWeight(_unit.HoldLayerIndex) > 0.05f)
			return false;
		if (_unit.ReadyHands.EffectivePoseState != WeaponPoseState.Aiming)
			return false;
		if (_unit.EquippedPose.TargetPose != WeaponPoseState.Aiming || _unit.EquippedPose.IsPoseBlendAnimating)
			return false;
		if (_unit.BlindPoseKind == CoverBlindPoseKind.SideLeft)
		{
			if (_unit.Equipment == null || !_unit.Equipment.IsWeaponHeldInLeftHandForBlindLeft ||
			    !_unit.EquippedPose.IsCoverBlindLeft)
				return false;
		}
		else if (_unit.Equipment != null && _unit.Equipment.IsWeaponHeldInLeftHandForBlindLeft)
		{
			return false;
		}
		if (_unit.HandIk != null)
		{
			if (_unit.BlindPoseKind == CoverBlindPoseKind.SideLeft)
			{
				if (_unit.HandIk.CurrentMode != HandIkMode.Hold || _unit.HandIk.CurrentLeftIkWeight > 0.02f ||
				    _unit.HandIk.CurrentRightIkWeight < 0.8f)
					return false;
			}
			else if (_unit.HandIk.CurrentMode != HandIkMode.Hold || _unit.HandIk.CurrentLeftIkWeight < 0.8f ||
			         _unit.HandIk.CurrentRightIkWeight > 0.02f)
			{
				return false;
			}
		}
		return true;
	}

	private bool IsAimingPoseReadyForFire(UnitState _unit)
	{
		if (!_unit.IsPeek || _unit.ReadyHands == null || _unit.EquippedPose == null || _unit.Animator == null)
			return false;
		if (_unit.HasCoverTransition || _unit.EquippedPose.IsCoverHidden)
			return false;
		if (!_unit.TargetLineOfFireClear || _unit.TargetRoot == null || _unit.Root == null)
			return false;
		Vector3 expectedPosition = _unit.IsCrouchFallback ? _unit.HideTargetPosition : _unit.PeekTargetPosition;
		if (PlanarDistance(_unit.Root.transform.position, expectedPosition) > 0.05f)
			return false;
		LocomotionStance expectedStance = ExpectedStance(_unit, true);
		if (_unit.Stance != null && _unit.Stance.CurrentStance != expectedStance)
			return false;
		if (_unit.SpineLean != null && !_unit.SpineLean.IsLeanSettled)
			return false;
		if (_unit.Busy != null && _unit.Busy.HasReason(UnitBusyState.BusyReason.StanceTransition))
			return false;
		if (_unit.Animator.IsInTransition(0))
			return false;
		if (_unit.EquippedPose.IsWeaponHoldSuppressed)
			return false;
		WeaponPoseState effectivePose = _unit.ReadyHands.EffectivePoseState;
		if (!effectivePose.CanFireFromPose())
			return false;
		if (_unit.EquippedPose.TargetPose != effectivePose || _unit.EquippedPose.IsPoseBlendAnimating)
			return false;
		if (_unit.ArmsLayerIndex >= 0 && _unit.Animator.GetLayerWeight(_unit.ArmsLayerIndex) > 0.01f)
			return false;
		if (_unit.IsCoverLeftAim)
		{
			if (!_unit.EquippedPose.IsCoverLeftAim || _unit.HideLayerIndex < 0 || _unit.HoldLayerIndex < 0)
				return false;
			if (_unit.Animator.IsInTransition(_unit.HideLayerIndex))
				return false;
			if (_unit.Animator.GetLayerWeight(_unit.HideLayerIndex) < 0.99f)
				return false;
			if (!_unit.Animator.GetCurrentAnimatorStateInfo(_unit.HideLayerIndex).IsName(CoverHidePose.LeftAimStateName))
				return false;
			if (_unit.Animator.IsInTransition(_unit.HoldLayerIndex))
				return false;
			if (_unit.Animator.GetLayerWeight(_unit.HoldLayerIndex) > 0.05f)
				return false;
			return true;
		}

		if (_unit.HideLayerIndex >= 0 && _unit.Animator.GetLayerWeight(_unit.HideLayerIndex) > 0.01f)
			return false;
		if (_unit.HoldLayerIndex < 0)
			return false;
		if (_unit.Animator.IsInTransition(_unit.HoldLayerIndex))
			return false;
		if (_unit.Animator.GetLayerWeight(_unit.HoldLayerIndex) < 0.95f)
			return false;
		bool crouch = expectedStance == LocomotionStance.Crouch;
		string expected;
		if (effectivePose == WeaponPoseState.HipFire)
			expected = crouch ? UnitEquippedWeaponPose.CrouchHipFireStateName : UnitEquippedWeaponPose.HipFireStateName;
		else
			expected = crouch ? UnitEquippedWeaponPose.CrouchAimingStateName : UnitEquippedWeaponPose.AimingStateName;
		return _unit.Animator.GetCurrentAnimatorStateInfo(_unit.HoldLayerIndex).IsName(expected);
	}
	#endregion

	#region Keys, Counters And Helpers
	private void HandleKeys()
	{
		Keyboard keyboard = Keyboard.current;
		if (keyboard == null)
			return;
		if (keyboard.spaceKey.wasPressedThisFrame)
			ToggleTargetActive();
		if (keyboard.pKey.wasPressedThisFrame)
			m_PanelExpanded = !m_PanelExpanded;
	}

	private void HandleShotTrace(UnitState _unit, WeaponShotTraceInfo _trace)
	{
		_unit.Shots++;
		m_TotalShots++;
		if (!_trace.HasHit || _trace.HitCollider == null)
		{
			_unit.LastTrace = "miss";
			return;
		}

		Transform hitTransform = _trace.HitCollider.transform;
		_unit.LastTrace = _trace.HitCollider.name + "@" + hitTransform.root.name;
		if (_unit.TargetRoot != null && hitTransform.IsChildOf(_unit.TargetRoot.transform))
		{
			_unit.Hits++;
			m_TargetHits++;
		}
	}

	private static int CompareCandidateSlots(CoverSlot _a, CoverSlot _b)
	{
		int byForward = _b.Peek.Direction.z.CompareTo(_a.Peek.Direction.z);
		if (byForward != 0)
			return byForward;
		return _a.SlotId.CompareTo(_b.SlotId);
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}

	private static string FormatPeekKind(CoverPeekKind _kind)
	{
		switch (_kind)
		{
			case CoverPeekKind.DirectStanding: return "DirectStanding";
			case CoverPeekKind.SideRight: return "SideRight";
			case CoverPeekKind.SideLeft: return "SideLeft";
			default: return _kind.ToString();
		}
	}

	private static string FormatHideId(UnitState _unit)
	{
		if (_unit.FixedPeekEnabled)
			return "HighReady / Standing";
		return "HighReady / Crouch_HighReady";
	}
	#endregion

	#region GUI
	private void OnGUI()
	{
		if (!m_Initialized)
			return;
		s_PanelVisible = true;
		EnsureStyles();
		if (!m_PanelExpanded)
		{
			Rect buttonRect = new Rect(10f, 10f, 170f, 24f);
			s_PanelGuiRect = buttonRect;
			if (GUI.Button(buttonRect, "Панель информации (P)"))
				m_PanelExpanded = true;
		}
		else
		{
			DrawPanel();
		}
		DrawWorldLabels();
	}

	private static void EnsureStyles()
	{
		if (s_WorldLabelStyle != null)
			return;
		s_WorldLabelStyle = new GUIStyle(GUI.skin.label)
		{
			fontSize = 12,
			richText = true,
			wordWrap = true,
			alignment = TextAnchor.UpperCenter,
			normal = { textColor = Color.white }
		};
		s_TargetLabelStyle = new GUIStyle(s_WorldLabelStyle) { fontSize = 11 };
		s_PanelStyle = new GUIStyle(GUI.skin.label)
		{
			fontSize = 11,
			richText = true,
			wordWrap = true,
			normal = { textColor = new Color(0.9f, 0.93f, 0.96f, 1f) }
		};
		s_TitleStyle = new GUIStyle(GUI.skin.label)
		{
			fontSize = 14,
			fontStyle = FontStyle.Bold,
			richText = true,
			normal = { textColor = new Color(0.98f, 0.95f, 0.85f, 1f) }
		};
		s_RowStyle = new GUIStyle(GUI.skin.label)
		{
			fontSize = 10,
			richText = true,
			wordWrap = true,
			normal = { textColor = new Color(0.86f, 0.9f, 0.94f, 1f) }
		};
	}

	private void DrawPanel()
	{
		float width = c_PanelWidth;
		float height = Mathf.Min(Screen.height - 20f, 760f);
		Rect rect = new Rect(10f, 10f, width, height);
		s_PanelGuiRect = rect;
		GUI.color = new Color(0.04f, 0.055f, 0.07f, 0.82f);
		GUI.DrawTexture(rect, Texture2D.whiteTexture);
		GUI.color = Color.white;
		GUILayout.BeginArea(new Rect(rect.x + 10f, rect.y + 8f, rect.width - 20f, rect.height - 16f));
		m_PanelScroll = GUILayout.BeginScrollView(m_PanelScroll, false, true, GUILayout.ExpandHeight(true));
		GUILayout.Label("ВИТРИНА УКРЫТИЙ · Peek / Hide", s_TitleStyle);
		GUILayout.Label(
			m_Units.Count + " станции: 1 — стоячий забор 1.25, 2 — высокая стена 2.50 (правый край), 3 — высокая стена 2.50 (левый край). " +
			"Противник каждой станции вращается по кругу 360° ползунком; юнит стоит в одной точке пика, " +
			"поворачивается за целью 360° и стреляет только при свободной линии огня.", s_PanelStyle);
		GUILayout.Label(
			"<b>Управление:</b> ПИК/ХАЙД — вручную; ПРИЦЕЛИВАНИЕ / ВСЛЕПУЮ — режим пика (1.25: Hide + стрельба поверх " +
			"Crouch_WeaponHold_Overhead; 2.5: стойка за стеной + оружие справа/слева за край BlindRight/BlindLeft; ст. 3 с левым наклоном — " +
			"WeaponHold_L_Aim); SPACE — мишени; P — панель; " +
			"ЛКМ — выбор, ПКМ — идти/строй, Z/C — стойка (ручной приказ снимает юнита с автодемо).", s_PanelStyle);
		GUILayout.Space(3f);
		GUILayout.BeginHorizontal();
		Color previous = GUI.backgroundColor;
		if (m_PeekPhase)
			GUI.backgroundColor = new Color(0.45f, 0.95f, 0.6f, 1f);
		if (GUILayout.Button(m_PeekPhase ? "ПИК (все)" : "ПИК", GUILayout.Height(28f)))
			SetPeekPhase(true);
		GUI.backgroundColor = previous;
		if (!m_PeekPhase)
			GUI.backgroundColor = new Color(1f, 0.72f, 0.4f, 1f);
		if (GUILayout.Button(!m_PeekPhase ? "ХАЙД (все)" : "ХАЙД", GUILayout.Height(28f)))
			SetPeekPhase(false);
		GUI.backgroundColor = previous;
		if (GUILayout.Button(m_TargetActive ? "МИШЕНИ: ВКЛ" : "МИШЕНИ: ВЫКЛ", GUILayout.Height(28f)))
			ToggleTargetActive();
		if (GUILayout.Button("В укрытия", GUILayout.Height(28f), GUILayout.Width(95f)))
			ResetToSlots();
		GUILayout.EndHorizontal();
		GUILayout.BeginHorizontal();
		previous = GUI.backgroundColor;
		if (m_PeekMode == CoverPeekMode.Blind)
			GUI.backgroundColor = new Color(0.72f, 0.55f, 1f, 1f);
		if (GUILayout.Button(m_PeekMode == CoverPeekMode.Blind ? "РЕЖИМ: ВСЛЕПУЮ" : "РЕЖИМ: ПРИЦЕЛИВАНИЕ",
			    GUILayout.Height(26f)))
			TogglePeekMode();
		GUI.backgroundColor = previous;
		GUILayout.Label(m_PeekMode == CoverPeekMode.Blind
			? "Вслепую: 1.25 — стрельба поверх (Overhead); 2.5 — стойка за стеной и оружие справа/слева за край (BlindRight / BlindLeft); при фланге/открытой стороне — обычный Aiming."
			: "Прицеливание (по умолчанию): обычный прицельный пик за укрытием; на левом краю (ст. 3) с наклоном — левосторонняя стойка WeaponHold_L_Aim.", s_RowStyle);
		GUILayout.EndHorizontal();
		string phase = m_PeekPhase ? "<color=#7FE3FF>ПИК</color>" : "<color=#FFC36B>ХАЙД</color>";
		int selected = RtsUnitSelectionManager.Instance != null ? RtsUnitSelectionManager.Instance.SelectedUnitCount : 0;
		GUILayout.Label(
			"Фаза: " + phase + " · стреляют: " + FiringUnitCount + "/" + UnitCount +
			" · ручных: " + DetachedUnitCount + " · выбрано: " + selected +
			" · выстрелов: " + m_TotalShots + " · попаданий: " + m_TargetHits, s_PanelStyle);
		GUILayout.Space(2f);
		for (int i = 0; i < m_Units.Count; i++)
			DrawStationRow(m_Units[i]);
		GUILayout.EndScrollView();
		GUILayout.EndArea();
	}

	private void DrawStationRow(UnitState _unit)
	{
		CoverShowcaseStationSpec spec = _unit.Spec;
		if (spec == null)
			return;
		GUILayout.Label("<b>[" + spec.Number + "] " + spec.Title + "</b> — " + spec.CoverInfo, s_RowStyle);
		GUILayout.Label("<color=#7FE3FF>" + spec.PeekInfo + "</color>", s_RowStyle);
		GUILayout.Label("<color=#FFC36B>" + spec.HideInfo + "</color>", s_RowStyle);
		string mode;
		if (_unit.Detached)
			mode = "РУЧНОЕ УПРАВЛЕНИЕ";
		else if (_unit.IsPeek)
			mode = (_unit.IsBlindPeek ? "ПИК (ВСЛЕПУЮ)" : "ПИК") +
			       (_unit.FiringAllowed ? " · ОГОНЬ" : "") +
			       (!_unit.TargetLineOfFireClear ? " · ЛИНИЯ ЗАКРЫТА" : "");
		else
			mode = "ХАЙД";
		string live = _unit.HasSlot
			? "Слот #" + _unit.Slot.SlotId + " · зона #" + _unit.ZoneId + " · " + mode +
			  " · " + _unit.Shots + "/" + _unit.Hits
			: "<color=#FF7A6B>слот не найден</color>";
		GUILayout.Label(live, s_RowStyle);
		if (spec.TargetSliderEnabled)
		{
			GUILayout.BeginHorizontal();
			GUILayout.Label("Цель [" + spec.Number + "]: " + _unit.TargetAngleDegrees.ToString("0") +
			                "° · " + (_unit.TargetLineOfFireClear ? "линия свободна" : "линия закрыта"),
				s_RowStyle, GUILayout.Width(200f));
			float nextAngle = GUILayout.HorizontalSlider(_unit.TargetAngleDegrees,
				spec.TargetSliderMinAngleDegrees, spec.TargetSliderMaxAngleDegrees, GUILayout.ExpandWidth(true));
			GUILayout.EndHorizontal();
			if (Mathf.Abs(nextAngle - _unit.TargetAngleDegrees) > 0.1f)
				SetStationTargetAngle(_unit, nextAngle);
		}
	}

	private void DrawWorldLabels()
	{
		Camera cam = m_Camera != null ? m_Camera : Camera.main;
		if (cam == null)
			return;
		m_LabelRects.Clear();
		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (!unit.HasSlot || unit.Spec == null)
				continue;
			Transform anchor = unit.Spec.LabelAnchor != null ? unit.Spec.LabelAnchor : unit.Spec.Anchor;
			if (anchor == null)
				continue;
			string state;
			if (unit.Detached)
				state = "<color=#C9A7FF><b>РУЧНОЙ</b></color>";
			else if (unit.IsPeek)
			{
				string peekState = unit.IsBlindPeek
					? "<color=#C9A7FF><b>ПИК (ВСЛЕПУЮ)</b></color> " + ResolveBlindStateName(unit)
					: "<color=#7FE3FF><b>ПИК</b></color> " + FormatPeekKind(unit.Slot.Peek.Kind) +
					  (unit.IsCoverLeftAim ? " · " + CoverHidePose.LeftAimStateName : "");
				state = peekState +
				        " · цель " + unit.TargetAngleDegrees.ToString("0") + "°" +
				        (unit.FiringAllowed
					        ? " <color=#FF7A6B><b>ОГОНЬ</b></color>"
					        : unit.TargetLineOfFireClear ? "" : " <color=#AAB0B8>линия закрыта</color>");
			}
			else
				state = "<color=#FFC36B><b>ХАЙД</b></color> " + FormatHideId(unit) +
				        " · цель " + unit.TargetAngleDegrees.ToString("0") + "°";
			string text = "<b>[" + unit.Spec.Number + "] " + unit.Spec.Title + "</b>\n" + state;
			Vector3 screen = cam.WorldToScreenPoint(anchor.position);
			if (screen.z <= 0f)
				continue;
			float height = s_WorldLabelStyle.CalcHeight(new GUIContent(text), c_LabelWidth);
			Rect box = PlaceLabelRect(new Rect(
				Mathf.Clamp(screen.x - c_LabelWidth * 0.5f, 4f, Screen.width - c_LabelWidth - 4f),
				Screen.height - screen.y - height - 8f, c_LabelWidth + 8f, height + 6f));
			DrawLabelBox(box, text, c_LabelWidth, height, s_WorldLabelStyle);
		}

		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitState unit = m_Units[i];
			if (unit.TargetRoot == null || unit.Spec == null)
				continue;
			Vector3 world = unit.TargetRoot.transform.position + Vector3.up * 2.35f;
			Vector3 screen = cam.WorldToScreenPoint(world);
			if (screen.z <= 0f)
				continue;
			string text = m_TargetActive
				? "<color=#FF7A6B><b>Цель [" + unit.Spec.Number + "] · " + unit.TargetAngleDegrees.ToString("0") + "° · ВКЛ</b></color>"
				: "<color=#AAB0B8><b>Цель [" + unit.Spec.Number + "] · " + unit.TargetAngleDegrees.ToString("0") + "° · ВЫКЛ</b></color>";
			float height = s_TargetLabelStyle.CalcHeight(new GUIContent(text), c_TargetLabelWidth);
			Rect box = PlaceLabelRect(new Rect(
				Mathf.Clamp(screen.x - c_TargetLabelWidth * 0.5f, 4f, Screen.width - c_TargetLabelWidth - 4f),
				Screen.height - screen.y - height - 8f, c_TargetLabelWidth + 8f, height + 6f));
			DrawLabelBox(box, text, c_TargetLabelWidth, height, s_TargetLabelStyle);
		}
	}

	private static void DrawLabelBox(Rect _box, string _text, float _textWidth, float _textHeight, GUIStyle _style)
	{
		GUI.color = new Color(0.03f, 0.04f, 0.055f, 0.74f);
		GUI.DrawTexture(_box, Texture2D.whiteTexture);
		GUI.color = Color.white;
		GUI.Label(new Rect(_box.x + 4f, _box.y + 2f, _textWidth, _textHeight), _text, _style);
	}

	private Rect PlaceLabelRect(Rect _rect)
	{
		_rect.y = Mathf.Clamp(_rect.y, 4f, Mathf.Max(4f, Screen.height - _rect.height - 4f));
		for (int attempt = 0; attempt < 10; attempt++)
		{
			bool overlaps = false;
			for (int i = 0; i < m_LabelRects.Count; i++)
			{
				Rect other = m_LabelRects[i];
				if (_rect.x < other.xMax + 4f && _rect.xMax + 4f > other.x &&
				    _rect.y < other.yMax + 2f && _rect.yMax + 2f > other.y)
				{
					_rect.y = other.y - _rect.height - 4f;
					overlaps = true;
					break;
				}
			}

			if (_rect.y < 4f)
			{
				_rect.y = 4f;
				break;
			}

			if (!overlaps)
				break;
		}

		m_LabelRects.Add(_rect);
		return _rect;
	}
	#endregion
}
