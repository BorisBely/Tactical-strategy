#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor switches for movement diagnostics. File trace reuses the existing
/// Logs/Runtime/Infantry_* UnitActionLog session; console trace uses the
/// RouteMovementDebug/FacingArrowDebug channels.
/// </summary>
public static class MovementTraceMenu
{
	#region Constants
	private const string c_Root = "Tools/Diagnostics/Movement Trace/";
	#endregion

	#region Menu Items
	[MenuItem(c_Root + "Console Trace", false, 10)]
	private static void ToggleConsole()
	{
		bool next = !MovementTrace.Enabled;
		MovementTrace.SetEnabled(next);
		RouteMovementDebug.LoggingEnabled = next;
		FacingArrowDebug.LoggingEnabled = next;
	}

	[MenuItem(c_Root + "Console Trace", true)]
	private static bool ToggleConsoleValidate()
	{
		Menu.SetChecked(c_Root + "Console Trace", MovementTrace.Enabled);
		return true;
	}

	[MenuItem(c_Root + "File Trace (UnitActionLog)", false, 11)]
	private static void ToggleFile()
	{
		bool next = !MovementTrace.FileEnabled;
		MovementTrace.SetFileEnabled(next);
		if (next)
		{
			PerformanceIsolation.DisableActionLog = false;
			Debug.Log("[MovementTrace] File trace enabled. Enter Play mode to open Logs/Runtime/Infantry_* session.");
		}
	}

	[MenuItem(c_Root + "File Trace (UnitActionLog)", true)]
	private static bool ToggleFileValidate()
	{
		Menu.SetChecked(c_Root + "File Trace (UnitActionLog)", MovementTrace.FileEnabled);
		return true;
	}

	[MenuItem(c_Root + "Input", false, 30)]
	private static void ToggleInput() => MovementTrace.SetInputEnabled(!MovementTrace.InputEnabled);

	[MenuItem(c_Root + "Input", true)]
	private static bool ToggleInputValidate()
	{
		Menu.SetChecked(c_Root + "Input", MovementTrace.InputEnabled);
		return true;
	}

	[MenuItem(c_Root + "Queue / Advance", false, 31)]
	private static void ToggleQueue() => MovementTrace.SetQueueEnabled(!MovementTrace.QueueEnabled);

	[MenuItem(c_Root + "Queue / Advance", true)]
	private static bool ToggleQueueValidate()
	{
		Menu.SetChecked(c_Root + "Queue / Advance", MovementTrace.QueueEnabled);
		return true;
	}

	[MenuItem(c_Root + "Wait", false, 32)]
	private static void ToggleWait() => MovementTrace.SetWaitEnabled(!MovementTrace.WaitEnabled);

	[MenuItem(c_Root + "Wait", true)]
	private static bool ToggleWaitValidate()
	{
		Menu.SetChecked(c_Root + "Wait", MovementTrace.WaitEnabled);
		return true;
	}

	[MenuItem(c_Root + "Arrows", false, 33)]
	private static void ToggleArrows() => MovementTrace.SetArrowEnabled(!MovementTrace.ArrowEnabled);

	[MenuItem(c_Root + "Arrows", true)]
	private static bool ToggleArrowsValidate()
	{
		Menu.SetChecked(c_Root + "Arrows", MovementTrace.ArrowEnabled);
		return true;
	}

	[MenuItem(c_Root + "Hold Source", false, 34)]
	private static void ToggleHold() => MovementTrace.SetHoldEnabled(!MovementTrace.HoldEnabled);

	[MenuItem(c_Root + "Hold Source", true)]
	private static bool ToggleHoldValidate()
	{
		Menu.SetChecked(c_Root + "Hold Source", MovementTrace.HoldEnabled);
		return true;
	}

	[MenuItem(c_Root + "Animator / Stop", false, 35)]
	private static void ToggleAnim() => MovementTrace.SetAnimEnabled(!MovementTrace.AnimEnabled);

	[MenuItem(c_Root + "Animator / Stop", true)]
	private static bool ToggleAnimValidate()
	{
		Menu.SetChecked(c_Root + "Animator / Stop", MovementTrace.AnimEnabled);
		return true;
	}

	[MenuItem(c_Root + "Draw Selected OnGUI Panel", false, 50)]
	private static void ToggleDrawOnGui() =>
		MovementTrace.SetDrawOnGuiForSelected(!MovementTrace.DrawOnGuiForSelected);

	[MenuItem(c_Root + "Draw Selected OnGUI Panel", true)]
	private static bool ToggleDrawOnGuiValidate()
	{
		Menu.SetChecked(c_Root + "Draw Selected OnGUI Panel", MovementTrace.DrawOnGuiForSelected);
		return true;
	}

	public static void EnableFileTraceForBatch()
	{
		MovementTrace.SetEnabled(true);
		MovementTrace.SetFileEnabled(true);
		PerformanceIsolation.DisableActionLog = false;
		Debug.Log("[MovementTrace] Batch file trace enabled.");
	}

	public static void DisableFileTraceForBatch()
	{
		MovementTrace.SetEnabled(false);
		MovementTrace.SetFileEnabled(false);
		PerformanceIsolation.DisableActionLog = true;
		Debug.Log("[MovementTrace] Batch file trace disabled.");
	}

	[MenuItem(c_Root + "Open Logs Folder", false, 80)]
	private static void OpenLogsFolder()
	{
		string projectRoot = Directory.GetParent(Application.dataPath)?.FullName;
		string logs = string.IsNullOrEmpty(projectRoot)
			? Path.Combine(Application.persistentDataPath, "Logs", "Runtime")
			: Path.Combine(projectRoot, "Logs", "Runtime");
		if (!Directory.Exists(logs))
			Directory.CreateDirectory(logs);
		EditorUtility.RevealInFinder(logs);
	}
	#endregion
}
#endif
