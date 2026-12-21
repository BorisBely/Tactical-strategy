using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Глобальный реестр юнитов для зрения: игрок и остальные (враги + нейтралы).
/// Ссылки задаются при спавне/расстановке; не ищет объекты по сцене.
/// Tech-debt: GetOpponents currently mixes “who exists” with “who is an opponent”.
/// Spatial / relationship filters belong after GetOpponents (CandidateProvider) — do not expand mix here.
/// </summary>
[DisallowMultipleComponent]
public sealed class UnitVisionRegistry : MonoBehaviour
{
	#region Private Fields
	[Header("Runtime Debug")]
	[SerializeField] private List<UnitVision> m_PlayerUnits = new List<UnitVision>(24);
	[SerializeField] private List<UnitVision> m_EnemyUnits = new List<UnitVision>(64);
	[SerializeField] private List<UnitVision> m_NeutralUnits = new List<UnitVision>(64);

	/// <summary>
	/// Phase 3: per-unit component refs resolved once at Register, so the vision
	/// candidate pass doesn't GetComponent per candidate per scan. Refs are stable
	/// for a unit's lifetime; state (alive/targetable) is read live. No staleness.
	/// </summary>
	private readonly Dictionary<UnitVision, VisionUnitRefs> m_Refs =
		new Dictionary<UnitVision, VisionUnitRefs>();
	#endregion

	#region Nested Types
	public sealed class VisionUnitRefs
	{
		public DamageableTarget Damageable;
		public UnitConsciousness Consciousness;
	}
	#endregion

	#region Public Methods
	public void Register(UnitVision _unit)
	{
		if (_unit == null)
			return;

		UnitTeam team = _unit.GetComponent<UnitTeam>();
		if (team == null)
		{
			Debug.LogError("UnitVisionRegistry: у юнита нет UnitTeam.", _unit);
			return;
		}

		Unregister(_unit);

		List<UnitVision> list = GetTeamList(team.Team);
		if (list == null)
			return;

		if (list.Contains(_unit))
			return;

		list.Add(_unit);
		VisionUnitRefs refs = new VisionUnitRefs();
		_unit.TryGetComponent(out refs.Damageable);
		_unit.TryGetComponent(out refs.Consciousness);
		m_Refs[_unit] = refs;
		UnitActionLogSession.EnsureBinder(_unit.gameObject);
		VisionService.NotifyUnitRegistered(this, _unit, team.Team);
	}

	public void Unregister(UnitVision _unit)
	{
		if (_unit == null)
			return;

		m_PlayerUnits.Remove(_unit);
		m_EnemyUnits.Remove(_unit);
		m_NeutralUnits.Remove(_unit);
		m_Refs.Remove(_unit);
		VisionService.NotifyUnitUnregistered(_unit);
	}

	/// <summary>Cached refs for the candidate pass. False when the unit was never registered.</summary>
	public bool TryGetRefs(UnitVision _unit, out VisionUnitRefs _refs)
	{
		_refs = null;
		if (_unit == null)
			return false;
		return m_Refs.TryGetValue(_unit, out _refs) && _refs != null;
	}

	/// <summary>Кого этот юнит проверяет как потенциальные цели (без рейкастов).</summary>
	public void GetOpponents(UnitTeamId _viewerTeam, List<UnitVision> _outBuffer)
	{
		_outBuffer.Clear();

		if (_viewerTeam == UnitTeamId.Player)
			_outBuffer.AddRange(m_EnemyUnits);
		else if (_viewerTeam == UnitTeamId.Enemy)
			_outBuffer.AddRange(m_PlayerUnits);
	}

	public int PlayerUnitCount => m_PlayerUnits.Count;
	public int EnemyUnitCount => m_EnemyUnits.Count;
	public int NeutralUnitCount => m_NeutralUnits.Count;
	#endregion

	#region Private Methods
	private List<UnitVision> GetTeamList(UnitTeamId _team)
	{
		return _team switch
		{
			UnitTeamId.Player => m_PlayerUnits,
			UnitTeamId.Enemy => m_EnemyUnits,
			UnitTeamId.Neutral => m_NeutralUnits,
			_ => null
		};
	}
	#endregion
}
