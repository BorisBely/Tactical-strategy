using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

[Category("ReactionMeasurement")]
[Category("Long")]
public sealed class CombatReactionMeasurementPlayModeTests
{
	private const float k_DistanceMeters = 20f;
	private const float k_TimeoutSeconds = 12f;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		yield return AIUnitPlayModeTestKit.LoadArena();
		DisableShootingRangeTargets();
	}

	private static void DisableShootingRangeTargets()
	{
		ShootingRangeTarget[] targets = UnityEngine.Object.FindObjectsByType<ShootingRangeTarget>(
			FindObjectsInactive.Include,
			FindObjectsSortMode.None);
		for (int i = 0; i < targets.Length; i++)
			if (targets[i] != null)
				targets[i].gameObject.SetActive(false);
	}

	[TearDown]
	public void TearDown()
	{
		AIUnitPlayModeTestKit.DestroyAll();
	}

	[UnityTest]
	public IEnumerator Measure_1v1()
	{
		yield return MeasureBattle(1);
	}

	[UnityTest]
	public IEnumerator Measure_10v10()
	{
		yield return MeasureBattle(10);
	}

	private IEnumerator MeasureBattle(int _perSide)
	{
		string scenario = _perSide + "v" + _perSide;
		int count = _perSide;
		float spacing = 2.5f;
		float halfWidth = (count - 1) * spacing * 0.5f;
		float halfDistance = k_DistanceMeters * 0.5f;

		var rows = new List<MeasurementRow>(count);
		var readers = new List<ShooterReader>(count);
		var shooters = new List<GameObject>(count);
		var enemies = new List<GameObject>(count);

		for (int i = 0; i < count; i++)
		{
			float x = count == 1 ? 0f : -halfWidth + i * spacing;
			Vector3 shooterPos = new Vector3(x, 0f, -halfDistance);
			Vector3 enemyPos = new Vector3(x, 0f, halfDistance);
			Quaternion shooterRot = Quaternion.LookRotation(Vector3.forward);
			Quaternion enemyRot = Quaternion.LookRotation(Vector3.back);

			GameObject shooter = AIUnitPlayModeTestKit.SpawnArmed(shooterPos, shooterRot, "MeasureShooter_" + i);
			GameObject enemy = AIUnitPlayModeTestKit.SpawnEnemy(enemyPos, enemyRot, "MeasureEnemy_" + i);
			AIUnitPlayModeTestKit.DisableLocomotion(shooter);
			AIUnitPlayModeTestKit.DisableLocomotion(enemy);
			MakeInvulnerable(enemy);

			shooters.Add(shooter);
			enemies.Add(enemy);
			rows.Add(new MeasurementRow { Unit = shooter.name, Enemy = enemy.name });
			readers.Add(CreateReader(shooter));
		}

		for (int i = 0; i < readers.Count; i++)
		{
			readers[i].Bind();
			UnitVision vision = readers[i].Vision;
			UnitPerformanceLOD.Ensure(shooters[i]).SetCombatRelevant(true);
			UnitPerformanceLOD.Ensure(enemies[i]).SetCombatRelevant(true);
			vision.SetVisionRange(150f);
			readers[i].Selector.ForcedPriorityTarget = enemies[i].transform;

			UnitAIController ai = shooters[i].GetComponentInChildren<UnitAIController>(true);
			ai.enabled = true;
			ai.EnsureStarted();
			ai.SetAttack(enemies[i].transform.position, enemies[i].transform);
		}

		float start = Time.time;
		float deadline = start + k_TimeoutSeconds;
		while (Time.time < deadline)
		{
			bool allFired = true;
			for (int i = 0; i < readers.Count; i++)
			{
				readers[i].Observe(Time.time);
				if (!readers[i].Fired)
					allFired = false;
			}

			if (allFired)
				break;

			yield return null;
		}

		float finish = Time.time;
		for (int i = 0; i < readers.Count; i++)
			readers[i].Unbind();

		for (int i = 0; i < readers.Count; i++)
		{
			MeasurementRow row = rows[i];
			row.FirstShot = readers[i].Fired ? readers[i].ShotTime - start : -1f;
			row.FirstAimPose = readers[i].HasAimPose ? readers[i].AimPoseTime - start : -1f;
			row.FirstG6Aim = readers[i].HasG6Aim ? readers[i].G6AimTime - start : -1f;
			row.FirstAimProgress = readers[i].HasAimProgress
				? readers[i].AimProgressTime - start
				: -1f;
			row.Detected = readers[i].HasDetected ? readers[i].DetectedTime - start : -1f;
			row.Selected = readers[i].HasSelected ? readers[i].SelectedTime - start : -1f;
			row.SelectedTarget = readers[i].SelectedTargetName;
		}

		WriteResult(scenario, _perSide, rows, finish - start);
		for (int i = 0; i < rows.Count; i++)
			TestContext.Progress.WriteLine("[REACTION_MEASURE] " + scenario + " " + rows[i].ToLine());

		int fired = 0;
		for (int i = 0; i < rows.Count; i++)
			if (rows[i].FirstShot >= 0f)
				fired++;

		Assert.That(fired, Is.GreaterThan(0), scenario + " produced no shots");
	}

	private static ShooterReader CreateReader(GameObject _shooter)
	{
		var reader = new ShooterReader { Shooter = _shooter };
		reader.Resolve();
		return reader;
	}

	private static void MakeInvulnerable(GameObject _root)
	{
		InjuryResolver[] resolvers = _root.GetComponentsInChildren<InjuryResolver>(true);
		for (int i = 0; i < resolvers.Length; i++)
			resolvers[i].enabled = false;
	}

	private static void WriteResult(string _scenario, int _perSide, List<MeasurementRow> _rows, float _duration)
	{
		var result = new MeasurementResult
		{
			Scenario = _scenario,
			PerSide = _perSide,
			DistanceMeters = k_DistanceMeters,
			DurationSeconds = _duration,
			Rows = _rows.ToArray()
		};

		string projectRoot = Directory.GetParent(Application.dataPath)?.FullName ?? Directory.GetCurrentDirectory();
		string folder = Path.Combine(projectRoot, "WorkingFiles", "ReactionMeasurement");
		Directory.CreateDirectory(folder);
		string path = Path.Combine(folder, "reaction_measurement_" + _scenario + ".json");
		File.WriteAllText(path, JsonUtility.ToJson(result, true));
		TestContext.Progress.WriteLine("[REACTION_MEASURE] wrote " + path);
	}

	[Serializable]
	private sealed class MeasurementRow
	{
		public string Unit;
		public string Enemy;
		public string SelectedTarget;
		public float Detected = -1f;
		public float Selected = -1f;
		public float FirstG6Aim = -1f;
		public float FirstAimPose = -1f;
		public float FirstAimProgress = -1f;
		public float FirstShot = -1f;

		public string ToLine()
		{
			return Unit +
			       " enemy=" + Enemy +
			       " selectedTarget=" + (SelectedTarget ?? "-") +
			       " detected=" + Seconds(Detected) +
			       " selected=" + Seconds(Selected) +
			       " g6Aim=" + Seconds(FirstG6Aim) +
			       " aimPose=" + Seconds(FirstAimPose) +
			       " aimProgress=" + Seconds(FirstAimProgress) +
			       " firstShot=" + Seconds(FirstShot);
		}

		private static string Seconds(float _value) =>
			_value < 0f ? "-" : _value.ToString("0.000", CultureInfo.InvariantCulture);
	}

	[Serializable]
	private sealed class MeasurementResult
	{
		public string Scenario;
		public int PerSide;
		public float DistanceMeters;
		public float DurationSeconds;
		public MeasurementRow[] Rows;
	}

	private sealed class ShooterReader
	{
		public GameObject Shooter;
		public UnitVision Vision;
		public DetectionProcessor Detection;
		public TargetSelector Selector;
		public EngagementDecisionController G6;
		public UnitWeaponReadyHandsLayer ReadyHands;
		public UnitWeaponFireController Fire;

		public bool HasDetected;
		public bool HasSelected;
		public bool HasG6Aim;
		public bool HasAimPose;
		public bool HasAimProgress;
		public bool Fired;
		public string SelectedTargetName;
		public float DetectedTime;
		public float SelectedTime;
		public float G6AimTime;
		public float AimPoseTime;
		public float AimProgressTime;
		public float ShotTime;

		public void Resolve()
		{
			Vision = Shooter.GetComponentInChildren<UnitVision>(true);
			Detection = Shooter.GetComponentInChildren<DetectionProcessor>(true);
			Selector = Shooter.GetComponentInChildren<TargetSelector>(true);
			G6 = Shooter.GetComponentInChildren<EngagementDecisionController>(true);
			ReadyHands = Shooter.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
			Fire = Shooter.GetComponentInChildren<UnitWeaponFireController>(true);
			ReadyHands?.ApplyDefaultEquippedPose();
		}

		public void Bind()
		{
			if (Fire != null)
				Fire.ShotFired += HandleShotFired;
		}

		public void Unbind()
		{
			if (Fire != null)
				Fire.ShotFired -= HandleShotFired;
		}

		public void Observe(float _now)
		{
			if (!HasSelected && Selector != null && Selector.SelectedTarget != null)
			{
				HasSelected = true;
				SelectedTime = _now;
				SelectedTargetName = Selector.SelectedTarget.name;
			}

			if (!HasDetected &&
			    Selector != null &&
			    Selector.SelectedTarget != null &&
			    Detection != null &&
			    Detection.TryGetContact(Selector.SelectedTarget, out PerceivedContact contact) &&
			    contact != null &&
			    contact.State == DetectionState.Detected)
			{
				HasDetected = true;
				DetectedTime = _now;
			}

			if (!HasG6Aim && G6 != null && G6.IsFireContact)
			{
				HasG6Aim = true;
				G6AimTime = _now;
			}

			if (!HasAimPose && ReadyHands != null &&
			    ReadyHands.EffectivePoseState == WeaponPoseState.Aiming)
			{
				HasAimPose = true;
				AimPoseTime = _now;
			}

			if (!HasAimProgress && Fire != null && Fire.CurrentAimProgress01 > 0.01f)
			{
				HasAimProgress = true;
				AimProgressTime = _now;
			}
		}

		private void HandleShotFired(AmmoDefinition _)
		{
			if (Fired)
				return;
			Fired = true;
			ShotTime = Time.time;
		}
	}
}
