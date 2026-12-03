using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

/// <summary>
/// Order-independent semantic fingerprint for vision observation frames.
/// Matches gameplay fields used by Detection / UnitPerception downstream.
/// </summary>
public static class VisionObservationFrameSemantic
{
	#region Public Methods
	public static int ComputeFingerprint(IReadOnlyList<VisionObservation> _frame)
	{
		unchecked
		{
			int count = _frame != null ? _frame.Count : 0;
			int h = 17;
			h = h * 31 + count;
			for (int i = 0; i < count; i++)
				h ^= ComputeObservationFingerprint(_frame[i]);
			return h;
		}
	}

	public static bool FramesEqual(
		IReadOnlyList<VisionObservation> _a,
		IReadOnlyList<VisionObservation> _b)
	{
		int countA = _a != null ? _a.Count : 0;
		int countB = _b != null ? _b.Count : 0;
		if (countA != countB)
			return false;

		if (countA == 0)
			return true;

		int fpA = ComputeFingerprint(_a);
		int fpB = ComputeFingerprint(_b);
		return fpA == fpB;
	}
	#endregion

	#region Private Methods
	private static int ComputeObservationFingerprint(in VisionObservation _observation)
	{
		unchecked
		{
			int targetId = _observation.Target != null
				? RuntimeHelpers.GetHashCode(_observation.Target)
				: 0;
			int h = 17;
			h = h * 31 + targetId;
			h = h * 31 + (_observation.IsVisible ? 1 : 0);
			h = h * 31 + (_observation.HasAimPoint ? 1 : 0);
			h = h * 31 + QuantizeVector(_observation.Position);
			if (_observation.HasAimPoint)
				h = h * 31 + QuantizeVector(_observation.AimPoint);
			h = h * 31 + QuantizeDistanceSq(_observation.DistanceSq);
			h = h * 31 + QuantizeAngle(_observation.FovOffsetDegrees);
			h = h * 31 + QuantizeExposure(_observation.Exposure01);
			h = h * 31 + (int)_observation.Source;
			h = h * 31 + (int)_observation.Zone;
			return h;
		}
	}

	private static int QuantizeVector(Vector3 _value)
	{
		unchecked
		{
			int h = 17;
			h = h * 31 + Mathf.RoundToInt(_value.x * 100f);
			h = h * 31 + Mathf.RoundToInt(_value.y * 100f);
			h = h * 31 + Mathf.RoundToInt(_value.z * 100f);
			return h;
		}
	}

	private static int QuantizeDistanceSq(float _distanceSq)
	{
		return Mathf.RoundToInt(_distanceSq * 10f);
	}

	private static int QuantizeAngle(float _degrees)
	{
		return Mathf.RoundToInt(_degrees * 10f);
	}

	private static int QuantizeExposure(float _exposure01)
	{
		return Mathf.RoundToInt(_exposure01 * 1000f);
	}
	#endregion
}
