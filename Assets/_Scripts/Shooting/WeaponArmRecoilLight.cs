using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(UnitWeaponRecoil))]
[DefaultExecutionOrder(220)]
public sealed class WeaponArmRecoilLight : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private Animator m_Animator;
	[SerializeField] private UnitEquipment m_Equipment;
	[SerializeField] private UnitWeaponRecoil m_Recoil;
	[SerializeField] private UnitWeaponRuntime m_WeaponRuntime;
	[SerializeField, Range(0f, 1f)] private float m_ShoulderCarry = 0.22f;
	[SerializeField, Range(0f, 1f)] private float m_ElbowCarry = 0.5f;
	#endregion

	#region Private Fields
	private const float c_EpsilonSqr = 1e-8f;

	private Transform m_RightShoulder;
	private Transform m_RightUpperArm;
	private Transform m_RightLowerArm;
	private Transform m_RightHand;
	private Transform m_LeftShoulder;
	private Transform m_LeftUpperArm;
	private Transform m_LeftLowerArm;
	private Transform m_LeftHand;
	#endregion

	#region Public API
	public bool AppliedThisFrame { get; private set; }
	public bool LastAppliedLeftArm { get; private set; }
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (m_Animator == null)
			m_Animator = GetComponent<Animator>();
		if (m_Equipment == null)
			m_Equipment = GetComponent<UnitEquipment>();
		if (m_Recoil == null)
			m_Recoil = GetComponent<UnitWeaponRecoil>();
		if (m_WeaponRuntime == null)
			m_WeaponRuntime = GetComponent<UnitWeaponRuntime>();
		CacheArmBones();
	}

	private void OnEnable() => CacheArmBones();

	private void LateUpdate()
	{
		AppliedThisFrame = false;
		if (PerformanceIsolation.DisableAnimationIk)
			return;
		if (m_Animator == null || !m_Animator.enabled)
			return;
		if (m_Recoil == null || !m_Recoil.isActiveAndEnabled)
			return;
		if (!m_Recoil.ShouldApplyOverlayThisFrame() || !m_Recoil.CurrentState.isActive)
			return;

		bool leftHandOwnsWeapon = m_Equipment != null && m_Equipment.IsWeaponHeldInLeftHandForBlindLeft;
		Transform shoulder = leftHandOwnsWeapon ? m_LeftShoulder : m_RightShoulder;
		Transform upperArm = leftHandOwnsWeapon ? m_LeftUpperArm : m_RightUpperArm;
		Transform lowerArm = leftHandOwnsWeapon ? m_LeftLowerArm : m_RightLowerArm;
		Transform hand = leftHandOwnsWeapon ? m_LeftHand : m_RightHand;
		if (upperArm == null || lowerArm == null || hand == null)
		{
			CacheArmBones();
			shoulder = leftHandOwnsWeapon ? m_LeftShoulder : m_RightShoulder;
			upperArm = leftHandOwnsWeapon ? m_LeftUpperArm : m_RightUpperArm;
			lowerArm = leftHandOwnsWeapon ? m_LeftLowerArm : m_RightLowerArm;
			hand = leftHandOwnsWeapon ? m_LeftHand : m_RightHand;
		}
		if (upperArm == null || lowerArm == null || hand == null)
			return;

		Vector3 kickWorld = m_Recoil.GetCurrentKickTranslationWorld() * ResolveArmRecoilScale();
		if (kickWorld.sqrMagnitude < c_EpsilonSqr)
			return;

		ApplyCarry(kickWorld, shoulder, upperArm, lowerArm, hand);
		LastAppliedLeftArm = leftHandOwnsWeapon;
		AppliedThisFrame = true;
	}
	#endregion

	#region Private Methods
	private void CacheArmBones()
	{
		if (m_Animator == null)
			return;

		m_RightShoulder = m_Animator.GetBoneTransform(HumanBodyBones.RightShoulder);
		m_RightUpperArm = m_Animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
		m_RightLowerArm = m_Animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
		m_RightHand = m_Equipment != null && m_Equipment.RightHandAnchor != null
			? m_Equipment.RightHandAnchor
			: m_Animator.GetBoneTransform(HumanBodyBones.RightHand);

		m_LeftShoulder = m_Animator.GetBoneTransform(HumanBodyBones.LeftShoulder);
		m_LeftUpperArm = m_Animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
		m_LeftLowerArm = m_Animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
		m_LeftHand = m_Equipment != null && m_Equipment.LeftHandAnchor != null
			? m_Equipment.LeftHandAnchor
			: m_Animator.GetBoneTransform(HumanBodyBones.LeftHand);
	}

	private void ApplyCarry(
		Vector3 _kickWorld,
		Transform _shoulder,
		Transform _upperArm,
		Transform _lowerArm,
		Transform _hand)
	{
		float shoulderCarry = Mathf.Clamp01(m_ShoulderCarry);
		float elbowCarry = Mathf.Clamp(Mathf.Max(m_ElbowCarry, shoulderCarry), 0f, 1f);

		Vector3 handTarget = _hand.position;
		Quaternion handTargetRotation = _hand.rotation;
		Vector3 elbowTarget = _lowerArm.position + _kickWorld * elbowCarry;

		if (_shoulder != null)
			_shoulder.position += _kickWorld * shoulderCarry;

		Vector3 upperPosition = _upperArm.position;
		Vector3 currentUpper = _lowerArm.position - upperPosition;
		Vector3 desiredUpper = elbowTarget - upperPosition;
		if (currentUpper.sqrMagnitude > c_EpsilonSqr && desiredUpper.sqrMagnitude > c_EpsilonSqr)
			_upperArm.rotation = Quaternion.FromToRotation(currentUpper, desiredUpper) * _upperArm.rotation;

		_lowerArm.position = elbowTarget;

		Vector3 currentLower = _hand.position - _lowerArm.position;
		Vector3 desiredLower = handTarget - _lowerArm.position;
		if (currentLower.sqrMagnitude > c_EpsilonSqr && desiredLower.sqrMagnitude > c_EpsilonSqr)
			_lowerArm.rotation = Quaternion.FromToRotation(currentLower, desiredLower) * _lowerArm.rotation;

		_hand.SetPositionAndRotation(handTarget, handTargetRotation);
	}

	private float ResolveArmRecoilScale()
	{
		if (m_WeaponRuntime == null)
			m_WeaponRuntime = GetComponent<UnitWeaponRuntime>();
		WeaponDefinition definition = m_WeaponRuntime != null ? m_WeaponRuntime.CurrentWeaponDefinition : null;
		return definition != null ? Mathf.Max(0f, definition.ArmRecoilMultiplier) : 1f;
	}
	#endregion
}
