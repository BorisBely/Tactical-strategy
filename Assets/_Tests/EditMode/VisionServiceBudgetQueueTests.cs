using NUnit.Framework;
using UnityEngine;

public sealed class VisionServiceBudgetQueueTests
{
	[TearDown]
	public void TearDown()
	{
		VisionServiceBudgetSettings.ResetForTests();
		VisionServiceTelemetry.Reset();
	}

	[Test]
	public void Queue_PriorityOrder_SelectedThenRecentlyLostThenNearThreatThenNormal()
	{
		var queue = new VisionProbeQueue();
		queue.Enqueue(1, 10, VisionProbePriority.Normal, 0.5f, 20f, 30f);
		queue.Enqueue(1, 11, VisionProbePriority.NearThreat, 0.5f, 5f, 10f);
		queue.Enqueue(1, 12, VisionProbePriority.RecentlyLost, 0.5f, 30f, 40f);
		queue.Enqueue(1, 13, VisionProbePriority.SelectedTarget, 0.5f, 50f, 50f);

		Assert.That(queue.Count, Is.EqualTo(4));
		Assert.That(Next(queue).TargetId, Is.EqualTo(13));
		Assert.That(Next(queue).TargetId, Is.EqualTo(12));
		Assert.That(Next(queue).TargetId, Is.EqualTo(11));
		Assert.That(Next(queue).TargetId, Is.EqualTo(10));
		Assert.That(queue.TryDequeue(out _), Is.False);
	}

	[Test]
	public void Queue_WithinPriority_HigherScoreThenAngleDistanceAndIds()
	{
		var queue = new VisionProbeQueue();
		queue.Enqueue(1, 21, VisionProbePriority.Normal, 0.4f, 10f, 25f);
		queue.Enqueue(1, 22, VisionProbePriority.Normal, 0.9f, 80f, 10f);
		queue.Enqueue(1, 23, VisionProbePriority.Normal, 0.6f, 10f, 15f);
		queue.Enqueue(1, 24, VisionProbePriority.Normal, 0.6f, 5f, 15f);
		queue.Enqueue(1, 20, VisionProbePriority.Normal, 0.6f, 5f, 15f);

		Assert.That(Next(queue).TargetId, Is.EqualTo(22));
		Assert.That(Next(queue).TargetId, Is.EqualTo(20));
		Assert.That(Next(queue).TargetId, Is.EqualTo(24));
		Assert.That(Next(queue).TargetId, Is.EqualTo(23));
		Assert.That(Next(queue).TargetId, Is.EqualTo(21));
	}

	[Test]
	public void Queue_CoalescesSamePair_KeepsBetterEntry_AndPayload()
	{
		var queue = new VisionProbeQueue();
		GameObject targetGo = new GameObject("QueueTarget");
		try
		{
			queue.Enqueue(7, 42, VisionProbePriority.Normal, 0.3f, 30f, 40f, targetGo.transform, 5);
			Assert.That(queue.Enqueue(7, 42, VisionProbePriority.SelectedTarget, 0.9f, 10f, 2f, targetGo.transform, 6), Is.False);
			Assert.That(queue.Enqueue(7, 42, VisionProbePriority.Normal, 0.1f, 90f, 80f, null, 1), Is.False);
			Assert.That(queue.Count, Is.EqualTo(1));
			Assert.That(queue.Contains(7, 42), Is.True);

			Assert.That(queue.TryDequeue(out VisionProbe probe), Is.True);
			Assert.That(probe.Priority, Is.EqualTo(VisionProbePriority.SelectedTarget));
			Assert.That(probe.Payload, Is.EqualTo(6));
			Assert.That(probe.Target, Is.SameAs(targetGo.transform));
			Assert.That(probe.Score, Is.EqualTo(0.9f));
		}
		finally
		{
			Object.DestroyImmediate(targetGo);
		}
	}

