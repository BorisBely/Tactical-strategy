using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class SquadCombatOverlayPlayModeTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";

	private readonly List<GameObject> m_Spawned = new List<GameObject>(4);
	private GameObject m_UnitPrefab;
	private GameObject m_SystemObject;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		SceneManager.LoadScene(k_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		m_UnitPrefab = FindInActiveScene("UnitTemplate");
		Assert.That(m_UnitPrefab, Is.Not.Null);

		m_SystemObject = new GameObject("SquadSystem_OverlayTest");
		m_SystemObject.AddComponent<SquadSystem>();
		yield return null;
	}

	[TearDown]
	public void TearDown()
	{
		RtsUnitSelectionManager.Instance?.ClearSelection();

		for (int i = 0; i < m_Spawned.Count; i++)
		{
			if (m_Spawned[i] != null)
				Object.Destroy(m_Spawned[i]);
		}

		m_Spawned.Clear();

		if (m_SystemObject != null)
			Object.DestroyImmediate(m_SystemObject);

		m_SystemObject = null;
	}

	[UnityTest]
	public IEnumerator Overlay_BuildsCardAndSquadMarker()
	{
		RtsUnitMember firstUnit = SpawnUnit(new Vector3(0f, 0f, -8f));
		RtsUnitMember secondUnit = SpawnUnit(new Vector3(3f, 0f, -8f));
		yield return null;
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		UnitId firstId = system.EnsureUnitId(firstUnit);
		UnitId secondId = system.EnsureUnitId(secondUnit);

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { firstId, secondId })).IsSuccess, Is.True);

		SquadCombatOverlayController overlay =
			Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include);
		Assert.That(overlay, Is.Not.Null);

		for (int i = 0; i < 60 && !overlay.IsInitialized; i++)
			yield return null;

		Assert.That(overlay.IsInitialized, Is.True);
		Assert.That(overlay.BuiltCardCount, Is.EqualTo(1));
		Assert.That(overlay.SquadMarkerCount, Is.EqualTo(1));

		system.Selection.SelectSquad(system.Repository.GetSquadAt(0).Id);
		yield return null;

		Assert.That(system.Selection.GetSquadState(system.Repository.GetSquadAt(0).Id),
			Is.EqualTo(SquadSelectionState.Full));
		Assert.That(RtsUnitSelectionManager.Instance.SelectedUnitCount, Is.EqualTo(2));
	}

	private RtsUnitMember SpawnUnit(Vector3 _position)
	{
		GameObject gameObject = Object.Instantiate(m_UnitPrefab, _position, Quaternion.identity);
		gameObject.SetActive(true);
		gameObject.name = m_UnitPrefab.name + "_OverlayTestClone";
		m_Spawned.Add(gameObject);
		RtsUnitMember member = gameObject.GetComponentInChildren<RtsUnitMember>();
		Assert.That(member, Is.Not.Null);
		return member;
	}

	private static GameObject FindInActiveScene(string _name)
	{
		GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			Transform[] children = roots[i].GetComponentsInChildren<Transform>(true);
			for (int j = 0; j < children.Length; j++)
			{
				if (children[j].name == _name)
					return children[j].gameObject;
			}
		}

		return null;
	}
}
