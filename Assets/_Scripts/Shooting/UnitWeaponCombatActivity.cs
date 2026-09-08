using UnityEngine;

/// <summary>PERF-ARCH.1: shared predicates for weapon combat component tick gating.</summary>
public static class UnitWeaponCombatActivity
{
	public static bool ShouldTickAimProgress(
		UnitWeaponRuntime _weaponRuntime,
		bool _canAccumulateAim)
	{
		if (_weaponRuntime == null || _weaponRuntime.CurrentWeaponDefinition == null)
			return false;
		float progress = _weaponRuntime.TransientState != null
			? _weaponRuntime.TransientState.AimProgress01
			: 0f;
		return _canAccumulateAim || progress > 0.0001f;
	}

	public static bool ShouldTickRecoil(UnitWeaponRuntime _weaponRuntime)
	{
		if (_weaponRuntime == null || _weaponRuntime.TransientState == null)
			return false;
		return _weaponRuntime.TransientState.RecoilOffset.sqrMagnitude > 1e-10f;
	}

	public static bool ShouldTickFireDiscipline(bool _canEngage, int _phaseIdle)
	{
		return _canEngage || _phaseIdle != 0;
	}

	public static bool ShouldTickReload(bool _isReloadBusy, bool _isCyclingBolt, bool _isLoadingLmgBelt)
	{
		return _isReloadBusy || _isCyclingBolt || _isLoadingLmgBelt;
	}
}
