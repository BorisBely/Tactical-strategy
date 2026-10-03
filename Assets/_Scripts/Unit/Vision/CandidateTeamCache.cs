using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Versioned team-id cache for selection-time hostility checks. Replaces the
/// per-candidate-per-pass GetComponent + GetComponentInParent walk in
/// <see cref="UnitTeam.Resolve"/>. Entries are keyed by (target, team
/// version): a <see cref="UnitTeam.SetTeam"/> switch bumps the global
/// version, so stale verdicts are impossible — the next read re-resolves
/// exactly once. Destroyed targets self-heal on access (null re-resolves).
/// </summary>
public sealed class CandidateTeamCache
{
	private struct Entry
	{
		public UnitTeamId Team;
		public bool HasTeam;
		public int Version;
	}

	private readonly Dictionary<Transform, Entry> m_Entries = new Dictionary<Transform, Entry>(64);

	/// <summary>Resolved team id, or false when the target carries no team (treated as eligible downstream).</summary>
	public bool TryGetTeamId(Transform _target, out UnitTeamId _team)
	{
		if (_target == null)
		{
			_team = default;
			return false;
		}

		int version = UnitTeam.TeamVersion;
		if (m_Entries.TryGetValue(_target, out Entry cached) && cached.Version == version)
		{
			_team = cached.Team;
			return cached.HasTeam;
		}

		UnitTeam resolved = UnitTeam.Resolve(_target);
		bool hasTeam = resolved != null;
		_team = hasTeam ? resolved.Team : default;
		m_Entries[_target] = new Entry { Team = _team, HasTeam = hasTeam, Version = version };
		return hasTeam;
	}

	public void PurgeUnreachable()
	{
		if (m_Entries.Count == 0)
			return;

		List<Transform> dead = null;
		foreach (var kvp in m_Entries)
		{
			if (kvp.Key != null)
				continue;
			dead ??= new List<Transform>(8);
			dead.Add(kvp.Key);
		}

		if (dead == null)
			return;
		for (int i = 0; i < dead.Count; i++)
			m_Entries.Remove(dead[i]);
	}

	public void Clear()
	{
		m_Entries.Clear();
	}
}
