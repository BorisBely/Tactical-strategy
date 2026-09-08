using UnityEngine;

/// <summary>D-15 LOF_CHECK / LOF_STATE. Does not change SELECT retention or G6.</summary>
public static class UnitDiagnosticLineOfFire
{
	#region Public Methods
	public static string FormatCheck(
		in LineOfFireCheck _check,
		in LineOfFireStateSnapshot _state,
		string _unit,
		string _decisionId,
		string _engagementId,
		string _target)
	{
		return "unit=" + OrNone(_unit) +
		       " decision=" + OrNone(_decisionId) +
		       " engagement=" + OrNone(_engagementId) +
		       " target=" + OrNone(_target) +
		       " targetPosition=" + UnitActionLog.Vec(_check.TargetPosition) +
		       " aimPoint=" + UnitActionLog.Vec(_check.AimPoint) +
		       " shooterPosition=" + UnitActionLog.Vec(_check.ShooterPosition) +
		       " barrelPosition=" + UnitActionLog.Vec(_check.BarrelPosition) +
		       " fireDirection=" + UnitActionLog.Vec(_check.FireDirection) +
		       " fireDistance=" + UnitActionLog.F2(_check.FireDistance) +
		       " blockerPresent=" + (_check.BlockerPresent ? "1" : "0") +
		       " blockerEntity=" + BlockerSlot(_check.BlockerEntity) +
		       " blockerId=" + OrNone(_check.BlockerId) +
		       " blockerTeam=" + FormatTeam(_check.BlockerTeam) +
		       " blockerRelationship=" + _check.BlockerRelationship +
		       " blockerDistance=" + UnitActionLog.F2(_check.BlockerDistance) +
		       " blockerCollider=" + OrNone(_check.BlockerCollider) +
		       " blockerLayer=" + OrNone(_check.BlockerLayerName) +
		       " targetBehindBlocker=" + (_check.TargetBehindBlocker ? "1" : "0") +
		       " blockerThickness=" + UnitActionLog.F2(_check.BlockerThickness) +
		       " selfHitCandidate=" + (_check.SelfHitCandidate ? "1" : "0") +
		       " selfHitIgnored=" + (_check.SelfHitIgnored ? "1" : "0") +
		       " ignoredWorldHit=" + (_check.IgnoredWorldHit ? "1" : "0") +
		       " blockerClass=" + _check.BlockerClass +
		       " clearClass=" + _check.ClearClass +
		       " layerMask=" + _check.LayerMaskValue +
		       " usedConfiguredMask=" + (_check.UsedConfiguredMask ? "1" : "0") +
		       " result=" + _check.Result +
		       " reason=" + OrNone(_check.Reason) +
		       " lofState=" + _state.State +
		       " consecutiveSuppressedTicks=" + _state.ConsecutiveSuppressedTicks +
		       " lofSuppressedDuration=" + UnitActionLog.F3(_state.LofSuppressedDuration) +
		       " firstSuppressedAt=" + FormatTime(_state.FirstSuppressedAt) +
		       " lastClearAt=" + FormatTime(_state.LastClearAt);
	}

	public static string FormatState(in LineOfFireStateSnapshot _state, in LineOfFireCheck _check, string _target)
	{
		return "state=" + _state.State +
		       " target=" + OrNone(_target) +
		       " consecutiveSuppressedTicks=" + _state.ConsecutiveSuppressedTicks +
		       " lofSuppressedDuration=" + UnitActionLog.F3(_state.LofSuppressedDuration) +
		       " firstSuppressedAt=" + FormatTime(_state.FirstSuppressedAt) +
		       " lastClearAt=" + FormatTime(_state.LastClearAt) +
		       " blockerClass=" + _check.BlockerClass +
		       " result=" + _check.Result;
	}

	public static bool CheckPayloadIsExplainable(string _payload)
	{
		if (string.IsNullOrEmpty(_payload))
			return false;
		return Contains(_payload, "blockerEntity=") &&
		       Contains(_payload, "blockerRelationship=") &&
		       Contains(_payload, "blockerDistance=") &&
		       Contains(_payload, "blockerLayer=") &&
		       Contains(_payload, "targetBehindBlocker=") &&
		       Contains(_payload, "selfHitCandidate=") &&
		       Contains(_payload, "result=") &&
		       Contains(_payload, "reason=");
	}

