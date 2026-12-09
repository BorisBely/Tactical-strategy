using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class GroupCohesionMathTests
{
	private const float k_Tolerance = 0.001f;

	[Test]
	public void ProjectOntoPolyline_StraightPath_ReturnsDistanceAndLateralOffset()
	{
		var path = new List<Vector3>
		{
			new Vector3(0f, 0f, 0f),
			new Vector3(10f, 0f, 0f),
		};
		int hint = 0;

		float progress = GroupCohesionMath.ProjectOntoPolyline(
			path,
			new Vector3(2f, 0f, 1f),
			ref hint,
			out float lateral);

		Assert.That(progress, Is.EqualTo(2f).Within(k_Tolerance));
		Assert.That(lateral, Is.EqualTo(1f).Within(k_Tolerance));
		Assert.That(hint, Is.EqualTo(0));
	}

	[Test]
	public void ProjectOntoPolyline_CornerPath_AccumulatesSegmentLength()
	{
		var path = new List<Vector3>
		{
			new Vector3(0f, 0f, 0f),
			new Vector3(5f, 0f, 0f),
			new Vector3(5f, 0f, 5f),
		};
		int hint = 0;

		float progress = GroupCohesionMath.ProjectOntoPolyline(
			path,
			new Vector3(5f, 0f, 3f),
			ref hint,
			out float lateral);

		Assert.That(progress, Is.EqualTo(8f).Within(k_Tolerance));
		Assert.That(lateral, Is.EqualTo(0f).Within(k_Tolerance));
		Assert.That(hint, Is.EqualTo(1));
	}

	[Test]
	public void ProjectOntoPolyline_EmptyAndSinglePointPaths_AreSafe()
	{
		int hint = 0;
		Assert.That(
			GroupCohesionMath.ProjectOntoPolyline(new List<Vector3>(), Vector3.zero, ref hint),
			Is.EqualTo(0f));

		var single = new List<Vector3> { new Vector3(1f, 0f, 1f) };
		float progress = GroupCohesionMath.ProjectOntoPolyline(
			single,
			new Vector3(2f, 0f, 1f),
			ref hint,
			out float lateral);
		Assert.That(progress, Is.EqualTo(0f));
		Assert.That(lateral, Is.EqualTo(1f).Within(k_Tolerance));
	}

	[Test]
	public void ResolveMedian_OddAndEvenCounts()
	{
		var values = new List<float> { 5f, 1f, 3f };
		Assert.That(GroupCohesionMath.ResolveMedian(values, 3), Is.EqualTo(3f));

		values = new List<float> { 1f, 4f, 2f, 3f };
		Assert.That(GroupCohesionMath.ResolveMedian(values, 4), Is.EqualTo(2.5f));
		Assert.That(GroupCohesionMath.ResolveMedian(values, 0), Is.EqualTo(0f));
	}

	[Test]
	public void ResolveAheadMultiplier_OnlySlowsUnitsAhead()
	{
		Assert.That(
			GroupCohesionMath.ResolveAheadMultiplier(5f, 10f, 1f, 0.1f, 0.35f),
			Is.EqualTo(1f));

		Assert.That(
			GroupCohesionMath.ResolveAheadMultiplier(10.5f, 10f, 1f, 0.1f, 0.35f),
			Is.EqualTo(1f));

		float ahead = GroupCohesionMath.ResolveAheadMultiplier(15f, 10f, 1f, 0.1f, 0.35f);
		Assert.That(ahead, Is.LessThan(1f));
		Assert.That(ahead, Is.GreaterThan(0.35f));

		Assert.That(
			GroupCohesionMath.ResolveAheadMultiplier(100f, 10f, 1f, 0.1f, 0.35f),
			Is.EqualTo(0.35f).Within(k_Tolerance));
	}

	[Test]
	public void BlendMultiplier_MovesTowardTargetWithoutOvershoot()
	{
		float blended = GroupCohesionMath.BlendMultiplier(1f, 0.5f, 2f, 0.1f);
		Assert.That(blended, Is.LessThan(1f));
		Assert.That(blended, Is.GreaterThanOrEqualTo(0.5f));

		Assert.That(
			GroupCohesionMath.BlendMultiplier(0.5f, 1f, 100f, 1f),
			Is.EqualTo(1f));
	}
}

