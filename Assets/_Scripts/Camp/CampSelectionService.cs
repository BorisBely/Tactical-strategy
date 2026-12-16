using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CampSelectionService : MonoBehaviour
{
	#region Static Access
	private static CampSelectionService s_Instance;

	public static CampSelectionService Instance => s_Instance;
	#endregion

	#region Events
	public event Action<GameObject> SelectionChanged;
	#endregion

	#region Serialized Fields
	[SerializeField] private GameObject m_SelectedUnit;
	#endregion

	#region Public Properties
	public GameObject SelectedUnit => m_SelectedUnit;
	public bool HasSelection => m_SelectedUnit != null;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (s_Instance != null && s_Instance != this)
		{
			Debug.LogWarning($"{nameof(CampSelectionService)}: duplicate instance ignored.", this);
			Destroy(this);
			return;
		}

		s_Instance = this;
	}

	private void OnDestroy()
	{
		if (s_Instance == this)
			s_Instance = null;
	}
	#endregion

	#region Public Methods
	public static CampSelectionService EnsureExists()
	{
		if (s_Instance != null)
			return s_Instance;

		CampSelectionService existing = FindAnyObjectByType<CampSelectionService>(FindObjectsInactive.Include);
		if (existing != null)
			return existing;

		GameObject root = new GameObject(nameof(CampSelectionService));
		return root.AddComponent<CampSelectionService>();
	}

	public void Select(GameObject _unit)
	{
		if (m_SelectedUnit == _unit)
			return;

		m_SelectedUnit = _unit;
		SelectionChanged?.Invoke(m_SelectedUnit);
	}

	public void Clear()
	{
		Select(null);
	}
	#endregion
}
