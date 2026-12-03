using UnityEngine;

/// <summary>
/// ARCH.2.10.3: resolves Far/Normal/Combat/Critical from combat relevance signals.
/// Adjusts G8 LOD interval inputs only — does not change <see cref="VisionLodMath.IntervalScale"/>.
/// </summary>
public static class VisionFrequencyPolicy
{
	public const float DefaultCombatRelevanceMeters = 80f;
	public const float DefaultFarThreatMeters = 200f;
	public const float DefaultFarDiscoverScale = 2.5f;
	public const float DefaultFarMembershipScale = 2f;
	public const float DefaultCombatDiscoverScale = 0.75f;
	public const float DefaultCombatMembershipScale = 0.85f;
	public const float DefaultNormalDetailIntervalScale = 1.5f;

	public static VisionFrequencyBand ResolveBand(in VisionFrequencyContext _context)
	{
		if (_context.ImmediateScan || _context.HasImmediateThreatWindow)
			return VisionFrequencyBand.Critical;

		if (_context.HasSelectedTarget ||
		    _context.HasRecentlyLostContact ||
		    _context.HasQueuedDetailDue ||
		    _context.HasObservedHostileContact ||
		    _context.CombatWakeActive)
			return VisionFrequencyBand.Combat;

		if (_context.HasAnyOpponent &&
		    _context.NearestOpponentDistanceSq <= _context.PerceptionRangeSq)
			return VisionFrequencyBand.Normal;

		float relevanceSq = _context.CombatRelevanceRangeSq;
		if (relevanceSq > 0f &&
		    _context.NearestOpponentDistanceSq <= relevanceSq)
			return VisionFrequencyBand.Normal;

		float farSq = _context.FarThreatRangeSq;
		if (farSq > 0f &&
		    _context.NearestOpponentDistanceSq > farSq &&
		    !_context.HasAnyOpponent)
			return VisionFrequencyBand.Far;

		if (_context.NearestOpponentDistanceSq > relevanceSq)
			return VisionFrequencyBand.Far;

		return VisionFrequencyBand.Normal;
	}

	public static void ApplyBandToLodContext(VisionFrequencyBand _band, ref VisionLodObserverContext _lod)
	{
		switch (_band)
		{
			case VisionFrequencyBand.Far:
				_lod.DiscoverIntervalSeconds = Mathf.Max(
					0.05f,
					_lod.DiscoverIntervalSeconds * DefaultFarDiscoverScale);
				_lod.MembershipIntervalSeconds = Mathf.Max(
					0.05f,
					_lod.MembershipIntervalSeconds * DefaultFarMembershipScale);
				break;
			case VisionFrequencyBand.Combat:
				_lod.DiscoverIntervalSeconds = Mathf.Max(
					0.05f,
					_lod.DiscoverIntervalSeconds * DefaultCombatDiscoverScale);
				_lod.MembershipIntervalSeconds = Mathf.Max(
					0.05f,
					_lod.MembershipIntervalSeconds * DefaultCombatMembershipScale);
				break;
		}
	}

	public static float CombatRelevanceRangeSq(float _meters) =>
		Mathf.Max(1f, _meters) * Mathf.Max(1f, _meters);

	public static float FarThreatRangeSq(float _meters) =>
		Mathf.Max(1f, _meters) * Mathf.Max(1f, _meters);
}

public struct VisionFrequencyContext
{
	public bool ImmediateScan;
	public bool HasImmediateThreatWindow;
	public bool HasSelectedTarget;
	public bool HasRecentlyLostContact;
	public bool HasQueuedDetailDue;
	public bool HasObservedHostileContact;
	public bool CombatWakeActive;
	public bool HasAnyOpponent;
	public float NearestOpponentDistanceSq;
	public float CombatRelevanceRangeSq;
	public float FarThreatRangeSq;
	public float PerceptionRangeSq;
}
