using System.Collections.Generic;

public sealed class SquadRuntimeStateRepository
{
	private readonly Dictionary<SquadId, SquadRuntimeState> m_States =
		new Dictionary<SquadId, SquadRuntimeState>();

	public IEnumerable<SquadRuntimeState> States => m_States.Values;
	public int Count => m_States.Count;

	public SquadRuntimeState GetOrCreate(SquadId _squadId)
	{
		if (_squadId.IsEmpty)
			return null;

		if (m_States.TryGetValue(_squadId, out SquadRuntimeState state))
			return state;

		state = new SquadRuntimeState(_squadId);
		m_States.Add(_squadId, state);
		return state;
	}

	public bool TryGet(SquadId _squadId, out SquadRuntimeState _state)
	{
		return m_States.TryGetValue(_squadId, out _state);
	}

	public void Remove(SquadId _squadId)
	{
		m_States.Remove(_squadId);
	}

	public void Clear()
	{
		m_States.Clear();
	}

	public void TrimTo(SquadRepository _repository)
	{
		if (_repository == null)
		{
			Clear();
			return;
		}

		List<SquadId> remove = new List<SquadId>();
		foreach (KeyValuePair<SquadId, SquadRuntimeState> pair in m_States)
		{
			if (!_repository.TryGetSquad(pair.Key, out _))
				remove.Add(pair.Key);
		}

		for (int i = 0; i < remove.Count; i++)
			m_States.Remove(remove[i]);
	}
}
