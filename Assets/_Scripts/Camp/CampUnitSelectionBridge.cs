using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CampUnitSelectionBridge : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private CampSelectionService m_Selection;
	[SerializeField] private CampWindowCoordinator m_WindowCoordinator;
	[SerializeField] private RtsUnitSelectionManager m_RtsSelection;
	#endregion

	#region Private Fields
	private readonly List<RtsUnitMember> m_Buffer = new List<RtsUnitMember>(16);
	private bool m_Subscribed;
	private bool m_Syncing;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		ResolveReferences();
	}

	private void OnEnable()
	{
		ResolveReferences();
		Subscribe();
		UpdateInputGate();
	}

	private void Start()
	{
		ResolveReferences();
		Subscribe();
		SyncInitialSelection();
		UpdateInputGate();
	}

	private void Update()
	{
		ResolveReferences();
		if (!m_Subscribed)
			Subscribe();
		UpdateInputGate();
	}

	private void OnDisable()
	{
		Unsubscribe();
		ApplyInputBlocked(false);
	}

	private void OnDestroy()
	{
		Unsubscribe();
		ApplyInputBlocked(false);
	}
	#endregion

	#region Public Methods
	public void Configure(
		CampSelectionService _selection,
		CampWindowCoordinator _windowCoordinator,
		RtsUnitSelectionManager _rtsSelection)
	{
		Unsubscribe();
		m_Selection = _selection;
		m_WindowCoordinator = _windowCoordinator;
		m_RtsSelection = _rtsSelection;
		Subscribe();
		SyncInitialSelection();
		UpdateInputGate();
	}
	#endregion

	#region Selection Sync
	private void SyncInitialSelection()
	{
		if (m_Selection == null)
			return;

		if (m_Selection.SelectedUnit != null)
		{
			SyncCampToRts();
			return;
		}

		SyncRtsToCamp();
	}

	private void HandleCampSelectionChanged(GameObject _)
	{
		if (m_Syncing)
			return;
		SyncCampToRts();
	}

	private void HandleRtsSelectionChanged()
	{
		if (m_Syncing)
			return;
		SyncRtsToCamp();
	}

	private void SyncCampToRts()
	{
		if (m_RtsSelection == null)
			return;

		m_Syncing = true;
		try
		{
			GameObject selected = m_Selection != null ? m_Selection.SelectedUnit : null;
			RtsUnitMember member = selected != null ? selected.GetComponentInChildren<RtsUnitMember>(true) : null;
			if (member == null)
			{
				m_RtsSelection.ClearSelection();
				return;
			}

			m_Buffer.Clear();
			m_Buffer.Add(member);
			m_RtsSelection.SetSelection(new List<RtsUnitMember>(m_Buffer));
		}
		finally
		{
			m_Syncing = false;
		}
	}

	private void SyncRtsToCamp()
	{
		if (m_RtsSelection == null || m_Selection == null)
			return;

		m_Syncing = true;
		try
		{
			m_Buffer.Clear();
			m_RtsSelection.CopyValidSelectedUnits(m_Buffer);
			GameObject primary = m_Buffer.Count > 0 && m_Buffer[0] != null ? m_Buffer[0].gameObject : null;
			if (m_Selection.SelectedUnit != primary)
				m_Selection.Select(primary);
		}
		finally
		{
			m_Syncing = false;
		}
	}
	#endregion

	#region Input Gate
	private void UpdateInputGate()
	{
		bool blocked = m_WindowCoordinator != null && m_WindowCoordinator.IsAnyWindowOpen;
		ApplyInputBlocked(blocked);
	}

	private void ApplyInputBlocked(bool _blocked)
	{
		if (m_RtsSelection != null && m_RtsSelection.InputBlocked != _blocked)
			m_RtsSelection.SetInputBlocked(_blocked);
		GameCommandInput input = GameCommandInput.Instance;
		if (input != null && input.InputBlocked != _blocked)
			input.SetInputBlocked(_blocked);
	}
	#endregion

	#region Private Methods
	private void ResolveReferences()
	{
		if (m_Selection == null)
			m_Selection = CampSelectionService.Instance;
		if (m_Selection == null)
			m_Selection = FindAnyObjectByType<CampSelectionService>(FindObjectsInactive.Include);
		if (m_WindowCoordinator == null)
			m_WindowCoordinator = FindAnyObjectByType<CampWindowCoordinator>(FindObjectsInactive.Include);
		if (m_RtsSelection == null)
			m_RtsSelection = RtsUnitSelectionManager.Instance;
		if (m_RtsSelection == null)
			m_RtsSelection = FindAnyObjectByType<RtsUnitSelectionManager>(FindObjectsInactive.Include);
	}

	private void Subscribe()
	{
		if (m_Subscribed)
			return;

		if (m_Selection != null)
			m_Selection.SelectionChanged += HandleCampSelectionChanged;
		if (m_RtsSelection != null)
			m_RtsSelection.SelectionChanged += HandleRtsSelectionChanged;
		m_Subscribed = true;
	}

	private void Unsubscribe()
	{
		if (!m_Subscribed)
			return;

		if (m_Selection != null)
			m_Selection.SelectionChanged -= HandleCampSelectionChanged;
		if (m_RtsSelection != null)
			m_RtsSelection.SelectionChanged -= HandleRtsSelectionChanged;
		m_Subscribed = false;
	}
	#endregion
}
