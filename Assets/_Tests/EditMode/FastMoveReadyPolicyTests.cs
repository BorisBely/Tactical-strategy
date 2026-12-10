using NUnit.Framework;

/// <summary>
/// Deterministic EditMode suite for the run/sprint fast-move readiness policy (plan 2 §16.2).
/// Pure struct only: no scene, no physics, no ready layer.
/// </summary>
public sealed class FastMoveReadyPolicyTests
{
	private FastMoveReadyPolicy m_Policy;

	[SetUp]
	public void SetUp()
	{
		m_Policy = default;
	}

	[Test]
	public void Begin_FromEachWantedMode_SavesSnapshotOnce()
	{
		WeaponPoseMode[] modes =
		{
			WeaponPoseMode.LowReady,
			WeaponPoseMode.HighReady,
			WeaponPoseMode.Aiming,
			WeaponPoseMode.HipFire,
			WeaponPoseMode.Auto,
		};

		foreach (WeaponPoseMode mode in modes)
		{
			m_Policy = default;
			FastMovePolicyDecision decision = Begin(mode);
			Assert.That(decision, Is.EqualTo(FastMovePolicyDecision.Begin), mode.ToString());
			Assert.That(m_Policy.IsActive, Is.True, mode.ToString());
			Assert.That(m_Policy.HasSnapshot, Is.True, mode.ToString());
			Assert.That(m_Policy.SavedWantedMode, Is.EqualTo(mode), mode.ToString());
			Assert.That(m_Policy.BeginCount, Is.EqualTo(1), mode.ToString());
		}
	}

	[Test]
	public void Begin_FromNotReady_LocksWithoutUselessPoseRestore()
	{
		Begin(WeaponPoseMode.Auto, peaceful: true);

		FastMoveEndResult end = m_Policy.End(FastMoveExitReason.WalkOrder);

		Assert.That(end.Decision, Is.EqualTo(FastMoveEndDecision.Restore));
		Assert.That(end.RestoreMode, Is.EqualTo(WeaponPoseMode.Auto));
		Assert.That(end.RestorePeacefulNotReady, Is.True);
	}

	[Test]
	public void Begin_Repeated_DoesNotOverwriteSnapshotOrEmitTransition()
	{
		Begin(WeaponPoseMode.LowReady);
		Begin(WeaponPoseMode.HighReady);
		Begin(WeaponPoseMode.Aiming);

		Assert.That(m_Policy.SavedWantedMode, Is.EqualTo(WeaponPoseMode.LowReady));
		Assert.That(m_Policy.BeginCount, Is.EqualTo(1));
		Assert.That(m_Policy.Keep(), Is.EqualTo(FastMovePolicyDecision.Keep));
	}

	[Test]
	public void RunToSprint_KeepsLockAndSnapshot()
	{
		Begin(WeaponPoseMode.Aiming);
		Assert.That(m_Policy.Keep(), Is.EqualTo(FastMovePolicyDecision.Keep));
		Assert.That(m_Policy.IsActive, Is.True);
		Assert.That(m_Policy.SavedWantedMode, Is.EqualTo(WeaponPoseMode.Aiming));
	}

	[Test]
	public void SprintToRun_KeepsLockAndSnapshot()
	{
		Begin(WeaponPoseMode.HipFire);
		Assert.That(m_Policy.Keep(), Is.EqualTo(FastMovePolicyDecision.Keep));
		Assert.That(m_Policy.IsActive, Is.True);
		Assert.That(m_Policy.SavedWantedMode, Is.EqualTo(WeaponPoseMode.HipFire));
	}

	[Test]
	public void ContiguousFastSegments_DoNotExit()
	{
		Begin(WeaponPoseMode.LowReady);
		m_Policy.Keep();
		m_Policy.Keep();
		m_Policy.Keep();

		Assert.That(m_Policy.IsActive, Is.True);
		Assert.That(m_Policy.BeginCount, Is.EqualTo(1));
		Assert.That(m_Policy.ExitRestoreCount, Is.Zero);
		Assert.That(m_Policy.ClearCount, Is.Zero);
	}

