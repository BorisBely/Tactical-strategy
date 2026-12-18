using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

[Category("Long")]
public sealed class FacingBoneMatrixDiagnosticsTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";
	private const float k_DefaultSettleSeconds = 1.25f;
	private const float k_LargeAngleSettleSeconds = 2.1f;

	private static readonly string[] s_BoneKeys =
	{
		"Hips", "Spine_01", "Spine_02", "Spine_03", "Neck", "Head",
		"Clavicle_L", "Clavicle_R", "Hand_L", "Hand_R", "WeaponRoot", "Barrel"
	};

	private static readonly CultureInfo s_Invariant = CultureInfo.InvariantCulture;
	private static StreamWriter s_Writer;
	private static string s_OutputPath;
	private static string s_RunId;

	private readonly List<GameObject> m_Spawned = new List<GameObject>(8);
	private GameObject m_ArmedTemplate;
	private GameObject m_UnitTemplate;

	private sealed class PoseGroup
	{
		public string Name;
		public WeaponPoseMode? ManualMode;
		public bool UseObservation;
		public bool UsePeaceful;
		public string TargetState;
		public float Distance;
		public bool TargetAlive;
	}

	private sealed class Rig
	{
		public GameObject Root;
		public GameObject Target;
		public Animator Animator;
		public TargetSelector Selector;
		public UnitWeaponReadyHandsLayer Hands;
		public UnitWeaponAiming Aiming;
		public UnitSpineHorizontalAim Spine;
		public UnitEquipment Equipment;
		public UnitNavLocomotionDriver Driver;
		public UnitAnimatorStance Stance;
		public UnitWeaponReloadController Reload;
	}

	private sealed class BoneReference
	{
		public Quaternion Local;
		public Quaternion World;
	}

	private sealed class ReferenceSnapshot
	{
		public readonly Dictionary<string, BoneReference> Bones =
			new Dictionary<string, BoneReference>(StringComparer.Ordinal);
	}

	[OneTimeSetUp]
	public void OneTimeSetUp()
	{
		EnsureWriter();
	}

	[OneTimeTearDown]
	public void OneTimeTearDown()
	{
		if (s_Writer == null)
			return;
		s_Writer.Flush();
		s_Writer.Dispose();
		s_Writer = null;
	}

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		PerformanceIsolation.DisableNavFacing = false;
		PerformanceIsolation.BypassNavFacingGate = false;

		m_Spawned.Clear();
		SceneManager.LoadScene(k_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(k_ArenaPath));
		m_UnitTemplate = FindInActiveScene("UnitTemplate");
		m_ArmedTemplate = FindInActiveScene("ArmedUnitTemplate");
		Assert.That(m_UnitTemplate, Is.Not.Null, "TestArena needs inactive UnitTemplate");
		Assert.That(m_ArmedTemplate, Is.Not.Null, "TestArena needs inactive ArmedUnitTemplate");
		EnsureWriter();
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
			if (m_Spawned[i] != null)
				UnityEngine.Object.Destroy(m_Spawned[i]);
		m_Spawned.Clear();
		PerformanceIsolation.BypassNavFacingGate = false;
	}

	[Timeout(120000)]
	[UnityTest]
	public IEnumerator T0_LayerProbe()
	{
		Rig rig = SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;
		ForceNearPresentation(rig.Root);
		DisableFireForDiagnostics(rig.Root);
		rig.Stance.ForceStanding();
		yield return new WaitForSeconds(0.3f);

		rig.Target = CreateTarget(true, "LayerProbeTarget");
		Vector3 aim = ComputeAimPoint(rig.Root.transform.position, 0f, 75f, 30f);
		rig.Target.transform.position = aim;
		SetTarget(rig.Selector, rig.Target, aim);
		rig.Hands.SetPoseModeWanted(WeaponPoseMode.Aiming, true);
		yield return new WaitForSeconds(2.5f);

		UnitEquippedWeaponPose equippedPose = rig.Root.GetComponentInChildren<UnitEquippedWeaponPose>(true);
		Animator scriptAnimator = GetPrivateObject(rig.Aiming, "m_Animator") as Animator;
		int aimLayerIndex = (int)GetPrivateObject(rig.Aiming, "m_AimLayerIndex");
		int torsoLayerIndex = (int)GetPrivateObject(rig.Aiming, "m_AimTorsoLayerIndex");
		float torsoWeightPrivate = (float)GetPrivateObject(rig.Aiming, "m_AimTorsoLayerWeight");
		bool useSplit = (bool)GetPrivateObject(rig.Aiming, "m_UseSplitTorsoAim");

		Debug.Log(
			"[FacingBoneProbe] animator=" + (rig.Animator != null ? rig.Animator.name : "null") +
			" scriptAnimator=" + (scriptAnimator != null ? scriptAnimator.name : "null") +
			" same=" + (rig.Animator == scriptAnimator));
		Debug.Log(
			"[FacingBoneProbe] useSplit=" + useSplit +
			" aimLayerIndex=" + aimLayerIndex +
			" torsoLayerIndex=" + torsoLayerIndex +
			" torsoWeightPrivate=" + torsoWeightPrivate.ToString("F3", s_Invariant) +
			" torsoWeightPublic=" + rig.Aiming.AimTorsoLayerWeight.ToString("F3", s_Invariant) +
			" torsoPitch01=" + rig.Aiming.AimTorsoPitch01.ToString("F3", s_Invariant) +
			" aimTorsoPitchParam=" + (rig.Animator != null ? rig.Animator.GetFloat("AimTorsoPitch").ToString("F3", s_Invariant) : "n/a"));
		Debug.Log(
			"[FacingBoneProbe] poseActual=" + rig.Hands.EffectivePoseState +
			" reason=" + rig.Hands.CurrentPoseDecisionReason +
			" phase=" + rig.Hands.CurrentEngagementPhase +
			" equippedCurrent=" + (equippedPose != null ? equippedPose.CurrentPose.ToString() : "null") +
			" equippedTarget=" + (equippedPose != null ? equippedPose.TargetPose.ToString() : "null") +
			" poseBlend=" + (equippedPose != null && equippedPose.IsPoseBlendAnimating));
		Debug.Log(
			"[FacingBoneProbe] aimActive=" + rig.Aiming.isActiveAndEnabled +
			" uint=" + rig.Aiming.AimQuality01.ToString("F2", s_Invariant) +
			" spineTarget=" + rig.Aiming.SpineAimTargetDegrees.ToString("F1", s_Invariant) +
			" desiredPitch=" + rig.Aiming.DesiredAimPitchDegrees.ToString("F1", s_Invariant) +
			" spineDebug=" + Sanitize(rig.Spine != null ? rig.Spine.FormatFacingDebugLine() : "null"));

		if (rig.Animator != null)
		{
			Debug.Log("[FacingBoneProbe] layerCount=" + rig.Animator.layerCount);
			for (int i = 0; i < rig.Animator.layerCount; i++)
			{
				Debug.Log(
					"[FacingBoneProbe] layer[" + i + "] name=" + rig.Animator.GetLayerName(i) +
					" weight=" + rig.Animator.GetLayerWeight(i).ToString("F3", s_Invariant));
			}
		}

		UnityEngine.Object.Destroy(rig.Root);
		UnityEngine.Object.Destroy(rig.Target);
		yield return null;
	}

	[Timeout(900000)]
	[UnityTest]
	public IEnumerator T2_PoseDirectionMatrix()
	{
		Debug.Log("[FacingBoneAudit] output=" + s_OutputPath);
		Log("T2 start");

		var groups = new[]
		{
			new PoseGroup { Name = "Aiming", ManualMode = WeaponPoseMode.Aiming, TargetState = "engageable", Distance = 30f, TargetAlive = true },
			new PoseGroup { Name = "HipFire", ManualMode = WeaponPoseMode.HipFire, TargetState = "engageable", Distance = 3.2f, TargetAlive = true },
			new PoseGroup { Name = "AimingNonEngageable", ManualMode = WeaponPoseMode.Aiming, TargetState = "nonengageable", Distance = 20f, TargetAlive = false },
			new PoseGroup { Name = "HipFireNonEngageable", ManualMode = WeaponPoseMode.HipFire, TargetState = "nonengageable", Distance = 20f, TargetAlive = false },
			new PoseGroup { Name = "HighReady", ManualMode = WeaponPoseMode.HighReady, TargetState = "nonengageable", Distance = 20f, TargetAlive = false },
			new PoseGroup { Name = "LowReady", ManualMode = WeaponPoseMode.LowReady, TargetState = "nonengageable", Distance = 20f, TargetAlive = false },
			new PoseGroup { Name = "Observe", UseObservation = true, TargetState = "none", Distance = 20f, TargetAlive = true },
			new PoseGroup { Name = "NotReady", UsePeaceful = true, TargetState = "none", Distance = 20f, TargetAlive = true }
		};

		for (int g = 0; g < groups.Length; g++)
		{
			PoseGroup group = groups[g];
			Rig rig = SpawnArmed(Vector3.zero, Quaternion.identity);
			yield return null;
			yield return null;

			ForceNearPresentation(rig.Root);
			DisableFireForDiagnostics(rig.Root);
			rig.Stance.ForceStanding();
			yield return new WaitForSeconds(0.3f);

			if (group.TargetState == "none")
			{
				SetTarget(rig.Selector, null, Vector3.zero);
				ApplyPose(rig, group);
				yield return new WaitForSeconds(k_DefaultSettleSeconds);

				ReferenceSnapshot reference = CaptureReference(rig);
				CaptureRow(
					rig,
					"T2",
					"T2_" + group.Name + "_none",
					group.Name,
					"Stand",
					"Idle",
					"none",
					false,
					false,
					false,
					float.NaN,
					float.NaN,
					group.Distance,
					Vector3.zero,
					reference,
					"no-target-pose");
				UnityEngine.Object.Destroy(rig.Root);
				yield return null;
				continue;
			}

			rig.Target = CreateTarget(group.TargetAlive, "FacingBoneTarget_" + group.Name);
			Vector3 aimPoint = ComputeAimPoint(rig.Root.transform.position, 0f, 0f, group.Distance);
			rig.Target.transform.position = aimPoint;
			SetTarget(rig.Selector, rig.Target, aimPoint);
			ApplyPose(rig, group);
			yield return new WaitForSeconds(k_DefaultSettleSeconds);

			ReferenceSnapshot targetReference = CaptureReference(rig);
			CaptureRow(
				rig,
				"T2",
				"T2_" + group.Name + "_0_0",
				group.Name,
				"Stand",
				"Idle",
				group.TargetState,
				group.TargetAlive,
				IsEngageable(rig.Selector),
				HasAimPoint(rig.Selector),
				0f,
				0f,
				group.Distance,
				aimPoint,
				targetReference,
				"reference");

			float[] bearings = { -90f, -45f, -30f, -15f, 15f, 30f, 45f, 90f };
			float[] elevations = { -45f, -25f, -10f, 10f, 25f, 45f, 60f, 75f };
			var diagonals = new[]
			{
				new Vector2(-90f, 25f), new Vector2(-90f, -25f),
				new Vector2(-45f, 25f), new Vector2(-45f, -25f),
				new Vector2(45f, 25f), new Vector2(45f, -25f),
				new Vector2(90f, 25f), new Vector2(90f, -25f)
			};

			for (int i = 0; i < bearings.Length; i++)
			{
				Vector3 aim = ComputeAimPoint(rig.Root.transform.position, bearings[i], 0f, group.Distance);
				rig.Target.transform.position = aim;
				SetTarget(rig.Selector, rig.Target, aim);
				yield return new WaitForSeconds(k_DefaultSettleSeconds);
				CaptureRow(
					rig,
					"T2",
					"T2_" + group.Name + "_h" + FloatTag(bearings[i]),
					group.Name,
					"Stand",
					"Idle",
					group.TargetState,
					group.TargetAlive,
					IsEngageable(rig.Selector),
					HasAimPoint(rig.Selector),
					bearings[i],
					0f,
					group.Distance,
					aim,
					targetReference,
					"horizontal");
				yield return ReturnToHome(rig, group);
			}

			for (int i = 0; i < elevations.Length; i++)
			{
				Vector3 aim = ComputeAimPoint(rig.Root.transform.position, 0f, elevations[i], group.Distance);
				rig.Target.transform.position = aim;
				SetTarget(rig.Selector, rig.Target, aim);
				float settle = Mathf.Abs(elevations[i]) >= 25f ? k_LargeAngleSettleSeconds : k_DefaultSettleSeconds;
				yield return new WaitForSeconds(settle);
				CaptureRow(
					rig,
					"T2",
					"T2_" + group.Name + "_v" + FloatTag(elevations[i]),
					group.Name,
					"Stand",
					"Idle",
					group.TargetState,
					group.TargetAlive,
					IsEngageable(rig.Selector),
					HasAimPoint(rig.Selector),
					0f,
					elevations[i],
					group.Distance,
					aim,
					targetReference,
					"vertical");
				yield return ReturnToHome(rig, group);
			}

			for (int i = 0; i < diagonals.Length; i++)
			{
				Vector3 aim = ComputeAimPoint(rig.Root.transform.position, diagonals[i].x, diagonals[i].y, group.Distance);
				rig.Target.transform.position = aim;
				SetTarget(rig.Selector, rig.Target, aim);
				yield return new WaitForSeconds(k_LargeAngleSettleSeconds);
				CaptureRow(
					rig,
					"T2",
					"T2_" + group.Name + "_d" + FloatTag(diagonals[i].x) + "_" + FloatTag(diagonals[i].y),
					group.Name,
					"Stand",
					"Idle",
					group.TargetState,
					group.TargetAlive,
					IsEngageable(rig.Selector),
					HasAimPoint(rig.Selector),
					diagonals[i].x,
					diagonals[i].y,
					group.Distance,
					aim,
					targetReference,
					"diagonal");
				yield return ReturnToHome(rig, group);
			}

			UnityEngine.Object.Destroy(rig.Root);
			if (rig.Target != null)
				UnityEngine.Object.Destroy(rig.Target);
			yield return null;
		}

		Log("T2 end");
	}

	[Timeout(600000)]
	[UnityTest]
	public IEnumerator T3_PoseTargetStateMatrix()
	{
		Log("T3 start");
		var groups = new[]
		{
			new PoseGroup { Name = "NotReady_None", UsePeaceful = true, TargetState = "none", Distance = 20f, TargetAlive = true },
			new PoseGroup { Name = "NotReady_Engageable", UsePeaceful = true, TargetState = "engageable", Distance = 20f, TargetAlive = true },
			new PoseGroup { Name = "NotReady_NonEngageable", UsePeaceful = true, TargetState = "nonengageable", Distance = 20f, TargetAlive = false },
			new PoseGroup { Name = "LowReady_None", ManualMode = WeaponPoseMode.LowReady, TargetState = "none", Distance = 20f, TargetAlive = true },
			new PoseGroup { Name = "LowReady_Engageable", ManualMode = WeaponPoseMode.LowReady, TargetState = "engageable", Distance = 20f, TargetAlive = true },
			new PoseGroup { Name = "LowReady_NonEngageable", ManualMode = WeaponPoseMode.LowReady, TargetState = "nonengageable", Distance = 20f, TargetAlive = false },
			new PoseGroup { Name = "HighReady_None", ManualMode = WeaponPoseMode.HighReady, TargetState = "none", Distance = 20f, TargetAlive = true },
			new PoseGroup { Name = "HighReady_Engageable", ManualMode = WeaponPoseMode.HighReady, TargetState = "engageable", Distance = 20f, TargetAlive = true },
			new PoseGroup { Name = "HighReady_NonEngageable", ManualMode = WeaponPoseMode.HighReady, TargetState = "nonengageable", Distance = 20f, TargetAlive = false },
			new PoseGroup { Name = "HipFire_None", ManualMode = WeaponPoseMode.HipFire, TargetState = "none", Distance = 3.2f, TargetAlive = true },
			new PoseGroup { Name = "HipFire_Engageable", ManualMode = WeaponPoseMode.HipFire, TargetState = "engageable", Distance = 3.2f, TargetAlive = true },
			new PoseGroup { Name = "HipFire_NonEngageable", ManualMode = WeaponPoseMode.HipFire, TargetState = "nonengageable", Distance = 20f, TargetAlive = false },
			new PoseGroup { Name = "Aiming_None", ManualMode = WeaponPoseMode.Aiming, TargetState = "none", Distance = 30f, TargetAlive = true },
			new PoseGroup { Name = "Aiming_Engageable", ManualMode = WeaponPoseMode.Aiming, TargetState = "engageable", Distance = 30f, TargetAlive = true },
			new PoseGroup { Name = "Aiming_NonEngageable", ManualMode = WeaponPoseMode.Aiming, TargetState = "nonengageable", Distance = 20f, TargetAlive = false },
			new PoseGroup { Name = "Observe_None", UseObservation = true, TargetState = "none", Distance = 20f, TargetAlive = true },
			new PoseGroup { Name = "Observe_Engageable", UseObservation = true, TargetState = "engageable", Distance = 20f, TargetAlive = true },
			new PoseGroup { Name = "Observe_NonEngageable", UseObservation = true, TargetState = "nonengageable", Distance = 20f, TargetAlive = false }
		};

		float[] bearings = { -90f, -45f, 45f, 90f };

		for (int g = 0; g < groups.Length; g++)
		{
			PoseGroup group = groups[g];
			Rig rig = SpawnArmed(Vector3.zero, Quaternion.identity);
			yield return null;
			yield return null;

			ForceNearPresentation(rig.Root);
			DisableFireForDiagnostics(rig.Root);
			rig.Stance.ForceStanding();
			yield return new WaitForSeconds(0.3f);

			Vector3 aimPoint = Vector3.zero;
			if (group.TargetState != "none")
			{
				rig.Target = CreateTarget(group.TargetAlive, "FacingTargetState_" + group.Name);
				aimPoint = ComputeAimPoint(rig.Root.transform.position, 0f, 0f, group.Distance);
				rig.Target.transform.position = aimPoint;
				SetTarget(rig.Selector, rig.Target, aimPoint);
			}
			else
			{
				SetTarget(rig.Selector, null, Vector3.zero);
			}

			ApplyPose(rig, group);
			yield return new WaitForSeconds(1.6f);

			ReferenceSnapshot reference = CaptureReference(rig);
			CaptureRow(
				rig,
				"T3",
				"T3_" + group.Name + "_0_0",
				group.Name,
				"Stand",
				"Idle",
				group.TargetState,
				group.TargetAlive,
				IsEngageable(rig.Selector),
				HasAimPoint(rig.Selector),
				0f,
				0f,
				group.Distance,
				aimPoint,
				reference,
				"reference");

			if (group.TargetState != "none")
			{
				for (int i = 0; i < bearings.Length; i++)
				{
					Vector3 aim = ComputeAimPoint(rig.Root.transform.position, bearings[i], 0f, group.Distance);
					rig.Target.transform.position = aim;
					SetTarget(rig.Selector, rig.Target, aim);
					float settle = Mathf.Abs(bearings[i]) >= 45f ? k_LargeAngleSettleSeconds : k_DefaultSettleSeconds;
					yield return new WaitForSeconds(settle);
					CaptureRow(
						rig,
						"T3",
						"T3_" + group.Name + "_h" + FloatTag(bearings[i]),
						group.Name,
						"Stand",
						"Idle",
						group.TargetState,
						group.TargetAlive,
						IsEngageable(rig.Selector),
						HasAimPoint(rig.Selector),
						bearings[i],
						0f,
						group.Distance,
						aim,
						reference,
						"pose-state");
					yield return ReturnToHome(rig, group);
				}
			}

			UnityEngine.Object.Destroy(rig.Root);
			if (rig.Target != null)
				UnityEngine.Object.Destroy(rig.Target);
			yield return null;
		}

		Log("T3 end");
	}

	[Timeout(600000)]
	[UnityTest]
	public IEnumerator T4_MovementMatrix()
	{
		Log("T4 start");
		var groups = new[]
		{
			new PoseGroup { Name = "Aiming_Move", ManualMode = WeaponPoseMode.Aiming, TargetState = "engageable", Distance = 30f, TargetAlive = true },
			new PoseGroup { Name = "HipFire_Move", ManualMode = WeaponPoseMode.HipFire, TargetState = "engageable", Distance = 3.2f, TargetAlive = true },
			new PoseGroup { Name = "HighReady_Move", ManualMode = WeaponPoseMode.HighReady, TargetState = "nonengageable", Distance = 20f, TargetAlive = false },
			new PoseGroup { Name = "LowReady_Move", ManualMode = WeaponPoseMode.LowReady, TargetState = "nonengageable", Distance = 20f, TargetAlive = false },
			new PoseGroup { Name = "Observe_Move", UseObservation = true, TargetState = "none", Distance = 20f, TargetAlive = true },
			new PoseGroup { Name = "NotReady_Move", UsePeaceful = true, TargetState = "none", Distance = 20f, TargetAlive = true }
		};

		var motions = new[]
		{
			new { Label = "Walk", Tier = UnitNavLocomotionDriver.MoveTier.Walk },
			new { Label = "Run", Tier = UnitNavLocomotionDriver.MoveTier.Run },
			new { Label = "Sprint", Tier = UnitNavLocomotionDriver.MoveTier.Sprint }
		};

		for (int g = 0; g < groups.Length; g++)
		{
			PoseGroup group = groups[g];
			Rig rig = SpawnArmed(Vector3.zero, Quaternion.identity);
			yield return null;
			yield return null;

			ForceNearPresentation(rig.Root);
			DisableFireForDiagnostics(rig.Root);
			rig.Stance.ForceStanding();
			yield return new WaitForSeconds(0.3f);

			ReferenceSnapshot idleReference = null;

			for (int m = 0; m < motions.Length; m++)
			{
				Vector3 home = ComputeAimPoint(rig.Root.transform.position, 0f, 0f, group.Distance);
				if (group.TargetState != "none")
				{
					if (rig.Target == null)
						rig.Target = CreateTarget(group.TargetAlive, "FacingMoveTarget_" + group.Name);
					rig.Target.transform.position = home;
					SetTarget(rig.Selector, rig.Target, home);
				}
				else
				{
					SetTarget(rig.Selector, null, Vector3.zero);
				}

				ApplyPose(rig, group);
				yield return new WaitForSeconds(1.2f);
				if (idleReference == null)
					idleReference = CaptureReference(rig);

				Vector3 moveDirection = Quaternion.Euler(0f, 90f, 0f) * Vector3.forward;
				Vector3 moveTarget = rig.Root.transform.position + moveDirection * 10f;
				Assert.That(
					rig.Driver.IssueNavOrder(moveTarget, motions[m].Tier),
					Is.True,
					"movement order rejected: " + group.Name + "/" + motions[m].Label);
				yield return WaitUntil(
					() => rig.Animator != null && rig.Animator.GetFloat("NavSpeed") >= 0.1f,
					"nav speed for " + group.Name + "/" + motions[m].Label,
					3f);
				yield return new WaitForSeconds(1.2f);

				ReferenceSnapshot movingReference = CaptureReference(rig);
				CaptureRow(
					rig,
					"T4",
					"T4_" + group.Name + "_" + motions[m].Label + "_ref0",
					group.Name,
					"Stand",
					motions[m].Label,
					group.TargetState,
					group.TargetAlive,
					IsEngageable(rig.Selector),
					HasAimPoint(rig.Selector),
					0f,
					0f,
					group.Distance,
					group.TargetState != "none" ? home : Vector3.zero,
					idleReference,
					"movement-reference");

				if (group.TargetState != "none")
				{
					Vector3 aim = ComputeAimPoint(rig.Root.transform.position, 90f, 0f, group.Distance);
					rig.Target.transform.position = aim;
					SetTarget(rig.Selector, rig.Target, aim);
					yield return new WaitForSeconds(1.2f);
					CaptureRow(
						rig,
						"T4",
						"T4_" + group.Name + "_" + motions[m].Label + "_h90",
						group.Name,
						"Stand",
						motions[m].Label,
						group.TargetState,
						group.TargetAlive,
						IsEngageable(rig.Selector),
						HasAimPoint(rig.Selector),
						90f,
						0f,
						group.Distance,
						aim,
						movingReference,
						"movement-target");
				}

				rig.Driver.HardStop();
				yield return new WaitForSeconds(1f);
			}

			UnityEngine.Object.Destroy(rig.Root);
			if (rig.Target != null)
				UnityEngine.Object.Destroy(rig.Target);
			yield return null;
		}

		Log("T4 end");
	}

	[Timeout(600000)]
	[UnityTest]
	public IEnumerator T5_CrouchAndSpecial()
	{
		Log("T5 start");

		yield return RunCrouchMatrix();
		yield return RunLostAimPointProbe();
		yield return RunLiveEnemyProbe();
		yield return RunReloadProbe();
		yield return RunProneProbe();

		Log("T5 end");
	}

	[Timeout(120000)]
	[UnityTest]
	public IEnumerator T6_RecenterTimeSeries()
	{
		Rig rig = SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;
		ForceNearPresentation(rig.Root);
		DisableFireForDiagnostics(rig.Root);
		rig.Stance.ForceStanding();
		yield return new WaitForSeconds(0.3f);

		Vector3 home = ComputeAimPoint(rig.Root.transform.position, 0f, 0f, 30f);
		rig.Target = CreateTarget(true, "FacingRecenterTarget");
		rig.Target.transform.position = home;
		SetTarget(rig.Selector, rig.Target, home);
		rig.Hands.SetPoseModeWanted(WeaponPoseMode.Aiming, true);
		yield return new WaitForSeconds(2f);

		ReferenceSnapshot reference = CaptureReference(rig);
		Vector3 aim = ComputeAimPoint(rig.Root.transform.position, 90f, 0f, 30f);
		rig.Target.transform.position = aim;
		SetTarget(rig.Selector, rig.Target, aim);

		for (int i = 0; i <= 20; i++)
		{
			yield return new WaitForSeconds(0.1f);
			CaptureRow(
				rig,
				"T6",
				"T6_Recenter90_t" + i,
				"Recenter90",
				"Stand",
				"Idle",
				"engageable",
				true,
				IsEngageable(rig.Selector),
				HasAimPoint(rig.Selector),
				90f,
				0f,
				30f,
				aim,
				reference,
				"elapsed=" + (0.1f * (i + 1)).ToString("F1", s_Invariant));
		}

		UnityEngine.Object.Destroy(rig.Root);
		UnityEngine.Object.Destroy(rig.Target);
		yield return null;
	}

	[Timeout(120000)]
	[UnityTest]
	public IEnumerator T7_LodAimProbe()
	{
		var bands = new[]
		{
			PresentationLodBand.Near,
			PresentationLodBand.Normal,
			PresentationLodBand.Far,
			PresentationLodBand.VeryFar
		};

		for (int i = 0; i < bands.Length; i++)
		{
			Rig rig = SpawnArmed(Vector3.zero, Quaternion.identity);
			yield return null;
			yield return null;
			DisableFireForDiagnostics(rig.Root);
			rig.Stance.ForceStanding();

			UnitPresentationHub hub = rig.Root.GetComponentInChildren<UnitPresentationHub>(true) ??
			                          UnitPresentationHub.Ensure(rig.Root);
			hub.SetForcePresentation(false);
			hub.SetLodOverride(bands[i], true);
			hub.RegisterWithScheduler();

			Vector3 aim = ComputeAimPoint(rig.Root.transform.position, 0f, 0f, 30f);
			rig.Target = CreateTarget(true, "FacingLodTarget_" + bands[i]);
			rig.Target.transform.position = aim;
			SetTarget(rig.Selector, rig.Target, aim);
			rig.Hands.SetPoseModeWanted(WeaponPoseMode.Aiming, true);
			hub.MarkAll();
			yield return new WaitForSeconds(2f);

			ReferenceSnapshot reference = CaptureReference(rig);
			CaptureRow(
				rig,
				"T7",
				"T7_Lod_" + bands[i],
				"LOD_" + bands[i],
				"Stand",
				"Idle",
				"engageable",
				true,
				IsEngageable(rig.Selector),
				HasAimPoint(rig.Selector),
				0f,
				0f,
				30f,
				aim,
				reference,
				"lod=" + bands[i]);

			UnityEngine.Object.Destroy(rig.Root);
			UnityEngine.Object.Destroy(rig.Target);
			yield return null;
		}
	}

	[Timeout(120000)]
	[UnityTest]
	public IEnumerator T8_AimPointFreezeRegression()
	{
		Rig rig = SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;
		ForceNearPresentation(rig.Root);
		DisableFireForDiagnostics(rig.Root);
		rig.Stance.ForceStanding();
		yield return new WaitForSeconds(0.3f);

		Vector3 aim = ComputeAimPoint(rig.Root.transform.position, 0f, 0f, 20f);
		rig.Target = CreateTarget(true, "FacingFreezeTarget");
		rig.Target.transform.position = aim;
		SetTarget(rig.Selector, rig.Target, aim);
		rig.Hands.SetPoseModeWanted(WeaponPoseMode.Aiming, true);
		yield return new WaitForSeconds(1.8f);

		ReferenceSnapshot reference = CaptureReference(rig);
		CaptureRow(
			rig,
			"T8",
			"T8_Freeze_before",
			"Freeze",
			"Stand",
			"Idle",
			"engageable",
			true,
			IsEngageable(rig.Selector),
			HasAimPoint(rig.Selector),
			0f,
			0f,
			20f,
			aim,
			reference,
			"freeze-before");
		Assert.That(Mathf.Abs(rig.Aiming.DesiredAimYawDegrees), Is.LessThan(10f),
			"sanity: baseline desired aim should be near forward");

		MakeTargetNonEngageable(rig.Target);
		yield return new WaitForSeconds(1.2f);
		CaptureRow(
			rig,
			"T8",
			"T8_Freeze_stale_aimpoint",
			"Freeze",
			"Stand",
			"Idle",
			"nonengageable-stale-aimpoint",
			false,
			IsEngageable(rig.Selector),
			HasAimPoint(rig.Selector),
			0f,
			0f,
			20f,
			aim,
			reference,
			"freeze-stale-aimpoint");
		AssertWeaponHoldsAim(rig, aim, "stale aim point");
		Assert.That(Mathf.Abs(rig.Aiming.DesiredAimYawDegrees), Is.LessThan(10f),
			"stale aim point must not solve toward world zero");

		SetPrivateField(rig.Selector, "m_HasSelectedAimPoint", false);
		yield return new WaitForSeconds(1.2f);
		CaptureRow(
			rig,
			"T8",
			"T8_Freeze_lost_aimpoint",
			"Freeze",
			"Stand",
			"Idle",
			"selected-no-aim",
			false,
			IsEngageable(rig.Selector),
			HasAimPoint(rig.Selector),
			0f,
			0f,
			20f,
			aim,
			reference,
			"freeze-lost-aimpoint");
		AssertWeaponHoldsAim(rig, aim, "lost aim point");
		Assert.That(Mathf.Abs(rig.Aiming.DesiredAimYawDegrees), Is.LessThan(10f),
			"lost aim point must not solve toward world zero");

		Vector3 movedAim = ComputeAimPoint(rig.Root.transform.position, 45f, 0f, 20f);
		rig.Target.transform.position = movedAim;
		yield return new WaitForSeconds(1.2f);
		CaptureRow(
			rig,
			"T8",
			"T8_Freeze_moved_target",
			"Freeze",
			"Stand",
			"Idle",
			"selected-no-aim-moved-target",
			false,
			IsEngageable(rig.Selector),
			HasAimPoint(rig.Selector),
			45f,
			0f,
			20f,
			movedAim,
			reference,
			"freeze-moved-target");
		AssertWeaponHoldsAim(rig, aim, "moved target: last valid point");
		float movedError = GetBarrelYawError(rig, movedAim);
		Assert.That(Mathf.Abs(movedError), Is.GreaterThan(30f),
			"weapon followed the moved target instead of freezing");
		Assert.That(Mathf.Abs(rig.Aiming.DesiredAimYawDegrees), Is.LessThan(10f),
			"moved target must not change the frozen aim yaw");

		UnityEngine.Object.Destroy(rig.Root);
		UnityEngine.Object.Destroy(rig.Target);
		yield return null;
	}

	private static void AssertWeaponHoldsAim(Rig rig, Vector3 aimPoint, string label)
	{
		Assert.That(rig.Aiming.DebugWeaponVisualAimActive, Is.True,
			label + ": weapon visual aim is not active");
		float yawError = GetBarrelYawError(rig, aimPoint);
		Assert.That(Mathf.Abs(yawError), Is.LessThan(8f),
			label + ": barrel does not hold last valid aim, yaw error=" + yawError.ToString("F1", s_Invariant));
	}

	private static float GetBarrelYawError(Rig rig, Vector3 aimPoint)
	{
		Transform barrel = FindBone(rig, "Barrel");
		if (barrel == null)
			return 0f;
		Vector3 to = aimPoint - barrel.position;
		to.y = 0f;
		Vector3 fwd = barrel.forward;
		fwd.y = 0f;
		if (to.sqrMagnitude < 1e-6f || fwd.sqrMagnitude < 1e-6f)
			return 0f;
		return Vector3.SignedAngle(fwd.normalized, to.normalized, Vector3.up);
	}

	private IEnumerator RunCrouchMatrix()
	{
		var groups = new[]
		{
			new PoseGroup { Name = "Aiming_Crouch", ManualMode = WeaponPoseMode.Aiming, TargetState = "engageable", Distance = 30f, TargetAlive = true },
			new PoseGroup { Name = "HipFire_Crouch", ManualMode = WeaponPoseMode.HipFire, TargetState = "engageable", Distance = 3.2f, TargetAlive = true }
		};

		var directions = new[]
		{
			new Vector2(-90f, 0f), new Vector2(-45f, 0f),
			new Vector2(0f, 25f), new Vector2(45f, 25f),
			new Vector2(45f, 0f), new Vector2(90f, 0f)
		};

		for (int g = 0; g < groups.Length; g++)
		{
			PoseGroup group = groups[g];
			Rig rig = SpawnArmed(Vector3.zero, Quaternion.identity);
			yield return null;
			yield return null;
			ForceNearPresentation(rig.Root);
			DisableFireForDiagnostics(rig.Root);
			rig.Stance.RequestCrouch();
			yield return WaitUntil(
				() => rig.Stance.CurrentStance == LocomotionStance.Crouch,
				"crouch " + group.Name,
				3f);

			Vector3 home = ComputeAimPoint(rig.Root.transform.position, 0f, 0f, group.Distance);
			rig.Target = CreateTarget(group.TargetAlive, "FacingCrouchTarget_" + group.Name);
			rig.Target.transform.position = home;
			SetTarget(rig.Selector, rig.Target, home);
			ApplyPose(rig, group);
			yield return new WaitForSeconds(1.6f);

			ReferenceSnapshot reference = CaptureReference(rig);
			CaptureRow(
				rig,
				"T5",
				"T5_" + group.Name + "_0_0",
				group.Name,
				"Crouch",
				"Idle",
				group.TargetState,
				group.TargetAlive,
				IsEngageable(rig.Selector),
				HasAimPoint(rig.Selector),
				0f,
				0f,
				group.Distance,
				home,
				reference,
				"crouch-reference");

			for (int i = 0; i < directions.Length; i++)
			{
				Vector3 aim = ComputeAimPoint(rig.Root.transform.position, directions[i].x, directions[i].y, group.Distance);
				rig.Target.transform.position = aim;
				SetTarget(rig.Selector, rig.Target, aim);
				yield return new WaitForSeconds(k_LargeAngleSettleSeconds);
				CaptureRow(
					rig,
					"T5",
					"T5_" + group.Name + "_d" + FloatTag(directions[i].x) + "_" + FloatTag(directions[i].y),
					group.Name,
					"Crouch",
					"Idle",
					group.TargetState,
					group.TargetAlive,
					IsEngageable(rig.Selector),
					HasAimPoint(rig.Selector),
					directions[i].x,
					directions[i].y,
					group.Distance,
					aim,
					reference,
					"crouch-direction");
				yield return ReturnToHome(rig, group);
			}

			UnityEngine.Object.Destroy(rig.Root);
			UnityEngine.Object.Destroy(rig.Target);
			yield return null;
		}
	}

	private IEnumerator RunLostAimPointProbe()
	{
		Rig rig = SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;
		ForceNearPresentation(rig.Root);
		DisableFireForDiagnostics(rig.Root);
		rig.Stance.ForceStanding();
		yield return new WaitForSeconds(0.3f);

		Vector3 aim = ComputeAimPoint(rig.Root.transform.position, 0f, 0f, 20f);
		rig.Target = CreateTarget(true, "FacingLostAimTarget");
		rig.Target.transform.position = aim;
		SetTarget(rig.Selector, rig.Target, aim);
		rig.Hands.SetPoseModeWanted(WeaponPoseMode.Aiming, true);
		yield return new WaitForSeconds(1.8f);

		ReferenceSnapshot reference = CaptureReference(rig);
		CaptureRow(
			rig,
			"T5",
			"T5_LostAimPoint_before",
			"LostAimPoint",
			"Stand",
			"Idle",
			"engageable",
			true,
			IsEngageable(rig.Selector),
			HasAimPoint(rig.Selector),
			0f,
			0f,
			20f,
			aim,
			reference,
			"lost-aim-before");

		MakeTargetNonEngageable(rig.Target);
		SetPrivateField(rig.Selector, "m_HasSelectedAimPoint", false);
		yield return new WaitForSeconds(1.5f);
		CaptureRow(
			rig,
			"T5",
			"T5_LostAimPoint_static",
			"LostAimPoint",
			"Stand",
			"Idle",
			"selected-no-aim",
			false,
			IsEngageable(rig.Selector),
			HasAimPoint(rig.Selector),
			0f,
			0f,
			20f,
			aim,
			reference,
			"lost-aim-static");

		Vector3 movedAim = ComputeAimPoint(rig.Root.transform.position, 45f, 0f, 20f);
		rig.Target.transform.position = movedAim;
		yield return new WaitForSeconds(1.5f);
		CaptureRow(
			rig,
			"T5",
			"T5_LostAimPoint_moved",
			"LostAimPoint",
			"Stand",
			"Idle",
			"selected-no-aim",
			false,
			IsEngageable(rig.Selector),
			HasAimPoint(rig.Selector),
			45f,
			0f,
			20f,
			movedAim,
			reference,
			"lost-aim-moved");

		UnityEngine.Object.Destroy(rig.Root);
		UnityEngine.Object.Destroy(rig.Target);
		yield return null;
	}

	private IEnumerator RunLiveEnemyProbe()
	{
		Rig rig = SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;
		ForceNearPresentation(rig.Root);
		DisableFireForDiagnostics(rig.Root);
		rig.Stance.ForceStanding();

		GameObject enemy = SpawnEnemy(new Vector3(0f, 0f, 20f), Quaternion.identity);
		Vector3 aim = enemy.transform.position + Vector3.up * 1.2f;
		float timeout = 6f;
		float elapsed = 0f;
		while (elapsed < timeout && (rig.Selector.SelectedTarget == null || !IsEngageable(rig.Selector)))
		{
			yield return new WaitForSeconds(0.2f);
			elapsed += 0.2f;
		}

		yield return new WaitForSeconds(1.5f);
		ReferenceSnapshot reference = CaptureReference(rig);
		Vector3 liveAim = IsEngageable(rig.Selector)
			? rig.Selector.GetEngageableAimPointWorld()
			: aim;
		CaptureRow(
			rig,
			"T5",
			"T5_LiveEnemy",
			"LiveEnemy",
			"Stand",
			"Idle",
			rig.Selector.SelectedTarget != null ? "liveEnemy" : "liveEnemyNotSelected",
			true,
			IsEngageable(rig.Selector),
			HasAimPoint(rig.Selector),
			0f,
			0f,
			20f,
			liveAim,
			reference,
			"live-enemy");

		UnityEngine.Object.Destroy(rig.Root);
		UnityEngine.Object.Destroy(enemy);
		yield return null;
	}

	private IEnumerator RunReloadProbe()
	{
		Rig rig = SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;
		ForceNearPresentation(rig.Root);
		rig.Stance.ForceStanding();

		Vector3 aim = ComputeAimPoint(rig.Root.transform.position, 0f, 0f, 30f);
		rig.Target = CreateTarget(true, "FacingReloadTarget");
		rig.Target.transform.position = aim;
		SetTarget(rig.Selector, rig.Target, aim);
		rig.Hands.SetPoseModeWanted(WeaponPoseMode.Aiming, true);
		yield return new WaitForSeconds(1.8f);

		ReferenceSnapshot reference = CaptureReference(rig);
		CaptureRow(
			rig,
			"T5",
			"T5_Reload_before",
			"Reload",
			"Stand",
			"Idle",
			"engageable",
			true,
			IsEngageable(rig.Selector),
			HasAimPoint(rig.Selector),
			0f,
			0f,
			30f,
			aim,
			reference,
			"reload-before");

		if (rig.Reload != null && rig.Reload.TryStartReload())
		{
			yield return new WaitForSeconds(0.35f);
			CaptureRow(
				rig,
				"T5",
				"T5_Reload_busy",
				"Reload",
				"Stand",
				"Idle",
				"engageable",
				true,
				IsEngageable(rig.Selector),
				HasAimPoint(rig.Selector),
				0f,
				0f,
				30f,
				aim,
				reference,
				"reload-busy");
		}

		UnityEngine.Object.Destroy(rig.Root);
		UnityEngine.Object.Destroy(rig.Target);
		yield return null;
	}

	private IEnumerator RunProneProbe()
	{
		Rig rig = SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		yield return null;
		ForceNearPresentation(rig.Root);
		DisableFireForDiagnostics(rig.Root);
		rig.Stance.ForceStanding();
		yield return new WaitForSeconds(0.4f);

		bool proneFeature = LocomotionProneFeature.Enabled;
		if (proneFeature)
		{
			rig.Stance.RequestProne();
			float elapsed = 0f;
			while (elapsed < 8f && rig.Stance.CurrentStance != LocomotionStance.Prone)
			{
				yield return new WaitForSeconds(0.1f);
				elapsed += 0.1f;
			}
		}

		Vector3 aim = ComputeAimPoint(rig.Root.transform.position, 0f, 0f, 20f);
		rig.Target = CreateTarget(true, "FacingProneTarget");
		rig.Target.transform.position = aim;
		SetTarget(rig.Selector, rig.Target, aim);
		rig.Hands.SetPoseModeWanted(WeaponPoseMode.Aiming, true);
		yield return new WaitForSeconds(1.8f);

		ReferenceSnapshot reference = CaptureReference(rig);
		CaptureRow(
			rig,
			"T5",
			"T5_Prone",
			"Prone",
			rig.Stance.CurrentStance.ToString(),
			"Idle",
			"engageable",
			true,
			IsEngageable(rig.Selector),
			HasAimPoint(rig.Selector),
			0f,
			0f,
			20f,
			aim,
			reference,
			"prone feature=" + proneFeature + " actualStance=" + rig.Stance.CurrentStance);

		UnityEngine.Object.Destroy(rig.Root);
		UnityEngine.Object.Destroy(rig.Target);
		yield return null;
	}

	private Rig SpawnArmed(Vector3 position, Quaternion rotation)
	{
		GameObject go = UnityEngine.Object.Instantiate(m_ArmedTemplate, position, rotation);
		go.name = "FacingBoneAuditUnit";
		m_Spawned.Add(go);
		go.SetActive(true);
		ConfigureLikeSpawner(go, UnitTeamId.Player, BuildStarterBasedLoadout(m_ArmedTemplate));

		return new Rig
		{
			Root = go,
			Animator = go.GetComponentInChildren<Animator>(true),
			Selector = go.GetComponentInChildren<TargetSelector>(true),
			Hands = go.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true),
			Aiming = go.GetComponentInChildren<UnitWeaponAiming>(true),
			Spine = go.GetComponentInChildren<UnitSpineHorizontalAim>(true),
			Equipment = go.GetComponentInChildren<UnitEquipment>(true),
			Driver = go.GetComponentInChildren<UnitNavLocomotionDriver>(true),
			Stance = go.GetComponentInChildren<UnitAnimatorStance>(true),
			Reload = go.GetComponentInChildren<UnitWeaponReloadController>(true)
		};
	}

	private GameObject CreateTarget(bool alive, string name)
	{
		GameObject target = GameObject.CreatePrimitive(PrimitiveType.Capsule);
		target.name = name;
		target.transform.localScale = new Vector3(0.6f, 0.9f, 0.6f);
		m_Spawned.Add(target);

		Collider collider = target.GetComponent<Collider>();
		if (collider != null)
			collider.enabled = false;

		if (!alive)
			MakeTargetNonEngageable(target);
		return target;
	}

	private static void MakeTargetNonEngageable(GameObject _target)
	{
		DamageableTarget damageable = _target.GetComponent<DamageableTarget>();
		if (damageable == null)
			damageable = _target.AddComponent<DamageableTarget>();
		damageable.SetMaxHealth(1f);
		damageable.ApplyDamage(1f, _target.transform.position, Vector3.up, Vector3.forward, null);
	}

	private void ApplyPose(Rig rig, PoseGroup group)
	{
		if (group.UsePeaceful)
		{
			rig.Hands.SetPeacefulCarryPose(WeaponPoseState.NotReady);
			return;
		}

		if (group.UseObservation)
		{
			rig.Hands.SetObservationWanted(true);
			return;
		}

		if (group.ManualMode.HasValue)
			rig.Hands.SetPoseModeWanted(group.ManualMode.Value, true);
	}

	private IEnumerator ReturnToHome(Rig rig, PoseGroup group)
	{
		if (rig.Target == null || group.TargetState == "none")
			yield break;

		Vector3 home = ComputeAimPoint(rig.Root.transform.position, 0f, 0f, group.Distance);
		rig.Target.transform.position = home;
		SetTarget(rig.Selector, rig.Target, home);
		yield return new WaitForSeconds(1.1f);
	}

	private void CaptureRow(
		Rig rig,
		string tier,
		string caseId,
		string poseGroup,
		string stance,
		string motion,
		string targetState,
		bool targetAlive,
		bool engageable,
		bool hasAimPoint,
		float bearing,
		float elevation,
		float distance,
		Vector3 aimPoint,
		ReferenceSnapshot reference,
		string note)
	{
		if (s_Writer == null)
			EnsureWriter();
		if (rig == null || rig.Root == null)
			return;

		Transform root = rig.Root.transform;
		float rootYaw = root.eulerAngles.y;
		float targetYaw = float.NaN;
		if (aimPoint.sqrMagnitude > 0.0001f)
		{
			Vector3 to = aimPoint - root.position;
			to.y = 0f;
			if (to.sqrMagnitude > 0.0001f)
				targetYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
		}

		float rootToTarget = (float.IsNaN(targetYaw))
			? 0f
			: Mathf.DeltaAngle(rootYaw, targetYaw);

		Animator animator = rig.Animator;
		float aimPitch = animator != null ? animator.GetFloat("AimPitch") : 0f;
		float aimTorsoPitch = animator != null ? animator.GetFloat("AimTorsoPitch") : 0f;
		int aimLayerIndex = animator != null ? animator.GetLayerIndex("Aim_Point_U90-D90") : -1;
		int torsoLayerIndex = animator != null ? animator.GetLayerIndex("AimPitchTorso") : -1;
		float aimLayerWeight = aimLayerIndex >= 0 ? animator.GetLayerWeight(aimLayerIndex) : 0f;
		float torsoLayerWeight = torsoLayerIndex >= 0 ? animator.GetLayerWeight(torsoLayerIndex) : 0f;

		float barrelYawError = float.NaN;
		float barrelPitchError = float.NaN;
		Transform barrel = FindBone(rig, "Barrel");
		if (barrel != null && aimPoint.sqrMagnitude > 0.0001f)
		{
			Vector3 to = aimPoint - barrel.position;
			Vector3 barrelFwd = barrel.forward;
			if (to.sqrMagnitude > 0.0001f && barrelFwd.sqrMagnitude > 0.0001f)
			{
				Vector3 toXZ = to;
				toXZ.y = 0f;
				Vector3 fwdXZ = barrelFwd;
				fwdXZ.y = 0f;
				if (toXZ.sqrMagnitude > 0.0001f && fwdXZ.sqrMagnitude > 0.0001f)
					barrelYawError = Vector3.SignedAngle(
						fwdXZ.normalized,
						toXZ.normalized,
						Vector3.up);
				float toHoriz = Mathf.Sqrt(to.x * to.x + to.z * to.z);
				float fwdHoriz = Mathf.Sqrt(barrelFwd.x * barrelFwd.x + barrelFwd.z * barrelFwd.z);
				float targetPitch = Mathf.Atan2(to.y, Mathf.Max(0.0001f, toHoriz)) * Mathf.Rad2Deg;
				float barrelPitch = Mathf.Atan2(barrelFwd.y, Mathf.Max(0.0001f, fwdHoriz)) * Mathf.Rad2Deg;
				barrelPitchError = barrelPitch - targetPitch;
			}
		}

		var values = new List<string>(160)
		{
			s_RunId,
			caseId,
			tier,
			poseGroup,
			rig.Hands != null ? rig.Hands.EffectivePoseState.ToString() : "null",
			stance,
			motion,
			targetState,
			Bool(targetAlive),
			Bool(engageable),
			Bool(hasAimPoint),
			F(bearing),
			F(elevation),
			F(distance),
			F(rootYaw),
			F(targetYaw),
			F(rootToTarget),
			F(rig.Spine != null ? rig.Spine.BodyToTargetYawDegrees : 0f),
			rig.Spine != null ? Sanitize(rig.Spine.FormatFacingDebugLine()) : "",
			rig.Driver != null ? Sanitize(rig.Driver.DebugFacingMode) : "",
			rig.Driver != null ? Sanitize(rig.Driver.DebugFacingDetail) : "",
			rig.Hands != null ? rig.Hands.CurrentPoseDecisionReason.ToString() : "",
			rig.Hands != null ? rig.Hands.CurrentEngagementPhase.ToString() : "",
			rig.Hands != null ? Bool(rig.Hands.IsObservationActive) : "",
			rig.Spine != null ? Bool(rig.Spine.IsActive) : "",
			F(rig.Spine != null ? rig.Spine.CurrentAbsorbedYawDegrees : 0f),
			F(rig.Spine != null ? rig.Spine.CurrentAbsorbedPitchDegrees : 0f),
			rig.Spine != null ? Bool(rig.Spine.WantsRootRecenter) : "",
			rig.Spine != null ? Bool(rig.Spine.IsSaturated) : "",
			rig.Spine != null ? Bool(rig.Spine.CombatAimPitchActive) : "",
			F(rig.Spine != null ? rig.Spine.CombatAimPitchTargetDegrees : 0f),
			rig.Aiming != null ? Bool(GetPrivateBool(rig.Aiming, "m_DebugCombatAimActive")) : "",
			F(rig.Aiming != null ? rig.Aiming.DesiredAimYawDegrees : 0f),
			F(rig.Aiming != null ? rig.Aiming.DesiredAimPitchDegrees : 0f),
			F(aimPitch),
			F(aimTorsoPitch),
			F(torsoLayerWeight),
			F(aimLayerWeight),
			F(rig.Aiming != null ? rig.Aiming.AimTorsoLayerWeight : 0f),
			F(rig.Aiming != null ? rig.Aiming.AimTrimYawDegrees : 0f),
			F(rig.Aiming != null ? rig.Aiming.AimTrimPitchDegrees : 0f),
			F(rig.Aiming != null ? rig.Aiming.ResidualYawDegrees : 0f),
			F(rig.Aiming != null ? rig.Aiming.ResidualPitchDegrees : 0f),
			F(rig.Aiming != null ? rig.Aiming.AimQuality01 : 0f),
			rig.Aiming != null ? Bool(rig.Aiming.DebugWeaponVisualAimActive) : "",
			F(rig.Aiming != null ? rig.Aiming.DebugWeaponVisualAimAngleDegrees : 0f),
			F(rig.Aiming != null ? rig.Aiming.WeaponAimPitchDegrees : 0f),
			F(barrelYawError),
			F(barrelPitchError),
			Sanitize(note)
		};

		for (int i = 0; i < s_BoneKeys.Length; i++)
		{
			string key = s_BoneKeys[i];
			Transform bone = FindBone(rig, key);
			if (bone == null || reference == null || !reference.Bones.TryGetValue(key, out BoneReference referenceBone))
			{
				for (int c = 0; c < 8; c++)
					values.Add("");
				continue;
			}

			Quaternion localDelta = Quaternion.Inverse(referenceBone.Local) * bone.localRotation;
			Quaternion worldDelta = bone.rotation * Quaternion.Inverse(referenceBone.World);

			AppendLocalDelta(values, localDelta);
			AppendWorldDelta(values, worldDelta);
		}

		s_Writer.WriteLine(string.Join("\t", values));
	}

	private static void AppendLocalDelta(List<string> _values, Quaternion _delta)
	{
		float angle;
		Vector3 axis;
		_delta.ToAngleAxis(out angle, out axis);
		if (angle > 180f)
		{
			angle = 360f - angle;
			axis = -axis;
		}

		Vector3 euler = NormalizeEuler(_delta.eulerAngles);
		_values.Add(F(angle));
		_values.Add(F(euler.x));
		_values.Add(F(euler.y));
		_values.Add(F(euler.z));
	}

	private static void AppendWorldDelta(List<string> _values, Quaternion _delta)
	{
		float angle;
		Vector3 axis;
		_delta.ToAngleAxis(out angle, out axis);
		angle = NormalizeAngle(angle);
		_values.Add(F(angle));
		_values.Add(F(angle * axis.y));
		_values.Add(F(angle * axis.x));
		_values.Add(F(angle * axis.z));
	}

	private static Vector3 NormalizeEuler(Vector3 _euler)
	{
		return new Vector3(
			NormalizeAngle(_euler.x),
			NormalizeAngle(_euler.y),
			NormalizeAngle(_euler.z));
	}

	private static float NormalizeAngle(float _angle)
	{
		while (_angle > 180f)
			_angle -= 360f;
		while (_angle < -180f)
			_angle += 360f;
		return _angle;
	}

	private ReferenceSnapshot CaptureReference(Rig rig)
	{
		var snapshot = new ReferenceSnapshot();
		for (int i = 0; i < s_BoneKeys.Length; i++)
		{
			string key = s_BoneKeys[i];
			Transform bone = FindBone(rig, key);
			if (bone == null)
				continue;
			snapshot.Bones[key] = new BoneReference
			{
				Local = bone.localRotation,
				World = bone.rotation
			};
		}
		return snapshot;
	}

	private static Transform FindBone(Rig rig, string key)
	{
		Animator animator = rig.Animator;
		switch (key)
		{
			case "Hips": return animator != null ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
			case "Spine_01": return animator != null ? animator.GetBoneTransform(HumanBodyBones.Spine) : null;
			case "Spine_02": return animator != null ? animator.GetBoneTransform(HumanBodyBones.Chest) : null;
			case "Spine_03": return animator != null ? animator.GetBoneTransform(HumanBodyBones.UpperChest) : null;
			case "Neck": return animator != null ? animator.GetBoneTransform(HumanBodyBones.Neck) : null;
			case "Head": return animator != null ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
			case "Clavicle_L": return animator != null ? animator.GetBoneTransform(HumanBodyBones.LeftShoulder) : null;
			case "Clavicle_R": return animator != null ? animator.GetBoneTransform(HumanBodyBones.RightShoulder) : null;
			case "Hand_L": return animator != null ? animator.GetBoneTransform(HumanBodyBones.LeftHand) : null;
			case "Hand_R": return animator != null ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
			case "WeaponRoot":
				return rig.Equipment != null ? rig.Equipment.MainWeaponRoot : null;
			case "Barrel":
				EquippedWeapon weapon = rig.Equipment != null ? rig.Equipment.EquippedWeapon : null;
				if (weapon == null)
					return null;
				return weapon.BarrelTransform != null ? weapon.BarrelTransform : weapon.FireOriginTransform;
			default:
				return null;
		}
	}

	private static bool GetPrivateBool(object _target, string _fieldName)
	{
		FieldInfo field = _target.GetType().GetField(
			_fieldName,
			BindingFlags.Instance | BindingFlags.NonPublic);
		return field != null && (bool)field.GetValue(_target);
	}

	private static object GetPrivateObject(object _target, string _fieldName)
	{
		FieldInfo field = _target.GetType().GetField(
			_fieldName,
			BindingFlags.Instance | BindingFlags.NonPublic);
		return field != null ? field.GetValue(_target) : null;
	}

	private static void SetPrivateField(object _target, string _fieldName, object _value)
	{
		FieldInfo field = _target.GetType().GetField(
			_fieldName,
			BindingFlags.Instance | BindingFlags.NonPublic);
		if (field != null)
			field.SetValue(_target, _value);
	}

	private GameObject SpawnEnemy(Vector3 position, Quaternion rotation)
	{
		GameObject go = UnityEngine.Object.Instantiate(m_UnitTemplate, position, rotation);
		go.name = "FacingBoneAuditEnemy";
		m_Spawned.Add(go);
		go.SetActive(true);

		UnitFactionConfigurator configurator = go.GetComponentInChildren<UnitFactionConfigurator>();
		Assert.That(configurator, Is.Not.Null, "no UnitFactionConfigurator on enemy template");
		configurator.Configure(UnitFactionConfigurator.CreateEnemyConfig(new UnitSpawnLoadout()));
		configurator.ApplyConfiguration();
		return go;
	}

	private static bool IsEngageable(TargetSelector _selector)
	{
		return _selector != null && _selector.GetEngageableSelectedTarget() != null;
	}

	private static bool HasAimPoint(TargetSelector _selector)
	{
		return _selector != null && _selector.HasSelectedAimPoint;
	}

	private static Vector3 ComputeAimPoint(Vector3 _origin, float _bearing, float _elevation, float _distance)
	{
		Vector3 direction = Quaternion.Euler(-_elevation, _bearing, 0f) * Vector3.forward;
		return _origin + direction * Mathf.Max(0.1f, _distance);
	}

	private static void SetTarget(TargetSelector _selector, GameObject _target, Vector3 _aimPoint)
	{
		if (_selector == null)
			return;

		_selector.SetSelectedTargetForDiagnostics(
			_target != null ? _target.transform : null,
			_aimPoint);
		_selector.enabled = false;
	}

	private static void DisableFireForDiagnostics(GameObject _root)
	{
		UnitWeaponFireController fire = _root.GetComponentInChildren<UnitWeaponFireController>(true);
		if (fire != null)
			fire.enabled = false;

		UnitWeaponAimProgressController aimProgress =
			_root.GetComponentInChildren<UnitWeaponAimProgressController>(true);
		if (aimProgress != null)
			aimProgress.enabled = false;
	}

	private static IEnumerator WaitUntil(Func<bool> _condition, string _what, float _timeout)
	{
		float elapsed = 0f;
		while (elapsed < _timeout && !_condition())
		{
			yield return null;
			elapsed += Time.deltaTime;
		}
		Assert.That(_condition(), Is.True, "timeout waiting: " + _what);
	}

	private static void ForceNearPresentation(GameObject _root)
	{
		UnitPresentationHub hub = _root.GetComponentInChildren<UnitPresentationHub>(true) ??
		                          UnitPresentationHub.Ensure(_root);
		hub.SetForcePresentation(true);
		hub.SetLodOverride(PresentationLodBand.Near, true);
		hub.RegisterWithScheduler();

		AnimatorHandIk handIk = _root.GetComponentInChildren<AnimatorHandIk>(true);
		if (handIk == null)
			return;

		UnitPresentationHub ikHub = handIk.GetComponent<UnitPresentationHub>() ??
		                            UnitPresentationHub.Ensure(handIk.gameObject);
		ikHub.SetForcePresentation(true);
		ikHub.SetLodOverride(PresentationLodBand.Near, true);
		ikHub.RegisterWithScheduler();
	}

	private static void ConfigureLikeSpawner(GameObject _root, UnitTeamId _team, UnitSpawnLoadout _loadout)
	{
		UnitFactionConfigurator configurator = _root.GetComponentInChildren<UnitFactionConfigurator>();
		Assert.That(configurator, Is.Not.Null, "no UnitFactionConfigurator on unit");
		configurator.Configure(new UnitSpawnConfig(_team, _loadout, true));
		configurator.ApplyConfiguration();
	}

	private static UnitSpawnLoadout BuildStarterBasedLoadout(GameObject _template)
	{
		CharacterInventoryStarterLoadout starter =
			_template.GetComponentInChildren<CharacterInventoryStarterLoadout>(true);
		Assert.That(starter, Is.Not.Null, "template has no starter loadout");

		Type type = starter.GetType();
		BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
		ItemDefinition weapon = type.GetField("m_WeaponItem", flags)?.GetValue(starter) as ItemDefinition;
		ItemDefinition mag = type.GetField("m_MagazineItem", flags)?.GetValue(starter) as ItemDefinition;
		AmmoDefinition ammo = type.GetField("m_AmmoForMagazines", flags)?.GetValue(starter) as AmmoDefinition;
		int spares = 2;
		object spareObj = type.GetField("m_SpareLoadedMagazinesInBag", flags)?.GetValue(starter);
		if (spareObj is int spareCount)
			spares = spareCount;

		ItemDefinition[] bagMags = new ItemDefinition[Mathf.Max(0, spares)];
		for (int i = 0; i < bagMags.Length; i++)
			bagMags[i] = mag;
		return new UnitSpawnLoadout(
			weapon, null, null, bagMags,
			Array.Empty<ItemDefinition>(), ammo, -1, true);
	}

	private static GameObject FindInActiveScene(string _name)
	{
		GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			Transform[] children = roots[i].GetComponentsInChildren<Transform>(true);
			for (int j = 0; j < children.Length; j++)
				if (children[j].name == _name)
					return children[j].gameObject;
		}
		return null;
	}

	private static void EnsureWriter()
	{
		if (s_Writer != null)
			return;

		string directory = Path.GetFullPath(Path.Combine(
			Application.dataPath,
			"..",
			"WorkingFiles",
			"FacingBoneAudit"));
		Directory.CreateDirectory(directory);
		s_RunId = DateTime.Now.ToString("yyyyMMdd_HHmmss");
		s_OutputPath = Path.Combine(directory, "facing_bone_matrix_" + s_RunId + ".tsv");
		s_Writer = new StreamWriter(s_OutputPath, false, new System.Text.UTF8Encoding(false));
		s_Writer.AutoFlush = true;
		s_Writer.WriteLine(BuildHeader());
	}

	private static string BuildHeader()
	{
		var columns = new List<string>
		{
			"runId", "caseId", "tier", "poseGroup", "poseActual", "stance", "motion",
			"targetState", "targetAlive", "engageable", "hasAimPoint", "bearing", "elevation", "distance",
			"rootYaw", "targetYaw", "rootToTarget", "bodyToTarget", "spineDebug",
			"facingMode", "facingDetail", "decisionReason", "engagementPhase", "observation",
			"spineActive", "spineAbsorbYaw", "spineAbsorbPitch", "spineRecenter", "spineSaturated",
			"spineCombatPitch", "spineAimTarget", "aimCombat", "aimDesiredYaw", "aimDesiredPitch",
			"aimPitch", "aimTorsoPitch", "torsoLayerWeight", "aimLayerWeight", "aimTorsoWeight",
			"aimTrimYaw", "aimTrimPitch", "residualYaw", "residualPitch", "aimQuality",
			"weaponVisual", "weaponVisualAngle", "weaponAimPitch", "barrelYawError", "barrelPitchError", "note"
		};

		for (int i = 0; i < s_BoneKeys.Length; i++)
		{
			string key = s_BoneKeys[i];
			columns.Add("b_" + key + "_lAngle");
			columns.Add("b_" + key + "_lX");
			columns.Add("b_" + key + "_lY");
			columns.Add("b_" + key + "_lZ");
			columns.Add("b_" + key + "_wAngle");
			columns.Add("b_" + key + "_wYaw");
			columns.Add("b_" + key + "_wPitch");
			columns.Add("b_" + key + "_wRoll");
		}

		return string.Join("\t", columns);
	}

	private static string F(float _value)
	{
		if (float.IsNaN(_value))
			return "NaN";
		return _value.ToString("F3", s_Invariant);
	}

	private static string Bool(bool _value)
	{
		return _value ? "1" : "0";
	}

	private static string FloatTag(float _value)
	{
		return Mathf.RoundToInt(_value).ToString(s_Invariant);
	}

	private static string Sanitize(string _value)
	{
		if (string.IsNullOrEmpty(_value))
			return "";
		return _value.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
	}

	private static void Log(string _message)
	{
		Debug.Log("[FacingBoneAudit] " + _message + " path=" + s_OutputPath);
	}
}
