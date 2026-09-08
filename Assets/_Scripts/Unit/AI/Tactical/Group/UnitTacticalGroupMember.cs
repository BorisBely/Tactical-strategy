using UnityEngine;

/// <summary>
/// #16.0 carrier: this unit belongs to a tactical group. Reads intent. Does not Move or Fire.
/// </summary>
[DisallowMultipleComponent]
public sealed class UnitTacticalGroupMember : MonoBehaviour
{
	#region Private Fields
	private int m_UnitKey;
	private int m_GroupId;
	private TacticalGroupRole m_Role;
	#endregion

	#region Public Properties
	public int UnitKey => m_UnitKey;
	public int GroupId => m_GroupId;
	public TacticalGroupRole Role => m_Role;
	public bool IsGrouped => m_GroupId != 0;
	#endregion

	#region Public Methods
	public void Bind(int _unitKey, int _groupId, TacticalGroupRole _role)
	{
		if (m_UnitKey != 0 && m_UnitKey != _unitKey)
			TacticalGroupBoard.UnregisterActor(m_UnitKey);
		m_UnitKey = _unitKey;
		m_GroupId = _groupId;
		m_Role = _role;
		if (_unitKey != 0)
			TacticalGroupBoard.RegisterActor(_unitKey, transform);
	}

	public bool TryGetIntent(out TacticalGroupIntent _intent)
	{
		_intent = default;
		if (m_GroupId == 0 || !TacticalGroupBoard.TryGet(m_GroupId, out TacticalGroup group))
			return false;
		_intent = group.IntentFor(m_UnitKey);
		return true;
	}

	public bool TryGetDistribution(out FormationDistributionSnapshot _snapshot, out FormationDistributionMember _member)
	{
		_snapshot = default;
		_member = default;
		if (m_GroupId == 0 || !TacticalGroupBoard.TryGet(m_GroupId, out TacticalGroup group))
			return false;
		Vector3 leaderWorld = transform.position;
		if (TacticalGroupBoard.TryGetActor(group.LeaderUnitId, out Transform leader) && leader != null)
			leaderWorld = leader.position;
		_snapshot = TacticalGroupFormationDistribution.Build(group, leaderWorld);
		return TacticalGroupFormationDistribution.TryGetMember(in _snapshot, m_UnitKey, out _member);
	}
	#endregion

	#region Unity Lifecycle
	private void OnDestroy()
	{
		if (m_UnitKey != 0)
			TacticalGroupBoard.UnregisterActor(m_UnitKey);
	}
	#endregion
}
