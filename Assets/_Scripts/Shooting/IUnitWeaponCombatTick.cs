/// <summary>PERF-ARCH.2.5: weapon processors tick only while active on <see cref="UnitWeaponCombatTickScheduler"/>.</summary>
public interface IUnitWeaponCombatTick
{
	void RunWeaponCombatTick(float _deltaTime);
}
