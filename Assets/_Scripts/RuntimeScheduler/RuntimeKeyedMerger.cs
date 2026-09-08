using System;
using System.Collections.Generic;

/// <summary>
/// PERF-ARCH.2.14: keyed request coalescing (Vision detail requests, burst dirty events).
/// </summary>
public static class RuntimeKeyedMerger
{
	#region Public Methods
	public static bool TryMergeOrAdd<T>(
		List<T> _list,
		Func<T, int> _getKey,
		T _item,
		Func<T, T, T> _merge)
	{
		for (int i = 0; i < _list.Count; i++)
		{
			T existing = _list[i];
			if (_getKey(existing) != _getKey(_item))
				continue;

			_list[i] = _merge(existing, _item);
			return true;
		}

		_list.Add(_item);
		return false;
	}
	#endregion
}
