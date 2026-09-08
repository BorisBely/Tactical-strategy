using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #16.1 candidate origin. Formation is a preference source, not a movement mode.
/// </summary>
public enum TacticalCandidateSource
{
	Tactical = 0,
	Formation = 1,
	Cqb = 2
}

/// <summary>
/// #16.1 one member's formation preference. Not a reserved slot. Not a Transform write.
/// </summary>
public readonly struct FormationDistributionMember
{
	#region Public Fields
	public readonly int UnitId;
	public readonly int MemberIndex;
	public readonly int MemberCount;
	public readonly TacticalGroupFormationKind Formation;
	public readonly Vector3 LocalOffset;
	public readonly Vector3 RelativeOffset;
	public readonly Vector3 PreferredWorldPosition;
	public readonly TacticalCandidateSource Source;
	public readonly bool Valid;
	#endregion

	#region Constructors
	public FormationDistributionMember(
		int _unitId,
		int _memberIndex,
		int _memberCount,
		TacticalGroupFormationKind _formation,
		Vector3 _localOffset,
		Vector3 _relativeOffset,
		Vector3 _preferredWorldPosition,
		bool _valid)
	{
		UnitId = _unitId;
		MemberIndex = _memberIndex;
		MemberCount = _memberCount;
		Formation = _formation;
		LocalOffset = _localOffset;
		RelativeOffset = _relativeOffset;
		PreferredWorldPosition = _preferredWorldPosition;
		Source = TacticalCandidateSource.Formation;
		Valid = _valid;
	}
	#endregion
}

/// <summary>#16.1 snapshot for one group. Does not pick a winning candidate.</summary>
public readonly struct FormationDistributionSnapshot
{
	#region Public Fields
	public readonly int GroupId;
	public readonly int LeaderUnitId;
	public readonly TacticalGroupFormationKind Formation;
	public readonly Vector3 Direction;
	public readonly Vector3 LeaderWorldPosition;
	public readonly int MemberCount;
	public readonly int Generated;
	public readonly int Valid;
	public readonly FormationDistributionMember[] Members;
	#endregion

	#region Constructors
	public FormationDistributionSnapshot(
		int _groupId,
		int _leaderUnitId,
		TacticalGroupFormationKind _formation,
		Vector3 _direction,
		Vector3 _leaderWorldPosition,
		FormationDistributionMember[] _members)
	{
		GroupId = _groupId;
		LeaderUnitId = _leaderUnitId;
		Formation = _formation;
		Direction = TacticalGroupSector.PlanarForward(_direction);
		LeaderWorldPosition = _leaderWorldPosition;
		Members = _members ?? System.Array.Empty<FormationDistributionMember>();
		MemberCount = Members.Length;
		int generated = 0;
		int valid = 0;
		for (int i = 0; i < Members.Length; i++)
		{
			generated++;
			if (Members[i].Valid)
				valid++;
		}

		Generated = generated;
		Valid = valid;
	}
	#endregion
}

/// <summary>
/// #16.1 Formation → member-specific candidate preference.
/// Does not Move, Fire, reserve, or own slots.
/// </summary>
public static class TacticalGroupFormationDistribution
{
	#region Constants
	public const int FormationCandidateIdBase = 9000;
	#endregion

	#region Private Fields
	private static readonly Dictionary<int, int> s_PublishedSignature = new Dictionary<int, int>(8);
	#endregion

	#region Public Methods
	public static void Reset()
	{
		s_PublishedSignature.Clear();
	}

	public static FormationDistributionSnapshot Build(TacticalGroup _group, Vector3 _leaderWorld)
	{
		if (_group == null)
			return new FormationDistributionSnapshot(
				0, 0, TacticalGroupFormationKind.Column, Vector3.forward, _leaderWorld, null);

		int count = _group.MemberCount;
		var members = new FormationDistributionMember[count];
		for (int i = 0; i < count; i++)
		{
			int unitId = _group.MemberAt(i);
			Vector3 local = TacticalGroupFormationLayout.GetLocalOffset(
				_group.Formation, _group.Spacing, i, count);
			Vector3 relative = TacticalGroupFormationLayout.RotateOffset(local, _group.Direction);
			Vector3 world = _leaderWorld + relative;
			bool valid = IsFinite(world);
			members[i] = new FormationDistributionMember(
				unitId, i, count, _group.Formation, local, relative, world, valid);
		}

		return new FormationDistributionSnapshot(
			_group.GroupId,
			_group.LeaderUnitId,
			_group.Formation,
			_group.Direction,
			_leaderWorld,
			members);
	}

