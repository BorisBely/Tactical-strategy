using System.Collections.Generic;
using UnityEngine;

/// <summary>#16.0 group role. Assault/support/cover/reserve belong to #24, not here.</summary>
public enum TacticalGroupRole
{
	Member = 0,
	Leader = 1
}

/// <summary>#16.0 formation as data/intent. Not RTS <see cref="FormationType"/>. Not Transform-follow.</summary>
public enum TacticalGroupFormationKind
{
	Column = 0,
	Line = 1,
	Wedge = 2,
	CompressedColumn = 3
}

/// <summary>#16.0 relative spacing intent. Not collision, path, or slot assignment.</summary>
public enum TacticalGroupSpacing
{
	Compact = 0,
	Normal = 1,
	Wide = 2
}

/// <summary>#16.0 leader tempo intent. Not movement speed mutation.</summary>
public enum TacticalGroupTempo
{
	Slow = 0,
	Normal = 1,
	Fast = 2
}

/// <summary>#16.0 group objective intent. Not a MoveTo command.</summary>
public enum TacticalGroupObjective
{
	None = 0,
	Hold = 1,
	Advance = 2
}

/// <summary>#16.0 formation may break on contact. Individual AI stays valid.</summary>
public enum TacticalGroupFormationIntegrity
{
	Intact = 0,
	Degraded = 1,
	Broken = 2
}

/// <summary>
/// #16.0 group-level attention sector. Not ThreatDirection knowledge.
/// </summary>
public readonly struct TacticalGroupSector
{
	#region Public Fields
	public readonly Vector3 Direction;
	public readonly float HalfAngleDegrees;
	#endregion

	#region Constructors
	public TacticalGroupSector(Vector3 _direction, float _halfAngleDegrees)
	{
		Direction = PlanarForward(_direction);
		HalfAngleDegrees = Mathf.Clamp(_halfAngleDegrees, 1f, 180f);
	}
	#endregion

	#region Public Properties
	public static TacticalGroupSector Default => new TacticalGroupSector(Vector3.forward, 45f);
	#endregion

	#region Public Methods
	public static Vector3 PlanarForward(Vector3 _direction)
	{
		Vector3 planar = new Vector3(_direction.x, 0f, _direction.z);
		if (planar.sqrMagnitude < 0.0001f)
			return Vector3.forward;
		return planar.normalized;
	}
	#endregion
}

/// <summary>#16.0 snapshot of group intent. Members read this; nobody writes Transform from it.</summary>
public readonly struct TacticalGroupIntent
{
	#region Public Fields
	public readonly int GroupId;
	public readonly int LeaderUnitId;
	public readonly int MemberCount;
	public readonly TacticalGroupRole ViewerRole;
	public readonly TacticalGroupFormationKind Formation;
	public readonly TacticalGroupSpacing Spacing;
	public readonly TacticalGroupTempo Tempo;
	public readonly TacticalGroupObjective Objective;
	public readonly TacticalGroupFormationIntegrity Integrity;
	public readonly Vector3 Direction;
	public readonly float SectorHalfAngleDegrees;
	#endregion

	#region Constructors
	public TacticalGroupIntent(
		int _groupId,
		int _leaderUnitId,
		int _memberCount,
		TacticalGroupRole _viewerRole,
		TacticalGroupFormationKind _formation,
		TacticalGroupSpacing _spacing,
		TacticalGroupTempo _tempo,
		TacticalGroupObjective _objective,
		TacticalGroupFormationIntegrity _integrity,
		Vector3 _direction,
		float _sectorHalfAngleDegrees)
	{
		GroupId = _groupId;
		LeaderUnitId = _leaderUnitId;
		MemberCount = _memberCount;
		ViewerRole = _viewerRole;
		Formation = _formation;
		Spacing = _spacing;
		Tempo = _tempo;
		Objective = _objective;
		Integrity = _integrity;
		Direction = TacticalGroupSector.PlanarForward(_direction);
		SectorHalfAngleDegrees = _sectorHalfAngleDegrees;
	}
	#endregion
}

/// <summary>#16.0 one membership row. Role is Leader or Member.</summary>
public readonly struct TacticalGroupMember
{
	#region Public Fields
	public readonly int UnitId;
	public readonly TacticalGroupRole Role;
	#endregion

	#region Constructors
	public TacticalGroupMember(int _unitId, TacticalGroupRole _role)
	{
		UnitId = _unitId;
		Role = _role;
	}
	#endregion
}

