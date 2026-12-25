using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Route-length check used by cover assignment: path length from a unit to a slot/fallback/click point.
/// Default linear probe is for geometry-only tests; runtime uses NavMesh path length.
/// </summary>
public interface ICoverPathProbe
{
	bool TryGetLength(Vector3 _from, Vector3 _to, out float _length);
}

/// <summary>Straight-line planar distance; no obstacle checks. For EditMode tests and injected setups.</summary>
public sealed class LinearCoverPathProbe : ICoverPathProbe
{
	public static readonly LinearCoverPathProbe Instance = new LinearCoverPathProbe();

	public bool TryGetLength(Vector3 _from, Vector3 _to, out float _length)
	{
		float dx = _from.x - _to.x;
		float dz = _from.z - _to.z;
		_length = Mathf.Sqrt(dx * dx + dz * dz);
		return true;
	}
}

/// <summary>Full NavMesh route length with a cheap straight-line fast path.</summary>
public sealed class NavMeshCoverPathProbe : ICoverPathProbe
{
	private const float c_SampleFromRadius = 1.0f;
	private const float c_SampleToRadius = 0.75f;
	private const int c_MaxCorners = 64;

	private readonly NavMeshPath m_Path = new NavMeshPath();
	private readonly Vector3[] m_Corners = new Vector3[c_MaxCorners];

	public bool TryGetLength(Vector3 _from, Vector3 _to, out float _length)
	{
		_length = 0f;
		if (!NavMesh.SamplePosition(_from, out NavMeshHit fromHit, c_SampleFromRadius, NavMesh.AllAreas))
			return false;
		if (!NavMesh.SamplePosition(_to, out NavMeshHit toHit, c_SampleToRadius, NavMesh.AllAreas))
			return false;
		Vector3 a = Flatten(fromHit.position);
		Vector3 b = Flatten(toHit.position);
		if (!NavMesh.Raycast(a, b, out _, NavMesh.AllAreas))
		{
			_length = PlanarDistance(a, b);
			return true;
		}

		if (!NavMesh.CalculatePath(a, b, NavMesh.AllAreas, m_Path))
			return false;
		if (m_Path.status != NavMeshPathStatus.PathComplete)
			return false;
		int count = m_Path.GetCornersNonAlloc(m_Corners);
		if (count <= 0)
			return false;
		float total = 0f;
		Vector3 previous = a;
		for (int i = 0; i < count; i++)
		{
			Vector3 corner = Flatten(m_Corners[i]);
			total += PlanarDistance(previous, corner);
			previous = corner;
		}

		total += PlanarDistance(previous, b);
		_length = Mathf.Max(total, PlanarDistance(a, b));
		return true;
	}

	private static Vector3 Flatten(Vector3 _value)
	{
		_value.y = 0f;
		return _value;
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}
}
