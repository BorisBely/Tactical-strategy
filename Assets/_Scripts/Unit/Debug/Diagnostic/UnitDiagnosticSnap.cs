using System.Text;

/// <summary>
/// SNAP weapon / last-shot split. LastShotAttemptResult is never treated as WeaponPresence.
/// </summary>
public static class UnitDiagnosticSnap
{
	#region Public Methods
	public static void ClassifyWeapon(
		bool _present,
		bool _reload,
		bool _misfire,
		bool _hasAmmo,
		out bool _ready,
		out string _reason)
	{
		if (!_present)
		{
			_ready = false;
			_reason = "NoWeapon";
			return;
		}

		if (_reload)
		{
			_ready = false;
			_reason = "Reload";
			return;
		}

		if (_misfire)
		{
			_ready = false;
			_reason = "Misfire";
			return;
		}

		if (!_hasAmmo)
		{
			_ready = false;
			_reason = "NoAmmo";
			return;
		}

		_ready = true;
		_reason = "Ready";
	}

	public static string FormatWeapon(
		bool _present,
		bool _ready,
		int _ammo,
		bool _reload,
		bool _misfire,
		string _readyReason)
	{
		return "WEAPON" +
		       " present=" + (_present ? "1" : "0") +
		       " ready=" + (_ready ? "1" : "0") +
		       " ammo=" + _ammo +
		       " reload=" + (_reload ? "1" : "0") +
		       " misfire=" + (_misfire ? "1" : "0") +
		       " reason=" + (_readyReason ?? string.Empty);
	}

	public static string FormatLastShot(bool _attempted, string _gate, float _time)
	{
		if (!_attempted)
			return "LAST_SHOT attempted=0 gate=none time=-";
		return "LAST_SHOT attempted=1 gate=" + (_gate ?? "none") +
		       " time=" + UnitActionLog.F3(_time);
	}

	public static string Combine(string _weaponLine, string _lastShotLine)
	{
		var builder = new StringBuilder(192);
		builder.Append(_weaponLine);
		builder.Append(' ');
		builder.Append(_lastShotLine);
		return builder.ToString();
	}

	public static bool ReportsNoWeaponAsGate(string _snapPayload)
	{
		if (string.IsNullOrEmpty(_snapPayload))
			return false;
		if (_snapPayload.IndexOf("WEAPON present=1", System.StringComparison.Ordinal) >= 0 &&
		    _snapPayload.IndexOf("gate=NoWeapon", System.StringComparison.Ordinal) >= 0)
			return true;
		return false;
	}
	#endregion
}
