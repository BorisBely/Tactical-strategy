/// <summary>
/// PERF-ARCH.2.14: global sweep cadence gate (Time.time based).
/// </summary>
public sealed class RuntimeSchedulerCadence
{
	#region Private Fields
	private float m_NextDueTime;
	#endregion

	#region Public Methods
	public bool TryAdvance(float _now, float _intervalSeconds)
	{
		if (_now < m_NextDueTime)
			return false;

		m_NextDueTime = _now + _intervalSeconds;
		return true;
	}

	public void Reset() => m_NextDueTime = 0f;
	#endregion
}
