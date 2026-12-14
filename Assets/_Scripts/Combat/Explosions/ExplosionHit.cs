using UnityEngine;

/// <summary>Категория высоты эпицентра для blast-травм.</summary>
public enum BlastHeightZone
{
	BelowBelt = 0,
	Chest = 1,
	Above = 2
}

/// <summary>Одна зона тела в подготовленной цепочке осколков.</summary>
public readonly struct ExplosionZoneHit
{
	public readonly BodyPartType BodyPart;
	public readonly Collider Collider;
	public readonly float DamageAfterDistanceAndLimb;

	public ExplosionZoneHit(BodyPartType _bodyPart, Collider _collider, float _damageAfterDistanceAndLimb)
	{
		BodyPart = _bodyPart;
		Collider = _collider;
		DamageAfterDistanceAndLimb = _damageAfterDistanceAndLimb;
	}
}

/// <summary>
/// Один расчёт попадания взрыва: fragment-цепочка и blast-доза.
/// Массив <see cref="FragmentZones"/> принадлежит контексту запроса и действителен только во время вызова.
/// </summary>
public readonly struct ExplosionHit
{
	#region Public Fields
	public readonly float FragmentDamage;
	public readonly float BlastDamage;
	public readonly Vector3 ExplosionCenter;
	public readonly Vector3 HitPointWorld;
	public readonly Vector3 HitNormalWorld;
	public readonly Vector3 IncomingDirection;
	public readonly DamageSourceType FragmentSource;
	public readonly DamageSourceType BlastSource;
	public readonly Collider HitCollider;
	public readonly ExplosionZoneHit[] FragmentZones;
	public readonly int FragmentZoneCount;
	public readonly GameObject Instigator;
	public readonly float BlastDose01;
	public readonly float BlastNormalThreshold01;
	public readonly float BlastSevereThreshold01;
	public readonly BlastHeightZone BlastHeight;
	public readonly bool BlastLineOfSight;
	public readonly long DamageBatchId;
	public readonly float FragmentArmorDamageOnBlock;
	public readonly float FragmentArmorDamageOnPenetration;
	#endregion

	#region Constructors
	public ExplosionHit(
		float _fragmentDamage,
		float _blastDamage,
		Vector3 _explosionCenter,
		Vector3 _hitPointWorld,
		Vector3 _hitNormalWorld,
		Vector3 _incomingDirection,
		DamageSourceType _fragmentSource,
		Collider _hitCollider,
		ExplosionZoneHit[] _fragmentZones,
		int _fragmentZoneCount,
		GameObject _instigator,
		float _blastDose01,
		float _blastNormalThreshold01,
		float _blastSevereThreshold01,
		BlastHeightZone _blastHeight,
		bool _blastLineOfSight,
		long _damageBatchId,
		float _fragmentArmorDamageOnBlock,
		float _fragmentArmorDamageOnPenetration)
	{
		FragmentDamage = _fragmentDamage;
		BlastDamage = _blastDamage;
		ExplosionCenter = _explosionCenter;
		HitPointWorld = _hitPointWorld;
		HitNormalWorld = _hitNormalWorld;
		IncomingDirection = _incomingDirection;
		FragmentSource = _fragmentSource;
		BlastSource = DamageSourceType.Blast;
		HitCollider = _hitCollider;
		FragmentZones = _fragmentZones;
		FragmentZoneCount = _fragmentZoneCount;
		Instigator = _instigator;
		BlastDose01 = _blastDose01;
		BlastNormalThreshold01 = _blastNormalThreshold01;
		BlastSevereThreshold01 = _blastSevereThreshold01;
		BlastHeight = _blastHeight;
		BlastLineOfSight = _blastLineOfSight;
		DamageBatchId = _damageBatchId;
		FragmentArmorDamageOnBlock = _fragmentArmorDamageOnBlock;
		FragmentArmorDamageOnPenetration = _fragmentArmorDamageOnPenetration;
	}
	#endregion
}

/// <summary>
/// Цель, принимающая урон от взрыва. Реализуется юнитами и машинами.
/// </summary>
public interface IExplosionDamageReceiver
{
	bool IsExplosionTargetAlive { get; }
	Transform ExplosionTargetTransform { get; }
	void ApplyExplosionHit(ExplosionHit _hit);
}
