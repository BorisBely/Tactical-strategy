using System.Collections.Generic;
using UnityEngine;

public enum DeploymentMode
{
	MissionDefault,
	Embarked,
	NearVehicle,
	DeploymentPoint
}

public enum SquadLifecycleState
{
	Draft,
	Active,
	Wiped,
	Disbanded
}

public sealed class SquadVisualSettings
{
	public Color32 Color { get; set; } = new Color32(255, 255, 255, 255);
	public int IconId { get; set; }
}

public sealed class SubgroupDefinition
{
	private readonly List<UnitId> m_UnitIds;

	public SubgroupDefinition(SubgroupId _id, string _displayName = null)
	{
		Id = _id;
		DisplayName = _displayName;
		m_UnitIds = new List<UnitId>(4);
	}

	public SubgroupId Id { get; }
	public string DisplayName { get; internal set; }
	public IReadOnlyList<UnitId> UnitIds => m_UnitIds;
	public int UnitCount => m_UnitIds.Count;

	public bool Contains(UnitId _unitId)
	{
		return m_UnitIds.Contains(_unitId);
	}

	public int IndexOfUnit(UnitId _unitId)
	{
		return m_UnitIds.IndexOf(_unitId);
	}

	internal bool AddUnit(UnitId _unitId)
	{
		if (_unitId.IsEmpty || m_UnitIds.Contains(_unitId))
			return false;

		m_UnitIds.Add(_unitId);
		return true;
	}

	internal bool InsertUnit(int _index, UnitId _unitId)
	{
		if (_unitId.IsEmpty || m_UnitIds.Contains(_unitId))
			return false;

		int index = _index < 0
			? m_UnitIds.Count
			: Mathf.Clamp(_index, 0, m_UnitIds.Count);

		m_UnitIds.Insert(index, _unitId);
		return true;
	}

	internal bool RemoveUnit(UnitId _unitId)
	{
		return m_UnitIds.Remove(_unitId);
	}

	internal bool MoveUnit(UnitId _unitId, int _targetIndex)
	{
		int index = m_UnitIds.IndexOf(_unitId);
		if (index < 0)
			return false;

		m_UnitIds.RemoveAt(index);
		m_UnitIds.Insert(Mathf.Clamp(_targetIndex, 0, m_UnitIds.Count), _unitId);
		return true;
	}

	internal void ClearUnits()
	{
		m_UnitIds.Clear();
	}
}

public sealed class SquadDefinition
{
	private readonly List<SubgroupDefinition> m_Subgroups;

	public SquadDefinition(SquadId _id, int _displayNumber = 0)
	{
		Id = _id;
		DisplayNumber = _displayNumber;
		Deployment = DeploymentMode.MissionDefault;
		Lifecycle = SquadLifecycleState.Draft;
		Visuals = new SquadVisualSettings();
		m_Subgroups = new List<SubgroupDefinition>(6);
	}

	public SquadId Id { get; }
	public int DisplayNumber { get; internal set; }
	public string DisplayName { get; internal set; }
	public string Hotkey { get; internal set; }
	public IReadOnlyList<SubgroupDefinition> Subgroups => m_Subgroups;
	public VehicleId? AssignedVehicle { get; internal set; }
	public SquadId? PassengerSquadId { get; internal set; }
	public SquadId? TransportHostSquadId { get; internal set; }
	public DeploymentMode Deployment { get; internal set; }
	public DeploymentPointId? DeploymentPoint { get; internal set; }
	public SquadVisualSettings Visuals { get; }
	public SquadLifecycleState Lifecycle { get; internal set; }

	public int UnitCount
	{
		get
		{
			int count = 0;
			for (int i = 0; i < m_Subgroups.Count; i++)
				count += m_Subgroups[i].UnitCount;

			return count;
		}
	}

	public int SubgroupCount => m_Subgroups.Count;

	public SubgroupDefinition FindSubgroup(SubgroupId _id)
	{
		for (int i = 0; i < m_Subgroups.Count; i++)
		{
			if (m_Subgroups[i].Id == _id)
				return m_Subgroups[i];
		}

		return null;
	}

	public int IndexOfSubgroup(SubgroupId _id)
	{
		for (int i = 0; i < m_Subgroups.Count; i++)
		{
			if (m_Subgroups[i].Id == _id)
				return i;
		}

		return -1;
	}

	internal SubgroupDefinition AddSubgroup(SubgroupId _id, string _displayName = null)
	{
		if (_id.IsEmpty)
			return null;

		for (int i = 0; i < m_Subgroups.Count; i++)
		{
			if (m_Subgroups[i].Id == _id)
				return null;
		}

		SubgroupDefinition subgroup = new SubgroupDefinition(_id, _displayName);
		m_Subgroups.Add(subgroup);
		return subgroup;
	}

	internal bool InsertSubgroup(int _index, SubgroupDefinition _subgroup)
	{
		if (_subgroup == null || _subgroup.Id.IsEmpty)
			return false;

		if (IndexOfSubgroup(_subgroup.Id) >= 0)
			return false;

		int index = _index < 0
			? m_Subgroups.Count
			: Mathf.Clamp(_index, 0, m_Subgroups.Count);

		m_Subgroups.Insert(index, _subgroup);
		return true;
	}

	internal bool RemoveSubgroup(SubgroupId _id)
	{
		int index = IndexOfSubgroup(_id);
		if (index < 0)
			return false;

		m_Subgroups.RemoveAt(index);
		return true;
	}

	internal bool MoveSubgroup(SubgroupId _id, int _targetIndex)
	{
		int index = IndexOfSubgroup(_id);
		if (index < 0)
			return false;

		SubgroupDefinition subgroup = m_Subgroups[index];
		m_Subgroups.RemoveAt(index);
		int targetIndex = _targetIndex < 0
			? m_Subgroups.Count
			: Mathf.Clamp(_targetIndex, 0, m_Subgroups.Count);

		m_Subgroups.Insert(targetIndex, subgroup);
		return true;
	}
}

public sealed class SquadRuntimeState
{
	private readonly List<UnitId> m_Casualties;

	public SquadRuntimeState(SquadId _id)
	{
		Id = _id;
		Lifecycle = SquadLifecycleState.Draft;
		m_Casualties = new List<UnitId>(4);
	}

	public SquadId Id { get; }
	public SquadLifecycleState Lifecycle { get; internal set; }
	public IReadOnlyList<UnitId> Casualties => m_Casualties;

	internal void AddCasualty(UnitId _unitId)
	{
		if (_unitId.IsEmpty || m_Casualties.Contains(_unitId))
			return;

		m_Casualties.Add(_unitId);
	}
}
