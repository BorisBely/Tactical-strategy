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
	#endregion

	#region Public API
	public bool AppliedThisFrame { get; private set; }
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

		if (m_RightUpperArm == null || m_RightLowerArm == null || m_RightHand == null)
			CacheArmBones();
		if (m_RightUpperArm == null || m_RightLowerArm == null || m_RightHand == null)
			return;

		Vector3 kickWorld = m_Recoil.GetCurrentKickTranslationWorld() * ResolveArmRecoilScale();
		if (kickWorld.sqrMagnitude < c_EpsilonSqr)
			return;

		ApplyCarry(kickWorld);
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
	}

	private void ApplyCarry(Vector3 _kickWorld)
	{
		float shoulderCarry = Mathf.Clamp01(m_ShoulderCarry);
		float elbowCarry = Mathf.Clamp(Mathf.Max(m_ElbowCarry, shoulderCarry), 0f, 1f);

		Vector3 handTarget = m_RightHand.position;
		Quaternion handTargetRotation = m_RightHand.rotation;
		Vector3 elbowTarget = m_RightLowerArm.position + _kickWorld * elbowCarry;

		if (m_RightShoulder != null)
			m_RightShoulder.position += _kickWorld * shoulderCarry;

		Vector3 upperPosition = m_RightUpperArm.position;
		Vector3 currentUpper = m_RightLowerArm.position - upperPosition;
		Vector3 desiredUpper = elbowTarget - upperPosition;
		if (currentUpper.sqrMagnitude > c_EpsilonSqr && desiredUpper.sqrMagnitude > c_EpsilonSqr)
			m_RightUpperArm.rotation = Quaternion.FromToRotation(currentUpper, desiredUpper) * m_RightUpperArm.rotation;

		m_RightLowerArm.position = elbowTarget;

		Vector3 currentLower = m_RightHand.position - m_RightLowerArm.position;
		Vector3 desiredLower = handTarget - m_RightLowerArm.position;
		if (currentLower.sqrMagnitude > c_EpsilonSqr && desiredLower.sqrMagnitude > c_EpsilonSqr)
			m_RightLowerArm.rotation = Quaternion.FromToRotation(currentLower, desiredLower) * m_RightLowerArm.rotation;

		m_RightHand.SetPositionAndRotation(handTarget, handTargetRotation);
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