	[Test]
	public void FastToWalk_ExitsOnceAndRestoresWantedMode()
	{
		Begin(WeaponPoseMode.HighReady);

		FastMoveEndResult first = m_Policy.End(FastMoveExitReason.WalkOrder);
		FastMoveEndResult second = m_Policy.End(FastMoveExitReason.WalkOrder);

		Assert.That(first.Decision, Is.EqualTo(FastMoveEndDecision.Restore));
		Assert.That(first.RestoreMode, Is.EqualTo(WeaponPoseMode.HighReady));
		Assert.That(second.Decision, Is.EqualTo(FastMoveEndDecision.None));
		Assert.That(m_Policy.ExitRestoreCount, Is.EqualTo(1));
	}

	[Test]
	public void FinalArrival_ExitsOnce()
	{
		Begin(WeaponPoseMode.Auto);
		Assert.That(m_Policy.End(FastMoveExitReason.Arrived).Decision,
			Is.EqualTo(FastMoveEndDecision.Restore));
		Assert.That(m_Policy.End(FastMoveExitReason.Arrived).Decision,
			Is.EqualTo(FastMoveEndDecision.None));
		Assert.That(m_Policy.ExitRestoreCount, Is.EqualTo(1));
	}

	[Test]
	public void RepeatedExit_IsNoOp()
	{
		Begin(WeaponPoseMode.HipFire);
		m_Policy.End(FastMoveExitReason.HardStop);
		m_Policy.End(FastMoveExitReason.HardStop);
		m_Policy.End(FastMoveExitReason.Arrived);

		Assert.That(m_Policy.ExitRestoreCount, Is.EqualTo(1));
		Assert.That(m_Policy.ClearCount, Is.Zero);
		Assert.That(m_Policy.IsActive, Is.False);
	}

	[Test]
	public void ShortNavPending_DoesNotRestore()
	{
		Begin(WeaponPoseMode.LowReady);
		m_Policy.Keep();

		Assert.That(m_Policy.IsActive, Is.True);
		Assert.That(m_Policy.HasSnapshot, Is.True);
		Assert.That(m_Policy.ExitRestoreCount, Is.Zero);
	}

	[Test]
	public void IntentionalWait_ExitsAndNextFastTakesNewSnapshot()
	{
		Begin(WeaponPoseMode.LowReady);
		FastMoveEndResult wait = m_Policy.End(FastMoveExitReason.RouteWait);
		Assert.That(wait.Decision, Is.EqualTo(FastMoveEndDecision.Restore));

		Begin(WeaponPoseMode.HipFire);
		Assert.That(m_Policy.SavedWantedMode, Is.EqualTo(WeaponPoseMode.HipFire));
		Assert.That(m_Policy.BeginCount, Is.EqualTo(2));
	}

	[Test]
	public void PlayerReady_ClearsSnapshotAndRequestsHipFire()
	{
		Begin(WeaponPoseMode.Aiming);

		FastMoveEndResult end = m_Policy.End(FastMoveExitReason.PlayerReady);
		Assert.That(end.Decision, Is.EqualTo(FastMoveEndDecision.Clear));
		Assert.That(m_Policy.PlayerInterruptCount, Is.EqualTo(1));
		Assert.That(m_Policy.IsActive, Is.False);
		Assert.That(m_Policy.HasSnapshot, Is.False);

		Begin(WeaponPoseMode.HipFire);
		Assert.That(m_Policy.SavedWantedMode, Is.EqualTo(WeaponPoseMode.HipFire));
	}

	[Test]
	public void PlayerFire_ClearsSnapshotAndRequestsHipFire()
	{
		Begin(WeaponPoseMode.HighReady);
		FastMoveEndResult end = m_Policy.End(FastMoveExitReason.PlayerFire);

		Assert.That(end.Decision, Is.EqualTo(FastMoveEndDecision.Clear));
		Assert.That(m_Policy.PlayerInterruptCount, Is.EqualTo(1));
	}

	[Test]
	public void AutomaticReadyOrFire_DoesNotCreatePlayerInterrupt()
	{
		Begin(WeaponPoseMode.LowReady);
		m_Policy.Keep();
		m_Policy.Keep();
		m_Policy.End(FastMoveExitReason.WalkOrder);

		Assert.That(m_Policy.PlayerInterruptCount, Is.Zero);
	}

