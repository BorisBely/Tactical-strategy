using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class HealthReworkTests
{
	private readonly List<GameObject> m_Spawned = new List<GameObject>();

	[SetUp]
	public void SetUp()
	{
		InjuryCatalogProvider.ResetForTests();
		InjuryCatalogProvider.EnsureInitialized();
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			if (m_Spawned[i] != null)
				UnityEngine.Object.DestroyImmediate(m_Spawned[i]);
		}

		m_Spawned.Clear();
	}

	private GameObject CreateRoot(string _name)
	{
		var root = new GameObject(_name);
		m_Spawned.Add(root);
		return root;
	}

	private UnitHealth CreateHealthUnit()
	{
		GameObject root = CreateRoot("HealthUnit");
		root.AddComponent<UnitCombatCondition>();
		root.AddComponent<UnitStamina>();
		UnitHealth health = root.AddComponent<UnitHealth>();
		root.AddComponent<DamageableTarget>();
		health.gameObject.AddComponent<InjuryResolver>();
		return health;
	}

	private UnitHealth CreateConsciousUnit(out UnitConsciousness consciousness, out UnitConsciousnessRules rules)
	{
		GameObject root = CreateRoot("ConsciousUnit");
		root.AddComponent<UnitCombatCondition>();
		root.AddComponent<UnitStamina>();
		UnitHealth health = root.AddComponent<UnitHealth>();
		root.AddComponent<DamageableTarget>();
		health.gameObject.AddComponent<InjuryResolver>();
		consciousness = root.AddComponent<UnitConsciousness>();
		rules = root.AddComponent<UnitConsciousnessRules>();
		return health;
	}

	private static InjuryUiEntry Injury(
		string _id,
		BodyPartType _part,
		WoundSeverity _severity = WoundSeverity.Normal,
		DamageSourceType _source = DamageSourceType.Bullet)
	{
		InjuryDefinition definition = InjuryCatalogProvider.Catalog.GetDefinition(_id);
		Assert.That(definition, Is.Not.Null, "missing catalog definition " + _id);
		return InjuryUiEntry.CreateFromDefinition(definition, _part, _severity, 10f, 1, _source);
	}

	[Test]
	public void Catalog_IsCompleteAndValid()
	{
		InjuryCatalog catalog = InjuryCatalogProvider.Catalog;
		Assert.That(catalog, Is.Not.Null);
		Assert.That(catalog.Injuries.Count, Is.GreaterThanOrEqualTo(24));
		Assert.That(catalog.Validate(out List<string> errors), Is.True, string.Join("\n", errors));
		Assert.That(catalog.GetDefinition("health.injury.blast_lung"), Is.Not.Null);
		Assert.That(catalog.GetDefinition("health.injury.blast_concussion"), Is.Not.Null);
		Assert.That(catalog.GetDefinition("health.injury.blast_polytrauma"), Is.Not.Null);
		Assert.That(catalog.GetDefinition("health.injury.blast_limb_trauma"), Is.Not.Null);
		Assert.That(catalog.GetDefinition("health.injury.graze"), Is.Not.Null);
	}

	[Test]
	public void Catalog_StabilizationPolicy_MatchesInjuryType()
	{
		foreach (InjuryDefinition definition in InjuryCatalogProvider.Catalog.Injuries)
		{
			bool isInternal = definition.ConditionKey == "health.condition.internal";
			Assert.That(definition.RequiresEvacuation, Is.EqualTo(isInternal), definition.Id);
			if (!isInternal)
				Assert.That(definition.StabilizedLethalPressurePerSecond, Is.Zero, definition.Id);
			if (definition.ConditionKey == "health.condition.fracture" && definition.NoSprint)
				Assert.That(definition.StabilizedNoSprint, Is.True, definition.Id);
		}
	}

	[Test]
	public void WoundEnergy_BoundariesAndBodyPartMultipliers()
	{
		Assert.That(InjurySeverityTable.TryEvaluateSeverity(2.99f, out _), Is.False);
		Assert.That(InjurySeverityTable.TryEvaluateSeverity(3f, out WoundSeverity graze), Is.True);
		Assert.That(graze, Is.EqualTo(WoundSeverity.Graze));
		Assert.That(InjurySeverityTable.EvaluateSeverity(9.99f), Is.EqualTo(WoundSeverity.Graze));
		Assert.That(InjurySeverityTable.EvaluateSeverity(10f), Is.EqualTo(WoundSeverity.Normal));
		Assert.That(InjurySeverityTable.EvaluateSeverity(49.99f), Is.EqualTo(WoundSeverity.Normal));
		Assert.That(InjurySeverityTable.EvaluateSeverity(50f), Is.EqualTo(WoundSeverity.Severe));

		Assert.That(InjurySeverityTable.ComputeWoundEnergy(10f, BodyPartType.Chest), Is.EqualTo(13f).Within(0.001f));
		Assert.That(InjurySeverityTable.ComputeWoundEnergy(10f, BodyPartType.Head), Is.EqualTo(20f).Within(0.001f));
		Assert.That(InjurySeverityTable.ComputeWoundEnergy(10f, BodyPartType.LeftArm), Is.EqualTo(10f).Within(0.001f));
		Assert.That(InjurySeverityTable.GetBleedMultiplier(WoundSeverity.Graze), Is.EqualTo(0.5f));
		Assert.That(InjurySeverityTable.GetBleedMultiplier(WoundSeverity.Severe), Is.EqualTo(1.5f));
	}

	[Test]
	public void Shotgun_Batch_AggregatesOneInjuryPerZone_AndOneChanged()
	{
		UnitHealth health = CreateHealthUnit();
		int changes = 0;
		health.Changed += () => changes++;

		const long batchId = 77L;
		health.BeginDamageBatch(batchId);
		for (int i = 0; i < 6; i++)
			health.ApplyRangedDamage(default, BodyPartType.Chest, DamageSourceType.Bullet, 5.5f);
		health.EndDamageBatch(batchId);

		Assert.That(health.InjuryCount, Is.EqualTo(1));
		Assert.That(changes, Is.EqualTo(1));
		Assert.That(health.TryGetInjury(0, out InjuryUiEntry entry), Is.True);
		Assert.That(entry.PelletHits, Is.EqualTo(6));
		Assert.That(entry.WoundEnergy, Is.EqualTo(33f).Within(0.01f));
		Assert.That(entry.Severity, Is.EqualTo(WoundSeverity.Normal));
	}

	[Test]
	public void Shotgun_Batch_EmptyEnergy_DoesNotRaiseChanged()
	{
		UnitHealth health = CreateHealthUnit();
		int changes = 0;
		health.Changed += () => changes++;

		const long batchId = 78L;
		health.BeginDamageBatch(batchId);
		Assert.That(health.ApplyRangedDamage(default, BodyPartType.Chest, DamageSourceType.Bullet, 2.9f), Is.False);
		health.EndDamageBatch(batchId);

		Assert.That(health.InjuryCount, Is.Zero);
		Assert.That(changes, Is.Zero);
	}

	[Test]
	public void Shotgun_TwoTargets_KeepIndependentAccumulators()
	{
		UnitHealth first = CreateHealthUnit();
		UnitHealth second = CreateHealthUnit();
		const long batchId = 79L;

		first.BeginDamageBatch(batchId);
		second.BeginDamageBatch(batchId);
		first.ApplyRangedDamage(default, BodyPartType.Chest, DamageSourceType.Bullet, 12f);
		first.ApplyRangedDamage(default, BodyPartType.Chest, DamageSourceType.Bullet, 12f);
		second.ApplyRangedDamage(default, BodyPartType.Chest, DamageSourceType.Bullet, 12f);
		first.EndDamageBatch(batchId);
		second.EndDamageBatch(batchId);

		Assert.That(first.InjuryCount, Is.EqualTo(1));
		Assert.That(second.InjuryCount, Is.EqualTo(1));
		Assert.That(first.TryGetInjury(0, out InjuryUiEntry firstEntry), Is.True);
		Assert.That(second.TryGetInjury(0, out InjuryUiEntry secondEntry), Is.True);
		Assert.That(firstEntry.PelletHits, Is.EqualTo(2));
		Assert.That(secondEntry.PelletHits, Is.EqualTo(1));
	}

	[Test]
	public void TwoLegs_Incapacitating_RemovesFromCombatWithoutKnockout()
	{
		UnitHealth health = CreateConsciousUnit(out UnitConsciousness consciousness, out _);
		health.AddInjury(Injury("health.injury.left_leg_bleeding", BodyPartType.LeftLeg));
		Assert.That(consciousness.IsConscious, Is.True);

		health.AddInjury(Injury("health.injury.right_leg_bleeding", BodyPartType.RightLeg));
		Assert.That(health.HasTwoIncapacitatingLegInjuries, Is.True);
		Assert.That(consciousness.IsConscious, Is.True);
		Assert.That(consciousness.IsCombatIncapacitated, Is.True);
		Assert.That(consciousness.CanAct, Is.False);
		Assert.That(consciousness.IsTargetable, Is.False);
		Assert.That(UnitLifeStateMath.Resolve(health, consciousness), Is.EqualTo(UnitLifeState.Incapacitated));

		health.ClearInjuries();
		Assert.That(consciousness.IsConscious, Is.True);
		Assert.That(consciousness.IsCombatIncapacitated, Is.False);
		Assert.That(consciousness.CanAct, Is.True);
	}

	[Test]
	public void TwoLegs_GrazeDoesNotCount()
	{
		UnitHealth health = CreateConsciousUnit(out UnitConsciousness consciousness, out _);
		health.AddInjury(Injury("health.injury.left_leg_bleeding", BodyPartType.LeftLeg, WoundSeverity.Graze));
		health.AddInjury(Injury("health.injury.right_leg_bleeding", BodyPartType.RightLeg));

		Assert.That(health.HasTwoIncapacitatingLegInjuries, Is.False);
		Assert.That(consciousness.IsConscious, Is.True);
		Assert.That(consciousness.IsCombatIncapacitated, Is.False);
	}

	[Test]
	public void SingleBlastLimbTrauma_WithPriority15_DoesNotKnockout()
	{
		UnitHealth health = CreateConsciousUnit(out UnitConsciousness consciousness, out _);
		health.AddInjury(Injury("health.injury.blast_limb_trauma", BodyPartType.LeftLeg));

		Assert.That(health.MinInjurySortPriority, Is.EqualTo(15));
		Assert.That(consciousness.IsConscious, Is.True);
	}

	[Test]
	public void TwoArms_ApplyPenaltyWithoutKnockout()
	{
		UnitHealth health = CreateConsciousUnit(out UnitConsciousness consciousness, out _);
		health.AddInjury(Injury("health.injury.left_arm_bleeding", BodyPartType.LeftArm));
		health.AddInjury(Injury("health.injury.arm_bleeding", BodyPartType.RightArm));

		UnitCombatCondition condition = health.GetComponent<UnitCombatCondition>();
		Assert.That(consciousness.IsConscious, Is.True);
		Assert.That(condition.ArmsWounded, Is.True);
		Assert.That(condition.GetDispersionMultiplier(), Is.GreaterThan(1.25f));
		Assert.That(condition.GetAimTimeMultiplier(false), Is.GreaterThan(1.25f));
	}

	[Test]
	public void ThreeNormalInjuries_ScheduleDelayedIncapacitation_AndClearCancels()
	{
		UnitHealth health = CreateConsciousUnit(out UnitConsciousness consciousness, out UnitConsciousnessRules rules);
		health.AddInjury(Injury("health.injury.chest_bleeding", BodyPartType.Chest));
		health.AddInjury(Injury("health.injury.left_arm_bleeding", BodyPartType.LeftArm));
		health.AddInjury(Injury("health.injury.left_leg_bleeding", BodyPartType.LeftLeg));

		Assert.That(consciousness.IsConscious, Is.True);
		Assert.That(rules.HasScheduledDelayedKnockout, Is.True);

		rules.TickDelayedKnockout(Time.time + 1000f);
		Assert.That(consciousness.IsConscious, Is.True);
		Assert.That(consciousness.IsCombatIncapacitated, Is.True);
		Assert.That(consciousness.CanAct, Is.False);

		UnitHealth second = CreateConsciousUnit(out UnitConsciousness secondConscious, out UnitConsciousnessRules secondRules);
		second.AddInjury(Injury("health.injury.chest_bleeding", BodyPartType.Chest));
		second.AddInjury(Injury("health.injury.left_arm_bleeding", BodyPartType.LeftArm));
		second.AddInjury(Injury("health.injury.left_leg_bleeding", BodyPartType.LeftLeg));
		Assert.That(secondRules.HasScheduledDelayedKnockout, Is.True);
		second.ClearInjuries();
		Assert.That(secondRules.HasScheduledDelayedKnockout, Is.False);
		Assert.That(secondConscious.IsConscious, Is.True);
	}

	[Test]
	public void ThreeGrazeWounds_DoNotScheduleKnockout()
	{
		UnitHealth health = CreateConsciousUnit(out UnitConsciousness consciousness, out UnitConsciousnessRules rules);
		health.AddInjury(Injury("health.injury.chest_bleeding", BodyPartType.Chest, WoundSeverity.Graze));
		health.AddInjury(Injury("health.injury.left_arm_bleeding", BodyPartType.LeftArm, WoundSeverity.Graze));
		health.AddInjury(Injury("health.injury.left_leg_bleeding", BodyPartType.LeftLeg, WoundSeverity.Graze));

		Assert.That(health.NormalPlusInjuryCount, Is.Zero);
		Assert.That(health.SeriousInjuryCount, Is.Zero);
		Assert.That(rules.HasScheduledDelayedKnockout, Is.False);
		Assert.That(consciousness.IsConscious, Is.True);
	}

	[Test]
	public void InstantUnconscious_DependsOnSeverityAndDamageSource()
	{
		UnitHealth bulletHealth = CreateConsciousUnit(out UnitConsciousness bulletConsciousness, out _);
		bulletHealth.AddInjury(Injury("health.injury.head_wound", BodyPartType.Head));
		Assert.That(bulletConsciousness.IsConscious, Is.True, "Normal bullet wound must not instantly knock out");
		Assert.That(bulletConsciousness.IsCombatIncapacitated, Is.False);

		bulletHealth.AddInjury(Injury(
			"health.injury.head_wound", BodyPartType.Head, WoundSeverity.Severe));
		Assert.That(bulletConsciousness.IsConscious, Is.False, "Severe bullet wound can instantly knock out");

		UnitHealth blastHealth = CreateConsciousUnit(out UnitConsciousness blastConsciousness, out _);
		blastHealth.AddInjury(Injury(
			"health.injury.blast_lung", BodyPartType.Chest, WoundSeverity.Normal, DamageSourceType.Blast));
		Assert.That(blastConsciousness.IsConscious, Is.False, "Normal blast trauma keeps its knockout rule");

		UnitHealth grazeHealth = CreateConsciousUnit(out UnitConsciousness grazeConsciousness, out _);
		grazeHealth.AddInjury(Injury(
			"health.injury.blast_lung", BodyPartType.Chest, WoundSeverity.Graze, DamageSourceType.Blast));
		Assert.That(grazeConsciousness.IsConscious, Is.True);
		Assert.That(grazeConsciousness.IsCombatIncapacitated, Is.False);
	}

	[Test]
	public void StabilizedExternalBleeding_StopsLethalPressure()
	{
		UnitHealth health = CreateHealthUnit();
		health.AddInjury(Injury("health.injury.left_arm_bleeding", BodyPartType.LeftArm));
		Assert.That(health.GetPressurePerSecond(0), Is.GreaterThan(0f));

		Assert.That(health.TryMarkInjuryStabilized(0), Is.True);
		Assert.That(health.GetPressurePerSecond(0), Is.Zero);
		Assert.That(health.RequiresEvacuation, Is.False);
		Assert.That(health.TryGetInjury(0, out InjuryUiEntry injury), Is.True);
		Assert.That(injury.ConditionLocalizationKey, Is.EqualTo("health.condition.stabilized"));
	}

	[Test]
	public void StabilizedInternalInjury_RequiresEvacuationAndKeepsPressure()
	{
		UnitHealth health = CreateHealthUnit();
		health.AddInjury(Injury("health.injury.lung_damage", BodyPartType.Chest));

		Assert.That(health.TryMarkInjuryStabilized(0), Is.True);
		Assert.That(health.GetPressurePerSecond(0), Is.GreaterThan(0f));
		Assert.That(health.RequiresEvacuation, Is.True);
		Assert.That(health.HasUnstabilizedInjuries, Is.False);
		Assert.That(health.OverallStatusLocalizationKey, Is.EqualTo("health.status.evacuation_required"));
		Assert.That(health.TryGetInjury(0, out InjuryUiEntry injury), Is.True);
		Assert.That(injury.ConditionLocalizationKey, Is.EqualTo("health.condition.evacuation_required"));
	}

	[Test]
	public void TreatmentTarget_UsesFastestLethalPressureBeforeUiPriority()
	{
		UnitHealth health = CreateHealthUnit();
		health.AddInjury(Injury("health.injury.head_wound", BodyPartType.Head));
		health.AddInjury(Injury("health.injury.lung_damage", BodyPartType.Chest));

		Assert.That(health.TryGetTreatmentTarget(out InjuryUiEntry target, out int index), Is.True);
		Assert.That(index, Is.EqualTo(1));
		Assert.That(target.DefinitionId, Is.EqualTo("health.injury.lung_damage"));
		Assert.That(health.GetPressurePerSecond(index), Is.GreaterThan(health.GetPressurePerSecond(0)));
	}

	[Test]
	public void SurvivalEstimate_DoesNotDependOnConsciousness()
	{
		UnitHealth health = CreateHealthUnit();
		health.AddInjury(Injury("health.injury.chest_bleeding", BodyPartType.Chest));

		float conscious = InjuryDeteriorationTable.EstimateUnitSecondsToLethal(health, false, 1.35f);
		float unconscious = InjuryDeteriorationTable.EstimateUnitSecondsToLethal(health, true, 1.35f);
		Assert.That(unconscious, Is.EqualTo(conscious).Within(0.001f));
	}

	[Test]
	public void DeteriorationTick_UnconsciousnessDoesNotAcceleratePressure()
	{
		UnitHealth health = CreateConsciousUnit(out UnitConsciousness consciousness, out _);
		UnitHealthDeteriorationController deterioration = health.gameObject.AddComponent<UnitHealthDeteriorationController>();
		health.AddInjury(Injury("health.injury.chest_bleeding", BodyPartType.Chest));
		consciousness.EnterUnconscious();
		float expected = health.GetPressurePerSecond(0) * 10f;

		System.Reflection.MethodInfo tick = typeof(UnitHealthDeteriorationController).GetMethod(
			"TickDeterioration",
			System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
		Assert.That(tick, Is.Not.Null);
		tick.Invoke(deterioration, new object[] { 10f, Time.time });

		Assert.That(health.TotalLethalPressure, Is.EqualTo(expected).Within(0.001f));
	}

	[Test]
	public void CombatIncapacitation_HasDistinctLifeStateAndDrivesLifeGate()
	{
		UnitHealth health = CreateConsciousUnit(out UnitConsciousness consciousness, out _);
		UnitLifeGate lifeGate = health.gameObject.AddComponent<UnitLifeGate>();

		consciousness.EnterCombatIncapacitated();
		Assert.That(consciousness.IsConscious, Is.True);
		Assert.That(UnitLifeStateMath.Resolve(health, consciousness), Is.EqualTo(UnitLifeState.Incapacitated));
		lifeGate.Refresh();
		Assert.That(lifeGate.State, Is.EqualTo(UnitLifeState.Incapacitated));
		Assert.That(UnitLifeStateMath.RequiresCoverRelease(lifeGate.State), Is.True);

		consciousness.EnterUnconscious();
		Assert.That(UnitLifeStateMath.Resolve(health, consciousness), Is.EqualTo(UnitLifeState.Unconscious));
		consciousness.WakeUp();
		Assert.That(consciousness.IsCombatIncapacitated, Is.True, "Waking up must not restore combat capability");
		Assert.That(UnitLifeStateMath.Resolve(health, consciousness), Is.EqualTo(UnitLifeState.Incapacitated));
	}

	[Test]
	public void InjuryEffects_FractureStabilizationAndLungStamina()
	{
		GameObject root = CreateRoot("EffectsUnit");
		root.AddComponent<UnitCombatCondition>();
		UnitStamina stamina = root.AddComponent<UnitStamina>();
		UnitHealth health = root.AddComponent<UnitHealth>();

		UnitCombatCondition condition = root.GetComponent<UnitCombatCondition>();
		health.AddInjury(Injury("health.injury.leg_fracture", BodyPartType.LeftLeg));
		Assert.That(condition.LegsWounded, Is.True);
		Assert.That(health.GetComponent<UnitInjuryEffectsController>().CurrentEffects.NoSprint, Is.True);
		Assert.That(health.GetComponent<UnitInjuryEffectsController>().CurrentEffects.MovementSpeedMultiplier, Is.EqualTo(0.5f));

		Assert.That(health.TryMarkInjuryStabilized(0), Is.True);
		UnitInjuryEffects stabilized = health.GetComponent<UnitInjuryEffectsController>().CurrentEffects;
		Assert.That(stabilized.NoSprint, Is.True);
		Assert.That(stabilized.MovementSpeedMultiplier, Is.EqualTo(0.75f).Within(0.001f));

		health.AddInjury(Injury("health.injury.lung_damage", BodyPartType.Chest));
		Assert.That(stamina.EffectiveMaxStamina, Is.EqualTo(70f).Within(0.01f));
		Assert.That(stamina.EffectiveDrainMultiplier, Is.EqualTo(1.3f).Within(0.01f));
		Assert.That(stamina.EffectiveRecoveryMultiplier, Is.EqualTo(0.6f).Within(0.01f));

		health.ClearInjuries();
		UnitInjuryEffects cleared = health.GetComponent<UnitInjuryEffectsController>().CurrentEffects;
		Assert.That(cleared.Equals(UnitInjuryEffects.Neutral()), Is.True);
		Assert.That(stamina.EffectiveMaxStamina, Is.EqualTo(100f).Within(0.01f));
	}

	[Test]
	public void BlastNormalBelowBelt_AddsBothLegsAndLung_AndKnocksOut()
	{
		UnitHealth health = CreateConsciousUnit(out UnitConsciousness consciousness, out _);
		InjuryResolver resolver = health.GetComponent<InjuryResolver>();

		ExplosionHit hit = MakeBlastHit(0.5f, BlastHeightZone.BelowBelt);
		const long batchId = 101L;
		health.BeginDamageBatch(batchId);
		resolver.ApplyBlastTrauma(hit, default);
		health.EndDamageBatch(batchId);

		Assert.That(health.InjuryCount, Is.EqualTo(3));
		Assert.That(CountInjuries(health, "health.injury.blast_limb_trauma"), Is.EqualTo(2));
		Assert.That(CountInjuries(health, "health.injury.blast_lung"), Is.EqualTo(1));
		Assert.That(consciousness.IsConscious, Is.False);
	}

	[Test]
	public void BlastSevereBelowBelt_UsesPolytraumaInsteadOfLung()
	{
		UnitHealth health = CreateConsciousUnit(out _, out _);
		InjuryResolver resolver = health.GetComponent<InjuryResolver>();

		ExplosionHit hit = MakeBlastHit(0.9f, BlastHeightZone.BelowBelt);
		const long batchId = 102L;
		health.BeginDamageBatch(batchId);
		resolver.ApplyBlastTrauma(hit, default);
		health.EndDamageBatch(batchId);

		Assert.That(health.InjuryCount, Is.EqualTo(3));
		Assert.That(CountInjuries(health, "health.injury.blast_limb_trauma"), Is.EqualTo(2));
		Assert.That(CountInjuries(health, "health.injury.blast_polytrauma"), Is.EqualTo(1));
		Assert.That(CountInjuries(health, "health.injury.blast_lung"), Is.Zero);
	}

	[Test]
	public void BlastBelowNormalThreshold_AddsNoInjury()
	{
		UnitHealth health = CreateConsciousUnit(out UnitConsciousness consciousness, out _);
		InjuryResolver resolver = health.GetComponent<InjuryResolver>();

		ExplosionHit hit = MakeBlastHit(0.1f, BlastHeightZone.Chest);
		const long batchId = 103L;
		int changes = 0;
		health.Changed += () => changes++;
		health.BeginDamageBatch(batchId);
		resolver.ApplyBlastTrauma(hit, default);
		health.EndDamageBatch(batchId);

		Assert.That(health.InjuryCount, Is.Zero);
		Assert.That(changes, Is.Zero);
		Assert.That(consciousness.IsConscious, Is.True);
	}

	[Test]
	public void Armor_Fragment_HeavyBlocksChestAbdomenNeck_NotHeadAndNotBlast()
	{
		GameObject root = CreateRoot("ArmorUnit");
		UnitArmor armor = root.AddComponent<UnitArmor>();
		armor.SetArmor(UnitArmorType.Heavy, true);

		Assert.That(
			armor.TryMitigateFragment(BodyPartType.Head, 6f, 3f, DamageSourceType.Fragment).WasProtected,
			Is.False);
		Assert.That(
			armor.TryMitigateFragment(BodyPartType.Chest, 6f, 3f, DamageSourceType.Blast).WasProtected,
			Is.False);

		float durabilityBefore = armor.Durability;
		bool protectedChest = armor.TryMitigateFragment(
			BodyPartType.Chest, 6f, 3f, DamageSourceType.Fragment).WasProtected;
		Assert.That(protectedChest, Is.True);
		Assert.That(armor.Durability, Is.LessThan(durabilityBefore));
	}

	[Test]
	public void Armor_FragmentBatch_PublishesSingleChanged()
	{
		GameObject root = CreateRoot("ArmorBatch");
		UnitArmor armor = root.AddComponent<UnitArmor>();
		armor.SetArmor(UnitArmorType.Heavy, true);
		int changes = 0;
		armor.Changed += () => changes++;

		armor.BeginBatch();
		for (int i = 0; i < 4; i++)
			armor.TryMitigateFragment(BodyPartType.Chest, 6f, 3f, DamageSourceType.Fragment);
		armor.EndBatch();

		Assert.That(changes, Is.EqualTo(1));
	}

	[Test]
	public void Armor_LoadedZeroDurability_StaysDestroyed()
	{
		GameObject root = CreateRoot("LoadedArmor");
		root.SetActive(false);
		UnitArmor armor = root.AddComponent<UnitArmor>();
		var serialized = new SerializedObject(armor);
		serialized.FindProperty("m_ArmorType").enumValueIndex = (int)UnitArmorType.Heavy;
		serialized.FindProperty("m_MaxDurability").floatValue = UnitArmorCombatDesign.MaxDurability;
		serialized.FindProperty("m_Durability").floatValue = 0f;
		serialized.ApplyModifiedPropertiesWithoutUndo();

		root.SetActive(true);

		Assert.That(armor.Durability, Is.EqualTo(0f));
		Assert.That(armor.IsDestroyed, Is.True);
	}

	[Test]
	public void DamageableTarget_WithUnitHealth_IgnoresSerializedHp()
	{
		GameObject root = CreateRoot("TargetUnit");
		DamageableTarget target = root.AddComponent<DamageableTarget>();
		UnitHealth health = root.AddComponent<UnitHealth>();

		var serialized = new SerializedObject(target);
		serialized.FindProperty("m_CurrentHealth").floatValue = 0f;
		serialized.ApplyModifiedPropertiesWithoutUndo();

		Assert.That(target.IsAlive, Is.True);

		health.EnterDead();
		Assert.That(target.IsAlive, Is.False);
		Assert.That(target.IsExplosionTargetAlive, Is.False);
	}

	[Test]
	public void BlastExplosion_EndToEnd_HeavyArmorIgnoresBlast_AndBelowBeltKnocksOut()
	{
		GameObject root = CreateRoot("BlastTarget");
		root.transform.position = new Vector3(0f, 500f, 0f);
		root.AddComponent<UnitStamina>();
		root.AddComponent<UnitCombatCondition>();
		DamageableTarget target = root.AddComponent<DamageableTarget>();
		UnitHealth health = root.AddComponent<UnitHealth>();
		root.AddComponent<InjuryResolver>();
		UnitArmor armor = root.AddComponent<UnitArmor>();
		armor.SetArmor(UnitArmorType.Heavy, true);
		UnitConsciousness consciousness = root.AddComponent<UnitConsciousness>();
		root.AddComponent<UnitConsciousnessRules>();

		GameObject chest = new GameObject("ChestZone");
		chest.transform.SetParent(root.transform, false);
		chest.transform.localPosition = new Vector3(0f, 1.1f, 0f);
		chest.AddComponent<CapsuleCollider>().radius = 0.4f;
		chest.AddComponent<UnitBodyHitZone>();
		target.NotifyHealthAttached();
		Physics.SyncTransforms();

		ExplosionProfile profile = CreateExplosionProfile(
			_fragmentRadius: 0.1f,
			_fragmentDamage: 0f,
			_blastRadius: 4f,
			_blastDamage: 200f);
		try
		{
			float durabilityBefore = armor.Durability;
			// 2.1 м ниже ближайшей точки тела: доза ниже severe-порога, но выше normal.
			int applied = ExplosionDamageService.Apply(new Vector3(0f, 498.5f, 0f), profile, null);

			Assert.That(applied, Is.EqualTo(1));
			Assert.That(health.InjuryCount, Is.EqualTo(3));
			Assert.That(CountInjuries(health, "health.injury.blast_limb_trauma"), Is.EqualTo(2));
			Assert.That(CountInjuries(health, "health.injury.blast_lung"), Is.EqualTo(1));
			Assert.That(armor.Durability, Is.EqualTo(durabilityBefore));
			Assert.That(consciousness.IsConscious, Is.False);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(profile);
		}
	}

	[Test]
	public void FragmentExplosion_EndToEnd_PenetratesArmIntoChestandAppliesBoth()
	{
		GameObject root = CreateRoot("FragmentTarget");
		root.transform.position = new Vector3(0f, 500f, 0f);
		root.AddComponent<UnitStamina>();
		root.AddComponent<UnitCombatCondition>();
		DamageableTarget target = root.AddComponent<DamageableTarget>();
		UnitHealth health = root.AddComponent<UnitHealth>();
		root.AddComponent<InjuryResolver>();
		root.AddComponent<UnitConsciousness>();
		root.AddComponent<UnitConsciousnessRules>();

		GameObject arm = new GameObject("ArmZone");
		arm.transform.SetParent(root.transform, false);
		arm.transform.localPosition = new Vector3(0f, 0f, 1.0f);
		arm.AddComponent<CapsuleCollider>().radius = 0.3f;
		UnitBodyHitZone armZone = arm.AddComponent<UnitBodyHitZone>();
		SetBodyPart(armZone, BodyPartType.LeftArm);

		GameObject chest = new GameObject("ChestZone");
		chest.transform.SetParent(root.transform, false);
		chest.transform.localPosition = new Vector3(0f, 0f, 1.9f);
		chest.AddComponent<CapsuleCollider>().radius = 0.4f;
		UnitBodyHitZone chestZone = chest.AddComponent<UnitBodyHitZone>();
		SetBodyPart(chestZone, BodyPartType.Chest);

		target.NotifyHealthAttached();
		Physics.SyncTransforms();

		ExplosionProfile profile = CreateExplosionProfile(
			_fragmentRadius: 10f,
			_fragmentDamage: 100f,
			_blastRadius: 0f,
			_blastDamage: 0f);
		try
		{
			int applied = ExplosionDamageService.Apply(new Vector3(0f, 500f, 0f), profile, null);

			Assert.That(applied, Is.EqualTo(1));
			Assert.That(health.InjuryCount, Is.GreaterThanOrEqualTo(2));
			bool hasArm = false;
			bool hasChest = false;
			for (int i = 0; i < health.InjuryCount; i++)
			{
				health.TryGetInjury(i, out InjuryUiEntry injury);
				hasArm |= injury.BodyPart == BodyPartType.LeftArm;
				hasChest |= injury.BodyPart == BodyPartType.Chest;
			}

			Assert.That(hasArm, Is.True);
			Assert.That(hasChest, Is.True);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(profile);
		}
	}

	private static void SetBodyPart(UnitBodyHitZone _zone, BodyPartType _bodyPart)
	{
		var serialized = new SerializedObject(_zone);
		serialized.FindProperty("m_BodyPart").enumValueIndex = (int)_bodyPart;
		serialized.ApplyModifiedPropertiesWithoutUndo();
	}

	private static ExplosionProfile CreateExplosionProfile(
		float _fragmentRadius,
		float _fragmentDamage,
		float _blastRadius,
		float _blastDamage)
	{
		ExplosionProfile profile = ScriptableObject.CreateInstance<ExplosionProfile>();
		var serialized = new SerializedObject(profile);
		serialized.FindProperty("m_RadiusMeters").floatValue = _fragmentRadius;
		serialized.FindProperty("m_DamageAtCenter").floatValue = _fragmentDamage;
		serialized.FindProperty("m_BlastRadiusMeters").floatValue = _blastRadius;
		serialized.FindProperty("m_BlastDamageAtCenter").floatValue = _blastDamage;
		serialized.FindProperty("m_BlastNormalThreshold01").floatValue = 0.2f;
		serialized.FindProperty("m_BlastSevereThreshold01").floatValue = 0.75f;
		serialized.ApplyModifiedPropertiesWithoutUndo();
		return profile;
	}

	private static ExplosionHit MakeBlastHit(float _dose, BlastHeightZone _height)
	{
		return new ExplosionHit(
			0f,
			100f,
			Vector3.zero,
			Vector3.zero,
			Vector3.up,
			Vector3.up,
			DamageSourceType.Fragment,
			null,
			null,
			0,
			null,
			_dose,
			0.2f,
			0.75f,
			_height,
			true,
			1L,
			6f,
			3f);
	}

	private static int CountInjuries(UnitHealth _health, string _definitionId)
	{
		int count = 0;
		for (int i = 0; i < _health.InjuryCount; i++)
		{
			if (_health.TryGetInjury(i, out InjuryUiEntry injury) &&
			    string.Equals(injury.DefinitionId, _definitionId, StringComparison.Ordinal))
			{
				count++;
			}
		}

		return count;
	}
}

