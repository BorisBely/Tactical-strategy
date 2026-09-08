/// <summary>
/// Unified shot-attempt gate reasons. Diagnostic overlay — does not change FireController.
/// </summary>
public enum DiagnosticShotGateResult
{
	Fire = 0,
	NoContact = 1,
	UnknownNotAllowed = 2,
	NoLOS = 3,
	NotAimed = 4,
	HighReady = 5,
	FriendlyBlock = 6,
	NoVisibleTarget = 7
}

/// <summary>Fake or live shot context for <see cref="UnitDiagnosticShotAttempt"/>.</summary>
public struct DiagnosticShotAttemptContext
{
	public string Target;
	public int TargetVersion;
	public PerceivedIdentity Identity;
	public PerceivedRelationship Relationship;
	public bool VisibleNow;
	public bool AimPointValid;
	public float AimPointAge;
	public bool Los;
	public bool Lof;
	public bool FriendlyBlock;
	public float Distance;
	public string Weapon;
	public string WeaponClass;
	public float ResolvedRange;
	public float WorkingRange;
	public ReadinessState Readiness;
	public string WeaponPose;
	public float AimProgress;
	public float DisciplineNeedAim;
	public EngagementDecision G6State;
	public float BarrelAngle;
	public float BarrelTolerance;
	public DiagnosticShotGateResult GateResult;
	public string GateReason;
	public string Result;
	public string HitEntity;
	public bool HitTarget;
	public bool HitWorld;
	public string HitBodyZone;
	public bool HasContact;
}

/// <summary>
/// One SHOT_ATTEMPT record per attempt, including denied fire.
/// </summary>
public static class UnitDiagnosticShotAttempt
{
	#region Public Methods
	public static DiagnosticShotGateResult Resolve(in DiagnosticShotAttemptContext _context)
	{
		if (!_context.HasContact)
			return DiagnosticShotGateResult.NoContact;
		if (_context.Relationship == PerceivedRelationship.Unknown)
			return DiagnosticShotGateResult.UnknownNotAllowed;
		if (_context.FriendlyBlock)
			return DiagnosticShotGateResult.FriendlyBlock;
		if (!_context.Los || !_context.AimPointValid)
			return DiagnosticShotGateResult.NoLOS;
		if (_context.Readiness == ReadinessState.HighReady ||
		    _context.WeaponPose == WeaponPoseState.HighReady.ToString())
			return DiagnosticShotGateResult.HighReady;
		if (_context.AimProgress + 0.0001f < _context.DisciplineNeedAim)
			return DiagnosticShotGateResult.NotAimed;
		return DiagnosticShotGateResult.Fire;
	}

	public static string Format(in DiagnosticShotAttemptContext _context)
	{
		DiagnosticShotGateResult gate = _context.GateResult;
		return "target=" + (string.IsNullOrEmpty(_context.Target) ? "none" : _context.Target) +
		       " targetVersion=" + _context.TargetVersion +
		       " identity=" + _context.Identity +
		       " relationship=" + _context.Relationship +
		       " visibleNow=" + (_context.VisibleNow ? "1" : "0") +
		       " aimPointValid=" + (_context.AimPointValid ? "1" : "0") +
		       " aimPointAge=" + UnitActionLog.F2(_context.AimPointAge) +
		       " los=" + (_context.Los ? "1" : "0") +
		       " lof=" + (_context.Lof ? "1" : "0") +
		       " friendlyBlock=" + (_context.FriendlyBlock ? "1" : "0") +
		       " distance=" + UnitActionLog.F1(_context.Distance) +
		       " weapon=" + (string.IsNullOrEmpty(_context.Weapon) ? "none" : _context.Weapon) +
		       " weaponClass=" + (string.IsNullOrEmpty(_context.WeaponClass) ? "?" : _context.WeaponClass) +
		       " resolvedRange=" + UnitActionLog.F1(_context.ResolvedRange) +
		       " workingRange=" + UnitActionLog.F1(_context.WorkingRange) +
		       " readiness=" + _context.Readiness +
		       " weaponPose=" + (string.IsNullOrEmpty(_context.WeaponPose) ? "?" : _context.WeaponPose) +
		       " aimProgress=" + UnitActionLog.F2(_context.AimProgress) +
		       " disciplineNeedAim=" + UnitActionLog.F2(_context.DisciplineNeedAim) +
		       " g6State=" + _context.G6State +
		       " barrelAngle=" + UnitActionLog.F1(_context.BarrelAngle) +
		       " barrelTolerance=" + UnitActionLog.F1(_context.BarrelTolerance) +
		       " gateResult=" + gate +
		       " gateReason=" + (string.IsNullOrEmpty(_context.GateReason) ? gate.ToString() : _context.GateReason) +
		       " result=" + (string.IsNullOrEmpty(_context.Result) ? gate.ToString() : _context.Result) +
		       " hitEntity=" + (string.IsNullOrEmpty(_context.HitEntity) ? "none" : _context.HitEntity) +
		       " hitTarget=" + (_context.HitTarget ? "1" : "0") +
		       " hitWorld=" + (_context.HitWorld ? "1" : "0") +
		       " hitBodyZone=" + (string.IsNullOrEmpty(_context.HitBodyZone) ? "none" : _context.HitBodyZone);
	}

