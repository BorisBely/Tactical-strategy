using System;
using UnityEngine;

/// <summary>
/// Appearance key of a unit ghost: body variant, gear and equipped weapon.
/// Units with equal signatures share one pooled ghost visual.
/// </summary>
public struct CoverAppearanceSignature : IEquatable<CoverAppearanceSignature>
{
	#region Public Fields
	public int WeaponId;
	public int HeadId;
	public int BackId;
	public int ArmorIndex;
	public int Gender;
	public int BodyArchetype;
	public int Hash;
	#endregion

	#region Public Methods
	public static CoverAppearanceSignature Compute(GameObject _unit)
	{
		CoverAppearanceSignature signature = default;
		signature.ArmorIndex = -1;
		if (_unit == null)
			return signature;

		UnitEquipment equipment = Find<UnitEquipment>(_unit);
		if (equipment != null)
		{
			ItemDefinition weapon = equipment.EquippedDefinition;
			signature.WeaponId = weapon != null ? weapon.GetEntityId().GetHashCode() : 0;
		}

		UnitHeadEquipment head = Find<UnitHeadEquipment>(_unit);
		if (head != null)
		{
			ItemDefinition headDefinition = head.EquippedDefinition;
			signature.HeadId = headDefinition != null ? headDefinition.GetEntityId().GetHashCode() : 0;
		}

		UnitBackEquipment back = Find<UnitBackEquipment>(_unit);
		if (back != null)
		{
			ItemDefinition backDefinition = back.EquippedDefinition;
			signature.BackId = backDefinition != null ? backDefinition.GetEntityId().GetHashCode() : 0;
		}

		MissionPrepUnitArmorVisualController armor = Find<MissionPrepUnitArmorVisualController>(_unit);
		if (armor != null)
			signature.ArmorIndex = armor.CurrentArmorIndex;

		UnitCharacterAppearance appearance = Find<UnitCharacterAppearance>(_unit);
		if (appearance != null)
			signature.Gender = (int)appearance.Gender;

		UnitBodyMeshSelector bodyMesh = Find<UnitBodyMeshSelector>(_unit);
		if (bodyMesh != null)
			signature.BodyArchetype = (int)bodyMesh.CurrentArchetype;

		int hash = 17;
		hash = hash * 31 + signature.WeaponId;
		hash = hash * 31 + signature.HeadId;
		hash = hash * 31 + signature.BackId;
		hash = hash * 31 + signature.ArmorIndex;
		hash = hash * 31 + signature.Gender;
		hash = hash * 31 + signature.BodyArchetype;
		signature.Hash = hash;
		return signature;
	}

	public bool Equals(CoverAppearanceSignature _other)
	{
		return WeaponId == _other.WeaponId &&
		       HeadId == _other.HeadId &&
		       BackId == _other.BackId &&
		       ArmorIndex == _other.ArmorIndex &&
		       Gender == _other.Gender &&
		       BodyArchetype == _other.BodyArchetype;
	}

	public override bool Equals(object _obj)
	{
		return _obj is CoverAppearanceSignature other && Equals(other);
	}

	public override int GetHashCode()
	{
		return Hash;
	}
	#endregion

	#region Private Methods
	private static T Find<T>(GameObject _unit) where T : Component
	{
		if (_unit == null)
			return null;
		if (_unit.TryGetComponent(out T component))
			return component;
		return _unit.GetComponentInChildren<T>(true);
	}
	#endregion
}
