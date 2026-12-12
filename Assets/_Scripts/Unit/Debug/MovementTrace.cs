#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;

/// <summary>
/// Master switch and file/console routing for movement diagnostics.
/// Console events stay in RouteMovementDebug/FacingArrowDebug; this class adds
/// route-input, queue, crossing, hold and animator traces and mirrors them into
/// the per-unit UnitActionLog session files.
/// </summary>
public static class MovementTrace
{
	#region Constants
	private const int c_ConsoleBudgetPerSecond = 12;
	private const string c_KeyPrefix = "MovementTrace.";
	private const string c_EnabledKey = c_KeyPrefix + "Enabled";
	private const string c_FileEnabledKey = c_KeyPrefix + "FileEnabled";
	private const string c_InputKey = c_KeyPrefix + "Input";
	private const string c_QueueKey = c_KeyPrefix + "Queue";
	private const string c_WaitKey = c_KeyPrefix + "Wait";
	private const string c_ArrowKey = c_KeyPrefix + "Arrow";
	private const string c_HoldKey = c_KeyPrefix + "Hold";
	private const string c_AnimKey = c_KeyPrefix + "Anim";
	private const string c_DrawOnGuiKey = c_KeyPrefix + "DrawOnGui";
	#endregion

	#region Private Fields
	private static int s_ConsoleSecond = -1;
	private static int s_ConsoleLogsThisSecond;
	#endregion

	#region Public Properties
	public static bool Enabled { get; private set; }
	public static bool FileEnabled { get; private set; }
	public static bool InputEnabled { get; private set; }
	public static bool QueueEnabled { get; private set; }
	public static bool WaitEnabled { get; private set; }
	public static bool ArrowEnabled { get; private set; }
	public static bool HoldEnabled { get; private set; }
	public static bool AnimEnabled { get; private set; }
	public static bool DrawOnGuiForSelected { get; private set; }

	public static bool AnyFileOutput => FileEnabled && UnitActionLog.Enabled;
	#endregion

	#region Unity Lifecycle
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void LoadOnDomainReload()
	{
		Load();
	}
	#endregion

	#region Public Methods
	public static void Load()
	{
		s_ConsoleSecond = -1;
		s_ConsoleLogsThisSecond = 0;
		Enabled = PlayerPrefs.GetInt(c_EnabledKey, 0) == 1;
		FileEnabled = PlayerPrefs.GetInt(c_FileEnabledKey, 0) == 1;
		InputEnabled = PlayerPrefs.GetInt(c_InputKey, 1) == 1;
		QueueEnabled = PlayerPrefs.GetInt(c_QueueKey, 1) == 1;
		WaitEnabled = PlayerPrefs.GetInt(c_WaitKey, 1) == 1;
		ArrowEnabled = PlayerPrefs.GetInt(c_ArrowKey, 1) == 1;
		HoldEnabled = PlayerPrefs.GetInt(c_HoldKey, 1) == 1;
		AnimEnabled = PlayerPrefs.GetInt(c_AnimKey, 1) == 1;
		DrawOnGuiForSelected = PlayerPrefs.GetInt(c_DrawOnGuiKey, 0) == 1;
	}

	public static void SetEnabled(bool _value) => SetFlag(c_EnabledKey, _value);
	public static void SetFileEnabled(bool _value) => SetFlag(c_FileEnabledKey, _value);
	public static void SetInputEnabled(bool _value) => SetFlag(c_InputKey, _value);
	public static void SetQueueEnabled(bool _value) => SetFlag(c_QueueKey, _value);
	public static void SetWaitEnabled(bool _value) => SetFlag(c_WaitKey, _value);
	public static void SetArrowEnabled(bool _value) => SetFlag(c_ArrowKey, _value);
	public static void SetHoldEnabled(bool _value) => SetFlag(c_HoldKey, _value);
	public static void SetAnimEnabled(bool _value) => SetFlag(c_AnimKey, _value);
	public static void SetDrawOnGuiForSelected(bool _value) => SetFlag(c_DrawOnGuiKey, _value);

