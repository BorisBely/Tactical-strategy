using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Production NavMesh point probe for #13.2D. Not a path, Destination, or CoverScore.
/// </summary>
public sealed class ZonePositionNavMeshSampler : IZonePositionNavSampler
{
	#region Constants
	private const float c_DefaultRadius = 1f;
	#endregion

	#region Private Fields
	private readonly float m_SampleRadius;
	#endregion

	#region Public Constructors
	public ZonePositionNavMeshSampler(float _sampleRadiusMeters = c_DefaultRadius)
	{
		m_SampleRadius = Mathf.Max(0.05f, _sampleRadiusMeters);
	}
	#endregion

	#region Public Methods
	public bool TrySample(Vector3 _world, out Vector3 _onMesh)
	{
		_onMesh = _world;
		if (!NavMesh.SamplePosition(_world, out NavMeshHit hit, m_SampleRadius, NavMesh.AllAreas))
			return false;
		_onMesh = hit.position;
		return true;
	}
	#endregion
}
