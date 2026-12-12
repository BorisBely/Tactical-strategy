using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// A shotgun shell must count as one range hit, not one hit per pellet.
/// Otherwise a single blast can disable a 2/3/5-hit target and the shooter stops.
/// </summary>
public sealed class ShootingRangeShotgunHitCounterPlayModeTests
{
	private const string k_ScenePath = "Assets/Scenes/SampleScene.unity";

	[UnityTest]
	[Category("CombatFireRegression")]
	public IEnumerator Benelli_OneShell_IncrementsRangeCounterOnce()
	{
		SceneManager.LoadScene(k_ScenePath);
		yield return null;
		yield return null;
		yield return new WaitForSeconds(1f);

		GameObject shooter = FindUnit("Tune-Benelli");
		Assert.That(shooter, Is.Not.Null, "Tune-Benelli not found");

		UnitAIController ai = shooter.GetComponent<UnitAIController>();
		if (ai != null)
			ai.enabled = false;
		UnitWeaponFireDisciplineController discipline =
			shooter.GetComponent<UnitWeaponFireDisciplineController>();
		if (discipline != null)
			discipline.enabled = false;

		ShootingRangeManager rangeManager = Object.FindAnyObjectByType<ShootingRangeManager>();
		Assert.That(rangeManager, Is.Not.Null, "no ShootingRangeManager");
		Assert.That(rangeManager.TryGetTargetByDistanceMeters(50, out ShootingRangeTarget rangeTarget), Is.True,
			"no 50m range target");

		while (rangeManager.HitCounterMode != ShootingRangeTargetHitCounterMode.Three)
			rangeManager.TryCycleHitCounterMode(out _);
		rangeManager.SetTargetEnabled(rangeTarget, true);
		yield return null;
		Assert.That(rangeTarget.IsAvailableForTargeting, Is.True, "range target is not enabled");
		Assert.That(rangeTarget.CurrentHitCount, Is.Zero);

		Vector3 targetPoint = rangeTarget.GetAimPointWorld();
		Vector3 shooterPosition = rangeTarget.transform.position - Vector3.forward * 10f;
		shooter.transform.position = new Vector3(shooterPosition.x, 0f, shooterPosition.z);
		shooter.transform.rotation = Quaternion.LookRotation(
			new Vector3(targetPoint.x, 0f, targetPoint.z) - shooter.transform.position);

		UnitWeaponFireController fire = shooter.GetComponent<UnitWeaponFireController>();
		UnitWeaponRuntime runtime = shooter.GetComponent<UnitWeaponRuntime>();
		UnitWeaponRecoil recoil = shooter.GetComponent<UnitWeaponRecoil>();
		TargetSelector selector = shooter.GetComponent<TargetSelector>();
		Assert.That(fire, Is.Not.Null);
		Assert.That(runtime, Is.Not.Null);
		Assert.That(recoil, Is.Not.Null);
		Assert.That(selector, Is.Not.Null);

		selector.SetSelectedTargetForDiagnostics(rangeTarget.transform, targetPoint);
		selector.SetLineOfFireLayerMaskForDiagnostics(0);
		selector.enabled = false;
		fire.RequireReady = false;
		fire.RequireVisibleTarget = false;
		fire.RequireBarrelAlignedToFire = false;
		fire.SetLineOfFireLayerMaskForDiagnostics(0);
		recoil.IgnoreCameraDistanceCull = true;
		runtime.SetAimProgress(1f);
		yield return new WaitForSeconds(0.5f);

		yield return FireOneShell(fire, runtime, recoil);
		Assert.That(rangeTarget.CurrentHitCount, Is.EqualTo(1),
			"one shotgun shell registered " + rangeTarget.CurrentHitCount + " range hits");
		Assert.That(rangeTarget.IsUserEnabled, Is.True,
			"a three-hit range target was disabled by a single shotgun shell");

		yield return FireOneShell(fire, runtime, recoil);
		Assert.That(rangeTarget.CurrentHitCount, Is.EqualTo(2),
			"second shotgun shell did not increment the counter once");
		Assert.That(rangeTarget.IsUserEnabled, Is.True,
			"a three-hit range target was disabled after two shotgun shells");
	}

	private static IEnumerator FireOneShell(
		UnitWeaponFireController _fire,
		UnitWeaponRuntime _runtime,
		UnitWeaponRecoil _recoil)
	{
		WeaponShotAttemptResult result = WeaponShotAttemptResult.NotReady;
		float deadline = Time.time + 5f;
		while (Time.time < deadline && result != WeaponShotAttemptResult.Success)
		{
			_runtime.SetNextAllowedShotTime(0f);
			_runtime.SetAimProgress(1f);
			_recoil.ResetVisualKick();
			result = _fire.TryFireSingleShot();
			if (result != WeaponShotAttemptResult.Success)
				yield return null;
		}

		Assert.That(result, Is.EqualTo(WeaponShotAttemptResult.Success), "shotgun shell failed: " + result);
		yield return null;
	}

	private static GameObject FindUnit(string _displayName)
	{
		UnitRosterDisplayState[] units = Object.FindObjectsByType<UnitRosterDisplayState>(
			FindObjectsInactive.Exclude, FindObjectsSortMode.None);
		for (int i = 0; i < units.Length; i++)
		{
			if (string.Equals(units[i].DisplayName, _displayName, System.StringComparison.Ordinal))
				return units[i].gameObject;
		}

		return null;
	}
}
