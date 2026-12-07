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

		if (System.IO.File.Exists(SquadSystem.DefaultMissionPath))
			System.IO.File.Delete(SquadSystem.DefaultMissionPath);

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

	[UnityTest]
	public IEnumerator Board_ReserveDrag_ToSquadSubgroupAndFree()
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

		for (int i = 0; i < 60 && spawner.UnitCells.Count < 4; i++)
			yield return null;

		List<MissionPrepUnitCellView> cells = new List<MissionPrepUnitCellView>(4);
		for (int i = 0; i < spawner.UnitCells.Count && cells.Count < 4; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell != null && cell.BoundUnitRoot != null && !cell.IsVehicleCell)
				cells.Add(cell);
		}

		Assert.That(cells.Count, Is.GreaterThanOrEqualTo(4));

		SquadSystem system = SquadSystem.Instance;
		UnitId targetUnitId = UnitPersistentId.EnsureFor(cells[0].BoundUnitRoot);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { targetUnitId })).IsSuccess, Is.True);

		SquadId targetSquadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(targetSquadId, out RectTransform targetRoot), Is.True);

		MissionPrepSquadBoardDropZone header = FindBoardZone(targetRoot, "SquadCardBody");
		Assert.That(header, Is.Not.Null);
		DragReserveCell(cells[1], header);
		Assert.That(system.Repository.GetSquad(targetSquadId).UnitCount, Is.EqualTo(2));

		Assert.That(board.TryGetCardRoot(targetSquadId, out targetRoot), Is.True);
		MissionPrepSquadBoardDropZone subgroup = null;
		MissionPrepSquadBoardDropZone[] zones =
			targetRoot.GetComponentsInChildren<MissionPrepSquadBoardDropZone>(true);
		for (int i = 0; i < zones.Length; i++)
		{
			if (zones[i] != null && zones[i].transform.name.StartsWith("Subgroup_"))
			{
				subgroup = zones[i];
				break;
			}
		}

		Assert.That(subgroup, Is.Not.Null);
		DragReserveCell(cells[2], subgroup);
		Assert.That(system.Repository.GetSquad(targetSquadId).UnitCount, Is.EqualTo(3));

		MissionPrepSquadBoardDropZone freeZone = board.MissionColumnDropZone;
		Assert.That(freeZone, Is.Not.Null);
		DragReserveCell(cells[3], freeZone);

		List<UnitId> freeUnits = new List<UnitId>(4);
		system.MissionRoster.GetFreeMissionUnits(system.Repository, freeUnits);
		UnitId draggedFreeId = UnitPersistentId.EnsureFor(cells[3].BoundUnitRoot);
		Assert.That(freeUnits, Does.Contain(draggedFreeId));
		SquadDragHintController.Hide();
	}

	private static MissionPrepSquadBoardDropZone FindBoardZone(
		RectTransform _root,
		string _name)
	{
		MissionPrepSquadBoardDropZone[] zones =
			_root.GetComponentsInChildren<MissionPrepSquadBoardDropZone>(true);
		for (int i = 0; i < zones.Length; i++)
		{
			if (zones[i] != null && zones[i].transform.name == _name)
				return zones[i];
		}

		return null;
	}

	private static void DragReserveCell(
		MissionPrepUnitCellView _cell,
		MissionPrepSquadBoardDropZone _target)
	{
		MissionPrepUnitCellDrag source =
			_cell.GetComponentInChildren<MissionPrepUnitCellDrag>(true);
		Assert.That(source, Is.Not.Null);

		PointerEventData data = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Left,
			pointerDrag = source.gameObject,
			position = ScreenPoint(source.transform as RectTransform)
		};
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.beginDragHandler);

		data.dragging = true;
		data.position = ScreenPoint(_target.transform as RectTransform);
		ExecuteEvents.Execute(_target.gameObject, data, ExecuteEvents.pointerEnterHandler);
		ExecuteEvents.Execute(_target.gameObject, data, ExecuteEvents.dropHandler);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);
	}

	[UnityTest]
	public IEnumerator Board_ContextMenuChangesNumberAndSubgroupOrder()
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

		for (int i = 0; i < 60 && spawner.UnitCells.Count < 5; i++)
			yield return null;

		List<UnitId> units = new List<UnitId>(5);
		for (int i = 0; i < spawner.UnitCells.Count && units.Count < 5; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell != null && cell.BoundUnitRoot != null)
				units.Add(UnitPersistentId.EnsureFor(cell.BoundUnitRoot));
		}

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(units)).IsSuccess, Is.True);

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		SquadDefinition squad = system.Repository.GetSquad(squadId);
		int originalNumber = squad.DisplayNumber;
		SubgroupId firstSubgroupId = squad.Subgroups[0].Id;
		SubgroupId secondSubgroupId = squad.Subgroups[1].Id;

		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		PointerEventData rightClick = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Right,
			position = ScreenPoint(cardRoot)
		};
		ExecuteEvents.Execute(cardRoot.gameObject, rightClick, ExecuteEvents.pointerClickHandler);
		Assert.That(SquadContextMenuController.TryClickItem("Номер +1"), Is.True);
		yield return null;
		Assert.That(system.Repository.GetSquad(squadId).DisplayNumber, Is.EqualTo(originalNumber + 1));

		Assert.That(board.TryGetCardRoot(squadId, out cardRoot), Is.True);
		SquadContextMenuTrigger subgroupTrigger = null;
		SquadContextMenuTrigger[] triggers =
			cardRoot.GetComponentsInChildren<SquadContextMenuTrigger>(true);
		for (int i = 0; i < triggers.Length; i++)
		{
			if (triggers[i] != null && triggers[i].transform.name.StartsWith("Subgroup_"))
			{
				subgroupTrigger = triggers[i];
				break;
			}
		}

		Assert.That(subgroupTrigger, Is.Not.Null);
		rightClick.position = ScreenPoint(subgroupTrigger.transform as RectTransform);
		ExecuteEvents.Execute(
			subgroupTrigger.gameObject,
			rightClick,
			ExecuteEvents.pointerClickHandler);

		Assert.That(SquadContextMenuController.TryClickItem("Опустить подгруппу"), Is.True);
		yield return null;

		SquadDefinition reordered = system.Repository.GetSquad(squadId);
		Assert.That(reordered.Subgroups[0].Id, Is.EqualTo(secondSubgroupId));
		Assert.That(reordered.Subgroups[1].Id, Is.EqualTo(firstSubgroupId));
	}

	[UnityTest]
	public IEnumerator Board_CreateSquadCard_SitsLast()
	{
		MissionPrepSquadBoardController board =
			Object.FindAnyObjectByType<MissionPrepSquadBoardController>(FindObjectsInactive.Include);
		Assert.That(board, Is.Not.Null);

		for (int i = 0; i < 60 && !board.IsInitialized; i++)
			yield return null;
		Assert.That(board.IsInitialized, Is.True);

		Transform createCard = FindChildByName(board.transform, "CreateSquadCard");
		Assert.That(createCard, Is.Not.Null);
		Assert.That(createCard.parent, Is.Not.Null);
		Assert.That(createCard.parent.name, Is.EqualTo("SquadCards"));
		Assert.That(createCard.GetSiblingIndex(), Is.EqualTo(createCard.parent.childCount - 1));

		Button createButton = createCard.GetComponent<Button>();
		Assert.That(createButton, Is.Not.Null);
		createButton.onClick.Invoke();
		yield return null;

		Assert.That(board.BuiltCardCount, Is.EqualTo(1));

		Transform createCardAfter = FindChildByName(board.transform, "CreateSquadCard");
		Assert.That(createCardAfter, Is.Not.Null);
		Assert.That(createCardAfter.GetSiblingIndex(), Is.EqualTo(createCardAfter.parent.childCount - 1));
	}

	private static Transform FindChildByName(Transform _root, string _name)
	{
		Transform[] children = _root.GetComponentsInChildren<Transform>(true);
		for (int i = 0; i < children.Length; i++)
		{
			if (children[i] != null && children[i].name == _name)
				return children[i];
		}

		return null;
	}

	[UnityTest]
	public IEnumerator Board_GroupAndRowSelectors_SelectPartsOfSquad()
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

		for (int i = 0; i < 120 && spawner.UnitCells.Count < 13; i++)
			yield return null;

		List<UnitId> units = new List<UnitId>(13);
		for (int i = 0; i < spawner.UnitCells.Count && units.Count < 13; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell != null && cell.BoundUnitRoot != null && !cell.IsVehicleCell)
				units.Add(UnitPersistentId.EnsureFor(cell.BoundUnitRoot));
		}

		Assert.That(units.Count, Is.GreaterThanOrEqualTo(13));

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(units)).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);

		Transform icon = FindChildByName(cardRoot, "SquadIcon");
		Transform groupPlate = FindChildByName(cardRoot, "1Button");
		Transform rowA = FindChildByName(cardRoot, "AButton");
		Transform rowB = FindChildByName(cardRoot, "BButton");
		Assert.That(icon, Is.Not.Null);
		Assert.That(groupPlate, Is.Not.Null);
		Assert.That(rowA, Is.Not.Null);
		Assert.That(rowB, Is.Not.Null);

		groupPlate.GetComponent<Button>().onClick.Invoke();
		yield return null;

		Assert.That(groupPlate.GetComponent<Image>().color, Is.EqualTo(InventoryUiTheme.UnitCellSelected));
		Assert.That(icon.GetComponent<Image>().color, Is.EqualTo(InventoryUiTheme.CellHover));

		rowA.GetComponent<Button>().onClick.Invoke();
		yield return null;

		Assert.That(rowA.GetComponent<Image>().color, Is.EqualTo(InventoryUiTheme.UnitCellSelected));
		Assert.That(groupPlate.GetComponent<Image>().color, Is.EqualTo(InventoryUiTheme.UnitCellSelected));
	}

	[UnityTest]
	public IEnumerator Board_AssignedVehicle_AppearsInCardAndHidesInBase()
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

		for (int i = 0; i < 120 && spawner.UnitCells.Count < 1; i++)
			yield return null;
		for (int i = 0; i < 120 && spawner.VehicleCells.Count < 1; i++)
			yield return null;

		MissionPrepUnitCellView unitCell = spawner.UnitCells[0];
		MissionPrepUnitCellView vehicleCell = spawner.VehicleCells[0];
		Assert.That(unitCell, Is.Not.Null);
		Assert.That(unitCell.BoundUnitRoot, Is.Not.Null);
		Assert.That(vehicleCell, Is.Not.Null);
		Assert.That(vehicleCell.BoundVehicle, Is.Not.Null);

		SquadSystem system = SquadSystem.Instance;
		UnitId unitId = UnitPersistentId.EnsureFor(unitCell.BoundUnitRoot);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { unitId })).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		VehicleId vehicleId = VehiclePersistentId.EnsureFor(vehicleCell.BoundVehicle.gameObject);
		Assert.That(vehicleId.IsEmpty, Is.False);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.AssignVehicle(squadId, vehicleId)).IsSuccess, Is.True);
		yield return null;

		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		Transform vehicleRow = FindChildByName(cardRoot, "SquadVehicleRow");
		Assert.That(vehicleRow, Is.Not.Null);

		Button vehicleRowButton = vehicleRow.GetComponent<Button>();
		Assert.That(vehicleRowButton, Is.Not.Null);
		vehicleRowButton.onClick.Invoke();
		yield return null;

		MissionPrepVehicleSeatSlotView[] seats =
			cardRoot.GetComponentsInChildren<MissionPrepVehicleSeatSlotView>(true);
		Assert.That(seats.Length, Is.GreaterThan(0));
		Assert.That(vehicleCell.gameObject.activeSelf, Is.False);
	}

	[UnityTest]
	public IEnumerator Board_NineReserveUnitsDragToHeader_SplitsIntoFourFourOne()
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

		for (int i = 0; i < 120 && spawner.UnitCells.Count < 9; i++)
			yield return null;

		List<MissionPrepUnitCellView> cells = new List<MissionPrepUnitCellView>(9);
		for (int i = 0; i < spawner.UnitCells.Count && cells.Count < 9; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell != null && cell.BoundUnitRoot != null && !cell.IsVehicleCell)
				cells.Add(cell);
		}

		Assert.That(cells.Count, Is.GreaterThanOrEqualTo(9));

		board.CreateSquadDraft();
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		MissionPrepSquadBoardDropZone header = FindBoardZone(cardRoot, "SquadCardBody");
		Assert.That(header, Is.Not.Null);

		List<UnitId> unitIds = new List<UnitId>(9);
		for (int i = 0; i < 9; i++)
			unitIds.Add(UnitPersistentId.EnsureFor(cells[i].BoundUnitRoot));

		MissionPrepSquadReserveDragPayload payload =
			cells[0].GetComponent<MissionPrepSquadReserveDragPayload>();
		if (payload == null)
			payload = cells[0].gameObject.AddComponent<MissionPrepSquadReserveDragPayload>();
		payload.SetSelection(unitIds);

		DragReserveCell(cells[0], header);

		SquadDefinition squad = system.Repository.GetSquad(squadId);
		Assert.That(squad, Is.Not.Null);
		Assert.That(squad.SubgroupCount, Is.EqualTo(3));
		Assert.That(squad.Subgroups[0].UnitCount, Is.EqualTo(4));
		Assert.That(squad.Subgroups[1].UnitCount, Is.EqualTo(4));
		Assert.That(squad.Subgroups[2].UnitCount, Is.EqualTo(1));
		SquadDragHintController.Hide();
	}

	[UnityTest]
	public IEnumerator Board_ReserveMultiDrag_ToSquadHeader_MovesAllSelected()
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

		for (int i = 0; i < 60 && spawner.UnitCells.Count < 4; i++)
			yield return null;

		List<MissionPrepUnitCellView> cells = new List<MissionPrepUnitCellView>(4);
		for (int i = 0; i < spawner.UnitCells.Count && cells.Count < 4; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell != null && cell.BoundUnitRoot != null && !cell.IsVehicleCell)
				cells.Add(cell);
		}

		Assert.That(cells.Count, Is.GreaterThanOrEqualTo(4));

		SquadSystem system = SquadSystem.Instance;
		UnitId targetUnitId = UnitPersistentId.EnsureFor(cells[0].BoundUnitRoot);
		UnitId firstDragId = UnitPersistentId.EnsureFor(cells[1].BoundUnitRoot);
		UnitId secondDragId = UnitPersistentId.EnsureFor(cells[2].BoundUnitRoot);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { targetUnitId })).IsSuccess, Is.True);

		SquadId targetSquadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(targetSquadId, out RectTransform targetRoot), Is.True);
		MissionPrepSquadBoardDropZone header = FindBoardZone(targetRoot, "SquadCardBody");
		Assert.That(header, Is.Not.Null);

		MissionPrepSquadReserveDragPayload payload =
			cells[1].GetComponent<MissionPrepSquadReserveDragPayload>();
		if (payload == null)
			payload = cells[1].gameObject.AddComponent<MissionPrepSquadReserveDragPayload>();
		payload.SetSelection(new[] { firstDragId, secondDragId });

		DragReserveCell(cells[1], header);

		Assert.That(system.Repository.GetSquad(targetSquadId).UnitCount, Is.EqualTo(3));
		SquadDragHintController.Hide();
	}

	[UnityTest]
	public IEnumerator Board_DragUnitToAnotherSubgroup_MovesUnit()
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

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { units[0] })).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { units[1], units[2] })).IsSuccess, Is.True);

		SquadId targetSquadId = system.Repository.GetSquadAt(0).Id;
		SquadId sourceSquadId = system.Repository.GetSquadAt(1).Id;
		Assert.That(board.TryGetCardRoot(targetSquadId, out RectTransform targetRoot), Is.True);
		Assert.That(board.TryGetCardRoot(sourceSquadId, out RectTransform sourceRoot), Is.True);

		SquadBoardUnitDrag source = sourceRoot.GetComponentInChildren<SquadBoardUnitDrag>(true);
		Assert.That(source, Is.Not.Null);

		MissionPrepSquadBoardDropZone target = null;
		MissionPrepSquadBoardDropZone[] zones =
			targetRoot.GetComponentsInChildren<MissionPrepSquadBoardDropZone>(true);
		for (int i = 0; i < zones.Length; i++)
		{
			if (zones[i] != null && zones[i].transform.name.StartsWith("Subgroup_"))
			{
				target = zones[i];
				break;
			}
		}

		Assert.That(target, Is.Not.Null);
		PointerEventData data = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Left,
			pointerDrag = source.gameObject,
			position = ScreenPoint(source.transform as RectTransform)
		};
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.beginDragHandler);
		data.dragging = true;
		data.position = ScreenPoint(target.transform as RectTransform);
		ExecuteEvents.Execute(target.gameObject, data, ExecuteEvents.dropHandler);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);

		Assert.That(system.Repository.GetSquad(targetSquadId).UnitCount, Is.EqualTo(2));
		Assert.That(system.Repository.GetSquad(sourceSquadId).UnitCount, Is.EqualTo(1));
		SquadDragHintController.Hide();
	}

	[UnityTest]
	public IEnumerator Board_DragWholeSubgroup_MovesToAnotherSquad()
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

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { units[0], units[1] })).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { units[2] })).IsSuccess, Is.True);

		SquadId targetSquadId = system.Repository.GetSquadAt(0).Id;
		SquadId sourceSquadId = system.Repository.GetSquadAt(1).Id;
		SubgroupId sourceSubgroupId = system.Repository.GetSquad(sourceSquadId).Subgroups[0].Id;

		Assert.That(board.TryGetCardRoot(targetSquadId, out RectTransform targetRoot), Is.True);
		Assert.That(board.TryGetCardRoot(sourceSquadId, out RectTransform sourceRoot), Is.True);

		SquadSubgroupDrag source = sourceRoot.GetComponentInChildren<SquadSubgroupDrag>(true);
		Assert.That(source, Is.Not.Null);

		MissionPrepSquadBoardDropZone target = null;
		MissionPrepSquadBoardDropZone[] zones =
			targetRoot.GetComponentsInChildren<MissionPrepSquadBoardDropZone>(true);
		for (int i = 0; i < zones.Length; i++)
		{
			if (zones[i] != null && zones[i].transform.name == "SquadCardBody")
			{
				target = zones[i];
				break;
			}
		}

		Assert.That(target, Is.Not.Null);
		SquadDragHintController.Hide();

		PointerEventData data = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Left,
			pointerDrag = source.gameObject,
			position = ScreenPoint(source.transform as RectTransform)
		};
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.beginDragHandler);

		data.dragging = true;
		data.position = ScreenPoint(target.transform as RectTransform);
		ExecuteEvents.Execute(target.gameObject, data, ExecuteEvents.pointerEnterHandler);
		Assert.That(SquadDragHintController.IsVisible, Is.True);
		Assert.That(SquadDragHintController.Text, Does.Contain("Перенос подгруппы"));

		ExecuteEvents.Execute(target.gameObject, data, ExecuteEvents.dropHandler);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);

		SquadDefinition targetSquad = system.Repository.GetSquad(targetSquadId);
		Assert.That(targetSquad, Is.Not.Null);
		Assert.That(targetSquad.SubgroupCount, Is.EqualTo(2));
		Assert.That(targetSquad.FindSubgroup(sourceSubgroupId), Is.Not.Null);
		Assert.That(targetSquad.UnitCount, Is.EqualTo(3));
	}

	[UnityTest]
	public IEnumerator Board_DragPreview_ShowsCapacityReason()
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

		for (int i = 0; i < 60 && spawner.UnitCells.Count < 5; i++)
			yield return null;

		List<UnitId> units = new List<UnitId>(5);
		for (int i = 0; i < spawner.UnitCells.Count && units.Count < 5; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell != null && cell.BoundUnitRoot != null)
				units.Add(UnitPersistentId.EnsureFor(cell.BoundUnitRoot));
		}

		Assert.That(units.Count, Is.GreaterThanOrEqualTo(5));

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { units[0], units[1], units[2], units[3] })).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { units[4] })).IsSuccess, Is.True);

		SquadId fullSquadId = system.Repository.GetSquadAt(0).Id;
		SquadId sourceSquadId = system.Repository.GetSquadAt(1).Id;
		Assert.That(board.TryGetCardRoot(fullSquadId, out RectTransform fullRoot), Is.True);
		Assert.That(board.TryGetCardRoot(sourceSquadId, out RectTransform sourceRoot), Is.True);

		SquadBoardUnitDrag source = sourceRoot.GetComponentInChildren<SquadBoardUnitDrag>(true);
		Assert.That(source, Is.Not.Null);

		MissionPrepSquadBoardDropZone target = null;
		MissionPrepSquadBoardDropZone[] zones =
			fullRoot.GetComponentsInChildren<MissionPrepSquadBoardDropZone>(true);
		for (int i = 0; i < zones.Length; i++)
		{
			if (zones[i] != null && zones[i].transform.name.StartsWith("Subgroup_"))
			{
				target = zones[i];
				break;
			}
		}

		Assert.That(target, Is.Not.Null);
		SquadDragHintController.Hide();

		PointerEventData data = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Left,
			pointerDrag = source.gameObject,
			dragging = true,
			position = ScreenPoint(target.transform as RectTransform)
		};
		ExecuteEvents.Execute(target.gameObject, data, ExecuteEvents.pointerEnterHandler);

		Assert.That(SquadDragHintController.IsVisible, Is.True);
		Assert.That(SquadDragHintController.Text, Does.Contain("5 из 4"));
		SquadDragHintController.Hide();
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
	public IEnumerator ReserveDragToMissionColumn_AddsFreeUnitCell()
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

		MissionPrepUnitCellView cell = spawner.UnitCells[0];
		Assert.That(cell, Is.Not.Null);
		Assert.That(cell.BoundUnitRoot, Is.Not.Null);

		UnitId unitId = UnitPersistentId.EnsureFor(cell.BoundUnitRoot);
		SquadSystem system = SquadSystem.Instance;
		DragReserveCell(cell, board.MissionColumnDropZone);
		yield return null;

		Assert.That(system.MissionRoster.ContainsUnit(unitId), Is.True);
		Assert.That(cell.gameObject.activeSelf, Is.False);

		Transform freeList = FindChildByName(board.transform, "FreeUnitsList");
		Assert.That(freeList, Is.Not.Null);
		Assert.That(freeList.parent, Is.Not.Null);
		Assert.That(freeList.parent.name, Is.EqualTo("SquadCards"));
		Assert.That(freeList.GetComponentInChildren<MissionPrepUnitCellView>(true), Is.Not.Null);
		Assert.That(freeList.gameObject.activeSelf, Is.True);

		board.CreateSquadDraft();
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		Assert.That(freeList.GetSiblingIndex(), Is.GreaterThan(cardRoot.GetSiblingIndex()));

		Transform createCard = FindChildByName(board.transform, "CreateSquadCard");
		Assert.That(createCard, Is.Not.Null);
		Assert.That(createCard.GetSiblingIndex(), Is.EqualTo(createCard.parent.childCount - 1));
	}

	[UnityTest]
	public IEnumerator CreateSquadCell_DragUnit_CreatesSquadWithUnit()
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

		MissionPrepUnitCellView cell = spawner.UnitCells[0];
		Assert.That(cell, Is.Not.Null);
		Assert.That(cell.BoundUnitRoot, Is.Not.Null);

		Transform createCard = FindChildByName(board.transform, "CreateSquadCard");
		Assert.That(createCard, Is.Not.Null);
		MissionPrepSquadBoardDropZone createZone = createCard.GetComponent<MissionPrepSquadBoardDropZone>();
		Assert.That(createZone, Is.Not.Null);

		UnitId unitId = UnitPersistentId.EnsureFor(cell.BoundUnitRoot);
		SquadSystem system = SquadSystem.Instance;
		DragReserveCell(cell, createZone);
		yield return null;

		Assert.That(system.Repository.Count, Is.EqualTo(1));
		SquadDefinition squad = system.Repository.GetSquadAt(0);
		Assert.That(squad, Is.Not.Null);
		Assert.That(squad.UnitCount, Is.EqualTo(1));
		Assert.That(system.Repository.TryGetMembership(unitId, out _), Is.True);

		Transform createCardAfter = FindChildByName(board.transform, "CreateSquadCard");
		Assert.That(createCardAfter, Is.Not.Null);
		Assert.That(createCardAfter.GetSiblingIndex(), Is.EqualTo(createCardAfter.parent.childCount - 1));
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

	[UnityTest]
	public IEnumerator Window_Reopen_KeepsBoardCardsAndUserPresets()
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

		Assert.That(units.Count, Is.EqualTo(2));

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(units)).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardBefore), Is.True);

		MissionPrepLoadoutCoordinator coordinator = MissionPrepLoadoutCoordinator.Instance;
		Assert.That(coordinator, Is.Not.Null);

		int presetCountBefore = coordinator.GetPresetSlotCount();
		Assert.That(coordinator.TryCreateUserPreset("ReopenPreset", out int userPresetIndex), Is.True);
		int presetCountAfter = coordinator.GetPresetSlotCount();
		Assert.That(presetCountAfter, Is.EqualTo(presetCountBefore + 1));

		MissionPrepScreenController screen =
			Object.FindAnyObjectByType<MissionPrepScreenController>(FindObjectsInactive.Include);
		Assert.That(screen, Is.Not.Null);

		MissionPrepScreenBindings.Instance.SetMissionPrepWindowOpen(false);
		for (int i = 0; i < 60 && screen.gameObject.activeInHierarchy; i++)
			yield return new WaitForSecondsRealtime(0.05f);
		Assert.That(screen.gameObject.activeInHierarchy, Is.False);

		MissionPrepScreenBindings.Instance.SetMissionPrepWindowOpen(true);
		yield return null;
		yield return null;

		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardAfter), Is.True);
		Assert.That(cardAfter, Is.SameAs(cardBefore));
		Assert.That(board.BuiltCardCount, Is.EqualTo(1));
		Assert.That(coordinator.GetPresetSlotCount(), Is.EqualTo(presetCountAfter));
		Assert.That(coordinator.RuntimePresetRegistry.CanRenamePreset(userPresetIndex), Is.True);
	}

	[UnityTest]
	public IEnumerator DragUnitCell_PreservesGrabPointUnderCursor()
	{
		MissionPrepSquadSpawner spawner =
			Object.FindAnyObjectByType<MissionPrepSquadSpawner>(FindObjectsInactive.Include);
		Assert.That(spawner, Is.Not.Null);

		for (int i = 0; i < 60 && spawner.UnitCells.Count < 1; i++)
			yield return null;

		MissionPrepUnitCellView cell = spawner.UnitCells[0];
		Assert.That(cell, Is.Not.Null);
		Assert.That(cell.BoundUnitRoot, Is.Not.Null);

		MissionPrepUnitCellDrag source = cell.GetComponentInChildren<MissionPrepUnitCellDrag>(true);
		Assert.That(source, Is.Not.Null);

		RectTransform cellRect = cell.transform as RectTransform;
		Vector2 cellCenter = ScreenPoint(cellRect);
		Vector2 grabPoint = cellCenter + new Vector2(10f, 7f);

		PointerEventData data = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Left,
			pointerDrag = source.gameObject,
			position = grabPoint,
			pressPosition = grabPoint
		};

		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.beginDragHandler);
		GameObject dragVisualObject = GameObject.Find("UnitCellDragVisual");
		Assert.That(dragVisualObject, Is.Not.Null);

		RectTransform dragVisual = dragVisualObject.transform as RectTransform;
		Assert.That(dragVisual, Is.Not.Null);

		Vector2 visualStart = ScreenPoint(dragVisual);
		Assert.That(Vector2.Distance(visualStart, cellCenter), Is.LessThan(2f));

		data.dragging = true;
		data.position = grabPoint + new Vector2(20f, 0f);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.dragHandler);

		Vector2 visualMoved = ScreenPoint(dragVisual);
		Assert.That(Vector2.Distance(visualMoved, cellCenter + new Vector2(20f, 0f)), Is.LessThan(2f));

		data.position = new Vector2(-100f, -100f);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);
		yield return null;
	}

	[UnityTest]
	public IEnumerator DragUnitCellOverCreateSquad_HighlightsWholeButton()
	{
		MissionPrepSquadBoardController board =
			Object.FindAnyObjectByType<MissionPrepSquadBoardController>(FindObjectsInactive.Include);
		Assert.That(board, Is.Not.Null);

		for (int i = 0; i < 60 && !board.IsInitialized; i++)
			yield return null;

		MissionPrepSquadSpawner spawner =
			Object.FindAnyObjectByType<MissionPrepSquadSpawner>(FindObjectsInactive.Include);
		Assert.That(spawner, Is.Not.Null);

		for (int i = 0; i < 60 && spawner.UnitCells.Count < 1; i++)
			yield return null;

		MissionPrepUnitCellView cell = spawner.UnitCells[0];
		Assert.That(cell, Is.Not.Null);
		Assert.That(cell.BoundUnitRoot, Is.Not.Null);

		MissionPrepUnitCellDrag source = cell.GetComponentInChildren<MissionPrepUnitCellDrag>(true);
		Assert.That(source, Is.Not.Null);

		RectTransform cellRect = cell.transform as RectTransform;
		Vector2 cellCenter = ScreenPoint(cellRect);

		PointerEventData data = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Left,
			pointerDrag = source.gameObject,
			position = cellCenter,
			pressPosition = cellCenter
		};
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.beginDragHandler);

		Transform createCard = FindChildByName(board.transform, "CreateSquadCard");
		Assert.That(createCard, Is.Not.Null);
		RectTransform createRect = createCard as RectTransform;
		MissionPrepSquadBoardDropZone zone = createCard.GetComponent<MissionPrepSquadBoardDropZone>();
		Assert.That(zone, Is.Not.Null);

		data.dragging = true;
		data.position = ScreenPoint(createRect);
		ExecuteEvents.Execute(zone.gameObject, data, ExecuteEvents.pointerEnterHandler);

		Transform overlay = createCard.Find("SquadDropHighlightOverlay");
		Assert.That(overlay, Is.Not.Null);
		Assert.That(overlay.gameObject.activeSelf, Is.True);

		Image overlayImage = overlay.GetComponent<Image>();
		Assert.That(overlayImage, Is.Not.Null);
		Assert.That(overlayImage.color.a, Is.GreaterThan(0.1f));

		RectTransform overlayRect = overlay as RectTransform;
		Assert.That(overlayRect, Is.Not.Null);
		Assert.That(Mathf.Abs(overlayRect.rect.width - createRect.rect.width), Is.LessThan(2f));
		Assert.That(Mathf.Abs(overlayRect.rect.height - createRect.rect.height), Is.LessThan(2f));

		zone.SetDragHighlight(false, true);
		data.position = new Vector2(-100f, -100f);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);
		yield return null;
	}
}
