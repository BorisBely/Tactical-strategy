using System.Collections.Generic;
using UnityEngine;

/// <summary>#17.3 reject / hold reasons. Not a retreat taxonomy.</summary>
public enum WoundSafetyRejectReason
{
	None = 0,
	NotInjured = 1,
	Incapacitated = 2,
	NoCandidate = 3,
	NotSafer = 4,
	Unreachable = 5,
	InvalidPosition = 6,
	Cooldown = 7,
	AlreadyAtSafety = 8
}

/// <summary>#17.3 zone-solve ownership. Weapon ranking stays default for non-injured.</summary>
public enum WoundSafetyZoneDecision
{
	UseWeaponRanking = 0,
	CommitSafetyTarget = 1,
	HoldCurrent = 2
}

/// <summary>Runtime candidate. Not a baked cover point.</summary>
public readonly struct WoundSafetyCandidate
{
	#region Public Fields
	public readonly Vector3 Position;
	public readonly Vector3 Facing;
	public readonly ZoneExposureMode Exposure;
	public readonly bool Reachable;
	public readonly bool Valid;
	#endregion

	#region Constructors
	public WoundSafetyCandidate(
		Vector3 _position,
		Vector3 _facing,
		ZoneExposureMode _exposure,
		bool _reachable,
		bool _valid)
	{
		Position = _position;
		Facing = _facing;
		Exposure = _exposure;
		Reachable = _reachable;
		Valid = _valid;
	}
	#endregion
}

/// <summary>#17.3 tactical intent only. Does not write Transform or NavMeshAgent.</summary>
public readonly struct WoundSafetyIntent
{
	#region Public Fields
	public readonly bool MoveToSafety;
	public readonly bool HasDestination;
	public readonly bool DestinationChanged;
	public readonly Vector3 SafetyDesiredPosition;
	public readonly Vector3 SafetyDesiredFacing;
	public readonly ZoneExposureMode SafetyExposureMode;
	public readonly float CurrentProtection;
	public readonly float SelectedProtection;
	public readonly WoundSafetyRejectReason RejectReason;
	#endregion

	#region Constructors
	public WoundSafetyIntent(
		bool _moveToSafety,
		bool _hasDestination,
		bool _destinationChanged,
		Vector3 _safetyDesiredPosition,
		Vector3 _safetyDesiredFacing,
		ZoneExposureMode _safetyExposureMode,
		float _currentProtection,
		float _selectedProtection,
		WoundSafetyRejectReason _rejectReason)
	{
		MoveToSafety = _moveToSafety;
		HasDestination = _hasDestination;
		DestinationChanged = _destinationChanged;
		SafetyDesiredPosition = _safetyDesiredPosition;
		SafetyDesiredFacing = _safetyDesiredFacing;
		SafetyExposureMode = _safetyExposureMode;
		CurrentProtection = _currentProtection;
		SelectedProtection = _selectedProtection;
		RejectReason = _rejectReason;
	}
	#endregion

	#region Public Properties
	public static WoundSafetyIntent None => default;
	#endregion
}

/// <summary>
/// #17.3 Wound → safety movement intent.
/// Trigger is WoundState only. Does not own Navigation. Does not rewrite Fire / Target / RoE.
/// </summary>
public static class TacticalWoundSafetyContract
{
	#region Constants
	public const float HiddenProtection = 1f;
	public const float PeekProtection = 0.55f;
	public const float ExposedProtection = 0.12f;
	public const float SaferEpsilon = 0.05f;
	public const float DestinationEpsilonMeters = 0.25f;
	public const float MinReplanIntervalSeconds = 1.25f;
	private const float c_DestSqr = DestinationEpsilonMeters * DestinationEpsilonMeters;
	#endregion

	#region Nested
	private struct Slot
	{
		public TacticalWoundState Wound;
		public bool PendingReplan;
		public bool HasHeld;
		public bool Evaluated;
		public bool ReachedArmed;
		public bool InjuredNoted;
		public Vector3 HeldPosition;
		public Vector3 HeldFacing;
		public Vector3 PreviousHeld;
		public ZoneExposureMode HeldExposure;
		public float HeldProtection;
		public float LastEvalTime;
		public WoundSafetyRejectReason LastReject;
		public WoundSafetyIntent LastIntent;
	}
	#endregion

