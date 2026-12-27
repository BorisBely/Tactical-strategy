using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Validates a slot stance point before it is shown. Runtime uses NavMesh + body clearance;
/// EditMode tests inject a deterministic validator.
/// </summary>
public interface ICoverSlotValidator
{
	bool TryValidate(Vector3 _position, out Vector3 _snapped);
}

/// <summary>
/// Optional side-level validation: rejects slots whose open side is pressed against a wall or
/// another blocker (so a cover cannot offer useful-looking slots facing a dead pocket).
/// </summary>
public interface ICoverSlotOpenApproachValidator
{
	bool TryValidateOpenApproach(Vector3 _position, Vector3 _outwardNormal);
}

/// <summary>
/// Accepts every point unchanged. Used by geometry-only tests and the editor inspector.
/// </summary>
public sealed class NullCoverSlotValidator : ICoverSlotValidator
{
	public static readonly NullCoverSlotValidator Instance = new NullCoverSlotValidator();

	public bool TryValidate(Vector3 _position, out Vector3 _snapped)
	{
		_snapped = _position;
		return true;
	}
}

/// <summary>
/// Runtime validator: the stance must be on the baked NavMesh and the unit capsule must be clear
/// of cover geometry (Default/Obstacle/Vehicle layers; ground and units are excluded).
/// </summary>
public sealed class PhysicsCoverSlotValidator : ICoverSlotValidator, ICoverSlotOpenApproachValidator
{
	private const int c_CoverMask = (1 << 0) | (1 << 9) | (1 << 11);
	private const float c_CapsuleBottom = 0.30f;
	private const float c_CapsuleTop = 1.50f;

	public bool TryValidateOpenApproach(Vector3 _position, Vector3 _outwardNormal)
	{
		Vector3 normal = _outwardNormal;
		normal.y = 0f;
		if (normal.sqrMagnitude < 0.0001f)
			return true;
		normal.Normalize();
		float probeTravel = CoverSlotSpec.OpenApproachDepth - CoverSlotSpec.Standoff - CoverSlotSpec.CapsuleRadius;
		Vector3 bottom = _position + Vector3.up * c_CapsuleBottom;
		Vector3 top = _position + Vector3.up * c_CapsuleTop;
		if (Physics.CheckCapsule(bottom, top, CoverSlotSpec.CapsuleRadius, c_CoverMask, QueryTriggerInteraction.Ignore))
			return false;
		if (probeTravel <= 0f)
			return true;
		return !Physics.CapsuleCast(bottom, top, CoverSlotSpec.CapsuleRadius, normal, out _, probeTravel, c_CoverMask,
			QueryTriggerInteraction.Ignore);
	}

	public bool TryValidate(Vector3 _position, out Vector3 _snapped)
	{
		_snapped = _position;
		if (!NavMesh.SamplePosition(_position, out NavMeshHit hit, CoverSlotSpec.MaxSnapDistance, NavMesh.AllAreas))
			return false;

		float dx = hit.position.x - _position.x;
		float dz = hit.position.z - _position.z;
		if (dx * dx + dz * dz > CoverSlotSpec.MaxSnapDistance * CoverSlotSpec.MaxSnapDistance)
			return false;

		Vector3 planar = new Vector3(hit.position.x, _position.y, hit.position.z);
		Vector3 bottom = planar + Vector3.up * c_CapsuleBottom;
		Vector3 top = planar + Vector3.up * c_CapsuleTop;
		if (Physics.CheckCapsule(bottom, top, CoverSlotSpec.CapsuleRadius, c_CoverMask, QueryTriggerInteraction.Ignore))
			return false;

		_snapped = planar;
		return true;
	}
}
