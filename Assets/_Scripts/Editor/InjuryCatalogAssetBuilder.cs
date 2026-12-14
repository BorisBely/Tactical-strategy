#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Создаёт и пересобирает InjuryCatalog.asset из единого описания.
/// Данные каталога — runtime-источник; этот файл только авторский миграционный генератор.
/// </summary>
public static class InjuryCatalogAssetBuilder
{
	private const string c_AssetPath = "Assets/Resources/Health/InjuryCatalog.asset";

	[MenuItem("Polygone/Health/Rebuild Injury Catalog")]
	public static void Rebuild()
	{
		string directory = Path.GetDirectoryName(c_AssetPath);
		if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
			Directory.CreateDirectory(directory);

		if (AssetDatabase.LoadAssetAtPath<InjuryCatalog>(c_AssetPath) != null)
			AssetDatabase.DeleteAsset(c_AssetPath);

		InjuryCatalog catalog = ScriptableObject.CreateInstance<InjuryCatalog>();
		catalog.Injuries.AddRange(BuildDefinitions());
		catalog.RollGroups.AddRange(BuildRollGroups());
		AssetDatabase.CreateAsset(catalog, c_AssetPath);
		EditorUtility.SetDirty(catalog);
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();

		if (!catalog.Validate(out List<string> errors))
		{
			for (int i = 0; i < errors.Count; i++)
				Debug.LogError("[InjuryCatalogBuilder] " + errors[i], catalog);
		}
		else
		{
			Debug.Log($"[InjuryCatalogBuilder] Создан {c_AssetPath}: травм {catalog.Injuries.Count}, таблиц {catalog.RollGroups.Count}.");
		}
	}

