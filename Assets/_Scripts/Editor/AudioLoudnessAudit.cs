using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Аудит громкости аудио: замер фактической громкости клипов (Peak/RMS/LUFS, ITU-R BS.1770 K-weighting + gating)
/// и сбор настроек громкости из ScriptableObject-ассетов, префабов и сцен.
/// Только чтение и отчёты — ничего не меняет.
/// Отчёты: &lt;проект&gt;/AudioAudit/*.csv
/// </summary>
public static class AudioLoudnessAudit
{
	#region Constants
	private const string c_OutputFolderName = "AudioAudit";
	private const float c_AbsoluteGateLufs = -70f;
	private const float c_BlockSeconds = 0.4f;
	private const float c_HopSeconds = 0.1f;
	private const float c_RelativeGateLufsBelow = 10f;
	#endregion

	#region Data Structures
	private struct ClipLoudness
	{
		public double DurationSeconds;
		public int Channels;
		public int SampleRate;
		public float PeakDb;
		public float RmsDb;
		public float Lufs;
		public bool Ok;
	}

	private sealed class VolumeEntry
	{
		public string Path;
		public float Value;
	}

	private sealed class ClipEntry
	{
		public string PropertyPath;
		public string ClipPath;
		public string ClipGuid;
	}

	private sealed class UsageRow
	{
		public string ContainerPath;
		public string ContainerType;
		public string ClipPropertyPath;
		public string ClipAssetPath;
		public string VolumePropertyPath;
		public float VolumeValue;
		public bool HasVolume;
		public int TreeDistance;
		public int TokenScore;
		public string AllVolumes;
	}

	private sealed class SceneAudioRow
	{
		public string ScenePath;
		public string SourceName;
		public string ClipGuid;
		public string ClipPath;
		public float Volume;
		public bool HasVolume;
	}
	#endregion

	#region Menu
	[MenuItem("Polygone/Audio/Audit/Collect Audio Loudness Report")]
	public static void CollectReport()
	{
		string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
		string outputDir = Path.Combine(projectRoot, c_OutputFolderName);
		Directory.CreateDirectory(outputDir);

		try
		{
			EditorUtility.DisplayProgressBar("Audio Loudness Audit", "Поиск аудио-клипов...", 0f);
			string[] clipGuids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets" });
			var loudnessByGuid = new Dictionary<string, ClipLoudness>(clipGuids.Length);
			var pathByGuid = new Dictionary<string, string>(clipGuids.Length);

			for (int i = 0; i < clipGuids.Length; i++)
			{
				string assetPath = AssetDatabase.GUIDToAssetPath(clipGuids[i]);
				pathByGuid[clipGuids[i]] = assetPath;
				EditorUtility.DisplayProgressBar(
					"Audio Loudness Audit",
					$"Замер громкости {i + 1}/{clipGuids.Length}\n{Path.GetFileName(assetPath)}",
					0f + (i + 1) / (float)clipGuids.Length * 0.55f);
				ClipLoudness loudness = MeasureClip(assetPath);
				loudnessByGuid[clipGuids[i]] = loudness;
			}

			var usageRows = new List<UsageRow>(1024);
			var refCountByGuid = new Dictionary<string, int>(1024);
			var refContextsByGuid = new Dictionary<string, List<string>>(1024);

			EditorUtility.DisplayProgressBar("Audio Loudness Audit", "Скан ScriptableObject-ассетов...", 0.6f);
			ScanScriptableObjects(usageRows, refCountByGuid, refContextsByGuid);

			EditorUtility.DisplayProgressBar("Audio Loudness Audit", "Скан префабов...", 0.75f);
			ScanPrefabs(usageRows, refCountByGuid, refContextsByGuid);

			EditorUtility.DisplayProgressBar("Audio Loudness Audit", "Скан сцен (AudioSource)...", 0.9f);
			List<SceneAudioRow> sceneRows = ScanScenes();
			foreach (SceneAudioRow row in sceneRows)
			{
				if (!string.IsNullOrEmpty(row.ClipGuid))
				{
					IncrementReference(refCountByGuid, refContextsByGuid, row.ClipGuid, $"scene:{row.ScenePath} (AudioSource '{row.SourceName}')");
				}
			}

			EditorUtility.DisplayProgressBar("Audio Loudness Audit", "Запись отчётов...", 0.97f);
			WriteClipLoudnessCsv(Path.Combine(outputDir, "audio_files_loudness.csv"), clipGuids, pathByGuid, loudnessByGuid, refCountByGuid, refContextsByGuid);
			WriteUsageCsv(Path.Combine(outputDir, "audio_settings_usage.csv"), usageRows, loudnessByGuid, pathByGuid);
			WriteEffectiveLoudnessCsv(Path.Combine(outputDir, "audio_effective_loudness.csv"), usageRows, loudnessByGuid, pathByGuid);
			WriteSceneAudioCsv(Path.Combine(outputDir, "audio_scene_audiosource.csv"), sceneRows, pathByGuid);

			Debug.Log($"[AudioLoudnessAudit] Готово. Клипов: {clipGuids.Length}, настроек использования: {usageRows.Count}, AudioSource в сценах: {sceneRows.Count}. Отчёты: {outputDir}");
		}
		finally
		{
			EditorUtility.ClearProgressBar();
		}
	}
	#endregion

