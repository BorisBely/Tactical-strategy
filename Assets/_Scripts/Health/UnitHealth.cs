using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class UnitHealth : MonoBehaviour
{
	#region Constants
	private const int c_BodyPartSlots = 9;
	#endregion

	#region Events
	public event Action Changed;
	public event Action VitalsChanged;
	public event Action InjuriesCleared;
	#endregion

	#region Serialized Fields
	[SerializeField] private string m_OverallStatusLocalizationKey = "health.status.ok";
	[SerializeField] private string m_OverallStatusDisplayName = "В норме";
	[SerializeField] private List<InjuryUiEntry> m_Injuries = new List<InjuryUiEntry>();
	[SerializeField] private bool m_IsDead;
	#endregion

	#region Private Fields
	private readonly List<InjuryIndexedEntry> m_SortBuffer = new List<InjuryIndexedEntry>(8);
	private readonly PendingZone[] m_PendingZones = new PendingZone[c_BodyPartSlots];
	private static readonly HashSet<string> s_WarnedLegacyKeys = new HashSet<string>(StringComparer.Ordinal);

	private int m_MinInjurySortPriority = int.MaxValue;
	private int m_SeriousInjuryCount;
	private int m_NormalPlusInjuryCount;
	private float m_TotalLethalPressure;
	private bool m_TwoLegsIncapacitated;
	private bool m_RequiresEvacuation;
	private bool m_OverallStatusDirty = true;

	private int m_BatchDepth;
	private long m_ActiveBatchId;
	private bool m_BatchDirty;
	private DamageHitInfo m_LastDamageContext;
	private InjuryUiEntry m_LastAppliedInjury;
	private bool m_HasLastAppliedInjury;

	private UnitInjuryEffectsController m_EffectsController;
	private UnitConsciousnessRules m_ConsciousnessRules;
	#endregion

	#region Nested Types
	private struct PendingZone
	{
		public long BatchId;
		public bool HasEnergy;
		public float Energy;
		public int PelletHits;
		public DamageSourceType Source;
	}
	#endregion

	#region Public Properties
	public bool HasInjuries => m_Injuries != null && m_Injuries.Count > 0;
	public bool IsDead => m_IsDead;
	public bool IsInDamageBatch => m_BatchDepth > 0;
	public DamageHitInfo LastDamageContext => m_LastDamageContext;
	public InjuryUiEntry LastAppliedInjury => m_LastAppliedInjury;
	public bool HasLastAppliedInjury => m_HasLastAppliedInjury;

	public bool HasUnstabilizedInjuries
	{
		get
		{
			if (!HasInjuries)
				return false;

			for (int i = 0; i < m_Injuries.Count; i++)
			{
				if (!m_Injuries[i].IsStabilized)
					return true;
			}

			return false;
		}
	}

	public string OverallStatusLocalizationKey
	{
		get
		{
			RecalculateOverallStatusIfNeeded();
			return HasInjuries ? m_OverallStatusLocalizationKey : "health.status.ok";
		}
	}

	public string OverallStatusDisplayName
	{
		get
		{
			RecalculateOverallStatusIfNeeded();
			return HasInjuries
				? m_OverallStatusDisplayName
				: LocalizationManager.Get("health.status.ok", "В норме");
		}
	}

	public int InjuryCount => m_Injuries != null ? m_Injuries.Count : 0;
	public int MinInjurySortPriority => m_MinInjurySortPriority;
	public float TotalLethalPressure => m_TotalLethalPressure;
	public int SeriousInjuryCount => m_SeriousInjuryCount;
	public int NormalPlusInjuryCount => m_NormalPlusInjuryCount;
	public bool HasTwoIncapacitatingLegInjuries => m_TwoLegsIncapacitated;
	public bool RequiresEvacuation => m_RequiresEvacuation;
	public bool IsCriticallyWounded => MinInjurySortPriority <= 10;
	public bool IsLethallyCritical => m_IsDead;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		ResolveAllInjuries();
		RecalculateCaches();
		EnsureEffectsController();
		if (TryGetComponent(out DamageableTarget damageableTarget))
			damageableTarget.NotifyHealthAttached();
	}
	#endregion

	#region Public Methods
	public string GetLocalizedOverallStatusText()
	{
		if (m_IsDead)
			return LocalizationManager.Get("health.status.dead", "Погиб");

		if (!HasInjuries)
			return LocalizationManager.Get("health.status.ok", "В норме");

		RecalculateOverallStatusIfNeeded();
		string statusText = !string.IsNullOrWhiteSpace(m_OverallStatusLocalizationKey)
			? LocalizationManager.Get(m_OverallStatusLocalizationKey, m_OverallStatusDisplayName)
			: m_OverallStatusDisplayName ?? string.Empty;

		string survivalText = GetLocalizedSurvivalEstimateText();
		if (string.IsNullOrWhiteSpace(survivalText))
			return statusText;

		return $"{statusText} · {survivalText}";
	}

	public string GetLocalizedSurvivalEstimateText()
	{
		if (m_IsDead || !HasInjuries)
			return string.Empty;

		bool isUnconscious = TryGetComponent(out UnitConsciousness consciousness) && !consciousness.IsConscious;
		float secondsToLethal = InjuryDeteriorationTable.EstimateUnitSecondsToLethal(this, isUnconscious);
		return InjuryDeteriorationTable.FormatRoundedSurvivalEstimate(secondsToLethal);
	}

	public void NotifyVitalsChanged()
	{
		VitalsChanged?.Invoke();
	}

	public IReadOnlyList<InjuryUiEntry> GetSortedInjuryEntries()
	{
		if (!HasInjuries)
			return Array.Empty<InjuryUiEntry>();

		var sorted = new List<InjuryUiEntry>(m_Injuries);
		sorted.Sort(InjuryUiEntryUtility.CompareByPriority);
		return sorted;
	}

	public IReadOnlyList<InjuryIndexedEntry> GetSortedIndexedInjuryEntries()
	{
		FillSortedIndexedInjuryEntries(m_SortBuffer);
		return m_SortBuffer;
	}

	public void FillSortedIndexedInjuryEntries(List<InjuryIndexedEntry> _buffer)
	{
		if (_buffer == null)
			return;

		_buffer.Clear();
		if (!HasInjuries)
			return;

		for (int i = 0; i < m_Injuries.Count; i++)
			_buffer.Add(new InjuryIndexedEntry(i, m_Injuries[i]));

		_buffer.Sort(CompareIndexedInjuries);
	}

	public int CountInjuriesWithPriorityAtMost(int _maxPriority)
	{
		if (!HasInjuries)
			return 0;

		int count = 0;
		for (int i = 0; i < m_Injuries.Count; i++)
		{
			if (m_Injuries[i].SortPriority <= _maxPriority)
				count++;
		}

		return count;
	}

	public bool TryGetWorstUnstabilizedInjury(out InjuryUiEntry _injury, out int _index)
	{
		_injury = default;
		_index = -1;

		if (!HasInjuries)
			return false;

		int bestPriority = int.MaxValue;
		for (int i = 0; i < m_Injuries.Count; i++)
		{
			InjuryUiEntry injury = m_Injuries[i];
			if (injury.IsStabilized || injury.SortPriority >= bestPriority)
				continue;

			bestPriority = injury.SortPriority;
			_injury = injury;
			_index = i;
		}

		return _index >= 0;
	}

	/// <summary>
	/// Выбирает травму с наибольшим текущим летальным давлением: именно она
	/// быстрее всего приближает общий порог смерти. UI-приоритет — только tie-breaker.
	/// </summary>
	public bool TryGetTreatmentTarget(out InjuryUiEntry _injury, out int _index)
	{
		_injury = default;
		_index = -1;
		if (!HasInjuries)
			return false;

		float bestRate = -1f;
		int bestPriority = int.MaxValue;
		for (int i = 0; i < m_Injuries.Count; i++)
		{
			InjuryUiEntry injury = m_Injuries[i];
			if (injury.IsStabilized)
				continue;

			float rate = GetPressurePerSecond(i);
			if (rate < bestRate)
				continue;
			if (Mathf.Approximately(rate, bestRate) && injury.SortPriority >= bestPriority)
				continue;

			bestRate = rate;
			bestPriority = injury.SortPriority;
			_injury = injury;
			_index = i;
		}

		return _index >= 0;
	}

	public bool TryGetInjury(int _index, out InjuryUiEntry _injury)
	{
		_injury = default;
		if (m_Injuries == null || _index < 0 || _index >= m_Injuries.Count)
			return false;

		_injury = m_Injuries[_index];
		return true;
	}

	public bool HasActiveInjuryOnBodyPart(BodyPartType _bodyPart, WoundSeverity _minSeverity = WoundSeverity.Normal)
	{
		if (!HasInjuries)
			return false;

		for (int i = 0; i < m_Injuries.Count; i++)
		{
			InjuryUiEntry injury = m_Injuries[i];
			if (injury.BodyPart == _bodyPart && injury.Severity >= _minSeverity)
				return true;
		}

		return false;
	}

	public bool TryMarkInjuryStabilized(int _index)
	{
		if (m_Injuries == null || _index < 0 || _index >= m_Injuries.Count)
			return false;

		InjuryUiEntry injury = m_Injuries[_index];
		if (injury.IsStabilized)
			return false;

		injury.IsStabilized = true;
		InjuryDefinition definition = injury.Definition;
		if (definition == null)
			injury.TryResolveDefinition(out definition);
		bool requiresEvacuation = definition != null && definition.RequiresEvacuation;
		injury.ConditionLocalizationKey = requiresEvacuation
			? "health.condition.evacuation_required"
			: "health.condition.stabilized";
		injury.ConditionDisplayName = LocalizationManager.Get(
			injury.ConditionLocalizationKey,
			requiresEvacuation ? "Стабилизирован, требуется эвакуация" : "Стабилизировано");
		injury.RefreshRuntimeCaches();
		m_Injuries[_index] = injury;
		RecalculateCaches();
		NotifyChanged();
		return true;
	}

	public void AddLethalPressure(int _index, float _amount)
	{
		if (m_Injuries == null || _index < 0 || _index >= m_Injuries.Count || _amount <= 0f)
			return;

		InjuryUiEntry injury = m_Injuries[_index];
		injury.AccumulatedLethalPressure += _amount;
		m_TotalLethalPressure += _amount;
		m_Injuries[_index] = injury;
	}

	public float GetTotalLethalPressure()
	{
		return m_TotalLethalPressure;
	}

	public float GetPressurePerSecond(int _index)
	{
		if (m_Injuries == null || _index < 0 || _index >= m_Injuries.Count)
			return 0f;

		InjuryUiEntry injury = m_Injuries[_index];
		return injury.IsStabilized
			? injury.CachedStabilizedPressurePerSecond
			: injury.CachedPressurePerSecond;
	}

	public float GetTotalPressurePerSecond(bool _stabilized)
	{
		if (!HasInjuries)
			return 0f;

		float total = 0f;
		for (int i = 0; i < m_Injuries.Count; i++)
		{
			InjuryUiEntry injury = m_Injuries[i];
			total += _stabilized || injury.IsStabilized
				? injury.CachedStabilizedPressurePerSecond
				: injury.CachedPressurePerSecond;
		}

		return total;
	}

	public void EnterDead()
	{
		if (m_IsDead)
			return;

		m_IsDead = true;
		CancelPendingBatch();
		if (m_ConsciousnessRules == null)
			TryGetComponent(out m_ConsciousnessRules);
		m_ConsciousnessRules?.CancelDelayedKnockout();
		m_OverallStatusLocalizationKey = "health.status.dead";
		m_OverallStatusDisplayName = LocalizationManager.Get("health.status.dead", "Погиб");
		if (UnitActionLog.Enabled)
		{
			string payload = "dead=1 pos=" + UnitActionLog.Vec(transform.position);
			UnitActionLog.Write(this, UnitActionLog.Death, payload);
			UnitActionLog.Timeline(UnitActionLog.Death, "actor=" + UnitActionLog.Slot(this) + " " + payload);
		}

		NotifyChanged();
		CombatEventHub.Publish(CombatEvent.Death(this, null, this, transform.position));
	}

	public void ClearInjuries()
	{
		if (m_Injuries.Count == 0 && !m_IsDead)
			return;

		CancelPendingBatch();
		m_Injuries.Clear();
		m_IsDead = false;
		m_OverallStatusLocalizationKey = "health.status.ok";
		m_OverallStatusDisplayName = LocalizationManager.Get("health.status.ok", "В норме");
		m_HasLastAppliedInjury = false;
		m_LastAppliedInjury = default;
		RecalculateCaches();
		if (m_ConsciousnessRules == null)
			TryGetComponent(out m_ConsciousnessRules);
		m_ConsciousnessRules?.CancelDelayedKnockout();
		ClearCombatIncapacitation();
		InjuriesCleared?.Invoke();
		NotifyChanged();
	}

	/// <summary>Play-harness revive: clear wounds and death without changing injury rules.</summary>
	public void ResetToHealthy()
	{
		if (m_Injuries.Count == 0 && !m_IsDead)
			return;

		CancelPendingBatch();
		m_Injuries.Clear();
		m_IsDead = false;
		m_OverallStatusLocalizationKey = "health.status.ok";
		m_OverallStatusDisplayName = LocalizationManager.Get("health.status.ok", "В норме");
		m_HasLastAppliedInjury = false;
		m_LastAppliedInjury = default;
		RecalculateCaches();
		if (m_ConsciousnessRules == null)
			TryGetComponent(out m_ConsciousnessRules);
		m_ConsciousnessRules?.CancelDelayedKnockout();
		ClearCombatIncapacitation();
		InjuriesCleared?.Invoke();
		NotifyChanged();
	}

	private void ClearCombatIncapacitation()
	{
		if (TryGetComponent(out UnitConsciousness consciousness))
			consciousness.ClearCombatIncapacitation();
	}

	public void AddInjury(InjuryUiEntry _entry)
	{
		PrepareEntry(ref _entry, false);
		AddInjuryInternal(_entry);
		RecalculateCaches();
		if (!IsInDamageBatch)
			NotifyChanged();
		else
			m_BatchDirty = true;
	}

	public void SetInjuries(IEnumerable<InjuryUiEntry> _entries)
	{
		CancelPendingBatch();
		m_Injuries.Clear();
		if (_entries != null)
		{
			foreach (InjuryUiEntry entry in _entries)
			{
				InjuryUiEntry prepared = entry;
				PrepareEntry(ref prepared, false);
				AddInjuryInternal(prepared);
			}
		}

		RecalculateCaches();
		NotifyChanged();
	}

	public void RestoreProfileState(IEnumerable<InjuryUiEntry> _entries, bool _isDead)
	{
		CancelPendingBatch();
		m_Injuries.Clear();

		if (_entries != null)
		{
			foreach (InjuryUiEntry entry in _entries)
			{
				InjuryUiEntry prepared = entry;
				PrepareEntry(ref prepared, false);
				AddInjuryInternal(prepared);
			}
		}

		m_IsDead = _isDead;
		m_OverallStatusDirty = true;
		RecalculateCaches();
		m_OverallStatusDirty = true;
		RecalculateOverallStatus();
		NotifyChanged();
	}

	public void RecordDamageContext(in DamageHitInfo _info)
	{
		m_LastDamageContext = _info;
	}

	public void BeginDamageBatch(long _batchId)
	{
		if (m_BatchDepth == 0)
		{
			m_ActiveBatchId = _batchId;
			m_BatchDirty = false;
			ClearPendingZones();
			m_HasLastAppliedInjury = false;
		}

		m_BatchDepth++;
	}

	public void EndDamageBatch(long _batchId)
	{
		if (m_BatchDepth <= 0)
			return;
		if (_batchId != m_ActiveBatchId)
			return;

		m_BatchDepth--;
		if (m_BatchDepth > 0)
			return;

		FinalizePendingZones();
		bool changed = m_BatchDirty;
		ClearPendingZones();
		m_ActiveBatchId = 0;
		m_BatchDirty = false;
		if (!changed)
			return;

		RecalculateCaches();
		NotifyChanged();
	}

	/// <summary>
	/// Наносит энергию одного попадания. В пакете копит числа по зоне, вне пакета создаёт травму сразу.
	/// </summary>
	public bool ApplyRangedDamage(in DamageHitInfo _info, BodyPartType _bodyPart, DamageSourceType _source, float _woundEnergy)
	{
		if (_woundEnergy < InjurySeverityTable.NoWoundThreshold)
			return false;

		WoundSeverity severity = InjurySeverityTable.EvaluateSeverity(_woundEnergy);
		m_LastDamageContext = _info;

		if (IsInDamageBatch)
		{
			int index = Mathf.Clamp((int)_bodyPart, 0, c_BodyPartSlots - 1);
			PendingZone zone = m_PendingZones[index];
			if (!zone.HasEnergy || zone.BatchId != m_ActiveBatchId)
			{
				zone = new PendingZone
				{
					BatchId = m_ActiveBatchId,
					Source = _source
				};
			}

			zone.HasEnergy = true;
			zone.Energy += _woundEnergy;
			zone.PelletHits++;
			m_PendingZones[index] = zone;
			return true;
		}

		InjuryCatalog catalog = InjuryCatalogProvider.Catalog;
		InjuryDefinition definition = catalog.RollDefinition(_bodyPart, _source, severity == WoundSeverity.Severe);
		InjuryUiEntry injury = InjuryUiEntry.CreateFromDefinition(
			definition, _bodyPart, severity, _woundEnergy, 1, _source);
		PrepareEntry(ref injury, false);
		AddInjuryInternal(injury);
		RecalculateCaches();
		NotifyChanged();
		return true;
	}

	public bool UpgradeInjury(int _index, float _additionalWoundEnergy, int _additionalPelletHits)
	{
		if (m_Injuries == null || _index < 0 || _index >= m_Injuries.Count)
			return false;

		InjuryUiEntry injury = m_Injuries[_index];
		injury.WoundEnergy = Mathf.Max(0f, injury.WoundEnergy) + Mathf.Max(0f, _additionalWoundEnergy);
		injury.PelletHits += Mathf.Max(0, _additionalPelletHits);
		injury.Severity = InjurySeverityTable.EvaluateSeverity(injury.WoundEnergy);
		injury.BleedMultiplier = InjurySeverityTable.GetBleedMultiplier(injury.Severity);
		injury.SortPriority = injury.Definition != null ? injury.Definition.BaseSortPriority : injury.SortPriority;
		injury.RefreshRuntimeCaches();
		m_Injuries[_index] = injury;
		m_LastAppliedInjury = injury;
		m_HasLastAppliedInjury = true;
		return true;
	}

	public void AddDebugInjuryArmBleeding()
	{
		AddDebugInjury("health.injury.arm_bleeding", BodyPartType.RightArm);
	}

	public void AddDebugInjuryLegFracture()
	{
		AddDebugInjury("health.injury.leg_fracture", BodyPartType.LeftLeg);
	}

	public void AddDebugInjuryLungDamage()
	{
		AddDebugInjury("health.injury.lung_damage", BodyPartType.Chest);
	}

	public void AddDebugRandomWoundAndKnockout()
	{
		BodyPartType bodyPart = (BodyPartType)UnityEngine.Random.Range((int)BodyPartType.Head, (int)BodyPartType.RightLeg + 1);
		InjuryUiEntry injury = InjuryRollTable.Roll(bodyPart, DamageSourceType.Bullet);
		AddInjury(injury);

		if (TryGetComponent(out UnitConsciousness consciousness) && consciousness.IsConscious)
			consciousness.EnterUnconscious();
	}

