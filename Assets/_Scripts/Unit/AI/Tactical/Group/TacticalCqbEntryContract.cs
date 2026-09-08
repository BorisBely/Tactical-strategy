using System.Collections.Generic;
using UnityEngine;

/// <summary>#16.4 preferred jamb side relative to Opening frame. Not world East/West.</summary>
public enum CqbEntrySide
{
	Left = 0,
	Right = 1
}

/// <summary>#16.4 one member in logical entry order. Not a teleport.</summary>
public readonly struct CqbEntrySequenceStep
{
	#region Public Fields
	public readonly int UnitId;
	public readonly int Rank;
	#endregion

	#region Constructors
	public CqbEntrySequenceStep(int _unitId, int _rank)
	{
		UnitId = _unitId;
		Rank = _rank;
	}
	#endregion
}

/// <summary>
/// #16.4 immutable group entry decision. Intent/order only.
/// Does not Move, Fire, Aim, reserve, or write Transform.
/// </summary>
public readonly struct CqbEntryContract
{
	#region Public Fields
	public readonly int GroupId;
	public readonly int OpeningId;
	public readonly CqbEntrySide EntrySide;
	public readonly int LeadMember;
	public readonly CqbEntrySequenceStep[] Sequence;
	public readonly int SequenceCount;
	public readonly Vector3 ThreatDirection;
	public readonly ThreatDirectionCompass ThreatCompass;
	public readonly bool HasLeftJamb;
	public readonly bool HasRightJamb;
	public readonly bool LeftCornerPocketAvailable;
	public readonly bool RightCornerPocketAvailable;
	public readonly int CornerPocketCount;
	public readonly bool Valid;
	#endregion

	#region Constructors
	public CqbEntryContract(
		int _groupId,
		int _openingId,
		CqbEntrySide _entrySide,
		int _leadMember,
		CqbEntrySequenceStep[] _sequence,
		int _sequenceCount,
		Vector3 _threatDirection,
		ThreatDirectionCompass _threatCompass,
		bool _hasLeftJamb,
		bool _hasRightJamb,
		bool _leftCornerPocketAvailable,
		bool _rightCornerPocketAvailable,
		int _cornerPocketCount,
		bool _valid)
	{
		GroupId = _groupId;
		OpeningId = _openingId;
		EntrySide = _entrySide;
		LeadMember = _leadMember;
		Sequence = _sequence ?? System.Array.Empty<CqbEntrySequenceStep>();
		SequenceCount = _sequenceCount < 0 ? 0 : _sequenceCount;
		ThreatDirection = _threatDirection;
		ThreatCompass = _threatCompass;
		HasLeftJamb = _hasLeftJamb;
		HasRightJamb = _hasRightJamb;
		LeftCornerPocketAvailable = _leftCornerPocketAvailable;
		RightCornerPocketAvailable = _rightCornerPocketAvailable;
		CornerPocketCount = _cornerPocketCount < 0 ? 0 : _cornerPocketCount;
		Valid = _valid;
	}
	#endregion

	#region Public Properties
	public static CqbEntryContract None => default;

	public bool ContainsMember(int _unitId)
	{
		if (!Valid || Sequence == null)
			return false;
		int n = Mathf.Min(SequenceCount, Sequence.Length);
		for (int i = 0; i < n; i++)
		{
			if (Sequence[i].UnitId == _unitId)
				return true;
		}

		return false;
	}
	#endregion
}

/// <summary>
/// #16.4 CQB entry contract. Opening frame + ThreatDirection → side and sequence.
/// Not slice-the-pie, not DesiredPosition, not reservation, not CQB stack.
/// </summary>
public static class TacticalCqbEntryContract
{
	#region Constants
	public const float CornerContextMeters = 8f;
	#endregion

	#region Private Fields
	private static readonly Dictionary<int, int> s_PublishedSignature = new Dictionary<int, int>(8);
	private static readonly List<ProtectionZone> s_CornerScratch = new List<ProtectionZone>(8);
	private static readonly List<TacticalGroupMemberSample> s_SampleScratch =
		new List<TacticalGroupMemberSample>(8);
	private static readonly List<CqbEntrySequenceStep> s_SequenceScratch =
		new List<CqbEntrySequenceStep>(8);
	#endregion

	#region Public Methods
	public static void Clear()
	{
		s_PublishedSignature.Clear();
	}

	public static CqbEntrySide PreferredSide(in OpeningPositionDomain _domain, Vector3 _threatDirection)
	{
		bool leftExposed = ZonePositionOpeningMath.ThreatExposesSlot(
			_threatDirection, in _domain, OpeningSlotKind.Left);
		bool rightExposed = ZonePositionOpeningMath.ThreatExposesSlot(
			_threatDirection, in _domain, OpeningSlotKind.Right);
		if (leftExposed && !rightExposed)
			return CqbEntrySide.Right;
		if (rightExposed && !leftExposed)
			return CqbEntrySide.Left;
		return CqbEntrySide.Left;
	}

