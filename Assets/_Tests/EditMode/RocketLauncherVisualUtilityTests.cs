using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class RocketLauncherVisualUtilityTests
{
	#region Constants
	private const string c_DisposablePrefabPath =
		"Assets/Prefabs/Weapons/RocketLaunchers/Equipped/Equipped_DisposableLauncher.prefab";
	private const string c_RpgPrefabPath =
		"Assets/Prefabs/Weapons/RocketLaunchers/Equipped/Equipped_Rpg7.prefab";
	#endregion

	#region Tests
	[Test]
	public void Disposable_ApplyUnloaded_KeepsAllLauncherMeshPartsVisible()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(c_DisposablePrefabPath);
		Assert.That(prefab, Is.Not.Null, "Missing disposable launcher prefab: " + c_DisposablePrefabPath);

		GameObject instance = Object.Instantiate(prefab);
		try
		{
			RocketLauncherVisualUtility.ApplyLoadedRocketVisual(instance, false);

			string[] expectedParts =
			{
				"SM_Wep_RocketLauncher_01",
				"SM_Wep_RocketLauncher_Handle_01",
				"SM_Wep_RocketLauncher_Handle_02",
				"polySurface801",
			};

			for (int i = 0; i < expectedParts.Length; i++)
			{
				Transform part = FindChildRecursive(instance.transform, expectedParts[i]);
				Assert.That(part, Is.Not.Null, "Missing disposable visual part: " + expectedParts[i]);
				Assert.That(part.gameObject.activeSelf, Is.True,
					$"Disposable visual part '{expectedParts[i]}' was hidden by ApplyLoadedRocketVisual(false)");
			}
		}
		finally
		{
			Object.DestroyImmediate(instance);
		}
	}

	[Test]
	public void Rpg7_ApplyLoadedState_TogglesRocketSocketAndKeepsBodyVisible()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(c_RpgPrefabPath);
		Assert.That(prefab, Is.Not.Null, "Missing RPG launcher prefab: " + c_RpgPrefabPath);

		GameObject instance = Object.Instantiate(prefab);
		try
		{
			Transform socket = RocketLauncherVisualUtility.FindRocketSocket(instance.transform);
			Transform body = FindChildRecursive(instance.transform, "SM_Wep_RPG_01");
			Assert.That(socket, Is.Not.Null, "RPG RocketSocket not found");
			Assert.That(body, Is.Not.Null, "RPG body mesh not found");

			RocketLauncherVisualUtility.ApplyLoadedRocketVisual(instance, false);
			Assert.That(socket.gameObject.activeSelf, Is.False, "RocketSocket must hide when unloaded");
			Assert.That(body.gameObject.activeSelf, Is.True, "RPG body must stay visible when unloaded");

			RocketLauncherVisualUtility.ApplyLoadedRocketVisual(instance, true);
			Assert.That(socket.gameObject.activeSelf, Is.True, "RocketSocket must show when loaded");
			Assert.That(body.gameObject.activeSelf, Is.True, "RPG body must stay visible when loaded");
		}
		finally
		{
			Object.DestroyImmediate(instance);
		}
	}
	#endregion

	#region Helpers
	private static Transform FindChildRecursive(Transform _root, string _name)
	{
		if (_root == null)
			return null;

		Transform[] children = _root.GetComponentsInChildren<Transform>(true);
		for (int i = 0; i < children.Length; i++)
		{
			if (children[i] != null && children[i].name == _name)
				return children[i];
		}

		return null;
	}
	#endregion
}
