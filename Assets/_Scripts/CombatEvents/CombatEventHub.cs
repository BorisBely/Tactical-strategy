/// <summary>
/// #8 world combat bus. Publishes facts. Does not write perception, identity, or Fire.
/// Separate from <see cref="WorldSoundHub"/> (that fans out into <see cref="DetectionProcessor"/>).
/// </summary>
public static class CombatEventHub
{
	#region Public Properties
	public static int PublishCount { get; private set; }
	public static CombatEvent LastPublished { get; private set; }
	#endregion

	#region Public Methods
	public static void ResetForTests()
	{
		PublishCount = 0;
		LastPublished = default;
		TacticalUnderFireContract.Clear();
	}

	public static void Publish(CombatEvent _evt)
	{
		LastPublished = _evt;
		PublishCount++;
		ImmediateThreatCombatEventBridge.Handle(_evt);
		TacticalUnderFireContract.Handle(_evt);
	}
	#endregion
}
