using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Cover occupancy demo controller for CoverTestArena (revision 4): hover a cover with selected units
/// to see their Peek (or Hide) ghosts using the dynamic click radius. No RMB orders here;
/// no per-frame work when the pointer/selection did not change. Tick is driven by CoverTestArenaController.Update.
/// </summary>
[DisallowMultipleComponent]
public sealed class CoverDemoController : MonoBehaviour
{
	#region Constants
	private const int c_MaxGuiLabels = 32;
	private const int c_MaxGizmoSlots = 240;
	private const int c_MaxGizmoZones = 120;
	private const int c_MaxGizmoLabels = 60;
	private const float c_ClickEpsilonSqr = 0.0001f;
	private const float c_PanelWidth = 320f;
	private const float c_PanelHeight = 310f;
	private const int c_CoverRayCapacity = 16;
	private const int c_CoverRayMask = (1 << 0) | (1 << 9) | (1 << 11);
	private const float c_FormationSpacing = 1.2f;
	private const float c_HoverFootprintSnapRadius = 3f;
	private static Rect s_PanelGuiRect;
	private static bool s_PanelVisible;
	#endregion

	#region Private Fields
	private TacticalWorld m_World;
	private RtsUnitSelectionManager m_Selection;
	private Camera m_Camera;
	private LayerMask m_GroundMask = 1 << 6;
	private CoverSlotService m_HoverSlots;
	private int m_HoverGeometryVersion = int.MinValue;
	private CoverHoverPreview m_Hover;
	private UnitCoverGhostPool m_Ghosts;
	private readonly List<RtsUnitMember> m_SelectedScratch = new List<RtsUnitMember>(16);
	private readonly List<RtsUnitMember> m_FrozenSelection = new List<RtsUnitMember>(16);
	private readonly List<CoverAssignmentRequest> m_Requests = new List<CoverAssignmentRequest>(16);
	private readonly List<Vector3> m_BaseDestinations = new List<Vector3>(16);
	private readonly List<Vector3> m_BaseForwards = new List<Vector3>(16);
	private readonly List<Vector3> m_BaseOffsets = new List<Vector3>(16);
	private readonly List<CoverAssignmentResult> m_EmptyResults = new List<CoverAssignmentResult>(0);
	private readonly List<CoverSlot> m_DebugSlots = new List<CoverSlot>(64);
	private readonly RaycastHit[] m_CoverHits = new RaycastHit[c_CoverRayCapacity];
	private List<CoverSlot> m_LegacyDebugSlots;
	private CoverSlotService m_LegacyDebugService;
	private int m_DebugGeometryVersion = int.MinValue;
	private Vector2 m_LastMouse = new Vector2(float.NaN, float.NaN);
	private bool m_SelectionDirty;
	private bool m_PoseDirty;
	private bool m_Initialized;
	private bool m_HasShownContent;
	private bool m_DemoEnabled = true;
	private bool m_ShowZones;
	private bool m_ShowReference;
	private bool m_ShowSlotsPeek;
	private bool m_ShowSlotsHide;
	private bool m_ShowGhosts = true;
	private bool m_ShowLabels;
	private bool m_HideLayer;
	private bool m_FreezeSelection;
	#endregion

	#region Public Properties
	public bool IsInitialized => m_Initialized;
	public bool DemoEnabled => m_DemoEnabled;
	public bool ShowGhosts => m_ShowGhosts;
	public bool HideLayerEnabled => m_HideLayer;
	public bool FreezeSelectionEnabled => m_FreezeSelection;
	public TacticalWorld World => m_World;
	public CoverHoverPreview Hover => m_Hover;
	public UnitCoverGhostPool Ghosts => m_Ghosts;
	public IReadOnlyList<CoverAssignmentResult> Results => m_Hover != null ? m_Hover.Results : (IReadOnlyList<CoverAssignmentResult>)m_EmptyResults;
	public int ActiveGhostCount => m_Ghosts != null ? m_Ghosts.ActiveCount : 0;
	public int GhostVisualCount => m_Ghosts != null ? m_Ghosts.VisualCount : 0;
	public int GhostCreatedCount => m_Ghosts != null ? m_Ghosts.CreatedCount : 0;
	public int HoverEvaluationCount => m_Hover != null ? m_Hover.EvaluationCount : 0;
	public int HoverCacheHitCount => m_Hover != null ? m_Hover.CacheHitCount : 0;
	public int HoverQueryCount => m_Hover != null ? m_Hover.QueryCount : 0;
	public int LastResultCount => m_Hover != null ? m_Hover.ResultCount : 0;
	#endregion

