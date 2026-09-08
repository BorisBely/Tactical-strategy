using UnityEngine;

/// <summary>READINESS_DECISION diagnostic. Does not change readiness math.</summary>
public static class UnitDiagnosticReadiness
{
	#region Public Methods
	public static string Format(
		ReadinessState _current,
		ReadinessStimulus _stimulus,
		string _target,
		bool _visible,
		bool _combatActivity,
		bool _gunshot,
		string _priority,
		ReadinessState _newState)
	{
		return "current=" + _current +
		       " stimulus=" + _stimulus +
		       " target=" + (string.IsNullOrEmpty(_target) ? "none" : _target) +
		       " visible=" + (_visible ? "1" : "0") +
		       " combatActivity=" + (_combatActivity ? "1" : "0") +
		       " gunshot=" + (_gunshot ? "1" : "0") +
		       " priority=" + (string.IsNullOrEmpty(_priority) ? "none" : _priority) +
		       " newState=" + _newState;
	}

	public static bool IsSearchReadinessMismatch(
		ReadinessState _readiness,
		UnitAIState _aiState,
		bool _fireOpportunity)
	{
		if (!_fireOpportunity || _aiState != UnitAIState.Search)
			return false;
		return _readiness == ReadinessState.HighReady || _readiness == ReadinessState.LowReady;
	}

	public static bool AimProgressPassesGate(float _aimProgress, float _gate)
	{
		return _aimProgress + 0.0001f >= _gate;
	}

	public static void Emit(
		Component _actor,
		ReadinessState _current,
		ReadinessStimulus _stimulus,
		string _target,
		bool _visible,
		bool _combatActivity,
		bool _gunshot,
		string _priority,
		ReadinessState _newState)
	{
		string payload = Format(
			_current,
			_stimulus,
			_target,
			_visible,
			_combatActivity,
			_gunshot,
			_priority,
			_newState);
		UnitDiagnosticLog.Write(_actor, UnitActionLog.Readiness, payload);
		UnitDiagnosticLog.Write(_actor, UnitActionLog.ReadinessDecision, payload);
	}
	#endregion
}
