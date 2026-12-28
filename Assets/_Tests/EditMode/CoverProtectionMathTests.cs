using NUnit.Framework;
using UnityEngine;

public sealed class CoverProtectionMathTests
{
	private const float c_HalfWidth = 1.5f;
	private const float c_HideZ = -0.45f;

	private static CoverProtectionFrame BuildFrontFrame()
	{
		var slot = new CoverSlot
		{
			Facing = Vector3.forward,
			ProtectionHeight = 1.25f,
			ZoneId = 7,
			GeometryVersion = 3,
		};
		Assert.That(CoverProtectionMath.TryBuildFrame(in slot, new Vector3(0f, 0f, c_HideZ), Vector3.zero,
			c_HalfWidth, out CoverProtectionFrame frame), Is.True);
		return frame;
	}

	private static Vector3 OrbitTarget(float _angleDegrees, float _radius = 8f)
	{
		float radians = _angleDegrees * Mathf.Deg2Rad;
		return new Vector3(Mathf.Sin(radians) * _radius, 1.37f, Mathf.Cos(radians) * _radius);
	}

	[Test]
	public void TryBuildFrame_RejectsZeroFacingAndPlaneBehindHide()
	{
		var slot = new CoverSlot { Facing = Vector3.zero, Peek = new CoverPeekState { Direction = Vector3.zero } };
		Assert.That(CoverProtectionMath.TryBuildFrame(in slot, Vector3.zero, Vector3.forward, 1.5f, out _), Is.False);

		slot.Facing = Vector3.back;
		Assert.That(CoverProtectionMath.TryBuildFrame(in slot, Vector3.zero, Vector3.zero, 1.5f, out _), Is.False);
	}

	[Test]
	public void FrontTarget_IsProtected()
	{
		CoverProtectionFrame frame = BuildFrontFrame();
		CoverProtectionSettings settings = CoverProtectionSettings.Default;
		CoverProtectionVerdict verdict = CoverProtectionMath.Evaluate(in frame, OrbitTarget(0f), true, false, in settings);
		Assert.That(verdict, Is.EqualTo(CoverProtectionVerdict.Protected));
	}

	[Test]
	public void FlankAndRearTargets_AreNotProtected()
	{
		CoverProtectionFrame frame = BuildFrontFrame();
		CoverProtectionSettings settings = CoverProtectionSettings.Default;
		Assert.That(CoverProtectionMath.Evaluate(in frame, OrbitTarget(80f), true, false, in settings),
			Is.EqualTo(CoverProtectionVerdict.Flanked));
		Assert.That(CoverProtectionMath.Evaluate(in frame, OrbitTarget(120f), true, false, in settings),
			Is.EqualTo(CoverProtectionVerdict.BehindOrTooClose));
		Assert.That(CoverProtectionMath.Evaluate(in frame, OrbitTarget(180f), true, false, in settings),
			Is.EqualTo(CoverProtectionVerdict.BehindOrTooClose));
	}

	[Test]
	public void HysteresisBand_KeepsCurrentState()
	{
		CoverProtectionFrame frame = BuildFrontFrame();
		CoverProtectionSettings settings = CoverProtectionSettings.Default;
		Vector3 boundaryTarget = OrbitTarget(75f);
		Assert.That(CoverProtectionMath.Evaluate(in frame, boundaryTarget, true, false, in settings),
			Is.EqualTo(CoverProtectionVerdict.Flanked), "enter requires entering 0.20 m inside the cover edge");
		Assert.That(CoverProtectionMath.Evaluate(in frame, boundaryTarget, true, true, in settings),
			Is.EqualTo(CoverProtectionVerdict.Protected), "staying protected allows up to the 0.05 m edge");
	}

	[Test]
	public void UpdateIfNeeded_DebouncesFlankAndReturnsAfterCooldown()
	{
		CoverProtectionFrame frame = BuildFrontFrame();
		CoverProtectionSettings settings = CoverProtectionSettings.Default;
		var tracker = new CoverProtectionTracker();

		Assert.That(CoverProtectionMath.UpdateIfNeeded(in frame, OrbitTarget(0f), true, 0f, 0f, in settings,
			ref tracker, out CoverProtectionVerdict verdict), Is.True);
		Assert.That(verdict, Is.EqualTo(CoverProtectionVerdict.Protected));
		Assert.That(tracker.IsProtected, Is.True);

		// Unchanged pose/target: no evaluation, no allocation of a new decision.
		Assert.That(CoverProtectionMath.UpdateIfNeeded(in frame, OrbitTarget(0f), true, 0.1f, 0f, in settings,
			ref tracker, out _), Is.False);

		// Flank: pending, decision still protected during debounce/cooldown.
		Assert.That(CoverProtectionMath.UpdateIfNeeded(in frame, OrbitTarget(80f), true, 0.1f, 0f, in settings,
			ref tracker, out verdict), Is.False);
		Assert.That(verdict, Is.EqualTo(CoverProtectionVerdict.Flanked));
		Assert.That(tracker.IsProtected, Is.True);
		Assert.That(CoverProtectionMath.UpdateIfNeeded(in frame, OrbitTarget(80f), true, 0.2f, 0f, in settings,
			ref tracker, out _), Is.False);
		Assert.That(tracker.IsProtected, Is.True);

		// Debounce (0.25 s) and cooldown (0.35 s) elapsed -> switch to aiming.
		Assert.That(CoverProtectionMath.UpdateIfNeeded(in frame, OrbitTarget(80f), true, 0.4f, 0f, in settings,
			ref tracker, out _), Is.True);
		Assert.That(tracker.IsProtected, Is.False);

		// Return to protected side: debounce starts; cooldown blocks an immediate flip.
		Assert.That(CoverProtectionMath.UpdateIfNeeded(in frame, OrbitTarget(0f), true, 0.45f, 0f, in settings,
			ref tracker, out _), Is.False);
		Assert.That(CoverProtectionMath.UpdateIfNeeded(in frame, OrbitTarget(0f), true, 0.6f, 0f, in settings,
			ref tracker, out _), Is.False);
		Assert.That(tracker.IsProtected, Is.False);

		Assert.That(CoverProtectionMath.UpdateIfNeeded(in frame, OrbitTarget(0f), true, 0.8f, 0f, in settings,
			ref tracker, out verdict), Is.True);
		Assert.That(tracker.IsProtected, Is.True);
		Assert.That(verdict, Is.EqualTo(CoverProtectionVerdict.Protected));
	}

	[Test]
	public void NoTarget_AndInvalidFrame_DoNotStayProtected()
	{
		CoverProtectionFrame frame = BuildFrontFrame();
		CoverProtectionSettings settings = CoverProtectionSettings.Default;
		var tracker = new CoverProtectionTracker();
		CoverProtectionMath.UpdateIfNeeded(in frame, OrbitTarget(0f), true, 0f, 0f, in settings, ref tracker, out _);

		Assert.That(CoverProtectionMath.UpdateIfNeeded(in frame, OrbitTarget(0f), false, 0.1f, 0f, in settings,
			ref tracker, out CoverProtectionVerdict verdict), Is.False);
		Assert.That(verdict, Is.EqualTo(CoverProtectionVerdict.NoTarget));
		Assert.That(CoverProtectionMath.UpdateIfNeeded(in frame, OrbitTarget(0f), false, 0.5f, 0f, in settings,
			ref tracker, out _), Is.True);
		Assert.That(tracker.IsProtected, Is.False);

		Assert.That(CoverProtectionMath.Evaluate(default, OrbitTarget(0f), true, false, in settings),
			Is.EqualTo(CoverProtectionVerdict.InvalidFrame));
	}
}
