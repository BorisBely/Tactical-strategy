using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class MissionPrepAvailableEquipmentPerformanceTests
{
	private const string k_ScenePath = "Assets/Scenes/SampleScene.unity";
	private const int c_MeasureRuns = 12;
	private const int c_WarmupRuns = 2;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		LogAssert.ignoreFailingMessages = true;
		SceneManager.LoadScene(k_ScenePath, LoadSceneMode.Single);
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
	public IEnumerator AvailableList_FullCatalogRepaintMeasurements()
	{
		MissionPrepScreenBindings bindings = MissionPrepScreenBindings.Instance;
		Assert.That(bindings, Is.Not.Null);
		MissionPrepAvailableEquipmentCatalog catalog =
			Object.FindAnyObjectByType<MissionPrepAvailableEquipmentCatalog>(FindObjectsInactive.Include);
		Assert.That(catalog, Is.Not.Null);

		var openWatch = System.Diagnostics.Stopwatch.StartNew();
		bindings.SetMissionPrepWindowOpen(true);
		openWatch.Stop();
		yield return null;
		yield return null;
		UnityEngine.Debug.Log($"[AvailableEquipPerf] openMs={openWatch.Elapsed.TotalMilliseconds:F2}");

		MissionPrepLoadoutCoordinator coordinator = MissionPrepLoadoutCoordinator.Instance;
		Assert.That(coordinator, Is.Not.Null);
		MissionPrepAvailableEquipmentCategoryFilter filter =
			Object.FindAnyObjectByType<MissionPrepAvailableEquipmentCategoryFilter>(FindObjectsInactive.Include);
		Assert.That(filter, Is.Not.Null);

		List<InventorySlotRuntimeData> source = new List<InventorySlotRuntimeData>();
		catalog.BuildSlotList(source);
		Assert.That(source.Count, Is.GreaterThan(24));

		RunRepaintMeasurements(coordinator, "full", source.Count);

		int bestCategoryCount = -1;
		MissionPrepAvailableEquipmentFilterCategory bestCategory = MissionPrepAvailableEquipmentFilterCategory.Mods;
		for (int c = 0; c <= (int)MissionPrepAvailableEquipmentFilterCategory.Extra; c++)
		{
			MissionPrepAvailableEquipmentFilterCategory category = (MissionPrepAvailableEquipmentFilterCategory)c;
			int count = 0;
			for (int i = 0; i < source.Count; i++)
			{
				if (MissionPrepAvailableEquipmentFilterClassifier.Matches(source[i].Definition, category))
					count++;
			}

			if (count > bestCategoryCount)
			{
				bestCategoryCount = count;
				bestCategory = category;
			}
		}

		Assert.That(bestCategoryCount, Is.GreaterThan(0));
		filter.HandleCategoryClicked(bestCategory);
		Assert.That(coordinator.AvailableEquipmentPanel.Slots.Count, Is.EqualTo(bestCategoryCount));
		RunRepaintMeasurements(coordinator, "filtered_" + bestCategory, bestCategoryCount);
		filter.HandleCategoryClicked(bestCategory);
	}

	[UnityTest]
	public IEnumerator AvailableList_FilterSwitch_ReusesPooledSlots()
	{
		yield return OpenMissionPrep();

		MissionPrepLoadoutCoordinator coordinator = MissionPrepLoadoutCoordinator.Instance;
		MissionPrepAvailableEquipmentCategoryFilter filter =
			Object.FindAnyObjectByType<MissionPrepAvailableEquipmentCategoryFilter>(FindObjectsInactive.Include);
		MissionPrepAvailableEquipmentCatalog catalog =
			Object.FindAnyObjectByType<MissionPrepAvailableEquipmentCatalog>(FindObjectsInactive.Include);
		Assert.That(coordinator, Is.Not.Null);
		Assert.That(filter, Is.Not.Null);
		Assert.That(catalog, Is.Not.Null);

		List<InventorySlotRuntimeData> source = new List<InventorySlotRuntimeData>();
		catalog.BuildSlotList(source);
		List<InventorySlotRuntimeData> expectedMods = new List<InventorySlotRuntimeData>(source);
		MissionPrepAvailableEquipmentFilterClassifier.FilterInPlace(
			expectedMods,
			MissionPrepAvailableEquipmentFilterCategory.Mods);

		InventoryPanelView panel = coordinator.AvailableEquipmentPanel;
		Assert.That(panel, Is.Not.Null);
		List<InventorySlotView> initialSlots = new List<InventorySlotView>(panel.Slots);
		Assert.That(initialSlots.Count, Is.GreaterThan(24));
		AssertSlotDefinitionOrder(panel, source);

		filter.HandleCategoryClicked(MissionPrepAvailableEquipmentFilterCategory.Mods);
		Assert.That(panel.Slots.Count, Is.EqualTo(expectedMods.Count));
		Assert.That(panel.Slots.Count, Is.LessThan(initialSlots.Count));
		AssertSlotDefinitionOrder(panel, expectedMods);
		for (int i = 0; i < panel.Slots.Count; i++)
			Assert.That(initialSlots.Contains(panel.Slots[i]), Is.True, "slot must be reused from pool");

		filter.HandleCategoryClicked(MissionPrepAvailableEquipmentFilterCategory.Mods);
		Assert.That(panel.Slots.Count, Is.EqualTo(initialSlots.Count));
		AssertSlotDefinitionOrder(panel, source);
		for (int i = 0; i < panel.Slots.Count; i++)
			Assert.That(initialSlots.Contains(panel.Slots[i]), Is.True, "slot must be reused from pool");
		yield return null;
	}

	[UnityTest]
	public IEnumerator AvailableList_ViewportCulling_ShowsOnlyVisibleRowsAndUpdatesOnScroll()
	{
		yield return OpenMissionPrep();

		MissionPrepLoadoutCoordinator coordinator = MissionPrepLoadoutCoordinator.Instance;
		Assert.That(coordinator, Is.Not.Null);
		InventoryPanelView panel = coordinator.AvailableEquipmentPanel;
		Assert.That(panel, Is.Not.Null);
		ScrollRect scroll = panel.GetComponentInChildren<ScrollRect>(true);
		Assert.That(scroll, Is.Not.Null);
		Assert.That(scroll.viewport, Is.Not.Null);

		InventoryScrollViewportCuller culler = panel.GetComponent<InventoryScrollViewportCuller>();
		Assert.That(culler, Is.Not.Null);

		int totalSlots = panel.Slots.Count;
		Assert.That(totalSlots, Is.GreaterThan(24));
		Assert.That(culler.VisibleChildCount, Is.GreaterThan(0));
		Assert.That(culler.VisibleChildCount, Is.LessThan(totalSlots));
		int visibleAtTop = culler.VisibleChildCount;

		Assert.That(panel.Slots[0].IsVisualsCulled, Is.False);
		Assert.That(HasUnculledGraphic(panel.Slots[0]), Is.True);
		Assert.That(panel.Slots[totalSlots - 1].IsVisualsCulled, Is.True);
		Assert.That(AllGraphicsCulled(panel.Slots[totalSlots - 1]), Is.True);

		List<InventoryPanelSectionHeader> headers = CollectActiveGroupHeaders(panel.SlotsContainerTransform);
		Assert.That(headers.Count, Is.GreaterThan(0));
		Assert.That(headers[0].IsVisualsCulled, Is.False);
		Assert.That(headers[headers.Count - 1].IsVisualsCulled, Is.True);

		scroll.StopMovement();
		scroll.verticalNormalizedPosition = 0f;
		yield return null;
		yield return null;

		Assert.That(panel.Slots[0].IsVisualsCulled, Is.True);
		Assert.That(AllGraphicsCulled(panel.Slots[0]), Is.True);
		Assert.That(panel.Slots[totalSlots - 1].IsVisualsCulled, Is.False);
		Assert.That(HasUnculledGraphic(panel.Slots[totalSlots - 1]), Is.True);
		Assert.That(headers[0].IsVisualsCulled, Is.True);
		Assert.That(headers[headers.Count - 1].IsVisualsCulled, Is.False);

		scroll.StopMovement();
		scroll.verticalNormalizedPosition = 0.5f;
		yield return null;
		yield return null;

		Assert.That(panel.Slots[0].IsVisualsCulled, Is.True);
		Assert.That(panel.Slots[totalSlots - 1].IsVisualsCulled, Is.True);
		bool hasMiddleVisible = false;
		for (int i = 1; i < totalSlots - 1; i++)
		{
			if (!panel.Slots[i].IsVisualsCulled)
			{
				hasMiddleVisible = true;
				break;
			}
		}

		Assert.That(hasMiddleVisible, Is.True);
		UnityEngine.Debug.Log(
			$"[AvailableEquipPerf] cull visibleTop={visibleAtTop} visibleMid={culler.VisibleChildCount} " +
			$"totalSlots={totalSlots} totalActiveChildren={CountActiveChildren(panel.SlotsContainerTransform)}");
		MeasureScrollUpdates(scroll);

		MissionPrepScreenBindings.Instance.SetMissionPrepWindowOpen(false);
		yield return null;
		yield return null;
		MissionPrepScreenBindings.Instance.SetMissionPrepWindowOpen(true);
		yield return null;
		yield return null;

		panel = coordinator.AvailableEquipmentPanel;
		culler = panel.GetComponent<InventoryScrollViewportCuller>();
		Assert.That(panel.Slots.Count, Is.EqualTo(totalSlots));
		Assert.That(culler, Is.Not.Null);

		scroll = panel.GetComponentInChildren<ScrollRect>(true);
		Assert.That(scroll, Is.Not.Null);
		scroll.StopMovement();
		scroll.verticalNormalizedPosition = 1f;
		yield return null;
		yield return null;
		Assert.That(panel.Slots[0].IsVisualsCulled, Is.False);
		Assert.That(panel.Slots[totalSlots - 1].IsVisualsCulled, Is.True);

		panel.SetViewportCullingEnabled(false);
		Assert.That(panel.Slots[0].IsVisualsCulled, Is.False);
		Assert.That(panel.Slots[totalSlots - 1].IsVisualsCulled, Is.False);
		scroll.StopMovement();
		scroll.verticalNormalizedPosition = 0f;
		yield return null;
		yield return null;
		Assert.That(panel.Slots[0].IsVisualsCulled, Is.False);
		Assert.That(panel.Slots[totalSlots - 1].IsVisualsCulled, Is.False);

		panel.SetViewportCullingEnabled(true);
		Assert.That(panel.Slots[0].IsVisualsCulled, Is.True);
		Assert.That(panel.Slots[totalSlots - 1].IsVisualsCulled, Is.False);
	}

	private static void MeasureScrollUpdates(ScrollRect _scroll)
	{
		_scroll.StopMovement();
		for (int i = 0; i < c_WarmupRuns; i++)
			_scroll.verticalNormalizedPosition = (i & 1) == 0 ? 0.2f : 0.8f;

		var samples = new List<float>(20);
		for (int i = 0; i < 20; i++)
		{
			float position = (i & 1) == 0 ? 0.2f : 0.8f;
			var watch = System.Diagnostics.Stopwatch.StartNew();
			_scroll.verticalNormalizedPosition = position;
			watch.Stop();
			samples.Add((float)watch.Elapsed.TotalMilliseconds);
		}

		samples.Sort();
		float median = samples[samples.Count / 2];
		float p95 = samples[Mathf.Min(samples.Count - 1, Mathf.CeilToInt(samples.Count * 0.95f) - 1)];
		UnityEngine.Debug.Log(
			$"[AvailableEquipPerf] scrollUpdate runs=20 medianMs={median:F3} p95Ms={p95:F3}");
		Assert.That(p95, Is.LessThanOrEqualTo(0.5f), $"scroll update p95 {p95:F3} ms exceeds budget");
	}

	private static int CountActiveChildren(Transform _content)
	{
		if (_content == null)
			return 0;

		int count = 0;
		for (int i = 0; i < _content.childCount; i++)
		{
			Transform child = _content.GetChild(i);
			if (child != null && child.gameObject.activeSelf)
				count++;
		}

		return count;
	}

	[UnityTest]
	public IEnumerator AvailableList_IdleAfterRepaint_DoesNotRefreshOrAllocate()
	{
		yield return OpenMissionPrep();
		yield return null;
		yield return null;

		MissionPrepLoadoutCoordinator coordinator = MissionPrepLoadoutCoordinator.Instance;
		Assert.That(coordinator, Is.Not.Null);
		InventoryPanelView panel = coordinator.AvailableEquipmentPanel;
		ScrollRect scroll = panel.GetComponentInChildren<ScrollRect>(true);
		InventoryScrollViewportCuller culler = panel.GetComponent<InventoryScrollViewportCuller>();
		Assert.That(scroll, Is.Not.Null);
		Assert.That(culler, Is.Not.Null);

		scroll.StopMovement();
		scroll.verticalNormalizedPosition = 0.5f;
		yield return null;
		yield return null;

		int refreshBeforeIdle = culler.RefreshCount;
		for (int i = 0; i < 60; i++)
			yield return null;

		Assert.That(culler.RefreshCount, Is.EqualTo(refreshBeforeIdle), "culler must not poll in idle");
		UnityEngine.Debug.Log(
			$"[AvailableEquipPerf] idle60 refreshes={culler.RefreshCount - refreshBeforeIdle}");

		for (int i = 0; i < 5; i++)
			culler.RefreshNow();
		long beforeRefresh = System.GC.GetTotalMemory(false);
		for (int i = 0; i < 50; i++)
			culler.RefreshNow();
		long afterRefresh = System.GC.GetTotalMemory(false);
		long refreshAlloc = afterRefresh - beforeRefresh;
		UnityEngine.Debug.Log($"[AvailableEquipPerf] cullRefresh50 heapDelta={refreshAlloc}B");
		Assert.That(refreshAlloc, Is.LessThan(4096), "culler refresh must not allocate in steady state");
	}

	private static void AssertSlotDefinitionOrder(
		InventoryPanelView _panel,
		IReadOnlyList<InventorySlotRuntimeData> _expected)
	{
		Assert.That(_panel, Is.Not.Null);
		Assert.That(_panel.Slots.Count, Is.EqualTo(_expected.Count));
		for (int i = 0; i < _expected.Count; i++)
		{
			Assert.That(
				_panel.Slots[i].Data.Definition,
				Is.SameAs(_expected[i].Definition),
				$"slot order mismatch at {i}");
		}
	}

	private static IEnumerator OpenMissionPrep()
	{
		MissionPrepScreenBindings bindings = MissionPrepScreenBindings.Instance;
		Assert.That(bindings, Is.Not.Null);
		bindings.SetMissionPrepWindowOpen(true);
		yield return null;
		yield return null;
	}

	private static List<InventoryPanelSectionHeader> CollectActiveGroupHeaders(Transform _content)
	{
		var headers = new List<InventoryPanelSectionHeader>();
		if (_content == null)
			return headers;

		for (int i = 0; i < _content.childCount; i++)
		{
			Transform child = _content.GetChild(i);
			if (child == null || !child.gameObject.activeSelf)
				continue;
			if (child.TryGetComponent(out InventoryPanelSectionHeader header))
				headers.Add(header);
		}

		return headers;
	}

	private static bool HasUnculledGraphic(InventorySlotView _slot)
	{
		if (_slot == null)
			return false;

		Graphic[] graphics = _slot.GetComponentsInChildren<Graphic>(true);
		for (int i = 0; i < graphics.Length; i++)
		{
			if (graphics[i] != null && graphics[i].isActiveAndEnabled && !graphics[i].canvasRenderer.cull)
				return true;
		}

		return false;
	}

	private static bool AllGraphicsCulled(InventorySlotView _slot)
	{
		if (_slot == null)
			return false;

		Graphic[] graphics = _slot.GetComponentsInChildren<Graphic>(true);
		bool any = false;
		for (int i = 0; i < graphics.Length; i++)
		{
			if (graphics[i] == null)
				continue;
			any = true;
			if (!graphics[i].canvasRenderer.cull)
				return false;
		}

		return any;
	}

	private static void RunRepaintMeasurements(
		MissionPrepLoadoutCoordinator _coordinator,
		string _label,
		int _expectedCount)
	{
		for (int i = 0; i < c_WarmupRuns; i++)
			_coordinator.RepaintAvailableEquipmentPanel();

		var samples = new List<float>(c_MeasureRuns);
		for (int i = 0; i < c_MeasureRuns; i++)
		{
			var watch = System.Diagnostics.Stopwatch.StartNew();
			_coordinator.RepaintAvailableEquipmentPanel();
			watch.Stop();
			samples.Add((float)watch.Elapsed.TotalMilliseconds);
		}

		samples.Sort();
		float median = samples[samples.Count / 2];
		float p95 = samples[Mathf.Min(samples.Count - 1, Mathf.CeilToInt(samples.Count * 0.95f) - 1)];
		float max = samples[samples.Count - 1];

		for (int i = 0; i < c_WarmupRuns; i++)
			_coordinator.RepaintAvailableEquipmentPanel();
		long before = System.GC.GetTotalMemory(false);
		for (int i = 0; i < 10; i++)
			_coordinator.RepaintAvailableEquipmentPanel();
		long after = System.GC.GetTotalMemory(false);

		Assert.That(_coordinator.AvailableEquipmentPanel.Slots.Count, Is.EqualTo(_expectedCount));
		UnityEngine.Debug.Log(
			$"[AvailableEquipPerf] repaint {_label} items={_expectedCount} runs={c_MeasureRuns} " +
			$"medianMs={median:F2} p95Ms={p95:F2} maxMs={max:F2} allocPerRepaint={(after - before) / 10f:F1}B");
		Assert.That(median, Is.LessThanOrEqualTo(16f), $"{_label} repaint median {median:F2} ms exceeds budget");
		Assert.That(p95, Is.LessThanOrEqualTo(33f), $"{_label} repaint p95 {p95:F2} ms exceeds budget");
		Assert.That((after - before) / 10f, Is.LessThan(131072f), $"{_label} repaint allocations regressed");
	}
}