	public static bool TryGetMember(
		in FormationDistributionSnapshot _snapshot,
		int _unitId,
		out FormationDistributionMember _member)
	{
		_member = default;
		if (_snapshot.Members == null)
			return false;
		for (int i = 0; i < _snapshot.Members.Length; i++)
		{
			if (_snapshot.Members[i].UnitId != _unitId)
				continue;
			_member = _snapshot.Members[i];
			return true;
		}

		return false;
	}

	public static bool TryCreateCandidate(
		in FormationDistributionSnapshot _snapshot,
		int _unitId,
		out WeaponPositionCandidate _candidate)
	{
		_candidate = default;
		if (!TryGetMember(in _snapshot, _unitId, out FormationDistributionMember member) || !member.Valid)
			return false;
		_candidate = new WeaponPositionCandidate(
			FormationCandidateIdBase + member.MemberIndex,
			member.PreferredWorldPosition,
			WeaponFireDisciplineDistanceBand.Mid,
			WeaponTacticalSectorWidth.Standard,
			0.5f,
			false,
			0.5f,
			true,
			TacticalCandidateSource.Formation);
		return true;
	}

	public static bool TryAppendCandidate(
		in FormationDistributionSnapshot _snapshot,
		int _unitId,
		List<WeaponPositionCandidate> _candidates)
	{
		if (_candidates == null)
			return false;
		if (!TryCreateCandidate(in _snapshot, _unitId, out WeaponPositionCandidate candidate))
			return false;
		_candidates.Add(candidate);
		UnitDiagnosticCounters.AddPosition("FormationCandidatesGenerated");
		return true;
	}

	public static void NoteGenerated(Component _actor)
	{
		if (_actor == null || !_actor.TryGetComponent(out UnitTacticalGroupMember member) || !member.IsGrouped)
			return;
		if (!TacticalGroupBoard.TryGet(member.GroupId, out TacticalGroup group))
			return;
		Vector3 leaderWorld = _actor.transform.position;
		if (TacticalGroupBoard.TryGetActor(group.LeaderUnitId, out Transform leader) && leader != null)
			leaderWorld = leader.position;
		FormationDistributionSnapshot snapshot = Build(group, leaderWorld);
		LogIfChanged(_actor, in snapshot);
		if (TryCreateCandidate(in snapshot, member.UnitKey, out _))
			UnitDiagnosticCounters.AddPosition("FormationCandidatesGenerated");
	}

	public static bool LogIfChanged(Component _actor, in FormationDistributionSnapshot _snapshot)
	{
		if (_snapshot.GroupId == 0)
			return false;
		int signature = Signature(in _snapshot);
		if (s_PublishedSignature.TryGetValue(_snapshot.GroupId, out int previous) && previous == signature)
			return false;
		s_PublishedSignature[_snapshot.GroupId] = signature;
		UnitDiagnosticCounters.AddPosition("FormationDistributionEmitted");
		UnitDiagnosticCounters.NoteFormationDistributionApplied();
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.FormationDistribution,
			"formation=" + _snapshot.Formation +
			" members=" + _snapshot.MemberCount +
			" generated=" + _snapshot.Generated +
			" valid=" + _snapshot.Valid +
			" groupId=" + _snapshot.GroupId +
			" leader=" + _snapshot.LeaderUnitId);
		return true;
	}

	public static void Publish(Component _actor, TacticalGroup _group, Vector3 _leaderWorld)
	{
		FormationDistributionSnapshot snapshot = Build(_group, _leaderWorld);
		LogIfChanged(_actor, in snapshot);
	}
	#endregion

	#region Private Methods
	private static int Signature(in FormationDistributionSnapshot _snapshot)
	{
		unchecked
		{
			int hash = _snapshot.GroupId;
			hash = hash * 31 + (int)_snapshot.Formation;
			hash = hash * 31 + _snapshot.LeaderUnitId;
			hash = hash * 31 + _snapshot.MemberCount;
			hash = hash * 31 + _snapshot.Direction.x.GetHashCode();
			hash = hash * 31 + _snapshot.Direction.z.GetHashCode();
			if (_snapshot.Members == null)
				return hash;
			for (int i = 0; i < _snapshot.Members.Length; i++)
				hash = hash * 31 + _snapshot.Members[i].UnitId;
			return hash;
		}
	}

	private static bool IsFinite(Vector3 _value)
	{
		return !(float.IsNaN(_value.x) || float.IsNaN(_value.y) || float.IsNaN(_value.z) ||
		         float.IsInfinity(_value.x) || float.IsInfinity(_value.y) || float.IsInfinity(_value.z));
	}
	#endregion
}
