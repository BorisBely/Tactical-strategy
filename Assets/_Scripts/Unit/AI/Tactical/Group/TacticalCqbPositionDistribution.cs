using System.Collections.Generic;
using UnityEngine;

/// <summary>#16.5 spatial role around one Opening. Not a baked slot. Not a reservation.</summary>
public enum CqbPositionRole
{
	Lead = 0,
	Left = 1,
	Right = 2,
	Follow = 3
}

/// <summary>#16.5 one member's preferred approach pose. Not SelectedPosition. Not Destination.</summary>
public readonly struct CqbPositionMember
{
	#region Public Fields
	public readonly int UnitId;
	public readonly CqbPositionRole Role;
	public readonly Vector3 PreferredWorldPosition;
	public readonly TacticalCandidateSource Source;
	public readonly bool Valid;
	#endregion

	#region Constructors
	public CqbPositionMember(
		int _unitId,
		CqbPositionRole _role,
		Vector3 _preferredWorldPosition,
		bool _valid)
	{
		UnitId = _unitId;
		Role = _role;
		PreferredWorldPosition = _preferredWorldPosition;
		Source = TacticalCandidateSource.Cqb;
		Valid = _valid;
	}
	#endregion
}

/// <summary>#16.5 snapshot. Preferred positions only. Does not pick a winner.</summary>
public readonly struct CqbPositionDistribution
{
	#region Public Fields
	public readonly int GroupId;
	public readonly int OpeningId;
	public readonly CqbEntrySide EntrySide;
	public readonly int LeadMember;
	public readonly int MemberCount;
	public readonly int Generated;
	public readonly int ValidCount;
	public readonly CqbPositionMember[] Members;
	public readonly bool Valid;
	#endregion

	#region Constructors
	public CqbPositionDistribution(
		int _groupId,
		int _openingId,
		CqbEntrySide _entrySide,
		int _leadMember,
		CqbPositionMember[] _members,
		bool _valid)
	{
		GroupId = _groupId;
		OpeningId = _openingId;
		EntrySide = _entrySide;
		LeadMember = _leadMember;
		Members = _members ?? System.Array.Empty<CqbPositionMember>();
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
		ValidCount = valid;
		Valid = _valid && generated > 0;
	}
	#endregion

	#region Public Properties
	public static CqbPositionDistribution None => default;
	#endregion
}

/// <summary>
/// #16.5 CQB preferred positions from Opening geometry + #16.4 contract.
/// Does not Move, Fire, reserve, or rewrite Formation Distribution.
/// </summary>
public static class TacticalCqbPositionDistribution
{
	#region Constants
	public const int CqbCandidateIdBase = 9100;
	private const float c_OutsideOffset = 0.45f;
	private const float c_LeadInset = 0.35f;
	private const float c_SideExtra = 0.50f;
	private const float c_FollowBack = 1.15f;
	private const float c_FollowStep = 0.85f;
	#endregion

	#region Private Fields
	private static readonly Dictionary<int, int> s_PublishedSignature = new Dictionary<int, int>(8);
	private static readonly ZonePositionUnitContext s_Unit =
		new ZonePositionUnitContext(0, 0.28f, 1.8f, Vector3.zero, 0.05f);
	#endregion

	#region Public Methods
	public static void Clear()
	{
		s_PublishedSignature.Clear();
	}

	public static CqbPositionRole RoleAt(int _sequenceRank)
	{
		if (_sequenceRank <= 0)
			return CqbPositionRole.Lead;
		if (_sequenceRank == 1)
			return CqbPositionRole.Left;
		if (_sequenceRank == 2)
			return CqbPositionRole.Right;
		return CqbPositionRole.Follow;
	}

	public static CqbPositionDistribution Build(
		in CqbEntryContract _contract,
		ProtectionZone _opening,
		IReadOnlyList<ProtectionZone> _corners)
	{
		if (!_contract.Valid || _contract.GroupId == 0 || _contract.SequenceCount <= 0)
			return CqbPositionDistribution.None;
		if (!ZonePositionOpeningMath.TryCreateDomain(_opening, out OpeningPositionDomain domain))
			return CqbPositionDistribution.None;

		int n = Mathf.Min(_contract.SequenceCount, _contract.Sequence != null ? _contract.Sequence.Length : 0);
		var members = new CqbPositionMember[n];
		int follow = 0;
		for (int i = 0; i < n; i++)
		{
			CqbPositionRole role = RoleAt(_contract.Sequence[i].Rank);
			if (role == CqbPositionRole.Follow)
			{
				members[i] = MakeMember(
					_contract.Sequence[i].UnitId,
					role,
					FollowPosition(in domain, follow));
				follow++;
				continue;
			}

			members[i] = MakeMember(
				_contract.Sequence[i].UnitId,
				role,
				RolePosition(role, _contract.EntrySide, in domain, _corners));
		}

		return new CqbPositionDistribution(
			_contract.GroupId,
			_contract.OpeningId,
			_contract.EntrySide,
			_contract.LeadMember,
			members,
			true);
	}

