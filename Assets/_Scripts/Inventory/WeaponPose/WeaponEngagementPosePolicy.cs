/// <summary>
/// Logical phase of the infantry engagement pose chain. Not a <see cref="WeaponPoseState"/>:
/// HipFireAcquire is visually HipFire and Observe is visually Aiming.
/// </summary>
public enum WeaponEngagementPhase
{
	Idle = 0,
	HipFireCombat = 1,
	HipFireAcquire = 2,
	Aiming = 3,
	Observe = 4,
	Suppressed = 5,
	Special = 6,
}

/// <summary>Single diagnostic reason for the chosen pose / fire-range verdict.</summary>
public enum WeaponPoseDecisionReason
{
	None = 0,
	NoTarget,
	WaitingForAimPoint,
	CloseHipFire,
	FarAcquire,
	FarAiming,
	LostLos,
	ManualHold,
	ManualObservation,
	Suppressed,
	SpecialPose,
	Peaceful,
	InvalidRange,
}

/// <summary>Plain struct input for <see cref="WeaponEngagementPosePolicy"/>. No Unity objects.</summary>
public struct WeaponEngagementPoseInput
{
	public bool HasSelectedTarget;
	public bool HasEngageableTarget;
	public int TargetId;
	public float DistanceSquared;
	public bool ObservationRequested;
	public bool Suppressed;
	/// <summary>Reload / bolt / magazine action owns the upper body; Aiming drops to HipFire for its duration.</summary>
	public bool WeaponActionBusy;
	public bool Peaceful;
	public bool SpecialPose;
	public bool ManualHoldRequested;
	public WeaponPoseState ManualPose;
	public WeaponPoseState CurrentPose;
	public float EnterHipSquared;
	public float ExitHipSquared;
	public float AcquireSeconds;
	public float TimeSeconds;
}

/// <summary>Small per-unit chain state. Living inside the ready layer, ticked in one place.</summary>
public struct WeaponEngagementPoseState
{
	public int TargetId;
	public bool HasHistory;
	public bool IsAiming;
	public bool IsAcquiring;
	public bool IsObserving;
	public float AcquireStartTime;
	public bool HadEngageableTarget;
}

/// <summary>Plain struct output of the engagement pose policy.</summary>
public struct WeaponEngagementPoseOutput
{
	public WeaponPoseState Pose;
	public WeaponEngagementPhase Phase;
	public WeaponPoseDecisionReason Reason;
	public bool IsObservationActive;
	public bool IsCurrentFirePoseRangeValid;
	public bool ClearObservationRequest;
	public bool ExitPeaceful;
	public float DistanceSquared;
	public float EnterHipSquared;
	public float ExitHipSquared;
	public float AcquireRemainingSeconds;
}

