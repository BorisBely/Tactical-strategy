using NUnit.Framework;

/// <summary>
/// Deterministic EditMode suite for the infantry engagement pose chain (plan 1 §12.1/12.2).
/// Pure policy only: no scene, no physics, no fire controller.
/// </summary>
public sealed class WeaponEngagementPosePolicyTests
{
	private const float c_EnterHipMeters = 6f;
	private const float c_ExitHipMeters = c_EnterHipMeters * 1.15f;
	private const float c_AcquireSeconds = WeaponPoseRangeMath.DefaultAcquireSeconds;
	private const float c_BoundaryEpsilon = 0.01f;

	private WeaponEngagementPoseState m_State;
	private float m_Time;
	private bool m_ObservationRequested;
	private bool m_Peaceful;
	private WeaponPoseState m_ManualPose = WeaponPoseState.HipFire;
	private bool m_ManualHold;
	private WeaponPoseState m_CurrentPose = WeaponPoseState.HipFire;
	private WeaponPoseState m_LastPose = WeaponPoseState.HipFire;

	[SetUp]
	public void SetUp()
	{
		m_State = default;
		m_Time = 0f;
		m_ObservationRequested = false;
		m_Peaceful = false;
		m_ManualPose = WeaponPoseState.HipFire;
		m_ManualHold = false;
		m_CurrentPose = WeaponPoseState.HipFire;
		m_LastPose = WeaponPoseState.HipFire;
	}

	[Test]
	public void NoTarget_AutoAimRequest_ReturnsHipFire()
	{
		WeaponEngagementPoseOutput output = Step(hasSelected: false, hasEngageable: false, distanceMeters: -1f);
		AssertPose(output, WeaponPoseState.HipFire, WeaponPoseDecisionReason.NoTarget);
		Assert.That(output.IsCurrentFirePoseRangeValid, Is.False);
	}

	[Test]
	public void NoTarget_ManualLowOrHighReady_IsPreserved()
	{
		SetManual(WeaponPoseState.LowReady, _hold: true);
		WeaponEngagementPoseOutput low = Step(false, false, -1f);
		AssertPose(low, WeaponPoseState.LowReady, WeaponPoseDecisionReason.ManualHold);

		SetManual(WeaponPoseState.HighReady, _hold: true);
		WeaponEngagementPoseOutput high = Step(false, false, -1f);
		AssertPose(high, WeaponPoseState.HighReady, WeaponPoseDecisionReason.ManualHold);
		Assert.That(high.IsCurrentFirePoseRangeValid, Is.False);
	}

	[Test]
	public void Peaceful_VisibleTarget_EntersHipFire()
	{
		m_Peaceful = true;
		WeaponEngagementPoseOutput output = Step(true, true, 4f);
		AssertPose(output, WeaponPoseState.HipFire, WeaponPoseDecisionReason.CloseHipFire);
		Assert.That(output.ExitPeaceful, Is.True);
		Assert.That(m_Peaceful, Is.False);
	}

	[Test]
	public void SoundOrMemoryWithoutAimPoint_DoesNotEnterAimingOrAuthorizeFire()
	{
		WeaponEngagementPoseOutput output = Step(true, false, -1f);
		AssertPose(output, WeaponPoseState.HipFire, WeaponPoseDecisionReason.WaitingForAimPoint);
		Assert.That(output.IsCurrentFirePoseRangeValid, Is.False);
		Assert.That(output.IsObservationActive, Is.False);
	}

	[Test]
	public void NewCloseTarget_StaysHipFire_AndAllowsHipRange()
	{
		WeaponEngagementPoseOutput output = Step(true, true, 5f, targetId: 11);
		AssertPose(output, WeaponPoseState.HipFire, WeaponPoseDecisionReason.CloseHipFire);
		Assert.That(output.IsCurrentFirePoseRangeValid, Is.True);
	}

