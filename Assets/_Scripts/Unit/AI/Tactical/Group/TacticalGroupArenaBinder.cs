using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #16.0 arena binder: 2 combat groups on initial spawn. Intent only, no Transform-follow.
/// </summary>
public static class TacticalGroupArenaBinder
{
	#region Constants
	public const int MembersPerGroup = 6;
	#endregion

	#region Private Fields
	private static int s_NextUnitKey = 1000;
	#endregion

	#region Public Methods
	public static int BindInitialCombatGroups(IReadOnlyList<GameObject> _spawned)
	{
		if (_spawned == null)
			return 0;
		var player = new List<GameObject>(10);
		var enemy = new List<GameObject>(10);
		for (int i = 0; i < _spawned.Count; i++)
		{
			GameObject go = _spawned[i];
			if (go == null || !go.TryGetComponent(out UnitTeam team))
				continue;
			if (team.Team == UnitTeamId.Player)
				player.Add(go);
			else if (team.Team == UnitTeamId.Enemy)
				enemy.Add(go);
		}

		int created = 0;
		if (BindSide(player, TacticalGroupFormationKind.Column, TacticalGroupSpacing.Normal, Vector3.forward))
			created++;
		if (BindSide(enemy, TacticalGroupFormationKind.Line, TacticalGroupSpacing.Compact, Vector3.back))
			created++;
		if (TacticalGroupBoard.MembershipValid())
			UnitDiagnosticCounters.AddPosition("GroupMembershipValid");
		return created;
	}

	private static bool BindSide(
		List<GameObject> _units,
		TacticalGroupFormationKind _formation,
		TacticalGroupSpacing _spacing,
		Vector3 _direction)
	{
		int take = Mathf.Min(MembersPerGroup, _units != null ? _units.Count : 0);
		if (take < 2)
			return false;

		int leaderKey = NextKey();
		TacticalGroup group = TacticalGroupBoard.Create(leaderKey);
		if (group == null)
			return false;
		Attach(_units[0], leaderKey, group.GroupId, TacticalGroupRole.Leader);
		for (int i = 1; i < take; i++)
		{
			int key = NextKey();
			if (!TacticalGroupBoard.TryJoin(group, key))
				continue;
			Attach(_units[i], key, group.GroupId, TacticalGroupRole.Member);
		}

		group.SetFormation(_formation);
		group.SetSpacing(_spacing);
		group.SetDirection(_direction);
		group.SetObjective(TacticalGroupObjective.Advance);
		group.SetTempo(TacticalGroupTempo.Normal);
		TacticalGroupTelemetry.LogCreated(_units[0].transform, group);
		TacticalGroupTelemetry.LogFormation(_units[0].transform, group);
		TacticalGroupTelemetry.LogIntent(_units[0].transform, group);
		TacticalGroupFormationDistribution.Publish(_units[0].transform, group, _units[0].transform.position);
		TacticalGroupCohesion.Observe(_units[0].transform);
		TacticalCqbEntryContract.Observe(_units[0].transform);
		TacticalCqbPositionDistribution.Observe(_units[0].transform);
		return true;
	}

	private static int NextKey()
	{
		s_NextUnitKey++;
		return s_NextUnitKey;
	}

	private static void Attach(GameObject _go, int _key, int _groupId, TacticalGroupRole _role)
	{
		if (_go == null)
			return;
		if (!_go.TryGetComponent(out UnitTacticalGroupMember member))
			member = _go.AddComponent<UnitTacticalGroupMember>();
		member.Bind(_key, _groupId, _role);
	}
	#endregion
}
