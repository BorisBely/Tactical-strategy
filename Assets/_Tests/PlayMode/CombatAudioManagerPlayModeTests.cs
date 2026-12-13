using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// Regression coverage for the combat audio pool lifecycle and the deterministic
/// same-clip gunshot cap. The repeated Play-mode scenario itself is verified manually;
/// these tests cover the recovery paths and the single-pass acquire contract.
/// </summary>
public sealed class CombatAudioManagerPlayModeTests
{
	#region Constants
	private const string c_PoolRootName = "CombatAudioManager";
	#endregion

	#region Private Fields
	private GameObject m_ListenerObject;
	private AudioClip m_ClipA;
	private AudioClip m_ClipB;
	#endregion

	#region Unity Test Lifecycle
	[UnitySetUp]
	public IEnumerator SetUp()
	{
		DestroyPoolRoots();
		yield return null;
		ResetManagerStatics();

		m_ListenerObject = new GameObject("CombatAudioTestListener");
		m_ListenerObject.AddComponent<AudioListener>();
		m_ListenerObject.transform.position = Vector3.zero;

		m_ClipA = AudioClip.Create("CombatAudioTestA", 44100 * 5, 1, 44100, false);
		m_ClipB = AudioClip.Create("CombatAudioTestB", 44100 * 5, 1, 44100, false);
		yield return null;
	}

	[UnityTearDown]
	public IEnumerator TearDown()
	{
		DestroyPoolRoots();
		if (m_ClipA != null)
			Object.Destroy(m_ClipA);
		if (m_ClipB != null)
			Object.Destroy(m_ClipB);
		if (m_ListenerObject != null)
			Object.Destroy(m_ListenerObject);

		m_ClipA = null;
		m_ClipB = null;
		m_ListenerObject = null;

		yield return null;
		ResetManagerStatics();
	}
	#endregion

	#region Tests
	[UnityTest]
	public IEnumerator GunshotClipCap_DeniesSeventhIdenticalClipButAllowsOtherClip()
	{
		Vector3 position = ResolveListenerPosition();

		for (int i = 0; i < 6; i++)
		{
			Assert.That(
				CombatAudioManager.TryPlayGunshot(m_ClipA, position, 1f, 1f, 100f, null),
				Is.True,
				"Identical clip request " + i + " should play before the cap.");
		}

		Assert.That(
			CombatAudioManager.TryPlayGunshot(m_ClipA, position, 1f, 1f, 100f, null),
			Is.False,
			"The seventh identical clip request should be denied by the clip cap.");

		StringAssert.Contains("deniedClipCap=1", CombatAudioManager.GetDiagnosticsSummary());

		Assert.That(
			CombatAudioManager.TryPlayGunshot(m_ClipB, position, 1f, 1f, 100f, null),
			Is.True,
			"A different clip should use the remaining group budget.");

		yield return null;
	}

	[UnityTest]
	public IEnumerator AllPublicEntryPoints_PlayWithFreePool()
	{
		Vector3 position = ResolveListenerPosition();

		Assert.That(CombatAudioManager.TryPlayImpact(m_ClipB, position, 1f), Is.True);
		Assert.That(CombatAudioManager.TryPlayReload(m_ClipB, position, 1f), Is.True);
		Assert.That(CombatAudioManager.TryPlayBulletWhiz(m_ClipB, 1f), Is.True);
		Assert.That(CombatAudioManager.TryPlayNonFire(m_ClipB, position, 1f), Is.True);
		Assert.That(CombatAudioManager.TryPlayExplosion(m_ClipB, position, 1f), Is.True);
		Assert.That(CombatAudioManager.TryPlayRocketLauncher(m_ClipB, position, 1f), Is.True);
		Assert.That(
			CombatAudioManager.TryPlayRocketLauncher(
				m_ClipB,
				position,
				1f,
				120f,
				null,
				1f,
				true),
			Is.True);

		yield return null;
	}

	[UnityTest]
	public IEnumerator RepeatedStaticResets_KeepOnePoolAndPlay()
	{
		Vector3 position = ResolveListenerPosition();

		for (int i = 0; i < 3; i++)
		{
			ResetManagerStatics();

			Assert.That(
				CombatAudioManager.TryPlayGunshot(m_ClipA, position, 1f, 1f, 100f, null),
				Is.True,
				"Shot after simulated Play reset " + i + " should play.");

			yield return null;
			Assert.That(
				CountPoolRoots(),
				Is.EqualTo(1),
				"Simulated Play reset " + i + " must leave exactly one pool root.");
		}
	}

