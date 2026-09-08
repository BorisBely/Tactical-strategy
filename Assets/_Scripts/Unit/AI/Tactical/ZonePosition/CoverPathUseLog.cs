using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #13.2G.0 diagnostic: ZONE_COVER_USE vs LEGACY_COVER_USE for destination owners.
/// Overlay LegacyCoverCandidate ticks are not logged here (MIGRATE_LATER, not dest).
/// </summary>
public static class CoverPathUseLog
{
	#region Nested
	private struct LastKey
	{
		public int InstanceId;
		public UnitAIState State;
		public CoverPathKind Kind;
		public CoverPathConsumerId Consumer;
	}
	#endregion

	#region Private Fields
	private static readonly Dictionary<int, LastKey> s_Last = new Dictionary<int, LastKey>(64);
	#endregion

	#region Public Methods
	public static void Reset()
	{
		s_Last.Clear();
	}

	public static void NoteFromController(UnitAIController _controller)
	{
		if (_controller == null)
			return;
		CoverPathKind kind = CoverPathOwnership.DestinationKind(_controller);
		if (kind == CoverPathKind.None)
			return;
		Emit(
			_controller,
			CoverPathOwnership.DestinationConsumer(_controller.CurrentState),
			_controller.CurrentState,
			kind,
			CoverPathOwnership.DestinationSource(_controller.CurrentState, kind));
	}

	public static void NoteExplicit(
		Component _actor,
		UnitAIState _state,
		bool _integrationEnabled,
		bool _useCover)
	{
		CoverPathKind kind = CoverPathOwnership.DestinationKind(_state, _integrationEnabled, _useCover);
		if (kind == CoverPathKind.None)
			return;
		Emit(
			_actor,
			CoverPathOwnership.DestinationConsumer(_state),
			_state,
			kind,
			CoverPathOwnership.DestinationSource(_state, kind));
	}

	public static void NoteRts(Component _actor)
	{
		Emit(
			_actor,
			CoverPathConsumerId.RtsMove,
			UnitAIState.Idle,
			CoverPathKind.Legacy,
			"ClickToMove");
	}
	#endregion

	#region Private Methods
	private static void Emit(
		Component _actor,
		CoverPathConsumerId _consumer,
		UnitAIState _state,
		CoverPathKind _kind,
		string _source)
	{
		int id = _actor != null ? _actor.GetEntityId().GetHashCode() : 0;
		LastKey last;
		if (s_Last.TryGetValue(id, out last) &&
		    last.State == _state &&
		    last.Kind == _kind &&
		    last.Consumer == _consumer)
			return;

		s_Last[id] = new LastKey
		{
			InstanceId = id,
			State = _state,
			Kind = _kind,
			Consumer = _consumer
		};

		string unit = _actor != null ? UnitActionLog.Slot(_actor) : "none";
		string payload =
			"consumer=" + _consumer +
			" command=" + CommandLabel(_consumer, _state) +
			" state=" + (_consumer == CoverPathConsumerId.RtsMove ? "RtsMove" : _state.ToString()) +
			" unit=" + unit +
			" source=" + (string.IsNullOrEmpty(_source) ? "none" : _source);

		string channel = _kind == CoverPathKind.Zone
			? UnitActionLog.ZoneCoverUse
			: UnitActionLog.LegacyCoverUse;
		UnitDiagnosticLog.Write(_actor, channel, payload);
		UnitDiagnosticCounters.AddCoverPath(_consumer, _kind);
	}

	private static string CommandLabel(CoverPathConsumerId _consumer, UnitAIState _state)
	{
		if (_consumer == CoverPathConsumerId.RtsMove)
			return "RtsMove";
		return _state.ToString();
	}
	#endregion
}