	#region Loudness Measurement
	private static ClipLoudness MeasureClip(string _assetPath)
	{
		var result = new ClipLoudness { PeakDb = -999f, RmsDb = -999f, Lufs = -999f };
		AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(_assetPath);
		if (clip == null)
			return result;

		int channels = clip.channels;
		int frequency = clip.frequency;
		int frames = clip.samples;
		if (channels <= 0 || frequency <= 0 || frames <= 0)
			return result;

		float[] interleaved = new float[frames * channels];
		clip.LoadAudioData();
		if (!clip.GetData(interleaved, 0))
			return result;

		// Деинтерлив в каналы.
		float[][] chData = new float[channels][];
		for (int c = 0; c < channels; c++)
			chData[c] = new float[frames];
		for (int i = 0; i < frames; i++)
		{
			int baseIndex = i * channels;
			for (int c = 0; c < channels; c++)
				chData[c][i] = interleaved[baseIndex + c];
		}

		float peak = 0f;
		double sumSquares = 0.0;
		long sampleCount = 0;
		for (int c = 0; c < channels; c++)
		{
			float[] data = chData[c];
			for (int i = 0; i < frames; i++)
			{
				float v = data[i];
				float a = v < 0f ? -v : v;
				if (a > peak)
					peak = a;
				sumSquares += (double)v * v;
				sampleCount++;
			}
		}

		result.DurationSeconds = (double)frames / frequency;
		result.Channels = channels;
		result.SampleRate = frequency;
		result.PeakDb = peak > 1e-9f ? 20f * Mathf.Log10(peak) : -999f;
		result.RmsDb = sampleCount > 0 && sumSquares > 0.0 ? (float)(20.0 * Math.Log10(Math.Sqrt(sumSquares / sampleCount))) : -999f;
		result.Lufs = ComputeLufs(chData, frames, channels, frequency);
		result.Ok = true;
		return result;
	}

	/// <summary>ITU-R BS.1770-4: K-weighting (high-shelf + RLB high-pass) + гейтинг.</summary>
	private static float ComputeLufs(float[][] _channels, int _frames, int _channelCount, int _sampleRate)
	{
		int blockSamples = Mathf.Max(1, Mathf.RoundToInt((float)(c_BlockSeconds * _sampleRate)));
		int hopSamples = Mathf.Max(1, Mathf.RoundToInt((float)(c_HopSeconds * _sampleRate)));

		// Веса каналов: L/R = 1.0, остальные (неслышащие позиции) = 1.41.
		float[] weights = new float[_channelCount];
		for (int c = 0; c < _channelCount; c++)
			weights[c] = c < 2 ? 1.0f : 1.41f;

		// K-weighting применяется ОДИН раз на весь сигнал (стриминговый IIR).
		for (int c = 0; c < _channelCount; c++)
			ApplyKWeightingInPlace(_channels[c], 0, _frames, _sampleRate);

		// Если клип короче блока — измеряем весь клип как один блок.
		bool wholeClipSingleBlock = _frames < blockSamples;

		var blockLoudness = new List<float>(256);
		if (wholeClipSingleBlock)
		{
			blockLoudness.Add((float)MeasureBlockMeanSquare(_channels, _frames, 0, _frames, weights));
		}
		else
		{
			for (int start = 0; start + blockSamples <= _frames; start += hopSamples)
			{
				double ms = MeasureBlockMeanSquare(_channels, _frames, start, blockSamples, weights);
				blockLoudness.Add((float)ms);
			}

			// Хвостовой неполный блок тоже учитываем (клипы SFX часто < 1 c).
			if (blockLoudness.Count == 0)
			{
				int tailStart = _frames - blockSamples;
				if (tailStart < 0)
					tailStart = 0;
				int len = _frames - tailStart;
				blockLoudness.Add((float)MeasureBlockMeanSquare(_channels, _frames, tailStart, len, weights));
			}
		}

		// Абсолютный гейт -70 LUFS.
		var gated = new List<float>(blockLoudness.Count);
		for (int i = 0; i < blockLoudness.Count; i++)
		{
			float lufs = -0.691f + 10f * Mathf.Log10(Mathf.Max(blockLoudness[i], 1e-12f));
			if (lufs > c_AbsoluteGateLufs)
				gated.Add(blockLoudness[i]);
		}

		if (gated.Count == 0)
		{
			// Всё тише -70: вернуть громкость всего клипа без гейтов.
			double ms = MeasureBlockMeanSquare(_channels, _frames, 0, _frames, weights);
			return -0.691f + 10f * Mathf.Log10(Mathf.Max((float)ms, 1e-12f));
		}

		double ungatedSum = 0.0;
		for (int i = 0; i < gated.Count; i++)
			ungatedSum += gated[i];
		double ungatedMean = ungatedSum / gated.Count;
		float ungatedLufs = -0.691f + 10f * Mathf.Log10(Mathf.Max((float)ungatedMean, 1e-12f));
		float relativeGate = ungatedLufs - c_RelativeGateLufsBelow;

		double gatedSum = 0.0;
		int gatedCount = 0;
		for (int i = 0; i < gated.Count; i++)
		{
			float lufs = -0.691f + 10f * Mathf.Log10(Mathf.Max(gated[i], 1e-12f));
			if (lufs >= relativeGate)
			{
				gatedSum += gated[i];
				gatedCount++;
			}
		}

		if (gatedCount == 0)
			return ungatedLufs;

		return -0.691f + 10f * Mathf.Log10(Mathf.Max((float)(gatedSum / gatedCount), 1e-12f));
	}

