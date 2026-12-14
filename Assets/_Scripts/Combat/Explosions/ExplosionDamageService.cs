using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Единая точка расчёта урона взрыва: fragment-цепочка по видимым зонам и blast-доза.
/// Один overlap на взрыв, до двух fragment-лучей и одного blast-LOS на цель.
/// </summary>
public static class ExplosionDamageService
{
	#region Constants
	private const int c_InitialOverlapCapacity = 256;
	private const int c_MaxOverlapCapacity = 2048;
	private const int c_InitialRayCapacity = 32;
	private const int c_MaxRayCapacity = 128;
	private const int c_ZoneCapacity = 16;
	private const float c_MinLosDistance = 0.05f;
	private const float c_FragmentChainExtensionMeters = 3f;
	private const float c_CloseBlastIgnoreLosMeters = 0.75f;
	private const float c_BlastLosIgnoreStartMeters = 0.12f;
	private const int c_ReceiverCacheLimit = 1024;
	#endregion

	#region Private Types
	private struct TargetRecord
	{
		public IExplosionDamageReceiver Receiver;
		public Vector3 ClosestPoint;
		public Collider ClosestCollider;
		public float DistanceSqr;
		public bool HasClosestPoint;

		public bool HasBodyZone1;
		public Vector3 BodyPoint1;
		public Collider BodyCollider1;
		public float BodyDistanceSqr1;

		public bool HasBodyZone2;
		public Vector3 BodyPoint2;
		public Collider BodyCollider2;
		public float BodyDistanceSqr2;
	}

	private sealed class ExplosionQueryContext
	{
		public Collider[] Overlap = new Collider[c_InitialOverlapCapacity];
		public RaycastHit[] RayHits = new RaycastHit[c_InitialRayCapacity];
		public Dictionary<IExplosionDamageReceiver, TargetRecord> Records =
			new Dictionary<IExplosionDamageReceiver, TargetRecord>(32);
		public List<TargetRecord> Targets = new List<TargetRecord>(64);
		public ExplosionZoneHit[] Zones = new ExplosionZoneHit[c_ZoneCapacity];
		public int ZoneCount;
		public RaycastHit[] PointRayHits = new RaycastHit[32];
		public bool InUse;
	}
	#endregion

	#region Private Fields
	private static readonly List<ExplosionQueryContext> s_Contexts = new List<ExplosionQueryContext>(2);
	private static readonly Dictionary<Collider, IExplosionDamageReceiver> s_ReceiverCache =
		new Dictionary<Collider, IExplosionDamageReceiver>(256);
	private static readonly Dictionary<Collider, UnitBodyHitZone> s_BodyZoneCache =
		new Dictionary<Collider, UnitBodyHitZone>(256);
	private static readonly Comparison<TargetRecord> s_TargetComparison = CompareTargets;
	private static bool s_OverlapOverflowWarned;
	private static bool s_RayOverflowWarned;
	#endregion

	#region Public Methods
	/// <summary>Наносит урон всем целям в радиусе. Возвращает число поражённых целей.</summary>
	public static int Apply(Vector3 _center, ExplosionProfile _profile, GameObject _instigator)
	{
		if (_profile == null)
			return 0;

		using (InfantryProfilerMarkers.ExplosionDamage.Auto())
		{
			return ApplyInternal(_center, _profile, _instigator);
		}
	}

	private static int ApplyInternal(Vector3 _center, ExplosionProfile _profile, GameObject _instigator)
	{
		long batchId = DamageBatchIds.Next();
		ExplosionQueryContext context = RentContext();
		try
		{
			CollectTargets(context, _center, _profile);
			context.Targets.Clear();
			foreach (TargetRecord record in context.Records.Values)
				context.Targets.Add(record);
			context.Targets.Sort(s_TargetComparison);

			int applied = 0;
			int limit = _profile.MaxTargets;
			for (int i = 0; i < context.Targets.Count && applied < limit; i++)
			{
				TargetRecord record = context.Targets[i];
				if (!record.Receiver.IsExplosionTargetAlive)
					continue;

				if (TryApplyToTarget(context, record, _center, _profile, _instigator, batchId))
					applied++;
			}

			for (int i = 0; i < context.Targets.Count; i++)
				TrySuppress(context.Targets[i].Receiver, _center, _profile);

			CombatEventHub.Publish(CombatEvent.Explosion(
				_instigator != null ? _instigator.transform : null,
				_center));

			return applied;
		}
		finally
		{
			ReturnContext(context);
		}
	}

