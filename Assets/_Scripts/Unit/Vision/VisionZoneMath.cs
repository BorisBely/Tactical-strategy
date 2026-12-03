using UnityEngine;

/// <summary>
/// Pure focused/peripheral eye-zone classification. No physics, no allocations.
/// </summary>
public static class VisionZoneMath
{
	public static bool TryClassify(
		float _distanceMeters,
		float _absAngleDegrees,
		float _focusedRangeMeters,
		float _focusedHalfDegrees,
		float _peripheralRangeMeters,
		float _peripheralHalfDegrees,
		out VisionObservationZone _zone)
	{
		float distance = Mathf.Max(0f, _distanceMeters);
		float angle = Mathf.Abs(_absAngleDegrees);

		if (distance <= Mathf.Max(0.01f, _focusedRangeMeters) + 0.01f &&
		    angle <= Mathf.Max(0.01f, _focusedHalfDegrees) + 0.01f)
		{
			_zone = VisionObservationZone.Focused;
			return true;
		}

		if (distance <= Mathf.Max(0.01f, _peripheralRangeMeters) + 0.01f &&
		    angle <= Mathf.Max(0.01f, _peripheralHalfDegrees) + 0.01f)
		{
			_zone = VisionObservationZone.Peripheral;
			return true;
		}

		_zone = VisionObservationZone.Focused;
		return false;
	}
}
