using System.Collections.Generic;
using UnityEngine;

/// <summary>LoF SphereCast outcome. Observed/AimPoint/Fire stay separate; this is the fire-ray check only.</summary>
public enum LineOfFireResult
{
	None = 0,
	Clear = 1,
	Suppressed = 2
}

/// <summary>Who occupied the fire ray. Independent from whether SELECT currently Clears.</summary>
public enum LineOfFireBlockerClass
{
	None = 0,
	Friendly = 1,
	Neutral = 2,
	Hostile = 3,
	WorldGeometry = 4,
	Self = 5,
	Invalid = 6,
	Unknown = 7
}

/// <summary>
/// Play split of TARGET_CLEAR reason=LoFSuppressed.
/// TransientBlocker is additional: first suppressed tick. RealBlocker still counts the ally/neutral.
/// </summary>
public enum LineOfFireClearClass
{
	None = 0,
	RealBlocker = 1,
	SelfCollider = 2,
	WorldGeometry = 3,
	SampleSceneGeometry = 4,
	MaskError = 5,
	BlockerInvalid = 6,
	TransientBlocker = 7,
	Unknown = 8
}

/// <summary>Target-selection LoF vs weapon GATE. Defaults match current TargetSelector.</summary>
public struct LineOfFirePolicy
{
	public bool IgnoreSelf;
	public bool TargetHitClears;
	public bool RequireBodyHitZone;
	public bool SuppressFriendly;
	public bool SuppressNeutral;
	public bool RequireVisionOnBlocker;

	public static LineOfFirePolicy TargetSelection => new LineOfFirePolicy
	{
		IgnoreSelf = true,
		TargetHitClears = true,
		RequireBodyHitZone = true,
		SuppressFriendly = true,
		SuppressNeutral = true,
		RequireVisionOnBlocker = false
	};
}

/// <summary>One SphereCast evaluation. Does not decide Keep/Switch/Clear.</summary>
public struct LineOfFireCheck
{
	public LineOfFireResult Result;
	public string Reason;
	public Vector3 ShooterPosition;
	public Vector3 BarrelPosition;
	public Vector3 TargetPosition;
	public Vector3 AimPoint;
	public Vector3 FireDirection;
	public float FireDistance;
	public bool BlockerPresent;
	public Transform BlockerEntity;
	public string BlockerId;
	public UnitTeamId BlockerTeam;
	public PerceivedRelationship BlockerRelationship;
	public float BlockerDistance;
	public string BlockerCollider;
	public int BlockerLayer;
	public string BlockerLayerName;
	public bool TargetBehindBlocker;
	public float BlockerThickness;
	public bool SelfHitCandidate;
	public bool SelfHitIgnored;
	public bool IgnoredWorldHit;
	public LineOfFireBlockerClass BlockerClass;
	public LineOfFireClearClass ClearClass;
	public int LayerMaskValue;
	public bool UsedConfiguredMask;
	public int HitCount;
}

/// <summary>Duration of the current Clear/Suppressed spell. No hysteresis — measurement only.</summary>
public struct LineOfFireStateSnapshot
{
	public LineOfFireResult State;
	public float FirstSuppressedAt;
	public float LastClearAt;
	public int ConsecutiveSuppressedTicks;
	public float LofSuppressedDuration;
	public bool Changed;
}

/// <summary>D-15 LoF query. Explicit LayerMask. Own body/weapon ignored. Does not retune SELECT retention.</summary>
public static class LineOfFireQuery
{
	#region Constants
	public const float DefaultSafetyRadius = 0.35f;
	public const float MinFireDistance = 0.05f;
	#endregion

