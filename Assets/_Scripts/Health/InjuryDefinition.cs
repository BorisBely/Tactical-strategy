using System;
using UnityEngine;

/// <summary>Тяжесть раны по энергии попадания.</summary>
public enum WoundSeverity
{
	Graze = 0,
	Normal = 1,
	Severe = 2
}

/// <summary>
/// Неизменяемые данные типа травмы. Экземпляр создаётся каталогом и не меняется в runtime.
/// </summary>
[Serializable]
public sealed class InjuryDefinition
{
	#region Identity
	public string Id;
	public string StatusKey;
	public string ConditionKey;
	public string DescriptionKey;
	public BodyPartType[] AllowedBodyParts = Array.Empty<BodyPartType>();
	#endregion

	#region Rules
	public int BaseSortPriority = 100;
	public WoundSeverity DefaultSeverity = WoundSeverity.Normal;
	public float LethalPressurePerSecond;
	public float StabilizedLethalPressurePerSecond;
	public bool InstantUnconscious;
	public WoundSeverity InstantUnconsciousMinimumSeverity = WoundSeverity.Normal;
	public WoundSeverity BulletInstantUnconsciousMinimumSeverity = WoundSeverity.Severe;
	public bool RequiresEvacuation;
	public bool CountsAsSeriousForDelayedUnconscious;
	public int MedkitCost = 25;
	public int HealCycles = 3;
	#endregion

	#region Effects
	public float MovementSpeedMultiplier = 1f;
	public float StabilizedMovementSpeedMultiplier;
	public bool NoSprint;
	public bool StabilizedNoSprint;
	public bool HeavyPain;
	public float AimTimeMultiplier = 1f;
	public float DispersionMultiplier = 1f;
	public float ReloadSpeedMultiplier = 1f;
	public float RecoilAddedMultiplier = 1f;
	public float RecoilRecoveryMultiplier = 1f;
	public float StaminaCapacityMultiplier = 1f;
	public float StaminaDrainMultiplier = 1f;
	public float StaminaRecoveryMultiplier = 1f;
	#endregion

	#region Public Methods
	public bool SupportsBodyPart(BodyPartType _bodyPart)
	{
		if (AllowedBodyParts == null || AllowedBodyParts.Length == 0)
			return true;
		if (_bodyPart == BodyPartType.Unknown)
			return false;

		for (int i = 0; i < AllowedBodyParts.Length; i++)
		{
			if (AllowedBodyParts[i] == _bodyPart)
				return true;
		}

		return false;
	}

	public bool TryGetSingleAllowedBodyPart(out BodyPartType _bodyPart)
	{
		_bodyPart = BodyPartType.Unknown;
		if (AllowedBodyParts == null || AllowedBodyParts.Length != 1)
			return false;

		_bodyPart = AllowedBodyParts[0];
		return true;
	}

	public bool CanCauseInstantUnconscious(WoundSeverity _severity, DamageSourceType _source)
	{
		if (!InstantUnconscious || _severity == WoundSeverity.Graze)
			return false;

		WoundSeverity minimumSeverity = _source == DamageSourceType.Bullet
			? BulletInstantUnconsciousMinimumSeverity
			: InstantUnconsciousMinimumSeverity;
		return _severity >= minimumSeverity;
	}

	public float GetPressurePerSecond(bool _stabilized, WoundSeverity _severity)
	{
		float baseRate = _stabilized ? StabilizedLethalPressurePerSecond : LethalPressurePerSecond;
		if (baseRate <= 0f)
			return 0f;

		return Mathf.Max(0f, baseRate) * InjurySeverityTable.GetBleedMultiplier(_severity);
	}

	public float GetStabilizedMovementSpeedMultiplier()
	{
		if (StabilizedMovementSpeedMultiplier > 0f)
			return StabilizedMovementSpeedMultiplier;

		return Mathf.Lerp(1f, Mathf.Max(0.01f, MovementSpeedMultiplier), InjurySeverityTable.StabilizedEffectMultiplier);
	}

