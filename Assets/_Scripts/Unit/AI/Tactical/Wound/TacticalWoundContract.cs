using System.Collections.Generic;
using UnityEngine;

/// <summary>#17.0 life/combat-capability fact. Not a medical model. Not Under Fire.</summary>
public enum TacticalWoundState
{
	NotInjured = 0,
	Injured = 1,
	Incapacitated = 2
}

/// <summary>
/// #17.0 read-only snapshot for Tactical AI.
/// Does not choose Cover / Move / Retreat / Fire.
/// UnderFire is an independent input — not derived from wound.
/// </summary>
public readonly struct TacticalWoundSnapshot
{
	#region Public Fields
	public readonly TacticalWoundState State;
	public readonly bool CanContinueFighting;
	public readonly bool UnderFire;
	public readonly float Damage;
	public readonly string Source;
	public readonly UnitLifeState Life;
	public readonly bool Valid;
	#endregion

	#region Constructors
	public TacticalWoundSnapshot(
		TacticalWoundState _state,
		bool _canContinueFighting,
		bool _underFire,
		float _damage,
		string _source,
		UnitLifeState _life,
		bool _valid)
	{
		State = _state;
		CanContinueFighting = _canContinueFighting;
		UnderFire = _underFire;
		Damage = _damage;
		Source = _source ?? "none";
		Life = _life;
		Valid = _valid;
	}
	#endregion

	#region Public Properties
	public static TacticalWoundSnapshot None => default;
	#endregion
}

/// <summary>
/// #17.0 maps existing Health / LifeState to a tactical-readable wound fact.
/// Does not replace InjuryResolver, UnitHealth, or UnitLifeGate.
/// </summary>
public static class TacticalWoundContract
{
	#region Private Fields
	private static readonly Dictionary<EntityId, Published> s_Published =
		new Dictionary<EntityId, Published>(32);
	private static EntityId s_PendingId;
	private static float s_PendingDamage;
	private static string s_PendingSource;
	#endregion

	#region Nested
	private struct Published
	{
		public TacticalWoundState State;
		public int Signature;
	}
	#endregion

	#region Public Methods
	public static void Clear()
	{
		s_Published.Clear();
		s_PendingId = default;
		s_PendingDamage = 0f;
		s_PendingSource = null;
		TacticalWoundSafetyContract.Clear();
	}

	public static void NoteIncomingHit(Component _actor, float _damage, string _source)
	{
		if (_actor == null)
			return;
		s_PendingId = RootId(_actor);
		s_PendingDamage = Mathf.Max(0f, _damage);
		s_PendingSource = string.IsNullOrEmpty(_source) ? "Damage" : _source;
	}

	public static TacticalWoundState StateFrom(UnitHealth _health, UnitLifeState _life)
	{
		if (_life == UnitLifeState.Dead || _life == UnitLifeState.Unconscious ||
		    _life == UnitLifeState.Incapacitated)
			return TacticalWoundState.Incapacitated;
		if (_health != null && (_health.IsDead || _health.HasInjuries))
			return TacticalWoundState.Injured;
		return TacticalWoundState.NotInjured;
	}

	public static bool CanContinueFighting(TacticalWoundState _state, UnitLifeState _life)
	{
		if (_state == TacticalWoundState.Incapacitated)
			return false;
		return UnitLifeStateMath.AllowsTactical(_life);
	}

	public static TacticalWoundSnapshot Resolve(
		UnitHealth _health,
		UnitConsciousness _consciousness,
		bool _underFire,
		float _damage,
		string _source)
	{
		UnitLifeState life = UnitLifeStateMath.Resolve(_health, _consciousness);
		TacticalWoundState state = StateFrom(_health, life);
		return new TacticalWoundSnapshot(
			state,
			CanContinueFighting(state, life),
			_underFire,
			Mathf.Max(0f, _damage),
			string.IsNullOrEmpty(_source) ? "none" : _source,
			life,
			true);
	}

