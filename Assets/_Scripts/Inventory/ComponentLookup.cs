using UnityEngine;

/// <summary>
/// Component search without Editor miss-alloc (<c>GetComponentNullErrorMessage</c>).
/// Matches default <see cref="Component.GetComponentInParent{T}()"/> / <see cref="Component.GetComponentInChildren{T}()"/>
/// (active GameObjects only after self).
/// </summary>
internal static class ComponentLookup
{
	public static T SelfOrParent<T>(Component _host) where T : Component
	{
		if (_host == null)
			return null;
		if (_host.TryGetComponent(out T found))
			return found;

		Transform t = _host.transform.parent;
		while (t != null)
		{
			if (t.gameObject.activeInHierarchy && t.TryGetComponent(out found))
				return found;
			t = t.parent;
		}

		return null;
	}

	public static T SelfOrChildren<T>(Component _host) where T : Component
	{
		if (_host == null)
			return null;
		return FindInActiveHierarchy<T>(_host.transform);
	}

	private static T FindInActiveHierarchy<T>(Transform _root) where T : Component
	{
		if (_root.TryGetComponent(out T found))
			return found;

		for (int i = 0; i < _root.childCount; i++)
		{
			Transform child = _root.GetChild(i);
			if (!child.gameObject.activeSelf)
				continue;
			found = FindInActiveHierarchy<T>(child);
			if (found != null)
				return found;
		}

		return null;
	}
}