	#region Public Static
	public static bool IsPointerOverPanelArea()
	{
		if (!s_PanelVisible || Mouse.current == null)
			return false;
		Vector2 mouse = Mouse.current.position.ReadValue();
		return s_PanelGuiRect.Contains(new Vector2(mouse.x, Screen.height - mouse.y));
	}

	public static CoverDemoController Ensure(
		GameObject _host,
		TacticalWorld _world,
		RtsUnitSelectionManager _selection,
		Camera _camera,
		LayerMask _groundMask)
	{
		if (_host == null)
			return null;
		CoverDemoController demo = _host.GetComponent<CoverDemoController>();
		if (demo == null)
			demo = _host.AddComponent<CoverDemoController>();
		demo.Initialize(_world, _selection, _camera, _groundMask);
		return demo;
	}
	#endregion

	#region Public Methods
	public void Initialize(
		TacticalWorld _world,
		RtsUnitSelectionManager _selection,
		Camera _camera,
		LayerMask _groundMask)
	{
		if (m_World != _world)
		{
			ClearPreviewInternal(true);
			DestroyRuntime();
		}

		m_World = _world;
		if (m_World != null)
			m_World.SetUseNewCoverSlots(true);
		if (m_Selection != _selection)
		{
			if (m_Selection != null)
				m_Selection.SelectionChanged -= OnSelectionChanged;
			m_Selection = _selection;
			if (m_Selection != null)
				m_Selection.SelectionChanged += OnSelectionChanged;
		}

		m_Camera = _camera;
		m_GroundMask = _groundMask;
		EnsureRuntime();
		m_Initialized = true;
	}

	public void SetDemoEnabled(bool _enabled)
	{
		if (m_DemoEnabled == _enabled)
			return;
		m_DemoEnabled = _enabled;
		if (!_enabled)
			ClearPreviewInternal(true);
		else
			m_PoseDirty = true;
	}

	public void SetShowGhosts(bool _enabled)
	{
		if (m_ShowGhosts == _enabled)
			return;
		m_ShowGhosts = _enabled;
		m_PoseDirty = true;
		RefreshGhostsIfReady();
	}

	public void SetShowSlotsPeek(bool _enabled)
	{
		m_ShowSlotsPeek = _enabled;
	}

	public void SetShowSlotsHide(bool _enabled)
	{
		m_ShowSlotsHide = _enabled;
	}

	public void SetShowZones(bool _enabled)
	{
		m_ShowZones = _enabled;
	}

	public void SetShowReference(bool _enabled)
	{
		m_ShowReference = _enabled;
	}

	public void SetShowLabels(bool _enabled)
	{
		m_ShowLabels = _enabled;
	}

	public void SetHideLayer(bool _enabled)
	{
		if (m_HideLayer == _enabled)
			return;
		m_HideLayer = _enabled;
		m_PoseDirty = true;
		RefreshGhostsIfReady();
	}

	public void SetFreezeSelection(bool _enabled)
	{
		if (m_FreezeSelection == _enabled)
			return;
		m_FreezeSelection = _enabled;
		m_FrozenSelection.Clear();
		if (_enabled && m_Selection != null)
		{
			var frozen = new List<RtsUnitMember>(16);
			m_Selection.CopyValidSelectedUnits(frozen);
			m_FrozenSelection.AddRange(frozen);
		}

		m_SelectionDirty = true;
	}

	public void ClearPreview()
	{
		ClearPreviewInternal(true);
	}

	public bool EvaluateHover(Vector3 _worldPoint)
	{
		return EvaluateHoverInternal(_worldPoint, false, default, default, null);
	}

	public bool EvaluateHover(Vector3 _worldPoint, bool _hasHint, Vector3 _hintPoint, Vector3 _hintNormal)
	{
		return EvaluateHoverInternal(_worldPoint, _hasHint, _hintPoint, _hintNormal, null);
	}

