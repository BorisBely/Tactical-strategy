using System.Globalization;
using UnityEngine;

/// <summary>
/// Session-wide DecisionId / EngagementId minting. Diagnostic only.
/// </summary>
public static class UnitDiagnosticIdFactory
{
	#region Private Fields
	private static int s_Decision;
	private static int s_Engagement;
	private static int s_Search;
	private static int s_NavIssue;
	private static string s_SessionId = "TEST";
	#endregion

	#region Public Properties
	public static string SessionId => s_SessionId;
	public static int DecisionCount => s_Decision;
	public static int EngagementCount => s_Engagement;
	#endregion

	#region Public Methods
	public static void SetSessionId(string _sessionId)
	{
		s_SessionId = string.IsNullOrEmpty(_sessionId) ? "TEST" : _sessionId;
	}

	public static string NextDecision()
	{
		s_Decision++;
		return "D" + s_Decision.ToString("000000", CultureInfo.InvariantCulture);
	}

	public static string NextEngagement()
	{
		s_Engagement++;
		return "E" + s_Engagement.ToString("0000", CultureInfo.InvariantCulture);
	}

	public static string NextSearch()
	{
		s_Search++;
		return "S" + s_Search.ToString("0000", CultureInfo.InvariantCulture);
	}

	public static string NextNavIssue()
	{
		s_NavIssue++;
		return "N" + s_NavIssue.ToString("000000", CultureInfo.InvariantCulture);
	}

	public static void ResetForTests()
	{
		s_Decision = 0;
		s_Engagement = 0;
		s_Search = 0;
		s_NavIssue = 0;
		s_SessionId = "TEST";
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		ResetForTests();
	}
	#endregion
}
