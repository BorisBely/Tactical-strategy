using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// End-to-end cover ladder on real physics (EditMode scene):
/// chest → crown → flanks with a wall / pillar between eye and target.
/// Verifies the agreed cover mechanics: open / parapet / window / pillar / hidden.
/// </summary>
public sealed class VisionSteppedLadderPhysicsTests
{
	private GameObject m_Observer;
	private GameObject m_Target;
	private GameObject m_Cover;
	private BoxCollider m_Chest;
	private SphereCollider m_Head;
	private VisibilityChecker m_Checker;
	private readonly RaycastHit[] m_Hits = new RaycastHit[16];

	private static readonly Vector3 s_Eye = new Vector3(0f, 1.5f, 0f);

	[SetUp]
	public void SetUp()
	{
		m_Observer = new GameObject("SteppedEye");
		m_Target = new GameObject("SteppedTarget");
		m_Target.transform.position = new Vector3(10f, 0f, 0f);
		// Face the observer so the shoulder axis is perpendicular to the view.
		m_Target.transform.rotation = Quaternion.Euler(0f, -90f, 0f);

		m_Chest = m_Target.AddComponent<BoxCollider>();
		m_Chest.center = new Vector3(0f, 1.2f, 0f);
		m_Chest.size = new Vector3(0.3f, 0.6f, 0.5f);

		m_Head = m_Target.AddComponent<SphereCollider>();
		m_Head.center = new Vector3(0f, 1.65f, 0f);
		m_Head.radius = 0.12f;

		m_Checker = new VisibilityChecker(
			m_Observer.transform,
			m_Hits,
			new List<(Vector3 from, Vector3 to, bool hitTarget)>(8));
		m_Checker.Configure(~0, QueryTriggerInteraction.Ignore, 150f, false);

		VisionRayBudget.ResetForTests();
		VisionRayBudget.RaysPerFrame = 160;
	}

	[TearDown]
	public void TearDown()
	{
		if (m_Cover != null)
			Object.DestroyImmediate(m_Cover);
		if (m_Target != null)
			Object.DestroyImmediate(m_Target);
		if (m_Observer != null)
			Object.DestroyImmediate(m_Observer);
		VisionRayBudget.ResetForTests();
	}

	private void BuildCover(Vector3 _center, Vector3 _size)
	{
		m_Cover = GameObject.CreatePrimitive(PrimitiveType.Cube);
		m_Cover.name = "SteppedCover";
		m_Cover.transform.position = _center;
		m_Cover.transform.localScale = _size;
		Physics.SyncTransforms();
	}

	private bool Resolve(out Vector3 _aim, out float _exposure, out VisionSteppedStep _step, out bool _exhausted)
	{
		Physics.SyncTransforms();
		return m_Checker.TryResolveSteppedAimPoint(
			s_Eye, m_Target.transform, m_Chest, m_Head,
			out _aim, out _exposure, out _step, out _exhausted);
	}

	private bool ResolveEx(out VisibilityChecker.VisionProbeResult _result)
	{
		Physics.SyncTransforms();
		return m_Checker.TryResolveSteppedAimPointEx(
			s_Eye, m_Target.transform, m_Chest, m_Head, out _result);
	}

	[Test]
	public void OpenField_ResolvesChest_WithFullExposure()
	{
		Physics.SyncTransforms();
		bool ok = Resolve(out Vector3 aim, out float exposure, out VisionSteppedStep step, out bool exhausted);

		Assert.That(exhausted, Is.False);
		Assert.That(ok, Is.True);
		Assert.That(step, Is.EqualTo(VisionSteppedStep.Chest));
		Assert.That(exposure, Is.EqualTo(1f));
		Assert.That(aim.x, Is.EqualTo(10f).Within(0.01f));

		bool exOk = ResolveEx(out VisibilityChecker.VisionProbeResult probe);
		Assert.That(exOk, Is.True);
		Assert.That(probe.VisiblePart, Is.EqualTo(VisionVisiblePart.Chest));
		Assert.That(probe.CoverState, Is.EqualTo(VisionCoverState.Open));
		Assert.That(probe.RaysUsed, Is.EqualTo(1));
	}

