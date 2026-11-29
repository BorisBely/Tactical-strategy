using System.Collections.Generic;
using UnityEngine;

/// <summary>Diagnostic band for accumulated incoming-fire pressure (#17.2).</summary>
public enum TacticalSuppressionLevel
{
	None = 0,
	Low = 1,
	Medium = 2,
	High = 3
}

/// <summary>#17.2 read-only suppression snapshot. Not movement or cover intent.</summary>
public readonly struct TacticalSuppressionSnapshot
{
	#region Public Fields
	public readonly float Suppression01;
	public readonly TacticalSuppressionLevel Level;
	public readonly bool Valid;
	#endregion

	#region Constructors
	public TacticalSuppressionSnapshot(float _suppression01, TacticalSuppressionLevel _level, bool _valid)
	{
		Suppression01 = Mathf.Clamp01(_suppression01);
		Level = _level;
		Valid = _valid;
	}
	#endregion

	#region Public Properties
	public static TacticalSuppressionSnapshot None => default;
	#endregion
}

/// <summary>
/// Read-only tactical pressure context for future safety response layers.
/// Does not compute cover intent or movement.
/// </summary>
public readonly struct TacticalSafetyPressure
{
	#region Public Fields
	public readonly bool UnderFire;
	public readonly float Suppression01;
	public readonly TacticalSuppressionLevel Level;
	public readonly bool Valid;
	#endregion

	#region Constructors
	public TacticalSafetyPressure(
		bool _underFire,
		float _suppression01,
		TacticalSuppressionLevel _level,
		bool _valid)
	{
		UnderFire = _underFire;
		Suppression01 = Mathf.Clamp01(_suppression01);
		Level = _level;
		Valid = _valid;
	}
	#endregion

	#region Public Properties
	public static TacticalSafetyPressure None => default;
	#endregion

	#region Public Methods
	public static TacticalSafetyPressure Observe(Component _actor, float _now)
	{
		if (_actor == null)
			return TacticalSafetyPressure.None;
		TacticalSuppressionSnapshot suppression = TacticalSuppressionContract.Peek(_actor, _now);
		bool underFire = TacticalUnderFireContract.IsActive(
			_actor,
			_now,
			TacticalUnderFireContract.DefaultActiveWindowSeconds);
		return new TacticalSafetyPressure(
			underFire,
			suppression.Suppression01,
			suppression.Level,
			suppression.Valid);
	}
	#endregion
}

/// <summary>
/// #17.2 converts validated #17.1 UnderFire shots into accumulated suppression pressure.
/// Decay is timestamp-based (lazy). No per-frame Update of every unit.
/// Does not move units, fire, retreat, or change targets.
/// </summary>
public static class TacticalSuppressionContract
{
	#region Constants
	public const float StimulusPerShot = 0.15f;
	public const float DecayPerSecond = 0.08f;
	public const float NoneThreshold = 0.01f;
	public const float MediumThreshold = 0.34f;
	public const float HighThreshold = 0.67f;
	public const float SweepIntervalSeconds = 0.25f;
	#endregion

	#region Private Fields
	private static readonly Dictionary<EntityId, State> s_States = new Dictionary<EntityId, State>(32);
	private static readonly Dictionary<EntityId, TacticalSuppressionLevel> s_PublishedLevels =
		new Dictionary<EntityId, TacticalSuppressionLevel>(32);
	private static readonly HashSet<EntityId> s_SuppressedUnits = new HashSet<EntityId>();
	private static readonly List<EntityId> s_Scratch = new List<EntityId>(32);
	private static float s_NextSweepTime;
	#endregion

	#region Nested
	private struct State
	{
		public float Value;
		public float LastStamp;
		public Component Actor;
	}
	#endregion

	#region Public Methods
	public static void Clear()
	{
		s_States.Clear();
		s_PublishedLevels.Clear();
		s_SuppressedUnits.Clear();
		s_NextSweepTime = 0f;
		TacticalUnderFireTicker.TryRelease();
	}

