using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Общие хелперы направления строя. Геометрия слотов живёт в <see cref="GroupFormationLayout"/>.
/// </summary>
public static class FormationLayoutUtility
{
	public readonly struct FormationBuildResult
	{
		public FormationBuildResult(List<Vector3> _offsets, List<float> _facingAngles)
		{
			Offsets = _offsets;
			FacingAngles = _facingAngles;
		}

		public List<Vector3> Offsets { get; }
		public List<float> FacingAngles { get; }
	}

	public static Vector3 ResolveFormationForward(
		IReadOnlyList<RtsUnitMember> _units,
		Vector3 _centerPoint,
		Vector3? _overrideForward = null)
	{
		if (_overrideForward.HasValue)
		{
			Vector3 fwd = _overrideForward.Value;
			fwd.y = 0f;
			if (fwd.sqrMagnitude > 0.0001f)
				return fwd.normalized;
		}

		Vector3 avg = Vector3.zero;
		int count = 0;
		for (int i = 0; i < _units.Count; i++)
		{
			if (_units[i] == null)
				continue;
			avg += _units[i].transform.position;
			count++;
		}

		if (count == 0)
			return Vector3.forward;

		avg /= count;
		Vector3 toTarget = _centerPoint - avg;
		toTarget.y = 0f;
		return toTarget.sqrMagnitude > 0.01f ? toTarget.normalized : Vector3.forward;
	}

	public static float ResolveFormationForwardYawDegrees(Vector3 _formationForward)
	{
		Vector3 forward = _formationForward;
		forward.y = 0f;
		if (forward.sqrMagnitude < 0.0001f)
			return 0f;

		return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
	}
}
