using NUnit.Framework;
using UnityEngine;

public sealed class RtsCameraRigTests
{
	[Test]
	public void ForwardAndBackwardMovementFollowViewDirection()
	{
		RtsCameraRig rig = CreateRig();
		rig.ResetFromView(new Vector3(0f, 30f, -40f), 0f, 35f);
		Vector3 forward = rig.GetCameraRotation() * Vector3.forward;
		Vector3 start = rig.Position;

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly, Move = new Vector2(0f, 1f) }, 0.1f);

		Vector3 delta = rig.Position - start;
		Assert.That(delta.sqrMagnitude, Is.GreaterThan(0.0001f));
		Assert.That(delta.y, Is.LessThan(0f));
		Assert.That(delta.z, Is.GreaterThan(0f));
		Assert.That(Vector3.Dot(delta.normalized, forward), Is.GreaterThan(0.9999f));

		rig.ResetFromView(start, 0f, 35f);
		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly, Move = new Vector2(0f, -1f) }, 0.1f);

		Vector3 backwardDelta = rig.Position - start;
		Assert.That(backwardDelta.sqrMagnitude, Is.GreaterThan(0.0001f));
		Assert.That(Vector3.Dot(backwardDelta.normalized, forward), Is.LessThan(-0.9999f));
	}

	[Test]
	public void StrafeStaysHorizontal()
	{
		RtsCameraRig rig = CreateRig();
		rig.ResetFromView(new Vector3(0f, 30f, -40f), 20f, 35f);
		Vector3 start = rig.Position;

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly, Move = new Vector2(1f, 0f) }, 0.1f);

		Vector3 rightDelta = rig.Position - start;
		Assert.That(rightDelta.sqrMagnitude, Is.GreaterThan(0.0001f));
		Assert.That(Mathf.Abs(rightDelta.y), Is.LessThan(1e-4f));

		rig.ResetFromView(start, 20f, 35f);
		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly, Move = new Vector2(-1f, 0f) }, 0.1f);

		Vector3 leftDelta = rig.Position - start;
		Assert.That(leftDelta.sqrMagnitude, Is.GreaterThan(0.0001f));
		Assert.That(Mathf.Abs(leftDelta.y), Is.LessThan(1e-4f));
		Assert.That(Vector3.Dot(rightDelta.normalized, leftDelta.normalized), Is.LessThan(-0.9999f));
	}

	[Test]
	public void DiagonalInputIsNormalized()
	{
		RtsCameraRig rig = CreateRig();
		rig.ResetFromView(new Vector3(0f, 30f, 0f), 0f, 0f);
		Vector3 start = rig.Position;

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly, Move = new Vector2(0f, 1f) }, 0.2f);
		float straightDistance = Vector3.Distance(start, rig.Position);

		rig.ResetFromView(start, 0f, 0f);
		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly, Move = new Vector2(1f, 1f) }, 0.2f);
		float diagonalDistance = Vector3.Distance(start, rig.Position);

		Assert.That(straightDistance, Is.GreaterThan(0.001f));
		Assert.That(diagonalDistance, Is.EqualTo(straightDistance).Within(1e-4f));
	}

	[Test]
	public void BoundsClampHorizontalPositionAndLeaveNoVelocity()
	{
		RtsCameraRig rig = CreateRig();
		rig.Configure(25f, 3f, 0.35f, 2f, 60f, 0f, -5f, 20f);
		rig.ConfigureSmoothing(0f, 0f, 0f);
		rig.ClampHorizontalBounds = true;
		rig.WorldBounds = new Bounds(Vector3.zero, new Vector3(20f, 100f, 20f));
		rig.ResetFromView(Vector3.zero, 0f, 0f);

		for (int i = 0; i < 200; i++)
			rig.Apply(new RtsCameraInput { Move = new Vector2(1f, 1f), FastForward = true }, 0.1f);

		Assert.That(rig.Position.x, Is.EqualTo(10f).Within(1e-3f));
		Assert.That(rig.Position.z, Is.EqualTo(10f).Within(1e-3f));
		Assert.That(rig.Position.y, Is.EqualTo(0f).Within(1e-3f));

		Vector3 clamped = rig.Position;
		rig.Apply(default, 0.1f);
		Assert.That(Vector3.Distance(rig.Position, clamped), Is.LessThan(1e-5f));
	}

	[Test]
	public void HeightClampZerosVerticalVelocity()
	{
		RtsCameraRig rig = CreateRig();
		rig.Configure(25f, 3f, 0.35f, 2f, 60f, 0f, -5f, 20f);
		rig.ConfigureSmoothing(0f, 0f, 0f);
		rig.ClampHorizontalBounds = false;
		rig.ResetFromView(Vector3.zero, 0f, -45f);

		for (int i = 0; i < 100; i++)
			rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly, Move = new Vector2(0f, 1f), FastForward = true }, 0.1f);

		Assert.That(rig.Position.y, Is.EqualTo(20f).Within(1e-3f));
		Vector3 clamped = rig.Position;
		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly }, 0.1f);
		Assert.That(Vector3.Distance(rig.Position, clamped), Is.LessThan(1e-5f));

		rig.ResetFromView(Vector3.zero, 0f, 45f);
		for (int i = 0; i < 100; i++)
			rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly, Move = new Vector2(0f, 1f), FastForward = true }, 0.1f);

		Assert.That(rig.Position.y, Is.EqualTo(-5f).Within(1e-3f));
		clamped = rig.Position;
		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly }, 0.1f);
		Assert.That(Vector3.Distance(rig.Position, clamped), Is.LessThan(1e-5f));
	}

	[Test]
	public void PitchReachesLimitAndDoesNotRecoverAfterRelease()
	{
		RtsCameraRig rig = CreateRig();
		rig.ResetFromView(Vector3.zero, 0f, 0f);

		for (int i = 0; i < 100; i++)
		{
			rig.Apply(new RtsCameraInput
			{
				Mode = RtsCameraMode.Fly,
				RotateHeld = true,
				LookDegrees = new Vector2(0f, -10f)
			}, 0.05f);
		}

		Assert.That(rig.PitchDegrees, Is.EqualTo(89f).Within(1e-3f));
		Assert.That(rig.TargetPitchDegrees, Is.EqualTo(89f).Within(1e-3f));

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly }, 0.5f);
		Assert.That(rig.PitchDegrees, Is.EqualTo(89f).Within(1e-3f));

		for (int i = 0; i < 200; i++)
		{
			rig.Apply(new RtsCameraInput
			{
				Mode = RtsCameraMode.Fly,
				RotateHeld = true,
				LookDegrees = new Vector2(0f, 10f)
			}, 0.05f);
		}

		Assert.That(rig.PitchDegrees, Is.EqualTo(-89f).Within(1e-3f));
		Assert.That(rig.TargetPitchDegrees, Is.EqualTo(-89f).Within(1e-3f));

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly }, 0.5f);
		Assert.That(rig.PitchDegrees, Is.EqualTo(-89f).Within(1e-3f));
	}

	[Test]
	public void AltitudeAffectsMoveSpeed()
	{
		RtsCameraRig rig = CreateRig();
		rig.ClampHorizontalBounds = false;

		rig.ResetFromView(new Vector3(0f, 0.2f, 0f), 0f, 0f);
		Vector3 lowStart = rig.Position;
		rig.Apply(new RtsCameraInput { Move = new Vector2(0f, 1f) }, 0.25f);
		float lowDistance = Vector3.Distance(lowStart, rig.Position);

		rig.ResetFromView(new Vector3(0f, 60f, 0f), 0f, 0f);
		Vector3 highStart = rig.Position;
		rig.Apply(new RtsCameraInput { Move = new Vector2(0f, 1f) }, 0.25f);
		float highDistance = Vector3.Distance(highStart, rig.Position);

		Assert.That(lowDistance, Is.EqualTo(25f * 0.35f * 0.25f).Within(1e-4f));
		Assert.That(highDistance, Is.EqualTo(25f * 2f * 0.25f).Within(1e-4f));
		Assert.That(highDistance, Is.GreaterThan(lowDistance));
	}

	[Test]
	public void ShiftMultipliesSpeedByFastMoveMultiplier()
	{
		RtsCameraRig rig = CreateRig();
		rig.ResetFromView(new Vector3(0f, 30f, 0f), 0f, 0f);
		Vector3 start = rig.Position;

		rig.Apply(new RtsCameraInput { Move = new Vector2(0f, 1f) }, 0.1f);
		float normalDistance = Vector3.Distance(start, rig.Position);

		rig.ResetFromView(start, 0f, 0f);
		rig.Apply(new RtsCameraInput { Move = new Vector2(0f, 1f), FastForward = true }, 0.1f);
		float fastDistance = Vector3.Distance(start, rig.Position);

		Assert.That(normalDistance, Is.GreaterThan(0.001f));
		Assert.That(fastDistance, Is.EqualTo(normalDistance * 3f).Within(1e-4f));
	}

	[Test]
	public void MovementSmoothingAcceleratesAndStopsGradually()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0.08f, 0f, 0f);
		rig.ClampHorizontalBounds = false;
		rig.ResetFromView(new Vector3(0f, 30f, 0f), 0f, 0f);

		float steadySpeed = 25f * Mathf.Lerp(0.35f, 2f, Mathf.InverseLerp(0.2f, 60f, 30f));
		float dt = 0.016f;
		float maxStep = steadySpeed * dt;

		Vector3 previous = rig.Position;
		rig.Apply(new RtsCameraInput { Move = new Vector2(0f, 1f) }, dt);
		float firstStep = Vector3.Distance(previous, rig.Position);
		Assert.That(firstStep, Is.GreaterThan(0f));
		Assert.That(firstStep, Is.LessThan(maxStep * 0.5f));

		float previousStep = firstStep;
		for (int i = 0; i < 60; i++)
		{
			previous = rig.Position;
			rig.Apply(new RtsCameraInput { Move = new Vector2(0f, 1f) }, dt);
			float step = Vector3.Distance(previous, rig.Position);
			Assert.That(step, Is.LessThanOrEqualTo(maxStep + 1e-4f));
			Assert.That(step, Is.GreaterThanOrEqualTo(previousStep - 1e-5f));
			previousStep = step;
		}

		Assert.That(previousStep, Is.GreaterThan(maxStep * 0.9f));

		float steadyStep = previousStep;
		previous = rig.Position;
		rig.Apply(default, dt);
		float firstStopStep = Vector3.Distance(previous, rig.Position);
		Assert.That(firstStopStep, Is.GreaterThan(0f));
		Assert.That(firstStopStep, Is.LessThan(steadyStep));

		previousStep = firstStopStep;
		for (int i = 0; i < 120; i++)
		{
			previous = rig.Position;
			rig.Apply(default, dt);
			float step = Vector3.Distance(previous, rig.Position);
			Assert.That(step, Is.LessThanOrEqualTo(previousStep + 1e-5f));
			previousStep = step;
		}

		Assert.That(previousStep, Is.LessThan(1e-4f));
	}

	[Test]
	public void SameInputSequenceProducesSameState()
	{
		RtsCameraRig first = CreateDeterministicRig();
		RtsCameraRig second = CreateDeterministicRig();
		RtsCameraInput input = new RtsCameraInput
		{
			Mode = RtsCameraMode.Fly,
			Move = new Vector2(0.7f, 0.4f),
			LookDegrees = new Vector2(1.5f, -0.5f),
			RotateHeld = true,
			FastForward = true
		};

		for (int i = 0; i < 30; i++)
		{
			first.Apply(input, 0.016f);
			second.Apply(input, 0.016f);
		}

		Assert.That(Vector3.Distance(first.Position, second.Position), Is.LessThan(1e-5f));
		Assert.That(Vector3.Distance(first.TargetPosition, second.TargetPosition), Is.LessThan(1e-5f));
		Assert.That(Vector3.Distance(first.GetCameraPosition(), second.GetCameraPosition()), Is.LessThan(1e-5f));
		Assert.That(first.YawDegrees, Is.EqualTo(second.YawDegrees).Within(1e-5f));
		Assert.That(first.PitchDegrees, Is.EqualTo(second.PitchDegrees).Within(1e-5f));
	}

	[Test]
	public void ResetFromTransformRoundTripsPositionAndRotation()
	{
		RtsCameraRig rig = new RtsCameraRig();
		rig.Configure(25f, 3f, 0.35f, 2f, 60f, 0f, 0.2f, 150f);
		rig.ConfigureSmoothing(0.08f, 0.03f, 0.1f);
		rig.ClampHorizontalBounds = false;

		Vector3 position = new Vector3(12f, 34f, -56f);
		Quaternion[] rotations =
		{
			Quaternion.Euler(25f, 40f, 0f),
			Quaternion.Euler(-35f, -120f, 0f),
			Quaternion.Euler(0f, 1f, 0f),
			Quaternion.Euler(0f, -1f, 0f),
			Quaternion.Euler(89f, 15f, 0f),
			Quaternion.Euler(-89f, 200f, 0f)
		};

		foreach (Quaternion rotation in rotations)
		{
			rig.ResetFromTransform(position, rotation);

			Assert.That(Vector3.Distance(rig.Position, position), Is.LessThan(1e-4f));
			Assert.That(Quaternion.Angle(rig.GetCameraRotation(), rotation), Is.LessThan(0.05f));
			AssertFinite(rig);

			rig.Apply(default, 0.1f);

			Assert.That(Vector3.Distance(rig.Position, position), Is.LessThan(1e-5f));
			Assert.That(Vector3.Distance(rig.TargetPosition, position), Is.LessThan(1e-5f));
			Assert.That(Quaternion.Angle(rig.GetCameraRotation(), rotation), Is.LessThan(0.05f));
		}

		rig.ResetFromTransform(position, Quaternion.Euler(0f, 1f, 0f));
		Assert.That(rig.YawDegrees, Is.EqualTo(359f).Within(0.05f));

		rig.ResetFromTransform(position, Quaternion.Euler(0f, -1f, 0f));
		Assert.That(rig.YawDegrees, Is.EqualTo(1f).Within(0.05f));

		rig.ResetFromTransform(position, Quaternion.Euler(89f, 0f, 0f));
		Assert.That(rig.PitchDegrees, Is.EqualTo(89f).Within(0.05f));

		rig.ResetFromTransform(position, Quaternion.Euler(-89f, 0f, 0f));
		Assert.That(rig.PitchDegrees, Is.EqualTo(-89f).Within(0.05f));
	}

	[Test]
	public void ResetFromTransformClearsVelocityAndFocusTransition()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0.08f, 0.03f, 0.1f);
		rig.ResetFromView(new Vector3(0f, 30f, 0f), 0f, 30f);

		for (int i = 0; i < 10; i++)
			rig.Apply(new RtsCameraInput { Move = new Vector2(0f, 1f) }, 0.05f);

		rig.FocusOn(new Vector3(50f, 0f, 50f));
		rig.Apply(default, 0.05f);

		Vector3 resetPosition = new Vector3(-10f, 45f, 20f);
		Quaternion resetRotation = Quaternion.Euler(20f, 130f, 0f);
		rig.ResetFromTransform(resetPosition, resetRotation);

		Assert.That(Vector3.Distance(rig.Position, resetPosition), Is.LessThan(1e-4f));
		Assert.That(Vector3.Distance(rig.TargetPosition, resetPosition), Is.LessThan(1e-5f));
		Assert.That(Quaternion.Angle(rig.GetCameraRotation(), resetRotation), Is.LessThan(0.05f));

		for (int i = 0; i < 10; i++)
			rig.Apply(default, 0.1f);

		Assert.That(Vector3.Distance(rig.Position, resetPosition), Is.LessThan(1e-5f));
		Assert.That(Quaternion.Angle(rig.GetCameraRotation(), resetRotation), Is.LessThan(0.05f));
	}

	[Test]
	public void FocusOnTransitionsSmoothlyAndCentersPointWhilePreservingPose()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0.08f, 0.03f, 0.1f);
		rig.ResetFromView(new Vector3(0f, 40f, -40f), 0f, 30f);
		Vector3 worldPoint = new Vector3(10f, 0f, 20f);
		Vector3 startPosition = rig.Position;
		float startYaw = rig.YawDegrees;
		float startPitch = rig.PitchDegrees;

		rig.FocusOn(worldPoint);

		Assert.That(Vector3.Distance(rig.Position, startPosition), Is.LessThan(1e-6f));
		Assert.That(rig.YawDegrees, Is.EqualTo(startYaw));
		Assert.That(rig.PitchDegrees, Is.EqualTo(startPitch));

		float startToTarget = Vector3.Distance(startPosition, rig.TargetPosition);
		Assert.That(startToTarget, Is.GreaterThan(1f));

		rig.Apply(default, 0.05f);

		Assert.That(Vector3.Distance(rig.Position, startPosition), Is.GreaterThan(0.001f));
		Assert.That(Vector3.Distance(rig.Position, startPosition), Is.LessThan(startToTarget * 0.5f));
		Assert.That(Vector3.Distance(rig.Position, rig.TargetPosition), Is.GreaterThan(0.0001f));

		Advance(rig, 200);

		Assert.That(Vector3.Distance(rig.Position, rig.TargetPosition), Is.LessThan(1e-5f));
		Assert.That(rig.Position.y, Is.EqualTo(startPosition.y).Within(1e-4f));
		Assert.That(rig.YawDegrees, Is.EqualTo(startYaw).Within(1e-4f));
		Assert.That(rig.PitchDegrees, Is.EqualTo(startPitch).Within(1e-4f));

		Vector3 forward = rig.GetCameraRotation() * Vector3.forward;
		Vector3 toPoint = worldPoint - rig.Position;
		Assert.That(Vector3.Dot(toPoint.normalized, forward), Is.GreaterThan(0.99999f));
		Assert.That(Vector3.Cross(forward, toPoint.normalized).magnitude, Is.LessThan(1e-3f));
	}

	[Test]
	public void RepeatedFocusOnOnlyChangesTargetAndWasdCancelsTransition()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0f, 0f, 0.1f);
		rig.ResetFromView(new Vector3(0f, 40f, -40f), 0f, 30f);

		rig.FocusOn(new Vector3(10f, 0f, 20f));
		Advance(rig, 2);
		Vector3 midPosition = rig.Position;

		rig.FocusOn(new Vector3(-30f, 0f, 60f));

		Assert.That(Vector3.Distance(rig.Position, midPosition), Is.LessThan(1e-6f));
		Assert.That(Vector3.Distance(rig.TargetPosition, midPosition), Is.GreaterThan(1f));

		Vector3 beforeWasd = rig.Position;
		Vector3 forward = rig.GetCameraRotation() * Vector3.forward;
		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly, Move = new Vector2(0f, 1f) }, 0.1f);

		Vector3 moved = rig.Position - beforeWasd;
		Assert.That(moved.sqrMagnitude, Is.GreaterThan(0.0001f));
		Assert.That(Vector3.Dot(moved.normalized, forward), Is.GreaterThan(0.9999f));
		Assert.That(Vector3.Distance(rig.TargetPosition, rig.Position), Is.LessThan(1e-5f));

		Vector3 afterCancel = rig.Position;
		rig.Apply(default, 0.5f);
		Assert.That(Vector3.Distance(rig.Position, afterCancel), Is.LessThan(1e-5f));
	}

	[Test]
	public void FocusOnFallbackWhenLookingHorizontallyOrUpKeepsAnglesAndHeight()
	{
		float[] pitches = { 0f, 0.5f, -30f };

		foreach (float pitch in pitches)
		{
			RtsCameraRig rig = CreateRig();
			rig.ConfigureSmoothing(0f, 0f, 0.1f);
			rig.ResetFromView(new Vector3(0f, 30f, 0f), 20f, pitch);
			Vector3 worldPoint = new Vector3(10f, 0f, 20f);

			rig.FocusOn(worldPoint);
			Advance(rig, 200);

			AssertFinite(rig);
			Assert.That(rig.Position.x, Is.EqualTo(worldPoint.x).Within(1e-3f));
			Assert.That(rig.Position.z, Is.EqualTo(worldPoint.z).Within(1e-3f));
			Assert.That(rig.Position.y, Is.EqualTo(30f).Within(1e-4f));
			Assert.That(rig.YawDegrees, Is.EqualTo(20f).Within(1e-4f));
			Assert.That(rig.PitchDegrees, Is.EqualTo(pitch).Within(1e-4f));
			Assert.That(rig.TargetYawDegrees, Is.EqualTo(20f).Within(1e-4f));
			Assert.That(rig.TargetPitchDegrees, Is.EqualTo(pitch).Within(1e-4f));
		}
	}

	[Test]
	public void FocusOnFallbackWhenPointIsBehindGroundRayDoesNotProduceInvalidTarget()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0f, 0f, 0.1f);
		rig.ResetFromView(new Vector3(0f, 40f, -40f), 0f, 30f);
		Vector3 worldPoint = new Vector3(10f, 100f, 20f);

		rig.FocusOn(worldPoint);

		AssertFinite(rig);
		Assert.That(rig.TargetPosition.x, Is.EqualTo(10f).Within(1e-4f));
		Assert.That(rig.TargetPosition.y, Is.EqualTo(40f).Within(1e-4f));
		Assert.That(rig.TargetPosition.z, Is.EqualTo(20f).Within(1e-4f));

		Advance(rig, 200);

		AssertFinite(rig);
		Assert.That(Vector3.Distance(rig.Position, rig.TargetPosition), Is.LessThan(1e-5f));
		Assert.That(rig.Position.x, Is.EqualTo(10f).Within(1e-3f));
		Assert.That(rig.Position.y, Is.EqualTo(40f).Within(1e-4f));
		Assert.That(rig.Position.z, Is.EqualTo(20f).Within(1e-3f));
		Assert.That(rig.YawDegrees, Is.EqualTo(0f).Within(1e-4f));
		Assert.That(rig.PitchDegrees, Is.EqualTo(30f).Within(1e-4f));
	}

	[Test]
	public void FocusOnTargetIsClampedToWorldBounds()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0f, 0f, 0.1f);
		rig.ClampHorizontalBounds = true;
		rig.WorldBounds = new Bounds(Vector3.zero, new Vector3(20f, 100f, 20f));
		rig.BoundsPadding = 0f;
		rig.ResetFromView(new Vector3(0f, 30f, 0f), 0f, 30f);

		rig.FocusOn(new Vector3(100f, 0f, 100f));

		Assert.That(rig.TargetPosition.x, Is.EqualTo(10f).Within(1e-4f));
		Assert.That(rig.TargetPosition.y, Is.EqualTo(30f).Within(1e-4f));
		Assert.That(rig.TargetPosition.z, Is.EqualTo(10f).Within(1e-4f));

		Advance(rig, 200);

		Assert.That(rig.Position.x, Is.EqualTo(10f).Within(1e-3f));
		Assert.That(rig.Position.y, Is.EqualTo(30f).Within(1e-4f));
		Assert.That(rig.Position.z, Is.EqualTo(10f).Within(1e-3f));
	}

	[Test]
	public void NonFiniteInputAndDeltaTimeDoNotCorruptState()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0.08f, 0.03f, 0.1f);
		rig.ResetFromView(new Vector3(5f, 30f, -10f), 20f, 25f);
		Vector3 position = rig.Position;
		Vector3 targetPosition = rig.TargetPosition;
		float yaw = rig.YawDegrees;
		float pitch = rig.PitchDegrees;
		float targetYaw = rig.TargetYawDegrees;
		float targetPitch = rig.TargetPitchDegrees;

		rig.Apply(new RtsCameraInput
		{
			Mode = RtsCameraMode.Fly,
			Move = new Vector2(float.NaN, 1f),
			LookDegrees = new Vector2(float.PositiveInfinity, float.NaN),
			RotateHeld = true,
			FastForward = true
		}, 0.016f);

		AssertFinite(rig);
		Assert.That(Vector3.Distance(rig.Position, position), Is.LessThan(1e-6f));
		Assert.That(Vector3.Distance(rig.TargetPosition, targetPosition), Is.LessThan(1e-6f));
		Assert.That(rig.YawDegrees, Is.EqualTo(yaw).Within(1e-5f));
		Assert.That(rig.PitchDegrees, Is.EqualTo(pitch).Within(1e-5f));
		Assert.That(rig.TargetYawDegrees, Is.EqualTo(targetYaw).Within(1e-5f));
		Assert.That(rig.TargetPitchDegrees, Is.EqualTo(targetPitch).Within(1e-5f));

		RtsCameraInput moveInput = new RtsCameraInput
		{
			Mode = RtsCameraMode.Fly,
			Move = new Vector2(0f, 1f),
			FastForward = true
		};
		float[] invalidDeltas =
		{
			0f,
			-0.1f,
			float.NaN,
			float.PositiveInfinity,
			float.NegativeInfinity
		};

		foreach (float deltaSeconds in invalidDeltas)
			rig.Apply(moveInput, deltaSeconds);

		AssertFinite(rig);
		Assert.That(Vector3.Distance(rig.Position, position), Is.LessThan(1e-6f));
		Assert.That(Vector3.Distance(rig.TargetPosition, targetPosition), Is.LessThan(1e-6f));
		Assert.That(rig.YawDegrees, Is.EqualTo(yaw).Within(1e-5f));
		Assert.That(rig.PitchDegrees, Is.EqualTo(pitch).Within(1e-5f));

		rig.FocusOn(new Vector3(float.NaN, 0f, 0f));
		Assert.That(Vector3.Distance(rig.TargetPosition, targetPosition), Is.LessThan(1e-6f));

		rig.Apply(moveInput, 0.05f);

		AssertFinite(rig);
		Assert.That(Vector3.Distance(rig.Position, position), Is.GreaterThan(0.001f));
	}

	[Test]
	public void PanModeMovesHorizontallyAndIgnoresLook()
	{
		RtsCameraRig rig = CreateRig();
		rig.ResetFromView(new Vector3(0f, 30f, -40f), 20f, 35f);
		Vector3 start = rig.Position;
		float yaw = rig.YawDegrees;
		float pitch = rig.PitchDegrees;
		float targetYaw = rig.TargetYawDegrees;
		float targetPitch = rig.TargetPitchDegrees;

		rig.Apply(new RtsCameraInput
		{
			Mode = RtsCameraMode.Pan,
			Move = new Vector2(0f, 1f),
			RotateHeld = true,
			LookDegrees = new Vector2(40f, -25f)
		}, 0.1f);

		Vector3 delta = rig.Position - start;
		Assert.That(delta.sqrMagnitude, Is.GreaterThan(0.0001f));
		Assert.That(Mathf.Abs(delta.y), Is.LessThan(1e-5f));
		float yawRadians = yaw * Mathf.Deg2Rad;
		Vector3 horizontalForward = new Vector3(-Mathf.Sin(yawRadians), 0f, Mathf.Cos(yawRadians));
		Assert.That(Vector3.Dot(delta.normalized, horizontalForward), Is.GreaterThan(0.9999f));
		Assert.That(rig.YawDegrees, Is.EqualTo(yaw).Within(1e-4f));
		Assert.That(rig.PitchDegrees, Is.EqualTo(pitch).Within(1e-4f));
		Assert.That(rig.TargetYawDegrees, Is.EqualTo(targetYaw).Within(1e-4f));
		Assert.That(rig.TargetPitchDegrees, Is.EqualTo(targetPitch).Within(1e-4f));
		Assert.That(rig.Mode, Is.EqualTo(RtsCameraMode.Pan));

		rig.ResetFromView(start, 20f, 35f);
		rig.Apply(new RtsCameraInput
		{
			Mode = RtsCameraMode.Pan,
			Move = new Vector2(1f, 0f)
		}, 0.1f);

		Vector3 rightDelta = rig.Position - start;
		Vector3 right = Vector3.Cross(Vector3.up, horizontalForward).normalized;
		Assert.That(rightDelta.sqrMagnitude, Is.GreaterThan(0.0001f));
		Assert.That(Mathf.Abs(rightDelta.y), Is.LessThan(1e-5f));
		Assert.That(Vector3.Dot(rightDelta.normalized, right), Is.GreaterThan(0.9999f));
	}

	[Test]
	public void NativeMouseScrollIsNormalizedAndClamped()
	{
		Assert.That(RtsCameraRig.NormalizeScroll(120f), Is.EqualTo(1f).Within(1e-5f));
		Assert.That(RtsCameraRig.NormalizeScroll(-240f), Is.EqualTo(-2f).Within(1e-5f));
		Assert.That(RtsCameraRig.NormalizeScroll(0.5f), Is.EqualTo(0.5f).Within(1e-5f));
		Assert.That(RtsCameraRig.NormalizeScroll(1200f), Is.EqualTo(4f).Within(1e-5f));
		Assert.That(RtsCameraRig.NormalizeScroll(float.NaN), Is.EqualTo(0f));
	}

	[Test]
	public void CursorZoomKeepsAnchorOnTheSameViewRay()
	{
		RtsCameraRig rig = CreateRig();
		rig.ResetFromView(new Vector3(0f, 30f, 0f), 0f, 30f);
		Vector3 start = rig.Position;
		Vector3 anchor = new Vector3(6f, 0f, 10f);
		Vector3 offsetBefore = start - anchor;

		rig.Apply(new RtsCameraInput
		{
			Mode = RtsCameraMode.Pan,
			Scroll = 1f,
			ZoomToCursor = true,
			ZoomAnchor = anchor
		}, 0.1f);

		Vector3 offsetAfter = rig.Position - anchor;
		Assert.That(rig.Position.y, Is.LessThan(start.y));
		Assert.That(offsetAfter.magnitude, Is.LessThan(offsetBefore.magnitude));
		Assert.That(Vector3.Dot(offsetAfter.normalized, offsetBefore.normalized), Is.GreaterThan(0.9999f));
		Assert.That(Vector3.Cross(offsetBefore, offsetAfter).magnitude, Is.LessThan(1e-3f));
	}

	[Test]
	public void ZoomUsesIndependentSmoothing()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0f, 0f, 0f, 0.12f);
		rig.ResetFromView(new Vector3(0f, 30f, 0f), 0f, 30f);
		Vector3 start = rig.Position;
		float speedScale = Mathf.Lerp(0.35f, 2f, Mathf.InverseLerp(0.2f, 60f, 30f));
		float zoomWeight = 1f - Mathf.Exp(-0.016f / 0.12f);
		float expectedDistance = rig.ZoomStep * speedScale * zoomWeight;

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan, Scroll = 1f }, 0.016f);

		Assert.That(Vector3.Distance(start, rig.Position), Is.EqualTo(expectedDistance).Within(1e-4f));
	}

	[Test]
	public void PanScrollZoomsAlongViewAndFlyIgnoresScroll()
	{
		RtsCameraRig rig = CreateRig();
		rig.ResetFromView(new Vector3(0f, 30f, 0f), 0f, 30f);
		Vector3 start = rig.Position;
		Vector3 forward = rig.GetCameraRotation() * Vector3.forward;
		float speedScale = Mathf.Lerp(0.35f, 2f, Mathf.InverseLerp(0.2f, 60f, 30f));
		float expectedDistance = rig.ZoomStep * speedScale;

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan, Scroll = 1f }, 0.1f);

		Vector3 delta = rig.Position - start;
		Assert.That(delta.magnitude, Is.EqualTo(expectedDistance).Within(1e-3f));
		Assert.That(Vector3.Dot(delta.normalized, forward), Is.GreaterThan(0.9999f));
		Assert.That(rig.Position.y, Is.LessThan(start.y));
		Assert.That(rig.YawDegrees, Is.EqualTo(0f).Within(1e-4f));
		Assert.That(rig.PitchDegrees, Is.EqualTo(30f).Within(1e-4f));

		Vector3 resetPosition = new Vector3(0f, 30f, 0f);
		rig.ResetFromView(resetPosition, 0f, 30f);
		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly, Scroll = 1f }, 0.1f);

		Assert.That(Vector3.Distance(rig.Position, resetPosition), Is.LessThan(1e-6f));
	}

	[Test]
	public void PanScrollIsSmoothedAndDecaysToZero()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0.08f, 0f, 0f);
		rig.ResetFromView(new Vector3(0f, 30f, 0f), 0f, 30f);
		Vector3 start = rig.Position;
		Vector3 forward = rig.GetCameraRotation() * Vector3.forward;
		float speedScale = Mathf.Lerp(0.35f, 2f, Mathf.InverseLerp(0.2f, 60f, 30f));
		float expectedDistance = rig.ZoomStep * speedScale;

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan, Scroll = 1f }, 0.016f);
		float firstStep = Vector3.Distance(start, rig.Position);
		Assert.That(firstStep, Is.GreaterThan(0f));
		Assert.That(firstStep, Is.LessThan(expectedDistance * 0.5f));

		float previousStep = firstStep;
		for (int i = 0; i < 120; i++)
		{
			Vector3 before = rig.Position;
			rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan }, 0.016f);
			float step = Vector3.Distance(before, rig.Position);
			Assert.That(step, Is.LessThanOrEqualTo(previousStep + 1e-5f));
			previousStep = step;
		}

		Assert.That(previousStep, Is.LessThan(1e-4f));
		Vector3 total = rig.Position - start;
		Assert.That(total.magnitude, Is.EqualTo(expectedDistance).Within(1e-2f));
		Assert.That(Vector3.Dot(total.normalized, forward), Is.GreaterThan(0.9999f));
	}

	[Test]
	public void SwitchingFromFlyToPanClearsVelocityAndKeepsPose()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0.08f, 0f, 0f);
		rig.ResetFromView(new Vector3(0f, 30f, 0f), 15f, 30f);

		for (int i = 0; i < 20; i++)
			rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly, Move = new Vector2(0f, 1f) }, 0.05f);

		Assert.That(rig.Mode, Is.EqualTo(RtsCameraMode.Fly));
		Vector3 beforeSwitch = rig.Position;
		float yaw = rig.YawDegrees;
		float pitch = rig.PitchDegrees;

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan }, 0.05f);

		Assert.That(rig.Mode, Is.EqualTo(RtsCameraMode.Pan));
		Assert.That(Vector3.Distance(rig.Position, beforeSwitch), Is.LessThan(1e-6f));
		Assert.That(rig.YawDegrees, Is.EqualTo(yaw).Within(1e-4f));
		Assert.That(rig.PitchDegrees, Is.EqualTo(pitch).Within(1e-4f));

		for (int i = 0; i < 20; i++)
			rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan }, 0.05f);

		Assert.That(Vector3.Distance(rig.Position, beforeSwitch), Is.LessThan(1e-5f));
	}

	[Test]
	public void SwitchingFromPanToFlyClearsPendingZoom()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0.08f, 0f, 0f);
		rig.ResetFromView(new Vector3(0f, 30f, 0f), 0f, 30f);

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan, Scroll = 1f }, 0.016f);
		Vector3 beforeSwitch = rig.Position;
		Assert.That(rig.Position.y, Is.LessThan(30f));

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly }, 0.05f);

		Assert.That(rig.Mode, Is.EqualTo(RtsCameraMode.Fly));
		Assert.That(Vector3.Distance(rig.Position, beforeSwitch), Is.LessThan(1e-6f));

		for (int i = 0; i < 20; i++)
			rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly }, 0.05f);

		Assert.That(Vector3.Distance(rig.Position, beforeSwitch), Is.LessThan(1e-5f));
	}

	[Test]
	public void PanScrollCancelsFocusTransition()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0f, 0f, 0.1f);
		rig.ResetFromView(new Vector3(0f, 40f, -40f), 0f, 30f);
		rig.FocusOn(new Vector3(10f, 0f, 20f));

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan }, 0.05f);
		Assert.That(Vector3.Distance(rig.Position, rig.TargetPosition), Is.GreaterThan(1f));

		Vector3 beforeScroll = rig.Position;
		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan, Scroll = 1f }, 0.05f);

		Assert.That(Vector3.Distance(rig.Position, beforeScroll), Is.GreaterThan(0.001f));
		Assert.That(Vector3.Distance(rig.Position, rig.TargetPosition), Is.LessThan(1e-5f));

		Vector3 afterScroll = rig.Position;
		for (int i = 0; i < 20; i++)
			rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan }, 0.05f);

		Assert.That(Vector3.Distance(rig.Position, afterScroll), Is.LessThan(1e-5f));
		AssertFinite(rig);
	}

	[Test]
	public void PanZoomClampsAtHeightAndClearsPending()
	{
		RtsCameraRig rig = CreateRig();
		rig.Configure(25f, 3f, 0.35f, 2f, 60f, 0f, 0.2f, 150f, 200f);
		rig.ConfigureSmoothing(0.08f, 0f, 0f);
		rig.ResetFromView(new Vector3(0f, 0.5f, 0f), 0f, 60f);

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan, Scroll = 5f }, 0.05f);

		Assert.That(rig.Position.y, Is.EqualTo(0.2f).Within(1e-4f));
		Vector3 clamped = rig.Position;

		for (int i = 0; i < 20; i++)
			rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan }, 0.05f);

		Assert.That(Vector3.Distance(rig.Position, clamped), Is.LessThan(1e-5f));
		AssertFinite(rig);
	}

	[Test]
	public void ResetFromTransformReturnsToPanModeAndClearsMotion()
	{
		RtsCameraRig rig = CreateRig();
		rig.ConfigureSmoothing(0.08f, 0f, 0f);
		rig.ResetFromView(new Vector3(0f, 30f, 0f), 0f, 30f);
		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly, Move = new Vector2(0f, 1f) }, 0.05f);
		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan, Scroll = 1f }, 0.016f);

		Vector3 resetPosition = new Vector3(5f, 25f, -10f);
		Quaternion resetRotation = Quaternion.Euler(15f, 60f, 0f);
		rig.ResetFromTransform(resetPosition, resetRotation);

		Assert.That(rig.Mode, Is.EqualTo(RtsCameraMode.Pan));
		Assert.That(Vector3.Distance(rig.Position, resetPosition), Is.LessThan(1e-4f));

		for (int i = 0; i < 20; i++)
			rig.Apply(default, 0.05f);

		Assert.That(Vector3.Distance(rig.Position, resetPosition), Is.LessThan(1e-5f));
		Assert.That(Quaternion.Angle(rig.GetCameraRotation(), resetRotation), Is.LessThan(0.05f));
	}

	[Test]
	public void PanKeyRotationTurnsYawInPlaceWithoutChangingPitchOrPosition()
	{
		RtsCameraRig rig = CreateRig();
		rig.ResetFromView(new Vector3(3f, 30f, -40f), 0f, 35f);
		Vector3 start = rig.Position;
		float pitch = rig.PitchDegrees;

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan, RotateAxis = -1f }, 0.5f);

		Assert.That(rig.TargetYawDegrees, Is.EqualTo(45f).Within(1e-3f));
		Assert.That(rig.YawDegrees, Is.EqualTo(45f).Within(1e-3f));
		Assert.That(rig.PitchDegrees, Is.EqualTo(pitch).Within(1e-4f));
		Assert.That(rig.TargetPitchDegrees, Is.EqualTo(pitch).Within(1e-4f));
		Assert.That(Vector3.Distance(rig.Position, start), Is.LessThan(1e-6f));

		rig.ResetFromView(start, 0f, 35f);
		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan, RotateAxis = 1f }, 0.5f);

		Assert.That(rig.TargetYawDegrees, Is.EqualTo(315f).Within(1e-3f));
		Assert.That(rig.YawDegrees, Is.EqualTo(315f).Within(1e-3f));
		Assert.That(rig.PitchDegrees, Is.EqualTo(pitch).Within(1e-4f));
		Assert.That(Vector3.Distance(rig.Position, start), Is.LessThan(1e-6f));
		AssertFinite(rig);
	}

	[Test]
	public void PanKeyRotationWrapsYawAcrossZero()
	{
		RtsCameraRig rig = CreateRig();
		rig.ResetFromView(new Vector3(0f, 30f, 0f), 10f, 20f);

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan, RotateAxis = 1f }, 0.2f);

		Assert.That(rig.TargetYawDegrees, Is.EqualTo(352f).Within(1e-3f));
		Assert.That(rig.YawDegrees, Is.EqualTo(352f).Within(1e-3f));

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan, RotateAxis = -1f }, 0.2f);

		Assert.That(rig.YawDegrees, Is.EqualTo(10f).Within(1e-3f));
	}

	[Test]
	public void PanKeyRotationUsesConfiguredSpeedAndSmoothing()
	{
		RtsCameraRig rig = CreateRig();
		rig.Configure(25f, 3f, 0.35f, 2f, 60f, 0f, 0.2f, 150f, 6f, 120f);
		rig.ConfigureSmoothing(0f, 0.05f, 0f);
		rig.ResetFromView(new Vector3(0f, 30f, 0f), 0f, 0f);

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan, RotateAxis = -1f }, 0.05f);

		Assert.That(rig.TargetYawDegrees, Is.EqualTo(6f).Within(1e-3f));
		Assert.That(rig.YawDegrees, Is.GreaterThan(0f));
		Assert.That(rig.YawDegrees, Is.LessThan(6f));

		for (int i = 0; i < 120; i++)
			rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan }, 0.05f);

		Assert.That(rig.YawDegrees, Is.EqualTo(6f).Within(1e-3f));
		Assert.That(rig.TargetYawDegrees, Is.EqualTo(6f).Within(1e-3f));
	}

	[Test]
	public void FlyModeIgnoresKeyRotationAxis()
	{
		RtsCameraRig rig = CreateRig();
		rig.ResetFromView(new Vector3(0f, 30f, 0f), 25f, 30f);
		Vector3 start = rig.Position;

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Fly, RotateAxis = 1f }, 0.5f);

		Assert.That(rig.YawDegrees, Is.EqualTo(25f).Within(1e-4f));
		Assert.That(rig.TargetYawDegrees, Is.EqualTo(25f).Within(1e-4f));
		Assert.That(rig.PitchDegrees, Is.EqualTo(30f).Within(1e-4f));
		Assert.That(Vector3.Distance(rig.Position, start), Is.LessThan(1e-6f));
	}

	[Test]
	public void PanMovementAfterKeyRotationUsesNewYawPlane()
	{
		RtsCameraRig rig = CreateRig();
		rig.ResetFromView(new Vector3(0f, 30f, 0f), 0f, 30f);

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan, RotateAxis = -1f }, 1f);
		Assert.That(rig.YawDegrees, Is.EqualTo(90f).Within(1e-3f));

		Vector3 start = rig.Position;
		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan, Move = new Vector2(0f, 1f) }, 0.1f);

		Vector3 delta = rig.Position - start;
		Assert.That(delta.sqrMagnitude, Is.GreaterThan(0.0001f));
		Assert.That(Mathf.Abs(delta.y), Is.LessThan(1e-5f));
		Assert.That(delta.normalized.x, Is.EqualTo(-1f).Within(1e-4f));
		Assert.That(delta.normalized.z, Is.EqualTo(0f).Within(1e-4f));

		Vector3 beforeZoom = rig.Position;
		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan, Scroll = 1f }, 0.1f);
		Vector3 zoomDelta = rig.Position - beforeZoom;
		Assert.That(zoomDelta.normalized.x, Is.EqualTo(-Mathf.Cos(30f * Mathf.Deg2Rad)).Within(1e-4f));
		Assert.That(zoomDelta.normalized.y, Is.EqualTo(-0.5f).Within(1e-4f));
		Assert.That(zoomDelta.normalized.z, Is.EqualTo(0f).Within(1e-4f));
	}

	[Test]
	public void PanKeyRotationIgnoresNonFiniteAxis()
	{
		RtsCameraRig rig = CreateRig();
		rig.ResetFromView(new Vector3(0f, 30f, 0f), 25f, 30f);

		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan, RotateAxis = float.NaN }, 0.1f);
		rig.Apply(new RtsCameraInput { Mode = RtsCameraMode.Pan, RotateAxis = float.PositiveInfinity }, 0.1f);

		AssertFinite(rig);
		Assert.That(rig.YawDegrees, Is.EqualTo(25f).Within(1e-4f));
		Assert.That(rig.TargetYawDegrees, Is.EqualTo(25f).Within(1e-4f));
	}

	[Test]
	public void ConfigureNormalizesRanges()
	{
		RtsCameraRig rig = new RtsCameraRig();
		rig.Configure(-5f, 0.5f, 2f, 1f, 10f, -2f, 150f, 0.2f, -3f, -10f);

		Assert.That(rig.MoveSpeed, Is.EqualTo(0f));
		Assert.That(rig.FastMoveMultiplier, Is.EqualTo(1f));
		Assert.That(rig.MinSpeedScale, Is.EqualTo(2f));
		Assert.That(rig.MaxSpeedScale, Is.EqualTo(2f));
		Assert.That(rig.MinFlightY, Is.EqualTo(0.2f));
		Assert.That(rig.MaxFlightY, Is.EqualTo(150f));
		Assert.That(rig.SpeedScaleMaxAltitude, Is.GreaterThan(rig.MinFlightY));
		Assert.That(rig.BoundsPadding, Is.EqualTo(0f));
		Assert.That(rig.ZoomStep, Is.EqualTo(0f));
		Assert.That(rig.KeyRotateSpeedDegrees, Is.EqualTo(0f));

		rig.Configure(25f, 3f, 0.35f, 2f, 1f, 0f, 5f, 150f);
		Assert.That(rig.SpeedScaleMaxAltitude, Is.GreaterThan(rig.MinFlightY));
		Assert.That(rig.ZoomStep, Is.EqualTo(6f));
		Assert.That(rig.KeyRotateSpeedDegrees, Is.EqualTo(90f));

		rig.Configure(25f, 3f, 0.35f, 2f, 60f, 0f, 0.2f, 150f, 7.5f, 120f);
		Assert.That(rig.ZoomStep, Is.EqualTo(7.5f));
		Assert.That(rig.KeyRotateSpeedDegrees, Is.EqualTo(120f));
	}

	private static RtsCameraRig CreateRig()
	{
		RtsCameraRig rig = new RtsCameraRig();
		rig.Configure(25f, 3f, 0.35f, 2f, 60f, 0f, 0.2f, 150f);
		rig.ConfigureSmoothing(0f, 0f, 0f);
		rig.ClampHorizontalBounds = false;
		rig.ResetFromView(new Vector3(0f, 30f, -40f), 0f, 25f);
		return rig;
	}

	private static RtsCameraRig CreateDeterministicRig()
	{
		RtsCameraRig rig = new RtsCameraRig();
		rig.Configure(25f, 3f, 0.35f, 2f, 60f, 0f, 0.2f, 150f);
		rig.ConfigureSmoothing(0.08f, 0.03f, 0.1f);
		rig.ClampHorizontalBounds = true;
		rig.WorldBounds = new Bounds(Vector3.zero, new Vector3(200f, 20f, 200f));
		rig.ResetFromView(new Vector3(0f, 30f, -40f), 10f, 20f);
		return rig;
	}

	private static void Advance(RtsCameraRig _rig, int _frames, float _deltaSeconds = 0.05f)
	{
		for (int i = 0; i < _frames; i++)
			_rig.Apply(default, _deltaSeconds);
	}

	private static void AssertFinite(RtsCameraRig _rig)
	{
		Assert.That(IsFinite(_rig.Position), Is.True);
		Assert.That(IsFinite(_rig.TargetPosition), Is.True);
		Assert.That(IsFinite(_rig.YawDegrees), Is.True);
		Assert.That(IsFinite(_rig.PitchDegrees), Is.True);
		Assert.That(IsFinite(_rig.TargetYawDegrees), Is.True);
		Assert.That(IsFinite(_rig.TargetPitchDegrees), Is.True);
		Assert.That(IsFinite(_rig.GetCameraRotation()), Is.True);
	}

	private static bool IsFinite(float _value)
	{
		return !float.IsNaN(_value) && !float.IsInfinity(_value);
	}

	private static bool IsFinite(Vector3 _value)
	{
		return IsFinite(_value.x) && IsFinite(_value.y) && IsFinite(_value.z);
	}

	private static bool IsFinite(Quaternion _value)
	{
		return IsFinite(_value.x) && IsFinite(_value.y) && IsFinite(_value.z) && IsFinite(_value.w);
	}
}
