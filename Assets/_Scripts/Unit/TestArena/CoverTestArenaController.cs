using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// Manual control panel for the primitive-cover test arena:
/// spawns 10 player / 10 enemy units per button click, spawns 20 neutrals on start,
/// and exposes a single persistent enemy point-of-interest order (approach -> defend/occupy cover).
/// </summary>
[DisallowMultipleComponent]
public sealed class CoverTestArenaController : MonoBehaviour
{
	#region Constants
	private const int c_SquadSpawnCount = 10;
	private const float c_ObjectiveRayDistance = 500f;
	private const float c_NavSampleRadius = 4f;
	private const float c_CaptureRadiusMeters = 3.5f;
	private const float c_SpreadMeters = 1.35f;
	private const float c_PanelWidth = 360f;
	private const float c_PanelHeight = 196f;
	private static Rect s_PanelGuiRect;
	private static bool s_PanelVisible;
	#endregion

	#region Serialized Fields
	[SerializeField] private CombatTestArenaSpawner m_Spawner;
	[SerializeField] private Camera m_Camera;
	[SerializeField] private LayerMask m_GroundMask = 1 << 6;
	#endregion

	#region Private Fields
	private readonly Dictionary<UnitAIController, int> m_Approaching = new Dictionary<UnitAIController, int>(16);
	private readonly HashSet<UnitAIController> m_Defenders = new HashSet<UnitAIController>();
	private readonly List<UnitAIController> m_EnemyBuffer = new List<UnitAIController>(16);
	private readonly List<UnitTeam> m_TeamBuffer = new List<UnitTeam>(64);
	private readonly List<UnitAIController> m_RemoveBuffer = new List<UnitAIController>(16);
	private CoverDemoController m_CoverDemo;
	private GameObject m_ObjectiveMarker;
	private Material m_MarkerMaterial;
	private bool m_HasObjective;
	private Vector3 m_ObjectivePoint;
	private bool m_PickObjectiveMode;
	private int m_PlayerWaves;
	private int m_EnemyWaves;
	private int m_StatusPlayerCount;
	private int m_StatusEnemyCount;
	private string m_LastMessage = "Нейтралы заспавнены. Игрок/враг — по кнопкам.";
	#endregion

	#region Public Properties
	public bool HasObjective => m_HasObjective;
	public CoverDemoController CoverDemo => m_CoverDemo;
	public Vector3 ObjectivePoint => m_ObjectivePoint;
	public bool IsPickingObjective => m_PickObjectiveMode;
	public int ApproachingEnemyCount => m_Approaching.Count;
	public int DefendingEnemyCount => m_Defenders.Count;
	public int PlayerSpawnCount => CountTeam(UnitTeamId.Player);
	public int EnemySpawnCount => CountTeam(UnitTeamId.Enemy);
	public int NeutralSpawnCount => CountTeam(UnitTeamId.Neutral);
	#endregion

	#region Static GUI Hit Test
	public static bool IsPointerOverPanelArea()
	{
		if (CoverDemoController.IsPointerOverPanelArea())
			return true;
		if (!s_PanelVisible || Mouse.current == null)
			return false;

		Vector2 mouse = Mouse.current.position.ReadValue();
		return s_PanelGuiRect.Contains(new Vector2(mouse.x, Screen.height - mouse.y));
	}
	#endregion

	#region Unity Lifecycle
	private void Start()
	{
		if (m_Camera == null)
			m_Camera = Camera.main;
		// Mission-prep presentation roster spawns on its isolated staging platform and may select itself;
		// the arena starts with no selected arena unit until the player spawn button is pressed.
		RtsUnitSelectionManager.Instance?.SetSelection(new List<RtsUnitMember>(0));
		if (m_Spawner != null)
			m_Spawner.SpawnSide(CombatTestSpawnMarker.MarkerSide.Neutral, false);

		TacticalWorld world = TacticalWorld.Find(null);
		Camera camera = m_Camera != null ? m_Camera : Camera.main;
		m_CoverDemo = CoverDemoController.Ensure(gameObject, world, RtsUnitSelectionManager.Instance, camera, m_GroundMask);
	}

	private void OnDisable()
	{
		s_PanelVisible = false;
		SetPickObjectiveMode(false);
		DestroyObjectiveMarker();
	}