	private bool EvaluateHoverInternal(
		Vector3 _worldPoint,
		bool _hasHint,
		Vector3 _hintPoint,
		Vector3 _hintNormal,
		Collider _hitSource)
	{
		if (!m_DemoEnabled)
			return false;
		if (m_World == null)
			return false;
		if (!m_World.UseNewCoverSlots)
			m_World.SetUseNewCoverSlots(true);
		if (!EnsureRuntime())
			return false;

		CollectSelection();
		m_Requests.Clear();
		m_BaseDestinations.Clear();
		m_BaseForwards.Clear();
		int selectionHash = 17;
		int unitCount = 0;
		for (int i = 0; i < m_SelectedScratch.Count; i++)
		{
			if (m_SelectedScratch[i] != null)
				unitCount++;
		}
		m_BaseOffsets.Clear();
		if (unitCount > 0)
		{
			GroupFormationLayout.BuildSlots(
				unitCount,
				GroupFormationLayout.ResolveCompactFrontage(unitCount),
				c_FormationSpacing,
				m_BaseOffsets);
		}
		Vector3 formationForward = FormationLayoutUtility.ResolveFormationForward(m_SelectedScratch, _worldPoint);
		formationForward.y = 0f;
		if (formationForward.sqrMagnitude < 0.0001f)
			formationForward = Vector3.forward;
		else
			formationForward.Normalize();
		Quaternion formationRotation = Quaternion.LookRotation(formationForward, Vector3.up);
		int offsetIndex = 0;
		for (int i = 0; i < m_SelectedScratch.Count; i++)
		{
			RtsUnitMember member = m_SelectedScratch[i];
			if (member == null)
				continue;
			CoverAppearanceSignature signature = CoverAppearanceSignature.Compute(member.gameObject);
			int unitId = member.GetEntityId().GetHashCode();
			Vector3 offset = offsetIndex < m_BaseOffsets.Count ? m_BaseOffsets[offsetIndex] : Vector3.zero;
			Vector3 baseDestination = _worldPoint + formationRotation * offset;
			baseDestination.y = 0f;
			m_BaseDestinations.Add(baseDestination);
			m_BaseForwards.Add(formationForward);
			offsetIndex++;
			m_Requests.Add(new CoverAssignmentRequest
			{
				UnitId = unitId,
				ProfileSignature = signature.Hash,
				StartPoint = member.transform.position,
				EndPoint = baseDestination
			});
			selectionHash = selectionHash * 31 + unitId;
			selectionHash = selectionHash * 31 + signature.Hash;
		}

		Vector3 searchCenter = _worldPoint;
		if (m_World.CoverSlots != null &&
		    m_World.CoverSlots.TrySnapToCoverFootprint(_worldPoint, c_HoverFootprintSnapRadius, out Vector3 snappedPoint))
			searchCenter = snappedPoint;
		Camera cam = ResolveCamera();
		Vector3 viewPoint = cam != null ? cam.transform.position : _worldPoint + Vector3.up * 10f;
		bool hasSlots = m_Hover.Evaluate(searchCenter, m_Requests, selectionHash, Time.time, out bool updated,
			viewPoint, _hasHint, _hintPoint, _hintNormal, _hitSource);
		if (updated || m_PoseDirty)
		{
			m_PoseDirty = false;
			ApplyGhosts();
		}

		m_HasShownContent = hasSlots;
		return hasSlots;
	}

	public void Tick()
	{
		if (!m_Initialized || m_World == null)
			return;
		if (!m_DemoEnabled)
		{
			if (m_HasShownContent)
				ClearPreviewInternal(true);
			return;
		}

		if (!EnsureRuntime())
			return;
		if ((m_Selection != null && m_Selection.IsMovePreviewing) ||
		    (Mouse.current != null && Mouse.current.rightButton.isPressed))
		{
			if (m_HasShownContent)
				ClearPreviewInternal();
			return;
		}

		Mouse mouse = Mouse.current;
		if (mouse == null)
			return;
		Vector2 screen = mouse.position.ReadValue();
		if (!m_SelectionDirty && !m_PoseDirty && screen == m_LastMouse)
			return;
		m_LastMouse = screen;
		m_SelectionDirty = false;

		if (CoverTestArenaController.IsPointerOverPanelArea() || IsPointerOverPanelArea() || UiPointerUtility.IsPointerOverUi())
		{
			ClearPreviewInternal();
			return;
		}

		Camera cam = ResolveCamera();
		if (cam == null)
			return;
		Ray ray = cam.ScreenPointToRay(screen);
		if (!TryResolveCursorTarget(ray, out Vector3 point, out bool hasHint, out Vector3 hintPoint, out Vector3 hintNormal, out Collider hitSource))
		{
			ClearPreviewInternal();
			return;
		}

		EvaluateHoverInternal(point, hasHint, hintPoint, hintNormal, hitSource);
	}
	#endregion

