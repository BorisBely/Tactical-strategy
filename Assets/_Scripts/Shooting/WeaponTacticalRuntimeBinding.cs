using UnityEngine;

/// <summary>
/// #15A.2 production adapter: infantry weapon runtime → WeaponTacticalProfile.
/// Mapping stays centralized in <see cref="WeaponTacticalProfiles.FromWeapon"/>.
/// The preference evaluator never sees M4 / M249 / SVD / Benelli by name.
/// </summary>
public static class WeaponTacticalRuntimeBinding
{
	#region Public Methods
	public static WeaponDefinition ResolveDefinition(Component _host)
	{
		if (_host == null)
			return null;
		if (_host.TryGetComponent(out UnitWeaponRuntime runtime) &&
		    runtime != null &&
		    runtime.CurrentWeaponDefinition != null)
			return runtime.CurrentWeaponDefinition;
		if (_host.TryGetComponent(out UnitEquipment equipment) &&
		    equipment != null &&
		    equipment.EquippedDefinition != null)
			return equipment.EquippedDefinition.WeaponDefinition;
		return null;
	}

	public static WeaponTacticalProfile GetTacticalProfile(WeaponDefinition _weapon)
	{
		return WeaponTacticalProfiles.FromWeapon(_weapon);
	}

	public static WeaponTacticalProfile GetTacticalProfile(Component _host)
	{
		return GetTacticalProfile(ResolveDefinition(_host));
	}

	public static string WeaponName(WeaponDefinition _weapon)
	{
		return _weapon != null && !string.IsNullOrEmpty(_weapon.name) ? _weapon.name : "none";
	}

	public static float WorkingRangeMeters(WeaponDefinition _weapon)
	{
		if (_weapon == null)
			return WeaponTacticalProfiles.PreferenceReferenceRangeMeters;
		return WeaponFireDisciplineProfile.GetWorkingRangeMeters(_weapon);
	}
	#endregion
}
