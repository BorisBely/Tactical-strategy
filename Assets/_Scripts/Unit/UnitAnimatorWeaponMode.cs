using UnityEngine;

/// <summary>
/// Синхронизирует int <c>WeaponMode</c> на <see cref="Animator"/> с фактически экипированным предметом
/// и доводит base layer до ветки/стейта, вычисленных <see cref="UnitPoseResolver"/>.
/// Weapon readiness is controlled by a separate bool parameter <c>WeaponReady</c> in <see cref="UnitWeaponReadyHandsLayer"/>.
/// </summary>
[DisallowMultipleComponent]
public sealed class UnitAnimatorWeaponMode : MonoBehaviour
{
	#region Constants
	public const string ParamWeaponMode = "WeaponMode";
	public const string ParamStance = "Stance";
	public const string ParamWeaponReady = "WeaponReady";
	/// <summary>
	/// Body idle style (independent of <see cref="ParamWeaponReady"/> fire/locomotion).
	/// 0 = Aim: Stand_Aim_Idle / RifleCrouch_Idle_Ready (LowReady, HighReady, Aiming, HipFire).
	/// 1 = Relaxed: Stand_Relaxed_Idle / RifleCrouch_Idle (NotReady only).
	/// Vehicle seat uses VehicleReady.
	/// </summary>
	public const string ParamWeaponStandIdle = "WeaponStandIdle";

	/// <summary>Base-layer idle selection (independent of <see cref="ParamWeaponReady"/> locomotion/reload).</summary>
	public enum WeaponStandIdleStyle
	{
		AimIdle = 0,
		RelaxedIdle = 1,
	}

	/// <summary>Имена под-машин на базовом слое контроллера (<see cref="Animator.CrossFadeInFixedTime"/> требует полный путь: слой.подмашина.стейт).</summary>
	public const string BaseLayerAnimatorName = "Base Layer";
	public const string SubStateMachineUnarmed = "Locomotion_Unarmed";
	public const string SubStateMachineRifleStanding = "Rifle_Standing";
	public const string SubStateMachineRifleCrouch = "Rifle_Crouch";
	#endregion

	#region Static Fields
	private static readonly int s_WeaponMode = Animator.StringToHash(ParamWeaponMode);
	private static readonly int s_Stance = Animator.StringToHash(ParamStance);
	private static readonly int s_NavSpeed = Animator.StringToHash(UnitClickToMove.ParamNavSpeed);
	private static readonly int s_LocomotionTier = Animator.StringToHash(UnitClickToMove.ParamLocomotionTier);
	private static readonly int s_WeaponReady = Animator.StringToHash(ParamWeaponReady);
	private static readonly int s_WeaponStandIdle = Animator.StringToHash(ParamWeaponStandIdle);
	private static readonly int s_CrouchWalkFLoop = Animator.StringToHash(UnitPoseResolver.StateCrouchWalkFLoop);
	private static readonly int s_RifleCrouchMove = Animator.StringToHash(UnitPoseResolver.StateRifleCrouchMove);
	private static readonly int s_RifleCrouchIdle = Animator.StringToHash(UnitPoseResolver.StateRifleCrouchIdle);
	private static readonly int s_RifleCrouchIdleReady = Animator.StringToHash(UnitPoseResolver.StateRifleCrouchIdleReady);
	#endregion

	#region Serialized Fields
	[SerializeField] private Animator m_Animator;
	[SerializeField] private UnitEquipment m_Equipment;
	[SerializeField] private UnitAnimatorStance m_StanceSource;

	[Header("Плавность")]
	[SerializeField, Min(0.02f)] private float m_WeaponModeCrossFadeSeconds = 0.22f;

	[Header("Debug")]
	[SerializeField] private bool m_LogCrouchTransitions = false;
	#endregion

	#region Private Fields
	/// <summary>Согласовано с порогами переходов в контроллере (idle NavSpeed &lt; 0.05, движение &gt; 0.055).</summary>
	private const float c_MoveNavSpeedAnimatorThreshold = 0.055f;