	#region Unity Lifecycle
	private void OnDisable()
	{
		if (m_Selection != null)
			m_Selection.SelectionChanged -= OnSelectionChanged;
		s_PanelVisible = false;
		ClearPreviewInternal(true);
		DestroyRuntime();
		m_Initialized = false;
	}

	private void OnDestroy()
	{
		DestroyRuntime();
	}

	private void OnGUI()
	{
		if (!m_Initialized)
			return;
		s_PanelVisible = true;
		s_PanelGuiRect = new Rect(Screen.width - c_PanelWidth - 10f, 10f, c_PanelWidth, c_PanelHeight);
		GUI.Box(s_PanelGuiRect, "Cover Occupancy Demo (rev 4)");
		GUILayout.BeginArea(new Rect(s_PanelGuiRect.x + 8f, s_PanelGuiRect.y + 22f, s_PanelGuiRect.width - 16f, s_PanelGuiRect.height - 30f));
		if (m_World != null)
		{
			bool occupation = GUILayout.Toggle(m_World.CoverOccupationEnabled, "Занимать укрытия (глобально, default ON)");
			if (occupation != m_World.CoverOccupationEnabled)
			{
				m_World.SetCoverOccupationEnabled(occupation);
				ClearPreviewInternal(true);
			}
		}
		bool demo = GUILayout.Toggle(m_DemoEnabled, "Демо укрытий включено");
		if (demo != m_DemoEnabled)
			SetDemoEnabled(demo);
		if (m_DemoEnabled)
		{
			bool ghosts = GUILayout.Toggle(m_ShowGhosts, "Призраки");
			if (ghosts != m_ShowGhosts)
				SetShowGhosts(ghosts);
			bool hide = GUILayout.Toggle(m_HideLayer, "Hide-слой (HighReady)");
			if (hide != m_HideLayer)
				SetHideLayer(hide);
			bool slotsPeek = GUILayout.Toggle(m_ShowSlotsPeek, "Слоты Peek (gizmo)");
			if (slotsPeek != m_ShowSlotsPeek)
				SetShowSlotsPeek(slotsPeek);
			bool slotsHide = GUILayout.Toggle(m_ShowSlotsHide, "Слоты Hide (gizmo)");
			if (slotsHide != m_ShowSlotsHide)
				SetShowSlotsHide(slotsHide);
			bool zones = GUILayout.Toggle(m_ShowZones, "Зоны");
			if (zones != m_ShowZones)
				SetShowZones(zones);
			bool reference = GUILayout.Toggle(m_ShowReference, "Эталон ArenaCoverPiece");
			if (reference != m_ShowReference)
				SetShowReference(reference);
			bool labels = GUILayout.Toggle(m_ShowLabels, "Подписи");
			if (labels != m_ShowLabels)
				SetShowLabels(labels);
			bool freeze = GUILayout.Toggle(m_FreezeSelection, "Заморозка выбора");
			if (freeze != m_FreezeSelection)
				SetFreezeSelection(freeze);
			GUILayout.Label("Результатов: " + LastResultCount + "  Призраков: " + ActiveGhostCount);
			GUILayout.Label("Hover: eval " + HoverEvaluationCount + " cache " + HoverCacheHitCount + " query " + HoverQueryCount);
		}

		GUILayout.EndArea();

		if (m_ShowLabels && m_DemoEnabled)
			DrawScreenLabels();
	}

