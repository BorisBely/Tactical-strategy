using System.Collections.Generic;
using UnityEngine;

public static class GroupSlotAssignment
{
	public const int MinCostMaxUnits = 8;

	public static void AssignInitial(
		IReadOnlyList<Vector3> _unitPositions,
		IReadOnlyList<Vector3> _slotWorldPositions,
		Vector3 _forward,
		int[] _unitToSlot)
	{
		if (_unitToSlot == null)
			return;

		for (int i = 0; i < _unitToSlot.Length; i++)
			_unitToSlot[i] = -1;

		int unitCount = _unitPositions?.Count ?? 0;
		int slotCount = _slotWorldPositions?.Count ?? 0;
		int count = Mathf.Min(unitCount, slotCount);
		if (count <= 0 || _unitToSlot.Length < count)
			return;

		Vector3 forward = _forward;
		forward.y = 0f;
		if (forward.sqrMagnitude < 0.0001f)
			forward = Vector3.forward;
		forward.Normalize();
		Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;

		if (count <= MinCostMaxUnits)
		{
			AssignMinCost(_unitPositions, _slotWorldPositions, _unitToSlot, count);
			return;
		}

		AssignOrdered(_unitPositions, _slotWorldPositions, forward, right, _unitToSlot, count);
	}

	public static void ReassignToNewSlots(
		IReadOnlyList<Vector3> _previousSlotPositions,
		IReadOnlyList<Vector3> _newSlotWorldPositions,
		IReadOnlyList<int> _previousUnitToSlot,
		Vector3 _forward,
		int[] _unitToSlot)
	{
		if (_unitToSlot == null)
			return;

		for (int i = 0; i < _unitToSlot.Length; i++)
			_unitToSlot[i] = -1;

		int unitCount = _previousSlotPositions?.Count ?? 0;
		int slotCount = _newSlotWorldPositions?.Count ?? 0;
		int count = Mathf.Min(unitCount, slotCount);
		if (count <= 0 || _unitToSlot.Length < count)
			return;

		if (count <= MinCostMaxUnits)
		{
			AssignMinCost(_previousSlotPositions, _newSlotWorldPositions, _unitToSlot, count);
			return;
		}

		Vector3 forward = _forward;
		forward.y = 0f;
		if (forward.sqrMagnitude < 0.0001f)
			forward = Vector3.forward;
		forward.Normalize();
		Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;

		var units = new List<int>(count);
		for (int i = 0; i < count; i++)
			units.Add(i);
		units.Sort((_a, _b) =>
		{
			int slotA = _previousUnitToSlot != null && _a < _previousUnitToSlot.Count
				? _previousUnitToSlot[_a]
				: _a;
			int slotB = _previousUnitToSlot != null && _b < _previousUnitToSlot.Count
				? _previousUnitToSlot[_b]
				: _b;
			if (slotA != slotB)
				return slotA.CompareTo(slotB);
			return _a.CompareTo(_b);
		});

		var slots = new List<int>(slotCount);
		for (int i = 0; i < slotCount; i++)
			slots.Add(i);
		slots.Sort((_a, _b) =>
		{
			float depthA = Vector3.Dot(_newSlotWorldPositions[_a], forward);
			float depthB = Vector3.Dot(_newSlotWorldPositions[_b], forward);
			if (!Mathf.Approximately(depthA, depthB))
				return depthB.CompareTo(depthA);
			float sideA = Vector3.Dot(_newSlotWorldPositions[_a], right);
			float sideB = Vector3.Dot(_newSlotWorldPositions[_b], right);
			return sideA.CompareTo(sideB);
		});

		for (int i = 0; i < count; i++)
			_unitToSlot[units[i]] = slots[i];
	}

