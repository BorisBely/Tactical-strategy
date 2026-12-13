using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Маркер и баллистическая траектория РПГ для ручного приказа игрока.
/// Создаётся один раз, переиспользует буферы и материал линии.
/// </summary>
public sealed class RocketLauncherAimMarkerController : MonoBehaviour
{
	private const int c_TrajectoryCapacity = 24;
	private const int c_AimRaycastCapacity = 16;

	private static readonly RaycastHit[] s_AimRaycastHits = new RaycastHit[c_AimRaycastCapacity];

	[SerializeField] private GameObject m_MarkerPrefab;
	[SerializeField] private float m_MarkerScale = 0.3f;
	[SerializeField] private float m_MarkerYOffset = 0.05f;
	[SerializeField] private int m_TrajectorySegments = 20;
	[SerializeField] private float m_TrajectoryStepSeconds = 0.12f;

	private GameObject m_MarkerInstance;
	private Renderer m_MarkerRenderer;
	private LineRenderer m_TrajectoryLine;
	private Camera m_Camera;
	private UnitRocketLauncherOrderController m_Controller;
	private bool m_IsVisible;
	private bool m_HasValidAimTarget;
	private Vector3 m_LastAimWorldPosition;
	private Vector3 m_ImpactPoint;
	private readonly Vector3[] m_TrajectoryBuffer = new Vector3[c_TrajectoryCapacity];
	private Color m_Color = new Color(1f, 0.55f, 0.1f, 0.95f);
	private float m_NextUpdateTime;
	private Vector2 m_LastMousePosition;
	private Vector3 m_LastOrigin;
	private Vector3 m_LastCameraPosition;
	private bool m_HasLastUpdate;

	public bool IsVisible => m_IsVisible;
	public bool HasValidAimTarget => m_HasValidAimTarget;
	public Vector3 LastAimWorldPosition => m_LastAimWorldPosition;
	public Vector3 ImpactPoint => m_ImpactPoint;
	public Vector3 MarkerWorldPosition =>
		m_HasValidAimTarget
			? m_LastAimWorldPosition
			: (m_MarkerInstance != null ? m_MarkerInstance.transform.position : Vector3.zero);

	public void Initialize(
		Camera _camera,
		UnitRocketLauncherOrderController _controller,
		GameObject _markerPrefab = null)
	{
		m_Camera = _camera;
		m_Controller = _controller;
		if (_markerPrefab != null)
			m_MarkerPrefab = _markerPrefab;
		EnsureVisuals();
	}

	public void SetController(UnitRocketLauncherOrderController _controller)
	{
		m_Controller = _controller;
	}

	public void Show()
	{
		if (m_IsVisible)
			return;

		EnsureVisuals();
		m_IsVisible = true;
		m_HasValidAimTarget = false;
		m_HasLastUpdate = false;
		if (m_MarkerInstance != null)
			m_MarkerInstance.SetActive(true);
		if (m_TrajectoryLine != null)
			m_TrajectoryLine.enabled = true;
	}

	public void Hide()
	{
		if (!m_IsVisible)
			return;

		m_IsVisible = false;
		m_HasValidAimTarget = false;
		if (m_MarkerInstance != null)
			m_MarkerInstance.SetActive(false);
		if (m_TrajectoryLine != null)
			m_TrajectoryLine.enabled = false;
	}

	public void SetColor(Color _color)
	{
		m_Color = _color;
		if (m_TrajectoryLine != null)
		{
			m_TrajectoryLine.startColor = _color;
			m_TrajectoryLine.endColor = _color;
		}
	}

