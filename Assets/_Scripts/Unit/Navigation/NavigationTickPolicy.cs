/// <summary>
/// PERF-FIX.1.0 / ARCH.2.6: decides whether <see cref="UnitClickToMove"/> should run its per-frame Update.
/// ClickToMove is an input adapter — locomotion execution lives in <see cref="UnitNavLocomotionDriver"/>.
/// Pure logic for EditMode tests.
/// </summary>
public static class NavigationTickPolicy
{
	#region Public Methods
	/// <param name="_hasPendingInputDefer">Deferred single-click commit or similar input-only pending work.</param>
	public static bool ShouldTickClickToMove(bool _canUseDirectInput, bool _hasPendingInputDefer, bool _bypassDualTickElimination)
	{
		if (_bypassDualTickElimination)
			return true;

		return _canUseDirectInput || _hasPendingInputDefer;
	}
	#endregion
}
