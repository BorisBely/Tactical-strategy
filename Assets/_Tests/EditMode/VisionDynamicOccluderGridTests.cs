using NUnit.Framework;
using UnityEngine;

public sealed class VisionDynamicOccluderGridTests
{
	[Test]
	public void Register_OccupiesCellAndBumpsRevision()
	{
		var grid = new VisionOccluderGrid(4f);
		Assert.That(grid.Register(1, new Bounds(new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f))), Is.True);

		Assert.That(grid.Count, Is.EqualTo(1));
		Assert.That(grid.IsCellOccupied(0, 0), Is.True);
		Assert.That(grid.CellRevision(0, 0), Is.EqualTo(1));
		Assert.That(grid.CellRevision(1, 0), Is.EqualTo(0));
		Assert.That(grid.CellRevisionAt(new Vector3(1f, 0f, 1f)), Is.EqualTo(1));
	}

	[Test]
	public void Register_SpansEveryIntersectedCell()
	{
		var grid = new VisionOccluderGrid(4f);
		grid.Register(1, new Bounds(new Vector3(4f, 1f, 4f), new Vector3(2f, 2f, 2f)));

		Assert.That(grid.OccupiedCellCount, Is.EqualTo(4));
		Assert.That(grid.IsCellOccupied(0, 0), Is.True);
		Assert.That(grid.IsCellOccupied(1, 0), Is.True);
		Assert.That(grid.IsCellOccupied(0, 1), Is.True);
		Assert.That(grid.IsCellOccupied(1, 1), Is.True);
	}

	[Test]
	public void Update_MovingOccluder_BumpsOldAndNewCells()
	{
		var grid = new VisionOccluderGrid(4f);
		Bounds first = new Bounds(new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f));
		Bounds second = new Bounds(new Vector3(9f, 1f, 1f), new Vector3(1f, 1f, 1f));
		grid.Register(1, first);

		Assert.That(grid.Update(1, second), Is.True);
		Assert.That(grid.IsCellOccupied(0, 0), Is.False);
		Assert.That(grid.IsCellOccupied(2, 0), Is.True);
		Assert.That(grid.CellRevision(0, 0), Is.EqualTo(2), "old cell revision bumped");
		Assert.That(grid.CellRevision(2, 0), Is.EqualTo(1), "new cell revision bumped");
	}

	[Test]
	public void Update_SameCellBoundsChanged_BumpsRevision_IdenticalDoesNot()
	{
		var grid = new VisionOccluderGrid(4f);
		Bounds first = new Bounds(new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f));
		Bounds movedInsideCell = new Bounds(new Vector3(1.5f, 1f, 1f), new Vector3(1f, 1f, 1f));
		grid.Register(1, first);

		Assert.That(grid.Update(1, movedInsideCell), Is.True);
		Assert.That(grid.CellRevision(0, 0), Is.EqualTo(2));

		Assert.That(grid.Update(1, movedInsideCell), Is.False);
		Assert.That(grid.CellRevision(0, 0), Is.EqualTo(2));
	}

	[Test]
	public void CorridorStamp_ChangesOnlyForCellsCrossedByCorridor()
	{
		var grid = new VisionOccluderGrid(4f);
		Bounds obstacle = new Bounds(new Vector3(9f, 1f, 1f), new Vector3(1f, 1f, 1f));
		grid.Register(7, obstacle);

		Vector3 eye = new Vector3(1f, 1.6f, 1f);
		Vector3 through = new Vector3(11f, 1.6f, 1f);
		Vector3 elsewhere = new Vector3(1f, 1.6f, 1f);
		Vector3 shortCorridor = new Vector3(3f, 1.6f, 1f);
		long stampThroughBefore = grid.ComputeCorridorStamp(eye, through);
		long stampElsewhere = grid.ComputeCorridorStamp(elsewhere, shortCorridor);

		Assert.That(stampThroughBefore, Is.Not.EqualTo(0), "corridor crosses obstacle cell");
		Assert.That(stampElsewhere, Is.EqualTo(0), "corridor does not cross obstacle cell");

		Bounds moved = new Bounds(new Vector3(9.5f, 1f, 1.5f), new Vector3(1f, 1f, 1f));
		grid.Update(7, moved);
		long stampThroughAfter = grid.ComputeCorridorStamp(eye, through);
		Assert.That(stampThroughAfter, Is.Not.EqualTo(stampThroughBefore));
		Assert.That(grid.ComputeCorridorStamp(elsewhere, shortCorridor), Is.EqualTo(0));

		grid.Unregister(7);
		Assert.That(grid.ComputeCorridorStamp(eye, through), Is.EqualTo(0));
	}

	[Test]
	public void CorridorStamp_ExcludesObserverOwnOccluder()
	{
		var grid = new VisionOccluderGrid(4f);
		Bounds own = new Bounds(new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f));
		grid.Register(5, own);
		Vector3 eye = new Vector3(1f, 1.6f, 1f);
		Vector3 target = new Vector3(11f, 1.6f, 1f);

		Assert.That(grid.ComputeCorridorStamp(eye, target, 5), Is.EqualTo(0));
		Assert.That(grid.ComputeCorridorStamp(eye, target), Is.Not.EqualTo(0));

		grid.Register(6, new Bounds(new Vector3(9f, 1f, 1f), new Vector3(1f, 1f, 1f)));
		Assert.That(grid.ComputeCorridorStamp(eye, target, 5), Is.Not.EqualTo(0), "other occluder still counts");
	}

	[Test]
	public void CorridorStamp_FollowsDdaCells_DiagonalAndStraight()
	{
		var grid = new VisionOccluderGrid(4f);
		Vector3 from = new Vector3(1f, 0f, 1f);
		Vector3 to = new Vector3(9f, 0f, 9f);

		grid.Register(1, new Bounds(new Vector3(6f, 0f, 6f), new Vector3(0.5f, 0.5f, 0.5f)));
		long diagonal = grid.ComputeCorridorStamp(from, to);
		Assert.That(diagonal, Is.Not.EqualTo(0));

		grid.Clear();
		grid.Register(2, new Bounds(new Vector3(6f, 0f, 1f), new Vector3(0.5f, 0.5f, 0.5f)));
		Assert.That(grid.ComputeCorridorStamp(from, to), Is.EqualTo(0), "off-diagonal cell not crossed");

		grid.Register(3, new Bounds(new Vector3(1f, 0f, 6f), new Vector3(0.5f, 0.5f, 0.5f)));
		Assert.That(grid.ComputeCorridorStamp(from, to), Is.EqualTo(0), "off-diagonal cell not crossed (mirror)");
	}

	[Test]
	public void TwoOccludersInSameCell_UpdateOne_ChangesStampAndKeepsOther()
	{
		var grid = new VisionOccluderGrid(4f);
		Bounds a = new Bounds(new Vector3(1f, 1f, 1f), new Vector3(0.5f, 0.5f, 0.5f));
		Bounds b = new Bounds(new Vector3(2f, 1f, 2f), new Vector3(0.5f, 0.5f, 0.5f));
		grid.Register(1, a);
		grid.Register(2, b);
		Vector3 eye = new Vector3(0.5f, 1f, 0.5f);
		Vector3 target = new Vector3(3f, 1f, 3f);

		long before = grid.ComputeCorridorStamp(eye, target);
		Assert.That(before, Is.Not.EqualTo(0));
		grid.Update(1, new Bounds(new Vector3(1.5f, 1f, 1.5f), new Vector3(0.5f, 0.5f, 0.5f)));
		long after = grid.ComputeCorridorStamp(eye, target);
		Assert.That(after, Is.Not.EqualTo(before));
		Assert.That(grid.Count, Is.EqualTo(2));
	}

	[Test]
	public void CollectUnregisteredMovable_FlagsMovableWithoutOccluder_NoDuplicates()
	{
		GameObject go = new GameObject("MovableProbe");
		try
		{
			go.AddComponent<Rigidbody>();
			go.AddComponent<UnitVision>();
			var missing = new System.Collections.Generic.List<GameObject>();
			int count = VisionDynamicOccluder.CollectUnregisteredMovable(new[] { go }, missing);
			Assert.That(count, Is.EqualTo(1));
			Assert.That(missing, Is.EqualTo(new[] { go }));

			VisionDynamicOccluder.Ensure(go);
			missing.Clear();
			Assert.That(VisionDynamicOccluder.CollectUnregisteredMovable(new[] { go }, missing), Is.EqualTo(0));
		}
		finally
		{
			Object.DestroyImmediate(go);
		}
	}

	[Test]
	public void UnregisterAndClear_RemoveOccupancy()
	{
		var grid = new VisionOccluderGrid(4f);
		grid.Register(1, new Bounds(new Vector3(1f, 1f, 1f), Vector3.one));
		Assert.That(grid.Unregister(1), Is.True);
		Assert.That(grid.Unregister(1), Is.False);
		Assert.That(grid.Count, Is.EqualTo(0));
		Assert.That(grid.IsCellOccupied(0, 0), Is.False);
		Assert.That(grid.CellRevision(0, 0), Is.EqualTo(2), "unregister bumps the cell");

		grid.Register(2, new Bounds(new Vector3(1f, 1f, 1f), Vector3.one));
		grid.Clear();
		Assert.That(grid.Count, Is.EqualTo(0));
		Assert.That(grid.OccupiedCellCount, Is.EqualTo(0));
		Assert.That(grid.ComputeCorridorStamp(Vector3.zero, new Vector3(10f, 0f, 0f)), Is.EqualTo(0));
	}
}
