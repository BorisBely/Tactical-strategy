using NUnit.Framework;
using UnityEngine;

public sealed class RtsCameraRigTests
{
	[Test]
	public void FreeFlyTransitionPreservesPositionAndRotation()
	{
		RtsCameraRig rig = CreateRig();
		Vector3 position = rig.GetCameraPosition();
		Quaternion rotation = rig.GetCameraRotation();

		rig.SetFreeFly(true);

		Assert.That(Vector3.Distance(rig.GetCameraPosition(), position), Is.LessThan(1e-5f));
		Assert.That(Quaternion.Angle(rig.GetCameraRotation(), rotation), Is.LessThan(0.001f));

		rig.SetFreeFly(false);

		Assert.That(Vector3.Distance(rig.GetCameraPosition(), position), Is.LessThan(1e-5f));
		Assert.That(Quaternion.Angle(rig.GetCameraRotation(), rotation), Is.LessThan(0.001f));
	}

	[Test]
	public void ForwardMovementInFreeFlyFollowsViewPitch()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0f, 0f, 0f);
		rig.Reset(Vector3.zero, 0f, 35f, 50f);
		rig.SetFreeFly(true);
		Vector3 start = rig.GetCameraPosition();
		Vector3 forward = rig.GetCameraRotation() * Vector3.forward;

		rig.Apply(new RtsCameraInput { Move = new Vector2(0f, 1f) }, 1f);

		Vector3 delta = rig.GetCameraPosition() - start;
		Assert.That(delta.sqrMagnitude, Is.GreaterThan(0.0001f));
		Assert.That(delta.y, Is.LessThan(0f));
		Assert.That(delta.z, Is.GreaterThan(0f));
		Assert.That(Vector3.Dot(delta.normalized, forward), Is.GreaterThan(0.9999f));
	}

	[Test]
	public void StrafeInFreeFlyStaysHorizontal()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0f, 0f, 0f);
		rig.Reset(Vector3.zero, 20f, 35f, 50f);
		rig.SetFreeFly(true);
		Vector3 start = rig.GetCameraPosition();

		rig.Apply(new RtsCameraInput { Move = new Vector2(1f, 0f) }, 0.5f);

		Vector3 delta = rig.GetCameraPosition() - start;
		Assert.That(delta.sqrMagnitude, Is.GreaterThan(0.0001f));
		Assert.That(Mathf.Abs(delta.y), Is.LessThan(1e-4f));
	}

	[Test]
	public void WheelInFreeFlyMovesAlongViewDirection()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0f, 0f, 0f);
		rig.Reset(Vector3.zero, 20f, 35f, 50f);
		rig.SetFreeFly(true);
		Vector3 forward = rig.GetCameraRotation() * Vector3.forward;
		Vector3 start = rig.GetCameraPosition();

		rig.Apply(new RtsCameraInput { Zoom = 1f }, 0.1f);

		Vector3 delta = rig.GetCameraPosition() - start;
		Assert.That(delta.sqrMagnitude, Is.GreaterThan(0.0001f));
		Assert.That(Vector3.Dot(delta.normalized, forward), Is.GreaterThan(0.9999f));

		rig.Apply(new RtsCameraInput { Zoom = -1f }, 0.1f);

		Vector3 backwardDelta = rig.GetCameraPosition() - start;
		Assert.That(backwardDelta.sqrMagnitude, Is.LessThan(1e-4f));
	}

	[Test]
	public void WheelInNormalModeChangesDistance()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0f, 0f, 0f);
		rig.Reset(Vector3.zero, 0f, 30f, 50f);
		float start = rig.Distance;

		rig.Apply(new RtsCameraInput { Zoom = 1f }, 0.016f);
		float zoomedIn = rig.Distance;
		Assert.That(zoomedIn, Is.LessThan(start));

		rig.Apply(new RtsCameraInput { Zoom = -1f }, 0.016f);
		Assert.That(rig.Distance, Is.GreaterThan(zoomedIn));
	}

	[Test]
	public void LeavingFreeFlyRecoversPitchIntoGameRange()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0f, 0.03f, 0f);
		rig.Reset(Vector3.zero, 0f, 30f, 50f);
		rig.SetFreeFly(true);

		for (int i = 0; i < 30; i++)
		{
			rig.Apply(new RtsCameraInput
			{
				RotateHeld = true,
				LookDegrees = new Vector2(0f, 10f)
			}, 0.05f);
		}

		Assert.That(rig.PitchDegrees, Is.LessThan(rig.MinPitch));
		float beforeExit = rig.PitchDegrees;

		rig.SetFreeFly(false);
		rig.Apply(default, 0.016f);

		Assert.That(rig.PitchDegrees, Is.GreaterThan(beforeExit));
		Assert.That(rig.PitchDegrees, Is.LessThan(rig.MinPitch));

		for (int i = 0; i < 100; i++)
			rig.Apply(default, 0.05f);

		Assert.That(rig.PitchDegrees, Is.GreaterThanOrEqualTo(rig.MinPitch - 0.01f));
		Assert.That(rig.PitchDegrees, Is.LessThanOrEqualTo(rig.MaxPitch + 0.01f));
	}

	[Test]
	public void BoundsClampHorizontalPositionAndFlightHeight()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0f, 0f, 0f);
		rig.BoundsPadding = 0f;
		rig.ClampHorizontalBounds = true;
		rig.WorldBounds = new Bounds(Vector3.zero, new Vector3(20f, 100f, 20f));
		rig.MinFlightY = -5f;
		rig.MaxFlightY = 20f;
		rig.Reset(Vector3.zero, 0f, 30f, 50f);
		rig.SetFreeFly(true);

		for (int i = 0; i < 200; i++)
			rig.Apply(new RtsCameraInput { Move = new Vector2(1f, 1f) }, 0.1f);

		Assert.That(rig.Focus.x, Is.LessThanOrEqualTo(10f + 1e-3f));
		Assert.That(rig.Focus.z, Is.LessThanOrEqualTo(10f + 1e-3f));
		Assert.That(rig.Focus.y, Is.GreaterThanOrEqualTo(-5f - 1e-3f));
		Assert.That(rig.Focus.y, Is.LessThanOrEqualTo(20f + 1e-3f));
	}

	[Test]
	public void SameInputProducesSameCameraState()
	{
		RtsCameraRig first = CreateRig();
		RtsCameraRig second = CreateRig();
		RtsCameraInput input = new RtsCameraInput
		{
			Move = new Vector2(0.7f, 0.4f),
			LookDegrees = new Vector2(1.5f, -0.5f),
			Zoom = 1f,
			RotateHeld = true
		};
		first.SetFreeFly(true);
		second.SetFreeFly(true);

		for (int i = 0; i < 30; i++)
		{
			first.Apply(input, 0.016f);
			second.Apply(input, 0.016f);
		}

		Assert.That(Vector3.Distance(first.Focus, second.Focus), Is.LessThan(1e-5f));
		Assert.That(Vector3.Distance(first.GetCameraPosition(), second.GetCameraPosition()), Is.LessThan(1e-5f));
		Assert.That(first.YawDegrees, Is.EqualTo(second.YawDegrees).Within(1e-5f));
		Assert.That(first.PitchDegrees, Is.EqualTo(second.PitchDegrees).Within(1e-5f));
		Assert.That(first.Distance, Is.EqualTo(second.Distance).Within(1e-5f));
	}

	private static RtsCameraRig CreateRig()
	{
		RtsCameraRig rig = new RtsCameraRig();
		rig.Configure(10f, 12f, 100f, 10f, 0f);
		rig.ConfigureSmoothing(0f, 0f, 0f);
		rig.ClampHorizontalBounds = false;
		rig.MinFlightY = -1000f;
		rig.MaxFlightY = 1000f;
		rig.ResetFromView(new Vector3(0f, 25f, -40f), new Vector3(0f, 5f, 0f));
		return rig;
	}
}