	[Test]
	public void Queue_RemoveAndClear_Work()
	{
		var queue = new VisionProbeQueue();
		queue.Enqueue(1, 1, VisionProbePriority.Normal, 0.5f, 1f, 1f);
		queue.Enqueue(1, 2, VisionProbePriority.Normal, 0.5f, 2f, 2f);
		Assert.That(queue.Remove(1, 1), Is.True);
		Assert.That(queue.Remove(1, 1), Is.False);
		Assert.That(queue.Contains(1, 2), Is.True);
		queue.Clear();
		Assert.That(queue.Count, Is.EqualTo(0));
		Assert.That(queue.TryDequeue(out _), Is.False);
	}

	[Test]
	public void BudgetSettings_Defaults_MatchContract()
	{
		VisionServiceBudgetSettings.ResetForTests();
		Assert.That(VisionServiceBudgetSettings.DefaultDetailSlotsPerFrame, Is.EqualTo(8));
		Assert.That(VisionServiceBudgetSettings.DefaultCombatDetailSlots, Is.EqualTo(6));
		Assert.That(VisionServiceBudgetSettings.DefaultNormalDetailSlots, Is.EqualTo(2));
		Assert.That(VisionServiceBudgetSettings.DefaultFarDetailSlots, Is.EqualTo(0));
		Assert.That(VisionServiceBudgetSettings.DefaultRaysPerFrame, Is.EqualTo(160));
		Assert.That(VisionServiceBudgetSettings.DefaultScopeLosPerScan, Is.EqualTo(6));
		Assert.That(VisionServiceBudgetSettings.DefaultMaxOccluderChecksPerFrame, Is.EqualTo(16));

		Assert.That(VisionServiceBudgetSettings.MaxOccluderChecksPerFrame, Is.EqualTo(16));
		Assert.That(VisionServiceBudgetSettings.DetailSlotsPerFrame, Is.EqualTo(8));
		Assert.That(VisionServiceBudgetSettings.CombatDetailSlots, Is.EqualTo(6));
		Assert.That(VisionServiceBudgetSettings.NormalDetailSlots, Is.EqualTo(2));
		Assert.That(VisionServiceBudgetSettings.FarDetailSlots, Is.EqualTo(0));
		Assert.That(VisionServiceBudgetSettings.RaysPerFrame, Is.EqualTo(160));
		Assert.That(VisionServiceBudgetSettings.ScopeLosPerScan, Is.EqualTo(6));
		Assert.That(VisionRayBudget.RaysPerFrame, Is.EqualTo(160));
		Assert.That(VisionScanScheduler.CombatDetailSlotsPerFrame, Is.EqualTo(6));
		Assert.That(VisionScanScheduler.NormalDetailSlotsPerFrame, Is.EqualTo(2));
		Assert.That(VisionScanScheduler.FarDetailSlotsPerFrame, Is.EqualTo(0));
	}

	[Test]
	public void BudgetSettings_Overrides_UpdateUnderlyingAndResetRestoresDefaults()
	{
		VisionServiceBudgetSettings.ResetForTests();
		VisionServiceBudgetSettings.DetailSlotsPerFrame = 3;
		VisionServiceBudgetSettings.CombatDetailSlots = 2;
		VisionServiceBudgetSettings.NormalDetailSlots = 1;
		VisionServiceBudgetSettings.FarDetailSlots = 1;
		VisionServiceBudgetSettings.RaysPerFrame = 40;
		VisionServiceBudgetSettings.ScopeLosPerScan = 2;
		VisionServiceBudgetSettings.MaxOccluderChecksPerFrame = 4;

		Assert.That(VisionScanScheduler.DetailSlotsPerFrame, Is.EqualTo(3));
		Assert.That(VisionScanScheduler.CombatDetailSlotsPerFrame, Is.EqualTo(2));
		Assert.That(VisionScanScheduler.NormalDetailSlotsPerFrame, Is.EqualTo(1));
		Assert.That(VisionScanScheduler.FarDetailSlotsPerFrame, Is.EqualTo(1));
		Assert.That(VisionRayBudget.RaysPerFrame, Is.EqualTo(40));
		Assert.That(VisionServiceBudgetSettings.ScopeLosPerScan, Is.EqualTo(2));
		Assert.That(VisionServiceBudgetSettings.MaxOccluderChecksPerFrame, Is.EqualTo(4));

		VisionServiceBudgetSettings.ResetToDefaults();
		Assert.That(VisionServiceBudgetSettings.DetailSlotsPerFrame, Is.EqualTo(8));
		Assert.That(VisionServiceBudgetSettings.CombatDetailSlots, Is.EqualTo(6));
		Assert.That(VisionServiceBudgetSettings.NormalDetailSlots, Is.EqualTo(2));
		Assert.That(VisionServiceBudgetSettings.FarDetailSlots, Is.EqualTo(0));
		Assert.That(VisionServiceBudgetSettings.RaysPerFrame, Is.EqualTo(160));
		Assert.That(VisionServiceBudgetSettings.ScopeLosPerScan, Is.EqualTo(6));
		Assert.That(VisionServiceBudgetSettings.MaxOccluderChecksPerFrame, Is.EqualTo(16));
	}