	public static void Emit(UnityEngine.Component _actor, in DiagnosticShotAttemptContext _context)
	{
		string payload = Format(in _context);
		UnitDiagnosticLog.Write(_actor, UnitActionLog.ShotAttempt, payload);
		UnitDiagnosticCounters.AddShot("attempts");
		CountGate(in _context);
		if (_context.GateResult == DiagnosticShotGateResult.Fire)
		{
			UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
			if (trace != null)
				trace.NoteFirstFire();
			UnityEngine.Transform enemy = null;
			if (_actor != null && _actor.TryGetComponent(out TargetSelector selector))
				enemy = selector.SelectedTarget;
			UnitDiagnosticCombatRange.NoteFromActor(_actor, DiagnosticCombatRangeKind.GateValid, enemy);
			UnitDiagnosticCombatRange.NoteFromActor(_actor, DiagnosticCombatRangeKind.Shot, enemy);
		}
	}

	public static DiagnosticShotGateResult MapWeaponResult(WeaponShotAttemptResult _result)
	{
		switch (_result)
		{
			case WeaponShotAttemptResult.Success:
				return DiagnosticShotGateResult.Fire;
			case WeaponShotAttemptResult.LineOfFireBlocked:
				return DiagnosticShotGateResult.FriendlyBlock;
			case WeaponShotAttemptResult.NoVisibleTarget:
				return DiagnosticShotGateResult.NoContact;
			case WeaponShotAttemptResult.NotAimed:
			case WeaponShotAttemptResult.NotAimedProgress:
				return DiagnosticShotGateResult.NotAimed;
			case WeaponShotAttemptResult.NoWeapon:
				return DiagnosticShotGateResult.NoContact;
			default:
				return DiagnosticShotGateResult.NotAimed;
		}
	}

	public static DiagnosticShotGateResult MapWeaponResult(
		WeaponShotAttemptResult _result,
		in FireDecisionContext _context)
	{
		if (_result == WeaponShotAttemptResult.Success)
			return DiagnosticShotGateResult.Fire;
		if (_result == WeaponShotAttemptResult.LineOfFireBlocked)
			return DiagnosticShotGateResult.FriendlyBlock;
		if (_result == WeaponShotAttemptResult.NotAimed ||
		    _result == WeaponShotAttemptResult.NotAimedProgress)
			return DiagnosticShotGateResult.NotAimed;

		if (_result == WeaponShotAttemptResult.NoVisibleTarget)
		{
			FireContactReject presence = FireContactConsistencyMath.ClassifyPresence(in _context);
			switch (presence)
			{
				case FireContactReject.NoContact:
					return DiagnosticShotGateResult.NoContact;
				case FireContactReject.NoVisibleTarget:
					return DiagnosticShotGateResult.NoVisibleTarget;
				case FireContactReject.NoLos:
					return DiagnosticShotGateResult.NoLOS;
				default:
					if (FireContactConsistencyMath.IsNoContactForbidden(in _context))
						return DiagnosticShotGateResult.NotAimed;
					return DiagnosticShotGateResult.NoContact;
			}
		}

		if (_result == WeaponShotAttemptResult.NoWeapon)
			return MapWeaponResult(_result);

		DiagnosticShotGateResult mapped = MapWeaponResult(_result);
		if (_result == WeaponShotAttemptResult.NoVisibleTarget &&
		    FireContactConsistencyMath.IsNoContactForbidden(in _context) &&
		    (mapped == DiagnosticShotGateResult.NoContact ||
		     mapped == DiagnosticShotGateResult.NoVisibleTarget))
			return DiagnosticShotGateResult.NotAimed;
		return mapped;
	}

	/// <summary>
	/// vis1+NoVisibleTarget is a contract violation. visibleNow=0 + NoVisibleTarget is expected G6 refusal.
	/// Raw <c>NoVisibleTarget</c> stays diagnostic telemetry and is not the freeze gate.
	/// </summary>
	public static bool IsInvalidNoVisibleTarget(bool _visibleNow, DiagnosticShotGateResult _gate)
	{
		return _visibleNow && _gate == DiagnosticShotGateResult.NoVisibleTarget;
	}

	public static bool IsExpectedNoVisibleTarget(bool _visibleNow, DiagnosticShotGateResult _gate)
	{
		return !_visibleNow && _gate == DiagnosticShotGateResult.NoVisibleTarget;
	}

	private static void CountGate(in DiagnosticShotAttemptContext _context)
	{
		CountGate(_context.GateResult);
		if (IsInvalidNoVisibleTarget(_context.VisibleNow, _context.GateResult))
			UnitDiagnosticCounters.AddGate("InvalidNoVisibleTarget");
		else if (IsExpectedNoVisibleTarget(_context.VisibleNow, _context.GateResult))
			UnitDiagnosticCounters.AddGate("ExpectedNoVisibleTarget");
	}

	private static void CountGate(DiagnosticShotGateResult _gate)
	{
		switch (_gate)
		{
			case DiagnosticShotGateResult.Fire:
				UnitDiagnosticCounters.AddGate("Success");
				break;
			case DiagnosticShotGateResult.NotAimed:
				UnitDiagnosticCounters.AddGate("NotAimed");
				break;
			case DiagnosticShotGateResult.NoContact:
				UnitDiagnosticCounters.AddGate("NoVisibleTarget");
				break;
			case DiagnosticShotGateResult.NoVisibleTarget:
				UnitDiagnosticCounters.AddGate("NoVisibleTarget");
				break;
			case DiagnosticShotGateResult.FriendlyBlock:
				UnitDiagnosticCounters.AddGate("FriendlyBlock");
				break;
			case DiagnosticShotGateResult.UnknownNotAllowed:
				UnitDiagnosticCounters.AddRoe("UnknownNotAllowed");
				UnitDiagnosticCounters.AddGate("NoVisibleTarget");
				break;
			default:
				break;
		}
	}
	#endregion
}
