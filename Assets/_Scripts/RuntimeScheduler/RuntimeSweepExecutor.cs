using System;
using System.Collections.Generic;

/// <summary>
/// PERF-ARCH.2.14: reverse-index sweep loop with null cleanup and skip/execute accounting.
/// </summary>
public static class RuntimeSweepExecutor
{
	#region Public Methods
	public static void ExecuteReverse<TClient>(
		List<TClient> _clients,
		Func<TClient, bool> _shouldSkip,
		Action<TClient> _execute,
		Action _onExecuted,
		Action _onSkipped) where TClient : class
	{
		for (int i = _clients.Count - 1; i >= 0; i--)
		{
			TClient client = _clients[i];
			if (client == null)
			{
				_clients.RemoveAt(i);
				continue;
			}

			if (_shouldSkip(client))
			{
				_onSkipped?.Invoke();
				continue;
			}

			_execute(client);
			_onExecuted?.Invoke();
		}
	}
	#endregion
}
