using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

[Category("Long")]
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
	public IEnumerator Board_RightClickUnitMenu_RemovesUnitToReserve()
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
		Assert.That(SquadContextMenuController.TryClickItem("В резерв"), Is.True);
		yield return null;

		Assert.That(system.Repository.GetSquad(squadId).UnitCount, Is.EqualTo(1));
		Assert.That(system.Repository.ContainsUnit(unitDrag.UnitId), Is.False);
		Assert.That(system.MissionRoster.ContainsUnit(unitDrag.UnitId), Is.False);
	}

	[UnityTest]
	public IEnumerator Board_ReserveDrag_ToSquadSubgroup_AndMissionColumnCreatesSquad()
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

		MissionPrepSquadBoardDropZone firstSlot = FindBoardZone(targetRoot, "EmptySlot");
		Assert.That(firstSlot, Is.Not.Null);
		DragReserveCell(cells[1], firstSlot);
		Assert.That(system.Repository.GetSquad(targetSquadId).UnitCount, Is.EqualTo(2));

		Assert.That(board.TryGetCardRoot(targetSquadId, out targetRoot), Is.True);
		MissionPrepSquadBoardDropZone secondSlot = FindBoardZone(targetRoot, "EmptySlot");
		Assert.That(secondSlot, Is.Not.Null);
		DragReserveCell(cells[2], secondSlot);
		Assert.That(system.Repository.GetSquad(targetSquadId).UnitCount, Is.EqualTo(3));

		Transform createCard = FindChildByName(board.transform, "CreateSquadCard");
		Assert.That(createCard, Is.Not.Null);
		MissionPrepSquadBoardDropZone createZone = createCard.GetComponent<MissionPrepSquadBoardDropZone>();
		Assert.That(createZone, Is.Not.Null);
		UnitId newSquadUnitId = UnitPersistentId.EnsureFor(cells[3].BoundUnitRoot);
		DragReserveCell(cells[3], createZone);

		Assert.That(system.Repository.Count, Is.EqualTo(2));
		Assert.That(system.Repository.TryGetMembership(newSquadUnitId, out SquadMembership membership), Is.True);
		Assert.That(membership.SquadId, Is.Not.EqualTo(targetSquadId));
		Assert.That(system.MissionRoster.ContainsUnit(newSquadUnitId), Is.True);
		Assert.That(cells[3].gameObject.activeSelf, Is.False);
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

	private static MissionPrepSquadBoardDropZone FindZoneByRole(
		Transform _root,
		SquadBoardDropTargetRole _role)
	{
		if (_root == null)
			return null;

		MissionPrepSquadBoardDropZone[] zones =
			_root.GetComponentsInChildren<MissionPrepSquadBoardDropZone>(true);
		for (int i = 0; i < zones.Length; i++)
		{
			if (zones[i] != null && zones[i].TargetRole == _role)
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

	private static void DragReserveCellToSeat(
		MissionPrepUnitCellView _cell,
		MissionPrepVehicleSeatSlotView _seat)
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
		data.position = ScreenPoint(_seat.transform as RectTransform);
		ExecuteEvents.Execute(_seat.gameObject, data, ExecuteEvents.pointerEnterHandler);
		ExecuteEvents.Execute(_seat.gameObject, data, ExecuteEvents.dropHandler);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);
	}

	[UnityTest]
	public IEnumerator Board_ContextMenuChangesNumberAndSubgroupRemoveUsesInlineButton()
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
		int unitsBeforeRemove = system.Repository.GetSquad(squadId).UnitCount;
		rightClick.position = ScreenPoint(subgroupTrigger.transform as RectTransform);
		ExecuteEvents.Execute(
			subgroupTrigger.gameObject,
			rightClick,
			ExecuteEvents.pointerClickHandler);

		Assert.That(SquadContextMenuController.IsVisible, Is.False);
		Transform removeButton = FindChildByName(cardRoot, "SubgroupRemoveButton");
		Assert.That(removeButton, Is.Not.Null);
		Assert.That(removeButton.gameObject.activeSelf, Is.True);
		Assert.That(removeButton.GetComponent<Button>(), Is.Not.Null);

		removeButton.GetComponent<Button>().onClick.Invoke();
		yield return null;

		SquadDefinition afterRemove = system.Repository.GetSquad(squadId);
		Assert.That(afterRemove, Is.Not.Null);
		Assert.That(afterRemove.UnitCount, Is.LessThan(unitsBeforeRemove));
		Assert.That(afterRemove.FindSubgroup(firstSubgroupId), Is.Null);
		Assert.That(afterRemove.FindSubgroup(secondSubgroupId), Is.Not.Null);
	}

	[UnityTest]
	public IEnumerator Board_SubgroupDrag_OnlyStartsFromNumberPlate()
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
			if (cell != null && cell.BoundUnitRoot != null && !cell.IsVehicleCell)
				units.Add(UnitPersistentId.EnsureFor(cell.BoundUnitRoot));
		}

		Assert.That(units.Count, Is.EqualTo(2));

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(units)).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);

		Transform group = FindChildByName(cardRoot, "Subgroup_1");
		Assert.That(group, Is.Not.Null);
		Assert.That(group.GetComponent<SquadSubgroupDrag>(), Is.Null);

		Transform plate = FindSubgroupPlate(group);
		Assert.That(plate, Is.Not.Null);
		Assert.That(plate.GetComponent<SquadSubgroupDrag>(), Is.Not.Null);
	}

	[UnityTest]
	public IEnumerator Board_SubgroupDragToMissionColumn_DoesNotCreateSquad()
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
			if (cell != null && cell.BoundUnitRoot != null && !cell.IsVehicleCell)
				units.Add(UnitPersistentId.EnsureFor(cell.BoundUnitRoot));
		}

		Assert.That(units.Count, Is.EqualTo(2));

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(units)).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);

		Transform group = FindChildByName(cardRoot, "Subgroup_1");
		Assert.That(group, Is.Not.Null);
		Transform plate = FindSubgroupPlate(group);
		Assert.That(plate, Is.Not.Null);

		SquadSubgroupDrag source = plate.GetComponent<SquadSubgroupDrag>();
		Assert.That(source, Is.Not.Null);
		MissionPrepSquadBoardDropZone missionZone = board.MissionColumnDropZone;
		Assert.That(missionZone, Is.Not.Null);

		PointerEventData data = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Left,
			pointerDrag = source.gameObject,
			position = ScreenPoint(plate as RectTransform)
		};
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.beginDragHandler);
		GameObject dragVisual = GameObject.Find("SquadSubgroupDragVisual");
		Assert.That(dragVisual, Is.Not.Null);
		RectTransform visualRect = dragVisual.transform as RectTransform;
		Assert.That(visualRect, Is.Not.Null);
		Assert.That(visualRect.rect.width, Is.GreaterThan(50f));

		data.dragging = true;
		data.position = ScreenPoint(missionZone.transform as RectTransform);
		ExecuteEvents.Execute(missionZone.gameObject, data, ExecuteEvents.pointerEnterHandler);
		ExecuteEvents.Execute(missionZone.gameObject, data, ExecuteEvents.dropHandler);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);
		yield return null;

		SquadDefinition squad = system.Repository.GetSquad(squadId);
		Assert.That(squad, Is.Not.Null);
		Assert.That(squad.UnitCount, Is.EqualTo(2));
		Assert.That(system.Repository.Count, Is.EqualTo(1));
		SquadDragHintController.Hide();
	}

	[UnityTest]
	public IEnumerator Board_UnitDragFromSquad_ToMissionFreeArea_CreatesNewSquadWithoutHighlight()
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
			if (cell != null && cell.BoundUnitRoot != null && !cell.IsVehicleCell)
				units.Add(UnitPersistentId.EnsureFor(cell.BoundUnitRoot));
		}

		Assert.That(units.Count, Is.EqualTo(2));

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(units)).IsSuccess, Is.True);
		yield return null;

		SquadId sourceSquadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(sourceSquadId, out RectTransform cardRoot), Is.True);

		SquadBoardUnitDrag source = cardRoot.GetComponentInChildren<SquadBoardUnitDrag>(true);
		Assert.That(source, Is.Not.Null);
		UnitId draggedUnitId = source.UnitId;
		MissionPrepSquadBoardDropZone missionZone = board.MissionColumnDropZone;
		Assert.That(missionZone, Is.Not.Null);
		RectTransform createCard = FindChildByName(board.transform, "CreateSquadCard") as RectTransform;
		Assert.That(createCard, Is.Not.Null);

		PointerEventData data = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Left,
			pointerDrag = source.gameObject,
			position = ScreenPoint(source.transform as RectTransform)
		};
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.beginDragHandler);
		Assert.That(SquadBoardDragContext.IsTargetAllowed(missionZone), Is.True);
		Assert.That(missionZone.transform.Find("SquadCompatibleHighlightOverlay"), Is.Null);
		Assert.That(missionZone.transform.Find("SquadDropHighlightOverlay"), Is.Null);

		Vector2 freePoint = FreeAreaPointBelowCreateCard(missionZone, createCard);
		AssertRaycastHitsDropZone(freePoint, missionZone);

		data.dragging = true;
		data.position = freePoint;
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.dragHandler);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);
		yield return null;

		Assert.That(system.Repository.TryGetMembership(draggedUnitId, out SquadMembership membership), Is.True);
		Assert.That(membership.SquadId, Is.Not.EqualTo(sourceSquadId));
		Assert.That(system.Repository.GetSquad(membership.SquadId).UnitCount, Is.EqualTo(1));
		Assert.That(system.Repository.GetSquad(sourceSquadId).UnitCount, Is.EqualTo(1));
		Assert.That(system.MissionRoster.ContainsUnit(draggedUnitId), Is.True);
		Assert.That(missionZone.transform.Find("SquadCompatibleHighlightOverlay"), Is.Null);
		SquadDragHintController.Hide();
	}

	[UnityTest]
	public IEnumerator Board_UnitAndEmptySlot_UseDistinctBackgrounds()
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

		for (int i = 0; i < 60 && spawner.UnitCells.Count < 1; i++)
			yield return null;

		MissionPrepUnitCellView spawnCell = spawner.UnitCells[0];
		Assert.That(spawnCell, Is.Not.Null);
		Assert.That(spawnCell.BoundUnitRoot, Is.Not.Null);

		SquadSystem system = SquadSystem.Instance;
		UnitId unitId = UnitPersistentId.EnsureFor(spawnCell.BoundUnitRoot);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { unitId })).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);

		Transform group = FindChildByName(cardRoot, "Subgroup_1");
		Transform unitButton = FindChildByName(cardRoot, "UnitButton");
		Transform emptySlot = FindChildByName(cardRoot, "EmptySlot");
		Assert.That(group, Is.Not.Null);
		Assert.That(unitButton, Is.Not.Null);
		Assert.That(emptySlot, Is.Not.Null);
		Assert.That(group.GetComponent<Image>().color, Is.EqualTo(MissionPrepSquadBoardController.SquadCellBackgroundColor));
		Assert.That(unitButton.GetComponent<Image>().color, Is.EqualTo(MissionPrepSquadBoardController.SquadCellIdleColor));
		Assert.That(emptySlot.GetComponent<Image>().color.a, Is.GreaterThan(0f));
		Assert.That(emptySlot.GetComponent<Image>().color.a, Is.LessThan(0.1f));
		Assert.That(FindChildByName(cardRoot, "SquadCardHeader"), Is.Not.Null);
		Assert.That(FindChildByName(unitButton, "UnitName"), Is.Not.Null);

		Transform icon = FindChildByName(cardRoot, "SquadIcon");
		Assert.That(icon, Is.Not.Null);
		Canvas.ForceUpdateCanvases();
		Vector3[] iconCorners = new Vector3[4];
		Vector3[] unitCorners = new Vector3[4];
		(icon as RectTransform).GetWorldCorners(iconCorners);
		(unitButton as RectTransform).GetWorldCorners(unitCorners);
		Assert.That(
			iconCorners[1].y,
			Is.EqualTo(unitCorners[1].y).Within(0.5f),
			"squad icon top must align with first unit top");

		Button unitButtonComponent = unitButton.GetComponent<Button>();
		Assert.That(unitButtonComponent, Is.Not.Null);
		Assert.That(unitButtonComponent.colors.highlightedColor.r, Is.GreaterThan(0.99f));
		Assert.That(unitButtonComponent.colors.pressedColor.r, Is.GreaterThan(0.8f));
	}

	[UnityTest]
	public IEnumerator Board_VehicleRow_ShowsVehicleNameAndSeatSummary()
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

		string expectedName = VehicleCellDisplayBinder.ResolveVehicleName(vehicleCell.BoundVehicle);
		Assert.That(vehicleCell.UnitNameText, Is.Not.Null);
		Assert.That(vehicleCell.UnitNameText.text, Is.EqualTo(expectedName));
		Assert.That(vehicleCell.UnitPresetText, Is.Not.Null);
		Assert.That(vehicleCell.UnitPresetText.text, Does.Contain("мест"));

		SquadSystem system = SquadSystem.Instance;
		UnitId unitId = UnitPersistentId.EnsureFor(unitCell.BoundUnitRoot);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { unitId })).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		VehicleId vehicleId = VehiclePersistentId.EnsureFor(vehicleCell.BoundVehicle.gameObject);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.AssignVehicle(squadId, vehicleId)).IsSuccess, Is.True);
		yield return null;

		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		Transform vehicleRow = FindChildByName(cardRoot, "SquadVehicleRow");
		Assert.That(vehicleRow, Is.Not.Null);
		bool nameFound = false;
		bool seatsFound = false;
		TextMeshProUGUI[] texts = vehicleRow.GetComponentsInChildren<TextMeshProUGUI>(true);
		for (int i = 0; i < texts.Length; i++)
		{
			if (texts[i] == null)
				continue;

			if (texts[i].text == expectedName)
				nameFound = true;
			if (!string.IsNullOrEmpty(texts[i].text) && texts[i].text.Contains("мест"))
				seatsFound = true;
		}

		Assert.That(nameFound, Is.True, "vehicle row must show vehicle name");
		Assert.That(seatsFound, Is.True, "vehicle row must show seat summary");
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

	private static void AssertAvailableGroupHeaderOrder(InventoryPanelView _panel)
	{
		Assert.That(_panel, Is.Not.Null);
		Transform content = _panel.SlotsContainerTransform;
		Assert.That(content, Is.Not.Null);

		List<string> expected = new List<string>();
		MissionPrepAvailableEquipmentGroup? lastGroup = null;
		for (int i = 0; i < _panel.Slots.Count; i++)
		{
			InventorySlotView slot = _panel.Slots[i];
			MissionPrepAvailableEquipmentGroup group =
				MissionPrepAvailableEquipmentGroupClassifier.GetGroup(slot != null && slot.HasItem ? slot.Data.Definition : null);
			if (!lastGroup.HasValue || lastGroup.Value != group)
			{
				expected.Add(MissionPrepAvailableEquipmentGroupClassifier.GetObjectName(group));
				lastGroup = group;
			}
		}

		List<string> actual = new List<string>();
		for (int i = 0; i < content.childCount; i++)
		{
			Transform child = content.GetChild(i);
			if (child == null || !child.gameObject.activeSelf)
				continue;
			if (child.GetComponent<InventoryPanelSectionHeader>() != null)
				actual.Add(child.name);
		}

		Assert.That(actual, Is.EqualTo(expected));
	}

	private static Transform FindSubgroupPlate(Transform _groupRoot)
	{
		if (_groupRoot == null)
			return null;

		for (int i = 0; i < _groupRoot.childCount; i++)
		{
			Transform child = _groupRoot.GetChild(i);
			if (child == null || child.name == "SubgroupRemoveButton")
				continue;

			if (child.GetComponent<Button>() != null)
				return child;
		}

		return null;
	}

	[UnityTest]
	public IEnumerator Board_GroupSelectors_SelectPartsOfSquad()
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

		List<UnitId> units = new List<UnitId>(9);
		for (int i = 0; i < spawner.UnitCells.Count && units.Count < 9; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell != null && cell.BoundUnitRoot != null && !cell.IsVehicleCell)
				units.Add(UnitPersistentId.EnsureFor(cell.BoundUnitRoot));
		}

		Assert.That(units.Count, Is.GreaterThanOrEqualTo(9));

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(units)).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);

		Transform icon = FindChildByName(cardRoot, "SquadIcon");
		Transform groupPlate = FindChildByName(cardRoot, "1Button");
		Assert.That(icon, Is.Not.Null);
		Assert.That(groupPlate, Is.Not.Null);
		Assert.That(FindChildByName(cardRoot, "AButton"), Is.Null);
		Assert.That(FindChildByName(cardRoot, "BButton"), Is.Null);

		groupPlate.GetComponent<Button>().onClick.Invoke();
		yield return null;

		Image cardImage = cardRoot.GetComponent<Image>();
		Assert.That(cardImage, Is.Not.Null);
		Assert.That(cardImage.color, Is.EqualTo(InventoryUiTheme.PanelBackground));
		Assert.That(groupPlate.GetComponent<Image>().color, Is.EqualTo(MissionPrepSquadBoardController.SquadCellSelectedColor));
		Assert.That(icon.GetComponent<Image>().color, Is.EqualTo(MissionPrepSquadBoardController.SquadCellIdleColor));

		icon.GetComponent<Button>().onClick.Invoke();
		yield return null;

		Assert.That(cardImage.color, Is.EqualTo(InventoryUiTheme.UnitCellSelected));
		Assert.That(groupPlate.GetComponent<Image>().color, Is.EqualTo(MissionPrepSquadBoardController.SquadCellIdleColor));
		Assert.That(icon.GetComponent<Image>().color, Is.EqualTo(MissionPrepSquadBoardController.SquadCellIdleColor));

		Outline cardOutline = cardRoot.GetComponent<Outline>();
		Assert.That(cardOutline, Is.Not.Null);
		Assert.That(cardOutline.effectColor.a, Is.LessThan(0.01f));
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
	public IEnumerator Board_AssignedVehicle_CanBeUnassignedAndReplaced()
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

		for (int i = 0; i < 120 && (spawner.UnitCells.Count < 1 || spawner.VehicleCells.Count < 2); i++)
			yield return null;

		MissionPrepUnitCellView unitCell = spawner.UnitCells[0];
		MissionPrepUnitCellView firstVehicleCell = spawner.VehicleCells[0];
		MissionPrepUnitCellView secondVehicleCell = spawner.VehicleCells[1];
		Assert.That(unitCell, Is.Not.Null);
		Assert.That(firstVehicleCell, Is.Not.Null);
		Assert.That(secondVehicleCell, Is.Not.Null);

		SquadSystem system = SquadSystem.Instance;
		UnitId unitId = UnitPersistentId.EnsureFor(unitCell.BoundUnitRoot);
		VehicleId firstVehicle = VehiclePersistentId.EnsureFor(firstVehicleCell.BoundVehicle.gameObject);
		VehicleId secondVehicle = VehiclePersistentId.EnsureFor(secondVehicleCell.BoundVehicle.gameObject);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { unitId })).IsSuccess, Is.True);

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.AssignVehicle(squadId, firstVehicle)).IsSuccess, Is.True);
		yield return null;

		MissionPrepScreenBindings.Instance.SetMissionPrepWindowOpen(false);
		yield return null;
		yield return null;
		MissionPrepScreenBindings.Instance.SetMissionPrepWindowOpen(true);
		yield return null;
		yield return null;

		SquadOperationPreview unassignPreview = system.Commands.Preview(
			SquadOperationRequest.UnassignVehicle(squadId));
		Assert.That(unassignPreview.CanApply, Is.True);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.UnassignVehicle(squadId)).IsSuccess, Is.True);
		Assert.That(system.Repository.GetSquad(squadId).AssignedVehicle.HasValue, Is.False);

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.AssignVehicle(squadId, firstVehicle)).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.AssignVehicle(squadId, secondVehicle)).IsSuccess, Is.True);
		Assert.That(system.Repository.GetSquad(squadId).AssignedVehicle, Is.EqualTo(secondVehicle));
		Assert.That(system.Repository.VehicleSeats.CountVehicle(firstVehicle), Is.EqualTo(0));
		Assert.That(system.Repository.VehicleSeats.CountVehicle(secondVehicle), Is.EqualTo(1));
	}

	[UnityTest]
	public IEnumerator Board_AddSubgroupButton_HidesAtSquadLimit()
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

		List<UnitId> units = new List<UnitId>(9);
		for (int i = 0; i < spawner.UnitCells.Count && units.Count < 9; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell != null && cell.BoundUnitRoot != null && !cell.IsVehicleCell)
				units.Add(UnitPersistentId.EnsureFor(cell.BoundUnitRoot));
		}

		Assert.That(units.Count, Is.EqualTo(9));

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(units)).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		Assert.That(system.Repository.GetSquad(squadId).UnitCount, Is.EqualTo(9));
		Assert.That(system.Repository.GetSquad(squadId).SubgroupCount, Is.EqualTo(3));
		Assert.That(FindChildByName(cardRoot, "AddRowSubgroupButton"), Is.Null);
		Assert.That(FindChildByName(cardRoot, "AddSubgroupButton"), Is.Null);
		Transform[] descendants = cardRoot.GetComponentsInChildren<Transform>(true);
		for (int i = 0; i < descendants.Length; i++)
			Assert.That(descendants[i].name, Is.Not.EqualTo("EmptySlot"));
	}

	[UnityTest]
	public IEnumerator Board_EmptyGroups_ShowSingleNextSlot()
	{
		MissionPrepSquadBoardController board =
			Object.FindAnyObjectByType<MissionPrepSquadBoardController>(FindObjectsInactive.Include);
		Assert.That(board, Is.Not.Null);

		for (int i = 0; i < 60 && !board.IsInitialized; i++)
			yield return null;
		Assert.That(board.IsInitialized, Is.True);

		board.CreateSquadDraft();
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		for (int i = 0; i < 3; i++)
			Assert.That(system.Commands.Execute(SquadOperationRequest.AddSubgroup(squadId)).IsSuccess, Is.True);
		yield return null;

		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		for (int i = 1; i <= 3; i++)
		{
			Transform group = FindChildByName(cardRoot, "Subgroup_" + i);
			Assert.That(group, Is.Not.Null);
			Transform[] descendants = group.GetComponentsInChildren<Transform>(true);
			int emptyCount = 0;
			for (int j = 0; j < descendants.Length; j++)
			{
				if (descendants[j].name == "EmptySlot")
					emptyCount++;
			}

			Assert.That(emptyCount, Is.EqualTo(1), $"subgroup {i}");
		}
	}

	[UnityTest]
	public IEnumerator Board_VehicleCapacity_HidesExtraUnitSlots()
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

		for (int i = 0; i < 120 && (spawner.UnitCells.Count < 6 || spawner.VehicleCells.Count < 1); i++)
			yield return null;

		List<UnitId> units = new List<UnitId>(6);
		for (int i = 0; i < spawner.UnitCells.Count && units.Count < 6; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell != null && cell.BoundUnitRoot != null && !cell.IsVehicleCell)
				units.Add(UnitPersistentId.EnsureFor(cell.BoundUnitRoot));
		}

		Assert.That(units.Count, Is.EqualTo(6));
		MissionPrepUnitCellView vehicleCell = spawner.VehicleCells[0];
		Assert.That(vehicleCell, Is.Not.Null);
		VehicleId vehicleId = VehiclePersistentId.EnsureFor(vehicleCell.BoundVehicle.gameObject);

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(units)).IsSuccess, Is.True);
		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.AssignVehicle(squadId, vehicleId)).IsSuccess, Is.True);
		yield return null;

		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		Assert.That(FindChildByName(cardRoot, "AddRowSubgroupButton"), Is.Null);
		Transform[] descendants = cardRoot.GetComponentsInChildren<Transform>(true);
		for (int i = 0; i < descendants.Length; i++)
			Assert.That(descendants[i].name, Is.Not.EqualTo("EmptySlot"));
	}

	[UnityTest]
	public IEnumerator Board_CardAddButtons_AddSubgroupAndExposeVehicleSquare()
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

		SquadSystem system = SquadSystem.Instance;
		UnitId unitId = UnitPersistentId.EnsureFor(cell.BoundUnitRoot);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { unitId })).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);

		Transform rowAdd = FindChildByName(cardRoot, "AddRowSubgroupButton");
		Assert.That(rowAdd, Is.Not.Null);
		Button rowAddButton = rowAdd.GetComponent<Button>();
		Assert.That(rowAddButton, Is.Not.Null);
		Assert.That(rowAdd.GetComponent<MissionPrepSquadBoardDropZone>(), Is.Not.Null);
		LayoutElement rowAddLayout = rowAdd.GetComponent<LayoutElement>();
		Assert.That(rowAddLayout, Is.Not.Null);
		Assert.That(rowAddLayout.preferredWidth, Is.EqualTo(96f).Within(0.5f));
		Assert.That(FindChildByName(cardRoot, "NewSubgroupDrop"), Is.Null);

		Transform vehicleAdd = FindChildByName(cardRoot, "AddVehicleButton");
		Assert.That(vehicleAdd, Is.Not.Null);
		LayoutElement vehicleLayout = vehicleAdd.GetComponent<LayoutElement>();
		Assert.That(vehicleLayout, Is.Not.Null);
		Assert.That(vehicleLayout.preferredWidth, Is.EqualTo(vehicleLayout.preferredHeight).Within(0.5f));
		RectTransform vehicleRect = vehicleAdd as RectTransform;
		Assert.That(vehicleRect, Is.Not.Null);
		Assert.That(vehicleRect.rect.width, Is.EqualTo(vehicleRect.rect.height).Within(0.5f));
		Assert.That(vehicleRect.rect.width, Is.LessThanOrEqualTo(40f));

		int before = system.Repository.GetSquad(squadId).SubgroupCount;
		rowAddButton.onClick.Invoke();
		yield return null;

		Assert.That(system.Repository.GetSquad(squadId).SubgroupCount, Is.EqualTo(before + 1));
	}

	[UnityTest]
	public IEnumerator Board_SquadCardDrag_FollowsCursorAndAttachesTransport()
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

		for (int i = 0; i < 120 && spawner.UnitCells.Count < 2; i++)
			yield return null;
		for (int i = 0; i < 120 && spawner.VehicleCells.Count < 1; i++)
			yield return null;

		MissionPrepUnitCellView hostUnitCell = spawner.UnitCells[0];
		MissionPrepUnitCellView guestUnitCell = spawner.UnitCells[1];
		MissionPrepUnitCellView vehicleCell = spawner.VehicleCells[0];
		Assert.That(hostUnitCell, Is.Not.Null);
		Assert.That(guestUnitCell, Is.Not.Null);
		Assert.That(vehicleCell, Is.Not.Null);
		Assert.That(vehicleCell.BoundVehicle, Is.Not.Null);

		SquadSystem system = SquadSystem.Instance;
		UnitId hostUnitId = UnitPersistentId.EnsureFor(hostUnitCell.BoundUnitRoot);
		UnitId guestUnitId = UnitPersistentId.EnsureFor(guestUnitCell.BoundUnitRoot);
		VehicleId vehicleId = VehiclePersistentId.EnsureFor(vehicleCell.BoundVehicle.gameObject);

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { hostUnitId })).IsSuccess, Is.True);
		SquadId hostSquadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.AssignVehicle(hostSquadId, vehicleId)).IsSuccess, Is.True);

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { guestUnitId })).IsSuccess, Is.True);
		SquadDefinition guestSquad = system.Repository.GetSquadAt(1);
		Assert.That(guestSquad, Is.Not.Null);
		SquadId guestSquadId = guestSquad.Id;
		yield return null;

		Assert.That(board.TryGetCardRoot(hostSquadId, out RectTransform hostCard), Is.True);
		Assert.That(board.TryGetCardRoot(guestSquadId, out RectTransform guestCard), Is.True);

		Transform transportCell = FindChildByName(hostCard, "SquadTransportCell");
		Assert.That(transportCell, Is.Not.Null);
		MissionPrepTransportDropZone transportZone = transportCell.GetComponent<MissionPrepTransportDropZone>();
		Assert.That(transportZone, Is.Not.Null);

		Transform icon = FindChildByName(guestCard, "SquadIcon");
		Assert.That(icon, Is.Not.Null);
		Assert.That(icon.GetComponent<SquadCardDrag>(), Is.Null);
		SquadCardDrag source = guestCard.GetComponent<SquadCardDrag>();
		Assert.That(source, Is.Not.Null, "whole card root must own squad dragging");

		Transform header = FindChildByName(guestCard, "SquadCardHeader");
		Assert.That(header, Is.Not.Null);
		Vector2 start = ScreenPoint(header as RectTransform);
		PointerEventData data = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Left,
			pointerDrag = header.gameObject,
			position = start,
			pressPosition = start
		};
		ExecuteEvents.ExecuteHierarchy(header.gameObject, data, ExecuteEvents.beginDragHandler);
		Assert.That(data.pointerDrag, Is.EqualTo(source.gameObject), "header must bubble dragging to the whole card");

		GameObject dragVisual = GameObject.Find("SquadCardDragVisual");
		Assert.That(dragVisual, Is.Not.Null);
		RectTransform visualRect = dragVisual.transform as RectTransform;
		Assert.That(visualRect, Is.Not.Null);
		Assert.That(visualRect.rect.width, Is.EqualTo(guestCard.rect.width).Within(2f));
		Assert.That(visualRect.rect.height, Is.EqualTo(guestCard.rect.height).Within(2f));
		Image visualBackground = dragVisual.GetComponent<Image>();
		Assert.That(visualBackground, Is.Not.Null);
		Assert.That(visualBackground.enabled, Is.True);
		Assert.That(visualBackground.color.a, Is.GreaterThan(0.9f));

		Vector3 beforeMove = visualRect.position;
		data.dragging = true;
		data.position = start + new Vector2(60f, -40f);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.dragHandler);
		Assert.That(Vector3.Distance(visualRect.position, beforeMove), Is.GreaterThan(1f));

		data.position = ScreenPoint(transportZone.transform as RectTransform);
		Color transportNormal = transportCell.GetComponent<Image>().color;
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.dragHandler);
		Assert.That(transportCell.GetComponent<Image>().color, Is.EqualTo(transportNormal));
		Transform transportOverlay = transportCell.Find("SquadDropHighlightOverlay");
		Assert.That(transportOverlay, Is.Not.Null);
		Assert.That(transportOverlay.gameObject.activeSelf, Is.True);
		Assert.That(transportOverlay.GetSiblingIndex(), Is.EqualTo(transportOverlay.parent.childCount - 1));
		Assert.That(transportOverlay.GetComponent<Outline>().effectColor.a, Is.GreaterThan(0.9f));
		ExecuteEvents.Execute(transportZone.gameObject, data, ExecuteEvents.dropHandler);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);
		yield return null;

		SquadDefinition hostAfter = system.Repository.GetSquad(hostSquadId);
		Assert.That(hostAfter, Is.Not.Null);
		Assert.That(hostAfter.PassengerSquadId, Is.EqualTo(guestSquadId));
	}

	[UnityTest]
	public IEnumerator SeatDrop_ReserveUnitWithoutTransport_IsRejected()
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

		for (int i = 0; i < 120 && (spawner.UnitCells.Count < 2 || spawner.VehicleCells.Count < 1); i++)
			yield return null;

		MissionPrepUnitCellView squadUnitCell = null;
		MissionPrepUnitCellView reserveCell = null;
		for (int i = 0; i < spawner.UnitCells.Count; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell == null || cell.BoundUnitRoot == null || cell.IsVehicleCell)
				continue;

			if (squadUnitCell == null)
				squadUnitCell = cell;
			else if (reserveCell == null)
			{
				reserveCell = cell;
				break;
			}
		}

		MissionPrepUnitCellView vehicleCell = spawner.VehicleCells[0];
		Assert.That(squadUnitCell, Is.Not.Null);
		Assert.That(reserveCell, Is.Not.Null);
		Assert.That(vehicleCell, Is.Not.Null);
		Assert.That(vehicleCell.BoundVehicle, Is.Not.Null);

		SquadSystem system = SquadSystem.Instance;
		UnitId squadUnitId = UnitPersistentId.EnsureFor(squadUnitCell.BoundUnitRoot);
		UnitId reserveUnitId = UnitPersistentId.EnsureFor(reserveCell.BoundUnitRoot);
		VehicleId vehicleId = VehiclePersistentId.EnsureFor(vehicleCell.BoundVehicle.gameObject);

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { squadUnitId })).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.AssignVehicle(squadId, vehicleId)).IsSuccess, Is.True);
		yield return null;

		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		Transform vehicleRow = FindChildByName(cardRoot, "SquadVehicleRow");
		Assert.That(vehicleRow, Is.Not.Null);
		Button vehicleButton = vehicleRow.GetComponent<Button>();
		Assert.That(vehicleButton, Is.Not.Null);
		vehicleButton.onClick.Invoke();
		yield return null;

		MissionPrepVehicleSeatSlotView[] seats =
			cardRoot.GetComponentsInChildren<MissionPrepVehicleSeatSlotView>(true);
		Assert.That(seats.Length, Is.GreaterThan(0));
		MissionPrepVehicleSeatSlotView seat = seats[0];

		GameObject reserveRoot = reserveCell.BoundUnitRoot;
		MissionPrepUnitCellDrag seatDragSource =
			reserveCell.GetComponentInChildren<MissionPrepUnitCellDrag>(true);
		Assert.That(seatDragSource, Is.Not.Null);
		PointerEventData seatDragData = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Left,
			pointerDrag = seatDragSource.gameObject,
			position = ScreenPoint(seatDragSource.transform as RectTransform)
		};
		ExecuteEvents.Execute(seatDragSource.gameObject, seatDragData, ExecuteEvents.beginDragHandler);
		seatDragData.dragging = true;
		seatDragData.position = ScreenPoint(seat.transform as RectTransform);
		ExecuteEvents.Execute(seatDragSource.gameObject, seatDragData, ExecuteEvents.dragHandler);
		Assert.That(seat.IsDropHighlighted, Is.False);
		ExecuteEvents.Execute(seat.gameObject, seatDragData, ExecuteEvents.dropHandler);
		ExecuteEvents.Execute(seatDragSource.gameObject, seatDragData, ExecuteEvents.endDragHandler);
		yield return null;

		Assert.That(system.Repository.TryGetMembership(reserveUnitId, out SquadMembership _), Is.False);
		Assert.That(system.MissionRoster.ContainsUnit(reserveUnitId), Is.False);
		Assert.That(system.MissionRoster.ContainsVehicle(vehicleId), Is.True);
		Assert.That(spawner.VehicleAssignments.TryGetUnitAssignment(
			reserveRoot,
			out VehicleController _,
			out VehicleSeatId _), Is.False);

		List<UnitId> freeUnits = new List<UnitId>(4);
		system.MissionRoster.GetFreeMissionUnits(system.Repository, freeUnits);
		Assert.That(freeUnits, Is.Empty);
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
		MissionPrepSquadBoardDropZone header = FindZoneByRole(cardRoot, SquadBoardDropTargetRole.AddSubgroup);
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
		MissionPrepSquadBoardDropZone header = FindBoardZone(targetRoot, "EmptySlot");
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

		MissionPrepSquadBoardDropZone target = FindBoardZone(targetRoot, "EmptySlot");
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
	public IEnumerator Board_SwapUnits_OccupiedSquares_SwapsWithinAndAcrossSubgroups_AndUndoRestores()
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

		for (int i = 0; i < 120 && spawner.UnitCells.Count < 5; i++)
			yield return null;

		List<UnitId> units = CollectReserveUnitIds(spawner, 5);
		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(units)).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		SquadDefinition squad = system.Repository.GetSquad(squadId);
		Assert.That(squad.Subgroups.Count, Is.EqualTo(2));
		Assert.That(squad.Subgroups[0].UnitIds, Is.EqualTo(new[]
		{
			units[0], units[1], units[2], units[3]
		}));
		Assert.That(squad.Subgroups[1].UnitIds, Is.EqualTo(new[] { units[4] }));

		DragBoardUnit(cardRoot, units[0], units[2]);
		yield return null;

		squad = system.Repository.GetSquad(squadId);
		Assert.That(squad.Subgroups[0].UnitIds, Is.EqualTo(new[]
		{
			units[2], units[1], units[0], units[3]
		}));
		Assert.That(squad.Subgroups[1].UnitIds, Is.EqualTo(new[] { units[4] }));
		Assert.That(squad.UnitCount, Is.EqualTo(5));
		Assert.That(system.Repository.TryValidateIntegrity(out string error), Is.True, error);

		Assert.That(system.Commands.Undo().IsSuccess, Is.True);
		yield return null;
		squad = system.Repository.GetSquad(squadId);
		Assert.That(squad.Subgroups[0].UnitIds, Is.EqualTo(new[]
		{
			units[0], units[1], units[2], units[3]
		}));

		Assert.That(board.TryGetCardRoot(squadId, out cardRoot), Is.True);
		DragBoardUnit(cardRoot, units[0], units[4]);
		yield return null;

		squad = system.Repository.GetSquad(squadId);
		Assert.That(squad.Subgroups[0].UnitIds, Is.EqualTo(new[]
		{
			units[4], units[1], units[2], units[3]
		}));
		Assert.That(squad.Subgroups[1].UnitIds, Is.EqualTo(new[] { units[0] }));
		Assert.That(squad.Subgroups[0].UnitCount, Is.EqualTo(4));
		Assert.That(squad.Subgroups[1].UnitCount, Is.EqualTo(1));
		Assert.That(system.Repository.TryValidateIntegrity(out error), Is.True, error);

		Assert.That(system.Commands.Undo().IsSuccess, Is.True);
		yield return null;
		squad = system.Repository.GetSquad(squadId);
		Assert.That(squad.Subgroups[0].UnitIds, Is.EqualTo(new[]
		{
			units[0], units[1], units[2], units[3]
		}));
		Assert.That(squad.Subgroups[1].UnitIds, Is.EqualTo(new[] { units[4] }));
	}

	[UnityTest]
	public IEnumerator Board_SwapUnits_DifferentSquads_SwapsUnitsAcrossCards()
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

		for (int i = 0; i < 120 && spawner.UnitCells.Count < 4; i++)
			yield return null;

		List<UnitId> units = CollectReserveUnitIds(spawner, 4);
		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { units[0], units[1] })).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { units[2], units[3] })).IsSuccess, Is.True);
		yield return null;

		SquadId firstSquadId = system.Repository.GetSquadAt(0).Id;
		SquadId secondSquadId = system.Repository.GetSquadAt(1).Id;
		Assert.That(board.TryGetCardRoot(firstSquadId, out RectTransform firstRoot), Is.True);
		Assert.That(board.TryGetCardRoot(secondSquadId, out RectTransform secondRoot), Is.True);

		DragBoardUnit(firstRoot, units[0], units[2], secondRoot);
		yield return null;

		SquadDefinition firstSquad = system.Repository.GetSquad(firstSquadId);
		SquadDefinition secondSquad = system.Repository.GetSquad(secondSquadId);
		Assert.That(firstSquad.Subgroups[0].UnitIds, Is.EqualTo(new[] { units[2], units[1] }));
		Assert.That(secondSquad.Subgroups[0].UnitIds, Is.EqualTo(new[] { units[0], units[3] }));
		Assert.That(firstSquad.UnitCount, Is.EqualTo(2));
		Assert.That(secondSquad.UnitCount, Is.EqualTo(2));
		Assert.That(system.Repository.TryValidateIntegrity(out string error), Is.True, error);

		Assert.That(system.Commands.Undo().IsSuccess, Is.True);
		yield return null;
		firstSquad = system.Repository.GetSquad(firstSquadId);
		secondSquad = system.Repository.GetSquad(secondSquadId);
		Assert.That(firstSquad.Subgroups[0].UnitIds, Is.EqualTo(new[] { units[0], units[1] }));
		Assert.That(secondSquad.Subgroups[0].UnitIds, Is.EqualTo(new[] { units[2], units[3] }));
	}

	[UnityTest]
	public IEnumerator Board_SwapUnits_WithVehicle_ReseatsIncomingUnit()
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

		for (int i = 0; i < 120 && (spawner.UnitCells.Count < 2 || spawner.VehicleCells.Count < 1); i++)
			yield return null;

		List<UnitId> units = CollectReserveUnitIds(spawner, 2);
		MissionPrepUnitCellView vehicleCell = spawner.VehicleCells[0];
		Assert.That(vehicleCell, Is.Not.Null);
		Assert.That(vehicleCell.BoundVehicle, Is.Not.Null);
		VehicleId vehicleId = VehiclePersistentId.EnsureFor(vehicleCell.BoundVehicle.gameObject);

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { units[0] })).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { units[1] })).IsSuccess, Is.True);
		SquadId firstSquadId = system.Repository.GetSquadAt(0).Id;
		SquadId secondSquadId = system.Repository.GetSquadAt(1).Id;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.AssignVehicle(firstSquadId, vehicleId)).IsSuccess, Is.True);
		yield return null;

		Assert.That(system.Repository.VehicleSeats.TryGetUnitSeat(units[0], out _), Is.True);
		Assert.That(board.TryGetCardRoot(firstSquadId, out RectTransform firstRoot), Is.True);
		Assert.That(board.TryGetCardRoot(secondSquadId, out RectTransform secondRoot), Is.True);

		DragBoardUnit(firstRoot, units[0], units[1], secondRoot);
		yield return null;

		SquadDefinition firstSquad = system.Repository.GetSquad(firstSquadId);
		SquadDefinition secondSquad = system.Repository.GetSquad(secondSquadId);
		Assert.That(firstSquad.Subgroups[0].UnitIds, Is.EqualTo(new[] { units[1] }));
		Assert.That(secondSquad.Subgroups[0].UnitIds, Is.EqualTo(new[] { units[0] }));
		Assert.That(firstSquad.AssignedVehicle, Is.EqualTo(vehicleId));
		Assert.That(system.Repository.VehicleSeats.TryGetUnitSeat(units[1], out VehicleSeatPlacement seat), Is.True);
		Assert.That(seat.VehicleId, Is.EqualTo(vehicleId));
		Assert.That(system.Repository.VehicleSeats.IsSeated(units[0]), Is.False);
		Assert.That(system.Repository.TryValidateIntegrity(out string error), Is.True, error);
		Assert.That(system.Validation.Validate(system.Repository).HasErrors, Is.False);

		Assert.That(system.Commands.Undo().IsSuccess, Is.True);
		yield return null;
		Assert.That(system.Repository.GetSquad(firstSquadId).Subgroups[0].UnitIds,
			Is.EqualTo(new[] { units[0] }));
		Assert.That(system.Repository.VehicleSeats.TryGetUnitSeat(units[0], out _), Is.True);
	}

	[UnityTest]
	public IEnumerator Board_DragSquadUnit_OccupiedSquaresAreCompatibleSwapTargets_AndHighlightClears()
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

		for (int i = 0; i < 120 && spawner.UnitCells.Count < 3; i++)
			yield return null;

		List<UnitId> units = CollectReserveUnitIds(spawner, 3);
		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(units)).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		SquadBoardUnitDrag source = FindUnitDrag(cardRoot, units[0]);
		MissionPrepSquadBoardDropZone firstTarget = FindUnitDropZone(cardRoot, units[1]);
		MissionPrepSquadBoardDropZone secondTarget = FindUnitDropZone(cardRoot, units[2]);
		MissionPrepSquadBoardDropZone sourceZone = FindUnitDropZone(cardRoot, units[0]);
		Assert.That(source, Is.Not.Null);
		Assert.That(firstTarget, Is.Not.Null);
		Assert.That(secondTarget, Is.Not.Null);
		Assert.That(sourceZone, Is.Not.Null);

		PointerEventData data = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Left,
			pointerDrag = source.gameObject,
			position = ScreenPoint(source.transform as RectTransform)
		};
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.beginDragHandler);
		data.dragging = true;

		Assert.That(HasActiveCompatibleOverlay(firstTarget.transform), Is.True);
		Assert.That(HasActiveCompatibleOverlay(secondTarget.transform), Is.True);
		Assert.That(HasActiveCompatibleOverlay(sourceZone.transform), Is.False);

		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);
		yield return null;
		Assert.That(FindActiveCompatibleOverlays(board.transform).Count, Is.EqualTo(0));
		Assert.That(system.Repository.GetSquad(squadId).Subgroups[0].UnitIds,
			Is.EqualTo(units));
	}

	[UnityTest]
	public IEnumerator Board_ReserveDrag_OnOccupiedUnitSquare_SingleMoves_MultiRejected()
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

		for (int i = 0; i < 120 && spawner.UnitCells.Count < 4; i++)
			yield return null;

		List<MissionPrepUnitCellView> cells = CollectReserveUnitCells(spawner, 4);
		List<UnitId> units = new List<UnitId>(4);
		for (int i = 0; i < cells.Count; i++)
			units.Add(UnitPersistentId.EnsureFor(cells[i].BoundUnitRoot));

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { units[0] })).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);

		MissionPrepSquadBoardDropZone target = FindUnitDropZone(cardRoot, units[0]);
		Assert.That(target, Is.Not.Null);
		Assert.That(target.TargetRole, Is.EqualTo(SquadBoardDropTargetRole.UnitSlot));

		PointerEventData singleData = BeginCellDrag(cells[1]);
		Assert.That(HasActiveCompatibleOverlay(target.transform), Is.True);
		MissionPrepUnitCellDrag singleSource =
			cells[1].GetComponentInChildren<MissionPrepUnitCellDrag>(true);
		Assert.That(singleSource, Is.Not.Null);
		singleData.position = ScreenPoint(target.transform as RectTransform);
		ExecuteEvents.Execute(target.gameObject, singleData, ExecuteEvents.dropHandler);
		ExecuteEvents.Execute(singleSource.gameObject, singleData, ExecuteEvents.endDragHandler);
		yield return null;

		SquadDefinition squad = system.Repository.GetSquad(squadId);
		Assert.That(squad.Subgroups[0].UnitIds, Is.EqualTo(new[] { units[0], units[1] }));
		Assert.That(FindActiveCompatibleOverlays(board.transform).Count, Is.EqualTo(0));

		Assert.That(board.TryGetCardRoot(squadId, out cardRoot), Is.True);
		target = FindUnitDropZone(cardRoot, units[0]);
		Assert.That(target, Is.Not.Null);

		MissionPrepSquadReserveDragPayload payload =
			cells[2].GetComponent<MissionPrepSquadReserveDragPayload>();
		if (payload == null)
			payload = cells[2].gameObject.AddComponent<MissionPrepSquadReserveDragPayload>();
		payload.SetSelection(new[] { units[2], units[3] });

		PointerEventData multiData = BeginCellDrag(cells[2]);
		Assert.That(HasActiveCompatibleOverlay(target.transform), Is.False);
		MissionPrepUnitCellDrag multiSource =
			cells[2].GetComponentInChildren<MissionPrepUnitCellDrag>(true);
		Assert.That(multiSource, Is.Not.Null);
		multiData.position = ScreenPoint(target.transform as RectTransform);
		ExecuteEvents.Execute(target.gameObject, multiData, ExecuteEvents.dropHandler);
		ExecuteEvents.Execute(multiSource.gameObject, multiData, ExecuteEvents.endDragHandler);
		yield return null;

		squad = system.Repository.GetSquad(squadId);
		Assert.That(squad.UnitCount, Is.EqualTo(2));
		Assert.That(squad.Subgroups[0].UnitIds, Is.EqualTo(new[] { units[0], units[1] }));
		Assert.That(cells[2].gameObject.activeSelf, Is.True);
		Assert.That(cells[3].gameObject.activeSelf, Is.True);
		Assert.That(FindActiveCompatibleOverlays(board.transform).Count, Is.EqualTo(0));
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
		yield return null;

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
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.dragHandler);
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
		yield return null;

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
			position = ScreenPoint(source.transform as RectTransform)
		};
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.beginDragHandler);
		data.dragging = true;
		data.position = ScreenPoint(target.transform as RectTransform);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.dragHandler);

		Assert.That(SquadDragHintController.IsVisible, Is.False);
		List<Transform> compatible = FindActiveCompatibleOverlays(fullRoot);
		for (int i = 0; i < compatible.Count; i++)
			Assert.That(compatible[i].parent.name, Does.Not.StartWith("Subgroup_"));
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);
		Assert.That(FindActiveCompatibleOverlays(fullRoot).Count, Is.EqualTo(0));
		SquadDragHintController.Hide();
	}

	private static Vector2 FreeAreaPointBelowCreateCard(
		MissionPrepSquadBoardDropZone _zone,
		RectTransform _createCard)
	{
		RectTransform viewport = _zone != null ? _zone.transform as RectTransform : null;
		Assert.That(viewport, Is.Not.Null);
		Assert.That(_createCard, Is.Not.Null);

		Canvas.ForceUpdateCanvases();
		var viewportCorners = new Vector3[4];
		var cardCorners = new Vector3[4];
		viewport.GetWorldCorners(viewportCorners);
		_createCard.GetWorldCorners(cardCorners);
		Canvas canvas = viewport.GetComponentInParent<Canvas>();
		Camera camera = canvas != null ? canvas.worldCamera : null;
		Vector2 viewportBottomCenter = RectTransformUtility.WorldToScreenPoint(
			camera,
			(viewportCorners[0] + viewportCorners[3]) * 0.5f);
		Vector2 cardBottomCenter = RectTransformUtility.WorldToScreenPoint(
			camera,
			(cardCorners[0] + cardCorners[3]) * 0.5f);
		Assert.That(cardBottomCenter.y, Is.GreaterThan(viewportBottomCenter.y + 8f));
		return new Vector2(
			Mathf.Lerp(cardBottomCenter.x, viewportBottomCenter.x, 0.5f),
			Mathf.Lerp(cardBottomCenter.y, viewportBottomCenter.y, 0.5f));
	}

	private static void AssertRaycastHitsDropZone(
		Vector2 _screenPoint,
		MissionPrepSquadBoardDropZone _expectedZone)
	{
		Assert.That(EventSystem.current, Is.Not.Null);
		var data = new PointerEventData(EventSystem.current) { position = _screenPoint };
		var results = new List<RaycastResult>(16);
		EventSystem.current.RaycastAll(data, results);
		MissionPrepSquadBoardDropZone hitZone = null;
		for (int i = 0; i < results.Count; i++)
		{
			GameObject hit = results[i].gameObject;
			if (hit == null)
				continue;
			hitZone = hit.GetComponentInParent<MissionPrepSquadBoardDropZone>();
			if (hitZone != null)
				break;
		}

		Assert.That(hitZone, Is.SameAs(_expectedZone),
			"Point below CreateSquadCard must raycast to the mission column drop zone.");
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
	public IEnumerator ReserveDragToMissionColumn_CreatesSquadWithUnit()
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

		Transform createCardTarget = FindChildByName(board.transform, "CreateSquadCard");
		Assert.That(createCardTarget, Is.Not.Null);
		MissionPrepSquadBoardDropZone createZone = createCardTarget.GetComponent<MissionPrepSquadBoardDropZone>();
		Assert.That(createZone, Is.Not.Null);

		UnitId unitId = UnitPersistentId.EnsureFor(cell.BoundUnitRoot);
		SquadSystem system = SquadSystem.Instance;
		Assert.That(createZone.CanAcceptPreview(cell), Is.True);
		DragReserveCell(cell, createZone);
		yield return null;

		Assert.That(system.Repository.Count, Is.EqualTo(1));
		Assert.That(system.Repository.TryGetMembership(unitId, out SquadMembership membership), Is.True);
		Assert.That(system.Repository.GetSquad(membership.SquadId).UnitCount, Is.EqualTo(1));
		Assert.That(system.MissionRoster.ContainsUnit(unitId), Is.True);
		Assert.That(cell.gameObject.activeSelf, Is.False);

		Transform freeList = FindChildByName(board.transform, "FreeUnitsList");
		Assert.That(freeList, Is.Null);

		Transform createCard = FindChildByName(board.transform, "CreateSquadCard");
		Assert.That(createCard, Is.Not.Null);
		Assert.That(createCard.GetSiblingIndex(), Is.EqualTo(createCard.parent.childCount - 1));
	}

	[UnityTest]
	public IEnumerator ReserveCellDropToMissionFreeArea_CreatesSquad_WithoutHighlight()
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
		MissionPrepSquadBoardDropZone missionZone = board.MissionColumnDropZone;
		Assert.That(missionZone, Is.Not.Null);
		RectTransform createCard = FindChildByName(board.transform, "CreateSquadCard") as RectTransform;
		Assert.That(createCard, Is.Not.Null);

		PointerEventData data = BeginCellDrag(cell);
		Assert.That(SquadBoardDragContext.IsTargetAllowed(missionZone), Is.True);
		Assert.That(missionZone.transform.Find("SquadCompatibleHighlightOverlay"), Is.Null);
		Assert.That(missionZone.transform.Find("SquadDropHighlightOverlay"), Is.Null);

		Vector2 freePoint = FreeAreaPointBelowCreateCard(missionZone, createCard);
		AssertRaycastHitsDropZone(freePoint, missionZone);

		data.position = freePoint;
		ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.dragHandler);
		ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.endDragHandler);
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Repository.Count, Is.EqualTo(1));
		Assert.That(system.Repository.TryGetMembership(unitId, out SquadMembership membership), Is.True);
		Assert.That(system.Repository.GetSquad(membership.SquadId).UnitCount, Is.EqualTo(1));
		Assert.That(system.MissionRoster.ContainsUnit(unitId), Is.True);
		Assert.That(cell.gameObject.activeSelf, Is.False);
		Assert.That(missionZone.transform.Find("SquadCompatibleHighlightOverlay"), Is.Null);
		Assert.That(missionZone.transform.Find("SquadDropHighlightOverlay"), Is.Null);
		SquadDragHintController.Hide();
	}

	[UnityTest]
	public IEnumerator VehicleDropToMissionColumn_CreatesEmptySquadWithVehicle()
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

		for (int i = 0; i < 120 && spawner.VehicleCells.Count == 0; i++)
			yield return null;

		MissionPrepUnitCellView vehicleCell = spawner.VehicleCells[0];
		Assert.That(vehicleCell, Is.Not.Null);
		Assert.That(vehicleCell.BoundVehicle, Is.Not.Null);

		VehicleId vehicleId = VehiclePersistentId.EnsureFor(vehicleCell.BoundVehicle.gameObject);
		Assert.That(vehicleId.IsEmpty, Is.False);

		Transform createCard = FindChildByName(board.transform, "CreateSquadCard");
		Assert.That(createCard, Is.Not.Null);
		MissionPrepSquadBoardDropZone createZone = createCard.GetComponent<MissionPrepSquadBoardDropZone>();
		Assert.That(createZone, Is.Not.Null);

		SquadSystem system = SquadSystem.Instance;
		Assert.That(createZone.CanAcceptPreview(vehicleCell), Is.True);
		DragReserveCell(vehicleCell, createZone);
		yield return null;

		Assert.That(system.Repository.Count, Is.EqualTo(1));
		SquadDefinition squad = system.Repository.GetSquadAt(0);
		Assert.That(squad, Is.Not.Null);
		Assert.That(squad.UnitCount, Is.EqualTo(0));
		Assert.That(squad.AssignedVehicle, Is.EqualTo(vehicleId));
		Assert.That(system.MissionRoster.ContainsVehicle(vehicleId), Is.True);
		Assert.That(vehicleCell.gameObject.activeSelf, Is.False);
		Assert.That(board.TryGetCardRoot(squad.Id, out RectTransform cardRoot), Is.True);
		Assert.That(FindChildByName(cardRoot, "SquadVehicleRow"), Is.Not.Null);
		Transform addSubgroup = FindChildByName(cardRoot, "AddSubgroupButton");
		Assert.That(addSubgroup, Is.Not.Null);
		Transform squadRows = FindChildByName(cardRoot, "SquadRows");
		Assert.That(squadRows, Is.Not.Null);
		Assert.That(addSubgroup.IsChildOf(squadRows), Is.True);
		RectTransform addSubgroupRect = addSubgroup as RectTransform;
		Assert.That(addSubgroupRect, Is.Not.Null);
		Assert.That(addSubgroupRect.rect.width, Is.EqualTo(96f).Within(0.5f));
		Assert.That(addSubgroupRect.rect.width, Is.EqualTo(addSubgroupRect.rect.height).Within(0.5f));
	}

	[UnityTest]
	public IEnumerator VehicleCellDropToMissionFreeArea_CreatesEmptySquad_WithoutHighlight()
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

		for (int i = 0; i < 120 && spawner.VehicleCells.Count == 0; i++)
			yield return null;

		MissionPrepUnitCellView vehicleCell = spawner.VehicleCells[0];
		Assert.That(vehicleCell, Is.Not.Null);
		Assert.That(vehicleCell.BoundVehicle, Is.Not.Null);
		VehicleId vehicleId = VehiclePersistentId.EnsureFor(vehicleCell.BoundVehicle.gameObject);
		Assert.That(vehicleId.IsEmpty, Is.False);

		MissionPrepSquadBoardDropZone missionZone = board.MissionColumnDropZone;
		Assert.That(missionZone, Is.Not.Null);
		RectTransform createCard = FindChildByName(board.transform, "CreateSquadCard") as RectTransform;
		Assert.That(createCard, Is.Not.Null);

		PointerEventData data = BeginCellDrag(vehicleCell);
		Assert.That(SquadBoardDragContext.IsTargetAllowed(missionZone), Is.True);
		Assert.That(missionZone.transform.Find("SquadCompatibleHighlightOverlay"), Is.Null);
		Assert.That(missionZone.transform.Find("SquadDropHighlightOverlay"), Is.Null);

		Vector2 freePoint = FreeAreaPointBelowCreateCard(missionZone, createCard);
		AssertRaycastHitsDropZone(freePoint, missionZone);

		data.position = freePoint;
		ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.dragHandler);
		ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.endDragHandler);
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Repository.Count, Is.EqualTo(1));
		SquadDefinition squad = system.Repository.GetSquadAt(0);
		Assert.That(squad, Is.Not.Null);
		Assert.That(squad.UnitCount, Is.EqualTo(0));
		Assert.That(squad.AssignedVehicle, Is.EqualTo(vehicleId));
		Assert.That(system.MissionRoster.ContainsVehicle(vehicleId), Is.True);
		Assert.That(vehicleCell.gameObject.activeSelf, Is.False);
		Assert.That(board.TryGetCardRoot(squad.Id, out RectTransform cardRoot), Is.True);
		Assert.That(FindChildByName(cardRoot, "SquadVehicleRow"), Is.Not.Null);
		Assert.That(missionZone.transform.Find("SquadCompatibleHighlightOverlay"), Is.Null);
		Assert.That(missionZone.transform.Find("SquadDropHighlightOverlay"), Is.Null);
		SquadDragHintController.Hide();
	}

	[UnityTest]
	public IEnumerator LegacyRosterZones_AreRemoved()
	{
		MissionPrepSquadBoardController board =
			Object.FindAnyObjectByType<MissionPrepSquadBoardController>(FindObjectsInactive.Include);
		Assert.That(board, Is.Not.Null);

		for (int i = 0; i < 60 && !board.IsInitialized; i++)
			yield return null;
		yield return null;

		MissionPrepRosterColumnDropZone[] rosterZones =
			Object.FindObjectsByType<MissionPrepRosterColumnDropZone>(FindObjectsInactive.Include);
		MissionPrepUnitUnassignDropZone[] unassignZones =
			Object.FindObjectsByType<MissionPrepUnitUnassignDropZone>(FindObjectsInactive.Include);
		Assert.That(rosterZones, Is.Empty);
		Assert.That(unassignZones, Is.Empty);
	}

	[UnityTest]
	public IEnumerator BoardUnitDropToMissionColumn_FromSquad_CreatesNewSquad()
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

		SquadSystem system = SquadSystem.Instance;
		system.Commands.Context = SquadEditingContext.Editor;
		UnitId unitId = UnitPersistentId.EnsureFor(cell.BoundUnitRoot);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { unitId })).IsSuccess, Is.True);
		yield return null;

		SquadId sourceSquadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(sourceSquadId, out RectTransform cardRoot), Is.True);
		SquadBoardUnitDrag source = cardRoot.GetComponentInChildren<SquadBoardUnitDrag>(true);
		Assert.That(source, Is.Not.Null);

		MissionPrepSquadBoardDropZone target = board.MissionColumnDropZone;
		Assert.That(target, Is.Not.Null);

		PointerEventData data = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Left,
			pointerDrag = source.gameObject,
			position = ScreenPoint(source.transform as RectTransform)
		};
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.beginDragHandler);

		GameObject dragVisual = GameObject.Find("SquadBoardUnitDragVisual");
		Assert.That(dragVisual, Is.Not.Null);
		RectTransform visualRect = dragVisual.transform as RectTransform;
		Assert.That(visualRect, Is.Not.Null);
		Assert.That(visualRect.rect.width, Is.EqualTo(44f).Within(1f));
		Assert.That(visualRect.rect.height, Is.EqualTo(44f).Within(1f));
		CanvasGroup sourceGroup = source.GetComponent<CanvasGroup>();
		Assert.That(sourceGroup, Is.Not.Null);
		Assert.That(sourceGroup.alpha, Is.LessThan(0.9f));
		Assert.That(sourceGroup.blocksRaycasts, Is.False);

		data.dragging = true;
		data.position = ScreenPoint(target.transform as RectTransform);
		ExecuteEvents.Execute(target.gameObject, data, ExecuteEvents.dropHandler);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);

		Assert.That(system.Repository.TryGetMembership(unitId, out SquadMembership membership), Is.True);
		Assert.That(membership.SquadId, Is.Not.EqualTo(sourceSquadId));
		Assert.That(system.Repository.GetSquad(membership.SquadId).UnitCount, Is.EqualTo(1));
		SquadDefinition sourceSquad = system.Repository.GetSquad(sourceSquadId);
		Assert.That(sourceSquad == null || sourceSquad.UnitCount == 0, Is.True);
		Assert.That(system.MissionRoster.ContainsUnit(unitId), Is.True);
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
			SquadOperationRequest.CreateSquad(new[] { selectedId })).IsSuccess, Is.True);

		system.SetMissionEditorOpen(false);
		MissionPrepScreenBindings.Instance.SetMissionPrepWindowOpen(false);
		yield return null;

		Assert.That(selectedRoot.activeSelf, Is.True);
		Assert.That(reserveRoot.activeSelf, Is.True);
		Assert.That(selectedRoot.activeInHierarchy, Is.True);
		Assert.That(reserveRoot.activeInHierarchy, Is.True);
		Assert.That(system.Repository.TryGetMembership(selectedId, out _), Is.True);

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
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.dragHandler);

		Transform overlay = createCard.Find("SquadCompatibleHighlightOverlay");
		Assert.That(overlay, Is.Not.Null);
		Assert.That(overlay.gameObject.activeSelf, Is.True);

		Image overlayImage = overlay.GetComponent<Image>();
		Assert.That(overlayImage, Is.Not.Null);
		Assert.That(overlayImage.color, Is.EqualTo(InventoryUiTheme.CompatibleHighlight));
		Assert.That(overlayImage.raycastTarget, Is.False);

		RectTransform overlayRect = overlay as RectTransform;
		Assert.That(overlayRect, Is.Not.Null);
		Assert.That(Mathf.Abs(overlayRect.rect.width - createRect.rect.width), Is.LessThan(2f));
		Assert.That(Mathf.Abs(overlayRect.rect.height - createRect.rect.height), Is.LessThan(2f));
		Assert.That(SquadDragHintController.IsVisible, Is.False);

		data.position = new Vector2(-100f, -100f);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);
		yield return null;
		Assert.That(overlay.gameObject.activeSelf, Is.False);
	}

	[UnityTest]
	public IEnumerator EquipmentColumn_DropdownsHaveLabelsAndSharedTheme()
	{
		MissionPrepEquipmentPanelView panel =
			Object.FindAnyObjectByType<MissionPrepEquipmentPanelView>(FindObjectsInactive.Include);
		Assert.That(panel, Is.Not.Null);
		MissionPrepScreenController screen =
			Object.FindAnyObjectByType<MissionPrepScreenController>(FindObjectsInactive.Include);
		Assert.That(screen, Is.Not.Null);

		string[] wrappers = { "PrepPresetDropdown", "PrepArmorDropdown", "PrepCamouflageDropdown" };
		string[] keys =
		{
			"mission_prep.equipment.preset_label",
			"mission_prep.equipment.armor_label",
			"mission_prep.equipment.camouflage_label"
		};

		for (int i = 0; i < wrappers.Length; i++)
		{
			Transform wrapper = FindChildByName(screen.transform, wrappers[i]);
			Assert.That(wrapper, Is.Not.Null, wrappers[i]);

			Transform labelTransform = FindChildByName(wrapper, "FieldLabel");
			Assert.That(labelTransform, Is.Not.Null, wrappers[i] + " label");
			TMP_Text label = labelTransform.GetComponent<TMP_Text>();
			Assert.That(label, Is.Not.Null);
			Assert.That(string.IsNullOrWhiteSpace(label.text), Is.False);

			LocalizedTextMeshProUGUI localized = labelTransform.GetComponent<LocalizedTextMeshProUGUI>();
			Assert.That(localized, Is.Not.Null);
			Assert.That(localized.TryGetLocalizationKey(out string key), Is.True);
			Assert.That(key, Is.EqualTo(keys[i]));

			TMP_Dropdown dropdown = wrapper.GetComponentInChildren<TMP_Dropdown>(true);
			Assert.That(dropdown, Is.Not.Null);
			Assert.That(dropdown.colors.normalColor, Is.EqualTo(InventoryUiTheme.CellBackground));
			Assert.That(dropdown.colors.highlightedColor, Is.EqualTo(InventoryUiTheme.CellHover));
			Assert.That((wrapper as RectTransform).rect.height, Is.EqualTo(52f).Within(0.1f));
		}

		RectTransform scroll =
			FindChildByName(screen.transform, "PrepPresetEquipmentPanelScroll") as RectTransform;
		Assert.That(scroll, Is.Not.Null);
		Assert.That(scroll.offsetMin.x, Is.EqualTo(8f).Within(0.1f));
		Assert.That(scroll.offsetMax.y, Is.EqualTo(-180f).Within(0.1f));

		VehicleController vehicle =
			Object.FindAnyObjectByType<VehicleController>(FindObjectsInactive.Include);
		Assert.That(vehicle, Is.Not.Null);
		panel.BindToVehicle(vehicle);

		for (int i = 0; i < wrappers.Length; i++)
		{
			Transform wrapper = FindChildByName(screen.transform, wrappers[i]);
			Assert.That(wrapper.gameObject.activeSelf, Is.False, wrappers[i]);
		}
		Assert.That(scroll.offsetMax.y, Is.EqualTo(-6f).Within(0.1f));

		yield return null;
	}

	[UnityTest]
	public IEnumerator AvailableColumn_FilterUsesSharedChromeAndFullListWithoutPager()
	{
		MissionPrepAvailableEquipmentCategoryFilter filter =
			Object.FindAnyObjectByType<MissionPrepAvailableEquipmentCategoryFilter>(FindObjectsInactive.Include);
		Assert.That(filter, Is.Not.Null);

		Transform row = FindChildByName(filter.transform, "CategoryFilterRow");
		Assert.That(row, Is.Not.Null);
		HorizontalLayoutGroup layout = row.GetComponent<HorizontalLayoutGroup>();
		Assert.That(layout, Is.Not.Null);
		Assert.That(layout.childForceExpandWidth, Is.True);
		Assert.That(layout.spacing, Is.EqualTo(4f).Within(0.01f));

		MissionPrepLoadoutCoordinator coordinator = MissionPrepLoadoutCoordinator.Instance;
		Assert.That(coordinator, Is.Not.Null);
		MissionPrepAvailableEquipmentCatalog catalog =
			Object.FindAnyObjectByType<MissionPrepAvailableEquipmentCatalog>(FindObjectsInactive.Include);
		Assert.That(catalog, Is.Not.Null);

		List<InventorySlotRuntimeData> source = new List<InventorySlotRuntimeData>();
		catalog.BuildSlotList(source);
		Assert.That(source.Count, Is.GreaterThan(24));

		Assert.That(FindChildByName(filter.transform, "AvailableEquipmentPager"), Is.Null);
		Assert.That(FindChildByName(filter.transform, "PrevPage"), Is.Null);
		Assert.That(FindChildByName(filter.transform, "NextPage"), Is.Null);
		Assert.That(FindChildByName(filter.transform, "PageLabel"), Is.Null);

		Assert.That(coordinator.AvailableEquipmentPanel.Slots.Count, Is.EqualTo(source.Count));
		AssertAvailableGroupHeaderOrder(coordinator.AvailableEquipmentPanel);

		filter.HandleCategoryClicked(MissionPrepAvailableEquipmentFilterCategory.Weapons);
		Button[] buttons = row.GetComponentsInChildren<Button>(true);
		int activeCount = 0;
		for (int i = 0; i < buttons.Length; i++)
		{
			if (buttons[i].targetGraphic != null &&
			    buttons[i].targetGraphic.color == InventoryUiTheme.UnitCellSelected)
				activeCount++;
		}
		Assert.That(activeCount, Is.EqualTo(1));

		int expectedWeapons = 0;
		for (int i = 0; i < source.Count; i++)
		{
			if (MissionPrepAvailableEquipmentFilterClassifier.Matches(
				    source[i].Definition,
				    MissionPrepAvailableEquipmentFilterCategory.Weapons))
				expectedWeapons++;
		}

		Assert.That(expectedWeapons, Is.GreaterThan(0));
		Assert.That(coordinator.AvailableEquipmentPanel.Slots.Count, Is.EqualTo(expectedWeapons));
		AssertAvailableGroupHeaderOrder(coordinator.AvailableEquipmentPanel);

		filter.HandleCategoryClicked(MissionPrepAvailableEquipmentFilterCategory.Weapons);
		for (int i = 0; i < buttons.Length; i++)
		{
			Assert.That(buttons[i].targetGraphic.color, Is.EqualTo(InventoryUiTheme.CellBackground));
		}

		Assert.That(coordinator.AvailableEquipmentPanel.Slots.Count, Is.EqualTo(source.Count));
		AssertAvailableGroupHeaderOrder(coordinator.AvailableEquipmentPanel);

		ScrollRect scroll = coordinator.AvailableEquipmentPanel.GetComponentInChildren<ScrollRect>(true);
		Assert.That(scroll, Is.Not.Null);
		Assert.That(scroll.viewport, Is.Not.Null);
		Assert.That(scroll.viewport.offsetMin.y, Is.EqualTo(0f).Within(0.1f));
		yield return null;
	}

	[UnityTest]
	public IEnumerator UnitClick_UpdatesEquipmentColumnToSelectedUnitPreset()
	{
		MissionPrepSquadSpawner spawner =
			Object.FindAnyObjectByType<MissionPrepSquadSpawner>(FindObjectsInactive.Include);
		Assert.That(spawner, Is.Not.Null);

		for (int i = 0; i < 120 && spawner.UnitCells.Count < 2; i++)
			yield return null;

		MissionPrepUnitCellView first = null;
		MissionPrepUnitCellView second = null;
		int firstPreset = -1;
		int secondPreset = -1;
		bool foundPair = false;
		for (int i = 0; i < 120; i++)
		{
			foundPair = TryFindCellsWithDifferentPresetEquipment(
				spawner,
				out first,
				out second,
				out firstPreset,
				out secondPreset);
			if (foundPair)
				break;

			yield return null;
		}

		Assert.That(foundPair, Is.True);

		MissionPrepLoadoutCoordinator coordinator = MissionPrepLoadoutCoordinator.Instance;
		Assert.That(coordinator, Is.Not.Null);

		ClickUnitCell(first);
		yield return null;
		AssertEquipmentPanelShowsPreset(coordinator, firstPreset);

		ClickUnitCell(second);
		yield return null;
		AssertEquipmentPanelShowsPreset(coordinator, secondPreset);
	}

	[UnityTest]
	public IEnumerator SquadCardUnitClick_UpdatesEquipmentColumnToSelectedUnitPreset()
	{
		MissionPrepSquadBoardController board =
			Object.FindAnyObjectByType<MissionPrepSquadBoardController>(FindObjectsInactive.Include);
		Assert.That(board, Is.Not.Null);

		for (int i = 0; i < 120 && !board.IsInitialized; i++)
			yield return null;
		Assert.That(board.IsInitialized, Is.True);

		MissionPrepSquadSpawner spawner =
			Object.FindAnyObjectByType<MissionPrepSquadSpawner>(FindObjectsInactive.Include);
		Assert.That(spawner, Is.Not.Null);

		for (int i = 0; i < 120 && spawner.UnitCells.Count < 2; i++)
			yield return null;

		MissionPrepUnitCellView first = null;
		MissionPrepUnitCellView second = null;
		int firstPreset = -1;
		int secondPreset = -1;
		bool foundPair = false;
		for (int i = 0; i < 120; i++)
		{
			foundPair = TryFindCellsWithDifferentPresetEquipment(
				spawner,
				out first,
				out second,
				out firstPreset,
				out secondPreset);
			if (foundPair)
				break;

			yield return null;
		}

		Assert.That(foundPair, Is.True);

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system, Is.Not.Null);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[]
			{
				UnitPersistentId.EnsureFor(first.BoundUnitRoot),
				UnitPersistentId.EnsureFor(second.BoundUnitRoot)
			})).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);

		MissionPrepLoadoutCoordinator coordinator = MissionPrepLoadoutCoordinator.Instance;
		Assert.That(coordinator, Is.Not.Null);

		Button firstButton = FindSquadCardUnitButton(cardRoot, first.BoundUnitRoot);
		Assert.That(firstButton, Is.Not.Null);
		firstButton.onClick.Invoke();
		yield return null;
		AssertEquipmentPanelShowsPreset(coordinator, firstPreset);

		Button secondButton = FindSquadCardUnitButton(cardRoot, second.BoundUnitRoot);
		Assert.That(secondButton, Is.Not.Null);
		secondButton.onClick.Invoke();
		yield return null;
		AssertEquipmentPanelShowsPreset(coordinator, secondPreset);
	}

	[UnityTest]
	public IEnumerator DragReserveUnit_ShowsCompatibleTargets_AndDropsOnlyOnHighlighted()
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

		for (int i = 0; i < 120 && spawner.UnitCells.Count < 2; i++)
			yield return null;

		List<MissionPrepUnitCellView> cells = new List<MissionPrepUnitCellView>(2);
		for (int i = 0; i < spawner.UnitCells.Count && cells.Count < 2; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell != null && cell.BoundUnitRoot != null && !cell.IsVehicleCell)
				cells.Add(cell);
		}

		Assert.That(cells.Count, Is.GreaterThanOrEqualTo(2));

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[]
			{
				UnitPersistentId.EnsureFor(cells[0].BoundUnitRoot)
			})).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);

		MissionPrepSquadBoardDropZone slotZone = FindBoardZone(cardRoot, "EmptySlot");
		Assert.That(slotZone, Is.Not.Null);
		Assert.That(slotZone.TargetRole, Is.EqualTo(SquadBoardDropTargetRole.UnitSlot));
		Assert.That(FindZoneByRole(cardRoot, SquadBoardDropTargetRole.AddSubgroup), Is.Not.Null);
		Assert.That(FindZoneByRole(board.transform, SquadBoardDropTargetRole.CreateSquad), Is.Not.Null);

		PointerEventData data = BeginCellDrag(cells[1]);
		MissionPrepUnitCellDrag source = cells[1].GetComponentInChildren<MissionPrepUnitCellDrag>(true);
		Assert.That(source, Is.Not.Null);

		List<Transform> overlays = FindActiveCompatibleOverlays(board.transform);
		Assert.That(overlays.Count, Is.EqualTo(4));
		bool hasSlot = false;
		bool hasPlus = false;
		bool hasCreate = false;
		bool hasOccupiedUnit = false;
		for (int i = 0; i < overlays.Count; i++)
		{
			Image overlayImage = overlays[i].GetComponent<Image>();
			Assert.That(overlayImage, Is.Not.Null);
			Assert.That(overlayImage.color, Is.EqualTo(InventoryUiTheme.CompatibleHighlight));
			Assert.That(overlayImage.raycastTarget, Is.False);
			Transform parent = overlays[i].parent;
			if (parent == slotZone.transform)
				hasSlot = true;
			else if (parent.name == "AddRowSubgroupButton" || parent.name == "AddSubgroupButton")
				hasPlus = true;
			else if (parent.name == "CreateSquadCard")
				hasCreate = true;
			else if (parent.GetComponent<SquadBoardUnitDrag>() != null)
				hasOccupiedUnit = true;
		}

		Assert.That(hasSlot, Is.True);
		Assert.That(hasPlus, Is.True);
		Assert.That(hasCreate, Is.True);
		Assert.That(hasOccupiedUnit, Is.True);
		Assert.That(FindActiveDropOverlays(board.transform).Count, Is.EqualTo(0));
		Assert.That(SquadDragHintController.IsVisible, Is.False);

		MissionPrepSquadBoardDropZone cardZone = cardRoot.GetComponent<MissionPrepSquadBoardDropZone>();
		Assert.That(cardZone, Is.Not.Null);
		ExecuteEvents.Execute(cardZone.gameObject, data, ExecuteEvents.dropHandler);
		Assert.That(system.Repository.GetSquad(squadId).UnitCount, Is.EqualTo(1));

		ExecuteEvents.Execute(slotZone.gameObject, data, ExecuteEvents.dropHandler);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);
		yield return null;

		Assert.That(system.Repository.GetSquad(squadId).UnitCount, Is.EqualTo(2));
		Assert.That(FindActiveCompatibleOverlays(board.transform).Count, Is.EqualTo(0));
		Assert.That(SquadDragHintController.IsVisible, Is.False);
	}

	[UnityTest]
	public IEnumerator DragSquadUnit_HighlightsVehicleSeatOnlyForSquadDrag()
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

		for (int i = 0; i < 120 && spawner.UnitCells.Count < 3; i++)
			yield return null;
		for (int i = 0; i < 120 && spawner.VehicleCells.Count < 1; i++)
			yield return null;

		List<MissionPrepUnitCellView> cells = new List<MissionPrepUnitCellView>(3);
		for (int i = 0; i < spawner.UnitCells.Count && cells.Count < 3; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell != null && cell.BoundUnitRoot != null && !cell.IsVehicleCell)
				cells.Add(cell);
		}

		Assert.That(cells.Count, Is.GreaterThanOrEqualTo(3));
		MissionPrepUnitCellView vehicleCell = spawner.VehicleCells[0];
		Assert.That(vehicleCell, Is.Not.Null);
		Assert.That(vehicleCell.BoundVehicle, Is.Not.Null);

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[]
			{
				UnitPersistentId.EnsureFor(cells[0].BoundUnitRoot)
			})).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[]
			{
				UnitPersistentId.EnsureFor(cells[1].BoundUnitRoot)
			})).IsSuccess, Is.True);
		yield return null;

		SquadId squadA = system.Repository.GetSquadAt(0).Id;
		SquadId squadB = system.Repository.GetSquadAt(1).Id;
		VehicleId vehicleId = VehiclePersistentId.EnsureFor(vehicleCell.BoundVehicle.gameObject);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.AssignVehicle(squadA, vehicleId)).IsSuccess, Is.True);
		yield return null;

		Assert.That(board.TryGetCardRoot(squadA, out RectTransform cardA), Is.True);
		Assert.That(board.TryGetCardRoot(squadB, out RectTransform cardB), Is.True);

		MissionPrepUnitCellDrag reserveSource =
			cells[2].GetComponentInChildren<MissionPrepUnitCellDrag>(true);
		Assert.That(reserveSource, Is.Not.Null);
		PointerEventData reserveData = BeginCellDrag(cells[2]);

		List<Transform> reserveOverlays = FindActiveCompatibleOverlays(board.transform);
		Assert.That(reserveOverlays.Count, Is.GreaterThan(0));
		for (int i = 0; i < reserveOverlays.Count; i++)
		{
			Assert.That(
				reserveOverlays[i].parent.GetComponent<MissionPrepVehicleSeatSlotView>(),
				Is.Null,
				"reserve unit drag must not highlight vehicle seats");
		}

		ExecuteEvents.Execute(reserveSource.gameObject, reserveData, ExecuteEvents.endDragHandler);
		yield return null;
		Assert.That(FindActiveCompatibleOverlays(board.transform).Count, Is.EqualTo(0));

		SquadBoardUnitDrag source = cardA.GetComponentInChildren<SquadBoardUnitDrag>(true);
		Assert.That(source, Is.Not.Null);
		MissionPrepVehicleRosterBlock vehicleBlock =
			cardA.GetComponentInChildren<MissionPrepVehicleRosterBlock>(true);
		Assert.That(vehicleBlock, Is.Not.Null);
		Assert.That(vehicleBlock.IsExpanded, Is.False);

		PointerEventData data = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Left,
			pointerDrag = source.gameObject,
			position = ScreenPoint(source.transform as RectTransform)
		};
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.beginDragHandler);
		data.dragging = true;

		Assert.That(vehicleBlock.IsExpanded, Is.True);
		List<Transform> overlays = FindActiveCompatibleOverlays(board.transform);
		bool hasSeat = false;
		bool hasOtherSquadSlot = false;
		bool hasOwnSlot = false;
		for (int i = 0; i < overlays.Count; i++)
		{
			Transform parent = overlays[i].parent;
			MissionPrepVehicleSeatSlotView seat = parent.GetComponent<MissionPrepVehicleSeatSlotView>();
			if (seat != null)
			{
				if (seat.Vehicle == vehicleCell.BoundVehicle)
					hasSeat = true;
				continue;
			}

			if (parent == FindBoardZone(cardB, "EmptySlot").transform)
				hasOtherSquadSlot = true;
			if (parent == FindBoardZone(cardA, "EmptySlot").transform)
				hasOwnSlot = true;
		}

		Assert.That(hasSeat, Is.True, "squad unit drag must highlight empty vehicle seats");
		Assert.That(hasOtherSquadSlot, Is.True);
		Assert.That(hasOwnSlot, Is.False, "own subgroup slot is a NoOp and must not be highlighted");

		MissionPrepVehicleSeatSlotView highlightedSeat = null;
		for (int i = 0; i < overlays.Count; i++)
		{
			MissionPrepVehicleSeatSlotView seat =
				overlays[i].parent.GetComponent<MissionPrepVehicleSeatSlotView>();
			if (seat != null && seat.Vehicle == vehicleCell.BoundVehicle)
			{
				highlightedSeat = seat;
				break;
			}
		}

		Assert.That(highlightedSeat, Is.Not.Null);
		data.position = ScreenPoint(highlightedSeat.transform as RectTransform);
		ExecuteEvents.Execute(highlightedSeat.gameObject, data, ExecuteEvents.dropHandler);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);
		yield return null;
		Assert.That(FindActiveCompatibleOverlays(board.transform).Count, Is.EqualTo(0));
		Assert.That(vehicleBlock.IsExpanded, Is.False);

		Assert.That(UnitPersistentId.TryResolve(source.UnitId, out GameObject sourceUnitRoot), Is.True);
		Assert.That(spawner.VehicleAssignments.TryGetUnitAssignment(
			sourceUnitRoot,
			out VehicleController _,
			out VehicleSeatId _), Is.True);
	}
	[UnityTest]
	public IEnumerator SquadCardUnitCell_HoverAndSelection_HighlightCell()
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

		MissionPrepUnitCellView cell = spawner.UnitCells[0];
		Assert.That(cell, Is.Not.Null);
		Assert.That(cell.BoundUnitRoot, Is.Not.Null);

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[]
			{
				UnitPersistentId.EnsureFor(cell.BoundUnitRoot)
			})).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		Transform unitButton = FindChildByName(cardRoot, "UnitButton");
		Assert.That(unitButton, Is.Not.Null);
		Image image = unitButton.GetComponent<Image>();
		Assert.That(image, Is.Not.Null);
		Assert.That(image.color, Is.EqualTo(MissionPrepSquadBoardController.SquadCellIdleColor));

		Transform unitName = FindChildByName(unitButton, "UnitName");
		Assert.That(unitName, Is.Not.Null);
		TextMeshProUGUI callsign = unitName.GetComponent<TextMeshProUGUI>();
		Assert.That(callsign, Is.Not.Null);
		Assert.That(callsign.fontSize, Is.EqualTo(MissionPrepSquadBoardController.UnitCellCallsignFontSize));
		string shortened = MissionPrepSquadBoardController.FitUnitCallsign("VeryLongCallsign", callsign, 24f);
		Assert.That(shortened, Does.EndWith("."));
		Assert.That(shortened.Length, Is.LessThan("VeryLongCallsign".Length));
		Assert.That(shortened, Does.Not.Contain(".."));

		PointerEventData hover = new PointerEventData(EventSystem.current)
		{
			position = ScreenPoint(unitButton as RectTransform)
		};
		ExecuteEvents.Execute(unitButton.gameObject, hover, ExecuteEvents.pointerEnterHandler);

		Color hoverColor = image.color;
		Assert.That(hoverColor, Is.Not.EqualTo(MissionPrepSquadBoardController.SquadCellIdleColor));
		Assert.That(hoverColor.g, Is.GreaterThan(MissionPrepSquadBoardController.SquadCellIdleColor.g));

		ExecuteEvents.Execute(unitButton.gameObject, hover, ExecuteEvents.pointerExitHandler);
		Assert.That(image.color, Is.EqualTo(MissionPrepSquadBoardController.SquadCellIdleColor));

		Button button = unitButton.GetComponent<Button>();
		Assert.That(button, Is.Not.Null);
		button.onClick.Invoke();
		yield return null;
		Assert.That(image.color, Is.EqualTo(MissionPrepSquadBoardController.SquadCellSelectedColor));
	}

	[UnityTest]
	public IEnumerator DragVehicleCell_ShowsOnlyCompatibleTargetsAndDropsOnlyOnThem()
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
		Assert.That(unitCell, Is.Not.Null);
		Assert.That(unitCell.BoundUnitRoot, Is.Not.Null);
		MissionPrepUnitCellView vehicleCell = spawner.VehicleCells[0];
		Assert.That(vehicleCell, Is.Not.Null);
		Assert.That(vehicleCell.BoundVehicle, Is.Not.Null);

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[]
			{
				UnitPersistentId.EnsureFor(unitCell.BoundUnitRoot)
			})).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		Transform vehicleDrop = FindChildByName(cardRoot, "SquadVehicleDrop");
		Assert.That(vehicleDrop, Is.Not.Null);
		MissionPrepSquadBoardDropZone vehicleDropZone =
			vehicleDrop.GetComponent<MissionPrepSquadBoardDropZone>();
		Assert.That(vehicleDropZone, Is.Not.Null);

		PointerEventData data = BeginCellDrag(vehicleCell);
		MissionPrepUnitCellDrag source = vehicleCell.GetComponentInChildren<MissionPrepUnitCellDrag>(true);
		Assert.That(source, Is.Not.Null);

		List<Transform> overlays = FindActiveCompatibleOverlays(board.transform);
		Assert.That(overlays.Count, Is.EqualTo(2));
		bool hasCreate = false;
		bool hasVehicleSlot = false;
		for (int i = 0; i < overlays.Count; i++)
		{
			Transform parent = overlays[i].parent;
			if (parent.name == "CreateSquadCard")
				hasCreate = true;
			if (parent == vehicleDropZone.transform)
				hasVehicleSlot = true;
			Assert.That(parent.name, Is.Not.EqualTo("EmptySlot"));
			Assert.That(parent.name, Is.Not.EqualTo("AddRowSubgroupButton"));
		}

		Assert.That(hasCreate, Is.True);
		Assert.That(hasVehicleSlot, Is.True);
		Assert.That(SquadDragHintController.IsVisible, Is.False);

		MissionPrepSquadBoardDropZone bodyZone = FindBoardZone(cardRoot, "SquadCardBody");
		Assert.That(bodyZone, Is.Not.Null);
		ExecuteEvents.Execute(bodyZone.gameObject, data, ExecuteEvents.dropHandler);
		Assert.That(system.Repository.GetSquad(squadId).AssignedVehicle.HasValue, Is.False);

		ExecuteEvents.Execute(vehicleDropZone.gameObject, data, ExecuteEvents.dropHandler);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);
		yield return null;

		VehicleId vehicleId = VehiclePersistentId.EnsureFor(vehicleCell.BoundVehicle.gameObject);
		Assert.That(system.Repository.GetSquad(squadId).AssignedVehicle, Is.EqualTo(vehicleId));
		Assert.That(FindActiveCompatibleOverlays(board.transform).Count, Is.EqualTo(0));
	}

	[UnityTest]
	public IEnumerator DragReserveUnit_OverTransportCell_DoesNotGetHighlightOrAcceptDrop()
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

		for (int i = 0; i < 120 && spawner.UnitCells.Count < 2; i++)
			yield return null;
		for (int i = 0; i < 120 && spawner.VehicleCells.Count < 1; i++)
			yield return null;

		List<MissionPrepUnitCellView> cells = new List<MissionPrepUnitCellView>(2);
		for (int i = 0; i < spawner.UnitCells.Count && cells.Count < 2; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell != null && cell.BoundUnitRoot != null && !cell.IsVehicleCell)
				cells.Add(cell);
		}

		Assert.That(cells.Count, Is.GreaterThanOrEqualTo(2));
		MissionPrepUnitCellView vehicleCell = spawner.VehicleCells[0];
		Assert.That(vehicleCell, Is.Not.Null);
		Assert.That(vehicleCell.BoundVehicle, Is.Not.Null);

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[]
			{
				UnitPersistentId.EnsureFor(cells[0].BoundUnitRoot)
			})).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		VehicleId vehicleId = VehiclePersistentId.EnsureFor(vehicleCell.BoundVehicle.gameObject);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.AssignVehicle(squadId, vehicleId)).IsSuccess, Is.True);
		yield return null;

		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		Transform transportCell = FindChildByName(cardRoot, "SquadTransportCell");
		Assert.That(transportCell, Is.Not.Null);
		MissionPrepTransportDropZone transportZone =
			transportCell.GetComponent<MissionPrepTransportDropZone>();
		Assert.That(transportZone, Is.Not.Null);

		PointerEventData data = BeginCellDrag(cells[1]);
		MissionPrepUnitCellDrag source = cells[1].GetComponentInChildren<MissionPrepUnitCellDrag>(true);
		Assert.That(source, Is.Not.Null);

		List<Transform> overlays = FindActiveCompatibleOverlays(board.transform);
		for (int i = 0; i < overlays.Count; i++)
			Assert.That(overlays[i].transform.IsChildOf(transportCell), Is.False);
		Assert.That(SquadDragHintController.IsVisible, Is.False);

		data.position = ScreenPoint(transportCell as RectTransform);
		ExecuteEvents.Execute(transportZone.gameObject, data, ExecuteEvents.dropHandler);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);
		yield return null;

		Assert.That(system.Repository.GetSquad(squadId).UnitCount, Is.EqualTo(1));
		Assert.That(cells[1].gameObject.activeSelf, Is.True);
		Assert.That(FindActiveCompatibleOverlays(board.transform).Count, Is.EqualTo(0));
	}

	[UnityTest]
	public IEnumerator DragReserveUnit_OverVehicleSlotRow_IsNotHighlightedOrAccepted()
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

		for (int i = 0; i < 120 && spawner.UnitCells.Count < 2; i++)
			yield return null;

		List<MissionPrepUnitCellView> cells = new List<MissionPrepUnitCellView>(2);
		for (int i = 0; i < spawner.UnitCells.Count && cells.Count < 2; i++)
		{
			MissionPrepUnitCellView cell = spawner.UnitCells[i];
			if (cell != null && cell.BoundUnitRoot != null && !cell.IsVehicleCell)
				cells.Add(cell);
		}

		Assert.That(cells.Count, Is.GreaterThanOrEqualTo(2));

		SquadSystem system = SquadSystem.Instance;
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[]
			{
				UnitPersistentId.EnsureFor(cells[0].BoundUnitRoot)
			})).IsSuccess, Is.True);
		yield return null;

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(board.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		Transform vehicleDrop = FindChildByName(cardRoot, "SquadVehicleDrop");
		Assert.That(vehicleDrop, Is.Not.Null);
		MissionPrepSquadBoardDropZone vehicleDropZone =
			vehicleDrop.GetComponent<MissionPrepSquadBoardDropZone>();
		Assert.That(vehicleDropZone, Is.Not.Null);

		PointerEventData data = BeginCellDrag(cells[1]);
		MissionPrepUnitCellDrag source = cells[1].GetComponentInChildren<MissionPrepUnitCellDrag>(true);
		Assert.That(source, Is.Not.Null);

		List<Transform> overlays = FindActiveCompatibleOverlays(board.transform);
		for (int i = 0; i < overlays.Count; i++)
			Assert.That(overlays[i].transform.IsChildOf(vehicleDrop), Is.False);

		ExecuteEvents.Execute(vehicleDropZone.gameObject, data, ExecuteEvents.dropHandler);
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);
		yield return null;

		Assert.That(system.Repository.GetSquad(squadId).UnitCount, Is.EqualTo(1));
		Assert.That(cells[1].gameObject.activeSelf, Is.True);
		Assert.That(FindActiveCompatibleOverlays(board.transform).Count, Is.EqualTo(0));
	}

	[UnityTest]
	public IEnumerator EditorToggle_KeepsRuntimeCellsUnitsPoseAndCameraStable()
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

		for (int i = 0; i < 120 && spawner.UnitCells.Count < 2; i++)
			yield return null;

		MissionPrepUnitCellView cell = spawner.UnitCells[0];
		Assert.That(cell, Is.Not.Null);
		Assert.That(cell.BoundUnitRoot, Is.Not.Null);
		EntityId cellEntityId = cell.GetEntityId();
		GameObject boundRoot = cell.BoundUnitRoot;
		Vector3 unitPosition = boundRoot.transform.position;
		Quaternion unitRotation = boundRoot.transform.rotation;

		UnitWeaponReadyHandsLayer hands =
			boundRoot.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		Assert.That(hands, Is.Not.Null);
		Assert.That(hands.IsPeacefulNotReady, Is.True);
		Assert.That(hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));

		MissionPrepScreenBindings.Instance.SetMissionPrepWindowOpen(false);
		yield return new WaitForSecondsRealtime(0.16f);
		yield return null;

		Assert.That(MissionPrepScreenBindings.Instance.IsMissionPrepOpen, Is.False);
		Assert.That(spawner.UnitCells.Count, Is.GreaterThanOrEqualTo(2));
		Assert.That(spawner.UnitCells[0], Is.Not.Null);
		Assert.That(spawner.UnitCells[0].GetEntityId(), Is.EqualTo(cellEntityId));
		Assert.That(spawner.UnitCells[0].BoundUnitRoot, Is.SameAs(boundRoot));
		Assert.That(boundRoot.activeInHierarchy, Is.True);
		Assert.That(boundRoot.transform.position, Is.EqualTo(unitPosition));
		Assert.That(Quaternion.Angle(boundRoot.transform.rotation, unitRotation), Is.LessThan(0.1f));
		Assert.That(hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));
		Assert.That(hands.IsPeacefulNotReady, Is.True);

		MissionPrepScreenBindings.Instance.SetMissionPrepWindowOpen(true);
		yield return null;
		yield return null;

		Assert.That(MissionPrepScreenBindings.Instance.IsMissionPrepOpen, Is.True);
		Assert.That(spawner.UnitCells[0], Is.Not.Null);
		Assert.That(spawner.UnitCells[0].GetEntityId(), Is.EqualTo(cellEntityId));
		Assert.That(spawner.UnitCells[0].BoundUnitRoot, Is.SameAs(boundRoot));
		Assert.That(hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));
		Assert.That(hands.IsPeacefulNotReady, Is.True);
	}

	private static PointerEventData BeginCellDrag(MissionPrepUnitCellView _cell)
	{
		Assert.That(_cell, Is.Not.Null);
		MissionPrepUnitCellDrag source = _cell.GetComponentInChildren<MissionPrepUnitCellDrag>(true);
		Assert.That(source, Is.Not.Null);

		PointerEventData data = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Left,
			pointerDrag = source.gameObject,
			position = ScreenPoint(source.transform as RectTransform)
		};
		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.beginDragHandler);
		data.dragging = true;
		return data;
	}

	private static List<Transform> FindActiveDropOverlays(Transform _root)
	{
		List<Transform> result = new List<Transform>(4);
		if (_root == null)
			return result;

		Transform[] transforms = _root.GetComponentsInChildren<Transform>(true);
		for (int i = 0; i < transforms.Length; i++)
		{
			Transform t = transforms[i];
			if (t != null && t.name == "SquadDropHighlightOverlay" && t.gameObject.activeSelf)
				result.Add(t);
		}

		return result;
	}

	private static List<Transform> FindActiveCompatibleOverlays(Transform _root)
	{
		List<Transform> result = new List<Transform>(8);
		if (_root == null)
			return result;

		Transform[] transforms = _root.GetComponentsInChildren<Transform>(true);
		for (int i = 0; i < transforms.Length; i++)
		{
			Transform t = transforms[i];
			if (t != null && t.name == "SquadCompatibleHighlightOverlay" && t.gameObject.activeSelf)
				result.Add(t);
		}

		return result;
	}

	private static bool TryFindCellsWithDifferentPresetEquipment(
		MissionPrepSquadSpawner _spawner,
		out MissionPrepUnitCellView _first,
		out MissionPrepUnitCellView _second,
		out int _firstPreset,
		out int _secondPreset)
	{
		_first = null;
		_second = null;
		_firstPreset = -1;
		_secondPreset = -1;

		if (_spawner == null)
			return false;

		for (int i = 0; i < _spawner.UnitCells.Count; i++)
		{
			MissionPrepUnitCellView cell = _spawner.UnitCells[i];
			if (cell == null || cell.BoundUnitRoot == null || cell.IsVehicleCell)
				continue;

			MissionPrepUnitPresetState state = cell.BoundUnitRoot.GetComponent<MissionPrepUnitPresetState>();
			if (state == null)
				continue;

			if (_first == null)
			{
				_first = cell;
				_firstPreset = state.PresetCatalogIndex;
				continue;
			}

			if (state.PresetCatalogIndex == _firstPreset)
				continue;

			ItemDefinition firstWeapon = ResolvePresetMainHandDefinition(_firstPreset);
			ItemDefinition candidateWeapon = ResolvePresetMainHandDefinition(state.PresetCatalogIndex);
			if (firstWeapon == candidateWeapon)
				continue;

			_second = cell;
			_secondPreset = state.PresetCatalogIndex;
			return true;
		}

		return false;
	}

	private static ItemDefinition ResolvePresetMainHandDefinition(int _presetIndex)
	{
		MissionPrepSharedPresetStore store = MissionPrepSharedPresetStore.Instance;
		if (store == null)
			return null;

		return store.GetSnapshot(_presetIndex).MainHandEquipment.Definition;
	}

	private static void ClickUnitCell(MissionPrepUnitCellView _cell)
	{
		Assert.That(_cell, Is.Not.Null);

		Transform clickArea = _cell.transform.Find("Button");
		Button button = clickArea != null ? clickArea.GetComponent<Button>() : null;
		if (button == null)
			button = _cell.GetComponentInChildren<Button>(true);

		Assert.That(button, Is.Not.Null);
		button.onClick.Invoke();
	}

	private static List<MissionPrepUnitCellView> CollectReserveUnitCells(
		MissionPrepSquadSpawner _spawner,
		int _count)
	{
		List<MissionPrepUnitCellView> cells = new List<MissionPrepUnitCellView>(_count);
		for (int i = 0; i < _spawner.UnitCells.Count && cells.Count < _count; i++)
		{
			MissionPrepUnitCellView cell = _spawner.UnitCells[i];
			if (cell != null && cell.BoundUnitRoot != null && !cell.IsVehicleCell)
				cells.Add(cell);
		}

		Assert.That(cells.Count, Is.EqualTo(_count));
		return cells;
	}

	private static List<UnitId> CollectReserveUnitIds(MissionPrepSquadSpawner _spawner, int _count)
	{
		List<MissionPrepUnitCellView> cells = CollectReserveUnitCells(_spawner, _count);
		List<UnitId> units = new List<UnitId>(cells.Count);
		for (int i = 0; i < cells.Count; i++)
			units.Add(UnitPersistentId.EnsureFor(cells[i].BoundUnitRoot));
		return units;
	}

	private static SquadBoardUnitDrag FindUnitDrag(RectTransform _cardRoot, UnitId _unitId)
	{
		if (_cardRoot == null || _unitId.IsEmpty)
			return null;

		SquadBoardUnitDrag[] drags =
			_cardRoot.GetComponentsInChildren<SquadBoardUnitDrag>(true);
		for (int i = 0; i < drags.Length; i++)
		{
			SquadBoardUnitDrag drag = drags[i];
			if (drag != null && drag.UnitId == _unitId)
				return drag;
		}

		return null;
	}

	private static MissionPrepSquadBoardDropZone FindUnitDropZone(
		RectTransform _cardRoot,
		UnitId _unitId)
	{
		SquadBoardUnitDrag drag = FindUnitDrag(_cardRoot, _unitId);
		return drag != null ? drag.GetComponent<MissionPrepSquadBoardDropZone>() : null;
	}

	private static bool HasActiveCompatibleOverlay(Transform _host)
	{
		if (_host == null)
			return false;

		Transform overlay = _host.Find("SquadCompatibleHighlightOverlay");
		return overlay != null && overlay.gameObject.activeSelf;
	}

	private static void DragBoardUnit(
		RectTransform _sourceCardRoot,
		UnitId _draggedUnitId,
		UnitId _targetUnitId,
		RectTransform _targetCardRoot = null)
	{
		SquadBoardUnitDrag source = FindUnitDrag(_sourceCardRoot, _draggedUnitId);
		MissionPrepSquadBoardDropZone target = FindUnitDropZone(
			_targetCardRoot != null ? _targetCardRoot : _sourceCardRoot,
			_targetUnitId);
		Assert.That(source, Is.Not.Null);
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
	}

	private static Button FindSquadCardUnitButton(Transform _cardRoot, GameObject _unitRoot)
	{
		if (_cardRoot == null || _unitRoot == null)
			return null;

		UnitId unitId = UnitPersistentId.EnsureFor(_unitRoot);
		SquadBoardUnitDrag[] drags = _cardRoot.GetComponentsInChildren<SquadBoardUnitDrag>(true);
		for (int i = 0; i < drags.Length; i++)
		{
			SquadBoardUnitDrag drag = drags[i];
			if (drag == null || drag.UnitId != unitId)
				continue;

			Button button = drag.GetComponent<Button>();
			if (button == null)
				button = drag.GetComponentInChildren<Button>(true);
			return button;
		}

		return null;
	}

	private static void AssertEquipmentPanelShowsPreset(
		MissionPrepLoadoutCoordinator _coordinator,
		int _presetIndex)
	{
		Assert.That(_coordinator, Is.Not.Null);
		Assert.That(_coordinator.EditingPresetCatalogIndex, Is.EqualTo(_presetIndex));

		MissionPrepPresetSnapshot snapshot = _coordinator.GetEditingPresetSnapshot();
		Assert.That(snapshot, Is.Not.Null);

		InventoryPanelView panel = _coordinator.PresetInventoryPanel;
		Assert.That(panel, Is.Not.Null);

		InventorySlotView mainHandSlot = InventorySlotUiUtility.GetMainHandEquipmentSlot(panel);
		Assert.That(mainHandSlot, Is.Not.Null);
		Assert.That(mainHandSlot.Data.Definition, Is.EqualTo(snapshot.MainHandEquipment.Definition));
	}
}
