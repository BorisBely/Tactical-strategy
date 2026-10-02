using UnityEngine;

/// <summary>
/// Quiet-contact gate for the 4 Hz detection tick (docs §7 #2). A contact
/// whose inputs did not change is not recomputed: formulas untouched, they
/// just run when something actually moved. Skipping is EXACT (not an
/// approximation) because every skipped output is a proven fixed point:
/// saturated progress under consistent Q stays clamped, capped identity
/// confidence stays capped, idempotent memory writes repeat themselves,
/// and time-driven branches (RecentlyLost timer, sound/shared decay,
/// memory decay while Lost) are excluded from skipping by construction.
/// Pure math, EditMode-tested.
/// </summary>
public static class DetectionQuietGate
{
	/// <summary>Threat High band edge (25 m) squared — matches IdentityKnowledgeMath.</summary>
	public const float HighThreatRangeSq = 625f;

	/// <summary>Threat Medium band edge (80 m) squared — matches IdentityKnowledgeMath.</summary>
	public const float MediumThreatRangeSq = 6400f;

	/// <summary>Q quantization for the fingerprint: 2% steps.</summary>
	public const float QQuantizeSteps = 50f;

	/// <summary>Distance threat band from squared distance (no sqrt): 0 High / 1 Medium / 2 Low.</summary>
	public static int DistBandForSq(float _distanceSq)
	{
		if (_distanceSq <= HighThreatRangeSq)
			return 0;
		if (_distanceSq <= MediumThreatRangeSq)
			return 1;
		return 2;
	}

	/// <summary>
	/// Saturated progress under consistent Q is a clamp fixed point:
	/// reintegrating changes nothing, so the tick body can be skipped.
	/// Top pin (grow or hold → stays 1) and bottom pin (decay → stays 0)
	/// are both exact; the mid band always recomputes.
	/// </summary>
	public static bool ProgressPinned(float _progress, float _q, float _loseThreshold)
	{
		if (_progress >= 1f)
			return _q > _loseThreshold;
		if (_progress <= 0f)
			return _q <= _loseThreshold;
		return false;
	}

	/// <summary>
	/// Input fingerprint: observed flag, affiliation cue, quantized Q,
	/// distance threat band, committed identity. Any change re-arms the tick.
	/// </summary>
	public static int Fingerprint(
		bool _observed,
		ObservableAffiliation _cue,
		float _q,
		float _distanceSq,
		PerceivedIdentity _identity)
	{
		int fp = _observed ? 1 : 0;
		fp |= (Mathf.Clamp((int)_cue, 0, 7) & 7) << 1;
		fp |= (Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(_q) * QQuantizeSteps), 0, 50)) << 4;
		fp |= (DistBandForSq(Mathf.Max(0f, _distanceSq)) & 3) << 10;
		fp |= (Mathf.Clamp((int)_identity, 0, 3) & 3) << 12;
		return fp;
	}
}
