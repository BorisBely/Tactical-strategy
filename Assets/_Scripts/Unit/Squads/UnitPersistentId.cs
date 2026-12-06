using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class UnitPersistentId : MonoBehaviour
{
	[SerializeField] private string m_PersistentId;

	private static readonly Dictionary<UnitId, UnitPersistentId> s_Registry =
		new Dictionary<UnitId, UnitPersistentId>();

	public UnitId Id => EnsureId();

	public static int RegisteredCount => s_Registry.Count;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		s_Registry.Clear();
	}

	private void Awake()
	{
		RegisterOrReassign();
	}

	private void OnEnable()
	{
		RegisterOrReassign();
	}

	private void OnDisable()
	{
		Unregister();
	}

#if UNITY_EDITOR
	private void OnValidate()
	{
		if (!Application.isPlaying)
			EnsureId();
	}
#endif

	public static UnitId EnsureFor(GameObject _gameObject)
	{
		if (_gameObject == null)
			return UnitId.Empty;

		if (!_gameObject.TryGetComponent(out UnitPersistentId identity))
			identity = _gameObject.AddComponent<UnitPersistentId>();

		return identity != null ? identity.Id : UnitId.Empty;
	}

	public UnitId EnsureId()
	{
		if (Guid.TryParse(m_PersistentId, out Guid existing) && existing != Guid.Empty)
			return UnitId.FromGuid(existing);

		Guid generated = Guid.NewGuid();
		while (s_Registry.ContainsKey(UnitId.FromGuid(generated)))
			generated = Guid.NewGuid();

		m_PersistentId = generated.ToString("N");
		return UnitId.FromGuid(generated);
	}

	public bool TryAssignId(UnitId _id)
	{
		if (_id.IsEmpty)
			return false;

		if (s_Registry.TryGetValue(_id, out UnitPersistentId existing) && existing != null && existing != this)
			return false;

		Unregister();
		m_PersistentId = _id.ToGuid().ToString("N");
		s_Registry[_id] = this;
		return true;
	}

	public static bool TryResolve(UnitId _id, out UnitPersistentId _identity)
	{
		return s_Registry.TryGetValue(_id, out _identity) && _identity != null;
	}

	public static bool TryResolve(UnitId _id, out GameObject _gameObject)
	{
		if (s_Registry.TryGetValue(_id, out UnitPersistentId identity) && identity != null)
		{
			_gameObject = identity.gameObject;
			return true;
		}

		_gameObject = null;
		return false;
	}

	internal static void ClearRegistry()
	{
		s_Registry.Clear();
	}

	private void RegisterOrReassign()
	{
		UnitId id = EnsureId();

		if (s_Registry.TryGetValue(id, out UnitPersistentId existing) && existing != null && existing != this)
		{
			Guid replacement = Guid.NewGuid();
			while (s_Registry.ContainsKey(UnitId.FromGuid(replacement)))
				replacement = Guid.NewGuid();

			m_PersistentId = replacement.ToString("N");
			id = UnitId.FromGuid(replacement);
		}

		s_Registry[id] = this;
	}

	private void Unregister()
	{
		if (!Guid.TryParse(m_PersistentId, out Guid parsed) || parsed == Guid.Empty)
			return;

		UnitId id = UnitId.FromGuid(parsed);
		if (s_Registry.TryGetValue(id, out UnitPersistentId existing) && existing == this)
			s_Registry.Remove(id);
	}
}