	public float GetAimTimeMultiplier(bool _stabilized)
	{
		return ResolveNumeric(AimTimeMultiplier, _stabilized);
	}

	public float GetDispersionMultiplier(bool _stabilized)
	{
		return ResolveNumeric(DispersionMultiplier, _stabilized);
	}

	public float GetReloadSpeedMultiplier(bool _stabilized)
	{
		return ResolveNumeric(ReloadSpeedMultiplier, _stabilized);
	}

	public float GetRecoilAddedMultiplier(bool _stabilized)
	{
		return ResolveNumeric(RecoilAddedMultiplier, _stabilized);
	}

	public float GetRecoilRecoveryMultiplier(bool _stabilized)
	{
		return ResolveNumeric(RecoilRecoveryMultiplier, _stabilized);
	}

	public float GetStaminaCapacityMultiplier(bool _stabilized)
	{
		return ResolveNumeric(StaminaCapacityMultiplier, _stabilized);
	}

	public float GetStaminaDrainMultiplier(bool _stabilized)
	{
		return ResolveNumeric(StaminaDrainMultiplier, _stabilized);
	}

	public float GetStaminaRecoveryMultiplier(bool _stabilized)
	{
		return ResolveNumeric(StaminaRecoveryMultiplier, _stabilized);
	}

	private static float ResolveNumeric(float _injured, bool _stabilized)
	{
		float value = Mathf.Max(0.01f, _injured);
		if (!_stabilized)
			return value;

		return Mathf.Lerp(1f, value, InjurySeverityTable.StabilizedEffectMultiplier);
	}
	#endregion
}

/// <summary>Общие правила энергии раны, тяжести и множителей зон.</summary>
public static class InjurySeverityTable
{
	#region Constants
	public const float NoWoundThreshold = 3f;
	public const float NormalThreshold = 10f;
	public const float SevereThreshold = 50f;
	public const float AfterLimbEnergyMultiplier = 0.75f;
	public const float StabilizedEffectMultiplier = 0.5f;
	#endregion

	#region Public Methods
	public static float GetBodyPartWoundMultiplier(BodyPartType _bodyPart)
	{
		switch (_bodyPart)
		{
			case BodyPartType.Head:
			case BodyPartType.Neck:
				return 2.0f;
			case BodyPartType.Chest:
				return 1.3f;
			case BodyPartType.Abdomen:
				return 1.2f;
			default:
				return 1.0f;
		}
	}

	public static float ComputeWoundEnergy(float _damageAfterDistanceAndLimb, BodyPartType _bodyPart)
	{
		return Mathf.Max(0f, _damageAfterDistanceAndLimb) * GetBodyPartWoundMultiplier(_bodyPart);
	}

	public static bool TryEvaluateSeverity(float _woundEnergy, out WoundSeverity _severity)
	{
		if (_woundEnergy < NoWoundThreshold)
		{
			_severity = WoundSeverity.Graze;
			return false;
		}

		if (_woundEnergy >= SevereThreshold)
			_severity = WoundSeverity.Severe;
		else if (_woundEnergy >= NormalThreshold)
			_severity = WoundSeverity.Normal;
		else
			_severity = WoundSeverity.Graze;

		return true;
	}

	public static WoundSeverity EvaluateSeverity(float _woundEnergy)
	{
		TryEvaluateSeverity(_woundEnergy, out WoundSeverity severity);
		return severity;
	}

	public static float GetBleedMultiplier(WoundSeverity _severity)
	{
		switch (_severity)
		{
			case WoundSeverity.Graze:
				return 0.5f;
			case WoundSeverity.Severe:
				return 1.5f;
			default:
				return 1.0f;
		}
	}

	public static bool IsIncapacitating(WoundSeverity _severity)
	{
		return _severity >= WoundSeverity.Normal;
	}
	#endregion
}