	[Test]
	public void NewFarTarget_WaitsAcquireDelay_ThenAims()
	{
		WeaponEngagementPoseOutput acquire = Step(true, true, 12f, targetId: 12);
		AssertPose(acquire, WeaponPoseState.HipFire, WeaponPoseDecisionReason.FarAcquire);
		Assert.That(acquire.IsCurrentFirePoseRangeValid, Is.False);
		Assert.That(acquire.AcquireRemainingSeconds, Is.EqualTo(c_AcquireSeconds).Within(0.001f));

		WeaponEngagementPoseOutput waiting = Step(true, true, 12f, targetId: 12, deltaSeconds: 0.1f);
		AssertPose(waiting, WeaponPoseState.HipFire, WeaponPoseDecisionReason.FarAcquire);
		Assert.That(waiting.AcquireRemainingSeconds, Is.EqualTo(c_AcquireSeconds - 0.1f).Within(0.001f));

		WeaponEngagementPoseOutput aimed = Step(true, true, 12f, targetId: 12, deltaSeconds: 0.06f);
		AssertPose(aimed, WeaponPoseState.Aiming, WeaponPoseDecisionReason.FarAiming);
		Assert.That(aimed.IsCurrentFirePoseRangeValid, Is.True);
	}

	[Test]
	public void FarTarget_BeforeDelay_DoesNotAuthorizeHipFireShot()
	{
		WeaponEngagementPoseOutput output = Step(true, true, 12f, targetId: 13);
		Assert.That(output.Pose, Is.EqualTo(WeaponPoseState.HipFire));
		Assert.That(output.Phase, Is.EqualTo(WeaponEngagementPhase.HipFireAcquire));
		Assert.That(output.IsCurrentFirePoseRangeValid, Is.False,
			"HipFire range must be revoked for a far target during acquire");
	}

	[Test]
	public void AcquireDelay_LosLost_ResetsTimer()
	{
		Step(true, true, 12f, targetId: 14);
		Step(true, true, 12f, targetId: 14, deltaSeconds: 0.1f);

		WeaponEngagementPoseOutput lost = Step(true, false, -1f, targetId: 14);
		AssertPose(lost, WeaponPoseState.HipFire, WeaponPoseDecisionReason.LostLos);
		Assert.That(lost.IsCurrentFirePoseRangeValid, Is.False);

		WeaponEngagementPoseOutput reacquired = Step(true, true, 12f, targetId: 14);
		AssertPose(reacquired, WeaponPoseState.HipFire, WeaponPoseDecisionReason.FarAcquire);
		Assert.That(reacquired.AcquireRemainingSeconds, Is.EqualTo(c_AcquireSeconds).Within(0.001f),
			"LOS loss must restart the acquire delay");
	}

	[Test]
	public void AcquireDelay_TargetChanged_ResetsTimerAndDistanceHistory()
	{
		Step(true, true, 12f, targetId: 15);
		Step(true, true, 12f, targetId: 15, deltaSeconds: 0.1f);

		WeaponEngagementPoseOutput close = Step(true, true, 5f, targetId: 16);
		AssertPose(close, WeaponPoseState.HipFire, WeaponPoseDecisionReason.CloseHipFire);
		Assert.That(close.IsCurrentFirePoseRangeValid, Is.True);
	}

	[Test]
	public void Aiming_TargetEntersCloseRange_ReturnsHipFireWithoutAcquireDelay()
	{
		AimAt(12f, targetId: 17);
		WeaponEngagementPoseOutput output = Step(true, true, 5.5f, targetId: 17);
		AssertPose(output, WeaponPoseState.HipFire, WeaponPoseDecisionReason.CloseHipFire);
		Assert.That(output.IsCurrentFirePoseRangeValid, Is.True);
	}

	[Test]
	public void HipFire_TargetBeyondExitRange_StartsAimingAndRevokesHipShotImmediately()
	{
		Step(true, true, 5f, targetId: 18);

		WeaponEngagementPoseOutput output = Step(true, true, c_ExitHipMeters + 0.2f, targetId: 18);
		AssertPose(output, WeaponPoseState.HipFire, WeaponPoseDecisionReason.FarAcquire);
		Assert.That(output.IsCurrentFirePoseRangeValid, Is.False,
			"HipFire right is revoked immediately after exit range, not after the acquire delay");

		WeaponEngagementPoseOutput aimed = Step(true, true, c_ExitHipMeters + 0.2f, targetId: 18, deltaSeconds: c_AcquireSeconds);
		AssertPose(aimed, WeaponPoseState.Aiming, WeaponPoseDecisionReason.FarAiming);
	}

