/// <summary>
/// PERF-FIX.0.3: decides whether <see cref="UnitPerception.ApplyVisionFrame"/> should run.
/// Dedupe only — no temporal throttle.
/// </summary>
public static class VisionFrameApplyPolicy
{
	#region Nested Types
	public struct State
	{
		public int LastFingerprint;
		public bool HasApplied;
	}
	#endregion

	#region Public Methods
	public static bool ShouldApply(in State _state, int _incomingFingerprint, bool _forceApply, bool _bypassCache)
	{
		if (_bypassCache)
			return true;

		if (_forceApply)
			return true;

		if (!_state.HasApplied)
			return true;

		return _incomingFingerprint != _state.LastFingerprint;
	}

	public static State RecordApply(int _incomingFingerprint)
	{
		return new State
		{
			HasApplied = true,
			LastFingerprint = _incomingFingerprint
		};
	}
	#endregion
}