/// <summary>
/// Distance / target driven infantry pose chain (plan 1). Pure, allocation-free and deterministic.
/// It never fires and has no Unity dependencies; the caller passes time and precomputed squared thresholds.
/// </summary>
public static class WeaponEngagementPosePolicy
{
	public static WeaponEngagementPoseOutput Evaluate(
		in WeaponEngagementPoseInput _input,
		ref WeaponEngagementPoseState _state)
	{
		var output = new WeaponEngagementPoseOutput
		{
			Pose = _input.CurrentPose,
			Phase = WeaponEngagementPhase.Idle,
			Reason = WeaponPoseDecisionReason.NoTarget,
			DistanceSquared = _input.DistanceSquared,
			EnterHipSquared = _input.EnterHipSquared,
			ExitHipSquared = _input.ExitHipSquared,
		};

		if (_input.SpecialPose)
		{
			ResetCombatHistory(ref _state);
			output.Pose = _input.ManualPose;
			output.Phase = WeaponEngagementPhase.Special;
			output.Reason = WeaponPoseDecisionReason.SpecialPose;
			output.IsCurrentFirePoseRangeValid = true;
			output.ClearObservationRequest = true;
			return output;
		}

		if (_input.Suppressed)
		{
			ResetCombatHistory(ref _state);
			bool lowerAimingForWeaponAction = _input.WeaponActionBusy &&
			                                  !_input.Peaceful &&
			                                  _input.CurrentPose == WeaponPoseState.Aiming;
			output.Pose = lowerAimingForWeaponAction
				? (_input.ManualHoldRequested ? _input.ManualPose : WeaponPoseState.HipFire)
				: _input.CurrentPose;
			output.Phase = WeaponEngagementPhase.Suppressed;
			output.Reason = WeaponPoseDecisionReason.Suppressed;
			output.IsCurrentFirePoseRangeValid = false;
			output.ClearObservationRequest = true;
			return output;
		}

		bool validRange = IsFinitePositive(_input.ExitHipSquared) &&
		                  IsFinitePositive(_input.EnterHipSquared) &&
		                  _input.ExitHipSquared >= _input.EnterHipSquared;
		if (_input.HasEngageableTarget && (!validRange || !IsFiniteNonNegative(_input.DistanceSquared)))
		{
			ResetCombatHistory(ref _state);
			output.Pose = WeaponPoseState.HipFire;
			output.Phase = WeaponEngagementPhase.Idle;
			output.Reason = WeaponPoseDecisionReason.InvalidRange;
			output.IsCurrentFirePoseRangeValid = false;
			output.ClearObservationRequest = true;
			return output;
		}

		if (_input.Peaceful && !_input.HasEngageableTarget)
		{
			ResetCombatHistory(ref _state);
			output.Pose = WeaponPoseState.NotReady;
			output.Phase = WeaponEngagementPhase.Idle;
			output.Reason = WeaponPoseDecisionReason.Peaceful;
			output.IsCurrentFirePoseRangeValid = false;
			output.ClearObservationRequest = true;
			return output;
		}

		if (_input.HasEngageableTarget)
			output.ExitPeaceful = _input.Peaceful;

		if (_input.ObservationRequested && !_input.HasEngageableTarget)
		{
			output.Pose = WeaponPoseState.Aiming;
			output.Phase = WeaponEngagementPhase.Observe;
			output.Reason = WeaponPoseDecisionReason.ManualObservation;
			output.IsObservationActive = true;
			output.IsCurrentFirePoseRangeValid = false;
			_state.IsObserving = true;
			_state.IsAiming = false;
			_state.IsAcquiring = false;
			return output;
		}

		if (!_input.HasEngageableTarget)
		{
			bool hadEngageable = _state.HadEngageableTarget;
			_state.IsObserving = false;
			ResetCombatHistory(ref _state);
			output.Pose = ResolveIdlePose(in _input);
			output.Phase = WeaponEngagementPhase.Idle;
			output.Reason = ResolveIdleReason(in _input, hadEngageable);
			output.IsCurrentFirePoseRangeValid = false;
			output.ClearObservationRequest = false;
			return output;
		}

		bool wasObserving = _state.IsObserving;
		bool targetChanged = !_state.HasHistory || _state.TargetId != _input.TargetId;
		if (targetChanged)
		{
			_state.TargetId = _input.TargetId;
			_state.HasHistory = true;
			_state.IsAiming = false;
			_state.IsAcquiring = false;
		}

		_state.IsObserving = false;
		_state.HadEngageableTarget = true;
		output.ClearObservationRequest = true;

		float distanceSquared = _input.DistanceSquared;

		if (targetChanged && wasObserving)
		{
			if (distanceSquared <= _input.EnterHipSquared)
			{
				_state.IsAiming = false;
				_state.IsAcquiring = false;
				output.Pose = WeaponPoseState.HipFire;
				output.Phase = WeaponEngagementPhase.HipFireCombat;
				output.Reason = WeaponPoseDecisionReason.CloseHipFire;
				output.IsCurrentFirePoseRangeValid = true;
				return output;
			}

			_state.IsAiming = true;
			_state.IsAcquiring = false;
			output.Pose = WeaponPoseState.Aiming;
			output.Phase = WeaponEngagementPhase.Aiming;
			output.Reason = WeaponPoseDecisionReason.FarAiming;
			output.IsCurrentFirePoseRangeValid = true;
			return output;
		}

		if (targetChanged)
		{
			if (distanceSquared <= _input.EnterHipSquared)
			{
				output.Pose = WeaponPoseState.HipFire;
				output.Phase = WeaponEngagementPhase.HipFireCombat;
				output.Reason = WeaponPoseDecisionReason.CloseHipFire;
				output.IsCurrentFirePoseRangeValid = true;
				return output;
			}

			_state.IsAcquiring = true;
			_state.AcquireStartTime = _input.TimeSeconds;
			return EvaluateAcquire(in _input, ref _state, ref output);
		}

		if (_state.IsAiming)
		{
			if (distanceSquared <= _input.EnterHipSquared)
			{
				_state.IsAiming = false;
				_state.IsAcquiring = false;
				output.Pose = WeaponPoseState.HipFire;
				output.Phase = WeaponEngagementPhase.HipFireCombat;
				output.Reason = WeaponPoseDecisionReason.CloseHipFire;
				output.IsCurrentFirePoseRangeValid = true;
				return output;
			}

			output.Pose = WeaponPoseState.Aiming;
			output.Phase = WeaponEngagementPhase.Aiming;
			output.Reason = WeaponPoseDecisionReason.FarAiming;
			output.IsCurrentFirePoseRangeValid = true;
			return output;
		}

		if (_state.IsAcquiring)
		{
			if (distanceSquared <= _input.EnterHipSquared)
			{
				_state.IsAcquiring = false;
				output.Pose = WeaponPoseState.HipFire;
				output.Phase = WeaponEngagementPhase.HipFireCombat;
				output.Reason = WeaponPoseDecisionReason.CloseHipFire;
				output.IsCurrentFirePoseRangeValid = true;
				return output;
			}

			return EvaluateAcquire(in _input, ref _state, ref output);
		}

		if (distanceSquared > _input.ExitHipSquared)
		{
			_state.IsAcquiring = true;
			_state.AcquireStartTime = _input.TimeSeconds;
			return EvaluateAcquire(in _input, ref _state, ref output);
		}

		output.Pose = WeaponPoseState.HipFire;
		output.Phase = WeaponEngagementPhase.HipFireCombat;
		output.Reason = WeaponPoseDecisionReason.CloseHipFire;
		output.IsCurrentFirePoseRangeValid = true;
		return output;
	}

