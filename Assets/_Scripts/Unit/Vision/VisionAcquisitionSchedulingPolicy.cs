using UnityEngine;

/// <summary>
/// Pure coarse-scan scheduling for the acquisition path.
/// An opponent already inside perception range earns a short Watch pass that can
/// promote a new coarse candidate to Detail immediately. Observers without such
/// an opponent keep the existing Idle/Cheap/Far LOD chain.
/// </summary>
public static class VisionAcquisitionSchedulingPolicy
{
	#region Constants
	public const float DefaultWatchIntervalSeconds = 0.20f;
	public const float MinWatchIntervalSeconds = 0.15f;
	public const float MaxWatchIntervalSeconds = 0.30f;

	/// <summary>New coarse candidate: Detail is due now, not after the legacy 0.35 s queue.</summary>
	public const float NewCandidateDetailDelaySeconds = 0f;
	#endregion

	#region Public Methods
	public static bool ShouldUseWatch(
		bool _hasAnyOpponent,
		float _nearestOpponentDistanceSq,
		float _perceptionRangeSq,
		VisionFrequencyBand _band,
		bool _hasOpponentInCoarseFov = true)
	{
		if (!_hasAnyOpponent)
			return false;
		if (_band == VisionFrequencyBand.Far)
			return false;
		if (_perceptionRangeSq <= 0f)
			return false;
		if (!_hasOpponentInCoarseFov)
			return false;
		return _nearestOpponentDistanceSq <= _perceptionRangeSq;
	}

	public static float ResolveWatchIntervalSeconds(float _configuredSeconds)
	{
		float value = _configuredSeconds > 0f
			? _configuredSeconds
			: DefaultWatchIntervalSeconds;
		return Mathf.Clamp(value, MinWatchIntervalSeconds, MaxWatchIntervalSeconds);
	}

	public static float ResolveWatchDelaySeconds(float _configuredSeconds)
	{
		return ResolveWatchIntervalSeconds(_configuredSeconds) *
		       Mathf.Max(0.01f, PerformanceIsolation.PerceptionThrottleMul);
	}

	public static bool ShouldScheduleImmediateFollowUp(bool _addedNewCoarseCandidate)
	{
		return _addedNewCoarseCandidate;
	}
	#endregion
}