	public static void EmitCheck(
		Component _actor,
		in LineOfFireCheck _check,
		in LineOfFireStateSnapshot _state,
		string _target)
	{
		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
		string payload = FormatCheck(
			in _check,
			in _state,
			_actor != null ? UnitActionLog.Slot(_actor) : "none",
			trace != null ? trace.DecisionId : UnitDiagnosticTrace.EmptyDecision,
			trace != null ? trace.EngagementId : UnitDiagnosticTrace.EmptyEngagement,
			_target);
		UnitDiagnosticLog.Write(_actor, UnitActionLog.LofCheck, payload);
		NoteCounters(in _check, in _state);
	}

	public static void EmitState(
		Component _actor,
		in LineOfFireStateSnapshot _state,
		in LineOfFireCheck _check,
		string _target)
	{
		UnitDiagnosticLog.Write(_actor, UnitActionLog.LofState, FormatState(in _state, in _check, _target));
	}

	public static void NoteCounters(in LineOfFireCheck _check, in LineOfFireStateSnapshot _state)
	{
		UnitDiagnosticCounters.AddLof("checks");
		if (_check.Result == LineOfFireResult.Suppressed)
		{
			UnitDiagnosticCounters.AddLof("Suppressed");
			if (_check.BlockerClass == LineOfFireBlockerClass.Friendly ||
			    _check.BlockerClass == LineOfFireBlockerClass.Neutral)
				UnitDiagnosticCounters.AddLof("RealBlocker");
			else if (_check.BlockerClass == LineOfFireBlockerClass.Self)
				UnitDiagnosticCounters.AddLof("SelfCollider");
			else if (_check.BlockerClass == LineOfFireBlockerClass.WorldGeometry)
				UnitDiagnosticCounters.AddLof("WorldGeometry");
			else if (_check.ClearClass == LineOfFireClearClass.MaskError)
				UnitDiagnosticCounters.AddLof("MaskError");
			else if (_check.ClearClass == LineOfFireClearClass.BlockerInvalid)
				UnitDiagnosticCounters.AddLof("BlockerInvalid");
			else
				UnitDiagnosticCounters.AddLof("Unknown");

			if (_state.ConsecutiveSuppressedTicks <= 1)
				UnitDiagnosticCounters.AddLof("TransientBlocker");
			if (_state.LofSuppressedDuration >= 0f)
				UnitDiagnosticCounters.AddSample(UnitDiagnosticCounters.LofSuppressedDuration, _state.LofSuppressedDuration);
		}
		else
			UnitDiagnosticCounters.AddLof("Clear");
	}

	public static void CopyIntoClear(ref DiagnosticTargetClearContext _clear, in LineOfFireCheck _check, in LineOfFireStateSnapshot _state)
	{
		_clear.BlockerEntity = BlockerSlot(_check.BlockerEntity);
		_clear.BlockerId = _check.BlockerId;
		_clear.BlockerTeam = FormatTeam(_check.BlockerTeam);
		_clear.BlockerRelationship = _check.BlockerRelationship.ToString();
		_clear.BlockerDistance = _check.BlockerDistance;
		_clear.BlockerCollider = _check.BlockerCollider;
		_clear.BlockerLayer = _check.BlockerLayerName;
		_clear.TargetBehindBlocker = _check.TargetBehindBlocker;
		_clear.BlockerThickness = _check.BlockerThickness;
		_clear.ClearClass = LineOfFireQuery.ClassifyClear(in _check, _state.ConsecutiveSuppressedTicks).ToString();
		_clear.ConsecutiveSuppressedTicks = _state.ConsecutiveSuppressedTicks;
		_clear.LofSuppressedDuration = _state.LofSuppressedDuration;
		_clear.SelfHitCandidate = _check.SelfHitCandidate;
		_clear.SelfHitIgnored = _check.SelfHitIgnored;
	}
	#endregion

	#region Private Methods
	private static string BlockerSlot(Transform _entity)
	{
		if (_entity == null)
			return "none";
		return UnitActionLog.Slot(_entity);
	}

	private static string FormatTeam(UnitTeamId _team)
	{
		if ((int)_team < 0)
			return "none";
		return _team.ToString();
	}

	private static string FormatTime(float _time)
	{
		if (_time < 0f)
			return "none";
		return UnitActionLog.F3(_time);
	}

	private static string OrNone(string _value)
	{
		return string.IsNullOrEmpty(_value) ? "none" : _value;
	}

	private static bool Contains(string _payload, string _token)
	{
		return _payload.IndexOf(_token, System.StringComparison.Ordinal) >= 0;
	}
	#endregion
}