	[Test]
	public void InsideHysteresisBand_HipFireIsStable()
	{
		Step(true, true, 5f, targetId: 19);
		WeaponEngagementPoseOutput first = Step(true, true, 6.5f, targetId: 19);
		AssertPose(first, WeaponPoseState.HipFire, WeaponPoseDecisionReason.CloseHipFire);
		WeaponEngagementPoseOutput later = Step(true, true, 6.8f, targetId: 19, deltaSeconds: 10f);
		AssertPose(later, WeaponPoseState.HipFire, WeaponPoseDecisionReason.CloseHipFire);
	}

	[Test]
	public void InsideHysteresisBand_AimingIsStable()
	{
		AimAt(12f, targetId: 20);
		WeaponEngagementPoseOutput first = Step(true, true, 6.5f, targetId: 20);
		AssertPose(first, WeaponPoseState.Aiming, WeaponPoseDecisionReason.FarAiming);
		WeaponEngagementPoseOutput later = Step(true, true, 6.1f, targetId: 20, deltaSeconds: 10f);
		AssertPose(later, WeaponPoseState.Aiming, WeaponPoseDecisionReason.FarAiming);
	}

	[Test]
	public void NewTargetInsideBand_UsesEnterThresholdNotPreviousTargetHistory()
	{
		Step(true, true, 5f, targetId: 21);
		WeaponEngagementPoseOutput output = Step(true, true, 6.5f, targetId: 22);
		AssertPose(output, WeaponPoseState.HipFire, WeaponPoseDecisionReason.FarAcquire);
		Assert.That(output.IsCurrentFirePoseRangeValid, Is.False);
	}

	[Test]
	public void LostLos_ReturnsHipFireAndDeniesFire()
	{
		Step(true, true, 5f, targetId: 23);
		WeaponEngagementPoseOutput output = Step(true, false, -1f, targetId: 23);
		AssertPose(output, WeaponPoseState.HipFire, WeaponPoseDecisionReason.LostLos);
		Assert.That(output.IsCurrentFirePoseRangeValid, Is.False);
	}

	[Test]
	public void LostTarget_ReturnsHipFireAndStaysThere()
	{
		Step(true, true, 5f, targetId: 24);
		WeaponEngagementPoseOutput lost = Step(false, false, -1f);
		AssertPose(lost, WeaponPoseState.HipFire, WeaponPoseDecisionReason.LostLos);
		for (int i = 0; i < 5; i++)
			AssertPose(Step(false, false, -1f, deltaSeconds: 1f), WeaponPoseState.HipFire, WeaponPoseDecisionReason.NoTarget);
	}

	[Test]
	public void ReacquiredFarTarget_RunsAcquireDelayAgain()
	{
		AimAt(12f, targetId: 25);
		Step(true, false, -1f, targetId: 25);
		WeaponEngagementPoseOutput output = Step(true, true, 12f, targetId: 25);
		AssertPose(output, WeaponPoseState.HipFire, WeaponPoseDecisionReason.FarAcquire);
		Assert.That(output.AcquireRemainingSeconds, Is.EqualTo(c_AcquireSeconds).Within(0.001f));
	}

	[Test]
	public void RepeatedIdenticalInput_DoesNotRestartTimerOrEmitTransition()
	{
		WeaponEngagementPoseOutput first = Step(true, true, 12f, targetId: 26);
		WeaponEngagementPoseOutput second = Step(true, true, 12f, targetId: 26, deltaSeconds: 0.05f);
		WeaponEngagementPoseOutput third = Step(true, true, 12f, targetId: 26, deltaSeconds: 0.05f);
		Assert.That(third.AcquireRemainingSeconds, Is.EqualTo(c_AcquireSeconds - 0.1f).Within(0.001f));
		Assert.That(second.Reason, Is.EqualTo(first.Reason));
		Assert.That(second.Phase, Is.EqualTo(first.Phase));
		Assert.That(second.Pose, Is.EqualTo(first.Pose));
		Assert.That(third.Reason, Is.EqualTo(first.Reason));
	}

