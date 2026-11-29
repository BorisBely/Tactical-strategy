using UnityEngine;

/// <summary>Compatibility shell for the retired FINAL weapon TRS commit.
/// The weapon is now a direct child of Hand_R and its local TRS is owned by the weapon prefab.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(UnitEquippedWeaponPose))]
[DefaultExecutionOrder(68)]
internal sealed class UnitEquippedWeaponPoseCommit : MonoBehaviour
{
	private void Update() { }
}