	public static CqbEntryContract Evaluate(
		TacticalGroup _group,
		ProtectionZone _opening,
		in ThreatDirectionKnowledge _threat,
		IReadOnlyList<TacticalGroupMemberSample> _samples,
		IReadOnlyList<ProtectionZone> _corners)
	{
		if (_group == null || _group.GroupId == 0 || _group.MemberCount <= 0)
			return CqbEntryContract.None;
		if (!ZonePositionOpeningMath.TryCreateDomain(_opening, out OpeningPositionDomain domain))
			return CqbEntryContract.None;
		if (_opening.GeometryType != ProtectionZoneType.Opening)
			return CqbEntryContract.None;

		int lead = SelectLead(_group, _samples);
		if (lead == 0)
			return CqbEntryContract.None;

		s_SequenceScratch.Clear();
		s_SequenceScratch.Add(new CqbEntrySequenceStep(lead, 0));
		for (int i = 0; i < _group.MemberCount; i++)
		{
			int id = _group.MemberAt(i);
			if (id == lead || !IsAvailable(_samples, id))
				continue;
			s_SequenceScratch.Add(new CqbEntrySequenceStep(id, s_SequenceScratch.Count));
		}

		int count = s_SequenceScratch.Count;
		var sequence = new CqbEntrySequenceStep[count];
		for (int i = 0; i < count; i++)
			sequence[i] = s_SequenceScratch[i];

		ClassifyCorners(
			in domain,
			_corners,
			out bool leftPocket,
			out bool rightPocket,
			out int pocketCount);

		CqbEntrySide side = PreferredSide(in domain, _threat.Direction);
		return new CqbEntryContract(
			_group.GroupId,
			_opening.ZoneId,
			side,
			lead,
			sequence,
			count,
			_threat.Direction,
			_threat.Compass,
			domain.HasBothJambs,
			domain.HasBothJambs,
			leftPocket,
			rightPocket,
			pocketCount,
			true);
	}

	public static CqbEntryContract Observe(Component _actor)
	{
		CqbEntryContract contract = Resolve(_actor, out _, out _);
		LogIfChanged(_actor, in contract);
		return contract;
	}

	public static CqbEntryContract Resolve(
		Component _actor,
		out ProtectionZone _opening,
		out IReadOnlyList<ProtectionZone> _corners)
	{
		_opening = null;
		_corners = s_CornerScratch;
		if (_actor == null || !_actor.TryGetComponent(out UnitTacticalGroupMember member) || !member.IsGrouped)
			return CqbEntryContract.None;
		if (!TacticalGroupBoard.TryGet(member.GroupId, out TacticalGroup group))
			return CqbEntryContract.None;

		Vector3 leaderWorld = _actor.transform.position;
		if (TacticalGroupBoard.TryGetActor(group.LeaderUnitId, out Transform leader) && leader != null)
			leaderWorld = leader.position;

		if (!TryFindNearestOpening(leaderWorld, out ProtectionZone opening))
			return CqbEntryContract.None;
		_opening = opening;

		ThreatDirectionKnowledge threat;
		if (_actor.TryGetComponent(out UnitAIController controller) &&
		    controller.ThreatDirection != null &&
		    controller.ThreatDirection.TryGetThreatDirection(out ThreatDirectionKnowledge live) &&
		    live.HasValue)
			threat = live;
		else
			threat = ZoneTacticalIntegration.ThreatFromDirection(Vector3.left);

		s_SampleScratch.Clear();
		for (int i = 0; i < group.MemberCount; i++)
		{
			int id = group.MemberAt(i);
			if (TacticalGroupBoard.TryGetActor(id, out Transform transform) && transform != null)
				s_SampleScratch.Add(new TacticalGroupMemberSample(id, transform.position, true));
			else
				s_SampleScratch.Add(new TacticalGroupMemberSample(id, Vector3.zero, false));
		}

		CollectWorldCorners(opening, s_CornerScratch);
		return Evaluate(group, opening, in threat, s_SampleScratch, s_CornerScratch);
	}

