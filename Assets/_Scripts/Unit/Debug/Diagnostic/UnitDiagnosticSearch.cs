using UnityEngine;

/// <summary>SEARCH_TRANSITION / SEARCH_EXIT. Frozen Search 2.0 contract is not retuned.</summary>
public static class UnitDiagnosticSearch
{
	#region Public Methods
	public static string FormatTransition(
		UnitAIState _from,
		UnitAIState _to,
		string _reason,
		UnitAISearchCue _evidenceType,
		Vector3 _evidencePosition,
		Vector3 _areaCenter,
		float _areaRadius,
		string _searchId,
		string _resumeState)
	{
		return "from=" + _from +
		       " to=" + _to +
		       " reason=" + (_reason ?? "none") +
		       " evidenceType=" + _evidenceType +
		       " evidencePosition=" + UnitActionLog.Vec(_evidencePosition) +
		       " areaCenter=" + UnitActionLog.Vec(_areaCenter) +
		       " areaRadius=" + UnitActionLog.F1(_areaRadius) +
		       " searchId=" + (string.IsNullOrEmpty(_searchId) ? "none" : _searchId) +
		       " resumeState=" + (string.IsNullOrEmpty(_resumeState) ? "none" : _resumeState);
	}

	public static string FormatExit(UnitAISearchCompletionReason _reason, bool _hostileVisible)
	{
		string mapped = MapExit(_reason, _hostileVisible);
		return "reason=" + mapped +
		       " HostileVisible=" + (_hostileVisible ? "1" : "0") +
		       " Exhausted=" + (_reason == UnitAISearchCompletionReason.Exhausted ? "1" : "0") +
		       " Expired=" + (_reason == UnitAISearchCompletionReason.Expired ? "1" : "0") +
		       " NewCommand=" + (_reason == UnitAISearchCompletionReason.NewOrder ||
		                         _reason == UnitAISearchCompletionReason.Cancelled
			       ? "1"
			       : "0") +
		       " completion=" + _reason;
	}

	public static string MapExit(UnitAISearchCompletionReason _reason, bool _hostileVisible)
	{
		if (_hostileVisible || _reason == UnitAISearchCompletionReason.Found)
			return "HostileVisible";
		if (_reason == UnitAISearchCompletionReason.Exhausted)
			return "Exhausted";
		if (_reason == UnitAISearchCompletionReason.Expired)
			return "Expired";
		if (_reason == UnitAISearchCompletionReason.NewOrder ||
		    _reason == UnitAISearchCompletionReason.Cancelled)
			return "NewCommand";
		return _reason.ToString();
	}

	public static void EmitTransition(
		Component _actor,
		UnitAIState _from,
		UnitAIState _to,
		string _reason,
		UnitAISearchCue _evidenceType,
		Vector3 _evidencePosition,
		Vector3 _areaCenter,
		float _areaRadius,
		string _searchId,
		string _resumeState)
	{
		string payload = FormatTransition(
			_from,
			_to,
			_reason,
			_evidenceType,
			_evidencePosition,
			_areaCenter,
			_areaRadius,
			_searchId,
			_resumeState);
		UnitDiagnosticLog.Write(_actor, UnitActionLog.SearchTransition, payload);
		if (_to == UnitAIState.Search)
			UnitDiagnosticCounters.AddSearch("starts");
		if (_from == UnitAIState.Attack && _to == UnitAIState.Search)
			NotePingPong(_actor, true);
		if (_from == UnitAIState.Search && _to == UnitAIState.Attack)
			NotePingPong(_actor, false);
	}

	public static void EmitExit(Component _actor, UnitAISearchCompletionReason _reason, bool _hostileVisible)
	{
		UnitDiagnosticLog.Write(_actor, UnitActionLog.SearchExit, FormatExit(_reason, _hostileVisible));
		UnitDiagnosticCounters.AddSearch("exits");
	}

	private static float s_LastAttackSearchTime = -999f;

	private static void NotePingPong(Component _actor, bool _enteredSearch)
	{
		float now = Time.time;
		if (!_enteredSearch && now - s_LastAttackSearchTime < 3f)
			UnitDiagnosticCounters.AddSearch("pingPong");
		if (_enteredSearch)
			s_LastAttackSearchTime = now;
		_ = _actor;
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		s_LastAttackSearchTime = -999f;
	}
	#endregion
}
