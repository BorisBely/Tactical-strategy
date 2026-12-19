using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class CampSquadLayoutTests
{
	[Test]
	public void Layout_NinePads_InLineWithSingleFront()
	{
		Assert.That(CampSquadLayoutSolver.PadCount, Is.EqualTo(9));
		float expectedX = -40f;
		float lineZ = CampSquadLayoutSolver.ResolvePadCenter(0).z;
		for (int pad = 0; pad < CampSquadLayoutSolver.PadCount; pad++)
		{
			Vector3 center = CampSquadLayoutSolver.ResolvePadCenter(pad);
			Assert.That(center.x, Is.EqualTo(expectedX).Within(0.001f));
			Assert.That(center.z, Is.EqualTo(lineZ).Within(0.001f));
			Assert.That(CampSquadLayoutSolver.PadIndexForSquadNumber(pad + 1), Is.EqualTo(pad));
			expectedX += 10f;
		}

		Assert.That(CampSquadLayoutSolver.PadFront, Is.EqualTo(Vector3.forward));
		Assert.That(CampSquadLayoutSolver.UnitSlotsPerPad, Is.EqualTo(9));
	}

	[Test]
	public void Layout_FullRow_UsesNineSlotsAtPointNineStep()
	{
		for (int pad = 0; pad < CampSquadLayoutSolver.PadCount; pad++)
		{
			Vector3 first = CampSquadLayoutSolver.ResolveUnitSlotPosition(pad, 0, 9);
			for (int slot = 1; slot < 9; slot++)
			{
				Vector3 previous = CampSquadLayoutSolver.ResolveUnitSlotPosition(pad, slot - 1, 9);
				Vector3 current = CampSquadLayoutSolver.ResolveUnitSlotPosition(pad, slot, 9);
				Assert.That(Vector3.Distance(previous, current), Is.EqualTo(0.9f).Within(0.001f));
				Assert.That(current.z, Is.EqualTo(first.z).Within(0.001f));
			}

			Vector3 center = CampSquadLayoutSolver.ResolvePadCenter(pad);
			Vector3 middle = CampSquadLayoutSolver.ResolveUnitSlotPosition(pad, 4, 9);
			Assert.That(middle.x, Is.EqualTo(center.x).Within(0.001f));
		}
	}

	[Test]
	public void Layout_IncompleteRow_IsCenteredAroundPadCenter()
	{
		for (int count = 1; count <= 9; count++)
		{
			for (int pad = 0; pad < CampSquadLayoutSolver.PadCount; pad++)
			{
				float sumX = 0f;
				for (int slot = 0; slot < count; slot++)
					sumX += CampSquadLayoutSolver.ResolveUnitSlotPosition(pad, slot, count).x;

				float centerX = CampSquadLayoutSolver.ResolvePadCenter(pad).x;
				Assert.That(sumX / count, Is.EqualTo(centerX).Within(0.001f),
					$"Row of {count} units on pad {pad} must be centered.");
			}
		}

		Vector3 two = CampSquadLayoutSolver.ResolveUnitSlotPosition(0, 0, 2);
		Vector3 twoNext = CampSquadLayoutSolver.ResolveUnitSlotPosition(0, 1, 2);
		Assert.That(Vector3.Distance(two, twoNext), Is.EqualTo(0.9f).Within(0.001f));
		Assert.That(two.x, Is.LessThan(CampSquadLayoutSolver.ResolvePadCenter(0).x));
	}

	[Test]
	public void Layout_VehicleSlotBehindCenterAtThirtySixDegrees()
	{
		for (int pad = 0; pad < CampSquadLayoutSolver.PadCount; pad++)
		{
			Vector3 padCenter = CampSquadLayoutSolver.ResolvePadCenter(pad);
			Vector3 vehicle = CampSquadLayoutSolver.ResolveVehicleSlotPosition(pad);
			Assert.That(vehicle.x, Is.EqualTo(padCenter.x).Within(0.001f));
			Assert.That(vehicle.z, Is.LessThan(CampSquadLayoutSolver.ResolveUnitRowCenter(pad).z),
				"Vehicle slot must be behind the unit row relative to pad front.");
			float yaw = CampSquadLayoutSolver.ResolveVehicleSlotRotation(pad).eulerAngles.y;
			Assert.That(Mathf.DeltaAngle(yaw, 36f), Is.EqualTo(0f).Within(0.01f));
		}
	}

	[Test]
	public void Layout_Parking_HasSixDistinctSlotPositions()
	{
		Assert.That(CampSquadLayoutSolver.MaxParkingSlots, Is.EqualTo(6));
		var unique = new HashSet<Vector3>();
		for (int slot = 0; slot < CampSquadLayoutSolver.MaxParkingSlots; slot++)
		{
			Vector3 position = CampSquadLayoutSolver.ResolveParkingPosition(slot);
			Assert.That(unique.Add(position), Is.True, $"Parking slot {slot} duplicates another position.");
			Assert.That(CampSquadLayoutSolver.ResolveParkingIndex(slot), Is.EqualTo(slot));
		}
	}

	[Test]
	public void Layout_FlattenSquadUnits_PreservesSubgroupAndUnitOrder()
	{
		var squad = new SquadDefinition(SquadId.New(), 1);
		var first = squad.AddSubgroup(SubgroupId.New(), "A");
		var second = squad.AddSubgroup(SubgroupId.New(), "B");
		UnitId[] expected =
		{
			UnitId.New(), UnitId.New(), UnitId.New(), UnitId.New(),
			UnitId.New(), UnitId.New()
		};
		first.AddUnit(expected[0]);
		first.AddUnit(expected[1]);
		first.AddUnit(expected[2]);
		first.AddUnit(expected[3]);
		second.AddUnit(expected[4]);
		second.AddUnit(expected[5]);

		var buffer = new List<UnitId>();
		CampSquadLayoutSolver.FlattenSquadUnits(squad, buffer);
		Assert.That(buffer, Is.EqualTo(expected));
	}

	[Test]
	public void HomeLayout_HasSixteenGroupsAndFortyEightMarkers()
	{
		int total = 0;
		int groupsOfFour = 0;
		int groupsOfThree = 0;
		int groupsOfTwo = 0;
		for (int group = 0; group < CampHomeDistributor.GroupCount; group++)
		{
			int capacity = CampHomeDistributor.GroupCapacity(group);
			Assert.That(capacity, Is.InRange(2, 4));
			total += capacity;
			if (capacity == 4)
				groupsOfFour++;
			else if (capacity == 3)
				groupsOfThree++;
			else
				groupsOfTwo++;
		}

		Assert.That(CampHomeDistributor.GroupCount, Is.EqualTo(16));
		Assert.That(total, Is.EqualTo(CampHomeDistributor.MarkerCount));
		Assert.That(CampHomeDistributor.MarkerCount, Is.EqualTo(48));
		Assert.That(groupsOfFour, Is.EqualTo(6));
		Assert.That(groupsOfThree, Is.EqualTo(4));
		Assert.That(groupsOfTwo, Is.EqualTo(6));
	}

	[Test]
	public void HomeDistributor_FreeUnits_FormClustersOfTwoToFour_AndReserveHomesForAll()
	{
		int[] capacities = CampHomeDistributor.CreateDefaultCapacities();
		var allUnits = new List<UnitId>(24);
		for (int i = 0; i < 24; i++)
			allUnits.Add(UnitId.New());

		var freeUnits = new List<UnitId>(10);
		for (int i = 0; i < 10; i++)
			freeUnits.Add(allUnits[i]);

		var result = new List<CampHomeAssignment>();
		CampHomeDistributor.Assign(capacities, allUnits, freeUnits, 12345, result);

		Assert.That(result.Count, Is.EqualTo(24));
		var usedHomes = new HashSet<int>();
		var freeCountByGroup = new Dictionary<int, int>();
		var freeSet = new HashSet<UnitId>(freeUnits);
		for (int i = 0; i < result.Count; i++)
		{
			CampHomeAssignment assignment = result[i];
			Assert.That(assignment.HomeIndex, Is.InRange(0, CampHomeDistributor.MarkerCount - 1));
			Assert.That(usedHomes.Add(assignment.HomeIndex), Is.True, "Two units share a home marker.");
			if (freeSet.Contains(assignment.UnitId))
			{
				Assert.That(assignment.AtHome, Is.True, "Free unit must stand at its home marker.");
				Assert.That(assignment.GroupIndex, Is.GreaterThanOrEqualTo(0));
				freeCountByGroup.TryGetValue(assignment.GroupIndex, out int count);
				freeCountByGroup[assignment.GroupIndex] = count + 1;
			}
			else
			{
				Assert.That(assignment.AtHome, Is.False, "Squad member reserves a home without standing there.");
			}
		}

		foreach (KeyValuePair<int, int> pair in freeCountByGroup)
		{
			Assert.That(pair.Value, Is.InRange(2, 4), "Free units must be grouped 2-4 per home group.");
		}

		int freeTotal = 0;
		foreach (KeyValuePair<int, int> pair in freeCountByGroup)
			freeTotal += pair.Value;
		Assert.That(freeTotal, Is.EqualTo(freeUnits.Count));
	}

	[Test]
	public void HomeDistributor_SameSeed_IsDeterministic_DifferentSeedChangesLayout()
	{
		int[] capacities = CampHomeDistributor.CreateDefaultCapacities();
		var units = new List<UnitId>(12);
		for (int i = 0; i < 12; i++)
			units.Add(UnitId.New());

		var first = new List<CampHomeAssignment>();
		var second = new List<CampHomeAssignment>();
		var third = new List<CampHomeAssignment>();
		CampHomeDistributor.Assign(capacities, units, units, 77, first);
		CampHomeDistributor.Assign(capacities, units, units, 77, second);
		CampHomeDistributor.Assign(capacities, units, units, 78, third);

		for (int i = 0; i < units.Count; i++)
		{
			Assert.That(first[i].UnitId, Is.EqualTo(units[i]));
			Assert.That(second[i].HomeIndex, Is.EqualTo(first[i].HomeIndex));
			Assert.That(second[i].GroupIndex, Is.EqualTo(first[i].GroupIndex));
		}

		bool anyDifferent = false;
		for (int i = 0; i < units.Count; i++)
		{
			if (third[i].HomeIndex != first[i].HomeIndex)
			{
				anyDifferent = true;
				break;
			}
		}

		Assert.That(anyDifferent, Is.True, "Different seeds should produce a different random layout.");
	}

	[Test]
	public void CameraFrameSolver_FitsReservedBoundsIntoRightFreeStrip()
	{
		const float fov = 60f;
		const float aspect = 16f / 9f;
		Vector3 pivot = new Vector3(0f, 0.8f, -55f);
		const float yaw = 180f;
		const float pitch = 28f;
		var bounds = new Bounds(
			new Vector3(0f, 1.1f, -56f),
			new Vector3(9f, 2.4f, 10f));

		float distance = CampCameraFrameSolver.ComputeFitDistance(fov, aspect, pivot, yaw, pitch, bounds);
		Assert.That(distance, Is.GreaterThan(1.5f));
		Assert.That(CampCameraFrameSolver.FitsInFreeRect(
			distance * 0.7f, fov, aspect, pivot, yaw, pitch, bounds), Is.False,
			"Distance smaller than the computed fit must not fit all corners.");

		CampCameraFrameSolver.ComposePose(
			pivot, yaw, pitch, distance, fov, aspect,
			out Vector3 cameraPosition, out Quaternion cameraRotation);
		Assert.That(CampCameraFrameSolver.TryProjectViewport(
			pivot, cameraPosition, cameraRotation, fov, aspect, out float pivotX, out float pivotY), Is.True);
		Assert.That(pivotX, Is.EqualTo(CampCameraFrameSolver.TargetViewportX).Within(0.002f));
		Assert.That(pivotY, Is.EqualTo(CampCameraFrameSolver.TargetViewportY).Within(0.002f));

		Vector3 min = bounds.min;
		Vector3 max = bounds.max;
		for (int corner = 0; corner < 8; corner++)
		{
			var point = new Vector3(
				(corner & 1) == 0 ? min.x : max.x,
				(corner & 2) == 0 ? min.y : max.y,
				(corner & 4) == 0 ? min.z : max.z);
			Assert.That(CampCameraFrameSolver.TryProjectViewport(
				point, cameraPosition, cameraRotation, fov, aspect, out float x, out float y), Is.True,
				$"Corner {corner} must be in front of the camera.");
			Assert.That(x, Is.InRange(CampCameraFrameSolver.FreeViewportLeft, 1f),
				$"Corner {corner} must be inside the right free strip.");
			Assert.That(x, Is.InRange(CampCameraFrameSolver.FreeFitRect.xMin, CampCameraFrameSolver.FreeFitRect.xMax));
			Assert.That(y, Is.InRange(CampCameraFrameSolver.FreeFitRect.yMin, CampCameraFrameSolver.FreeFitRect.yMax));
		}
	}

	[Test]
	public void CameraFrameSolver_LargerBoundsProduceLargerDistance()
	{
		const float fov = 60f;
		const float aspect = 4f / 3f;
		Vector3 pivot = new Vector3(0f, 1f, 0f);
		var small = new Bounds(pivot, new Vector3(1f, 2f, 1f));
		var large = new Bounds(pivot, new Vector3(16f, 3f, 12f));
		float smallDistance = CampCameraFrameSolver.ComputeFitDistance(fov, aspect, pivot, 180f, 28f, small);
		float largeDistance = CampCameraFrameSolver.ComputeFitDistance(fov, aspect, pivot, 180f, 28f, large);
		Assert.That(largeDistance, Is.GreaterThan(smallDistance * 3f));
	}

	[Test]
	public void CameraFrameSolver_DecomposeRoundTrip_PreservesYawPitchDistance()
	{
		Vector3 pivot = new Vector3(4f, 1.2f, -7f);
		CampCameraFrameSolver.ComposePose(
			pivot, 135f, 31f, 12.5f, 60f, 16f / 9f,
			out Vector3 position, out _);
		CampCameraFrameSolver.DecomposeCameraRelativeToPivot(
			position, pivot, out float yaw, out float pitch, out float distance);
		Assert.That(Mathf.DeltaAngle(yaw, 135f), Is.EqualTo(0f).Within(0.01f));
		Assert.That(pitch, Is.EqualTo(31f).Within(0.01f));
		Assert.That(distance, Is.EqualTo(12.5f).Within(0.001f));
	}

	[Test]
	public void CampRules_ClonePreservesRules_AndSetsNineSquadLimit()
	{
		SquadRulesConfig source = ScriptableObject.CreateInstance<SquadRulesConfig>();
		try
		{
			source.MaxSquads = 0;
			SquadRulesConfig rules = SquadRulesConfig.CreateCampRules(source);
			try
			{
				Assert.That(rules.MaxSquads, Is.EqualTo(9));
				Assert.That(rules.MaxUnitsPerSubgroup, Is.EqualTo(source.MaxUnitsPerSubgroup));
				Assert.That(rules.MaxSubgroupsPerSquad, Is.EqualTo(source.MaxSubgroupsPerSquad));
				Assert.That(rules.MaxUnitsPerSquad, Is.EqualTo(source.MaxUnitsPerSquad));
				Assert.That(rules.VehicleCapacityPolicy, Is.EqualTo(source.VehicleCapacityPolicy));
			}
			finally
			{
				Object.DestroyImmediate(rules);
			}
		}
		finally
		{
			Object.DestroyImmediate(source);
		}

		Assert.That(SquadRulesConfig.Default.MaxSquads, Is.EqualTo(0),
			"Camp-only limit must not modify the default battle rules.");
	}

	[Test]
	public void CampRules_TenthSquadIsRejected_AndNinthAllowed()
	{
		SquadRulesConfig campRules = SquadRulesConfig.CreateCampRules();
		var repository = new SquadRepository();
		try
		{
			var service = new SquadCommandService(
				repository,
				campRules,
				new SquadValidationService(campRules));
			for (int i = 0; i < 9; i++)
			{
				SquadOperationResult result = service.Execute(
					SquadOperationRequest.CreateSquad(new List<UnitId>()));
				Assert.That(result.IsSuccess, Is.True, $"Squad {i + 1} must be allowed in camp.");
			}

			Assert.That(repository.Count, Is.EqualTo(9));
			SquadOperationResult tenth = service.Execute(
				SquadOperationRequest.CreateSquad(new List<UnitId>()));
			Assert.That(tenth.IsSuccess, Is.False);
			Assert.That(tenth.Status, Is.EqualTo(SquadOperationStatus.Rejected));
			Assert.That(tenth.Validation.HasCode(SquadValidationCode.SquadLimitExceeded), Is.True);
			Assert.That(repository.Count, Is.EqualTo(9));
		}
		finally
		{
			repository.Clear();
			Object.DestroyImmediate(campRules);
		}
	}
}