	[Test]
	public void BusyOrSuppressed_DoesNotAdvanceAcquireTimer()
	{
		Step(true, true, 12f, targetId: 27);
		Step(true, true, 12f, targetId: 27, deltaSeconds: 0.1f);
		WeaponEngagementPoseOutput suppressed = Step(true, true, 12f, targetId: 27, suppressed: true, deltaSeconds: 0.1f);
		Assert.That(suppressed.Reason, Is.EqualTo(WeaponPoseDecisionReason.Suppressed));
		Assert.That(suppressed.IsCurrentFirePoseRangeValid, Is.False);

		WeaponEngagementPoseOutput resumed = Step(true, true, 12f, targetId: 27);
		AssertPose(resumed, WeaponPoseState.HipFire, WeaponPoseDecisionReason.FarAcquire);
		Assert.That(resumed.AcquireRemainingSeconds, Is.EqualTo(c_AcquireSeconds).Within(0.001f));
	}

	[Test]
	public void WeaponActionBusy_Aiming_LowersToHipFire()
	{
		AimAt(12f, targetId: 33);
		Assert.That(m_CurrentPose, Is.EqualTo(WeaponPoseState.Aiming));

		WeaponEngagementPoseOutput reload = Step(
			true,
			true,
			12f,
			targetId: 33,
			suppressed: true,
			weaponActionBusy: true,
			deltaSeconds: 0.1f);
		AssertPose(reload, WeaponPoseState.HipFire, WeaponPoseDecisionReason.Suppressed);
		Assert.That(reload.IsCurrentFirePoseRangeValid, Is.False);
		Assert.That(reload.IsObservationActive, Is.False);
	}

	[Test]
	public void WeaponActionBusy_Aiming_WithManualHold_LowersToManualPose()
	{
		AimAt(12f, targetId: 36);
		Assert.That(m_CurrentPose, Is.EqualTo(WeaponPoseState.Aiming));
		SetManual(WeaponPoseState.HighReady, _hold: true);

		WeaponEngagementPoseOutput reload = Step(
			true,
			true,
			12f,
			targetId: 36,
			suppressed: true,
			weaponActionBusy: true,
			deltaSeconds: 0.1f);
		AssertPose(reload, WeaponPoseState.HighReady, WeaponPoseDecisionReason.Suppressed);
		Assert.That(reload.IsCurrentFirePoseRangeValid, Is.False);
	}

	[Test]
	public void WeaponActionBusy_NonAimingPose_IsPreserved()
	{
		SetCurrentPose(WeaponPoseState.HighReady);
		WeaponEngagementPoseOutput reload = Step(
			true,
			true,
			5f,
			targetId: 34,
			suppressed: true,
			weaponActionBusy: true,
			deltaSeconds: 0.1f);
		AssertPose(reload, WeaponPoseState.HighReady, WeaponPoseDecisionReason.Suppressed);
	}

	[Test]
	public void NonWeaponSuppression_Aiming_KeepsCurrentPose()
	{
		AimAt(12f, targetId: 35);
		WeaponEngagementPoseOutput suppressed = Step(
			true,
			true,
			12f,
			targetId: 35,
			suppressed: true,
			weaponActionBusy: false,
			deltaSeconds: 0.1f);
		AssertPose(suppressed, WeaponPoseState.Aiming, WeaponPoseDecisionReason.Suppressed);
	}

	[Test]
	public void EquipOrCacheReset_DoesNotReuseOldDistanceHistory()
	{
		Step(true, true, 5f, targetId: 28);
		m_State = default;
		WeaponEngagementPoseOutput output = Step(true, true, 12f, targetId: 28);
		AssertPose(output, WeaponPoseState.HipFire, WeaponPoseDecisionReason.FarAcquire);
		Assert.That(output.IsCurrentFirePoseRangeValid, Is.False);
	}

