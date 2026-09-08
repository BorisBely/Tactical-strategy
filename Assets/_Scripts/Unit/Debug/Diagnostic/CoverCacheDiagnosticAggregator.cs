using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// Aggregates COVER_CACHE hits/misses per region. Timeline gets COVER_CACHE_SUMMARY, not every query.
/// </summary>
public static class CoverCacheDiagnosticAggregator
{
	#region Constants
	private const float c_FlushIntervalSeconds = 5f;
	#endregion

	#region Nested
	private struct RegionStats
	{
		public int Queries;
		public int Hits;
		public int Misses;
		public int Rebuilds;
	}
	#endregion

	#region Private Fields
	private static readonly Dictionary<string, RegionStats> s_Regions = new Dictionary<string, RegionStats>(32);
	private static float s_NextFlush = -1f;
	#endregion

	#region Public Methods
	public static void Record(string _region, bool _generated)
	{
		if (string.IsNullOrEmpty(_region))
			_region = "?";
		s_Regions.TryGetValue(_region, out RegionStats stats);
		stats.Queries++;
		if (_generated)
		{
			stats.Misses++;
			stats.Rebuilds++;
		}
		else
		{
			stats.Hits++;
		}

		s_Regions[_region] = stats;
	}

	public static void Tick(float _now)
	{
		if (s_NextFlush < 0f)
			s_NextFlush = _now + c_FlushIntervalSeconds;
		if (_now < s_NextFlush)
			return;
		Flush();
		s_NextFlush = _now + c_FlushIntervalSeconds;
	}

	public static void Flush()
	{
		if (s_Regions.Count == 0)
			return;
		if (!UnitActionLog.Enabled)
		{
			s_Regions.Clear();
			return;
		}

		foreach (KeyValuePair<string, RegionStats> pair in s_Regions)
		{
			RegionStats stats = pair.Value;
			string payload =
				"region=" + pair.Key +
				" queries=" + stats.Queries.ToString(CultureInfo.InvariantCulture) +
				" hits=" + stats.Hits.ToString(CultureInfo.InvariantCulture) +
				" misses=" + stats.Misses.ToString(CultureInfo.InvariantCulture) +
				" rebuilds=" + stats.Rebuilds.ToString(CultureInfo.InvariantCulture);
			UnitActionLog.Timeline(UnitActionLog.CoverCacheSummary, payload);
		}

		s_Regions.Clear();
	}

	public static string FormatForTests(string _region, int _queries, int _hits, int _misses, int _rebuilds)
	{
		var builder = new StringBuilder(96);
		builder.Append("region=").Append(_region);
		builder.Append(" queries=").Append(_queries);
		builder.Append(" hits=").Append(_hits);
		builder.Append(" misses=").Append(_misses);
		builder.Append(" rebuilds=").Append(_rebuilds);
		return builder.ToString();
	}

	[UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		s_Regions.Clear();
		s_NextFlush = -1f;
	}
	#endregion
}
