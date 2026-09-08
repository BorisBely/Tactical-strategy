#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class PlayVerificationRunner
{
	private const string c_ScenePath = "Assets/Scenes/SampleScene.unity";
	private const string c_LogPath = "Assets/_Docs/Logs/PlayVerification_LAST.txt";
	private static float s_PlayStart;
	private static bool s_Running;
	private static readonly List<string> s_Issues = new List<string>(32);

	[MenuItem("Tools/Run Play Verification")]
	public static void RunFromMenu() => RunBatch();

	public static void RunBatch()
	{
		s_Issues.Clear();
		Application.logMessageReceived -= OnLog;
		Application.logMessageReceived += OnLog;
		EditorApplication.update -= OnUpdate;
		EditorApplication.update += OnUpdate;
		s_Running = true;
		s_PlayStart = 0f;
		EditorSceneManager.OpenScene(c_ScenePath);
		EditorApplication.isPlaying = true;
	}

	private static void OnLog(string _condition, string _stackTrace, LogType _type)
	{
		if (_type != LogType.Error && _type != LogType.Exception && _type != LogType.Assert)
			return;
		if (_condition != null && _condition.Contains("PlayVerification"))
			return;
		s_Issues.Add(_type + ": " + _condition + Environment.NewLine + _stackTrace);
	}

	private static void OnUpdate()
	{
		if (!s_Running)
			return;

		if (EditorApplication.isPlaying)
		{
			if (s_PlayStart <= 0f)
				s_PlayStart = Time.realtimeSinceStartup;
			if (Time.realtimeSinceStartup - s_PlayStart < 8f)
				return;
			EditorApplication.isPlaying = false;
			return;
		}

		Application.logMessageReceived -= OnLog;
		EditorApplication.update -= OnUpdate;
		s_Running = false;
		WriteReport();
		if (Application.isBatchMode)
			EditorApplication.Exit(0);
	}

	private static void WriteReport()
	{
		string dir = Path.GetDirectoryName(c_LogPath);
		if (!string.IsNullOrEmpty(dir))
			Directory.CreateDirectory(dir);

		var sb = new StringBuilder(4096);
		sb.AppendLine("PlayVerification SampleScene");
		sb.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
		sb.AppendLine("duration_sec=8");
		for (int i = 0; i < s_Issues.Count; i++)
		{
			sb.AppendLine("---");
			sb.AppendLine(s_Issues[i]);
		}

		sb.AppendLine("RESULT=" + (s_Issues.Count == 0 ? "PASS" : "FAIL"));
		sb.AppendLine("issues=" + s_Issues.Count);
		File.WriteAllText(c_LogPath, sb.ToString());
		Debug.Log("[PlayVerification] wrote " + c_LogPath + " issues=" + s_Issues.Count);
	}
}
#endif