	/// <summary>
	/// NonAlloc early-out проверка для AI: есть ли свои/нейтралы/сам стрелок в радиусе.
	/// Переполнение буфера трактуется как запрет взрыва.
	/// </summary>
	public static bool WouldHitFriendlyNonAlloc(
		Vector3 _center,
		float _radius,
		GameObject _shooter,
		Collider[] _buffer,
		out bool _incomplete)
	{
		_incomplete = false;
		if (_shooter == null || _buffer == null || _buffer.Length == 0)
			return false;

		UnitTeam shooterTeam = UnitTeam.Resolve(_shooter.transform);
		if (shooterTeam == null)
			return false;

		int hitCount = Physics.OverlapSphereNonAlloc(
			_center,
			Mathf.Max(0.01f, _radius),
			_buffer,
			~0,
			QueryTriggerInteraction.Ignore);

		if (hitCount >= _buffer.Length)
		{
			_incomplete = true;
			return true;
		}

		for (int i = 0; i < hitCount; i++)
		{
			Collider collider = _buffer[i];
			if (collider == null || collider.isTrigger)
				continue;

			IExplosionDamageReceiver receiver = ResolveReceiver(collider);
			if (receiver == null || !receiver.IsExplosionTargetAlive)
				continue;

			UnitTeam targetTeam = UnitTeam.Resolve(receiver.ExplosionTargetTransform);
			if (targetTeam == null)
				continue;
			if (!UnitTeam.AreHostile(shooterTeam.Team, targetTeam.Team))
				return true;
		}

		return false;
	}

	/// <summary>
	/// True, если в радиусе взрыва есть живые свои или нейтралы.
	/// Нужен автоогню AI, чтобы не накрывать своих; ручные приказы не фильтруются.
	/// </summary>
	public static bool WouldHitFriendly(Vector3 _center, ExplosionProfile _profile, GameObject _shooter)
	{
		if (_profile == null || _shooter == null)
			return false;

		UnitTeam shooterTeam = UnitTeam.Resolve(_shooter.transform);
		if (shooterTeam == null)
			return false;

		ExplosionQueryContext context = RentContext();
		try
		{
			CollectTargets(context, _center, _profile);
			foreach (TargetRecord record in context.Records.Values)
			{
				UnitTeam targetTeam = UnitTeam.Resolve(record.Receiver.ExplosionTargetTransform);
				if (targetTeam == null)
					continue;
				if (!UnitTeam.AreHostile(shooterTeam.Team, targetTeam.Team))
					return true;
			}

			return false;
		}
		finally
		{
			ReturnContext(context);
		}
	}
	#endregion

	#region Collect
	private static void CollectTargets(
		ExplosionQueryContext _context,
		Vector3 _center,
		ExplosionProfile _profile)
	{
		_context.Records.Clear();
		int hitCount = OverlapNonAlloc(
			_center,
			_profile.MaxRadiusMeters,
			_profile.TargetLayers,
			ref _context.Overlap);

		for (int i = 0; i < hitCount; i++)
		{
			Collider collider = _context.Overlap[i];
			if (collider == null || collider.isTrigger)
				continue;

			IExplosionDamageReceiver receiver = ResolveReceiver(collider);
			if (receiver == null || !receiver.IsExplosionTargetAlive)
				continue;

			Vector3 point = collider.ClosestPoint(_center);
			float distanceSqr = (point - _center).sqrMagnitude;
			UnitBodyHitZone zone = ResolveBodyZone(collider);

			if (!_context.Records.TryGetValue(receiver, out TargetRecord record))
			{
				record = new TargetRecord
				{
					Receiver = receiver
				};
			}

			if (!record.HasClosestPoint || distanceSqr < record.DistanceSqr)
			{
				record.HasClosestPoint = true;
				record.ClosestPoint = point;
				record.ClosestCollider = collider;
				record.DistanceSqr = distanceSqr;
			}

			if (zone != null)
				AddBodyZoneCandidate(_center, collider, point, distanceSqr, ref record);

			_context.Records[receiver] = record;
		}
	}