	public static bool IsChannelEnabled(string _channel)
	{
		if (string.IsNullOrEmpty(_channel))
			return true;
		if (_channel == UnitActionLog.RouteInput)
			return InputEnabled;
		if (_channel == UnitActionLog.RouteQueue ||
		    _channel == UnitActionLog.RouteAdvance ||
		    _channel == UnitActionLog.RouteTrace)
			return QueueEnabled;
		if (_channel == UnitActionLog.RouteWait)
			return WaitEnabled;
		if (_channel == UnitActionLog.RouteArrow)
			return ArrowEnabled;
		if (_channel == UnitActionLog.RouteHold)
			return HoldEnabled;
		if (_channel == UnitActionLog.RouteAnim)
			return AnimEnabled;
		return true;
	}

	public static bool ShouldWrite(string _channel)
	{
		return (Enabled && IsChannelEnabled(_channel)) || AnyFileOutput;
	}

	public static void Log(RtsUnitMember _unit, string _channel, string _message, bool _timeline = false)
	{
		if (_unit == null || string.IsNullOrEmpty(_message))
			return;

		bool console = Enabled && IsChannelEnabled(_channel) && TryConsumeConsoleLog();
		bool file = AnyFileOutput;
		if (!console && !file)
			return;

		if (console)
			Debug.Log($"[MoveTrace:{_channel}] {_unit.name} {_message}", _unit);
		if (file)
		{
			UnitActionLog.Write(_unit, _channel, _message);
			if (_timeline)
				UnitActionLog.Timeline(_channel, "actor=" + UnitActionLog.Slot(_unit) + " " + _message);
		}
	}

	public static void LogManager(string _channel, string _message)
	{
		if (string.IsNullOrEmpty(_message))
			return;

		bool console = Enabled && IsChannelEnabled(_channel) && TryConsumeConsoleLog();
		bool file = AnyFileOutput;
		if (!console && !file)
			return;

		if (console)
			Debug.Log($"[MoveTrace:{_channel}] {_message}");
		if (file)
			UnitActionLog.Timeline(_channel, _message);
	}

	/// <summary>File-only mirror used by the legacy console debug helpers.</summary>
	public static void Mirror(RtsUnitMember _unit, string _channel, string _message)
	{
		if (_unit == null || !AnyFileOutput || string.IsNullOrEmpty(_message))
			return;
		UnitActionLog.Write(_unit, _channel, _message);
	}

	public static void MirrorManager(string _channel, string _message)
	{
		if (!AnyFileOutput || string.IsNullOrEmpty(_message))
			return;
		UnitActionLog.Timeline(_channel, _message);
	}
	#endregion

	#region Private Methods
	private static bool TryConsumeConsoleLog()
	{
		int second = Mathf.FloorToInt(Time.unscaledTime);
		if (second != s_ConsoleSecond)
		{
			s_ConsoleSecond = second;
			s_ConsoleLogsThisSecond = 0;
		}

		if (s_ConsoleLogsThisSecond >= c_ConsoleBudgetPerSecond)
			return false;

		s_ConsoleLogsThisSecond++;
		return true;
	}

	private static void SetFlag(string _key, bool _value)
	{
		PlayerPrefs.SetInt(_key, _value ? 1 : 0);
		PlayerPrefs.Save();

		switch (_key)
		{
			case c_EnabledKey: Enabled = _value; break;
			case c_FileEnabledKey: FileEnabled = _value; break;
			case c_InputKey: InputEnabled = _value; break;
			case c_QueueKey: QueueEnabled = _value; break;
			case c_WaitKey: WaitEnabled = _value; break;
			case c_ArrowKey: ArrowEnabled = _value; break;
			case c_HoldKey: HoldEnabled = _value; break;
			case c_AnimKey: AnimEnabled = _value; break;
			case c_DrawOnGuiKey: DrawOnGuiForSelected = _value; break;
		}
	}
	#endregion
}
#endif
