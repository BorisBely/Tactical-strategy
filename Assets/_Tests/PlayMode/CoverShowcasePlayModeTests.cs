using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

[Category("Long")]
public sealed class CoverShowcasePlayModeTests
{
	private const string c_ScenePath = "Assets/Scenes/Tests/CoverShowcase.unity";
	private const float c_WaitTimeout = 12f;

	private InputTestFixture m_Input;
	private Keyboard m_Keyboard;
	private Mouse m_Mouse;
	private CoverShowcaseController m_Controller;
	private RtsUnitSelectionManager m_Selection;
	private Camera m_Camera;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		LogAssert.ignoreFailingMessages = true;
		EscapeInputRouter.ClearLayersForTests();
		m_Input = new InputTestFixture();
		m_Input.Setup();
		m_Keyboard = InputSystem.AddDevice<Keyboard>();
		m_Mouse = InputSystem.AddDevice<Mouse>();
		UnitPresentationHub.ResetForTests();
		UnitPerformanceLOD.ResetForTests();
		UnitWeaponCombatTickScheduler.ResetForTests();
		UnitCombatLifecycleScheduler.ResetForTests();
		SceneManager.LoadScene(c_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;
		yield return null;
		m_Controller = Object.FindAnyObjectByType<CoverShowcaseController>();
		Assert.That(m_Controller, Is.Not.Null, "CoverShowcaseController missing in scene");
		m_Selection = Object.FindAnyObjectByType<RtsUnitSelectionManager>();
		Assert.That(m_Selection, Is.Not.Null, "RtsUnitSelectionManager missing in scene");
		m_Camera = Camera.main;
		Assert.That(m_Camera, Is.Not.Null, "Main camera missing in scene");
		for (int i = 0; i < 20 && m_Controller.ResolvedStationCount < 3; i++)
			yield return null;
		Assert.That(m_Controller.ResolvedStationCount, Is.EqualTo(3));
		yield return WaitUntil(AllPeekPosesSettled, "initial fixed peek poses settle", 10f);
	}

	[UnityTest]
	public IEnumerator Boot_ResolvesThreeStations_FixedPeek_OrbitTargets_AndAimingDefault()
	{
		Assert.That(m_Controller.StationCount, Is.EqualTo(3));
		Assert.That(m_Controller.Units.Count, Is.EqualTo(3));
		Assert.That(m_Controller.UnitCount, Is.EqualTo(3));
		Assert.That(m_Controller.ResolvedStationCount, Is.EqualTo(3));
		Assert.That(m_Controller.IsPeekPhase, Is.True);
		Assert.That(m_Controller.PeekMode, Is.EqualTo(CoverPeekMode.Aiming), "Aiming is the default peek mode");
		Assert.That(m_Controller.IsBlindMode, Is.False);
		Assert.That(m_Controller.TargetActive, Is.False);
		Assert.That(m_Controller.TotalShots, Is.Zero);
		Assert.That(m_Controller.DetachedUnitCount, Is.Zero);
		Assert.That(m_Selection.SelectedUnitCount, Is.Zero);

		string[] expectedNumbers = { "1", "2", "3" };
		CoverPeekKind[] expectedPeek = { CoverPeekKind.DirectStanding, CoverPeekKind.SideRight, CoverPeekKind.SideLeft };
		float[] expectedCenterX = { -18f, 0f, 18f };
		float[] expectedHeight = { ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.TallWallHeight, ArenaCoverSpec.TallWallHeight };
		CoverBlindPoseKind[] expectedBlindKind =
		{
			CoverBlindPoseKind.Overhead, CoverBlindPoseKind.SideRight, CoverBlindPoseKind.SideLeft
		};
		for (int i = 0; i < m_Controller.Units.Count; i++)
		{
			CoverShowcaseController.UnitState unit = m_Controller.Units[i];
			string tag = "[" + unit.Spec.Number + "]";
			Assert.That(unit.Spec.Number, Is.EqualTo(expectedNumbers[i]));
			Assert.That(unit.Spec.TargetSliderEnabled, Is.True, tag + ": slider must exist on every station");
			Assert.That(unit.Spec.TargetSliderMinAngleDegrees, Is.EqualTo(0f));
			Assert.That(unit.Spec.TargetSliderMaxAngleDegrees, Is.EqualTo(360f));
			Assert.That(unit.TargetOrbitRadius, Is.EqualTo(8f).Within(0.001f));
			Assert.That(unit.TargetOrbitCenter.x, Is.EqualTo(expectedCenterX[i]).Within(0.01f), tag + ": station center");
			Assert.That(unit.HasSlot, Is.True, tag + ": no slot");
			Assert.That(unit.HasUnit, Is.True, tag + ": no unit");
			Assert.That(unit.Slot.Peek.Kind, Is.EqualTo(expectedPeek[i]), tag + ": PeekKind");
			Assert.That(unit.Slot.ProtectionHeight, Is.EqualTo(expectedHeight[i]).Within(0.01f), tag + ": cover height");
			Assert.That(unit.Slot.Hide.HidePoseId, Is.EqualTo(CoverPoseIds.HideCrouch), tag + ": ordinary crouch hide");
			Assert.That(unit.SupportsBlindPeek, Is.True, tag + ": all stations support a blind pose");
			Assert.That(unit.BlindPoseKind, Is.EqualTo(expectedBlindKind[i]), tag + ": blind pose kind");
			Assert.That(unit.EffectivePeekMode, Is.EqualTo(CoverPeekMode.Aiming), tag + ": default effective mode");
			Assert.That(unit.IsBlindPeek, Is.False, tag + ": default aiming peek");
			Assert.That(unit.FixedPeekEnabled, Is.EqualTo(i > 0), tag + ": fixed edge peek on both tall walls");
			Assert.That(unit.PeekTargetPosition, Is.EqualTo(unit.FixedPeekEnabled ? unit.FixedPeekPosition : unit.Slot.Peek.Position),
				tag + ": fixed PeekTargetPosition");
			Assert.That(PlanarDistance(unit.Root.transform.position, unit.PeekTargetPosition), Is.LessThan(0.15f),
				tag + ": root must start at fixed peek position");
			Assert.That(unit.TargetRoot, Is.Not.Null, tag + ": own target missing");
			Assert.That(PlanarDistance(unit.TargetRoot.transform.position, unit.TargetOrbitCenter),
				Is.EqualTo(8f).Within(0.05f), tag + ": target must start on the 8 m orbit");
			Assert.That(unit.TargetAngleDegrees, Is.EqualTo(0f).Within(0.01f));
			Assert.That(unit.Selector.SelectedTarget, Is.EqualTo(unit.TargetRoot.transform));
			Assert.That(unit.FiringAllowed, Is.False);
			Assert.That(unit.Detached, Is.False);
			if (unit.FixedPeekEnabled)
			{
				int expectedSide = i == 1 ? 1 : -1;
				Assert.That(unit.SpineLean.CurrentLeanLevel, Is.EqualTo(3));
				Assert.That(unit.SpineLean.CurrentLeanSide, Is.EqualTo(expectedSide));
				Assert.That(PlanarDistance(unit.HideTargetPosition, unit.Slot.Hide.Position), Is.EqualTo(0.45f).Within(0.05f),
					tag + ": Hide uses only the small fixed step");
				if (expectedSide > 0)
					Assert.That(unit.HideTargetPosition.x, Is.GreaterThan(unit.TargetOrbitCenter.x + 0.7f),
						"Hide stays near the right corner, not 2 m away");
				else
					Assert.That(unit.HideTargetPosition.x, Is.LessThan(unit.TargetOrbitCenter.x - 0.7f),
						"Hide stays near the left corner, not 2 m away");
			}
			else
			{
				Assert.That(PlanarDistance(unit.HideTargetPosition, unit.Slot.Hide.Position), Is.LessThan(0.01f),
					"station 1 Hide stays at the slot hide position");
			}
		}
		yield return null;
	}

	[UnityTest]
	public IEnumerator ManualPeekHideButtons_NoAutoCycle_AndSmoothTransitions()
	{
		SetAllAngles(90f);
		yield return WaitUntil(AllPeekPosesSettled, "peek settles before manual phase test", 8f);
		yield return new WaitForSeconds(1.5f);
		Assert.That(m_Controller.IsPeekPhase, Is.True, "no automatic Peek/Hide cycle allowed");
		for (int i = 0; i < m_Controller.Units.Count; i++)
			Assert.That(m_Controller.Units[i].IsPeek, Is.True);

		m_Controller.SetPeekPhase(false);
		yield return null;
		bool sawTransition = false;
		for (int i = 0; i < m_Controller.Units.Count; i++)
			if (m_Controller.Units[i].HasCoverTransition)
				sawTransition = true;
		Assert.That(sawTransition, Is.True, "manual Hide button must start the smooth transition");
		Assert.That(m_Controller.IsPeekPhase, Is.False);
		Assert.That(m_Controller.FiringUnitCount, Is.Zero, "firing must stop when Hide is selected");

		yield return WaitUntil(AllHidePosesSettled, "manual Hide settles", 8f);
		for (int i = 0; i < m_Controller.Units.Count; i++)
		{
			CoverShowcaseController.UnitState unit = m_Controller.Units[i];
			string tag = "[" + unit.Spec.Number + "]";
			Assert.That(unit.IsPeek, Is.False, tag);
			Assert.That(unit.IsBlindPeek, Is.False, tag);
			Assert.That(unit.EquippedPose.IsCoverHidden, Is.True, tag);
			Assert.That(unit.EquippedPose.IsCoverOverhead, Is.False, tag);
			Assert.That(unit.ReadyHands.EffectivePoseState, Is.EqualTo(WeaponPoseState.HighReady), tag);
			Assert.That(PlanarDistance(unit.Root.transform.position, unit.HideTargetPosition), Is.LessThan(0.12f), tag);
			Assert.That(unit.FiringAllowed, Is.False, tag);
		}

		yield return new WaitForSeconds(1.2f);
		Assert.That(m_Controller.IsPeekPhase, Is.False, "phase must remain Hide until the Peek button is pressed");
		m_Controller.SetPeekPhase(true);
		yield return WaitUntil(AllPeekPosesSettled, "manual Peek settles", 8f);
		Assert.That(m_Controller.IsPeekPhase, Is.True);
		for (int i = 0; i < m_Controller.Units.Count; i++)
		{
			CoverShowcaseController.UnitState unit = m_Controller.Units[i];
			Assert.That(unit.IsPeek, Is.True, "[" + unit.Spec.Number + "]");
			Assert.That(unit.EquippedPose.IsCoverHidden, Is.False);
			Assert.That(unit.EquippedPose.IsCoverOverhead, Is.False);
			Assert.That(PlanarDistance(unit.Root.transform.position, unit.PeekTargetPosition), Is.LessThan(0.12f));
		}
	}

	[UnityTest]
	public IEnumerator Orbit360_TargetsMove_UnitsStayFixed_Track360_AndRespectLineOfFire()
	{
		var fixedPositions = new Vector3[m_Controller.Units.Count];
		for (int i = 0; i < m_Controller.Units.Count; i++)
			fixedPositions[i] = m_Controller.Units[i].Root.transform.position;
		float[] angles = { 0f, 45f, 90f, 135f, 180f, 225f, 270f, 300f, 315f };
		CoverShowcaseController.UnitState wallUnit = m_Controller.Units[1];

		for (int a = 0; a < angles.Length; a++)
		{
			float angle = angles[a];
			SetAllAngles(angle);
			yield return null;
			yield return null;
			for (int i = 0; i < m_Controller.Units.Count; i++)
			{
				CoverShowcaseController.UnitState unit = m_Controller.Units[i];
				string tag = "[" + unit.Spec.Number + " @ " + angle + "]";
				float rad = angle * Mathf.Deg2Rad;
				Vector3 expectedTarget = unit.TargetOrbitCenter +
				                         new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)) * unit.TargetOrbitRadius;
				Assert.That(PlanarDistance(unit.TargetRoot.transform.position, expectedTarget), Is.LessThan(0.06f),
					tag + ": target orbit position");
				Assert.That(PlanarDistance(unit.Root.transform.position, fixedPositions[i]), Is.LessThan(0.03f),
					tag + ": unit must not move from its fixed Peek position");
				Assert.That(PlanarDistance(unit.Root.transform.position, unit.PeekTargetPosition), Is.LessThan(0.05f),
					tag + ": fixed Peek position changed");
				Vector3 toTarget = unit.TargetRoot.transform.position - unit.Root.transform.position;
				toTarget.y = 0f;
				Assert.That(Vector3.Angle(unit.Root.transform.forward, toTarget), Is.LessThan(3f),
					tag + ": root must track target 360 degrees");
				Assert.That(unit.Detached, Is.False, tag);
				Assert.That(unit.TargetAngleDegrees, Is.EqualTo(angle).Within(0.05f), tag);
			}

