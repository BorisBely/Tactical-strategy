using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class CampHomeAssignment
{
	public UnitId UnitId;
	public int HomeIndex = -1;
	public int GroupIndex = -1;
	public bool AtHome;
}

public static class CampHomeDistributor
{
	public const int GroupCount = 16;

	private static readonly int[] s_DefaultCapacities = { 4, 4, 4, 4, 4, 4, 3, 3, 3, 3, 2, 2, 2, 2, 2, 2 };

	private static readonly Vector3[][] s_DefaultPositions =
	{
		new[] { new Vector3(-16.5f, 0f, -14f), new Vector3(-16.5f, 0f, -11f), new Vector3(-16.5f, 0f, -8f), new Vector3(-16.5f, 0f, -5f) },
		new[] { new Vector3(16.5f, 0f, 6f), new Vector3(16.5f, 0f, 9f), new Vector3(16.5f, 0f, 12f), new Vector3(16.5f, 0f, 15f) },
		new[] { new Vector3(-33.5f, 0f, 6f), new Vector3(-33.5f, 0f, 10f), new Vector3(-33.5f, 0f, 14f), new Vector3(-33.5f, 0f, 18f) },
		new[] { new Vector3(33.5f, 0f, 6f), new Vector3(33.5f, 0f, 10f), new Vector3(33.5f, 0f, 14f), new Vector3(33.5f, 0f, 18f) },
		new[] { new Vector3(-30f, 0f, 38f), new Vector3(-26f, 0f, 38f), new Vector3(-22f, 0f, 38f), new Vector3(-18f, 0f, 38f) },
		new[] { new Vector3(18f, 0f, 38f), new Vector3(22f, 0f, 38f), new Vector3(26f, 0f, 38f), new Vector3(30f, 0f, 38f) },
		new[] { new Vector3(-34f, 0f, -32f), new Vector3(-34f, 0f, -28f), new Vector3(-34f, 0f, -24f) },
		new[] { new Vector3(34f, 0f, -32f), new Vector3(34f, 0f, -27f), new Vector3(34f, 0f, -22f) },
		new[] { new Vector3(-12f, 0f, 30f), new Vector3(-9f, 0f, 30f), new Vector3(-6f, 0f, 30f) },
		new[] { new Vector3(6f, 0f, 30f), new Vector3(9f, 0f, 30f), new Vector3(12f, 0f, 30f) },
		new[] { new Vector3(-30f, 0f, -40f), new Vector3(-26f, 0f, -40f) },
		new[] { new Vector3(26f, 0f, -40f), new Vector3(30f, 0f, -40f) },
		new[] { new Vector3(-10f, 0f, 8f), new Vector3(-13f, 0f, 8f) },
		new[] { new Vector3(10f, 0f, 8f), new Vector3(13f, 0f, 8f) },
		new[] { new Vector3(-16.5f, 0f, 24f), new Vector3(-16.5f, 0f, 27f) },
		new[] { new Vector3(16.5f, 0f, 24f), new Vector3(16.5f, 0f, 27f) }
	};

	public static int MarkerCount => 48;

	public static int GroupCapacity(int _groupIndex)
	{
		if (_groupIndex < 0 || _groupIndex >= GroupCount)
			return 0;
		return s_DefaultCapacities[_groupIndex];
	}

	public static int[] CreateDefaultCapacities()
	{
		return (int[])s_DefaultCapacities.Clone();
	}

	public static Vector3 DefaultMarkerPosition(int _groupIndex, int _slotIndex)
	{
		if (_groupIndex < 0 || _groupIndex >= GroupCount)
			return Vector3.zero;

		Vector3[] group = s_DefaultPositions[_groupIndex];
		int clamped = Mathf.Clamp(_slotIndex, 0, group.Length - 1);
		return group[clamped];
	}

