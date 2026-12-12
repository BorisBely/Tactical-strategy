using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class ExplosionDamageTests
{
	private ExplosionProfile m_Profile;

	[SetUp]
	public void SetUp()
	{
		m_Profile = CreateProfile(10f, 100f, DamageSourceType.Fragment);
	}

	[TearDown]
	public void TearDown()
	{
		if (m_Profile != null)
			Object.DestroyImmediate(m_Profile);
	}

	[Test]
	public void EvaluateDamage_LinearFalloff_HitsCenterAndEdge()
	{
		Assert.That(m_Profile.EvaluateDamage(0f), Is.EqualTo(100f).Within(0.01f));
		Assert.That(m_Profile.EvaluateDamage(5f), Is.EqualTo(50f).Within(0.01f));
		Assert.That(m_Profile.EvaluateDamage(10f), Is.EqualTo(0f).Within(0.01f));
		Assert.That(m_Profile.EvaluateDamage(11f), Is.EqualTo(0f).Within(0.01f));
	}

	[Test]
	public void Apply_DamagesHpTargetInsideRadius()
	{
		GameObject target = CreateTarget(new Vector3(0f, 500f, 0f), UnitTeamId.Enemy);
		try
		{
			DamageableTarget damageable = target.GetComponent<DamageableTarget>();
			int applied = ExplosionDamageService.Apply(new Vector3(0f, 500f, 0f), m_Profile, null);

			Assert.That(applied, Is.EqualTo(1));
			Assert.That(damageable.CurrentHealth, Is.LessThan(100f));
			Assert.That(damageable.CurrentHealth, Is.GreaterThanOrEqualTo(0f));
		}
		finally
		{
			Object.DestroyImmediate(target);
		}
	}

	[Test]
	public void Apply_SkipsTargetOutsideRadius()
	{
		GameObject target = CreateTarget(new Vector3(0f, 500f, 20f), UnitTeamId.Enemy);
		try
		{
			DamageableTarget damageable = target.GetComponent<DamageableTarget>();
			int applied = ExplosionDamageService.Apply(new Vector3(0f, 500f, 0f), m_Profile, null);

			Assert.That(applied, Is.EqualTo(0));
			Assert.That(damageable.CurrentHealth, Is.EqualTo(100f));
		}
		finally
		{
			Object.DestroyImmediate(target);
		}
	}

	[Test]
	public void Apply_WallBlocksFragments()
	{
		GameObject target = CreateTarget(new Vector3(0f, 500f, 5f), UnitTeamId.Enemy);
		GameObject wall = null;
		try
		{
			wall = new GameObject("Wall");
			wall.transform.position = new Vector3(0f, 500f, 2.5f);
			BoxCollider wallCollider = wall.AddComponent<BoxCollider>();
			wallCollider.size = new Vector3(3f, 3f, 0.2f);
			Physics.SyncTransforms();

			DamageableTarget damageable = target.GetComponent<DamageableTarget>();
			int applied = ExplosionDamageService.Apply(new Vector3(0f, 500f, 0f), m_Profile, null);

			Assert.That(applied, Is.EqualTo(0));
			Assert.That(damageable.CurrentHealth, Is.EqualTo(100f));
		}
		finally
		{
			if (wall != null)
				Object.DestroyImmediate(wall);
			Object.DestroyImmediate(target);
		}
	}

	[Test]
	public void WouldHitFriendly_RespectsTeam()
	{
		GameObject shooter = new GameObject("Shooter");
		GameObject ally = CreateTarget(new Vector3(0f, 500f, 0f), UnitTeamId.Player);
		GameObject enemy = CreateTarget(new Vector3(4f, 500f, 0f), UnitTeamId.Enemy);
		ExplosionProfile enemyOnly = CreateProfile(3f, 10f, DamageSourceType.Fragment);
		try
		{
			shooter.AddComponent<UnitTeam>().SetTeam(UnitTeamId.Player);

			Assert.That(
				ExplosionDamageService.WouldHitFriendly(new Vector3(0f, 500f, 0f), m_Profile, shooter),
				Is.True);
			Assert.That(
				ExplosionDamageService.WouldHitFriendly(new Vector3(4f, 500f, 0f), enemyOnly, shooter),
				Is.False);
		}
		finally
		{
			Object.DestroyImmediate(enemyOnly);
			Object.DestroyImmediate(enemy);
			Object.DestroyImmediate(ally);
			Object.DestroyImmediate(shooter);
		}
	}

	[Test]
	public void Apply_DamagesSelfAndAllies_RealisticFriendlyFire()
	{
		GameObject shooter = CreateTarget(new Vector3(0f, 500f, 0f), UnitTeamId.Player);
		try
		{
			DamageableTarget damageable = shooter.GetComponent<DamageableTarget>();
			int applied = ExplosionDamageService.Apply(new Vector3(0f, 500f, 0f), m_Profile, shooter);

			Assert.That(applied, Is.EqualTo(1));
			Assert.That(damageable.CurrentHealth, Is.LessThan(100f));
		}
		finally
		{
			Object.DestroyImmediate(shooter);
		}
	}

	[Test]
	public void Apply_SuppressesUnitInBlastRadius()
	{
		GameObject target = CreateTarget(new Vector3(0f, 500f, 0f), UnitTeamId.Enemy);
		try
		{
			UnitCombatCondition condition = target.AddComponent<UnitCombatCondition>();
			ExplosionDamageService.Apply(new Vector3(0f, 500f, 0f), m_Profile, null);

			Assert.That(condition.Suppressed, Is.True);
		}
		finally
		{
			Object.DestroyImmediate(target);
		}
	}

	[Test]
	public void VehicleHealth_DestroyedByExplosion()
	{
		GameObject vehicle = new GameObject("Vehicle");
		try
		{
			vehicle.transform.position = new Vector3(0f, 500f, 0f);
			vehicle.AddComponent<SphereCollider>().radius = 1f;
			VehicleHealth health = vehicle.AddComponent<VehicleHealth>();
			health.ResetHealth();
			Physics.SyncTransforms();

			ExplosionProfile heavyProfile = CreateProfile(10f, 600f, DamageSourceType.Explosive);
			try
			{
				int applied = ExplosionDamageService.Apply(new Vector3(0f, 500f, 0f), heavyProfile, null);

				Assert.That(applied, Is.EqualTo(1));
				Assert.That(health.IsDestroyed, Is.True);
			}
			finally
			{
				Object.DestroyImmediate(heavyProfile);
			}
		}
		finally
		{
			Object.DestroyImmediate(vehicle);
		}
	}

	[Test]
	public void Apply_InjuryUnit_GetsFragmentInjury()
	{
		GameObject unit = new GameObject("InjuryUnit");
		try
		{
			unit.transform.position = new Vector3(0f, 500f, 0f);
			unit.AddComponent<DamageableTarget>();
			UnitHealth health = unit.AddComponent<UnitHealth>();
			unit.AddComponent<InjuryResolver>();

			GameObject chest = new GameObject("Chest");
			chest.transform.SetParent(unit.transform, false);
			chest.AddComponent<CapsuleCollider>().radius = 0.4f;
			chest.AddComponent<UnitBodyHitZone>();
			Physics.SyncTransforms();

			int applied = ExplosionDamageService.Apply(new Vector3(0f, 500f, 0f), m_Profile, null);

			Assert.That(applied, Is.EqualTo(1));
			Assert.That(health.InjuryCount, Is.GreaterThan(0));
		}
		finally
		{
			Object.DestroyImmediate(unit);
		}
	}

	[Test]
	public void GrenadeLauncherPlanner_ProducesShortControlledSeries()
	{
		WeaponDefinition weapon = ScriptableObject.CreateInstance<WeaponDefinition>();
		try
		{
			var so = new SerializedObject(weapon);
			so.FindProperty("m_WeaponClass").enumValueIndex = (int)WeaponClassType.AutomaticGrenadeLauncher;
			SerializedProperty modes = so.FindProperty("m_AvailableFireModes");
			modes.arraySize = 1;
			modes.GetArrayElementAtIndex(0).enumValueIndex = (int)WeaponFireMode.FullAuto;
			so.ApplyModifiedPropertiesWithoutUndo();

			WeaponFireDisciplinePlan plan = WeaponFireDisciplinePlanner.CreatePlan(
				weapon,
				WeaponFireMode.Auto,
				WeaponFireDisciplineMode.Auto,
				120f,
				null,
				null,
				null,
				true);

			Assert.That(plan.Profile, Is.EqualTo(WeaponFireDisciplineProfileKind.Grenade));
			Assert.That(plan.SeriesShotCount, Is.InRange(1, 2));
			Assert.That(plan.SeriesPauseSeconds, Is.GreaterThanOrEqualTo(1f));
		}
		finally
		{
			Object.DestroyImmediate(weapon);
		}
	}

	private static GameObject CreateTarget(Vector3 _position, UnitTeamId _team)
	{
		GameObject target = new GameObject("Target");
		target.transform.position = _position;
		target.AddComponent<SphereCollider>().radius = 0.5f;
		target.AddComponent<DamageableTarget>().ResetHealth();
		target.AddComponent<UnitTeam>().SetTeam(_team);
		Physics.SyncTransforms();
		return target;
	}

	private static ExplosionProfile CreateProfile(float _radius, float _damage, DamageSourceType _source)
	{
		ExplosionProfile profile = ScriptableObject.CreateInstance<ExplosionProfile>();
		var so = new SerializedObject(profile);
		so.FindProperty("m_RadiusMeters").floatValue = _radius;
		so.FindProperty("m_DamageAtCenter").floatValue = _damage;
		so.FindProperty("m_DamageSource").enumValueIndex = (int)_source;
		so.ApplyModifiedPropertiesWithoutUndo();
		return profile;
	}
}
