using System;
using UnityEngine;

/// <summary>
/// Owns the gameplay pose state and drives the <c>WeaponHold</c> animator layer.
/// The equipped weapon is parented directly to <c>Hand_R</c>; its local TRS is authored in the
/// weapon prefab (pivot + model offset) and is never written by this component.
/// <para>
/// NotReady is base-body only (WeaponHold layer weight 0).
/// LowReady / HighReady / Aiming / HipFire use the aim base body and a hands-only animator state.
/// </para>
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(64)]
public sealed class UnitEquippedWeaponPose : MonoBehaviour
{
	public enum WeaponLocalComposeLayer
	{
		None = 0,
		AimCorrection = 1,
	}

	[Flags]
	public enum WeaponHoldSuppressReason
	{
		None = 0,
		VehicleSeat = 1 << 0,
		GrenadeThrow = 1 << 1,
		WeaponAction = 1 << 2,
		Medical = 1 << 3,
		CarryActor = 1 << 4,
		ExternalCarry = 1 << 5,
		ExternalMedical = 1 << 6,
	}

	public const string WeaponHoldLayerName = "WeaponHold";
	private static readonly int s_Stance = Animator.StringToHash(UnitAnimatorWeaponMode.ParamStance);
	public const string LowReadyStateName = "LowReady";
	public const string HighReadyStateName = "HighReady";
	public const string AimingStateName = "Aiming";
	public const string HipFireStateName = "HipFire";
	public const string CrouchLowReadyStateName = "Crouch_LowReady";
	public const string CrouchHighReadyStateName = "Crouch_HighReady";
	public const string CrouchAimingStateName = "Crouch_Aiming";
	public const string CrouchHipFireStateName = "Crouch_HipFire";
	public const string OverheadStateName = "Overhead";
	public const string CrouchOverheadStateName = "Crouch_Overhead";

	#region Serialized Fields
	[SerializeField] private UnitEquipment m_UnitEquipment;
	[SerializeField] private UnitWeaponReadyHandsLayer m_ReadyHands;
	[SerializeField] private UnitRagdollController m_RagdollController;
	[SerializeField] private UnitRocketLauncherOrderController m_RocketLauncherOrder;
	[SerializeField] private Animator m_Animator;
	[SerializeField] private VehiclePassengerState m_VehiclePassengerState;
	[SerializeField] private UnitGrenadeThrowController m_GrenadeThrow;
	[SerializeField] private UnitWeaponReloadController m_WeaponReload;
	[SerializeField] private UnitMagazineLoadingController m_MagazineLoading;
	[SerializeField] private UnitSelfStabilizationController m_SelfStabilization;
	[SerializeField] private UnitStabilizeOtherController m_StabilizeOther;
	[SerializeField] private UnitBusyState m_BusyState;

	[Header("Переход позы")]
	[SerializeField, Min(0f)] private float m_FallbackBlendDuration = 0.28f;
	[SerializeField] private AnimationCurve m_PoseBlendCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
	[SerializeField] private bool m_LogPoseTransitions;
	#endregion

	#region Private Fields
	private WeaponPoseState m_CurrentPose = WeaponPoseState.LowReady;
	private WeaponPoseState m_TargetPose = WeaponPoseState.LowReady;
	private float m_PoseBlend01 = 1f;
	private bool m_IsPoseBlendAnimating;
	private float m_PoseBlendElapsed;
	private float m_PoseBlendDuration = 0.28f;
	private int m_LastPoseBlendAdvanceFrame = -1;
	private int m_WeaponHoldLayerIndex = -1;
	private int m_LastStance = int.MinValue;
	private WeaponPoseState m_LastIkPoseSide;
	private bool m_HasIkPoseSide;
	private Transform m_WeaponRoot;
	private VehiclePassengerState m_SubscribedVehiclePassengerState;
	private bool m_VehiclePassengerLookupDone;
	private bool m_RocketLookupDone;
	private RtsUnitMember m_RtsMember;
	private WeaponHoldSuppressReason m_HoldSuppressReasons;
	private bool m_CoverHidden;
	private bool m_CoverOverhead;
	private bool m_CoverBlindLeft;
	private bool m_CoverLeftAim;
	#endregion

