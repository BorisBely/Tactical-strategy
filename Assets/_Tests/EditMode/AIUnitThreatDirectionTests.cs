using NUnit.Framework;
using UnityEngine;

public sealed class AIUnitThreatDirectionTests
{
	[Test]
	public void TryDirection_StripsHeightAndNormalizes()
	{
		Assert.That(ThreatDirectionEstimator.TryDirection(
				Vector3.zero, new Vector3(3f, 5f, 4f), out Vector3 direction),
			Is.True);
		Assert.That((direction - new Vector3(0.6f, 0f, 0.8f)).sqrMagnitude, Is.LessThan(1e-6f));
		Assert.That(ThreatDirectionEstimator.TryDirection(
				Vector3.zero, new Vector3(0f, 4f, 0f), out _),
			Is.False);
	}

	[Test]
	public void CompassAndAverage_AreDeterministic()
	{
		Assert.That(ThreatDirectionEstimator.CompassFrom(Vector3.forward),
			Is.EqualTo(ThreatDirectionCompass.North));
		Assert.That(ThreatDirectionEstimator.CompassFrom(Vector3.right),
			Is.EqualTo(ThreatDirectionCompass.East));
		Assert.That(ThreatDirectionEstimator.CompassFrom(Vector3.back),
			Is.EqualTo(ThreatDirectionCompass.South));
		Assert.That(ThreatDirectionEstimator.CompassFrom(Vector3.left),
			Is.EqualTo(ThreatDirectionCompass.West));
		Assert.That(ThreatDirectionEstimator.CompassFrom(Vector3.zero),
			Is.EqualTo(ThreatDirectionCompass.North));
		Assert.That(ThreatDirectionEstimator.TryAverage(
				new Vector3[0], out _),
			Is.False);
	}

	[Test]
	public void BaseQuality_MatchesSourceTable()
	{
		ThreatDirectionMath.BaseQuality(
			ThreatDirectionSource.Visual, out float visualConfidence, out float visualUncertainty);
		ThreatDirectionMath.BaseQuality(
			ThreatDirectionSource.Sound, out float soundConfidence, out float soundUncertainty);
		ThreatDirectionMath.BaseQuality(
			ThreatDirectionSource.AllyReport, out float reportConfidence, out float reportUncertainty);
		ThreatDirectionMath.BaseQuality(
			ThreatDirectionSource.InitialEstimate, out float expectedConfidence, out float expectedUncertainty);

		Assert.That(visualConfidence, Is.EqualTo(ThreatDirectionMath.VisualConfidence));
		Assert.That(visualUncertainty, Is.EqualTo(ThreatDirectionMath.VisualUncertaintyDegrees));
		Assert.That(soundConfidence, Is.EqualTo(ThreatDirectionMath.SoundConfidence));
		Assert.That(soundUncertainty, Is.EqualTo(ThreatDirectionMath.SoundUncertaintyDegrees));
		Assert.That(reportConfidence, Is.EqualTo(ThreatDirectionMath.ReportConfidence));
		Assert.That(reportUncertainty, Is.EqualTo(ThreatDirectionMath.ReportUncertaintyDegrees));
		Assert.That(expectedConfidence, Is.EqualTo(ThreatDirectionMath.ExpectedConfidence));
		Assert.That(expectedUncertainty, Is.EqualTo(ThreatDirectionMath.ExpectedUncertaintyDegrees));
	}

	[Test]
	public void KnownQuality_IsBaseAndStaleQualityDecays()
	{
		ThreatDirectionMath.QualityAt(
			ThreatDirectionState.Known, ThreatDirectionSource.Visual, 0f,
			out float knownConfidence, out float knownUncertainty);
		Assert.That(knownConfidence, Is.EqualTo(ThreatDirectionMath.VisualConfidence));
		Assert.That(knownUncertainty, Is.EqualTo(ThreatDirectionMath.VisualUncertaintyDegrees));

		ThreatDirectionMath.QualityAt(
			ThreatDirectionState.Stale, ThreatDirectionSource.Sound, 4f,
			out float staleConfidence, out float staleUncertainty);
		Assert.That(staleConfidence, Is.LessThan(ThreatDirectionMath.SoundConfidence));
		Assert.That(staleConfidence, Is.GreaterThanOrEqualTo(ThreatDirectionMath.MinStaleConfidence));
		Assert.That(staleUncertainty, Is.GreaterThan(ThreatDirectionMath.SoundUncertaintyDegrees));
		Assert.That(staleUncertainty, Is.LessThanOrEqualTo(ThreatDirectionMath.MaxUncertaintyDegrees));
	}

	[Test]
	public void SourcePriority_AllowsVisualAndStrongerCues()
	{
		Assert.That(ThreatDirectionMath.SourceRank(
				ThreatDirectionState.Known, ThreatDirectionSource.Visual),
			Is.GreaterThan(ThreatDirectionMath.SourceRank(
				ThreatDirectionState.Known, ThreatDirectionSource.Sound)));
		Assert.That(ThreatDirectionMath.CanOverride(
				ThreatDirectionState.Known, ThreatDirectionSource.Sound, ThreatDirectionSource.AllyReport),
			Is.False);
		Assert.That(ThreatDirectionMath.CanOverride(
				ThreatDirectionState.Expected, ThreatDirectionSource.InitialEstimate, ThreatDirectionSource.Sound),
			Is.True);
		Assert.That(ThreatDirectionMath.CanOverride(
				ThreatDirectionState.Known, ThreatDirectionSource.Sound, ThreatDirectionSource.Visual),
			Is.True);
	}