	[Test]
	public void ChestHighWall_ResolvesCrown_WithHalfExposure()
	{
		// Parapet: top at y=1.4 — chest center (1.2) hidden, crown (1.75) visible.
		BuildCover(new Vector3(5f, 0.7f, 0f), new Vector3(0.3f, 1.4f, 3f));
		bool ok = Resolve(out _, out float exposure, out VisionSteppedStep step, out bool exhausted);

		Assert.That(exhausted, Is.False);
		Assert.That(ok, Is.True);
		Assert.That(step, Is.EqualTo(VisionSteppedStep.Crown));
		Assert.That(exposure, Is.EqualTo(0.5f));

		bool exOk = ResolveEx(out VisibilityChecker.VisionProbeResult probe);
		Assert.That(exOk, Is.True);
		Assert.That(probe.VisiblePart, Is.EqualTo(VisionVisiblePart.Head));
		Assert.That(probe.CoverState, Is.EqualTo(VisionCoverState.Partial));
		Assert.That(probe.RaysUsed, Is.EqualTo(2));
	}

	[Test]
	public void TallWall_ResolvesHidden_WithZeroExposure()
	{
		BuildCover(new Vector3(5f, 1.5f, 0f), new Vector3(0.3f, 3f, 3f));
		bool ok = Resolve(out _, out float exposure, out VisionSteppedStep step, out bool exhausted);

		Assert.That(exhausted, Is.False);
		Assert.That(ok, Is.False);
		Assert.That(step, Is.EqualTo(VisionSteppedStep.Hidden));
		Assert.That(exposure, Is.EqualTo(0f));
	}

	[Test]
	public void NarrowPillar_ResolvesFlank_WithLowExposure()
	{
		// Pillar covers the chest center ray but not the chest surface edges.
		BuildCover(new Vector3(5f, 1f, 0f), new Vector3(0.3f, 2f, 0.1f));

		// Sanity: the pillar really does block chest center and crown.
		Physics.SyncTransforms();
		bool chestBlocked = !m_Checker.HasLineOfSightToPoint(
			s_Eye, m_Chest.bounds.center, m_Target.transform, m_Chest, out _, out _);
		Assert.That(chestBlocked, Is.True, "pillar must block the chest center ray");

		VisionRayBudget.BeginFrameForTests(9001);
		bool ok = Resolve(out _, out float exposure, out VisionSteppedStep step, out bool exhausted);

		Assert.That(exhausted, Is.False);
		Assert.That(ok, Is.True);
		Assert.That(step, Is.EqualTo(VisionSteppedStep.Flank));
		Assert.That(exposure, Is.EqualTo(0.3f));

		VisionRayBudget.BeginFrameForTests(9002);
		bool exOk = ResolveEx(out VisibilityChecker.VisionProbeResult probe);
		Assert.That(exOk, Is.True);
		Assert.That(
			probe.VisiblePart == VisionVisiblePart.LeftFlank ||
			probe.VisiblePart == VisionVisiblePart.RightFlank,
			Is.True);
		Assert.That(probe.CoverState, Is.EqualTo(VisionCoverState.Partial));
		Assert.That(probe.RaysUsed, Is.InRange(3, 4));
	}

	[Test]
	public void BudgetExhausted_ReportsExhausted_NotHidden()
	{
		VisionRayBudget.RaysPerFrame = 0;
		VisionRayBudget.BeginFrameForTests(555);

		bool ok = Resolve(out _, out _, out _, out bool exhausted);

		Assert.That(ok, Is.False);
		// The pair was NOT tested: must be distinguishable from "blocked".
		Assert.That(exhausted, Is.True);
	}
}
