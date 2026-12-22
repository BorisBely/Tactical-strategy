#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class PerfBenchBuild
{
	private const string c_ScenePath = "Assets/Scenes/Tests/TestArena.unity";
	private const string c_OutputDirectory = "TestResults/perf-audit/build";
	private const string c_OutputExecutable = "PerfBench.exe";

	[MenuItem("Tools/Perf Bench/Build Windows Player")]
	public static void BuildWindows()
	{
		EnableFrameTimingStats();

		Directory.CreateDirectory(c_OutputDirectory);
		string outputPath = Path.Combine(c_OutputDirectory, c_OutputExecutable);

		var options = new BuildPlayerOptions
		{
			scenes = new[] { c_ScenePath },
			locationPathName = outputPath,
			target = BuildTarget.StandaloneWindows64,
			options = BuildOptions.Development
		};

		BuildReport report = BuildPipeline.BuildPlayer(options);
		BuildSummary summary = report.summary;
		if (summary.result != BuildResult.Succeeded)
		{
			Debug.LogError(
				$"[PerfBenchBuild] failed: {summary.result}, errors={summary.totalErrors}, output={outputPath}");
			if (Application.isBatchMode)
				EditorApplication.Exit(1);
			return;
		}

		Debug.Log(
			$"[PerfBenchBuild] ok: {outputPath}, size={summary.totalSize} bytes, time={summary.totalTime}");
	}

	[MenuItem("Tools/Perf Bench/Ensure TestArena SquadSystem")]
	public static void EnsureTestArenaSquadSystem()
	{
		var scene = EditorSceneManager.OpenScene(c_ScenePath, OpenSceneMode.Single);
		if (!scene.IsValid())
		{
			Debug.LogError("[PerfBenchBuild] TestArena scene could not be opened: " + c_ScenePath);
			if (Application.isBatchMode)
				EditorApplication.Exit(1);
			return;
		}

		SquadSystem existing = UnityEngine.Object.FindAnyObjectByType<SquadSystem>(
			FindObjectsInactive.Include);
		if (existing == null)
		{
			GameObject root = new GameObject("SquadSystem");
			root.AddComponent<SquadSystem>();
		}

		bool saved = EditorSceneManager.SaveScene(scene);
		Debug.Log("[PerfBenchBuild] TestArena SquadSystem ensured, saved=" + saved);
		if (!saved && Application.isBatchMode)
			EditorApplication.Exit(1);
	}

	private static void EnableFrameTimingStats()
	{
		PropertyInfo property = typeof(PlayerSettings).GetProperty(
			"enableFrameTimingStats",
			BindingFlags.Public | BindingFlags.Static);
		if (property != null && property.PropertyType == typeof(bool))
		{
			property.SetValue(null, true);
			return;
		}

		Debug.LogWarning("[PerfBenchBuild] PlayerSettings.enableFrameTimingStats not found; FrameTimingManager may return zeros");
	}
}
#endif
