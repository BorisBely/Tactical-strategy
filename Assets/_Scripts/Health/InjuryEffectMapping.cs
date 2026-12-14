using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Статическое соответствие definition → ключи дебафов UI.
/// Массивы ключей создаются один раз на definition и переиспользуются.
/// </summary>
public static class InjuryEffectMapping
{
	#region Constants
	private const string c_AimPenalty = "health.debuff.aim_penalty";
	private const string c_ReloadSlow = "health.debuff.reload_slow";
	private const string c_NoSprint = "health.debuff.no_sprint";
	private const string c_MovementSlow = "health.debuff.movement_slow";
	private const string c_OxygenLoss = "health.debuff.oxygen_loss";
	private const string c_NoLongRun = "health.debuff.no_long_run";
	#endregion

	#region Private Fields
	private static readonly Dictionary<InjuryDefinition, string[]> s_Cache =
		new Dictionary<InjuryDefinition, string[]>();
	#endregion

	#region Public Methods
	public static string[] GetDebuffKeys(InjuryDefinition _definition)
	{
		if (_definition == null)
			return System.Array.Empty<string>();

		if (s_Cache.TryGetValue(_definition, out string[] cached))
			return cached;

		var keys = new List<string>(4);
		bool aimPenalty = _definition.AimTimeMultiplier > 1.0001f ||
		                  _definition.DispersionMultiplier > 1.0001f ||
		                  _definition.RecoilAddedMultiplier > 1.0001f ||
		                  _definition.RecoilRecoveryMultiplier < 0.9999f ||
		                  _definition.HeavyPain;
		if (aimPenalty)
			keys.Add(c_AimPenalty);
		if (_definition.NoSprint)
			keys.Add(c_NoSprint);
		if (_definition.MovementSpeedMultiplier < 0.9999f)
			keys.Add(c_MovementSlow);
		if (_definition.StaminaCapacityMultiplier < 0.9999f ||
		    _definition.StaminaDrainMultiplier > 1.0001f ||
		    _definition.StaminaRecoveryMultiplier < 0.9999f)
		{
			keys.Add(c_OxygenLoss);
			keys.Add(c_NoLongRun);
		}

		string[] result = keys.Count > 0 ? keys.ToArray() : System.Array.Empty<string>();
		s_Cache[_definition] = result;
		return result;
	}
	#endregion
}