#if UNITY_EDITOR
	[ContextMenu("Add Test Injury: Arm Bleeding")]
	private void AddTestArmBleedingInjury()
	{
		AddDebugInjuryArmBleeding();
	}

	[ContextMenu("Add Test Injury: Leg Fracture")]
	private void AddTestLegFractureInjury()
	{
		AddDebugInjuryLegFracture();
	}

	[ContextMenu("Add Test Injury: Lung Damage")]
	private void AddTestLungDamageInjury()
	{
		AddDebugInjuryLungDamage();
	}

	[ContextMenu("Add Test Injury: Random Wound + Knockout")]
	private void AddTestRandomWoundAndKnockout()
	{
		AddDebugRandomWoundAndKnockout();
	}

	[ContextMenu("Clear All Injuries")]
	private void ContextClearInjuries()
	{
		ClearInjuries();
	}
#endif
	#endregion

	#region Private Methods
	private void AddDebugInjury(string _definitionId, BodyPartType _bodyPart)
	{
		InjuryCatalog catalog = InjuryCatalogProvider.Catalog;
		InjuryDefinition definition = catalog.GetDefinition(_definitionId);
		if (definition == null)
		{
			Debug.LogWarning($"[Травма] В каталоге нет {_definitionId}", this);
			return;
		}

		InjuryUiEntry entry = InjuryUiEntry.CreateFromDefinition(
			definition,
			_bodyPart,
			definition.DefaultSeverity,
			0f,
			0);
		AddInjury(entry);
	}

	private void EnsureEffectsController()
	{
		if (m_EffectsController != null)
			return;

		if (!TryGetComponent(out m_EffectsController))
			m_EffectsController = gameObject.AddComponent<UnitInjuryEffectsController>();
	}

	private void AddInjuryInternal(InjuryUiEntry _entry)
	{
		m_Injuries.Add(_entry);
		m_LastAppliedInjury = _entry;
		m_HasLastAppliedInjury = true;
	}

	private void FinalizePendingZones()
	{
		using (InfantryProfilerMarkers.ShotgunCommit.Auto())
		{
			FinalizePendingZonesInternal();
		}
	}

	private void FinalizePendingZonesInternal()
	{
		InjuryCatalog catalog = InjuryCatalogProvider.Catalog;
		for (int i = 0; i < c_BodyPartSlots; i++)
		{
			PendingZone zone = m_PendingZones[i];
			if (!zone.HasEnergy || zone.BatchId != m_ActiveBatchId || zone.Energy <= 0f)
				continue;

			BodyPartType bodyPart = (BodyPartType)i;
			if (!InjurySeverityTable.TryEvaluateSeverity(zone.Energy, out WoundSeverity severity))
				continue;

			InjuryDefinition definition = catalog.RollDefinition(
				bodyPart,
				zone.Source,
				severity == WoundSeverity.Severe);
			if (definition == null)
				continue;

			int existingIndex = FindUpgradeTarget(bodyPart, definition.Id);
			if (existingIndex >= 0)
			{
				UpgradeInjury(existingIndex, zone.Energy, zone.PelletHits);
				m_BatchDirty = true;
				continue;
			}

			InjuryUiEntry injury = InjuryUiEntry.CreateFromDefinition(
				definition,
				bodyPart,
				severity,
				zone.Energy,
				zone.PelletHits,
				zone.Source);
			PrepareEntry(ref injury, false);
			AddInjuryInternal(injury);
			m_BatchDirty = true;
		}
	}

	private int FindUpgradeTarget(BodyPartType _bodyPart, string _definitionId)
	{
		if (m_Injuries == null || string.IsNullOrEmpty(_definitionId))
			return -1;

		for (int i = 0; i < m_Injuries.Count; i++)
		{
			InjuryUiEntry injury = m_Injuries[i];
			if (injury.IsStabilized || injury.BodyPart != _bodyPart)
				continue;
			if (string.Equals(injury.DefinitionId, _definitionId, StringComparison.Ordinal))
				return i;
		}

		return -1;
	}

	private void ClearPendingZones()
	{
		for (int i = 0; i < m_PendingZones.Length; i++)
			m_PendingZones[i] = default;
	}

	private void CancelPendingBatch()
	{
		m_BatchDepth = 0;
		m_ActiveBatchId = 0;
		m_BatchDirty = false;
		ClearPendingZones();
	}

	private void ResolveAllInjuries()
	{
		if (m_Injuries == null)
			m_Injuries = new List<InjuryUiEntry>();

		for (int i = 0; i < m_Injuries.Count; i++)
		{
			InjuryUiEntry entry = m_Injuries[i];
			PrepareEntry(ref entry, true);
			m_Injuries[i] = entry;
		}
	}

	private void PrepareEntry(ref InjuryUiEntry _entry, bool _fromMigration)
	{
		bool wasLegacy = string.IsNullOrWhiteSpace(_entry.DefinitionId);
		if (!_entry.TryResolveDefinition(out InjuryDefinition definition))
		{
			if (!wasLegacy && !string.IsNullOrWhiteSpace(_entry.DefinitionId))
			{
				Debug.LogError(
					$"[Травма] Неизвестный DefinitionId '{_entry.DefinitionId}' у {name}.",
					this);
			}
			else
			{
				WarnLegacyUnknown(_entry.StatusLocalizationKey);
			}

			definition = InjuryCatalogProvider.Catalog.GenericWound;
			if (definition != null)
			{
				_entry.Definition = definition;
				if (string.IsNullOrWhiteSpace(_entry.DefinitionId))
					_entry.DefinitionId = definition.Id;
			}
		}

		if (wasLegacy)
		{
			_entry.Severity = WoundSeverity.Normal;
			_entry.BleedMultiplier = 1f;
		}

		if (_entry.BleedMultiplier <= 0f)
			_entry.BleedMultiplier = InjurySeverityTable.GetBleedMultiplier(_entry.Severity);

		if (definition != null)
		{
			bool isForeignGenericFallback =
				definition == InjuryCatalogProvider.Catalog.GenericWound &&
				!string.Equals(_entry.StatusLocalizationKey, definition.StatusKey, StringComparison.Ordinal);
			if (!isForeignGenericFallback)
				_entry.SortPriority = definition.BaseSortPriority;

			if (string.IsNullOrWhiteSpace(_entry.StatusLocalizationKey))
				_entry.StatusLocalizationKey = definition.StatusKey;
			if (string.IsNullOrWhiteSpace(_entry.ConditionLocalizationKey))
				_entry.ConditionLocalizationKey = definition.ConditionKey;
			if (string.IsNullOrWhiteSpace(_entry.DescriptionLocalizationKey))
				_entry.DescriptionLocalizationKey = definition.DescriptionKey;
			if (_entry.BodyPart == BodyPartType.Unknown && definition.TryGetSingleAllowedBodyPart(out BodyPartType singlePart))
				_entry.BodyPart = singlePart;
		}

		_entry.RefreshRuntimeCaches();
	}

	private static void WarnLegacyUnknown(string _key)
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		if (string.IsNullOrWhiteSpace(_key) || !s_WarnedLegacyKeys.Add(_key))
			return;

		Debug.LogWarning(
			$"[Травма] Legacy-ключ '{_key}' отсутствует в каталоге; применена generic-травма.");