	public void UpdateAiming(
		Vector3 _origin,
		RocketLauncherData _data,
		RocketLauncherType _type,
		float _maxRangeMeters,
		Collider[] _ignoreColliders)
	{
		if (!m_IsVisible)
			return;

		if (m_Camera == null)
			m_Camera = Camera.main;
		if (m_Camera == null || Mouse.current == null)
			return;

		Vector2 mousePosition = Mouse.current.position.ReadValue();
		Vector3 cameraPosition = m_Camera.transform.position;
		if (m_HasLastUpdate &&
		    Time.unscaledTime < m_NextUpdateTime &&
		    (mousePosition - m_LastMousePosition).sqrMagnitude < 0.25f &&
		    (cameraPosition - m_LastCameraPosition).sqrMagnitude < 0.0004f &&
		    (m_LastOrigin - _origin).sqrMagnitude < 0.0025f)
			return;

		m_NextUpdateTime = Time.unscaledTime + 1f / 15f;
		m_HasLastUpdate = true;
		m_LastMousePosition = mousePosition;
		m_LastCameraPosition = cameraPosition;
		m_LastOrigin = _origin;

		Ray ray = m_Camera.ScreenPointToRay(mousePosition);
		Vector3 target;
		if (TryGetAimPointFromRay(ray, _ignoreColliders, out RaycastHit aimHit))
			target = aimHit.point;
		else
		{
			Plane plane = new Plane(Vector3.up, new Vector3(0f, _origin.y, 0f));
			if (!plane.Raycast(ray, out float enter))
				return;
			target = ray.GetPoint(enter);
		}

		float maxRange = Mathf.Max(1f, _maxRangeMeters);
		Vector3 delta = target - _origin;
		if (delta.magnitude > maxRange)
			target = _origin + delta.normalized * maxRange;

		float speed = _data != null ? _data.GetMuzzleSpeed(_type) : ProjectileLaunchPermit.RpgMuzzleSpeed;
		float gravity = _data != null ? _data.ProjectileGravity : 9.81f;
		float lifetime = _data != null ? _data.ProjectileLifetimeSeconds : ProjectileLaunchPermit.RocketLifetimeSeconds;

		bool solved = RocketBallistics.TrySolveAimDirection(
			_origin,
			target,
			speed,
			gravity,
			out Vector3 direction,
			out _);

		Vector3 initialVelocity = direction * speed;
		float maxTime = Mathf.Min(lifetime, m_TrajectoryStepSeconds * (m_TrajectorySegments - 1));
		int count = RocketBallistics.SampleTrajectory(
			_origin,
			initialVelocity,
			gravity,
			maxTime,
			m_TrajectoryStepSeconds,
			m_TrajectoryBuffer,
			out bool hitGeometry,
			out Vector3 impactPoint,
			~0,
			_ignoreColliders);

		m_ImpactPoint = impactPoint;
		m_LastAimWorldPosition = target;

		// Ручная точка действительна везде, где решается баллистика: ни живая цель,
		// ни покрытие под точкой не обязательны.
		m_HasValidAimTarget = solved;

		if (m_MarkerInstance != null)
		{
			Vector3 markerPosition = hitGeometry ? impactPoint : target;
			markerPosition.y += m_MarkerYOffset;
			m_MarkerInstance.transform.position = markerPosition;
		}

		if (m_TrajectoryLine != null)
		{
			m_TrajectoryLine.positionCount = count;
			for (int i = 0; i < count; i++)
				m_TrajectoryLine.SetPosition(i, m_TrajectoryBuffer[i]);
			Color color = m_HasValidAimTarget
				? m_Color
				: (_data != null ? _data.AimMarkerInvalidColor : Color.red);
			m_TrajectoryLine.startColor = color;
			m_TrajectoryLine.endColor = color;
		}
	}

	/// <summary>
	/// Луч указателя не должен цеплять самого стрелка: иначе точка падает на юнита под
	/// курсором и выстрел уходит в землю рядом. Пропускаем все его коллайдеры.
	/// </summary>
	private static bool TryGetAimPointFromRay(
		Ray _ray,
		Collider[] _ignoreColliders,
		out RaycastHit _hit)
	{
		_hit = default;
		int count = Physics.RaycastNonAlloc(
			_ray,
			s_AimRaycastHits,
			2000f,
			~0,
			QueryTriggerInteraction.Ignore);

		float bestDistance = float.MaxValue;
		bool found = false;
		for (int i = 0; i < count; i++)
		{
			Collider collider = s_AimRaycastHits[i].collider;
			if (collider == null || ContainsCollider(_ignoreColliders, collider))
				continue;

			if (s_AimRaycastHits[i].distance >= bestDistance)
				continue;

			bestDistance = s_AimRaycastHits[i].distance;
			_hit = s_AimRaycastHits[i];
			found = true;
		}

		return found;
	}

	private static bool ContainsCollider(Collider[] _colliders, Collider _candidate)
	{
		if (_colliders == null)
			return false;

		for (int i = 0; i < _colliders.Length; i++)
		{
			if (_colliders[i] == _candidate)
				return true;
		}

		return false;
	}

	private void EnsureVisuals()
	{
		if (m_MarkerInstance == null)
		{
			if (m_MarkerPrefab != null)
			{
				m_MarkerInstance = Instantiate(m_MarkerPrefab);
				m_MarkerInstance.name = "RocketAimMarker";
			}
			else
			{
				m_MarkerInstance = GameObject.CreatePrimitive(PrimitiveType.Sphere);
				m_MarkerInstance.name = "RocketAimMarkerFallback";
				Collider collider = m_MarkerInstance.GetComponent<Collider>();
				if (collider != null)
					Destroy(collider);
			}

			m_MarkerInstance.transform.localScale = Vector3.one * m_MarkerScale;
			Collider markerCollider = m_MarkerInstance.GetComponent<Collider>();
			if (markerCollider != null)
				markerCollider.enabled = false;
			m_MarkerRenderer = m_MarkerInstance.GetComponentInChildren<Renderer>();
		}

		if (m_TrajectoryLine == null)
		{
			GameObject lineGo = new GameObject("RocketTrajectoryLine");
			lineGo.transform.SetParent(transform, false);
			m_TrajectoryLine = lineGo.AddComponent<LineRenderer>();
			m_TrajectoryLine.useWorldSpace = true;
			m_TrajectoryLine.startWidth = 0.045f;
			m_TrajectoryLine.endWidth = 0.045f;
			m_TrajectoryLine.positionCount = 0;
			Shader shader = Shader.Find("Sprites/Default");
			if (shader != null)
				m_TrajectoryLine.material = new Material(shader);
			m_TrajectoryLine.enabled = false;
		}
	}

	private void OnDestroy()
	{
		if (m_MarkerInstance != null)
			Destroy(m_MarkerInstance);
		if (m_TrajectoryLine != null)
			Destroy(m_TrajectoryLine.gameObject);
	}
}
