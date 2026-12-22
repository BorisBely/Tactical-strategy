using NUnit.Framework;

/// <summary>
/// Contract for the managed-heap net-growth sampler. This is NOT a GC.Alloc
/// counter: it measures GC.GetTotalMemory(false) growth inside the scope.
/// Real per-frame allocation proof lives in the PlayMode FacingCost test via
/// ProfilerRecorder ("GC.Alloc", SumAllSamplesInFrame).
/// </summary>
public sealed class PerfDiagAllocTests
{
	private const int k_Bucket = PerfDiagBucket.NavFacingTotal;

	[OneTimeSetUp]
	public void WarmUpHeapCounter()
	{
		// The first GC.GetTotalMemory(false) in a domain can initialize Mono
		// memory statistics and allocate ~8 KB. Prime it before any measured scope.
		System.GC.GetTotalMemory(false);
	}

	[TearDown]
	public void TearDown()
	{
		PerfDiagAlloc.SetEventCountersEnabled(false);
		PerformanceIsolation.AllocSampler = false;
		PerfDiagAlloc.Reset();
	}

	[Test]
	public void KnownAllocation_IsCounted()
	{
		PerformanceIsolation.AllocSampler = true;
		PerfDiagAlloc.Reset();

		PerfDiagAlloc.Begin(k_Bucket);
		byte[] payload = new byte[64 * 1024];
		PerfDiagAlloc.End();

		System.GC.KeepAlive(payload);
		long bytes = PerfDiagAlloc.GetBytes(k_Bucket);
		Assert.That(bytes, Is.GreaterThanOrEqualTo(64L * 1024L));
	}

	[Test]
	public void EmptyScope_ReportsZeroBytes()
	{
		PerformanceIsolation.AllocSampler = true;
		PerfDiagAlloc.Reset();

		PerfDiagAlloc.Begin(k_Bucket);
		PerfDiagAlloc.End();

		Assert.That(PerfDiagAlloc.GetBytes(k_Bucket), Is.EqualTo(0L));
	}

	[Test]
	public void ParentScope_IsInclusiveOfChild()
	{
		PerformanceIsolation.AllocSampler = true;
		PerfDiagAlloc.Reset();

		PerfDiagAlloc.Begin(PerfDiagBucket.NavFacingTotal);
		PerfDiagAlloc.Begin(PerfDiagBucket.NavFacingApply);
		byte[] payload = new byte[128 * 1024];
		PerfDiagAlloc.End();
		PerfDiagAlloc.End();

		System.GC.KeepAlive(payload);
		long child = PerfDiagAlloc.GetBytes(PerfDiagBucket.NavFacingApply);
		long parent = PerfDiagAlloc.GetBytes(PerfDiagBucket.NavFacingTotal);
		Assert.That(child, Is.GreaterThanOrEqualTo(128L * 1024L));
		Assert.That(parent, Is.GreaterThanOrEqualTo(child));
	}

	[Test]
	public void SamplerOff_DoesNotRecord()
	{
		PerformanceIsolation.AllocSampler = false;
		PerfDiagAlloc.Reset();

		PerfDiagAlloc.Begin(k_Bucket);
		byte[] payload = new byte[4096];
		PerfDiagAlloc.End();

		System.GC.KeepAlive(payload);
		Assert.That(PerfDiagAlloc.GetBytes(k_Bucket), Is.EqualTo(0L));
		Assert.That(PerfDiagAlloc.GetCalls(k_Bucket), Is.EqualTo(0));
	}

	[Test]
	public void Calls_CountBeginScopesPerBucket()
	{
		PerformanceIsolation.AllocSampler = true;
		PerfDiagAlloc.Reset();

		PerfDiagAlloc.Begin(k_Bucket);
		PerfDiagAlloc.End();
		PerfDiagAlloc.Begin(PerfDiagBucket.NavFacingApply);
		PerfDiagAlloc.End();

		Assert.That(PerfDiagAlloc.GetCalls(k_Bucket), Is.EqualTo(1));
		Assert.That(PerfDiagAlloc.GetCalls(PerfDiagBucket.NavFacingApply), Is.EqualTo(1));
	}
}