	private void OnDestroy()
	{
		if (m_MarkerMaterial != null)
			Destroy(m_MarkerMaterial);
	}

	private void Update()
	{
		if (m_CoverDemo != null)
			m_CoverDemo.Tick();

		if (m_HasObjective)
			UpdateObjectiveEnemies();

		if (!m_PickObjectiveMode)
			return;

		if (PauseMenuController.IsPaused)
			return;

		if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
		{
			SetPickObjectiveMode(false);
			return;
		}

		Mouse mouse = Mouse.current;
		if (mouse == null || !mouse.leftButton.wasPressedThisFrame)
			return;
		if (IsPointerOverPanelArea() || UiPointerUtility.IsPointerOverUi())
			return;

		Camera camera = m_Camera != null ? m_Camera : Camera.main;
		if (camera == null)
			return;

		Ray ray = camera.ScreenPointToRay(mouse.position.ReadValue());
		if (!Physics.Raycast(ray, out RaycastHit hit, c_ObjectiveRayDistance, m_GroundMask, QueryTriggerInteraction.Ignore))
			return;

		if (!TryResolveGroundPoint(hit.point, out Vector3 point))
			return;

		SetObjectivePoint(point);
		SetPickObjectiveMode(false);
	}

	private void OnGUI()
	{
		s_PanelVisible = true;
		s_PanelGuiRect = new Rect(10f, 10f, c_PanelWidth, c_PanelHeight);
		GUI.Box(s_PanelGuiRect, "Cover Test Arena");
		GUILayout.BeginArea(new Rect(s_PanelGuiRect.x + 8f, s_PanelGuiRect.y + 22f,
			s_PanelGuiRect.width - 16f, s_PanelGuiRect.height - 30f));

		GUILayout.BeginHorizontal();
		if (GUILayout.Button("Спавн 10 игроков"))
			SpawnPlayers10();
		if (GUILayout.Button("Спавн 10 врагов"))
			SpawnEnemies10();
		GUILayout.EndHorizontal();

		GUILayout.Space(4f);
		string pickLabel = m_PickObjectiveMode
			? "Отменить выбор точки (ЛКМ по карте)"
			: "Указать точку интереса врагам";
		if (GUILayout.Button(pickLabel))
			SetPickObjectiveMode(!m_PickObjectiveMode);

		bool previousEnabled = GUI.enabled;
		GUI.enabled = m_HasObjective;
		if (GUILayout.Button("Снять точку интереса"))
			ClearObjective();
		GUI.enabled = previousEnabled;

		GUILayout.Space(4f);
		m_StatusPlayerCount = PlayerSpawnCount;
		m_StatusEnemyCount = EnemySpawnCount;
		GUILayout.Label("Игроки: " + m_StatusPlayerCount + "  Враги: " + m_StatusEnemyCount +
			"  Нейтралы: " + NeutralSpawnCount);
		if (m_HasObjective)
		{
			GUILayout.Label("Цель: " + m_ObjectivePoint.x.ToString("F1") + ", " + m_ObjectivePoint.z.ToString("F1") +
				"  идут: " + m_Approaching.Count + "  в обороне: " + m_Defenders.Count);
		}
		else
			GUILayout.Label("Цель не задана");

		GUILayout.Label(m_LastMessage);
		GUILayout.EndArea();
	}
	#endregion

	#region Public Methods
	public int SpawnPlayers10()
	{
		if (m_Spawner == null)
			return 0;
		int before = m_Spawner.SpawnedInstances.Count;
		int count = m_Spawner.SpawnSideWave(CombatTestSpawnMarker.MarkerSide.Player, m_PlayerWaves);
		m_PlayerWaves++;
		SelectFirstArenaPlayer(before);
		m_LastMessage = "Спавн игроков: +" + count;
		return count;
	}

	private void SelectFirstArenaPlayer(int _fromIndex)
	{
		RtsUnitSelectionManager selection = RtsUnitSelectionManager.Instance;
		if (selection == null)
			return;
		IReadOnlyList<GameObject> spawned = m_Spawner.SpawnedInstances;
		for (int i = _fromIndex; i < spawned.Count; i++)
		{
			GameObject unit = spawned[i];
			if (unit == null || !unit.TryGetComponent(out UnitTeam team) || team.Team != UnitTeamId.Player)
				continue;
			if (!unit.TryGetComponent(out RtsUnitMember member))
				continue;
			selection.SetSelection(new List<RtsUnitMember>(1) { member });
			return;
		}
	}

