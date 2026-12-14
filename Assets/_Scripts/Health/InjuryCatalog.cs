using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Одна запись таблицы выбора травмы: ссылка на definition и вес.</summary>
[Serializable]
public sealed class InjuryRollEntry
{
	public string DefinitionId;
	public int Weight = 1;
}

/// <summary>Сериализованная таблица «источник + зона + severe → взвешенные травмы».</summary>
[Serializable]
public sealed class InjuryRollGroup
{
	public DamageSourceType Source = DamageSourceType.Bullet;
	public BodyPartType BodyPart = BodyPartType.Chest;
	public bool Severe;
	public List<InjuryRollEntry> Entries = new List<InjuryRollEntry>();
}

/// <summary>
/// Единый каталог травм: данные типов, веса таблиц выбора и разрешённые зоны.
/// Строит словарь и выборки один раз при инициализации, без runtime new[] на попадание.
/// </summary>
[CreateAssetMenu(fileName = "InjuryCatalog", menuName = "Polygone/Health/Injury Catalog", order = 19)]
public sealed class InjuryCatalog : ScriptableObject
{
	#region Constants
	private const int c_BodyPartSlots = 9;
	private const int c_SourceSlots = 4;
	private const int c_SeveritySlots = 2;
	private const string c_GenericWoundId = "health.injury.generic_wound";
	#endregion

	#region Nested Types
	private readonly struct ResolvedRollEntry
	{
		public readonly InjuryDefinition Definition;
		public readonly int Weight;

		public ResolvedRollEntry(InjuryDefinition _definition, int _weight)
		{
			Definition = _definition;
			Weight = _weight;
		}
	}

	private sealed class ResolvedRollGroup
	{
		public ResolvedRollEntry[] Entries = Array.Empty<ResolvedRollEntry>();
		public int TotalWeight;
	}
	#endregion

	#region Serialized Data
	[SerializeField] private List<InjuryDefinition> m_Injuries = new List<InjuryDefinition>();
	[SerializeField] private List<InjuryRollGroup> m_RollGroups = new List<InjuryRollGroup>();
	#endregion

	#region Private Fields
	private Dictionary<string, InjuryDefinition> m_ById;
	private ResolvedRollGroup[] m_ResolvedGroups;
	private InjuryDefinition m_GenericWound;
	private bool m_Initialized;
	#endregion

	#region Public Properties
	public List<InjuryDefinition> Injuries => m_Injuries;
	public List<InjuryRollGroup> RollGroups => m_RollGroups;
	public InjuryDefinition GenericWound
	{
		get
		{
			EnsureInitialized();
			return m_GenericWound;
		}
	}
	#endregion

	#region Public Methods
	public void EnsureInitialized()
	{
		if (m_Initialized)
			return;

		m_Initialized = true;
		m_ById = new Dictionary<string, InjuryDefinition>(
			m_Injuries != null ? m_Injuries.Count : 0,
			StringComparer.Ordinal);
		if (m_Injuries != null)
		{
			for (int i = 0; i < m_Injuries.Count; i++)
			{
				InjuryDefinition definition = m_Injuries[i];
				if (definition == null || string.IsNullOrWhiteSpace(definition.Id))
					continue;

				if (m_ById.ContainsKey(definition.Id))
				{
					Debug.LogError(
						$"[InjuryCatalog] Дублирующийся Id травмы: {definition.Id}",
						this);
					continue;
				}

				m_ById.Add(definition.Id, definition);
			}
		}

		m_ById.TryGetValue(c_GenericWoundId, out m_GenericWound);
		if (m_GenericWound == null)
		{
			Debug.LogError(
				$"[InjuryCatalog] Не найдена generic-травма {c_GenericWoundId}.",
				this);
		}

		BuildResolvedGroups();
	}

	public bool TryGetDefinition(string _id, out InjuryDefinition _definition)
	{
		EnsureInitialized();
		_definition = null;
		if (string.IsNullOrWhiteSpace(_id) || m_ById == null)
			return false;
		return m_ById.TryGetValue(_id, out _definition);
	}

	public InjuryDefinition GetDefinition(string _id)
	{
		TryGetDefinition(_id, out InjuryDefinition definition);
		return definition;
	}

	public InjuryDefinition RollDefinition(BodyPartType _bodyPart, DamageSourceType _source, bool _severe)
	{
		EnsureInitialized();
		_source = NormalizeSource(_source);
		InjuryDefinition picked = RollFromGroup(_bodyPart, _source, _severe);
		if (picked != null)
			return picked;

		if (_source == DamageSourceType.Blunt)
			picked = RollFromGroup(BodyPartType.Chest, DamageSourceType.Blunt, _severe);
		else if (_source == DamageSourceType.Fragment || _source == DamageSourceType.Explosive)
			picked = RollFromGroup(BodyPartType.Unknown, DamageSourceType.Fragment, _severe);
		else
			picked = RollFromGroup(BodyPartType.Unknown, DamageSourceType.Bullet, _severe);

		return picked ?? m_GenericWound;
	}