	private static WeaponEngagementPoseOutput EvaluateAcquire(
		in WeaponEngagementPoseInput _input,
		ref WeaponEngagementPoseState _state,
		ref WeaponEngagementPoseOutput _output)
	{
		float delay = _input.AcquireSeconds > 0f
			? _input.AcquireSeconds
			: WeaponPoseRangeMath.DefaultAcquireSeconds;
		float elapsed = _input.TimeSeconds - _state.AcquireStartTime;
		float remaining = delay - elapsed;

		if (remaining <= 0f)
		{
			_state.IsAcquiring = false;
			_state.IsAiming = true;
			_output.Pose = WeaponPoseState.Aiming;
			_output.Phase = WeaponEngagementPhase.Aiming;
			_output.Reason = WeaponPoseDecisionReason.FarAiming;
			_output.IsCurrentFirePoseRangeValid = true;
			_output.AcquireRemainingSeconds = 0f;
			return _output;
		}

		_output.Pose = WeaponPoseState.HipFire;
		_output.Phase = WeaponEngagementPhase.HipFireAcquire;
		_output.Reason = WeaponPoseDecisionReason.FarAcquire;
		_output.IsCurrentFirePoseRangeValid = false;
		_output.AcquireRemainingSeconds = remaining;
		return _output;
	}

	private static WeaponPoseState ResolveIdlePose(in WeaponEngagementPoseInput _input)
	{
		if (_input.Peaceful)
			return WeaponPoseState.NotReady;
		if (_input.ManualPose == WeaponPoseState.LowReady ||
		    _input.ManualPose == WeaponPoseState.HighReady ||
		    _input.ManualPose == WeaponPoseState.HipFire)
			return _input.ManualPose;
		return WeaponPoseState.HipFire;
	}

	private static WeaponPoseDecisionReason ResolveIdleReason(
		in WeaponEngagementPoseInput _input,
		bool _hadEngageableTarget)
	{
		if (_input.Peaceful)
			return WeaponPoseDecisionReason.Peaceful;
		if (_hadEngageableTarget)
			return WeaponPoseDecisionReason.LostLos;
		if (_input.HasSelectedTarget)
			return WeaponPoseDecisionReason.WaitingForAimPoint;
		if (_input.ManualHoldRequested &&
		    (_input.ManualPose == WeaponPoseState.LowReady || _input.ManualPose == WeaponPoseState.HighReady))
			return WeaponPoseDecisionReason.ManualHold;
		return WeaponPoseDecisionReason.NoTarget;
	}

	private static void ResetCombatHistory(ref WeaponEngagementPoseState _state)
	{
		_state.TargetId = 0;
		_state.HasHistory = false;
		_state.IsAiming = false;
		_state.IsAcquiring = false;
		_state.IsObserving = false;
		_state.AcquireStartTime = 0f;
		_state.HadEngageableTarget = false;
	}

	private static bool IsFinitePositive(float _value) =>
		_value > 0f && !float.IsNaN(_value) && !float.IsInfinity(_value);

	private static bool IsFiniteNonNegative(float _value) =>
		_value >= 0f && !float.IsNaN(_value) && !float.IsInfinity(_value);
}
