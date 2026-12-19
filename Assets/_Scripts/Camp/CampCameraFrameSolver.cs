using UnityEngine;

public struct CampCameraFrame
{
	public Vector3 Pivot;
	public float Yaw;
	public float Pitch;
	public float Distance;
}

public static class CampCameraFrameSolver
{
	public const float FreeViewportLeft = 0.74f;
	public const float TargetViewportX = 0.86f;
	public const float TargetViewportY = 0.5f;
	public const float FitMarginX = 0.02f;
	public const float FitMarginY = 0.04f;
	public const float DefaultYawDegrees = 180f;
	public const float DefaultPitchDegrees = 28f;
	public const float MinDistance = 1.5f;
	public const float MaxDistance = 600f;
	public const float UnitAnchorHeight = 1.45f;
	public const float PadAnchorHeight = 0.8f;

	public static Rect FreeFitRect => Rect.MinMaxRect(
		FreeViewportLeft + FitMarginX,
		FitMarginY,
		1f - FitMarginX,
		1f - FitMarginY);

	public static Bounds ResolvePadReservedBounds(CampSquadPadMarker _pad)
	{
		if (_pad == null)
			return new Bounds(Vector3.zero, new Vector3(9f, 2.4f, 10f));

		bool hasBounds = false;
		Bounds bounds = default;
		int slotCount = _pad.UnitSlotCount;
		for (int i = 0; i < slotCount; i++)
		{
			if (!_pad.TryGetUnitSlot(i, out Transform slot) || slot == null)
				continue;

			Vector3 position = slot.position;
			Encapsulate(ref bounds, ref hasBounds, position + new Vector3(-0.5f, 0f, -0.5f));
			Encapsulate(ref bounds, ref hasBounds, position + new Vector3(0.5f, 1.9f, 0.5f));
		}

		if (_pad.VehicleSlot != null)
		{
			Vector3 vehicle = _pad.VehicleSlot.position;
			Encapsulate(ref bounds, ref hasBounds, vehicle + new Vector3(-3.1f, 0f, -3.1f));
			Encapsulate(ref bounds, ref hasBounds, vehicle + new Vector3(3.1f, 2.4f, 3.1f));
		}

		if (!hasBounds)
		{
			Vector3 center = _pad.transform.position;
			bounds = new Bounds(center + Vector3.up * 0.9f, new Vector3(9f, 2.4f, 10f));
		}

		return bounds;
	}

	public static Bounds ResolveParkingBounds(Vector3 _markerPosition)
	{
		return new Bounds(
			_markerPosition + Vector3.up * 0.9f,
			new Vector3(5.4f, 1.8f, 5.4f));
	}

	public static Bounds ResolveUnitBounds(GameObject _unitRoot, Vector3 _fallbackPosition)
	{
		if (_unitRoot == null)
			return new Bounds(_fallbackPosition + Vector3.up, new Vector3(1.1f, 2f, 1.1f));

		Renderer[] renderers = _unitRoot.GetComponentsInChildren<Renderer>(true);
		bool hasBounds = false;
		Bounds bounds = default;
		for (int i = 0; i < renderers.Length; i++)
		{
			Renderer renderer = renderers[i];
			if (renderer == null || !renderer.enabled)
				continue;

			if (!hasBounds)
			{
				bounds = renderer.bounds;
				hasBounds = true;
			}
			else
			{
				bounds.Encapsulate(renderer.bounds);
			}
		}

		if (!hasBounds)
		{
			Vector3 anchor = _fallbackPosition + Vector3.up * UnitAnchorHeight;
			bounds = new Bounds(anchor, new Vector3(1.1f, 2f, 1.1f));
		}

		return bounds;
	}

	public static float ComputeFitDistance(
		float _fovDegrees,
		float _aspect,
		Vector3 _pivot,
		float _yaw,
		float _pitch,
		Bounds _bounds,
		float _minDistance = MinDistance,
		float _maxDistance = MaxDistance)
	{
		float minDistance = Mathf.Max(0.1f, _minDistance);
		float maxDistance = Mathf.Max(minDistance, _maxDistance);
		float low = minDistance;
		float high = maxDistance;
		if (!FitsInFreeRect(high, _fovDegrees, _aspect, _pivot, _yaw, _pitch, _bounds))
			return maxDistance;

		for (int i = 0; i < 28; i++)
		{
			float mid = (low + high) * 0.5f;
			if (FitsInFreeRect(mid, _fovDegrees, _aspect, _pivot, _yaw, _pitch, _bounds))
				high = mid;
			else
				low = mid;
		}

		return high;
	}

