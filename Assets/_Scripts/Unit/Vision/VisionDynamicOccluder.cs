using UnityEngine;

/// <summary>
/// Registers a movable object (unit, vehicle, door, movable wall) in <see cref="VisionOccluderGrid"/>.
/// The tracker is event/threshold based: idle objects do no bounds work; changes bump cell revisions.
/// </summary>
[DisallowMultipleComponent]
public sealed class VisionDynamicOccluder : MonoBehaviour
{
	#region Serialized
	[SerializeField, Min(0f)] private float m_PositionThresholdMeters = 0.25f;
	[SerializeField, Range(0f, 90f)] private float m_RotationThresholdDegrees = 2f;
	#endregion

	#region Static Tracking
	private static readonly System.Collections.Generic.List<VisionDynamicOccluder> s_Active =
		new System.Collections.Generic.List<VisionDynamicOccluder>(128);
	private static int s_Cursor;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		s_Active.Clear();
		s_Cursor = 0;
	}

	/// <summary>Budgeted slice of occluder state checks (returns true if any object was tracked).</summary>
	public static int ActiveCount => s_Active.Count;

	/// <summary>Called after the global occluder grid is cleared: force re-registration.</summary>
	public static void ResetForTests()
	{
		s_Active.Clear();
		s_Cursor = 0;
	}

	public static void OnGridCleared()
	{
		s_Cursor = 0;
		for (int i = 0; i < s_Active.Count; i++)
		{
			VisionDynamicOccluder occluder = s_Active[i];
			if (occluder == null)
				continue;
			occluder.m_Registered = false;
			occluder.m_ForceRefresh = true;
		}
	}

	public static void TickBudgeted(int _maxChecks)
	{
		int count = s_Active.Count;
		if (count == 0 || _maxChecks <= 0)
			return;
		int checks = Mathf.Min(count, _maxChecks);
		for (int i = 0; i < checks; i++)
		{
			if (s_Active.Count == 0)
				break;
			s_Cursor %= s_Active.Count;
			VisionDynamicOccluder occluder = s_Active[s_Cursor];
			s_Cursor = (s_Cursor + 1) % s_Active.Count;
			if (occluder != null && occluder.isActiveAndEnabled)
				occluder.UpdateOccluder(false);
		}
	}
	#endregion

	#region Private Fields
	private int m_OccluderId;
	private bool m_Registered;
	private Collider[] m_Colliders;
	private Renderer[] m_Renderers;
	private bool[] m_ColliderActive;
	private Vector3 m_LastPosition;
	private Quaternion m_LastRotation;
	private bool m_HasTransformState;
	private bool m_ForceRefresh;
	#endregion

	#region Public Properties
	public bool IsRegistered => m_Registered;
	public int OccluderId => m_OccluderId;
	#endregion

	#region Public Static Methods
	public static VisionDynamicOccluder Ensure(GameObject _gameObject)
	{
		if (_gameObject == null)
			return null;
		if (_gameObject.TryGetComponent(out VisionDynamicOccluder existing))
			return existing;
		return _gameObject.AddComponent<VisionDynamicOccluder>();
	}

	public static VisionDynamicOccluder Ensure(Component _component)
	{
		return _component != null ? Ensure(_component.gameObject) : null;
	}

	/// <summary>Dev validator: collects movable objects (rigidbodies/vehicles/units) without an occluder marker.</summary>
	public static int CollectUnregisteredMovable(GameObject[] _roots, System.Collections.Generic.List<GameObject> _out)
	{
		int count = 0;
		if (_roots == null || _out == null)
			return 0;

		for (int i = 0; i < _roots.Length; i++)
		{
			GameObject root = _roots[i];
			if (root == null)
				continue;
			AddIfUnregistered(root.GetComponentsInChildren<Rigidbody>(true), _out, ref count);
			AddIfUnregistered(root.GetComponentsInChildren<VehicleController>(true), _out, ref count);
			AddIfUnregistered(root.GetComponentsInChildren<UnitVision>(true), _out, ref count);
		}

		return count;
	}

	private static void AddIfUnregistered<T>(T[] _components, System.Collections.Generic.List<GameObject> _out, ref int _count)
		where T : Component
	{
		if (_components == null)
			return;
		for (int i = 0; i < _components.Length; i++)
		{
			Component component = _components[i];
			if (component == null)
				continue;
			GameObject go = component.gameObject;
			if (go.GetComponentInParent<VisionDynamicOccluder>() != null)
				continue;
			if (_out.Contains(go))
				continue;
			_out.Add(go);
			_count++;
		}
	}
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		m_OccluderId = GetEntityId().GetHashCode();
	}

	private void OnEnable()
	{
		if (m_OccluderId == 0)
			m_OccluderId = GetEntityId().GetHashCode();
		if (!s_Active.Contains(this))
			s_Active.Add(this);
		CollectTargets();
		m_ForceRefresh = true;
		UpdateOccluder(true);
	}

	private void OnDisable()
	{
		Unregister();
		s_Active.Remove(this);
	}
	#endregion

	#region Public Methods
	public void NotifyChanged()
	{
		m_ForceRefresh = true;
		if (isActiveAndEnabled)
			UpdateOccluder(true);
	}

	public void RefreshNow()
	{
		NotifyChanged();
	}
	#endregion

	#region Private Methods
	private void CollectTargets()
	{
		m_Colliders = GetComponentsInChildren<Collider>(true);
		m_Renderers = GetComponentsInChildren<Renderer>(true);
		m_ColliderActive = new bool[m_Colliders.Length];
		for (int i = 0; i < m_Colliders.Length; i++)
			m_ColliderActive[i] = IsColliderActive(m_Colliders[i]);
	}

	private static bool IsColliderActive(Collider _collider)
	{
		return _collider != null && _collider.enabled && !_collider.isTrigger && _collider.gameObject.activeInHierarchy;
	}

	private void UpdateOccluder(bool _force)
	{
		bool changed = _force || m_ForceRefresh || HasTransformChanged() || HasColliderStateChanged();
		if (!changed)
			return;

		m_ForceRefresh = false;
		m_LastPosition = transform.position;
		m_LastRotation = transform.rotation;
		m_HasTransformState = true;

		if (!TryComputeBounds(out Bounds bounds))
		{
			Unregister();
			return;
		}

		if (!m_Registered)
		{
			if (VisionService.OccluderGrid.Register(m_OccluderId, bounds))
				VisionServiceTelemetry.OccluderGridChanges++;
			m_Registered = true;
		}
		else if (VisionService.OccluderGrid.Update(m_OccluderId, bounds))
		{
			VisionServiceTelemetry.OccluderGridChanges++;
		}
	}

	private bool HasTransformChanged()
	{
		if (!m_HasTransformState)
			return true;

		float posThreshold = Mathf.Max(0f, m_PositionThresholdMeters);
		if ((transform.position - m_LastPosition).sqrMagnitude > posThreshold * posThreshold)
			return true;

		float angle = Quaternion.Angle(m_LastRotation, transform.rotation);
		return angle > Mathf.Max(0f, m_RotationThresholdDegrees);
	}

	private bool HasColliderStateChanged()
	{
		if (m_Colliders == null || m_ColliderActive == null || m_Colliders.Length != m_ColliderActive.Length)
		{
			CollectTargets();
			return true;
		}

		bool changed = false;
		for (int i = 0; i < m_Colliders.Length; i++)
		{
			bool active = IsColliderActive(m_Colliders[i]);
			if (active == m_ColliderActive[i])
				continue;
			m_ColliderActive[i] = active;
			changed = true;
		}

		return changed;
	}

	private bool TryComputeBounds(out Bounds _bounds)
	{
		_bounds = default;
		bool hasBounds = false;

		if (m_Colliders != null)
		{
			for (int i = 0; i < m_Colliders.Length; i++)
			{
				Collider collider = m_Colliders[i];
				if (!IsColliderActive(collider))
					continue;
				Encapsulate(ref _bounds, ref hasBounds, collider.bounds);
			}
		}

		if (!hasBounds && m_Renderers != null)
		{
			for (int i = 0; i < m_Renderers.Length; i++)
			{
				Renderer renderer = m_Renderers[i];
				if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
					continue;
				Encapsulate(ref _bounds, ref hasBounds, renderer.bounds);
			}
		}

		return hasBounds;
	}

	private static void Encapsulate(ref Bounds _bounds, ref bool _hasBounds, Bounds _next)
	{
		if (!_hasBounds)
		{
			_bounds = _next;
			_hasBounds = true;
			return;
		}

		_bounds.Encapsulate(_next);
	}

	private void Unregister()
	{
		if (!m_Registered)
			return;
		if (VisionService.OccluderGrid.Unregister(m_OccluderId))
			VisionServiceTelemetry.OccluderGridChanges++;
		m_Registered = false;
	}
	#endregion
}
