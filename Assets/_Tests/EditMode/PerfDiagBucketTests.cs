using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// Invariants of the blind-spot instrumentation: bucket indices stay inside
/// the sampler arrays, names stay unique, and the Begin/End wrappers are
/// safe to call when the sampler is off (zero behavior change).
/// </summary>
public sealed class PerfDiagBucketTests
{
	[Test]
	public void Indices_AreInsideCount()
	{
		int[] indices =
		{
			PerfDiagBucket.VisionUpdate,
			PerfDiagBucket.ScheduledScan,
			PerfDiagBucket.TargetSelect,
			PerfDiagBucket.AiTick,
			PerfDiagBucket.WeaponAim,
			PerfDiagBucket.HandIk,
			PerfDiagBucket.FireControl,
			PerfDiagBucket.EngageDecide,
			PerfDiagBucket.VfxSpawn,
			PerfDiagBucket.AudioEmit,
			PerfDiagBucket.HealthTick,
			PerfDiagBucket.RouteMaintain,
			PerfDiagBucket.ProjectileTick,
			PerfDiagBucket.NavFacingTotal,
			PerfDiagBucket.NavFacingCandidate,
			PerfDiagBucket.NavFacingArbitrate,
			PerfDiagBucket.NavFacingError,
			PerfDiagBucket.NavFacingFingerprint,
			PerfDiagBucket.NavFacingApply,
			PerfDiagBucket.NavFacingRotationWrite,
			PerfDiagBucket.NavFacingTargetAim
		};
		foreach (int index in indices)
		{
			Assert.That(index, Is.GreaterThanOrEqualTo(0));
			Assert.That(index, Is.LessThan(PerfDiagBucket.Count));
		}
	}

	[Test]
	public void Names_MatchCount_AndAreUnique()
	{
		Assert.That(PerfDiagBucket.Names.Length, Is.EqualTo(PerfDiagBucket.Count));
		var seen = new HashSet<string>();
		foreach (string name in PerfDiagBucket.Names)
		{
			Assert.That(string.IsNullOrEmpty(name), Is.False);
			Assert.That(seen.Add(name), Is.True, "duplicate bucket name: " + name);
		}
	}

	[Test]
	public void NewBuckets_HaveExpectedNames()
	{
		Assert.That(PerfDiagBucket.Names[PerfDiagBucket.EngageDecide], Is.EqualTo("engageDecide"));
		Assert.That(PerfDiagBucket.Names[PerfDiagBucket.VfxSpawn], Is.EqualTo("vfxSpawn"));
		Assert.That(PerfDiagBucket.Names[PerfDiagBucket.AudioEmit], Is.EqualTo("audioEmit"));
		Assert.That(PerfDiagBucket.Names[PerfDiagBucket.HealthTick], Is.EqualTo("healthTick"));
		Assert.That(PerfDiagBucket.Names[PerfDiagBucket.RouteMaintain], Is.EqualTo("routeMaintain"));
		Assert.That(PerfDiagBucket.Names[PerfDiagBucket.ProjectileTick], Is.EqualTo("projectileTick"));
		Assert.That(PerfDiagBucket.Names[PerfDiagBucket.NavFacingTotal], Is.EqualTo("navFacingTotal"));
		Assert.That(PerfDiagBucket.Names[PerfDiagBucket.NavFacingCandidate], Is.EqualTo("navFacingCandidate"));
		Assert.That(PerfDiagBucket.Names[PerfDiagBucket.NavFacingArbitrate], Is.EqualTo("navFacingArbitrate"));
		Assert.That(PerfDiagBucket.Names[PerfDiagBucket.NavFacingError], Is.EqualTo("navFacingError"));
		Assert.That(PerfDiagBucket.Names[PerfDiagBucket.NavFacingFingerprint], Is.EqualTo("navFacingFingerprint"));
		Assert.That(PerfDiagBucket.Names[PerfDiagBucket.NavFacingApply], Is.EqualTo("navFacingApply"));
		Assert.That(PerfDiagBucket.Names[PerfDiagBucket.NavFacingRotationWrite], Is.EqualTo("navFacingRotationWrite"));
		Assert.That(PerfDiagBucket.Names[PerfDiagBucket.NavFacingTargetAim], Is.EqualTo("navFacingTargetAim"));
	}

	[Test]
	public void BeginEnd_WithSamplerOff_AreNoOps()
	{
		bool sampler = PerformanceIsolation.CpuSampler;
		PerformanceIsolation.CpuSampler = false;
		try
		{
			PerfDiagCpu.Begin(PerfDiagBucket.VfxSpawn);
			PerfDiagCpu.End();
			PerfDiagCpu.End();
			PerfDiagCpu.Begin(-1);
			PerfDiagCpu.End();
			PerfDiagCpu.Begin(PerfDiagBucket.Count + 100);
			PerfDiagCpu.End();
		}
		finally
		{
			PerformanceIsolation.CpuSampler = sampler;
		}
	}
}