	private void OnDrawGizmos()
	{
		if (PerformanceIsolation.DisableDebugDraw)
			return;
		if (!m_ShowZones && !m_ShowReference && !m_ShowSlotsPeek && !m_ShowSlotsHide)
			return;
		TacticalWorld world = m_World != null ? m_World : TacticalWorld.Find(null);
		if (world == null)
			return;
		if (m_ShowZones)
			DrawDebugZones(world);
		if (m_ShowReference)
			DrawReferencePieces();
		if (m_ShowSlotsPeek || m_ShowSlotsHide)
			DrawDebugSlots(world);
	}
	#endregion

	#region Runtime
	private bool EnsureRuntime()
	{
		if (m_World == null)
			return false;
		CoverSlotService worldSlots = m_World.CoverSlots;
		CoverAssignmentService assignments = m_World.CoverAssignments;
		if (worldSlots == null || assignments == null)
			return false;
		int version = m_World.GeometryVersion;
		if (m_Hover == null || m_HoverSlots != worldSlots || m_HoverGeometryVersion != version)
		{
			if (m_Hover != null)
				m_Hover.Clear();
			m_Hover = new CoverHoverPreview(worldSlots, assignments);
			m_HoverSlots = worldSlots;
			m_HoverGeometryVersion = version;
			m_SelectionDirty = true;
		}

		if (m_Ghosts == null)
		{
			m_Ghosts = new UnitCoverGhostPool();
			m_Ghosts.SetParent(transform);
		}

		return true;
	}

	private void DestroyRuntime()
	{
		if (m_Hover != null)
		{
			m_Hover.Clear();
			m_Hover = null;
		}

		m_HoverSlots = null;
		m_HoverGeometryVersion = int.MinValue;
		if (m_Ghosts != null)
		{
			m_Ghosts.DestroyAll();
			m_Ghosts = null;
		}

		m_HasShownContent = false;
	}

	private void OnSelectionChanged()
	{
		if (m_FreezeSelection)
			return;
		m_SelectionDirty = true;
	}

	private void CollectSelection()
	{
		m_SelectedScratch.Clear();
		if (m_FreezeSelection)
		{
			for (int i = 0; i < m_FrozenSelection.Count; i++)
			{
				if (m_FrozenSelection[i] != null)
					m_SelectedScratch.Add(m_FrozenSelection[i]);
			}

			return;
		}

		if (m_Selection != null)
			m_Selection.CopyValidSelectedUnits(m_SelectedScratch);
	}

