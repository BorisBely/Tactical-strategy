/// <summary>
/// ARCH.2.9.2: read-only perception view for AI decision. Does not rebuild Detection or raise perception events.
/// </summary>
public interface IAISituationReader
{
	AIPerceptionFrame Read();
}