	#region Public Properties
	public WeaponPoseState CurrentPose => m_CurrentPose;
	public WeaponPoseState TargetPose => m_TargetPose;
	public float PoseBlend01 => m_PoseBlend01;
	public bool IsPoseBlendAnimating => m_IsPoseBlendAnimating;
	public bool IsWeaponHoldSuppressed => m_HoldSuppressReasons != WeaponHoldSuppressReason.None;
	public bool IsCoverHidden => m_CoverHidden;
	/// <summary>Blind peek: full-body cover pose (Overhead crouch or blind side standing) is authoritative (aim layer suppressed; left hand IK holds the weapon unless IsCoverBlindLeft).</summary>
	public bool IsCoverOverhead => m_CoverOverhead;
	/// <summary>BlindLeft: the weapon is parented to Hand_L and right hand IK holds it.</summary>
	public bool IsCoverBlindLeft => m_CoverBlindLeft;
	/// <summary>Left-edge aim: full-body AimLeft clip on CoverHide replaces WeaponHold (left-shoulder aim).</summary>
	public bool IsCoverLeftAim => m_CoverLeftAim;
	public WeaponHoldSuppressReason ActiveWeaponHoldSuppressions => m_HoldSuppressReasons;

	/// <summary>0 = NotReady / LowReady, 1 = raised combat pose.</summary>
	public float ReadyPoseBlend01
	{
		get
		{
			float fromRaised = m_CurrentPose.IsWeaponRaised() ? 1f : 0f;
			float toRaised = m_TargetPose.IsWeaponRaised() ? 1f : 0f;
			return Mathf.Lerp(fromRaised, toRaised, m_PoseBlend01);
		}
	}

	/// <summary>Right-hand IK-era hold value kept for compatibility. NotReady = 0, combat = 1.</summary>
	public float GripHoldBlend01
	{
		get
		{
			float fromHold = m_CurrentPose.UsesFullGripHold() ? 1f : 0f;
			float toHold = m_TargetPose.UsesFullGripHold() ? 1f : 0f;
			return Mathf.Lerp(fromHold, toHold, m_PoseBlend01);
		}
	}

	/// <summary>0 = cannot shoot (NotReady/LowReady/HighReady), 1 = HipFire/Aiming.</summary>
	public float FireCapableBlend01
	{
		get
		{
			float fromFire = m_CurrentPose.CanShootFromPose() ? 1f : 0f;
			float toFire = m_TargetPose.CanShootFromPose() ? 1f : 0f;
			return Mathf.Lerp(fromFire, toFire, m_PoseBlend01);
		}
	}

	public Vector3 CurrentBaseWeaponLocalPosition =>
		m_WeaponRoot != null ? m_WeaponRoot.localPosition : Vector3.zero;

	public Quaternion CurrentBaseWeaponLocalRotation =>
		m_WeaponRoot != null ? m_WeaponRoot.localRotation : Quaternion.identity;

	public Vector3 BaseWeaponLocalPosition => CurrentBaseWeaponLocalPosition;
	public Quaternion BaseWeaponLocalRotation => CurrentBaseWeaponLocalRotation;
	public Quaternion ComposedAimLocalRotation => CurrentBaseWeaponLocalRotation;
	public bool HasComposedAimRotation => false;
	public WeaponLocalComposeLayer ComposedAimLayer => WeaponLocalComposeLayer.None;

	public event System.Action ReadyPoseBlendChanged;
	public event System.Action PoseChanged;
	#endregion

	#region Unity Lifecycle
	private void Awake() => ResolveReferences();

	private void OnEnable()
	{
		InvalidateRuntimeAddedLookups();
		SubscribeEquipmentEvents();
		SubscribeVehiclePassengerEvents();
		SyncTargetPoseImmediate();
		m_CurrentPose = m_TargetPose;
		m_PoseBlend01 = 1f;
		m_IsPoseBlendAnimating = false;
		CacheWeaponRoot();
		RefreshActionSuppression();
		ApplyWeaponHoldImmediate();
	}

