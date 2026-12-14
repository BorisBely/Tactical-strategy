using UnityEngine;

/// <summary>
/// Фасад выбора травмы из <see cref="InjuryCatalog"/>: веса и definition-ссылки готовятся каталогом.
/// </summary>
public static class InjuryRollTable
{
	#region Constants
	public const float SevereFragmentDamageThreshold = 40f;
	public const float SevereBluntDamageThreshold = 40f;
	#endregion

	#region Public Methods
	public static InjuryUiEntry Roll(BodyPartType _bodyPart, DamageSourceType _source)
	{
		return Roll(_bodyPart, _source, 0f);
	}

	public static InjuryUiEntry Roll(BodyPartType _bodyPart, DamageSourceType _source, float _damage)
	{
		if (_source == DamageSourceType.Blunt)
			return RollBlunt(_bodyPart, _damage >= SevereBluntDamageThreshold);

		if (_source == DamageSourceType.Fragment || _source == DamageSourceType.Explosive)
			return RollFragment(_bodyPart, _damage >= SevereFragmentDamageThreshold);

		return CreateEntry(_bodyPart, DamageSourceType.Bullet, false, WoundSeverity.Normal, 0f, 1);
	}

	/// <summary>Blunt / vehicle injury without wound-energy model.</summary>
	public static InjuryUiEntry RollBlunt(BodyPartType _bodyPart, bool _severe)
	{
		WoundSeverity severity = _severe ? WoundSeverity.Severe : WoundSeverity.Normal;
		return CreateEntry(_bodyPart, DamageSourceType.Blunt, _severe, severity, 0f, 1);
	}

	/// <summary>Осколки и взрыв: сильнее кровотечения и переломы, чем у пули.</summary>
	public static InjuryUiEntry RollFragment(BodyPartType _bodyPart, bool _severe)
	{
		WoundSeverity severity = _severe ? WoundSeverity.Severe : WoundSeverity.Normal;
		return CreateEntry(
			_bodyPart,
			DamageSourceType.Fragment,
			_severe,
			severity,
			0f,
			1);
	}

	public static InjuryUiEntry ResolveFromHitZone(UnitBodyHitZone _hitZone, DamageSourceType _source)
	{
		return ResolveFromHitZone(_hitZone, _source, 0f);
	}

	public static InjuryUiEntry ResolveFromHitZone(UnitBodyHitZone _hitZone, DamageSourceType _source, float _damage)
	{
		BodyPartType bodyPart = _hitZone != null ? _hitZone.BodyPart : BodyPartType.Unknown;
		return Roll(bodyPart, _source, _damage);
	}

	/// <summary>
	/// Новая модель: энергия уже включает множитель зоны. Возвращает false ниже порога раны.
	/// </summary>
	public static bool TryRollFromWoundEnergy(
		BodyPartType _bodyPart,
		DamageSourceType _source,
		float _woundEnergy,
		out InjuryUiEntry _entry)
	{
		_entry = default;
		if (!InjurySeverityTable.TryEvaluateSeverity(_woundEnergy, out WoundSeverity severity))
			return false;

		_entry = CreateEntry(
			_bodyPart,
			_source,
			severity == WoundSeverity.Severe,
			severity,
			_woundEnergy,
			1);
		return true;
	}
	#endregion

	#region Private Methods
	private static InjuryUiEntry CreateEntry(
		BodyPartType _bodyPart,
		DamageSourceType _source,
		bool _severe,
		WoundSeverity _severity,
		float _woundEnergy,
		int _pelletHits)
	{
		using (InfantryProfilerMarkers.InjuryCatalogRoll.Auto())
		{
			InjuryCatalog catalog = InjuryCatalogProvider.Catalog;
			InjuryDefinition definition = catalog.RollDefinition(_bodyPart, _source, _severe);
			if (definition == null)
			{
				Debug.LogError("[Травма] Каталог не вернул definition; проверьте InjuryCatalog.asset.");
				return InjuryUiEntry.FromLocalizedKeys("health.injury.generic_wound");
			}

			return InjuryUiEntry.CreateFromDefinition(
				definition, _bodyPart, _severity, _woundEnergy, _pelletHits, _source);
		}
	}
	#endregion
}