	[Test]
	public void Boundaries_EnterAndExitUseBakedThresholds()
	{
		WeaponEngagementPoseOutput close = Step(true, true, c_EnterHipMeters, targetId: 29);
		AssertPose(close, WeaponPoseState.HipFire, WeaponPoseDecisionReason.CloseHipFire);

		m_State = default;
		WeaponEngagementPoseOutput justFar = Step(true, true, c_EnterHipMeters + c_BoundaryEpsilon, targetId: 30);
		AssertPose(justFar, WeaponPoseState.HipFire, WeaponPoseDecisionReason.FarAcquire);

		m_State = default;
		Step(true, true, 5f, targetId: 31);
		WeaponEngagementPoseOutput bandEdge = Step(true, true, c_ExitHipMeters, targetId: 31);
		AssertPose(bandEdge, WeaponPoseState.HipFire, WeaponPoseDecisionReason.CloseHipFire);

		WeaponEngagementPoseOutput beyond = Step(true, true, c_ExitHipMeters + c_BoundaryEpsilon, targetId: 31);
		AssertPose(beyond, WeaponPoseState.HipFire, WeaponPoseDecisionReason.FarAcquire);

		m_State = default;
		AimAt(12f, targetId: 32);
		WeaponEngagementPoseOutput aimEnterEdge = Step(true, true, c_EnterHipMeters + c_BoundaryEpsilon, targetId: 32);
		AssertPose(aimEnterEdge, WeaponPoseState.Aiming, WeaponPoseDecisionReason.FarAiming);
		WeaponEngagementPoseOutput aimEnter = Step(true, true, c_EnterHipMeters, targetId: 32);
		AssertPose(aimEnter, WeaponPoseState.HipFire, WeaponPoseDecisionReason.CloseHipFire);
	}

	[Test]
	public void InvalidCacheOrDistance_ReturnsSafeHipFireWithoutFireRight()
	{
		WeaponEngagementPoseOutput badDistance = Step(true, true, -1f, targetId: 33);
		AssertPose(badDistance, WeaponPoseState.HipFire, WeaponPoseDecisionReason.InvalidRange);
		Assert.That(badDistance.IsCurrentFirePoseRangeValid, Is.False);

		m_State = default;
		WeaponEngagementPoseOutput badThresholds = Evaluate(
			hasSelected: true,
			hasEngageable: true,
			targetId: 34,
			distanceSquared: 25f,
			enterHipSquared: 0f,
			exitHipSquared: 0f);
		AssertPose(badThresholds, WeaponPoseState.HipFire, WeaponPoseDecisionReason.InvalidRange);
		Assert.That(badThresholds.IsCurrentFirePoseRangeValid, Is.False);
	}

	[Test]
	public void Observation_NoTarget_UsesVisualAiming_ButDeniesFire()
	{
		m_ObservationRequested = true;
		WeaponEngagementPoseOutput output = Step(false, false, -1f);
		AssertPose(output, WeaponPoseState.Aiming, WeaponPoseDecisionReason.ManualObservation);
		Assert.That(output.IsObservationActive, Is.True);
		Assert.That(output.Phase, Is.EqualTo(WeaponEngagementPhase.Observe));
		Assert.That(output.IsCurrentFirePoseRangeValid, Is.False);
		Assert.That(output.ClearObservationRequest, Is.False);
	}

	[Test]
	public void Observation_SelectedTargetWithoutAimPoint_DoesNotExitOrAuthorizeFire()
	{
		m_ObservationRequested = true;
		WeaponEngagementPoseOutput output = Step(true, false, -1f);
		AssertPose(output, WeaponPoseState.Aiming, WeaponPoseDecisionReason.ManualObservation);
		Assert.That(output.IsObservationActive, Is.True);
		Assert.That(output.IsCurrentFirePoseRangeValid, Is.False);
	}

	[Test]
	public void Observation_CloseEngageableTarget_ExitsToHipFire()
	{
		m_ObservationRequested = true;
		Step(false, false, -1f);
		WeaponEngagementPoseOutput output = Step(true, true, 5f, targetId: 40);
		AssertPose(output, WeaponPoseState.HipFire, WeaponPoseDecisionReason.CloseHipFire);
		Assert.That(output.IsObservationActive, Is.False);
		Assert.That(output.ClearObservationRequest, Is.True);
		Assert.That(m_ObservationRequested, Is.False);
		Assert.That(output.IsCurrentFirePoseRangeValid, Is.True);
	}

