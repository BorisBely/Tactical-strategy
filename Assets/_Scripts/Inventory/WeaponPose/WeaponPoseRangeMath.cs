/// <summary>
/// Single source of truth for the infantry HipFire / Aiming distance decision.
/// Used by the capability bake and the engagement pose policy so the borders cannot drift apart.
/// </summary>
public static class WeaponPoseRangeMath
{
	public const float DefaultPreferredMeters = 6f;
	public const float EmergencyHipFireMeters = 3f;
	public const float HysteresisBand = 0.15f;
	public const float DefaultAcquireSeconds = 0.15f;

	public static float ResolveEnterHipMeters(float _preferredMeters, float _accuracyCapMeters)
	{
		float preferred = _preferredMeters > 0.1f ? _preferredMeters : DefaultPreferredMeters;
		float accuracyCap = _accuracyCapMeters > 0f ? _accuracyCapMeters : preferred;
		return (float)System.Math.Max(
			EmergencyHipFireMeters,
			System.Math.Min(preferred, accuracyCap));
	}

	public static float ResolveExitHipMeters(float _enterHipMeters) =>
		_enterHipMeters * (1f + HysteresisBand);

	public static bool IsValidTransition(float _enterHipMeters)
	{
		return _enterHipMeters > 0f &&
		       !float.IsNaN(_enterHipMeters) &&
		       !float.IsInfinity(_enterHipMeters);
	}

	public static float Square(float _meters) => _meters * _meters;
}
