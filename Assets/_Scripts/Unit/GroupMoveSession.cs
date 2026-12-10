using System.Collections.Generic;
using UnityEngine;

public struct GroupMoveSyncConfig
{
	public float UpdateInterval;
	public float MinSpeedMultiplier;
	public float DeadzoneMeters;
	public float StartGraceSeconds;
	public float FinishDistanceMeters;
	public float MaxLateralDistanceMeters;
	public float ProgressGainPerMeter;
	public float MultiplierBlendPerSecond;
	public float StuckSeconds;
	public float RecoveryRetrySeconds;
	public int MaxRecoveryAttempts;

	public static GroupMoveSyncConfig Default => new GroupMoveSyncConfig
	{
		UpdateInterval = 0.2f,
		MinSpeedMultiplier = 0.35f,
		DeadzoneMeters = 0.75f,
		StartGraceSeconds = 1.5f,
		FinishDistanceMeters = 3f,
		MaxLateralDistanceMeters = 4f,
		ProgressGainPerMeter = 0.15f,
		MultiplierBlendPerSecond = 2f,
		StuckSeconds = 3f,
		RecoveryRetrySeconds = 1f,
		MaxRecoveryAttempts = 2,
	};
}

public sealed class GroupMoveSession
{
	private sealed class MemberState
	{
		public int SegmentHint;
		public float Multiplier = 1f;
		public float StuckSeconds;
		public int RecoveryAttempts;
		public float NextRecoveryTime;
		public bool Finishing;
	}

	public GroupMoveSession(GroupMoveOrder _order, Vector3 _referenceStart, int _areaMask, float _now)
	{
		Order = _order;
		StartTime = _now;
		NextUpdateTime = _now + 0.01f;
		m_AreaMask = _areaMask;
		ReferencePath = BuildReferencePath(_referenceStart, _order.Destination, _areaMask);
	}

	public GroupMoveOrder Order { get; private set; }
	public float StartTime { get; }
	public float NextUpdateTime { get; set; }
	public bool IsComplete { get; private set; }
	public bool IsRegistered { get; internal set; }
	public bool HasEverMoved { get; private set; }

	public readonly List<RtsUnitMember> Members = new List<RtsUnitMember>(8);
	public readonly List<int> UnitToSlot = new List<int>(8);
	public readonly List<Vector3> LocalOffsets = new List<Vector3>(8);
	public readonly List<Vector3> ResolvedDestinations = new List<Vector3>(8);
	public readonly List<Vector3> ReferencePath;

	/// <summary>Sprint intentionally stretches the group; Walk/Run keep cohesion sync.</summary>
	public bool IsCohesionSyncEnabled => Order.MoveTier != UnitClickToMove.MoveTier.Sprint;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
	public static int TestRecoveryAttempts { get; private set; }
	public static int TestDetachedMembers { get; private set; }
	public static int TestCompletedSessions { get; private set; }

	public static void ResetTestCounters()
	{
		TestRecoveryAttempts = 0;
		TestDetachedMembers = 0;
		TestCompletedSessions = 0;
	}
#endif

	private readonly int m_AreaMask;

	private readonly List<MemberState> m_States = new List<MemberState>(8);
	private readonly List<float> m_ProgressScratch = new List<float>(8);
	private readonly List<int> m_ProgressIndices = new List<int>(8);
	private readonly List<int> m_RemoveScratch = new List<int>(4);
	private readonly List<float> m_AdjustedProgress = new List<float>(8);
	private readonly List<bool> m_HasProgress = new List<bool>(8);
	private readonly List<bool> m_IsFinishing = new List<bool>(8);
	private float m_AllFinishingSince = -1f;

	public bool AddMember(RtsUnitMember _unit, int _slot, Vector3 _localOffset, Vector3 _resolvedDestination)
	{
		if (IsComplete || _unit == null || Members.Contains(_unit))
			return false;

		GroupMoveSession previous = _unit.ActiveGroupMoveSession;
		if (previous != null && previous != this)
			previous.RemoveMember(_unit);

		Members.Add(_unit);
		UnitToSlot.Add(_slot);
		LocalOffsets.Add(_localOffset);
		ResolvedDestinations.Add(_resolvedDestination);
		m_States.Add(new MemberState
		{
			Finishing = false,
			Multiplier = 1f,
			NextRecoveryTime = StartTime,
		});
		m_AdjustedProgress.Add(0f);
		m_HasProgress.Add(false);
		m_IsFinishing.Add(false);
		_unit.AttachGroupMoveSession(this);
		return true;
	}

