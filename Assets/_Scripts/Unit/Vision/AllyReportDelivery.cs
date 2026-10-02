/// <summary>
/// Redundant-delivery gate for ally contact reports (docs §7 #3). A report
/// is processed only when it can add knowledge: first sighting, unobserved
/// contact, uncommitted identity, or a conflicting identity claim. Reports
/// about targets the listener already observes with committed matching
/// knowledge are pure overhead (full shared pipeline + selection wakeup for
/// zero information) and are skipped. Group detection is preserved: anything
/// unknown or lost always flows. Pure math, EditMode-tested.
/// </summary>
public static class AllyReportDelivery
{
	public static bool ShouldDeliver(
		bool _hasContact,
		bool _observed,
		PerceivedIdentity _committedIdentity,
		PerceivedIdentity _reportedIdentity)
	{
		if (!_hasContact)
			return true;
		if (!_observed)
			return true;
		if (_committedIdentity == PerceivedIdentity.Unknown)
			return true;
		if (_reportedIdentity == PerceivedIdentity.Unknown)
			return false;
		return _reportedIdentity != _committedIdentity;
	}
}
