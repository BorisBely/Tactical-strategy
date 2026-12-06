using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class VehiclePersistentId : MonoBehaviour
{
	[SerializeField] private string m_PersistentId;

	private static readonly Dictionary<VehicleId, VehiclePersistentId> s_Registry =
		new Dictionary<VehicleId, VehiclePersistentId>();

	public VehicleId Id => EnsureId();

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

	public static VehicleId EnsureFor(GameObject _gameObject)
	{
		if (_gameObject == null)
			return VehicleId.Empty;

		if (!_gameObject.TryGetComponent(out VehiclePersistentId identity))
			identity = _gameObject.AddComponent<VehiclePersistentId>();

		return identity != null ? identity.Id : VehicleId.Empty;
	}

	public static bool TryResolve(VehicleId _id, out VehiclePersistentId _identity)
	{
		return s_Registry.TryGetValue(_id, out _identity) && _identity != null;
	}

	public static bool TryResolve(VehicleId _id, out VehicleController _vehicle)
	{
		if (s_Registry.TryGetValue(_id, out VehiclePersistentId identity) && identity != null)
		{
			_vehicle = identity.GetComponent<VehicleController>();
			if (_vehicle == null)
				_vehicle = identity.GetComponentInChildren<VehicleController>(true);
			return _vehicle != null;
		}

		_vehicle = null;
		return false;
	}

	internal static void ClearRegistry()
	{
		s_Registry.Clear();
	}

	public VehicleId EnsureId()
	{
		if (Guid.TryParse(m_PersistentId, out Guid existing) && existing != Guid.Empty)
			return VehicleId.FromGuid(existing);

		Guid generated = Guid.NewGuid();
		while (s_Registry.ContainsKey(VehicleId.FromGuid(generated)))
			generated = Guid.NewGuid();

		m_PersistentId = generated.ToString("N");
		return VehicleId.FromGuid(generated);
	}

	public bool TryAssignId(VehicleId _id)
	{
		if (_id.IsEmpty)
			return false;

		if (s_Registry.TryGetValue(_id, out VehiclePersistentId existing) && existing != null && existing != this)
			return false;

		Unregister();
		m_PersistentId = _id.ToGuid().ToString("N");
		s_Registry[_id] = this;
		return true;
	}

	private void RegisterOrReassign()
	{
		VehicleId id = EnsureId();

		if (s_Registry.TryGetValue(id, out VehiclePersistentId existing) && existing != null && existing != this)
		{
			Guid replacement = Guid.NewGuid();
			while (s_Registry.ContainsKey(VehicleId.FromGuid(replacement)))
				replacement = Guid.NewGuid();

			m_PersistentId = replacement.ToString("N");
			id = VehicleId.FromGuid(replacement);
		}

		s_Registry[id] = this;
	}

	private void Unregister()
	{
		if (!Guid.TryParse(m_PersistentId, out Guid parsed) || parsed == Guid.Empty)
			return;

		VehicleId id = VehicleId.FromGuid(parsed);
		if (s_Registry.TryGetValue(id, out VehiclePersistentId existing) && existing == this)
			s_Registry.Remove(id);
	}
}
