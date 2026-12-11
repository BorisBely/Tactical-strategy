using NUnit.Framework;
using UnityEngine;

public sealed class AIUnitZonePositionTests
{
	[Test]
	public void TryPlanarUnit_NormalizesOrRejectsVertical()
	{
		Assert.That(ZonePositionSurfaceMath.TryPlanarUnit(new Vector3(3f, 5f, 4f), out Vector3 planar), Is.True);
		Assert.That((planar - new Vector3(0.6f, 0f, 0.8f)).sqrMagnitude, Is.LessThan(1e-6f));
		Assert.That(ZonePositionSurfaceMath.TryPlanarUnit(Vector3.up, out _), Is.False);
	}

	[Test]
	public void BuildInterval_RespectsInsetAndFit()
	{
		Assert.That(ZonePositionSurfaceMath.TryBuildInterval(2f, 0.3f, 0.1f, 0.2f, out float min, out float max),
			Is.True);
		Assert.That(min, Is.EqualTo(-0.4f).Within(0.0001f));
		Assert.That(max, Is.EqualTo(0.4f).Within(0.0001f));
		Assert.That(ZonePositionSurfaceMath.TryBuildInterval(0.8f, 0.5f, 0f, 0f, out _, out _), Is.False);
	}

	[Test]
	public void ProtectionSide_AndFacingFollowThreat()
	{
		Assert.That(ZonePositionSurfaceMath.ProtectionSideSign(Vector3.forward, Vector3.forward),
			Is.EqualTo(-1));
		Assert.That(ZonePositionSurfaceMath.ProtectionSideSign(Vector3.back, Vector3.forward),
			Is.EqualTo(1));
		Assert.That(ZonePositionSurfaceMath.ProtectionSideSign(Vector3.zero, Vector3.forward),
			Is.EqualTo(1));
		Assert.That(ZonePositionSurfaceMath.DesiredFacing(Vector3.forward, 1),
			Is.EqualTo(Vector3.back));
		Assert.That(ZonePositionSurfaceMath.DesiredFacing(Vector3.forward, -1),
			Is.EqualTo(Vector3.forward));
	}

	[Test]
	public void OutsideOffset_UsesStandoffOrHalfDepth()
	{
		Assert.That(ZonePositionSurfaceMath.OutsideOffset(0.2f, 0f), Is.EqualTo(0.2f).Within(0.0001f));
		Assert.That(ZonePositionSurfaceMath.OutsideOffset(0.2f, 1f), Is.EqualTo(0.55f).Within(0.0001f));
	}

	[Test]
	public void SurfacePointAndStandPosition_AreConsistent()
	{
		Vector3 surface = ZonePositionSurfaceMath.SurfacePoint(Vector3.zero, Vector3.right, 2f);
		Assert.That(surface, Is.EqualTo(new Vector3(2f, 0f, 0f)));
		Vector3 stance = ZonePositionSurfaceMath.StandPosition(surface, Vector3.forward, -1, 0.45f);
		Assert.That((stance - new Vector3(2f, 0f, -0.45f)).sqrMagnitude, Is.LessThan(1e-6f));
		Assert.That(ZonePositionSurfaceMath.AlongAxis(
				new Vector3(2f, 1f, 0f), Vector3.zero, Vector3.right),
			Is.EqualTo(2f).Within(0.0001f));
	}

	[Test]
	public void ZoneResult_SuccessOwnsPositionFacingAndExposure()
	{
		ZonePositionResult result = ZonePositionResult.Success(
			new Vector3(1f, 0f, 2f), Vector3.forward, ZoneExposureMode.Hidden);
		Assert.That(result.Status, Is.EqualTo(ZonePositionStatus.Success));
		Assert.That(result.HasDesiredPosition, Is.True);
		Assert.That(result.DesiredPosition, Is.EqualTo(new Vector3(1f, 0f, 2f)));
		Assert.That(result.DesiredFacing, Is.EqualTo(Vector3.forward));
		Assert.That(result.ExposureMode, Is.EqualTo(ZoneExposureMode.Hidden));

		ZonePositionResult withFacing = result.WithFacing(Vector3.right);
		Assert.That(withFacing.DesiredFacing, Is.EqualTo(Vector3.right));
		ZonePositionResult withExposure = result.WithExposure(
			ZoneExposureMode.Peek, ZoneExposureReason.PartialExposure);
		Assert.That(withExposure.ExposureMode, Is.EqualTo(ZoneExposureMode.Peek));
	}

	[Test]
	public void ZoneResult_NoPositionHasNoVectors()
	{
		ZonePositionResult result = ZonePositionResult.NoPosition(
			ZonePositionFailureReason.NoCandidatePosition);
		Assert.That(result.Status, Is.EqualTo(ZonePositionStatus.NoPosition));
		Assert.That(result.HasDesiredPosition, Is.False);
		Assert.That(result.DesiredPosition, Is.EqualTo(Vector3.zero));
		Assert.That(result.DesiredFacing, Is.EqualTo(Vector3.zero));
	}

	[Test]
	public void ZoneFallbackPolicy_IsExplicitPerRequestKind()
	{
		Assert.That(ZoneTacticalFailure.IsFallbackAllowed(
				ZoneTacticalRequestKind.Zone, ZoneTacticalFallbackPolicy.None),
			Is.False);
		Assert.That(ZoneTacticalFailure.IsFallbackAllowed(
				ZoneTacticalRequestKind.Zone, ZoneTacticalFallbackPolicy.Stop),
			Is.True);
		Assert.That(ZoneTacticalFailure.IsFallbackAllowed(
				ZoneTacticalRequestKind.Zone, ZoneTacticalFallbackPolicy.LegacyCoverCandidate),
			Is.False);
		Assert.That(ZoneTacticalFailure.IsFallbackAllowed(
				ZoneTacticalRequestKind.Legacy, ZoneTacticalFallbackPolicy.LegacyCoverCandidate),
			Is.True);
		Assert.That(ZoneTacticalFailure.IsFallbackAllowed(
				ZoneTacticalRequestKind.Zone, ZoneTacticalFallbackPolicy.MissionDestination),
			Is.True);
	}
}