	[Test]
	public void Observation_FarEngageableTarget_ExitsDirectlyToCombatAiming()
	{
		m_ObservationRequested = true;
		Step(false, false, -1f);
		WeaponEngagementPoseOutput output = Step(true, true, 12f, targetId: 41);
		AssertPose(output, WeaponPoseState.Aiming, WeaponPoseDecisionReason.FarAiming);
		Assert.That(output.Phase, Is.EqualTo(WeaponEngagementPhase.Aiming));
		Assert.That(output.IsObservationActive, Is.False);
		Assert.That(output.ClearObservationRequest, Is.True);
		Assert.That(output.IsCurrentFirePoseRangeValid, Is.True);
		Assert.That(output.AcquireRemainingSeconds, Is.EqualTo(0f),
			"Observation → far target must not run the 0.15 s HipFire acquire stage");
	}

	[Test]
	public void Observation_LostNewlyFoundTarget_ReturnsHipFire_DoesNotResumeObservation()
	{
		m_ObservationRequested = true;
		Step(false, false, -1f);
		Step(true, true, 12f, targetId: 42);
		WeaponEngagementPoseOutput lost = Step(false, false, -1f);
		AssertPose(lost, WeaponPoseState.HipFire, WeaponPoseDecisionReason.LostLos);
		Assert.That(lost.IsObservationActive, Is.False);
		WeaponEngagementPoseOutput later = Step(false, false, -1f, deltaSeconds: 2f);
		AssertPose(later, WeaponPoseState.HipFire, WeaponPoseDecisionReason.NoTarget);
	}

	[Test]
	public void Observation_SuppressedOrBusy_ClearsRequest_AndDoesNotAdvanceCombatTimer()
	{
		m_ObservationRequested = true;
		Step(false, false, -1f);
		WeaponEngagementPoseOutput suppressed = Step(false, false, -1f, suppressed: true);
		Assert.That(suppressed.Reason, Is.EqualTo(WeaponPoseDecisionReason.Suppressed));
		Assert.That(suppressed.ClearObservationRequest, Is.True);
		Assert.That(m_ObservationRequested, Is.False);
		WeaponEngagementPoseOutput later = Step(false, false, -1f);
		AssertPose(later, WeaponPoseState.HipFire, WeaponPoseDecisionReason.NoTarget);
	}

	[Test]
	public void Observation_RepeatedSameInput_DoesNotChangeDecision()
	{
		m_ObservationRequested = true;
		WeaponEngagementPoseOutput first = Step(false, false, -1f);
		WeaponEngagementPoseOutput second = Step(false, false, -1f, deltaSeconds: 0.05f);
		Assert.That(second.Pose, Is.EqualTo(first.Pose));
		Assert.That(second.Phase, Is.EqualTo(first.Phase));
		Assert.That(second.Reason, Is.EqualTo(first.Reason));
		Assert.That(second.IsObservationActive, Is.EqualTo(first.IsObservationActive));
		Assert.That(m_ObservationRequested, Is.True);
	}

	[Test]
	public void ManualCombatAimRequest_IsNotObservation_AndWithoutTargetReturnsHipFire()
	{
		SetManual(WeaponPoseState.Aiming, _hold: false);
		WeaponEngagementPoseOutput output = Step(false, false, -1f);
		AssertPose(output, WeaponPoseState.HipFire, WeaponPoseDecisionReason.NoTarget);
		Assert.That(output.IsObservationActive, Is.False);
	}

	[Test]
	public void CloseTarget_PolicyOnlySelectsHipFire_DoesNotReturnFireCommand()
	{
		WeaponEngagementPoseOutput output = Step(true, true, 5f, targetId: 43);
		Assert.That(output.Pose, Is.EqualTo(WeaponPoseState.HipFire));
		Assert.That(output.IsCurrentFirePoseRangeValid, Is.True);
		Assert.That(m_State.IsAiming, Is.False);
		Assert.That(typeof(WeaponEngagementPosePolicy).GetMethod("StartFiring"), Is.Null,
			"policy must not expose a fire command");
	}

	[Test]
	public void ProximityBlock_WinsOverCloseHipFireAndObservation()
	{
		m_ObservationRequested = true;
		SetCurrentPose(WeaponPoseState.HighReady);
		WeaponEngagementPoseOutput output = Step(true, true, 5f, suppressed: true, targetId: 44);
		AssertPose(output, WeaponPoseState.HighReady, WeaponPoseDecisionReason.Suppressed);
		Assert.That(output.IsObservationActive, Is.False);
		Assert.That(output.IsCurrentFirePoseRangeValid, Is.False);
		Assert.That(m_ObservationRequested, Is.False);
	}