	#region Public Methods
	public static LineOfFireCheck Evaluate(
		Transform _shooterRoot,
		UnitTeamId _shooterTeam,
		Transform _targetRoot,
		Vector3 _origin,
		Vector3 _aimPoint,
		float _radius,
		LayerMask _layerMask,
		QueryTriggerInteraction _triggerInteraction,
		RaycastHit[] _hits,
		HashSet<Transform> _seenRoots,
		LineOfFirePolicy _policy)
	{
		var check = new LineOfFireCheck
		{
			Result = LineOfFireResult.Clear,
			Reason = "NoBlocker",
			ShooterPosition = _shooterRoot != null ? _shooterRoot.position : _origin,
			BarrelPosition = _origin,
			TargetPosition = _targetRoot != null ? _targetRoot.position : _aimPoint,
			AimPoint = _aimPoint,
			LayerMaskValue = _layerMask.value,
			UsedConfiguredMask = true,
			BlockerTeam = (UnitTeamId)(-1),
			BlockerRelationship = PerceivedRelationship.Unknown,
			BlockerClass = LineOfFireBlockerClass.None,
			ClearClass = LineOfFireClearClass.None,
			BlockerId = "none",
			BlockerCollider = "none",
			BlockerLayerName = "none"
		};

		Vector3 delta = _aimPoint - _origin;
		float dist = delta.magnitude;
		check.FireDistance = dist;
		if (dist < MinFireDistance)
		{
			check.Reason = "TooClose";
			check.FireDirection = Vector3.zero;
			return check;
		}

		Vector3 dir = delta / dist;
		check.FireDirection = dir;

		if (_layerMask.value == 0 || _hits == null || _hits.Length == 0)
		{
			check.Reason = "MaskZero";
			return check;
		}

		float radius = _radius > 0.01f ? _radius : DefaultSafetyRadius;
		int hitCount = Physics.SphereCastNonAlloc(
			_origin,
			radius,
			dir,
			_hits,
			dist,
			_layerMask,
			_triggerInteraction);
		check.HitCount = hitCount;
		SortByDistance(_hits, hitCount);
		if (_seenRoots != null)
			_seenRoots.Clear();

		bool targetHit = false;
		float targetHitDistance = float.MaxValue;

		for (int h = 0; h < hitCount; h++)
		{
			RaycastHit hit = _hits[h];
			Collider hc = hit.collider;
			if (hc == null)
				continue;

			Transform hitTransform = hc.transform;
			bool isSelf = _policy.IgnoreSelf &&
			              _shooterRoot != null &&
			              (hitTransform == _shooterRoot || hitTransform.IsChildOf(_shooterRoot));
			if (isSelf)
			{
				check.SelfHitCandidate = true;
				check.SelfHitIgnored = true;
				continue;
			}

			if (!_policy.IgnoreSelf &&
			    _shooterRoot != null &&
			    (hitTransform == _shooterRoot || hitTransform.IsChildOf(_shooterRoot)))
			{
				FillBlocker(
					ref check,
					hc,
					hit,
					_shooterRoot,
					_shooterTeam,
					_shooterTeam,
					LineOfFireBlockerClass.Self,
					"SelfCollider");
				check.Result = LineOfFireResult.Suppressed;
				check.ClearClass = LineOfFireClearClass.SelfCollider;
				return check;
			}

			bool isTarget = _targetRoot != null &&
			                (hitTransform == _targetRoot || hitTransform.IsChildOf(_targetRoot));
			if (isTarget)
			{
				targetHit = true;
				if (hit.distance < targetHitDistance)
					targetHitDistance = hit.distance;
				if (_policy.TargetHitClears)
				{
					check.Reason = "TargetFirst";
					check.TargetBehindBlocker = false;
					return check;
				}

				continue;
			}

			bool hasZone = hc.GetComponent<UnitBodyHitZone>() != null ||
			               hc.GetComponentInParent<UnitBodyHitZone>() != null;
			if (_policy.RequireBodyHitZone && !hasZone)
			{
				check.IgnoredWorldHit = true;
				continue;
			}

			if (_policy.RequireVisionOnBlocker && hitTransform.GetComponentInParent<UnitVision>() == null)
				continue;

			UnitTeam hitTeam = hc.GetComponentInParent<UnitTeam>();
			if (hitTeam == null)
			{
				check.IgnoredWorldHit = true;
				continue;
			}

			if (_seenRoots != null && !_seenRoots.Add(hitTeam.transform))
				continue;

			bool friendly = hitTeam.Team == _shooterTeam;
			bool neutral = hitTeam.Team == UnitTeamId.Neutral;
			bool suppress = (friendly && _policy.SuppressFriendly) ||
			                (neutral && _policy.SuppressNeutral);
			if (!suppress)
				continue;

			LineOfFireBlockerClass blockerClass = friendly
				? LineOfFireBlockerClass.Friendly
				: LineOfFireBlockerClass.Neutral;
			FillBlocker(
				ref check,
				hc,
				hit,
				hitTeam.transform,
				_shooterTeam,
				hitTeam.Team,
				blockerClass,
				friendly ? "Friendly" : "Neutral");
			check.TargetBehindBlocker = !targetHit || targetHitDistance > hit.distance;
			check.BlockerThickness = ProjectedThickness(hc, dir);
			check.Result = LineOfFireResult.Suppressed;
			check.ClearClass = LineOfFireClearClass.RealBlocker;
			return check;
		}

		check.Reason = check.IgnoredWorldHit ? "WorldIgnored" : "NoBlocker";
		return check;
	}

	public static LineOfFireClearClass ClassifyClear(in LineOfFireCheck _check, int _consecutiveSuppressedTicks)
	{
		if (_check.Result != LineOfFireResult.Suppressed)
			return LineOfFireClearClass.None;
		switch (_check.BlockerClass)
		{
			case LineOfFireBlockerClass.Self:
				return LineOfFireClearClass.SelfCollider;
			case LineOfFireBlockerClass.WorldGeometry:
				return IsSampleScene(_check.BlockerEntity)
					? LineOfFireClearClass.SampleSceneGeometry
					: LineOfFireClearClass.WorldGeometry;
			case LineOfFireBlockerClass.Friendly:
			case LineOfFireBlockerClass.Neutral:
				return _consecutiveSuppressedTicks <= 1
					? LineOfFireClearClass.TransientBlocker
					: LineOfFireClearClass.RealBlocker;
			case LineOfFireBlockerClass.Invalid:
			case LineOfFireBlockerClass.None:
				if (_check.LayerMaskValue == 0)
					return LineOfFireClearClass.MaskError;
				return LineOfFireClearClass.BlockerInvalid;
			default:
				return LineOfFireClearClass.Unknown;
		}
	}