	[Test]
	public void CoverAlignmentAndAdjustment_FollowShielding()
	{
		Assert.That(ThreatDirectionCoverMath.Alignment(Vector3.right, Vector3.right),
			Is.EqualTo(1f).Within(0.0001f));
		Assert.That(ThreatDirectionCoverMath.ShieldAlignment(Vector3.right, Vector3.right),
			Is.EqualTo(-1f).Within(0.0001f));
		Assert.That(ThreatDirectionCoverMath.Adjustment(Vector3.right, Vector3.right),
			Is.EqualTo(ThreatDirectionCoverMath.Penalty).Within(0.0001f));
		Assert.That(ThreatDirectionCoverMath.Adjustment(Vector3.left, Vector3.right),
			Is.EqualTo(ThreatDirectionCoverMath.GoodBonus).Within(0.0001f));
		Assert.That(ThreatDirectionCoverMath.Adjustment(Vector3.up, Vector3.right),
			Is.EqualTo(ThreatDirectionCoverMath.SideBonus).Within(0.0001f));
	}

	[Test]
	public void PositionMath_FacingSectorAndBands()
	{
		Assert.That(ThreatDirectionPositionMath.FacingScore(Vector3.left, Vector3.right),
			Is.EqualTo(ThreatDirectionPositionMath.FacingWeight).Within(0.0001f));
		Assert.That(ThreatDirectionPositionMath.SectorOverlap(
				Vector3.right, 45f, Vector3.right, 15f),
			Is.EqualTo(1f).Within(0.0001f));
		Assert.That(ThreatDirectionPositionMath.UncertaintyBand(15f), Is.EqualTo(1));
		Assert.That(ThreatDirectionPositionMath.UncertaintyBand(30f), Is.EqualTo(2));
		Assert.That(ThreatDirectionPositionMath.UncertaintyBand(100f), Is.EqualTo(7));
		Assert.That(ThreatDirectionPositionMath.ProtectedHalfAngleDegrees(CoverType.Edge),
			Is.EqualTo(ThreatDirectionPositionMath.StandingProtectedHalfDegrees));
	}

	[Test]
	public void Reorientation_Thresholds()
	{
		Assert.That(ThreatDirectionReorientationMath.IsSignificantChange(
				Vector3.forward, RotateY(Vector3.forward, 49f), 0.5f),
			Is.False);
		Assert.That(ThreatDirectionReorientationMath.IsSignificantChange(
				Vector3.forward, RotateY(Vector3.forward, 51f), 0.5f),
			Is.True);
		Assert.That(ThreatDirectionReorientationMath.IsSignificantChange(
				Vector3.forward, RotateY(Vector3.forward, 51f), 0.39f),
			Is.False);
		Assert.That(ThreatDirectionReorientationMath.AllowsFacingUpdate(0.39f, false), Is.True);
		Assert.That(ThreatDirectionReorientationMath.AllowsFacingUpdate(0.39f, true), Is.False);
		Assert.That(ThreatDirectionReorientationMath.AllowsFacingUpdate(0.4f, true), Is.True);
	}

	[Test]
	public void RepositionGate_RequiresAngleAndConfidence()
	{
		Assert.That(ThreatDirectionRepositionMath.PassesRepositionGate(80f, 0.75f), Is.True);
		Assert.That(ThreatDirectionRepositionMath.PassesRepositionGate(79.9f, 0.75f), Is.False);
		Assert.That(ThreatDirectionRepositionMath.PassesRepositionGate(80f, 0.74f), Is.False);
		Assert.That(ThreatDirectionRepositionMath.PassesRepositionGate(0f, 0.75f, true), Is.True);
	}

	[Test]
	public void RepositionDecision_StaysFacesOrMoves()
	{
		Assert.That(
			ThreatDirectionRepositionMath.Decide(
				90f, 0.5f, CoverThreatFit.Poor, true, 2f, 2f, 3f, 3f, 1, 2),
			Is.EqualTo(ThreatDirectionRepositionKind.FaceOnly));
		Assert.That(
			ThreatDirectionRepositionMath.Decide(
				90f, 0.8f, CoverThreatFit.Poor, false, 2f, 2f, 3f, 3f, 1, 2),
			Is.EqualTo(ThreatDirectionRepositionKind.FaceOnly));
		Assert.That(
			ThreatDirectionRepositionMath.Decide(
				90f, 0.8f, CoverThreatFit.Good, true, 2f, 2f, 3f, 3f, 1, 2),
			Is.EqualTo(ThreatDirectionRepositionKind.Stay));
		Assert.That(
			ThreatDirectionRepositionMath.Decide(
				90f, 0.9f, CoverThreatFit.Poor, true, 2f, 2f, 3f, 3f, 1, 2,
				false, 0f, 0f, CoverThreatFit.Good),
			Is.EqualTo(ThreatDirectionRepositionKind.RepositionAllowed));
	}

	private static Vector3 RotateY(Vector3 _direction, float _degrees)
	{
		return Quaternion.Euler(0f, _degrees, 0f) * _direction;
	}
}