/// <summary>
/// #16.0 relative formation offsets. Intent geometry, not baked world points, not reservation.
/// </summary>
public static class TacticalGroupFormationLayout
{
	#region Constants
	public const float BaseSpacingMeters = 2.5f;
	public const float CompactScale = 0.7f;
	public const float NormalScale = 1f;
	public const float WideScale = 1.5f;
	public const float CompressedShapeScale = 0.55f;
	#endregion

	#region Public Methods
	public static float SpacingMeters(TacticalGroupSpacing _spacing)
	{
		switch (_spacing)
		{
			case TacticalGroupSpacing.Compact:
				return BaseSpacingMeters * CompactScale;
			case TacticalGroupSpacing.Wide:
				return BaseSpacingMeters * WideScale;
			default:
				return BaseSpacingMeters * NormalScale;
		}
	}

	/// <summary>
	/// Local-frame offset: +Z forward of the formation, +X right. Index 0 is the leader (zero).
	/// Depends on formation + memberIndex + memberCount, not world position.
	/// </summary>
	public static Vector3 GetLocalOffset(
		TacticalGroupFormationKind _kind,
		TacticalGroupSpacing _spacing,
		int _memberIndex,
		int _memberCount)
	{
		if (_memberIndex <= 0)
			return Vector3.zero;
		if (_memberCount > 0 && _memberIndex >= _memberCount)
			return Vector3.zero;

		float step = SpacingMeters(_spacing);
		if (_kind == TacticalGroupFormationKind.CompressedColumn)
			step *= CompressedShapeScale;

		switch (_kind)
		{
			case TacticalGroupFormationKind.Line:
			{
				int pair = (_memberIndex + 1) / 2;
				float sign = (_memberIndex % 2 == 1) ? 1f : -1f;
				return new Vector3(sign * pair * step, 0f, 0f);
			}
			case TacticalGroupFormationKind.Wedge:
			{
				int ring = (_memberIndex + 1) / 2;
				float sign = (_memberIndex % 2 == 1) ? -1f : 1f;
				return new Vector3(sign * ring * step * 0.7f, 0f, -ring * step);
			}
			default:
				return new Vector3(0f, 0f, -_memberIndex * step);
		}
	}

	/// <summary>#16.1 canonical offset API. Local frame, Normal spacing.</summary>
	public static Vector3 GetRelativeOffset(
		TacticalGroupFormationKind _formation,
		int _memberIndex,
		int _memberCount)
	{
		return GetLocalOffset(_formation, TacticalGroupSpacing.Normal, _memberIndex, _memberCount);
	}

	public static Vector3 RotateOffset(Vector3 _localOffset, Vector3 _direction)
	{
		Vector3 forward = TacticalGroupSector.PlanarForward(_direction);
		Vector3 right = Vector3.Cross(Vector3.up, forward);
		if (right.sqrMagnitude < 0.0001f)
			right = Vector3.right;
		right.Normalize();
		return right * _localOffset.x + Vector3.up * _localOffset.y + forward * _localOffset.z;
	}

	/// <summary>
	/// Relative offset from leader origin, rotated by group direction.
	/// Index 0 is the leader (zero). Does not return a world position.
	/// </summary>
	public static Vector3 RelativeOffset(
		TacticalGroupFormationKind _kind,
		TacticalGroupSpacing _spacing,
		Vector3 _direction,
		int _memberIndex)
	{
		int count = _memberIndex < 0 ? 0 : _memberIndex + 1;
		return RelativeOffset(_kind, _spacing, _direction, _memberIndex, count);
	}

	public static Vector3 RelativeOffset(
		TacticalGroupFormationKind _kind,
		TacticalGroupSpacing _spacing,
		Vector3 _direction,
		int _memberIndex,
		int _memberCount)
	{
		return RotateOffset(GetLocalOffset(_kind, _spacing, _memberIndex, _memberCount), _direction);
	}

	public static Vector3 PreferredWorldPosition(
		Vector3 _leaderWorld,
		TacticalGroupFormationKind _kind,
		TacticalGroupSpacing _spacing,
		Vector3 _direction,
		int _memberIndex,
		int _memberCount)
	{
		return _leaderWorld + RelativeOffset(_kind, _spacing, _direction, _memberIndex, _memberCount);
	}
	#endregion
}

