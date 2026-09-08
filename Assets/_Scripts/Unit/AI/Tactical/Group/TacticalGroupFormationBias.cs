using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #16.2 one candidate's formation preference. Geometry only. Not validity. Not a winner.
/// </summary>
public readonly struct FormationBiasScore
{
	#region Public Fields
	public readonly float DistanceFit;
	public readonly float AlignmentFit;
	public readonly float SideFit;
	public readonly float Bias;
	#endregion

	#region Constructors
	public FormationBiasScore(float _distanceFit, float _alignmentFit, float _sideFit, float _bias)
	{
		DistanceFit = Mathf.Clamp01(_distanceFit);
		AlignmentFit = Mathf.Clamp01(_alignmentFit);
		SideFit = Mathf.Clamp01(_sideFit);
		Bias = Mathf.Clamp01(_bias);
	}
	#endregion

	#region Public Properties
	public static FormationBiasScore Zero => default;
	#endregion
}

/// <summary>
/// #16.2 preference input for already-generated candidates.
/// Influence 0 = no effect. Never creates validity or reservation.
/// </summary>
public readonly struct FormationBiasContext
{
	#region Public Fields
	public readonly bool Valid;
	public readonly Vector3 PreferredWorldPosition;
	public readonly Vector3 RelativeOffset;
	public readonly Vector3 LeaderWorldPosition;
	public readonly Vector3 Direction;
	public readonly float Influence;
	public readonly int GroupId;
	public readonly int UnitId;
	public readonly int LeaderUnitId;
	public readonly int MemberCount;
	public readonly TacticalGroupFormationKind Formation;
	#endregion

	#region Constructors
	public FormationBiasContext(
		bool _valid,
		Vector3 _preferredWorldPosition,
		Vector3 _relativeOffset,
		Vector3 _leaderWorldPosition,
		Vector3 _direction,
		float _influence,
		int _groupId,
		int _unitId,
		int _leaderUnitId,
		int _memberCount,
		TacticalGroupFormationKind _formation)
	{
		Valid = _valid;
		PreferredWorldPosition = _preferredWorldPosition;
		RelativeOffset = _relativeOffset;
		LeaderWorldPosition = _leaderWorldPosition;
		Direction = _direction;
		Influence = Mathf.Max(0f, _influence);
		GroupId = _groupId;
		UnitId = _unitId;
		LeaderUnitId = _leaderUnitId;
		MemberCount = _memberCount;
		Formation = _formation;
	}
	#endregion

	#region Public Properties
	public static FormationBiasContext None => default;

	public bool Applies => Valid && Influence > 0f;
	#endregion
}

/// <summary>
/// #16.2 Formation Bias: narrow score signal from #16.1 geometry.
/// Does not validate NavMesh / protection / LOS / zone / reservation.
/// Does not write Transform, reserve, or pick a winner.
/// </summary>
public static class TacticalGroupFormationBias
{
	#region Constants
	public const float DefaultInfluence = 0.20f;
	public const float StrongInfluence = 0.40f;
	public const float WeightDistance = 0.70f;
	public const float WeightAlignment = 0.20f;
	public const float WeightSide = 0.10f;
	#endregion

	#region Private Fields
	private static readonly Dictionary<int, int> s_PublishedSignature = new Dictionary<int, int>(8);
	#endregion

	#region Public Methods
	public static void Clear()
	{
		s_PublishedSignature.Clear();
	}

	public static FormationBiasContext FromMember(
		in FormationDistributionSnapshot _snapshot,
		in FormationDistributionMember _member,
		float _influence)
	{
		if (!_member.Valid || _snapshot.MemberCount <= 0)
			return FormationBiasContext.None;
		return new FormationBiasContext(
			true,
			_member.PreferredWorldPosition,
			_member.RelativeOffset,
			_snapshot.LeaderWorldPosition,
			_snapshot.Direction,
			_influence,
			_snapshot.GroupId,
			_member.UnitId,
			_snapshot.LeaderUnitId,
			_snapshot.MemberCount,
			_snapshot.Formation);
	}

	public static bool TryResolve(Component _actor, float _influence, out FormationBiasContext _context)
	{
		_context = FormationBiasContext.None;
		if (_actor == null || !_actor.TryGetComponent(out UnitTacticalGroupMember member) || !member.IsGrouped)
			return false;
		if (!TacticalGroupBoard.TryGet(member.GroupId, out TacticalGroup group))
			return false;
		Vector3 leaderWorld = _actor.transform.position;
		if (TacticalGroupBoard.TryGetActor(group.LeaderUnitId, out Transform leader) && leader != null)
			leaderWorld = leader.position;
		FormationDistributionSnapshot snapshot = TacticalGroupFormationDistribution.Build(group, leaderWorld);
		if (!TacticalGroupFormationDistribution.TryGetMember(in snapshot, member.UnitKey, out FormationDistributionMember slot))
			return false;
		_context = FromMember(in snapshot, in slot, _influence);
		return _context.Valid;
	}