	#region Private Fields
	private static readonly Dictionary<EntityId, Slot> s_Slots = new Dictionary<EntityId, Slot>(32);
	private static readonly List<WoundSafetyCandidate> s_Pack = new List<WoundSafetyCandidate>(8);
	#endregion

	#region Public Methods
	public static void Clear()
	{
		s_Slots.Clear();
	}

	public static float ProtectionOf(ZoneExposureMode _exposure)
	{
		if (_exposure == ZoneExposureMode.Hidden)
			return HiddenProtection;
		if (_exposure == ZoneExposureMode.Peek)
			return PeekProtection;
		return ExposedProtection;
	}

	public static void NotifyWound(Component _actor, TacticalWoundState _previous, TacticalWoundState _next)
	{
		if (_actor == null || _previous == _next)
			return;
		EntityId id = RootId(_actor);
		s_Slots.TryGetValue(id, out Slot slot);
		slot.Wound = _next;
		if (_next == TacticalWoundState.Injured)
		{
			slot.PendingReplan = true;
			UnitDiagnosticCounters.AddPosition("WoundSafetyReplan");
		}
		else
		{
			slot.PendingReplan = false;
			slot.HasHeld = false;
			slot.Evaluated = false;
			slot.ReachedArmed = false;
			slot.LastIntent = default;
		}

		s_Slots[id] = slot;
	}

	public static void NotifyInvalid(Component _actor)
	{
		if (_actor == null)
			return;
		EntityId id = RootId(_actor);
		s_Slots.TryGetValue(id, out Slot slot);
		slot.PendingReplan = true;
		slot.HasHeld = false;
		s_Slots[id] = slot;
		UnitDiagnosticCounters.AddPosition("WoundSafetyReplan");
	}

	public static void ObserveRuntime(UnitAIController _controller, bool _reached)
	{
		if (_controller == null)
			return;
		TacticalWoundState wound = WoundOf(_controller);
		EntityId id = RootId(_controller);
		s_Slots.TryGetValue(id, out Slot slot);
		if (slot.Wound != wound)
		{
			NotifyWound(_controller, slot.Wound, wound);
			s_Slots.TryGetValue(id, out slot);
		}

		if (wound != TacticalWoundState.Injured)
			return;

		ZoneExposureMode current = CurrentExposure(_controller);
		if (slot.HasHeld && ProtectionOf(current) + SaferEpsilon < slot.HeldProtection)
		{
			slot.PendingReplan = true;
			s_Slots[id] = slot;
			UnitDiagnosticCounters.AddPosition("WoundSafetyReplan");
		}

		if (_reached && slot.HasHeld && !slot.ReachedArmed)
		{
			slot.ReachedArmed = true;
			slot.PendingReplan = true;
			s_Slots[id] = slot;
			UnitDiagnosticCounters.AddPosition("WoundSafetyReplan");
		}
	}

	public static bool ConsumePendingReplan(Component _actor)
	{
		if (_actor == null)
			return false;
		EntityId id = RootId(_actor);
		if (!s_Slots.TryGetValue(id, out Slot slot) || !slot.PendingReplan)
			return false;
		slot.PendingReplan = false;
		s_Slots[id] = slot;
		return true;
	}

	public static bool ShouldForceSolve(Component _actor)
	{
		if (_actor == null)
			return false;
		EntityId id = RootId(_actor);
		if (!s_Slots.TryGetValue(id, out Slot slot))
			return false;
		if (slot.PendingReplan)
			return true;
		return slot.Wound == TacticalWoundState.Injured && !slot.Evaluated;
	}