/// <summary>
/// #16.0 group collection. Intent only. Does not Move, Fire, or follow Transforms.
/// </summary>
public sealed class TacticalGroup
{
	#region Private Fields
	private readonly int m_GroupId;
	private readonly List<int> m_Members = new List<int>(8);
	private int m_LeaderUnitId;
	private TacticalGroupFormationKind m_Formation = TacticalGroupFormationKind.Column;
	private TacticalGroupSpacing m_Spacing = TacticalGroupSpacing.Normal;
	private TacticalGroupTempo m_Tempo = TacticalGroupTempo.Normal;
	private TacticalGroupObjective m_Objective = TacticalGroupObjective.None;
	private TacticalGroupFormationIntegrity m_Integrity = TacticalGroupFormationIntegrity.Intact;
	private Vector3 m_Direction = Vector3.forward;
	private float m_SectorHalfAngle = 45f;
	#endregion

	#region Constructors
	public TacticalGroup(int _groupId, int _leaderUnitId)
	{
		m_GroupId = _groupId;
		m_LeaderUnitId = _leaderUnitId;
		if (_leaderUnitId != 0)
			m_Members.Add(_leaderUnitId);
	}
	#endregion

	#region Public Properties
	public int GroupId => m_GroupId;
	public int LeaderUnitId => m_LeaderUnitId;
	public int MemberCount => m_Members.Count;
	public TacticalGroupFormationKind Formation => m_Formation;
	public TacticalGroupSpacing Spacing => m_Spacing;
	public TacticalGroupTempo Tempo => m_Tempo;
	public TacticalGroupObjective Objective => m_Objective;
	public TacticalGroupFormationIntegrity Integrity => m_Integrity;
	public Vector3 Direction => m_Direction;
	public float SectorHalfAngleDegrees => m_SectorHalfAngle;
	public bool HasLeader => m_LeaderUnitId != 0 && IndexOf(m_LeaderUnitId) >= 0;
	#endregion

	#region Public Methods
	public bool TryAdd(int _unitId)
	{
		if (_unitId == 0 || Contains(_unitId))
			return false;
		m_Members.Add(_unitId);
		SortMembers();
		return true;
	}

	public bool Remove(int _unitId)
	{
		int index = IndexOf(_unitId);
		if (index < 0)
			return false;
		m_Members.RemoveAt(index);
		if (_unitId == m_LeaderUnitId)
			ApplyLeaderFallback();
		return true;
	}

	public bool Contains(int _unitId)
	{
		return IndexOf(_unitId) >= 0;
	}

	public TacticalGroupRole RoleOf(int _unitId)
	{
		if (_unitId != 0 && _unitId == m_LeaderUnitId)
			return TacticalGroupRole.Leader;
		return TacticalGroupRole.Member;
	}

	public int MemberAt(int _index)
	{
		if (_index < 0 || _index >= m_Members.Count)
			return 0;
		return m_Members[_index];
	}

	public void CopyMembers(List<int> _into)
	{
		if (_into == null)
			return;
		_into.Clear();
		for (int i = 0; i < m_Members.Count; i++)
			_into.Add(m_Members[i]);
	}

	public TacticalGroupMember[] SnapshotMembers()
	{
		var rows = new TacticalGroupMember[m_Members.Count];
		for (int i = 0; i < m_Members.Count; i++)
		{
			int id = m_Members[i];
			rows[i] = new TacticalGroupMember(id, RoleOf(id));
		}

		return rows;
	}

	public TacticalGroupIntent IntentFor(int _unitId)
	{
		return new TacticalGroupIntent(
			m_GroupId,
			m_LeaderUnitId,
			m_Members.Count,
			RoleOf(_unitId),
			m_Formation,
			m_Spacing,
			m_Tempo,
			m_Objective,
			m_Integrity,
			m_Direction,
			m_SectorHalfAngle);
	}

	public Vector3 RelativeOffsetForIndex(int _memberIndex)
	{
		return TacticalGroupFormationLayout.RelativeOffset(
			m_Formation, m_Spacing, m_Direction, _memberIndex, m_Members.Count);
	}

	public Vector3 LocalOffsetForIndex(int _memberIndex)
	{
		return TacticalGroupFormationLayout.GetLocalOffset(
			m_Formation, m_Spacing, _memberIndex, m_Members.Count);
	}