	public static FormationBiasContext Resolve(Component _actor)
	{
		return TryResolve(_actor, DefaultInfluence, out FormationBiasContext context)
			? context
			: FormationBiasContext.None;
	}

	public static FormationBiasScore Evaluate(
		in WeaponPositionCandidate _candidate,
		in FormationBiasContext _context)
	{
		if (!_context.Valid)
			return FormationBiasScore.Zero;

		float distanceFit = DistanceFit(_candidate.Position, _context.PreferredWorldPosition);
		float alignmentFit = AlignmentFit(_candidate.Position, in _context);
		float sideFit = SideFit(_candidate.Position, in _context);
		float bias = WeightDistance * distanceFit + WeightAlignment * alignmentFit + WeightSide * sideFit;
		return new FormationBiasScore(distanceFit, alignmentFit, sideFit, bias);
	}

	public static int Apply(
		float[] _scores,
		IReadOnlyList<WeaponPositionCandidate> _candidates,
		in FormationBiasContext _context)
	{
		if (_scores == null || _candidates == null || !_context.Applies)
			return 0;

		int applied = 0;
		int count = _candidates.Count;
		for (int i = 0; i < count && i < _scores.Length; i++)
		{
			_scores[i] += _context.Influence * Evaluate(_candidates[i], in _context).Bias;
			applied++;
		}

		if (applied > 0)
		{
			UnitDiagnosticCounters.AddPosition("FormationBiasApplied");
			UnitDiagnosticCounters.NoteFormationBiasApplied();
		}

		return applied;
	}

	public static bool LogIfChanged(Component _actor, in FormationBiasContext _context)
	{
		if (!_context.Valid || _context.GroupId == 0)
			return false;
		int signature = Signature(in _context);
		if (s_PublishedSignature.TryGetValue(_context.GroupId, out int previous) && previous == signature)
			return false;
		s_PublishedSignature[_context.GroupId] = signature;
		UnitDiagnosticCounters.AddPosition("FormationBiasEmitted");
		UnitDiagnosticCounters.NoteFormationBiasApplied();
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.FormationBias,
			"formation=" + _context.Formation +
			" influence=" + UnitActionLog.F2(_context.Influence) +
			" unit=" + _context.UnitId +
			" groupId=" + _context.GroupId +
			" leader=" + _context.LeaderUnitId +
			" members=" + _context.MemberCount);
		return true;
	}
	#endregion

	#region Private Methods
	private static float DistanceFit(Vector3 _candidate, Vector3 _preferred)
	{
		float falloff = TacticalGroupFormationLayout.BaseSpacingMeters * 2f;
		float distSq = CoverSpatialMath.PlanarDistanceSqr(_candidate, _preferred);
		float dist = Mathf.Sqrt(distSq);
		return Mathf.Clamp01(1f - dist / falloff);
	}

	private static float AlignmentFit(Vector3 _candidate, in FormationBiasContext _context)
	{
		Vector3 expected = Planar(_context.RelativeOffset);
		if (expected.sqrMagnitude < 0.0001f)
			return DistanceFit(_candidate, _context.LeaderWorldPosition);

		Vector3 actual = Planar(_candidate - _context.LeaderWorldPosition);
		if (actual.sqrMagnitude < 0.0001f)
			return 0f;
		return 0.5f * (1f + Vector3.Dot(actual.normalized, expected.normalized));
	}

	private static float SideFit(Vector3 _candidate, in FormationBiasContext _context)
	{
		Vector3 expected = Planar(_context.RelativeOffset);
		Vector3 actual = Planar(_candidate - _context.LeaderWorldPosition);
		Vector3 forward = TacticalGroupSector.PlanarForward(_context.Direction);
		Vector3 right = Vector3.Cross(Vector3.up, forward);
		if (right.sqrMagnitude < 0.0001f)
			right = Vector3.right;
		right.Normalize();
		float expectedX = Vector3.Dot(expected, right);
		float actualX = Vector3.Dot(actual, right);
		if (Mathf.Abs(expectedX) < 0.01f)
			return Mathf.Abs(actualX) < TacticalGroupFormationLayout.BaseSpacingMeters * 0.5f ? 1f : 0.5f;
		return expectedX * actualX > 0f ? 1f : 0f;
	}

	private static Vector3 Planar(Vector3 _value)
	{
		_value.y = 0f;
		return _value;
	}

	private static int Signature(in FormationBiasContext _context)
	{
		unchecked
		{
			int hash = _context.GroupId;
			hash = hash * 31 + (int)_context.Formation;
			hash = hash * 31 + _context.LeaderUnitId;
			hash = hash * 31 + _context.MemberCount;
			hash = hash * 31 + _context.UnitId;
			hash = hash * 31 + _context.Direction.x.GetHashCode();
			hash = hash * 31 + _context.Direction.z.GetHashCode();
			return hash;
		}
	}
	#endregion
}
