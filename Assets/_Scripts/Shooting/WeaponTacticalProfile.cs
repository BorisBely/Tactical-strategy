using UnityEngine;

/// <summary>
/// #15A.0 Weapon Tactical Role. Softer than WeaponClassType: Role = preference, not restriction.
/// Role ≠ Class — one weapon type may later carry different tactical profiles.
/// </summary>
public enum WeaponTacticalRole
{
	GenericRifle = 0,
	LmgSupport = 1,
	SniperDmr = 2,
	ShotgunCqb = 3,
	/// <summary>Default for weapons without a tactical preference. Missing profile ≠ NoPosition ≠ Fire disabled.</summary>
	Neutral = 4
}

/// <summary>
/// #15A.0 tactical distance preference band. NOT WorkingRange meters, NOT EffectiveRange,
/// NOT OpticRange — those stay physical/ballistic quantities.
/// </summary>
public enum WeaponTacticalDistance
{
	Near = 0,
	Mid = 1,
	Far = 2
}

/// <summary>Tactical sector-width preference. Wide for support weapons, narrow for precision.</summary>
public enum WeaponTacticalSectorWidth
{
	Narrow = 0,
	Standard = 1,
	Wide = 2
}

/// <summary>
/// #15A.0 immutable tactical preference contract. Answers only:
/// «какое тактическое поведение этому оружию желательно?».
/// It never forbids an action, never moves, never touches G6 / Fire / Readiness / RoE / Zone.
/// PreferenceStrength: 0 = почти безразлично, 1 = сильное предпочтение (never a ban).
/// All suitability fields are 0..1. Read-only after load.
/// </summary>
public readonly struct WeaponTacticalProfile
{
	#region Public Fields
	public readonly WeaponTacticalRole Role;
	public readonly WeaponTacticalDistance PreferredDistance;
	/// <summary>0..1 fraction of the class working range around PreferredDistance.</summary>
	public readonly float PreferredDistanceTolerance;
	public readonly WeaponTacticalSectorWidth PreferredSectorWidth;
	/// <summary>0..1 how much stable LOS matters for this role.</summary>
	public readonly float PreferredLOSStability;
	/// <summary>0..1 suitability of close corners / rooms.</summary>
	public readonly float CQBSuitability;
	/// <summary>0..1 suitability of open areas.</summary>
	public readonly float OpenAreaSuitability;
	/// <summary>0..1 how strongly the role prefers to hold a stable position.</summary>
	public readonly float PositionStabilityPreference;
	/// <summary>0..1 tolerance of being exposed.</summary>
	public readonly float ExposureTolerance;
	/// <summary>0..1 preference strength. 0 = почти безразлично. Never a restriction.</summary>
	public readonly float PreferenceStrength;
	#endregion

	#region Constructors
	public WeaponTacticalProfile(
		WeaponTacticalRole _role,
		WeaponTacticalDistance _preferredDistance,
		float _preferredDistanceTolerance,
		WeaponTacticalSectorWidth _preferredSectorWidth,
		float _preferredLOSStability,
		float _cqbSuitability,
		float _openAreaSuitability,
		float _positionStabilityPreference,
		float _exposureTolerance,
		float _preferenceStrength)
	{
		Role = _role;
		PreferredDistance = _preferredDistance;
		PreferredDistanceTolerance = Mathf.Clamp01(_preferredDistanceTolerance);
		PreferredSectorWidth = _preferredSectorWidth;
		PreferredLOSStability = Mathf.Clamp01(_preferredLOSStability);
		CQBSuitability = Mathf.Clamp01(_cqbSuitability);
		OpenAreaSuitability = Mathf.Clamp01(_openAreaSuitability);
		PositionStabilityPreference = Mathf.Clamp01(_positionStabilityPreference);
		ExposureTolerance = Mathf.Clamp01(_exposureTolerance);
		PreferenceStrength = Mathf.Clamp01(_preferenceStrength);
	}
	#endregion

	#region Public Properties
	public bool IsValid => PreferenceStrength >= 0f && PreferenceStrength <= 1f;

	/// <summary>False for the Neutral default: no tactical preference is expressed.</summary>
	public bool HasPreference => Role != WeaponTacticalRole.Neutral && PreferenceStrength > 0f;
	#endregion
}

/// <summary>
/// #15A.0 canonical profiles. Deterministic, immutable, shared. Rank is NOT an input (#15B).
/// Zone / DesiredPosition / Exposure / ThreatDirection are downstream consumers — .0 changes none of them.
/// </summary>
public static class WeaponTacticalProfiles
{
	#region Constants
	/// <summary>
	/// #15A.1 reference range for mapping a candidate distance into the discipline band when the
	/// caller has no weapon-specific WorkingRange. Telemetry/normalization only — never a limit.
	/// </summary>
	public const float PreferenceReferenceRangeMeters = 300f;
	#endregion

