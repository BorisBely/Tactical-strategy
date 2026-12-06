using System.Collections.Generic;
using System.Text;
using UnityEngine;

public sealed class SquadSubgroupProjection
{
	private readonly List<UnitId> m_UnitIds;

	public SquadSubgroupProjection(SubgroupId _id, int _displayNumber, IReadOnlyList<UnitId> _unitIds, int _gridColumns)
	{
		Id = _id;
		DisplayNumber = _displayNumber;
		GridColumns = Mathf.Max(1, _gridColumns);
		m_UnitIds = new List<UnitId>(_unitIds != null ? _unitIds.Count : 0);

		if (_unitIds == null)
			return;

		for (int i = 0; i < _unitIds.Count; i++)
			m_UnitIds.Add(_unitIds[i]);
	}

	public SubgroupId Id { get; }
	public int DisplayNumber { get; }
	public IReadOnlyList<UnitId> UnitIds => m_UnitIds;
	public int GridColumns { get; }
	public int GridRows => m_UnitIds.Count == 0 ? 0 : (m_UnitIds.Count + GridColumns - 1) / GridColumns;
	public int SlotCount => GridRows * GridColumns;
}

public sealed class SquadRowProjection
{
	private readonly List<SquadSubgroupProjection> m_Subgroups = new List<SquadSubgroupProjection>(3);

	public SquadRowProjection(int _rowIndex, string _label)
	{
		RowIndex = _rowIndex;
		Label = _label;
	}

	public int RowIndex { get; }
	public string Label { get; }
	public bool HasLabel => !string.IsNullOrEmpty(Label);
	public IReadOnlyList<SquadSubgroupProjection> Subgroups => m_Subgroups;

	internal void AddSubgroup(SquadSubgroupProjection _subgroup)
	{
		if (_subgroup != null)
			m_Subgroups.Add(_subgroup);
	}
}

public sealed class SquadCardProjection
{
	private readonly List<SquadRowProjection> m_Rows = new List<SquadRowProjection>(2);
	private readonly List<SquadSubgroupProjection> m_Subgroups = new List<SquadSubgroupProjection>(6);

	public SquadCardProjection(SquadId _squadId, int _displayNumber, string _displayName)
	{
		SquadId = _squadId;
		DisplayNumber = _displayNumber;
		DisplayName = _displayName;
	}

	public SquadId SquadId { get; }
	public int DisplayNumber { get; }
	public string DisplayName { get; }
	public IReadOnlyList<SquadRowProjection> Rows => m_Rows;
	public IReadOnlyList<SquadSubgroupProjection> Subgroups => m_Subgroups;
	public bool ShowRowLabels { get; internal set; }
	public int UnitCount { get; internal set; }
	public int SubgroupCount => m_Subgroups.Count;

	internal SquadRowProjection EnsureRow(int _rowIndex, string _label)
	{
		while (m_Rows.Count <= _rowIndex)
			m_Rows.Add(new SquadRowProjection(m_Rows.Count, _label));

		return m_Rows[_rowIndex];
	}

	internal void AddSubgroup(SquadSubgroupProjection _subgroup)
	{
		m_Subgroups.Add(_subgroup);
	}
}

public static class SquadLayoutProjector
{
	public static SquadCardProjection Project(SquadDefinition _squad, SquadRulesConfig _rules)
	{
		SquadRulesConfig rules = _rules != null ? _rules : SquadRulesConfig.Default;
		SquadCardProjection card = new SquadCardProjection(
			_squad.Id,
			_squad.DisplayNumber,
			_squad.DisplayName);

		int subgroupsPerRow = Mathf.Max(1, rules.SubgroupsPerVisualRow);
		int gridColumns = Mathf.Max(1, rules.UnitGridColumns);
		int subgroupCount = _squad.SubgroupCount;

		card.ShowRowLabels = subgroupCount > subgroupsPerRow;

		for (int i = 0; i < subgroupCount; i++)
		{
			SubgroupDefinition subgroup = _squad.Subgroups[i];
			int rowIndex = i / subgroupsPerRow;
			SquadSubgroupProjection projection = new SquadSubgroupProjection(
				subgroup.Id,
				i + 1,
				subgroup.UnitIds,
				gridColumns);

			SquadRowProjection row = card.EnsureRow(
				rowIndex,
				card.ShowRowLabels ? ResolveRowLabel(rowIndex) : string.Empty);

			row.AddSubgroup(projection);
			card.AddSubgroup(projection);
			card.UnitCount += subgroup.UnitCount;
		}

		return card;
	}

	public static List<SquadCardProjection> ProjectAll(IEnumerable<SquadDefinition> _squads, SquadRulesConfig _rules)
	{
		List<SquadCardProjection> cards = new List<SquadCardProjection>();
		if (_squads == null)
			return cards;

		foreach (SquadDefinition squad in _squads)
		{
			if (squad != null)
				cards.Add(Project(squad, _rules));
		}

		return cards;
	}

	public static string ResolveRowLabel(int _rowIndex)
	{
		if (_rowIndex < 0)
			return string.Empty;

		StringBuilder builder = new StringBuilder(2);
		int value = _rowIndex;
		while (value >= 0)
		{
			builder.Insert(0, (char)('A' + value % 26));
			value = value / 26 - 1;
		}

		return builder.ToString();
	}
}