	private static List<InjuryDefinition> BuildDefinitions()
	{
		return new List<InjuryDefinition>
		{
			Def("health.injury.head_wound", "health.condition.moderate_bleeding",
				"health.injury.head_wound.desc", All(BodyPartType.Head), 15, 0.22f, 0.042f,
				instant: true, serious: true, cost: 45, cycles: 6,
				heavyPain: true, aim: 1.20f, dispersion: 1.20f),
			Def("health.injury.concussion", "health.condition.internal",
				"health.injury.concussion.desc", All(BodyPartType.Head), 20, 0f, 0f,
				instant: true, serious: true, cost: 55, cycles: 5,
				heavyPain: true, noSprint: true, aim: 1.30f, dispersion: 1.25f),
			Def("health.injury.neck_bleeding", "health.condition.moderate_bleeding",
				"health.injury.neck_bleeding.desc", All(BodyPartType.Neck), 10, 0.75f, 0.145f,
				instant: true, serious: true, cost: 120, cycles: 6,
				heavyPain: true, aim: 1.15f, dispersion: 1.15f),
			Def("health.injury.lung_damage", "health.condition.internal",
				"health.injury.lung_damage.desc", All(BodyPartType.Chest), 20, 0.55f, 0.073f,
				instant: true, serious: true, cost: 85, cycles: 5,
				heavyPain: true, staminaCapacity: 0.70f, staminaDrain: 1.30f, staminaRecovery: 0.60f),
			Def("health.injury.chest_bleeding", "health.condition.moderate_bleeding",
				"health.injury.chest_bleeding.desc", All(BodyPartType.Chest), 30, 0.30f, 0.047f,
				cost: 65, cycles: 4),
			Def("health.injury.internal_bleeding", "health.condition.internal",
				"health.injury.internal_bleeding.desc", All(BodyPartType.Abdomen), 15, 0.40f, 0.054f,
				instant: true, serious: true, cost: 95, cycles: 6,
				heavyPain: true),
			Def("health.injury.left_arm_bleeding", "health.condition.moderate_bleeding",
				"health.injury.left_arm_bleeding.desc", All(BodyPartType.LeftArm), 40, 0.12f, 0.037f,
				cost: 35, cycles: 3,
				aim: 1.25f, dispersion: 1.25f, recoilAdded: 1.15f, recoilRecovery: 0.90f, reload: 1.25f),
			Def("health.injury.arm_bleeding", "health.condition.moderate_bleeding",
				"health.injury.arm_bleeding.desc", All(BodyPartType.RightArm), 40, 0.12f, 0.037f,
				cost: 35, cycles: 3,
				aim: 1.25f, dispersion: 1.25f, recoilAdded: 1.15f, recoilRecovery: 0.90f, reload: 1.25f),
			Def("health.injury.left_leg_bleeding", "health.condition.moderate_bleeding",
				"health.injury.left_leg_bleeding.desc", All(BodyPartType.LeftLeg), 35, 0.14f, 0.038f,
				cost: 40, cycles: 3, movement: 0.90f),
			Def("health.injury.right_leg_bleeding", "health.condition.moderate_bleeding",
				"health.injury.right_leg_bleeding.desc", All(BodyPartType.RightLeg), 35, 0.14f, 0.038f,
				cost: 40, cycles: 3, movement: 0.90f),
			Def("health.injury.leg_fracture", "health.condition.fracture",
				"health.injury.leg_fracture.desc", All(BodyPartType.LeftLeg), 30, 0f, 0f,
				cost: 70, cycles: 4, movement: 0.50f, noSprint: true),
			Def("health.injury.right_leg_fracture", "health.condition.fracture",
				"health.injury.right_leg_fracture.desc", All(BodyPartType.RightLeg), 30, 0f, 0f,
				cost: 70, cycles: 4, movement: 0.50f, noSprint: true),
			Def("health.injury.generic_wound", "health.condition.moderate_bleeding",
				"health.injury.generic_wound.desc", AllBodyParts(), 50, 0.10f, 0.037f,
				cost: 25, cycles: 3, movement: 0.90f),
			Def("health.injury.graze", "health.condition.graze",
				"health.injury.graze.desc", AllBodyParts(), 60, 0.06f, 0.015f,
				defaultSeverity: WoundSeverity.Graze, cost: 15, cycles: 3),

			Def("health.injury.vehicle_bruise", "health.condition.bruise",
				"health.injury.vehicle_bruise.desc", AllBodyParts(), 48, ComputeFallbackRate(48),
				ComputeLegacyStabilized(ComputeFallbackRate(48), 48), cost: 20, cycles: 3,
				aim: 1.10f, dispersion: 1.10f),
			Def("health.injury.vehicle_soft_tissue", "health.condition.bruise",
				"health.injury.vehicle_soft_tissue.desc", AllBodyParts(), 40, ComputeFallbackRate(40),
				ComputeLegacyStabilized(ComputeFallbackRate(40), 40), cost: 30, cycles: 3,
				movement: 0.90f),
			Def("health.injury.vehicle_limb_sprain", "health.condition.sprain",
				"health.injury.vehicle_limb_sprain.desc", Limbs(), 42, ComputeFallbackRate(42),
				ComputeLegacyStabilized(ComputeFallbackRate(42), 42), cost: 35, cycles: 3,
				movement: 0.75f, noSprint: true),
			Def("health.injury.vehicle_impact_trauma", "health.condition.internal",
				"health.injury.vehicle_impact_trauma.desc", AllBodyParts(), 10, ComputeFallbackRate(10),
				ComputeLegacyStabilized(ComputeFallbackRate(10), 10),
				instant: true, serious: true, cost: 75, cycles: 6,
				heavyPain: true, movement: 0.85f),
			Def("health.injury.vehicle_crush_chest", "health.condition.internal",
				"health.injury.vehicle_crush_chest.desc",
				All(BodyPartType.Chest, BodyPartType.Abdomen), 10, ComputeFallbackRate(10),
				ComputeLegacyStabilized(ComputeFallbackRate(10), 10),
				instant: true, serious: true, cost: 90, cycles: 6,
				heavyPain: true, staminaCapacity: 0.75f, staminaDrain: 1.20f, staminaRecovery: 0.65f),
			Def("health.injury.vehicle_polytrauma", "health.condition.internal",
				"health.injury.vehicle_polytrauma.desc", AllBodyParts(), 8, ComputeFallbackRate(8),
				ComputeLegacyStabilized(ComputeFallbackRate(8), 8),
				instant: true, serious: true, cost: 100, cycles: 6,
				heavyPain: true, movement: 0.80f,
				staminaCapacity: 0.70f, staminaDrain: 1.30f, staminaRecovery: 0.60f),

			Def("health.injury.blast_polytrauma", "health.condition.internal",
				"health.injury.blast_polytrauma.desc", AllBodyParts(), 5, 1.00f, 0.20f,
				instant: true, serious: true, cost: 130, cycles: 6,
				heavyPain: true, movement: 0.80f,
				staminaCapacity: 0.70f, staminaDrain: 1.30f, staminaRecovery: 0.60f),
			Def("health.injury.blast_lung", "health.condition.internal",
				"health.injury.blast_lung.desc", AllBodyParts(), 8, 0.80f, 0.16f,
				instant: true, serious: true, cost: 110, cycles: 5,
				heavyPain: true,
				staminaCapacity: 0.70f, staminaDrain: 1.30f, staminaRecovery: 0.60f),
			Def("health.injury.blast_concussion", "health.condition.internal",
				"health.injury.blast_concussion.desc", AllBodyParts(), 12, 0f, 0f,
				instant: true, serious: true, cost: 70, cycles: 5,
				heavyPain: true, noSprint: true, aim: 1.30f, dispersion: 1.25f),
			Def("health.injury.blast_limb_trauma", "health.condition.fracture",
				"health.injury.blast_limb_trauma.desc",
				All(BodyPartType.LeftLeg, BodyPartType.RightLeg), 15, 0.30f, 0.08f,
				cost: 60, cycles: 4, movement: 0.70f, noSprint: true)
		};
	}

