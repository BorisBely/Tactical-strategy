/// <summary>PERF-ARCH.2.7: cheap dirty flags for facing/animator work scheduling.</summary>
public sealed class NavDriverPresentationDirty
{
	public bool FacingDirty { get; private set; }
	public bool AnimatorDirty { get; private set; }

	public void MarkFacing() => FacingDirty = true;
	public void MarkAnimator() => AnimatorDirty = true;
	public void MarkAll()
	{
		FacingDirty = true;
		AnimatorDirty = true;
	}

	public void ClearFacing() => FacingDirty = false;
	public void ClearAnimator() => AnimatorDirty = false;

	public void OnDestinationChanged() => MarkAll();
	public void OnMoveTierChanged() => MarkAnimator();
	public void OnStanceChanged() => MarkAll();
	public void OnFacingChanged() => MarkAll();
	public void OnMovementStateChanged() => MarkAll();
	public void OnArrivalChanged() => MarkAnimator();
}
