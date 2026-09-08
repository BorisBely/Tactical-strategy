using UnityEngine;

/// <summary>
/// Snapshot of the contact used for one shot decision (DecisionId).
/// GATE must not re-query a different world than this context.
/// </summary>
public struct FireContext
{
	public string DecisionId;
	public string TargetId;
	public PerceivedIdentity Identity;
	public PerceivedRelationship Relationship;
	public bool VisibleNow;
	public bool AimPointValid;
	public bool Los;
	public bool TargetValid;
	public bool ReadyToFire;
	public bool Aimed;
	public bool PolicyAllowsUnknown;
}

/// <summary>
/// SELECT → GATE snapshot for one combat decision. GATE does not pick a new contact.
/// </summary>
public struct FireDecisionContext
{
	public string DecisionId;
	public string EngagementId;
	public string TargetId;
	public bool VisibleNow;
	public bool AimPointValid;
	public bool Los;
	public PerceivedIdentity Identity;
	public PerceivedRelationship Relationship;
	public bool ImmediateThreat;
	public Vector3 AimPoint;
	public float AimPointAge;
	public bool TargetValid;
	public bool ReadyToFire;
	public bool Aimed;
	public bool PolicyAllowsUnknown;
}

/// <summary>Contact-level GATE reject. Pose / aim / weapon still apply after None.</summary>
public enum FireContactReject
{
	None = 0,
	NoContact = 1,
	NoVisibleTarget = 2,
	NoLos = 3,
	UnknownNotAllowed = 4,
	NotAimed = 5
}

/// <summary>
/// Binding of TargetId to DecisionId. Invalidated target cannot be claimed
/// by the old DecisionId at GATE.
/// </summary>
public struct CombatContactBinding
{
	public string DecisionId;
	public string TargetId;
	public bool TargetValid;
}

/// <summary>
/// Contact consistency for GATE. Does not decide Fire; only forbids
/// NoContact when the snapshot already has a visible hostile with LOS.
/// </summary>
public static class FireContactConsistencyMath
{
	#region Public Methods
	public static FireDecisionContext ToDecisionContext(in FireContext _context)
	{
		return new FireDecisionContext
		{
			DecisionId = _context.DecisionId,
			EngagementId = string.Empty,
			TargetId = _context.TargetId,
			VisibleNow = _context.VisibleNow,
			AimPointValid = _context.AimPointValid,
			Los = _context.Los,
			Identity = _context.Identity,
			Relationship = _context.Relationship,
			ImmediateThreat = false,
			AimPoint = Vector3.zero,
			AimPointAge = 0f,
			TargetValid = _context.TargetValid,
			ReadyToFire = _context.ReadyToFire,
			Aimed = _context.Aimed,
			PolicyAllowsUnknown = _context.PolicyAllowsUnknown
		};
	}

	public static FireContactReject ClassifyPresence(in FireDecisionContext _context)
	{
		if (!_context.TargetValid || TargetSelectionResultMath.IsNone(_context.TargetId))
			return FireContactReject.NoContact;
		if (!_context.VisibleNow)
			return FireContactReject.NoVisibleTarget;
		if (!_context.Los)
			return FireContactReject.NoLos;
		return FireContactReject.None;
	}

	public static FireContactReject ClassifyPresence(in FireContext _context)
	{
		return ClassifyPresence(ToDecisionContext(in _context));
	}

	public static FireContactReject ClassifyContact(in FireDecisionContext _context)
	{
		FireContactReject presence = ClassifyPresence(in _context);
		if (presence != FireContactReject.None)
			return presence;

		bool unknown = _context.Identity == PerceivedIdentity.Unknown ||
		               _context.Relationship == PerceivedRelationship.Unknown;
		if (unknown && !_context.PolicyAllowsUnknown)
			return FireContactReject.UnknownNotAllowed;
		if (!_context.Aimed)
			return FireContactReject.NotAimed;
		return FireContactReject.None;
	}

	public static FireContactReject ClassifyContact(in FireContext _context)
	{
		return ClassifyContact(ToDecisionContext(in _context));
	}

	public static bool IsNoContactForbidden(in FireDecisionContext _context)
	{
		return _context.TargetValid &&
		       !TargetSelectionResultMath.IsNone(_context.TargetId) &&
		       _context.VisibleNow &&
		       _context.Los &&
		       _context.Identity == PerceivedIdentity.Hostile;
	}

	public static bool IsNoContactForbidden(in FireContext _context)
	{
		return IsNoContactForbidden(ToDecisionContext(in _context));
	}

	public static bool IsContactConsistent(in FireDecisionContext _context, FireContactReject _gate)
	{
		if (!IsNoContactForbidden(in _context))
			return true;
		return _gate != FireContactReject.NoContact && _gate != FireContactReject.NoVisibleTarget;
	}

	public static bool IsContactConsistent(in FireContext _context, FireContactReject _gate)
	{
		return IsContactConsistent(ToDecisionContext(in _context), _gate);
	}

	public static bool GateMayUseTarget(in CombatContactBinding _binding, string _gateDecisionId, string _claimedTarget)
	{
		if (!_binding.TargetValid)
			return false;
		if (string.IsNullOrEmpty(_binding.DecisionId) || _binding.DecisionId != _gateDecisionId)
			return false;
		if (TargetSelectionResultMath.IsNone(_binding.TargetId) || TargetSelectionResultMath.IsNone(_claimedTarget))
			return false;
		return _binding.TargetId == _claimedTarget;
	}

	public static CombatContactBinding Bind(string _decisionId, string _targetId)
	{
		bool valid = !TargetSelectionResultMath.IsNone(_targetId);
		return new CombatContactBinding
		{
			DecisionId = _decisionId,
			TargetId = valid ? _targetId : null,
			TargetValid = valid
		};
	}

	public static CombatContactBinding Invalidate(in CombatContactBinding _binding)
	{
		return new CombatContactBinding
		{
			DecisionId = _binding.DecisionId,
			TargetId = _binding.TargetId,
			TargetValid = false
		};
	}
	#endregion
}
