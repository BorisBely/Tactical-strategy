using System.Collections.Generic;
using UnityEngine;

/// <summary>Deterministic move-click tier classification. Maps 1:1 to UnitClickToMove.MoveTier.</summary>
public enum MoveClickTier
{
	None = 0,
	Walk,
	Run,
	Sprint,
}

public enum MoveClickDecision
{
	None = 0,
	StartNewWalk,
	PromoteToRun,
	PromoteToSprint,
	KeepSprint,
}

public struct MoveClickTierInput
{
	public bool HasSequence;
	public MoveClickTier CurrentTier;
	public bool IsSecondClickWindow;
	public bool IsTripleClickWindow;
	public bool SamePoint;
	public bool UnitCountMatches;
	public bool SprintModifierHeld;
}

/// <summary>
/// Pure right-click sequence policy: single Walk, double Run, triple Sprint, held Sprint key.
/// Time windows are supplied by the input owner; no timers, coroutines or Unity physics here.
/// </summary>
public static class MoveClickTierPolicy
{
	public const float DefaultDoubleClickSeconds = 0.28f;
	public const float DefaultTripleClickSeconds = 0.35f;
	public const float DefaultSamePointEpsilonMeters = 0.75f;

	public static MoveClickDecision Resolve(in MoveClickTierInput _input)
	{
		if (_input.SprintModifierHeld)
		{
			if (_input.HasSequence &&
			    _input.CurrentTier == MoveClickTier.Sprint &&
			    _input.SamePoint &&
			    _input.UnitCountMatches)
				return MoveClickDecision.KeepSprint;

			return MoveClickDecision.PromoteToSprint;
		}

		if (!_input.HasSequence || !_input.SamePoint || !_input.UnitCountMatches)
			return MoveClickDecision.StartNewWalk;

		switch (_input.CurrentTier)
		{
			case MoveClickTier.Walk:
				return _input.IsSecondClickWindow
					? MoveClickDecision.PromoteToRun
					: MoveClickDecision.StartNewWalk;
			case MoveClickTier.Run:
				return _input.IsTripleClickWindow
					? MoveClickDecision.PromoteToSprint
					: MoveClickDecision.StartNewWalk;
			case MoveClickTier.Sprint:
				return _input.IsTripleClickWindow
					? MoveClickDecision.KeepSprint
					: MoveClickDecision.StartNewWalk;
			default:
				return MoveClickDecision.StartNewWalk;
		}
	}

	public static bool IsSamePoint(
		Vector3 _a,
		Vector3 _b,
		float _epsilonMeters = DefaultSamePointEpsilonMeters)
	{
		if (!IsFinite(_epsilonMeters) || _epsilonMeters <= 0f)
			return false;
		if (!IsFinite(_a) || !IsFinite(_b))
			return false;

		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return dx * dx + dz * dz <= _epsilonMeters * _epsilonMeters;
	}

	/// <summary>
	/// Group validation: compare each unit with its own previous slot destination,
	/// never different formation slots with each other.
	/// </summary>
	public static bool AreDestinationsNear(
		IReadOnlyList<Vector3> _previous,
		IReadOnlyList<Vector3> _candidate,
		float _epsilonMeters = DefaultSamePointEpsilonMeters)
	{
		if (_previous == null || _candidate == null)
			return false;
		if (_previous.Count != _candidate.Count || _previous.Count == 0)
			return false;

		for (int i = 0; i < _previous.Count; i++)
		{
			if (!IsSamePoint(_previous[i], _candidate[i], _epsilonMeters))
				return false;
		}

		return true;
	}

	private static bool IsFinite(Vector3 _value)
	{
		return IsFinite(_value.x) && IsFinite(_value.y) && IsFinite(_value.z);
	}

	private static bool IsFinite(float _value)
	{
		return !float.IsNaN(_value) && !float.IsInfinity(_value);
	}
}
