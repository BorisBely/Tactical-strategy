/// <summary>
/// Authoritative SPAWN row. Index file path must match the unit log created at NoteSpawn.
/// </summary>
public struct SpawnTelemetry
{
	public string Unit;
	public string Side;
	public UnitTeamId Team;
	public string Look;
	public string IdentityEvidence;
	public string Weapon;
	public bool AiEnabled;
	public string Roe;
	public string Rank;
	public string SpawnMarker;
}

public struct SpawnSessionSummary
{
	public int Player;
	public int Enemy;
	public int Neutral;
	public int Other;
}

public struct IndexBindRow
{
	public string Slot;
	public string Team;
	public string Look;
}

/// <summary>D-12: SPAWN is source of truth for side/look. Index bind is not.</summary>
public static class SpawnTelemetryContract
{
	#region Public Methods
	public static SpawnSessionSummary Summarize(SpawnTelemetry[] _rows)
	{
		var summary = new SpawnSessionSummary();
		if (_rows == null)
			return summary;
		for (int i = 0; i < _rows.Length; i++)
		{
			switch (_rows[i].Team)
			{
				case UnitTeamId.Player:
					summary.Player++;
					break;
				case UnitTeamId.Enemy:
					summary.Enemy++;
					break;
				case UnitTeamId.Neutral:
					summary.Neutral++;
					break;
				default:
					summary.Other++;
					break;
			}
		}

		return summary;
	}

	public static string FormatSpawn(in SpawnTelemetry _row)
	{
		return "unit=" + OrDash(_row.Unit) +
		       " side=" + OrDash(_row.Side) +
		       " team=" + _row.Team +
		       " look=" + OrDash(_row.Look) +
		       " identityEvidence=" + OrDash(_row.IdentityEvidence) +
		       " weapon=" + OrDash(_row.Weapon) +
		       " aiEnabled=" + (_row.AiEnabled ? "1" : "0") +
		       " roe=" + OrDash(_row.Roe) +
		       " rank=" + OrDash(_row.Rank) +
		       " spawnMarker=" + OrDash(_row.SpawnMarker);
	}

	public static string FormatSummary(in SpawnSessionSummary _summary)
	{
		return "Player=" + _summary.Player +
		       " Enemy=" + _summary.Enemy +
		       " Neutral=" + _summary.Neutral;
	}

	public static string FormatIndexLine(
		in SpawnTelemetry _row,
		string _callsign,
		string _iid,
		string _go,
		string _relativeFile,
		string _ai)
	{
		return OrDash(_row.Unit) +
		       "  team=" + _row.Team +
		       " look=" + OrDash(_row.Look) +
		       " callsign=" + OrDash(_callsign) +
		       " iid=" + OrDash(_iid) +
		       " go=" + OrDash(_go) +
		       " file=" + OrDash(_relativeFile) +
		       " ai=" + OrDash(_ai);
	}

	public static string AuthoritativeLook(in SpawnTelemetry _spawn, in IndexBindRow _index)
	{
		return string.IsNullOrEmpty(_spawn.Look) ? _index.Look : _spawn.Look;
	}

	public static UnitTeamId AuthoritativeTeam(in SpawnTelemetry _spawn)
	{
		return _spawn.Team;
	}

	public static bool IndexIsAuthoritativeForSpawnIdentity()
	{
		return false;
	}

	public static bool IsUnusableCallsign(string _callsign)
	{
		if (string.IsNullOrWhiteSpace(_callsign))
			return true;
		string trimmed = _callsign.Trim();
		if (trimmed == "?" || trimmed == "none")
			return true;
		string lower = trimmed.ToLowerInvariant();
		return lower == "unit(clone)" || lower == "unit";
	}

	public static string ResolveCallsign(string _callsign, string _spawnMarker)
	{
		if (!IsUnusableCallsign(_callsign))
			return UnitActionLogIdentity.SanitizeFileName(_callsign);
		if (!IsUnusableCallsign(_spawnMarker) && _spawnMarker != "none")
			return UnitActionLogIdentity.SanitizeFileName(_spawnMarker);
		return UnitActionLogIdentity.SanitizeFileName(
			string.IsNullOrWhiteSpace(_callsign) ? "Unit" : _callsign);
	}

	/// <summary><c>&lt;side&gt;/&lt;Callsign&gt;_&lt;UnitId&gt;.log</c>. Never <c>Unit(Clone)</c> when spawnMarker exists.</summary>
	public static string CanonicalRelativeFile(
		UnitTeamId _team,
		string _callsign,
		string _unitId,
		string _spawnMarker)
	{
		string folder = UnitActionLogIdentity.TeamFolder(_team);
		string callsign = ResolveCallsign(_callsign, _spawnMarker);
		string unitId = string.IsNullOrWhiteSpace(_unitId) ? "Unit" : UnitActionLogIdentity.SanitizeFileName(_unitId);
		return folder + "/" + callsign + "_" + unitId + ".log";
	}
	#endregion

	#region Private Methods
	private static string OrDash(string _value)
	{
		return string.IsNullOrEmpty(_value) ? "none" : _value;
	}
	#endregion
}