	public int SpawnEnemies10()
	{
		if (m_Spawner == null)
			return 0;
		int count = m_Spawner.SpawnSideWave(CombatTestSpawnMarker.MarkerSide.Enemy, m_EnemyWaves);
		m_EnemyWaves++;
		m_LastMessage = "Спавн врагов: +" + count;
		return count;
	}

	public bool SetObjectivePoint(Vector3 _worldPoint)
	{
		if (!TryResolveGroundPoint(_worldPoint, out Vector3 point))
			return false;

		m_ObjectivePoint = point;
		m_HasObjective = true;
		UpdateObjectiveMarker(point);
		ReissueObjectiveToAllEnemies();
		m_LastMessage = "Точка интереса задана: " + point.x.ToString("F1") + ", " + point.z.ToString("F1");
		return true;
	}

	public void ClearObjective()
	{
		m_HasObjective = false;
		m_Approaching.Clear();
		m_Defenders.Clear();
		DestroyObjectiveMarker();
		m_LastMessage = "Точка интереса снята";
	}

	public void SetPickObjectiveMode(bool _enabled)
	{
		if (m_PickObjectiveMode == _enabled)
			return;

		m_PickObjectiveMode = _enabled;
		if (RtsUnitSelectionManager.Instance != null)
			RtsUnitSelectionManager.Instance.SetInputBlocked(_enabled);
		if (_enabled)
			m_LastMessage = "Клик по карте — поставить точку интереса";
	}
	#endregion

	#region Private Methods - Objective Orders
	private void ReissueObjectiveToAllEnemies()
	{
		CollectEnemyAi();
		m_Approaching.Clear();
		m_Defenders.Clear();
		for (int i = 0; i < m_EnemyBuffer.Count; i++)
		{
			UnitAIController ai = m_EnemyBuffer[i];
			if (ai == null)
				continue;
			BeginApproach(ai, i, m_EnemyBuffer.Count);
		}

		m_EnemyBuffer.Clear();
	}

	private void UpdateObjectiveEnemies()
	{
		if (m_Approaching.Count == 0 && m_Defenders.Count == 0)
			CollectEnemyAi();
		else
			CollectEnemyAi();

		for (int i = 0; i < m_EnemyBuffer.Count; i++)
		{
			UnitAIController ai = m_EnemyBuffer[i];
			if (ai == null)
				continue;
			if (m_Defenders.Contains(ai))
				continue;
			if (!m_Approaching.ContainsKey(ai))
			{
				BeginApproach(ai, m_Approaching.Count + m_Defenders.Count, m_Approaching.Count + m_Defenders.Count + 1);
				continue;
			}

			if (PlanarDistance(ai.transform.position, m_ObjectivePoint) <= c_CaptureRadiusMeters)
				BeginDefend(ai);
		}

		m_RemoveBuffer.Clear();
		foreach (KeyValuePair<UnitAIController, int> pair in m_Approaching)
		{
			if (pair.Key == null)
				m_RemoveBuffer.Add(pair.Key);
		}

		for (int i = 0; i < m_RemoveBuffer.Count; i++)
			m_Approaching.Remove(m_RemoveBuffer[i]);
		m_Defenders.RemoveWhere(controller => controller == null);
		m_EnemyBuffer.Clear();
	}

	private void CollectEnemyAi()
	{
		m_EnemyBuffer.Clear();
		UnitTeam.CopyActive(m_TeamBuffer);
		for (int i = 0; i < m_TeamBuffer.Count; i++)
		{
			UnitTeam team = m_TeamBuffer[i];
			if (team == null || team.Team != UnitTeamId.Enemy)
				continue;
			if (!team.TryGetComponent(out UnitAIController ai) || ai == null)
				continue;
			if (!ai.enabled || !ai.gameObject.activeInHierarchy)
				continue;
			m_EnemyBuffer.Add(ai);
		}
	}

