/// <summary>
/// Tri-state result of a <see cref="VisionRayBudget"/> take.
/// <see cref="Exhausted"/> is NOT a visibility verdict: the pair was not
/// tested and must be deferred (retried on a later scan) without writing a
/// negative entry into <see cref="VisionLosCache"/>.
/// </summary>
public enum VisionRayTake
{
	Taken = 0,
	Exhausted = 1
}
