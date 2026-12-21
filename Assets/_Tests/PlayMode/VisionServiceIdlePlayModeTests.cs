using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class VisionServiceIdlePlayModeTests
{
	private const int k_IdleFrames = 90;
	private readonly List<GameObject> m_Spawned = new List<GameObject>(4);
	private GameObject m_Template;
	private GameObject m_RegistryObject;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_Spawned.Clear();
		yield return VisionPlayModeTestKit.LoadArena();
		m_Template = VisionPlayModeTestKit.FindUnitTemplate();
		Assert.That(m_Template, Is.Not.Null, "TestArena needs inactive UnitTemplate");
		VisionPlayModeTestKit.DisableShootingRangeTargets();
		GameObject[] roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			if (roots[i] != null)
				roots[i].SetActive(false);
		}

		m_RegistryObject = new GameObject("VisionIdleRegistry");
		m_RegistryObject.AddComponent<UnitVisionRegistry>();
		VisionService.ResetForTests();
		VisionServiceTelemetry.Reset();
		VisionServiceBudgetSettings.ResetForTests();
		yield return null;
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			if (m_Spawned[i] != null)
				Object.Destroy(m_Spawned[i]);
		}

		m_Spawned.Clear();
		if (m_RegistryObject != null)
		{
			Object.Destroy(m_RegistryObject);
			m_RegistryObject = null;
		}

		VisionService.ResetForTests();
		VisionServiceTelemetry.Reset();
		VisionServiceBudgetSettings.ResetForTests();
	}

	[UnityTest]
	public IEnumerator Idle_90Frames_NoRaysProbesLinksOccluderUpdates_AndNoManagedAlloc()
	{
		GameObject observer = VisionPlayModeTestKit.SpawnUnarmed(
			m_Template, Vector3.zero, Quaternion.identity, UnitTeamId.Player, "IdleObserver");
		m_Spawned.Add(observer);
		yield return null;
		yield return null;

		UnitVision vision = observer.GetComponent<UnitVision>();
		UnitPerformanceLOD lod = UnitPerformanceLOD.Ensure(observer);
		lod.SetCombatRelevant(true);
		lod.NotifySelectionChanged(true);
		lod.EvaluateNow();
		vision.enabled = true;
		vision.SetVisionRange(150f);
		vision.RequestImmediateScan();

		yield return new WaitForSeconds(0.5f);
		VisionServiceTelemetry.Reset();
		int hitsBefore = vision.ScanStats.HitZoneCheckCount;
		int scansBefore = vision.ScanStats.VisionScanCount;
		System.GC.Collect();
		System.GC.WaitForPendingFinalizers();
		System.GC.Collect();
		yield return null;
		long memStart = System.GC.GetTotalMemory(false);
		long previousMem = memStart;
		long allocPositive = 0;
		int startFrame = Time.frameCount;
		for (int i = 0; i < k_IdleFrames; i++)
		{
			yield return null;
			long mem = System.GC.GetTotalMemory(false);
			long delta = mem - previousMem;
			if (delta > 0)
				allocPositive += delta;
			previousMem = mem;
		}

		long allocWindow = previousMem - memStart;
		int frames = Time.frameCount - startFrame;
		int hitsDelta = vision.ScanStats.HitZoneCheckCount - hitsBefore;
		int scansDelta = vision.ScanStats.VisionScanCount - scansBefore;
		Debug.Log(string.Format(
			CultureInfo.InvariantCulture,
			"[VisionServiceIdle] frames={0} scans={1} hits={2} probes={3} links={4} occluderChanges={5} allocWindow={6} allocPositive={7}",
			frames,
			scansDelta,
			hitsDelta,
			VisionServiceTelemetry.ProbesQueued,
			VisionServiceTelemetry.LinksCreated,
			VisionServiceTelemetry.OccluderGridChanges,
			allocWindow,
			allocPositive));

		Assert.That(frames, Is.GreaterThanOrEqualTo(60));
		Assert.That(hitsDelta, Is.EqualTo(0), "idle must not cast LOS rays");
		Assert.That(VisionServiceTelemetry.ProbesQueued, Is.EqualTo(0), "idle must not queue probes");
		Assert.That(VisionServiceTelemetry.LinksCreated, Is.EqualTo(0), "idle must not create links");
		Assert.That(VisionServiceTelemetry.OccluderGridChanges, Is.EqualTo(0), "idle must not rebuild occluder cells");
		Assert.That(allocPositive, Is.EqualTo(0), "idle must not allocate managed memory in steady state");
	}
}
