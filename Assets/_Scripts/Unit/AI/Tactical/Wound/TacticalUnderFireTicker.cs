using UnityEngine;

/// <summary>
/// Expires #17.1 UnderFire windows while any signal is active.
/// Not a combat/tactical brain. Disabled when the registry is empty.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(97)]
public sealed class TacticalUnderFireTicker : MonoBehaviour
{
	#region Private Fields
	private static TacticalUnderFireTicker s_Instance;
	#endregion

	#region Public Methods
	public static void Ensure()
	{
		if (!Application.isPlaying)
			return;
		if (s_Instance != null)
			return;
		var go = new GameObject("TacticalUnderFireTicker");
		go.hideFlags = HideFlags.HideAndDontSave;
		s_Instance = go.AddComponent<TacticalUnderFireTicker>();
	}

	public static void Release()
	{
		if (s_Instance == null)
			return;
		if (Application.isPlaying)
			Object.Destroy(s_Instance.gameObject);
		else
			Object.DestroyImmediate(s_Instance.gameObject);
		s_Instance = null;
	}
	#endregion

	#region Unity Lifecycle
	private void LateUpdate()
	{
		float now = Time.time;
		TacticalUnderFireContract.Expire(now);
		TacticalSuppressionContract.SweepIfDue(now);
	}

	public static void TryRelease()
	{
		if (TacticalUnderFireContract.HasActiveRegistry() || TacticalSuppressionContract.HasActiveRegistry())
			return;
		Release();
	}

	private void OnDestroy()
	{
		if (s_Instance == this)
			s_Instance = null;
	}
	#endregion
}