public sealed class GroupDestinationResolverTests
{
	private static GroupNavMeshSampler MakeSampler(System.Func<Vector3, bool> _isValid)
	{
		return (Vector3 _requested, float _radius, int _areaMask, out Vector3 _resolved) =>
		{
			_resolved = _requested;
			return _isValid(_requested);
		};
	}

	[Test]
	public void ResolveLayout_AllPointsValid_ReturnsRequestedFrontage()
	{
		var local = new List<Vector3>();
		var world = new List<Vector3>();
		var statuses = new List<GroupSlotResolveStatus>();

		GroupLayoutResolution result = GroupDestinationResolver.ResolveLayout(
			6,
			3,
			2f,
			Vector3.zero,
			Vector3.forward,
			-1,
			0.5f,
			2,
			local,
			world,
			statuses,
			MakeSampler(_point => true));

		Assert.That(result.EffectiveFrontage, Is.EqualTo(3));
		Assert.That(result.ValidCount, Is.EqualTo(6));
		Assert.That(result.HasFailures, Is.False);
		Assert.That(local.Count, Is.EqualTo(6));
		Assert.That(world.Count, Is.EqualTo(6));
		Assert.That(statuses.Count, Is.EqualTo(6));

		foreach (GroupSlotResolveStatus status in statuses)
			Assert.That(status, Is.EqualTo(GroupSlotResolveStatus.Valid));
	}

	[Test]
	public void ResolveLayout_NarrowCorridor_ReducesFrontage()
	{
		var local = new List<Vector3>();
		var world = new List<Vector3>();
		var statuses = new List<GroupSlotResolveStatus>();

		GroupLayoutResolution result = GroupDestinationResolver.ResolveLayout(
			4,
			4,
			2f,
			Vector3.zero,
			Vector3.forward,
			-1,
			0.5f,
			3,
			local,
			world,
			statuses,
			MakeSampler(_point => Mathf.Abs(_point.x) <= 0.25f));

		Assert.That(result.EffectiveFrontage, Is.EqualTo(1));
		Assert.That(result.ValidCount, Is.EqualTo(4));
		Assert.That(result.HasFailures, Is.False);
	}

	[Test]
	public void ResolveLayout_NoNavMesh_ReportsFailures()
	{
		var local = new List<Vector3>();
		var world = new List<Vector3>();
		var statuses = new List<GroupSlotResolveStatus>();

		GroupLayoutResolution result = GroupDestinationResolver.ResolveLayout(
			3,
			2,
			1.5f,
			Vector3.zero,
			Vector3.forward,
			-1,
			0.5f,
			1,
			local,
			world,
			statuses,
			MakeSampler(_point => false));

		Assert.That(result.ValidCount, Is.EqualTo(0));
		Assert.That(result.HasFailures, Is.True);
		Assert.That(statuses.Count, Is.EqualTo(3));
		foreach (GroupSlotResolveStatus status in statuses)
			Assert.That(status, Is.EqualTo(GroupSlotResolveStatus.Failed));
	}

	[Test]
	public void ResolveLayout_PresetAllValid_KeepsRequestedPreset()
	{
		var local = new List<Vector3>();
		var world = new List<Vector3>();
		var statuses = new List<GroupSlotResolveStatus>();

		GroupLayoutResolution result = GroupDestinationResolver.ResolveLayout(
			6,
			2,
			2f,
			Vector3.zero,
			Vector3.forward,
			-1,
			0.5f,
			2,
			local,
			world,
			statuses,
			MakeSampler(_point => true),
			GroupFormationPreset.SquadColumn);

		Assert.That(result.ValidCount, Is.EqualTo(6));
		Assert.That(result.EffectivePreset, Is.EqualTo(GroupFormationPreset.SquadColumn));
		Assert.That(result.HasFailures, Is.False);
	}