	public static bool HasActiveRegistry()
	{
		return s_States.Count > 0;
	}

	public static TacticalSuppressionLevel ResolveLevel(float _value)
	{
		if (_value < NoneThreshold)
			return TacticalSuppressionLevel.None;
		if (_value < MediumThreshold)
			return TacticalSuppressionLevel.Low;
		if (_value < HighThreshold)
			return TacticalSuppressionLevel.Medium;
		return TacticalSuppressionLevel.High;
	}

	public static void ApplyStimulus(Component _target, Component _source, string _weapon, float _now)
	{
		if (Application.isPlaying && PerformanceIsolation.BypassSuppression)
			return;
		if (_target == null)
			return;

		EntityId id = RootId(_target);
		if (id == default)
			return;

		bool had = s_States.TryGetValue(id, out State previous);
		float before = had ? previous.Value : 0f;
		float after = Mathf.Clamp(before + StimulusPerShot, 0f, 1f);
		TacticalSuppressionLevel previousLevel = had ? ResolveLevel(before) : TacticalSuppressionLevel.None;
		TacticalSuppressionLevel nextLevel = ResolveLevel(after);
		s_States[id] = new State
		{
			Value = after,
			LastStamp = _now,
			Actor = _target
		};

		UnitDiagnosticCounters.AddPosition("SuppressionStimulus");
		if (s_SuppressedUnits.Add(id))
			UnitDiagnosticCounters.AddPosition("SuppressedUnits");
		UnitDiagnosticCounters.NoteSuppressionPeak(after);
		UnitDiagnosticCounters.NoteSuppressionApplied();

		if (UnitActionLog.Enabled)
			UnitDiagnosticLog.Write(
			_target,
			UnitActionLog.SuppressionStimulus,
			"unit=" + UnitActionLog.Slot(_target) +
			" sourceUnit=" + UnitActionLog.Slot(_source) +
			" weapon=" + (string.IsNullOrEmpty(_weapon) ? "none" : _weapon) +
			" stimulus=" + UnitActionLog.F3(StimulusPerShot) +
			" suppressionBefore=" + UnitActionLog.F3(before) +
			" suppressionAfter=" + UnitActionLog.F3(after));

		PublishLevelChange(_target, previousLevel, nextLevel, after, _now);
		TacticalUnderFireTicker.Ensure();
	}

	public static TacticalSuppressionSnapshot Peek(Component _actor)
	{
		return Peek(_actor, Time.time);
	}

	public static TacticalSuppressionSnapshot Peek(Component _actor, float _now)
	{
		if (_actor == null)
			return TacticalSuppressionSnapshot.None;
		EntityId id = RootId(_actor);
		if (!s_States.TryGetValue(id, out State state))
			return new TacticalSuppressionSnapshot(0f, TacticalSuppressionLevel.None, true);
		return new TacticalSuppressionSnapshot(state.Value, ResolveLevel(state.Value), true);
	}

	public static void Tick(float _now, float _deltaSeconds)
	{
		if (_deltaSeconds <= 0f || s_States.Count == 0)
			return;

		s_Scratch.Clear();
		foreach (KeyValuePair<EntityId, State> pair in s_States)
			s_Scratch.Add(pair.Key);

		for (int i = 0; i < s_Scratch.Count; i++)
			ApplyDecayDelta(s_Scratch[i], _now, _deltaSeconds);

		if (s_States.Count == 0)
			TacticalUnderFireTicker.TryRelease();
	}