	public static void Assign(
		int[] _groupCapacities,
		IReadOnlyList<UnitId> _allUnits,
		IReadOnlyList<UnitId> _freeUnitIds,
		int _seed,
		List<CampHomeAssignment> _result)
	{
		if (_result == null)
			return;

		_result.Clear();
		if (_allUnits == null || _allUnits.Count == 0 || _groupCapacities == null || _groupCapacities.Length == 0)
			return;

		int[] capacities = new int[_groupCapacities.Length];
		int[] groupStarts = new int[_groupCapacities.Length];
		int markerCount = 0;
		for (int i = 0; i < _groupCapacities.Length; i++)
		{
			capacities[i] = Mathf.Max(0, _groupCapacities[i]);
			groupStarts[i] = markerCount;
			markerCount += capacities[i];
		}

		Dictionary<UnitId, int> unitIndexById = new Dictionary<UnitId, int>(_allUnits.Count);
		for (int i = 0; i < _allUnits.Count; i++)
		{
			UnitId id = _allUnits[i];
			if (!id.IsEmpty && !unitIndexById.ContainsKey(id))
				unitIndexById.Add(id, i);
		}

		int[] unitHome = new int[_allUnits.Count];
		int[] unitGroup = new int[_allUnits.Count];
		for (int i = 0; i < unitHome.Length; i++)
		{
			unitHome[i] = -1;
			unitGroup[i] = -1;
		}

		var freeIndices = new List<int>(_freeUnitIds != null ? _freeUnitIds.Count : 0);
		if (_freeUnitIds != null)
		{
			for (int i = 0; i < _freeUnitIds.Count; i++)
			{
				UnitId id = _freeUnitIds[i];
				if (id.IsEmpty || !unitIndexById.TryGetValue(id, out int unitIndex))
					continue;
				if (freeIndices.Contains(unitIndex))
					continue;
				freeIndices.Add(unitIndex);
			}
		}

		var freeAtHome = new bool[_allUnits.Count];
		var random = new System.Random(_seed);
		Shuffle(freeIndices, random);
		List<int> clusterSizes = BuildClusterSizes(freeIndices.Count, random);

		var groupOrder = new List<int>(capacities.Length);
		for (int i = 0; i < capacities.Length; i++)
		{
			if (capacities[i] > 0)
				groupOrder.Add(i);
		}
		Shuffle(groupOrder, random);

		clusterSizes.Sort((a, b) => b.CompareTo(a));
		var groupUsed = new bool[capacities.Length];
		var groupCursor = new int[capacities.Length];
		int freeCursor = 0;
		for (int c = 0; c < clusterSizes.Count && freeCursor < freeIndices.Count; c++)
		{
			int remainingCluster = clusterSizes[c];
			while (remainingCluster > 0 && freeCursor < freeIndices.Count)
			{
				int chosenGroup = -1;
				int chosenCapacity = int.MaxValue;
				for (int g = 0; g < groupOrder.Count; g++)
				{
					int candidate = groupOrder[g];
					if (groupUsed[candidate])
						continue;
					int candidateCapacity = capacities[candidate];
					if (candidateCapacity < remainingCluster)
						continue;
					if (candidateCapacity < chosenCapacity)
					{
						chosenGroup = candidate;
						chosenCapacity = candidateCapacity;
					}
				}

				if (chosenGroup < 0)
				{
					for (int g = 0; g < groupOrder.Count; g++)
					{
						int candidate = groupOrder[g];
						if (groupUsed[candidate])
							continue;
						if (capacities[candidate] > chosenCapacity)
							continue;
						chosenGroup = candidate;
						chosenCapacity = capacities[candidate];
					}
				}

				if (chosenGroup < 0 || chosenCapacity <= 0)
					break;

				groupUsed[chosenGroup] = true;
				int take = Mathf.Min(remainingCluster, chosenCapacity);
				for (int placed = 0; placed < take && freeCursor < freeIndices.Count; placed++)
				{
					int unitIndex = freeIndices[freeCursor++];
					int homeIndex = groupStarts[chosenGroup] + groupCursor[chosenGroup];
					groupCursor[chosenGroup]++;
					unitHome[unitIndex] = homeIndex;
					unitGroup[unitIndex] = chosenGroup;
					freeAtHome[unitIndex] = true;
				}

				remainingCluster -= take;
			}
		}

		var remainingMarkers = new List<int>(markerCount);
		for (int g = 0; g < capacities.Length; g++)
		{
			for (int slot = groupCursor[g]; slot < capacities[g]; slot++)
				remainingMarkers.Add(groupStarts[g] + slot);
		}
		Shuffle(remainingMarkers, random);

		int markerCursor = 0;
		for (int i = 0; i < _allUnits.Count; i++)
		{
			if (unitHome[i] >= 0)
				continue;
			if (markerCursor >= remainingMarkers.Count)
				break;

			int homeIndex = remainingMarkers[markerCursor++];
			unitHome[i] = homeIndex;
			unitGroup[i] = ResolveGroupForMarker(groupStarts, capacities, homeIndex);
		}

		for (int i = 0; i < _allUnits.Count; i++)
		{
			_result.Add(new CampHomeAssignment
			{
				UnitId = _allUnits[i],
				HomeIndex = unitHome[i],
				GroupIndex = unitGroup[i],
				AtHome = freeAtHome[i]
			});
		}
	}

	private static List<int> BuildClusterSizes(int _freeCount, System.Random _random)
	{
		var sizes = new List<int>(Mathf.Max(1, _freeCount / 2 + 1));
		int remaining = _freeCount;
		while (remaining > 0)
		{
			int size;
			if (remaining <= 4)
			{
				size = remaining;
			}
			else
			{
				size = _random.Next(2, 5);
				if (remaining - size == 1)
					size = size < 4 ? size + 1 : size - 1;
			}

			sizes.Add(size);
			remaining -= size;
		}

		return sizes;
	}

	private static int ResolveGroupForMarker(int[] _groupStarts, int[] _capacities, int _homeIndex)
	{
		for (int g = 0; g < _capacities.Length; g++)
		{
			if (_homeIndex >= _groupStarts[g] && _homeIndex < _groupStarts[g] + _capacities[g])
				return g;
		}

		return -1;
	}

	private static void Shuffle<T>(IList<T> _list, System.Random _random)
	{
		for (int i = _list.Count - 1; i > 0; i--)
		{
			int j = _random.Next(i + 1);
			T value = _list[i];
			_list[i] = _list[j];
			_list[j] = value;
		}
	}
}