	private static void AddBodyZoneCandidate(
		Vector3 _center,
		Collider _collider,
		Vector3 _point,
		float _distanceSqr,
		ref TargetRecord _record)
	{
		if (!_record.HasBodyZone1 || _distanceSqr < _record.BodyDistanceSqr1)
		{
			if (_record.HasBodyZone1)
			{
				_record.HasBodyZone2 = true;
				_record.BodyPoint2 = _record.BodyPoint1;
				_record.BodyCollider2 = _record.BodyCollider1;
			}

			_record.HasBodyZone1 = true;
			_record.BodyPoint1 = _point;
			_record.BodyCollider1 = _collider;
			_record.BodyDistanceSqr1 = _distanceSqr;
			return;
		}

		if (!_record.HasBodyZone2)
		{
			_record.HasBodyZone2 = true;
			_record.BodyPoint2 = _point;
			_record.BodyCollider2 = _collider;
			_record.BodyDistanceSqr2 = _distanceSqr;
		}
	}

	private static int OverlapNonAlloc(
		Vector3 _center,
		float _radius,
		LayerMask _mask,
		ref Collider[] _buffer)
	{
		float radius = Mathf.Max(0.01f, _radius);
		while (true)
		{
			int count = Physics.OverlapSphereNonAlloc(
				_center,
				radius,
				_buffer,
				_mask,
				QueryTriggerInteraction.Ignore);
			if (count < _buffer.Length)
				return count;
			if (_buffer.Length >= c_MaxOverlapCapacity)
			{
				if (!s_OverlapOverflowWarned)
				{
					s_OverlapOverflowWarned = true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
					Debug.LogWarning(
						$"[Взрыв] Overlap-буфер заполнен ({_buffer.Length}); часть целей не обработана.");
#endif
				}

				return count;
			}

			int newSize = Mathf.Min(c_MaxOverlapCapacity, _buffer.Length * 2);
			var grown = new Collider[newSize];
			Array.Copy(_buffer, grown, _buffer.Length);
			_buffer = grown;
		}
	}

	private static int RaycastNonAlloc(
		Vector3 _origin,
		Vector3 _direction,
		float _distance,
		LayerMask _mask,
		ref RaycastHit[] _buffer)
	{
		while (true)
		{
			int count = Physics.RaycastNonAlloc(
				_origin,
				_direction,
				_buffer,
				_distance,
				_mask,
				QueryTriggerInteraction.Ignore);
			if (count < _buffer.Length)
				return count;
			if (_buffer.Length >= c_MaxRayCapacity)
			{
				if (!s_RayOverflowWarned)
				{
					s_RayOverflowWarned = true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
					Debug.LogWarning(
						$"[Взрыв] Raycast-буфер заполнен ({_buffer.Length}); цепочка зон может быть неполной.");
#endif
				}

				return count;
			}

			int newSize = Mathf.Min(c_MaxRayCapacity, _buffer.Length * 2);
			var grown = new RaycastHit[newSize];
			Array.Copy(_buffer, grown, _buffer.Length);
			_buffer = grown;
		}
	}
	#endregion

