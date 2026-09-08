/// <summary>
/// D-13 Target Continuity. Keep / Switch / Clear — mutually exclusive.
/// One SELECT boundary object. Does not retune SwitchThreshold 0.45.
/// </summary>
public enum TargetSelectionDecision
{
	Keep = 0,
	Switch = 1,
	Clear = 2
}

/// <summary>Why current became none. Never <see cref="TargetSwitchReason.HigherScore"/>.</summary>
public enum TargetClearReason
{
	None = 0,
	NoEligibleTarget = 1,
	CurrentTargetInvalid = 2,
	NoVisibleTarget = 3,
	NoContact = 4,
	LoFSuppressed = 5,
	TargetLost = 6
}

/// <summary>
/// One selector outcome. Invariants:
/// Keep ⇒ Selected ≠ none; Switch ⇒ Selected ≠ Previous; Clear ⇒ Selected = none.
/// </summary>
public struct TargetSelectionResult
{
	public TargetSelectionDecision Decision;
	public string PreviousTarget;
	public string SelectedTarget;
	public float PreviousScore;
	public float SelectedScore;
	public TargetSwitchReason SwitchReason;
	public TargetClearReason ClearReason;
	public string DecisionId;

	public string Reason
	{
		get
		{
			if (Decision == TargetSelectionDecision.Clear)
				return ClearReason.ToString();
			return SwitchReason.ToString();
		}
	}
}

/// <summary>
/// Pure SELECT contract. Uses the same hysteresis as <see cref="TargetSwitchMath"/>
/// without changing #12 numbers.
/// </summary>
public static class TargetSelectionResultMath
{
	#region Constants
	public const float Unscored = 0f;
	public const float ClearedScore = float.NegativeInfinity;
	#endregion

	#region Public Methods
	public static TargetSelectionResult Decide(
		string _previousTarget,
		bool _previousEligible,
		float _previousScore,
		string _bestTarget,
		float _bestScore,
		float _switchThreshold)
	{
		return Decide(
			_previousTarget,
			_previousEligible,
			_previousScore,
			_bestTarget,
			_bestScore,
			_switchThreshold,
			true);
	}

	public static TargetSelectionResult Decide(
		string _previousTarget,
		bool _previousEligible,
		float _previousScore,
		string _bestTarget,
		float _bestScore,
		float _switchThreshold,
		bool _previousVisibleNow)
	{
		string previous = Normalize(_previousTarget);
		string best = Normalize(_bestTarget);
		float previousScore = UsableScore(_previousScore) ? _previousScore : Unscored;
		float bestScore = UsableScore(_bestScore) ? _bestScore : Unscored;
		float threshold = _switchThreshold < 0f ? 0f : _switchThreshold;

		if (best == null)
		{
			if (previous == null)
				return Clear(null, Unscored, TargetClearReason.NoEligibleTarget);
			if (!_previousEligible)
			{
				TargetClearReason clear = _previousVisibleNow
					? TargetClearReason.CurrentTargetInvalid
					: TargetClearReason.NoEligibleTarget;
				return Clear(previous, previousScore, clear);
			}

			return Keep(previous, previousScore, TargetSwitchReason.None);
		}

		if (previous == null)
			return Switch(null, Unscored, best, bestScore, TargetSwitchReason.InitialSelect);

		if (best == previous)
			return Keep(previous, previousScore, TargetSwitchReason.None);

		if (!_previousEligible)
			return Switch(previous, previousScore, best, bestScore, TargetSwitchReason.LostCurrent);

		if (bestScore > previousScore + threshold)
			return Switch(previous, previousScore, best, bestScore, TargetSwitchReason.HigherScore);

		return Keep(previous, previousScore, TargetSwitchReason.Hysteresis);
	}

	public static TargetSelectionResult Keep(
		string _target,
		float _score,
		TargetSwitchReason _reason)
	{
		return new TargetSelectionResult
		{
			Decision = TargetSelectionDecision.Keep,
			PreviousTarget = _target,
			SelectedTarget = _target,
			PreviousScore = _score,
			SelectedScore = _score,
			SwitchReason = _reason,
			ClearReason = TargetClearReason.None,
			DecisionId = string.Empty
		};
	}

