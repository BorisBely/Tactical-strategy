using System.Collections.Generic;
using UnityEngine;

public static class GroupFormationLayout
{
	private const float kStaggerFraction = 0.5f;
	private const float kBowFraction = 0.12f;
	private const float kRowRaggedFraction = 0.06f;
	private const float kDepthRaggedFraction = 0.03f;
	private const float kSpacingPaddingFraction = 0.08f;
	private const float kDepthPaddingFraction = 0.08f;

	public static int ResolveCompactFrontage(int _unitCount)
	{
		if (_unitCount <= 0)
			return 0;

		return Mathf.CeilToInt(Mathf.Sqrt(_unitCount));
	}

	public static int ResolveRowCount(int _unitCount, int _frontage)
	{
		if (_unitCount <= 0)
			return 0;

		int frontage = Mathf.Clamp(_frontage, 1, _unitCount);
		return Mathf.CeilToInt((float)_unitCount / frontage);
	}

	public static void BuildSlots(
		int _unitCount,
		int _frontage,
		float _spacing,
		List<Vector3> _output,
		float _organicStrength = 1f)
	{
		if (_output == null)
			return;

		_output.Clear();
		if (_unitCount <= 0)
			return;

		BuildAutoSlots(
			_unitCount,
			_frontage,
			_spacing,
			Mathf.Clamp01(_organicStrength),
			_output);
	}

	private static void BuildAutoSlots(
		int _unitCount,
		int _frontage,
		float _spacing,
		float _strength,
		List<Vector3> _output)
	{
		int frontage = Mathf.Clamp(_frontage, 1, _unitCount);
		float spacing = Mathf.Max(0.0001f, _spacing);
		float shape = ResolveShapeStrength(_unitCount, frontage) * _strength;
		float effectiveSpacing = spacing * (1f + kSpacingPaddingFraction * shape);
		float depthStep = effectiveSpacing * (1f + kDepthPaddingFraction * shape);
		int rows = Mathf.CeilToInt((float)_unitCount / frontage);
		int baseRowCount = _unitCount / rows;
		int rowsWithExtra = _unitCount % rows;

		if (_output.Capacity < _unitCount)
			_output.Capacity = _unitCount;

		for (int row = 0; row < rows; row++)
		{
			int rowCount = baseRowCount + (row < rowsWithExtra ? 1 : 0);
			float half = (rowCount - 1) * 0.5f;
			float rowOffsetX = 0f;
			float rowRaggedX = 0f;
			int rowSeed = unchecked((row * 73856093) ^ (_unitCount * 19349663) ^ (frontage * 83492791));

			if (row > 0 && shape > 0.0001f)
			{
				if ((row & 1) != 0)
					rowOffsetX = kStaggerFraction * effectiveSpacing * shape;

				rowRaggedX = (Hash01(rowSeed) - 0.5f) * kRowRaggedFraction * effectiveSpacing * shape;
			}

			for (int col = 0; col < rowCount; col++)
			{
				float x = (col - half) * effectiveSpacing + rowOffsetX + rowRaggedX;
				float side = half > 0.0001f ? Mathf.Abs(col - half) / half : 0f;
				float z = -row * depthStep - kBowFraction * effectiveSpacing * shape * side * side;

				if (row > 0 && shape > 0.0001f)
				{
					int seed = unchecked((row * 73856093) ^ (col * 19349663) ^ (_unitCount * 83492791) ^ (frontage * 65939));
					z += (Hash01(seed) - 0.5f) * kDepthRaggedFraction * depthStep * shape;
				}

				_output.Add(new Vector3(x, 0f, z));
			}
		}
	}

	private static float ResolveShapeStrength(int _unitCount, int _frontage)
	{
		if (_unitCount <= 1)
			return 0f;

		float ratio = (float)(_frontage - 1) / (_unitCount - 1);
		return Mathf.Sin(Mathf.PI * Mathf.Clamp01(ratio));
	}

	private static float Hash01(int _seed)
	{
		unchecked
		{
			uint hash = (uint)_seed;
			hash ^= hash >> 16;
			hash *= 2246822519u;
			hash ^= hash >> 13;
			hash *= 3266489917u;
			hash ^= hash >> 16;
			return (hash & 0xFFFFFFu) / 16777215f;
		}
	}
}
