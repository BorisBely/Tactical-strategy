using UnityEngine;

/// <summary>IDENTITY / ROE diagnostic records. Does not change IdentifyTime or commit 0.50.</summary>
public static class UnitDiagnosticIdentity
{
	#region Public Methods
	public static string FormatIdentity(
		PerceivedIdentity _previous,
		PerceivedIdentity _current,
		float _progress,
		bool _visualEvidence,
		float _commit,
		PerceivedRelationship _relationship)
	{
		return "previous=" + _previous +
		       " current=" + _current +
		       " progress=" + UnitActionLog.F2(_progress) +
		       " visualEvidence=" + (_visualEvidence ? "1" : "0") +
		       " commit=" + UnitActionLog.F2(_commit) +
		       " relationship=" + _relationship;
	}

	public static string FormatRoe(
		UseOfForceLevel _policy,
		PerceivedIdentity _identity,
		PerceivedRelationship _relationship,
		bool _immediateThreat,
		bool _allowed,
		ForcePermissionReason _reason)
	{
		return "policy=" + _policy +
		       " identity=" + _identity +
		       " relationship=" + _relationship +
		       " immediateThreat=" + (_immediateThreat ? "1" : "0") +
		       " decision=" + (_allowed ? "allow" : "deny") +
		       " reason=" + _reason;
	}

	public static void EmitIdentity(
		Component _actor,
		PerceivedIdentity _previous,
		PerceivedIdentity _current,
		float _progress,
		bool _visualEvidence,
		PerceivedRelationship _relationship)
	{
		string payload = FormatIdentity(
			_previous,
			_current,
			_progress,
			_visualEvidence,
			IdentityKnowledgeMath.DefaultCommitThreshold,
			_relationship);
		UnitDiagnosticLog.Write(_actor, UnitActionLog.Identity, payload);
		if (_current == PerceivedIdentity.Unknown)
			UnitDiagnosticCounters.AddIdentity("UnknownObserved");
		if (_previous == PerceivedIdentity.Unknown &&
		    _current != PerceivedIdentity.Unknown)
		{
			UnitDiagnosticLog.Write(_actor, UnitActionLog.IdentityCommit, payload);
			UnitDiagnosticCounters.AddIdentity("IdentityCommits");
		}
	}

	public static void EmitRoe(
		Component _actor,
		UseOfForceLevel _policy,
		PerceivedIdentity _identity,
		PerceivedRelationship _relationship,
		bool _immediateThreat,
		in ForcePermission _permission)
	{
		string payload = FormatRoe(
			_policy,
			_identity,
			_relationship,
			_immediateThreat,
			_permission.Allowed,
			_permission.Reason);
		UnitDiagnosticLog.Write(_actor, UnitActionLog.RoeChange, payload);
		if (_permission.Allowed)
			UnitDiagnosticCounters.AddRoe("allowed");
		else
			UnitDiagnosticCounters.AddRoe("denied");
		if (_permission.Reason == ForcePermissionReason.UnknownNotAllowed)
			UnitDiagnosticCounters.AddRoe("UnknownNotAllowed");
		if (_permission.Reason == ForcePermissionReason.NoContact)
			UnitDiagnosticCounters.AddRoe("NoContact");
	}
	#endregion
}