	public static void SweepIfDue(float _now)
	{
		if (Application.isPlaying && PerformanceIsolation.BypassSuppression)
			return;
		if (s_States.Count == 0)
			return;
		if (_now < s_NextSweepTime)
			return;
		s_NextSweepTime = _now + SweepIntervalSeconds;

		s_Scratch.Clear();
		foreach (KeyValuePair<EntityId, State> pair in s_States)
			s_Scratch.Add(pair.Key);

		for (int i = 0; i < s_Scratch.Count; i++)
		{
			EntityId id = s_Scratch[i];
			if (!s_States.TryGetValue(id, out State state))
				continue;
			float after = Decayed(in state, _now);
			CommitDecay(id, in state, state.Value, after, _now);
		}

		if (s_States.Count == 0)
			TacticalUnderFireTicker.TryRelease();
	}
	#endregion

	#region Private Methods
	private static float Decayed(in State _state, float _now)
	{
		float elapsed = _now - _state.LastStamp;
		if (elapsed <= 0f)
			return _state.Value;
		float value = _state.Value - DecayPerSecond * elapsed;
		if (value < NoneThreshold)
			return 0f;
		return value;
	}

	private static void ApplyDecayDelta(EntityId _id, float _now, float _deltaSeconds)
	{
		if (!s_States.TryGetValue(_id, out State state))
			return;
		float before = state.Value;
		float after = before - DecayPerSecond * _deltaSeconds;
		if (after < NoneThreshold)
			after = 0f;
		CommitDecay(_id, in state, before, after, _now);
	}

	private static void CommitDecay(
		EntityId _id,
		in State _state,
		float _before,
		float _after,
		float _now)
	{
		TacticalSuppressionLevel previousLevel = ResolveLevel(_before);
		TacticalSuppressionLevel nextLevel = ResolveLevel(_after);
		if (_after <= 0f)
		{
			s_States.Remove(_id);
			s_PublishedLevels.Remove(_id);
		}
		else
		{
			State next = _state;
			next.Value = _after;
			next.LastStamp = _now;
			s_States[_id] = next;
		}

		if (previousLevel == nextLevel)
			return;

		UnitDiagnosticCounters.AddPosition("SuppressionDecay");
		LogDecay(_state.Actor, previousLevel, nextLevel, _after, _now);
		PublishLevelChange(_state.Actor, previousLevel, nextLevel, _after, _now);
	}

	private static EntityId RootId(Component _actor)
	{
		if (_actor == null)
			return default;
		Transform unit = UnitActionLogIdentity.ResolveUnitRoot(_actor.transform);
		return unit != null ? unit.GetEntityId() : default;
	}

	private static void PublishLevelChange(
		Component _actor,
		TacticalSuppressionLevel _previousLevel,
		TacticalSuppressionLevel _nextLevel,
		float _value,
		float _now)
	{
		if (_actor == null || _previousLevel == _nextLevel)
			return;

		EntityId id = RootId(_actor);
		s_PublishedLevels[id] = _nextLevel;
		bool underFire = TacticalUnderFireContract.IsActive(
			_actor,
			_now,
			TacticalUnderFireContract.DefaultActiveWindowSeconds);
		UnitDiagnosticCounters.AddPosition("SuppressionChange");
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.SuppressionChange,
			"unit=" + UnitActionLog.Slot(_actor) +
			" previousLevel=" + _previousLevel +
			" newLevel=" + _nextLevel +
			" value=" + UnitActionLog.F3(_value) +
			" underFire=" + (underFire ? "1" : "0"));
	}

	private static void LogDecay(
		Component _actor,
		TacticalSuppressionLevel _previousLevel,
		TacticalSuppressionLevel _nextLevel,
		float _value,
		float _now)
	{
		if (_actor == null)
			return;
		bool underFire = TacticalUnderFireContract.IsActive(
			_actor,
			_now,
			TacticalUnderFireContract.DefaultActiveWindowSeconds);
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.SuppressionDecay,
			"unit=" + UnitActionLog.Slot(_actor) +
			" previousLevel=" + _previousLevel +
			" newLevel=" + _nextLevel +
			" value=" + UnitActionLog.F3(_value) +
			" underFire=" + (underFire ? "1" : "0"));
	}
	#endregion
}