	public static TacticalWoundSnapshot Resolve(Component _actor, bool _underFire)
	{
		if (_actor == null)
			return TacticalWoundSnapshot.None;
		_actor.TryGetComponent(out UnitHealth health);
		_actor.TryGetComponent(out UnitConsciousness consciousness);
		float damage = 0f;
		string source = "Health";
		EntityId id = RootId(_actor);
		if (s_PendingId == id)
		{
			damage = s_PendingDamage;
			source = string.IsNullOrEmpty(s_PendingSource) ? "Damage" : s_PendingSource;
			s_PendingId = default;
			s_PendingDamage = 0f;
			s_PendingSource = null;
		}

		return Resolve(health, consciousness, _underFire, damage, source);
	}

	public static TacticalWoundSnapshot Observe(Component _actor)
	{
		TacticalWoundSnapshot snapshot = Resolve(_actor, TacticalUnderFireContract.IsActive(_actor));
		if (!snapshot.Valid)
			return snapshot;
		LogIfChanged(_actor, in snapshot);
		return snapshot;
	}

	public static bool LogIfChanged(Component _actor, in TacticalWoundSnapshot _snapshot)
	{
		if (_actor == null || !_snapshot.Valid)
			return false;
		EntityId id = RootId(_actor);
		int signature = Signature(in _snapshot);
		TacticalWoundState previousState = TacticalWoundState.NotInjured;
		bool had = s_Published.TryGetValue(id, out Published previous);
		if (had)
		{
			if (previous.Signature == signature)
				return false;
			previousState = previous.State;
		}
		else if (_snapshot.State == TacticalWoundState.NotInjured)
		{
			s_Published[id] = new Published { State = _snapshot.State, Signature = signature };
			return false;
		}

		s_Published[id] = new Published { State = _snapshot.State, Signature = signature };
		if (previousState != _snapshot.State)
			TacticalWoundSafetyContract.NotifyWound(_actor, previousState, _snapshot.State);
		if (IsValidTransition(previousState, _snapshot.State))
			UnitDiagnosticCounters.AddPosition("ValidWoundTransitions");
		else
			UnitDiagnosticCounters.AddPosition("InvalidWoundTransitions");

		UnitDiagnosticCounters.AddPosition("WoundEvents");
		UnitDiagnosticCounters.NoteWoundIntegrationApplied();
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.WoundStateChange,
			"unit=" + UnitActionLog.Slot(_actor) +
			" previousState=" + previousState +
			" newState=" + _snapshot.State +
			" damage=" + UnitActionLog.F2(_snapshot.Damage) +
			" source=" + _snapshot.Source +
			" canContinueFighting=" + (_snapshot.CanContinueFighting ? "1" : "0") +
			" underFire=" + (_snapshot.UnderFire ? "1" : "0") +
			" life=" + _snapshot.Life);
		return true;
	}
	#endregion

	#region Private Methods
	private static EntityId RootId(Component _actor)
	{
		return _actor != null ? _actor.transform.root.GetEntityId() : default;
	}

	private static bool IsValidTransition(TacticalWoundState _from, TacticalWoundState _to)
	{
		if (_from == _to)
			return true;
		if (_from == TacticalWoundState.NotInjured)
			return _to == TacticalWoundState.Injured || _to == TacticalWoundState.Incapacitated;
		if (_from == TacticalWoundState.Injured)
			return _to == TacticalWoundState.Incapacitated || _to == TacticalWoundState.NotInjured;
		return _to == TacticalWoundState.NotInjured;
	}

	private static int Signature(in TacticalWoundSnapshot _snapshot)
	{
		unchecked
		{
			int hash = (int)_snapshot.State;
			hash = (hash * 31) + (_snapshot.CanContinueFighting ? 1 : 0);
			hash = (hash * 31) + (_snapshot.UnderFire ? 1 : 0);
			hash = (hash * 31) + (int)_snapshot.Life;
			return hash;
		}
	}
	#endregion
}
