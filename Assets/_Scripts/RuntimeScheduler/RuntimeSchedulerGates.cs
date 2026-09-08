using UnityEngine;

/// <summary>
/// PERF-ARCH.2.14: shared active/inactive gates for scheduler clients.
/// </summary>
public static class RuntimeSchedulerGates
{
	#region Public Methods
	public static bool IsComponentActive(Component _component)
	{
		if (_component == null)
			return false;
		if (_component is Behaviour behaviour)
			return behaviour.isActiveAndEnabled;
		return _component.gameObject.activeInHierarchy;
	}
	#endregion
}