	public static TargetSelectionResult Switch(
		string _previous,
		float _previousScore,
		string _selected,
		float _selectedScore,
		TargetSwitchReason _reason)
	{
		return new TargetSelectionResult
		{
			Decision = TargetSelectionDecision.Switch,
			PreviousTarget = _previous,
			SelectedTarget = _selected,
			PreviousScore = _previousScore,
			SelectedScore = _selectedScore,
			SwitchReason = _reason,
			ClearReason = TargetClearReason.None,
			DecisionId = string.Empty
		};
	}

	public static TargetSelectionResult Clear(string _previous, float _previousScore, TargetClearReason _reason)
	{
		return new TargetSelectionResult
		{
			Decision = TargetSelectionDecision.Clear,
			PreviousTarget = _previous,
			SelectedTarget = null,
			PreviousScore = _previousScore,
			SelectedScore = ClearedScore,
			SwitchReason = TargetSwitchReason.None,
			ClearReason = _reason,
			DecisionId = string.Empty
		};
	}

	public static TargetSelectionResult WithDecisionId(in TargetSelectionResult _result, string _decisionId)
	{
		TargetSelectionResult copy = _result;
		copy.DecisionId = _decisionId;
		return copy;
	}

	public static TargetSelectionResult FromFinalTargets(
		string _previous,
		float _previousScore,
		string _selected,
		float _selectedScore,
		in TargetSelectionResult _decided,
		TargetSwitchReason _postSwitchReason,
		TargetClearReason _postClearReason)
	{
		if (IsNone(_selected))
		{
			TargetClearReason clear = _postClearReason != TargetClearReason.None
				? _postClearReason
				: (_decided.Decision == TargetSelectionDecision.Clear
					? _decided.ClearReason
					: TargetClearReason.NoContact);
			if (clear == TargetClearReason.None)
				clear = TargetClearReason.NoEligibleTarget;
			return Clear(_previous, _previousScore, clear);
		}

		if (!IsNone(_previous) && _selected == _previous)
		{
			TargetSwitchReason keepReason = _postSwitchReason != TargetSwitchReason.None
				? _postSwitchReason
				: (_decided.SwitchReason != TargetSwitchReason.HigherScore
					? _decided.SwitchReason
					: TargetSwitchReason.None);
			return Keep(_previous, UsableScore(_selectedScore) ? _selectedScore : _previousScore, keepReason);
		}

		TargetSwitchReason switchReason = _postSwitchReason != TargetSwitchReason.None
			? _postSwitchReason
			: (_decided.Decision == TargetSelectionDecision.Switch
				? _decided.SwitchReason
				: TargetSwitchReason.InitialSelect);
		if (switchReason == TargetSwitchReason.None || switchReason == TargetSwitchReason.Hysteresis)
			switchReason = IsNone(_previous) ? TargetSwitchReason.InitialSelect : TargetSwitchReason.LostCurrent;
		return Switch(
			_previous,
			_previousScore,
			_selected,
			UsableScore(_selectedScore) ? _selectedScore : Unscored,
			switchReason);
	}

	public static bool IsValid(in TargetSelectionResult _result)
	{
		bool selectedNone = IsNone(_result.SelectedTarget);
		switch (_result.Decision)
		{
			case TargetSelectionDecision.Keep:
				return !selectedNone &&
				       _result.SelectedTarget == _result.PreviousTarget &&
				       _result.ClearReason == TargetClearReason.None &&
				       _result.SwitchReason != TargetSwitchReason.HigherScore &&
				       UsableScore(_result.SelectedScore);
			case TargetSelectionDecision.Switch:
				return !selectedNone &&
				       _result.SelectedTarget != _result.PreviousTarget &&
				       !(IsNone(_result.PreviousTarget) && _result.SwitchReason == TargetSwitchReason.HigherScore) &&
				       _result.ClearReason == TargetClearReason.None &&
				       UsableScore(_result.SelectedScore);
			case TargetSelectionDecision.Clear:
				return selectedNone &&
				       _result.SwitchReason == TargetSwitchReason.None &&
				       _result.ClearReason != TargetClearReason.None &&
				       _result.ClearReason != TargetClearReason.None &&
				       _result.SwitchReason != TargetSwitchReason.HigherScore &&
				       (float.IsNegativeInfinity(_result.SelectedScore) || _result.SelectedScore == Unscored);
			default:
				return false;
		}
	}

