using NUnit.Framework;
using UnityEngine;

/// <summary>
/// FPS independence and maximum angular speed for the shared root turn step.
/// </summary>
public sealed class NavFacingRotationMathTests
{
	[Test]
	public void Step_ProducesSameAngleAtThirtySixtyAndOneTwentyFps()
	{
		float at30 = Simulate(1f / 30f);
		float at60 = Simulate(1f / 60f);
		float at120 = Simulate(1f / 120f);

		Assert.That(Mathf.Abs(at30 - at60), Is.LessThan(1.5f));
		Assert.That(Mathf.Abs(at60 - at120), Is.LessThan(1.5f));
		Assert.That(at60, Is.GreaterThan(70f));
	}

	[Test]
	public void Step_RespectsMaximumDegreesPerSecond()
	{
		Quaternion current = Quaternion.identity;
		Quaternion target = Quaternion.Euler(0f, 90f, 0f);
		Quaternion next = NavFacingRotationMath.Step(
			current,
			target,
			_smoothingRate: 100f,
			_maxDegreesPerSecond: 360f,
			_deltaTime: 1f / 60f);

		Assert.That(Quaternion.Angle(current, next), Is.LessThanOrEqualTo(6.01f));
	}

	[Test]
	public void Step_DoesNotOvershoot()
	{
		Quaternion current = Quaternion.Euler(0f, 10f, 0f);
		Quaternion target = Quaternion.Euler(0f, 20f, 0f);
		Quaternion next = NavFacingRotationMath.Step(
			current,
			target,
			_smoothingRate: 6f,
			_maxDegreesPerSecond: 540f,
			_deltaTime: 0.1f);

		float yaw = next.eulerAngles.y;
		Assert.That(yaw, Is.GreaterThanOrEqualTo(10f));
		Assert.That(yaw, Is.LessThanOrEqualTo(20.01f));
	}

	[Test]
	public void Step_ConvergesWithinTwoSecondsAtThirtySixtyAndOneTwentyFps()
	{
		float error30 = SimulateRemainingError(1f / 30f, 2f);
		float error60 = SimulateRemainingError(1f / 60f, 2f);
		float error120 = SimulateRemainingError(1f / 120f, 2f);

		Assert.That(error30, Is.LessThan(2f));
		Assert.That(error60, Is.LessThan(2f));
		Assert.That(error120, Is.LessThan(2f));
		Assert.That(Mathf.Abs(error30 - error60), Is.LessThan(1.5f));
		Assert.That(Mathf.Abs(error60 - error120), Is.LessThan(1.5f));
	}

	private static float Simulate(float _dt)
	{
		Quaternion current = Quaternion.identity;
		Quaternion target = Quaternion.Euler(0f, 90f, 0f);
		for (float elapsed = 0f; elapsed < 0.5f; elapsed += _dt)
		{
			current = NavFacingRotationMath.Step(
				current,
				target,
				_smoothingRate: 6f,
				_maxDegreesPerSecond: 360f,
				_deltaTime: _dt);
		}

		return Quaternion.Angle(Quaternion.identity, current);
	}

	private static float SimulateRemainingError(float _dt, float _seconds)
	{
		Quaternion current = Quaternion.identity;
		Quaternion target = Quaternion.Euler(0f, 90f, 0f);
		for (float elapsed = 0f; elapsed < _seconds; elapsed += _dt)
		{
			current = NavFacingRotationMath.Step(
				current,
				target,
				_smoothingRate: 6f,
				_maxDegreesPerSecond: 360f,
				_deltaTime: _dt);
		}

		return Quaternion.Angle(current, target);
	}
}