	#region Apply Target
	private static bool TryApplyToTarget(
		ExplosionQueryContext _context,
		TargetRecord _record,
		Vector3 _center,
		ExplosionProfile _profile,
		GameObject _instigator,
		long _batchId)
	{
		DamageableTarget damageableTarget = _record.Receiver as DamageableTarget;
		bool isUnit = damageableTarget != null && damageableTarget.HasUnitHealth;

		float blastDamage = 0f;
		float blastDose = 0f;
		bool blastLineOfSight = false;
		BlastHeightZone blastHeight = BlastHeightZone.Chest;
		if (_profile.BlastEnabled && _record.HasClosestPoint)
		{
			float blastDistance = Mathf.Sqrt(_record.DistanceSqr);
			float rawBlast = _profile.EvaluateBlastDamage(blastDistance);
			if (rawBlast > 0f)
			{
				Vector3 anchor = damageableTarget != null
					? damageableTarget.GetExplosionAnchorWorld()
					: _record.ClosestPoint;
				// Вплотную (граната под ногами) взрывная волна не должна блокироваться
				// рельефом/собственными коллайдерами: на таком расстоянии стены уже не экранируют.
				blastLineOfSight = blastDistance <= c_CloseBlastIgnoreLosMeters ||
				                   HasWorldLineOfSight(_context, _center, anchor, _record.Receiver, _profile);
				if (blastLineOfSight)
					blastDamage = rawBlast;
			}

			blastDose = _profile.BlastDamageAtCenter > 0f
				? blastDamage / _profile.BlastDamageAtCenter
				: 0f;
			if (damageableTarget != null)
				blastHeight = damageableTarget.ClassifyBlastHeight(_center);
		}

		_context.ZoneCount = 0;
		bool fragmentHit = false;
		Vector3 fragmentPoint = _record.ClosestPoint;
		Collider fragmentCollider = _record.ClosestCollider;
		if (_profile.RadiusMeters > 0f && _profile.DamageAtCenter > 0f)
		{
			Vector3 primaryPoint = _record.HasBodyZone1 ? _record.BodyPoint1 : _record.ClosestPoint;
			Collider primaryCollider = _record.HasBodyZone1 ? _record.BodyCollider1 : _record.ClosestCollider;
			if ((primaryPoint - _center).sqrMagnitude <= c_MinLosDistance * c_MinLosDistance)
			{
				fragmentHit = TryBuildPointBlankFragmentChain(
					_context,
					_center,
					primaryPoint,
					primaryCollider,
					_profile,
					out fragmentPoint,
					out fragmentCollider);
			}
			else
			{
				fragmentHit = TryBuildFragmentChain(
					_context,
					_center,
					primaryPoint,
					primaryCollider,
					_record.Receiver,
					_profile,
					out fragmentPoint,
					out fragmentCollider);
			}

			if (!fragmentHit && _record.HasBodyZone2)
			{
				_context.ZoneCount = 0;
				fragmentHit = TryBuildFragmentChain(
					_context,
					_center,
					_record.BodyPoint2,
					_record.BodyCollider2,
					_record.Receiver,
					_profile,
					out fragmentPoint,
					out fragmentCollider);
			}
		}

		float representativeFragmentDamage = fragmentHit
			? _profile.EvaluateDamage(Mathf.Sqrt(_record.DistanceSqr))
			: 0f;

		if (_record.Receiver is VehicleHealth)
		{
			representativeFragmentDamage *= _profile.VehicleDamageMultiplier;
			blastDamage *= _profile.VehicleBlastMultiplier;
		}

		if (isUnit)
		{
			// Пороги травм: ниже normal-дозы blast не наносит травм юниту.
			if (blastDose < _profile.BlastNormalThreshold01)
				blastDamage = 0f;
		}

		if (representativeFragmentDamage <= 0f && blastDamage <= 0f)
			return false;

		Vector3 incoming = fragmentPoint - _center;
		if (incoming.sqrMagnitude < 0.0001f)
			incoming = Vector3.up;
		else
			incoming.Normalize();

		var hit = new ExplosionHit(
			representativeFragmentDamage,
			blastDamage,
			_center,
			fragmentPoint,
			-incoming,
			incoming,
			_profile.FragmentSource,
			fragmentCollider,
			_context.Zones,
			_context.ZoneCount,
			_instigator,
			blastDose,
			_profile.BlastNormalThreshold01,
			_profile.BlastSevereThreshold01,
			blastHeight,
			blastLineOfSight,
			_batchId,
			_profile.FragmentArmorDamageOnBlock,
			_profile.FragmentArmorDamageOnPenetration);

		_record.Receiver.ApplyExplosionHit(hit);
		return true;
	}