	[Test]
	public void SpecialPose_KeepsExistingPoseAndRules()
	{
		SetManual(WeaponPoseState.Aiming, _hold: false);
		SetCurrentPose(WeaponPoseState.Aiming);
		m_ObservationRequested = true;
		WeaponEngagementPoseOutput output = Step(false, false, -1f, special: true);
		AssertPose(output, WeaponPoseState.Aiming, WeaponPoseDecisionReason.SpecialPose);
		Assert.That(output.IsCurrentFirePoseRangeValid, Is.True);
		Assert.That(output.IsObservationActive, Is.False);
		Assert.That(m_ObservationRequested, Is.False);
	}

	[Test]
	public void RangeHelper_UsesFallbackMinimumCapAndHysteresis()
	{
		Assert.That(WeaponPoseRangeMath.ResolveEnterHipMeters(0f, 0f), Is.EqualTo(6f).Within(0.001f));
		Assert.That(WeaponPoseRangeMath.ResolveEnterHipMeters(-1f, -1f), Is.EqualTo(6f).Within(0.001f));
		Assert.That(WeaponPoseRangeMath.ResolveEnterHipMeters(2f, 100f), Is.EqualTo(3f).Within(0.001f));
		Assert.That(WeaponPoseRangeMath.ResolveEnterHipMeters(10f, 4f), Is.EqualTo(4f).Within(0.001f));
		Assert.That(WeaponPoseRangeMath.ResolveEnterHipMeters(8f, 0f), Is.EqualTo(8f).Within(0.001f));
		float enter = WeaponPoseRangeMath.ResolveEnterHipMeters(6f, 100f);
		Assert.That(WeaponPoseRangeMath.ResolveExitHipMeters(enter), Is.EqualTo(enter * 1.15f).Within(0.001f));
	}

	[Test]
	public void AutoResolver_UsesTheSameBordersAsThePolicy()
	{
		var cache = new WeaponPoseAutoCapabilityCache
		{
			HipFirePreferredMeters = 6f,
			HipFireMaxMeters = 0f,
		};

		float enter = WeaponPoseRangeMath.ResolveEnterHipMeters(6f, 0f);
		float exit = WeaponPoseRangeMath.ResolveExitHipMeters(enter);
		Assert.That(enter, Is.EqualTo(6f).Within(0.001f));

		Assert.That(
			WeaponAutoPoseResolver.Resolve(in cache, new WeaponAutoPoseContext
			{
				HasTarget = true,
				DistanceMeters = enter,
				CurrentPose = WeaponPoseState.HipFire,
			}),
			Is.EqualTo(WeaponPoseState.HipFire));
		Assert.That(
			WeaponAutoPoseResolver.Resolve(in cache, new WeaponAutoPoseContext
			{
				HasTarget = true,
				DistanceMeters = exit,
				CurrentPose = WeaponPoseState.HipFire,
			}),
			Is.EqualTo(WeaponPoseState.HipFire));
		Assert.That(
			WeaponAutoPoseResolver.Resolve(in cache, new WeaponAutoPoseContext
			{
				HasTarget = true,
				DistanceMeters = exit + 0.2f,
				CurrentPose = WeaponPoseState.HipFire,
			}),
			Is.EqualTo(WeaponPoseState.Aiming));
		Assert.That(
			WeaponAutoPoseResolver.Resolve(in cache, new WeaponAutoPoseContext
			{
				HasTarget = true,
				DistanceMeters = enter + 0.2f,
				CurrentPose = WeaponPoseState.Aiming,
			}),
			Is.EqualTo(WeaponPoseState.Aiming));
		Assert.That(
			WeaponAutoPoseResolver.Resolve(in cache, new WeaponAutoPoseContext
			{
				HasTarget = false,
				DistanceMeters = 0f,
				HasCombatAlert = true,
				CurrentPose = WeaponPoseState.Aiming,
			}),
			Is.EqualTo(WeaponPoseState.HipFire),
			"Auto without a target must stay calm HipFire");
	}