	public static WoundSafetyIntent Evaluate(
		Component _actor,
		TacticalWoundState _wound,
		Vector3 _currentPosition,
		ZoneExposureMode _currentExposure,
		IReadOnlyList<WoundSafetyCandidate> _candidates,
		float _now,
		bool _forceReplan)
	{
		UnitDiagnosticCounters.AddPosition("WoundSafetyEval");
		if (_actor == null)
			return Reject(false, WoundSafetyRejectReason.NoCandidate, ProtectionOf(_currentExposure), 0f);

		EntityId id = RootId(_actor);
		s_Slots.TryGetValue(id, out Slot slot);
		slot.Wound = _wound;
		slot.Evaluated = true;
		float currentProtection = ProtectionOf(_currentExposure);

		if (_wound == TacticalWoundState.NotInjured)
		{
			slot.HasHeld = false;
			slot.LastIntent = Reject(false, WoundSafetyRejectReason.NotInjured, currentProtection, 0f);
			s_Slots[id] = slot;
			return slot.LastIntent;
		}

		if (_wound == TacticalWoundState.Incapacitated)
		{
			slot.HasHeld = false;
			slot.LastIntent = Reject(false, WoundSafetyRejectReason.Incapacitated, currentProtection, 0f);
			s_Slots[id] = slot;
			return slot.LastIntent;
		}

		NoteInjuredUnit(ref slot);
		if (!_forceReplan &&
		    slot.HasHeld &&
		    _now - slot.LastEvalTime < MinReplanIntervalSeconds &&
		    slot.LastEvalTime > 0f)
		{
			slot.LastIntent = KeepHeld(slot, currentProtection, WoundSafetyRejectReason.Cooldown, false);
			s_Slots[id] = slot;
			UnitDiagnosticCounters.AddPosition("WoundSafetyRejected");
			return slot.LastIntent;
		}

		slot.LastEvalTime = _now;
		if (!TryPick(_currentPosition, currentProtection, _candidates, slot, out WoundSafetyCandidate best, out WoundSafetyRejectReason fail))
		{
			NoteReject(_actor, _wound, fail, currentProtection);
			slot.LastReject = fail;
			slot.LastIntent = slot.HasHeld
				? KeepHeld(slot, currentProtection, fail, false)
				: Reject(true, fail, currentProtection, 0f);
			s_Slots[id] = slot;
			return slot.LastIntent;
		}

		bool sameAsHeld = slot.HasHeld && SamePos(slot.HeldPosition, best.Position);
		bool alreadyThere = SamePos(_currentPosition, best.Position);
		if (alreadyThere && sameAsHeld)
		{
			slot.LastIntent = KeepHeld(slot, currentProtection, WoundSafetyRejectReason.AlreadyAtSafety, false);
			s_Slots[id] = slot;
			NoteReject(_actor, _wound, WoundSafetyRejectReason.AlreadyAtSafety, currentProtection);
			return slot.LastIntent;
		}

		if (slot.HasHeld && !sameAsHeld && SamePos(slot.PreviousHeld, best.Position))
		{
			UnitDiagnosticCounters.AddPosition("WoundSafetyOscillation");
			slot.LastIntent = KeepHeld(slot, currentProtection, WoundSafetyRejectReason.NotSafer, false);
			s_Slots[id] = slot;
			NoteReject(_actor, _wound, WoundSafetyRejectReason.NotSafer, currentProtection);
			return slot.LastIntent;
		}

		bool changed = !sameAsHeld;
		if (changed)
		{
			slot.PreviousHeld = slot.HeldPosition;
			slot.HeldPosition = best.Position;
			slot.HeldFacing = best.Facing;
			slot.HeldExposure = best.Exposure;
			slot.HeldProtection = ProtectionOf(best.Exposure);
			slot.HasHeld = true;
			slot.ReachedArmed = false;
			UnitDiagnosticCounters.AddPosition("WoundSafetyTargetChanged");
			UnitDiagnosticCounters.AddPosition("WoundSafetyMoveRequest");
			UnitDiagnosticCounters.AddPosition("WoundSafetySetDestination");
			UnitDiagnosticCounters.NoteWoundSafetyApplied();
			UnitDiagnosticLog.Write(
				_actor,
				UnitActionLog.WoundSafetySelect,
				"unit=" + UnitActionLog.Slot(_actor) +
				" woundState=" + _wound +
				" currentProtection=" + UnitActionLog.F2(currentProtection) +
				" selectedProtection=" + UnitActionLog.F2(slot.HeldProtection) +
				" selectedExposureMode=" + best.Exposure +
				" distance=" + UnitActionLog.F2(Vector3.Distance(_currentPosition, best.Position)) +
				" reason=Safer");
			UnitDiagnosticLog.Write(
				_actor,
				UnitActionLog.WoundSafetyMoveRequest,
				"unit=" + UnitActionLog.Slot(_actor) +
				" destination=" + UnitActionLog.Vec(best.Position) +
				" protection=" + UnitActionLog.F2(slot.HeldProtection));
		}

		slot.LastReject = WoundSafetyRejectReason.None;
		slot.LastIntent = new WoundSafetyIntent(
			true,
			true,
			changed,
			slot.HeldPosition,
			slot.HeldFacing,
			slot.HeldExposure,
			currentProtection,
			slot.HeldProtection,
			WoundSafetyRejectReason.None);
		s_Slots[id] = slot;
		return slot.LastIntent;
	}

