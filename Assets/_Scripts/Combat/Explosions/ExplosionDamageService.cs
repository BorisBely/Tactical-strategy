using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Единая точка расчёта урона взрыва: осколки по видимым частям цели, затухание,
/// подавление рядом с эпицентром и публикация мирового события Explosion.
/// Дружественный урон применяется всем — фильтр только у автоогня AI.
/// </summary>
public static class ExplosionDamageService
{
	#region Constants
	private const int c_OverlapCapacity = 256;
	private const int c_LosCapacity = 16;
	private const float c_MinLosDistance = 0.05f;
	#endregion

	#region Private Fields
	private static readonly Collider[] s_Overlap = new Collider[c_OverlapCapacity];
	private static readonly RaycastHit[] s_LosHits = new RaycastHit[c_LosCapacity];
	#endregion

	#region Nested Types
	private struct TargetRecord
	{
		public IExplosionDamageReceiver Receiver;
		public Collider ClosestCollider;
		public Vector3 ClosestPoint;
		public float DistanceSqr;
		public bool HasVisiblePoint;
		public bool HasBodyZone;
	}
	#endregion

	#region Public Methods
	/// <summary>Наносит урон всем целям в радиусе. Возвращает число поражённых целей.</summary>
	public static int Apply(Vector3 _center, ExplosionProfile _profile, GameObject _instigator)
	{
		if (_profile == null)
			return 0;

		var records = new Dictionary<IExplosionDamageReceiver, TargetRecord>(32);
		CollectTargets(_center, _profile.RadiusMeters, records);

		int applied = 0;
		foreach (TargetRecord record in records.Values)
		{
			if (!record.HasVisiblePoint)
				continue;

			float distance = Mathf.Sqrt(record.DistanceSqr);
			float damage = _profile.EvaluateDamage(distance);
			if (damage <= 0f)
				continue;

			if (record.Receiver is VehicleHealth)
				damage *= _profile.VehicleDamageMultiplier;
			if (damage <= 0f)
				continue;

			Vector3 incoming = record.ClosestPoint - _center;
			if (incoming.sqrMagnitude < 0.0001f)
				incoming = Vector3.up;
			else
				incoming.Normalize();

			record.Receiver.ApplyExplosionHit(new ExplosionHit(
				damage,
				record.ClosestPoint,
				-incoming,
				incoming,
				_profile.DamageSource,
				record.ClosestCollider,
				_instigator));

			applied++;
			if (applied >= _profile.MaxTargets)
				break;
		}

		foreach (TargetRecord record in records.Values)
			TrySuppress(record.Receiver, _center, _profile);

		CombatEventHub.Publish(CombatEvent.Explosion(
			_instigator != null ? _instigator.transform : null,
			_center));

		return applied;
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

			IExplosionDamageReceiver receiver = collider.GetComponentInParent<IExplosionDamageReceiver>();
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

		var records = new Dictionary<IExplosionDamageReceiver, TargetRecord>(16);
		CollectTargets(_center, _profile.RadiusMeters, records);

		foreach (TargetRecord record in records.Values)
		{
			UnitTeam targetTeam = UnitTeam.Resolve(record.Receiver.ExplosionTargetTransform);
			if (targetTeam == null)
				continue;
			if (!UnitTeam.AreHostile(shooterTeam.Team, targetTeam.Team))
				return true;
		}

		return false;
	}
	#endregion

	#region Private Methods
	private static void CollectTargets(
		Vector3 _center,
		float _radius,
		Dictionary<IExplosionDamageReceiver, TargetRecord> _records)
	{
		_records.Clear();

		int hitCount = Physics.OverlapSphereNonAlloc(
			_center,
			_radius,
			s_Overlap,
			~0,
			QueryTriggerInteraction.Ignore);

		if (hitCount >= c_OverlapCapacity)
		{
			Collider[] all = Physics.OverlapSphere(_center, _radius, ~0, QueryTriggerInteraction.Ignore);
			for (int i = 0; i < all.Length; i++)
				ProcessCollider(_center, _radius, all[i], _records);
			return;
		}

		for (int i = 0; i < hitCount; i++)
			ProcessCollider(_center, _radius, s_Overlap[i], _records);
	}

	private static void ProcessCollider(
		Vector3 _center,
		float _radius,
		Collider _collider,
		Dictionary<IExplosionDamageReceiver, TargetRecord> _records)
	{
		if (_collider == null || _collider.isTrigger)
			return;

		IExplosionDamageReceiver receiver = _collider.GetComponentInParent<IExplosionDamageReceiver>();
		if (receiver == null || !receiver.IsExplosionTargetAlive)
			return;

		Vector3 point = _collider.ClosestPoint(_center);
		float distanceSqr = (point - _center).sqrMagnitude;
		if (distanceSqr > _radius * _radius)
			return;

		bool visible = HasLineOfSight(_center, point);
		bool hasBodyZone = _collider.GetComponentInParent<UnitBodyHitZone>() != null;
		if (_records.TryGetValue(receiver, out TargetRecord existing))
		{
			if (!visible)
				return;
			if (existing.HasVisiblePoint)
			{
				// Зона тела информативнее: выбираем её даже чуть дальше, чтобы травма была по части тела.
				if (existing.HasBodyZone && !hasBodyZone)
					return;
				if (existing.HasBodyZone == hasBodyZone && existing.DistanceSqr <= distanceSqr)
					return;
			}

			bool wasVisible = existing.HasVisiblePoint;
			existing.ClosestCollider = _collider;
			existing.ClosestPoint = point;
			existing.DistanceSqr = distanceSqr;
			existing.HasVisiblePoint = true;
			existing.HasBodyZone = hasBodyZone || (wasVisible && existing.HasBodyZone);
			_records[receiver] = existing;
			return;
		}

		_records[receiver] = new TargetRecord
		{
			Receiver = receiver,
			ClosestCollider = _collider,
			ClosestPoint = point,
			DistanceSqr = distanceSqr,
			HasVisiblePoint = visible,
			HasBodyZone = hasBodyZone
		};
	}

	/// <summary>
	/// Осколки не проходят сквозь стены и рельеф. Другие юниты и машины взрыв не экранируют.
	/// </summary>
	private static bool HasLineOfSight(Vector3 _from, Vector3 _to)
	{
		Vector3 delta = _to - _from;
		float distance = delta.magnitude;
		if (distance <= c_MinLosDistance)
			return true;

		Vector3 direction = delta / distance;
		int count = Physics.RaycastNonAlloc(
			_from,
			direction,
			s_LosHits,
			distance - c_MinLosDistance,
			~0,
			QueryTriggerInteraction.Ignore);

		for (int i = 0; i < count; i++)
		{
			Collider collider = s_LosHits[i].collider;
			if (collider == null)
				continue;
			if (PhysicsCoverGeometrySource.IsCharacterOrVehicle(collider))
				continue;
			return false;
		}

		return true;
	}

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
	#endregion
}
