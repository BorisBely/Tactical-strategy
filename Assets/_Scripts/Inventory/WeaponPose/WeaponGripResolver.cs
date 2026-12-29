using System;
using UnityEngine;

/// <summary>
/// Equip-time cache + event-driven left-hand IK target selection.
/// The right hand owns the weapon (weapon is a child of Hand_R); there is no right-hand IK target
/// for infantry anymore. Turret/rocket launcher keep their own world-space targets.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(69)]
public sealed class WeaponGripResolver : MonoBehaviour
{
	[SerializeField] private UnitEquipment m_UnitEquipment;
	[SerializeField] private UnitEquippedWeaponPose m_WeaponPose;
	[SerializeField] private UnitAnimatorStance m_Stance;
	[SerializeField] private VehiclePassengerState m_VehiclePassengerState;
	[SerializeField, Range(0f, 1f)] private float m_DefaultLeftWeight = 0.9f;

	private HandIkState m_CurrentState;
	private WeaponHoldContext m_HoldContext;
	private bool m_LastSwappedToLeftHand;
	private bool m_StanceBlending;
	private WeaponStance m_StanceBlendFrom;
	private WeaponStance m_StanceBlendTo;
	private float m_StanceBlend01 = 1f;

	public HandIkState CurrentState => m_CurrentState;
	public bool HasGripRig => m_CurrentState.LeftTarget != null || m_CurrentState.RightTarget != null;
	public WeaponHoldContext HoldContext => m_HoldContext;
	public float LastRightTargetJumpMeters => 0f;
	public float DefaultLeftWeight => m_DefaultLeftWeight;
	public float DefaultRightWeight => 0f;

	public event Action TargetsChanged;

	private void Awake() => ResolveRefs();

	private void OnEnable()
	{
		Subscribe();
		RebuildCache();
		RefreshTargets(force: true);
	}

	private void OnDisable() => Unsubscribe();

	private void Update()
	{
		RefreshTargets(force: false);
		RebuildHoldContext();
	}

	/// <summary>Call after equip or prefab save.</summary>
	public void RebuildCache()
	{
		ResolveRefs();
		if (m_UnitEquipment != null)
			m_UnitEquipment.ResolveGripTargets();
		RefreshLeftTarget();
	}

	public void RefreshLeftTarget()
	{
		if (m_UnitEquipment == null)
			m_UnitEquipment = ComponentLookup.SelfOrParent<UnitEquipment>(this);
		bool swapped = m_UnitEquipment != null && m_UnitEquipment.IsWeaponHeldInLeftHandForBlindLeft;
		Transform grip = m_UnitEquipment != null ? m_UnitEquipment.GripLeftHandTarget : null;
		m_LastSwappedToLeftHand = swapped;
		m_CurrentState.LeftTarget = swapped ? null : grip;
		m_CurrentState.LeftWeight = swapped ? 0f : m_DefaultLeftWeight;
		m_CurrentState.RightTarget = swapped ? grip : null;
		m_CurrentState.RightWeight = swapped ? m_DefaultLeftWeight : 0f;
		TargetsChanged?.Invoke();
	}

	public void RefreshTargets(bool force = false)
	{
		if (m_UnitEquipment == null)
			return;

		bool swapped = m_UnitEquipment.IsWeaponHeldInLeftHandForBlindLeft;
		Transform grip = m_UnitEquipment.GripLeftHandTarget;
		Transform left = swapped ? null : grip;
		Transform right = swapped ? grip : null;
		if (!force && swapped == m_LastSwappedToLeftHand && left == m_CurrentState.LeftTarget &&
		    right == m_CurrentState.RightTarget)
			return;

		m_LastSwappedToLeftHand = swapped;
		m_CurrentState.LeftTarget = left;
		m_CurrentState.LeftWeight = swapped ? 0f : m_DefaultLeftWeight;
		m_CurrentState.RightTarget = right;
		m_CurrentState.RightWeight = swapped ? m_DefaultLeftWeight : 0f;

		WeaponStance stance = ResolveStance();
		if (force || stance != m_StanceBlendTo)
		{
			m_StanceBlendFrom = m_StanceBlendTo;
			m_StanceBlendTo = stance;
			m_StanceBlend01 = force ? 1f : 0f;
			m_StanceBlending = !force && m_StanceBlendFrom != m_StanceBlendTo;
		}

		TargetsChanged?.Invoke();
	}

	private void RebuildHoldContext()
	{
		float dt = Time.deltaTime;
		if (m_StanceBlending)
		{
			m_StanceBlend01 = Mathf.Min(1f, m_StanceBlend01 + dt / 0.2f);
			if (m_StanceBlend01 >= 0.999f)
			{
				m_StanceBlend01 = 1f;
				m_StanceBlending = false;
				m_StanceBlendFrom = m_StanceBlendTo;
			}
		}

		WeaponPoseState pose = m_WeaponPose != null ? m_WeaponPose.TargetPose : WeaponPoseState.LowReady;
		m_HoldContext = new WeaponHoldContext
		{
			StanceFrom = m_StanceBlending ? m_StanceBlendFrom : m_StanceBlendTo,
			StanceTo = m_StanceBlendTo,
			StanceBlend01 = m_StanceBlend01,
			PoseFrom = pose,
			PoseTo = pose,
			PoseBlend01 = 1f,
			IsPoseBlending = false,
			IsStanceBlending = m_StanceBlending,
		};
	}

	private WeaponStance ResolveStance()
	{
		if (m_VehiclePassengerState != null && m_VehiclePassengerState.IsFireCapable)
			return WeaponStance.Vehicle;
		if (m_Stance != null && m_Stance.CurrentStance == LocomotionStance.Crouch)
			return WeaponStance.Crouching;
		return WeaponStance.Standing;
	}

	private void HandleEquipmentChanged() => RebuildCache();

	private void HandleReadyPoseChanged()
	{
		RefreshTargets(force: false);
	}

	private void Subscribe()
	{
		if (m_UnitEquipment != null)
			m_UnitEquipment.EquipmentChanged += HandleEquipmentChanged;
		if (m_WeaponPose != null)
		{
			m_WeaponPose.ReadyPoseBlendChanged += HandleReadyPoseChanged;
			m_WeaponPose.PoseChanged += HandleReadyPoseChanged;
		}
	}

	private void Unsubscribe()
	{
		if (m_UnitEquipment != null)
			m_UnitEquipment.EquipmentChanged -= HandleEquipmentChanged;
		if (m_WeaponPose != null)
		{
			m_WeaponPose.ReadyPoseBlendChanged -= HandleReadyPoseChanged;
			m_WeaponPose.PoseChanged -= HandleReadyPoseChanged;
		}
	}

	private void ResolveRefs()
	{
		if (m_UnitEquipment == null)
			m_UnitEquipment = GetComponent<UnitEquipment>() ?? GetComponentInParent<UnitEquipment>();
		if (m_WeaponPose == null)
			m_WeaponPose = GetComponent<UnitEquippedWeaponPose>() ?? GetComponentInParent<UnitEquippedWeaponPose>();
		if (m_Stance == null)
			m_Stance = GetComponent<UnitAnimatorStance>() ?? GetComponentInParent<UnitAnimatorStance>();
		if (m_VehiclePassengerState == null)
			m_VehiclePassengerState = GetComponentInParent<VehiclePassengerState>();
	}
}