	[UnityTest]
	public IEnumerator MissingMiddleVoiceSource_RebuildsOnceAndRetries()
	{
		Vector3 position = ResolveListenerPosition();

		Assert.That(
			CombatAudioManager.TryPlayGunshot(m_ClipA, position, 1f, 1f, 100f, null),
			Is.True,
			"First shot should create and use the voice pool.");

		Transform poolRoot = FindPoolRoot();
		Assert.That(poolRoot, Is.Not.Null, "Pool root must be discoverable by name.");
		Transform middleVoice = poolRoot.Find("Voice_1");
		Assert.That(middleVoice, Is.Not.Null, "The pool must contain the Voice_1 child.");
		Object.Destroy(middleVoice.gameObject);

		yield return null;

		Assert.That(
			CombatAudioManager.TryPlayGunshot(m_ClipB, position, 1f, 1f, 100f, null),
			Is.True,
			"A missing middle voice source must trigger one rebuild and a successful retry.");
		StringAssert.Contains("poolRebuilds=1", CombatAudioManager.GetDiagnosticsSummary());

		yield return null;
		Assert.That(CountPoolRoots(), Is.EqualTo(1), "Recovery must leave exactly one pool root.");
	}

	[UnityTest]
	public IEnumerator DamagedPool_RebuildsOnceAndPlaysAgain()
	{
		Vector3 position = ResolveListenerPosition();

		Assert.That(
			CombatAudioManager.TryPlayGunshot(m_ClipA, position, 1f, 1f, 100f, null),
			Is.True,
			"First shot should create and use the voice pool.");
		Assert.That(CountPoolRoots(), Is.EqualTo(1), "Exactly one pool root expected after creation.");

		Transform poolRoot = FindPoolRoot();
		Assert.That(poolRoot, Is.Not.Null, "Pool root must be discoverable by name.");
		Object.Destroy(poolRoot.gameObject);

		yield return null;
		Assert.That(CountPoolRoots(), Is.EqualTo(0), "Destroyed pool root must be gone after a frame.");

		Assert.That(
			CombatAudioManager.TryPlayGunshot(m_ClipB, position, 1f, 1f, 100f, null),
			Is.True,
			"Shot after pool damage should rebuild the pool and play.");
		StringAssert.Contains("poolRebuilds=1", CombatAudioManager.GetDiagnosticsSummary());

		yield return null;
		Assert.That(CountPoolRoots(), Is.EqualTo(1), "Recovery must leave exactly one pool root.");
	}

	[UnityTest]
	public IEnumerator StaticReset_WithSurvivingPoolRoot_CreatesSingleWorkingPool()
	{
		Vector3 position = ResolveListenerPosition();

		Assert.That(
			CombatAudioManager.TryPlayGunshot(m_ClipA, position, 1f, 1f, 100f, null),
			Is.True,
			"First shot should create and use the voice pool.");

		ResetManagerStatics();

		Assert.That(
			CombatAudioManager.TryPlayGunshot(m_ClipB, position, 1f, 1f, 100f, null),
			Is.True,
			"Shot after a simulated domain reload should adopt the surviving root and play.");
		StringAssert.Contains("poolRebuilds=1", CombatAudioManager.GetDiagnosticsSummary());

		yield return null;
		Assert.That(CountPoolRoots(), Is.EqualTo(1), "A simulated reload must not leak a second pool root.");
	}
	#endregion

	#region Helpers
	private static Vector3 ResolveListenerPosition()
	{
		Camera mainCamera = Camera.main;
		if (mainCamera != null)
			return mainCamera.transform.position;

		AudioListener listener = Object.FindAnyObjectByType<AudioListener>();
		return listener != null ? listener.transform.position : Vector3.zero;
	}

	private static void ResetManagerStatics()
	{
		MethodInfo resetMethod = typeof(CombatAudioManager).GetMethod(
			"ResetStatics",
			BindingFlags.NonPublic | BindingFlags.Static);

		Assert.That(resetMethod, Is.Not.Null, "CombatAudioManager.ResetStatics must exist.");
		resetMethod.Invoke(null, null);
	}

	private static Transform FindPoolRoot()
	{
		Transform[] transforms = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);

		for (int i = 0; i < transforms.Length; i++)
		{
			Transform transform = transforms[i];
			if (transform != null && transform.name == c_PoolRootName && transform.parent == null)
				return transform;
		}

		return null;
	}

	private static int CountPoolRoots()
	{
		int count = 0;
		Transform[] transforms = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);

		for (int i = 0; i < transforms.Length; i++)
		{
			Transform transform = transforms[i];
			if (transform != null && transform.name == c_PoolRootName && transform.parent == null)
				count++;
		}

		return count;
	}

	private static void DestroyPoolRoots()
	{
		Transform[] transforms = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);

		for (int i = 0; i < transforms.Length; i++)
		{
			Transform transform = transforms[i];
			if (transform != null && transform.name == c_PoolRootName && transform.parent == null)
				Object.Destroy(transform.gameObject);
		}
	}
	#endregion
}
