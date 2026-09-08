/// <summary>
/// TARGET-FIX.0 Combat.SelectedTarget persistence. Does not retune switch threshold 0.45.
/// Does not change G6 / ROE / Vision. LoF still blocks Fire; it does not immediately Clear.
/// Hold window is frozen from Infantry_20260902_224009 LoF p50 (1.16s), rounded to 1.50s.
/// </summary>
public enum TargetHoldReason
{
	None = 0,
	LoFSuppressed = 1
}

public static class TargetPersistenceMath
{
	#region Constants
	public const float LoFHoldSeconds = 1.50f;
	public const float PingPongWindowSeconds = 3.00f;
	#endregion

	#region Public Methods
	public static bool IsHoldActive(
		bool _currentKnown,
		bool _lofSuppressed,
		float _lofElapsedSeconds)
	{
		return IsHoldActive(_currentKnown, _lofSuppressed, _lofElapsedSeconds, LoFHoldSeconds);
	}

	public static bool IsHoldActive(
		bool _currentKnown,
		bool _lofSuppressed,
		float _lofElapsedSeconds,
		float _holdSeconds)
	{
		if (!_currentKnown)
			return false;
		if (!_lofSuppressed)
			return false;
		if (_lofElapsedSeconds < 0f)
			return false;
		return _lofElapsedSeconds < _holdSeconds;
	}

	public static bool AllowsInitialSelect(bool _hasCurrent, bool _holdActive)
	{
		if (_holdActive)
			return false;
		return !_hasCurrent;
	}

	public static bool AllowsHigherScoreSwitch(bool _holdActive)
	{
		return !_holdActive;
	}

	public static bool AllowsFireWhileLofSuppressed()
	{
		return false;
	}

	public static bool IsPingPong(
		string _lastFrom,
		string _lastTo,
		string _oldTarget,
		string _newTarget,
		float _secondsSinceSwitch)
	{
		return IsPingPong(
			_lastFrom,
			_lastTo,
			_oldTarget,
			_newTarget,
			_secondsSinceSwitch,
			PingPongWindowSeconds);
	}

	public static bool IsPingPong(
		string _lastFrom,
		string _lastTo,
		string _oldTarget,
		string _newTarget,
		float _secondsSinceSwitch,
		float _windowSeconds)
	{
		if (TargetSelectionResultMath.IsNone(_lastFrom) || TargetSelectionResultMath.IsNone(_lastTo))
			return false;
		if (TargetSelectionResultMath.IsNone(_oldTarget) || TargetSelectionResultMath.IsNone(_newTarget))
			return false;
		if (_secondsSinceSwitch < 0f || _secondsSinceSwitch > _windowSeconds)
			return false;
		return _lastFrom == _newTarget && _lastTo == _oldTarget;
	}

	public static bool AllowsPingPongReverse(bool _candidateVisibleNow, bool _holdActive)
	{
		if (_holdActive)
			return false;
		return _candidateVisibleNow;
	}

	public static bool ShouldCountInitialSelectInvisible(bool _newVisibleNow)
	{
		return !_newVisibleNow;
	}

	public static bool ShouldCountInitialSelectInvisibleWhileCurrent(bool _hasCurrent, bool _newVisibleNow)
	{
		return _hasCurrent && !_newVisibleNow;
	}

	public static TargetSelectionResult Apply(
		in TargetSelectionResult _decided,
		bool _currentKnown,
		bool _currentLofSuppressed,
		float _lofElapsedSeconds,
		bool _candidateVisibleNow,
		string _lastSwitchFrom,
		string _lastSwitchTo,
		float _secondsSinceSwitch)
	{
		bool hold = IsHoldActive(_currentKnown, _currentLofSuppressed, _lofElapsedSeconds);
		string previous = _decided.PreviousTarget;
		float previousScore = _decided.PreviousScore;

		if (hold && !TargetSelectionResultMath.IsNone(previous))
			return TargetSelectionResultMath.Keep(previous, previousScore, TargetSwitchReason.LoFHold);

		if (_decided.Decision == TargetSelectionDecision.Switch &&
		    _decided.SwitchReason == TargetSwitchReason.InitialSelect &&
		    !AllowsInitialSelect(_currentKnown, hold))
			return TargetSelectionResultMath.Keep(previous, previousScore, TargetSwitchReason.Hysteresis);

		if (_decided.Decision == TargetSelectionDecision.Switch &&
		    _decided.SwitchReason == TargetSwitchReason.HigherScore &&
		    !AllowsHigherScoreSwitch(hold))
			return TargetSelectionResultMath.Keep(previous, previousScore, TargetSwitchReason.LoFHold);

		if (_decided.Decision == TargetSelectionDecision.Clear &&
		    _decided.ClearReason == TargetClearReason.LoFSuppressed &&
		    _currentKnown &&
		    (hold || _currentLofSuppressed))
			return TargetSelectionResultMath.Keep(previous, previousScore, TargetSwitchReason.LoFHold);

		if (_decided.Decision == TargetSelectionDecision.Switch &&
		    IsPingPong(
			    _lastSwitchFrom,
			    _lastSwitchTo,
			    _decided.PreviousTarget,
			    _decided.SelectedTarget,
			    _secondsSinceSwitch) &&
		    !AllowsPingPongReverse(_candidateVisibleNow, hold))
			return TargetSelectionResultMath.Keep(previous, previousScore, TargetSwitchReason.PingPongHold);

		return _decided;
	}

	public static bool ShouldDropAimForLof(bool _lofSuppressed)
	{
		return _lofSuppressed;
	}

	public static bool ShouldClearSelectionForLof(bool _currentKnown, bool _holdActive)
	{
		if (_holdActive)
			return false;
		return !_currentKnown;
	}
	#endregion
}
