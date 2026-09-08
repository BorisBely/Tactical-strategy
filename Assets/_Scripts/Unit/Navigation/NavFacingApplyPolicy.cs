/// <summary>
/// PERF-FIX.1.1: decides whether <see cref="UnitNavLocomotionDriver"/> should run facing work.
/// </summary>
public static class NavFacingApplyPolicy
{
	#region Nested Types
	public struct State
	{
		public int LastFingerprint;
		public bool HasApplied;
	}

	public struct Input
	{
		public int Fingerprint;
		public float YawErrorDegrees;
	}

	public struct Config
	{
		public float MinYawErrorDegrees;

		public static Config Default => new Config
		{
			MinYawErrorDegrees = 0.35f
		};
	}
	#endregion

	#region Public Methods
	public static bool ShouldApply(
		in State _state,
		in Input _input,
		in Config _config,
		bool _forceApply,
		bool _bypassGate)
	{
		if (_bypassGate)
			return true;

		if (_forceApply)
			return true;

		if (!_state.HasApplied)
			return true;

		if (_input.Fingerprint != _state.LastFingerprint)
			return true;

		float minYaw = _config.MinYawErrorDegrees > 0f ? _config.MinYawErrorDegrees : 0.35f;
		return _input.YawErrorDegrees >= minYaw;
	}

	public static State RecordApply(int _fingerprint)
	{
		return new State
		{
			HasApplied = true,
			LastFingerprint = _fingerprint
		};
	}
	#endregion
}
