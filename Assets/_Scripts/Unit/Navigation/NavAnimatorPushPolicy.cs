/// <summary>
/// PERF-FIX.1.1: decides whether NavDriver should commit animator locomotion parameters.
/// </summary>
public static class NavAnimatorPushPolicy
{
	#region Nested Types
	public struct State
	{
		public int LastFingerprint;
		public bool HasCommitted;
	}

	public struct Output
	{
		public int Fingerprint;
	}

	public struct Config
	{
		public float QuantizeStep;

		public static Config Default => new Config
		{
			QuantizeStep = 0.002f
		};
	}
	#endregion

	#region Public Methods
	public static int BuildFingerprint(
		float _navSpeed,
		float _navStrafe,
		float _navForward,
		int _locomotionTier,
		bool _stanceBlocked,
		float _playbackSpeed,
		in Config _config)
	{
		float step = _config.QuantizeStep > 0.0001f ? _config.QuantizeStep : 0.002f;
		unchecked
		{
			int h = 17;
			h = h * 31 + Quantize(_navSpeed, step);
			h = h * 31 + Quantize(_navStrafe, step);
			h = h * 31 + Quantize(_navForward, step);
			h = h * 31 + _locomotionTier;
			h = h * 31 + (_stanceBlocked ? 1 : 0);
			h = h * 31 + Quantize(_playbackSpeed, step);
			return h;
		}
	}

	public static bool ShouldCommit(
		in State _state,
		in Output _output,
		bool _forceCommit,
		bool _bypassGate)
	{
		if (_bypassGate)
			return true;

		if (_forceCommit)
			return true;

		if (!_state.HasCommitted)
			return true;

		return _output.Fingerprint != _state.LastFingerprint;
	}

	public static State RecordCommit(int _fingerprint)
	{
		return new State
		{
			HasCommitted = true,
			LastFingerprint = _fingerprint
		};
	}

	public static int Quantize(float _value, float _step)
	{
		return UnityEngine.Mathf.RoundToInt(_value / _step);
	}
	#endregion
}
