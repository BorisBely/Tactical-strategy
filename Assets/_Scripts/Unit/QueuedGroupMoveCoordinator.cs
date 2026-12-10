using System.Collections.Generic;
using UnityEngine;

public static class QueuedGroupMoveCoordinator
{
	private sealed class PendingGroup
	{
		public GroupMoveOrder Order;
		public GroupMoveSession Session;
		public float FirstActivationTime;
		public float LastActivationTime;
		public int ActivatedCount;
		public readonly List<RtsUnitMember> Members = new List<RtsUnitMember>(8);
		public readonly List<int> Slots = new List<int>(8);
		public readonly List<Vector3> LocalOffsets = new List<Vector3>(8);
		public readonly List<Vector3> Destinations = new List<Vector3>(8);
	}

	private static readonly Dictionary<int, PendingGroup> s_Pending =
		new Dictionary<int, PendingGroup>(16);
	private static readonly List<int> s_Cleanup = new List<int>(16);

	public static void Activate(RtsUnitMember _unit, in GroupMoveQueuedContext _context)
	{
		if (_unit == null || !_context.HasValue)
			return;

		float now = Time.time;
		int orderId = _context.Order.OrderId;
		if (!s_Pending.TryGetValue(orderId, out PendingGroup pending))
		{
			pending = new PendingGroup
			{
				Order = _context.Order,
				FirstActivationTime = now,
			};
			s_Pending.Add(orderId, pending);
		}

		if (pending.Session != null && pending.Session.IsComplete)
		{
			pending.Session = null;
			pending.Members.Clear();
			pending.Slots.Clear();
			pending.LocalOffsets.Clear();
			pending.Destinations.Clear();
			pending.FirstActivationTime = now;
		}

		pending.LastActivationTime = now;
		pending.ActivatedCount++;

		if (pending.Session != null)
		{
			bool added = pending.Session.AddMember(
				_unit,
				_context.Slot,
				_context.LocalOffset,
				_context.ResolvedDestination);
			if (added && !pending.Session.HasEverMoved && pending.Session.Members.Count > 2)
				pending.Session.RebuildReferencePath(GetCentroid(pending.Session.Members));
			return;
		}

		pending.Members.Add(_unit);
		pending.Slots.Add(_context.Slot);
		pending.LocalOffsets.Add(_context.LocalOffset);
		pending.Destinations.Add(_context.ResolvedDestination);

		if (!QueuedGroupStartPolicy.ShouldStartGroup(
			    pending.ActivatedCount,
			    pending.Order.UnitCount,
			    now,
			    pending.FirstActivationTime))
			return;

		CreateSession(pending, now);
	}

	public static void TickCleanup(float _now)
	{
		if (s_Pending.Count == 0)
			return;

		s_Cleanup.Clear();
		foreach (KeyValuePair<int, PendingGroup> pair in s_Pending)
		{
			PendingGroup pending = pair.Value;
			if (pending.Session == null)
			{
				if (QueuedGroupStartPolicy.ShouldStartGroup(
					    pending.ActivatedCount,
					    pending.Order.UnitCount,
					    _now,
					    pending.FirstActivationTime))
					CreateSession(pending, _now);

				if (pending.Session != null)
					continue;
			}

			if (pending.Session != null)
			{
				if (!pending.Session.IsComplete)
					continue;

				pending.Session = null;
				pending.Members.Clear();
				pending.Slots.Clear();
				pending.LocalOffsets.Clear();
				pending.Destinations.Clear();
				pending.LastActivationTime = _now;

				if (pending.ActivatedCount >= Mathf.Max(2, pending.Order.UnitCount))
				{
					s_Cleanup.Add(pair.Key);
					continue;
				}
			}

			if (QueuedGroupStartPolicy.IsPendingExpired(_now, pending.LastActivationTime))
				s_Cleanup.Add(pair.Key);
		}

		for (int i = 0; i < s_Cleanup.Count; i++)
			s_Pending.Remove(s_Cleanup[i]);
	}

	public static void Clear()
	{
		s_Pending.Clear();
		s_Cleanup.Clear();
	}

	/// <summary>
	/// Keeps buffered and active group commands consistent with a tier-only route change
	/// (triple-click / player interrupt). Does not reorder or rebuild any path.
	/// </summary>
	public static void SetOrderTier(int _orderId, UnitClickToMove.MoveTier _moveTier)
	{
		if (s_Pending.TryGetValue(_orderId, out PendingGroup pending))
		{
			pending.Order = pending.Order.WithMoveTier(_moveTier);
			pending.Session?.SetMoveTier(_moveTier);
		}

		IReadOnlyList<GroupMoveSession> sessions = GroupMoveSessionRegistry.Sessions;
		for (int i = 0; i < sessions.Count; i++)
		{
			GroupMoveSession session = sessions[i];
			if (session != null && session.Order.OrderId == _orderId)
				session.SetMoveTier(_moveTier);
		}
	}

	private static void CreateSession(PendingGroup _pending, float _now)
	{
		if (_pending.Members.Count < 2)
			return;

		Vector3 centroid = GetCentroid(_pending.Members);
		int areaMask = _pending.Members[0] != null
			? _pending.Members[0].AgentAreaMask
			: UnityEngine.AI.NavMesh.AllAreas;

		var session = new GroupMoveSession(_pending.Order, centroid, areaMask, _now);
		for (int i = 0; i < _pending.Members.Count; i++)
		{
			if (_pending.Members[i] == null)
				continue;

			session.AddMember(
				_pending.Members[i],
				_pending.Slots[i],
				_pending.LocalOffsets[i],
				_pending.Destinations[i]);
		}

		if (session.Members.Count < 2)
		{
			session.Complete();
			return;
		}

		_pending.Session = session;
		GroupMoveSessionRegistry.Register(session);
		_pending.Members.Clear();
		_pending.Slots.Clear();
		_pending.LocalOffsets.Clear();
		_pending.Destinations.Clear();
	}

	private static Vector3 GetCentroid(List<RtsUnitMember> _members)
	{
		Vector3 sum = Vector3.zero;
		int count = 0;
		for (int i = 0; i < _members.Count; i++)
		{
			RtsUnitMember member = _members[i];
			if (member == null)
				continue;

			sum += member.transform.position;
			count++;
		}

		return count > 0 ? sum / count : Vector3.zero;
	}
}
