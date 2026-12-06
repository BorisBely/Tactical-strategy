using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class MissionPrepSquadBoardPlayModeTests
{
	private const string k_ScenePath = "Assets/Scenes/SampleScene.unity";

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		LogAssert.ignoreFailingMessages = true;
		SceneManager.LoadScene(k_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		Assert.That(MissionPrepScreenBindings.Instance, Is.Not.Null);

		MissionPrepScreenBindings.Instance.SetMissionPrepWindowOpen(true);
		yield return null;
		yield return null;
	}

	[TearDown]
	public void TearDown()
	{
		if (MissionPrepScreenBindings.Instance != null)
			MissionPrepScreenBindings.Instance.SetMissionPrepWindowOpen(false);

		if (SquadSystem.Instance != null)
			SquadSystem.Instance.Repository.Clear();

		LogAssert.ignoreFailingMessages = false;
	}

	[UnityTest]
	public IEnumerator Board_InitializesAndBuildsCardForNewSquad()
	{
		MissionPrepSquadBoardController board =
			Object.FindAnyObjectByType<MissionPrepSquadBoardController>(FindObjectsInactive.Include);

		Assert.That(board, Is.Not.Null);

		for (int i = 0; i < 60 && !board.IsInitialized; i++)
			yield return null;

		Assert.That(board.IsInitialized, Is.True);
		Assert.That(SquadSystem.Instance, Is.Not.Null);
		Assert.That(board.BuiltCardCount, Is.EqualTo(0));

		board.CreateSquadDraft();
		yield return null;

		Assert.That(SquadSystem.Instance.Repository.Count, Is.EqualTo(1));
		Assert.That(board.BuiltCardCount, Is.EqualTo(1));
	}

	[UnityTest]
	public IEnumerator Board_HidesUnitFromReserveAfterDrop()
	{
		MissionPrepSquadBoardController board =
			Object.FindAnyObjectByType<MissionPrepSquadBoardController>(FindObjectsInactive.Include);

		Assert.That(board, Is.Not.Null);

		for (int i = 0; i < 60 && !board.IsInitialized; i++)
			yield return null;

		Assert.That(board.IsInitialized, Is.True);

		MissionPrepSquadSpawner spawner =
			Object.FindAnyObjectByType<MissionPrepSquadSpawner>(FindObjectsInactive.Include);
		Assert.That(spawner, Is.Not.Null);

		for (int i = 0; i < 60 && spawner.UnitCells.Count == 0; i++)
			yield return null;

		Assert.That(spawner.UnitCells.Count, Is.GreaterThan(0));

		MissionPrepUnitCellView cell = spawner.UnitCells[0];
		Assert.That(cell, Is.Not.Null);
		Assert.That(cell.BoundUnitRoot, Is.Not.Null);

		SquadSystem system = SquadSystem.Instance;
		UnitId unitId = UnitPersistentId.EnsureFor(cell.BoundUnitRoot);

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { unitId })).IsSuccess, Is.True);
		yield return null;

		SquadDefinition squad = system.Repository.GetSquadAt(0);
		Assert.That(squad, Is.Not.Null);
		Assert.That(squad.UnitCount, Is.EqualTo(1));

		MissionPrepSquadReserveState state = cell.GetComponent<MissionPrepSquadReserveState>();
		Assert.That(state, Is.Not.Null);
		Assert.That(state.Hidden, Is.True);
		Assert.That(cell.gameObject.activeSelf, Is.False);
		Assert.That(board.BuiltCardCount, Is.EqualTo(1));
	}
}
