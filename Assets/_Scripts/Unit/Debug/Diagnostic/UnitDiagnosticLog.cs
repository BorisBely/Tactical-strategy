using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Diagnostic emit path: prefixes DecisionId/EngagementId, captures EditMode tests,
/// writes unit files in Play, and forwards timeline only for decision channels.
/// </summary>
public static class UnitDiagnosticLog
{
	#region Private Fields
	private static List<DiagnosticLogRecord> s_Capture;
	#endregion

	#region Public Properties
	public static bool IsCapturing => s_Capture != null;
	public static IReadOnlyList<DiagnosticLogRecord> Captured => s_Capture;
	#endregion

	#region Public Methods
	public static void BeginCapture()
	{
		s_Capture = new List<DiagnosticLogRecord>(64);
	}

	public static IReadOnlyList<DiagnosticLogRecord> EndCapture()
	{
		List<DiagnosticLogRecord> captured = s_Capture;
		s_Capture = null;
		return captured ?? new List<DiagnosticLogRecord>(0);
	}

	public static string Prefix(Component _actor)
	{
		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
		if (trace == null)
			return "sid=" + UnitDiagnosticIdFactory.SessionId + " uid=? d=D000000 e=E0000 ";
		trace.CurrentOrBeginDecision();
		return trace.FormatPrefix();
	}

	public static void Write(Component _actor, string _channel, string _payload)
	{
		Write(_actor, _channel, _payload, false);
	}

	public static void Write(Component _actor, string _channel, string _payload, bool _mintDecision)
	{
		if (_mintDecision)
		{
			UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
			if (trace != null)
				trace.BeginDecision();
		}

		string prefix = Prefix(_actor);
		string body = prefix + (_payload ?? string.Empty);
		if (s_Capture != null)
		{
			UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
			s_Capture.Add(new DiagnosticLogRecord
			{
				Channel = _channel,
				Payload = body,
				DecisionId = trace != null ? trace.DecisionId : UnitDiagnosticTrace.EmptyDecision,
				EngagementId = trace != null ? trace.EngagementId : UnitDiagnosticTrace.EmptyEngagement,
				UnitId = _actor != null ? UnitActionLog.Slot(_actor) : "?"
			});
		}

		if (!UnitActionLog.Enabled)
			return;

		UnitActionLog.Write(_actor, _channel, body);
		if (UnitDiagnosticTimeline.ShouldWrite(_channel))
		{
			string actor = _actor != null ? "actor=" + UnitActionLog.Slot(_actor) + " " : string.Empty;
			UnitActionLog.Timeline(_channel, actor + body);
		}
	}

	public static int CountChannel(IReadOnlyList<DiagnosticLogRecord> _records, string _channel)
	{
		if (_records == null)
			return 0;
		int count = 0;
		for (int i = 0; i < _records.Count; i++)
		{
			if (_records[i].Channel == _channel)
				count++;
		}

		return count;
	}

	public static bool TryFind(IReadOnlyList<DiagnosticLogRecord> _records, string _channel, out DiagnosticLogRecord _record)
	{
		_record = default;
		if (_records == null)
			return false;
		for (int i = 0; i < _records.Count; i++)
		{
			if (_records[i].Channel != _channel)
				continue;
			_record = _records[i];
			return true;
		}

		return false;
	}
	#endregion
}

/// <summary>One captured diagnostic line. Used by EditMode contract tests.</summary>
public struct DiagnosticLogRecord
{
	public string Channel;
	public string Payload;
	public string DecisionId;
	public string EngagementId;
	public string UnitId;
}
