using NUnit.Framework;
using UnityEngine;

public sealed class CoverEdgePeekMathTests
{
	private const float c_WallHalfWidth = 1.5f;
	private const float c_PeekX = 11.55f;
	private const float c_PeekZ = -0.43f;
	private const float c_EyeHeight = 1.6f;

	private static CoverEdgePeekFrame BuildWallFrame(float _protectionHeight = 2.5f)
	{
		var slot = new CoverSlot
		{
			Facing = Vector3.forward,
			ProtectionHeight = _protectionHeight,
			ZoneId = 2,
			GeometryVersion = 1,
		};
		Assert.That(CoverProtectionMath.TryBuildFrame(in slot, new Vector3(10.9f, 0f, c_PeekZ),
			new Vector3(10f, 0f, 0f), c_WallHalfWidth, out CoverProtectionFrame cover), Is.True);
		Assert.That(CoverEdgePeekMath.TryBuildFrame(in cover, new Vector3(c_PeekX, 0f, c_PeekZ),
			c_EyeHeight, 1, out CoverEdgePeekFrame edge), Is.True);
		return edge;
	}

	private static Vector3 OrbitTarget(float _angleDegrees, float _radius = 8f)
	{
		float radians = _angleDegrees * Mathf.Deg2Rad;
		return new Vector3(10f + Mathf.Sin(radians) * _radius, 1.37f, Mathf.Cos(radians) * _radius);
	}

	[Test]
	public void FrontCenter_NeedsLean()
	{
		CoverEdgePeekFrame frame = BuildWallFrame();
		CoverEdgePeekSettings settings = CoverEdgePeekSettings.Default;
		CoverEdgePeekVerdict verdict = CoverEdgePeekMath.Evaluate(in frame, OrbitTarget(0f), true, in settings,
			out bool neutralBlocked, out bool leanedBlocked);
		Assert.That(verdict, Is.EqualTo(CoverEdgePeekVerdict.LeanNeeded));
		Assert.That(neutralBlocked, Is.True);
		Assert.That(leanedBlocked, Is.False);
	}

	[Test]
	public void OpenRightAndRear_DoNotNeedLean()
	{
		CoverEdgePeekFrame frame = BuildWallFrame();
		CoverEdgePeekSettings settings = CoverEdgePeekSettings.Default;
		Assert.That(CoverEdgePeekMath.Evaluate(in frame, OrbitTarget(90f), true, in settings, out _, out _),
			Is.EqualTo(CoverEdgePeekVerdict.Open));
		Assert.That(CoverEdgePeekMath.Evaluate(in frame, OrbitTarget(180f), true, in settings, out _, out _),
			Is.EqualTo(CoverEdgePeekVerdict.Open));
	}

	[Test]
	public void BlockedEvenLeaned_DoesNotNeedLean()
	{
		CoverEdgePeekFrame frame = BuildWallFrame();
		CoverEdgePeekSettings settings = CoverEdgePeekSettings.Default;
		CoverEdgePeekVerdict verdict = CoverEdgePeekMath.Evaluate(in frame, OrbitTarget(300f), true, in settings,
			out bool neutralBlocked, out bool leanedBlocked);
		Assert.That(verdict, Is.EqualTo(CoverEdgePeekVerdict.BlockedEvenLeaned));
		Assert.That(neutralBlocked, Is.True);
		Assert.That(leanedBlocked, Is.True);
	}

	[Test]
	public void LowCoverBelowEye_IsOpen()
	{
		CoverEdgePeekFrame frame = BuildWallFrame(1.25f);
		CoverEdgePeekSettings settings = CoverEdgePeekSettings.Default;
		Assert.That(CoverEdgePeekMath.Evaluate(in frame, OrbitTarget(0f), true, in settings, out _, out _),
			Is.EqualTo(CoverEdgePeekVerdict.Open));
	}

	[Test]
	public void UpdateIfNeeded_DebouncesLeanExitAndCooldown()
	{
		CoverEdgePeekFrame frame = BuildWallFrame();
		CoverEdgePeekSettings settings = CoverEdgePeekSettings.Default;
		var tracker = new CoverEdgePeekTracker();

		Assert.That(CoverEdgePeekMath.UpdateIfNeeded(in frame, OrbitTarget(0f), true, 0f, 0f, in settings,
			ref tracker, out CoverEdgePeekVerdict verdict), Is.True);
		Assert.That(verdict, Is.EqualTo(CoverEdgePeekVerdict.LeanNeeded));
		Assert.That(tracker.NeedsLean, Is.True);
		Assert.That(CoverEdgePeekMath.UpdateIfNeeded(in frame, OrbitTarget(0f), true, 0.1f, 0f, in settings,
			ref tracker, out _), Is.False);

		// Target moves to the open right side: pending exit, still leaning during debounce/cooldown.
		Assert.That(CoverEdgePeekMath.UpdateIfNeeded(in frame, OrbitTarget(90f), true, 0.1f, 0f, in settings,
			ref tracker, out verdict), Is.False);
		Assert.That(verdict, Is.EqualTo(CoverEdgePeekVerdict.Open));
		Assert.That(tracker.NeedsLean, Is.True);
		Assert.That(CoverEdgePeekMath.UpdateIfNeeded(in frame, OrbitTarget(90f), true, 0.2f, 0f, in settings,
			ref tracker, out _), Is.False);
		Assert.That(tracker.NeedsLean, Is.True);
		Assert.That(CoverEdgePeekMath.UpdateIfNeeded(in frame, OrbitTarget(90f), true, 0.4f, 0f, in settings,
			ref tracker, out _), Is.True);
		Assert.That(tracker.NeedsLean, Is.False);

		// Back to front: debounce starts, cooldown blocks an immediate re-entry.
		Assert.That(CoverEdgePeekMath.UpdateIfNeeded(in frame, OrbitTarget(0f), true, 0.45f, 0f, in settings,
			ref tracker, out _), Is.False);
		Assert.That(CoverEdgePeekMath.UpdateIfNeeded(in frame, OrbitTarget(0f), true, 0.6f, 0f, in settings,
			ref tracker, out _), Is.False);
		Assert.That(tracker.NeedsLean, Is.False);
		Assert.That(CoverEdgePeekMath.UpdateIfNeeded(in frame, OrbitTarget(0f), true, 0.8f, 0f, in settings,
			ref tracker, out verdict), Is.True);
		Assert.That(tracker.NeedsLean, Is.True);
		Assert.That(verdict, Is.EqualTo(CoverEdgePeekVerdict.LeanNeeded));
	}

	[Test]
	public void NoTargetAndInvalidFrame_DoNotLean()
	{
		CoverEdgePeekFrame frame = BuildWallFrame();
		CoverEdgePeekSettings settings = CoverEdgePeekSettings.Default;
		Assert.That(CoverEdgePeekMath.Evaluate(in frame, OrbitTarget(0f), false, in settings, out _, out _),
			Is.EqualTo(CoverEdgePeekVerdict.NoTarget));
		Assert.That(CoverEdgePeekMath.Evaluate(default, OrbitTarget(0f), true, in settings, out _, out _),
			Is.EqualTo(CoverEdgePeekVerdict.InvalidFrame));
	}
}