	private void ApplyGhosts()
	{
		if (m_Ghosts == null)
			return;
		m_Ghosts.HideAll();
		if (!m_ShowGhosts || m_Hover == null)
			return;
		IReadOnlyList<CoverAssignmentResult> results = m_Hover.Results;
		for (int i = 0; i < results.Count; i++)
		{
			CoverAssignmentResult result = results[i];
			RtsUnitMember source = FindSelectedById(result.UnitId);
			if (source == null)
				continue;
			UnitCoverGhostVisual ghost = m_Ghosts.Acquire(result.ProfileSignature, source.transform);
			if (ghost == null)
				continue;
			if (result.HasSlot)
			{
				CoverSlot slot = result.Slot;
				if (m_HideLayer)
				{
					Quaternion hideRotation = RotationFromDirection(slot.Hide.Direction);
					ghost.Show(slot.Hide.Position, hideRotation, slot.Peek, slot.Hide, true);
				}
				else
				{
					Quaternion peekRotation = RotationFromDirection(slot.Peek.Direction);
					ghost.Show(slot.Peek.Position, peekRotation, slot.Peek, slot.Hide, false);
				}
			}
			else
			{
				if (i >= m_BaseDestinations.Count)
					continue;
				Vector3 position = m_BaseDestinations[i];
				Vector3 direction = i < m_BaseForwards.Count ? m_BaseForwards[i] : Vector3.forward;
				Quaternion rotation = RotationFromDirection(direction);
				ghost.Show(
					position,
					rotation,
					BuildFlatPeekState(position, rotation * Vector3.forward),
					BuildFlatHideState(position, rotation * Vector3.forward),
					false);
			}
		}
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

	private void RefreshGhostsIfReady()
	{
		if (!m_Initialized || m_Hover == null || m_Hover.ResultCount == 0)
			return;
		m_PoseDirty = false;
		ApplyGhosts();
	}

	private RtsUnitMember FindSelectedById(int _unitId)
	{
		for (int i = 0; i < m_SelectedScratch.Count; i++)
		{
			RtsUnitMember member = m_SelectedScratch[i];
			if (member != null && member.GetEntityId().GetHashCode() == _unitId)
				return member;
		}

		return null;
	}

	private void ClearPreviewInternal(bool _forceNextEvaluate = false)
	{
		if (m_Hover != null)
			m_Hover.Clear();
		if (m_Ghosts != null)
			m_Ghosts.HideAll();
		m_HasShownContent = false;
		m_SelectionDirty = false;
		m_PoseDirty = false;
		m_BaseDestinations.Clear();
		m_BaseForwards.Clear();
		if (_forceNextEvaluate)
			m_LastMouse = new Vector2(float.NaN, float.NaN);
	}

	private Camera ResolveCamera()
	{
		if (m_Camera == null)
			m_Camera = Camera.main;
		return m_Camera;
	}

	private bool TryResolveCursorTarget(
		Ray _ray,
		out Vector3 _point,
		out bool _hasHint,
		out Vector3 _hintPoint,
		out Vector3 _hintNormal,
		out Collider _hitSource)
	{
		_point = default;
		_hasHint = false;
		_hintPoint = default;
		_hintNormal = default;
		_hitSource = null;
		int count = Physics.RaycastNonAlloc(_ray, m_CoverHits, 500f, c_CoverRayMask, QueryTriggerInteraction.Ignore);
		float bestDistance = float.MaxValue;
		RaycastHit bestHit = default;
		bool hasCoverHit = false;
		int limit = Mathf.Min(count, m_CoverHits.Length);
		for (int i = 0; i < limit; i++)
		{
			RaycastHit hit = m_CoverHits[i];
			Collider collider = hit.collider;
			if (collider == null || collider.isTrigger)
				continue;
			if (PhysicsCoverGeometrySource.IsCharacterOrVehicle(collider))
				continue;
			if (hit.distance >= bestDistance)
				continue;
			bestDistance = hit.distance;
			bestHit = hit;
			hasCoverHit = true;
		}

		if (hasCoverHit)
		{
			_hasHint = true;
			_hintPoint = bestHit.point;
			_hintNormal = bestHit.normal;
			_hitSource = bestHit.collider;
		}

		if (Physics.Raycast(_ray, out RaycastHit groundHit, 500f, m_GroundMask, QueryTriggerInteraction.Ignore))
		{
			if (_hasHint && groundHit.distance > bestDistance + 0.05f)
			{
				_point = _hintPoint;
				_point.y = 0f;
				return true;
			}

			_point = groundHit.point;
			_point.y = 0f;
			return true;
		}

		if (_hasHint)
		{
			_point = _hintPoint;
			_point.y = 0f;
			return true;
		}

		if (Mathf.Abs(_ray.direction.y) < 0.0001f)
			return false;
		float t = -_ray.origin.y / _ray.direction.y;
		if (t < 0f)
			return false;
		_point = _ray.origin + _ray.direction * t;
		_point.y = 0f;
		return true;
	}

	private static Quaternion RotationFromDirection(Vector3 _direction)
	{
		_direction.y = 0f;
		if (_direction.sqrMagnitude < c_ClickEpsilonSqr)
			return Quaternion.identity;
		return Quaternion.LookRotation(_direction.normalized, Vector3.up);
	}
	#endregion

	#region GUI And Gizmos
	private void DrawScreenLabels()
	{
		Camera cam = ResolveCamera();
		if (cam == null || m_Hover == null || m_World == null)
			return;
		CoverSlotRegistry registry = m_World.CoverSlotRegistry;
		IReadOnlyList<CoverAssignmentResult> results = m_Hover.Results;
		int drawn = 0;
		for (int i = 0; i < results.Count && drawn < c_MaxGuiLabels; i++)
		{
			CoverAssignmentResult result = results[i];
			if (!result.HasSlot)
				continue;
			CoverSlot slot = result.Slot;
			CoverSlotState state = registry != null ? registry.GetState(slot.SlotId, Time.time) : CoverSlotState.Free;
			Vector3 world = slot.Peek.Position + Vector3.up * 2.1f;
			Vector3 screen = cam.WorldToScreenPoint(world);
			if (screen.z <= 0f)
				continue;
			string label = CoverSlotDebugDraw.FormatSlotLabel(slot, state);
			GUI.Label(new Rect(screen.x - 90f, Screen.height - screen.y - 12f, 240f, 22f), label);
			drawn++;
		}
	}

	private void DrawDebugZones(TacticalWorld _world)
	{
		IReadOnlyList<BakedProtectionZoneRecord> zones = _world.Zones;
		int cap = Mathf.Min(zones.Count, c_MaxGizmoZones);
		for (int i = 0; i < cap; i++)
			ProtectionZoneDebugDraw.Draw(zones[i].ToZone(), false);
	}

	private void DrawReferencePieces()
	{
		ArenaCoverPiece[] pieces = Object.FindObjectsByType<ArenaCoverPiece>(FindObjectsInactive.Exclude);
		for (int i = 0; i < pieces.Length; i++)
		{
			ArenaCoverPiece piece = pieces[i];
			if (piece == null)
				continue;
			Color color = piece.PieceKind == ArenaCoverPiece.Kind.StandingAimFence
				? new Color(1f, 0.85f, 0.2f, 0.8f)
				: piece.PieceKind == ArenaCoverPiece.Kind.StandingFence
					? new Color(0.2f, 0.85f, 1f, 0.8f)
					: new Color(0.9f, 0.4f, 0.9f, 0.8f);
			Gizmos.color = color;
			Vector3 center = piece.transform.position + Vector3.up * (piece.Height * 0.5f);
			Gizmos.DrawWireCube(center, new Vector3(Mathf.Max(0.2f, piece.Width), piece.Height, Mathf.Max(0.2f, piece.Thickness)));
		}
	}

	private void DrawDebugSlots(TacticalWorld _world)
	{
		EnsureDebugSlots(_world);
		CoverSlotRegistry registry = _world.CoverSlotRegistry;
		int cap = Mathf.Min(m_DebugSlots.Count, c_MaxGizmoSlots);
		for (int i = 0; i < cap; i++)
		{
			CoverSlot slot = m_DebugSlots[i];
			bool label = m_ShowLabels && i < c_MaxGizmoLabels;
			CoverSlotDebugDraw.DrawSlot(in slot, m_ShowSlotsPeek, m_ShowSlotsHide, label, label ? 1 : 0);
		}

		if (registry != null && m_ShowLabels)
			DrawPreviewSlotStates(registry);
	}

	private void DrawPreviewSlotStates(CoverSlotRegistry _registry)
	{
		if (m_Hover == null)
			return;
		IReadOnlyList<CoverAssignmentResult> results = m_Hover.Results;
		for (int i = 0; i < results.Count && i < c_MaxGuiLabels; i++)
		{
			CoverAssignmentResult result = results[i];
			if (!result.HasSlot)
				continue;
			CoverSlotState state = _registry.GetState(result.SlotId, Time.time);
			if (state == CoverSlotState.Free)
				continue;
			Gizmos.color = state == CoverSlotState.Preview
				? new Color(0.3f, 1f, 0.5f, 1f)
				: new Color(1f, 0.5f, 0.1f, 1f);
			Gizmos.DrawSphere(result.Slot.Peek.Position + Vector3.up * 0.25f, 0.12f);
		}
	}

	private void EnsureDebugSlots(TacticalWorld _world)
	{
		if (Application.isPlaying && _world.CoverSlots != null)
		{
			int version = _world.GeometryVersion;
			if (m_DebugGeometryVersion != version || m_DebugSlots.Count == 0)
			{
				_world.CoverSlots.CopyAllSlots(m_DebugSlots);
				m_DebugGeometryVersion = version;
			}

			return;
		}

		if (m_LegacyDebugService == null || m_LegacyDebugService.GeometryVersion != _world.GeometryVersion)
		{
			m_LegacyDebugService = new CoverSlotService(
				_world.Zones,
				_world.GeometryVersion,
				NullCoverSlotValidator.Instance,
				_world.ResolveWorldBakeBounds());
			m_LegacyDebugSlots = new List<CoverSlot>(256);
			m_LegacyDebugService.CopyAllSlots(m_LegacyDebugSlots);
		}

		m_DebugSlots.Clear();
		if (m_LegacyDebugSlots != null)
			m_DebugSlots.AddRange(m_LegacyDebugSlots);
	}
	#endregion
}
