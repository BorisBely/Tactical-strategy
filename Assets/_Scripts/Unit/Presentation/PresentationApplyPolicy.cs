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
		public float IkIntervalSeconds;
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
		if (!PresentationLodPolicy.AllowsIk(_input.Lod))
			return false;
		if ((_input.Dirty & (PresentationDirtyKind.Ik | PresentationDirtyKind.Weapon |
		                     PresentationDirtyKind.CombatPose | PresentationDirtyKind.Aim |
		                     PresentationDirtyKind.Stance | PresentationDirtyKind.Lean)) != 0)
			return true;
		if (_input.CombatRelevant || _input.Moving)
			return _input.IkIntervalSeconds <= 0f ||
			       _input.SecondsSinceLastIk >= _input.IkIntervalSeconds;
		return false;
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
		if (_input.CombatRelevant)
			return _input.IkIntervalSeconds <= 0f ||
			       _input.SecondsSinceLastIk >= PresentationLodPolicy.AimIntervalSeconds(_input.Lod);
		if (_input.Moving)
			return _input.SecondsSinceLastIk >= PresentationLodPolicy.AimIntervalSeconds(_input.Lod);
		return false;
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