	public void SetFormation(TacticalGroupFormationKind _formation)
	{
		m_Formation = _formation;
	}

	public void SetSpacing(TacticalGroupSpacing _spacing)
	{
		m_Spacing = _spacing;
	}

	public void SetTempo(TacticalGroupTempo _tempo)
	{
		m_Tempo = _tempo;
	}

	public void SetObjective(TacticalGroupObjective _objective)
	{
		m_Objective = _objective;
	}

	public void SetDirection(Vector3 _direction)
	{
		m_Direction = TacticalGroupSector.PlanarForward(_direction);
	}

	public void SetSector(in TacticalGroupSector _sector)
	{
		m_Direction = _sector.Direction;
		m_SectorHalfAngle = _sector.HalfAngleDegrees;
	}

	public void SetIntegrity(TacticalGroupFormationIntegrity _integrity)
	{
		m_Integrity = _integrity;
	}

	public void SetLeaderIntent(
		Vector3 _direction,
		TacticalGroupTempo _tempo,
		TacticalGroupObjective _objective,
		TacticalGroupFormationKind _formation)
	{
		SetDirection(_direction);
		m_Tempo = _tempo;
		m_Objective = _objective;
		m_Formation = _formation;
	}
	#endregion

	#region Private Methods
	private int IndexOf(int _unitId)
	{
		for (int i = 0; i < m_Members.Count; i++)
		{
			if (m_Members[i] == _unitId)
				return i;
		}

		return -1;
	}

	private void SortMembers()
	{
		m_Members.Sort();
		if (m_LeaderUnitId == 0)
			return;
		int leaderIndex = IndexOf(m_LeaderUnitId);
		if (leaderIndex <= 0)
			return;
		m_Members.RemoveAt(leaderIndex);
		m_Members.Insert(0, m_LeaderUnitId);
	}

	private void ApplyLeaderFallback()
	{
		m_LeaderUnitId = 0;
		if (m_Members.Count == 0)
		{
			m_Integrity = TacticalGroupFormationIntegrity.Broken;
			return;
		}

		int lowest = m_Members[0];
		for (int i = 1; i < m_Members.Count; i++)
		{
			if (m_Members[i] < lowest)
				lowest = m_Members[i];
		}

		m_LeaderUnitId = lowest;
		if (m_Integrity == TacticalGroupFormationIntegrity.Intact)
			m_Integrity = TacticalGroupFormationIntegrity.Degraded;
		SortMembers();
	}
	#endregion
}

/// <summary>#16.0 one-member-one-group board. Not a movement executor.</summary>
public static class TacticalGroupBoard
{
	#region Private Fields
	private static readonly Dictionary<int, TacticalGroup> s_Groups = new Dictionary<int, TacticalGroup>(8);
	private static readonly Dictionary<int, int> s_UnitToGroup = new Dictionary<int, int>(32);
	private static readonly Dictionary<int, Transform> s_Actors = new Dictionary<int, Transform>(32);
	private static int s_NextGroupId = 1;
	#endregion

	#region Public Methods
	public static void Clear()
	{
		s_Groups.Clear();
		s_UnitToGroup.Clear();
		s_Actors.Clear();
		s_NextGroupId = 1;
		TacticalGroupFormationDistribution.Reset();
		TacticalGroupFormationBias.Clear();
		TacticalGroupCohesion.Clear();
		TacticalCqbEntryContract.Clear();
		TacticalCqbPositionDistribution.Clear();
	}

	public static void RegisterActor(int _unitId, Transform _transform)
	{
		if (_unitId == 0 || _transform == null)
			return;
		s_Actors[_unitId] = _transform;
	}

	public static void UnregisterActor(int _unitId)
	{
		if (_unitId == 0)
			return;
		s_Actors.Remove(_unitId);
	}

	public static bool TryGetActor(int _unitId, out Transform _transform)
	{
		return s_Actors.TryGetValue(_unitId, out _transform) && _transform != null;
	}

	public static int GroupCount => s_Groups.Count;

	public static TacticalGroup Create(int _leaderUnitId)
	{
		if (_leaderUnitId != 0 && s_UnitToGroup.ContainsKey(_leaderUnitId))
			return null;
		int id = s_NextGroupId++;
		var group = new TacticalGroup(id, _leaderUnitId);
		s_Groups[id] = group;
		if (_leaderUnitId != 0)
			s_UnitToGroup[_leaderUnitId] = id;
		UnitDiagnosticCounters.NoteGroupContractApplied();
		UnitDiagnosticCounters.AddPosition("GroupCreated");
		return group;
	}

