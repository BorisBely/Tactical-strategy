using System;
using System.Collections.Generic;

[Serializable]
public struct InjuryUiEntry
{
	#region Identity
	public string StatusDisplayName;
	public string StatusLocalizationKey;
	public string ConditionDisplayName;
	public string ConditionLocalizationKey;
	public string DescriptionDisplayName;
	public string DescriptionLocalizationKey;
	public string DefinitionId;
	#endregion

	#region Injury State
	public BodyPartType BodyPart;
	public DamageSourceType Source;
	public WoundSeverity Severity;
	public float BleedMultiplier;
	public float WoundEnergy;
	public int PelletHits;
	public string[] DebuffLocalizationKeys;
	public string DebuffsDisplayText;
	public int SortPriority;
	public bool IsStabilized;
	public float AccumulatedLethalPressure;
	#endregion

	#region Runtime Cache
	[NonSerialized] public InjuryDefinition Definition;
	[NonSerialized] public float CachedPressurePerSecond;
	[NonSerialized] public float CachedStabilizedPressurePerSecond;
	#endregion

	#region Public Properties
	public bool HasDefinition => Definition != null;
	#endregion

	#region Public Methods
	public HealthStatusEntryData ToEntryData(int _injuryIndex = -1)
	{
		InjuryDefinition definition = Definition;
		string[] debuffKeys = DebuffLocalizationKeys;
		if (definition != null)
			debuffKeys = InjuryEffectMapping.GetDebuffKeys(definition);

		return new HealthStatusEntryData
		{
			InjuryIndex = _injuryIndex,
			StatusDisplayName = StatusDisplayName,
			StatusLocalizationKey = StatusLocalizationKey,
			ConditionDisplayName = ConditionDisplayName,
			ConditionLocalizationKey = ConditionLocalizationKey,
			DescriptionDisplayName = DescriptionDisplayName,
			DescriptionLocalizationKey = DescriptionLocalizationKey,
			DebuffLocalizationKeys = debuffKeys,
			DebuffsDisplayText = DebuffsDisplayText,
			SortPriority = SortPriority,
			IsStabilized = IsStabilized,
			AccumulatedLethalPressure = AccumulatedLethalPressure,
			BodyPart = BodyPart,
			Severity = Severity,
			PelletHits = PelletHits
		};
	}

	public void RefreshRuntimeCaches()
	{
		if (Definition == null)
		{
			CachedPressurePerSecond = 0f;
			CachedStabilizedPressurePerSecond = 0f;
			return;
		}

		CachedPressurePerSecond = Definition.GetPressurePerSecond(false, Severity);
		CachedStabilizedPressurePerSecond = Definition.GetPressurePerSecond(true, Severity);
	}

	public bool TryResolveDefinition(out InjuryDefinition _definition)
	{
		_definition = Definition;
		if (_definition != null)
			return true;

		InjuryCatalog catalog = InjuryCatalogProvider.Catalog;
		string key = !string.IsNullOrWhiteSpace(DefinitionId) ? DefinitionId : StatusLocalizationKey;
		if (catalog == null || string.IsNullOrWhiteSpace(key) ||
		    !catalog.TryGetDefinition(key, out _definition))
		{
			_definition = null;
			return false;
		}

		Definition = _definition;
		if (string.IsNullOrWhiteSpace(DefinitionId))
			DefinitionId = _definition.Id;
		if (BodyPart == BodyPartType.Unknown && _definition.TryGetSingleAllowedBodyPart(out BodyPartType singlePart))
			BodyPart = singlePart;

		RefreshRuntimeCaches();
		return true;
	}

	public static InjuryUiEntry CreateFromDefinition(
		InjuryDefinition _definition,
		BodyPartType _bodyPart,
		WoundSeverity _severity,
		float _woundEnergy,
		int _pelletHits,
		DamageSourceType _source = DamageSourceType.Bullet)
	{
		var entry = new InjuryUiEntry
		{
			StatusLocalizationKey = _definition != null ? _definition.StatusKey : null,
			ConditionLocalizationKey = _definition != null ? _definition.ConditionKey : null,
			DescriptionLocalizationKey = _definition != null ? _definition.DescriptionKey : null,
			DefinitionId = _definition != null ? _definition.Id : null,
			BodyPart = _bodyPart,
			Source = _source,
			Severity = _severity,
			BleedMultiplier = InjurySeverityTable.GetBleedMultiplier(_severity),
			WoundEnergy = _woundEnergy,
			PelletHits = _pelletHits,
			SortPriority = _definition != null ? _definition.BaseSortPriority : 100,
			Definition = _definition
		};
		entry.RefreshRuntimeCaches();
		return entry;
	}

	public static InjuryUiEntry FromLocalizedKeys(
		string _statusKey,
		string _conditionKey = null,
		string _descriptionKey = null,
		string[] _debuffKeys = null,
		int _sortPriority = 100)
	{
		return new InjuryUiEntry
		{
			StatusLocalizationKey = _statusKey,
			ConditionLocalizationKey = _conditionKey,
			DescriptionLocalizationKey = _descriptionKey,
			DebuffLocalizationKeys = _debuffKeys,
			SortPriority = _sortPriority,
			BodyPart = BodyPartType.Unknown,
			Severity = WoundSeverity.Normal,
			BleedMultiplier = 1f
		};
	}
	#endregion
}

public static class InjuryUiEntryUtility
{
	public static IReadOnlyList<InjuryUiEntry> SortByPriority(IEnumerable<InjuryUiEntry> _entries)
	{
		if (_entries == null)
			return Array.Empty<InjuryUiEntry>();

		var sorted = new List<InjuryUiEntry>(_entries);
		sorted.Sort(CompareByPriority);
		return sorted;
	}

	public static int CompareByPriority(InjuryUiEntry _a, InjuryUiEntry _b)
	{
		return _a.SortPriority.CompareTo(_b.SortPriority);
	}
}

internal static class InjuryUiEntryLocalizationExtensions
{
	public static string GetLocalizedStatusText(this InjuryUiEntry _entry)
	{
		if (!string.IsNullOrWhiteSpace(_entry.StatusLocalizationKey))
			return LocalizationManager.Get(_entry.StatusLocalizationKey, _entry.StatusDisplayName);

		return _entry.StatusDisplayName ?? string.Empty;
	}

	public static string GetLocalizedConditionText(this InjuryUiEntry _entry)
	{
		if (!string.IsNullOrWhiteSpace(_entry.ConditionLocalizationKey))
			return LocalizationManager.Get(_entry.ConditionLocalizationKey, _entry.ConditionDisplayName);

		return _entry.ConditionDisplayName ?? string.Empty;
	}
}