	[Test]
	public void PeacefulNotReadyEntry_DoesNotCreateReadyInterrupt()
	{
		Begin(WeaponPoseMode.Auto, peaceful: true);
		FastMoveEndResult end = m_Policy.End(FastMoveExitReason.Arrived);

		Assert.That(m_Policy.PlayerInterruptCount, Is.Zero);
		Assert.That(end.RestorePeacefulNotReady, Is.True);
	}

	[Test]
	public void FormationFacingReady_DoesNotCreatePlayerInterrupt()
	{
		Begin(WeaponPoseMode.HighReady);
		m_Policy.Keep();
		m_Policy.End(FastMoveExitReason.Arrived);

		Assert.That(m_Policy.PlayerInterruptCount, Is.Zero);
	}

	[Test]
	public void UnarmedReadyOrFire_DoesNotInterruptMovement()
	{
		FastMovePolicyDecision decision = m_Policy.Begin(
			WeaponPoseMode.HighReady,
			false,
			_hasWeapon: false,
			_isAlive: true,
			_isMounted: false,
			_isExhausted: false);

		Assert.That(decision, Is.EqualTo(FastMovePolicyDecision.Skipped));
		Assert.That(m_Policy.IsActive, Is.False);
		Assert.That(m_Policy.End(FastMoveExitReason.PlayerReady).Decision,
			Is.EqualTo(FastMoveEndDecision.None));
		Assert.That(m_Policy.PlayerInterruptCount, Is.Zero);
	}

	[Test]
	public void Exhaustion_ExitsToWalkAndDoesNotAutoResume()
	{
		Begin(WeaponPoseMode.Auto);
		FastMoveEndResult end = m_Policy.End(FastMoveExitReason.Exhausted);

		Assert.That(end.Decision, Is.EqualTo(FastMoveEndDecision.Restore));
		Assert.That(m_Policy.IsActive, Is.False);
		Assert.That(m_Policy.Keep(), Is.EqualTo(FastMovePolicyDecision.None));
	}

	[Test]
	public void AlreadyExhaustedFastRequest_NormalizesToWalkBeforeLock()
	{
		FastMovePolicyDecision decision = m_Policy.Begin(
			WeaponPoseMode.HipFire,
			false,
			_hasWeapon: true,
			_isAlive: true,
			_isMounted: false,
			_isExhausted: true);

		Assert.That(decision, Is.EqualTo(FastMovePolicyDecision.NormalizeToWalk));
		Assert.That(m_Policy.IsActive, Is.False);
		Assert.That(m_Policy.BeginCount, Is.Zero);
	}

	[Test]
	public void WeaponChangedOrLifeOrMount_ClearsWithoutOldPoseRestore()
	{
		FastMoveExitReason[] clearReasons =
		{
			FastMoveExitReason.WeaponChanged,
			FastMoveExitReason.Life,
			FastMoveExitReason.Mount,
		};

		foreach (FastMoveExitReason reason in clearReasons)
		{
			m_Policy = default;
			Begin(WeaponPoseMode.Aiming);
			FastMoveEndResult end = m_Policy.End(reason);
			Assert.That(end.Decision, Is.EqualTo(FastMoveEndDecision.Clear), reason.ToString());
			Assert.That(m_Policy.IsActive, Is.False, reason.ToString());
			Assert.That(m_Policy.HasSnapshot, Is.False, reason.ToString());
		}
	}

	[Test]
	public void BlockingAction_DoesNotLetSnapshotOverrideActionPose()
	{
		Begin(WeaponPoseMode.Aiming);
		FastMoveEndResult end = m_Policy.End(FastMoveExitReason.BlockingAction);

		Assert.That(end.Decision, Is.EqualTo(FastMoveEndDecision.Clear));
		Assert.That(m_Policy.ExitRestoreCount, Is.Zero);
	}

	[Test]
	public void ObserveOnEnter_IsCancelledAndNotRestored()
	{
		Begin(WeaponPoseMode.Auto);
		FastMoveEndResult end = m_Policy.End(FastMoveExitReason.Arrived);

		Assert.That(end.RestoreMode, Is.EqualTo(WeaponPoseMode.Auto));
		Assert.That(end.RestorePeacefulNotReady, Is.False);
	}

