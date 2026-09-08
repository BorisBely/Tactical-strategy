/// <summary>Diagnostic reason for TARGET_SELECT. Does not change TargetSwitchMath.</summary>
public enum DiagnosticTargetReason
{
	Keep = 0,
	SwitchHigherScore = 1,
	SwitchInvalidCurrent = 2,
	LoFSuppressed = 3,
	InitialSelect = 4,
	Mismatch = 5,
	Cleared = 6,
	Hold = 7
}

/// <summary>TARGET_CLEAR payload. TargetA → none must name why.</summary>
public struct DiagnosticTargetClearContext
{
	public string Unit;
	public string DecisionId;
	public string EngagementId;
	public string OldTarget;
	public string Reason;
	public float OldScore;
	public bool VisibleNow;
	public bool AimPointValid;
	public bool Los;
	public string BlockerEntity;
	public string BlockerId;
	public string BlockerTeam;
	public string BlockerRelationship;
	public float BlockerDistance;
	public string BlockerCollider;
	public string BlockerLayer;
	public bool TargetBehindBlocker;
	public float BlockerThickness;
	public string ClearClass;
	public int ConsecutiveSuppressedTicks;
	public float LofSuppressedDuration;
	public bool SelfHitCandidate;
	public bool SelfHitIgnored;
}

/// <summary>AI.EngageTarget vs Combat.SelectedTarget. Observed, never merged.</summary>
public struct DiagnosticTargetRelationContext
{
	public string AiTarget;
	public string CombatTarget;
	public bool Same;
	public string DecisionId;
}

/// <summary>One TARGET_SELECT / TARGET_SWITCH diagnostic record.</summary>
public struct DiagnosticTargetSelectContext
{
	public string OldTarget;
	public string NewTarget;
	public float OldScore;
	public float NewScore;
	public float SwitchThreshold;
	public string AiEngageTarget;
	public string CombatSelectedTarget;
	public bool VisibleNow;
	public bool OldVisible;
	public bool OldLof;
	public bool NewLof;
	public bool AimPointValid;
	public bool Los;
	public bool LofSuppressed;
	public PerceivedRelationship Relationship;
	public PerceivedIdentity Identity;
	public bool CurrentValid;
	public bool Switched;
	public TargetSwitchReason SwitchReason;
	public bool Mismatch;
}

/// <summary>#12 hysteresis + mismatch + LoF labels. Frozen switch math is not retuned.</summary>
public static class UnitDiagnosticTarget
{
	#region Public Methods
	public static DiagnosticTargetReason ClassifyScores(
		float _currentScore,
		float _newScore,
		float _threshold,
		bool _currentValid,
		bool _lofSuppressed)
	{
		if (_lofSuppressed)
			return DiagnosticTargetReason.LoFSuppressed;
		if (!_currentValid)
			return DiagnosticTargetReason.SwitchInvalidCurrent;

		float threshold = UnityEngine.Mathf.Max(0f, _threshold);
		if (_newScore > _currentScore + threshold)
			return DiagnosticTargetReason.SwitchHigherScore;
		return DiagnosticTargetReason.Keep;
	}

	public static DiagnosticTargetReason Classify(in DiagnosticTargetSelectContext _context)
	{
		if (_context.LofSuppressed && !_context.Switched &&
		    !IsNone(_context.OldTarget) && _context.OldTarget == _context.NewTarget)
			return DiagnosticTargetReason.Hold;
		if (_context.LofSuppressed)
			return DiagnosticTargetReason.LoFSuppressed;
		if (_context.Mismatch)
			return DiagnosticTargetReason.Mismatch;

		bool oldNone = IsNone(_context.OldTarget);
		bool newNone = IsNone(_context.NewTarget);
		if (newNone && !oldNone)
			return DiagnosticTargetReason.Cleared;
		if (oldNone && !newNone)
			return DiagnosticTargetReason.InitialSelect;
		if (!_context.CurrentValid && !newNone)
			return DiagnosticTargetReason.SwitchInvalidCurrent;
		if (!_context.Switched)
			return ClassifyScores(
				_context.OldScore,
				_context.NewScore,
				_context.SwitchThreshold,
				true,
				false);

		return ClassifyScores(
			_context.OldScore,
			_context.NewScore,
			_context.SwitchThreshold,
			_context.CurrentValid,
			false);
	}

	public static DiagnosticTargetReason Classify(in TargetSelectionResult _result)
	{
		switch (_result.Decision)
		{
			case TargetSelectionDecision.Keep:
				if (_result.SwitchReason == TargetSwitchReason.LoFHold ||
				    _result.SwitchReason == TargetSwitchReason.PingPongHold)
					return DiagnosticTargetReason.Hold;
				return DiagnosticTargetReason.Keep;
			case TargetSelectionDecision.Clear:
				return DiagnosticTargetReason.Cleared;
			case TargetSelectionDecision.Switch:
				if (_result.SwitchReason == TargetSwitchReason.InitialSelect)
					return DiagnosticTargetReason.InitialSelect;
				if (_result.SwitchReason == TargetSwitchReason.LostCurrent)
					return DiagnosticTargetReason.SwitchInvalidCurrent;
				if (_result.SwitchReason == TargetSwitchReason.HigherScore)
					return DiagnosticTargetReason.SwitchHigherScore;
				return DiagnosticTargetReason.SwitchInvalidCurrent;
			default:
				return DiagnosticTargetReason.Cleared;
		}
	}

