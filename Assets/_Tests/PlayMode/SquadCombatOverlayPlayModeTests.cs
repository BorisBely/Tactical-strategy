using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class SquadCombatOverlayPlayModeTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";

	private readonly List<GameObject> m_Spawned = new List<GameObject>(64);
	private GameObject m_UnitPrefab;
	private GameObject m_SystemObject;
	private GameObject m_EventSystemObject;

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
		EscapeInputRouter.ClearLayersForTests();
		SquadDropHighlightVisual.ClearAll();

		SquadSystem system = SquadSystem.Instance;
		if (system != null && system.Rules != null)
		{
			system.Rules.MaxUnitsPerSubgroup = 4;
			system.Rules.MaxSubgroupsPerSquad = 3;
			system.Rules.MaxUnitsPerSquad = 9;
			system.Rules.SubgroupsPerVisualRow = 3;
			system.Rules.UnitGridColumns = 2;
			system.Rules.MaxSquads = 0;
		}

		for (int i = 0; i < m_Spawned.Count; i++)
		{
			if (m_Spawned[i] != null)
				Object.Destroy(m_Spawned[i]);
		}

		m_Spawned.Clear();

		if (m_SystemObject != null)
			Object.DestroyImmediate(m_SystemObject);

		m_SystemObject = null;

		if (m_EventSystemObject != null)
			Object.DestroyImmediate(m_EventSystemObject);

		m_EventSystemObject = null;
	}

	[UnityTest]
	public IEnumerator Overlay_BuildsCardAndSquadMarker()
	{
		RtsUnitMember firstUnit = SpawnUnit(new Vector3(0f, 0f, -8f));
		RtsUnitMember secondUnit = SpawnUnit(new Vector3(3f, 0f, -8f));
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

	[UnityTest]
	public IEnumerator Overlay_CardUsesCompactLayout()
	{
		RtsUnitMember firstUnit = SpawnUnit(new Vector3(0f, 0f, -8f));
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		UnitId firstId = system.EnsureUnitId(firstUnit);

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { firstId })).IsSuccess, Is.True);
		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(system.Commands.Execute(SquadOperationRequest.AddSubgroup(squadId)).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(SquadOperationRequest.AddSubgroup(squadId)).IsSuccess, Is.True);
		Assert.That(system.Repository.GetSquad(squadId).SubgroupCount, Is.EqualTo(3));

		SquadCombatOverlayController overlay =
			Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include);
		Assert.That(overlay, Is.Not.Null);

		for (int i = 0; i < 60 && !overlay.IsInitialized; i++)
			yield return null;

		Assert.That(overlay.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);

		Assert.That(FindChildByName(cardRoot, "SquadCardHeader"), Is.Not.Null);
		Assert.That(FindChildByName(cardRoot, "SquadIcon"), Is.Not.Null);
		Assert.That(FindChildByName(cardRoot, "SubgroupPlate"), Is.Not.Null);

		Transform unitButton = FindChildByName(cardRoot, "UnitButton");
		Assert.That(unitButton, Is.Not.Null);
		Assert.That(FindChildByName(unitButton, "UnitName"), Is.Not.Null);

		Canvas.ForceUpdateCanvases();

		RectTransform unitRect = unitButton as RectTransform;
		Assert.That(unitRect.rect.width, Is.EqualTo(36f).Within(0.5f));
		Assert.That(unitRect.rect.height, Is.EqualTo(36f).Within(0.5f));

		Transform plate = FindChildByName(cardRoot, "SubgroupPlate");
		RectTransform plateRect = plate as RectTransform;
		Assert.That(plateRect.rect.height, Is.EqualTo(14f).Within(0.5f));

		Transform block = plate.parent;
		RectTransform blockRect = block as RectTransform;
		Assert.That(blockRect.rect.width, Is.EqualTo(78f).Within(1f));
		Assert.That(blockRect.rect.height, Is.EqualTo(94f).Within(1f));

		Transform icon = FindChildByName(cardRoot, "SquadIcon");
		RectTransform iconRect = icon as RectTransform;
		Assert.That(iconRect.rect.width, Is.EqualTo(36f).Within(0.5f));
		Assert.That(iconRect.rect.height, Is.EqualTo(36f).Within(0.5f));

		Transform header = FindChildByName(cardRoot, "SquadCardHeader");
		Assert.That((header as RectTransform).rect.height, Is.EqualTo(18f).Within(0.5f));

		Canvas.ForceUpdateCanvases();
		Vector3[] iconCorners = new Vector3[4];
		Vector3[] unitCorners = new Vector3[4];
		iconRect.GetWorldCorners(iconCorners);
		unitRect.GetWorldCorners(unitCorners);
		Assert.That(
			iconCorners[1].y,
			Is.EqualTo(unitCorners[1].y).Within(0.5f),
			"squad icon top must align with first unit top");

		Assert.That(cardRoot.rect.width, Is.EqualTo(283f).Within(2f));
		Assert.That(cardRoot.rect.height, Is.EqualTo(132f).Within(2f));

		TextMeshProUGUI callsign = FindChildByName(unitButton, "UnitName").GetComponent<TextMeshProUGUI>();
		Assert.That(callsign, Is.Not.Null);
		Assert.That(callsign.text, Is.Not.Empty);
		Assert.That(callsign.fontSize, Is.EqualTo(8f).Within(0.01f));
	}

	[UnityTest]
	public IEnumerator Overlay_ChangingOneSquad_KeepsOtherCardInstance()
	{
		RtsUnitMember firstUnit = SpawnUnit(new Vector3(0f, 0f, -8f));
		RtsUnitMember secondUnit = SpawnUnit(new Vector3(3f, 0f, -8f));
		RtsUnitMember thirdUnit = SpawnUnit(new Vector3(6f, 0f, -8f));
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		UnitId firstId = system.EnsureUnitId(firstUnit);
		UnitId secondId = system.EnsureUnitId(secondUnit);
		UnitId thirdId = system.EnsureUnitId(thirdUnit);

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { firstId, secondId })).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { thirdId })).IsSuccess, Is.True);

		SquadCombatOverlayController overlay =
			Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include);
		Assert.That(overlay, Is.Not.Null);

		for (int i = 0; i < 60 && !overlay.IsInitialized; i++)
			yield return null;

		Assert.That(overlay.BuiltCardCount, Is.EqualTo(2));

		SquadId firstSquadId = system.Repository.GetSquadAt(0).Id;
		SquadId secondSquadId = system.Repository.GetSquadAt(1).Id;
		Assert.That(overlay.TryGetCardRoot(firstSquadId, out RectTransform firstRoot), Is.True);
		Assert.That(overlay.TryGetCardRoot(secondSquadId, out RectTransform secondRoot), Is.True);

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.RemoveUnits(new[] { secondId })).IsSuccess, Is.True);

		Assert.That(overlay.TryGetCardRoot(firstSquadId, out RectTransform rebuiltRoot), Is.True);
		Assert.That(overlay.TryGetCardRoot(secondSquadId, out RectTransform untouchedRoot), Is.True);
		Assert.That(untouchedRoot, Is.SameAs(secondRoot));
		Assert.That(rebuiltRoot, Is.Not.SameAs(firstRoot));
		Assert.That(overlay.BuiltCardCount, Is.EqualTo(2));
	}

	[UnityTest]
	public IEnumerator Overlay_DragUnitToAnotherSquad_MovesUnit()
	{
		EnsureEventSystem();
		yield return null;

		RtsUnitMember firstUnit = SpawnUnit(new Vector3(0f, 0f, -8f));
		RtsUnitMember secondUnit = SpawnUnit(new Vector3(3f, 0f, -8f));
		RtsUnitMember thirdUnit = SpawnUnit(new Vector3(6f, 0f, -8f));
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		UnitId firstId = system.EnsureUnitId(firstUnit);
		UnitId secondId = system.EnsureUnitId(secondUnit);
		UnitId thirdId = system.EnsureUnitId(thirdUnit);

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { firstId, secondId })).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { thirdId })).IsSuccess, Is.True);

		SquadCombatOverlayController overlay =
			Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include);
		Assert.That(overlay, Is.Not.Null);

		for (int i = 0; i < 60 && !overlay.IsInitialized; i++)
			yield return null;

		SquadId sourceSquadId = system.Repository.GetSquadAt(0).Id;
		SquadId targetSquadId = system.Repository.GetSquadAt(1).Id;
		Assert.That(overlay.TryGetCardRoot(sourceSquadId, out RectTransform sourceRoot), Is.True);
		Assert.That(overlay.TryGetCardRoot(targetSquadId, out RectTransform targetRoot), Is.True);

		SquadBoardUnitDrag source = sourceRoot.GetComponentInChildren<SquadBoardUnitDrag>(true);
		Assert.That(source, Is.Not.Null);
		SquadCombatOverlayDropZone target = FindDropZone(targetRoot, "Subgroup");
		Assert.That(target, Is.Not.Null);

		Drag(source, target);

		SquadDefinition sourceSquad = system.Repository.GetSquad(sourceSquadId);
		SquadDefinition targetSquad = system.Repository.GetSquad(targetSquadId);
		Assert.That(sourceSquad.UnitCount, Is.EqualTo(1));
		Assert.That(targetSquad.UnitCount, Is.EqualTo(2));
	}

	[UnityTest]
	public IEnumerator Overlay_RightClickUnitMenu_RemovesUnitToReserve()
	{
		EnsureEventSystem();
		yield return null;

		RtsUnitMember firstUnit = SpawnUnit(new Vector3(0f, 0f, -8f));
		RtsUnitMember secondUnit = SpawnUnit(new Vector3(3f, 0f, -8f));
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

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(overlay.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);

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

		Assert.That(system.Repository.GetSquad(squadId).UnitCount, Is.EqualTo(1));
		Assert.That(system.Repository.ContainsUnit(unitDrag.UnitId), Is.False);
		Assert.That(system.MissionRoster.ContainsUnit(unitDrag.UnitId), Is.False);
	}

	[UnityTest]
	public IEnumerator Overlay_DragPreview_ShowsReasonAndFutureCount()
	{
		EnsureEventSystem();
		yield return null;

		RtsUnitMember firstUnit = SpawnUnit(new Vector3(0f, 0f, -8f));
		RtsUnitMember secondUnit = SpawnUnit(new Vector3(3f, 0f, -8f));
		RtsUnitMember thirdUnit = SpawnUnit(new Vector3(6f, 0f, -8f));
		RtsUnitMember fourthUnit = SpawnUnit(new Vector3(9f, 0f, -8f));
		RtsUnitMember fifthUnit = SpawnUnit(new Vector3(12f, 0f, -8f));
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		UnitId firstId = system.EnsureUnitId(firstUnit);
		UnitId secondId = system.EnsureUnitId(secondUnit);
		UnitId thirdId = system.EnsureUnitId(thirdUnit);
		UnitId fourthId = system.EnsureUnitId(fourthUnit);
		UnitId fifthId = system.EnsureUnitId(fifthUnit);

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { firstId, secondId, thirdId, fourthId })).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { fifthId })).IsSuccess, Is.True);

		SquadCombatOverlayController overlay =
			Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include);
		Assert.That(overlay, Is.Not.Null);

		for (int i = 0; i < 60 && !overlay.IsInitialized; i++)
			yield return null;
		yield return null;

		SquadId fullSquadId = system.Repository.GetSquadAt(0).Id;
		SquadId sourceSquadId = system.Repository.GetSquadAt(1).Id;
		Assert.That(overlay.TryGetCardRoot(fullSquadId, out RectTransform fullRoot), Is.True);
		Assert.That(overlay.TryGetCardRoot(sourceSquadId, out RectTransform sourceRoot), Is.True);

		SquadBoardUnitDrag source = sourceRoot.GetComponentInChildren<SquadBoardUnitDrag>(true);
		SquadCombatOverlayDropZone fullSubgroup = FindDropZone(fullRoot, "Subgroup");
		SquadCombatOverlayDropZone newSubgroup = FindDropZone(fullRoot, "NewSubgroupDrop");
		Assert.That(source, Is.Not.Null);
		Assert.That(fullSubgroup, Is.Not.Null);
		Assert.That(newSubgroup, Is.Not.Null);

		PointerEventData data = BeginDrag(source);
		Assert.That(
			source.DraggedUnits.Count,
			Is.GreaterThan(0),
			$"drag units={source.DraggedUnits.Count}");
		data.dragging = true;

		DragOver(source, data, fullSubgroup);
		Assert.That(
			SquadDragHintController.IsVisible,
			Is.True,
			$"hint text='{SquadDragHintController.Text}'");
		Assert.That(SquadDragHintController.Text, Does.Contain("5 из 4"));

		DragOver(source, data, newSubgroup);
		Assert.That(SquadDragHintController.Text, Does.Contain("Новая подгруппа: 1"));

		ExecuteEvents.Execute(source.gameObject, data, ExecuteEvents.endDragHandler);
		Assert.That(SquadDragHintController.IsVisible, Is.False);
	}

	[UnityTest]
	public IEnumerator Overlay_DragWholeSubgroup_MovesToAnotherSquad()
	{
		EnsureEventSystem();
		yield return null;

		RtsUnitMember firstUnit = SpawnUnit(new Vector3(0f, 0f, -8f));
		RtsUnitMember secondUnit = SpawnUnit(new Vector3(3f, 0f, -8f));
		RtsUnitMember thirdUnit = SpawnUnit(new Vector3(6f, 0f, -8f));
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		UnitId firstId = system.EnsureUnitId(firstUnit);
		UnitId secondId = system.EnsureUnitId(secondUnit);
		UnitId thirdId = system.EnsureUnitId(thirdUnit);

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { firstId, secondId })).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { thirdId })).IsSuccess, Is.True);

		SquadCombatOverlayController overlay =
			Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include);
		Assert.That(overlay, Is.Not.Null);

		for (int i = 0; i < 60 && !overlay.IsInitialized; i++)
			yield return null;
		yield return null;

		SquadId targetSquadId = system.Repository.GetSquadAt(0).Id;
		SquadId sourceSquadId = system.Repository.GetSquadAt(1).Id;
		SubgroupId sourceSubgroupId = system.Repository.GetSquad(sourceSquadId).Subgroups[0].Id;

		Assert.That(overlay.TryGetCardRoot(targetSquadId, out RectTransform targetRoot), Is.True);
		Assert.That(overlay.TryGetCardRoot(sourceSquadId, out RectTransform sourceRoot), Is.True);

		SquadSubgroupDrag source = sourceRoot.GetComponentInChildren<SquadSubgroupDrag>(true);
		SquadCombatOverlayDropZone target = FindDropZone(targetRoot, "SquadCard");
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
	public IEnumerator Overlay_FiveSquads_FitReferenceHeight_WithoutScroll()
	{
		SquadSystem system = SquadSystem.Instance;
		List<UnitId> unitIds = new List<UnitId>(45);

		for (int i = 0; i < 45; i++)
		{
			Vector3 position = new Vector3((i % 9) * 2f, 0f, -8f - (i / 9) * 2.5f);
			RtsUnitMember member = SpawnUnit(position);
			unitIds.Add(system.EnsureUnitId(member));
		}

		yield return null;

		for (int s = 0; s < 5; s++)
		{
			List<UnitId> squadUnits = unitIds.GetRange(s * 9, 9);
			Assert.That(system.Commands.Execute(
				SquadOperationRequest.CreateSquad(squadUnits)).IsSuccess, Is.True);
			Assert.That(system.Repository.GetSquadAt(s).SubgroupCount, Is.EqualTo(3));
		}

		SquadCombatOverlayController overlay =
			Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include);
		Assert.That(overlay, Is.Not.Null);

		for (int i = 0; i < 60 && !overlay.IsInitialized; i++)
			yield return null;

		Canvas.ForceUpdateCanvases();

		Assert.That(overlay.BuiltCardCount, Is.EqualTo(5));

		RectTransform canvasRect = FindChildByName(overlay.transform, "Canvas") as RectTransform;
		RectTransform panelRect = FindChildByName(overlay.transform, "SquadPanel") as RectTransform;
		RectTransform contentRect = FindChildByName(overlay.transform, "Content") as RectTransform;
		RectTransform toolbarRect = FindChildByName(overlay.transform, "Toolbar") as RectTransform;
		Assert.That(canvasRect, Is.Not.Null);
		Assert.That(panelRect, Is.Not.Null);
		Assert.That(contentRect, Is.Not.Null);
		Assert.That(toolbarRect, Is.Not.Null);

		ScrollRect scroll = panelRect.GetComponent<ScrollRect>();
		Assert.That(scroll, Is.Not.Null);
		Assert.That(scroll.vertical, Is.False, "5 squads must fit without scroll");

		float availableReferenceHeight = 1080f - 24f;
		float availableCanvasHeight = canvasRect.rect.height - 24f;
		Assert.That(panelRect.rect.height, Is.LessThanOrEqualTo(availableReferenceHeight + 0.5f));
		Assert.That(panelRect.rect.height, Is.LessThanOrEqualTo(availableCanvasHeight + 0.5f));
		Assert.That(panelRect.rect.width, Is.EqualTo(283f).Within(2f));
		Assert.That(panelRect.rect.height, Is.EqualTo(700f).Within(10f));
		Assert.That(
			contentRect.rect.height + toolbarRect.rect.height,
			Is.LessThanOrEqualTo(availableReferenceHeight + 0.5f));

		Vector3[] panelCorners = new Vector3[4];
		Vector3[] canvasCorners = new Vector3[4];
		panelRect.GetWorldCorners(panelCorners);
		canvasRect.GetWorldCorners(canvasCorners);
		Assert.That(panelCorners[1].y, Is.LessThanOrEqualTo(canvasCorners[1].y + 0.5f));
		Assert.That(panelCorners[3].x, Is.LessThanOrEqualTo(canvasCorners[3].x + 0.5f));
		Assert.That(panelCorners[0].y, Is.GreaterThanOrEqualTo(canvasCorners[0].y - 0.5f));
		Assert.That(panelCorners[0].x, Is.GreaterThanOrEqualTo(canvasCorners[0].x - 0.5f));

		float previousBottom = float.MaxValue;
		for (int i = 0; i < 5; i++)
		{
			SquadId squadId = system.Repository.GetSquadAt(i).Id;
			Assert.That(overlay.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
			Assert.That(cardRoot.rect.width, Is.EqualTo(283f).Within(2f));
			Assert.That(cardRoot.rect.height, Is.EqualTo(132f).Within(2f));

			Vector3[] cardCorners = new Vector3[4];
			cardRoot.GetWorldCorners(cardCorners);
			Assert.That(cardCorners[1].y, Is.LessThanOrEqualTo(panelCorners[1].y + 0.5f));
			Assert.That(cardCorners[0].y, Is.GreaterThanOrEqualTo(panelCorners[0].y - 0.5f));
			Assert.That(cardCorners[0].x, Is.GreaterThanOrEqualTo(panelCorners[0].x - 0.5f));
			Assert.That(cardCorners[2].x, Is.LessThanOrEqualTo(panelCorners[2].x + 0.5f));
			Assert.That(cardCorners[1].y, Is.LessThanOrEqualTo(previousBottom + 0.5f));
			previousBottom = cardCorners[0].y;
		}
	}

	[UnityTest]
	public IEnumerator Overlay_NoOpaqueBackgrounds_AndStatesReadable()
	{
		RtsUnitMember firstUnit = SpawnUnit(new Vector3(0f, 0f, -8f));
		RtsUnitMember secondUnit = SpawnUnit(new Vector3(3f, 0f, -8f));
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

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(overlay.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		Canvas.ForceUpdateCanvases();
		system.Selection.ClearSelection();
		yield return null;
		Assert.That(system.Selection.GetSquadState(squadId), Is.EqualTo(SquadSelectionState.None));

		AssertNoOpaqueBackground(FindChildByName(overlay.transform, "SquadPanel"), "SquadPanel");
		AssertNoOpaqueBackground(FindChildByName(overlay.transform, "Toolbar"), "Toolbar");
		AssertNoOpaqueBackground(FindChildByName(overlay.transform, "Viewport"), "Viewport");
		AssertNoOpaqueBackground(cardRoot, "SquadCard");
		AssertNoOpaqueBackground(FindChildByName(cardRoot, "SquadCardHeader"), "SquadCardHeader");
		AssertNoOpaqueBackground(FindChildByName(cardRoot, "Subgroup_1"), "Subgroup");

		Transform toolbar = FindChildByName(overlay.transform, "Toolbar");
		Assert.That(FindChildByText(toolbar, "Отряды"), Is.Null);
		Transform createButton = FindChildByName(toolbar, "CreateSquadButton");
		Transform filterButton = FindChildByName(toolbar, "FilterButton");
		Assert.That(createButton, Is.Not.Null);
		Assert.That(filterButton, Is.Not.Null);
		Assert.That(FindChildByText(createButton, "+"), Is.Not.Null);
		Assert.That(FindChildByText(filterButton, "Все"), Is.Not.Null);

		Image squadIcon = FindChildByName(cardRoot, "SquadIcon").GetComponent<Image>();
		Image plate = FindChildByName(cardRoot, "SubgroupPlate").GetComponent<Image>();
		Image unitImage = FindChildByName(cardRoot, "UnitButton").GetComponent<Image>();
		Assert.That(squadIcon.color.a, Is.GreaterThan(0.5f));
		Assert.That(plate.color.a, Is.GreaterThan(0.5f));
		Assert.That(unitImage.color.a, Is.GreaterThan(0.5f));

		Transform frame = FindChildByName(cardRoot, "CardSelectionFrame");
		Assert.That(frame, Is.Not.Null, "compact card needs a selection frame");
		Assert.That(frame.gameObject.activeSelf, Is.False, "None state hides selection frame");
		Assert.That(squadIcon.color, Is.EqualTo(MissionPrepSquadBoardController.SquadCellIdleColor));

		system.Selection.SelectSquad(squadId);
		yield return null;
		Assert.That(system.Selection.GetSquadState(squadId), Is.EqualTo(SquadSelectionState.Full));
		Assert.That(frame.gameObject.activeSelf, Is.True, "Full state shows selection frame");
		Color fullFrameColor = FindFirstImageColor(frame);
		Color fullIconColor = squadIcon.color;
		Assert.That(fullIconColor, Is.EqualTo(InventoryUiTheme.UnitCellSelected));

		system.Selection.SelectUnit(firstId);
		yield return null;
		Assert.That(system.Selection.GetSquadState(squadId), Is.EqualTo(SquadSelectionState.Partial));
		Assert.That(frame.gameObject.activeSelf, Is.True, "Partial state shows selection frame");
		Color partialFrameColor = FindFirstImageColor(frame);
		Color partialIconColor = squadIcon.color;
		Assert.That(partialFrameColor, Is.Not.EqualTo(fullFrameColor));
		Assert.That(partialIconColor, Is.Not.EqualTo(fullIconColor));
		Assert.That(partialIconColor, Is.Not.EqualTo(MissionPrepSquadBoardController.SquadCellIdleColor));

		system.Selection.ClearSelection();
		yield return null;
		Assert.That(frame.gameObject.activeSelf, Is.False, "None state hides selection frame");
		Assert.That(squadIcon.color, Is.EqualTo(MissionPrepSquadBoardController.SquadCellIdleColor));

		UnitHealth firstHealth = firstUnit.GetComponentInChildren<UnitHealth>(true);
		UnitHealth secondHealth = secondUnit.GetComponentInChildren<UnitHealth>(true);
		Assert.That(firstHealth, Is.Not.Null);
		Assert.That(secondHealth, Is.Not.Null);
		firstHealth.EnterDead();
		secondHealth.EnterDead();
		system.NotifyUnitAvailabilityChanged(firstId, false);
		system.NotifyUnitAvailabilityChanged(secondId, false);

		Assert.That(system.Selection.GetSquadState(squadId), Is.EqualTo(SquadSelectionState.Unavailable));
		Assert.That(frame.gameObject.activeSelf, Is.False, "Unavailable state hides selection frame");
		Button squadButton = FindChildByName(cardRoot, "SquadIcon").GetComponent<Button>();
		Assert.That(squadButton.interactable, Is.False);
		Assert.That(squadIcon.color.a, Is.GreaterThan(0.5f));

		Assert.That(IsHighlightOverlayActive(cardRoot), Is.False);
	}

	[UnityTest]
	public IEnumerator Overlay_SingleSquad_PanelIsContentFit()
	{
		RtsUnitMember firstUnit = SpawnUnit(new Vector3(0f, 0f, -8f));
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		UnitId firstId = system.EnsureUnitId(firstUnit);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { firstId })).IsSuccess, Is.True);
		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(system.Commands.Execute(SquadOperationRequest.AddSubgroup(squadId)).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(SquadOperationRequest.AddSubgroup(squadId)).IsSuccess, Is.True);

		SquadCombatOverlayController overlay =
			Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include);
		Assert.That(overlay, Is.Not.Null);

		for (int i = 0; i < 60 && !overlay.IsInitialized; i++)
			yield return null;

		Canvas.ForceUpdateCanvases();
		RectTransform panelRect = FindChildByName(overlay.transform, "SquadPanel") as RectTransform;
		Assert.That(panelRect, Is.Not.Null);
		Assert.That(panelRect.rect.width, Is.EqualTo(283f).Within(2f));
		Assert.That(panelRect.rect.height, Is.EqualTo(156f).Within(4f));

		Assert.That(overlay.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		Assert.That(cardRoot.rect.width, Is.EqualTo(283f).Within(2f));
		Assert.That(cardRoot.rect.height, Is.EqualTo(132f).Within(2f));

		ScrollRect scroll = panelRect.GetComponent<ScrollRect>();
		Assert.That(scroll, Is.Not.Null);
		Assert.That(scroll.vertical, Is.False);
	}

	[UnityTest]
	public IEnumerator Overlay_EmptyList_DoesNotInflatePanel()
	{
		SquadCombatOverlayController overlay =
			Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include);
		Assert.That(overlay, Is.Not.Null);

		for (int i = 0; i < 60 && !overlay.IsInitialized; i++)
			yield return null;

		Canvas.ForceUpdateCanvases();
		Assert.That(overlay.BuiltCardCount, Is.EqualTo(0));

		RectTransform panelRect = FindChildByName(overlay.transform, "SquadPanel") as RectTransform;
		Assert.That(panelRect, Is.Not.Null);
		Assert.That(panelRect.rect.height, Is.LessThanOrEqualTo(30f));
		Assert.That(panelRect.rect.height, Is.GreaterThanOrEqualTo(18f));
		Assert.That(panelRect.rect.width, Is.LessThanOrEqualTo(120f));

		ScrollRect scroll = panelRect.GetComponent<ScrollRect>();
		Assert.That(scroll, Is.Not.Null);
		Assert.That(scroll.vertical, Is.False);

		Transform createButton = FindChildByName(overlay.transform, "CreateSquadButton");
		Transform filterButton = FindChildByName(overlay.transform, "FilterButton");
		Assert.That(createButton, Is.Not.Null);
		Assert.That(filterButton, Is.Not.Null);
		Assert.That(createButton.gameObject.activeInHierarchy, Is.True);
		Assert.That(filterButton.gameObject.activeInHierarchy, Is.True);
		Assert.That(createButton.GetComponent<Button>().interactable, Is.True);
		Assert.That(filterButton.GetComponent<Button>().interactable, Is.True);
	}

	[UnityTest]
	public IEnumerator Overlay_Overflow_EnablesScroll_AndKeepsPosition()
	{
		SquadSystem system = SquadSystem.Instance;
		system.Rules.MaxSubgroupsPerSquad = 12;
		system.Rules.SubgroupsPerVisualRow = 1;
		system.Rules.MaxUnitsPerSquad = 12;

		List<UnitId> unitIds = new List<UnitId>(3);
		for (int i = 0; i < 3; i++)
		{
			RtsUnitMember unit = SpawnUnit(new Vector3(i * 3f, 0f, -8f));
			unitIds.Add(system.EnsureUnitId(unit));
		}

		yield return null;

		List<SquadId> squadIds = new List<SquadId>(3);
		for (int i = 0; i < 3; i++)
		{
			Assert.That(system.Commands.Execute(
				SquadOperationRequest.CreateSquad(new[] { unitIds[i] })).IsSuccess, Is.True);
			SquadId squadId = system.Repository.GetSquadAt(i).Id;
			for (int s = 0; s < 3; s++)
				Assert.That(system.Commands.Execute(SquadOperationRequest.AddSubgroup(squadId)).IsSuccess, Is.True);
			Assert.That(system.Repository.GetSquad(squadId).SubgroupCount, Is.EqualTo(4));
			squadIds.Add(squadId);
		}

		SquadCombatOverlayController overlay =
			Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include);
		Assert.That(overlay, Is.Not.Null);

		for (int i = 0; i < 60 && !overlay.IsInitialized; i++)
			yield return null;

		Canvas.ForceUpdateCanvases();
		RectTransform canvasRect = FindChildByName(overlay.transform, "Canvas") as RectTransform;
		RectTransform panelRect = FindChildByName(overlay.transform, "SquadPanel") as RectTransform;
		RectTransform viewportRect = FindChildByName(overlay.transform, "Viewport") as RectTransform;
		RectTransform contentRect = FindChildByName(overlay.transform, "Content") as RectTransform;
		Assert.That(canvasRect, Is.Not.Null);
		Assert.That(panelRect, Is.Not.Null);
		Assert.That(viewportRect, Is.Not.Null);
		Assert.That(contentRect, Is.Not.Null);

		ScrollRect scroll = panelRect.GetComponent<ScrollRect>();
		Assert.That(scroll, Is.Not.Null);
		Assert.That(scroll.vertical, Is.True, "overflow content must enable vertical scroll");
		Assert.That(panelRect.rect.height, Is.LessThanOrEqualTo(canvasRect.rect.height - 24f + 0.5f));
		Assert.That(contentRect.rect.height, Is.GreaterThan(viewportRect.rect.height + 0.5f));

		system.Selection.SelectSquad(squadIds[2]);
		yield return null;
		Canvas.ForceUpdateCanvases();

		Assert.That(overlay.TryGetCardRoot(squadIds[2], out RectTransform selectedCard), Is.True);
		Vector3[] cardCorners = new Vector3[4];
		Vector3[] viewportCorners = new Vector3[4];
		selectedCard.GetWorldCorners(cardCorners);
		viewportRect.GetWorldCorners(viewportCorners);
		Assert.That(cardCorners[1].y, Is.LessThanOrEqualTo(viewportCorners[1].y + 0.5f));
		Assert.That(cardCorners[0].y, Is.GreaterThanOrEqualTo(viewportCorners[0].y - 0.5f));

		system.Selection.ClearSelection();
		yield return null;
		scroll.verticalNormalizedPosition = 0.35f;
		yield return null;
		float savedPosition = scroll.verticalNormalizedPosition;

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.SetIdentity(squadIds[2], 3, "Отряд X")).IsSuccess, Is.True);
		yield return null;
		Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(savedPosition).Within(0.02f));
	}

	[UnityTest]
	public IEnumerator Overlay_Idle_EmptyAreasPassThrough()
	{
		EnsureEventSystem();
		yield return null;

		RtsUnitMember firstUnit = SpawnUnit(new Vector3(0f, 0f, -8f));
		RtsUnitMember secondUnit = SpawnUnit(new Vector3(3f, 0f, -8f));
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		UnitId firstId = system.EnsureUnitId(firstUnit);
		UnitId secondId = system.EnsureUnitId(secondUnit);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { firstId })).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { secondId })).IsSuccess, Is.True);

		SquadCombatOverlayController overlay =
			Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include);
		Assert.That(overlay, Is.Not.Null);

		for (int i = 0; i < 60 && !overlay.IsInitialized; i++)
			yield return null;

		yield return null;
		Canvas.ForceUpdateCanvases();
		SquadId firstSquadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(overlay.TryGetCardRoot(firstSquadId, out RectTransform cardRoot), Is.True);

		RectTransform blockRect = FindChildByName(cardRoot, "Subgroup_1") as RectTransform;
		Transform newSubgroup = FindChildByName(cardRoot, "NewSubgroupDrop");
		Assert.That(blockRect, Is.Not.Null);
		Assert.That(newSubgroup, Is.Not.Null);

		Vector2 cardCorner = EmptyCornerPoint(cardRoot);
		Vector2 blockCorner = EmptyCornerPoint(blockRect);
		Vector2 newSubgroupCenter = ScreenPoint(newSubgroup as RectTransform);

		Assert.That(AnyOverlayHit(RaycastAt(cardCorner), overlay), Is.False, "empty card padding must pass through");
		Assert.That(AnyOverlayHit(RaycastAt(blockCorner), overlay), Is.False, "empty subgroup padding must pass through");
		Assert.That(AnyOverlayHit(RaycastAt(newSubgroupCenter), overlay), Is.False, "idle NewSubgroupDrop must pass through");

		RectTransform iconRect = FindChildByName(cardRoot, "SquadIcon") as RectTransform;
		Assert.That(AnyOverlayHit(RaycastAt(ScreenPoint(iconRect)), overlay), Is.True, "functional tile must remain clickable");
	}

	[UnityTest]
	public IEnumerator Overlay_DragTargets_EnabledSynchronously_ClearedOnEndEscapeDisable()
	{
		EnsureEventSystem();
		yield return null;

		RtsUnitMember firstUnit = SpawnUnit(new Vector3(0f, 0f, -8f));
		RtsUnitMember secondUnit = SpawnUnit(new Vector3(3f, 0f, -8f));
		RtsUnitMember thirdUnit = SpawnUnit(new Vector3(6f, 0f, -8f));
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		UnitId firstId = system.EnsureUnitId(firstUnit);
		UnitId secondId = system.EnsureUnitId(secondUnit);
		UnitId thirdId = system.EnsureUnitId(thirdUnit);

		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { firstId, secondId })).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { thirdId })).IsSuccess, Is.True);

		SquadCombatOverlayController overlay =
			Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include);
		Assert.That(overlay, Is.Not.Null);

		for (int i = 0; i < 60 && !overlay.IsInitialized; i++)
			yield return null;

		Canvas.ForceUpdateCanvases();
		yield return null;

		SquadId sourceSquadId = system.Repository.GetSquadAt(0).Id;
		SquadId targetSquadId = system.Repository.GetSquadAt(1).Id;
		Assert.That(overlay.TryGetCardRoot(sourceSquadId, out RectTransform sourceRoot), Is.True);
		Assert.That(overlay.TryGetCardRoot(targetSquadId, out RectTransform targetRoot), Is.True);

		SquadCombatOverlayDropZone targetSubgroupZone = FindDropZone(targetRoot, "Subgroup");
		SquadCombatOverlayDropZone newSubgroupZone = FindDropZone(targetRoot, "NewSubgroupDrop");
		SquadCombatOverlayDropZone targetCardZone = FindDropZone(targetRoot, "SquadCard");
		Assert.That(targetSubgroupZone, Is.Not.Null);
		Assert.That(newSubgroupZone, Is.Not.Null);
		Assert.That(targetCardZone, Is.Not.Null);

		RectTransform targetBlock = targetSubgroupZone.transform as RectTransform;
		RectTransform newSubgroupRect = newSubgroupZone.transform as RectTransform;
		Vector2 blockCorner = EmptyCornerPoint(targetBlock);
		Vector2 cardCorner = EmptyCornerPoint(targetRoot);
		Vector2 newSubgroupCenter = ScreenPoint(newSubgroupRect);

		CanvasGroup newSubgroupGroup = newSubgroupRect.GetComponent<CanvasGroup>();
		Assert.That(newSubgroupGroup, Is.Not.Null);
		Assert.That(newSubgroupRect.rect.height, Is.EqualTo(12f).Within(0.5f));
		Assert.That(newSubgroupGroup.alpha, Is.EqualTo(0f).Within(0.01f));

		Assert.That(AnyOverlayHit(RaycastAt(blockCorner), overlay), Is.False);
		Assert.That(AnyOverlayHit(RaycastAt(cardCorner), overlay), Is.False);
		Assert.That(AnyOverlayHit(RaycastAt(newSubgroupCenter), overlay), Is.False);

		SquadBoardUnitDrag unitDrag = sourceRoot.GetComponentInChildren<SquadBoardUnitDrag>(true);
		Assert.That(unitDrag, Is.Not.Null);

		PointerEventData data = BeginDrag(unitDrag);
		Assert.That(ResolveZoneFromHits(RaycastAt(blockCorner)), Is.SameAs(targetSubgroupZone),
			"subgroup drop zone must enable synchronously in OnBeginDrag");
		Assert.That(ResolveZoneFromHits(RaycastAt(cardCorner)), Is.SameAs(targetCardZone),
			"card drop zone must enable synchronously in OnBeginDrag");
		Assert.That(ResolveZoneFromHits(RaycastAt(newSubgroupCenter)), Is.SameAs(newSubgroupZone),
			"new subgroup drop zone must enable synchronously in OnBeginDrag");
		Assert.That(newSubgroupGroup.alpha, Is.GreaterThan(0.5f));

		data.dragging = true;
		DragOver(unitDrag, data, targetSubgroupZone);
		Assert.That(IsHighlightOverlayActive(targetSubgroupZone.transform), Is.True,
			"drag highlight must use SquadDropHighlightVisual overlay");

		data.position = new Vector2(2f, 2f);
		ExecuteEvents.Execute(unitDrag.gameObject, data, ExecuteEvents.endDragHandler);
		Assert.That(system.Repository.GetSquad(targetSquadId).UnitCount, Is.EqualTo(1));
		Assert.That(AnyOverlayHit(RaycastAt(blockCorner), overlay), Is.False);
		Assert.That(AnyOverlayHit(RaycastAt(cardCorner), overlay), Is.False);
		Assert.That(AnyOverlayHit(RaycastAt(newSubgroupCenter), overlay), Is.False);
		Assert.That(IsHighlightOverlayActive(targetSubgroupZone.transform), Is.False);
		Assert.That(newSubgroupGroup.alpha, Is.EqualTo(0f).Within(0.01f));

		PointerEventData escapeData = BeginDrag(unitDrag);
		Assert.That(AnyOverlayHit(RaycastAt(cardCorner), overlay), Is.True);
		escapeData.dragging = true;
		DragOver(unitDrag, escapeData, targetSubgroupZone);
		Assert.That(EscapeInputRouter.TryHandleTopLayer(), Is.True);
		Assert.That(AnyOverlayHit(RaycastAt(cardCorner), overlay), Is.False);
		Assert.That(IsHighlightOverlayActive(targetSubgroupZone.transform), Is.False);
		Assert.That(newSubgroupGroup.alpha, Is.EqualTo(0f).Within(0.01f));

		PointerEventData dropData = BeginDrag(unitDrag);
		dropData.dragging = true;
		DragOver(unitDrag, dropData, targetSubgroupZone);
		ExecuteEvents.Execute(targetSubgroupZone.gameObject, dropData, ExecuteEvents.dropHandler);
		ExecuteEvents.Execute(unitDrag.gameObject, dropData, ExecuteEvents.endDragHandler);
		Assert.That(system.Repository.GetSquad(targetSquadId).UnitCount, Is.EqualTo(2));
		Assert.That(system.Repository.GetSquad(sourceSquadId).UnitCount, Is.EqualTo(1));
		Assert.That(AnyOverlayHit(RaycastAt(cardCorner), overlay), Is.False);
		Assert.That(IsHighlightOverlayActive(targetSubgroupZone.transform), Is.False);

		yield return null;
		Canvas.ForceUpdateCanvases();

		Assert.That(overlay.TryGetCardRoot(targetSquadId, out RectTransform targetRootAfterDrop), Is.True);
		SquadCombatOverlayDropZone targetCardAfterDrop = FindDropZone(targetRootAfterDrop, "SquadCard");
		Assert.That(targetCardAfterDrop, Is.Not.Null);
		Vector2 cardCornerAfterDrop = EmptyCornerPoint(targetRootAfterDrop);
		CanvasGroup targetGroupAfterDrop =
			FindChildByName(targetRootAfterDrop, "NewSubgroupDrop").GetComponent<CanvasGroup>();
		Assert.That(targetGroupAfterDrop, Is.Not.Null);

		Assert.That(overlay.TryGetCardRoot(sourceSquadId, out RectTransform ambientSourceRoot), Is.True);
		SquadSubgroupDrag subgroupDrag = ambientSourceRoot.GetComponentInChildren<SquadSubgroupDrag>(true);
		Assert.That(subgroupDrag, Is.Not.Null);
		PointerEventData subgroupData = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Left,
			pointerDrag = subgroupDrag.gameObject,
			position = ScreenPoint(subgroupDrag.transform as RectTransform)
		};
		ExecuteEvents.Execute(subgroupDrag.gameObject, subgroupData, ExecuteEvents.beginDragHandler);
		Assert.That(AnyOverlayHit(RaycastAt(cardCornerAfterDrop), overlay), Is.True);
		subgroupData.dragging = true;
		DragOverSubgroup(subgroupDrag, subgroupData, targetCardAfterDrop);
		Assert.That(EscapeInputRouter.TryHandleTopLayer(), Is.True);
		Assert.That(AnyOverlayHit(RaycastAt(cardCornerAfterDrop), overlay), Is.False);
		Assert.That(IsHighlightOverlayActive(targetCardAfterDrop.transform), Is.False);

		Assert.That(overlay.TryGetCardRoot(sourceSquadId, out RectTransform disableSourceRoot), Is.True);
		SquadBoardUnitDrag disableDrag = disableSourceRoot.GetComponentInChildren<SquadBoardUnitDrag>(true);
		Assert.That(disableDrag, Is.Not.Null);
		PointerEventData disableData = BeginDrag(disableDrag);
		Assert.That(AnyOverlayHit(RaycastAt(cardCornerAfterDrop), overlay), Is.True);
		disableDrag.gameObject.SetActive(false);
		Assert.That(AnyOverlayHit(RaycastAt(cardCornerAfterDrop), overlay), Is.False);
		Assert.That(targetGroupAfterDrop.alpha, Is.EqualTo(0f).Within(0.01f));
	}

	[UnityTest]
	public IEnumerator Overlay_Collapse_HidesBodyAndRestores()
	{
		RtsUnitMember firstUnit = SpawnUnit(new Vector3(0f, 0f, -8f));
		RtsUnitMember secondUnit = SpawnUnit(new Vector3(3f, 0f, -8f));
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		UnitId firstId = system.EnsureUnitId(firstUnit);
		UnitId secondId = system.EnsureUnitId(secondUnit);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { firstId, secondId })).IsSuccess, Is.True);
		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		system.Selection.SelectSquad(squadId);
		yield return null;

		SquadCombatOverlayController overlay =
			Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include);
		Assert.That(overlay, Is.Not.Null);

		for (int i = 0; i < 60 && !overlay.IsInitialized; i++)
			yield return null;

		Assert.That(overlay.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		Canvas.ForceUpdateCanvases();
		float expandedHeight = cardRoot.rect.height;
		Assert.That(expandedHeight, Is.EqualTo(132f).Within(2f));

		Transform collapseTransform = FindChildByName(cardRoot, "CollapseButton");
		Assert.That(collapseTransform, Is.Not.Null);
		collapseTransform.GetComponent<Button>().onClick.Invoke();
		yield return null;

		Assert.That(overlay.TryGetCardRoot(squadId, out RectTransform collapsedRoot), Is.True);
		Canvas.ForceUpdateCanvases();
		Assert.That(collapsedRoot.rect.height, Is.EqualTo(22f).Within(1f));
		Transform body = FindChildByName(collapsedRoot, "SquadCardBody");
		Assert.That(body, Is.Not.Null);
		Assert.That(body.gameObject.activeSelf, Is.False);
		Assert.That(system.Selection.GetSquadState(squadId), Is.EqualTo(SquadSelectionState.Full));
		Transform collapsedFrame = FindChildByName(collapsedRoot, "CardSelectionFrame");
		Assert.That(collapsedFrame, Is.Not.Null);
		Assert.That(collapsedFrame.gameObject.activeSelf, Is.True);

		Transform collapseAgain = FindChildByName(collapsedRoot, "CollapseButton");
		Assert.That(collapseAgain, Is.Not.Null);
		collapseAgain.GetComponent<Button>().onClick.Invoke();
		yield return null;

		Assert.That(overlay.TryGetCardRoot(squadId, out RectTransform restoredRoot), Is.True);
		Canvas.ForceUpdateCanvases();
		Assert.That(restoredRoot.rect.height, Is.EqualTo(expandedHeight).Within(1f));
		Assert.That(FindChildByName(restoredRoot, "SquadCardBody").gameObject.activeSelf, Is.True);
		Assert.That(system.Selection.GetSquadState(squadId), Is.EqualTo(SquadSelectionState.Full));
	}

	[UnityTest]
	public IEnumerator Overlay_Filter_HidesDestroyedAndUpdatesPanel()
	{
		RtsUnitMember firstUnit = SpawnUnit(new Vector3(0f, 0f, -8f));
		RtsUnitMember secondUnit = SpawnUnit(new Vector3(3f, 0f, -8f));
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		UnitId firstId = system.EnsureUnitId(firstUnit);
		UnitId secondId = system.EnsureUnitId(secondUnit);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { firstId })).IsSuccess, Is.True);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { secondId })).IsSuccess, Is.True);

		SquadCombatOverlayController overlay =
			Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include);
		Assert.That(overlay, Is.Not.Null);

		for (int i = 0; i < 60 && !overlay.IsInitialized; i++)
			yield return null;

		Assert.That(overlay.BuiltCardCount, Is.EqualTo(2));
		Assert.That(system.Commands.ApplyCasualties(new[] { secondId }, system.RuntimeStates).IsSuccess, Is.True);
		Assert.That(overlay.BuiltCardCount, Is.EqualTo(2));

		RectTransform panelRect = FindChildByName(overlay.transform, "SquadPanel") as RectTransform;
		Assert.That(panelRect, Is.Not.Null);
		Canvas.ForceUpdateCanvases();
		float allHeight = panelRect.rect.height;

		Transform filterButton = FindChildByName(overlay.transform, "FilterButton");
		Assert.That(filterButton, Is.Not.Null);
		filterButton.GetComponent<Button>().onClick.Invoke();
		yield return null;

		Assert.That(overlay.BuiltCardCount, Is.EqualTo(1));
		Assert.That(FindChildByText(filterButton, "Живые"), Is.Not.Null);
		Canvas.ForceUpdateCanvases();
		Assert.That(panelRect.rect.height, Is.LessThan(allHeight));
		Assert.That(panelRect.rect.height, Is.EqualTo(156f).Within(4f));

		filterButton.GetComponent<Button>().onClick.Invoke();
		yield return null;

		Assert.That(overlay.BuiltCardCount, Is.EqualTo(2));
		Assert.That(FindChildByText(filterButton, "Все"), Is.Not.Null);
		Canvas.ForceUpdateCanvases();
		Assert.That(panelRect.rect.height, Is.EqualTo(allHeight).Within(1f));
	}

	[UnityTest]
	public IEnumerator Overlay_Vehicle_HeaderButtonSelectsVehicle()
	{
		GameObject vehiclePrefab = LoadVehiclePrefab();
		Assert.That(vehiclePrefab, Is.Not.Null);

		GameObject vehicleObject = Object.Instantiate(vehiclePrefab, new Vector3(6f, 0f, -8f), Quaternion.identity);
		vehicleObject.SetActive(true);
		vehicleObject.name = "Vehicle_OverlayTestClone";
		m_Spawned.Add(vehicleObject);

		RtsUnitMember unit = SpawnUnit(new Vector3(0f, 0f, -8f));
		yield return null;

		SquadSystem system = SquadSystem.Instance;
		VehicleController vehicle = vehicleObject.GetComponentInChildren<VehicleController>(true);
		Assert.That(vehicle, Is.Not.Null);
		VehicleId vehicleId = VehiclePersistentId.EnsureFor(vehicle.gameObject);
		Assert.That(vehicleId.IsEmpty, Is.False);

		UnitId unitId = system.EnsureUnitId(unit);
		Assert.That(system.Commands.Execute(
			SquadOperationRequest.CreateSquad(new[] { unitId })).IsSuccess, Is.True);
		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		SquadOperationResult assign = system.Commands.Execute(
			SquadOperationRequest.AssignVehicle(squadId, vehicleId));
		Assert.That(assign.IsSuccess, Is.True, "assign vehicle: " + SquadValidationText.First(assign.Validation));

		SquadCombatOverlayController overlay =
			Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include);
		Assert.That(overlay, Is.Not.Null);

		for (int i = 0; i < 60 && !overlay.IsInitialized; i++)
			yield return null;

		Assert.That(overlay.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);
		Transform header = FindChildByName(cardRoot, "SquadCardHeader");
		Transform vehicleButtonTransform = FindChildByName(header, "VehicleButton");
		Assert.That(vehicleButtonTransform, Is.Not.Null, "vehicle button must stay in card header");
		TextMeshProUGUI vehicleLabel = vehicleButtonTransform.GetComponentInChildren<TextMeshProUGUI>(true);
		Assert.That(vehicleLabel, Is.Not.Null);
		Assert.That(vehicleLabel.text, Is.Not.Empty);

		vehicleButtonTransform.GetComponent<Button>().onClick.Invoke();
		yield return null;

		Assert.That(RtsUnitSelectionManager.Instance.HasSelectedVehicle, Is.True);
	}

	[UnityTest]
	public IEnumerator Overlay_Idle_120Frames_NoRebuildsNoAllocations()
	{
		SquadSystem system = SquadSystem.Instance;
		List<UnitId> unitIds = new List<UnitId>(5);
		for (int i = 0; i < 5; i++)
		{
			RtsUnitMember member = SpawnUnit(new Vector3(i * 3f, 0f, -8f));
			unitIds.Add(system.EnsureUnitId(member));
		}

		yield return null;

		for (int i = 0; i < 5; i++)
		{
			Assert.That(system.Commands.Execute(
				SquadOperationRequest.CreateSquad(new[] { unitIds[i] })).IsSuccess, Is.True);
			SquadId squadId = system.Repository.GetSquadAt(i).Id;
			Assert.That(system.Commands.Execute(SquadOperationRequest.AddSubgroup(squadId)).IsSuccess, Is.True);
			Assert.That(system.Commands.Execute(SquadOperationRequest.AddSubgroup(squadId)).IsSuccess, Is.True);
		}

		SquadCombatOverlayController overlay =
			Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include);
		Assert.That(overlay, Is.Not.Null);

		for (int i = 0; i < 60 && !overlay.IsInitialized; i++)
			yield return null;

		Assert.That(overlay.BuiltCardCount, Is.EqualTo(5));
		Canvas.ForceUpdateCanvases();

		GameObject[] sceneRoots = SceneManager.GetActiveScene().GetRootGameObjects();
		for (int i = 0; i < sceneRoots.Length; i++)
		{
			if (sceneRoots[i] != null && sceneRoots[i] != m_SystemObject)
				sceneRoots[i].SetActive(false);
		}

		GameObject idleCameraObject = new GameObject("OverlayIdleCamera", typeof(Camera));
		idleCameraObject.transform.SetParent(m_SystemObject.transform, false);
		idleCameraObject.tag = "MainCamera";

		for (int i = 0; i < 5; i++)
			yield return null;

		SquadId[] squadIds = new SquadId[5];
		EntityId[] rootIds = new EntityId[5];
		Vector2[] positions = new Vector2[5];
		Vector2[] sizes = new Vector2[5];
		for (int i = 0; i < 5; i++)
		{
			squadIds[i] = system.Repository.GetSquadAt(i).Id;
			Assert.That(overlay.TryGetCardRoot(squadIds[i], out RectTransform root), Is.True);
			rootIds[i] = root.GetEntityId();
			positions[i] = root.anchoredPosition;
			sizes[i] = root.rect.size;
		}

		System.GC.Collect();
		System.GC.WaitForPendingFinalizers();
		System.GC.Collect();
		yield return null;

		long previousMem = System.GC.GetTotalMemory(false);
		long positiveAllocTotal = 0;
		for (int frame = 0; frame < 120; frame++)
		{
			yield return null;
			long mem = System.GC.GetTotalMemory(false);
			long delta = mem - previousMem;
			if (delta > 0)
				positiveAllocTotal += delta;
			previousMem = mem;
		}

		int rebuilds = 0;
		for (int i = 0; i < 5; i++)
		{
			Assert.That(overlay.TryGetCardRoot(squadIds[i], out RectTransform root), Is.True);
			if (!root.GetEntityId().Equals(rootIds[i]))
				rebuilds++;
			Assert.That(root.anchoredPosition, Is.EqualTo(positions[i]));
			Assert.That(root.rect.size, Is.EqualTo(sizes[i]));
		}

		UnityEngine.Debug.Log(
			$"[SquadHudIdle] frames=120 rebuilds={rebuilds} positiveAllocTotal={positiveAllocTotal} B positiveAllocPerFrame={positiveAllocTotal / 120f:F3} B");

		Assert.That(overlay.BuiltCardCount, Is.EqualTo(5));
		Assert.That(rebuilds, Is.EqualTo(0), "idle must not rebuild cards");
		Assert.That(positiveAllocTotal, Is.EqualTo(0L), "idle HUD must not allocate managed memory");
	}

	private static PointerEventData BeginDrag(SquadBoardUnitDrag _source)
	{
		PointerEventData data = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Left,
			pointerDrag = _source.gameObject,
			position = ScreenPoint(_source.transform as RectTransform)
		};
		ExecuteEvents.Execute(_source.gameObject, data, ExecuteEvents.beginDragHandler);
		return data;
	}

	private static void DragOver(
		SquadBoardUnitDrag _source,
		PointerEventData _data,
		SquadCombatOverlayDropZone _target)
	{
		_data.position = ScreenPoint(_target.transform as RectTransform);
		ExecuteEvents.Execute(_source.gameObject, _data, ExecuteEvents.dragHandler);
	}

	private static void DragOverSubgroup(
		SquadSubgroupDrag _source,
		PointerEventData _data,
		SquadCombatOverlayDropZone _target)
	{
		_data.position = ScreenPoint(_target.transform as RectTransform);
		ExecuteEvents.Execute(_source.gameObject, _data, ExecuteEvents.dragHandler);
	}

	private void EnsureEventSystem()
	{
		if (EventSystem.current != null)
			return;

		m_EventSystemObject = new GameObject(
			"EventSystem_OverlayTest",
			typeof(EventSystem),
			typeof(InputSystemUIInputModule));
	}

	private static SquadCombatOverlayDropZone FindDropZone(RectTransform _root, string _name)
	{
		SquadCombatOverlayDropZone[] zones =
			_root.GetComponentsInChildren<SquadCombatOverlayDropZone>(true);
		for (int i = 0; i < zones.Length; i++)
		{
			if (zones[i].transform.name == _name
			    || zones[i].transform.name.StartsWith(_name + "_", System.StringComparison.Ordinal))
				return zones[i];
		}

		return null;
	}

	private static Transform FindChildByName(Transform _root, string _name)
	{
		Transform[] children = _root.GetComponentsInChildren<Transform>(true);
		for (int i = 0; i < children.Length; i++)
		{
			if (children[i].name == _name)
				return children[i];
		}

		return null;
	}

	private static TextMeshProUGUI FindChildByText(Transform _root, string _text)
	{
		TextMeshProUGUI[] texts = _root.GetComponentsInChildren<TextMeshProUGUI>(true);
		for (int i = 0; i < texts.Length; i++)
		{
			if (texts[i].text == _text)
				return texts[i];
		}

		return null;
	}

	private static void AssertNoOpaqueBackground(Transform _root, string _label)
	{
		Assert.That(_root, Is.Not.Null, _label + " is missing");
		Image image = _root.GetComponent<Image>();
		if (image != null)
		{
			Assert.That(
				image.color.a,
				Is.LessThanOrEqualTo(0.01f),
				_label + " must not have a visible background, alpha=" + image.color.a);
		}
	}

	private static Color FindFirstImageColor(Transform _root)
	{
		Image[] images = _root.GetComponentsInChildren<Image>(true);
		Assert.That(images, Is.Not.Empty, "selection frame needs images");
		return images[0].color;
	}

	private static bool IsHighlightOverlayActive(Transform _host)
	{
		if (_host == null)
			return false;

		Transform[] children = _host.GetComponentsInChildren<Transform>(true);
		for (int i = 0; i < children.Length; i++)
		{
			if (children[i].name == "SquadDropHighlightOverlay")
				return children[i].gameObject.activeSelf;
		}

		return false;
	}

	private static Vector2 EmptyCornerPoint(RectTransform _rect)
	{
		if (_rect == null)
			return Vector2.zero;

		Vector3 local = new Vector3(_rect.rect.xMin + 1f, _rect.rect.yMin + 1f, 0f);
		return RectTransformUtility.WorldToScreenPoint(null, _rect.TransformPoint(local));
	}

	private static List<RaycastResult> RaycastAt(Vector2 _screenPoint)
	{
		PointerEventData data = new PointerEventData(EventSystem.current)
		{
			position = _screenPoint
		};
		List<RaycastResult> results = new List<RaycastResult>(16);
		EventSystem.current.RaycastAll(data, results);
		return results;
	}

	private static bool AnyOverlayHit(List<RaycastResult> _results, SquadCombatOverlayController _overlay)
	{
		for (int i = 0; i < _results.Count; i++)
		{
			GameObject hit = _results[i].gameObject;
			if (hit != null && hit.transform.IsChildOf(_overlay.transform))
				return true;
		}

		return false;
	}

	private static SquadCombatOverlayDropZone ResolveZoneFromHits(List<RaycastResult> _results)
	{
		for (int i = 0; i < _results.Count; i++)
		{
			GameObject hit = _results[i].gameObject;
			if (hit == null)
				continue;

			SquadCombatOverlayDropZone zone = hit.GetComponentInParent<SquadCombatOverlayDropZone>();
			if (zone != null)
				return zone;
		}

		return null;
	}

	private static void Drag(SquadBoardUnitDrag _source, SquadCombatOverlayDropZone _target)
	{
		PointerEventData data = new PointerEventData(EventSystem.current);
		data.button = PointerEventData.InputButton.Left;
		data.pointerDrag = _source.gameObject;
		data.position = ScreenPoint(_source.transform as RectTransform);

		ExecuteEvents.Execute(_source.gameObject, data, ExecuteEvents.beginDragHandler);
		data.position = ScreenPoint(_target.transform as RectTransform);
		ExecuteEvents.Execute(_source.gameObject, data, ExecuteEvents.dragHandler);
		ExecuteEvents.Execute(_target.gameObject, data, ExecuteEvents.dropHandler);
		ExecuteEvents.Execute(_source.gameObject, data, ExecuteEvents.endDragHandler);
	}

	private static Vector2 ScreenPoint(RectTransform _rect)
	{
		if (_rect == null)
			return Vector2.zero;

		return RectTransformUtility.WorldToScreenPoint(null, _rect.TransformPoint(_rect.rect.center));
	}

	private static GameObject LoadVehiclePrefab()
	{
#if UNITY_EDITOR
		return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
			"Assets/Prefabs/Vehicles/Light_Armored_Car.prefab");
#else
		return null;
#endif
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
