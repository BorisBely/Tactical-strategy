using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class SquadCasualtyMonitor : MonoBehaviour
{
	private const float c_ScanIntervalSeconds = 1f;

	private SquadSystem m_System;
	private float m_NextScanTime;
	private readonly List<UnitId> m_DeadUnits = new List<UnitId>(8);

	public void Configure(SquadSystem _system)
	{
		m_System = _system;
		m_NextScanTime = Time.unscaledTime + c_ScanIntervalSeconds;
	}

	private void Update()
	{
		if (m_System == null || Time.unscaledTime < m_NextScanTime)
			return;

		m_NextScanTime = Time.unscaledTime + c_ScanIntervalSeconds;
		Scan();
	}

	private void Scan()
	{
		m_DeadUnits.Clear();
		SquadRepository repository = m_System.Repository;

		for (int i = 0; i < repository.Order.Count; i++)
		{
			SquadDefinition squad = repository.GetSquad(repository.Order[i]);
			if (squad == null)
				continue;

			for (int j = 0; j < squad.Subgroups.Count; j++)
			{
				SubgroupDefinition subgroup = squad.Subgroups[j];
				for (int k = 0; k < subgroup.UnitIds.Count; k++)
				{
					UnitId unitId = subgroup.UnitIds[k];
					if (IsDead(unitId))
						m_DeadUnits.Add(unitId);
				}
			}
		}

		if (m_DeadUnits.Count > 0)
			m_System.Commands.ApplyCasualties(m_DeadUnits, m_System.RuntimeStates);
	}

	private static bool IsDead(UnitId _unitId)
	{
		if (!UnitPersistentId.TryResolve(_unitId, out GameObject gameObject) || gameObject == null)
			return false;

		UnitHealth health = gameObject.GetComponentInChildren<UnitHealth>(true);
		return health != null && health.IsDead;
	}
}
