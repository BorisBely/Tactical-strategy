using UnityEngine;

/// <summary>
/// #15B.0 unit-side read-only carrier of RankBehaviourProfile.
/// Applying it does not move, aim, fire, change Readiness/RoE/WeaponTacticalProfile, or modify Zone.
/// </summary>
[DisallowMultipleComponent]
public sealed class UnitRankBehaviourProfile : MonoBehaviour
{
	#region Private Fields
	private RankBehaviourProfile m_Profile = RankBehaviourProfiles.Neutral();
	private RankBehaviourKind m_BoundKind = RankBehaviourKind.Neutral;
	private bool m_HasProfile;
	private string m_RankName = "none";
	#endregion

	#region Public Properties
	public bool HasProfile => m_HasProfile;

	public RankBehaviourProfile Profile => m_Profile;

	public string RankName => m_RankName;

	public RankBehaviourProfile GetBehaviourProfile() => m_Profile;
	#endregion

	#region Public Methods
	public bool SyncFromStats(UnitCombatStats _stats)
	{
		UnitCombatRankDefinition rank = _stats != null ? _stats.RankPreset : null;
		RankBehaviourProfile profile = RankBehaviourProfiles.FromRank(rank);
		string rankName = rank != null
			? (string.IsNullOrEmpty(rank.DisplayName) ? rank.name : rank.DisplayName)
			: "none";
		if (m_HasProfile && m_BoundKind == profile.Kind && m_RankName == rankName)
			return false;
		Apply(profile, rankName);
		m_BoundKind = profile.Kind;
		return true;
	}

	public void Apply(RankBehaviourProfile _profile, string _rankName = "none")
	{
		m_Profile = _profile;
		m_HasProfile = true;
		m_BoundKind = _profile.Kind;
		m_RankName = string.IsNullOrEmpty(_rankName) ? "none" : _rankName;
		UnitDiagnosticCounters.AddPosition("RankBehaviourProfileLoaded");
		UnitDiagnosticCounters.NoteRankBehaviour(1, 1);
		RankBehaviourEvaluation evaluation = RankBehaviourEvaluator.Evaluate(in _profile);
		string payload =
			"unit=" + UnitActionLog.Slot(this) +
			" rank=" + m_RankName +
			" profile=" + _profile.Kind +
			" applied=" + (_profile.IsValid ? "1" : "0") +
			" competence=" + UnitActionLog.F2(evaluation.CompetenceScore);
		UnitDiagnosticLog.Write(this, UnitActionLog.RankBehaviour, payload);
	}
	#endregion
}
