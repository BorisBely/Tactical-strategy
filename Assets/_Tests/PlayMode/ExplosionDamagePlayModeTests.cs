using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class ExplosionDamagePlayModeTests
{
	private ExplosionProfile m_Profile;

	[SetUp]
	public void SetUp()
	{
		m_Profile = ScriptableObject.CreateInstance<ExplosionProfile>();
	}

	[TearDown]
	public void TearDown()
	{
		if (m_Profile != null)
			Object.Destroy(m_Profile);
	}

	[UnityTest]
	public IEnumerator GrenadeBlast_DamagesUnitTarget()
	{
		GameObject target = CreateTarget(new Vector3(0f, 10f, 0f), UnitTeamId.Enemy);
		try
		{
			yield return null;

			DamageableTarget damageable = target.GetComponent<DamageableTarget>();
			int applied = ExplosionDamageService.Apply(new Vector3(0f, 10f, 0f), m_Profile, null);

			Assert.That(applied, Is.EqualTo(1));
			Assert.That(damageable.CurrentHealth, Is.LessThan(damageable.MaxHealth));
		}
		finally
		{
			Object.Destroy(target);
		}
	}

	[UnityTest]
	public IEnumerator GrenadeBlast_IgnoresTargetOutsideRadius()
	{
		GameObject target = CreateTarget(new Vector3(0f, 10f, 30f), UnitTeamId.Enemy);
		try
		{
			yield return null;

			DamageableTarget damageable = target.GetComponent<DamageableTarget>();
			int applied = ExplosionDamageService.Apply(new Vector3(0f, 10f, 0f), m_Profile, null);

			Assert.That(applied, Is.EqualTo(0));
			Assert.That(damageable.CurrentHealth, Is.EqualTo(damageable.MaxHealth));
		}
		finally
		{
			Object.Destroy(target);
		}
	}

	[UnityTest]
	public IEnumerator GrenadeBlast_SuppressesNearbyUnit()
	{
		GameObject target = CreateTarget(new Vector3(3f, 10f, 0f), UnitTeamId.Enemy);
		try
		{
			UnitCombatCondition condition = target.AddComponent<UnitCombatCondition>();
			yield return null;

			ExplosionDamageService.Apply(new Vector3(0f, 10f, 0f), m_Profile, null);

			Assert.That(condition.Suppressed, Is.True);
		}
		finally
		{
			Object.Destroy(target);
		}
	}

	[UnityTest]
	public IEnumerator Explosion_DestroysVehicleHealth()
	{
		GameObject vehicle = new GameObject("VehicleTarget");
		try
		{
			vehicle.transform.position = new Vector3(0f, 10f, 0f);
			vehicle.AddComponent<SphereCollider>().radius = 1f;
			VehicleHealth health = vehicle.AddComponent<VehicleHealth>();
			yield return null;

			ExplosionProfile heavy = ScriptableObject.CreateInstance<ExplosionProfile>();
			try
			{
				typeof(ExplosionProfile)
					.GetField("m_DamageAtCenter", BindingFlags.Instance | BindingFlags.NonPublic)
					.SetValue(heavy, 600f);

				int applied = ExplosionDamageService.Apply(new Vector3(0f, 10f, 0f), heavy, null);

				Assert.That(applied, Is.EqualTo(1));
				Assert.That(health.IsDestroyed, Is.True);
			}
			finally
			{
				Object.Destroy(heavy);
			}
		}
		finally
		{
			Object.Destroy(vehicle);
		}
	}

	private static GameObject CreateTarget(Vector3 _position, UnitTeamId _team)
	{
		GameObject target = new GameObject("Target");
		target.transform.position = _position;
		target.AddComponent<SphereCollider>().radius = 0.5f;
		target.AddComponent<DamageableTarget>().ResetHealth();
		target.AddComponent<UnitTeam>().SetTeam(_team);
		return target;
	}
}