	public static WoundSafetyZoneDecision DecideZoneSolve(
		Component _actor,
		TacticalWoundState _wound,
		Vector3 _currentPosition,
		ZoneExposureMode _currentExposure,
		IReadOnlyList<ZonePositionResult> _options,
		float _now,
		bool _forceReplan,
		out ZonePositionResult _selected)
	{
		_selected = ZonePositionResult.NoPosition(ZonePositionFailureReason.NoCandidatePosition);
		if (_wound != TacticalWoundState.Injured)
			return WoundSafetyZoneDecision.UseWeaponRanking;

		s_Pack.Clear();
		if (_options != null)
		{
			for (int i = 0; i < _options.Count; i++)
			{
				ZonePositionResult option = _options[i];
				bool valid = option.HasDesiredPosition && IsFinite(option.DesiredPosition);
				s_Pack.Add(new WoundSafetyCandidate(
					option.DesiredPosition,
					option.DesiredFacing,
					option.ExposureMode,
					valid,
					valid));
			}
		}

		WoundSafetyIntent intent = Evaluate(
			_actor, _wound, _currentPosition, _currentExposure, s_Pack, _now, _forceReplan);
		if (!intent.HasDestination)
			return WoundSafetyZoneDecision.HoldCurrent;
		_selected = ZonePositionResult.Success(
			intent.SafetyDesiredPosition,
			intent.SafetyDesiredFacing,
			intent.SafetyExposureMode);
		if (intent.DestinationChanged)
			return WoundSafetyZoneDecision.CommitSafetyTarget;
		return WoundSafetyZoneDecision.HoldCurrent;
	}
	#endregion

	#region Private Methods
	private static TacticalWoundState WoundOf(Component _actor)
	{
		if (_actor == null)
			return TacticalWoundState.NotInjured;
		_actor.TryGetComponent(out UnitHealth health);
		_actor.TryGetComponent(out UnitConsciousness consciousness);
		return TacticalWoundContract.StateFrom(health, UnitLifeStateMath.Resolve(health, consciousness));
	}

	private static ZoneExposureMode CurrentExposure(UnitAIController _controller)
	{
		if (_controller != null && _controller.HasReadyZoneTacticalDestination)
			return _controller.ZoneTacticalDestination.ExposureMode;
		return ZoneExposureMode.Exposed;
	}

	private static bool TryPick(
		Vector3 _currentPosition,
		float _currentProtection,
		IReadOnlyList<WoundSafetyCandidate> _candidates,
		Slot _slot,
		out WoundSafetyCandidate _best,
		out WoundSafetyRejectReason _fail)
	{
		_best = default;
		_fail = WoundSafetyRejectReason.NoCandidate;
		if (_candidates == null || _candidates.Count == 0)
			return false;

		bool anyInvalid = false;
		bool anyUnreachable = false;
		int bestIndex = -1;
		float bestProtection = -1f;
		float bestDist = float.MaxValue;
		for (int i = 0; i < _candidates.Count; i++)
		{
			WoundSafetyCandidate candidate = _candidates[i];
			if (!candidate.Valid || !IsFinite(candidate.Position))
			{
				anyInvalid = true;
				continue;
			}

			if (!candidate.Reachable)
			{
				anyUnreachable = true;
				continue;
			}

			float protection = ProtectionOf(candidate.Exposure);
			float dist = (_currentPosition - candidate.Position).sqrMagnitude;
			if (protection > bestProtection + 0.0001f ||
			    (Mathf.Abs(protection - bestProtection) <= 0.0001f && dist < bestDist))
			{
				bestProtection = protection;
				bestDist = dist;
				bestIndex = i;
			}
		}

		if (bestIndex < 0)
		{
			_fail = anyUnreachable
				? WoundSafetyRejectReason.Unreachable
				: anyInvalid
					? WoundSafetyRejectReason.InvalidPosition
					: WoundSafetyRejectReason.NoCandidate;
			return false;
		}

		WoundSafetyCandidate ranked = _candidates[bestIndex];
		if (_slot.HasHeld && ProtectionOf(_slot.HeldExposure) + 0.0001f >= bestProtection)
		{
			bool heldStillValid = false;
			for (int i = 0; i < _candidates.Count; i++)
			{
				WoundSafetyCandidate candidate = _candidates[i];
				if (!candidate.Valid || !candidate.Reachable)
					continue;
				if (!SamePos(candidate.Position, _slot.HeldPosition))
					continue;
				if (ProtectionOf(candidate.Exposure) + 0.0001f < ProtectionOf(_slot.HeldExposure))
					continue;
				heldStillValid = true;
				ranked = new WoundSafetyCandidate(
					_slot.HeldPosition,
					_slot.HeldFacing.sqrMagnitude > 0.0001f ? _slot.HeldFacing : candidate.Facing,
					_slot.HeldExposure,
					true,
					true);
				bestProtection = ProtectionOf(ranked.Exposure);
				break;
			}

			if (!heldStillValid && bestProtection + 0.0001f <= ProtectionOf(_slot.HeldExposure))
			{
				_fail = WoundSafetyRejectReason.NotSafer;
				return false;
			}
		}

		if (bestProtection < _currentProtection + SaferEpsilon &&
		    (!_slot.HasHeld || !SamePos(_slot.HeldPosition, ranked.Position)))
		{
			_fail = WoundSafetyRejectReason.NotSafer;
			return false;
		}

		_best = ranked;
		_fail = WoundSafetyRejectReason.None;
		return true;
	}