			if (angle == 90f)
				for (int i = 0; i < m_Controller.Units.Count; i++)
					Assert.That(m_Controller.Units[i].TargetLineOfFireClear, Is.True,
						"[" + m_Controller.Units[i].Spec.Number + "] side-right target needs clear line");
			if (angle == 300f)
				Assert.That(wallUnit.TargetLineOfFireClear, Is.False,
					"station 2 target in front-left must be blocked by the wall");
			if (angle == 0f)
				Assert.That(wallUnit.TargetLineOfFireClear, Is.True,
					"station 2 fixed right-edge peek with lean sees the front-center target past the wall edge");
			if (angle == 180f)
				for (int i = 0; i < m_Controller.Units.Count; i++)
					Assert.That(m_Controller.Units[i].TargetLineOfFireClear, Is.True,
						"[" + m_Controller.Units[i].Spec.Number + "] rear target is in the open");
		}
	}

	[UnityTest]
	public IEnumerator Aiming_WallUnit_FiresAtFrontCenter_WhenHeadLeansPastRightEdge()
	{
		m_Controller.SetUnitTargetAngle(0, 0f);
		m_Controller.SetUnitTargetAngle(1, 0f);
		yield return WaitUntil(AllPeekPosesSettled, "aiming peek settles at front-center target", 8f);
		CoverShowcaseController.UnitState wall = m_Controller.Units[1];
		yield return WaitUntil(() => m_Controller.IsUnitPoseReadyForFire(1),
			"wall unit front-center pose is ready", 8f);
		Assert.That(wall.TargetLineOfFireClear, Is.True,
			"leaned head sees the front-center target past the right wall edge");
		Assert.That(wall.SpineLean.CurrentLeanLevel, Is.EqualTo(3));
		Assert.That(wall.SpineLean.CurrentLeanSide, Is.EqualTo(1));

		m_Controller.SetTargetActive(true);
		yield return WaitUntil(() => wall.FiringAllowed && wall.Shots > 0,
			"wall unit starts firing at the front-center target", 8f);
		yield return WaitUntil(() => wall.Hits > 0,
			"wall unit hits its front-center target", 14f);
		m_Controller.SetTargetActive(false);
	}

	[UnityTest]
	public IEnumerator EdgePeek_LeansOnlyWhenNeeded()
	{
		m_Controller.SetUnitTargetAngle(0, 0f);
		m_Controller.SetUnitTargetAngle(1, 0f);
		yield return WaitUntil(AllPeekPosesSettled, "edge peek settles at front-center target", 8f);
		CoverShowcaseController.UnitState wall = m_Controller.Units[1];
		Assert.That(wall.CoverLeanNeeded, Is.True);
		Assert.That(wall.CoverEdgePeekVerdict, Is.EqualTo(CoverEdgePeekVerdict.LeanNeeded));
		Assert.That(wall.SpineLean.CurrentLeanLevel, Is.EqualTo(3));
		Assert.That(wall.SpineLean.CurrentLeanSide, Is.EqualTo(1));
		Assert.That(wall.TargetLineOfFireClear, Is.True);

		// Open right side: no lean needed, unit returns upright and still fires.
		m_Controller.SetUnitTargetAngle(1, 90f);
		yield return WaitUntil(() => !wall.CoverLeanNeeded && wall.SpineLean.CurrentLeanLevel == 0 &&
		                            wall.SpineLean.IsLeanSettled,
			"edge peek returns upright for the open side target", 10f);
		yield return WaitUntil(AllPeekPosesSettled, "upright edge peek settles at right target", 8f);
		Assert.That(wall.CoverEdgePeekVerdict, Is.EqualTo(CoverEdgePeekVerdict.Open));
		Assert.That(wall.TargetLineOfFireClear, Is.True);
		Assert.That(m_Controller.IsUnitPoseReadyForFire(1), Is.True);
		int hitsBefore = wall.Hits;
		m_Controller.SetTargetActive(true);
		yield return WaitUntil(() => wall.FiringAllowed && wall.Hits > hitsBefore,
			"wall unit fires upright at the open right target", 14f);
		m_Controller.SetTargetActive(false);

		// Blocked even when leaning: remains upright, no lean and no fire.
		m_Controller.SetUnitTargetAngle(1, 300f);
		yield return WaitUntil(() => !wall.CoverLeanNeeded && wall.SpineLean.CurrentLeanLevel == 0 &&
		                            wall.SpineLean.IsLeanSettled,
			"edge peek stays upright for target blocked even with lean", 10f);
		yield return WaitUntil(AllPeekPosesSettled, "upright edge peek settles at blocked target", 8f);
		Assert.That(wall.CoverEdgePeekVerdict, Is.EqualTo(CoverEdgePeekVerdict.BlockedEvenLeaned));
		Assert.That(wall.TargetLineOfFireClear, Is.False);
		Assert.That(m_Controller.IsUnitPoseReadyForFire(1), Is.False);

		// Front-center again: lean re-enters and fire works.
		m_Controller.SetUnitTargetAngle(1, 0f);
		yield return WaitUntil(() => wall.CoverLeanNeeded && wall.SpineLean.CurrentLeanLevel == 3 &&
		                            wall.SpineLean.CurrentLeanSide == 1 && wall.SpineLean.IsLeanSettled,
			"edge peek leans in again for front-center target", 10f);
		yield return WaitUntil(AllPeekPosesSettled, "leaned edge peek settles again", 8f);
		Assert.That(wall.CoverEdgePeekVerdict, Is.EqualTo(CoverEdgePeekVerdict.LeanNeeded));
		Assert.That(wall.TargetLineOfFireClear, Is.True);
		hitsBefore = wall.Hits;
		m_Controller.SetTargetActive(true);
		yield return WaitUntil(() => wall.FiringAllowed && wall.Hits > hitsBefore,
			"wall unit fires again at the front-center target", 14f);
		m_Controller.SetTargetActive(false);
	}

	[UnityTest]
	public IEnumerator Station3_LeftLean_UsesAimLeft_AndFiresAtFrontCenter()
	{
		SetAllAngles(0f);
		yield return WaitUntil(AllPeekPosesSettled, "station 3 left aim settles at front-center target", 10f);
		CoverShowcaseController.UnitState left = m_Controller.Units[2];
		Assert.That(left.BlindPoseKind, Is.EqualTo(CoverBlindPoseKind.SideLeft));
		Assert.That(left.CoverLeanNeeded, Is.True);
		Assert.That(left.CoverEdgePeekVerdict, Is.EqualTo(CoverEdgePeekVerdict.LeanNeeded));
		Assert.That(left.SpineLean.CurrentLeanLevel, Is.EqualTo(3));
		Assert.That(left.SpineLean.CurrentLeanSide, Is.EqualTo(-1));
		Assert.That(left.IsCoverLeftAim, Is.True);
		Assert.That(left.EquippedPose.IsCoverLeftAim, Is.True);
		Assert.That(left.Animator.GetLayerWeight(left.HideLayerIndex), Is.GreaterThanOrEqualTo(0.99f));
		Assert.That(left.Animator.GetCurrentAnimatorStateInfo(left.HideLayerIndex).IsName(CoverHidePose.LeftAimStateName),
			Is.True, "station 3 left-lean aiming plays AimLeft (WeaponHold_L_Aim) on CoverHide");
		Assert.That(left.Animator.GetLayerWeight(left.HoldLayerIndex), Is.LessThanOrEqualTo(0.05f));
		Assert.That(PlanarDistance(left.Root.transform.position, left.PeekTargetPosition), Is.LessThan(0.12f));
		Assert.That(left.TargetLineOfFireClear, Is.True);
		Assert.That(left.Equipment.IsWeaponHeldInLeftHandForBlindLeft, Is.False, "AimLeft keeps the weapon in Hand_R");
		yield return WaitUntil(() => m_Controller.IsUnitPoseReadyForFire(2), "station 3 AimLeft is fire-ready", 8f);
		Transform aimLeftHand = left.Animator.GetBoneTransform(HumanBodyBones.LeftHand);
		Assert.That(aimLeftHand, Is.Not.Null);
		Assert.That(Vector3.Distance(aimLeftHand.position, left.Equipment.GripLeftHandTarget.position),
			Is.LessThan(0.05f), "AimLeft left hand grips the foregrip target");
		Assert.That(left.Equipment.MainWeaponRoot.parent, Is.SameAs(left.Equipment.RightHandAnchor),
			"AimLeft right hand owns the weapon");
		int hitsBefore = left.Hits;
		WeaponVisualRecoilApplicator aimRecoil = left.Root.GetComponentInChildren<WeaponVisualRecoilApplicator>(true);
		Assert.That(aimRecoil, Is.Not.Null, "showcase unit has a visual recoil applicator");
		m_Controller.SetTargetActive(true);
		yield return WaitUntil(() => left.FiringAllowed && left.Hits > hitsBefore,
			"station 3 fires and hits the front-center target in AimLeft", 16f);
		yield return WaitUntil(() => aimRecoil.AppliedThisFrame &&
		                            aimRecoil.LastAppliedHand == left.Equipment.RightHandAnchor,
			"AimLeft recoil is applied to the right weapon hand", 8f);
		m_Controller.SetTargetActive(false);

		// Open left side (270 deg): no lean needed -> ordinary upright Aiming.
		m_Controller.SetUnitTargetAngle(2, 270f);
		yield return WaitUntil(() => !left.CoverLeanNeeded && !left.HasCoverTransition && !left.IsCoverLeftAim,
			"station 3 returns upright for the open left target", 10f);
		yield return WaitUntil(AllPeekPosesSettled, "station 3 upright aiming settles at open left target", 8f);
		Assert.That(left.CoverEdgePeekVerdict, Is.EqualTo(CoverEdgePeekVerdict.Open));
		Assert.That(left.SpineLean.CurrentLeanLevel, Is.Zero);
		Assert.That(left.EquippedPose.IsCoverLeftAim, Is.False);
		Assert.That(left.Animator.GetLayerWeight(left.HideLayerIndex), Is.LessThan(0.01f));
		Assert.That(left.Animator.GetLayerWeight(left.HoldLayerIndex), Is.GreaterThan(0.95f));
		Assert.That(left.Animator.GetCurrentAnimatorStateInfo(left.HoldLayerIndex).IsName(UnitEquippedWeaponPose.AimingStateName),
			Is.True);
		Assert.That(left.TargetLineOfFireClear, Is.True);
		yield return WaitUntil(() => m_Controller.IsUnitPoseReadyForFire(2), "station 3 upright aiming is fire-ready", 8f);
		hitsBefore = left.Hits;
		m_Controller.SetTargetActive(true);
		yield return WaitUntil(() => left.FiringAllowed && left.Hits > hitsBefore,
			"station 3 hits the open left target upright", 16f);
		m_Controller.SetTargetActive(false);

		// Open right side (90 deg): upright Aiming with a clear line.
		m_Controller.SetUnitTargetAngle(2, 90f);
		yield return WaitUntil(() => !left.CoverLeanNeeded && !left.HasCoverTransition && left.TargetLineOfFireClear,
			"station 3 stays upright for the open right target", 10f);
		yield return WaitUntil(AllPeekPosesSettled, "station 3 upright aiming settles at open right target", 8f);
		Assert.That(left.CoverEdgePeekVerdict, Is.EqualTo(CoverEdgePeekVerdict.Open));
		Assert.That(left.SpineLean.CurrentLeanLevel, Is.Zero);
		Assert.That(left.IsCoverLeftAim, Is.False);
		Assert.That(m_Controller.IsUnitPoseReadyForFire(2), Is.True);

		// Front-center again: AimLeft and left lean return.
		m_Controller.SetUnitTargetAngle(2, 0f);
		yield return WaitUntil(() => left.CoverLeanNeeded && left.IsCoverLeftAim && !left.HasCoverTransition,
			"station 3 AimLeft returns for the front-center target", 10f);
		yield return WaitUntil(AllPeekPosesSettled, "station 3 AimLeft settles again", 8f);
		Assert.That(left.SpineLean.CurrentLeanLevel, Is.EqualTo(3));
		Assert.That(left.SpineLean.CurrentLeanSide, Is.EqualTo(-1));
		Assert.That(left.Animator.GetCurrentAnimatorStateInfo(left.HideLayerIndex).IsName(CoverHidePose.LeftAimStateName),
			Is.True);
		Assert.That(m_Controller.IsUnitPoseReadyForFire(2), Is.True);
	}

	[UnityTest]
	public IEnumerator BlindMode_Station3_BlindLeft_SwapsHands_Fires_AndRestoresOnFallbackOrDisable()
	{
		SetAllAngles(0f);
		yield return WaitUntil(AllPeekPosesSettled, "station 3 aiming settles before BlindLeft test", 10f);
		CoverShowcaseController.UnitState left = m_Controller.Units[2];
		m_Controller.SetPeekMode(CoverPeekMode.Blind);
		yield return WaitUntil(AllPeekPosesSettled, "station 3 BlindLeft settles", 10f);
		yield return WaitUntil(() => m_Controller.IsUnitPoseReadyForFire(2), "station 3 BlindLeft is fire-ready", 8f);
		Assert.That(left.IsBlindPeek, Is.True);
		Assert.That(left.EffectivePeekMode, Is.EqualTo(CoverPeekMode.Blind));
		Assert.That(left.BlindPoseKind, Is.EqualTo(CoverBlindPoseKind.SideLeft));
		Assert.That(left.EquippedPose.IsCoverOverhead, Is.True);
		Assert.That(left.EquippedPose.IsCoverBlindLeft, Is.True);
		Assert.That(left.EquippedPose.IsCoverHidden, Is.False);
		Assert.That(left.Animator.GetLayerWeight(left.HideLayerIndex), Is.GreaterThanOrEqualTo(0.99f));
		Assert.That(left.Animator.GetCurrentAnimatorStateInfo(left.HideLayerIndex).IsName(CoverHidePose.BlindLeftStateName),
			Is.True, "station 3 blind left plays mirrored BlindLeft on CoverHide");
		Assert.That(left.Animator.GetLayerWeight(left.ArmsLayerIndex), Is.LessThan(0.01f));
		Assert.That(left.Animator.GetLayerWeight(left.HoldLayerIndex), Is.LessThan(0.05f));
		Assert.That(left.Stance.CurrentStance, Is.EqualTo(LocomotionStance.Standing));
		Assert.That(left.SpineLean.CurrentLeanLevel, Is.Zero, "BlindLeft stands without spine lean");
		Assert.That(PlanarDistance(left.Root.transform.position, left.BlindLeftPosition), Is.LessThan(0.12f),
			"BlindLeft stands at its mirrored inset/back blind point");
		Assert.That(PlanarDistance(left.BlindLeftPosition, left.PeekTargetPosition), Is.GreaterThan(0.25f));
		Assert.That(left.TargetLineOfFireClear, Is.True, "BlindLeft muzzle clears the left wall edge at front target");
		Assert.That(left.Equipment.IsWeaponHeldInLeftHandForBlindLeft, Is.True, "BlindLeft moves the weapon to Hand_L");
		Assert.That(left.Equipment.MainWeaponRoot.parent, Is.SameAs(left.Equipment.LeftHandAnchor));
		Assert.That(Vector3.Distance(left.Equipment.MainWeaponRoot.localScale, CoverHidePose.BlindLeftWeaponLocalScale),
			Is.LessThan(0.001f), "BlindLeft mirrors the weapon geometry on local X");
		Assert.That(Quaternion.Angle(left.Equipment.MainWeaponRoot.localRotation, CoverHidePose.BlindLeftWeaponLocalRotation),
			Is.LessThan(0.5f), "BlindLeft uses the mirrored hand-local weapon rotation");
		Assert.That(left.HandIk.CurrentMode, Is.EqualTo(HandIkMode.Hold));
		Assert.That(left.HandIk.RightIkIntent, Is.EqualTo(HandIkIntent.WeaponHold));
		Assert.That(left.HandIk.CurrentLeftIkWeight, Is.LessThanOrEqualTo(0.02f), "left hand is animation-driven in BlindLeft");
		Assert.That(left.HandIk.CurrentRightIkWeight, Is.GreaterThanOrEqualTo(0.85f), "right hand grips the weapon through IK");
		Transform blindRightHand = left.Animator.GetBoneTransform(HumanBodyBones.RightHand);
		Assert.That(blindRightHand, Is.Not.Null);
		Assert.That(Vector3.Distance(blindRightHand.position, left.Equipment.GripLeftHandTarget.position),
			Is.LessThan(0.05f), "BlindLeft right hand grips the foregrip target");
		int visible = CountVisibleBodySamples(left);
		Assert.That(visible, Is.LessThanOrEqualTo(18),
			"BlindLeft exposes only arm/weapon samples (head/torso/hips stay hidden behind the wall)");
		yield return WaitUntil(() => BlindBarrelErrorDegrees(left) <= 2f, "BlindLeft barrel points at the target", 4f);
		int hitsBefore = left.Hits;
		WeaponVisualRecoilApplicator blindRecoil = left.Root.GetComponentInChildren<WeaponVisualRecoilApplicator>(true);
		WeaponArmRecoilLight blindArmRecoil = left.Root.GetComponentInChildren<WeaponArmRecoilLight>(true);
		Assert.That(blindRecoil, Is.Not.Null);
		Assert.That(blindArmRecoil, Is.Not.Null);
		m_Controller.SetTargetActive(true);
		yield return WaitUntil(() => left.FiringAllowed && left.Hits > hitsBefore,
			"station 3 BlindLeft fires and hits the front-center target", 16f);
		yield return WaitUntil(() => blindRecoil.AppliedThisFrame &&
		                            blindRecoil.LastAppliedHand == left.Equipment.LeftHandAnchor,
			"BlindLeft recoil is applied to the left weapon hand, not the support Hand_R", 8f);
		yield return WaitUntil(() => blindArmRecoil.AppliedThisFrame && blindArmRecoil.LastAppliedLeftArm,
			"BlindLeft arm recoil kicks the left weapon arm", 8f);
		Assert.That(left.Equipment.MainWeaponRoot.parent, Is.SameAs(left.Equipment.LeftHandAnchor),
			"weapon stays in Hand_L while firing in BlindLeft");
		Assert.That(left.HandIk.CurrentRightIkWeight, Is.GreaterThanOrEqualTo(0.8f));
		Assert.That(Vector3.Distance(blindRightHand.position, left.Equipment.GripLeftHandTarget.position),
			Is.LessThan(0.06f), "support right hand keeps following the weapon during recoil");
		m_Controller.SetTargetActive(false);

		// Open side: automatic fallback to Aiming must restore weapon to Hand_R and IK to the left hand.
		m_Controller.SetUnitTargetAngle(2, 90f);
		yield return WaitUntil(() => !left.IsBlindPeek && left.EffectivePeekMode == CoverPeekMode.Aiming &&
		                            !left.HasCoverTransition,
			"station 3 BlindLeft falls back to aiming for the open side target", 10f);
		yield return WaitUntil(AllPeekPosesSettled, "station 3 aiming settles after BlindLeft fallback", 10f);
		Assert.That(left.EquippedPose.IsCoverOverhead, Is.False);
		Assert.That(left.EquippedPose.IsCoverBlindLeft, Is.False);
		Assert.That(left.Equipment.IsWeaponHeldInLeftHandForBlindLeft, Is.False, "fallback restores the right-hand weapon");
		Assert.That(left.Equipment.MainWeaponRoot.parent, Is.SameAs(left.Equipment.RightHandAnchor));
		Assert.That(Vector3.Distance(left.Equipment.MainWeaponRoot.localPosition, Vector3.zero), Is.LessThan(0.005f));
		Assert.That(Quaternion.Angle(left.Equipment.MainWeaponRoot.localRotation, Quaternion.identity), Is.LessThan(0.5f));
		Assert.That(Vector3.Distance(left.Equipment.MainWeaponRoot.localScale, Vector3.one), Is.LessThan(0.005f),
			"fallback restores the original weapon scale");
		Assert.That(left.HandIk.CurrentMode, Is.EqualTo(HandIkMode.Hold));
		Assert.That(left.HandIk.CurrentLeftIkWeight, Is.GreaterThanOrEqualTo(0.85f), "fallback returns IK to the left hand");
		Assert.That(left.HandIk.CurrentRightIkWeight, Is.LessThanOrEqualTo(0.36f),
			"fallback drops the BlindLeft right-hand IK target (normal aiming hold weight is 0.35)");
		Assert.That(m_Controller.IsUnitPoseReadyForFire(2), Is.True);

		// Back behind the wall: returns to BlindLeft with swapped hands again.
		m_Controller.SetUnitTargetAngle(2, 0f);
		yield return WaitUntil(() => left.IsBlindPeek && left.Equipment.IsWeaponHeldInLeftHandForBlindLeft &&
		                            !left.HasCoverTransition,
			"station 3 returns to BlindLeft behind the wall", 10f);
		yield return WaitUntil(AllPeekPosesSettled, "station 3 BlindLeft settles again", 10f);
		Assert.That(left.Animator.GetCurrentAnimatorStateInfo(left.HideLayerIndex).IsName(CoverHidePose.BlindLeftStateName),
			Is.True);
		Assert.That(left.HandIk.CurrentRightIkWeight, Is.GreaterThanOrEqualTo(0.85f));

		// An unexpected restore (or disabling HandIk) must never leave the weapon in Hand_L / IK stuck.
		left.Equipment.EndBlindLeftHandSwap();
		yield return WaitUntil(() => left.Equipment.IsWeaponHeldInLeftHandForBlindLeft && !left.HasCoverTransition,
			"controller re-applies a missing BlindLeft weapon swap", 8f);
		yield return WaitUntil(AllPeekPosesSettled, "station 3 BlindLeft recovers after an unexpected restore", 10f);

		left.HandIk.enabled = false;
		yield return WaitUntil(() => !left.Equipment.IsWeaponHeldInLeftHandForBlindLeft &&
		                            left.Equipment.MainWeaponRoot.parent == left.Equipment.RightHandAnchor &&
		                            !left.IsBlindPeek && left.EquippedPose.IsCoverLeftAim && !left.HasCoverTransition,
			"disabling HandIk restores the weapon to Hand_R and exits BlindLeft", 10f);
		Assert.That(left.Animator.IsInTransition(left.HideLayerIndex), Is.False);
		Assert.That(left.Animator.GetCurrentAnimatorStateInfo(left.HideLayerIndex).IsName(CoverHidePose.LeftAimStateName),
			Is.True, "with HandIk disabled the left-leaning unit falls back to AimLeft, not BlindLeft");
		left.HandIk.enabled = true;
		yield return WaitUntil(() => left.IsBlindPeek && !left.HasCoverTransition &&
		                            left.Equipment.IsWeaponHeldInLeftHandForBlindLeft,
			"station 3 re-enters BlindLeft after HandIk is re-enabled", 10f);
		yield return WaitUntil(AllPeekPosesSettled, "station 3 BlindLeft recovers after HandIk re-enable", 10f);
		Assert.That(left.EquippedPose.IsCoverBlindLeft, Is.True);
		Assert.That(left.HandIk.CurrentRightIkWeight, Is.GreaterThanOrEqualTo(0.85f));
	}

	[UnityTest]
	public IEnumerator TargetActive_AllUnitsHitOwnTargets_AndStopWhenOffOrHidden()
	{
		SetAllAngles(90f);
		yield return WaitUntil(AllPeekPosesSettled, "peek settles for firing test", 8f);
		yield return WaitUntil(() => m_Controller.IsUnitPoseReadyForFire(0) &&
		                              m_Controller.IsUnitPoseReadyForFire(1), "both fire poses ready", 8f);
		m_Controller.SetTargetActive(true);
		yield return WaitUntil(() => m_Controller.FiringUnitCount > 0,
			"peeking units enable fire while targets are ON", 8f);
		yield return WaitUntil(AllUnitsLandedHit, "every unit must land at least one hit on its own target", 16f);
		for (int i = 0; i < m_Controller.Units.Count; i++)
		{
			CoverShowcaseController.UnitState unit = m_Controller.Units[i];
			Assert.That(unit.Hits, Is.GreaterThan(0), "[" + unit.Spec.Number + "] never hit its own target");
			Assert.That(unit.TargetRoot.GetComponent<UnitHealth>() == null || !unit.TargetRoot.GetComponent<UnitHealth>().IsDead,
				Is.True);
		}

		m_Controller.SetTargetActive(false);
		yield return null;
		yield return null;
		Assert.That(m_Controller.FiringUnitCount, Is.Zero);
		int shotsOff = m_Controller.TotalShots;
		yield return new WaitForSeconds(0.4f);
		Assert.That(m_Controller.TotalShots, Is.EqualTo(shotsOff), "units kept shooting with targets OFF");

		m_Controller.SetTargetActive(true);
		yield return WaitUntil(() => m_Controller.FiringUnitCount > 0 && m_Controller.TotalShots > shotsOff,
			"fire resumes when targets are ON", 8f);
		m_Controller.SetPeekPhase(false);
		yield return null;
		yield return null;
		Assert.That(m_Controller.FiringUnitCount, Is.Zero, "firing must stop in Hide");
		int shotsHide = m_Controller.TotalShots;
		yield return new WaitForSeconds(0.5f);
		Assert.That(m_Controller.TotalShots, Is.EqualTo(shotsHide), "units kept shooting in Hide");

		m_Controller.SetTargetActive(false);
		m_Controller.SetPeekPhase(true);
		yield return WaitUntil(AllPeekPosesSettled, "peek restores after firing test", 8f);
	}

	[UnityTest]
	public IEnumerator Hide_FrontConcealed_RearAndSideStayFixedAndTrack()
	{
		SetAllAngles(0f);
		yield return WaitUntil(AllPeekPosesSettled, "peek settles before Hide test", 8f);
		m_Controller.SetPeekPhase(false);
		yield return WaitUntil(AllHidePosesSettled, "hide settles for concealment check", 8f);
		yield return null;
		yield return null;

		for (int i = 0; i < m_Controller.Units.Count; i++)
		{
			CoverShowcaseController.UnitState unit = m_Controller.Units[i];
			string tag = "[" + unit.Spec.Number + "]";
			Assert.That(PlanarDistance(unit.Root.transform.position, unit.HideTargetPosition), Is.LessThan(0.12f), tag);
			Assert.That(unit.FiringAllowed, Is.False, tag);
			int visible = CountVisibleBodySamples(unit);
			Assert.That(visible, Is.Zero, tag + ": front enemy must not see Hide silhouette; visible=" + visible);
		}

		var hidePositions = new Vector3[m_Controller.Units.Count];
		for (int i = 0; i < m_Controller.Units.Count; i++)
			hidePositions[i] = m_Controller.Units[i].Root.transform.position;
		float[] angles = { 90f, 180f, 270f };
		for (int a = 0; a < angles.Length; a++)
		{
			SetAllAngles(angles[a]);
			yield return null;
			yield return null;
			for (int i = 0; i < m_Controller.Units.Count; i++)
			{
				CoverShowcaseController.UnitState unit = m_Controller.Units[i];
				string tag = "[" + unit.Spec.Number + " hide @ " + angles[a] + "]";
				Assert.That(unit.IsPeek, Is.False, tag);
				Assert.That(PlanarDistance(unit.Root.transform.position, hidePositions[i]), Is.LessThan(0.03f),
					tag + ": hidden unit must stay in place instead of fleeing");
				Vector3 toTarget = unit.TargetRoot.transform.position - unit.Root.transform.position;
				toTarget.y = 0f;
				Assert.That(Vector3.Angle(unit.Root.transform.forward, toTarget), Is.LessThan(3f),
					tag + ": hidden unit must still track the target");
				Assert.That(unit.FiringAllowed, Is.False, tag + ": must not fire in Hide");
				Assert.That(unit.Detached, Is.False, tag);
			}
		}
	}

	[UnityTest]
	public IEnumerator BlindMode_Station1_OverheadPose_AndStation2_IgnoresBlind()
	{
		m_Controller.SetUnitTargetAngle(0, 0f);
		m_Controller.SetUnitTargetAngle(1, 90f);
		yield return WaitUntil(AllPeekPosesSettled, "aiming peek settles before blind test", 8f);
		CoverShowcaseController.UnitState second = m_Controller.Units[0];
		CoverShowcaseController.UnitState wall = m_Controller.Units[1];
		Assert.That(second.SupportsBlindPeek, Is.True, "1.25 fence supports blind mode");
		Assert.That(second.BlindPoseKind, Is.EqualTo(CoverBlindPoseKind.Overhead));
		Assert.That(wall.SupportsBlindPeek, Is.True, "2.5 wall supports BlindRight");
		Assert.That(wall.BlindPoseKind, Is.EqualTo(CoverBlindPoseKind.SideRight));
		Assert.That(m_Controller.PeekMode, Is.EqualTo(CoverPeekMode.Aiming));

		m_Controller.SetPeekMode(CoverPeekMode.Blind);
		Assert.That(m_Controller.PeekMode, Is.EqualTo(CoverPeekMode.Blind));
		Assert.That(m_Controller.IsBlindMode, Is.True);
		Assert.That(second.IsBlindPeek, Is.True);
		Assert.That(second.EffectivePeekMode, Is.EqualTo(CoverPeekMode.Blind));
		Assert.That(wall.EffectivePeekMode, Is.EqualTo(CoverPeekMode.Aiming), "wall unit keeps aiming mode");
		Assert.That(wall.IsBlindPeek, Is.False);
		Assert.That(m_Controller.IsUnitPoseReadyForFire(0), Is.False,
			"blind fire is not ready during the transition (or before the pose settles)");
		Assert.That(second.HasCoverTransition, Is.True, "blind mode switch starts a smooth 0.25 s transition");
		yield return WaitUntil(() =>
			second.EquippedPose.IsCoverOverhead && !second.EquippedPose.IsCoverHidden &&
			second.EquippedPose.IsWeaponHoldSuppressed, "blind pose flags active", 4f);

		yield return WaitUntil(AllPeekPosesSettled, "blind peek settles", 8f);
		yield return WaitUntil(() => m_Controller.IsUnitPoseReadyForFire(0),
			"blind pose is fire-ready after transition", 4f);

		Assert.That(PlanarDistance(second.Root.transform.position, second.HideTargetPosition), Is.LessThan(0.12f),
			"blind pose stays at the Hide position behind the 1.25 cover");
		Assert.That(second.HasCoverTransition, Is.False);
		Assert.That(second.HasUnit && second.Animator != null, Is.True);
		Assert.That(second.Animator.GetLayerWeight(second.HideLayerIndex), Is.EqualTo(1f).Within(0.01f));
		Assert.That(second.Animator.GetCurrentAnimatorStateInfo(second.HideLayerIndex).IsName(CoverHidePose.OverheadStateName), Is.True);
		Assert.That(second.Animator.GetLayerWeight(second.ArmsLayerIndex), Is.LessThan(0.01f), "CoverHideArms off in blind mode");
		Assert.That(second.Animator.GetLayerWeight(second.HoldLayerIndex), Is.LessThan(0.05f), "WeaponHold suppressed in blind mode");
		Assert.That(second.ReadyHands.EffectivePoseState, Is.EqualTo(WeaponPoseState.Aiming));
		Assert.That(second.Stance.CurrentStance, Is.EqualTo(LocomotionStance.Crouch));
		Assert.That(second.SpineLean.CurrentLeanLevel, Is.Zero);
		Assert.That(second.SpineLean.CurrentLeanSide, Is.Zero);
		Assert.That(second.HandIk, Is.Not.Null, "showcase unit has AnimatorHandIk");
		Assert.That(second.HandIk.CurrentMode, Is.EqualTo(HandIkMode.Hold), "blind pose keeps left hand IK hold");
		Assert.That(second.HandIk.CurrentLeftIkWeight, Is.GreaterThanOrEqualTo(0.85f),
			"blind pose left hand grips the weapon through IK");
		Assert.That(second.HandIk.CurrentRightIkWeight, Is.LessThanOrEqualTo(0.02f), "right IK stays off in blind pose");

		// Wall unit stays in ordinary Aiming because the open side target is not covered by the wall.
		Assert.That(wall.IsPeek, Is.True);
		Assert.That(wall.IsBlindPeek, Is.False);
		Assert.That(wall.EffectivePeekMode, Is.EqualTo(CoverPeekMode.Aiming));
		Assert.That(wall.Animator.GetLayerWeight(wall.HideLayerIndex), Is.LessThan(0.01f));
		Assert.That(wall.Animator.GetLayerWeight(wall.ArmsLayerIndex), Is.LessThan(0.01f));
		Assert.That(wall.Animator.GetLayerWeight(wall.HoldLayerIndex), Is.GreaterThan(0.95f));
		Assert.That(m_Controller.IsUnitPoseReadyForFire(1), Is.True, "wall keeps normal aiming fire readiness");

		// Toggle back to Aiming: the overhead pose and suppression clear.
		m_Controller.TogglePeekMode();
		Assert.That(m_Controller.PeekMode, Is.EqualTo(CoverPeekMode.Aiming));
		yield return WaitUntil(AllPeekPosesSettled, "aiming peek restores after blind toggle", 8f);
		Assert.That(second.IsBlindPeek, Is.False);
		Assert.That(second.EquippedPose.IsCoverOverhead, Is.False);
		Assert.That(second.EquippedPose.IsWeaponHoldSuppressed, Is.False);
		Assert.That(second.Animator.GetLayerWeight(second.HideLayerIndex), Is.LessThan(0.01f));
		Assert.That(second.Animator.GetLayerWeight(second.HoldLayerIndex), Is.GreaterThan(0.95f));
		Assert.That(second.Stance.CurrentStance, Is.EqualTo(LocomotionStance.Standing));
	}

	[UnityTest]
	public IEnumerator BlindMode_Station2_BlindRightPose_FiresAtFrontTarget_AndFallsBackOnOpenSide()
	{
		m_Controller.SetUnitTargetAngle(0, 0f);
		m_Controller.SetUnitTargetAngle(1, 0f);
		yield return WaitUntil(AllPeekPosesSettled, "aiming peek settles at front-center target", 8f);
		CoverShowcaseController.UnitState wall = m_Controller.Units[1];
		Assert.That(wall.SupportsBlindPeek, Is.True);
		Assert.That(wall.BlindPoseKind, Is.EqualTo(CoverBlindPoseKind.SideRight));

		m_Controller.SetPeekMode(CoverPeekMode.Blind);
		yield return WaitUntil(AllPeekPosesSettled, "station 2 blind right pose settles", 10f);
		yield return WaitUntil(() => m_Controller.IsUnitPoseReadyForFire(1),
			"station 2 blind right pose is fire-ready", 8f);
		Assert.That(wall.IsBlindPeek, Is.True);
		Assert.That(wall.EffectivePeekMode, Is.EqualTo(CoverPeekMode.Blind));
		Assert.That(wall.EquippedPose.IsCoverOverhead, Is.True);
		Assert.That(wall.EquippedPose.IsCoverHidden, Is.False);
		Assert.That(wall.Animator.GetLayerWeight(wall.HideLayerIndex), Is.GreaterThanOrEqualTo(0.99f));
		Assert.That(wall.Animator.GetCurrentAnimatorStateInfo(wall.HideLayerIndex).IsName(CoverHidePose.BlindRightStateName),
			Is.True, "station 2 blind pose plays BlindRight on CoverHide");
		Assert.That(wall.Animator.GetLayerWeight(wall.ArmsLayerIndex), Is.LessThan(0.01f));
		Assert.That(wall.Animator.GetLayerWeight(wall.HoldLayerIndex), Is.LessThan(0.05f));
		Assert.That(wall.Stance.CurrentStance, Is.EqualTo(LocomotionStance.Standing));
		Assert.That(wall.SpineLean.CurrentLeanLevel, Is.Zero, "BlindRight stands without spine lean");
		Assert.That(PlanarDistance(wall.Root.transform.position, wall.BlindRightPosition), Is.LessThan(0.12f),
			"BlindRight stands at its measured inset/back blind point");
		Assert.That(PlanarDistance(wall.BlindRightPosition, wall.PeekTargetPosition), Is.GreaterThan(0.25f),
			"BlindRight root is pulled behind the wall relative to the Aiming peek point");
		Assert.That(wall.TargetLineOfFireClear, Is.True, "weapon clears the right wall edge at front-center target");
		Assert.That(CountVisibleBodySamples(wall), Is.LessThanOrEqualTo(18),
			"only the extended right arm/weapon may protrude; head/torso are hidden behind the wall");

		int hitsBefore = wall.Hits;
		m_Controller.SetTargetActive(true);
		yield return WaitUntil(() => wall.FiringAllowed && wall.Hits > hitsBefore,
			"station 2 BlindRight fires and hits the front-center target", 16f);
		m_Controller.SetTargetActive(false);

		// Open right side: wall no longer protects, automatic fallback to ordinary standing Aiming.
		m_Controller.SetUnitTargetAngle(1, 90f);
		yield return WaitUntil(() => !wall.IsBlindPeek && wall.EffectivePeekMode == CoverPeekMode.Aiming &&
		                            !wall.HasCoverTransition,
			"station 2 falls back to aiming for the open side target", 10f);
		yield return WaitUntil(AllPeekPosesSettled, "station 2 aiming settles at open side target", 8f);
		Assert.That(wall.EquippedPose.IsCoverOverhead, Is.False);
		Assert.That(wall.Stance.CurrentStance, Is.EqualTo(LocomotionStance.Standing));
		Assert.That(wall.SpineLean.CurrentLeanLevel, Is.Zero, "open side target needs no lean");
		Assert.That(wall.Animator.GetLayerWeight(wall.HoldLayerIndex), Is.GreaterThan(0.95f));

		// Back behind the wall: automatic return to BlindRight.
		m_Controller.SetUnitTargetAngle(1, 0f);
		yield return WaitUntil(() => wall.IsBlindPeek && !wall.HasCoverTransition,
			"station 2 returns to BlindRight behind the wall", 10f);
		yield return WaitUntil(AllPeekPosesSettled, "station 2 BlindRight settles again", 8f);
		Assert.That(wall.Animator.GetCurrentAnimatorStateInfo(wall.HideLayerIndex).IsName(CoverHidePose.BlindRightStateName),
			Is.True);
		Assert.That(wall.Stance.CurrentStance, Is.EqualTo(LocomotionStance.Standing));
		Assert.That(wall.SpineLean.CurrentLeanLevel, Is.Zero);

		float[] frontAngles = { -40f, 40f };
		for (int a = 0; a < frontAngles.Length; a++)
		{
			m_Controller.SetUnitTargetAngle(1, frontAngles[a]);
			yield return WaitUntil(() => wall.IsBlindPeek && wall.TargetLineOfFireClear &&
			                            m_Controller.IsUnitPoseReadyForFire(1),
				"station 2 BlindRight keeps clear fire at " + frontAngles[a] + " deg", 4f);
		}
		m_Controller.SetUnitTargetAngle(1, 0f);
	}

	[UnityTest]
	public IEnumerator BlindMode_FiresOverCover_HitsTarget_AndRespectsLineOfFire()
	{
		SetAllAngles(0f);
		m_Controller.SetUnitTargetAngle(1, 300f);
		yield return WaitUntil(AllPeekPosesSettled, "aiming peek settles at front target", 8f);
		m_Controller.SetPeekMode(CoverPeekMode.Blind);
		yield return WaitUntil(AllPeekPosesSettled, "blind peek settles at front target", 8f);
		yield return WaitUntil(() => m_Controller.IsUnitPoseReadyForFire(0),
			"blind pose is fire-ready over the 1.25 cover", 6f);
		CoverShowcaseController.UnitState second = m_Controller.Units[0];
		CoverShowcaseController.UnitState wall = m_Controller.Units[1];
		Assert.That(second.IsBlindPeek, Is.True);
		Assert.That(second.TargetLineOfFireClear, Is.True, "front target across the 1.25 fence must be reachable in blind mode");
		Assert.That(wall.FiringAllowed, Is.False, "wall unit at front-left target keeps its line blocked by the wall");
		yield return WaitUntil(() => BlindBarrelErrorDegrees(second) <= 2f,
			"blind barrel points exactly at the target before firing", 4f);

		m_Controller.SetTargetActive(true);
		yield return WaitUntil(() => m_Controller.FiringUnitCount > 0,
			"blind unit enables fire while the target is active", 8f);
		Assert.That(second.Fire.RequireBarrelAlignedToFire, Is.True, "blind fire enforces barrel alignment");
		yield return WaitUntil(() => second.Hits > 0,
			"blind overhead fire must hit the unit's own target", 16f);
		Assert.That(wall.Hits, Is.Zero, "wall unit must not fire through the 2.5 wall");
		Assert.That(second.Fire.DebugLastAimGateFail, Is.EqualTo("ok"), "barrel alignment gate passes for blind fire");

		// A static blocker between muzzle and target must close the line and stop blind fire.
		GameObject blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
		blocker.name = "BlindLineBlocker";
		blocker.layer = 0;
		blocker.transform.position = new Vector3(second.TargetOrbitCenter.x, 1.1f, 4f);
		blocker.transform.localScale = new Vector3(1.5f, 1.5f, 1.0f);
		Physics.SyncTransforms();
		try
		{
			yield return WaitUntil(() => !second.TargetLineOfFireClear,
				"static blocker closes the blind line of fire", 4f);
			yield return WaitUntil(() => !second.FiringAllowed,
				"blind fire turns off when the line is blocked", 4f);
			int shotsBlocked = second.Shots;
			yield return new WaitForSeconds(0.5f);
			Assert.That(second.Shots, Is.EqualTo(shotsBlocked), "no shots while the blind line is blocked");
			Assert.That(m_Controller.IsUnitPoseReadyForFire(0), Is.False, "blind pose is not fire-ready with a blocked line");
		}
		finally
		{
			Object.Destroy(blocker);
			Physics.SyncTransforms();
		}

		yield return WaitUntil(() => second.TargetLineOfFireClear, "line of fire reopens after removing the blocker", 4f);
		yield return WaitUntil(() => second.FiringAllowed,
			"blind fire resumes when the line reopens", 6f);
		int hitsBefore = second.Hits;
		yield return WaitUntil(() => second.Hits > hitsBefore, "blind fire lands another hit after reopening", 12f);

		// Hide stops blind fire and restores the ordinary HighReady hide.
		m_Controller.SetPeekPhase(false);
		yield return WaitUntil(AllHidePosesSettled, "hide settles after blind fire", 8f);
		Assert.That(second.FiringAllowed, Is.False);
		Assert.That(m_Controller.FiringUnitCount, Is.Zero);
		Assert.That(second.EquippedPose.IsCoverOverhead, Is.False);
		Assert.That(second.EquippedPose.IsCoverHidden, Is.True);
		int shotsHidden = m_Controller.TotalShots;
		yield return new WaitForSeconds(0.5f);
		Assert.That(m_Controller.TotalShots, Is.EqualTo(shotsHidden), "no shots in Hide");

		m_Controller.SetTargetActive(false);
		m_Controller.SetPeekMode(CoverPeekMode.Aiming);
		m_Controller.SetPeekPhase(true);
		yield return WaitUntil(AllPeekPosesSettled, "aiming peek restores after blind fire test", 8f);
	}

	[UnityTest]
	public IEnumerator BlindMode_FireThenExitToAiming_KeepsAimPoseHandsAndFire()
	{
		SetAllAngles(0f);
		m_Controller.SetUnitTargetAngle(1, 300f);
		yield return WaitUntil(AllPeekPosesSettled, "aiming peek settles at front target", 8f);
		m_Controller.SetPeekMode(CoverPeekMode.Blind);
		yield return WaitUntil(AllPeekPosesSettled, "blind peek settles at front target", 8f);
		yield return WaitUntil(() => m_Controller.IsUnitPoseReadyForFire(0), "blind pose is fire-ready", 6f);
		CoverShowcaseController.UnitState second = m_Controller.Units[0];
		CoverShowcaseController.UnitState wall = m_Controller.Units[1];
		Assert.That(second.IsBlindPeek, Is.True);
		Assert.That(second.HandIk, Is.Not.Null);
		Assert.That(second.HandIk.CurrentMode, Is.EqualTo(HandIkMode.Hold));
		Assert.That(second.HandIk.CurrentLeftIkWeight, Is.GreaterThanOrEqualTo(0.85f));

		m_Controller.SetTargetActive(true);
		yield return WaitUntil(() => m_Controller.FiringUnitCount > 0 && second.Hits > 0,
			"blind overhead fire lands a hit before the mode exit", 16f);
		int blindHits = second.Hits;
		int wallHits = wall.Hits;
		Assert.That(second.IsBlindPeek, Is.True, "blind firing must not switch the peek mode");
		Assert.That(second.EquippedPose.IsCoverOverhead, Is.True);
		Assert.That(second.Animator.GetLayerWeight(second.HideLayerIndex), Is.GreaterThanOrEqualTo(0.99f),
			"blind overhead layer stays active while firing");
		Assert.That(second.Animator.GetCurrentAnimatorStateInfo(second.HideLayerIndex).IsName(CoverHidePose.OverheadStateName), Is.True);
		Assert.That(second.Animator.GetLayerWeight(second.HoldLayerIndex), Is.LessThan(0.05f));
		Assert.That(second.HandIk.CurrentMode, Is.EqualTo(HandIkMode.Hold));

		m_Controller.SetPeekMode(CoverPeekMode.Aiming);
		Assert.That(m_Controller.PeekMode, Is.EqualTo(CoverPeekMode.Aiming));
		Assert.That(second.IsBlindPeek, Is.False);
		Assert.That(second.HasCoverTransition, Is.True, "Blind->Aiming starts a smooth transition");
		Assert.That(m_Controller.IsUnitPoseReadyForFire(0), Is.False, "not fire-ready during the Blind->Aiming transition");

		yield return WaitUntil(AllPeekPosesSettled, "aiming peek settles after blind fire", 8f);
		yield return WaitUntil(() => m_Controller.IsUnitPoseReadyForFire(0),
			"aiming pose is fire-ready after blind fire", 6f);
		Assert.That(second.EffectivePeekMode, Is.EqualTo(CoverPeekMode.Aiming));
		Assert.That(second.EquippedPose.IsCoverOverhead, Is.False);
		Assert.That(second.EquippedPose.IsCoverHidden, Is.False);
		Assert.That(second.EquippedPose.IsWeaponHoldSuppressed, Is.False);
		Assert.That(second.Animator.GetLayerWeight(second.HideLayerIndex), Is.LessThan(0.01f), "CoverHide layer off after exit");
		Assert.That(second.Animator.GetLayerWeight(second.ArmsLayerIndex), Is.LessThan(0.01f));
		Assert.That(second.Animator.GetLayerWeight(second.HoldLayerIndex), Is.GreaterThan(0.95f));
		Assert.That(second.Animator.GetCurrentAnimatorStateInfo(second.HoldLayerIndex).IsName(UnitEquippedWeaponPose.AimingStateName),
			Is.True, "WeaponHold returns to Aiming after blind exit");
		Assert.That(second.HandIk.CurrentMode, Is.EqualTo(HandIkMode.Hold));
		Assert.That(second.HandIk.CurrentLeftIkWeight, Is.GreaterThanOrEqualTo(0.85f));
		Assert.That(second.Stance.CurrentStance, Is.EqualTo(LocomotionStance.Standing));
		Assert.That(second.Fire.RequireBarrelAlignedToFire, Is.True, "barrel gate restored after blind exit");
		Assert.That(second.Selector.SelectedTarget, Is.EqualTo(second.TargetRoot.transform));
		Assert.That(IsSoftAimSuppressed(second), Is.False, "spine aim suppression cleared after blind exit");

		yield return WaitUntil(() => second.Hits > blindHits,
			"aiming fire resumes and lands a hit after blind exit", 14f);
		Assert.That(wall.Hits, Is.EqualTo(wallHits), "wall unit never fires through the 2.5 wall");

		m_Controller.SetTargetActive(false);
		yield return WaitUntil(AllPeekPosesSettled, "aiming peek settled at end of exit test", 8f);
	}

	[UnityTest]
	public IEnumerator BlindMode_EmptyMagazine_ReloadsAndResumesFireWithoutLeavingBlind()
	{
		SetAllAngles(0f);
		m_Controller.SetUnitTargetAngle(1, 300f);
		yield return WaitUntil(AllPeekPosesSettled, "aiming peek settles at front target", 8f);
		m_Controller.SetPeekMode(CoverPeekMode.Blind);
		yield return WaitUntil(AllPeekPosesSettled, "blind peek settles at front target", 8f);
		yield return WaitUntil(() => m_Controller.IsUnitPoseReadyForFire(0), "blind pose is fire-ready", 6f);
		CoverShowcaseController.UnitState second = m_Controller.Units[0];
		CoverShowcaseController.UnitState wall = m_Controller.Units[1];
		int wallHits = wall.Hits;

		m_Controller.SetTargetActive(true);
		yield return WaitUntil(() => m_Controller.FiringUnitCount > 0 && second.Hits > 0,
			"blind overhead fire lands a hit before the magazine empties", 16f);
		yield return WaitUntil(() => !second.Runtime.HasAmmoInMagazine,
			"blind full-auto empties the magazine", 14f);
		yield return WaitUntil(() => second.IsBlindReloading,
			"blind reload exits overhead into high ready", 6f);
		int shotsAtEmpty = second.Shots;
		int hitsAtEmpty = second.Hits;
		Assert.That(second.IsBlindPeek, Is.True, "reload must not switch the peek mode");
		Assert.That(second.EquippedPose.IsCoverOverhead, Is.False, "overhead pose is released for reload");
		yield return WaitUntil(() => second.Animator.GetLayerWeight(second.HideLayerIndex) < 0.05f,
			"overhead layer fades out for the high-ready reload", 4f);
		Assert.That(second.HideLayerIndex >= 0 && second.ArmsLayerIndex >= 0 && second.HoldLayerIndex >= 0, Is.True);
		Assert.That(second.Animator.GetLayerWeight(second.ArmsLayerIndex), Is.LessThan(0.05f),
			"hide arms overlay must not cover the reload arms");
		Assert.That(second.Animator.GetLayerWeight(second.HoldLayerIndex), Is.LessThan(0.05f),
			"weapon hold layer stays suppressed while reload plays");
		int aimLayer = second.Animator.GetLayerIndex(UnitWeaponReloadController.AimReloadLayerName);
		Assert.That(aimLayer, Is.GreaterThanOrEqualTo(0));
		yield return WaitUntil(() => second.ReadyHands.EffectivePoseState == WeaponPoseState.HighReady,
			"blind reload shows high ready", 4f);
		yield return WaitUntil(() =>
				second.Animator.GetLayerWeight(aimLayer) >= 0.95f &&
				(second.Animator.GetCurrentAnimatorStateInfo(aimLayer).IsName("Stand_Relaxed_Reload") ||
				 second.Animator.GetCurrentAnimatorStateInfo(aimLayer).IsName("Stand_Aim_Reload")),
			"reload animation plays on the visible aim layer in high ready", 4f);

		yield return WaitUntil(() => !second.IsBlindReloading && second.Shots > shotsAtEmpty && second.Runtime.HasAmmoInMagazine,
			"automatic reload finishes in blind and firing resumes", 16f);
		Assert.That(second.IsBlindPeek, Is.True, "reload return stays in the blind peek mode");
		Assert.That(second.EquippedPose.IsCoverOverhead, Is.True, "blind overhead pose returns after reload");
		Assert.That(second.Animator.GetLayerWeight(second.HideLayerIndex), Is.GreaterThanOrEqualTo(0.99f),
			"blind overhead layer returns after reload");
		Assert.That(second.Animator.GetCurrentAnimatorStateInfo(second.HideLayerIndex).IsName(CoverHidePose.OverheadStateName), Is.True);
		yield return WaitUntil(() => second.Hits > hitsAtEmpty,
			"blind fire lands a hit after the automatic reload", 12f);
		yield return WaitUntil(() => second.FiringAllowed, "blind firing re-enables after reload", 4f);
		Assert.That(second.Fire.RequireBarrelAlignedToFire, Is.True, "blind fire keeps the barrel alignment gate");
		Assert.That(second.HandIk.CurrentMode, Is.EqualTo(HandIkMode.Hold));
		Assert.That(second.HandIk.CurrentLeftIkWeight, Is.GreaterThanOrEqualTo(0.8f));
		Assert.That(wall.Hits, Is.EqualTo(wallHits), "wall unit never fires through the 2.5 wall");

		m_Controller.SetTargetActive(false);
		yield return WaitUntil(AllPeekPosesSettled, "blind peek settled at end of reload test", 8f);
		yield return WaitUntil(() => BlindBarrelErrorDegrees(second) <= 2f,
			"blind barrel points at the target again after reload", 4f);
	}

	[UnityTest]
	public IEnumerator BlindMode_AutoFallsBackToAimingWhenTargetFlanksAndReturns()
	{
		m_Controller.SetUnitTargetAngle(0, 0f);
		m_Controller.SetUnitTargetAngle(1, 90f);
		yield return WaitUntil(AllPeekPosesSettled, "aiming peek settles at front target", 8f);
		m_Controller.SetPeekMode(CoverPeekMode.Blind);
		yield return WaitUntil(AllPeekPosesSettled, "blind peek settles at front target", 8f);
		yield return WaitUntil(() => m_Controller.IsUnitPoseReadyForFire(0), "blind pose is fire-ready at front target", 6f);
		CoverShowcaseController.UnitState second = m_Controller.Units[0];
		Assert.That(second.IsBlindPeek, Is.True);
		Assert.That(second.CoverProtected, Is.True);
		Assert.That(second.CoverProtectionVerdict, Is.EqualTo(CoverProtectionVerdict.Protected));

		m_Controller.SetUnitTargetAngle(0, 85f);
		yield return WaitUntil(() => !second.IsBlindPeek && second.EffectivePeekMode == CoverPeekMode.Aiming &&
		                            second.IsCrouchFallback && !second.HasCoverTransition,
			"flanked target automatically falls back from blind to crouched aiming", 10f);
		yield return WaitUntil(AllPeekPosesSettled, "crouched aiming pose settles after cover became useless", 8f);
		Assert.That(m_Controller.PeekMode, Is.EqualTo(CoverPeekMode.Blind), "requested Blind mode stays selected");
		Assert.That(second.CoverProtected, Is.False);
		Assert.That(second.CoverProtectionVerdict, Is.EqualTo(CoverProtectionVerdict.Flanked));
		Assert.That(second.EquippedPose.IsCoverOverhead, Is.False);
		Assert.That(second.EquippedPose.IsCoverHidden, Is.False);
		Assert.That(second.Animator.GetLayerWeight(second.HideLayerIndex), Is.LessThan(0.01f));
		Assert.That(second.Animator.GetLayerWeight(second.HoldLayerIndex), Is.GreaterThan(0.95f));
		Assert.That(second.ReadyHands.EffectivePoseState, Is.EqualTo(WeaponPoseState.Aiming));
		Assert.That(second.Stance.CurrentStance, Is.EqualTo(LocomotionStance.Crouch),
			"fallback from blind keeps the crouched posture");
		Assert.That(second.Animator.GetCurrentAnimatorStateInfo(second.HoldLayerIndex).IsName(UnitEquippedWeaponPose.CrouchAimingStateName),
			Is.True, "ordinary fire from the crouched fallback uses Crouch_Aiming");
		Assert.That(PlanarDistance(second.Root.transform.position, second.HideTargetPosition), Is.LessThan(0.12f));
		Assert.That(second.Fire.RequireBarrelAlignedToFire, Is.True);

		m_Controller.SetTargetActive(true);
		yield return WaitUntil(() => second.FiringAllowed && second.Hits > 0,
			"ordinary crouched aiming fire works after the blind fallback", 14f);
		m_Controller.SetTargetActive(false);

		// Manual Aiming request leaves the fallback: normal standing peek.
		m_Controller.SetPeekMode(CoverPeekMode.Aiming);
		yield return WaitUntil(AllPeekPosesSettled, "manual aiming request stands up from crouch fallback", 8f);
		Assert.That(second.IsCrouchFallback, Is.False);
		Assert.That(second.Stance.CurrentStance, Is.EqualTo(LocomotionStance.Standing));
		Assert.That(second.Animator.GetCurrentAnimatorStateInfo(second.HoldLayerIndex).IsName(UnitEquippedWeaponPose.AimingStateName),
			Is.True, "manual Aiming request still uses the ordinary standing peek");

		// Requesting Blind while the cover is still useless stays crouched (ordinary fire), not overhead.
		m_Controller.SetPeekMode(CoverPeekMode.Blind);
		yield return WaitUntil(() => second.IsCrouchFallback && second.EffectivePeekMode == CoverPeekMode.Aiming &&
		                            !second.HasCoverTransition,
			"blind request on a useless cover falls back to crouched ordinary fire", 8f);
		yield return WaitUntil(AllPeekPosesSettled, "crouched fallback settles after blind request", 8f);
		Assert.That(second.Stance.CurrentStance, Is.EqualTo(LocomotionStance.Crouch));
		Assert.That(second.EquippedPose.IsCoverOverhead, Is.False);

		m_Controller.SetUnitTargetAngle(0, 0f);
		yield return WaitUntil(() => second.IsBlindPeek && second.EffectivePeekMode == CoverPeekMode.Blind &&
		                            !second.HasCoverTransition,
			"target back behind cover automatically returns to blind", 10f);
		yield return WaitUntil(AllPeekPosesSettled, "blind pose settles after target returns", 8f);
		Assert.That(second.CoverProtected, Is.True);
		Assert.That(second.CoverProtectionVerdict, Is.EqualTo(CoverProtectionVerdict.Protected));
		Assert.That(second.EquippedPose.IsCoverOverhead, Is.True);
		Assert.That(second.Animator.GetLayerWeight(second.HideLayerIndex), Is.GreaterThanOrEqualTo(0.99f));
	}

	[UnityTest]
	public IEnumerator BlindMode_FlankDuringReload_ReturnsToAimingInsteadOfOverhead()
	{
		m_Controller.SetUnitTargetAngle(0, 0f);
		m_Controller.SetUnitTargetAngle(1, 90f);
		yield return WaitUntil(AllPeekPosesSettled, "aiming peek settles at front target", 8f);
		m_Controller.SetPeekMode(CoverPeekMode.Blind);
		yield return WaitUntil(AllPeekPosesSettled, "blind peek settles at front target", 8f);
		yield return WaitUntil(() => m_Controller.IsUnitPoseReadyForFire(0), "blind pose is fire-ready", 6f);
		CoverShowcaseController.UnitState second = m_Controller.Units[0];
		m_Controller.SetTargetActive(true);
		yield return WaitUntil(() => second.Hits > 0 && !second.Runtime.HasAmmoInMagazine,
			"blind fire empties the magazine", 16f);
		yield return WaitUntil(() => second.IsBlindReloading, "blind reload starts in high ready", 6f);
		Assert.That(second.EquippedPose.IsCoverOverhead, Is.False);

		m_Controller.SetUnitTargetAngle(0, 85f);
		yield return WaitUntil(() => !second.IsBlindReloading && second.EffectivePeekMode == CoverPeekMode.Aiming &&
		                            second.IsCrouchFallback && !second.HasCoverTransition,
			"flank during reload returns to crouched aiming instead of overhead", 18f);
		m_Controller.SetTargetActive(false);
		yield return WaitUntil(AllPeekPosesSettled, "crouched aiming pose settles after flank during reload", 8f);
		Assert.That(second.CoverProtected, Is.False);
		Assert.That(second.EquippedPose.IsCoverOverhead, Is.False);
		Assert.That(second.ReadyHands.EffectivePoseState, Is.EqualTo(WeaponPoseState.Aiming));
		Assert.That(second.Stance.CurrentStance, Is.EqualTo(LocomotionStance.Crouch));
		Assert.That(second.Animator.GetCurrentAnimatorStateInfo(second.HoldLayerIndex).IsName(UnitEquippedWeaponPose.CrouchAimingStateName),
			Is.True);
		Assert.That(second.Animator.GetLayerWeight(second.HoldLayerIndex), Is.GreaterThan(0.95f));
	}

	private static float BlindBarrelErrorDegrees(CoverShowcaseController.UnitState _unit)
	{
		EquippedWeapon weapon = _unit.Equipment != null ? _unit.Equipment.EquippedWeapon : null;
		if (weapon == null || weapon.FireOriginTransform == null)
			return 999f;
		Vector3 muzzle = weapon.FireOriginTransform.position;
		Vector3 toTarget = _unit.TargetAimPoint - muzzle;
		if (toTarget.sqrMagnitude < 1e-6f)
			return 0f;
		return Vector3.Angle(weapon.AimForward, toTarget.normalized);
	}

	private static bool IsSoftAimSuppressed(CoverShowcaseController.UnitState _unit)
	{
		UnitSpineHorizontalAim spine = _unit.Root.GetComponentInChildren<UnitSpineHorizontalAim>(true);
		return spine != null && spine.IsAimSuppressedByFacingOrState;
	}

	[UnityTest]
	public IEnumerator PlayerSelection_MoveOrder_AndStanceCommand_DetachUnit_ResetReturnsToSlot()
	{
		SetAllAngles(90f);
		yield return WaitUntil(AllPeekPosesSettled, "peek settles for RTS test", 8f);
		m_Selection.ClearSelection();
		yield return null;
		Assert.That(m_Selection.SelectedUnitCount, Is.Zero);

		CoverShowcaseController.UnitState unit = m_Controller.Units[1];
		Assert.That(unit.Detached, Is.False);
		Vector3 selectScreen = m_Camera.WorldToScreenPoint(unit.Root.transform.position + Vector3.up * 1.1f);
		Assert.That(selectScreen.z, Is.GreaterThan(0f));
		m_Input.Set(m_Mouse.position, new Vector2(selectScreen.x, selectScreen.y));
		yield return null;
		yield return null;
		m_Input.Press(m_Mouse.leftButton);
		yield return null;
		yield return null;
		m_Input.Release(m_Mouse.leftButton);
		yield return null;
		yield return null;
		float selectElapsed = 0f;
		while (selectElapsed < 3f && !m_Selection.IsUnitSelected(unit.Member))
		{
			selectElapsed += Time.deltaTime;
			yield return null;
		}

		Assert.That(m_Selection.IsUnitSelected(unit.Member), Is.True, "LMB click must select the unit");
		Assert.That(unit.Detached, Is.False, "selection alone must not detach");

		Vector3 dest = new Vector3(0f, 0f, 3.2f);
		if (NavMesh.SamplePosition(dest, out NavMeshHit navHit, 3f, NavMesh.AllAreas))
			dest = navHit.position;
		Vector3 destScreen = m_Camera.WorldToScreenPoint(dest + Vector3.up * 0.05f);
		Assert.That(destScreen.z, Is.GreaterThan(0f));
		m_Input.Set(m_Mouse.position, new Vector2(destScreen.x, destScreen.y));
		yield return null;
		yield return null;
		m_Input.Press(m_Mouse.rightButton);
		yield return null;
		yield return null;
		m_Input.Release(m_Mouse.rightButton);
		yield return null;
		yield return null;

		yield return WaitUntil(() => unit.Detached, "RMB move order detaches the unit", 6f);
		yield return WaitUntil(() => PlanarDistance(unit.Root.transform.position, unit.HideTargetPosition) > 1.0f,
			"detached unit obeys the RMB move order", 10f);
		Assert.That(unit.FiringAllowed, Is.False);
		Assert.That(unit.Driver.ExternalRootFacingOwned, Is.False, "detach restores locomotion facing ownership");
		Assert.That(unit.Agent.updatePosition, Is.True, "detach restores NavMeshAgent position sync");

		Vector3 beforePhase = unit.Root.transform.position;
		m_Controller.SetPeekPhase(false);
		yield return null;
		yield return new WaitForSeconds(0.4f);
		yield return null;
		Assert.That(PlanarDistance(unit.Root.transform.position, unit.HideTargetPosition), Is.GreaterThan(0.8f),
			"detached unit was teleported back on phase switch");
		Assert.That(PlanarDistance(unit.Root.transform.position, beforePhase), Is.LessThan(2.5f));
		CoverShowcaseController.UnitState other = m_Controller.Units[0];
		Assert.That(other.Detached, Is.False);
		Assert.That(PlanarDistance(other.Root.transform.position, other.HideTargetPosition), Is.LessThan(0.15f));

		m_Controller.ResetToSlots();
		yield return null;
		yield return null;
		Assert.That(unit.Detached, Is.False);
		yield return WaitUntil(() => PlanarDistance(unit.Root.transform.position, unit.HideTargetPosition) < 0.2f,
			"ResetToSlots returns the unit to its Hide position", 4f);
		Assert.That(unit.Driver.ExternalRootFacingOwned, Is.True);

		m_Controller.SetPeekPhase(true);
		yield return WaitUntil(AllPeekPosesSettled, "peek restores after RTS reset", 8f);
		CoverShowcaseController.UnitState stanceUnit = m_Controller.Units[1];
		m_Selection.SetSelection(new List<RtsUnitMember> { stanceUnit.Member });
		yield return null;
		Assert.That(stanceUnit.Stance.CurrentStance, Is.EqualTo(LocomotionStance.Standing));
		m_Input.Press(m_Keyboard.cKey);
		yield return null;
		m_Input.Release(m_Keyboard.cKey);
		yield return null;
		yield return null;
		yield return WaitUntil(() => stanceUnit.Detached,
			"C command on the selected unit detaches it from the script", 4f);
		m_Controller.ResetToSlots();
		yield return null;
		yield return null;
		Assert.That(stanceUnit.Detached, Is.False);
		Assert.That(PlanarDistance(stanceUnit.Root.transform.position, stanceUnit.PeekTargetPosition), Is.LessThan(0.3f));
	}

	private void SetAllAngles(float _angle)
	{
		for (int i = 0; i < m_Controller.Units.Count; i++)
			m_Controller.SetUnitTargetAngle(i, _angle);
	}

	private bool AllPeekPosesSettled()
	{
		for (int i = 0; i < m_Controller.Units.Count; i++)
		{
			CoverShowcaseController.UnitState unit = m_Controller.Units[i];
			if (!unit.HasUnit || unit.Animator == null || unit.Stance == null || unit.ReadyHands == null ||
			    unit.EquippedPose == null)
				return false;
			if (!unit.IsPeek || unit.HasCoverTransition)
				return false;
			if (unit.Busy != null && unit.Busy.HasReason(UnitBusyState.BusyReason.StanceTransition))
				return false;
			if (unit.Animator.IsInTransition(0))
				return false;
			WeaponPoseState effectivePose = unit.ReadyHands.EffectivePoseState;
			if (!effectivePose.CanFireFromPose())
				return false;
			if (unit.EquippedPose.TargetPose != effectivePose || unit.EquippedPose.IsPoseBlendAnimating)
				return false;
			if (unit.HideLayerIndex < 0 || unit.ArmsLayerIndex < 0 || unit.HoldLayerIndex < 0)
				return false;
			if (unit.SpineLean != null && !unit.SpineLean.IsLeanSettled)
				return false;
			if (unit.IsBlindPeek)
			{
				if (!unit.EquippedPose.IsCoverOverhead || unit.EquippedPose.IsCoverHidden ||
				    !unit.EquippedPose.IsWeaponHoldSuppressed)
					return false;
				bool sideRightBlind = unit.BlindPoseKind == CoverBlindPoseKind.SideRight;
				bool sideLeftBlind = unit.BlindPoseKind == CoverBlindPoseKind.SideLeft;
				Vector3 expectedBlindPosition = sideRightBlind
					? unit.BlindRightPosition
					: sideLeftBlind ? unit.BlindLeftPosition : unit.HideTargetPosition;
				if (PlanarDistance(unit.Root.transform.position, expectedBlindPosition) > 0.12f)
					return false;
				LocomotionStance expectedBlindStance = unit.FixedPeekEnabled || unit.Slot.Hide.Stance == CoverStance.Standing
					? LocomotionStance.Standing
					: LocomotionStance.Crouch;
				if (unit.Stance.CurrentStance != expectedBlindStance)
					return false;
				if (unit.SpineLean != null &&
				    (unit.SpineLean.CurrentLeanLevel != 0 || unit.SpineLean.CurrentLeanSide != 0))
					return false;
				if (unit.Animator.IsInTransition(unit.HideLayerIndex))
					return false;
				if (unit.Animator.GetLayerWeight(unit.HideLayerIndex) < 0.99f)
					return false;
				string expectedBlindState = sideRightBlind
					? CoverHidePose.BlindRightStateName
					: sideLeftBlind ? CoverHidePose.BlindLeftStateName : CoverHidePose.OverheadStateName;
				if (!unit.Animator.GetCurrentAnimatorStateInfo(unit.HideLayerIndex).IsName(expectedBlindState))
					return false;
				if (unit.Animator.GetLayerWeight(unit.ArmsLayerIndex) > 0.01f)
					return false;
				if (unit.Animator.GetLayerWeight(unit.HoldLayerIndex) > 0.05f)
					return false;
				bool swapped = unit.Equipment != null && unit.Equipment.IsWeaponHeldInLeftHandForBlindLeft;
				if (sideLeftBlind != swapped || unit.EquippedPose.IsCoverBlindLeft != sideLeftBlind)
					return false;
				AnimatorHandIk blindHandIk = unit.HandIk;
				if (sideLeftBlind)
				{
					if (blindHandIk != null &&
					    (blindHandIk.CurrentMode != HandIkMode.Hold || blindHandIk.CurrentLeftIkWeight > 0.02f ||
					     blindHandIk.CurrentRightIkWeight < 0.85f))
						return false;
				}
				else if (blindHandIk != null &&
				         (blindHandIk.CurrentMode != HandIkMode.Hold || blindHandIk.CurrentLeftIkWeight < 0.85f ||
				          blindHandIk.CurrentRightIkWeight > 0.02f))
				{
					return false;
				}
				UnitSpineHorizontalAim blindSpineAim = unit.Root.GetComponentInChildren<UnitSpineHorizontalAim>(true);
				if (blindSpineAim != null && blindSpineAim.IsAimSuppressedByFacingOrState)
					return false;
				continue;
			}

			if (unit.IsCoverLeftAim)
			{
				if (!unit.EquippedPose.IsCoverLeftAim || unit.EquippedPose.IsCoverHidden ||
				    unit.EquippedPose.IsCoverOverhead || unit.EquippedPose.IsWeaponHoldSuppressed)
					return false;
				if (unit.Equipment != null && unit.Equipment.IsWeaponHeldInLeftHandForBlindLeft)
					return false;
				if (PlanarDistance(unit.Root.transform.position, unit.PeekTargetPosition) > 0.12f)
					return false;
				LocomotionStance leftAimStance = unit.Slot.Peek.Stance == CoverStance.Crouch
					? LocomotionStance.Crouch
					: LocomotionStance.Standing;
				if (unit.Stance.CurrentStance != leftAimStance)
					return false;
				if (unit.HideLayerIndex < 0 || unit.HoldLayerIndex < 0)
					return false;
				if (unit.Animator.IsInTransition(unit.HideLayerIndex) ||
				    unit.Animator.GetLayerWeight(unit.HideLayerIndex) < 0.99f)
					return false;
				if (!unit.Animator.GetCurrentAnimatorStateInfo(unit.HideLayerIndex).IsName(CoverHidePose.LeftAimStateName))
					return false;
				if (unit.ArmsLayerIndex >= 0 && unit.Animator.GetLayerWeight(unit.ArmsLayerIndex) > 0.01f)
					return false;
				if (unit.Animator.IsInTransition(unit.HoldLayerIndex) ||
				    unit.Animator.GetLayerWeight(unit.HoldLayerIndex) > 0.05f)
					return false;
				if (unit.ReadyHands.EffectivePoseState != WeaponPoseState.Aiming)
					return false;
				if (unit.EquippedPose.TargetPose != WeaponPoseState.Aiming || unit.EquippedPose.IsPoseBlendAnimating)
					return false;
				AnimatorHandIk leftAimIk = unit.HandIk != null
					? unit.HandIk
					: unit.Root.GetComponentInChildren<AnimatorHandIk>(true);
				if (leftAimIk != null &&
				    (leftAimIk.CurrentMode == HandIkMode.Disabled || leftAimIk.CurrentLeftIkWeight < 0.85f))
					return false;
				continue;
			}

			if (unit.EquippedPose.IsCoverHidden || unit.EquippedPose.IsCoverOverhead ||
			    unit.EquippedPose.IsWeaponHoldSuppressed || unit.EquippedPose.IsCoverLeftAim)
				return false;
			if (unit.Equipment != null && unit.Equipment.IsWeaponHeldInLeftHandForBlindLeft)
				return false;
			Vector3 expectedPosition = unit.IsCrouchFallback ? unit.HideTargetPosition : unit.PeekTargetPosition;
			if (PlanarDistance(unit.Root.transform.position, expectedPosition) > 0.12f)
				return false;
			LocomotionStance expectedStance = unit.IsCrouchFallback
				? (unit.FixedPeekEnabled || unit.Slot.Hide.Stance == CoverStance.Standing
					? LocomotionStance.Standing
					: LocomotionStance.Crouch)
				: (unit.Slot.Peek.Stance == CoverStance.Crouch ? LocomotionStance.Crouch : LocomotionStance.Standing);
			if (unit.Stance.CurrentStance != expectedStance)
				return false;
			if (unit.Animator.GetLayerWeight(unit.HideLayerIndex) > 0.01f)
				return false;
			if (unit.Animator.GetLayerWeight(unit.ArmsLayerIndex) > 0.01f)
				return false;
			if (unit.Animator.IsInTransition(unit.HoldLayerIndex) ||
			    unit.Animator.GetLayerWeight(unit.HoldLayerIndex) < 0.95f)
				return false;
			bool crouch = expectedStance == LocomotionStance.Crouch;
			string expected = effectivePose == WeaponPoseState.HipFire
				? (crouch ? UnitEquippedWeaponPose.CrouchHipFireStateName : UnitEquippedWeaponPose.HipFireStateName)
				: (crouch ? UnitEquippedWeaponPose.CrouchAimingStateName : UnitEquippedWeaponPose.AimingStateName);
			if (!unit.Animator.GetCurrentAnimatorStateInfo(unit.HoldLayerIndex).IsName(expected))
				return false;
			AnimatorHandIk handIk = unit.Root.GetComponentInChildren<AnimatorHandIk>(true);
			if (handIk != null &&
			    (handIk.CurrentMode == HandIkMode.Disabled || handIk.CurrentLeftIkWeight < 0.85f))
				return false;
		}
		return true;
	}

	private bool AllHidePosesSettled()
	{
		for (int i = 0; i < m_Controller.Units.Count; i++)
		{
			CoverShowcaseController.UnitState unit = m_Controller.Units[i];
			if (!unit.HasUnit || unit.Animator == null || unit.Stance == null || unit.ReadyHands == null ||
			    unit.EquippedPose == null)
				return false;
			if (unit.IsPeek || unit.HasCoverTransition)
				return false;
			LocomotionStance expectedHideStance = unit.FixedPeekEnabled ? LocomotionStance.Standing : LocomotionStance.Crouch;
			if (unit.Stance.CurrentStance != expectedHideStance)
				return false;
			if (unit.Busy != null && unit.Busy.HasReason(UnitBusyState.BusyReason.StanceTransition))
				return false;
			if (unit.Animator.IsInTransition(0))
				return false;
			if (unit.ReadyHands.EffectivePoseState != WeaponPoseState.HighReady)
				return false;
			if (unit.EquippedPose.TargetPose != WeaponPoseState.HighReady ||
			    !unit.EquippedPose.IsCoverHidden || unit.EquippedPose.IsCoverOverhead ||
			    unit.EquippedPose.IsCoverBlindLeft || unit.EquippedPose.IsCoverLeftAim)
				return false;
			if (unit.Equipment != null && unit.Equipment.IsWeaponHeldInLeftHandForBlindLeft)
				return false;
			if (!unit.EquippedPose.IsWeaponHoldSuppressed)
				return false;
			if (unit.Animator.GetLayerWeight(unit.HoldLayerIndex) > 0.05f)
				return false;
			if (unit.SpineLean != null && (unit.SpineLean.CurrentLeanLevel != 0 || unit.SpineLean.CurrentLeanSide != 0))
				return false;
			if (unit.HideLayerIndex >= 0 && unit.Animator.GetLayerWeight(unit.HideLayerIndex) > 0.01f)
				return false;
			string armsState = unit.FixedPeekEnabled || unit.Slot.Hide.Stance == CoverStance.Standing
				? CoverHidePose.ArmsHighReadyStateName
				: CoverHidePose.ArmsCrouchHighReadyStateName;
			if (unit.ArmsLayerIndex < 0 || unit.Animator.GetLayerWeight(unit.ArmsLayerIndex) < 0.99f ||
			    !unit.Animator.GetCurrentAnimatorStateInfo(unit.ArmsLayerIndex).IsName(armsState) ||
			    unit.Animator.IsInTransition(unit.ArmsLayerIndex))
				return false;
			AnimatorHandIk handIk = unit.Root.GetComponentInChildren<AnimatorHandIk>(true);
			if (handIk != null &&
			    (handIk.CurrentMode != HandIkMode.Hold || handIk.CurrentLeftIkWeight < 0.85f ||
			     handIk.CurrentRightIkWeight > 0.02f))
				return false;
			UnitSpineHorizontalAim spineAim = unit.Root.GetComponentInChildren<UnitSpineHorizontalAim>(true);
			if (spineAim != null && !spineAim.IsAimSuppressedByFacingOrState)
				return false;
		}
		return true;
	}

	private bool AllUnitsLandedHit()
	{
		for (int i = 0; i < m_Controller.Units.Count; i++)
			if (m_Controller.Units[i].Hits <= 0)
				return false;
		return true;
	}

	private static int CountVisibleBodySamples(CoverShowcaseController.UnitState _unit)
	{
		if (_unit.TargetRoot == null || _unit.Root == null)
			return -1;
		Vector3 targetPos = _unit.TargetRoot.transform.position;
		Vector3[] origins =
		{
			targetPos + Vector3.up * 1.55f,
			_unit.TargetAimPoint,
			targetPos + Vector3.up * ArenaCoverSpec.StandAimingMuzzleHeight,
		};
		UnitBodyHitZone[] zones = _unit.Root.GetComponentsInChildren<UnitBodyHitZone>(true);
		int visible = 0;
		for (int o = 0; o < origins.Length; o++)
		{
			Vector3 origin = origins[o];
			for (int z = 0; z < zones.Length; z++)
			{
				Collider collider = zones[z] != null ? zones[z].GetComponent<Collider>() : null;
				if (collider == null)
					continue;
				Bounds bounds = collider.bounds;
				for (int p = 0; p < 9; p++)
				{
					Vector3 point = bounds.center;
					if (p > 0)
					{
						int mask = p - 1;
						point = new Vector3(
							(mask & 1) != 0 ? bounds.max.x : bounds.min.x,
							(mask & 2) != 0 ? bounds.max.y : bounds.min.y,
							(mask & 4) != 0 ? bounds.max.z : bounds.min.z);
					}
					Vector3 delta = point - origin;
					float distance = delta.magnitude;
					if (distance < 0.55f)
						continue;
					Vector3 direction = delta / distance;
					Vector3 start = origin + direction * 0.50f;
					if (!Physics.Raycast(start, direction, out RaycastHit hit, distance + 0.05f, ~0,
						    QueryTriggerInteraction.Ignore))
						continue;
					if (hit.collider.transform.IsChildOf(_unit.Root.transform))
						visible++;
				}
			}
		}
		return visible;
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}

	private string DescribePeekState()
	{
		var sb = new System.Text.StringBuilder();
		for (int i = 0; i < m_Controller.Units.Count; i++)
		{
			CoverShowcaseController.UnitState u = m_Controller.Units[i];
			sb.Append('[').Append(u.Spec.Number).Append("] shots=").Append(u.Shots)
				.Append(" hits=").Append(u.Hits).Append(" last=").Append(u.LastTrace)
				.Append(" peek=").Append(u.IsPeek)
				.Append(" blind=").Append(u.IsBlindPeek)
				.Append(" mode=").Append(u.EffectivePeekMode)
				.Append(" trans=").Append(u.HasCoverTransition)
				.Append(" hidden=").Append(u.EquippedPose != null && u.EquippedPose.IsCoverHidden)
				.Append(" overhead=").Append(u.EquippedPose != null && u.EquippedPose.IsCoverOverhead)
				.Append(" readyHands=").Append(u.ReadyHands != null ? u.ReadyHands.EffectivePoseState.ToString() : "null")
				.Append("/").Append(u.ReadyHands != null ? u.ReadyHands.WantedMode.ToString() : "null")
				.Append(" targetPose=").Append(u.EquippedPose != null ? u.EquippedPose.TargetPose.ToString() : "null")
				.Append(" hideW=").Append(u.HideLayerIndex >= 0 ? u.Animator.GetLayerWeight(u.HideLayerIndex).ToString("F2") : "?")
				.Append(" armsW=").Append(u.ArmsLayerIndex >= 0 ? u.Animator.GetLayerWeight(u.ArmsLayerIndex).ToString("F2") : "?")
				.Append(" holdW=").Append(u.HoldLayerIndex >= 0 ? u.Animator.GetLayerWeight(u.HoldLayerIndex).ToString("F2") : "?")
				.Append(" holdTrans=").Append(u.HoldLayerIndex >= 0 && u.Animator.IsInTransition(u.HoldLayerIndex))
				.Append(" hideState=").Append(u.HideLayerIndex >= 0 ? u.Animator.GetCurrentAnimatorStateInfo(u.HideLayerIndex).shortNameHash.ToString() : "?")
				.Append(" poseBlend=").Append(u.EquippedPose != null && u.EquippedPose.IsPoseBlendAnimating)
				.Append(" sup=").Append(u.EquippedPose != null && u.EquippedPose.IsWeaponHoldSuppressed)
				.Append(" rel=").Append(PlanarDistance(u.Root.transform.position, u.PeekTargetPosition).ToString("F2"))
				.Append(" hideRel=").Append(PlanarDistance(u.Root.transform.position, u.HideTargetPosition).ToString("F2"))
				.Append(" handIk=").Append(u.HandIk != null ? u.HandIk.CurrentMode + ":" + u.HandIk.CurrentLeftIkWeight.ToString("F2") + "/" + u.HandIk.CurrentRightIkWeight.ToString("F2") : "null")
				.Append(" barrelGate=").Append(u.Fire != null ? u.Fire.RequireBarrelAlignedToFire.ToString() : "null")
				.Append(" lean=").Append(u.SpineLean != null ? u.SpineLean.CurrentLeanLevel + "/" + u.SpineLean.CurrentLeanSide + ":" + u.SpineLean.IsLeanSettled : "null")
				.Append(" line=").Append(u.TargetLineOfFireClear)
				.Append(" fireReady=").Append(m_Controller.IsUnitPoseReadyForFire(i))
				.Append(" firing=").Append(u.FiringAllowed)
				.Append(" cmd=").Append(u.Fire != null && u.Fire.IsFiringCommandActive)
				.Append(" aimFail=").Append(u.Fire != null ? u.Fire.DebugLastAimGateFail : "null")
				.Append(" aimProg=").Append(u.Fire != null ? u.Fire.CurrentAimProgress01.ToString("F2") : "null")
				.Append(" det=").Append(u.Detached)
				.Append(" stance=").Append(u.Stance != null ? u.Stance.CurrentStance.ToString() : "null")
				.Append(" busy=").Append(u.Busy != null ? u.Busy.Reasons.ToString() : "null")
				.Append('\n');
		}
		return sb.ToString();
	}

	private IEnumerator WaitUntil(System.Func<bool> _condition, string _what, float _timeout)
	{
		bool ok = false;
		float elapsed = 0f;
		while (!ok && elapsed < _timeout)
		{
			ok = _condition();
			if (!ok)
			{
				yield return null;
				elapsed += Time.deltaTime;
			}
		}

		if (!ok)
		{
			yield return new WaitForSeconds(0.2f);
			ok = _condition();
		}

		Assert.That(ok, Is.True, "timeout waiting: " + _what + " (elapsed=" + elapsed.ToString("0.00") + "s)\n" + DescribePeekState());
	}
}
