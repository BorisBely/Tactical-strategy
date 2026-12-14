using System;

/// <summary>
/// Готовый снапшот эффектов травм; движение, стрельба и стамина читают числа за O(1).
/// </summary>
public struct UnitInjuryEffects
{
	public bool ArmsWounded;
	public bool LegsWounded;
	public bool HeavyPain;
	public bool NoSprint;
	public float MovementSpeedMultiplier;
	public float AimTimeMultiplier;
	public float DispersionMultiplier;
	public float ReloadSpeedMultiplier;
	public float RecoilAddedMultiplier;
	public float RecoilRecoveryMultiplier;
	public float StaminaCapacityMultiplier;
	public float StaminaDrainMultiplier;
	public float StaminaRecoveryMultiplier;

	public static UnitInjuryEffects Neutral()
	{
		return new UnitInjuryEffects
		{
			MovementSpeedMultiplier = 1f,
			AimTimeMultiplier = 1f,
			DispersionMultiplier = 1f,
			ReloadSpeedMultiplier = 1f,
			RecoilAddedMultiplier = 1f,
			RecoilRecoveryMultiplier = 1f,
			StaminaCapacityMultiplier = 1f,
			StaminaDrainMultiplier = 1f,
			StaminaRecoveryMultiplier = 1f
		};
	}

	public bool Equals(UnitInjuryEffects _other)
	{
		return ArmsWounded == _other.ArmsWounded &&
		       LegsWounded == _other.LegsWounded &&
		       HeavyPain == _other.HeavyPain &&
		       NoSprint == _other.NoSprint &&
		       MovementSpeedMultiplier == _other.MovementSpeedMultiplier &&
		       AimTimeMultiplier == _other.AimTimeMultiplier &&
		       DispersionMultiplier == _other.DispersionMultiplier &&
		       ReloadSpeedMultiplier == _other.ReloadSpeedMultiplier &&
		       RecoilAddedMultiplier == _other.RecoilAddedMultiplier &&
		       RecoilRecoveryMultiplier == _other.RecoilRecoveryMultiplier &&
		       StaminaCapacityMultiplier == _other.StaminaCapacityMultiplier &&
		       StaminaDrainMultiplier == _other.StaminaDrainMultiplier &&
		       StaminaRecoveryMultiplier == _other.StaminaRecoveryMultiplier;
	}
}
