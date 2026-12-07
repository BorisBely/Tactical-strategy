using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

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
	public IEnumerator Board_ChangingOneSquad_KeepsOtherCardInstance()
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

		for (int i = 0; i < 60 && spawner.UnitCells.Count < 3; i++)
			yield return null;

		List<UnitId> units = new List<UnitId>(3);
		for (int i = 0; i < spawner.UnitCells.Count && units.Count < 3; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell != null && cell.BoundUnitRoot != null)
				units.Add(UnitPersistentId.EnsureFor(cell.BoundUnitRoot));
		}

		Assert.That(units.Count, Is.GreaterThanOrEqualTo(3));

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { units[0], units[1] })).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { units[2] })).IsSuccess, Is.True);

		SquadId firstSquadId = system.Repository.GetSquadAt(0).Id;
		SquadId secondSquadId = system.Repository.GetSquadAt(1).Id;
		Assert.That(board.TryGetCardRoot(firstSquadId, out RectTransform firstRoot), Is.True);
		Assert.That(board.TryGetCardRoot(secondSquadId, out RectTransform secondRoot), Is.True);

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.RemoveUnits(new[] { units[1] })).IsSuccess, Is.True);

		Assert.That(board.TryGetCardRoot(firstSquadId, out RectTransform rebuiltRoot), Is.True);
		Assert.That(board.TryGetCardRoot(secondSquadId, out RectTransform untouchedRoot), Is.True);
		Assert.That(untouchedRoot, Is.SameAs(secondRoot));
		Assert.That(rebuiltRoot, Is.Not.SameAs(firstRoot));
		Assert.That(board.BuiltCardCount, Is.EqualTo(2));
	}

	[UnityTest]
	public IEnumerator Board_RightClickUnitMenu_RemovesUnitToFreeMission()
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

		for (int i = 0; i < 60 && spawner.UnitCells.Count < 2; i++)
			yield return null;

		List<UnitId> units = new List<UnitId>(2);
		for (int i = 0; i < spawner.UnitCells.Count && units.Count < 2; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell != null && cell.BoundUnitRoot != null)
				units.Add(UnitPersistentId.EnsureFor(cell.BoundUnitRoot));
		}

		Assert.That(units.Count, Is.GreaterThanOrEqualTo(2));

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(units)).IsSuccess, Is.True);

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);

		SquadBoardUnitDrag unitDrag = cardRoot.GetComponentInChildren<SquadBoardUnitDrag>(true);
		Assert.That(unitDrag, Is.Not.Null);

		PointerEventData click = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Right,
			position = ScreenPoint(unitDrag.transform as RectTransform)
		};
		ExecuteEvents.Execute(unitDrag.gameObject, click, ExecuteEvents.pointerClickHandler);

		Assert.That(SquadContextMenuController.IsVisible, Is.True);
		Assert.That(SquadContextMenuController.TryClickItem("Убрать в свободные"), Is.True);
		yield return null;

		Assert.That(system.Repository.GetSquad(squadId).UnitCount, Is.EqualTo(1));

		List<UnitId> freeUnits = new List<UnitId>(4);
		system.MissionRoster.GetFreeMissionUnits(system.Repository, freeUnits);
		Assert.That(freeUnits, Does.Contain(unitDrag.UnitId));
	}

	private static Vector2 ScreenPoint(RectTransform _rect)
	{
		if (_rect == null)
			return Vector2.zero;

		Canvas canvas = _rect.GetComponentInParent<Canvas>();
		Camera camera = canvas != null ? canvas.worldCamera : null;
		return RectTransformUtility.WorldToScreenPoint(
			camera,
			_rect.TransformPoint(_rect.rect.center));
	}

	[UnityTest]
	public IEnumerator Acceptance_NineUnitsInSquad_SplitIntoFourFourOne()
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

		List<UnitId> units = new List<UnitId>();
		for (int i = 0; i < spawner.UnitCells.Count && units.Count < 9; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell != null && cell.BoundUnitRoot != null)
				units.Add(UnitPersistentId.EnsureFor(cell.BoundUnitRoot));
		}

		while (units.Count < 9)
			units.Add(UnitId.New());

		SquadSystem system = SquadSystem.Instance;
		SquadOperationResult result = system.Commands.Execute(
			SquadOperationRequest.CreateSquad(units));

		Assert.That(result.IsSuccess, Is.True);

		SquadDefinition squad = system.Repository.GetSquadAt(0);
		Assert.That(squad, Is.Not.Null);
		Assert.That(squad.SubgroupCount, Is.EqualTo(3));
		Assert.That(squad.Subgroups[0].UnitCount, Is.EqualTo(4));
		Assert.That(squad.Subgroups[1].UnitCount, Is.EqualTo(4));
		Assert.That(squad.Subgroups[2].UnitCount, Is.EqualTo(1));
		Assert.That(board.BuiltCardCount, Is.EqualTo(1));
	}

	[UnityTest]
	public IEnumerator ReserveSearch_HidesNonMatchingUnits()
	{
		MissionPrepSquadBoardController board =
			Object.FindAnyObjectByType<MissionPrepSquadBoardController>(FindObjectsInactive.Include);
		Assert.That(board, Is.Not.Null);

		for (int i = 0; i < 60 && !board.IsInitialized; i++)
			yield return null;

		MissionPrepSquadSpawner spawner =
			Object.FindAnyObjectByType<MissionPrepSquadSpawner>(FindObjectsInactive.Include);
		Assert.That(spawner, Is.Not.Null);

		for (int i = 0; i < 60 && spawner.UnitCells.Count == 0; i++)
			yield return null;

		int initiallyVisible = 0;
		for (int i = 0; i < spawner.UnitCells.Count; i++)
		{
			if (spawner.UnitCells[i] != null && spawner.UnitCells[i].gameObject.activeSelf)
				initiallyVisible++;
		}

		Assert.That(initiallyVisible, Is.GreaterThan(0));

		board.SetReserveSearch("__no_such_unit__");
		yield return null;

		for (int i = 0; i < spawner.UnitCells.Count; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell != null && !cell.IsInsideSeatSlot)
				Assert.That(cell.gameObject.activeSelf, Is.False);
		}

		board.SetReserveSearch(string.Empty);
		yield return null;

		int visibleAfterReset = 0;
		for (int i = 0; i < spawner.UnitCells.Count; i++)
		{
			if (spawner.UnitCells[i] != null && spawner.UnitCells[i].gameObject.activeSelf)
				visibleAfterReset++;
		}

		Assert.That(visibleAfterReset, Is.EqualTo(initiallyVisible));
	}
	[UnityTest]
	public IEnumerator ReserveClickAndAddButton_MovesUnitToMission()
	{
		MissionPrepSquadBoardController board =
			Object.FindAnyObjectByType<MissionPrepSquadBoardController>(FindObjectsInactive.Include);
		Assert.That(board, Is.Not.Null);

		for (int i = 0; i < 60 && !board.IsInitialized; i++)
			yield return null;

		MissionPrepSquadSpawner spawner =
			Object.FindAnyObjectByType<MissionPrepSquadSpawner>(FindObjectsInactive.Include);
		Assert.That(spawner, Is.Not.Null);

		for (int i = 0; i < 60 && spawner.UnitCells.Count == 0; i++)
			yield return null;

		MissionPrepUnitCellView cell = spawner.UnitCells[0];
		Assert.That(cell, Is.Not.Null);
		Assert.That(cell.BoundUnitRoot, Is.Not.Null);

		Button clickArea = cell.GetComponentInChildren<Button>(true);
		Assert.That(clickArea, Is.Not.Null);
		clickArea.onClick.Invoke();
		yield return null;

		Assert.That(board.ReserveSelectionCount, Is.EqualTo(1));

		UnitId unitId = UnitPersistentId.EnsureFor(cell.BoundUnitRoot);
		board.AddSelectedReserveToMission();
		yield return null;

		Assert.That(SquadSystem.Instance.MissionRoster.ContainsUnit(unitId), Is.True);
		Assert.That(board.ReserveSelectionCount, Is.EqualTo(0));
		Assert.That(cell.gameObject.activeSelf, Is.False);
	}
	[UnityTest]
	public IEnumerator StartMission_LeavesOnlyMissionUnitsActive()
	{
		MissionPrepSquadBoardController board =
			Object.FindAnyObjectByType<MissionPrepSquadBoardController>(FindObjectsInactive.Include);
		Assert.That(board, Is.Not.Null);

		for (int i = 0; i < 60 && !board.IsInitialized; i++)
			yield return null;

		MissionPrepSquadSpawner spawner =
			Object.FindAnyObjectByType<MissionPrepSquadSpawner>(FindObjectsInactive.Include);
		Assert.That(spawner, Is.Not.Null);

		for (int i = 0; i < 60 && spawner.UnitCells.Count < 2; i++)
			yield return null;

		Assert.That(spawner.UnitCells.Count, Is.GreaterThanOrEqualTo(2));

		GameObject selectedRoot = spawner.UnitCells[0].BoundUnitRoot;
		GameObject reserveRoot = spawner.UnitCells[1].BoundUnitRoot;
		Assert.That(selectedRoot, Is.Not.Null);
		Assert.That(reserveRoot, Is.Not.Null);

		SquadSystem system = SquadSystem.Instance;
		UnitId selectedId = UnitPersistentId.EnsureFor(selectedRoot);

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.AddUnitsToMission(new[] { selectedId })).IsSuccess, Is.True);

		system.SetMissionEditorOpen(false);
		MissionPrepScreenBindings.Instance.SetMissionPrepWindowOpen(false);
		yield return null;

		Assert.That(selectedRoot.activeSelf, Is.True);
		Assert.That(reserveRoot.activeSelf, Is.False);
		Assert.That(system.Repository.TryGetMembership(selectedId, out _), Is.False);

		system.Selection.SelectUnit(selectedId);
		yield return null;

		Assert.That(RtsUnitSelectionManager.Instance.SelectedUnitCount, Is.EqualTo(1));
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
