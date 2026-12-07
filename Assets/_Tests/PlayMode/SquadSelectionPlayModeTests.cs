using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class SquadSelectionPlayModeTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";

	private readonly List<GameObject> m_Spawned = new List<GameObject>(4);
	private GameObject m_UnitPrefab;
	private GameObject m_SystemObject;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_Spawned.Clear();
		SceneManager.LoadScene(k_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(k_ArenaPath));
		Assert.That(RtsUnitSelectionManager.Instance, Is.Not.Null);

		m_UnitPrefab = FindInActiveScene("UnitTemplate");
		Assert.That(m_UnitPrefab, Is.Not.Null);

		m_SystemObject = new GameObject("SquadSystem_Test");
		m_SystemObject.AddComponent<SquadSystem>();
		yield return null;

		Assert.That(SquadSystem.Instance, Is.Not.Null);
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
	public IEnumerator SelectSquad_DrivesRtsSelectionAndState()
	{
		RtsUnitMember firstUnit = SpawnUnit(new Vector3(0f, 0f, -8f));
		RtsUnitMember secondUnit = SpawnUnit(new Vector3(3f, 0f, -8f));
		RtsUnitMember thirdUnit = SpawnUnit(new Vector3(6f, 0f, -8f));
		yield return null;
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		UnitId firstId = system.EnsureUnitId(firstUnit);
		UnitId secondId = system.EnsureUnitId(secondUnit);
		UnitId thirdId = system.EnsureUnitId(thirdUnit);

		SquadOperationResult firstSquadResult = system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { firstId, secondId }));
		SquadOperationResult secondSquadResult = system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { thirdId }));

		Assert.That(firstSquadResult.IsSuccess, Is.True);
		Assert.That(secondSquadResult.IsSuccess, Is.True);

		SquadDefinition firstSquad = system.Repository.GetSquadAt(0);
		SquadDefinition secondSquad = system.Repository.GetSquadAt(1);

		system.Selection.SelectSquad(firstSquad.Id);
		yield return null;

		Assert.That(RtsUnitSelectionManager.Instance.SelectedUnitCount, Is.EqualTo(2));
		Assert.That(system.Selection.GetSquadState(firstSquad.Id), Is.EqualTo(SquadSelectionState.Full));
		Assert.That(system.Selection.GetSquadState(secondSquad.Id), Is.EqualTo(SquadSelectionState.None));

		List<RtsUnitMember> recipients = new List<RtsUnitMember>();
		system.Selection.CopyOrderRecipients(recipients);

		Assert.That(recipients.Count, Is.EqualTo(2));
		Assert.That(recipients, Does.Contain(firstUnit));
		Assert.That(recipients, Does.Contain(secondUnit));
	}

	[UnityTest]
	public IEnumerator ExternalWorldSelection_UpdatesSquadStates()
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

		SquadDefinition squad = system.Repository.GetSquadAt(0);
		RtsUnitSelectionManager.Instance.SetSelection(new List<RtsUnitMember> { firstUnit });
		yield return null;

		Assert.That(system.Selection.GetSquadState(squad.Id), Is.EqualTo(SquadSelectionState.Partial));
		Assert.That(system.Selection.IsSelected(firstId), Is.True);
		Assert.That(system.Selection.IsSelected(secondId), Is.False);
	}

	[UnityTest]
	public IEnumerator Selection_SurvivesReorganization()
	{
		RtsUnitMember firstUnit = SpawnUnit(new Vector3(0f, 0f, -8f));
		RtsUnitMember secondUnit = SpawnUnit(new Vector3(3f, 0f, -8f));
		RtsUnitMember thirdUnit = SpawnUnit(new Vector3(6f, 0f, -8f));
		yield return null;
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		UnitId firstId = system.EnsureUnitId(firstUnit);
		UnitId secondId = system.EnsureUnitId(secondUnit);
		UnitId thirdId = system.EnsureUnitId(thirdUnit);

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { firstId, secondId })).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { thirdId })).IsSuccess, Is.True);

		SquadDefinition firstSquad = system.Repository.GetSquadAt(0);
		SquadDefinition secondSquad = system.Repository.GetSquadAt(1);

		system.Selection.SelectSquad(firstSquad.Id);
		yield return null;

		SquadCommandService commands = system.Commands;
		commands.Context = SquadEditingContext.Battle;

		SquadOperationResult moveResult = commands.Execute(SquadOperationRequest.MoveUnits(
			new[] { secondId },
			secondSquad.Id,
			secondSquad.Subgroups[0].Id));

		Assert.That(moveResult.IsSuccess, Is.True);
		Assert.That(RtsUnitSelectionManager.Instance.SelectedUnitCount, Is.EqualTo(2));
		Assert.That(system.Selection.IsSelected(secondId), Is.True);
		Assert.That(system.Selection.GetSquadState(firstSquad.Id), Is.EqualTo(SquadSelectionState.Full));
		Assert.That(system.Selection.GetSquadState(secondSquad.Id), Is.EqualTo(SquadSelectionState.Partial));
	}

	[UnityTest]
	public IEnumerator UnconsciousUnit_BecomesUnavailableAndLeavesSelection()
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

		SquadDefinition squad = system.Repository.GetSquadAt(0);
		system.Selection.SelectSquad(squad.Id);
		yield return null;

		UnitConsciousness consciousness = firstUnit.GetComponentInChildren<UnitConsciousness>(true);
		Assert.That(consciousness, Is.Not.Null);
		consciousness.EnterUnconscious();
		yield return null;

		Assert.That(system.Selection.IsSelected(firstId), Is.False);
		Assert.That(system.Selection.IsSelected(secondId), Is.True);
		Assert.That(system.Selection.GetUnitState(firstId), Is.EqualTo(SquadSelectionState.Unavailable));
		Assert.That(system.Selection.GetSquadState(squad.Id), Is.EqualTo(SquadSelectionState.Full));
		Assert.That(RtsUnitSelectionManager.Instance.SelectedUnitCount, Is.EqualTo(1));

		consciousness.WakeUp();
		yield return null;

		Assert.That(system.Selection.GetUnitState(firstId), Is.EqualTo(SquadSelectionState.None));
		Assert.That(system.Selection.GetSquadState(squad.Id), Is.EqualTo(SquadSelectionState.Partial));
	}

	[UnityTest]
	public IEnumerator DeadUnit_IsRemovedFromSquadWithoutPolling()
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

		SquadDefinition squad = system.Repository.GetSquadAt(0);
		system.Selection.SelectSquad(squad.Id);
		yield return null;

		UnitHealth health = firstUnit.GetComponentInChildren<UnitHealth>(true);
		Assert.That(health, Is.Not.Null);
		health.EnterDead();
		yield return null;

		Assert.That(system.Repository.GetSquad(squad.Id).UnitCount, Is.EqualTo(1));
		Assert.That(system.Selection.IsSelected(firstId), Is.False);
		Assert.That(system.Selection.IsSelected(secondId), Is.True);
		Assert.That(RtsUnitSelectionManager.Instance.SelectedUnitCount, Is.EqualTo(1));
	}

	private RtsUnitMember SpawnUnit(Vector3 _position)
	{
		GameObject gameObject = Object.Instantiate(m_UnitPrefab, _position, Quaternion.identity);
		gameObject.SetActive(true);
		gameObject.name = m_UnitPrefab.name + "_SelectionTestClone";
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