	private static List<InjuryRollGroup> BuildRollGroups()
	{
		var groups = new List<InjuryRollGroup>();

		// Bullet: одна таблица на зону, тяжесть задаётся энергией.
		Add(groups, DamageSourceType.Bullet, BodyPartType.Head, false,
			("health.injury.head_wound", 55), ("health.injury.concussion", 45));
		Add(groups, DamageSourceType.Bullet, BodyPartType.Neck, false,
			("health.injury.neck_bleeding", 100));
		Add(groups, DamageSourceType.Bullet, BodyPartType.Chest, false,
			("health.injury.lung_damage", 60), ("health.injury.chest_bleeding", 40));
		Add(groups, DamageSourceType.Bullet, BodyPartType.Abdomen, false,
			("health.injury.internal_bleeding", 100));
		Add(groups, DamageSourceType.Bullet, BodyPartType.LeftArm, false,
			("health.injury.left_arm_bleeding", 100));
		Add(groups, DamageSourceType.Bullet, BodyPartType.RightArm, false,
			("health.injury.arm_bleeding", 100));
		Add(groups, DamageSourceType.Bullet, BodyPartType.LeftLeg, false,
			("health.injury.leg_fracture", 55), ("health.injury.left_leg_bleeding", 45));
		Add(groups, DamageSourceType.Bullet, BodyPartType.RightLeg, false,
			("health.injury.right_leg_fracture", 55), ("health.injury.right_leg_bleeding", 45));

		// Fragment / Explosive.
		Add(groups, DamageSourceType.Fragment, BodyPartType.Head, false,
			("health.injury.head_wound", 45), ("health.injury.concussion", 40));
		Add(groups, DamageSourceType.Fragment, BodyPartType.Head, true,
			("health.injury.concussion", 45), ("health.injury.head_wound", 55));
		Add(groups, DamageSourceType.Fragment, BodyPartType.Neck, false,
			("health.injury.neck_bleeding", 100));
		Add(groups, DamageSourceType.Fragment, BodyPartType.Neck, true,
			("health.injury.neck_bleeding", 100));
		Add(groups, DamageSourceType.Fragment, BodyPartType.Chest, false,
			("health.injury.chest_bleeding", 55), ("health.injury.lung_damage", 35));
		Add(groups, DamageSourceType.Fragment, BodyPartType.Chest, true,
			("health.injury.lung_damage", 60), ("health.injury.chest_bleeding", 50));
		Add(groups, DamageSourceType.Fragment, BodyPartType.Abdomen, false,
			("health.injury.internal_bleeding", 100));
		Add(groups, DamageSourceType.Fragment, BodyPartType.Abdomen, true,
			("health.injury.internal_bleeding", 100));
		Add(groups, DamageSourceType.Fragment, BodyPartType.LeftArm, false,
			("health.injury.left_arm_bleeding", 100));
		Add(groups, DamageSourceType.Fragment, BodyPartType.LeftArm, true,
			("health.injury.left_arm_bleeding", 100));
		Add(groups, DamageSourceType.Fragment, BodyPartType.RightArm, false,
			("health.injury.arm_bleeding", 100));
		Add(groups, DamageSourceType.Fragment, BodyPartType.RightArm, true,
			("health.injury.arm_bleeding", 100));
		Add(groups, DamageSourceType.Fragment, BodyPartType.LeftLeg, false,
			("health.injury.left_leg_bleeding", 60), ("health.injury.leg_fracture", 40));
		Add(groups, DamageSourceType.Fragment, BodyPartType.LeftLeg, true,
			("health.injury.leg_fracture", 55), ("health.injury.left_leg_bleeding", 45));
		Add(groups, DamageSourceType.Fragment, BodyPartType.RightLeg, false,
			("health.injury.right_leg_bleeding", 60), ("health.injury.right_leg_fracture", 40));
		Add(groups, DamageSourceType.Fragment, BodyPartType.RightLeg, true,
			("health.injury.right_leg_fracture", 55), ("health.injury.right_leg_bleeding", 45));

		// Blunt / vehicle.
		Add(groups, DamageSourceType.Blunt, BodyPartType.Head, false,
			("health.injury.vehicle_bruise", 60), ("health.injury.vehicle_soft_tissue", 40));
		Add(groups, DamageSourceType.Blunt, BodyPartType.Neck, false,
			("health.injury.vehicle_bruise", 60), ("health.injury.vehicle_soft_tissue", 40));
		Add(groups, DamageSourceType.Blunt, BodyPartType.LeftArm, false,
			("health.injury.vehicle_limb_sprain", 70), ("health.injury.vehicle_bruise", 30));
		Add(groups, DamageSourceType.Blunt, BodyPartType.RightArm, false,
			("health.injury.vehicle_limb_sprain", 70), ("health.injury.vehicle_bruise", 30));
		Add(groups, DamageSourceType.Blunt, BodyPartType.LeftLeg, false,
			("health.injury.vehicle_limb_sprain", 70), ("health.injury.vehicle_bruise", 30));
		Add(groups, DamageSourceType.Blunt, BodyPartType.RightLeg, false,
			("health.injury.vehicle_limb_sprain", 70), ("health.injury.vehicle_bruise", 30));
		Add(groups, DamageSourceType.Blunt, BodyPartType.Chest, false,
			("health.injury.vehicle_bruise", 50), ("health.injury.vehicle_soft_tissue", 50));
		Add(groups, DamageSourceType.Blunt, BodyPartType.Abdomen, false,
			("health.injury.vehicle_bruise", 50), ("health.injury.vehicle_soft_tissue", 50));
		Add(groups, DamageSourceType.Blunt, BodyPartType.Unknown, false,
			("health.injury.vehicle_bruise", 50), ("health.injury.vehicle_soft_tissue", 50));

		Add(groups, DamageSourceType.Blunt, BodyPartType.Head, true,
			("health.injury.vehicle_impact_trauma", 70), ("health.injury.vehicle_polytrauma", 30));
		Add(groups, DamageSourceType.Blunt, BodyPartType.Neck, true,
			("health.injury.vehicle_impact_trauma", 70), ("health.injury.vehicle_polytrauma", 30));
		Add(groups, DamageSourceType.Blunt, BodyPartType.Chest, true,
			("health.injury.vehicle_crush_chest", 65), ("health.injury.vehicle_polytrauma", 35));
		Add(groups, DamageSourceType.Blunt, BodyPartType.Abdomen, true,
			("health.injury.vehicle_crush_chest", 65), ("health.injury.vehicle_polytrauma", 35));
		Add(groups, DamageSourceType.Blunt, BodyPartType.LeftLeg, true,
			("health.injury.vehicle_impact_trauma", 55), ("health.injury.vehicle_polytrauma", 45));
		Add(groups, DamageSourceType.Blunt, BodyPartType.RightLeg, true,
			("health.injury.vehicle_impact_trauma", 55), ("health.injury.vehicle_polytrauma", 45));
		Add(groups, DamageSourceType.Blunt, BodyPartType.LeftArm, true,
			("health.injury.vehicle_impact_trauma", 55), ("health.injury.vehicle_polytrauma", 45));
		Add(groups, DamageSourceType.Blunt, BodyPartType.RightArm, true,
			("health.injury.vehicle_impact_trauma", 55), ("health.injury.vehicle_polytrauma", 45));
		Add(groups, DamageSourceType.Blunt, BodyPartType.Unknown, true,
			("health.injury.vehicle_impact_trauma", 50), ("health.injury.vehicle_polytrauma", 50));

		return groups;
	}