	public InjuryDefinition ResolveLegacyDefinition(string _statusLocalizationKey)
	{
		EnsureInitialized();
		if (string.IsNullOrWhiteSpace(_statusLocalizationKey))
			return null;

		return m_ById != null && m_ById.TryGetValue(_statusLocalizationKey, out InjuryDefinition definition)
			? definition
			: null;
	}

	public bool Validate(out List<string> _errors)
	{
		_errors = new List<string>();
		EnsureInitialized();

		if (m_Injuries == null || m_Injuries.Count == 0)
			_errors.Add("Каталог не содержит травм.");

		HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
		if (m_Injuries != null)
		{
			for (int i = 0; i < m_Injuries.Count; i++)
			{
				InjuryDefinition definition = m_Injuries[i];
				if (definition == null)
				{
					_errors.Add($"Пустая запись травмы #{i}.");
					continue;
				}

				if (string.IsNullOrWhiteSpace(definition.Id))
					_errors.Add($"Травма #{i} без Id.");
				else if (!ids.Add(definition.Id))
					_errors.Add($"Дублирующийся Id: {definition.Id}.");

				if (string.IsNullOrWhiteSpace(definition.StatusKey))
					_errors.Add($"{definition.Id}: пустой StatusKey.");
				if (definition.MedkitCost <= 0)
					_errors.Add($"{definition.Id}: MedkitCost <= 0.");
				if (definition.HealCycles <= 0)
					_errors.Add($"{definition.Id}: HealCycles <= 0.");
				if (!IsFiniteNonNegative(definition.LethalPressurePerSecond))
					_errors.Add($"{definition.Id}: неверное LethalPressurePerSecond.");
				if (!IsFiniteNonNegative(definition.StabilizedLethalPressurePerSecond))
					_errors.Add($"{definition.Id}: неверное StabilizedLethalPressurePerSecond.");
				if (definition.StabilizedLethalPressurePerSecond > definition.LethalPressurePerSecond + 0.0001f &&
				    definition.LethalPressurePerSecond > 0f)
				{
					_errors.Add($"{definition.Id}: stabilized давление выше базового.");
				}

				if (!IsFinitePositive(definition.MovementSpeedMultiplier) ||
				    !IsFinitePositive(definition.AimTimeMultiplier) ||
				    !IsFinitePositive(definition.DispersionMultiplier) ||
				    !IsFinitePositive(definition.ReloadSpeedMultiplier) ||
				    !IsFinitePositive(definition.RecoilAddedMultiplier) ||
				    !IsFinitePositive(definition.RecoilRecoveryMultiplier) ||
				    !IsFinitePositive(definition.StaminaCapacityMultiplier) ||
				    !IsFinitePositive(definition.StaminaDrainMultiplier) ||
				    !IsFinitePositive(definition.StaminaRecoveryMultiplier))
				{
					_errors.Add($"{definition.Id}: неверный множитель эффекта.");
				}
			}
		}

		if (m_RollGroups != null)
		{
			for (int i = 0; i < m_RollGroups.Count; i++)
			{
				InjuryRollGroup group = m_RollGroups[i];
				if (group == null)
				{
					_errors.Add($"Пустая roll-группа #{i}.");
					continue;
				}

				if (group.Entries == null || group.Entries.Count == 0)
				{
					_errors.Add(
						$"Пустая roll-группа {group.Source}/{group.BodyPart}/severe={group.Severe}.");
					continue;
				}

				for (int j = 0; j < group.Entries.Count; j++)
				{
					InjuryRollEntry entry = group.Entries[j];
					if (entry == null || string.IsNullOrWhiteSpace(entry.DefinitionId))
					{
						_errors.Add(
							$"Roll-группа {group.Source}/{group.BodyPart}: пустая запись #{j}.");
						continue;
					}

					if (!ids.Contains(entry.DefinitionId))
					{
						_errors.Add(
							$"Roll-группа {group.Source}/{group.BodyPart}: неизвестный Id {entry.DefinitionId}.");
					}

					if (entry.Weight <= 0)
					{
						_errors.Add(
							$"Roll-группа {group.Source}/{group.BodyPart}: вес <= 0 у {entry.DefinitionId}.");
					}
				}
			}
		}

		return _errors.Count == 0;
	}
	#endregion

