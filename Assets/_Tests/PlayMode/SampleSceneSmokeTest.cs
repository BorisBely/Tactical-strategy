using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// Stage 0.3 smoke: loads the canonical SampleScene, runs N frames, fails on
/// any Error/Exception, and writes frame-time/GC metrics to
/// &lt;ProjectRoot&gt;/Logs/Baseline (git-ignored). Rerun after every cleanup.
/// </summary>
public sealed class SampleSceneSmokeTest
{
	private const string k_ScenePath = "Assets/Scenes/SampleScene.unity";
	private const int k_WarmupFrames = 30;
	private const int k_MeasureFrames = 300;

	private readonly List<string> m_Errors = new List<string>(16);

	[SetUp]
	public void SetUp()
	{
		m_Errors.Clear();
		Application.logMessageReceived += OnLog;
	}

	[TearDown]
	public void TearDown()
	{
		Application.logMessageReceived -= OnLog;
	}

	[UnityTest]
	public IEnumerator SampleScene_Runs300Frames_WithoutErrors()
	{
		SceneManager.LoadScene(k_ScenePath);
		yield return null;
		yield return null;

		Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(k_ScenePath));

		for (int i = 0; i < k_WarmupFrames; i++)
			yield return null;

		var samples = new List<float>(k_MeasureFrames);
		long gcBefore = GC.GetTotalMemory(false);
		for (int i = 0; i < k_MeasureFrames; i++)
		{
			samples.Add(Time.unscaledDeltaTime);
			yield return null;
		}
		long gcAfter = GC.GetTotalMemory(false);

		WriteBaseline(samples, gcBefore, gcAfter);

		Assert.That(m_Errors, Is.Empty,
			"Errors/exceptions during smoke:\n" + string.Join("\n", m_Errors));
	}

	private void OnLog(string _condition, string _stackTrace, LogType _type)
	{
		if (_type == LogType.Error || _type == LogType.Exception)
			m_Errors.Add(_type + ": " + _condition);
	}

	private static void WriteBaseline(List<float> _samples, long _gcBefore, long _gcAfter)
	{
		_samples.Sort();
		float sum = 0f;
		for (int i = 0; i < _samples.Count; i++)
			sum += _samples[i];
		float avg = sum / _samples.Count;
		float p50 = _samples[_samples.Count / 2];
		float p95 = _samples[(int)(_samples.Count * 0.95)];
		float max = _samples[_samples.Count - 1];

		string root;
		try
		{
			root = Directory.GetParent(Application.dataPath)?.FullName ?? Application.persistentDataPath;
		}
		catch
		{
			root = Application.persistentDataPath;
		}

		string dir = Path.Combine(root, "Logs", "Baseline");
		Directory.CreateDirectory(dir);
		string path = Path.Combine(dir, "sampleScene.json");

		var sb = new StringBuilder(512);
		sb.AppendLine("{");
		sb.AppendLine("  \"scene\": \"" + k_ScenePath + "\",");
		sb.AppendLine("  \"date\": \"" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\",");
		sb.AppendLine("  \"frames\": " + _samples.Count + ",");
		sb.AppendLine("  \"avgMs\": " + (avg * 1000f).ToString("F2", CultureInfo.InvariantCulture) + ",");
		sb.AppendLine("  \"p50Ms\": " + (p50 * 1000f).ToString("F2", CultureInfo.InvariantCulture) + ",");
		sb.AppendLine("  \"p95Ms\": " + (p95 * 1000f).ToString("F2", CultureInfo.InvariantCulture) + ",");
		sb.AppendLine("  \"maxMs\": " + (max * 1000f).ToString("F2", CultureInfo.InvariantCulture) + ",");
		sb.AppendLine("  \"gcTotalBefore\": " + _gcBefore + ",");
		sb.AppendLine("  \"gcTotalAfter\": " + _gcAfter);
		sb.AppendLine("}");
		File.WriteAllText(path, sb.ToString());
	}
}
