using UnityEngine;

/// <summary>
/// PERF-ARCH.2.14: hidden MonoBehaviour host lifecycle for sweep schedulers.
/// </summary>
public static class RuntimeSchedulerHost
{
	#region Public Methods
	public static void Ensure<T>(ref T _instance, string _gameObjectName) where T : MonoBehaviour
	{
		if (!Application.isPlaying)
			return;
		if (_instance != null)
			return;

		var go = new GameObject(_gameObjectName);
		go.hideFlags = HideFlags.HideAndDontSave;
		_instance = go.AddComponent<T>();
	}

	public static void Release<T>(ref T _instance) where T : MonoBehaviour
	{
		if (_instance == null)
			return;

		if (Application.isPlaying)
			Object.Destroy(_instance.gameObject);
		else
			Object.DestroyImmediate(_instance.gameObject);

		_instance = null;
	}
	#endregion
}
