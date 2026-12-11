using UnityEngine;

/// <summary>
/// Pure reaction model for combat detection acquired from continuous visual evidence.
/// High quality is detected on the first valid observation; lower quality uses a short
/// explicit time table instead of the legacy AcquireTime/exponent curve.
/// Attention divides the acquire time but can never bypass the quality gate.
/// Progress stays normalized 0..1 for existing consumers.
/// </summary>
public static class DetectionReactionMath
{
	#region Constants
	/// <summary>First observation is Detected immediately at or above this Q.</summary>
	public const float InstantDetectQuality = 0.70f;

	/// <summary>Below or at this Q no evidence time accumulates (legacy acquire gate).</summary>
	public const float MinAcquireQuality = 0.25f;

	/// <summary>One evidence frame cannot claim more continuous observation than this.</summary>
	public const float MaxEvidenceDtSeconds = 0.5f;

	private static readonly float[] s_QualityAnchors =
	{
		0.70f, 0.55f, 0.40f, 0.30f, 0.25f
	};

	private static readonly float[] s_AcquireTimeAnchors =
	{
		0.00f, 0.12f, 0.30f, 0.60f, 0.90f
	};
	#endregion

	#region Public Methods
	public static bool DetectsOnFirstObservation(float _quality)
	{
		return Mathf.Clamp01(_quality) >= InstantDetectQuality;
	}

	/// <summary>
	/// Seconds of continuous observation required by Q. Negative means the quality
	/// gate forbids growth. Zero means instant detection.
	/// </summary>
	public static float ResolveAcquireSeconds(float _quality, float _attentionMultiplier)
	{
		float q = Mathf.Clamp01(_quality);
		if (q >= InstantDetectQuality)
			return 0f;
		if (q <= MinAcquireQuality)
			return -1f;

		float seconds = InterpolateAcquireSeconds(q);
		float attention = AttentionMath.ClampMultiplier(_attentionMultiplier);
		return Mathf.Max(0.01f, seconds / attention);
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

		if (q >= InstantDetectQuality)
			return 1f;

		if (q > acquire)
		{
			float seconds = ResolveAcquireSeconds(q, _attentionMultiplier);
			if (seconds <= 0f)
				return 1f;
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