	/// <summary>Средний квадрат взвешенного сигнала по блоку. Данные должны быть уже K-weighted.</summary>
	private static double MeasureBlockMeanSquare(float[][] _channels, int _frames, int _start, int _length, float[] _weights)
	{
		int end = Mathf.Min(_start + _length, _frames);
		double weightedSum = 0.0;
		double weightSum = 0.0;
		for (int c = 0; c < _channels.Length; c++)
		{
			float[] data = _channels[c];
			double sumSquares = 0.0;
			for (int i = _start; i < end; i++)
			{
				double v = data[i];
				sumSquares += v * v;
			}
			weightedSum += _weights[c] * sumSquares;
			weightSum += _weights[c];
		}

		int totalSamplesPerBlock = end - _start;
		if (totalSamplesPerBlock <= 0 || weightSum <= 0.0)
			return 0.0;
		return weightedSum / (totalSamplesPerBlock * weightSum);
	}

	// Biquad DF2T state (один канал за вызов).
	private static readonly double[] s_Z1 = new double[2];
	private static readonly double[] s_Z2 = new double[2];

	private static void ApplyKWeightingInPlace(float[] _data, int _start, int _end, int _sampleRate)
	{
		s_Z1[0] = 0.0; s_Z1[1] = 0.0;
		s_Z2[0] = 0.0; s_Z2[1] = 0.0;

		// Stage 1: high-shelf fc=1681.97 Hz, G=3.9998 dB, Q=0.70718
		const double ShelfFc = 1681.9744509555319;
		const double ShelfG = 3.999843853973347;
		const double ShelfQ = 0.7071752369554196;
		// Stage 2: high-pass fc=38.135 Hz, Q=0.50033
		const double HpFc = 38.13547087602444;
		const double HpQ = 0.5003270373238773;

		double kShelf = Math.Tan(Math.PI * ShelfFc / _sampleRate);
		double vh = Math.Pow(10.0, ShelfG / 20.0);
		double vb = Math.Pow(vh, 0.4996667741545416);
		double a0s = 1.0 + kShelf / ShelfQ + kShelf * kShelf;
		double b0s = (vh + vb * kShelf / ShelfQ + kShelf * kShelf) / a0s;
		double b1s = 2.0 * (kShelf * kShelf - vh) / a0s;
		double b2s = (vh - vb * kShelf / ShelfQ + kShelf * kShelf) / a0s;
		double a1s = 2.0 * (kShelf * kShelf - 1.0) / a0s;
		double a2s = (1.0 - kShelf / ShelfQ + kShelf * kShelf) / a0s;

		double kHp = Math.Tan(Math.PI * HpFc / _sampleRate);
		double a0h = 1.0 + kHp / HpQ + kHp * kHp;
		double b0h = 1.0 / a0h;
		double b1h = -2.0 * b0h;
		double b2h = b0h;
		double a1h = 2.0 * (kHp * kHp - 1.0) / a0h;
		double a2h = (1.0 - kHp / HpQ + kHp * kHp) / a0h;

		for (int i = _start; i < _end; i++)
		{
			double x = _data[i];

			// Stage 1 (DF2T)
			double y1 = b0s * x + s_Z1[0];
			s_Z1[0] = b1s * x - a1s * y1 + s_Z2[0];
			s_Z2[0] = b2s * x - a2s * y1;

			// Stage 2 (DF2T)
			double y2 = b0h * y1 + s_Z1[1];
			s_Z1[1] = b1h * y1 - a1h * y2 + s_Z2[1];
			s_Z2[1] = b2h * y1 - a2h * y2;

			_data[i] = (float)y2;
		}
	}
	#endregion