	public static bool IsLogContractValid(in TargetSelectionResult _result)
	{
		if (!IsValid(in _result))
			return false;
		if (string.IsNullOrEmpty(_result.DecisionId))
			return false;
		if (_result.Decision == TargetSelectionDecision.Keep && IsNone(_result.SelectedTarget))
			return false;
		if (_result.Decision == TargetSelectionDecision.Switch &&
		    (_result.SelectedTarget == _result.PreviousTarget || IsNone(_result.SelectedTarget)))
			return false;
		if (_result.Decision == TargetSelectionDecision.Clear)
		{
			if (_result.SwitchReason == TargetSwitchReason.HigherScore)
				return false;
			if (_result.Reason == "HigherScore")
				return false;
			if (!IsNone(_result.SelectedTarget))
				return false;
			if (!float.IsNegativeInfinity(_result.SelectedScore) && _result.SelectedScore != Unscored)
				return false;
		}
		else if (!UsableScore(_result.SelectedScore))
			return false;

		return ReasonMatchesDecision(in _result);
	}

	public static bool ReasonMatchesDecision(in TargetSelectionResult _result)
	{
		switch (_result.Decision)
		{
			case TargetSelectionDecision.Keep:
				return _result.ClearReason == TargetClearReason.None &&
				       _result.SwitchReason != TargetSwitchReason.HigherScore &&
				       _result.SwitchReason != TargetSwitchReason.InitialSelect &&
				       _result.SwitchReason != TargetSwitchReason.LostCurrent;
			case TargetSelectionDecision.Switch:
				return _result.ClearReason == TargetClearReason.None &&
				       _result.SwitchReason != TargetSwitchReason.None &&
				       _result.SwitchReason != TargetSwitchReason.Hysteresis;
			case TargetSelectionDecision.Clear:
				return _result.SwitchReason == TargetSwitchReason.None &&
				       _result.ClearReason != TargetClearReason.None;
			default:
				return false;
		}
	}

	public static bool IsNone(string _id)
	{
		return string.IsNullOrEmpty(_id) || _id == "none";
	}

	public static string FormatScore(float _score)
	{
		if (float.IsNegativeInfinity(_score) || _score <= float.MinValue / 4f)
			return "-inf";
		if (float.IsPositiveInfinity(_score))
			return "+inf";
		if (float.IsNaN(_score))
			return "nan";
		return UnitActionLog.F2(_score);
	}

	public static string Format(in TargetSelectionResult _result)
	{
		return "decision=" + _result.Decision +
		       " previousTarget=" + OrNone(_result.PreviousTarget) +
		       " selectedTarget=" + OrNone(_result.SelectedTarget) +
		       " previousScore=" + FormatScore(_result.PreviousScore) +
		       " selectedScore=" + FormatScore(_result.SelectedScore) +
		       " reason=" + _result.Reason +
		       " decisionId=" + (string.IsNullOrEmpty(_result.DecisionId) ? "none" : _result.DecisionId);
	}

	public static bool IsImpossibleHigherScoreNone(in TargetSelectionResult _result)
	{
		return _result.SwitchReason == TargetSwitchReason.HigherScore && IsNone(_result.SelectedTarget);
	}
	#endregion

	#region Private Methods
	private static string Normalize(string _id)
	{
		return IsNone(_id) ? null : _id;
	}

	private static bool UsableScore(float _score)
	{
		if (float.IsNaN(_score) || float.IsInfinity(_score))
			return false;
		return _score > float.MinValue / 4f;
	}

	private static string OrNone(string _id)
	{
		return IsNone(_id) ? "none" : _id;
	}
	#endregion
}