	private static bool TryBuildPointBlankFragmentChain(
		ExplosionQueryContext _context,
		Vector3 _center,
		Vector3 _targetPoint,
		Collider _targetCollider,
		ExplosionProfile _profile,
		out Vector3 _firstPoint,
		out Collider _firstCollider)
	{
		_firstPoint = _targetPoint;
		_firstCollider = _targetCollider;
		if (_targetCollider == null)
			return false;

		float damage = _profile.EvaluateDamage(0f);
		if (damage <= 0f)
			return false;

		UnitBodyHitZone zone = ResolveBodyZone(_targetCollider);
		BodyPartType bodyPart = zone != null ? zone.BodyPart : BodyPartType.Unknown;
		if (bodyPart == BodyPartType.Unknown)
			bodyPart = BodyPartType.Chest;

		_context.Zones[0] = new ExplosionZoneHit(bodyPart, _targetCollider, damage);
		_context.ZoneCount = 1;
		return true;
	}

	private static bool TryBuildFragmentChain(
		ExplosionQueryContext _context,
		Vector3 _center,
		Vector3 _targetPoint,
		Collider _targetCollider,
		IExplosionDamageReceiver _receiver,
		ExplosionProfile _profile,
		out Vector3 _firstPoint,
		out Collider _firstCollider)
	{
		_firstPoint = _targetPoint;
		_firstCollider = _targetCollider;

		Vector3 delta = _targetPoint - _center;
		float distance = delta.magnitude;
		if (distance <= c_MinLosDistance)
			return false;

		Vector3 direction = delta / distance;
		float rayDistance = distance + c_FragmentChainExtensionMeters;
		LayerMask mask = _profile.TargetLayers | _profile.WorldOccluderLayers;
		int hitCount = RaycastNonAlloc(
			_center,
			direction,
			rayDistance,
			mask,
			ref _context.RayHits);
		if (hitCount <= 0)
			return false;

		SortRaycastHitsByDistance(_context.RayHits, hitCount);

		float limbMultiplier = 1f;
		int seenBodyParts = 0;
		bool any = false;

		for (int i = 0; i < hitCount; i++)
		{
			RaycastHit hit = _context.RayHits[i];
			Collider collider = hit.collider;
			if (collider == null || collider.isTrigger)
				continue;

			IExplosionDamageReceiver hitReceiver = ResolveReceiver(collider);
			if (hitReceiver == null || !ReferenceEquals(hitReceiver, _receiver))
				return any;

			UnitBodyHitZone zone = ResolveBodyZone(collider);
			BodyPartType bodyPart = zone != null ? zone.BodyPart : BodyPartType.Unknown;
			if (bodyPart == BodyPartType.Unknown)
				bodyPart = BodyPartType.Chest;

			int bodyBit = 1 << (int)bodyPart;
			if ((seenBodyParts & bodyBit) != 0)
				continue;
			seenBodyParts |= bodyBit;

			float damage = _profile.EvaluateDamage(hit.distance);
			if (damage <= 0f)
				return any;

			damage *= limbMultiplier;
			if (!any)
			{
				_firstPoint = hit.point;
				_firstCollider = collider;
				any = true;
			}

			_context.Zones[_context.ZoneCount++] = new ExplosionZoneHit(
				bodyPart,
				collider,
				damage);

			if (!BodyPartTypeUtility.IsLimb(bodyPart))
				return true;

			limbMultiplier *= InjurySeverityTable.AfterLimbEnergyMultiplier;
			if (_context.ZoneCount >= _context.Zones.Length)
				return true;
		}

		return any;
	}