	public static bool TryGet(int _groupId, out TacticalGroup _group)
	{
		return s_Groups.TryGetValue(_groupId, out _group);
	}

	public static bool TryGetGroupOf(int _unitId, out TacticalGroup _group)
	{
		_group = null;
		if (!s_UnitToGroup.TryGetValue(_unitId, out int groupId))
			return false;
		return s_Groups.TryGetValue(groupId, out _group);
	}

	public static bool TryJoin(TacticalGroup _group, int _unitId)
	{
		if (_group == null || _unitId == 0)
			return false;
		if (s_UnitToGroup.ContainsKey(_unitId))
			return false;
		if (!_group.TryAdd(_unitId))
			return false;
		s_UnitToGroup[_unitId] = _group.GroupId;
		UnitDiagnosticCounters.AddPosition("GroupMembershipAssigned");
		return true;
	}

	public static bool TryLeave(int _unitId)
	{
		if (!s_UnitToGroup.TryGetValue(_unitId, out int groupId))
			return false;
		if (!s_Groups.TryGetValue(groupId, out TacticalGroup group))
		{
			s_UnitToGroup.Remove(_unitId);
			return false;
		}

		bool removed = group.Remove(_unitId);
		s_UnitToGroup.Remove(_unitId);
		return removed;
	}

	public static bool MembershipValid()
	{
		foreach (KeyValuePair<int, int> pair in s_UnitToGroup)
		{
			if (!s_Groups.TryGetValue(pair.Value, out TacticalGroup group) || !group.Contains(pair.Key))
				return false;
		}

		foreach (KeyValuePair<int, TacticalGroup> group in s_Groups)
		{
			int leaders = 0;
			var seen = new HashSet<int>();
			for (int i = 0; i < group.Value.MemberCount; i++)
			{
				int id = group.Value.MemberAt(i);
				if (!seen.Add(id))
					return false;
				if (group.Value.RoleOf(id) == TacticalGroupRole.Leader)
					leaders++;
			}

			if (group.Value.MemberCount > 0 && leaders != 1)
				return false;
		}

		return true;
	}
	#endregion
}

/// <summary>#16.0 event telemetry. Not per-frame positions.</summary>
public static class TacticalGroupTelemetry
{
	#region Public Methods
	public static string Format(
		int _groupId,
		int _leaderUnitId,
		int _memberCount,
		TacticalGroupFormationKind _formation,
		TacticalGroupSpacing _spacing,
		Vector3 _direction,
		float _sectorHalfAngle)
	{
		return
			"groupId=" + _groupId +
			" leader=" + _leaderUnitId +
			" memberCount=" + _memberCount +
			" formation=" + _formation +
			" spacing=" + _spacing +
			" direction=" + UnitActionLog.F2(_direction.x) + "," + UnitActionLog.F2(_direction.z) +
			" sector=" + UnitActionLog.F2(_sectorHalfAngle);
	}

	public static void LogCreated(Component _actor, TacticalGroup _group)
	{
		if (_group == null)
			return;
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.GroupCreated,
			Format(
				_group.GroupId,
				_group.LeaderUnitId,
				_group.MemberCount,
				_group.Formation,
				_group.Spacing,
				_group.Direction,
				_group.SectorHalfAngleDegrees));
	}

	public static void LogFormation(Component _actor, TacticalGroup _group)
	{
		if (_group == null)
			return;
		UnitDiagnosticCounters.AddPosition("GroupFormationEmitted");
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.GroupFormation,
			Format(
				_group.GroupId,
				_group.LeaderUnitId,
				_group.MemberCount,
				_group.Formation,
				_group.Spacing,
				_group.Direction,
				_group.SectorHalfAngleDegrees));
	}

	public static void LogIntent(Component _actor, TacticalGroup _group)
	{
		if (_group == null)
			return;
		UnitDiagnosticCounters.AddPosition("GroupIntentEmitted");
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.GroupIntent,
			Format(
				_group.GroupId,
				_group.LeaderUnitId,
				_group.MemberCount,
				_group.Formation,
				_group.Spacing,
				_group.Direction,
				_group.SectorHalfAngleDegrees));
	}
	#endregion
}
