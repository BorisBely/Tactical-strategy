using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Сторона юнита или машины. Одна сущность на объект; меняется в рантайме через <see cref="SetTeam"/>.
/// Слой (Unit/Vehicle) — только физика и raycast; сторона живёт здесь, не в Layer.
/// </summary>
[DisallowMultipleComponent]
public sealed class UnitTeam : MonoBehaviour
{
	#region Private Fields
	[SerializeField] private UnitTeamId m_Team = UnitTeamId.Enemy;

	private static readonly List<UnitTeam> s_Active = new List<UnitTeam>(64);
	private static int s_TeamVersion;
	#endregion

	#region Public Properties
	public UnitTeamId Team => m_Team;

	/// <summary>
	/// Bumps on every real team switch. Caches keyed by (target, version)
	/// re-resolve exactly once after a switch — never stale, never polling.
	/// </summary>
	public static int TeamVersion => s_TeamVersion;
	#endregion

	#region Unity Lifecycle
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetActiveRegistry()
	{
		s_Active.Clear();
	}

	private void OnEnable()
	{
		if (!s_Active.Contains(this))
			s_Active.Add(this);
	}

	private void OnDisable()
	{
		s_Active.Remove(this);
	}
	#endregion

	#region Public Methods
	public void SetTeam(UnitTeamId _team)
	{
		if (m_Team == _team)
			return;
		m_Team = _team;
		s_TeamVersion++;
	}

	/// <summary>World hostility for ImmediateThreat. Neutral is never hostile. Identity is not used.</summary>
	public static bool AreHostile(UnitTeamId _a, UnitTeamId _b)
	{
		if (_a == _b)
			return false;
		if (_a == UnitTeamId.Neutral || _b == UnitTeamId.Neutral)
			return false;
		return true;
	}

	public static bool AreHostile(Component _a, Component _b)
	{
		UnitTeam teamA = Resolve(_a);
		UnitTeam teamB = Resolve(_b);
		if (teamA == null || teamB == null)
			return false;
		return AreHostile(teamA.Team, teamB.Team);
	}

	public static UnitTeam Resolve(Component _component)
	{
		if (_component == null)
			return null;
		return _component.GetComponent<UnitTeam>() ?? _component.GetComponentInParent<UnitTeam>();
	}

	/// <summary>
	/// Living enabled teams. Strips destroyed entries. Order is registration order, not hierarchy.
	/// </summary>
	public static void CopyActive(List<UnitTeam> _buffer)
	{
		if (_buffer == null)
			return;

		_buffer.Clear();
		int write = 0;
		for (int i = 0; i < s_Active.Count; i++)
		{
			UnitTeam team = s_Active[i];
			if (team == null)
				continue;

			s_Active[write++] = team;
			_buffer.Add(team);
		}

		if (write < s_Active.Count)
			s_Active.RemoveRange(write, s_Active.Count - write);
	}

	/// <summary>
	/// EditMode tests: <see cref="OnEnable"/> may not populate <see cref="s_Active"/> until play;
	/// harness calls this after creating teams so <see cref="CopyActive"/> is deterministic.
	/// </summary>
	internal static void EnsureActiveRegistry(UnitTeam _team)
	{
		if (_team == null || s_Active.Contains(_team))
			return;
		s_Active.Add(_team);
	}
	#endregion
}