	[Test]
	public void ResolveLayout_PresetDoesNotFit_FallsBackToAuto()
	{
		var local = new List<Vector3>();
		var world = new List<Vector3>();
		var statuses = new List<GroupSlotResolveStatus>();

		GroupLayoutResolution result = GroupDestinationResolver.ResolveLayout(
			4,
			2,
			2f,
			Vector3.zero,
			Vector3.forward,
			-1,
			0.5f,
			0,
			local,
			world,
			statuses,
			MakeSampler(_point => Mathf.Abs(_point.x) <= 2.5f),
			GroupFormationPreset.Line);

		Assert.That(result.ValidCount, Is.EqualTo(4));
		Assert.That(result.EffectivePreset, Is.EqualTo(GroupFormationPreset.Auto));
		Assert.That(result.HasFailures, Is.False);
	}

	[Test]
	public void ResolveLayout_CollapsedSlots_AreRejectedAsDuplicates()
	{
		var local = new List<Vector3>();
		var world = new List<Vector3>();
		var statuses = new List<GroupSlotResolveStatus>();

		GroupNavMeshSampler collapsedSampler = (Vector3 _requested, float _radius, int _areaMask, out Vector3 _resolved) =>
		{
			_resolved = Vector3.zero;
			return true;
		};

		GroupLayoutResolution result = GroupDestinationResolver.ResolveLayout(
			3,
			3,
			1.5f,
			Vector3.zero,
			Vector3.forward,
			-1,
			0.5f,
			0,
			local,
			world,
			statuses,
			collapsedSampler);

		Assert.That(result.ValidCount, Is.EqualTo(1));
		Assert.That(statuses[0], Is.EqualTo(GroupSlotResolveStatus.Valid));
		Assert.That(statuses[1], Is.EqualTo(GroupSlotResolveStatus.Duplicate));
		Assert.That(statuses[2], Is.EqualTo(GroupSlotResolveStatus.Duplicate));
	}

	[Test]
	public void TryResolveSlot_ProjectedPoint_IsReportedAdjusted()
	{
		Vector3 requested = new Vector3(0.5f, 0f, 0f);
		GroupNavMeshSampler sampler = (Vector3 _candidate, float _radius, int _areaMask, out Vector3 _resolved) =>
		{
			_resolved = _candidate;
			return _candidate.x <= 0.25f;
		};

		bool ok = GroupDestinationResolver.TryResolveSlot(
			requested,
			-1,
			0.5f,
			0f,
			null,
			Vector3.right,
			Vector3.forward,
			sampler,
			out Vector3 resolved,
			out GroupSlotResolveStatus status);

		Assert.That(ok, Is.True);
		Assert.That(status, Is.EqualTo(GroupSlotResolveStatus.Adjusted));
		Assert.That(resolved.x, Is.LessThanOrEqualTo(0.26f));
	}

	[Test]
	public void TryResolveSlot_NoCandidate_ReturnsFalseAndFailed()
	{
		bool ok = GroupDestinationResolver.TryResolveSlot(
			Vector3.zero,
			-1,
			0.5f,
			0f,
			null,
			Vector3.right,
			Vector3.forward,
			MakeSampler(_point => false),
			out _,
			out GroupSlotResolveStatus status);

		Assert.That(ok, Is.False);
		Assert.That(status, Is.EqualTo(GroupSlotResolveStatus.Failed));
	}
}

public sealed class GroupSlotAssignmentTests
{
	[Test]
	public void AssignInitial_AssignsEveryUnitOnce()
	{
		var units = new List<Vector3>
		{
			new Vector3(-2f, 0f, 0f),
			new Vector3(0f, 0f, 0f),
			new Vector3(2f, 0f, 0f),
		};
		var slots = new List<Vector3>
		{
			new Vector3(-2f, 0f, -1f),
			new Vector3(0f, 0f, -1f),
			new Vector3(2f, 0f, -1f),
		};
		var mapping = new int[3];

		GroupSlotAssignment.AssignInitial(units, slots, Vector3.forward, mapping);

		Assert.That(mapping, Is.EqualTo(new[] { 0, 1, 2 }));
	}