	#region Asset Scanning
	private static void ScanScriptableObjects(List<UsageRow> _usageRows, Dictionary<string, int> _refCounts, Dictionary<string, List<string>> _refContexts)
	{
		string[] guids = AssetDatabase.FindAssets("t:ScriptableObject", new[] { "Assets" });
		for (int i = 0; i < guids.Length; i++)
		{
			string path = AssetDatabase.GUIDToAssetPath(guids[i]);
			if (!path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
				continue;
			EditorUtility.DisplayProgressBar("Audio Loudness Audit", $"Скан ассетов: {Path.GetFileName(path)}", 0.6f);
			UnityEngine.Object obj = AssetDatabase.LoadMainAssetAtPath(path);
			if (obj == null)
				continue;
			ScanContainer(obj, path, "ScriptableObject:" + obj.GetType().Name, _usageRows, _refCounts, _refContexts);
		}
	}

	private static void ScanPrefabs(List<UsageRow> _usageRows, Dictionary<string, int> _refCounts, Dictionary<string, List<string>> _refContexts)
	{
		string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" });
		for (int i = 0; i < guids.Length; i++)
		{
			string path = AssetDatabase.GUIDToAssetPath(guids[i]);
			EditorUtility.DisplayProgressBar("Audio Loudness Audit", $"Скан префабов: {Path.GetFileName(path)}", 0.75f);
			GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			if (go == null)
				continue;

			var sources = go.GetComponentsInChildren<AudioSource>(true);
			foreach (AudioSource source in sources)
			{
				RecordAudioSource(source, path, "Prefab:" + go.name, source.gameObject.name, _usageRows, _refCounts, _refContexts);
			}

			MonoBehaviour[] behaviours = go.GetComponentsInChildren<MonoBehaviour>(true);
			var scanned = new HashSet<UnityEngine.Object>();
			foreach (MonoBehaviour behaviour in behaviours)
			{
				if (behaviour == null || !scanned.Add(behaviour))
					continue;
				ScanContainer(behaviour, path, "Prefab:" + behaviour.GetType().Name, _usageRows, _refCounts, _refContexts);
			}
		}
	}

	private static void ScanContainer(
		UnityEngine.Object _container,
		string _containerPath,
		string _containerType,
		List<UsageRow> _usageRows,
		Dictionary<string, int> _refCounts,
		Dictionary<string, List<string>> _refContexts)
	{
		if (_container is AudioSource audioSource)
		{
			RecordAudioSource(audioSource, _containerPath, _containerType, _container.name, _usageRows, _refCounts, _refContexts);
			return;
		}

		var volumes = new List<VolumeEntry>();
		var clips = new List<ClipEntry>();
		var serialized = new SerializedObject(_container);
		SerializedProperty iterator = serialized.GetIterator();
		bool enterChildren = true;
		while (iterator.Next(enterChildren))
		{
			enterChildren = true;
			switch (iterator.propertyType)
			{
				case SerializedPropertyType.Float:
					if (iterator.name.IndexOf("volume", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						volumes.Add(new VolumeEntry { Path = iterator.propertyPath, Value = iterator.floatValue });
					}
					break;
				case SerializedPropertyType.ObjectReference:
					UnityEngine.Object reference = iterator.objectReferenceValue;
					if (reference is AudioClip clip)
					{
						string clipPath = AssetDatabase.GetAssetPath(clip);
						string guid = AssetDatabase.AssetPathToGUID(clipPath);
						clips.Add(new ClipEntry { PropertyPath = iterator.propertyPath, ClipPath = clipPath, ClipGuid = guid });
					}
					break;
				case SerializedPropertyType.Generic:
				case SerializedPropertyType.ArraySize:
					break;
				default:
					enterChildren = false;
					break;
			}
		}

		if (clips.Count == 0)
			return;

		string allVolumes = volumes.Count > 0
			? string.Join(";", volumes.ConvertAll(v => v.Path + "=" + v.Value.ToString("0.###", CultureInfo.InvariantCulture)).ToArray())
			: string.Empty;

		foreach (ClipEntry clipEntry in clips)
		{
			IncrementReference(_refCounts, _refContexts, clipEntry.ClipGuid, _containerPath + " :: " + clipEntry.PropertyPath);
			VolumeEntry best = FindBestVolume(clipEntry.PropertyPath, volumes, out int treeDistance, out int tokenScore);
			_usageRows.Add(new UsageRow
			{
				ContainerPath = _containerPath,
				ContainerType = _containerType,
				ClipPropertyPath = clipEntry.PropertyPath,
				ClipAssetPath = clipEntry.ClipPath,
				VolumePropertyPath = best?.Path,
				VolumeValue = best?.Value ?? -1f,
				HasVolume = best != null,
				TreeDistance = treeDistance,
				TokenScore = tokenScore,
				AllVolumes = allVolumes
			});
		}
	}

	private static void RecordAudioSource(
		AudioSource _source,
		string _containerPath,
		string _containerType,
		string _objectName,
		List<UsageRow> _usageRows,
		Dictionary<string, int> _refCounts,
		Dictionary<string, List<string>> _refContexts)
	{
		AudioClip clip = _source.clip;
		if (clip == null)
			return;
		string clipPath = AssetDatabase.GetAssetPath(clip);
		string guid = AssetDatabase.AssetPathToGUID(clipPath);
		IncrementReference(_refCounts, _refContexts, guid, _containerPath + " :: AudioSource.volume");
		_usageRows.Add(new UsageRow
		{
			ContainerPath = _containerPath,
			ContainerType = _containerType + " (object '" + _objectName + "')",
			ClipPropertyPath = "AudioSource.m_audioClip",
			ClipAssetPath = clipPath,
			VolumePropertyPath = "AudioSource.m_Volume",
			VolumeValue = _source.volume,
			HasVolume = true,
			TreeDistance = 0,
			TokenScore = 100,
			AllVolumes = "AudioSource.m_Volume=" + _source.volume.ToString("0.###", CultureInfo.InvariantCulture)
		});
	}

	private static void IncrementReference(Dictionary<string, int> _refCounts, Dictionary<string, List<string>> _refContexts, string _guid, string _context)
	{
		if (string.IsNullOrEmpty(_guid))
			return;
		_refCounts.TryGetValue(_guid, out int count);
		_refCounts[_guid] = count + 1;
		if (!_refContexts.TryGetValue(_guid, out List<string> contexts))
		{
			contexts = new List<string>();
			_refContexts[_guid] = contexts;
		}
		if (contexts.Count < 12 && !contexts.Contains(_context))
			contexts.Add(_context);
	}

	/// <summary>
	/// Подбор настройки громкости для клипа: объём-поле с максимальным пересечением токенов имени
	/// (m_ReloadMagOutSounds ↔ m_ReloadSoundsVolume), при равенстве — ближайшее по дереву свойств.
	/// Семантические подсказки (m_BoltCycleSounds → m_ReloadSoundsVolume) дают буст.
	/// </summary>
	private static VolumeEntry FindBestVolume(string _clipPropertyPath, List<VolumeEntry> _volumes, out int _treeDistance, out int _tokenScore)
	{
		_treeDistance = int.MaxValue;
		_tokenScore = 0;
		if (_volumes.Count == 0)
			return null;

		string clipPath = NormalizePath(_clipPropertyPath);
		var clipTokens = new HashSet<string>(Tokenize(clipPath));

		VolumeEntry best = null;
		int bestScore = -1;
		int bestDistance = int.MaxValue;

		foreach (VolumeEntry volume in _volumes)
		{
			string volumePath = NormalizePath(volume.Path);
			var volumeTokens = new HashSet<string>(Tokenize(volumePath));

			int score = 0;
			foreach (string token in clipTokens)
			{
				if (volumeTokens.Contains(token))
					score++;
			}

			if (HasSemanticHint(clipTokens, volumeTokens))
				score += 10;

			int distance = ComputeTreeDistance(clipPath, volumePath);

			bool better;
			if (score != bestScore)
			{
				better = score > bestScore;
			}
			else
			{
				better = distance < bestDistance;
			}

			if (better)
			{
				best = volume;
				bestScore = score;
				bestDistance = distance;
			}
		}

		_treeDistance = bestDistance;
		_tokenScore = bestScore;
		return best;
	}

	private static readonly (string ClipKey, string VolumeKey)[] s_SemanticHints =
	{
		("bolt", "reload"),
		("mag", "reload"),
		("explosion", "explosion"),
		("impact", "impact"),
		("whoosh", "whoosh"),
		("fly", "fly"),
		("accent", "accent"),
		("attach", "attach"),
		("detach", "detach"),
		("round", "round"),
		("shell", "shell"),
		("bandage", "bandage"),
		("pin", "pin"),
		("lever", "lever")
	};

	private static bool HasSemanticHint(HashSet<string> _clipTokens, HashSet<string> _volumeTokens)
	{
		for (int i = 0; i < s_SemanticHints.Length; i++)
		{
			if (_clipTokens.Contains(s_SemanticHints[i].ClipKey) && _volumeTokens.Contains(s_SemanticHints[i].VolumeKey))
				return true;
		}
		return false;
	}

	private static string NormalizePath(string _propertyPath)
	{
		int arrayIndex = _propertyPath.IndexOf(".Array", StringComparison.Ordinal);
		return arrayIndex >= 0 ? _propertyPath.Substring(0, arrayIndex) : _propertyPath;
	}

	private static readonly string[] s_NoiseTokens = { "sounds", "sound", "clips", "clip", "volume", "m", "audio", "profile", "set", "mapping" };

	private static IEnumerable<string> Tokenize(string _path)
	{
		var tokens = new List<string>();
		var builder = new StringBuilder();
		for (int i = 0; i < _path.Length; i++)
		{
			char ch = _path[i];
			if (char.IsUpper(ch) || ch == '_' || ch == '.')
			{
				FlushToken(builder, tokens);
				if (char.IsUpper(ch))
					builder.Append(char.ToLowerInvariant(ch));
			}
			else
			{
				builder.Append(ch);
			}
		}
		FlushToken(builder, tokens);
		var result = new HashSet<string>(tokens);
		foreach (string noise in s_NoiseTokens)
			result.Remove(noise);
		return result;
	}

	private static void FlushToken(StringBuilder _builder, List<string> _tokens)
	{
		if (_builder.Length > 0)
		{
			_tokens.Add(_builder.ToString());
			_builder.Length = 0;
		}
	}

	private static int ComputeTreeDistance(string _a, string _b)
	{
		string[] aParts = _a.Split('.');
		string[] bParts = _b.Split('.');
		int common = 0;
		int max = Mathf.Min(aParts.Length, bParts.Length);
		while (common < max && aParts[common] == bParts[common])
			common++;
		return (aParts.Length - common) + (bParts.Length - common);
	}
	#endregion

	#region Scene Scanning
	private static List<SceneAudioRow> ScanScenes()
	{
		var rows = new List<SceneAudioRow>(256);
		string[] sceneGuids = AssetDatabase.FindAssets("t:SceneAsset", new[] { "Assets" });
		for (int i = 0; i < sceneGuids.Length; i++)
		{
			string scenePath = AssetDatabase.GUIDToAssetPath(sceneGuids[i]);
			EditorUtility.DisplayProgressBar("Audio Loudness Audit", $"Скан сцен: {Path.GetFileName(scenePath)}", 0.9f);
			string fullPath = Path.GetFullPath(scenePath);
			if (!File.Exists(fullPath))
				continue;
			string[] lines = File.ReadAllLines(fullPath);
			string sourceName = null;
			float volume = 1f;
			bool hasVolume = false;
			string clipGuid = null;
			bool inAudioSourceBlock = false;
			for (int line = 0; line < lines.Length; line++)
			{
				string text = lines[line];
				if (text.StartsWith("--- !u!", StringComparison.Ordinal))
				{
					FlushSceneBlock(rows, scenePath, ref sourceName, ref volume, ref hasVolume, ref clipGuid, ref inAudioSourceBlock);
					continue;
				}

				if (text.StartsWith("AudioSource:", StringComparison.Ordinal))
				{
					inAudioSourceBlock = true;
					continue;
				}

				if (text.StartsWith("m_Name:", StringComparison.Ordinal) && sourceName == null)
				{
					sourceName = text.Substring("m_Name:".Length).Trim();
					continue;
				}

				if (!inAudioSourceBlock)
					continue;

				if (text.StartsWith("  m_Volume:", StringComparison.Ordinal))
				{
					float.TryParse(text.Substring("  m_Volume:".Length).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out volume);
					hasVolume = true;
				}
				else if (text.TrimStart().StartsWith("m_audioClip:", StringComparison.Ordinal))
				{
					clipGuid = ExtractGuid(text);
				}
			}
			FlushSceneBlock(rows, scenePath, ref sourceName, ref volume, ref hasVolume, ref clipGuid, ref inAudioSourceBlock);
		}
		return rows;
	}

	private static void FlushSceneBlock(
		List<SceneAudioRow> _rows,
		string _scenePath,
		ref string _sourceName,
		ref float _volume,
		ref bool _hasVolume,
		ref string _clipGuid,
		ref bool _inAudioSourceBlock)
	{
		if (_inAudioSourceBlock && _clipGuid != null)
		{
			_rows.Add(new SceneAudioRow
			{
				ScenePath = _scenePath,
				SourceName = _sourceName ?? "(unknown)",
				ClipGuid = _clipGuid,
				ClipPath = AssetDatabase.GUIDToAssetPath(_clipGuid),
				Volume = _volume,
				HasVolume = _hasVolume
			});
		}
		_sourceName = null;
		_volume = 1f;
		_hasVolume = false;
		_clipGuid = null;
		_inAudioSourceBlock = false;
	}

	private static string ExtractGuid(string _line)
	{
		const string marker = "guid: ";
		int index = _line.IndexOf(marker, StringComparison.Ordinal);
		if (index < 0)
			return null;
		int start = index + marker.Length;
		int end = start;
		while (end < _line.Length && _line[end] != ',' && _line[end] != '}')
			end++;
		return _line.Substring(start, end - start);
	}
	#endregion

	#region CSV Writing
	private static void WriteClipLoudnessCsv(
		string _path,
		string[] _guids,
		Dictionary<string, string> _pathByGuid,
		Dictionary<string, ClipLoudness> _loudnessByGuid,
		Dictionary<string, int> _refCounts,
		Dictionary<string, List<string>> _refContexts)
	{
		var builder = new StringBuilder();
		builder.AppendLine("AssetPath;Name;Folder;DurationSec;Channels;SampleRate;LoadType;PeakDbFS;RmsDbFS;LufsIntegrated;RefCount;ReferenceContexts");
		var sorted = new List<string>(_guids);
		sorted.Sort((a, b) => string.Compare(_pathByGuid[a], _pathByGuid[b], StringComparison.OrdinalIgnoreCase));
		foreach (string guid in sorted)
		{
			string assetPath = _pathByGuid[guid];
			ClipLoudness loudness = _loudnessByGuid.TryGetValue(guid, out ClipLoudness l) ? l : default;
			AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
			_refCounts.TryGetValue(guid, out int refCount);
			_refContexts.TryGetValue(guid, out List<string> contexts);
			builder.AppendLine(string.Join(";",
				Csv(assetPath),
				Csv(Path.GetFileNameWithoutExtension(assetPath)),
				Csv(Path.GetDirectoryName(assetPath)?.Replace('\\', '/') ?? string.Empty),
				loudness.DurationSeconds.ToString("0.###", CultureInfo.InvariantCulture),
				loudness.Channels.ToString(CultureInfo.InvariantCulture),
				loudness.SampleRate.ToString(CultureInfo.InvariantCulture),
				clip != null ? clip.loadType.ToString() : string.Empty,
				Db(loudness.PeakDb),
				Db(loudness.RmsDb),
				Db(loudness.Lufs),
				refCount.ToString(CultureInfo.InvariantCulture),
				Csv(contexts != null ? string.Join(" | ", contexts.ToArray()) : string.Empty)));
		}
		File.WriteAllText(_path, builder.ToString(), new UTF8Encoding(true));
	}

	private static void WriteUsageCsv(string _path, List<UsageRow> _rows, Dictionary<string, ClipLoudness> _loudnessByGuid, Dictionary<string, string> _pathByGuid)
	{
		var builder = new StringBuilder();
		builder.AppendLine("ContainerPath;ContainerType;ClipPropertyPath;ClipAssetPath;VolumePropertyPath;VolumeSetting;VolumeMatchScore;VolumeTreeDistance;ClipLufs;EffectiveLufs;AllVolumesInContainer");
		foreach (UsageRow row in _rows)
		{
			string guid = AssetDatabase.AssetPathToGUID(row.ClipAssetPath);
			float lufs = _loudnessByGuid.TryGetValue(guid, out ClipLoudness l) ? l.Lufs : -999f;
			float effective = row.HasVolume && lufs > -900f ? lufs + GainDb(row.VolumeValue) : -999f;
			builder.AppendLine(string.Join(";",
				Csv(row.ContainerPath),
				Csv(row.ContainerType),
				Csv(row.ClipPropertyPath),
				Csv(row.ClipAssetPath),
				Csv(row.VolumePropertyPath ?? string.Empty),
				row.HasVolume ? row.VolumeValue.ToString("0.###", CultureInfo.InvariantCulture) : string.Empty,
				row.TokenScore.ToString(CultureInfo.InvariantCulture),
				row.TreeDistance.ToString(CultureInfo.InvariantCulture),
				Db(lufs),
				Db(effective),
				Csv(row.AllVolumes)));
		}
		File.WriteAllText(_path, builder.ToString(), new UTF8Encoding(true));
	}

	private static void WriteEffectiveLoudnessCsv(string _path, List<UsageRow> _rows, Dictionary<string, ClipLoudness> _loudnessByGuid, Dictionary<string, string> _pathByGuid)
	{
		// Сводная: категория использования → настройка → эффективная громкость (мин/сред/макс) по клипам.
		var byKey = new SortedDictionary<string, List<(string Clip, float Lufs, float Vol, float Effective)>>();
		foreach (UsageRow row in _rows)
		{
			string guid = AssetDatabase.AssetPathToGUID(row.ClipAssetPath);
			if (!_loudnessByGuid.TryGetValue(guid, out ClipLoudness l) || !l.Ok || l.Lufs <= -900f)
				continue;
			string category = ClassifyUsage(row);
			float multiplier = GetCategoryMultiplier(category);
			float volume = row.HasVolume ? row.VolumeValue : 1f;
			float effective = l.Lufs + GainDb(volume * multiplier);
			string key = category + " :: " + (row.HasVolume ? row.VolumePropertyPath : "(no volume field)") + " :: vol=" + volume.ToString("0.###", CultureInfo.InvariantCulture);
			if (!byKey.TryGetValue(key, out List<(string Clip, float Lufs, float Vol, float Effective)> list))
			{
				list = new List<(string Clip, float Lufs, float Vol, float Effective)>();
				byKey[key] = list;
			}
			list.Add((row.ClipAssetPath, l.Lufs, volume, effective));
		}

		var builder = new StringBuilder();
		builder.AppendLine("Category;VolumeProperty;VolumeSetting;CategoryCodeMultiplier;FinalGainDb;ClipCount;MinClipLufs;MedianClipLufs;MaxClipLufs;MinEffectiveLufs;MedianEffectiveLufs;MaxEffectiveLufs;ExampleClips");
		foreach (KeyValuePair<string, List<(string Clip, float Lufs, float Vol, float Effective)>> pair in byKey)
		{
			List<(string Clip, float Lufs, float Vol, float Effective)> list = pair.Value;
			list.Sort((a, b) => a.Effective.CompareTo(b.Effective));
			int mid = list.Count / 2;
			float medianLufs = Median(list, x => x.Lufs);
			float medianEffective = list[mid].Effective;
			float minLufs = float.MaxValue, maxLufs = float.MinValue;
			foreach ((string _, float lufs, float _, float _) in list)
			{
				if (lufs < minLufs) minLufs = lufs;
				if (lufs > maxLufs) maxLufs = lufs;
			}
			string category = pair.Key.Substring(0, pair.Key.IndexOf(" :: ", StringComparison.Ordinal));
			string rest = pair.Key.Substring(category.Length + 4);
			int volumeSeparator = rest.LastIndexOf(" :: vol=", StringComparison.Ordinal);
			string volumeProperty = volumeSeparator > 0 ? rest.Substring(0, volumeSeparator) : rest;
			string volumeText = volumeSeparator > 0 ? rest.Substring(volumeSeparator + 8) : string.Empty;
			float volume = float.TryParse(volumeText, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 1f;
			float multiplier = GetCategoryMultiplier(category);
			builder.AppendLine(string.Join(";",
				Csv(category),
				Csv(volumeProperty),
				volume.ToString("0.###", CultureInfo.InvariantCulture),
				multiplier.ToString("0.##", CultureInfo.InvariantCulture),
				GainDb(volume * multiplier).ToString("0.#", CultureInfo.InvariantCulture),
				list.Count.ToString(CultureInfo.InvariantCulture),
				Db(minLufs), Db(medianLufs), Db(maxLufs),
				Db(list[0].Effective), Db(medianEffective), Db(list[list.Count - 1].Effective),
				Csv(BuildExampleClips(list))));
		}
		File.WriteAllText(_path, builder.ToString(), new UTF8Encoding(true));
	}

	private static void WriteSceneAudioCsv(string _path, List<SceneAudioRow> _rows, Dictionary<string, string> _pathByGuid)
	{
		var builder = new StringBuilder();
		builder.AppendLine("ScenePath;SourceName;ClipAssetPath;Volume");
		foreach (SceneAudioRow row in _rows)
		{
			builder.AppendLine(string.Join(";",
				Csv(row.ScenePath),
				Csv(row.SourceName),
				Csv(row.ClipPath),
				row.Volume.ToString("0.###", CultureInfo.InvariantCulture)));
		}
		File.WriteAllText(_path, builder.ToString(), new UTF8Encoding(true));
	}

	private static string BuildExampleClips(List<(string Clip, float Lufs, float Vol, float Effective)> _list)
	{
		int take = Mathf.Min(3, _list.Count);
		var parts = new string[take];
		for (int i = 0; i < take; i++)
			parts[i] = Path.GetFileName(_list[i].Clip) + " (eff " + _list[i].Effective.ToString("0.#", CultureInfo.InvariantCulture) + " LUFS)";
		return string.Join(" | ", parts);
	}

	private static float Median(List<(string Clip, float Lufs, float Vol, float Effective)> _list, Func<(string Clip, float Lufs, float Vol, float Effective), float> _selector)
	{
		var values = new List<float>(_list.Count);
		foreach (var item in _list)
			values.Add(_selector(item));
		values.Sort();
		return values[values.Count / 2];
	}
	#endregion

	#region Classification
	/// <summary>Категория использования — по имени свойства, где ссылается клип.</summary>
	private static string ClassifyUsage(UsageRow _row)
	{
		string path = (_row.ClipPropertyPath + " " + _row.ContainerType).ToLowerInvariant();
		if (path.Contains("footstep"))
			return "Footsteps";
		if (path.Contains("whiz"))
			return "BulletWhiz";
		if (path.Contains("firemodeswitch"))
			return "FireModeSwitch";
		if (path.Contains("tail"))
			return "FireTail";
		if (path.Contains("suppressed"))
			return "FireSuppressed";
		if (path.Contains("fireclip") || path.Contains("firesoundprofile") || path.Contains("fire"))
			return "Fire";
		if (path.Contains("explosion"))
			return "Explosion";
		if (path.Contains("rocket") || path.Contains("whoosh") || path.Contains("flyby"))
			return "RocketLauncher";
		if (path.Contains("shellimpact") || path.Contains("casing") || path.Contains("shelldrop"))
			return "ShellDrop";
		if (path.Contains("impact"))
			return "SurfaceImpact";
		if (path.Contains("magout"))
			return "ReloadMagOut";
		if (path.Contains("magin") || path.Contains("roundload"))
			return "ReloadMagIn";
		if (path.Contains("boltcycle") || path.Contains("boltholdopen"))
			return "ReloadBolt";
		if (path.Contains("reload"))
			return "Reload";
		if (path.Contains("firemodeswitch"))
			return "FireModeSwitch";
		if (path.Contains("malfunction"))
			return "Malfunction";
		if (path.Contains("pinpull"))
			return "GrenadePin";
		if (path.Contains("leverrelease"))
			return "GrenadeLever";
		if (path.Contains("throw"))
			return "GrenadeThrow";
		if (path.Contains("hardimpact") || path.Contains("softimpact") || path.Contains("impactclip"))
			return "GrenadeImpact";
		if (path.Contains("engine"))
			return "VehicleEngine";
		if (path.Contains("gearrattle"))
			return "GearRattle";
		if (path.Contains("hover"))
			return "UiHover";
		if (path.Contains("click"))
			return "UiClick";
		if (path.Contains("bandage") || path.Contains("medkit"))
			return "Medkit";
		if (path.Contains("bagadd") || path.Contains("bagremove") || path.Contains("equipmentadd") || path.Contains("equipmentremove"))
			return "Inventory";
		if (path.Contains("attach") || path.Contains("detach"))
			return "Attachment";
		return "Other";
	}

	/// <summary>
	/// Множитель кода по категории (CombatAudioManager / UnitNonFireAudioUtility).
	/// Fire/Tail/Whiz/Explosion/RocketLauncher/Engine/UI — без множителя; остальное NonFire — 0.65.
	/// </summary>
	private static float GetCategoryMultiplier(string _category)
	{
		switch (_category)
		{
			case "Fire":
			case "FireTail":
			case "FireSuppressed":
			case "BulletWhiz":
			case "Explosion":
			case "RocketLauncher":
			case "VehicleEngine":
			case "UiHover":
			case "UiClick":
				return 1f;
			default:
				return UnitNonFireAudioUtility.VolumeMultiplier;
		}
	}
	#endregion

	#region Helpers
	private static float GainDb(float _linear) => _linear > 1e-6f ? 20f * Mathf.Log10(_linear) : -120f;

	private static string Db(float _value) => _value <= -900f ? string.Empty : _value.ToString("0.0", CultureInfo.InvariantCulture);

	private static string Csv(string _value)
	{
		if (_value == null)
			return string.Empty;
		if (_value.Contains(";") || _value.Contains("\"") || _value.Contains("\n"))
			return "\"" + _value.Replace("\"", "\"\"") + "\"";
		return _value;
	}
	#endregion
}
