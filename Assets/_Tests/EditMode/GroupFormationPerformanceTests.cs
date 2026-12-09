using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;

public sealed class GroupFormationPerformanceTests
{
	private const float k_Spacing = 1.5f;

	private static GroupNavMeshSampler AllValidSampler =>
		(Vector3 _requested, float _radius, int _areaMask, out Vector3 _resolved) =>
		{
			_resolved = _requested;
			return true;
		};

	[Test]
	public void BuildSlots_ReusedBuffer_DoesNotAllocate(
		[Values(6, 20, 50)] int _unitCount)
	{
		int frontage = GroupFormationLayout.ResolveCompactFrontage(_unitCount);
		var slots = new List<Vector3>(_unitCount);

		for (int i = 0; i < 32; i++)
			GroupFormationLayout.BuildSlots(_unitCount, frontage, k_Spacing, slots);

		long before = System.GC.GetAllocatedBytesForCurrentThread();
		for (int i = 0; i < 500; i++)
			GroupFormationLayout.BuildSlots(_unitCount, frontage, k_Spacing, slots);
		long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

		TestContext.Progress.WriteLine(
			$"[FormationPerf] BuildSlots N={_unitCount} allocated={allocated} B slots={slots.Count}");
		Assert.That(allocated, Is.LessThan(4096), "BuildSlots should reuse the provided buffer");
	}

	[Test]
	public void BuildSlots_Presets_ReusedBuffer_DoesNotAllocate(
		[Values(6, 20, 50)] int _unitCount)
	{
		var slots = new List<Vector3>(_unitCount);
		var presets = new[]
		{
			GroupFormationPreset.File,
			GroupFormationPreset.SquadColumn,
			GroupFormationPreset.Wedge,
			GroupFormationPreset.Line,
		};

		foreach (GroupFormationPreset preset in presets)
		{
			for (int i = 0; i < 32; i++)
				GroupFormationLayout.BuildSlots(_unitCount, 1, k_Spacing, slots, preset);

			long before = System.GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 200; i++)
				GroupFormationLayout.BuildSlots(_unitCount, 1, k_Spacing, slots, preset);
			long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

			TestContext.Progress.WriteLine(
				$"[FormationPerf] BuildSlots preset={preset} N={_unitCount} allocated={allocated} B slots={slots.Count}");
			Assert.That(allocated, Is.LessThan(4096), $"preset={preset} should reuse the provided buffer");
		}
	}

	[Test]
	public void AssignInitial_LargeGroup_StaysWithinPreviewBudget()
	{
		const int unitCount = 50;
		var units = new List<Vector3>(unitCount);
		var slots = new List<Vector3>(unitCount);
		for (int i = 0; i < unitCount; i++)
		{
			units.Add(new Vector3((i % 10) * k_Spacing, 0f, -(i / 10) * k_Spacing));
			slots.Add(new Vector3(((i + 3) % 10) * k_Spacing, 0f, -((i + 3) / 10) * k_Spacing));
		}

		var mapping = new int[unitCount];
		for (int i = 0; i < 8; i++)
			GroupSlotAssignment.AssignInitial(units, slots, Vector3.forward, mapping);

		long before = System.GC.GetAllocatedBytesForCurrentThread();
		var watch = Stopwatch.StartNew();
		for (int i = 0; i < 200; i++)
			GroupSlotAssignment.AssignInitial(units, slots, Vector3.forward, mapping);
		watch.Stop();
		long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

		TestContext.Progress.WriteLine(
			$"[FormationPerf] AssignInitial N={unitCount} time={watch.Elapsed.TotalMilliseconds:F1}ms allocated={allocated} B");
		Assert.That(watch.Elapsed.TotalMilliseconds, Is.LessThan(2000.0), "assignment is too slow");
		Assert.That(allocated, Is.LessThan(8 * 1024 * 1024), "assignment allocates too much");
	}

	[Test]
	public void ResolveLayout_LargeGroup_StaysWithinPreviewBudget()
	{
		const int unitCount = 50;
		var local = new List<Vector3>(unitCount);
		var world = new List<Vector3>(unitCount);
		var statuses = new List<GroupSlotResolveStatus>(unitCount);
		GroupNavMeshSampler sampler = AllValidSampler;

		GroupDestinationResolver.ResolveLayout(
			unitCount,
			GroupFormationLayout.ResolveCompactFrontage(unitCount),
			k_Spacing,
			Vector3.zero,
			Vector3.forward,
			-1,
			0.5f,
			2,
			local,
			world,
			statuses,
			sampler);

		long before = System.GC.GetAllocatedBytesForCurrentThread();
		var watch = Stopwatch.StartNew();
		for (int i = 0; i < 100; i++)
		{
			GroupDestinationResolver.ResolveLayout(
				unitCount,
				GroupFormationLayout.ResolveCompactFrontage(unitCount),
				k_Spacing,
				Vector3.zero,
				Vector3.forward,
				-1,
				0.5f,
				2,
				local,
				world,
				statuses,
				sampler);
		}

		watch.Stop();
		long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

		TestContext.Progress.WriteLine(
			$"[FormationPerf] ResolveLayout N={unitCount} time={watch.Elapsed.TotalMilliseconds:F1}ms allocated={allocated} B");
		Assert.That(watch.Elapsed.TotalMilliseconds, Is.LessThan(3000.0), "slot resolution is too slow");
		Assert.That(allocated, Is.LessThan(16 * 1024 * 1024), "slot resolution allocates too much");
	}

	[Test]
	public void ProgressMath_HighFrequency_StaysCheap()
	{
		var path = new List<Vector3>(64);
		path.Add(new Vector3(0f, 0f, 0f));
		path.Add(new Vector3(10f, 0f, 0f));
		path.Add(new Vector3(10f, 0f, 10f));
		path.Add(new Vector3(0f, 0f, 10f));

		var values = new List<float>(64) { 1f, 2f, 3f, 4f, 5f, 6f };
		int hint = 0;

		for (int i = 0; i < 100; i++)
			GroupCohesionMath.ProjectOntoPolyline(path, Vector3.zero, ref hint, out _);

		long before = System.GC.GetAllocatedBytesForCurrentThread();
		var watch = Stopwatch.StartNew();
		for (int i = 0; i < 2000; i++)
		{
			GroupCohesionMath.ProjectOntoPolyline(
				path,
				new Vector3(i % 10, 0f, (i * 2) % 10),
				ref hint,
				out _);
			GroupCohesionMath.ResolveMedian(values, values.Count);
		}

		watch.Stop();
		long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

		TestContext.Progress.WriteLine(
			$"[FormationPerf] ProgressMath iterations=2000 time={watch.Elapsed.TotalMilliseconds:F1}ms allocated={allocated} B");
		Assert.That(watch.Elapsed.TotalMilliseconds, Is.LessThan(500.0), "progress math is too slow");
		Assert.That(allocated, Is.LessThan(256 * 1024), "progress math allocates too much");
	}
}
