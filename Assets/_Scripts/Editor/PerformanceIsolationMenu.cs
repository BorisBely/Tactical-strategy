#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>A/B switches for PERF-DIAG.0. Defaults off = frozen production path.</summary>
public static class PerformanceIsolationMenu
{
	[MenuItem("Tools/Diagnostics/Performance Isolation/Disable Action Log", false, 80)]
	public static void ToggleActionLog()
	{
		PerformanceIsolation.DisableActionLog = !PerformanceIsolation.DisableActionLog;
		Debug.Log("[PerfIsolation] " + PerformanceIsolation.Describe());
	}

	[MenuItem("Tools/Diagnostics/Performance Isolation/Disable Action Log", true)]
	public static bool ToggleActionLogValidate()
	{
		Menu.SetChecked("Tools/Diagnostics/Performance Isolation/Disable Action Log", PerformanceIsolation.DisableActionLog);
		return true;
	}

	[MenuItem("Tools/Diagnostics/Performance Isolation/Disable Debug Draw / OnGUI overlays", false, 81)]
	public static void ToggleDebugDraw()
	{
		PerformanceIsolation.DisableDebugDraw = !PerformanceIsolation.DisableDebugDraw;
		Debug.Log("[PerfIsolation] " + PerformanceIsolation.Describe());
	}

	[MenuItem("Tools/Diagnostics/Performance Isolation/Disable Debug Draw / OnGUI overlays", true)]
	public static bool ToggleDebugDrawValidate()
	{
		Menu.SetChecked(
			"Tools/Diagnostics/Performance Isolation/Disable Debug Draw / OnGUI overlays",
			PerformanceIsolation.DisableDebugDraw);
		return true;
	}

	[MenuItem("Tools/Diagnostics/Performance Isolation/Disable AI Tick", false, 90)]
	public static void ToggleAi()
	{
		PerformanceIsolation.DisableAi = !PerformanceIsolation.DisableAi;
		Debug.Log("[PerfIsolation] " + PerformanceIsolation.Describe());
	}

	[MenuItem("Tools/Diagnostics/Performance Isolation/Disable AI Tick", true)]
	public static bool ToggleAiValidate()
	{
		Menu.SetChecked("Tools/Diagnostics/Performance Isolation/Disable AI Tick", PerformanceIsolation.DisableAi);
		return true;
	}

	[MenuItem("Tools/Diagnostics/Performance Isolation/Disable Vision + Detection", false, 91)]
	public static void TogglePerception()
	{
		PerformanceIsolation.DisablePerception = !PerformanceIsolation.DisablePerception;
		Debug.Log("[PerfIsolation] " + PerformanceIsolation.Describe());
	}

	[MenuItem("Tools/Diagnostics/Performance Isolation/Disable Vision + Detection", true)]
	public static bool TogglePerceptionValidate()
	{
		Menu.SetChecked(
			"Tools/Diagnostics/Performance Isolation/Disable Vision + Detection",
			PerformanceIsolation.DisablePerception);
		return true;
	}

	[MenuItem("Tools/Diagnostics/Performance Isolation/Disable TargetSelector", false, 92)]
	public static void ToggleTarget()
	{
		PerformanceIsolation.DisableTargetSelector = !PerformanceIsolation.DisableTargetSelector;
		Debug.Log("[PerfIsolation] " + PerformanceIsolation.Describe());
	}

	[MenuItem("Tools/Diagnostics/Performance Isolation/Disable TargetSelector", true)]
	public static bool ToggleTargetValidate()
	{
		Menu.SetChecked(
			"Tools/Diagnostics/Performance Isolation/Disable TargetSelector",
			PerformanceIsolation.DisableTargetSelector);
		return true;
	}

	[MenuItem("Tools/Diagnostics/Performance Isolation/Disable Navigation Work", false, 93)]
	public static void ToggleNav()
	{
		PerformanceIsolation.DisableNavigation = !PerformanceIsolation.DisableNavigation;
		Debug.Log("[PerfIsolation] " + PerformanceIsolation.Describe());
	}

	[MenuItem("Tools/Diagnostics/Performance Isolation/Disable Navigation Work", true)]
	public static bool ToggleNavValidate()
	{
		Menu.SetChecked(
			"Tools/Diagnostics/Performance Isolation/Disable Navigation Work",
			PerformanceIsolation.DisableNavigation);
		return true;
	}

	[MenuItem("Tools/Diagnostics/Performance Isolation/Disable Animation IK / Pose", false, 94)]
	public static void ToggleAnim()
	{
		PerformanceIsolation.DisableAnimationIk = !PerformanceIsolation.DisableAnimationIk;
		Debug.Log("[PerfIsolation] " + PerformanceIsolation.Describe());
	}

	[MenuItem("Tools/Diagnostics/Performance Isolation/Disable Animation IK / Pose", true)]
	public static bool ToggleAnimValidate()
	{
		Menu.SetChecked(
			"Tools/Diagnostics/Performance Isolation/Disable Animation IK / Pose",
			PerformanceIsolation.DisableAnimationIk);
		return true;
	}

	[MenuItem("Tools/Diagnostics/Performance Isolation/Bypass Suppression (#17.2 A/B)", false, 100)]
	public static void ToggleSuppression()
	{
		PerformanceIsolation.BypassSuppression = !PerformanceIsolation.BypassSuppression;
		Debug.Log("[PerfIsolation] " + PerformanceIsolation.Describe());
	}

	[MenuItem("Tools/Diagnostics/Performance Isolation/Bypass Suppression (#17.2 A/B)", true)]
	public static bool ToggleSuppressionValidate()
	{
		Menu.SetChecked(
			"Tools/Diagnostics/Performance Isolation/Bypass Suppression (#17.2 A/B)",
			PerformanceIsolation.BypassSuppression);
		return true;
	}

	[MenuItem("Tools/Diagnostics/Performance Isolation/Clear All Isolation", false, 110)]
	public static void ClearAll()
	{
		PerformanceIsolation.Clear();
		Debug.Log("[PerfIsolation] cleared");
	}
}
#endif