	private int m_LastWeaponModeValue = int.MinValue;
	private bool m_HasResolvedBaseKey;
	private long m_LastResolvedBaseKey;
	private string m_TargetQualifiedPath;
	private int m_TargetQualifiedHash;
	private int m_TargetLeafHash;
	private string m_TargetLeafName;
	private bool m_TargetUseLocomotion;
	private int m_MissingStateHash;
	private int m_CrossFadeRequestCount;
	private RtsUnitMember m_LogMember;
	private bool m_WasInTransition;
	private int m_LoggedCurrentHash;
	private int m_LoggedNextHash;
	private string m_PendingXfadeReason;
	private string m_PendingXfadeTarget;
	private int m_PendingXfadeFrame = -1;
	#endregion

	#region Public Properties
	/// <summary>Diagnostics: number of base-layer crossfades requested (must stay flat in idle).</summary>
	public int CrossFadeRequestCount => m_CrossFadeRequestCount;
	#endregion

	#region Public Methods
	/// <summary>
	/// Rebuild the base layer for the current pose inputs. Safe to call while a previous crossfade is active:
	/// a different desired state interrupts it instead of being skipped forever.
	/// </summary>
	public void ReplayLocomotionIdleCrossfade()
	{
		ApplyResolvedBaseLayer("replay");
	}
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (m_Animator == null)
			m_Animator = GetComponentInChildren<Animator>();
		if (m_Equipment == null)
			m_Equipment = GetComponent<UnitEquipment>();
		if (m_StanceSource == null)
			m_StanceSource = GetComponent<UnitAnimatorStance>();
		m_LogMember = GetComponent<RtsUnitMember>();
	}

	private void OnEnable()
	{
		m_LastWeaponModeValue = int.MinValue;
		m_HasResolvedBaseKey = false;
		m_LastResolvedBaseKey = 0;
		m_TargetQualifiedPath = null;
		m_TargetQualifiedHash = 0;
		m_TargetLeafHash = 0;
		m_TargetLeafName = null;
		m_TargetUseLocomotion = false;
		m_MissingStateHash = 0;
		m_CrossFadeRequestCount = 0;
		m_WasInTransition = false;
		m_LoggedCurrentHash = 0;
		m_LoggedNextHash = 0;
		m_PendingXfadeReason = null;
		m_PendingXfadeTarget = null;
		m_PendingXfadeFrame = -1;
		PushWeaponModeParameter();
	}

	private void LateUpdate()
	{
		PerfDiagCpu.Begin(PerfDiagBucket.AnimatorWeaponMode);
		try
		{
			LateUpdateUnguarded();
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	private void LateUpdateUnguarded()
	{
		ApplyResolvedBaseLayer(null);
		TickCrouchTransitionLog();
	}
	#endregion

	#region Private Methods
	private void PushWeaponModeParameter()
	{
		if (m_Animator == null)
			return;

		ItemDefinition current = m_Equipment != null ? m_Equipment.EquippedDefinition : null;
		int value = UnitPoseResolver.ResolveWeaponModeValue(current);
		if (value == m_LastWeaponModeValue)
			return;

		m_LastWeaponModeValue = value;
		m_Animator.SetInteger(s_WeaponMode, value);
	}

	private void ApplyResolvedBaseLayer(string _reason)
	{
		if (m_Animator == null || !m_Animator.isActiveAndEnabled)
			return;

		ItemDefinition current = m_Equipment != null ? m_Equipment.EquippedDefinition : null;
		int weaponModeValue = UnitPoseResolver.ResolveWeaponModeValue(current);
		if (weaponModeValue != m_LastWeaponModeValue)
		{
			m_LastWeaponModeValue = weaponModeValue;
			m_Animator.SetInteger(s_WeaponMode, weaponModeValue);
			_reason = "weapon-mode";
		}

		LocomotionStance stance = ResolveLocomotionStanceType();
		if (!LocomotionProneFeature.Enabled && stance == LocomotionStance.Prone)
			stance = LocomotionStance.Standing;

		var input = new UnitBasePoseInput
		{
			WeaponMode = (LocomotionWeaponMode)weaponModeValue,
			Stance = stance,
			Seated = UnitPoseResolver.IsSeatedAnimatorState(m_Animator),
			UseAimStandIdle = m_Animator.GetInteger(s_WeaponStandIdle) == (int)WeaponStandIdleStyle.AimIdle,
			WeaponReady = m_Animator.GetBool(s_WeaponReady),
			Moving = m_Animator.GetFloat(s_NavSpeed) >= c_MoveNavSpeedAnimatorThreshold,
			LocomotionTier = m_Animator.GetInteger(s_LocomotionTier)
		};

		long key = UnitPoseResolver.ComputeBasePoseKey(in input);
		if (!m_HasResolvedBaseKey || key != m_LastResolvedBaseKey)
		{
			m_HasResolvedBaseKey = true;
			m_LastResolvedBaseKey = key;

			UnitBasePoseDecision decision = UnitPoseResolver.ResolveBasePose(in input);
			if (!decision.BaseLayerActive)
			{
				m_TargetQualifiedPath = null;
				m_TargetQualifiedHash = 0;
				m_TargetLeafHash = 0;
				m_TargetLeafName = null;
				m_TargetUseLocomotion = false;
				return;
			}

			m_TargetQualifiedPath = decision.QualifiedPath;
			m_TargetQualifiedHash = decision.QualifiedPathHash;
			m_TargetLeafHash = decision.LeafHash;
			m_TargetLeafName = decision.Leaf;
			m_TargetUseLocomotion = decision.UseLocomotion;
			if (string.IsNullOrEmpty(_reason))
				_reason = "pose";
		}

		if (string.IsNullOrEmpty(m_TargetQualifiedPath))
			return;
		if (IsAnimatorAtOrTransitioningToTarget(m_TargetQualifiedHash))
			return;
		if (!m_Animator.HasState(0, m_TargetQualifiedHash))
		{
			if (m_MissingStateHash != m_TargetQualifiedHash)
			{
				m_MissingStateHash = m_TargetQualifiedHash;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
				Debug.LogWarning(
					$"{nameof(UnitAnimatorWeaponMode)}: нет стейта «{m_TargetQualifiedPath}» в контроллере " +
					$"«{(m_Animator.runtimeAnimatorController != null ? m_Animator.runtimeAnimatorController.name : "NULL")}» " +
					$"на «{gameObject.name}». Проверьте имена в Animator и параметр Weapon/Stance.",
					this);
#endif
			}
			return;
		}

		m_MissingStateHash = 0;
		AnimatorStateInfo currentState = m_Animator.GetCurrentAnimatorStateInfo(0);
		float normalizedTime = 0f;
		if (m_TargetUseLocomotion && currentState.fullPathHash == m_TargetQualifiedHash)
			normalizedTime = currentState.normalizedTime;

		string reason = _reason ?? "resolve";
		m_PendingXfadeReason = reason;
		m_PendingXfadeTarget = m_TargetLeafName;
		m_PendingXfadeFrame = Time.frameCount;
		if (m_LogCrouchTransitions
		    && UnitFacingDebugLog.ShouldLog(m_LogMember)
		    && (IsCrouchWatchLeaf(currentState.shortNameHash) || IsCrouchWatchLeaf(m_TargetLeafHash)))
		{
			LogCrouchXfade(
				"code",
				$"reason={reason} {LeafLabel(currentState.shortNameHash)} → {m_TargetLeafName} " +
				$"dur={Mathf.Max(0.02f, m_WeaponModeCrossFadeSeconds):F2} nrm={normalizedTime:F2}");
		}

		m_CrossFadeRequestCount++;
		m_Animator.CrossFadeInFixedTime(m_TargetQualifiedPath, Mathf.Max(0.02f, m_WeaponModeCrossFadeSeconds), 0, normalizedTime);
	}

	private bool IsAnimatorAtOrTransitioningToTarget(int _targetQualifiedHash)
	{
		if (m_Animator.IsInTransition(0))
		{
			AnimatorStateInfo next = m_Animator.GetNextAnimatorStateInfo(0);
			if (next.fullPathHash != _targetQualifiedHash)
				return false;
			return true;
		}

		return m_Animator.GetCurrentAnimatorStateInfo(0).fullPathHash == _targetQualifiedHash;
	}

	private LocomotionStance ResolveLocomotionStanceType()
	{
		if (m_StanceSource != null)
			return m_StanceSource.CurrentStance;

		return m_Animator != null
			? (LocomotionStance)m_Animator.GetInteger(s_Stance)
			: LocomotionStance.Standing;
	}

	private int ResolveLocomotionStance() => (int)ResolveLocomotionStanceType();

	private void TickCrouchTransitionLog()
	{
		if (!m_LogCrouchTransitions || m_Animator == null || !m_Animator.isActiveAndEnabled)
			return;
		if (!UnitFacingDebugLog.ShouldLog(m_LogMember))
			return;

		bool inTransition = m_Animator.IsInTransition(0);
		AnimatorStateInfo current = m_Animator.GetCurrentAnimatorStateInfo(0);
		AnimatorStateInfo next = inTransition ? m_Animator.GetNextAnimatorStateInfo(0) : current;
		bool watch = IsCrouchWatchLeaf(current.shortNameHash) || IsCrouchWatchLeaf(next.shortNameHash);
		if (!watch && m_Animator.GetInteger(s_Stance) != (int)LocomotionStance.Crouch)
		{
			m_WasInTransition = inTransition;
			m_LoggedCurrentHash = current.shortNameHash;
			m_LoggedNextHash = inTransition ? next.shortNameHash : 0;
			return;
		}

		bool destChanged = next.shortNameHash != m_LoggedNextHash;
		bool srcChanged = current.shortNameHash != m_LoggedCurrentHash;
		if (inTransition && (!m_WasInTransition || destChanged || srcChanged))
		{
			AnimatorTransitionInfo transition = m_Animator.GetAnimatorTransitionInfo(0);
			bool codeSameFrame = m_PendingXfadeFrame == Time.frameCount;
			string kind = transition.anyState
				? (codeSameFrame ? "anyState-or-CrossFade" : "graph-AnyState")
				: "graph-local";
			LogCrouchXfade(
				"graph",
				$"kind={kind} anyState={(transition.anyState ? 1 : 0)} dur={transition.duration:F2} " +
				$"{LeafLabel(current.shortNameHash)} → {LeafLabel(next.shortNameHash)} " +
				$"codeSameFrame={(codeSameFrame ? 1 : 0)} pending={m_PendingXfadeReason ?? "-"}→{m_PendingXfadeTarget ?? "-"}");
		}

		if (!inTransition && srcChanged && IsCrouchWatchLeaf(current.shortNameHash))
			LogCrouchXfade("enter", LeafLabel(current.shortNameHash));

		m_WasInTransition = inTransition;
		m_LoggedCurrentHash = current.shortNameHash;
		m_LoggedNextHash = inTransition ? next.shortNameHash : 0;
	}

	private void LogCrouchXfade(string _src, string _detail)
	{
		if (!m_LogCrouchTransitions)
			return;
		if (!UnitFacingDebugLog.ShouldLog(m_LogMember))
			return;

		int stanceAnim = m_Animator.GetInteger(s_Stance);
		int stanceSrc = ResolveLocomotionStance();
		Debug.Log(
			$"[CrouchXfade] unit={name} src={_src} {_detail} " +
			$"ready={(m_Animator.GetBool(s_WeaponReady) ? 1 : 0)} " +
			$"standIdle={m_Animator.GetInteger(s_WeaponStandIdle)} " +
			$"stanceAnim={stanceAnim} stanceSrc={stanceSrc} " +
			$"nav={m_Animator.GetFloat(s_NavSpeed):F3} " +
			$"mode={m_Animator.GetInteger(s_WeaponMode)} " +
			$"tier={m_Animator.GetInteger(s_LocomotionTier)} " +
			$"frame={Time.frameCount}",
			this);
	}

	private static bool IsCrouchWatchLeaf(int _shortNameHash)
	{
		return _shortNameHash == s_CrouchWalkFLoop
		       || _shortNameHash == s_RifleCrouchMove
		       || _shortNameHash == s_RifleCrouchIdle
		       || _shortNameHash == s_RifleCrouchIdleReady;
	}

	private static string LeafLabel(int _shortNameHash)
	{
		if (_shortNameHash == s_CrouchWalkFLoop)
			return UnitPoseResolver.StateCrouchWalkFLoop;
		if (_shortNameHash == s_RifleCrouchMove)
			return UnitPoseResolver.StateRifleCrouchMove;
		if (_shortNameHash == s_RifleCrouchIdle)
			return UnitPoseResolver.StateRifleCrouchIdle;
		if (_shortNameHash == s_RifleCrouchIdleReady)
			return UnitPoseResolver.StateRifleCrouchIdleReady;
		return $"hash:{_shortNameHash}";
	}
	#endregion
}
