using System.Collections.Generic;
using UnityEngine;

public enum GroupFormationPreset
{
	Auto = 0,
	File = 1,
	SquadColumn = 2,
	Wedge = 3,
	Line = 4,
}

public static class GroupFormationLayout
{
	private const float kStaggerFraction = 0.5f;
	private const float kBowFraction = 0.12f;
	private const float kRowRaggedFraction = 0.06f;
	private const float kDepthRaggedFraction = 0.03f;
	private const float kSpacingPaddingFraction = 0.08f;
	private const float kDepthPaddingFraction = 0.08f;
	private const float kPresetJitterFraction = 0.06f;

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

	public static int ResolvePresetFrontage(GroupFormationPreset _preset, int _unitCount)
	{
		if (_unitCount <= 0)
			return 0;

		switch (_preset)
		{
			case GroupFormationPreset.File:
				return 1;
			case GroupFormationPreset.SquadColumn:
				return Mathf.Clamp(2, 1, _unitCount);
			case GroupFormationPreset.Wedge:
				return Mathf.Clamp(Mathf.CeilToInt(_unitCount * 0.5f), 1, _unitCount);
			case GroupFormationPreset.Line:
				return _unitCount;
			default:
				return ResolveCompactFrontage(_unitCount);
		}
	}

	public static int ResolvePresetRowCount(GroupFormationPreset _preset, int _unitCount, int _frontage)
	{
		if (_unitCount <= 0)
			return 0;

		switch (_preset)
		{
			case GroupFormationPreset.File:
				return _unitCount;
			case GroupFormationPreset.Line:
				return 1;
			case GroupFormationPreset.SquadColumn:
				return ResolveWedgeRowCount((_unitCount + 1) / 2) + ResolveWedgeRowCount(_unitCount / 2);
			case GroupFormationPreset.Wedge:
				return ResolveWedgeRowCount(_unitCount);
			default:
				return ResolveRowCount(_unitCount, _frontage);
		}
	}

	public static GroupFormationPreset CyclePreset(GroupFormationPreset _current, int _direction)
	{
		if (_direction == 0)
			return _current;

		int step = _direction > 0 ? 1 : -1;
		int index;
		switch (_current)
		{
			case GroupFormationPreset.File:
				index = 1;
				break;
			case GroupFormationPreset.SquadColumn:
				index = 2;
				break;
			case GroupFormationPreset.Wedge:
				index = 3;
				break;
			case GroupFormationPreset.Line:
				index = 4;
				break;
			default:
				return _direction > 0 ? GroupFormationPreset.SquadColumn : GroupFormationPreset.File;
		}

		index = Mathf.Clamp(index + step, 1, 4);
		return (GroupFormationPreset)index;
	}

	public static string ResolvePresetLabel(GroupFormationPreset _preset)
	{
		switch (_preset)
		{
			case GroupFormationPreset.File:
				return "Файл";
			case GroupFormationPreset.SquadColumn:
				return "Походная колонна";
			case GroupFormationPreset.Wedge:
				return "Клин";
			case GroupFormationPreset.Line:
				return "Шеренга";
			default:
				return "Свободный";
		}
	}

	public static void BuildSlots(
		int _unitCount,
		int _frontage,
		float _spacing,
		List<Vector3> _output,
		GroupFormationPreset _preset = GroupFormationPreset.Auto,
		float _organicStrength = 1f)
	{
		if (_output == null)
			return;

		_output.Clear();
		if (_unitCount <= 0)
			return;

		float strength = Mathf.Clamp01(_organicStrength);
		switch (_preset)
		{
			case GroupFormationPreset.File:
				BuildFileSlots(_unitCount, _spacing, _output);
				break;
			case GroupFormationPreset.SquadColumn:
				BuildSquadColumnSlots(_unitCount, _spacing, strength, _output);
				break;
			case GroupFormationPreset.Wedge:
				BuildWedgeSlots(_unitCount, _spacing, strength, _output);
				break;
			case GroupFormationPreset.Line:
				BuildLineSlots(_unitCount, _spacing, _output);
				break;
			default:
				BuildAutoSlots(_unitCount, _frontage, _spacing, strength, _output);
				break;
		}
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

	private static void BuildFileSlots(int _unitCount, float _spacing, List<Vector3> _output)
	{
		float spacing = Mathf.Max(0.0001f, _spacing);
		if (_output.Capacity < _unitCount)
			_output.Capacity = _unitCount;

		for (int i = 0; i < _unitCount; i++)
			_output.Add(new Vector3(0f, 0f, -i * spacing));
	}

	private static void BuildLineSlots(int _unitCount, float _spacing, List<Vector3> _output)
	{
		float spacing = Mathf.Max(0.0001f, _spacing);
		float half = (_unitCount - 1) * 0.5f;
		if (_output.Capacity < _unitCount)
			_output.Capacity = _unitCount;

		for (int i = 0; i < _unitCount; i++)
			_output.Add(new Vector3((i - half) * spacing, 0f, 0f));
	}

	private static void BuildWedgeSlots(int _unitCount, float _spacing, float _strength, List<Vector3> _output)
	{
		float spacing = Mathf.Max(0.0001f, _spacing);
		if (_output.Capacity < _unitCount)
			_output.Capacity = _unitCount;

		int seedBase = unchecked(_unitCount * 73856093 ^ 12345);
		for (int i = 0; i < _unitCount; i++)
			AddWedgeSlot(i, spacing, Vector3.zero, _strength, seedBase, _output);
	}

	private static void BuildSquadColumnSlots(int _unitCount, float _spacing, float _strength, List<Vector3> _output)
	{
		float spacing = Mathf.Max(0.0001f, _spacing);
		int frontCount = (_unitCount + 1) / 2;
		int rearCount = _unitCount / 2;
		int frontDepth = frontCount / 2;
		float rearZ = -(frontDepth * spacing + 1.25f * spacing);
		int seedBase = unchecked(_unitCount * 83492791 ^ 424242);

		if (_output.Capacity < _unitCount)
			_output.Capacity = _unitCount;

		for (int i = 0; i < frontCount; i++)
			AddWedgeSlot(i, spacing, Vector3.zero, _strength, seedBase, _output);

		for (int i = 0; i < rearCount; i++)
			AddWedgeSlot(i, spacing, new Vector3(0f, 0f, rearZ), _strength, seedBase + 7777, _output);
	}

	private static void AddWedgeSlot(
		int _index,
		float _spacing,
		Vector3 _origin,
		float _strength,
		int _seedBase,
		List<Vector3> _output)
	{
		Vector3 local = ResolveWedgeOffset(_index, _spacing);
		if (_index > 0 && _strength > 0.0001f)
		{
			int seed = unchecked(_seedBase + _index * 19349663);
			local.x += (Hash01(seed) - 0.5f) * kPresetJitterFraction * _spacing * _strength;
			local.z += (Hash01(seed ^ 0x5bd1e995) - 0.5f) * kDepthRaggedFraction * _spacing * _strength;
		}

		_output.Add(_origin + local);
	}

	private static Vector3 ResolveWedgeOffset(int _index, float _spacing)
	{
		if (_index <= 0)
			return Vector3.zero;

		int rank = (_index + 1) / 2;
		float side = (_index & 1) != 0 ? -1f : 1f;
		return new Vector3(side * rank * _spacing * 0.7f, 0f, -rank * _spacing);
	}

	private static int ResolveWedgeRowCount(int _unitCount)
	{
		if (_unitCount <= 0)
			return 0;

		return 1 + _unitCount / 2;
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
