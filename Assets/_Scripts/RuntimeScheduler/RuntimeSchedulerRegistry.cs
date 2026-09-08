using System;
using System.Collections.Generic;

/// <summary>
/// PERF-ARCH.2.14: shared registration list for sweep schedulers.
/// Domain semantics stay in domain callbacks — mechanics only.
/// </summary>
public sealed class RuntimeSchedulerRegistry<TClient> where TClient : class
{
	#region Private Fields
	private readonly List<TClient> m_Clients = new List<TClient>(64);
	#endregion

	#region Public Properties
	public int Count => m_Clients.Count;
	public List<TClient> Clients => m_Clients;
	#endregion

	#region Public Methods
	public bool TryRegister(TClient _client, Action _onRegistered, Action _onDuplicateSuppressed = null)
	{
		if (_client == null)
			return false;
		if (m_Clients.Contains(_client))
		{
			_onDuplicateSuppressed?.Invoke();
			return false;
		}

		m_Clients.Add(_client);
		_onRegistered?.Invoke();
		return true;
	}

	public bool TryUnregister(TClient _client, Action _onUnregistered)
	{
		if (_client == null)
			return false;
		if (!m_Clients.Remove(_client))
			return false;

		_onUnregistered?.Invoke();
		return true;
	}

	public void Clear() => m_Clients.Clear();
	#endregion
}