	public static PerceivedRelationship WorldRelationship(UnitTeamId _shooter, UnitTeamId _blocker)
	{
		if ((int)_blocker < 0)
			return PerceivedRelationship.Unknown;
		if (_blocker == UnitTeamId.Neutral)
			return PerceivedRelationship.Neutral;
		if (_blocker == _shooter)
			return PerceivedRelationship.Friendly;
		if (UnitTeam.AreHostile(_shooter, _blocker))
			return PerceivedRelationship.Hostile;
		return PerceivedRelationship.Unknown;
	}

	public static string BlockerClassKey(LineOfFireBlockerClass _class)
	{
		return _class.ToString();
	}

	public static string ClearClassKey(LineOfFireClearClass _class)
	{
		return _class.ToString();
	}
	#endregion

	#region Private Methods
	private static void FillBlocker(
		ref LineOfFireCheck _check,
		Collider _collider,
		RaycastHit _hit,
		Transform _entity,
		UnitTeamId _shooterTeam,
		UnitTeamId _blockerTeam,
		LineOfFireBlockerClass _class,
		string _reason)
	{
		_check.BlockerPresent = true;
		_check.BlockerEntity = _entity;
		_check.BlockerId = _entity != null ? _entity.GetEntityId().ToString() : "none";
		_check.BlockerTeam = _blockerTeam;
		_check.BlockerRelationship = WorldRelationship(_shooterTeam, _blockerTeam);
		_check.BlockerDistance = _hit.distance;
		_check.BlockerCollider = _collider != null ? _collider.name : "none";
		_check.BlockerLayer = _collider != null ? _collider.gameObject.layer : -1;
		_check.BlockerLayerName = _check.BlockerLayer >= 0
			? LayerMask.LayerToName(_check.BlockerLayer)
			: "none";
		_check.BlockerClass = _class;
		_check.Reason = _reason;
	}

	private static float ProjectedThickness(Collider _collider, Vector3 _dir)
	{
		if (_collider == null)
			return 0f;
		Bounds bounds = _collider.bounds;
		Vector3 size = bounds.size;
		return Mathf.Abs(_dir.x) * size.x + Mathf.Abs(_dir.y) * size.y + Mathf.Abs(_dir.z) * size.z;
	}

	private static bool IsSampleScene(Transform _transform)
	{
		if (_transform == null)
			return false;
		string scene = _transform.gameObject.scene.name;
		return scene == "SampleScene";
	}

	private static void SortByDistance(RaycastHit[] _hits, int _count)
	{
		if (_hits == null || _count <= 1)
			return;
		for (int i = 1; i < _count; i++)
		{
			RaycastHit key = _hits[i];
			int j = i - 1;
			while (j >= 0 && _hits[j].distance > key.distance)
			{
				_hits[j + 1] = _hits[j];
				j--;
			}

			_hits[j + 1] = key;
		}
	}
	#endregion
}

/// <summary>Per-unit Clear/Suppressed spell. Does not delay TARGET_CLEAR.</summary>
public sealed class LineOfFireStateTracker
{
	#region Private Fields
	private LineOfFireResult m_State = LineOfFireResult.None;
	private float m_FirstSuppressedAt = -1f;
	private float m_LastClearAt = -1f;
	private int m_ConsecutiveSuppressedTicks;
	#endregion

	#region Public Methods
	public void Reset()
	{
		m_State = LineOfFireResult.None;
		m_FirstSuppressedAt = -1f;
		m_LastClearAt = -1f;
		m_ConsecutiveSuppressedTicks = 0;
	}

	public LineOfFireStateSnapshot Note(LineOfFireResult _result, float _now)
	{
		if (_result == LineOfFireResult.None)
			_result = LineOfFireResult.Clear;

		bool changed = m_State != _result;
		if (_result == LineOfFireResult.Suppressed)
		{
			if (m_State != LineOfFireResult.Suppressed)
			{
				m_FirstSuppressedAt = _now;
				m_ConsecutiveSuppressedTicks = 1;
			}
			else
				m_ConsecutiveSuppressedTicks++;
		}
		else
		{
			if (m_State == LineOfFireResult.Suppressed || m_LastClearAt < 0f)
				m_LastClearAt = _now;
			m_ConsecutiveSuppressedTicks = 0;
		}

		m_State = _result;
		float duration = m_State == LineOfFireResult.Suppressed && m_FirstSuppressedAt >= 0f
			? Mathf.Max(0f, _now - m_FirstSuppressedAt)
			: 0f;
		return new LineOfFireStateSnapshot
		{
			State = m_State,
			FirstSuppressedAt = m_FirstSuppressedAt,
			LastClearAt = m_LastClearAt,
			ConsecutiveSuppressedTicks = m_ConsecutiveSuppressedTicks,
			LofSuppressedDuration = duration,
			Changed = changed
		};
	}
	#endregion
}