	private static void Add(
		List<InjuryRollGroup> _groups,
		DamageSourceType _source,
		BodyPartType _bodyPart,
		bool _severe,
		params (string Id, int Weight)[] _entries)
	{
		var group = new InjuryRollGroup
		{
			Source = _source,
			BodyPart = _bodyPart,
			Severe = _severe
		};
		for (int i = 0; i < _entries.Length; i++)
		{
			group.Entries.Add(new InjuryRollEntry
			{
				DefinitionId = _entries[i].Id,
				Weight = _entries[i].Weight
			});
		}

		_groups.Add(group);
	}

	private static InjuryDefinition Def(
		string _id,
		string _conditionKey,
		string _descriptionKey,
		BodyPartType[] _allowedBodyParts,
		int _priority,
		float _pressure,
		float _stabilizedPressure,
		bool instant = false,
		bool serious = false,
		int cost = 25,
		int cycles = 3,
		float movement = 1f,
		bool noSprint = false,
		bool heavyPain = false,
		float aim = 1f,
		float dispersion = 1f,
		float reload = 1f,
		float recoilAdded = 1f,
		float recoilRecovery = 1f,
		float staminaCapacity = 1f,
		float staminaDrain = 1f,
		float staminaRecovery = 1f,
		WoundSeverity defaultSeverity = WoundSeverity.Normal)
	{
		bool requiresEvacuation = _conditionKey == "health.condition.internal";
		return new InjuryDefinition
		{
			Id = _id,
			StatusKey = _id,
			ConditionKey = _conditionKey,
			DescriptionKey = _descriptionKey,
			AllowedBodyParts = _allowedBodyParts,
			BaseSortPriority = _priority,
			DefaultSeverity = defaultSeverity,
			LethalPressurePerSecond = _pressure,
			// Перевязка останавливает наружное кровотечение; внутренняя травма требует эвакуации.
			StabilizedLethalPressurePerSecond = requiresEvacuation ? _stabilizedPressure : 0f,
			InstantUnconscious = instant,
			RequiresEvacuation = requiresEvacuation,
			CountsAsSeriousForDelayedUnconscious = serious,
			MedkitCost = cost,
			HealCycles = cycles,
			MovementSpeedMultiplier = movement,
			NoSprint = noSprint,
			StabilizedNoSprint = noSprint && _conditionKey == "health.condition.fracture",
			HeavyPain = heavyPain,
			AimTimeMultiplier = aim,
			DispersionMultiplier = dispersion,
			ReloadSpeedMultiplier = reload,
			RecoilAddedMultiplier = recoilAdded,
			RecoilRecoveryMultiplier = recoilRecovery,
			StaminaCapacityMultiplier = staminaCapacity,
			StaminaDrainMultiplier = staminaDrain,
			StaminaRecoveryMultiplier = staminaRecovery
		};
	}

	private static float ComputeFallbackRate(int _priority)
	{
		return InjuryDeteriorationTable.GetFallbackPressurePerSecond(_priority);
	}

	private static float ComputeLegacyStabilized(float _baseRate, int _priority)
	{
		return InjuryDeteriorationTable.ComputeLegacyStabilizedPressurePerSecond(_baseRate, _priority);
	}

	private static BodyPartType[] All(params BodyPartType[] _parts)
	{
		return _parts;
	}

	private static BodyPartType[] AllBodyParts()
	{
		return new[]
		{
			BodyPartType.Head,
			BodyPartType.Neck,
			BodyPartType.Chest,
			BodyPartType.Abdomen,
			BodyPartType.LeftArm,
			BodyPartType.RightArm,
			BodyPartType.LeftLeg,
			BodyPartType.RightLeg
		};
	}

	private static BodyPartType[] Limbs()
	{
		return new[]
		{
			BodyPartType.LeftArm,
			BodyPartType.RightArm,
			BodyPartType.LeftLeg,
			BodyPartType.RightLeg
		};
	}
}
#endif