	public static string Format(in DiagnosticTargetSelectContext _context, DiagnosticTargetReason _reason)
	{
		float delta = _context.NewScore - _context.OldScore;
		string reason = ReasonLabel(_reason);
		return "oldTarget=" + OrNone(_context.OldTarget) +
		       " newTarget=" + OrNone(_context.NewTarget) +
		       " oldScore=" + UnitActionLog.F2(_context.OldScore) +
		       " newScore=" + UnitActionLog.F2(_context.NewScore) +
		       " scoreDelta=" + UnitActionLog.F2(delta) +
		       " switchThreshold=" + UnitActionLog.F2(_context.SwitchThreshold) +
		       " aiEngageTarget=" + OrNone(_context.AiEngageTarget) +
		       " combatSelectedTarget=" + OrNone(_context.CombatSelectedTarget) +
		       " visibleNow=" + (_context.VisibleNow ? "1" : "0") +
		       " aimPointValid=" + (_context.AimPointValid ? "1" : "0") +
		       " los=" + (_context.Los ? "1" : "0") +
		       " lofSuppressed=" + (_context.LofSuppressed ? "1" : "0") +
		       " relationship=" + _context.Relationship +
		       " identity=" + _context.Identity +
		       " mismatch=" + (_context.Mismatch ? "1" : "0") +
		       " switched=" + (_context.Switched ? "1" : "0") +
		       " switchReason=" + _context.SwitchReason +
		       " oldVisible=" + (_context.OldVisible ? "1" : "0") +
		       " newVisible=" + (_context.VisibleNow ? "1" : "0") +
		       " oldLoF=" + (_context.OldLof ? "1" : "0") +
		       " newLoF=" + (_context.NewLof ? "1" : "0") +
		       " reason=" + reason;
	}

	public static string ReasonLabel(DiagnosticTargetReason _reason)
	{
		switch (_reason)
		{
			case DiagnosticTargetReason.LoFSuppressed:
				return "LoFSuppressed";
			case DiagnosticTargetReason.Mismatch:
				return "AI_TARGET_COMBAT_TARGET_MISMATCH";
			case DiagnosticTargetReason.SwitchHigherScore:
				return "HigherScore";
			case DiagnosticTargetReason.SwitchInvalidCurrent:
				return "InvalidCurrent";
			case DiagnosticTargetReason.Keep:
				return "KEEP";
			case DiagnosticTargetReason.Hold:
				return "LoFSuppressed";
			case DiagnosticTargetReason.InitialSelect:
				return "InitialSelect";
			case DiagnosticTargetReason.Cleared:
				return "Clear";
			default:
				return _reason.ToString();
		}
	}

	public static string FormatClear(in DiagnosticTargetClearContext _context)
	{
		return "unit=" + OrNone(_context.Unit) +
		       " decision=" + (string.IsNullOrEmpty(_context.DecisionId) ? "none" : _context.DecisionId) +
		       " engagement=" + (string.IsNullOrEmpty(_context.EngagementId) ? "none" : _context.EngagementId) +
		       " oldTarget=" + OrNone(_context.OldTarget) +
		       " reason=" + (string.IsNullOrEmpty(_context.Reason) ? "none" : _context.Reason) +
		       " oldScore=" + TargetSelectionResultMath.FormatScore(_context.OldScore) +
		       " visibleNow=" + (_context.VisibleNow ? "1" : "0") +
		       " aimPointValid=" + (_context.AimPointValid ? "1" : "0") +
		       " los=" + (_context.Los ? "1" : "0") +
		       FormatClearLof(in _context);
	}

	private static string FormatClearLof(in DiagnosticTargetClearContext _context)
	{
		if (_context.Reason != "LoFSuppressed" && string.IsNullOrEmpty(_context.ClearClass))
			return string.Empty;
		return " blockerEntity=" + OrNone(_context.BlockerEntity) +
		       " blockerId=" + OrNone(_context.BlockerId) +
		       " blockerTeam=" + OrNone(_context.BlockerTeam) +
		       " blockerRelationship=" + OrNone(_context.BlockerRelationship) +
		       " blockerDistance=" + UnitActionLog.F2(_context.BlockerDistance) +
		       " blockerCollider=" + OrNone(_context.BlockerCollider) +
		       " blockerLayer=" + OrNone(_context.BlockerLayer) +
		       " targetBehindBlocker=" + (_context.TargetBehindBlocker ? "1" : "0") +
		       " blockerThickness=" + UnitActionLog.F2(_context.BlockerThickness) +
		       " clearClass=" + OrNone(_context.ClearClass) +
		       " consecutiveSuppressedTicks=" + _context.ConsecutiveSuppressedTicks +
		       " lofSuppressedDuration=" + UnitActionLog.F3(_context.LofSuppressedDuration) +
		       " selfHitCandidate=" + (_context.SelfHitCandidate ? "1" : "0") +
		       " selfHitIgnored=" + (_context.SelfHitIgnored ? "1" : "0");
	}