	[Test]
	public void BudgetSettings_ResetForTests_RestoresDefaultsAndFrameState()
	{
		VisionServiceBudgetSettings.RaysPerFrame = 5;
		VisionRayBudget.BeginFrameForTests(99);
		VisionRayBudget.TryTake();
		VisionServiceBudgetSettings.ResetForTests();
		Assert.That(VisionRayBudget.RaysPerFrame, Is.EqualTo(160));
		Assert.That(VisionRayBudget.UsedThisFrame, Is.EqualTo(0));
		Assert.That(VisionRayBudget.DeniedTotal, Is.EqualTo(0));
		VisionScanScheduler.BeginFrameForTests(100);
		Assert.That(VisionScanScheduler.TryAcquireDetailSlot(false), Is.True);
	}

	[Test]
	public void Telemetry_RecordDirty_IncrementsReasons_AndResetClears()
	{
		VisionServiceTelemetry.Reset();
		VisionServiceTelemetry.RecordDirty(VisionLinkDirtyReason.New);
		VisionServiceTelemetry.RecordDirty(VisionLinkDirtyReason.EyeMoved);
		VisionServiceTelemetry.RecordDirty(VisionLinkDirtyReason.TargetMoved);
		VisionServiceTelemetry.RecordDirty(VisionLinkDirtyReason.Ttl);
		VisionServiceTelemetry.RecordDirty(VisionLinkDirtyReason.ObserverVersion);
		VisionServiceTelemetry.RecordDirty(VisionLinkDirtyReason.TargetBodyVersion);
		VisionServiceTelemetry.RecordDirty(VisionLinkDirtyReason.Corridor);
		VisionServiceTelemetry.RecordDirty(VisionLinkDirtyReason.Pending);
		VisionServiceTelemetry.RecordDirty(VisionLinkDirtyReason.Explicit);
		VisionServiceTelemetry.RecordDirty(VisionLinkDirtyReason.None);

		Assert.That(VisionServiceTelemetry.DirtyNew, Is.EqualTo(1));
		Assert.That(VisionServiceTelemetry.DirtyEyeMoved, Is.EqualTo(1));
		Assert.That(VisionServiceTelemetry.DirtyTargetMoved, Is.EqualTo(1));
		Assert.That(VisionServiceTelemetry.DirtyTtl, Is.EqualTo(1));
		Assert.That(VisionServiceTelemetry.DirtyObserverVersion, Is.EqualTo(1));
		Assert.That(VisionServiceTelemetry.DirtyTargetBodyVersion, Is.EqualTo(1));
		Assert.That(VisionServiceTelemetry.DirtyCorridor, Is.EqualTo(1));
		Assert.That(VisionServiceTelemetry.DirtyPending, Is.EqualTo(1));
		Assert.That(VisionServiceTelemetry.DirtyExplicit, Is.EqualTo(1));

		VisionServiceTelemetry.Reset();
		Assert.That(VisionServiceTelemetry.DirtyNew, Is.EqualTo(0));
		Assert.That(VisionServiceTelemetry.DirtyExplicit, Is.EqualTo(0));
	}

	private static VisionProbe Next(VisionProbeQueue _queue)
	{
		Assert.That(_queue.TryDequeue(out VisionProbe probe), Is.True, "queue empty");
		return probe;
	}
}
