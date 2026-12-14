using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Stage 5 contract: armor mitigation, injury roll tables, deterioration math.
/// </summary>
public sealed class HealthContractTests
{
	private GameObject m_Root;
	private UnitArmor m_Armor;

	[SetUp]
	public void SetUp()
	{
		m_Root = new GameObject("HealthRoot");
		m_Armor = m_Root.AddComponent<UnitArmor>();
	}

	[TearDown]
	public void TearDown()
	{
		if (m_Root != null)
			Object.DestroyImmediate(m_Root);
	}

	private static AmmoDefinition MakeAmmo()
	{
		return ScriptableObject.CreateInstance<AmmoDefinition>();
	}

	[Test]
	public void AmmoDamageSource_IsRoutedByInjuryResolver()
	{
		AmmoDefinition ammo = MakeAmmo();
		Assert.That(ammo.DamageSource, Is.EqualTo(DamageSourceType.Bullet));

		FieldInfo sourceField = typeof(AmmoDefinition).GetField(
			"m_DamageSource", BindingFlags.NonPublic | BindingFlags.Instance);
		Assert.That(sourceField, Is.Not.Null);
		sourceField.SetValue(ammo, DamageSourceType.Fragment);
		Assert.That(ammo.DamageSource, Is.EqualTo(DamageSourceType.Fragment));

		GameObject root = new GameObject("InjuryResolverSourceRoot");
		try
		{
			root.AddComponent<DamageableTarget>();
			InjuryResolver resolver = root.AddComponent<InjuryResolver>();
			MethodInfo resolve = typeof(InjuryResolver).GetMethod(
				"ResolveDamageSource", BindingFlags.NonPublic | BindingFlags.Instance);
			Assert.That(resolve, Is.Not.Null);
			Assert.That(resolve.Invoke(resolver, new object[] { ammo }),
				Is.EqualTo(DamageSourceType.Fragment));
		}
		finally
		{
			Object.DestroyImmediate(root);
		}
	}

	[Test]
	public void WakeUp_DoesNotReviveDeadUnit()
	{
		GameObject root = new GameObject("ConsciousnessDeadRoot");
		try
		{
			UnitHealth health = root.AddComponent<UnitHealth>();
			UnitConsciousness consciousness = root.AddComponent<UnitConsciousness>();
			consciousness.EnterUnconscious();
			health.EnterDead();

			Assert.That(consciousness.IsTargetable, Is.False);
			consciousness.WakeUp();
			Assert.That(consciousness.IsConscious, Is.False);
			Assert.That(consciousness.IsTargetable, Is.False);
		}
		finally
		{
			Object.DestroyImmediate(root);
		}
	}

	[Test]
	public void Armor_NoArmor_NeverProtects()
	{
		m_Armor.ClearArmor();
		Assert.That(m_Armor.HasArmor, Is.False);
		ArmorMitigationResult result = m_Armor.TryMitigateBullet(BodyPartType.Chest, MakeAmmo());
		Assert.That(result.WasProtected, Is.False);
	}

	[Test]
	public void Armor_LightCoversChestOnly()
	{
		m_Armor.SetArmor(UnitArmorType.Light, true);
		Assert.That(m_Armor.HasArmor, Is.True);
		ArmorMitigationResult head = m_Armor.TryMitigateBullet(BodyPartType.Head, MakeAmmo());
		Assert.That(head.WasProtected, Is.False);
	}

	[Test]
	public void Armor_TakesDurabilityDamage_UntilDestroyed()
	{
		m_Armor.SetArmor(UnitArmorType.Heavy, true);
		bool everProtected = false;
		for (int i = 0; i < 500 && !m_Armor.IsDestroyed; i++)
		{
			ArmorMitigationResult result = m_Armor.TryMitigateBullet(BodyPartType.Chest, MakeAmmo());
			everProtected |= result.WasProtected;
		}

		Assert.That(everProtected, Is.True, "heavy chest must protect at least once in 500 hits");
		Assert.That(m_Armor.IsDestroyed, Is.True, "durability must deplete under sustained fire");
		ArmorMitigationResult after = m_Armor.TryMitigateBullet(BodyPartType.Chest, MakeAmmo());
		Assert.That(after.WasProtected, Is.False, "destroyed armor protects nothing");
	}

	[Test]
	public void Armor_NullAmmo_NeverProtects()
	{
		m_Armor.SetArmor(UnitArmorType.Heavy, true);
		ArmorMitigationResult result = m_Armor.TryMitigateBullet(BodyPartType.Chest, null);
		Assert.That(result.WasProtected, Is.False);
	}

	[Test]
	public void InjuryRoll_SingleEntryTables_AreDeterministic()
	{
		InjuryUiEntry neck = InjuryRollTable.Roll(BodyPartType.Neck, DamageSourceType.Bullet);
		Assert.That(neck.StatusLocalizationKey, Is.EqualTo("health.injury.neck_bleeding"));
		Assert.That(neck.Source, Is.EqualTo(DamageSourceType.Bullet));

		InjuryUiEntry abdomen = InjuryRollTable.Roll(BodyPartType.Abdomen, DamageSourceType.Bullet);
		Assert.That(abdomen.StatusLocalizationKey, Is.EqualTo("health.injury.internal_bleeding"));

		InjuryUiEntry leftArm = InjuryRollTable.Roll(BodyPartType.LeftArm, DamageSourceType.Bullet);
		Assert.That(leftArm.StatusLocalizationKey, Is.EqualTo("health.injury.left_arm_bleeding"));
	}

	[Test]
	public void InjuryRoll_UnknownPart_FallsBackToGenericWound()
	{
		InjuryUiEntry fallback = InjuryRollTable.Roll(BodyPartType.Unknown, DamageSourceType.Bullet);
		Assert.That(fallback.StatusLocalizationKey, Is.EqualTo("health.injury.generic_wound"));
	}

	[Test]
	public void InjuryRoll_BluntSource_UsesBluntTable()
	{
		InjuryUiEntry blunt = InjuryRollTable.Roll(BodyPartType.Chest, DamageSourceType.Blunt);
		Assert.That(blunt.Source, Is.EqualTo(DamageSourceType.Blunt));
		Assert.That(blunt.StatusLocalizationKey, Is.EqualTo("health.injury.vehicle_bruise")
			.Or.EqualTo("health.injury.vehicle_soft_tissue"));

		InjuryUiEntry severe = InjuryRollTable.RollBlunt(BodyPartType.Chest, true);
		Assert.That(severe.StatusLocalizationKey, Is.EqualTo("health.injury.vehicle_crush_chest")
			.Or.EqualTo("health.injury.vehicle_polytrauma"));
	}

	[Test]
	public void Deterioration_StabilizedRate_NeverExceedsBase()
	{
		InjuryUiEntry injury = InjuryRollTable.Roll(BodyPartType.Chest, DamageSourceType.Bullet);
		float baseRate = InjuryDeteriorationTable.GetPressurePerSecond(injury);
		float stabilized = InjuryDeteriorationTable.GetStabilizedPressurePerSecond(injury);
		Assert.That(baseRate, Is.GreaterThanOrEqualTo(0f));
		Assert.That(stabilized, Is.LessThanOrEqualTo(baseRate));
	}

	[Test]
	public void Deterioration_FallbackRate_DecreasesWithPriority()
	{
		Assert.That(InjuryDeteriorationTable.GetFallbackPressurePerSecond(5), Is.GreaterThan(
			InjuryDeteriorationTable.GetFallbackPressurePerSecond(50)));
	}
}