	private void OnDisable()
	{
		if (m_CoverBlindLeft && m_UnitEquipment != null)
			m_UnitEquipment.EndBlindLeftHandSwap();
		m_CoverHidden = false;
		m_CoverOverhead = false;
		m_CoverBlindLeft = false;
		m_CoverLeftAim = false;
		UnsubscribeEquipmentEvents();
		UnsubscribeVehiclePassengerEvents();
		if (m_WeaponHoldLayerIndex >= 0 && m_Animator != null)
			m_Animator.SetLayerWeight(m_WeaponHoldLayerIndex, 0f);
	}

	private void OnTransformParentChanged() => InvalidateRuntimeAddedLookups();

	private void Update()
	{
		PerfDiagCpu.Begin(PerfDiagBucket.EquippedWeaponPose);
		try
		{
			UpdateUnguarded();
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	private void UpdateUnguarded()
	{
		if (PerformanceIsolation.DisableAnimationIk)
			return;
		if (IsBlockedByRagdoll())
			return;

		EnsureVehiclePassengerSubscription();
		CacheWeaponRoot();
		RefreshActionSuppression();

		WeaponPoseState desired = ComputeDesiredPose();
		if (desired != m_TargetPose)
			BeginPoseTransition(desired);

		AdvancePoseBlend();
		UpdateWeaponHoldStateForStance();
		NotifyIkPoseSideIfChanged();
		UpdateWeaponHoldLayerWeight();
	}
	#endregion

	#region Public Methods
	public void OnWeaponReadyStateChanged()
	{
		EnsureVehiclePassengerSubscription();
		WeaponPoseState desired = ComputeDesiredPose();
		BeginPoseTransition(desired);
		CacheWeaponRoot();
		UpdateWeaponHoldLayerWeight();
	}

	public void ApplyImmediateFromEquipment()
	{
		SyncTargetPoseImmediate();
		m_CurrentPose = m_TargetPose;
		m_PoseBlend01 = 1f;
		StopPoseBlend();
		CacheWeaponRoot();
		ApplyWeaponHoldImmediate();
		ReadyPoseBlendChanged?.Invoke();
		PoseChanged?.Invoke();
	}

	public void SetCoverHidden(bool _hidden)
	{
		m_CoverHidden = _hidden;
	}

	public void SetCoverOverhead(bool _overhead)
	{
		m_CoverOverhead = _overhead;
		if (!_overhead)
			m_CoverBlindLeft = false;
	}

	public void SetCoverBlindLeft(bool _blindLeft)
	{
		m_CoverBlindLeft = _blindLeft;
	}

	public void SetCoverLeftAim(bool _leftAim)
	{
		m_CoverLeftAim = _leftAim;
	}

	public void SetWeaponHoldSuppressed(WeaponHoldSuppressReason _reason, bool _suppressed, bool _immediate = true)
	{
		if (_reason == WeaponHoldSuppressReason.None)
			return;

		WeaponHoldSuppressReason previous = m_HoldSuppressReasons;
		if (_suppressed)
			m_HoldSuppressReasons |= _reason;
		else
			m_HoldSuppressReasons &= ~_reason;

		if (previous == m_HoldSuppressReasons)
			return;

		if (_immediate && m_HoldSuppressReasons != WeaponHoldSuppressReason.None)
		{
			if (m_WeaponHoldLayerIndex < 0)
				ResolveWeaponHoldLayer();
			if (m_WeaponHoldLayerIndex >= 0 && m_Animator != null)
				m_Animator.SetLayerWeight(m_WeaponHoldLayerIndex, 0f);
		}
	}

	/// <summary>Kept for API compatibility. Gameplay no longer writes weapon-local aim.</summary>
	public void ComposeAimLocalRotation(Quaternion _localRotation) { }

	/// <summary>Kept for API compatibility. Gameplay no longer writes weapon-local recoil.</summary>
	public void ComposeAimLocalRotation(Quaternion _localRotation, WeaponLocalComposeLayer _layer) { }

	/// <summary>Kept for API compatibility. Visual recoil is a Hand_R overlay.</summary>
	public void ComposeRecoilLocalPosition(Vector3 _localPosition) { }

	public string GetWeaponLocalOwnerTag() => "base";

	/// <summary>Pose the animator/IK should follow this frame.</summary>
	public WeaponPoseState GetEffectivePoseForIk()
	{
		if (m_IsPoseBlendAnimating && m_PoseBlend01 < 0.999f)
		{
			if (m_ReadyHands != null && m_ReadyHands.ShouldIkFollowPoseTargetImmediately())
				return m_TargetPose;
			if (!m_CurrentPose.CanFireFromPose() && m_TargetPose.CanFireFromPose())
				return m_TargetPose;
			return m_CurrentPose;
		}

		return m_TargetPose;
	}
	#endregion

	#region Private Methods
	private void ResolveReferences()
	{
		if (m_UnitEquipment == null)
			m_UnitEquipment = ComponentLookup.SelfOrParent<UnitEquipment>(this);
		if (m_ReadyHands == null)
			m_ReadyHands = ComponentLookup.SelfOrParent<UnitWeaponReadyHandsLayer>(this);
		if (m_RagdollController == null)
			m_RagdollController = ComponentLookup.SelfOrParent<UnitRagdollController>(this);
		if (m_RocketLauncherOrder == null)
			m_RocketLauncherOrder = ComponentLookup.SelfOrParent<UnitRocketLauncherOrderController>(this);
		if (m_GrenadeThrow == null)
			m_GrenadeThrow = ComponentLookup.SelfOrParent<UnitGrenadeThrowController>(this);
		if (m_WeaponReload == null)
			m_WeaponReload = ComponentLookup.SelfOrParent<UnitWeaponReloadController>(this);
		if (m_MagazineLoading == null)
			m_MagazineLoading = ComponentLookup.SelfOrParent<UnitMagazineLoadingController>(this);
		if (m_SelfStabilization == null)
			m_SelfStabilization = ComponentLookup.SelfOrParent<UnitSelfStabilizationController>(this);
		if (m_StabilizeOther == null)
			m_StabilizeOther = ComponentLookup.SelfOrParent<UnitStabilizeOtherController>(this);
		if (m_BusyState == null)
			m_BusyState = ComponentLookup.SelfOrParent<UnitBusyState>(this);
		if (m_Animator == null)
			m_Animator = ComponentLookup.SelfOrChildren<Animator>(this);
		TryGetComponent(out m_RtsMember);
		EnsureVehiclePassengerState();
		ResolveWeaponHoldLayer();
	}

	private void InvalidateRuntimeAddedLookups()
	{
		if (m_VehiclePassengerState == null)
			m_VehiclePassengerLookupDone = false;
		if (m_RocketLauncherOrder == null)
			m_RocketLookupDone = false;
	}

	private bool IsBlockedByRagdoll() =>
		m_RagdollController != null && m_RagdollController.ShouldBlockWeaponPoseScripts;

	private void SubscribeEquipmentEvents()
	{
		if (m_UnitEquipment == null)
			m_UnitEquipment = ComponentLookup.SelfOrParent<UnitEquipment>(this);
		if (m_UnitEquipment != null)
			m_UnitEquipment.EquipmentChanged += HandleEquipmentChanged;
	}

	private void UnsubscribeEquipmentEvents()
	{
		if (m_UnitEquipment != null)
			m_UnitEquipment.EquipmentChanged -= HandleEquipmentChanged;
	}

	private void SubscribeVehiclePassengerEvents() => EnsureVehiclePassengerSubscription();

	private void UnsubscribeVehiclePassengerEvents()
	{
		if (m_SubscribedVehiclePassengerState != null)
		{
			m_SubscribedVehiclePassengerState.ReadyIntentChanged -= HandleVehicleReadyIntentChanged;
			m_SubscribedVehiclePassengerState = null;
		}
	}

	private void EnsureVehiclePassengerSubscription()
	{
		VehiclePassengerState state = EnsureVehiclePassengerState();
		if (state == m_SubscribedVehiclePassengerState)
			return;
		if (m_SubscribedVehiclePassengerState != null)
			m_SubscribedVehiclePassengerState.ReadyIntentChanged -= HandleVehicleReadyIntentChanged;
		m_SubscribedVehiclePassengerState = state;
		if (m_SubscribedVehiclePassengerState != null)
			m_SubscribedVehiclePassengerState.ReadyIntentChanged += HandleVehicleReadyIntentChanged;
	}

	private void HandleEquipmentChanged()
	{
		InvalidateRuntimeAddedLookups();
		EnsureVehiclePassengerState();
		ApplyImmediateFromEquipment();
	}

	private void HandleVehicleReadyIntentChanged() => OnWeaponReadyStateChanged();

	private void SyncTargetPoseImmediate() => m_TargetPose = ComputeDesiredPose();

	private WeaponPoseState ComputeDesiredPose()
	{
		if (IsVehiclePassengerFireCapable())
			return ComputeVehicleDesiredPose();

		if (m_ReadyHands != null)
			return m_ReadyHands.EffectivePoseState;

		return WeaponPoseState.LowReady;
	}

	private WeaponPoseState ComputeVehicleDesiredPose()
	{
		if (!m_VehiclePassengerState.WantsReadyPose)
			return WeaponPoseState.NotReady;

		if (m_ReadyHands != null)
		{
			switch (m_ReadyHands.WantedMode)
			{
				case WeaponPoseMode.LowReady:
					return WeaponPoseState.LowReady;
				case WeaponPoseMode.HighReady:
					return WeaponPoseState.HighReady;
				case WeaponPoseMode.HipFire:
					return WeaponPoseState.HipFire;
				case WeaponPoseMode.Aiming:
					return WeaponPoseState.Aiming;
			}
		}

		return WeaponPoseState.Aiming;
	}

	private void BeginPoseTransition(WeaponPoseState _desired)
	{
		if (_desired == m_TargetPose)
			return;
		if (m_IsPoseBlendAnimating && _desired == m_CurrentPose)
		{
			m_TargetPose = _desired;
			m_IsPoseBlendAnimating = false;
			m_PoseBlend01 = 1f;
			PoseChanged?.Invoke();
			return;
		}

		m_CurrentPose = m_IsPoseBlendAnimating && m_PoseBlend01 < 0.5f ? m_CurrentPose : m_TargetPose;
		m_TargetPose = _desired;
		m_PoseBlendDuration = ResolveTransitionDuration(m_CurrentPose, m_TargetPose);
		m_PoseBlendElapsed = 0f;
		m_PoseBlend01 = 0f;
		m_LastPoseBlendAdvanceFrame = -1;

		bool noBlend = m_PoseBlendDuration <= 0.001f;
		m_IsPoseBlendAnimating = !noBlend;
		if (noBlend)
		{
			m_PoseBlend01 = 1f;
			m_CurrentPose = m_TargetPose;
		}

		CrossFadeWeaponHold(m_TargetPose, noBlend ? 0.01f : m_PoseBlendDuration);
		LogPoseTransition();
		PoseChanged?.Invoke();
	}

	private void AdvancePoseBlend()
	{
		if (!m_IsPoseBlendAnimating)
			return;

		if (m_LastPoseBlendAdvanceFrame != Time.frameCount)
		{
			m_LastPoseBlendAdvanceFrame = Time.frameCount;
			m_PoseBlendElapsed += Time.deltaTime;
		}

		float duration = Mathf.Max(0.0001f, m_PoseBlendDuration);
		float normalizedTime = Mathf.Clamp01(m_PoseBlendElapsed / duration);
		m_PoseBlend01 = EvaluateBlendCurve(normalizedTime);
		if (normalizedTime >= 1f)
		{
			m_PoseBlend01 = 1f;
			m_CurrentPose = m_TargetPose;
			m_IsPoseBlendAnimating = false;
			ReadyPoseBlendChanged?.Invoke();
		}
	}

	private float EvaluateBlendCurve(float _normalizedTime)
	{
		float t = Mathf.Clamp01(_normalizedTime);
		if (!m_CurrentPose.CanFireFromPose() && m_TargetPose.CanFireFromPose())
			return t;
		if (m_PoseBlendCurve != null && m_PoseBlendCurve.length > 0)
			return m_PoseBlendCurve.Evaluate(t);
		return Mathf.SmoothStep(0f, 1f, t);
	}

	private float ResolveTransitionDuration(WeaponPoseState _from, WeaponPoseState _to)
	{
		if (m_ReadyHands != null && m_ReadyHands.PoseCapabilityCache.IsValid)
			return m_ReadyHands.PoseCapabilityCache.GetTransitionSeconds(_from, _to);
		if (m_FallbackBlendDuration > 0f)
			return m_FallbackBlendDuration;
		return WeaponPoseAutoCapabilityCache.DefaultTransitionSeconds(_from, _to);
	}

	private void StopPoseBlend()
	{
		m_IsPoseBlendAnimating = false;
		m_PoseBlendElapsed = 0f;
		m_LastPoseBlendAdvanceFrame = -1;
	}

	private void NotifyIkPoseSideIfChanged()
	{
		WeaponPoseState side = GetEffectivePoseForIk();
		if (m_HasIkPoseSide && side == m_LastIkPoseSide)
			return;
		m_HasIkPoseSide = true;
		m_LastIkPoseSide = side;
		ReadyPoseBlendChanged?.Invoke();
		m_ReadyHands?.RefreshAnimatorPoseParameters();
	}

	private void CacheWeaponRoot()
	{
		bool useRocketLauncher = m_RocketLauncherOrder != null && m_RocketLauncherOrder.ShouldDriveWeaponPose;
		m_WeaponRoot = useRocketLauncher
			? m_RocketLauncherOrder.HandLauncherRoot
			: m_UnitEquipment != null
				? m_UnitEquipment.MainWeaponRoot
				: null;
	}

	private void ResolveWeaponHoldLayer()
	{
		m_WeaponHoldLayerIndex = m_Animator != null ? m_Animator.GetLayerIndex(WeaponHoldLayerName) : -1;
	}

	private void ApplyWeaponHoldImmediate()
	{
		ResolveWeaponHoldLayer();
		if (m_WeaponHoldLayerIndex < 0)
			return;

		int stance = ReadStance();
		m_LastStance = stance;
		m_Animator.SetLayerWeight(m_WeaponHoldLayerIndex, ShouldShowWeaponHoldLayer(m_TargetPose) ? 1f : 0f);
		if (TryGetStateName(m_TargetPose, stance, out string stateName))
			m_Animator.CrossFadeInFixedTime(stateName, 0.01f, m_WeaponHoldLayerIndex, 0f);
	}

	private void CrossFadeWeaponHold(WeaponPoseState _pose, float _duration)
	{
		if (m_WeaponHoldLayerIndex < 0)
			ResolveWeaponHoldLayer();
		if (m_WeaponHoldLayerIndex < 0)
			return;

		int stance = ReadStance();
		m_LastStance = stance;
		if (!TryGetStateName(_pose, stance, out string stateName))
			return;

		m_Animator.CrossFadeInFixedTime(stateName, Mathf.Max(0.01f, _duration), m_WeaponHoldLayerIndex, 0f);
	}

	private void UpdateWeaponHoldStateForStance()
	{
		int stance = ReadStance();
		if (stance == m_LastStance)
			return;

		CrossFadeWeaponHold(m_TargetPose, Mathf.Max(0.01f, m_FallbackBlendDuration));
	}

	private int ReadStance() =>
		m_Animator != null ? m_Animator.GetInteger(s_Stance) : (int)LocomotionStance.Standing;

	private void UpdateWeaponHoldLayerWeight()
	{
		if (m_Animator == null)
			return;

		bool wasUnresolved = m_WeaponHoldLayerIndex < 0;
		if (wasUnresolved)
			ResolveWeaponHoldLayer();
		if (m_WeaponHoldLayerIndex < 0)
			return;
		if (wasUnresolved && TryGetStateName(m_TargetPose, ReadStance(), out _))
			CrossFadeWeaponHold(m_TargetPose, 0.01f);

		float target = ShouldShowWeaponHoldLayer(m_TargetPose) ? 1f : 0f;
		float current = m_Animator.GetLayerWeight(m_WeaponHoldLayerIndex);
		float speed = 1f / Mathf.Max(0.05f, m_PoseBlendDuration);
		m_Animator.SetLayerWeight(m_WeaponHoldLayerIndex, Mathf.MoveTowards(current, target, speed * Time.deltaTime));
	}

	private void RefreshActionSuppression()
	{
		bool weaponAction = (m_WeaponReload != null && m_WeaponReload.IsReloadBusy)
		                    || (m_MagazineLoading != null &&
		                        (m_MagazineLoading.IsLoadingMagazine || m_MagazineLoading.IsLoadingAllMagazines));
		bool medical = (m_SelfStabilization != null && m_SelfStabilization.IsHealPresentationActive)
		               || (m_StabilizeOther != null && m_StabilizeOther.IsHealPresentationActive);
		bool carrying = m_BusyState != null &&
		                m_BusyState.HasReason(UnitBusyState.BusyReason.CarryingFallen);
		bool grenadeThrow = m_GrenadeThrow != null && m_GrenadeThrow.IsThrowAnimPlaying;

		SetWeaponHoldSuppressed(WeaponHoldSuppressReason.WeaponAction, weaponAction);
		SetWeaponHoldSuppressed(WeaponHoldSuppressReason.Medical, medical);
		SetWeaponHoldSuppressed(WeaponHoldSuppressReason.CarryActor, carrying);
		SetWeaponHoldSuppressed(WeaponHoldSuppressReason.GrenadeThrow, grenadeThrow);
	}

	private bool ShouldShowWeaponHoldLayer(WeaponPoseState _pose)
	{
		if (m_CoverLeftAim)
			return false;
		if (m_HoldSuppressReasons != WeaponHoldSuppressReason.None)
			return false;
		if (!UnitPoseResolver.ShowsWeaponHold(_pose, UnitPoseResolver.IsSeatedAnimatorState(m_Animator)))
			return false;
		if (m_RocketLauncherOrder != null && m_RocketLauncherOrder.ShouldDriveWeaponPose)
			return false;
		if (m_UnitEquipment != null && m_UnitEquipment.IsOperatingVehicleTurret)
			return false;
		if (m_UnitEquipment == null || !m_UnitEquipment.IsMainWeaponVisualActive)
			return false;
		return true;
	}

	private static bool TryGetStateName(WeaponPoseState _pose, int _stance, out string _stateName)
	{
		bool crouch = _stance == (int)LocomotionStance.Crouch;
		switch (_pose)
		{
			case WeaponPoseState.LowReady:
				_stateName = crouch ? CrouchLowReadyStateName : LowReadyStateName;
				return true;
			case WeaponPoseState.HighReady:
				_stateName = crouch ? CrouchHighReadyStateName : HighReadyStateName;
				return true;
			case WeaponPoseState.Aiming:
				_stateName = crouch ? CrouchAimingStateName : AimingStateName;
				return true;
			case WeaponPoseState.HipFire:
				_stateName = crouch ? CrouchHipFireStateName : HipFireStateName;
				return true;
			default:
				_stateName = null;
				return false;
		}
	}

	private bool IsVehiclePassengerFireCapable()
	{
		if (m_UnitEquipment != null && m_UnitEquipment.IsOperatingVehicleTurret)
			return false;
		EnsureVehiclePassengerState();
		return m_VehiclePassengerState != null && m_VehiclePassengerState.IsFireCapable;
	}

	private VehiclePassengerState EnsureVehiclePassengerState()
	{
		if (m_VehiclePassengerState != null)
			return m_VehiclePassengerState;
		if (m_VehiclePassengerLookupDone)
			return null;
		m_VehiclePassengerLookupDone = true;
		m_VehiclePassengerState = ComponentLookup.SelfOrParent<VehiclePassengerState>(this);
		return m_VehiclePassengerState;
	}

	private void LogPoseTransition()
	{
		if (!m_LogPoseTransitions)
			return;
		if (m_RtsMember != null && !m_RtsMember.IsSelected)
			return;
		Debug.Log($"[WeaponHold] {name} {m_CurrentPose}→{m_TargetPose} dur={m_PoseBlendDuration:F2}s", this);
	}
	#endregion
}