#endif
	}

	private void RecalculateCaches()
	{
		m_MinInjurySortPriority = int.MaxValue;
		m_SeriousInjuryCount = 0;
		m_NormalPlusInjuryCount = 0;
		m_TotalLethalPressure = 0f;
		m_RequiresEvacuation = false;
		bool leftLegIncapacitated = false;
		bool rightLegIncapacitated = false;

		if (m_Injuries != null)
		{
			for (int i = 0; i < m_Injuries.Count; i++)
			{
				InjuryUiEntry entry = m_Injuries[i];
				if (entry.Definition == null)
					entry.TryResolveDefinition(out _);
				entry.RefreshRuntimeCaches();
				m_Injuries[i] = entry;

				m_MinInjurySortPriority = Mathf.Min(m_MinInjurySortPriority, entry.SortPriority);
				m_TotalLethalPressure += Mathf.Max(0f, entry.AccumulatedLethalPressure);
				m_RequiresEvacuation |= entry.IsStabilized &&
				                        entry.Definition != null && entry.Definition.RequiresEvacuation;

				if (InjurySeverityTable.IsIncapacitating(entry.Severity))
				{
					m_NormalPlusInjuryCount++;
					if (entry.Definition != null && entry.Definition.CountsAsSeriousForDelayedUnconscious)
						m_SeriousInjuryCount++;

					if (entry.BodyPart == BodyPartType.LeftLeg)
						leftLegIncapacitated = true;
					else if (entry.BodyPart == BodyPartType.RightLeg)
						rightLegIncapacitated = true;
				}
			}
		}

		m_TwoLegsIncapacitated = leftLegIncapacitated && rightLegIncapacitated;
		m_OverallStatusDirty = true;
	}

	private void RecalculateOverallStatusIfNeeded()
	{
		if (!m_OverallStatusDirty && m_MinInjurySortPriority == MinInjurySortPriority)
			return;

		m_OverallStatusDirty = false;
		RecalculateOverallStatus();
	}

	private void RecalculateOverallStatus()
	{
		if (m_IsDead)
		{
			m_OverallStatusLocalizationKey = "health.status.dead";
			m_OverallStatusDisplayName = LocalizationManager.Get("health.status.dead", "Погиб");
			return;
		}

		if (!HasInjuries)
		{
			m_OverallStatusLocalizationKey = "health.status.ok";
			m_OverallStatusDisplayName = LocalizationManager.Get("health.status.ok", "В норме");
			return;
		}

		if (m_RequiresEvacuation && !HasUnstabilizedInjuries)
		{
			m_OverallStatusLocalizationKey = "health.status.evacuation_required";
			m_OverallStatusDisplayName = LocalizationManager.Get(
				"health.status.evacuation_required", "Стабилизирован, требуется эвакуация");
			return;
		}

		if (m_MinInjurySortPriority <= 10)
		{
			m_OverallStatusLocalizationKey = "health.status.critical";
			m_OverallStatusDisplayName = LocalizationManager.Get("health.status.critical", "Критическое состояние");
			return;
		}

		if (m_MinInjurySortPriority <= 25)
		{
			m_OverallStatusLocalizationKey = "health.status.seriously_wounded";
			m_OverallStatusDisplayName = LocalizationManager.Get("health.status.seriously_wounded", "Тяжело ранен");
			return;
		}

		m_OverallStatusLocalizationKey = "health.status.wounded";
		m_OverallStatusDisplayName = LocalizationManager.Get("health.status.wounded", "Ранен");
	}

	private void NotifyChanged()
	{
		EnsureEffectsController();
		m_EffectsController?.RefreshNow();

		Changed?.Invoke();

		if (m_ConsciousnessRules == null)
			TryGetComponent(out m_ConsciousnessRules);
		m_ConsciousnessRules?.EvaluateAfterInjury(
			m_LastDamageContext,
			m_HasLastAppliedInjury ? m_LastAppliedInjury : default);
	}

	private static int CompareIndexedInjuries(InjuryIndexedEntry _a, InjuryIndexedEntry _b)
	{
		int priorityCompare = _a.Entry.SortPriority.CompareTo(_b.Entry.SortPriority);
		if (priorityCompare != 0)
			return priorityCompare;

		return _a.Index.CompareTo(_b.Index);
	}
	#endregion
}

public readonly struct InjuryIndexedEntry
{
	public int Index { get; }
	public InjuryUiEntry Entry { get; }

	public InjuryIndexedEntry(int _index, InjuryUiEntry _entry)
	{
		Index = _index;
		Entry = _entry;
	}
}








