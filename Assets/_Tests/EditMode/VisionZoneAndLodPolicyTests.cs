using NUnit.Framework;

public sealed class VisionZoneAndLodPolicyTests
{
	private const float k_FocusedRange = 150f;
	private const float k_FocusedHalf = 60f;
	private const float k_PeripheralRange = 50f;
	private const float k_PeripheralHalf = 90f;

	[Test]
	public void VisionZoneMath_FocusedAndPeripheralBoundaries()
	{
		AssertZone(149f, 59f, VisionObservationZone.Focused, true);
		AssertZone(149f, 60f, VisionObservationZone.Focused, true);
		AssertZone(49f, 61f, VisionObservationZone.Peripheral, true);
		AssertZone(51f, 61f, VisionObservationZone.Focused, false);
		AssertZone(49f, 89f, VisionObservationZone.Peripheral, true);
		AssertZone(49f, 90f, VisionObservationZone.Peripheral, true);
		AssertZone(49f, 91f, VisionObservationZone.Focused, false);
	}

	[Test]
	public void FocusedQuadratic_IsMonotonicAndContinuous()
	{
		float center = DetectionQualityMath.FocusedFovFactorQuadratic(0f, k_FocusedHalf, 0.30f);
		float middle = DetectionQualityMath.FocusedFovFactorQuadratic(30f, k_FocusedHalf, 0.30f);
		float edge = DetectionQualityMath.FocusedFovFactorQuadratic(60f, k_FocusedHalf, 0.30f);

		Assert.That(center, Is.EqualTo(1f).Within(0.001f));
		Assert.That(middle, Is.LessThan(center));
		Assert.That(edge, Is.LessThan(middle));
		Assert.That(edge, Is.EqualTo(0.30f).Within(0.001f));
	}

	[Test]
	public void PeripheralQuadratic_MatchesFocusedAtInnerEdge_AndEndsAtEdge()
	{
		float inner = DetectionQualityMath.PeripheralFovFactorQuadratic(
			60f, k_FocusedHalf, k_PeripheralHalf, 0.30f, 0.20f);
		float outer = DetectionQualityMath.PeripheralFovFactorQuadratic(
			90f, k_FocusedHalf, k_PeripheralHalf, 0.30f, 0.20f);

		Assert.That(inner, Is.EqualTo(0.30f).Within(0.001f));
		Assert.That(outer, Is.EqualTo(0.20f).Within(0.001f));
		Assert.That(outer, Is.LessThan(inner));
	}

	[Test]
	public void OpticFovCurve_RemainsTheLegacyCurve()
	{
		Assert.That(DetectionQualityMath.FovFactor(0f, 4f, 0.15f), Is.EqualTo(1f).Within(0.001f));
		Assert.That(DetectionQualityMath.FovFactor(4f, 4f, 0.15f), Is.EqualTo(0.15f).Within(0.001f));
	}

	[Test]
	public void FrequencyPolicy_OpponentInPerceptionRange_IsNormal()
	{
		VisionFrequencyContext context = MakeContext(
			hasOpponent: true,
			nearestMeters: 120f,
			perceptionRangeMeters: 300f);

		Assert.That(VisionFrequencyPolicy.ResolveBand(in context), Is.EqualTo(VisionFrequencyBand.Normal));
	}

	[Test]
	public void FrequencyPolicy_OpponentBeyondPerceptionRange_IsFar()
	{
		VisionFrequencyContext context = MakeContext(
			hasOpponent: true,
			nearestMeters: 350f,
			perceptionRangeMeters: 300f);

		Assert.That(VisionFrequencyPolicy.ResolveBand(in context), Is.EqualTo(VisionFrequencyBand.Far));
	}

	[Test]
	public void FrequencyPolicy_NoOpponent_IsFar()
	{
		VisionFrequencyContext context = MakeContext(
			hasOpponent: false,
			nearestMeters: float.MaxValue,
			perceptionRangeMeters: 300f);

		Assert.That(VisionFrequencyPolicy.ResolveBand(in context), Is.EqualTo(VisionFrequencyBand.Far));
	}

	[Test]
	public void FrequencyPolicy_ObservedOrSelected_IsCombat()
	{
		VisionFrequencyContext selected = MakeContext(true, 120f, 300f);
		selected.HasSelectedTarget = true;
		Assert.That(VisionFrequencyPolicy.ResolveBand(in selected), Is.EqualTo(VisionFrequencyBand.Combat));

		VisionFrequencyContext observed = MakeContext(true, 120f, 300f);
		observed.HasObservedHostileContact = true;
		Assert.That(VisionFrequencyPolicy.ResolveBand(in observed), Is.EqualTo(VisionFrequencyBand.Combat));
	}

	[Test]
	public void FrequencyPolicy_ImmediateThreat_IsCritical()
	{
		VisionFrequencyContext context = MakeContext(true, 5f, 300f);
		context.ImmediateScan = true;
		Assert.That(VisionFrequencyPolicy.ResolveBand(in context), Is.EqualTo(VisionFrequencyBand.Critical));
	}

	private static VisionFrequencyContext MakeContext(
		bool hasOpponent,
		float nearestMeters,
		float perceptionRangeMeters)
	{
		float nearestSq = nearestMeters * nearestMeters;
		return new VisionFrequencyContext
		{
			HasAnyOpponent = hasOpponent,
			NearestOpponentDistanceSq = hasOpponent ? nearestSq : float.MaxValue,
			CombatRelevanceRangeSq = 80f * 80f,
			FarThreatRangeSq = 200f * 200f,
			PerceptionRangeSq = perceptionRangeMeters * perceptionRangeMeters
		};
	}

	private static void AssertZone(
		float distanceMeters,
		float angleDegrees,
		VisionObservationZone expected,
		bool expectedVisible)
	{
		bool visible = VisionZoneMath.TryClassify(
			distanceMeters,
			angleDegrees,
			k_FocusedRange,
			k_FocusedHalf,
			k_PeripheralRange,
			k_PeripheralHalf,
			out VisionObservationZone zone);

		Assert.That(
			visible,
			Is.EqualTo(expectedVisible),
			$"distance={distanceMeters} angle={angleDegrees} expectedVisible={expectedVisible}");
		if (visible)
			Assert.That(zone, Is.EqualTo(expected), $"distance={distanceMeters} angle={angleDegrees}");
	}
}