	private static bool HasWorldLineOfSight(
		ExplosionQueryContext _context,
		Vector3 _from,
		Vector3 _to,
		IExplosionDamageReceiver _targetReceiver,
		ExplosionProfile _profile)
	{
		Vector3 delta = _to - _from;
		float distance = delta.magnitude;
		if (distance <= c_MinLosDistance)
			return true;

		Vector3 direction = delta / distance;
		int count = RaycastNonAlloc(
			_from,
			direction,
			distance - c_MinLosDistance,
			_profile.WorldOccluderLayers,
			ref _context.PointRayHits);

		for (int i = 0; i < count; i++)
		{
			RaycastHit losHit = _context.PointRayHits[i];
			Collider collider = losHit.collider;
			if (collider == null || collider.isTrigger)
				continue;
			if (losHit.distance <= c_BlastLosIgnoreStartMeters)
				continue;

			IExplosionDamageReceiver receiver = ResolveReceiver(collider);
			if (receiver != null && ReferenceEquals(receiver, _targetReceiver))
				continue;
			if (PhysicsCoverGeometrySource.IsCharacterOrVehicle(collider))
				continue;

			return false;
		}

		return true;
	}
	#endregion

	#region Utility
	private static void TrySuppress(
		IExplosionDamageReceiver _receiver,
		Vector3 _center,
		ExplosionProfile _profile)
	{
		if (!(_receiver is DamageableTarget damageableTarget))
			return;
		if (!damageableTarget.TryGetComponent(out UnitCombatCondition condition))
			return;

		Vector3 position = damageableTarget.transform.position + Vector3.up;
		float distance = Vector3.Distance(_center, position);
		if (_profile.TryGetSuppressionSeconds(distance, out float seconds))
			condition.Suppress(seconds);
	}

	private static IExplosionDamageReceiver ResolveReceiver(Collider _collider)
	{
		if (_collider == null)
			return null;

		if (s_ReceiverCache.TryGetValue(_collider, out IExplosionDamageReceiver cached))
		{
			if (cached is UnityEngine.Object unityObject && unityObject == null)
				s_ReceiverCache.Remove(_collider);
			else
				return cached;
		}

		IExplosionDamageReceiver receiver = _collider.GetComponentInParent<IExplosionDamageReceiver>();
		if (s_ReceiverCache.Count >= c_ReceiverCacheLimit)
			s_ReceiverCache.Clear();
		s_ReceiverCache[_collider] = receiver;
		return receiver;
	}

	private static UnitBodyHitZone ResolveBodyZone(Collider _collider)
	{
		if (_collider == null)
			return null;

		if (s_BodyZoneCache.TryGetValue(_collider, out UnitBodyHitZone cached))
			return cached;

		UnitBodyHitZone zone = _collider.TryGetComponent(out UnitBodyHitZone direct)
			? direct
			: _collider.GetComponentInParent<UnitBodyHitZone>();
		if (s_BodyZoneCache.Count >= c_ReceiverCacheLimit)
			s_BodyZoneCache.Clear();
		s_BodyZoneCache[_collider] = zone;
		return zone;
	}

	private static void SortRaycastHitsByDistance(RaycastHit[] _hits, int _count)
	{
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

	private static int CompareTargets(TargetRecord _a, TargetRecord _b)
	{
		int distanceCompare = _a.DistanceSqr.CompareTo(_b.DistanceSqr);
		if (distanceCompare != 0)
			return distanceCompare;

		int hashA = _a.Receiver != null ? _a.Receiver.GetHashCode() : 0;
		int hashB = _b.Receiver != null ? _b.Receiver.GetHashCode() : 0;
		return hashA.CompareTo(hashB);
	}

	private static ExplosionQueryContext RentContext()
	{
		for (int i = 0; i < s_Contexts.Count; i++)
		{
			if (!s_Contexts[i].InUse)
			{
				s_Contexts[i].InUse = true;
				return s_Contexts[i];
			}
		}

		var context = new ExplosionQueryContext { InUse = true };
		s_Contexts.Add(context);
		return context;
	}

	private static void ReturnContext(ExplosionQueryContext _context)
	{
		if (_context == null)
			return;

		_context.InUse = false;
		_context.Records.Clear();
		_context.Targets.Clear();
		_context.ZoneCount = 0;
	}
	#endregion
}






