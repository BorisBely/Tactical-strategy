using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-1000)]
[DisallowMultipleComponent]
public sealed class EscapeInputRouter : MonoBehaviour
{
	#region Nested Types
	private sealed class EscapeLayer
	{
		public object Owner;
		public Func<bool> Cancel;
	}
	#endregion

	#region Private Fields
	private static readonly List<EscapeLayer> s_Layers = new List<EscapeLayer>(16);
	private static EscapeInputRouter s_Instance;
	#endregion

	#region Public Properties
	public static bool WasConsumedThisFrame { get; private set; }
	#endregion

	#region Bootstrap
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		s_Layers.Clear();
		WasConsumedThisFrame = false;
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	private static void Bootstrap()
	{
		if (s_Instance != null)
			return;

		if (!PlayModeSingleton.CanSpawn)
			return;

		GameObject root = new GameObject(nameof(EscapeInputRouter));
		s_Instance = root.AddComponent<EscapeInputRouter>();
	}
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (s_Instance != null && s_Instance != this)
		{
			Destroy(gameObject);
			return;
		}

		s_Instance = this;
		DontDestroyOnLoad(gameObject);
	}

	private void OnDestroy()
	{
		if (s_Instance == this)
			s_Instance = null;
	}

	private void Update()
	{
		WasConsumedThisFrame = false;

		Keyboard keyboard = Keyboard.current;
		if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame)
			return;

		WasConsumedThisFrame = true;

		if (PauseMenuController.IsPaused)
		{
			PauseMenuController.Instance?.ToggleMenuPause();
			return;
		}

		if (TryHandleTopLayer())
			return;

		PauseMenuController.Instance?.ToggleMenuPause();
	}
	#endregion

	#region Public Methods
	public static void Push(object _owner, Func<bool> _cancel)
	{
		if (_owner == null || _cancel == null)
			return;

		Remove(_owner);
		s_Layers.Add(new EscapeLayer { Owner = _owner, Cancel = _cancel });
	}

	public static void Remove(object _owner)
	{
		if (_owner == null)
			return;

		for (int i = s_Layers.Count - 1; i >= 0; i--)
		{
			if (ReferenceEquals(s_Layers[i].Owner, _owner))
				s_Layers.RemoveAt(i);
		}
	}

	public static bool IsLayerActive(object _owner)
	{
		if (_owner == null)
			return false;

		for (int i = 0; i < s_Layers.Count; i++)
		{
			if (ReferenceEquals(s_Layers[i].Owner, _owner))
				return true;
		}

		return false;
	}
	#endregion

	#region Internal Methods
	internal static bool TryHandleTopLayer()
	{
		while (s_Layers.Count > 0)
		{
			EscapeLayer layer = s_Layers[s_Layers.Count - 1];
			if (layer.Owner is UnityEngine.Object unityOwner && unityOwner == null)
			{
				s_Layers.RemoveAt(s_Layers.Count - 1);
				continue;
			}

			bool handled;
			try
			{
				handled = layer.Cancel != null && layer.Cancel();
			}
			catch (Exception _exception)
			{
				Debug.LogException(_exception);
				handled = false;
			}

			if (handled)
				return true;

			s_Layers.Remove(layer);
		}

		return false;
	}

	internal static int LayerCount => s_Layers.Count;

	internal static void ClearLayersForTests()
	{
		s_Layers.Clear();
	}
	#endregion
}