	public bool RemoveMember(RtsUnitMember _unit)
	{
		int index = Members.IndexOf(_unit);
		if (index < 0)
			return false;

		RemoveAt(index);
		return true;
	}

	internal void RebuildReferencePath(Vector3 _start)
	{
		List<Vector3> rebuilt = BuildReferencePath(_start, Order.Destination, m_AreaMask);
		ReferencePath.Clear();
		ReferencePath.AddRange(rebuilt);
		for (int i = 0; i < m_States.Count; i++)
			m_States[i].SegmentHint = 0;
	}

	/// <summary>
	/// Tier-only change for the rest of the active group command. Does not rebuild the
	/// reference path, formation slots or member lists. O(members) only on this event.
	/// </summary>
	public void SetMoveTier(UnitClickToMove.MoveTier _moveTier)
	{
		if (IsComplete || Order.MoveTier == _moveTier)
			return;

		Order = Order.WithMoveTier(_moveTier);

		for (int i = 0; i < Members.Count; i++)
		{
			if (i < m_States.Count)
				m_States[i].Multiplier = 1f;

			Members[i]?.AssignFormationSpeedMultiplier(1f);
		}
	}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
	public float GetMemberMultiplierForTests(int _index)
	{
		return _index >= 0 && _index < m_States.Count ? m_States[_index].Multiplier : -1f;
	}

	public void SetMemberMultiplierForTests(int _index, float _multiplier)
	{
		if (_index >= 0 && _index < m_States.Count)
			m_States[_index].Multiplier = _multiplier;
	}
#endif

	public void Complete()
	{
		if (IsComplete)
			return;

		IsComplete = true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		TestCompletedSessions++;
#endif
		var previousMembers = new List<RtsUnitMember>(Members);
		Members.Clear();
		UnitToSlot.Clear();
		LocalOffsets.Clear();
		ResolvedDestinations.Clear();
		m_States.Clear();
		m_AdjustedProgress.Clear();
		m_HasProgress.Clear();
		m_IsFinishing.Clear();
		GroupMoveSessionRegistry.Unregister(this);

		for (int i = 0; i < previousMembers.Count; i++)
		{
			RtsUnitMember unit = previousMembers[i];
			if (unit != null && ReferenceEquals(unit.ActiveGroupMoveSession, this))
				unit.DetachGroupMoveSession();
		}
	}

