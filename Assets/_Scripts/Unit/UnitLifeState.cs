/// <summary>
/// Body life. Not a <see cref="UnitAIState"/>. Not CombatIntent.
/// Health and consciousness stay the source of truth.
/// </summary>
public enum UnitLifeState
{
	Alive = 0,
	Unconscious = 1,
	Dead = 2,
	Incapacitated = 3
}
