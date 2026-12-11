using UnityEngine;

/// <summary>
/// Автоматический драйвер стрельбы: строит короткие/длинные серии с паузами и порогом прицела
/// вместо бесконечного удержания спуска. Заменяет <see cref="UnitWeaponAutoFireWhenAimed"/>.
/// Порядок выполнения: 54 (раньше FireController = 56).
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(54)]
public sealed class UnitWeaponFireDisciplineController : MonoBehaviour, IUnitWeaponCombatTick
{
	#region Serialized Fields
	[SerializeField] private UnitWeaponFireController m_FireController;
	[SerializeField] private UnitWeaponRuntime m_WeaponRuntime;
	[SerializeField] private UnitEquipment m_Equipment;
	[SerializeField] private TargetSelector m_TargetSelector;
	[SerializeField] private UnitCombatStats m_CombatStats;
	[SerializeField] private UnitIndividualTraits m_IndividualTraits;
	[SerializeField] private EngagementDecisionController m_EngagementDecision;

	[Header("Debug")]
	[SerializeField] private WeaponFireDisciplineMode m_DebugSelectedDiscipline = WeaponFireDisciplineMode.Auto;
	[SerializeField] private WeaponFireDisciplineMode m_DebugEffectiveDiscipline = WeaponFireDisciplineMode.Precision;
	[SerializeField] private WeaponFireMode m_DebugEffectiveFireMode = WeaponFireMode.SemiAuto;
	[SerializeField] private WeaponAimMode m_DebugEffectiveAimMode = WeaponAimMode.FullAim;
	[SerializeField, Range(0f, 1f)] private float m_DebugRequiredAimProgress = 1f;
	[SerializeField, Min(0)] private int m_DebugSeriesShotCount = 1;
	[SerializeField, Min(0)] private int m_DebugShotsFiredInSeries;
	[SerializeField, Min(0f)] private float m_DebugSeriesPauseSeconds;
	[SerializeField, Min(0f)] private float m_DebugPauseRemainingSeconds;
	[SerializeField] private string m_DebugPhase = "Idle";
	#endregion

	#region Private Fields
	private enum Phase
	{
		Idle = 0,
		Aiming = 1,
		Firing = 2,
		Pause = 3
	}

	private Phase m_Phase = Phase.Idle;
	private WeaponFireDisciplinePlan m_CurrentPlan;
	private bool m_HasPlan;
	private int m_ShotsFiredInSeries;
	private float m_PauseUntilTime;
	private Transform m_LastTarget;
	private Phase m_LastLoggedPhase = (Phase)(-1);
	private WeaponDefinition m_LastWeapon;
	private WeaponFireDisciplineDistanceBand m_LastDistanceBand;
	private bool m_HasDistanceBand;
	private WeaponPoseState m_LastPose;
	private bool m_LoggedPlan;
	private UnitEquippedWeaponPose m_EquippedPose;
	private UnitWeaponAimProgressController m_AimProgressController;
	private float m_AimingStartedTime;
	private float m_PauseStartedTime;
	private float m_AppliedPauseSeconds;
	private int m_LastImmediateDecisionFrame = -1;
	private EngagementDecision m_LastImmediateDecision = EngagementDecision.None;
	#endregion

