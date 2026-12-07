using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class SquadAvailabilityWatcher : MonoBehaviour
{
	private SquadSystem m_System;
	private readonly Dictionary<UnitId, Entry> m_Entries = new Dictionary<UnitId, Entry>(64);
	private readonly List<UnitId> m_DesiredUnits = new List<UnitId>(64);
	private readonly HashSet<UnitId> m_DesiredSet = new HashSet<UnitId>();
	private readonly List<UnitId> m_PendingCasualties = new List<UnitId>(8);
	private readonly List<UnitId> m_RemoveBuffer = new List<UnitId>(8);

	public void Configure(SquadSystem _system)
	{
		if (m_System == _system)
			return;

		Detach();
		m_System = _system;
		if (m_System == null || m_System.Commands == null)
			return;

		m_System.Commands.SquadChanged += HandleSquadChanged;
		Resync();
	}

	private void OnDestroy()
	{
		Detach();
	}

	private void LateUpdate()
	{
		if (m_System == null || m_PendingCasualties.Count == 0)
			return;

		m_System.Commands.ApplyCasualties(m_PendingCasualties, m_System.RuntimeStates);
		m_PendingCasualties.Clear();
	}

	private void HandleSquadChanged(SquadChangedEvent _event)
	{
		Resync();
	}

	private void Resync()
	{
		if (m_System == null)
			return;

		CollectDesiredUnits();
		m_RemoveBuffer.Clear();

		foreach (KeyValuePair<UnitId, Entry> pair in m_Entries)
		{
			if (!m_DesiredSet.Contains(pair.Key))
				m_RemoveBuffer.Add(pair.Key);
		}

		for (int i = 0; i < m_RemoveBuffer.Count; i++)
			RemoveEntry(m_RemoveBuffer[i]);

		for (int i = 0; i < m_DesiredUnits.Count; i++)
		{
			UnitId unitId = m_DesiredUnits[i];
			if (!m_Entries.ContainsKey(unitId))
				AddEntry(unitId);
		}

		foreach (KeyValuePair<UnitId, Entry> pair in m_Entries)
			RefreshEntryComponents(pair.Value);
	}

	private void CollectDesiredUnits()
	{
		m_DesiredUnits.Clear();
		m_DesiredSet.Clear();

		MissionRosterState mission = m_System.MissionRoster;
		if (mission != null)
		{
			IReadOnlyList<UnitId> missionUnits = mission.MissionUnitIds;
			for (int i = 0; i < missionUnits.Count; i++)
				AddDesired(missionUnits[i]);
		}

		SquadRepository repository = m_System.Repository;
		if (repository == null)
			return;

		for (int i = 0; i < repository.Order.Count; i++)
		{
			SquadDefinition squad = repository.GetSquad(repository.Order[i]);
			if (squad == null)
				continue;

			for (int j = 0; j < squad.Subgroups.Count; j++)
			{
				SubgroupDefinition subgroup = squad.Subgroups[j];
				for (int k = 0; k < subgroup.UnitIds.Count; k++)
					AddDesired(subgroup.UnitIds[k]);
			}
		}
	}

	private void AddDesired(UnitId _unitId)
	{
		if (_unitId.IsEmpty || !m_DesiredSet.Add(_unitId))
			return;

		m_DesiredUnits.Add(_unitId);
	}

	private void AddEntry(UnitId _unitId)
	{
		if (!UnitPersistentId.TryResolve(_unitId, out GameObject root) || root == null)
			return;

		Entry entry = new Entry();
		entry.Id = _unitId;
		entry.Root = root;
		entry.Member = root.GetComponentInChildren<RtsUnitMember>(true);
		entry.Health = root.GetComponentInChildren<UnitHealth>(true);
		entry.Consciousness = root.GetComponentInChildren<UnitConsciousness>(true);
		entry.Mount = root.GetComponentInChildren<UnitVehicleMountState>(true);
		entry.LastAvailable = EvaluateAvailability(entry);

		entry.HealthHandler = () => HandleHealthChanged(entry);
		entry.ConsciousnessHandler = _value => HandleAvailabilityMaybeChanged(entry);
		entry.MountHandler = () => HandleAvailabilityMaybeChanged(entry);

		if (entry.Health != null)
			entry.Health.Changed += entry.HealthHandler;
		if (entry.Consciousness != null)
			entry.Consciousness.ConsciousnessChanged += entry.ConsciousnessHandler;
		if (entry.Mount != null)
			entry.Mount.MountStateChanged += entry.MountHandler;

		m_Entries[_unitId] = entry;

		if (entry.Health != null && entry.Health.IsDead)
			QueueCasualty(entry);
	}

	private void RefreshEntryComponents(Entry _entry)
	{
		if (_entry == null || _entry.Root == null)
			return;

		if (_entry.Member == null)
			_entry.Member = _entry.Root.GetComponentInChildren<RtsUnitMember>(true);

		if (_entry.Health == null)
		{
			_entry.Health = _entry.Root.GetComponentInChildren<UnitHealth>(true);
			if (_entry.Health != null)
				_entry.Health.Changed += _entry.HealthHandler;
		}

		if (_entry.Consciousness == null)
		{
			_entry.Consciousness = _entry.Root.GetComponentInChildren<UnitConsciousness>(true);
			if (_entry.Consciousness != null)
				_entry.Consciousness.ConsciousnessChanged += _entry.ConsciousnessHandler;
		}

		if (_entry.Mount == null)
		{
			_entry.Mount = _entry.Root.GetComponentInChildren<UnitVehicleMountState>(true);
			if (_entry.Mount != null)
				_entry.Mount.MountStateChanged += _entry.MountHandler;
		}

		Entry current = _entry;
		if (current.Health != null && current.Health.IsDead)
			QueueCasualty(current);
	}

	private void RemoveEntry(UnitId _unitId)
	{
		if (!m_Entries.TryGetValue(_unitId, out Entry entry))
			return;

		if (entry.Health != null)
			entry.Health.Changed -= entry.HealthHandler;
		if (entry.Consciousness != null)
			entry.Consciousness.ConsciousnessChanged -= entry.ConsciousnessHandler;
		if (entry.Mount != null)
			entry.Mount.MountStateChanged -= entry.MountHandler;

		m_Entries.Remove(_unitId);
	}

	private void HandleHealthChanged(Entry _entry)
	{
		if (_entry.Health != null && _entry.Health.IsDead)
			QueueCasualty(_entry);

		HandleAvailabilityMaybeChanged(_entry);
	}

	private void QueueCasualty(Entry _entry)
	{
		if (_entry.DeathQueued)
			return;

		_entry.DeathQueued = true;
		_entry.LastAvailable = false;
		m_PendingCasualties.Add(_entry.Id);
		m_System?.NotifyUnitAvailabilityChanged(_entry.Id, false);
	}

	private void HandleAvailabilityMaybeChanged(Entry _entry)
	{
		bool available = EvaluateAvailability(_entry);
		if (available == _entry.LastAvailable)
			return;

		_entry.LastAvailable = available;
		m_System?.NotifyUnitAvailabilityChanged(_entry.Id, available);
	}

	private static bool EvaluateAvailability(Entry _entry)
	{
		return _entry.Member != null && UnitFallenStateUtility.IsRtsControllable(_entry.Member);
	}

	private void Detach()
	{
		if (m_System != null && m_System.Commands != null)
			m_System.Commands.SquadChanged -= HandleSquadChanged;

		foreach (KeyValuePair<UnitId, Entry> pair in m_Entries)
		{
			Entry entry = pair.Value;
			if (entry.Health != null)
				entry.Health.Changed -= entry.HealthHandler;
			if (entry.Consciousness != null)
				entry.Consciousness.ConsciousnessChanged -= entry.ConsciousnessHandler;
			if (entry.Mount != null)
				entry.Mount.MountStateChanged -= entry.MountHandler;
		}

		m_Entries.Clear();
		m_PendingCasualties.Clear();
		m_DesiredUnits.Clear();
		m_DesiredSet.Clear();
		m_RemoveBuffer.Clear();
		m_System = null;
	}

	private sealed class Entry
	{
		public UnitId Id;
		public GameObject Root;
		public RtsUnitMember Member;
		public UnitHealth Health;
		public UnitConsciousness Consciousness;
		public UnitVehicleMountState Mount;
		public Action HealthHandler;
		public Action<bool> ConsciousnessHandler;
		public Action MountHandler;
		public bool LastAvailable;
		public bool DeathQueued;
	}
}
