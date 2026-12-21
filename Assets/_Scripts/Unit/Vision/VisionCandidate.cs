using System;
using UnityEngine;

/// <summary>
/// One candidate entity worth a vision check (opposing unit or shooting-range target).
/// Supplied by VisionService candidate collection; no LOS/FOV logic here.
/// </summary>
public readonly struct VisionCandidate
{
	public readonly Transform Root;
	public readonly UnitBodyHitZone[] HitZones;
	public readonly Collider LegacyCollider;
	public readonly int BodyVersion;

	public VisionCandidate(
		Transform _root,
		UnitBodyHitZone[] _hitZones,
		Collider _legacyCollider,
		int _bodyVersion = 0)
	{
		Root = _root;
		HitZones = _hitZones ?? Array.Empty<UnitBodyHitZone>();
		LegacyCollider = _legacyCollider;
		BodyVersion = _bodyVersion;
	}

	public bool HasHitZones => HitZones.Length > 0;
}
