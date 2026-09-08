using UnityEngine;

/// <summary>
/// #15A.0 unit-side read-only carrier of the resolved WeaponTacticalProfile.
/// Pass-through contract only: applying it does not move, aim, fire, change Readiness/RoE,
/// or modify Zone. Downstream consumers (#15A.1+) read; nothing writes at runtime.
/// </summary>
[DisallowMultipleComponent]
public sealed class UnitWeaponTacticalProfile : MonoBehaviour
{
	#region Private Fields
	private WeaponTacticalProfile m_Profile = WeaponTacticalProfiles.Neutral();
	private bool m_HasProfile;
	private bool m_BoundFromWeapon;
	private string m_WeaponName = "none";
	#endregion

	#region Public Properties
	public bool HasProfile => m_HasProfile;

	public WeaponTacticalProfile Profile => m_Profile;

	public string WeaponName => m_WeaponName;

	public WeaponTacticalProfile GetTacticalProfile() => m_Profile;
	#endregion

	#region Public Methods
	/// <summary>
	/// #15A.2 bind current runtime weapon through <see cref="WeaponTacticalProfiles.FromWeapon"/>.
	/// Missing weapon → Neutral. Armed Neutral is counted as fallback (should be 0 in production).
	/// </summary>
	public bool SyncFromWeapon(WeaponDefinition _weapon)
	{
		if (_weapon == null)
		{
			if (m_HasProfile && !m_BoundFromWeapon)
				return false;
			if (m_HasProfile && m_BoundFromWeapon && m_Profile.Role == WeaponTacticalRole.Neutral &&
			    m_WeaponName == "none")
				return false;
			Apply(WeaponTacticalProfiles.Neutral(), "none");
			m_BoundFromWeapon = true;
			return true;
		}

		WeaponTacticalProfile profile = WeaponTacticalRuntimeBinding.GetTacticalProfile(_weapon);
		string weaponName = WeaponTacticalRuntimeBinding.WeaponName(_weapon);
		if (m_HasProfile && m_BoundFromWeapon && m_WeaponName == weaponName && m_Profile.Role == profile.Role)
			return false;
		Apply(profile, weaponName);
		m_BoundFromWeapon = true;
		UnitDiagnosticCounters.NoteWeaponPreferenceBinding(true, profile.Role);
		return true;
	}

	public void Apply(WeaponTacticalProfile _profile, string _weaponName = "none")
	{
		m_BoundFromWeapon = false;
		m_Profile = _profile;
		m_HasProfile = true;
		m_WeaponName = string.IsNullOrEmpty(_weaponName) ? "none" : _weaponName;
		UnitDiagnosticCounters.AddThreat("profileLoaded");
		UnitDiagnosticCounters.AddPosition("WeaponTacticalProfileLoaded");
		if (UnitActionLog.Enabled || UnitDiagnosticLog.IsCapturing)
		{
			string payload =
				"unit=" + UnitActionLog.Slot(this) +
				" weapon=" + m_WeaponName +
				" role=" + _profile.Role +
				" preferredDistance=" + _profile.PreferredDistance +
				" tolerance=" + UnitActionLog.F2(_profile.PreferredDistanceTolerance) +
				" sector=" + _profile.PreferredSectorWidth +
				" losStability=" + UnitActionLog.F2(_profile.PreferredLOSStability) +
				" cqb=" + UnitActionLog.F2(_profile.CQBSuitability) +
				" open=" + UnitActionLog.F2(_profile.OpenAreaSuitability) +
				" stability=" + UnitActionLog.F2(_profile.PositionStabilityPreference) +
				" exposure=" + UnitActionLog.F2(_profile.ExposureTolerance) +
				" strength=" + UnitActionLog.F2(_profile.PreferenceStrength);
			UnitActionLog.Write(this, UnitActionLog.WeaponTacticalProfile, payload);
			UnitActionLog.Timeline(
				UnitActionLog.WeaponTacticalProfile,
				"actor=" + UnitActionLog.Slot(this) + " " + payload);
		}
	}
	#endregion
}