	#region Private Methods
	private void BuildResolvedGroups()
	{
		int totalSlots = c_SourceSlots * c_BodyPartSlots * c_SeveritySlots;
		m_ResolvedGroups = new ResolvedRollGroup[totalSlots];
		if (m_RollGroups == null)
			return;

		for (int i = 0; i < m_RollGroups.Count; i++)
		{
			InjuryRollGroup serialized = m_RollGroups[i];
			if (serialized == null || serialized.Entries == null || serialized.Entries.Count == 0)
				continue;

			int source = Mathf.Clamp((int)serialized.Source, 0, c_SourceSlots - 1);
			int bodyPart = Mathf.Clamp((int)serialized.BodyPart, 0, c_BodyPartSlots - 1);
			int slot = ((source * c_BodyPartSlots) + bodyPart) * c_SeveritySlots + (serialized.Severe ? 1 : 0);
			if (m_ResolvedGroups[slot] != null)
			{
				Debug.LogWarning(
					$"[InjuryCatalog] Перекрывающаяся roll-группа {serialized.Source}/{serialized.BodyPart}/severe={serialized.Severe}.",
					this);
				continue;
			}

			int count = serialized.Entries.Count;
			ResolvedRollEntry[] resolvedEntries = new ResolvedRollEntry[count];
			int totalWeight = 0;
			int resolvedCount = 0;
			for (int j = 0; j < count; j++)
			{
				InjuryRollEntry entry = serialized.Entries[j];
				if (entry == null || string.IsNullOrWhiteSpace(entry.DefinitionId))
					continue;

				if (!m_ById.TryGetValue(entry.DefinitionId, out InjuryDefinition definition))
				{
					Debug.LogError(
						$"[InjuryCatalog] Roll-группа ссылается на неизвестную травму: {entry.DefinitionId}",
						this);
					continue;
				}

				int weight = Mathf.Max(1, entry.Weight);
				resolvedEntries[resolvedCount++] = new ResolvedRollEntry(definition, weight);
				totalWeight += weight;
			}

			if (resolvedCount == 0 || totalWeight <= 0)
				continue;
			if (resolvedCount != resolvedEntries.Length)
				Array.Resize(ref resolvedEntries, resolvedCount);

			m_ResolvedGroups[slot] = new ResolvedRollGroup
			{
				Entries = resolvedEntries,
				TotalWeight = totalWeight
			};
		}
	}

	private InjuryDefinition RollFromGroup(BodyPartType _bodyPart, DamageSourceType _source, bool _severe)
	{
		if (m_ResolvedGroups == null)
			return null;

		int source = Mathf.Clamp((int)NormalizeSource(_source), 0, c_SourceSlots - 1);
		int bodyPart = Mathf.Clamp((int)_bodyPart, 0, c_BodyPartSlots - 1);
		int slot = ((source * c_BodyPartSlots) + bodyPart) * c_SeveritySlots + (_severe ? 1 : 0);
		ResolvedRollGroup group = m_ResolvedGroups[slot];
		if (group == null || group.Entries.Length == 0)
			return null;

		int roll = UnityEngine.Random.Range(0, group.TotalWeight);
		for (int i = 0; i < group.Entries.Length; i++)
		{
			ResolvedRollEntry entry = group.Entries[i];
			roll -= entry.Weight;
			if (roll < 0)
				return entry.Definition;
		}

		return group.Entries[group.Entries.Length - 1].Definition;
	}

	private static DamageSourceType NormalizeSource(DamageSourceType _source)
	{
		return _source == DamageSourceType.Explosive ? DamageSourceType.Fragment : _source;
	}

	private static bool IsFiniteNonNegative(float _value)
	{
		return !float.IsNaN(_value) && !float.IsInfinity(_value) && _value >= 0f;
	}

	private static bool IsFinitePositive(float _value)
	{
		return !float.IsNaN(_value) && !float.IsInfinity(_value) && _value > 0f;
	}
	#endregion
}

/// <summary>Единая точка загрузки каталога: один Resources.Load на bootstrap.</summary>
public static class InjuryCatalogProvider
{
	#region Constants
	private const string c_ResourcesPath = "Health/InjuryCatalog";
	#endregion

	#region Private Fields
	private static InjuryCatalog s_Catalog;
	private static bool s_Initialized;
	#endregion

	#region Public Properties
	public static InjuryCatalog Catalog
	{
		get
		{
			EnsureInitialized();
			return s_Catalog;
		}
	}
	#endregion

	#region Public Methods
	public static void EnsureInitialized()
	{
		if (s_Initialized)
			return;

		s_Initialized = true;
		s_Catalog = Resources.Load<InjuryCatalog>(c_ResourcesPath);
		if (s_Catalog == null)
		{
			Debug.LogError(
				$"[InjuryCatalog] Не найден ресурс Resources/{c_ResourcesPath}. " +
				"Запустите Polygone/Health/Rebuild Injury Catalog.");
			s_Catalog = ScriptableObject.CreateInstance<InjuryCatalog>();
		}

		s_Catalog.EnsureInitialized();
	}

	/// <summary>Только для тестов: подменить каталог до инициализации таблиц.</summary>
	public static void SetCatalogForTests(InjuryCatalog _catalog)
	{
		s_Catalog = _catalog;
		s_Initialized = _catalog != null;
		if (s_Catalog != null)
			s_Catalog.EnsureInitialized();
	}

	public static void ResetForTests()
	{
		s_Catalog = null;
		s_Initialized = false;
	}
	#endregion
}


