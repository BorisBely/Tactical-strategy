using NUnit.Framework;

public sealed class PerceptionWorkStaggerTests
{
	private static readonly int[] s_ProbeIds =
	{
		0, 1, 2, 100, 1000000, 20000000, 100000000, 1000000000, int.MaxValue,
		-1, -2, -100, -1000000, -20000000, -100000000, -1000000000, int.MinValue
	};

	[Test]
	public void Phase01_StaysInUnitRange_ForAllMagnitudes()
	{
		// Regression: the old float golden-ratio fract degraded past ~1e6
		// (measured ±hundreds live), poisoning scan schedules with ±50 s.
		foreach (int id in s_ProbeIds)
		{
			float phase = PerceptionWorkStagger.Phase01(id);
			Assert.That(phase, Is.GreaterThanOrEqualTo(0f), "id=" + id);
			Assert.That(phase, Is.LessThan(1f), "id=" + id);
		}
	}

	[Test]
	public void Phase01_IsDeterministic()
	{
		foreach (int id in s_ProbeIds)
			Assert.That(PerceptionWorkStagger.Phase01(id), Is.EqualTo(PerceptionWorkStagger.Phase01(id)));
	}

	[Test]
	public void Phase01_SpreadsNeighbors()
	{
		int distinct = 0;
		float prev = PerceptionWorkStagger.Phase01(s_ProbeIds[0]);
		for (int i = 1; i < s_ProbeIds.Length; i++)
		{
			float phase = PerceptionWorkStagger.Phase01(s_ProbeIds[i]);
			if (System.Math.Abs(phase - prev) > 0.001f)
				distinct++;
			prev = phase;
		}

		Assert.That(distinct, Is.GreaterThan(s_ProbeIds.Length / 2));
	}

	[Test]
	public void FrameJitter_StaysWithin50ms()
	{
		foreach (int id in s_ProbeIds)
		{
			float jitter = PerceptionWorkStagger.FrameJitterSeconds(id);
			Assert.That(jitter, Is.GreaterThanOrEqualTo(0f), "id=" + id);
			Assert.That(jitter, Is.LessThanOrEqualTo(0.05f), "id=" + id);
		}
	}

	[Test]
	public void NextInterval_StaysWithinBounds()
	{
		foreach (int id in s_ProbeIds)
		{
			float interval = PerceptionWorkStagger.NextIntervalSeconds(id);
			Assert.That(interval, Is.GreaterThanOrEqualTo(0.05f), "id=" + id);
			Assert.That(interval, Is.LessThanOrEqualTo(0.4f), "id=" + id);
		}
	}
}
