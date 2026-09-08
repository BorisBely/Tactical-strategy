using UnityEngine;

/// <summary>
/// Единая точка камеры, дистанции и порогов для визуального LOD.
/// Декор юнита, holster, модули оружия и combat VFX спрашивают отсюда, а не у Camera.main напрямую.
/// </summary>
public static class VisualLod
{
	#region Private Fields
	private static Camera s_CachedCamera;
	private static VisualLodPolicy s_Policy;
	#endregion

	#region Public Properties
	public static VisualLodPolicy ActivePolicy => s_Policy;
	#endregion

	#region Public Methods
	public static Camera ResolveActiveCamera()
	{
		if (s_CachedCamera != null && s_CachedCamera.isActiveAndEnabled)
			return s_CachedCamera;

		s_CachedCamera = Camera.main;
		if (s_CachedCamera != null && s_CachedCamera.isActiveAndEnabled)
			return s_CachedCamera;

		Camera[] cameras = Camera.allCameras;
		for (int i = 0; i < cameras.Length; i++)
		{
			Camera camera = cameras[i];
			if (camera != null && camera.isActiveAndEnabled)
			{
				s_CachedCamera = camera;
				return s_CachedCamera;
			}
		}

		s_CachedCamera = null;
		return null;
	}

	public static bool TryGetViewerPosition(out Vector3 _position)
	{
		Camera camera = ResolveActiveCamera();
		if (camera != null)
		{
			_position = camera.transform.position;
			return true;
		}

		AudioListener listener = Object.FindAnyObjectByType<AudioListener>();
		if (listener != null)
		{
			_position = listener.transform.position;
			return true;
		}

		_position = Vector3.zero;
		return false;
	}

	public static bool TryGetViewerDistance(Vector3 _worldPosition, out float _distanceMeters)
	{
		_distanceMeters = 0f;
		if (!TryGetViewerPosition(out Vector3 viewerPosition))
			return false;

		_distanceMeters = Vector3.Distance(_worldPosition, viewerPosition);
		return true;
	}

	public static bool IsWithin(Vector3 _worldPosition, float _maxDistanceMeters)
	{
		if (_maxDistanceMeters <= 0f)
			return false;

		if (!TryGetViewerPosition(out Vector3 viewerPosition))
			return false;

		return (_worldPosition - viewerPosition).sqrMagnitude <= _maxDistanceMeters * _maxDistanceMeters;
	}

	public static void InvalidateCameraCache()
	{
		s_CachedCamera = null;
	}

	public static void RegisterPolicy(VisualLodPolicy _policy)
	{
		if (_policy != null)
			s_Policy = _policy;
	}

	public static void NotifyUnit(Component _host)
	{
		if (_host == null)
			return;

		if (!_host.TryGetComponent(out UnitVisualLod lod))
			lod = _host.GetComponentInParent<UnitVisualLod>();
		lod?.ApplyNow();
	}

	public static float CombatMuzzleFlashMaxMeters(WeaponVfxProfile _profile)
	{
		return ResolveCombatMax(
			s_Policy != null ? s_Policy.MuzzleFlashMaxMeters : 0f,
			_profile != null ? _profile.MuzzleFlashMaxDistanceMeters : 0f,
			VisualLodPolicy.DefaultMuzzleFlashMaxMeters);
	}

	public static float CombatImpactFxMaxMeters(WeaponVfxProfile _profile)
	{
		return ResolveCombatMax(
			s_Policy != null ? s_Policy.ImpactFxMaxMeters : 0f,
			_profile != null ? _profile.ImpactFxMaxDistanceMeters : 0f,
			VisualLodPolicy.DefaultImpactFxMaxMeters);
	}

	public static float CombatBulletFlightMaxMeters(WeaponVfxProfile _profile)
	{
		return ResolveCombatMax(
			s_Policy != null ? s_Policy.BulletFlightMaxMeters : 0f,
			_profile != null ? _profile.BulletFlightMaxDistanceMeters : 0f,
			VisualLodPolicy.DefaultBulletFlightMaxMeters);
	}

	public static float CombatDecalMaxMeters(WeaponVfxProfile _profile)
	{
		return ResolveCombatMax(
			s_Policy != null ? s_Policy.DecalMaxMeters : 0f,
			_profile != null ? _profile.DecalMaxDistanceMeters : 0f,
			VisualLodPolicy.DefaultDecalMaxMeters);
	}

	public static float CombatHybridPhysicalShellMaxMeters(WeaponVfxProfile _profile)
	{
		return ResolveCombatMax(
			s_Policy != null ? s_Policy.HybridPhysicalShellMaxMeters : 0f,
			_profile != null ? _profile.HybridPhysicalShellDistanceMeters : 0f,
			VisualLodPolicy.DefaultHybridPhysicalShellMaxMeters);
	}

	public static float CombatEffectNearQualityMeters(WeaponVfxProfile _profile)
	{
		return ResolveCombatMax(
			s_Policy != null ? s_Policy.EffectNearQualityMeters : 0f,
			_profile != null ? _profile.EffectNearQualityDistanceMeters : 0f,
			VisualLodPolicy.DefaultEffectNearQualityMeters);
	}

	public static float CombatEffectMidQualityMeters(WeaponVfxProfile _profile)
	{
		return ResolveCombatMax(
			s_Policy != null ? s_Policy.EffectMidQualityMeters : 0f,
			_profile != null ? _profile.EffectMidQualityDistanceMeters : 0f,
			VisualLodPolicy.DefaultEffectMidQualityMeters);
	}
	#endregion

	#region Private Methods
	private static float ResolveCombatMax(float _policyMeters, float _profileMeters, float _fallback)
	{
		if (s_Policy != null && _policyMeters > 0f)
			return _policyMeters;
		if (_profileMeters > 0f)
			return _profileMeters;
		return _fallback;
	}
	#endregion
}