	public void Tick(float _now, in GroupMoveSyncConfig _config)
	{
		if (IsComplete)
			return;
		if (_now < NextUpdateTime)
			return;

		float interval = Mathf.Max(0.05f, _config.UpdateInterval);
		NextUpdateTime = _now + interval;

		PruneUncontrollableMembers();
		if (Members.Count < 2)
		{
			Complete();
			return;
		}

		bool sprint = !IsCohesionSyncEnabled;
		bool grace = _now - StartTime < Mathf.Max(0f, _config.StartGraceSeconds);
		float finishDistance = Mathf.Max(0.25f, _config.FinishDistanceMeters);

		EnsurePerMemberBuffers();
		for (int i = 0; i < Members.Count; i++)
		{
			m_HasProgress[i] = false;
			m_IsFinishing[i] = false;
			m_AdjustedProgress[i] = 0f;
		}

		m_ProgressScratch.Clear();
		m_ProgressIndices.Clear();
		m_RemoveScratch.Clear();

		for (int i = 0; i < Members.Count; i++)
		{
			RtsUnitMember member = Members[i];
			MemberState state = m_States[i];
			Vector3 destination = ResolvedDestinations[i];
			Vector3 position = member.transform.position;
			float planarDistance = PlanarDistance(position, destination);
			bool nearDestination = planarDistance <= finishDistance;
			bool hasTarget = member.HasGroupMoveTarget;

			if (member.IsWaitingAtRouteGate)
			{
				state.Finishing = false;
				state.StuckSeconds = 0f;
				member.AssignFormationSpeedMultiplier(1f);
				state.Multiplier = 1f;
				continue;
			}

			if (hasTarget && member.HasGroupNavAgent)
			{
				Vector3 navDestination = member.GroupNavDestination;
				if (PlanarDistance(navDestination, destination) > 2f)
				{
					m_RemoveScratch.Add(i);
					continue;
				}
			}

			if (nearDestination)
			{
				state.Finishing = true;
				state.StuckSeconds = 0f;
				m_IsFinishing[i] = true;
				member.AssignFormationSpeedMultiplier(1f);
				state.Multiplier = 1f;
				continue;
			}

			if (!hasTarget)
			{
				state.Finishing = false;
				TrackNoProgress(member, state, destination, interval, _config, _now, i);
				continue;
			}

			HasEverMoved |= member.GroupNavPlanarSpeed > 0.05f;

			if (member.GroupNavOnOffMeshLink)
			{
				state.StuckSeconds = 0f;
				member.AssignFormationSpeedMultiplier(1f);
				state.Multiplier = 1f;
				continue;
			}

			if (member.GroupNavPathPending)
			{
				member.AssignFormationSpeedMultiplier(1f);
				state.Multiplier = 1f;
				continue;
			}

			if (member.GroupNavPathInvalid)
			{
				TryRecover(member, state, destination, interval, _config, _now, i);
				continue;
			}

			if (!member.GroupNavHasPath)
			{
				TrackNoProgress(member, state, destination, interval, _config, _now, i);
				continue;
			}

			if (!grace && !sprint && !member.GroupNavPathPartial)
			{
				float progress = GroupCohesionMath.ProjectOntoPolyline(
					ReferencePath,
					position,
					ref state.SegmentHint,
					out float lateralDistance);
				if (lateralDistance <= Mathf.Max(0.5f, _config.MaxLateralDistanceMeters))
				{
					float adjusted = progress - LocalOffsets[i].z;
					m_AdjustedProgress[i] = adjusted;
					m_HasProgress[i] = true;
					m_ProgressScratch.Add(adjusted);
					m_ProgressIndices.Add(i);
				}
			}

			TrackNoProgress(member, state, destination, interval, _config, _now, i);
		}

		for (int r = m_RemoveScratch.Count - 1; r >= 0; r--)
			RemoveAt(m_RemoveScratch[r]);

		if (IsComplete)
			return;

		if (Members.Count < 2)
		{
			Complete();
			return;
		}

		float median = m_ProgressScratch.Count >= 2
			? GroupCohesionMath.ResolveMedian(m_ProgressScratch, m_ProgressScratch.Count)
			: 0f;
		bool canSync = !sprint && !grace && m_ProgressScratch.Count >= 2;

		for (int i = 0; i < Members.Count; i++)
		{
			RtsUnitMember member = Members[i];
			if (member == null)
				continue;

			MemberState state = m_States[i];
			float target = 1f;
			if (m_IsFinishing[i] || sprint)
			{
				target = 1f;
				state.Multiplier = 1f;
				member.AssignFormationSpeedMultiplier(1f);
				continue;
			}

			if (canSync && m_HasProgress[i])
			{
				target = GroupCohesionMath.ResolveAheadMultiplier(
					m_AdjustedProgress[i],
					median,
					_config.DeadzoneMeters,
					_config.ProgressGainPerMeter,
					_config.MinSpeedMultiplier);
			}

			state.Multiplier = GroupCohesionMath.BlendMultiplier(
				state.Multiplier,
				target,
				Mathf.Max(0.01f, _config.MultiplierBlendPerSecond),
				interval);
			member.AssignFormationSpeedMultiplier(state.Multiplier);
		}

		bool allFinishing = m_IsFinishing.Count > 0;
		for (int i = 0; i < Members.Count; i++)
		{
			if (!m_IsFinishing[i])
			{
				allFinishing = false;
				break;
			}
		}

		if (allFinishing && HasEverMoved)
		{
			Complete();
			return;
		}

		if (allFinishing)
		{
			if (m_AllFinishingSince < 0f)
				m_AllFinishingSince = _now;
			else if (_now - m_AllFinishingSince > Mathf.Max(0.5f, _config.StartGraceSeconds))
				Complete();
		}
		else
		{
			m_AllFinishingSince = -1f;
		}
	}

	private void TrackNoProgress(
		RtsUnitMember _member,
		MemberState _state,
		Vector3 _destination,
		float _interval,
		GroupMoveSyncConfig _config,
		float _now,
		int _index)
	{
		bool moving = _member.GroupNavPlanarSpeed > 0.05f;
		float planarDistance = PlanarDistance(_member.transform.position, _destination);

		if (moving || planarDistance <= Mathf.Max(0.5f, _config.FinishDistanceMeters))
		{
			_state.StuckSeconds = 0f;
			return;
		}

		_state.StuckSeconds += _interval;
		if (_state.StuckSeconds < Mathf.Max(0.5f, _config.StuckSeconds))
			return;

		TryRecover(_member, _state, _destination, _interval, _config, _now, _index);
	}

