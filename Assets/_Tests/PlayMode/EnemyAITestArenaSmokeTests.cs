using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class EnemyAITestArenaSmokeTests
{
	private const string c_ScenePath = "Assets/Scenes/Tests/EnemyAITestArena.unity";

	[UnityTest]
	public IEnumerator Scene_SpawnsTargetAndEnemy_AndTargetIsInvulnerable()
	{
		SceneManager.LoadScene(c_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;
		yield return new WaitForSeconds(1f);

		EnemyAITestArenaController controller = Object.FindAnyObjectByType<EnemyAITestArenaController>();
		Assert.That(controller, Is.Not.Null);

		GameObject target = GameObject.Find("PlayerTarget_Invulnerable");
		Assert.That(target, Is.Not.Null);

		DamageableTarget damageable = target.GetComponent<DamageableTarget>();
		Assert.That(damageable, Is.Not.Null);
		Assert.That(damageable.IsInvulnerable, Is.True);

		float before = damageable.CurrentHealth;
		damageable.ApplyDamage(25f, target.transform.position, Vector3.up, Vector3.forward, null);
		Assert.That(damageable.CurrentHealth, Is.EqualTo(before));

		Assert.That(GameObject.Find("EnemyAI_01"), Is.Not.Null);
	}
}
