using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Pool of presentation-only ghost visuals keyed by appearance signature.
/// One visual per signature for all slots; inactive when no preview is active.
/// </summary>
public sealed class UnitCoverGhostPool
{
	#region Private Fields
	private readonly List<UnitCoverGhostVisual> m_Visuals = new List<UnitCoverGhostVisual>(8);
	private readonly List<UnitCoverGhostVisual> m_Active = new List<UnitCoverGhostVisual>(8);
	private Transform m_Parent;
	#endregion

	#region Public Properties
	public Transform Parent => m_Parent;
	public int VisualCount => m_Visuals.Count;
	public int ActiveCount => m_Active.Count;
	public IReadOnlyList<UnitCoverGhostVisual> Visuals => m_Visuals;
	public IReadOnlyList<UnitCoverGhostVisual> ActiveVisuals => m_Active;
	public int CreatedCount { get; private set; }
	#endregion

	#region Public Methods
	public void SetParent(Transform _parent)
	{
		m_Parent = _parent;
		for (int i = 0; i < m_Visuals.Count; i++)
		{
			UnitCoverGhostVisual visual = m_Visuals[i];
			if (visual != null && visual.Root != null && _parent != null)
				visual.Root.transform.SetParent(_parent, false);
		}
	}

	public UnitCoverGhostVisual Acquire(int _signatureHash, Transform _sourceUnit)
	{
		for (int i = 0; i < m_Visuals.Count; i++)
		{
			UnitCoverGhostVisual visual = m_Visuals[i];
			if (visual == null || visual.Root == null)
				continue;
			if (visual.SignatureHash != _signatureHash || visual.IsActive)
				continue;
			AddActive(visual);
			return visual;
		}

		UnitCoverGhostVisual created = UnitCoverGhostVisual.Create(_sourceUnit, _signatureHash, m_Parent);
		if (created == null)
			return null;
		CreatedCount++;
		m_Visuals.Add(created);
		AddActive(created);
		return created;
	}

	public void Hide(UnitCoverGhostVisual _visual)
	{
		if (_visual == null)
			return;
		_visual.Hide();
		m_Active.Remove(_visual);
	}

	public void HideAll()
	{
		for (int i = 0; i < m_Active.Count; i++)
		{
			if (m_Active[i] != null)
				m_Active[i].Hide();
		}

		m_Active.Clear();
	}

	public void DestroyAll()
	{
		HideAll();
		for (int i = 0; i < m_Visuals.Count; i++)
		{
			if (m_Visuals[i] != null)
				m_Visuals[i].Destroy();
		}

		m_Visuals.Clear();
		CreatedCount = 0;
	}
	#endregion

	#region Private Methods
	private void AddActive(UnitCoverGhostVisual _visual)
	{
		if (!m_Active.Contains(_visual))
			m_Active.Add(_visual);
	}
	#endregion
}
