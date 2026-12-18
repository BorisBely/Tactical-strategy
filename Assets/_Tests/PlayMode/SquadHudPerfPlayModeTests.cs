using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

[Category("Long")]
public sealed class SquadHudPerfPlayModeTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";
	private const int k_SquadCount = 5;
	private const int k_UnitsPerSquad = 9;
	private const int k_WarmupRuns = 1;
	private const int k_RebuildRuns = 3;
	private const int k_IdleFrames = 120;
	private const int k_IdleSettleFrames = 5;

	private readonly List<GameObject> m_Spawned = new List<GameObject>(k_SquadCount * k_UnitsPerSquad);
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

		m_SystemObject = new GameObject("SquadSystem_HudPerfTest");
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
	public IEnumerator HudPerf_FiveSquads_RebuildAndIdleProbe()
	{
		SquadSystem system = SquadSystem.Instance;
		Assert.That(system, Is.Not.Null);

		for (int s = 0; s < k_SquadCount; s++)
		{
			List<UnitId> unitIds = new List<UnitId>(k_UnitsPerSquad);
			for (int u = 0; u < k_UnitsPerSquad; u++)
			{
				int index = s * k_UnitsPerSquad + u;
				Vector3 position = new Vector3((u % 9) * 2f, 0f, -8f - s * 2.5f - (u / 9) * 2f);
				RtsUnitMember member = SpawnUnit(position);
				unitIds.Add(system.EnsureUnitId(member));
			}

			yield return null;
			Assert.That(
				system.Commands.Execute(SquadOperationRequest.CreateSquad(unitIds)).IsSuccess,
				Is.True,
				"create squad " + s);
		}

		SquadCombatOverlayController overlay =
			Object.FindAnyObjectByType<SquadCombatOverlayController>(FindObjectsInactive.Include);
		Assert.That(overlay, Is.Not.Null);

		for (int i = 0; i < 60 && !overlay.IsInitialized; i++)
			yield return null;

		Assert.That(overlay.IsInitialized, Is.True);
		Assert.That(overlay.BuiltCardCount, Is.EqualTo(k_SquadCount));

		SquadId[] squadIds = new SquadId[k_SquadCount];
		UnitId[] removeUnits = new UnitId[k_SquadCount];
		for (int i = 0; i < k_SquadCount; i++)
		{
			SquadDefinition squad = system.Repository.GetSquadAt(i);
			Assert.That(squad, Is.Not.Null);
			Assert.That(squad.UnitCount, Is.EqualTo(k_UnitsPerSquad));
			Assert.That(squad.SubgroupCount, Is.EqualTo(3));
			squadIds[i] = squad.Id;
			removeUnits[i] = squad.Subgroups[0].UnitIds[squad.Subgroups[0].UnitCount - 1];
		}

		Canvas.ForceUpdateCanvases();
		yield return null;

		for (int i = 0; i < k_WarmupRuns; i++)
		{
			RunRebuildCycle(system, overlay, squadIds, removeUnits, out _, out _, out _);
		}

		double[] rebuildMs = new double[k_RebuildRuns];
		long[] rebuildAlloc = new long[k_RebuildRuns];
		int[] rebuiltCards = new int[k_RebuildRuns];
		for (int i = 0; i < k_RebuildRuns; i++)
		{
			RunRebuildCycle(
				system,
				overlay,
				squadIds,
				removeUnits,
				out double elapsedMs,
				out long allocatedBytes,
				out int changedCards);
			rebuildMs[i] = elapsedMs;
			rebuildAlloc[i] = allocatedBytes;
			rebuiltCards[i] = changedCards;
		}

		GameObject[] sceneRoots = SceneManager.GetActiveScene().GetRootGameObjects();
		for (int i = 0; i < sceneRoots.Length; i++)
		{
			if (sceneRoots[i] != null && sceneRoots[i] != m_SystemObject)
				sceneRoots[i].SetActive(false);
		}

		GameObject idleCameraObject = new GameObject("HudPerfIdleCamera", typeof(Camera));
		idleCameraObject.transform.SetParent(m_SystemObject.transform, false);
		idleCameraObject.tag = "MainCamera";

		for (int i = 0; i < k_IdleSettleFrames; i++)
			yield return null;

		EntityId[] rootIds = new EntityId[k_SquadCount];
		for (int i = 0; i < k_SquadCount; i++)
		{
			Assert.That(overlay.TryGetCardRoot(squadIds[i], out RectTransform root), Is.True);
			rootIds[i] = root.GetEntityId();
		}

		System.GC.Collect();
		System.GC.WaitForPendingFinalizers();
		System.GC.Collect();
		yield return null;

		long memStart = System.GC.GetTotalMemory(false);
		long previousMem = memStart;
		long maxPositiveDelta = 0;
		float[] frameMs = new float[k_IdleFrames];
		for (int i = 0; i < k_IdleFrames; i++)
		{
			yield return null;
			frameMs[i] = Time.unscaledDeltaTime * 1000f;
			long mem = System.GC.GetTotalMemory(false);
			long delta = mem - previousMem;
			if (delta > maxPositiveDelta)
				maxPositiveDelta = delta;
			previousMem = mem;
		}

		long idleAllocTotal = previousMem - memStart;

		overlay.enabled = false;
		for (int i = 0; i < k_IdleSettleFrames; i++)
			yield return null;

		System.GC.Collect();
		System.GC.WaitForPendingFinalizers();
		System.GC.Collect();
		yield return null;
		long bgMemStart = System.GC.GetTotalMemory(false);
		for (int i = 0; i < k_IdleFrames; i++)
			yield return null;
		long bgAllocTotal = System.GC.GetTotalMemory(false) - bgMemStart;
		overlay.enabled = true;

		int idleRebuilds = 0;
		for (int i = 0; i < k_SquadCount; i++)
		{
			if (!overlay.TryGetCardRoot(squadIds[i], out RectTransform root)
			    || root == null
			    || !root.GetEntityId().Equals(rootIds[i]))
			{
				idleRebuilds++;
			}
		}

		float[] sortedFrames = (float[])frameMs.Clone();
		System.Array.Sort(sortedFrames);
		float idleP95 = Percentile(sortedFrames, 0.95f);
		float idleP99 = Percentile(sortedFrames, 0.99f);

		double[] sortedMs = (double[])rebuildMs.Clone();
		System.Array.Sort(sortedMs);
		double rebuildMedianMs = sortedMs[sortedMs.Length / 2];
		long[] sortedAlloc = (long[])rebuildAlloc.Clone();
		System.Array.Sort(sortedAlloc);
		long rebuildMedianAlloc = sortedAlloc[sortedAlloc.Length / 2];

		Transform canvasTransform = FindChildByName(overlay.transform, "Canvas");
		RectTransform canvasRect = canvasTransform as RectTransform;
		Transform panelTransform = FindChildByName(overlay.transform, "SquadPanel");
		RectTransform panelRect = panelTransform as RectTransform;
		float canvasWidth = canvasRect != null ? canvasRect.rect.width : 0f;
		float canvasHeight = canvasRect != null ? canvasRect.rect.height : 0f;
		float panelWidth = panelRect != null ? panelRect.rect.width : 0f;
		float panelHeight = panelRect != null ? panelRect.rect.height : 0f;

		string log = string.Format(
			CultureInfo.InvariantCulture,
			"[SquadHudPerf] rebuildMsMedian={0:F3}; rebuildMsRuns=[{1}]; rebuildAllocMedian={2}; rebuildAllocRuns=[{3}]; rebuiltCards=[{4}]; idleFrames={5}; idleRebuilds={6}; idleAllocTotal={7}; idleAllocPerFrame={8:F3}; idleBgAllocTotal={9}; idleBgAllocPerFrame={10:F3}; idleHudAllocPerFrame={11:F3}; idleMaxPositiveDelta={12}; idleP95Ms={13:F3}; idleP99Ms={14:F3}; screen={15}x{16}; canvas={17:F1}x{18:F1}; panel={19:F1}x{20:F1}; cards={21}",
			rebuildMedianMs,
			JoinDoubles(rebuildMs),
			rebuildMedianAlloc,
			string.Join(",", rebuildAlloc),
			string.Join(",", rebuiltCards),
			k_IdleFrames,
			idleRebuilds,
			idleAllocTotal,
			idleAllocTotal / (float)k_IdleFrames,
			bgAllocTotal,
			bgAllocTotal / (float)k_IdleFrames,
			(idleAllocTotal - bgAllocTotal) / (float)k_IdleFrames,
			maxPositiveDelta,
			idleP95,
			idleP99,
			Screen.width,
			Screen.height,
			canvasWidth,
			canvasHeight,
			panelWidth,
			panelHeight,
			overlay.BuiltCardCount);
		Debug.Log(log);

		Assert.That(idleRebuilds, Is.EqualTo(0), "idle must not rebuild cards");
		Assert.That(idleAllocTotal, Is.EqualTo(0L), "idle HUD must not allocate managed memory");
		Assert.That(overlay.BuiltCardCount, Is.EqualTo(k_SquadCount));
	}

	private static void RunRebuildCycle(
		SquadSystem _system,
		SquadCombatOverlayController _overlay,
		SquadId[] _squadIds,
		UnitId[] _removeUnits,
		out double _elapsedMs,
		out long _allocatedBytes,
		out int _changedCards)
	{
		EntityId[] beforeRootIds = new EntityId[k_SquadCount];
		for (int i = 0; i < k_SquadCount; i++)
		{
			_overlay.TryGetCardRoot(_squadIds[i], out RectTransform beforeRoot);
			beforeRootIds[i] = beforeRoot != null ? beforeRoot.GetEntityId() : default;
		}

		System.GC.Collect();
		System.GC.WaitForPendingFinalizers();
		System.GC.Collect();

		long memBefore = System.GC.GetTotalMemory(false);
		long startTicks = Stopwatch.GetTimestamp();
		SquadOperationResult result = _system.Commands.Execute(SquadOperationRequest.RemoveUnits(_removeUnits));
		long endTicks = Stopwatch.GetTimestamp();
		long memAfter = System.GC.GetTotalMemory(false);

		Assert.That(result.IsSuccess, Is.True, "remove units for rebuild probe");
		_elapsedMs = (endTicks - startTicks) * 1000.0 / Stopwatch.Frequency;
		_allocatedBytes = memAfter - memBefore;

		_changedCards = 0;
		for (int i = 0; i < k_SquadCount; i++)
		{
			_overlay.TryGetCardRoot(_squadIds[i], out RectTransform afterRoot);
			if (afterRoot == null || !afterRoot.GetEntityId().Equals(beforeRootIds[i]))
				_changedCards++;
		}

		SquadOperationResult restore = _system.Commands.Undo();
		Assert.That(restore.IsSuccess, Is.True, "undo restore for rebuild probe");
	}

	private static float Percentile(float[] _sorted, float _percentile)
	{
		if (_sorted == null || _sorted.Length == 0)
			return 0f;

		int index = Mathf.Clamp(Mathf.CeilToInt(_sorted.Length * _percentile) - 1, 0, _sorted.Length - 1);
		return _sorted[index];
	}

	private static string JoinDoubles(double[] _values)
	{
		string[] parts = new string[_values.Length];
		for (int i = 0; i < _values.Length; i++)
			parts[i] = _values[i].ToString("F3", CultureInfo.InvariantCulture);
		return string.Join(",", parts);
	}

	private RtsUnitMember SpawnUnit(Vector3 _position)
	{
		GameObject gameObject = Object.Instantiate(m_UnitPrefab, _position, Quaternion.identity);
		gameObject.SetActive(true);
		gameObject.name = m_UnitPrefab.name + "_HudPerfClone";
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
}