	public static bool LogIfChanged(Component _actor, in CqbEntryContract _contract)
	{
		if (!_contract.Valid || _contract.GroupId == 0)
			return false;
		int signature = Signature(in _contract);
		if (s_PublishedSignature.TryGetValue(_contract.GroupId, out int previous) && previous == signature)
			return false;
		s_PublishedSignature[_contract.GroupId] = signature;
		UnitDiagnosticCounters.AddPosition("CqbEntryContractEmitted");
		UnitDiagnosticCounters.NoteCqbEntryContractApplied();
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.CqbEntryContract,
			"groupId=" + _contract.GroupId +
			" openingId=" + _contract.OpeningId +
			" threatDirection=" + UnitActionLog.F2(_contract.ThreatDirection.x) + "," +
			UnitActionLog.F2(_contract.ThreatDirection.z) +
			" entrySide=" + _contract.EntrySide +
			" leadMember=" + _contract.LeadMember +
			" sequenceCount=" + _contract.SequenceCount);
		return true;
	}
	#endregion

	#region Private Methods
	private static int SelectLead(TacticalGroup _group, IReadOnlyList<TacticalGroupMemberSample> _samples)
	{
		if (_group.LeaderUnitId != 0 && IsAvailable(_samples, _group.LeaderUnitId))
			return _group.LeaderUnitId;
		for (int i = 0; i < _group.MemberCount; i++)
		{
			int id = _group.MemberAt(i);
			if (IsAvailable(_samples, id))
				return id;
		}

		return 0;
	}

	private static bool IsAvailable(IReadOnlyList<TacticalGroupMemberSample> _samples, int _unitId)
	{
		if (_samples == null)
			return true;
		bool listed = false;
		for (int i = 0; i < _samples.Count; i++)
		{
			if (_samples[i].UnitId != _unitId)
				continue;
			listed = true;
			if (_samples[i].Available)
				return true;
		}

		return !listed;
	}

	private static void ClassifyCorners(
		in OpeningPositionDomain _domain,
		IReadOnlyList<ProtectionZone> _corners,
		out bool _left,
		out bool _right,
		out int _count)
	{
		_left = false;
		_right = false;
		_count = 0;
		if (_corners == null)
			return;
		float maxSq = CornerContextMeters * CornerContextMeters;
		for (int i = 0; i < _corners.Count; i++)
		{
			ProtectionZone zone = _corners[i];
			if (zone == null || zone.GeometryType != ProtectionZoneType.Corner)
				continue;
			if (!ZonePositionCornerMath.TryCreateDomain(zone, out CornerPositionDomain corner))
				continue;
			if (CoverSpatialMath.PlanarDistanceSqr(corner.Vertex, _domain.Center) > maxSq)
				continue;
			_count++;
			Vector3 toVertex = Planar(corner.Vertex - _domain.Center);
			float along = Vector3.Dot(toVertex, _domain.Axis);
			if (along < 0f)
				_left = true;
			else
				_right = true;
		}
	}

	private static bool TryFindNearestOpening(Vector3 _from, out ProtectionZone _opening)
	{
		_opening = default;
		TacticalWorld world = TacticalWorld.Find(null);
		if (world == null || world.Zones == null || world.Zones.Count == 0)
			return false;
		float best = float.MaxValue;
		bool found = false;
		for (int i = 0; i < world.Zones.Count; i++)
		{
			ProtectionZone zone = world.Zones[i].ToZone();
			if (zone.GeometryType != ProtectionZoneType.Opening)
				continue;
			if (!ZonePositionOpeningMath.TryCreateDomain(zone, out OpeningPositionDomain domain))
				continue;
			float dist = CoverSpatialMath.PlanarDistanceSqr(_from, domain.Center);
			if (dist >= best)
				continue;
			best = dist;
			_opening = zone;
			found = true;
		}

		return found;
	}

	private static void CollectWorldCorners(ProtectionZone _opening, List<ProtectionZone> _into)
	{
		_into.Clear();
		TacticalWorld world = TacticalWorld.Find(null);
		if (world == null || world.Zones == null || _opening == null)
			return;
		Vector3 center = _opening.OpeningCenter.sqrMagnitude > 0.0001f ? _opening.OpeningCenter : _opening.Center;
		float maxSq = CornerContextMeters * CornerContextMeters;
		for (int i = 0; i < world.Zones.Count; i++)
		{
			ProtectionZone zone = world.Zones[i].ToZone();
			if (zone.GeometryType != ProtectionZoneType.Corner)
				continue;
			Vector3 vertex = zone.CornerVertex.sqrMagnitude > 0.0001f ? zone.CornerVertex : zone.Center;
			if (CoverSpatialMath.PlanarDistanceSqr(vertex, center) > maxSq)
				continue;
			_into.Add(zone);
		}
	}

	private static Vector3 Planar(Vector3 _value)
	{
		_value.y = 0f;
		return _value;
	}

	private static int Signature(in CqbEntryContract _contract)
	{
		unchecked
		{
			int hash = _contract.GroupId;
			hash = hash * 31 + _contract.OpeningId;
			hash = hash * 31 + (int)_contract.EntrySide;
			hash = hash * 31 + _contract.LeadMember;
			hash = hash * 31 + _contract.SequenceCount;
			hash = hash * 31 + Mathf.RoundToInt(_contract.ThreatDirection.x * 10f);
			hash = hash * 31 + Mathf.RoundToInt(_contract.ThreatDirection.z * 10f);
			if (_contract.Sequence != null)
			{
				int n = Mathf.Min(_contract.SequenceCount, _contract.Sequence.Length);
				for (int i = 0; i < n; i++)
					hash = hash * 31 + _contract.Sequence[i].UnitId;
			}

			return hash;
		}
	}
	#endregion
}
