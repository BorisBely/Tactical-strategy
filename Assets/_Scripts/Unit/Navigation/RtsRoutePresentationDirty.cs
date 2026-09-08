/// <summary>
/// PERF-ARCH.2.8: change-driven RTS presentation dirty flags.
/// </summary>
public sealed class RtsRoutePresentationDirty
{
	#region Public Properties
	public bool PathLineDirty { get; private set; }
	public bool FacingArrowsDirty { get; private set; }
	#endregion

	#region Public Methods
	public void MarkPathLine() => PathLineDirty = true;

	public void MarkFacingArrows() => FacingArrowsDirty = true;

	public void OnRouteChanged()
	{
		PathLineDirty = true;
		FacingArrowsDirty = true;
	}

	public void OnWaypointChanged() => PathLineDirty = true;

	public void OnSelectionChanged() => FacingArrowsDirty = true;

	public bool ConsumePathLineDirty()
	{
		if (!PathLineDirty)
			return false;
		PathLineDirty = false;
		return true;
	}

	public bool ConsumeFacingArrowsDirty()
	{
		if (!FacingArrowsDirty)
			return false;
		FacingArrowsDirty = false;
		return true;
	}

	public void ResetForTests()
	{
		PathLineDirty = false;
		FacingArrowsDirty = false;
	}
	#endregion
}