	public static void ComposePose(
		Vector3 _pivot,
		float _yaw,
		float _pitch,
		float _distance,
		float _fovDegrees,
		float _aspect,
		out Vector3 _position,
		out Quaternion _rotation)
	{
		float distance = Mathf.Max(0.05f, _distance);
		Quaternion lookRotation = Quaternion.Euler(_pitch, _yaw, 0f);
		Vector3 forward = lookRotation * Vector3.forward;
		_position = _pivot - forward * distance;

		float tanHalfVertical = Mathf.Tan(Mathf.Clamp(_fovDegrees, 1f, 179f) * 0.5f * Mathf.Deg2Rad);
		float tanHalfHorizontal = tanHalfVertical * Mathf.Max(0.05f, _aspect);
		float sx = (TargetViewportX - 0.5f) * 2f;
		float sy = (TargetViewportY - 0.5f) * 2f;

		_rotation = Quaternion.LookRotation((_pivot - _position).normalized, Vector3.up);
		Vector3 lookPoint = _pivot;
		for (int i = 0; i < 20; i++)
		{
			Vector3 lookDirection = lookPoint - _position;
			if (lookDirection.sqrMagnitude < 0.0001f)
				break;

			_rotation = Quaternion.LookRotation(lookDirection.normalized, Vector3.up);
			Vector3 local = Quaternion.Inverse(_rotation) * (_pivot - _position);
			if (local.z <= 0.01f)
				break;

			float desiredX = local.z * sx * tanHalfHorizontal;
			float desiredY = local.z * sy * tanHalfVertical;
			float errorX = desiredX - local.x;
			float errorY = desiredY - local.y;
			if (Mathf.Abs(errorX) < 0.00002f && Mathf.Abs(errorY) < 0.00002f)
				break;

			Vector3 cameraRight = _rotation * Vector3.right;
			Vector3 cameraUp = _rotation * Vector3.up;
			lookPoint -= (cameraRight * errorX + cameraUp * errorY) * 0.75f;
		}
	}

	public static bool FitsInFreeRect(
		float _distance,
		float _fovDegrees,
		float _aspect,
		Vector3 _pivot,
		float _yaw,
		float _pitch,
		Bounds _bounds)
	{
		ComposePose(_pivot, _yaw, _pitch, _distance, _fovDegrees, _aspect, out Vector3 position, out Quaternion rotation);
		Rect rect = FreeFitRect;
		Vector3 min = _bounds.min;
		Vector3 max = _bounds.max;
		for (int cornerIndex = 0; cornerIndex < 8; cornerIndex++)
		{
			Vector3 corner = new Vector3(
				(cornerIndex & 1) == 0 ? min.x : max.x,
				(cornerIndex & 2) == 0 ? min.y : max.y,
				(cornerIndex & 4) == 0 ? min.z : max.z);
			if (!TryProjectViewport(corner, position, rotation, _fovDegrees, _aspect, out float x, out float y))
				return false;
			if (x < rect.xMin || x > rect.xMax || y < rect.yMin || y > rect.yMax)
				return false;
		}

		return true;
	}

	public static float ResolveYawFromDirection(Vector3 _forward)
	{
		if (_forward.sqrMagnitude < 0.0001f)
			return DefaultYawDegrees;
		return Mathf.Atan2(_forward.x, _forward.z) * Mathf.Rad2Deg;
	}

	public static float ResolvePitchFromDirection(Vector3 _forward)
	{
		if (_forward.sqrMagnitude < 0.0001f)
			return DefaultPitchDegrees;
		Vector3 normalized = _forward.normalized;
		return Mathf.Asin(Mathf.Clamp(-normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
	}

	public static void DecomposeCameraRelativeToPivot(
		Vector3 _cameraPosition,
		Vector3 _pivot,
		out float _yaw,
		out float _pitch,
		out float _distance)
	{
		Vector3 offset = _cameraPosition - _pivot;
		_distance = Mathf.Max(0.05f, offset.magnitude);
		if (offset.sqrMagnitude < 0.0001f)
		{
			_yaw = DefaultYawDegrees;
			_pitch = DefaultPitchDegrees;
			return;
		}

		Vector3 forward = -offset / _distance;
		_yaw = ResolveYawFromDirection(forward);
		_pitch = ResolvePitchFromDirection(forward);
	}

	public static bool TryProjectViewport(
		Vector3 _worldPoint,
		Vector3 _cameraPosition,
		Quaternion _cameraRotation,
		float _fovDegrees,
		float _aspect,
		out float _x,
		out float _y)
	{
		Vector3 local = Quaternion.Inverse(_cameraRotation) * (_worldPoint - _cameraPosition);
		if (local.z <= 0.05f)
		{
			_x = -1f;
			_y = -1f;
			return false;
		}

		float tanHalfVertical = Mathf.Tan(Mathf.Clamp(_fovDegrees, 1f, 179f) * 0.5f * Mathf.Deg2Rad);
		float tanHalfHorizontal = tanHalfVertical * Mathf.Max(0.05f, _aspect);
		float ndcX = local.x / (local.z * tanHalfHorizontal);
		float ndcY = local.y / (local.z * tanHalfVertical);
		_x = ndcX * 0.5f + 0.5f;
		_y = ndcY * 0.5f + 0.5f;
		return true;
	}

	private static void Encapsulate(ref Bounds _bounds, ref bool _hasBounds, Vector3 _point)
	{
		if (!_hasBounds)
		{
			_bounds = new Bounds(_point, Vector3.zero);
			_hasBounds = true;
			return;
		}

		_bounds.Encapsulate(_point);
	}
}
