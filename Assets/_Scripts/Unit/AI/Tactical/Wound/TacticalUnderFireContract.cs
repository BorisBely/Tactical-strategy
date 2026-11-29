using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #17.1 incoming-fire shot fact. Not UnderFire derived state.
/// Not ImmediateThreat, Wound, Suppression, or Fire.
/// </summary>
public readonly struct IncomingFireShot
{
	#region Public Fields
	public readonly Component Source;
	public readonly Component Target;
	public readonly float ShotTime;
	public readonly string Weapon;
	public readonly Vector3 Direction;
	public readonly bool Valid;
	public readonly string Reason;
	#endregion

	#region Constructors
	public IncomingFireShot(
		Component _source,
		Component _target,
		float _shotTime,
		string _weapon,
		Vector3 _direction,
		bool _valid,
		string _reason)
	{
		Source = _source;
		Target = _target;
		ShotTime = _shotTime;
		Weapon = string.IsNullOrEmpty(_weapon) ? "none" : _weapon;
		Direction = _direction;
		Valid = _valid;
		Reason = string.IsNullOrEmpty(_reason) ? "none" : _reason;
	}
	#endregion

	#region Public Properties
	public static IncomingFireShot None => default;
	#endregion
}

/// <summary>#17.1 read-only Under Fire snapshot. Not a tactical decision.</summary>
public readonly struct TacticalUnderFireSnapshot
{
	#region Public Fields
	public readonly bool Active;
	public readonly float LastIncomingShotTime;
	public readonly Component Source;
	public readonly string Weapon;
	public readonly bool Valid;
	#endregion

	#region Constructors
	public TacticalUnderFireSnapshot(
		bool _active,
		float _lastIncomingShotTime,
		Component _source,
		string _weapon,
		bool _valid)
	{
		Active = _active;
		LastIncomingShotTime = _lastIncomingShotTime;
		Source = _source;
		Weapon = string.IsNullOrEmpty(_weapon) ? "none" : _weapon;
		Valid = _valid;
	}
	#endregion

	#region Public Properties
	public static TacticalUnderFireSnapshot None => default;
	#endregion
}

/// <summary>
/// #17.1 maps CombatEvent.Gunshot aimed at a unit onto a decaying UnderFire signal.
/// Does not select targets, fire, suppress, or wound.
/// </summary>
public static class TacticalUnderFireContract
{
	#region Constants
	public const float DefaultActiveWindowSeconds = 1.5f;
	#endregion

	#region Private Fields
	private static readonly Dictionary<EntityId, Active> s_Active =
		new Dictionary<EntityId, Active>(32);
	private static readonly List<EntityId> s_ExpireScratch = new List<EntityId>(32);
	#endregion

	#region Nested
	private struct Active
	{
		public float LastShotTime;
		public Component Source;
		public Component Target;
		public string Weapon;
		public bool Published;
	}
	#endregion

	#region Public Methods
	public static void Clear()
	{
		s_Active.Clear();
		TacticalSuppressionContract.Clear();
		TacticalUnderFireTicker.Release();
	}

	public static bool HasActiveRegistry()
	{
		return s_Active.Count > 0;
	}

	public static IncomingFireShot FromCombatEvent(in CombatEvent _evt)
	{
		if (_evt.Type != CombatEventType.Gunshot)
			return new IncomingFireShot(null, null, _evt.Time, "none", Vector3.zero, false, "not-gunshot");
		if (_evt.Source == null)
			return new IncomingFireShot(null, _evt.Target, _evt.Time, "none", Vector3.zero, false, "invalid-source");
		if (_evt.Target == null)
			return new IncomingFireShot(_evt.Source, null, _evt.Time, "none", Vector3.zero, false, "invalid-target");

		EntityId sourceId = RootId(_evt.Source);
		EntityId targetId = RootId(_evt.Target);
		if (sourceId == default || targetId == default)
			return new IncomingFireShot(_evt.Source, _evt.Target, _evt.Time, "none", Vector3.zero, false, "unknown-identity");
		if (sourceId == targetId)
			return new IncomingFireShot(_evt.Source, _evt.Target, _evt.Time, "none", Vector3.zero, false, "self");

		Vector3 direction = _evt.Target.transform.position - _evt.Source.transform.position;
		if (direction.sqrMagnitude > 0.0001f)
			direction.Normalize();
		else
			direction = Vector3.zero;

		return new IncomingFireShot(
			_evt.Source,
			_evt.Target,
			_evt.Time,
			ResolveWeapon(_evt.Source),
			direction,
			true,
			"targeted");
	}

	public static void Handle(in CombatEvent _evt)
	{
		if (_evt.Type == CombatEventType.Gunshot)
			UnitDiagnosticCounters.AddPosition("UnderFireSeen");
		Handle(_evt, Time.time, DefaultActiveWindowSeconds);
	}

	public static bool Handle(in CombatEvent _evt, float _now, float _windowSeconds)
	{
		// No Expire here: TacticalUnderFireTicker expires every LateUpdate while active,
		// and there is nothing stale to reap when it is released (registry empty).
		IncomingFireShot shot = FromCombatEvent(in _evt);
		if (!shot.Valid)
		{
			UnitDiagnosticCounters.AddPosition("UnderFireReject");
			UnitDiagnosticCounters.AddPosition("UnderFireReject_" + shot.Reason);
			return false;
		}
		if (_now - shot.ShotTime > _windowSeconds)
		{
			UnitDiagnosticCounters.AddPosition("UnderFireReject");
			return false;
		}
		return Apply(in shot, _now, _windowSeconds);
	}

