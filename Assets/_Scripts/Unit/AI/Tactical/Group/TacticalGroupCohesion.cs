using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #16.3 group structure during movement. Not Transform-follow. Not a recovery solver.
/// </summary>
public enum TacticalGroupCohesionState
{
	Aligned = 0,
	Strained = 1,
	Broken = 2
}

/// <summary>#16.3 one member's observed pose for cohesion. Available=false means unusable for formation.</summary>
public readonly struct TacticalGroupMemberSample
{
	#region Public Fields
	public readonly int UnitId;
	public readonly Vector3 WorldPosition;
	public readonly bool Available;
	#endregion

	#region Constructors
	public TacticalGroupMemberSample(int _unitId, Vector3 _worldPosition, bool _available)
	{
		UnitId = _unitId;
		WorldPosition = _worldPosition;
		Available = _available;
	}
	#endregion
}

/// <summary>#16.3 snapshot. Geometry vs #16.1 preferred positions. Does not pick DesiredPosition.</summary>
public readonly struct TacticalGroupCohesionSnapshot
{
	#region Public Fields
	public readonly int GroupId;
	public readonly int LeaderUnitId;
	public readonly TacticalGroupFormationKind Formation;
	public readonly TacticalGroupSpacing Spacing;
	public readonly TacticalGroupTempo Tempo;
	public readonly TacticalGroupObjective Objective;
	public readonly Vector3 Direction;
	public readonly int MemberCount;
	public readonly int DeviantMembers;
	public readonly int InvalidMembers;
	public readonly TacticalGroupCohesionState State;
	public readonly bool Valid;
	#endregion

	#region Constructors
	public TacticalGroupCohesionSnapshot(
		int _groupId,
		int _leaderUnitId,
		TacticalGroupFormationKind _formation,
		TacticalGroupSpacing _spacing,
		TacticalGroupTempo _tempo,
		TacticalGroupObjective _objective,
		Vector3 _direction,
		int _memberCount,
		int _deviantMembers,
		int _invalidMembers,
		TacticalGroupCohesionState _state,
		bool _valid)
	{
		GroupId = _groupId;
		LeaderUnitId = _leaderUnitId;
		Formation = _formation;
		Spacing = _spacing;
		Tempo = _tempo;
		Objective = _objective;
		Direction = _direction;
		MemberCount = _memberCount;
		DeviantMembers = _deviantMembers;
		InvalidMembers = _invalidMembers;
		State = _state;
		Valid = _valid;
	}
	#endregion

	#region Public Properties
	public static TacticalGroupCohesionSnapshot None => default;
	#endregion
}

/// <summary>
/// #16.3 group movement intent. Tempo/direction/objective for members to read.
/// Not member.speed. Not SetPosition.
/// </summary>
public readonly struct TacticalGroupMovementIntent
{
	#region Public Fields
	public readonly int GroupId;
	public readonly int LeaderUnitId;
	public readonly TacticalGroupFormationKind Formation;
	public readonly TacticalGroupTempo Tempo;
	public readonly TacticalGroupObjective Objective;
	public readonly TacticalGroupCohesionState Cohesion;
	public readonly Vector3 Direction;
	public readonly bool Valid;
	#endregion

	#region Constructors
	public TacticalGroupMovementIntent(
		int _groupId,
		int _leaderUnitId,
		TacticalGroupFormationKind _formation,
		TacticalGroupTempo _tempo,
		TacticalGroupObjective _objective,
		TacticalGroupCohesionState _cohesion,
		Vector3 _direction,
		bool _valid)
	{
		GroupId = _groupId;
		LeaderUnitId = _leaderUnitId;
		Formation = _formation;
		Tempo = _tempo;
		Objective = _objective;
		Cohesion = _cohesion;
		Direction = TacticalGroupSector.PlanarForward(_direction);
		Valid = _valid;
	}
	#endregion

	#region Public Properties
	public static TacticalGroupMovementIntent None => default;
	#endregion
}

/// <summary>
/// #16.3 cohesion + group movement intent.
/// Does not write Transform, reserve, SetPosition, MoveTo, or mutate NavMeshAgent.speed.
/// </summary>
public static class TacticalGroupCohesion
{
	#region Constants
	public const float AlignedSpacingScale = 1.35f;
	public const float StrainSpacingScale = 2.80f;
	public const float BreakSpacingScale = 4.50f;
	public const float CrowdSpacingScale = 0.35f;
	#endregion

	#region Private Fields
	private static readonly Dictionary<int, int> s_CohesionSignature = new Dictionary<int, int>(8);
	private static readonly Dictionary<int, int> s_IntentSignature = new Dictionary<int, int>(8);
	private static readonly List<TacticalGroupMemberSample> s_Scratch = new List<TacticalGroupMemberSample>(8);
	#endregion

	#region Public Methods
	public static void Clear()
	{
		s_CohesionSignature.Clear();
		s_IntentSignature.Clear();
	}

