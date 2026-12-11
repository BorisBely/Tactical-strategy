using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class SoundReactionPoseTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";
	private GameObject m_Template;
	private GameObject m_Spawned;
	private GameObject m_SoundSource;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		SceneManager.LoadScene(k_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		m_Template = FindInActiveScene("ArmedUnitTemplate");
		Assert.That(m_Template, Is.Not.Null, "TestArena needs inactive ArmedUnitTemplate");

		m_Spawned = Object.Instantiate(m_Template, Vector3.zero, Quaternion.identity);
		m_Spawned.name = "TestSoundReactionUnit";
		m_Spawned.SetActive(true);
		yield return null;
		yield return null;
	}

	[TearDown]
	public void TearDown()
	{
		if (m_SoundSource != null)
			Object.Destroy(m_SoundSource);
		m_SoundSource = null;
		if (m_Spawned != null)
			Object.Destroy(m_Spawned);
		m_Spawned = null;
	}

	[UnityTest]
	public IEnumerator FireFromNotReady_SwitchesToHipFire_AndDoesNotRestore()
	{
		UnitWeaponReadyHandsLayer hands = GetHands();
		UnitWeaponFireController fire = GetFire();
		EnterNotReady(hands);
		yield return null;

		fire.StartFiring();
		yield return null;
		Assert.That(hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.HipFire));

		fire.StopFiring();
		yield return null;
		Assert.That(hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.HipFire));

		fire.StartFiring();
		yield return null;
		Assert.That(hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.HipFire));
	}

	[UnityTest]
	public IEnumerator FireFromCombatPose_DoesNotChangePose()
	{
		UnitWeaponReadyHandsLayer hands = GetHands();
		UnitWeaponFireController fire = GetFire();
		hands.SetPoseModeWanted(WeaponPoseMode.LowReady);
		yield return null;
		Assert.That(hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.LowReady));

		fire.StartFiring();
		yield return null;
		Assert.That(hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.LowReady));
	}

	[UnityTest]
	public IEnumerator SoundAlertFromNotReady_SwitchesToHighReady()
	{
		UnitWeaponReadyHandsLayer hands = GetHands();
		DetectionProcessor detection = GetDetection();
		EnterNotReady(hands);
		yield return null;

		SendGunshot(detection, new Vector3(0f, 0f, 10f));
		yield return null;
		Assert.That(hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.HighReady));
		Assert.That(hands.EffectivePoseState, Is.Not.EqualTo(WeaponPoseState.Aiming),
			"sound without an aim point must not enter combat Aiming");
		Assert.That(hands.IsObservationActive, Is.False, "sound must not start observation");
		Assert.That(hands.IsCurrentFirePoseRangeValid, Is.False, "sound must not authorize fire");
	}

	[UnityTest]
	public IEnumerator SoundAlert_DoesNotChangeCombatPose()
	{
		UnitWeaponReadyHandsLayer hands = GetHands();
		DetectionProcessor detection = GetDetection();
		hands.SetPoseModeWanted(WeaponPoseMode.HighReady);
		yield return null;

		SendGunshot(detection, new Vector3(0f, 0f, 10f));
		yield return null;
		Assert.That(hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.HighReady));
	}

	[UnityTest]
	public IEnumerator FastMoveLock_SurvivesSoundAlert()
	{
		UnitWeaponReadyHandsLayer hands = GetHands();
		RtsUnitMember member = m_Spawned.GetComponentInChildren<RtsUnitMember>(true);
		Assert.That(member, Is.Not.Null, "armed template has no RtsUnitMember");

		member.EnqueueWaypoint(new Vector3(0f, 0f, 12f), UnitClickToMove.MoveTier.Sprint, null);
		yield return WaitUntil(() => hands.IsFastMoveReadyLocked, "fast lock before sound alert");
		Assert.That(hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));

		SendGunshot(GetDetection(), new Vector3(0f, 0f, 6f));
		yield return null;
		yield return null;

		Assert.That(hands.IsFastMoveReadyLocked, Is.True, "sound alert broke the fast lock");
		Assert.That(hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));
		Assert.That(hands.IsWeaponReadyToFire(), Is.False);
		Assert.That(member.ActiveMoveTierForDiagnostics, Is.EqualTo(UnitClickToMove.MoveTier.Sprint));

		member.HardStop();
		yield return WaitUntil(() => !hands.IsFastMoveReadyLocked, "fast lock release after sound test");
	}

	[UnityTest]
	public IEnumerator BusyReason_BlocksNotReadyTransition()
	{
		UnitWeaponReadyHandsLayer hands = GetHands();
		UnitBusyState busy = m_Spawned.GetComponent<UnitBusyState>();
		Assert.That(busy, Is.Not.Null);

		EnterNotReady(hands);
		yield return null;
		busy.SetReasonActive(UnitBusyState.BusyReason.Throw, true);
		Assert.That(hands.TrySwitchNotReadyTo(WeaponPoseState.HighReady), Is.False);
		Assert.That(hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));
		busy.SetReasonActive(UnitBusyState.BusyReason.Throw, false);
	}

	private UnitWeaponReadyHandsLayer GetHands()
	{
		UnitWeaponReadyHandsLayer hands = m_Spawned.GetComponent<UnitWeaponReadyHandsLayer>();
		Assert.That(hands, Is.Not.Null);
		return hands;
	}

	private UnitWeaponFireController GetFire()
	{
		UnitWeaponFireController fire = m_Spawned.GetComponent<UnitWeaponFireController>();
		Assert.That(fire, Is.Not.Null);
		return fire;
	}

	private DetectionProcessor GetDetection()
	{
		DetectionProcessor detection = m_Spawned.GetComponent<DetectionProcessor>();
		Assert.That(detection, Is.Not.Null);
		return detection;
	}

	private void EnterNotReady(UnitWeaponReadyHandsLayer _hands)
	{
		if (!_hands.IsPeacefulNotReady)
			_hands.TogglePeacefulNotReady();
		Assert.That(_hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));
	}

	private void SendGunshot(DetectionProcessor _detection, Vector3 _position)
	{
		if (m_SoundSource == null)
			m_SoundSource = new GameObject("TestSoundAlertSource");

		UnitTeam observerTeam = m_Spawned.GetComponent<UnitTeam>();
		UnitTeamId sourceTeam = observerTeam != null && observerTeam.Team == UnitTeamId.Enemy
			? UnitTeamId.Player
			: UnitTeamId.Enemy;

		WorldSoundEvent evt = new WorldSoundEvent
		{
			Source = m_SoundSource.transform,
			SourceTeam = sourceTeam,
			Position = _position,
			Type = SoundEventType.Gunshot,
			Strength = SoundEvidenceMath.GunshotStrength,
			AudibleRangeMeters = SoundEvidenceMath.GunshotRangeMeters,
			Time = Time.time
		};
		_detection.ReceiveWorldSound(in evt, 1f);
	}

	private static IEnumerator WaitUntil(System.Func<bool> _condition, string _what, float _timeout = 25f)
	{
		float elapsed = 0f;
		while (!_condition() && elapsed < _timeout)
		{
			yield return new WaitForSeconds(0.05f);
			elapsed += 0.05f;
		}

		Assert.That(_condition(), Is.True, "timeout waiting: " + _what);
	}

	private static GameObject FindInActiveScene(string _name)
	{
		GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			Transform[] children = roots[i].GetComponentsInChildren<Transform>(true);
			for (int j = 0; j < children.Length; j++)
			{
				if (children[j].name == _name)
					return children[j].gameObject;
			}
		}

		return null;
	}
}
