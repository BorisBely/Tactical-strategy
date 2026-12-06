using System.Collections.Generic;
using UnityEngine;

public static class GroupCohesionMath
{
	public static float ProjectOntoPolyline(
		IReadOnlyList<Vector3> _path,
		Vector3 _position,
		ref int _segmentHint)
	{
		return ProjectOntoPolyline(_path, _position, ref _segmentHint, out float _);
	}

	public static float ProjectOntoPolyline(
		IReadOnlyList<Vector3> _path,
		Vector3 _position,
		ref int _segmentHint,
		out float _lateralDistance)
	{
		_lateralDistance = float.MaxValue;
		if (_path == null || _path.Count == 0)
			return 0f;
		if (_path.Count == 1)
		{
			_lateralDistance = PlanarDistance(_path[0], _position);
			return 0f;
		}

		if (_segmentHint < 0 || _segmentHint >= _path.Count - 1)
			_segmentHint = 0;

		float bestSqr = float.MaxValue;
		float bestAlong = 0f;
		int bestSegment = 0;
		float accumulated = 0f;

		for (int i = 0; i < _path.Count - 1; i++)
		{
			Vector3 start = _path[i];
			Vector3 end = _path[i + 1];
			Vector3 segment = end - start;
			float segmentSqr = segment.sqrMagnitude;
			float t = 0f;
			if (segmentSqr > 0.000001f)
				t = Mathf.Clamp01(Vector3.Dot(_position - start, segment) / segmentSqr);

			Vector3 closest = start + segment * t;
			float sqr = PlanarSqrDistance(closest, _position);
			float segmentLength = Mathf.Sqrt(segmentSqr);
			if (sqr < bestSqr)
			{
				bestSqr = sqr;
				bestSegment = i;
				bestAlong = accumulated + segmentLength * t;
			}

			accumulated += segmentLength;
		}

		_segmentHint = bestSegment;
		_lateralDistance = Mathf.Sqrt(bestSqr);
		return bestAlong;
	}

	public static float ResolveMedian(List<float> _values, int _count)
	{
		if (_values == null || _count <= 0)
			return 0f;
		if (_count == 1)
			return _values[0];

		_values.Sort(0, _count, Comparer<float>.Default);
		int middle = _count / 2;
		if ((_count & 1) == 1)
			return _values[middle];

		return (_values[middle - 1] + _values[middle]) * 0.5f;
	}

	public static float ResolveAheadMultiplier(
		float _progress,
		float _median,
		float _deadzone,
		float _gainPerMeter,
		float _minimumMultiplier)
	{
		float excess = _progress - _median - Mathf.Max(0f, _deadzone);
		if (excess <= 0f)
			return 1f;

		return Mathf.Clamp(
			1f - excess * Mathf.Max(0f, _gainPerMeter),
			Mathf.Clamp01(_minimumMultiplier),
			1f);
	}

	public static float BlendMultiplier(float _current, float _target, float _ratePerSecond, float _deltaTime)
	{
		if (_ratePerSecond <= 0f || _deltaTime <= 0f)
			return Mathf.Clamp01(_target);

		return Mathf.MoveTowards(
			Mathf.Clamp01(_current),
			Mathf.Clamp01(_target),
			Mathf.Max(0f, _ratePerSecond) * Mathf.Max(0f, _deltaTime));
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		return Mathf.Sqrt(PlanarSqrDistance(_a, _b));
	}

	private static float PlanarSqrDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return dx * dx + dz * dz;
	}
}