	private static WoundSafetyIntent Reject(
		bool _moveToSafety,
		WoundSafetyRejectReason _reason,
		float _currentProtection,
		float _selectedProtection)
	{
		UnitDiagnosticCounters.AddPosition("WoundSafetyRejected");
		if (_reason == WoundSafetyRejectReason.InvalidPosition)
			UnitDiagnosticCounters.AddPosition("WoundSafetyInvalid");
		return new WoundSafetyIntent(
			_moveToSafety,
			false,
			false,
			Vector3.zero,
			Vector3.zero,
			ZoneExposureMode.None,
			_currentProtection,
			_selectedProtection,
			_reason);
	}

	private static WoundSafetyIntent KeepHeld(
		Slot _slot,
		float _currentProtection,
		WoundSafetyRejectReason _reason,
		bool _changed)
	{
		if (_reason != WoundSafetyRejectReason.None && _reason != WoundSafetyRejectReason.Cooldown)
			UnitDiagnosticCounters.AddPosition("WoundSafetyRejected");
		else if (_reason == WoundSafetyRejectReason.Cooldown)
			UnitDiagnosticCounters.AddPosition("WoundSafetyRejected");
		return new WoundSafetyIntent(
			true,
			_slot.HasHeld,
			_changed,
			_slot.HeldPosition,
			_slot.HeldFacing,
			_slot.HeldExposure,
			_currentProtection,
			_slot.HeldProtection,
			_reason);
	}

	private static void NoteReject(
		Component _actor,
		TacticalWoundState _wound,
		WoundSafetyRejectReason _reason,
		float _currentProtection)
	{
		if (_reason == WoundSafetyRejectReason.Cooldown)
			return;
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.WoundSafetyReject,
			"unit=" + UnitActionLog.Slot(_actor) +
			" woundState=" + _wound +
			" currentProtection=" + UnitActionLog.F2(_currentProtection) +
			" reason=" + _reason);
	}

	private static void NoteInjuredUnit(ref Slot _slot)
	{
		if (_slot.InjuredNoted)
			return;
		_slot.InjuredNoted = true;
		UnitDiagnosticCounters.AddPosition("WoundSafetyInjuredUnits");
		UnitDiagnosticCounters.AddPosition("WoundSafetyResponses");
		UnitDiagnosticCounters.NoteWoundSafetyApplied();
	}

	private static bool SamePos(Vector3 _a, Vector3 _b)
	{
		return (_a - _b).sqrMagnitude <= c_DestSqr;
	}

	private static bool IsFinite(Vector3 _value)
	{
		return !(float.IsNaN(_value.x) || float.IsNaN(_value.y) || float.IsNaN(_value.z) ||
		         float.IsInfinity(_value.x) || float.IsInfinity(_value.y) || float.IsInfinity(_value.z));
	}

	private static EntityId RootId(Component _actor)
	{
		return _actor != null ? _actor.transform.root.GetEntityId() : default;
	}
	#endregion
}
