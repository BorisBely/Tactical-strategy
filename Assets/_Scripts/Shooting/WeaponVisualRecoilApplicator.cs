using UnityEngine;

/// <summary>
/// Applies <see cref="WeaponVisualRecoilState"/> to the weapon-owning hand (Hand_R normally, Hand_L in
/// BlindLeft) as an absolute overlay on this frame's animation pose. Does not write weapon local, pose,
/// or aim. The support-hand IK (order 250) follows the kicked weapon child.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(UnitWeaponRecoil))]
[DefaultExecutionOrder(200)]
public sealed class WeaponVisualRecoilApplicator : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private UnitWeaponRecoil m_Recoil;
	[SerializeField] private UnitEquipment m_Equipment;
	#endregion

	#region Public API
	public Quaternion LastHandBaseLocalRotation { get; private set; } = Quaternion.identity;
	public Quaternion LastHandFinalLocalRotation { get; private set; } = Quaternion.identity;
	public Vector3 LastHandBaseLocalPosition { get; private set; }
	public Vector3 LastHandFinalLocalPosition { get; private set; }
	public bool AppliedThisFrame { get; private set; }
	public Transform LastAppliedHand { get; private set; }
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (m_Recoil == null)
			m_Recoil = GetComponent<UnitWeaponRecoil>();
		if (m_Equipment == null)
			m_Equipment = GetComponent<UnitEquipment>();
	}

	private void LateUpdate()
	{
		if (PerformanceIsolation.DisableAnimationIk)
			return;
		AppliedThisFrame = false;
		if (m_Recoil == null || !m_Recoil.isActiveAndEnabled ||
		    !m_Recoil.ShouldApplyOverlayThisFrame() ||
		    !m_Recoil.CurrentState.isActive)
		{
			LastHandFinalLocalRotation = LastHandBaseLocalRotation;
			LastHandFinalLocalPosition = LastHandBaseLocalPosition;
			return;
		}

		Transform hand = m_Equipment != null ? m_Equipment.WeaponHandAnchor : null;
		if (hand == null)
			return;

		Quaternion recoilRotWorld = m_Recoil.BuildHandRotationOffsetWorld();
		Vector3 punchParent = m_Recoil.BuildHandParentSpaceTranslation(hand);

		Quaternion baseRot = hand.localRotation;
		Quaternion baseWorldRot = hand.rotation;
		Vector3 basePos = hand.localPosition;
		Vector3 finalPos = basePos + punchParent;

		hand.localPosition = finalPos;
		hand.rotation = recoilRotWorld * baseWorldRot;

		LastHandBaseLocalRotation = baseRot;
		LastHandFinalLocalRotation = hand.localRotation;
		LastHandBaseLocalPosition = basePos;
		LastHandFinalLocalPosition = finalPos;
		LastAppliedHand = hand;
		AppliedThisFrame = true;
	}
	#endregion
}
