#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>PERF-ARCH.2.1: generates lifecycle inventory from unit runtime scripts.</summary>
public static class UnitLifecycleInventoryGenerator
{
	private const string c_MenuPath = "Tools/Diagnostics/PERF-ARCH.2/Generate Lifecycle Inventory (2.1)";
	private const string c_OutputPath = "Assets/_Docs/ARCH2_LifecycleInventory.md";

	private static readonly Regex s_ClassRegex = new Regex(
		@"^\s*(?:public|internal|private|protected)?\s*(?:sealed\s+|abstract\s+|static\s+)*class\s+(\w+)",
		RegexOptions.Compiled);

	private static readonly Regex s_UpdateRegex = new Regex(
		@"\bvoid\s+(Update|LateUpdate|FixedUpdate)\s*\(",
		RegexOptions.Compiled);

	[MenuItem(c_MenuPath, false, 20)]
	public static void GenerateFromMenu()
	{
		GenerateInternal();
	}

	/// <summary>Batch: Unity -batchmode -quit -executeMethod UnitLifecycleInventoryGenerator.GenerateBatch</summary>
	public static void GenerateBatch()
	{
		GenerateInternal();
		EditorApplication.Exit(0);
	}

	private static void GenerateInternal()
	{
		string[] roots =
		{
			"Assets/_Scripts/Unit",
			"Assets/_Scripts/Shooting"
		};

		var rows = new List<InventoryRow>();
		foreach (string root in roots)
		{
			if (!Directory.Exists(root))
				continue;
			foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
			{
				if (file.Contains("/Editor/") || file.Contains("\\Editor\\"))
					continue;
				ScanFile(file, rows);
			}
		}

		rows.Sort((a, b) => string.CompareOrdinal(a.ClassName, b.ClassName));
		WriteMarkdown(rows);
		AssetDatabase.Refresh();
		Debug.Log($"[ARCH2.1] Lifecycle inventory: {rows.Count} entries -> {c_OutputPath}");
	}

	private static void ScanFile(string _path, List<InventoryRow> _rows)
	{
		string text = File.ReadAllText(_path);
		if (!text.Contains(": MonoBehaviour"))
			return;

		Match classMatch = s_ClassRegex.Match(text);
		if (!classMatch.Success)
			return;

		string className = classMatch.Groups[1].Value;
		var callbacks = new List<string>();
		foreach (Match m in s_UpdateRegex.Matches(text))
			callbacks.Add(m.Groups[1].Value);

		if (callbacks.Count == 0)
			return;

		string rel = _path.Replace('\\', '/');
		string archTarget = InferArchTarget(className, text);
		string label = InferLifecycleLabel(className, text, callbacks);

		_rows.Add(new InventoryRow
		{
			ClassName = className,
			Path = rel,
			Callbacks = string.Join(", ", callbacks),
			ArchTarget = archTarget,
			LifecycleLabel = label
		});
	}

	private static string InferArchTarget(string _className, string _text)
	{
		if (_className.Contains("DetectionProcessor"))
			return "ARCH.2.2 EVENT+4Hz (ownership)";
		if (_className.Contains("EngagementDecision"))
			return "ARCH.2.3 EVENT+safety";
		if (_className.Contains("CombatReadiness"))
			return "ARCH.2.4 EVENT+fallback";
		if (_className.StartsWith("UnitWeapon") && _text.Contains("IUnitWeaponCombatTick"))
			return "ARCH.2.5 activity scheduler";
		if (_className.StartsWith("UnitWeapon"))
			return "ARCH.2.5 activity ownership";
		if (_className.Contains("UnitVision"))
			return "ARCH.2.10 VisionScheduler";
		if (_className.Contains("UnitAIController"))
			return "ARCH.2.9 AI tiered scheduler";
		if (_className.Contains("RtsUnitMember"))
			return "ARCH.2.8 RTS decompose";
		if (_className.Contains("UnitNavLocomotion") || _className.Contains("UnitClickToMove"))
			return "ARCH.2.6/2.7 Nav consolidation";
		if (_className.Contains("UnitWorldCombatHud"))
			return "ARCH.2.12 HUD event-driven";
		if (_className.Contains("AnimatorHandIk") || _className.Contains("UnitSpine") || _className.Contains("UnitEquippedWeaponPose"))
			return "ARCH.2.11 Pose/IK LOD";
		if (_className.Contains("Scheduler") || _className.Contains("Maintenance"))
			return "ARCH.2.14 global scheduler";
		if (_className.Contains("Debug") || _className.Contains("Smoke") || _className.Contains("Test"))
			return "DEBUG";
		return "ARCH.2.15 audit";
	}

	private static string InferLifecycleLabel(string _className, string _text, List<string> _callbacks)
	{
		if (_text.Contains("IUnitWeaponCombatTick") || _className.Contains("Scheduler"))
			return "ACTIVE_ONLY";
		if (_className.Contains("DetectionProcessor") && !_text.Contains("void Update()"))
			return "EVENT+PERIODIC";
		if (_className.Contains("EngagementDecision") && !_text.Contains("void Update()"))
			return "EVENT+PERIODIC";
		if (_className.Contains("CombatReadiness") && !_text.Contains("void Update()"))
			return "EVENT+PERIODIC";
		if (_className.Contains("UnitNavLocomotionDriver"))
			return "ACTIVE_ONLY";
		if (_className.Contains("UnitVision"))
			return "PERIODIC+LOD";
		if (_className.Contains("UnitAIController"))
			return "PERIODIC";
		if (_className.Contains("Debug") || _className.Contains("Smoke"))
			return "DEBUG";
		if (_text.Contains("ShouldTick") || _text.Contains("early return"))
			return "ACTIVE_ONLY (gated)";
		return "CONTINUOUS";
	}

	private static void WriteMarkdown(List<InventoryRow> _rows)
	{
		var sb = new StringBuilder(8192);
		sb.AppendLine("# PERF-ARCH.2.1 — Unit Lifecycle Inventory");
		sb.AppendLine();
		sb.AppendLine("Generated: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
		sb.AppendLine();
		sb.AppendLine("| Class | Callbacks | Label | ARCH.2 target | Path |");
		sb.AppendLine("|-------|-----------|-------|---------------|------|");
		foreach (InventoryRow row in _rows)
		{
			sb.Append("| `").Append(row.ClassName).Append("` | ");
			sb.Append(row.Callbacks).Append(" | ");
			sb.Append(row.LifecycleLabel).Append(" | ");
			sb.Append(row.ArchTarget).Append(" | ");
			sb.Append('`').Append(row.Path).Append("` |\n");
		}

		sb.AppendLine();
		sb.AppendLine("Labels: `CONTINUOUS` · `ACTIVE_ONLY` · `PERIODIC` · `EVENT` · `DEBUG`");
		sb.AppendLine();
		sb.AppendLine("Rule: every `CONTINUOUS` row needs justification or migration in §32.");

		File.WriteAllText(c_OutputPath, sb.ToString());
	}

	private struct InventoryRow
	{
		public string ClassName;
		public string Path;
		public string Callbacks;
		public string ArchTarget;
		public string LifecycleLabel;
	}
}
#endif
