using UnityEngine;

/// <summary>ARCH.2.11.3–2.11.4: pure gates for animator/IK evaluation (not frozen nav policies).</summary>
public static class PresentationApplyPolicy
{
	public struct IkInput
	{
		public bool Force;
		public bool Alive;
		public bool IkActive;
		public bool Moving;
		public bool CombatRelevant;
		public PresentationLodBand Lod;
		public PresentationDirtyKind Dirty;
		public float SecondsSinceLastIk;
		public float SecondsSinceLastAim;
		public float IkIntervalSeconds;
		public float DistanceMeters;
	}

	public struct AnimatorInput
	{
		public bool Force;
		public int Fingerprint;
		public int LastCommittedFingerprint;
	}

	public static bool ShouldEvaluateIk(in IkInput _input)
	{
		if (!_input.Alive || !_input.IkActive)
			return false;
		if (_input.Force)
			return true;
		if (!PresentationLodPolicy.AllowsIk(_input.Lod, _input.DistanceMeters))
			return false;

		// Hand IK is a persistent constraint: SetIKPositionWeight/RotationWeight are per-frame.
		// Skipping an idle frame releases the hand back to animation, so only LOD/distance may gate it.
		// Dirty/interval throttling is valid for aim/detail overlays, not for held hand targets.
		return true;
	}

	public static bool ShouldEvaluateAim(in IkInput _input)
	{
		if (!_input.Alive || !_input.IkActive)
			return false;
		if (_input.Force)
			return true;
		if (!PresentationLodPolicy.AllowsAim(_input.Lod))
			return false;
		if ((_input.Dirty & (PresentationDirtyKind.Aim | PresentationDirtyKind.Weapon |
		                     PresentationDirtyKind.CombatPose | PresentationDirtyKind.Facing)) != 0)
			return true;
		// Aim has its own clock: hand IK runs every frame and must not starve a stationary torso.
		// Combat and idle units both need continuous target tracking; LOD alone controls the cadence.
		return _input.SecondsSinceLastAim >= PresentationLodPolicy.AimIntervalSeconds(_input.Lod);
	}

	public static bool ShouldWriteAnimator(in AnimatorInput _input)
	{
		if (_input.Force)
			return true;
		return _input.Fingerprint != _input.LastCommittedFingerprint;
	}

	public static int BuildStanceFingerprint(int _stance, float _stanceBlend) =>
		(_stance * 397) ^ Mathf.RoundToInt(_stanceBlend * 1000f);
}