	public static string FormatRelation(in DiagnosticTargetRelationContext _context)
	{
		return "aiTarget=" + OrNone(_context.AiTarget) +
		       " combatTarget=" + OrNone(_context.CombatTarget) +
		       " same=" + (_context.Same ? "1" : "0") +
		       " decision=" + (string.IsNullOrEmpty(_context.DecisionId) ? "none" : _context.DecisionId);
	}

	public static bool ClearPayloadIsLegal(string _payload)
	{
		if (string.IsNullOrEmpty(_payload))
			return false;
		if (_payload.IndexOf("reason=KEEP", System.StringComparison.Ordinal) >= 0)
			return false;
		if (_payload.IndexOf("reason=HigherScore", System.StringComparison.Ordinal) >= 0)
			return false;
		if (_payload.IndexOf("oldTarget=", System.StringComparison.Ordinal) < 0)
			return false;
		return _payload.IndexOf("reason=", System.StringComparison.Ordinal) >= 0;
	}

	public static void Emit(UnityEngine.Component _actor, in DiagnosticTargetSelectContext _context)
	{
		DiagnosticTargetReason reason = Classify(in _context);
		if (reason == DiagnosticTargetReason.Keep && IsNone(_context.NewTarget))
			reason = DiagnosticTargetReason.Cleared;

		string payload = Format(in _context, reason);
		UnitDiagnosticLog.Write(_actor, UnitActionLog.TargetSelect, payload);
		UnitDiagnosticCounters.AddTarget("selections");
		if (reason == DiagnosticTargetReason.Keep || reason == DiagnosticTargetReason.Hold)
			UnitDiagnosticCounters.AddTarget("Keep");
		else if (reason == DiagnosticTargetReason.Cleared)
			UnitDiagnosticCounters.AddTarget("Clear");
		else
			UnitDiagnosticCounters.AddTarget("Switch");

		if (reason == DiagnosticTargetReason.Hold)
			UnitDiagnosticCounters.AddTarget("Hold");

		if (_context.Switched && reason != DiagnosticTargetReason.Cleared && reason != DiagnosticTargetReason.Keep &&
		    reason != DiagnosticTargetReason.Hold)
		{
			UnitDiagnosticLog.Write(_actor, UnitActionLog.TargetSwitch, payload);
			UnitDiagnosticCounters.AddTarget("switches");
			if (_context.SwitchReason == TargetSwitchReason.InitialSelect &&
			    TargetPersistenceMath.ShouldCountInitialSelectInvisible(_context.VisibleNow))
				UnitDiagnosticCounters.AddTarget("InitialSelectInvisible");
			if (_context.SwitchReason == TargetSwitchReason.InitialSelect &&
			    TargetPersistenceMath.ShouldCountInitialSelectInvisibleWhileCurrent(
				    !IsNone(_context.OldTarget),
				    _context.VisibleNow))
				UnitDiagnosticCounters.AddTarget("InitialSelectInvisibleWhileCurrent");
		}

		if (_context.Mismatch)
			UnitDiagnosticCounters.AddTarget("AICombatMismatch");
	}

	public static void EmitHold(UnityEngine.Component _actor, in DiagnosticTargetSelectContext _context)
	{
		string payload = Format(in _context, DiagnosticTargetReason.Hold);
		UnitDiagnosticLog.Write(_actor, UnitActionLog.TargetHold, payload);
		UnitDiagnosticCounters.AddTarget("Hold");
		if (_context.SwitchReason == TargetSwitchReason.LoFHold)
			UnitDiagnosticCounters.AddTarget("LoFSuppressedHold");
		if (_context.SwitchReason == TargetSwitchReason.PingPongHold)
			UnitDiagnosticCounters.AddTarget("TargetPingPong");
	}

	public static void EmitClear(UnityEngine.Component _actor, in DiagnosticTargetClearContext _context)
	{
		string payload = FormatClear(in _context);
		UnitDiagnosticLog.Write(_actor, UnitActionLog.TargetClear, payload);
		UnitDiagnosticCounters.AddTarget("Clear");
		UnitDiagnosticCounters.AddTarget("selections");
	}

	public static void EmitRelation(UnityEngine.Component _actor, in DiagnosticTargetRelationContext _context)
	{
		UnitDiagnosticLog.Write(_actor, UnitActionLog.TargetRelation, FormatRelation(in _context));
	}

	private static bool IsNone(string _value)
	{
		return string.IsNullOrEmpty(_value) || _value == "none";
	}

	private static string OrNone(string _value)
	{
		return IsNone(_value) ? "none" : _value;
	}
	#endregion
}