	[Test]
	public void AssignInitial_LargeGroup_ProducesUniqueSlots()
	{
		var units = new List<Vector3>();
		var slots = new List<Vector3>();
		for (int i = 0; i < 20; i++)
		{
			units.Add(new Vector3((i % 5) * 2f, 0f, -(i / 5) * 2f));
			slots.Add(new Vector3((i % 4) * 2f, 0f, -(i / 4) * 2f));
		}

		var mapping = new int[20];
		GroupSlotAssignment.AssignInitial(units, slots, Vector3.forward, mapping);

		var used = new HashSet<int>();
		foreach (int slot in mapping)
			Assert.That(used.Add(slot), Is.True);

		Assert.That(mapping.Length, Is.EqualTo(20));
	}

	[Test]
	public void ReassignToNewSlots_KeepsRelativeOrder()
	{
		var previous = new List<Vector3>
		{
			new Vector3(-2f, 0f, 0f),
			new Vector3(0f, 0f, 0f),
			new Vector3(2f, 0f, 0f),
			new Vector3(0f, 0f, -2f),
		};
		var newSlots = new List<Vector3>
		{
			new Vector3(-2f, 0f, 0f),
			new Vector3(2f, 0f, 0f),
			new Vector3(-2f, 0f, -2f),
			new Vector3(2f, 0f, -2f),
		};
		var previousMapping = new List<int> { 0, 1, 2, 3 };
		var mapping = new int[4];

		GroupSlotAssignment.ReassignToNewSlots(
			previous,
			newSlots,
			previousMapping,
			Vector3.forward,
			mapping);

		Assert.That(mapping[0], Is.EqualTo(0));
		Assert.That(mapping[2], Is.EqualTo(1));

		var used = new HashSet<int>();
		foreach (int slot in mapping)
			Assert.That(used.Add(slot), Is.True);
	}
}

public sealed class GroupMovePreviewTests
{
	[Test]
	public void Matches_WithinThresholds_IsTrue()
	{
		var preview = new GroupMovePreview
		{
			IsBuilt = true,
			UnitCount = 4,
			Frontage = 2,
			Spacing = 1.5f,
			Anchor = Vector3.zero,
			Forward = Vector3.forward,
		};

		Assert.That(
			preview.Matches(
				4, 2, 1.5f,
				new Vector3(0.1f, 0f, 0f),
				Quaternion.Euler(0f, 3f, 0f) * Vector3.forward,
				false,
				0.15f,
				5f),
			Is.True);
	}

	[Test]
	public void Matches_PresetChange_IsFalse()
	{
		var preview = new GroupMovePreview
		{
			IsBuilt = true,
			UnitCount = 4,
			Frontage = 2,
			Preset = GroupFormationPreset.Auto,
			OrganicStrength = 1f,
			Spacing = 1.5f,
			Anchor = Vector3.zero,
			Forward = Vector3.forward,
		};

		Assert.That(
			preview.Matches(
				4, 2, 1.5f,
				Vector3.zero,
				Vector3.forward,
				false,
				0.15f,
				5f,
				GroupFormationPreset.SquadColumn),
			Is.False);

		Assert.That(
			preview.Matches(
				4, 2, 1.5f,
				Vector3.zero,
				Vector3.forward,
				false,
				0.15f,
				5f,
				GroupFormationPreset.Auto,
				0.5f),
			Is.False);
	}

	[Test]
	public void Matches_LargeAnchorOrAngleChange_IsFalse()
	{
		var preview = new GroupMovePreview
		{
			IsBuilt = true,
			UnitCount = 4,
			Frontage = 2,
			Spacing = 1.5f,
			Anchor = Vector3.zero,
			Forward = Vector3.forward,
		};

		Assert.That(
			preview.Matches(
				4, 2, 1.5f,
				new Vector3(1f, 0f, 0f),
				Vector3.forward,
				false,
				0.15f,
				5f),
			Is.False);

		Assert.That(
			preview.Matches(
				4, 2, 1.5f,
				Vector3.zero,
				Quaternion.Euler(0f, 20f, 0f) * Vector3.forward,
				false,
				0.15f,
				5f),
			Is.False);
	}
}