	private void BeginApproach(UnitAIController _ai, int _index, int _count)
	{
		_ai.SetZoneTacticalCoverEnabled(false);
		Vector3 destination = SpreadPoint(m_ObjectivePoint, _index, _count);
		_ai.SetAttack(destination, null);
		m_Approaching[_ai] = _index;
		m_Defenders.Remove(_ai);
	}

	private void BeginDefend(UnitAIController _ai)
	{
		m_Approaching.Remove(_ai);
		_ai.SetDefense(m_ObjectivePoint);
		_ai.SetZoneTacticalCoverEnabled(true);
		m_Defenders.Add(_ai);
	}

	private static Vector3 SpreadPoint(Vector3 _point, int _index, int _count)
	{
		if (_count <= 1)
			return _point;
		float angle = _index / (float)_count * Mathf.PI * 2f;
		return _point + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * c_SpreadMeters;
	}
	#endregion

	#region Private Methods - Marker And Helpers
	private bool TryResolveGroundPoint(Vector3 _worldPoint, out Vector3 _point)
	{
		_point = _worldPoint;
		if (NavMesh.SamplePosition(_worldPoint, out NavMeshHit hit, c_NavSampleRadius, NavMesh.AllAreas))
			_point = hit.position;
		return true;
	}

	private void UpdateObjectiveMarker(Vector3 _point)
	{
		DestroyObjectiveMarker();
		GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
		marker.name = "EnemyObjectiveMarker";
		marker.transform.SetParent(transform, false);
		marker.transform.position = _point + Vector3.up * 0.06f;
		marker.transform.localScale = new Vector3(1.1f, 0.04f, 1.1f);
		Collider baseCollider = marker.GetComponent<Collider>();
		if (baseCollider != null)
		{
			baseCollider.enabled = false;
			Destroy(baseCollider);
		}
		ApplyMarkerMaterial(marker);
		CreateMarkerChild(marker.transform, PrimitiveType.Cylinder, "Pole", new Vector3(0f, 1.2f, 0f), new Vector3(0.08f, 1.2f, 0.08f));
		CreateMarkerChild(marker.transform, PrimitiveType.Cube, "Flag", new Vector3(0.28f, 2.28f, 0f), new Vector3(0.52f, 0.28f, 0.04f));
		m_ObjectiveMarker = marker;
	}

	private void CreateMarkerChild(Transform _parent, PrimitiveType _primitive, string _name, Vector3 _localPosition, Vector3 _localScale)
	{
		GameObject child = GameObject.CreatePrimitive(_primitive);
		child.name = _name;
		child.transform.SetParent(_parent, false);
		child.transform.localPosition = _localPosition;
		child.transform.localScale = _localScale;
		Collider collider = child.GetComponent<Collider>();
		if (collider != null)
		{
			collider.enabled = false;
			Destroy(collider);
		}
		ApplyMarkerMaterial(child);
	}

	private void ApplyMarkerMaterial(GameObject _target)
	{
		if (m_MarkerMaterial == null)
		{
			Shader shader = Shader.Find("Sprites/Default");
			if (shader == null)
				return;
			m_MarkerMaterial = new Material(shader) { name = "EnemyObjectiveMarkerMaterial" };
			m_MarkerMaterial.color = new Color(1f, 0.42f, 0.05f, 0.95f);
		}

		Renderer renderer = _target.GetComponent<Renderer>();
		if (renderer != null)
			renderer.sharedMaterial = m_MarkerMaterial;
	}

	private void DestroyObjectiveMarker()
	{
		if (m_ObjectiveMarker != null)
			Destroy(m_ObjectiveMarker);
		m_ObjectiveMarker = null;
	}

	private int CountTeam(UnitTeamId _team)
	{
		int count = 0;
		UnitTeam.CopyActive(m_TeamBuffer);
		for (int i = 0; i < m_TeamBuffer.Count; i++)
		{
			UnitTeam team = m_TeamBuffer[i];
			if (team == null || team.Team != _team || !team.gameObject.activeInHierarchy)
				continue;
			Vector3 position = team.transform.position;
			if (Mathf.Abs(position.x) <= ArenaCoverSpec.ArenaPlayableHalfX &&
			    Mathf.Abs(position.z) <= ArenaCoverSpec.ArenaPlayableHalfZ)
				count++;
		}

		return count;
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}
	#endregion
}
