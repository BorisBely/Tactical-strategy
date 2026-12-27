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
	public IEnumerator Boot_ResolvesThreeStations_FixedPeek_AndOrbitTargets()
	{
		Assert.That(m_Controller.StationCount, Is.EqualTo(3));
		Assert.That(m_Controller.Units.Count, Is.EqualTo(3));
		Assert.That(m_Controller.UnitCount, Is.EqualTo(3));
		Assert.That(m_Controller.ResolvedStationCount, Is.EqualTo(3));
		Assert.That(m_Controller.IsPeekPhase, Is.True);
		Assert.That(m_Controller.TargetActive, Is.False);
		Assert.That(m_Controller.TotalShots, Is.Zero);
		Assert.That(m_Controller.DetachedUnitCount, Is.Zero);
		Assert.That(m_Selection.SelectedUnitCount, Is.Zero);

		string[] expectedNumbers = { "1", "2", "3" };
		CoverPeekKind[] expectedPeek = { CoverPeekKind.CrouchOver, CoverPeekKind.DirectStanding, CoverPeekKind.SideRight };
		for (int i = 0; i < m_Controller.Units.Count; i++)
		{
			CoverShowcaseController.UnitState unit = m_Controller.Units[i];
			string tag = "[" + unit.Spec.Number + "]";
			Assert.That(unit.Spec.Number, Is.EqualTo(expectedNumbers[i]));
			Assert.That(unit.Spec.TargetSliderEnabled, Is.True, tag + ": slider must exist on every new station");
			Assert.That(unit.Spec.TargetSliderMinAngleDegrees, Is.EqualTo(0f));
			Assert.That(unit.Spec.TargetSliderMaxAngleDegrees, Is.EqualTo(360f));
			Assert.That(unit.TargetOrbitRadius, Is.EqualTo(8f).Within(0.001f));
			Assert.That(unit.HasSlot, Is.True, tag + ": no slot");
			Assert.That(unit.HasUnit, Is.True, tag + ": no unit");
			Assert.That(unit.Slot.Peek.Kind, Is.EqualTo(expectedPeek[i]), tag + ": PeekKind");
			Assert.That(unit.FixedPeekEnabled, Is.EqualTo(i == 2), tag + ": fixed edge peek only on station 3");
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
				Assert.That(unit.SpineLean.CurrentLeanLevel, Is.EqualTo(3));
				Assert.That(unit.SpineLean.CurrentLeanSide, Is.EqualTo(1));
				Assert.That(PlanarDistance(unit.HideTargetPosition, unit.Slot.Hide.Position), Is.EqualTo(0.45f).Within(0.05f),
					"station 3 Hide uses only the small fixed step");
				Assert.That(unit.HideTargetPosition.x, Is.GreaterThan(unit.TargetOrbitCenter.x + 0.7f),
					"Hide stays near the right corner, not 2 m away");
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
			Assert.That(unit.EquippedPose.IsCoverHidden, Is.True, tag);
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
		CoverShowcaseController.UnitState station3 = m_Controller.Units[2];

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
				Assert.That(station3.TargetLineOfFireClear, Is.False,
					"station 3 target in front-left must be blocked by the wall");
			if (angle == 0f)
				Assert.That(station3.TargetLineOfFireClear, Is.False,
					"station 3 fixed right-edge peek cannot shoot through the wall at front-center target");
			if (angle == 180f)
				for (int i = 0; i < m_Controller.Units.Count; i++)
					Assert.That(m_Controller.Units[i].TargetLineOfFireClear, Is.True,
						"[" + m_Controller.Units[i].Spec.Number + "] rear target is in the open");
		}
	}

	[UnityTest]
	public IEnumerator TargetActive_AllUnitsHitOwnTargets_AndStopWhenOffOrHidden()
	{
		SetAllAngles(90f);
		yield return WaitUntil(AllPeekPosesSettled, "peek settles for firing test", 8f);
		yield return WaitUntil(() => m_Controller.IsUnitPoseReadyForFire(0) &&
		                              m_Controller.IsUnitPoseReadyForFire(1) &&
		                              m_Controller.IsUnitPoseReadyForFire(2), "all three fire poses ready", 8f);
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
			if (unit.Spec.Number == "1")
				continue; // documented exception: low 0.80 cover is not fully concealed in Hide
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

		Vector3 peekPos = unit.PeekTargetPosition;
		yield return WaitUntil(() => unit.Detached, "RMB move order detaches the unit", 6f);
		yield return WaitUntil(() => PlanarDistance(unit.Root.transform.position, peekPos) > 0.8f,
			"detached unit obeys the RMB move order", 8f);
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
			if (!unit.IsPeek || unit.HasCoverTransition || unit.EquippedPose.IsCoverHidden)
				return false;
			if (PlanarDistance(unit.Root.transform.position, unit.PeekTargetPosition) > 0.12f)
				return false;
			if (unit.Stance.CurrentStance != (unit.Slot.Peek.Stance == CoverStance.Crouch
				    ? LocomotionStance.Crouch : LocomotionStance.Standing))
				return false;
			if (unit.Busy != null && unit.Busy.HasReason(UnitBusyState.BusyReason.StanceTransition))
				return false;
			if (unit.Animator.IsInTransition(0))
				return false;
			if (unit.ReadyHands.EffectivePoseState != WeaponPoseState.Aiming)
				return false;
			if (unit.EquippedPose.TargetPose != WeaponPoseState.Aiming || unit.EquippedPose.IsPoseBlendAnimating)
				return false;
			if (unit.EquippedPose.IsWeaponHoldSuppressed)
				return false;
			if (unit.HideLayerIndex >= 0 && unit.Animator.GetLayerWeight(unit.HideLayerIndex) > 0.01f)
				return false;
			if (unit.ArmsLayerIndex >= 0 && unit.Animator.GetLayerWeight(unit.ArmsLayerIndex) > 0.01f)
				return false;
			if (unit.HoldLayerIndex < 0 || unit.Animator.IsInTransition(unit.HoldLayerIndex) ||
			    unit.Animator.GetLayerWeight(unit.HoldLayerIndex) < 0.95f)
				return false;
			string expected = unit.Slot.Peek.Kind == CoverPeekKind.CrouchOver ||
			                  unit.Slot.Peek.Stance == CoverStance.Crouch
				? UnitEquippedWeaponPose.CrouchAimingStateName
				: UnitEquippedWeaponPose.AimingStateName;
			if (!unit.Animator.GetCurrentAnimatorStateInfo(unit.HoldLayerIndex).IsName(expected))
				return false;
			if (unit.SpineLean != null && !unit.SpineLean.IsLeanSettled)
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
			if (unit.EquippedPose.TargetPose != WeaponPoseState.HighReady || !unit.EquippedPose.IsCoverHidden)
				return false;
			if (unit.EquippedPose.IsWeaponHoldSuppressed == false)
				return false;
			if (unit.Animator.GetLayerWeight(unit.HoldLayerIndex) > 0.05f)
				return false;
			if (unit.SpineLean != null && (unit.SpineLean.CurrentLeanLevel != 0 || unit.SpineLean.CurrentLeanSide != 0))
				return false;
			if (unit.Slot.Hide.HidePoseId == CoverPoseIds.HideCrouchLow)
			{
				if (unit.HideLayerIndex < 0 || unit.Animator.GetLayerWeight(unit.HideLayerIndex) < 0.99f ||
				    !unit.Animator.GetCurrentAnimatorStateInfo(unit.HideLayerIndex).IsName(CoverHidePose.StateName))
					return false;
			}
			else if (unit.HideLayerIndex >= 0 && unit.Animator.GetLayerWeight(unit.HideLayerIndex) > 0.01f)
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

	private string DescribeUnitHits()
	{
		var builder = new System.Text.StringBuilder();
		for (int i = 0; i < m_Controller.Units.Count; i++)
		{
			CoverShowcaseController.UnitState unit = m_Controller.Units[i];
			string cannot = "";
			if (unit.Fire != null && unit.Fire.TryGetCannotEngageReason(out string why))
				cannot = " cannot=" + why;
			builder.Append("[").Append(unit.Spec.Number).Append("] shots=").Append(unit.Shots)
				.Append(" hits=").Append(unit.Hits).Append(" last=").Append(unit.LastTrace)
				.Append(" line=").Append(unit.TargetLineOfFireClear)
				.Append(" firing=").Append(unit.FiringAllowed)
				.Append(" cmd=").Append(unit.Fire != null && unit.Fire.IsFiringCommandActive)
				.Append(" aimFail=").Append(unit.Fire != null ? unit.Fire.DebugLastAimGateFail : "null")
				.Append(" aimProg=").Append(unit.Fire != null ? unit.Fire.CurrentAimProgress01.ToString("F2") + "/" + unit.Fire.FireGateAimProgress01.ToString("F2") : "null")
				.Append(" barrel=").Append(unit.Fire != null && unit.Fire.DebugIsBarrelAlignedEnoughToFire())
				.Append(" ready=").Append(m_Controller.IsUnitPoseReadyForFire(i))
				.Append(cannot)
				.Append(" target=").Append(unit.TargetRoot.transform.position.ToString("F2"))
				.Append(" root=").Append(unit.Root.transform.position.ToString("F2"))
				.Append(" forward=").Append(unit.Root.transform.forward.ToString("F2"))
				.Append('\n');
		}
		return builder.ToString();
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
				.Append(" trans=").Append(u.HasCoverTransition)
				.Append(" hidden=").Append(u.EquippedPose != null && u.EquippedPose.IsCoverHidden)
				.Append(" readyHands=").Append(u.ReadyHands != null ? u.ReadyHands.EffectivePoseState.ToString() : "null")
				.Append("/").Append(u.ReadyHands != null ? u.ReadyHands.WantedMode.ToString() : "null")
				.Append(" targetPose=").Append(u.EquippedPose != null ? u.EquippedPose.TargetPose.ToString() : "null")
				.Append(" holdW=").Append(u.HoldLayerIndex >= 0 ? u.Animator.GetLayerWeight(u.HoldLayerIndex).ToString("F2") : "?")
				.Append(" holdTrans=").Append(u.HoldLayerIndex >= 0 && u.Animator.IsInTransition(u.HoldLayerIndex))
				.Append(" holdState=").Append(u.HoldLayerIndex >= 0 ? u.Animator.GetCurrentAnimatorStateInfo(u.HoldLayerIndex).shortNameHash.ToString() : "?")
				.Append(" poseBlend=").Append(u.EquippedPose != null && u.EquippedPose.IsPoseBlendAnimating)
				.Append(" sup=").Append(u.EquippedPose != null && u.EquippedPose.IsWeaponHoldSuppressed)
				.Append(" rel=").Append(PlanarDistance(u.Root.transform.position, u.PeekTargetPosition).ToString("F2"))
				.Append(" hideRel=").Append(PlanarDistance(u.Root.transform.position, u.HideTargetPosition).ToString("F2"))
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