	public static bool TryGetMember(
		in CqbPositionDistribution _snapshot,
		int _unitId,
		out CqbPositionMember _member)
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

	public static bool TryGetRole(
		in CqbPositionDistribution _snapshot,
		CqbPositionRole _role,
		out CqbPositionMember _member)
	{
		_member = default;
		if (_snapshot.Members == null)
			return false;
		for (int i = 0; i < _snapshot.Members.Length; i++)
		{
			if (_snapshot.Members[i].Role != _role)
				continue;
			_member = _snapshot.Members[i];
			return true;
		}

		return false;
	}

	public static bool TryCreateCandidate(
		in CqbPositionDistribution _snapshot,
		int _unitId,
		out WeaponPositionCandidate _candidate)
	{
		_candidate = default;
		if (!TryGetMember(in _snapshot, _unitId, out CqbPositionMember member) || !member.Valid)
			return false;
		_candidate = new WeaponPositionCandidate(
			CqbCandidateIdBase + (int)member.Role,
			member.PreferredWorldPosition,
			WeaponFireDisciplineDistanceBand.Mid,
			WeaponTacticalSectorWidth.Standard,
			0.5f,
			true,
			0.5f,
			true,
			TacticalCandidateSource.Cqb);
		return true;
	}

	public static bool TryAppendCandidate(
		in CqbPositionDistribution _snapshot,
		int _unitId,
		List<WeaponPositionCandidate> _candidates)
	{
		if (_candidates == null)
			return false;
		if (!TryCreateCandidate(in _snapshot, _unitId, out WeaponPositionCandidate candidate))
			return false;
		_candidates.Add(candidate);
		UnitDiagnosticCounters.AddPosition("CqbPositionCandidatesGenerated");
		return true;
	}

	public static CqbPositionDistribution Observe(Component _actor)
	{
		CqbEntryContract contract = TacticalCqbEntryContract.Resolve(
			_actor, out ProtectionZone opening, out IReadOnlyList<ProtectionZone> corners);
		if (!contract.Valid || opening == null)
			return CqbPositionDistribution.None;
		CqbPositionDistribution snapshot = Build(in contract, opening, corners);
		LogIfChanged(_actor, in snapshot);
		if (_actor != null &&
		    _actor.TryGetComponent(out UnitTacticalGroupMember member) &&
		    TryCreateCandidate(in snapshot, member.UnitKey, out _))
			UnitDiagnosticCounters.AddPosition("CqbPositionCandidatesGenerated");
		return snapshot;
	}