	public static TacticalGroupFormationIntegrity ToIntegrity(TacticalGroupCohesionState _state)
	{
		switch (_state)
		{
			case TacticalGroupCohesionState.Strained:
				return TacticalGroupFormationIntegrity.Degraded;
			case TacticalGroupCohesionState.Broken:
				return TacticalGroupFormationIntegrity.Broken;
			default:
				return TacticalGroupFormationIntegrity.Intact;
		}
	}

	public static TacticalGroupMovementIntent MovementIntent(
		TacticalGroup _group,
		TacticalGroupCohesionState _cohesion)
	{
		if (_group == null)
			return TacticalGroupMovementIntent.None;
		return new TacticalGroupMovementIntent(
			_group.GroupId,
			_group.LeaderUnitId,
			_group.Formation,
			_group.Tempo,
			_group.Objective,
			_cohesion,
			_group.Direction,
			true);
	}

	public static TacticalGroupCohesionSnapshot Evaluate(
		TacticalGroup _group,
		Vector3 _leaderWorld,
		IReadOnlyList<TacticalGroupMemberSample> _samples)
	{
		if (_group == null || _group.MemberCount <= 0)
			return TacticalGroupCohesionSnapshot.None;

		FormationDistributionSnapshot distribution = TacticalGroupFormationDistribution.Build(_group, _leaderWorld);
		float step = TacticalGroupFormationLayout.SpacingMeters(_group.Spacing);
		float aligned = step * AlignedSpacingScale;
		float strain = step * StrainSpacingScale;
		float broken = step * BreakSpacingScale;
		float crowd = step * CrowdSpacingScale;

		int invalid = 0;
		int lagging = 0;
		int far = 0;
		int directional = 0;
		int available = 0;
		for (int i = 0; i < _group.MemberCount; i++)
		{
			int unitId = _group.MemberAt(i);
			if (!TrySample(_samples, unitId, out TacticalGroupMemberSample sample) || !sample.Available)
			{
				invalid++;
				continue;
			}

			available++;
			if (!TacticalGroupFormationDistribution.TryGetMember(in distribution, unitId, out FormationDistributionMember member))
			{
				invalid++;
				continue;
			}

			float dist = Planar(sample.WorldPosition, member.PreferredWorldPosition);
			if (dist > broken)
				far++;
			else if (dist > aligned)
				lagging++;

			Vector3 expected = PlanarVec(member.RelativeOffset);
			Vector3 actual = PlanarVec(sample.WorldPosition - _leaderWorld);
			if (expected.sqrMagnitude > 0.01f && actual.sqrMagnitude > 0.01f)
			{
				float align = Vector3.Dot(expected.normalized, actual.normalized);
				if (align < 0.2f)
					directional++;
			}
		}

		int crowdPairs = CountCrowdPairs(_samples, crowd);
		int deviant = invalid + lagging + far;
		TacticalGroupCohesionState state = TacticalGroupCohesionState.Aligned;
		if (invalid > 0 || far >= 2 || (available > 0 && far * 2 >= available && far > 0))
			state = TacticalGroupCohesionState.Broken;
		else if (lagging > 0 || far > 0 || crowdPairs > 0 || directional > 0)
			state = TacticalGroupCohesionState.Strained;

		return new TacticalGroupCohesionSnapshot(
			_group.GroupId,
			_group.LeaderUnitId,
			_group.Formation,
			_group.Spacing,
			_group.Tempo,
			_group.Objective,
			_group.Direction,
			_group.MemberCount,
			deviant,
			invalid,
			state,
			true);
	}

	public static TacticalGroupCohesionSnapshot Observe(Component _actor)
	{
		if (_actor == null || !_actor.TryGetComponent(out UnitTacticalGroupMember member) || !member.IsGrouped)
			return TacticalGroupCohesionSnapshot.None;
		if (!TacticalGroupBoard.TryGet(member.GroupId, out TacticalGroup group))
			return TacticalGroupCohesionSnapshot.None;

		Vector3 leaderWorld = _actor.transform.position;
		if (TacticalGroupBoard.TryGetActor(group.LeaderUnitId, out Transform leader) && leader != null)
			leaderWorld = leader.position;

		s_Scratch.Clear();
		for (int i = 0; i < group.MemberCount; i++)
		{
			int id = group.MemberAt(i);
			if (TacticalGroupBoard.TryGetActor(id, out Transform transform) && transform != null)
				s_Scratch.Add(new TacticalGroupMemberSample(id, transform.position, true));
			else
				s_Scratch.Add(new TacticalGroupMemberSample(id, Vector3.zero, false));
		}

		TacticalGroupCohesionSnapshot snapshot = Evaluate(group, leaderWorld, s_Scratch);
		ApplyIntegrity(group, snapshot.State);
		LogIfChanged(_actor, in snapshot);
		LogMovementIntentIfChanged(_actor, group, snapshot.State);
		return snapshot;
	}

