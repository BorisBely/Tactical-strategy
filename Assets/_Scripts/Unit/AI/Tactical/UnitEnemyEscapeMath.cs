using UnityEngine;

/// <summary>Детерминированная база выбора направления бегства без запросов к NavMesh.</summary>
public static class UnitEnemyEscapeMath
{
	public static Vector3 ResolveDestination(
		Vector3 _origin,
		bool _hasThreat,
		Vector3 _threatPosition,
		Vector3 _fallbackForward,
		float _distance)
	{
		Vector3 direction;
		if (_hasThreat)
		{
			direction = _origin - _threatPosition;
			direction.y = 0f;
		}
		else
		{
			direction = -_fallbackForward;
			direction.y = 0f;
		}

		if (direction.sqrMagnitude < 0.0001f)
		{
			direction = -_fallbackForward;
			direction.y = 0f;
		}

		if (direction.sqrMagnitude < 0.0001f)
			direction = Vector3.back;

		return _origin + direction.normalized * Mathf.Max(1f, _distance);
	}
}
