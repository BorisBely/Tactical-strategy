/// <summary>
/// R-14NAV.2 destination generation. Bumped on MOVE_REQUEST, not on dest jitter.
/// </summary>
public sealed class TacticalDestinationToken
{
	#region Private Fields
	private int m_Version;
	private int m_AcquiredVersion;
	#endregion

	#region Public Properties
	public int Version => m_Version;

	public int AcquiredVersion => m_AcquiredVersion;

	public bool HasAcquire => m_AcquiredVersion > 0;
	#endregion

	#region Public Methods
	public int Bump()
	{
		m_Version++;
		return m_Version;
	}

	public bool HasAcquireFor(int _version)
	{
		return _version > 0 && m_AcquiredVersion == _version;
	}

	public bool ConfirmAcquire(int _version)
	{
		if (_version <= 0 || _version != m_Version)
			return false;
		if (m_AcquiredVersion == _version)
			return false;
		m_AcquiredVersion = _version;
		return true;
	}
	#endregion
}
