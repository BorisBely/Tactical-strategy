using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Bake-time marker: this collider is glass / tactical passthrough, not a cover wall.
/// Does not change Vision, Fire, or movement. #13.2B.3
/// </summary>
[DisallowMultipleComponent]
public sealed class TacticalTransparent : MonoBehaviour
{
	private void OnEnable()
	{
		TacticalTransparency.ClearCache();
	}

	private void OnDisable()
	{
		TacticalTransparency.ClearCache();
	}
}

/// <summary>
/// Semantic query for <see cref="TacticalTransparent"/>. Not a material-name table.
/// Caches the marker lookup per collider because vision LOS hits the same colliders every ray.
/// </summary>
public static class TacticalTransparency
{
	#region Private Fields
	private static readonly Dictionary<Collider, bool> s_Cache = new Dictionary<Collider, bool>(128);
	private static readonly List<Collider> s_NullScratch = new List<Collider>(8);
	#endregion

	#region Unity Hooks
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		s_Cache.Clear();
		s_NullScratch.Clear();
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	private static void HookSceneCleared()
	{
		SceneManager.sceneLoaded -= HandleSceneLoaded;
		SceneManager.sceneLoaded += HandleSceneLoaded;
	}

	private static void HandleSceneLoaded(Scene _scene, LoadSceneMode _mode)
	{
		s_Cache.Clear();
		s_NullScratch.Clear();
	}
	#endregion

	#region Public Methods
	public static bool IsMarked(Component _component)
	{
		if (_component == null)
			return false;
		var collider = _component as Collider;
		if (collider != null)
		{
			if (s_Cache.TryGetValue(collider, out bool cached))
				return cached;

			bool marked = collider.GetComponentInParent<TacticalTransparent>() != null;
			PruneNullIfNeeded();
			s_Cache[collider] = marked;
			return marked;
		}

		return _component.GetComponentInParent<TacticalTransparent>() != null;
	}

	public static void ClearCache()
	{
		s_Cache.Clear();
		s_NullScratch.Clear();
	}
	#endregion

	#region Private Methods
	private static void PruneNullIfNeeded()
	{
		if (s_Cache.Count < 512)
			return;

		s_NullScratch.Clear();
		foreach (KeyValuePair<Collider, bool> pair in s_Cache)
		{
			if (pair.Key == null)
				s_NullScratch.Add(pair.Key);
		}

		for (int i = 0; i < s_NullScratch.Count; i++)
			s_Cache.Remove(s_NullScratch[i]);
		s_NullScratch.Clear();
	}
	#endregion
}
