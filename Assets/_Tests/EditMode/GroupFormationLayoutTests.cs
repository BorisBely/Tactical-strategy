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
				List<int> rowCounts = ResolveRowCountsByDepth(slots);
				int firstRowCount = rowCounts[0];
				float sumX = 0f;
				for (int i = 0; i < firstRowCount; i++)
					sumX += slots[i].x;

				Assert.That(sumX / firstRowCount, Is.EqualTo(0f).Within(k_Tolerance), context);
			}
		}
	}

	[Test]
	public void BuildSlots_RowsAreStrictlyBehindInDepthOrder()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			for (int frontage = 1; frontage <= unitCount; frontage++)
			{
				List<Vector3> slots = Build(unitCount, frontage);
				string context = $"N={unitCount}, F={frontage}";
				List<int> rowCounts = ResolveRowCountsByDepth(slots);

				Assert.That(
					rowCounts.Count,
					Is.EqualTo(GroupFormationLayout.ResolveRowCount(unitCount, frontage)),
					context);

				int index = 0;
				float previousMinZ = float.MaxValue;
				for (int row = 0; row < rowCounts.Count; row++)
				{
					float rowMinZ = float.MaxValue;
					float rowMaxZ = float.MinValue;
					for (int col = 0; col < rowCounts[row]; col++)
					{
						float z = slots[index].z;
						rowMinZ = Mathf.Min(rowMinZ, z);
						rowMaxZ = Mathf.Max(rowMaxZ, z);
						index++;
					}

					if (row > 0)
					{
						Assert.That(rowMaxZ, Is.LessThan(previousMinZ - k_Tolerance), $"{context}, row={row}");
					}

					previousMinZ = rowMinZ;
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
				List<int> rowCounts = ResolveRowCountsByDepth(slots);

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
	public void BuildSlots_WithinRowSpacingIsAtLeastRequestedSpacing()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			for (int frontage = 1; frontage <= unitCount; frontage++)
			{
				List<Vector3> slots = Build(unitCount, frontage);
				string context = $"N={unitCount}, F={frontage}";
				List<int> rowCounts = ResolveRowCountsByDepth(slots);

				int index = 0;
				for (int row = 0; row < rowCounts.Count; row++)
				{
					var rowXs = new List<float>(rowCounts[row]);
					for (int col = 0; col < rowCounts[row]; col++)
					{
						rowXs.Add(slots[index].x);
						index++;
					}

					rowXs.Sort();
					for (int i = 1; i < rowXs.Count; i++)
					{
						Assert.That(
							rowXs[i] - rowXs[i - 1],
							Is.GreaterThanOrEqualTo(k_Spacing - k_Tolerance),
							$"{context}, row={row}, col={i}");
					}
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
		List<int> rowCounts = ResolveRowCountsByDepth(Build(10, 3));

		Assert.That(rowCounts, Is.EqualTo(new[] { 3, 3, 2, 2 }));
	}

	[Test]
	public void BuildSlots_AutoMiddle_BreaksColumnAlignment()
	{
		List<Vector3> slots = Build(8, 4);
		List<int> rowCounts = ResolveRowCountsByDepth(slots);
		Assert.That(rowCounts, Is.EqualTo(new[] { 4, 4 }));

		float minDifference = float.MaxValue;
		for (int front = 0; front < rowCounts[0]; front++)
		{
			for (int rear = rowCounts[0]; rear < rowCounts[0] + rowCounts[1]; rear++)
				minDifference = Mathf.Min(minDifference, Mathf.Abs(slots[front].x - slots[rear].x));
		}

		Assert.That(
			minDifference,
			Is.GreaterThan(k_Spacing * 0.2f),
			"middle rows should not line up as a strict grid");
	}

	[Test]
	public void BuildSlots_ZeroOrganicStrength_ProducesStrictGrid()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			for (int frontage = 1; frontage <= unitCount; frontage++)
			{
				var slots = new List<Vector3>();
				GroupFormationLayout.BuildSlots(
					unitCount,
					frontage,
					k_Spacing,
					slots,
					GroupFormationPreset.Auto,
					0f);

				int rows = GroupFormationLayout.ResolveRowCount(unitCount, frontage);
				int baseRowCount = unitCount / rows;
				int rowsWithExtra = unitCount % rows;
				int index = 0;
				for (int row = 0; row < rows; row++)
				{
					int rowCount = baseRowCount + (row < rowsWithExtra ? 1 : 0);
					float half = (rowCount - 1) * 0.5f;
					for (int col = 0; col < rowCount; col++)
					{
						float expectedX = (col - half) * k_Spacing;
						float expectedZ = -row * k_Spacing;
						Assert.That(
							slots[index].x,
							Is.EqualTo(expectedX).Within(k_Tolerance),
							$"N={unitCount}, F={frontage}, row={row}, col={col}");
						Assert.That(
							slots[index].z,
							Is.EqualTo(expectedZ).Within(k_Tolerance),
							$"N={unitCount}, F={frontage}, row={row}, col={col}");
						index++;
					}
				}
			}
		}
	}

	[Test]
	public void BuildSlots_FilePreset_BuildsExactColumn()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			List<Vector3> slots = BuildPreset(unitCount, GroupFormationPreset.File);
			Assert.That(slots.Count, Is.EqualTo(unitCount), $"N={unitCount}");
			for (int i = 0; i < slots.Count; i++)
			{
				Assert.That(slots[i].x, Is.EqualTo(0f).Within(k_Tolerance), $"N={unitCount}");
				Assert.That(slots[i].z, Is.EqualTo(-i * k_Spacing).Within(k_Tolerance), $"N={unitCount}");
			}
		}
	}

	[Test]
	public void BuildSlots_LinePreset_BuildsExactCenteredLine()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			List<Vector3> slots = BuildPreset(unitCount, GroupFormationPreset.Line);
			Assert.That(slots.Count, Is.EqualTo(unitCount), $"N={unitCount}");
			for (int i = 0; i < slots.Count; i++)
			{
				float expectedX = (i - (unitCount - 1) * 0.5f) * k_Spacing;
				Assert.That(slots[i].z, Is.EqualTo(0f).Within(k_Tolerance), $"N={unitCount}");
				Assert.That(slots[i].x, Is.EqualTo(expectedX).Within(k_Tolerance), $"N={unitCount}");
			}
		}
	}

	[Test]
	public void BuildSlots_SquadColumnPreset_BuildsTwoWedgesWithoutOverlap()
	{
		foreach (int unitCount in new[] { 5, 6, 7, 8, 9 })
		{
			List<Vector3> slots = BuildPreset(unitCount, GroupFormationPreset.SquadColumn);
			Assert.That(slots.Count, Is.EqualTo(unitCount), $"N={unitCount}");
			Assert.That(slots[0], Is.EqualTo(Vector3.zero), $"N={unitCount}");
			Assert.That(MinPairwiseDistance(slots), Is.GreaterThanOrEqualTo(k_Spacing - k_Tolerance), $"N={unitCount}");

			int frontCount = (unitCount + 1) / 2;
			float frontMinZ = float.MaxValue;
			float rearMaxZ = float.MinValue;
			for (int i = 0; i < frontCount; i++)
				frontMinZ = Mathf.Min(frontMinZ, slots[i].z);
			for (int i = frontCount; i < slots.Count; i++)
				rearMaxZ = Mathf.Max(rearMaxZ, slots[i].z);

			Assert.That(rearMaxZ, Is.LessThan(frontMinZ - k_Tolerance), $"N={unitCount}");
		}
	}

	[Test]
	public void BuildSlots_WedgePreset_PointsForwardAndKeepsSpacing()
	{
		foreach (int unitCount in new[] { 5, 6, 7, 8, 9 })
		{
			List<Vector3> slots = BuildPreset(unitCount, GroupFormationPreset.Wedge);
			Assert.That(slots.Count, Is.EqualTo(unitCount), $"N={unitCount}");
			Assert.That(slots[0], Is.EqualTo(Vector3.zero), $"N={unitCount}");
			Assert.That(MinPairwiseDistance(slots), Is.GreaterThanOrEqualTo(k_Spacing - k_Tolerance), $"N={unitCount}");

			for (int i = 1; i < slots.Count; i++)
				Assert.That(slots[i].z, Is.LessThan(0f), $"N={unitCount}, slot={i}");
		}
	}

	[Test]
	public void BuildSlots_Presets_AreDeterministic()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			foreach (GroupFormationPreset preset in new[]
			         {
				         GroupFormationPreset.Auto,
				         GroupFormationPreset.File,
				         GroupFormationPreset.SquadColumn,
				         GroupFormationPreset.Wedge,
				         GroupFormationPreset.Line,
			         })
			{
				Assert.That(
					BuildPreset(unitCount, preset),
					Is.EqualTo(BuildPreset(unitCount, preset)),
					$"N={unitCount}, preset={preset}");
			}
		}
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
	public void ResolvePresetFrontage_MatchesExpectedValues()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			Assert.That(
				GroupFormationLayout.ResolvePresetFrontage(GroupFormationPreset.File, unitCount),
				Is.EqualTo(1),
				$"N={unitCount}");
			Assert.That(
				GroupFormationLayout.ResolvePresetFrontage(GroupFormationPreset.Line, unitCount),
				Is.EqualTo(unitCount),
				$"N={unitCount}");
			Assert.That(
				GroupFormationLayout.ResolvePresetFrontage(GroupFormationPreset.SquadColumn, unitCount),
				Is.EqualTo(Mathf.Clamp(2, 1, unitCount)),
				$"N={unitCount}");
			Assert.That(
				GroupFormationLayout.ResolvePresetFrontage(GroupFormationPreset.Wedge, unitCount),
				Is.EqualTo(Mathf.Clamp(Mathf.CeilToInt(unitCount * 0.5f), 1, unitCount)),
				$"N={unitCount}");
			Assert.That(
				GroupFormationLayout.ResolvePresetFrontage(GroupFormationPreset.Auto, unitCount),
				Is.EqualTo(GroupFormationLayout.ResolveCompactFrontage(unitCount)),
				$"N={unitCount}");
		}
	}

	[Test]
	public void ResolvePresetRowCount_MatchesExpectedValues()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			Assert.That(
				GroupFormationLayout.ResolvePresetRowCount(GroupFormationPreset.File, unitCount, 1),
				Is.EqualTo(unitCount),
				$"N={unitCount}");
			Assert.That(
				GroupFormationLayout.ResolvePresetRowCount(GroupFormationPreset.Line, unitCount, unitCount),
				Is.EqualTo(1),
				$"N={unitCount}");
			Assert.That(
				GroupFormationLayout.ResolvePresetRowCount(GroupFormationPreset.Wedge, unitCount, 1),
				Is.EqualTo(1 + unitCount / 2),
				$"N={unitCount}");

			int frontCount = (unitCount + 1) / 2;
			int rearCount = unitCount / 2;
			int expectedSquadColumnRows = (1 + frontCount / 2) + (rearCount > 0 ? 1 + rearCount / 2 : 0);
			Assert.That(
				GroupFormationLayout.ResolvePresetRowCount(GroupFormationPreset.SquadColumn, unitCount, 2),
				Is.EqualTo(expectedSquadColumnRows),
				$"N={unitCount}");

			Assert.That(
				GroupFormationLayout.ResolvePresetRowCount(
					GroupFormationPreset.Auto,
					unitCount,
					GroupFormationLayout.ResolveCompactFrontage(unitCount)),
				Is.EqualTo(GroupFormationLayout.ResolveRowCount(
					unitCount,
					GroupFormationLayout.ResolveCompactFrontage(unitCount))),
				$"N={unitCount}");
		}
	}

	[Test]
	public void CyclePreset_FromAuto_StartsAtSquadColumnOrFile()
	{
		Assert.That(
			GroupFormationLayout.CyclePreset(GroupFormationPreset.Auto, 1),
			Is.EqualTo(GroupFormationPreset.SquadColumn));
		Assert.That(
			GroupFormationLayout.CyclePreset(GroupFormationPreset.Auto, -1),
			Is.EqualTo(GroupFormationPreset.File));
	}

	[Test]
	public void CyclePreset_ClampsAtExtremes()
	{
		Assert.That(
			GroupFormationLayout.CyclePreset(GroupFormationPreset.File, -1),
			Is.EqualTo(GroupFormationPreset.File));
		Assert.That(
			GroupFormationLayout.CyclePreset(GroupFormationPreset.Line, 1),
			Is.EqualTo(GroupFormationPreset.Line));
		Assert.That(
			GroupFormationLayout.CyclePreset(GroupFormationPreset.File, 1),
			Is.EqualTo(GroupFormationPreset.SquadColumn));
		Assert.That(
			GroupFormationLayout.CyclePreset(GroupFormationPreset.SquadColumn, 1),
			Is.EqualTo(GroupFormationPreset.Wedge));
		Assert.That(
			GroupFormationLayout.CyclePreset(GroupFormationPreset.Wedge, 1),
			Is.EqualTo(GroupFormationPreset.Line));
		Assert.That(
			GroupFormationLayout.CyclePreset(GroupFormationPreset.Line, -1),
			Is.EqualTo(GroupFormationPreset.Wedge));
	}

	[Test]
	public void BuildSlots_CompactFrontage_ProducesBalancedCompactShape()
	{
		foreach (int unitCount in k_UnitCounts)
		{
			int frontage = GroupFormationLayout.ResolveCompactFrontage(unitCount);
			List<Vector3> slots = Build(unitCount, frontage);
			List<int> rowCounts = ResolveRowCountsByDepth(slots);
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

	private static List<Vector3> BuildPreset(int _unitCount, GroupFormationPreset _preset)
	{
		var slots = new List<Vector3>();
		GroupFormationLayout.BuildSlots(_unitCount, 1, k_Spacing, slots, _preset);
		return slots;
	}

	private static float MinPairwiseDistance(List<Vector3> _slots)
	{
		float min = float.MaxValue;
		for (int a = 0; a < _slots.Count; a++)
		{
			for (int b = a + 1; b < _slots.Count; b++)
				min = Mathf.Min(min, Vector3.Distance(_slots[a], _slots[b]));
		}

		return min;
	}

	private static List<int> ResolveRowCountsByDepth(List<Vector3> _slots)
	{
		var counts = new List<int>();
		if (_slots.Count == 0)
			return counts;

		int currentCount = 0;
		float rowMinZ = _slots[0].z;
		for (int i = 0; i < _slots.Count; i++)
		{
			if (currentCount > 0 && _slots[i].z < rowMinZ - k_Spacing * 0.25f)
			{
				counts.Add(currentCount);
				currentCount = 0;
				rowMinZ = _slots[i].z;
			}

			currentCount++;
			rowMinZ = Mathf.Min(rowMinZ, _slots[i].z);
		}

		counts.Add(currentCount);
		return counts;
	}
}
