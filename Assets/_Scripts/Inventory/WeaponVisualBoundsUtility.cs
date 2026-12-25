using UnityEngine;

/// <summary>
/// Локальные габариты видимой геометрии модели и подгонка под них коллайдера.
/// Визуал является источником истины: меши, пивоты и позы не изменяются.
/// </summary>
public static class WeaponVisualBoundsUtility
{
	#region Constants
	public const float DefaultColliderPadding = 0.01f;
	private const float c_MinColliderSize = 0.02f;
	#endregion

	#region Public Methods
	/// <summary>
	/// Объединяет <see cref="Renderer.localBounds"/> активных видимых мешей в пространстве <paramref name="_root"/>.
	/// </summary>
	public static bool TryGetVisibleLocalBounds(GameObject _root, out Bounds _bounds)
	{
		_bounds = default;
		if (_root == null)
			return false;

		Transform rootTransform = _root.transform;
		Renderer[] renderers = _root.GetComponentsInChildren<Renderer>(true);
		Vector3 min = Vector3.positiveInfinity;
		Vector3 max = Vector3.negativeInfinity;
		bool hasBounds = false;

		for (int i = 0; i < renderers.Length; i++)
		{
			Renderer renderer = renderers[i];
			if (!IsVisibleGeometryRenderer(renderer))
				continue;

			Bounds local = renderer.localBounds;
			Vector3 center = local.center;
			Vector3 extents = local.extents;
			Matrix4x4 localToRoot = rootTransform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;

			for (int corner = 0; corner < 8; corner++)
			{
				Vector3 point = center + new Vector3(
					(corner & 1) == 0 ? -extents.x : extents.x,
					(corner & 2) == 0 ? -extents.y : extents.y,
					(corner & 4) == 0 ? -extents.z : extents.z);
				Vector3 localPoint = localToRoot.MultiplyPoint3x4(point);
				min = Vector3.Min(min, localPoint);
				max = Vector3.Max(max, localPoint);
				hasBounds = true;
			}
		}

		if (!hasBounds)
			return false;

		_bounds = new Bounds((min + max) * 0.5f, max - min);
		return true;
	}

	/// <summary>
	/// Итоговый локальный объём коллайдера: габариты визуала плюс padding и минимальный размер по осям.
	/// </summary>
	public static Bounds BuildColliderBounds(Bounds _visualLocalBounds, float _padding = DefaultColliderPadding)
	{
		float padding = Mathf.Max(0f, _padding);
		Vector3 size = _visualLocalBounds.size + Vector3.one * (padding * 2f);
		size = new Vector3(
			Mathf.Max(c_MinColliderSize, size.x),
			Mathf.Max(c_MinColliderSize, size.y),
			Mathf.Max(c_MinColliderSize, size.z));
		return new Bounds(_visualLocalBounds.center, size);
	}

	/// <summary>
	/// Проверяет, что корневой BoxCollider уже совпадает с видимыми габаритами, а другие коллайдеры отключены.
	/// </summary>
	public static bool IsColliderFitted(GameObject _root, float _padding = DefaultColliderPadding)
	{
		if (!TryGetVisibleLocalBounds(_root, out Bounds bounds))
			return false;

		BoxCollider box = _root.GetComponent<BoxCollider>();
		if (box == null || !box.enabled || box.isTrigger)
			return false;

		Bounds expected = BuildColliderBounds(bounds, _padding);
		if ((box.center - expected.center).sqrMagnitude > 1e-8f ||
		    (box.size - expected.size).sqrMagnitude > 1e-8f)
			return false;

		Collider[] colliders = _root.GetComponentsInChildren<Collider>(true);
		for (int i = 0; i < colliders.Length; i++)
		{
			Collider collider = colliders[i];
			if (collider != null && collider != box && collider.enabled)
				return false;
		}

		return true;
	}

	/// <summary>
	/// Подгоняет единственный корневой <see cref="BoxCollider"/> под видимые меши в локальном пространстве корня.
	/// </summary>
	public static bool FitBoxCollider(GameObject _root, float _padding = DefaultColliderPadding)
	{
		if (!TryGetVisibleLocalBounds(_root, out Bounds bounds))
			return false;

		Bounds colliderBounds = BuildColliderBounds(bounds, _padding);
		if (!_root.TryGetComponent(out BoxCollider box))
			box = _root.AddComponent<BoxCollider>();

		box.center = colliderBounds.center;
		box.size = colliderBounds.size;
		box.isTrigger = false;
		box.enabled = true;
		DisableOtherColliders(_root, box);
		return true;
	}
	#endregion

	#region Private Methods
	private static bool IsVisibleGeometryRenderer(Renderer _renderer)
	{
		if (_renderer == null || !_renderer.enabled || !_renderer.gameObject.activeInHierarchy)
			return false;

		return _renderer is MeshRenderer || _renderer is SkinnedMeshRenderer;
	}

	private static void DisableOtherColliders(GameObject _root, BoxCollider _keep)
	{
		Collider[] colliders = _root.GetComponentsInChildren<Collider>(true);
		for (int i = 0; i < colliders.Length; i++)
		{
			Collider collider = colliders[i];
			if (collider != null && collider != _keep)
				collider.enabled = false;
		}
	}
	#endregion
}