	#region Public Properties
	public bool HasActivePlan => m_HasPlan;
	public WeaponFireDisciplinePlan CurrentPlan => m_CurrentPlan;
	public WeaponFireMode PlannedEffectiveFireMode => m_HasPlan ? m_CurrentPlan.EffectiveFireMode : WeaponFireMode.SemiAuto;
	public WeaponAimMode PlannedEffectiveAimMode => m_HasPlan ? m_CurrentPlan.EffectiveAimMode : WeaponAimMode.FullAim;
	public float PlannedRequiredAimProgress01 => m_HasPlan ? m_CurrentPlan.RequiredAimProgress01 : 1f;
	public int PlannedSeriesShotCount => m_HasPlan ? m_CurrentPlan.SeriesShotCount : 1;
	public float PlannedSeriesPauseSeconds => m_HasPlan ? m_CurrentPlan.SeriesPauseSeconds : 0f;
	public bool IsInSeriesPause => m_Phase == Phase.Pause;
	public int DebugShotsFiredInSeries => m_ShotsFiredInSeries;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (m_FireController == null)
			m_FireController = GetComponent<UnitWeaponFireController>();
		if (m_WeaponRuntime == null)
			m_WeaponRuntime = GetComponent<UnitWeaponRuntime>();
		if (m_Equipment == null)
			m_Equipment = GetComponent<UnitEquipment>();
		if (m_TargetSelector == null)
			m_TargetSelector = GetComponent<TargetSelector>();
		if (m_CombatStats == null)
			m_CombatStats = GetComponent<UnitCombatStats>();
		if (m_IndividualTraits == null)
			m_IndividualTraits = GetComponent<UnitIndividualTraits>();
		if (m_EquippedPose == null)
			m_EquippedPose = GetComponent<UnitEquippedWeaponPose>();
		if (m_AimProgressController == null)
			m_AimProgressController = GetComponent<UnitWeaponAimProgressController>();
		if (m_EngagementDecision == null)
			m_EngagementDecision = GetComponent<EngagementDecisionController>();
	}

	private void OnEnable()
	{
		if (m_FireController != null)
			m_FireController.ShotFired += HandleShotFired;
		if (m_TargetSelector != null)
			m_TargetSelector.SelectedTargetChanged += HandleSelectedTargetChanged;
		if (m_EngagementDecision != null)
			m_EngagementDecision.DecisionChanged += HandleEngagementDecisionChanged;

		m_LastTarget = m_TargetSelector != null ? m_TargetSelector.GetEngageableSelectedTarget() : null;
		RefreshDisciplineTickActivity();
	}

	private void OnDisable()
	{
		UnitWeaponCombatTickScheduler.Deactivate(this);
		if (m_FireController != null)
		{
			m_FireController.ShotFired -= HandleShotFired;
			m_FireController.ClearDisciplineBurstOverride();
			m_FireController.StopFiring();
		}

		if (m_TargetSelector != null)
			m_TargetSelector.SelectedTargetChanged -= HandleSelectedTargetChanged;
		if (m_EngagementDecision != null)
			m_EngagementDecision.DecisionChanged -= HandleEngagementDecisionChanged;

		ResetPlanState();
	}

	public void RunWeaponCombatTick(float _deltaTime)
	{
		if (PerformanceIsolation.DisableCombatStack)
		{
			RefreshDisciplineTickActivity();
			return;
		}
		if (!UnitLifeStateMath.AllowsCombatDecision(UnitLifeStateMath.Resolve(this)))
		{
			RefreshDisciplineTickActivity();
			return;
		}
		if (m_FireController == null || m_WeaponRuntime == null)
		{
			RefreshDisciplineTickActivity();
			return;
		}

		bool canEngage = CanEngage();
		if (!UnitWeaponCombatActivity.ShouldTickFireDiscipline(canEngage, (int)m_Phase))
		{
			LogPhaseIfChanged();
			RefreshDisciplineTickActivity();
			return;
		}

		if (!canEngage)
		{
			if (m_Phase != Phase.Idle || m_HasPlan || m_HasDistanceBand)
			{
				string reason = "noEngage";
				if (m_FireController != null && m_FireController.TryGetCannotEngageReason(out string block))
					reason = block;
				AbortSeries(reason, true);
			}

			LogPhaseIfChanged();
			RefreshDisciplineTickActivity();
			return;
		}

		if (HasSignificantContextChanged(out string contextReason))
			AbortSeries(contextReason);

		switch (m_Phase)
		{
			case Phase.Idle:
				BeginNewSeries();
				break;
			case Phase.Aiming:
				UpdateAimingPhase();
				break;
			case Phase.Firing:
				UpdateFiringPhase();
				break;
			case Phase.Pause:
				UpdatePausePhase();
				break;
		}

		RefreshDebug();
		LogPhaseIfChanged();
		RefreshDisciplineTickActivity();
	}
	#endregion

	#region Public Methods
	public bool TryGetAimGateOverride(out float _requiredAimProgress01, out WeaponAimMode _effectiveAimMode)
	{
		if (!m_HasPlan)
		{
			_requiredAimProgress01 = 1f;
			_effectiveAimMode = WeaponAimMode.FullAim;
			return false;
		}

		_requiredAimProgress01 = m_CurrentPlan.RequiredAimProgress01;
		_effectiveAimMode = m_CurrentPlan.EffectiveAimMode;
		return true;
	}

	public bool TryGetEffectiveFireModeOverride(out WeaponFireMode _effectiveFireMode)
	{
		if (!m_HasPlan)
		{
			_effectiveFireMode = WeaponFireMode.SemiAuto;
			return false;
		}

		_effectiveFireMode = m_CurrentPlan.EffectiveFireMode;
		return true;
	}

	public void InvalidateCurrentSeries()
	{
		AbortSeries("invalidated");
	}
	#endregion

	#region Private Methods
	private bool CanEngage()
	{
		return m_FireController != null && m_FireController.ShouldHoldVirtualTriggerIgnoringAim();
	}

	private void BeginNewSeries()
	{
		WeaponDefinition weaponDefinition = m_WeaponRuntime.CurrentWeaponDefinition;
		if (weaponDefinition == null || m_WeaponRuntime.RuntimeState == null)
			return;

		float distance = EstimateTargetDistanceMeters();
		WeaponFireMode selectedFireMode = m_WeaponRuntime.RuntimeState.SelectedFireMode;
		WeaponFireDisciplineMode selectedDiscipline = m_WeaponRuntime.SelectedFireDisciplineMode;

		m_CurrentPlan = WeaponFireDisciplinePlanner.CreatePlan(
			weaponDefinition,
			selectedFireMode,
			selectedDiscipline,
			distance,
			m_CombatStats,
			m_IndividualTraits,
			m_HasDistanceBand ? m_LastDistanceBand : null,
			false,
			m_WeaponRuntime.RuntimeState.EquippedAttachments);
		int ammo = CountReadyRounds();
		if (ammo > 0 && m_CurrentPlan.SeriesShotCount > ammo)
		{
			m_CurrentPlan = new WeaponFireDisciplinePlan(
				m_CurrentPlan.SelectedDiscipline,
				m_CurrentPlan.EffectiveDiscipline,
				m_CurrentPlan.EffectiveFireMode,
				m_CurrentPlan.EffectiveAimMode,
				m_CurrentPlan.RequiredAimProgress01,
				ammo,
				m_CurrentPlan.SeriesPauseSeconds,
				m_CurrentPlan.TargetDistanceMeters,
				m_CurrentPlan.Profile,
				m_CurrentPlan.DistanceBand,
				m_CurrentPlan.NormalizedDistance01,
				m_CurrentPlan.WorkingRangeMeters);
		}

		m_HasPlan = true;
		m_LastDistanceBand = m_CurrentPlan.DistanceBand;
		m_HasDistanceBand = true;
		m_LastWeapon = weaponDefinition;
		m_LastPose = ReadPose();
		m_ShotsFiredInSeries = 0;
		m_Phase = Phase.Aiming;
		m_AimingStartedTime = Time.time;
		m_LoggedPlan = false;
		LogPlanIfNeeded();
		LogCadenceEvent("event=plan " + BuildPlanPayload());

		if (m_CurrentPlan.EffectiveFireMode == WeaponFireMode.Burst)
		{
			m_FireController.ConfigureDisciplineBurstOverride(
				m_CurrentPlan.SeriesShotCount,
				m_CurrentPlan.SeriesPauseSeconds);
		}
		else
			m_FireController.ClearDisciplineBurstOverride();
	}

	private void UpdateAimingPhase()
	{
		if (!m_HasPlan)
		{
			m_Phase = Phase.Idle;
			return;
		}

		EquippedWeaponTransientState transientState = m_WeaponRuntime.TransientState;
		float aimProgress = transientState != null ? transientState.AimProgress01 : 0f;
		if (aimProgress < m_CurrentPlan.RequiredAimProgress01)
		{
			if (m_FireController.IsFiringCommandActive)
				m_FireController.StopFiring();
			return;
		}

		float waited = Time.time - m_AimingStartedTime;
		m_Phase = Phase.Firing;
		LogCadenceEvent(
			"event=aimed waited=" + UnitActionLog.F3(waited) +
			" aim=" + UnitActionLog.F2(aimProgress) +
			" needAim=" + UnitActionLog.F2(m_CurrentPlan.RequiredAimProgress01) +
			" aimTime=" + UnitActionLog.F3(CurrentAimTimeSeconds()) +
			" dist=" + UnitActionLog.F1(m_CurrentPlan.TargetDistanceMeters));
		m_FireController.StartFiring();
	}

	private void UpdateFiringPhase()
	{
		if (!m_HasPlan)
		{
			m_Phase = Phase.Idle;
			return;
		}

		if (m_CurrentPlan.EffectiveFireMode == WeaponFireMode.SemiAuto)
		{
			EquippedWeaponTransientState transientState = m_WeaponRuntime.TransientState;
			float aimProgress = transientState != null ? transientState.AimProgress01 : 0f;
			if (aimProgress >= m_CurrentPlan.RequiredAimProgress01)
			{
				if (!m_FireController.IsFiringCommandActive)
					m_FireController.StartFiring();
				else
					m_FireController.TryContinueHeldSemiFire();
			}
		}
		else if (!m_FireController.IsFiringCommandActive)
		{
			m_FireController.StartFiring();
		}

		if (m_ShotsFiredInSeries < m_CurrentPlan.SeriesShotCount)
			return;

		FinishSeriesAndEnterPause();
	}

	private void UpdatePausePhase()
	{
		float remaining = m_PauseUntilTime - Time.time;
		m_DebugPauseRemainingSeconds = Mathf.Max(0f, remaining);
		if (Time.time < m_PauseUntilTime)
			return;

		m_FireController.ClearDisciplineBurstOverride();
		m_HasPlan = false;
		m_Phase = Phase.Idle;
		LogCadenceEvent(
			"event=pauseEnd waited=" + UnitActionLog.F3(Time.time - m_PauseStartedTime) +
			" planned=" + UnitActionLog.F2(m_AppliedPauseSeconds));
	}

	private void FinishSeriesAndEnterPause()
	{
		if (m_Phase == Phase.Pause)
			return;

		m_FireController.StopFiring();
		float pause = m_HasPlan ? m_CurrentPlan.SeriesPauseSeconds : 0.35f;
		float jitter = Random.Range(0.85f, 1.2f);
		m_AppliedPauseSeconds = pause * jitter;
		m_PauseUntilTime = Time.time + m_AppliedPauseSeconds;
		m_PauseStartedTime = Time.time;
		m_Phase = Phase.Pause;
		m_DebugPauseRemainingSeconds = m_AppliedPauseSeconds;
		LogCadenceEvent(
			"event=pause planned=" + UnitActionLog.F2(pause) +
			" actual=" + UnitActionLog.F2(m_AppliedPauseSeconds) +
			" fired=" + m_ShotsFiredInSeries + "/" + (m_HasPlan ? m_CurrentPlan.SeriesShotCount : 0));
	}

	private void HandleShotFired(AmmoDefinition _ammo)
	{
		if (m_Phase != Phase.Firing || !m_HasPlan)
			return;

		m_ShotsFiredInSeries++;
		if (m_ShotsFiredInSeries >= m_CurrentPlan.SeriesShotCount)
			FinishSeriesAndEnterPause();
	}

	private void HandleSelectedTargetChanged(Transform _newSelectedTarget)
	{
		Transform engageable = m_TargetSelector != null ? m_TargetSelector.GetEngageableSelectedTarget() : null;
		if (engageable == m_LastTarget)
			return;

		m_LastTarget = engageable;
		m_HasDistanceBand = false;
		AbortSeries("targetSwitch");
		RefreshDisciplineTickActivity();
	}

	private void HandleEngagementDecisionChanged()
	{
		RefreshDisciplineTickActivity();

		if (m_EngagementDecision == null)
			return;

		EngagementDecision decision = m_EngagementDecision.CurrentDecision;
		if (Time.frameCount == m_LastImmediateDecisionFrame &&
		    decision == m_LastImmediateDecision)
			return;

		m_LastImmediateDecisionFrame = Time.frameCount;
		m_LastImmediateDecision = decision;

		RunWeaponCombatTick(0f);
		if (m_Phase == Phase.Aiming)
			UpdateAimingPhase();
	}

	private void RefreshDisciplineTickActivity()
	{
		bool canEngage = CanEngage();
		bool hasSelectedTarget = m_TargetSelector != null && m_TargetSelector.SelectedTarget != null;
		if (UnitWeaponCombatActivity.ShouldTickFireDiscipline(canEngage, (int)m_Phase) ||
		    hasSelectedTarget)
			UnitWeaponCombatTickScheduler.Activate(this);
		else
			UnitWeaponCombatTickScheduler.Deactivate(this);
	}

	private float EstimateTargetDistanceMeters()
	{
		Transform target = m_TargetSelector != null ? m_TargetSelector.GetEngageableSelectedTarget() : null;
		if (target == null)
			return 0f;

		EquippedWeapon weapon = m_Equipment != null ? m_Equipment.EquippedWeapon : null;
		Transform fireOrigin = weapon != null && weapon.FireOriginTransform != null
			? weapon.FireOriginTransform
			: transform;
		Vector3 targetPoint = m_TargetSelector.GetEngageableAimPointWorld();
		if (targetPoint == Vector3.zero)
			targetPoint = target.position;

		return Vector3.Distance(fireOrigin.position, targetPoint);
	}

	private void ResetPlanState()
	{
		m_Phase = Phase.Idle;
		m_HasPlan = false;
		m_ShotsFiredInSeries = 0;
		m_PauseUntilTime = 0f;
		m_DebugPauseRemainingSeconds = 0f;
		m_DebugPhase = "Idle";
		m_LoggedPlan = false;
	}

	private void AbortSeries(string _reason, bool _clearDistanceBand = false)
	{
		bool shouldLog = UnitActionLog.Enabled &&
		                 m_HasPlan &&
		                 (m_Phase == Phase.Aiming || m_Phase == Phase.Firing);
		if (shouldLog)
		{
			LogCadenceEvent(
				"event=abort reason=" + _reason +
				" phase=" + m_Phase +
				" fired=" + m_ShotsFiredInSeries + "/" + m_CurrentPlan.SeriesShotCount +
				" " + BuildPlanPayload());
		}

		m_FireController?.StopFiring();
		m_FireController?.ClearDisciplineBurstOverride();
		if (_clearDistanceBand)
			m_HasDistanceBand = false;
		ResetPlanState();
	}

	private bool HasSignificantContextChanged(out string _reason)
	{
		_reason = null;
		WeaponDefinition weapon = m_WeaponRuntime != null ? m_WeaponRuntime.CurrentWeaponDefinition : null;
		if (weapon != m_LastWeapon && m_LastWeapon != null)
		{
			m_HasDistanceBand = false;
			_reason = "weapon";
			return true;
		}

		WeaponPoseState pose = ReadPose();
		if (m_HasPlan && PoseBand(pose) != PoseBand(m_LastPose))
		{
			_reason = "pose=" + pose;
			return true;
		}

		if (!m_HasPlan || !m_HasDistanceBand || weapon == null)
			return false;

		float distance = EstimateTargetDistanceMeters();
		float working = m_CurrentPlan.WorkingRangeMeters;
		float n = WeaponFireDisciplineProfile.NormalizeDistance(distance, working);
		WeaponFireDisciplineDistanceBand band =
			WeaponFireDisciplineProfile.ResolveBand(n, m_LastDistanceBand);
		if (band != m_LastDistanceBand)
		{
			_reason = "band=" + m_LastDistanceBand + "->" + band;
			return true;
		}

		return false;
	}

	private int CountReadyRounds()
	{
		WeaponRuntimeState rs = m_WeaponRuntime != null ? m_WeaponRuntime.RuntimeState : null;
		if (rs == null)
			return 0;
		int ammo = rs.CurrentAmmoCount;
		if (rs.HasRoundInChamber)
			ammo += 1;
		return Mathf.Max(0, ammo);
	}

	private WeaponPoseState ReadPose()
	{
		return m_EquippedPose != null ? m_EquippedPose.CurrentPose : WeaponPoseState.Aiming;
	}

	private static int PoseBand(WeaponPoseState _pose)
	{
		if (_pose.IsHipFireHold())
			return 0;
		if (_pose == WeaponPoseState.LowReady || _pose == WeaponPoseState.HighReady)
			return 1;
		return 2;
	}

	private void LogPlanIfNeeded()
	{
		if (!UnitActionLog.Enabled || m_LoggedPlan || !m_HasPlan)
			return;
		m_LoggedPlan = true;
		m_LastLoggedPhase = m_Phase;
		UnitDiagnosticLog.Write(this, UnitActionLog.Disc, "phase=" + m_Phase + " " + BuildPlanPayload());
	}

	private string BuildPlanPayload()
	{
		if (!m_HasPlan)
			return "tgt=none none";

		string tgt = m_TargetSelector != null && m_TargetSelector.SelectedTarget != null
			? UnitActionLog.Slot(m_TargetSelector.SelectedTarget)
			: "none";
		WeaponFireMode selectedMode = m_WeaponRuntime != null && m_WeaponRuntime.RuntimeState != null
			? m_WeaponRuntime.RuntimeState.SelectedFireMode
			: WeaponFireMode.SemiAuto;
		float rpm = m_WeaponRuntime != null
			? m_WeaponRuntime.GetFireRateRpm(m_CurrentPlan.EffectiveFireMode)
			: 0f;
		float expect = m_WeaponRuntime != null
			? m_WeaponRuntime.GetSecondsPerShot(m_CurrentPlan.EffectiveFireMode)
			: 0f;
		float aimTime = CurrentAimTimeSeconds();
		float aim = m_WeaponRuntime != null && m_WeaponRuntime.TransientState != null
			? m_WeaponRuntime.TransientState.AimProgress01
			: 0f;
		return
			"tgt=" + tgt +
			" profile=" + m_CurrentPlan.Profile +
			" disc=" + m_CurrentPlan.EffectiveDiscipline +
			" distanceBand=" + m_CurrentPlan.DistanceBand +
			" dist=" + UnitActionLog.F1(m_CurrentPlan.TargetDistanceMeters) +
			" n=" + UnitActionLog.F2(m_CurrentPlan.NormalizedDistance01) +
			" range=" + UnitActionLog.F2(m_CurrentPlan.WorkingRangeMeters) +
			" selectedMode=" + selectedMode +
			" mode=" + m_CurrentPlan.EffectiveFireMode +
			" aim=" + m_CurrentPlan.EffectiveAimMode +
			" needAim=" + UnitActionLog.F2(m_CurrentPlan.RequiredAimProgress01) +
			" aimNow=" + UnitActionLog.F2(aim) +
			" aimTime=" + UnitActionLog.F3(aimTime) +
			" rpm=" + rpm.ToString("0", System.Globalization.CultureInfo.InvariantCulture) +
			" expect=" + UnitActionLog.F3(expect) +
			" series=" + m_CurrentPlan.SeriesShotCount +
			" pause=" + UnitActionLog.F2(m_CurrentPlan.SeriesPauseSeconds);
	}

	private void LogCadenceEvent(string _payload)
	{
		if (!UnitActionLog.Enabled)
			return;
		UnitActionLog.Write(this, UnitActionLog.Cadence, _payload);
		UnitActionLog.Timeline(UnitActionLog.Cadence, "actor=" + UnitActionLog.Slot(this) + " " + _payload);
	}

	private float CurrentAimTimeSeconds()
	{
		return m_AimProgressController != null ? m_AimProgressController.CurrentAimTimeSeconds : 0f;
	}

	private void RefreshDebug()
	{
		m_DebugPhase = m_Phase.ToString();
		m_DebugSelectedDiscipline = m_WeaponRuntime != null
			? m_WeaponRuntime.SelectedFireDisciplineMode
			: WeaponFireDisciplineMode.Auto;
		if (!m_HasPlan)
			return;

		m_DebugEffectiveDiscipline = m_CurrentPlan.EffectiveDiscipline;
		m_DebugEffectiveFireMode = m_CurrentPlan.EffectiveFireMode;
		m_DebugEffectiveAimMode = m_CurrentPlan.EffectiveAimMode;
		m_DebugRequiredAimProgress = m_CurrentPlan.RequiredAimProgress01;
		m_DebugSeriesShotCount = m_CurrentPlan.SeriesShotCount;
		m_DebugShotsFiredInSeries = m_ShotsFiredInSeries;
		m_DebugSeriesPauseSeconds = m_CurrentPlan.SeriesPauseSeconds;
	}

	private void LogPhaseIfChanged()
	{
		if (!UnitActionLog.Enabled || m_Phase == m_LastLoggedPhase)
			return;
		m_LastLoggedPhase = m_Phase;
		string plan = m_HasPlan ? BuildPlanPayload() + " fired=" + m_ShotsFiredInSeries : "none";

		string tgt = m_TargetSelector != null && m_TargetSelector.SelectedTarget != null
			? UnitActionLog.Slot(m_TargetSelector.SelectedTarget)
			: "none";
		UnitDiagnosticLog.Write(this, UnitActionLog.Disc, "phase=" + m_Phase + " tgt=" + tgt + " " + plan);
	}
	#endregion
}