	[Test]
	public void StationaryNearAim_EvaluatesWithoutDirtyFlagOrCombatOverride()
	{
		var input = new PresentationApplyPolicy.IkInput
		{
			Alive = true,
			IkActive = true,
			Lod = PresentationLodBand.Near,
			SecondsSinceLastIk = 10f,
		};

		Assert.That(PresentationApplyPolicy.ShouldEvaluateAim(input), Is.True,
			"a stationary combat unit must keep updating torso aim without an external combat-relevance flag");
	}

	[Test]
	public void StationaryNormalAim_UsesAimClockInsteadOfIkClock()
	{
		var input = new PresentationApplyPolicy.IkInput
		{
			Alive = true,
			IkActive = true,
			Lod = PresentationLodBand.Normal,
			SecondsSinceLastIk = 10f,
			SecondsSinceLastAim = 0.04f,
		};

		Assert.That(PresentationApplyPolicy.ShouldEvaluateAim(input), Is.False,
			"Normal LOD must respect its own 0.08 s aim interval");
		input.SecondsSinceLastAim = 0.09f;
		Assert.That(PresentationApplyPolicy.ShouldEvaluateAim(input), Is.True,
			"frequent hand IK updates must not replace the aim timestamp");
	}

	private void SetManual(WeaponPoseState _pose, bool _hold)
	{
		m_ManualPose = _pose;
		m_ManualHold = _hold;
	}

	private void SetCurrentPose(WeaponPoseState _pose)
	{
		m_CurrentPose = _pose;
		m_LastPose = _pose;
	}

	private void AimAt(float _distanceMeters, int targetId)
	{
		Step(true, true, _distanceMeters, targetId: targetId);
		Step(true, true, _distanceMeters, targetId: targetId, deltaSeconds: c_AcquireSeconds);
	}

	private WeaponEngagementPoseOutput Step(
		bool hasSelected,
		bool hasEngageable,
		float distanceMeters,
		int targetId = 0,
		float deltaSeconds = 0f,
		bool suppressed = false,
		bool special = false,
		bool weaponActionBusy = false)
	{
		m_Time += deltaSeconds;
		float distanceSquared = hasEngageable && distanceMeters >= 0f
			? distanceMeters * distanceMeters
			: -1f;
		return Evaluate(
			hasSelected,
			hasEngageable,
			targetId,
			distanceSquared,
			c_EnterHipMeters * c_EnterHipMeters,
			c_ExitHipMeters * c_ExitHipMeters,
			suppressed,
			special,
			weaponActionBusy);
	}

	private WeaponEngagementPoseOutput Evaluate(
		bool hasSelected,
		bool hasEngageable,
		int targetId,
		float distanceSquared,
		float enterHipSquared,
		float exitHipSquared,
		bool suppressed = false,
		bool special = false,
		bool weaponActionBusy = false)
	{
		var input = new WeaponEngagementPoseInput
		{
			HasSelectedTarget = hasSelected,
			HasEngageableTarget = hasEngageable,
			TargetId = targetId,
			DistanceSquared = distanceSquared,
			ObservationRequested = m_ObservationRequested,
			Suppressed = suppressed,
			WeaponActionBusy = weaponActionBusy,
			Peaceful = m_Peaceful,
			SpecialPose = special,
			ManualHoldRequested = m_ManualHold,
			ManualPose = m_ManualPose,
			CurrentPose = m_CurrentPose,
			EnterHipSquared = enterHipSquared,
			ExitHipSquared = exitHipSquared,
			AcquireSeconds = c_AcquireSeconds,
			TimeSeconds = m_Time,
		};

		WeaponEngagementPoseOutput output = WeaponEngagementPosePolicy.Evaluate(in input, ref m_State);
		if (output.ClearObservationRequest)
			m_ObservationRequested = false;
		if (output.ExitPeaceful)
			m_Peaceful = false;
		m_CurrentPose = output.Pose;
		m_LastPose = output.Pose;
		return output;
	}

	private static void AssertPose(
		in WeaponEngagementPoseOutput _output,
		WeaponPoseState _pose,
		WeaponPoseDecisionReason _reason)
	{
		Assert.That(_output.Pose, Is.EqualTo(_pose), "pose");
		Assert.That(_output.Reason, Is.EqualTo(_reason), "reason");
	}
}
