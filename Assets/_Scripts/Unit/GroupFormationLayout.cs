using System.Collections.Generic;
using UnityEngine;

public static class GroupFormationLayout
{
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

	public static void BuildSlots(int _unitCount, int _frontage, float _spacing, List<Vector3> _output)
	{
		if (_output == null)
			return;

		_output.Clear();
		if (_unitCount <= 0)
			return;

		int frontage = Mathf.Clamp(_frontage, 1, _unitCount);
		float spacing = Mathf.Max(0.0001f, _spacing);
		int rows = Mathf.CeilToInt((float)_unitCount / frontage);
		int baseRowCount = _unitCount / rows;
		int rowsWithExtra = _unitCount % rows;

		if (_output.Capacity < _unitCount)
			_output.Capacity = _unitCount;

		for (int row = 0; row < rows; row++)
		{
			int rowCount = baseRowCount + (row < rowsWithExtra ? 1 : 0);
			float rowCenterOffset = (rowCount - 1) * 0.5f;
			float z = -row * spacing;

			for (int column = 0; column < rowCount; column++)
			{
				float x = (column - rowCenterOffset) * spacing;
				_output.Add(new Vector3(x, 0f, z));
			}
		}
	}
}