	public static bool LogIfChanged(Component _actor, in CqbPositionDistribution _snapshot)
	{
		if (!_snapshot.Valid || _snapshot.GroupId == 0)
			return false;
		int signature = Signature(in _snapshot);
		if (s_PublishedSignature.TryGetValue(_snapshot.GroupId, out int previous) && previous == signature)
			return false;
		s_PublishedSignature[_snapshot.GroupId] = signature;
		UnitDiagnosticCounters.AddPosition("CqbPositionDistributionEmitted");
		UnitDiagnosticCounters.NoteCqbPositionDistributionApplied();
		CqbPositionMember lead = default;
		TryGetRole(in _snapshot, CqbPositionRole.Lead, out lead);
		Vector3 preferred = lead.Valid ? lead.PreferredWorldPosition : Vector3.zero;
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.CqbPositionDistribution,
			"groupId=" + _snapshot.GroupId +
			" openingId=" + _snapshot.OpeningId +
			" member=" + (lead.UnitId != 0 ? lead.UnitId : _snapshot.LeadMember) +
			" role=" + (lead.UnitId != 0 ? lead.Role.ToString() : CqbPositionRole.Lead.ToString()) +
			" preferredPosition=" + UnitActionLog.F2(preferred.x) + "," + UnitActionLog.F2(preferred.z) +
			" entrySide=" + _snapshot.EntrySide +
			" generated=" + _snapshot.Generated);
		return true;
	}
	#endregion

	#region Private Methods
	private static CqbPositionMember MakeMember(int _unitId, CqbPositionRole _role, Vector3 _world)
	{
		return new CqbPositionMember(_unitId, _role, _world, IsFinite(_world));
	}

	private static Vector3 RolePosition(
		CqbPositionRole _role,
		CqbEntrySide _entrySide,
		in OpeningPositionDomain _domain,
		IReadOnlyList<ProtectionZone> _corners)
	{
		if (_role == CqbPositionRole.Lead)
		{
			OpeningSlotKind slot = _entrySide == CqbEntrySide.Right
				? OpeningSlotKind.Right
				: OpeningSlotKind.Left;
			Vector3 stand = ZonePositionOpeningMath.StandPosition(
				in _domain, slot, in s_Unit, c_OutsideOffset, 1);
			Vector3 towardGap = slot == OpeningSlotKind.Right ? -_domain.Axis : _domain.Axis;
			return stand + towardGap * c_LeadInset;
		}

		if (_role == CqbPositionRole.Left)
		{
			if (TryPocket(in _domain, _corners, true, out Vector3 pocket))
				return pocket;
			Vector3 left = ZonePositionOpeningMath.StandPosition(
				in _domain, OpeningSlotKind.Left, in s_Unit, c_OutsideOffset, 1);
			if (_entrySide == CqbEntrySide.Left)
				left += _domain.LeftJamb.Tangent * c_SideExtra;
			return left;
		}

		if (_role == CqbPositionRole.Right)
		{
			if (TryPocket(in _domain, _corners, false, out Vector3 pocket))
				return pocket;
			Vector3 right = ZonePositionOpeningMath.StandPosition(
				in _domain, OpeningSlotKind.Right, in s_Unit, c_OutsideOffset, 1);
			if (_entrySide == CqbEntrySide.Right)
				right += _domain.RightJamb.Tangent * c_SideExtra;
			return right;
		}

		return FollowPosition(in _domain, 0);
	}

	private static Vector3 FollowPosition(in OpeningPositionDomain _domain, int _index)
	{
		float back = c_OutsideOffset + c_FollowBack + Mathf.Max(0, _index) * c_FollowStep;
		return _domain.Center + _domain.Normal * back;
	}

	private static bool TryPocket(
		in OpeningPositionDomain _domain,
		IReadOnlyList<ProtectionZone> _corners,
		bool _left,
		out Vector3 _position)
	{
		_position = default;
		if (_corners == null)
			return false;
		float maxSq = TacticalCqbEntryContract.CornerContextMeters * TacticalCqbEntryContract.CornerContextMeters;
		float best = float.MaxValue;
		bool found = false;
		Vector3 jamb = _left ? _domain.LeftJamb.Position : _domain.RightJamb.Position;
		for (int i = 0; i < _corners.Count; i++)
		{
			ProtectionZone zone = _corners[i];
			if (zone == null || zone.GeometryType != ProtectionZoneType.Corner)
				continue;
			if (!ZonePositionCornerMath.TryCreateDomain(zone, out CornerPositionDomain corner))
				continue;
			float dist = CoverSpatialMath.PlanarDistanceSqr(corner.Vertex, jamb);
			if (dist > maxSq || dist >= best)
				continue;
			Vector3 toVertex = corner.Vertex - _domain.Center;
			toVertex.y = 0f;
			float along = Vector3.Dot(toVertex, _domain.Axis);
			if (_left && along >= 0f)
				continue;
			if (!_left && along < 0f)
				continue;
			best = dist;
			float radius = (corner.RadiusMin + corner.RadiusMax) * 0.5f;
			_position = corner.Vertex + corner.Facing * radius;
			found = true;
		}

		return found;
	}

	private static int Signature(in CqbPositionDistribution _snapshot)
	{
		unchecked
		{
			int hash = _snapshot.GroupId;
			hash = hash * 31 + _snapshot.OpeningId;
			hash = hash * 31 + (int)_snapshot.EntrySide;
			hash = hash * 31 + _snapshot.LeadMember;
			hash = hash * 31 + _snapshot.Generated;
			if (_snapshot.Members == null)
				return hash;
			for (int i = 0; i < _snapshot.Members.Length; i++)
			{
				CqbPositionMember member = _snapshot.Members[i];
				hash = hash * 31 + member.UnitId;
				hash = hash * 31 + (int)member.Role;
				hash = hash * 31 + Mathf.RoundToInt(member.PreferredWorldPosition.x * 10f);
				hash = hash * 31 + Mathf.RoundToInt(member.PreferredWorldPosition.z * 10f);
			}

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
