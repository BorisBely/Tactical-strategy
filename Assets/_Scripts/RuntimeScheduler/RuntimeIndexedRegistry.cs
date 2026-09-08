using System;
using System.Collections.Generic;

/// <summary>
/// PERF-ARCH.2.14: O(1) unregister via swap-remove for per-unit schedulers (AI).
/// </summary>
public sealed class RuntimeIndexedRegistry<TKey, TEntry>
{
	#region Private Fields
	private readonly Func<TEntry, TKey> m_GetKey;
	private readonly List<TEntry> m_Entries = new List<TEntry>(128);
	private readonly Dictionary<TKey, int> m_IndexByKey = new Dictionary<TKey, int>(128);
	#endregion

	#region Public Properties
	public int Count => m_Entries.Count;
	public List<TEntry> Entries => m_Entries;
	#endregion

	#region Public Methods
	public RuntimeIndexedRegistry(Func<TEntry, TKey> _getKey)
	{
		m_GetKey = _getKey ?? throw new ArgumentNullException(nameof(_getKey));
	}

	public bool TryGetIndex(TKey _key, out int _index) => m_IndexByKey.TryGetValue(_key, out _index);

	public bool TryRegister(TKey _key, TEntry _entry, Action _onRegistered, Action _onDuplicateSuppressed)
	{
		if (_key == null)
			return false;
		if (m_IndexByKey.ContainsKey(_key))
		{
			_onDuplicateSuppressed?.Invoke();
			return false;
		}

		m_IndexByKey[_key] = m_Entries.Count;
		m_Entries.Add(_entry);
		_onRegistered?.Invoke();
		return true;
	}

	public bool TryUnregister(TKey _key, Action _onUnregistered)
	{
		if (_key == null || !m_IndexByKey.TryGetValue(_key, out int index))
			return false;

		int last = m_Entries.Count - 1;
		if (index != last)
		{
			TEntry moved = m_Entries[last];
			m_Entries[index] = moved;
			m_IndexByKey[m_GetKey(moved)] = index;
		}

		m_Entries.RemoveAt(last);
		m_IndexByKey.Remove(_key);
		_onUnregistered?.Invoke();
		return true;
	}

	public void Clear()
	{
		m_Entries.Clear();
		m_IndexByKey.Clear();
	}
	#endregion
}