	public static bool Apply(in IncomingFireShot _shot, float _now, float _windowSeconds)
	{
		if (!_shot.Valid || _shot.Target == null)
			return false;
		if (_now - _shot.ShotTime > _windowSeconds)
			return false;

		EntityId id = RootId(_shot.Target);
		bool had = s_Active.TryGetValue(id, out Active previous);
		bool wasActive = had && previous.Published && (_now - previous.LastShotTime) <= _windowSeconds;
		Active next = new Active
		{
			LastShotTime = _shot.ShotTime > 0f ? _shot.ShotTime : _now,
			Source = _shot.Source,
			Target = _shot.Target,
			Weapon = _shot.Weapon,
			Published = true
		};
		s_Active[id] = next;
		LogShot(in _shot);
		if (!wasActive)
			LogSignal(_shot.Target, in next, true, "enter");
		TacticalSuppressionContract.ApplyStimulus(_shot.Target, _shot.Source, _shot.Weapon, _now);
		TacticalUnderFireTicker.Ensure();
		return true;
	}

	public static bool IsActive(Component _actor)
	{
		return IsActive(_actor, Time.time, DefaultActiveWindowSeconds);
	}

	public static bool IsActive(Component _actor, float _now, float _windowSeconds)
	{
		return Peek(_actor, _now, _windowSeconds).Active;
	}

	public static TacticalUnderFireSnapshot Peek(Component _actor)
	{
		return Peek(_actor, Time.time, DefaultActiveWindowSeconds);
	}

	public static TacticalUnderFireSnapshot Peek(Component _actor, float _now, float _windowSeconds)
	{
		// No Expire here, see Handle(): expiry is owned by TacticalUnderFireTicker.
		if (_actor == null)
			return TacticalUnderFireSnapshot.None;
		EntityId id = RootId(_actor);
		if (!s_Active.TryGetValue(id, out Active active) || !active.Published)
			return new TacticalUnderFireSnapshot(false, 0f, null, "none", true);
		bool on = (_now - active.LastShotTime) <= _windowSeconds;
		return new TacticalUnderFireSnapshot(on, active.LastShotTime, active.Source, active.Weapon, true);
	}

	public static int Expire(float _now)
	{
		return Expire(_now, DefaultActiveWindowSeconds);
	}

	public static int Expire(float _now, float _windowSeconds)
	{
		s_ExpireScratch.Clear();
		foreach (KeyValuePair<EntityId, Active> pair in s_Active)
		{
			if (!pair.Value.Published)
			{
				s_ExpireScratch.Add(pair.Key);
				continue;
			}

			if (_now - pair.Value.LastShotTime <= _windowSeconds)
				continue;
			LogSignal(pair.Value.Target, pair.Value, false, "exit");
			s_ExpireScratch.Add(pair.Key);
		}

		for (int i = 0; i < s_ExpireScratch.Count; i++)
			s_Active.Remove(s_ExpireScratch[i]);
		if (s_Active.Count == 0)
			TacticalUnderFireTicker.TryRelease();
		return s_ExpireScratch.Count;
	}
	#endregion

	#region Private Methods
	private static EntityId RootId(Component _actor)
	{
		if (_actor == null)
			return default;
		Transform unit = UnitActionLogIdentity.ResolveUnitRoot(_actor.transform);
		return unit != null ? unit.GetEntityId() : default;
	}

	private static string ResolveWeapon(Component _source)
	{
		if (_source == null)
			return "none";
		EquippedWeapon equipped = _source.GetComponentInChildren<EquippedWeapon>();
		if (equipped != null && equipped.gameObject != null)
			return equipped.gameObject.name;
		return "none";
	}

	private static void LogShot(in IncomingFireShot _shot)
	{
		UnitDiagnosticCounters.AddPosition("UnderFireShot");
		if (!UnitActionLog.Enabled)
			return;
		UnitDiagnosticLog.Write(
			_shot.Target,
			UnitActionLog.UnderFireShot,
			"unit=" + UnitActionLog.Slot(_shot.Target) +
			" sourceUnit=" + UnitActionLog.Slot(_shot.Source) +
			" weapon=" + _shot.Weapon +
			" eventTime=" + UnitActionLog.F3(_shot.ShotTime) +
			" reason=" + _shot.Reason);
	}

	private static void LogSignal(Component _actor, in Active _active, bool _enter, string _reason)
	{
		if (_enter)
		{
			UnitDiagnosticCounters.AddPosition("UnderFireEnter");
			UnitDiagnosticCounters.NoteUnderFireApplied();
		}
		else
			UnitDiagnosticCounters.AddPosition("UnderFireExit");

		if (!UnitActionLog.Enabled)
			return;
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.UnderFire,
			"unit=" + UnitActionLog.Slot(_actor) +
			" sourceUnit=" + UnitActionLog.Slot(_active.Source) +
			" weapon=" + _active.Weapon +
			" eventTime=" + UnitActionLog.F3(_active.LastShotTime) +
			" reason=" + _reason);
	}
	#endregion
}