	public static void ApplyIntegrity(TacticalGroup _group, TacticalGroupCohesionState _state)
	{
		if (_group == null)
			return;
		_group.SetIntegrity(ToIntegrity(_state));
	}

	public static bool LogIfChanged(Component _actor, in TacticalGroupCohesionSnapshot _snapshot)
	{
		if (!_snapshot.Valid || _snapshot.GroupId == 0)
			return false;
		int signature = CohesionSignature(in _snapshot);
		if (s_CohesionSignature.TryGetValue(_snapshot.GroupId, out int previous) && previous == signature)
			return false;
		s_CohesionSignature[_snapshot.GroupId] = signature;
		UnitDiagnosticCounters.AddPosition("GroupCohesionEmitted");
		UnitDiagnosticCounters.NoteGroupCohesionApplied();
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.GroupCohesion,
			"groupId=" + _snapshot.GroupId +
			" leader=" + _snapshot.LeaderUnitId +
			" formation=" + _snapshot.Formation +
			" memberCount=" + _snapshot.MemberCount +
			" cohesionState=" + _snapshot.State +
			" spacing=" + _snapshot.Spacing +
			" deviantMembers=" + _snapshot.DeviantMembers);
		return true;
	}

	public static bool LogMovementIntentIfChanged(
		Component _actor,
		TacticalGroup _group,
		TacticalGroupCohesionState _cohesion)
	{
		if (_group == null || _group.GroupId == 0)
			return false;
		TacticalGroupMovementIntent intent = MovementIntent(_group, _cohesion);
		int signature = IntentSignature(in intent);
		if (s_IntentSignature.TryGetValue(_group.GroupId, out int previous) && previous == signature)
			return false;
		s_IntentSignature[_group.GroupId] = signature;
		UnitDiagnosticCounters.AddPosition("GroupMovementIntentEmitted");
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.GroupMovementIntent,
			"groupId=" + intent.GroupId +
			" leader=" + intent.LeaderUnitId +
			" formation=" + intent.Formation +
			" tempo=" + intent.Tempo +
			" objective=" + intent.Objective +
			" cohesion=" + intent.Cohesion +
			" direction=" + UnitActionLog.F2(intent.Direction.x) + "," + UnitActionLog.F2(intent.Direction.z));
		return true;
	}
	#endregion

	#region Private Methods
	private static bool TrySample(
		IReadOnlyList<TacticalGroupMemberSample> _samples,
		int _unitId,
		out TacticalGroupMemberSample _sample)
	{
		_sample = default;
		if (_samples == null)
			return false;
		for (int i = 0; i < _samples.Count; i++)
		{
			if (_samples[i].UnitId != _unitId)
				continue;
			_sample = _samples[i];
			return true;
		}

		return false;
	}

	private static int CountCrowdPairs(IReadOnlyList<TacticalGroupMemberSample> _samples, float _crowdMeters)
	{
		if (_samples == null)
			return 0;
		float maxSq = _crowdMeters * _crowdMeters;
		int pairs = 0;
		for (int i = 0; i < _samples.Count; i++)
		{
			if (!_samples[i].Available)
				continue;
			for (int j = i + 1; j < _samples.Count; j++)
			{
				if (!_samples[j].Available)
					continue;
				if (CoverSpatialMath.PlanarDistanceSqr(_samples[i].WorldPosition, _samples[j].WorldPosition) < maxSq)
					pairs++;
			}
		}

		return pairs;
	}

	private static float Planar(Vector3 _a, Vector3 _b)
	{
		return Mathf.Sqrt(CoverSpatialMath.PlanarDistanceSqr(_a, _b));
	}

	private static Vector3 PlanarVec(Vector3 _value)
	{
		_value.y = 0f;
		return _value;
	}

	private static int CohesionSignature(in TacticalGroupCohesionSnapshot _snapshot)
	{
		unchecked
		{
			int hash = _snapshot.GroupId;
			hash = hash * 31 + (int)_snapshot.State;
			hash = hash * 31 + _snapshot.DeviantMembers;
			hash = hash * 31 + _snapshot.InvalidMembers;
			hash = hash * 31 + (int)_snapshot.Formation;
			hash = hash * 31 + (int)_snapshot.Spacing;
			hash = hash * 31 + _snapshot.MemberCount;
			hash = hash * 31 + _snapshot.LeaderUnitId;
			return hash;
		}
	}

	private static int IntentSignature(in TacticalGroupMovementIntent _intent)
	{
		unchecked
		{
			int hash = _intent.GroupId;
			hash = hash * 31 + (int)_intent.Tempo;
			hash = hash * 31 + (int)_intent.Objective;
			hash = hash * 31 + (int)_intent.Formation;
			hash = hash * 31 + (int)_intent.Cohesion;
			hash = hash * 31 + _intent.Direction.x.GetHashCode();
			hash = hash * 31 + _intent.Direction.z.GetHashCode();
			return hash;
		}
	}
	#endregion
}
