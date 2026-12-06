using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class GroupFormationLayoutTests
{
	private const float k_Spacing = 1.5f;
	private const float k_Tolerance = 0.0001f;

	private static readonly int[] k_UnitCounts = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 20 };

	[Test]
	public void BuildSlots_AllCountsAndFrontages_ProduceExactlyUnitCountUniqueSlots()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			for (int frontage = 1; frontage <= unitCount; frontage++)
			{
				List<Vector3> slots = Build(unitCount, frontage);
				string context = $"N={unitCount}, F={frontage}";

				Assert.That(slots.Count, Is.EqualTo(unitCount), context);
				Assert.That(new HashSet<Vector3>(slots).Count, Is.EqualTo(unitCount), context);
			}
		}
	}

	[Test]
	public void BuildSlots_FirstRowIsCenteredOnAnchor()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			for (int frontage = 1; frontage <= unitCount; frontage++)
			{
				List<Vector3> slots = Build(unitCount, frontage);
				string context = $"N={unitCount}, F={frontage}";

				int firstRowCount = 0;
				float sumX = 0f;
				foreach (Vector3 slot in slots)
				{
					if (Mathf.Abs(slot.z) > k_Tolerance)
						continue;

					firstRowCount++;
					sumX += slot.x;
				}

				Assert.That(firstRowCount, Is.GreaterThan(0), context);
				Assert.That(sumX / firstRowCount, Is.EqualTo(0f).Within(k_Tolerance), context);
			}
		}
	}

	[Test]
	public void BuildSlots_RowsAreStrictlyBehindInSpacingSteps()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			for (int frontage = 1; frontage <= unitCount; frontage++)
			{
				List<Vector3> slots = Build(unitCount, frontage);
				string context = $"N={unitCount}, F={frontage}";
				List<float> rowDepths = ResolveRowDepths(slots);

				Assert.That(
					rowDepths.Count,
					Is.EqualTo(GroupFormationLayout.ResolveRowCount(unitCount, frontage)),
					context);

				for (int row = 0; row < rowDepths.Count; row++)
				{
					Assert.That(rowDepths[row], Is.EqualTo(-row * k_Spacing).Within(k_Tolerance), $"{context}, row={row}");
				}
			}
		}
	}

	[Test]
	public void BuildSlots_RowsAreBalancedAndNeverWiderThanFrontage()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			for (int frontage = 1; frontage <= unitCount; frontage++)
			{
				List<Vector3> slots = Build(unitCount, frontage);
				string context = $"N={unitCount}, F={frontage}";
				List<int> rowCounts = ResolveRowCounts(slots);

				int min = int.MaxValue;
				int max = int.MinValue;
				foreach (int rowCount in rowCounts)
				{
					min = Mathf.Min(min, rowCount);
					max = Mathf.Max(max, rowCount);
				}

				Assert.That(max - min, Is.LessThanOrEqualTo(1), context);
				Assert.That(max, Is.LessThanOrEqualTo(frontage), context);
			}
		}
	}

	[Test]
	public void BuildSlots_WithinRowSpacingMatchesRequestedSpacing()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			for (int frontage = 1; frontage <= unitCount; frontage++)
			{
				List<Vector3> slots = Build(unitCount, frontage);
				string context = $"N={unitCount}, F={frontage}";

				float? previousX = null;
				float previousDepth = slots[0].z;
				foreach (Vector3 slot in slots)
				{
					if (slot.z < previousDepth - k_Tolerance)
					{
						previousX = null;
						previousDepth = slot.z;
					}

					if (previousX.HasValue)
					{
						float delta = Mathf.Abs(slot.x - previousX.Value);
						Assert.That(delta, Is.EqualTo(k_Spacing).Within(k_Tolerance), context);
					}

					previousX = slot.x;
				}
			}
		}
	}

	[Test]
	public void BuildSlots_MinimumPairwiseDistanceIsAtLeastSpacing()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			for (int frontage = 1; frontage <= unitCount; frontage++)
			{
				List<Vector3> slots = Build(unitCount, frontage);
				string context = $"N={unitCount}, F={frontage}";

				for (int a = 0; a < slots.Count; a++)
				{
					for (int b = a + 1; b < slots.Count; b++)
					{
						Assert.That(
							Vector3.Distance(slots[a], slots[b]),
							Is.GreaterThanOrEqualTo(k_Spacing - k_Tolerance),
							$"{context}, slots {a}/{b}");
					}
				}
			}
		}
	}

	[Test]
	public void BuildSlots_FrontageOne_BuildsColumn()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			List<Vector3> slots = Build(unitCount, 1);
			string context = $"N={unitCount}";

			Assert.That(slots.Count, Is.EqualTo(unitCount), context);
			for (int i = 0; i < slots.Count; i++)
			{
				Assert.That(slots[i].x, Is.EqualTo(0f).Within(k_Tolerance), context);
				Assert.That(slots[i].z, Is.EqualTo(-i * k_Spacing).Within(k_Tolerance), context);
			}
		}
	}

	[Test]
	public void BuildSlots_FrontageEqualsCount_BuildsSingleCenteredRow()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			List<Vector3> slots = Build(unitCount, unitCount);
			string context = $"N={unitCount}";

			Assert.That(slots.Count, Is.EqualTo(unitCount), context);
			for (int i = 0; i < slots.Count; i++)
			{
				float expectedX = (i - (unitCount - 1) * 0.5f) * k_Spacing;
				Assert.That(slots[i].z, Is.EqualTo(0f).Within(k_Tolerance), context);
				Assert.That(slots[i].x, Is.EqualTo(expectedX).Within(k_Tolerance), context);
			}
		}
	}

	[Test]
	public void BuildSlots_TenUnitsFrontageThree_UsesBalancedRows()
	{
		List<int> rowCounts = ResolveRowCounts(Build(10, 3));

		Assert.That(rowCounts, Is.EqualTo(new[] { 3, 3, 2, 2 }));
	}

	[Test]
	public void BuildSlots_SameArguments_AreDeterministic()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			for (int frontage = 1; frontage <= unitCount; frontage++)
			{
				Assert.That(
					Build(unitCount, frontage),
					Is.EqualTo(Build(unitCount, frontage)),
					$"N={unitCount}, F={frontage}");
			}
		}
	}

	[Test]
	public void BuildSlots_ClearsProvidedBuffer()
	{
		var slots = new List<Vector3>();
		for (int i = 0; i < 100; i++)
			slots.Add(Vector3.one * i);

		GroupFormationLayout.BuildSlots(5, 2, k_Spacing, slots);

		Assert.That(slots.Count, Is.EqualTo(5));
	}

	[Test]
	public void BuildSlots_NonPositiveUnitCount_ProducesNoSlots()
	{
		var slots = new List<Vector3> { Vector3.one };

		GroupFormationLayout.BuildSlots(0, 2, k_Spacing, slots);
		Assert.That(slots, Is.Empty);

		slots.Add(Vector3.one);
		GroupFormationLayout.BuildSlots(-3, 2, k_Spacing, slots);
		Assert.That(slots, Is.Empty);
	}

	[Test]
	public void BuildSlots_ClampsFrontageToValidRange()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			Assert.That(
				Build(unitCount, 0),
				Is.EqualTo(Build(unitCount, 1)),
				$"N={unitCount}, F=0");

			Assert.That(
				Build(unitCount, -5),
				Is.EqualTo(Build(unitCount, 1)),
				$"N={unitCount}, F=-5");

			Assert.That(
				Build(unitCount, unitCount + 10),
				Is.EqualTo(Build(unitCount, unitCount)),
				$"N={unitCount}, F=N+10");
		}
	}

	[Test]
	public void ResolveCompactFrontage_ReturnsCeilingSquareRoot()
	{
		var expected = new Dictionary<int, int>
		{
			{ 1, 1 }, { 2, 2 }, { 3, 2 }, { 4, 2 }, { 5, 3 },
			{ 6, 3 }, { 7, 3 }, { 8, 3 }, { 9, 3 }, { 10, 4 }, { 20, 5 },
		};

		foreach (KeyValuePair<int, int> pair in expected)
		{
			Assert.That(
				GroupFormationLayout.ResolveCompactFrontage(pair.Key),
				Is.EqualTo(pair.Value),
				$"N={pair.Key}");
		}
	}

	[Test]
	public void ResolveCompactFrontage_NonPositive_ReturnsZero()
	{
		Assert.That(GroupFormationLayout.ResolveCompactFrontage(0), Is.EqualTo(0));
		Assert.That(GroupFormationLayout.ResolveCompactFrontage(-1), Is.EqualTo(0));
	}

	[Test]
	public void ResolveRowCount_MatchesCeilingDivision()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			for (int frontage = 1; frontage <= unitCount; frontage++)
			{
				int expected = Mathf.CeilToInt((float)unitCount / frontage);
				Assert.That(
					GroupFormationLayout.ResolveRowCount(unitCount, frontage),
					Is.EqualTo(expected),
					$"N={unitCount}, F={frontage}");
			}
		}
	}

	[Test]
	public void BuildSlots_CompactFrontage_ProducesBalancedCompactShape()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			int frontage = GroupFormationLayout.ResolveCompactFrontage(unitCount);
			List<Vector3> slots = Build(unitCount, frontage);
			List<int> rowCounts = ResolveRowCounts(slots);
			string context = $"N={unitCount}, Fcompact={frontage}";

			Assert.That(
				rowCounts.Count,
				Is.EqualTo(GroupFormationLayout.ResolveRowCount(unitCount, frontage)),
				context);

			foreach (int rowCount in rowCounts)
				Assert.That(rowCount, Is.LessThanOrEqualTo(frontage), context);
		}
	}

	private static List<Vector3> Build(int _unitCount, int _frontage)
	{
		var slots = new List<Vector3>();
		GroupFormationLayout.BuildSlots(_unitCount, _frontage, k_Spacing, slots);
		return slots;
	}

	private static List<float> ResolveRowDepths(List<Vector3> _slots)
	{
		var depths = new List<float>();
		float? previous = null;
		foreach (Vector3 slot in _slots)
		{
			if (previous.HasValue && Mathf.Abs(slot.z - previous.Value) <= k_Tolerance)
				continue;

			depths.Add(slot.z);
			previous = slot.z;
		}

		return depths;
	}

	private static List<int> ResolveRowCounts(List<Vector3> _slots)
	{
		var counts = new List<int>();
		int index = 0;
		while (index < _slots.Count)
		{
			float depth = _slots[index].z;
			int count = 0;
			while (index < _slots.Count && Mathf.Abs(_slots[index].z - depth) <= k_Tolerance)
			{
				count++;
				index++;
			}

			counts.Add(count);
		}

		return counts;
	}
}
