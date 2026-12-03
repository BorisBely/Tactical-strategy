using UnityEngine;

/// <summary>
/// Stage 16: cheap audible falloff. No Physics, no occlusion, not VisionRange.
/// </summary>
public static class SoundEvidenceMath
{
	#region Constants
	public const float GunshotRangeMeters = 300f;
	public const float ExplosionRangeMeters = 500f;
	public const float FootstepRangeMeters = 25f;
	public const float ImpactRangeMeters = 40f;

	public const float GunshotStrength = 1f;
	public const float ExplosionStrength = 1f;
	public const float FootstepStrength = 0.35f;
	public const float ImpactStrength = 0.5f;

	public const float FallbackSuppressorRangeReduction = 0.65f;
	#endregion

	#region Public Methods
	public static bool IsAudible(float _distanceSq, float _rangeSq)
	{
		if (_rangeSq <= 0f)
			return false;
		return _distanceSq <= _rangeSq;
	}

	public static float EvaluateConfidence(float _distance, float _strength, float _range)
	{
		if (_range <= 0f)
			return 0f;
		return Mathf.Clamp01(_strength * (1f - _distance / _range));
	}

	public static float DefaultGunshotRangeMeters(WeaponClassType _weaponClass)
	{
		switch (_weaponClass)
		{
			case WeaponClassType.Pistol:
				return 140f;
			case WeaponClassType.SubmachineGun:
				return 180f;
			case WeaponClassType.Shotgun:
				return 260f;
			case WeaponClassType.Rifle:
				return 300f;
			case WeaponClassType.LightMachineGun:
				return 340f;
			case WeaponClassType.SniperRifle:
				return 420f;
			case WeaponClassType.HeavyMachineGun:
				return 500f;
			case WeaponClassType.AutomaticGrenadeLauncher:
				return 450f;
			default:
				return 300f;
		}
	}

	public static float ResolveGunshotRangeMeters(
		WeaponDefinition _weapon,
		WeaponAttachmentDefinition _suppressor)
	{
		float baseRange = _weapon != null && _weapon.AiGunshotAudibleRangeMeters > 0f
			? _weapon.AiGunshotAudibleRangeMeters
			: DefaultGunshotRangeMeters(_weapon != null ? _weapon.WeaponClass : WeaponClassType.Unknown);

		if (_suppressor != null && _suppressor.AttachmentType == WeaponAttachmentType.Suppressor)
			baseRange *= 1f - Mathf.Clamp01(_suppressor.AiGunshotRangeReduction);

		return Mathf.Max(0f, baseRange);
	}

	public static float DefaultRangeMeters(SoundEventType _type)
	{
		switch (_type)
		{
			case SoundEventType.Gunshot:
				return GunshotRangeMeters;
			case SoundEventType.Explosion:
				return ExplosionRangeMeters;
			case SoundEventType.Footstep:
				return FootstepRangeMeters;
			case SoundEventType.Impact:
				return ImpactRangeMeters;
			default:
				return GunshotRangeMeters;
		}
	}

	public static float DefaultStrength(SoundEventType _type)
	{
		switch (_type)
		{
			case SoundEventType.Gunshot:
				return GunshotStrength;
			case SoundEventType.Explosion:
				return ExplosionStrength;
			case SoundEventType.Footstep:
				return FootstepStrength;
			case SoundEventType.Impact:
				return ImpactStrength;
			default:
				return GunshotStrength;
		}
	}

	public static WorldSoundEvent Create(
		Transform _source,
		Vector3 _position,
		SoundEventType _type)
	{
		return Create(_source, _position, _type, ResolveSourceTeam(_source));
	}

	public static WorldSoundEvent Create(
		Transform _source,
		Vector3 _position,
		SoundEventType _type,
		UnitTeamId _sourceTeam)
	{
		return new WorldSoundEvent
		{
			Source = _source,
			SourceTeam = _sourceTeam,
			Position = _position,
			Type = _type,
			Strength = DefaultStrength(_type),
			AudibleRangeMeters = DefaultRangeMeters(_type),
			Time = Time.time
		};
	}

	public static UnitTeamId ResolveSourceTeam(Transform _source)
	{
		if (_source == null)
			return UnitTeamId.Neutral;
		if (_source.TryGetComponent(out UnitTeam team) && team != null)
			return team.Team;
		team = _source.GetComponentInParent<UnitTeam>();
		return team != null ? team.Team : UnitTeamId.Neutral;
	}
	#endregion
}