	private void TryRecover(
		RtsUnitMember _member,
		MemberState _state,
		Vector3 _destination,
		float _interval,
		GroupMoveSyncConfig _config,
		float _now,
		int _index)
	{
		if (_state.RecoveryAttempts < Mathf.Max(0, _config.MaxRecoveryAttempts) &&
		    _now >= _state.NextRecoveryTime)
		{
			_state.RecoveryAttempts++;
			_state.NextRecoveryTime = _now + Mathf.Max(0.25f, _config.RecoveryRetrySeconds);
			_state.StuckSeconds = 0f;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			TestRecoveryAttempts++;
#endif
			_member.ReissueGroupMove(_destination, Order.MoveTier);
			_member.AssignFormationSpeedMultiplier(1f);
			_state.Multiplier = 1f;
			return;
		}

		m_RemoveScratch.Add(_index);
	}

	private void PruneUncontrollableMembers()
	{
		for (int i = Members.Count - 1; i >= 0; i--)
		{
			RtsUnitMember member = Members[i];
			if (member == null || !UnitFallenStateUtility.IsRtsControllable(member))
				RemoveAt(i);
		}
	}

	private void RemoveAt(int _index)
	{
		if (_index < 0 || _index >= Members.Count)
			return;

		RtsUnitMember unit = Members[_index];
		Members.RemoveAt(_index);
		UnitToSlot.RemoveAt(_index);
		LocalOffsets.RemoveAt(_index);
		ResolvedDestinations.RemoveAt(_index);
		m_States.RemoveAt(_index);
		m_AdjustedProgress.RemoveAt(_index);
		m_HasProgress.RemoveAt(_index);
		m_IsFinishing.RemoveAt(_index);

		if (unit != null && ReferenceEquals(unit.ActiveGroupMoveSession, this))
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			TestDetachedMembers++;
#endif
			unit.DetachGroupMoveSession();
		}

		if (Members.Count < 2)
			Complete();
	}

	private void EnsurePerMemberBuffers()
	{
		while (m_AdjustedProgress.Count < Members.Count)
			m_AdjustedProgress.Add(0f);
		while (m_HasProgress.Count < Members.Count)
			m_HasProgress.Add(false);
		while (m_IsFinishing.Count < Members.Count)
			m_IsFinishing.Add(false);
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}

	private static List<Vector3> BuildReferencePath(Vector3 _start, Vector3 _end, int _areaMask)
	{
		var path = new List<Vector3>(8);
		var navPath = new UnityEngine.AI.NavMeshPath();
		if (UnityEngine.AI.NavMesh.CalculatePath(_start, _end, _areaMask, navPath) &&
		    navPath.corners != null &&
		    navPath.corners.Length >= 2)
		{
			path.AddRange(navPath.corners);
			return path;
		}

		path.Add(_start);
		path.Add(_end);
		return path;
	}
}

public static class GroupMoveSessionRegistry
{
	private static readonly List<GroupMoveSession> s_Sessions = new List<GroupMoveSession>(16);

	public static IReadOnlyList<GroupMoveSession> Sessions => s_Sessions;

	public static void Register(GroupMoveSession _session)
	{
		if (_session == null || _session.IsRegistered || _session.IsComplete)
			return;

		_session.IsRegistered = true;
		s_Sessions.Add(_session);
	}

	public static void Unregister(GroupMoveSession _session)
	{
		if (_session == null)
			return;

		_session.IsRegistered = false;
		s_Sessions.Remove(_session);
	}

	public static void TickAll(float _now, in GroupMoveSyncConfig _config)
	{
		QueuedGroupMoveCoordinator.TickCleanup(_now);

		for (int i = s_Sessions.Count - 1; i >= 0; i--)
		{
			GroupMoveSession session = s_Sessions[i];
			if (session == null || session.IsComplete)
			{
				s_Sessions.RemoveAt(i);
				continue;
			}

			session.Tick(_now, _config);
		}
	}

	public static void Clear()
	{
		var sessions = new List<GroupMoveSession>(s_Sessions);
		for (int i = 0; i < sessions.Count; i++)
			sessions[i]?.Complete();

		s_Sessions.Clear();
	}
}