	#region Public Methods
	public static WeaponTacticalProfile Neutral()
	{
		return new WeaponTacticalProfile(
			WeaponTacticalRole.Neutral,
			WeaponTacticalDistance.Mid,
			1f,
			WeaponTacticalSectorWidth.Standard,
			0f,
			0f,
			0f,
			0f,
			0f,
			0f);
	}

	public static WeaponTacticalProfile GenericRifle()
	{
		return new WeaponTacticalProfile(
			WeaponTacticalRole.GenericRifle,
			WeaponTacticalDistance.Mid,
			0.35f,
			WeaponTacticalSectorWidth.Standard,
			0.4f,
			0.6f,
			0.7f,
			0.4f,
			0.5f,
			0.35f);
	}

	public static WeaponTacticalProfile LmgSupport()
	{
		return new WeaponTacticalProfile(
			WeaponTacticalRole.LmgSupport,
			WeaponTacticalDistance.Far,
			0.3f,
			WeaponTacticalSectorWidth.Wide,
			0.7f,
			0.25f,
			0.85f,
			0.8f,
			0.45f,
			0.7f);
	}

	public static WeaponTacticalProfile SniperDmr()
	{
		return new WeaponTacticalProfile(
			WeaponTacticalRole.SniperDmr,
			WeaponTacticalDistance.Far,
			0.2f,
			WeaponTacticalSectorWidth.Narrow,
			0.9f,
			0.1f,
			0.9f,
			0.85f,
			0.2f,
			0.9f);
	}

	public static WeaponTacticalProfile ShotgunCqb()
	{
		return new WeaponTacticalProfile(
			WeaponTacticalRole.ShotgunCqb,
			WeaponTacticalDistance.Near,
			0.3f,
			WeaponTacticalSectorWidth.Standard,
			0.3f,
			0.9f,
			0.3f,
			0.35f,
			0.7f,
			0.75f);
	}

	public static WeaponTacticalProfile Resolve(WeaponTacticalRole _role)
	{
		return _role switch
		{
			WeaponTacticalRole.LmgSupport => LmgSupport(),
			WeaponTacticalRole.SniperDmr => SniperDmr(),
			WeaponTacticalRole.ShotgunCqb => ShotgunCqb(),
			WeaponTacticalRole.GenericRifle => GenericRifle(),
			_ => Neutral()
		};
	}

	/// <summary>
	/// #15A.0 weapon → role mapping. Class-based, one-way (Role ≠ Class):
	/// the same weapon type may later carry a different profile. Missing/null → Neutral.
	/// Does not touch WorkingRange / EffectiveRange / OpticRange / G6.
	/// </summary>
	public static WeaponTacticalRole ResolveRole(WeaponDefinition _weapon)
	{
		if (_weapon == null)
			return WeaponTacticalRole.Neutral;

		switch (_weapon.WeaponClass)
		{
			case WeaponClassType.Shotgun:
				return WeaponTacticalRole.ShotgunCqb;
			case WeaponClassType.LightMachineGun:
			case WeaponClassType.HeavyMachineGun:
			case WeaponClassType.AutomaticGrenadeLauncher:
				return WeaponTacticalRole.LmgSupport;
			case WeaponClassType.SniperRifle:
				return WeaponTacticalRole.SniperDmr;
		}

		WeaponDistanceCurveLibrary.WeaponBalanceKind kind =
			WeaponDistanceCurveLibrary.ResolveKind(_weapon);
		return kind switch
		{
			WeaponDistanceCurveLibrary.WeaponBalanceKind.Marksman => WeaponTacticalRole.SniperDmr,
			WeaponDistanceCurveLibrary.WeaponBalanceKind.Dmr => WeaponTacticalRole.SniperDmr,
			WeaponDistanceCurveLibrary.WeaponBalanceKind.ShotgunCqb => WeaponTacticalRole.ShotgunCqb,
			WeaponDistanceCurveLibrary.WeaponBalanceKind.CqbShort => WeaponTacticalRole.GenericRifle,
			WeaponDistanceCurveLibrary.WeaponBalanceKind.CqbControlled => WeaponTacticalRole.GenericRifle,
			_ => WeaponTacticalRole.GenericRifle
		};
	}

	public static WeaponTacticalProfile FromWeapon(WeaponDefinition _weapon)
	{
		return Resolve(ResolveRole(_weapon));
	}
	#endregion
}
