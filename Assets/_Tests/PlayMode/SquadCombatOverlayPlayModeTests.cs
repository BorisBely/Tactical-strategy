using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class SquadCombatOverlayPlayModeTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";

	private readonly List<GameObject> m_Spawned = new List<GameObject>(4);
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
	public IEnumerator Overlay_CardUsesMissionPrepLayout()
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

		SquadId squadId = system.Repository.GetSquadAt(0).Id;
		Assert.That(overlay.TryGetCardRoot(squadId, out RectTransform cardRoot), Is.True);

		Assert.That(FindChildByName(cardRoot, "SquadCardHeader"), Is.Not.Null);
		Assert.That(FindChildByName(cardRoot, "SquadIcon"), Is.Not.Null);
		Assert.That(FindChildByName(cardRoot, "SubgroupPlate"), Is.Not.Null);

		Transform unitButton = FindChildByName(cardRoot, "UnitButton");
		Assert.That(unitButton, Is.Not.Null);
		Assert.That(FindChildByName(unitButton, "UnitName"), Is.Not.Null);

		RectTransform unitRect = unitButton as RectTransform;
		Assert.That(unitRect.rect.width, Is.EqualTo(44f).Within(0.5f));
		Assert.That(unitRect.rect.height, Is.EqualTo(44f).Within(0.5f));

		Transform icon = FindChildByName(cardRoot, "SquadIcon");
		Assert.That(icon, Is.Not.Null);
		Canvas.ForceUpdateCanvases();
		Vector3[] iconCorners = new Vector3[4];
		Vector3[] unitCorners = new Vector3[4];
		(icon as RectTransform).GetWorldCorners(iconCorners);
		unitRect.GetWorldCorners(unitCorners);
		Assert.That(
			iconCorners[1].y,
			Is.EqualTo(unitCorners[1].y).Within(0.5f),
			"squad icon top must align with first unit top");

		TextMeshProUGUI callsign = FindChildByName(unitButton, "UnitName").GetComponent<TextMeshProUGUI>();
		Assert.That(callsign, Is.Not.Null);
		Assert.That(callsign.text, Is.Not.Empty);
	}

	[UnityTest]
	public IEnumerator Overlay_ChangingOneSquad_KeepsOtherCardInstance()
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

	[UnityTest]
	public IEnumerator Overlay_DragWholeSubgroup_MovesToAnotherSquad()
	{
		EnsureEventSystem();
		yield return null;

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