	private static void AssignMinCost(
		IReadOnlyList<Vector3> _unitPositions,
		IReadOnlyList<Vector3> _slotPositions,
		int[] _unitToSlot,
		int _count)
	{
		int size = Mathf.Max(_count, _slotPositions.Count);
		const float dummyCost = 1_000_000f;
		var cost = new float[size, size];
		for (int row = 0; row < size; row++)
		{
			for (int col = 0; col < size; col++)
			{
				if (row < _count && col < _slotPositions.Count)
					cost[row, col] = PlanarSqrDistance(_unitPositions[row], _slotPositions[col]);
				else if (row >= _count && col < _slotPositions.Count)
					cost[row, col] = 0f;
				else
					cost[row, col] = dummyCost;
			}
		}

		int[] slotForUnit = SolveMinCostAssignment(cost, size);
		for (int unit = 0; unit < _count; unit++)
		{
			int slot = slotForUnit[unit];
			if (slot >= 0 && slot < _slotPositions.Count)
				_unitToSlot[unit] = slot;
		}
	}

	private static void AssignOrdered(
		IReadOnlyList<Vector3> _unitPositions,
		IReadOnlyList<Vector3> _slotPositions,
		Vector3 _forward,
		Vector3 _right,
		int[] _unitToSlot,
		int _count)
	{
		var units = new List<int>(_count);
		for (int i = 0; i < _count; i++)
			units.Add(i);
		units.Sort((_a, _b) => CompareByDepthThenSide(_unitPositions[_a], _unitPositions[_b], _forward, _right));

		var slots = new List<int>(_slotPositions.Count);
		for (int i = 0; i < _slotPositions.Count; i++)
			slots.Add(i);
		slots.Sort((_a, _b) => CompareByDepthThenSide(_slotPositions[_a], _slotPositions[_b], _forward, _right));

		for (int i = 0; i < _count; i++)
			_unitToSlot[units[i]] = slots[i];
	}

	private static int CompareByDepthThenSide(Vector3 _a, Vector3 _b, Vector3 _forward, Vector3 _right)
	{
		float depthA = Vector3.Dot(_a, _forward);
		float depthB = Vector3.Dot(_b, _forward);
		if (!Mathf.Approximately(depthA, depthB))
			return depthB.CompareTo(depthA);

		float sideA = Vector3.Dot(_a, _right);
		float sideB = Vector3.Dot(_b, _right);
		return sideA.CompareTo(sideB);
	}

	private static float PlanarSqrDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return dx * dx + dz * dz;
	}

	private static int[] SolveMinCostAssignment(float[,] _cost, int _size)
	{
		int n = _size;
		var u = new float[n + 1];
		var v = new float[n + 1];
		var p = new int[n + 1];
		var way = new int[n + 1];

		for (int i = 1; i <= n; i++)
		{
			p[0] = i;
			int j0 = 0;
			var minv = new float[n + 1];
			var used = new bool[n + 1];
			for (int j = 0; j <= n; j++)
				minv[j] = float.MaxValue;

			do
			{
				used[j0] = true;
				int i0 = p[j0];
				float delta = float.MaxValue;
				int j1 = 0;
				for (int j = 1; j <= n; j++)
				{
					if (used[j])
						continue;

					float cur = _cost[i0 - 1, j - 1] - u[i0] - v[j];
					if (cur < minv[j])
					{
						minv[j] = cur;
						way[j] = j0;
					}

					if (minv[j] < delta)
					{
						delta = minv[j];
						j1 = j;
					}
				}

				for (int j = 0; j <= n; j++)
				{
					if (used[j])
					{
						u[p[j]] += delta;
						v[j] -= delta;
					}
					else
					{
						minv[j] -= delta;
					}
				}

				j0 = j1;
			}
			while (p[j0] != 0);

			do
			{
				int j1 = way[j0];
				p[j0] = p[j1];
				j0 = j1;
			}
			while (j0 != 0);
		}

		var result = new int[n];
		for (int j = 1; j <= n; j++)
		{
			if (p[j] != 0)
				result[p[j] - 1] = j - 1;
		}

		return result;
	}
}