	[Test]
	public void ProximityDuringLock_DoesNotOverrideNotReady()
	{
		WeaponPoseState pose = FastMovePoseOverlay.Resolve(
			_fastLocked: true,
			_prone: true,
			_peacefulNotReady: false,
			_proximityBlocked: true,
			_policyPose: WeaponPoseState.HipFire,
			_peacefulHoldPose: WeaponPoseState.NotReady);

		Assert.That(pose, Is.EqualTo(WeaponPoseState.NotReady));
	}

	[Test]
	public void ExitWithActiveProximity_LetsNormalPriorityProduceHighReady()
	{
		WeaponPoseState pose = FastMovePoseOverlay.Resolve(
			_fastLocked: false,
			_prone: false,
			_peacefulNotReady: false,
			_proximityBlocked: true,
			_policyPose: WeaponPoseState.HipFire,
			_peacefulHoldPose: WeaponPoseState.NotReady);

		Assert.That(pose, Is.EqualTo(WeaponPoseState.HighReady));
	}

	[Test]
	public void RestoreRequestsWantedMode_NotOldEffectiveAiming()
	{
		Begin(WeaponPoseMode.HighReady);
		FastMoveEndResult end = m_Policy.End(FastMoveExitReason.Arrived);

		Assert.That(end.RestoreMode, Is.EqualTo(WeaponPoseMode.HighReady));
		Assert.That(end.RestoreMode, Is.Not.EqualTo(WeaponPoseMode.Aiming));
	}

	[Test]
	public void InterruptThenNewFastMove_TakesFreshHipFireSnapshot()
	{
		Begin(WeaponPoseMode.Aiming);
		m_Policy.End(FastMoveExitReason.PlayerReady);
		Begin(WeaponPoseMode.HipFire);

		Assert.That(m_Policy.SavedWantedMode, Is.EqualTo(WeaponPoseMode.HipFire));
		Assert.That(m_Policy.BeginCount, Is.EqualTo(2));
	}

	[Test]
	public void RepeatedIdenticalAutomaticRequest_HasNoNotificationsOrAllocations()
	{
		Begin(WeaponPoseMode.LowReady);
		int before = m_Policy.BeginCount;
		Begin(WeaponPoseMode.LowReady);
		Begin(WeaponPoseMode.LowReady);
		m_Policy.Keep();

		Assert.That(m_Policy.BeginCount, Is.EqualTo(before));
		Assert.That(m_Policy.SavedWantedMode, Is.EqualTo(WeaponPoseMode.LowReady));
		Assert.That(m_Policy.ExitRestoreCount, Is.Zero);
	}

	[Test]
	public void RestoreReasons_AreExplicitAndPlayerDoesNotRestore()
	{
		FastMoveExitReason[] restoreReasons =
		{
			FastMoveExitReason.Arrived,
			FastMoveExitReason.WalkOrder,
			FastMoveExitReason.Exhausted,
			FastMoveExitReason.HardStop,
			FastMoveExitReason.RouteWait,
			FastMoveExitReason.PendingCancelled,
			FastMoveExitReason.StanceChange,
		};

		foreach (FastMoveExitReason reason in restoreReasons)
			Assert.That(FastMoveReadyPolicy.ShouldRestore(reason), Is.True, reason.ToString());

		Assert.That(FastMoveReadyPolicy.ShouldRestore(FastMoveExitReason.PlayerReady), Is.False);
		Assert.That(FastMoveReadyPolicy.ShouldRestore(FastMoveExitReason.PlayerFire), Is.False);
		Assert.That(FastMoveReadyPolicy.ShouldRestore(FastMoveExitReason.BlockingAction), Is.False);
		Assert.That(FastMoveReadyPolicy.ShouldRestore(FastMoveExitReason.WeaponChanged), Is.False);
		Assert.That(FastMoveReadyPolicy.ShouldRestore(FastMoveExitReason.Life), Is.False);
		Assert.That(FastMoveReadyPolicy.ShouldRestore(FastMoveExitReason.Mount), Is.False);
	}

	private FastMovePolicyDecision Begin(
		WeaponPoseMode _mode,
		bool peaceful = false,
		bool hasWeapon = true,
		bool alive = true,
		bool mounted = false,
		bool exhausted = false)
	{
		return m_Policy.Begin(_mode, peaceful, hasWeapon, alive, mounted, exhausted);
	}
}
