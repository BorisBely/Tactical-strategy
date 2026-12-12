using UnityEngine;

/// <summary>
/// Pure reaction model for combat detection acquired from continuous visual evidence.
/// Even a clear new contact requires a short human-scale recognition interval; a known
/// target is reacquired by DetectionProcessor through HasDetectionHistory instead.
/// Attention shortens recognition but cannot bypass the quality gate or minimum reaction.
/// Progress stays normalized 0..1 for existing consumers.
/// </summary>
public static class DetectionReactionMath
{
	#region Constants
	/// <summary>At or above this Q the fastest new-contact recognition time is used.</summary>
	public const float FastDetectQuality = 0.70f;

	/// <summary>Below or at this Q no evidence time accumulates (legacy acquire gate).</summary>
	public const float MinAcquireQuality = 0.25f;

	/// <summary>Focused attention cannot reduce a new-contact reaction below this floor.</summary>
	public const float MinReactionSeconds = 0.12f;

	/// <summary>One evidence frame cannot claim more continuous observation than this.</summary>
	public const float MaxEvidenceDtSeconds = 0.5f;

	private static readonly float[] s_QualityAnchors =
	{
		0.70f, 0.55f, 0.40f, 0.30f, 0.25f
	};

	private static readonly float[] s_AcquireTimeAnchors =
	{
		0.18f, 0.32f, 0.60f, 1.00f, 1.40f
	};
	#endregion

	#region Public Methods
	/// <summary>
	/// Seconds of continuous observation required by Q. Negative means the quality
	/// gate forbids growth. Reacquire of known contacts is handled separately.
	/// </summary>
	public static float ResolveAcquireSeconds(float _quality, float _attentionMultiplier)
	{
		float q = Mathf.Clamp01(_quality);
		if (q <= MinAcquireQuality)
			return -1f;

		float seconds = q >= FastDetectQuality
			? s_AcquireTimeAnchors[0]
			: InterpolateAcquireSeconds(q);
		float attention = AttentionMath.ClampMultiplier(_attentionMultiplier);
		return Mathf.Max(MinReactionSeconds, seconds / attention);
	}

	public static float IntegrateProgress(
		float _progress,
		float _quality,
		float _dt,
		float _attentionMultiplier,
		float _acquireThreshold = DetectionQualityMath.DefaultAcquireThreshold,
		float _loseThreshold = DetectionQualityMath.DefaultLoseThreshold,
		float _lossTimeSeconds = DetectionQualityMath.DefaultLossTime)
	{
		if (_dt <= 0f)
			return Mathf.Clamp01(_progress);

		float q = Mathf.Clamp01(_quality);
		float acquire = Mathf.Clamp01(_acquireThreshold);
		float lose = Mathf.Clamp(_loseThreshold, 0f, acquire);
		float dt = Mathf.Min(_dt, MaxEvidenceDtSeconds);

		if (q > acquire)
		{
			float seconds = ResolveAcquireSeconds(q, _attentionMultiplier);
			if (seconds <= 0f)
				return Mathf.Clamp01(_progress);
			return Mathf.Clamp01(_progress + dt / seconds);
		}

		if (q > lose)
			return Mathf.Clamp01(_progress);

		float lossRate = 1f / Mathf.Max(0.1f, _lossTimeSeconds);
		return Mathf.Clamp01(_progress - (1f - q) * lossRate * dt);
	}
	#endregion

	#region Private Methods
	private static float InterpolateAcquireSeconds(float _quality)
	{
		for (int i = 0; i < s_QualityAnchors.Length - 1; i++)
		{
			float highQ = s_QualityAnchors[i];
			float lowQ = s_QualityAnchors[i + 1];
			if (_quality >= lowQ - 1e-6f)
			{
				float t = Mathf.InverseLerp(highQ, lowQ, _quality);
				return Mathf.Lerp(s_AcquireTimeAnchors[i], s_AcquireTimeAnchors[i + 1], t);
			}
		}

		return s_AcquireTimeAnchors[s_AcquireTimeAnchors.Length - 1];
	}
	#endregion
}
