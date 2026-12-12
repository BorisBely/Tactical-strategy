using UnityEngine;

/// <summary>
/// Один расчёт попадания осколков/взрывной волны по цели.
/// </summary>
public readonly struct ExplosionHit
{
	#region Public Fields
	public readonly float Damage;
	public readonly Vector3 HitPointWorld;
	public readonly Vector3 HitNormalWorld;
	public readonly Vector3 IncomingDirection;
	public readonly DamageSourceType Source;
	public readonly Collider HitCollider;
	public readonly GameObject Instigator;
	#endregion

	#region Constructors
	public ExplosionHit(
		float _damage,
		Vector3 _hitPointWorld,
		Vector3 _hitNormalWorld,
		Vector3 _incomingDirection,
		DamageSourceType _source,
		Collider _hitCollider,
		GameObject _instigator)
	{
		Damage = _damage;
		HitPointWorld = _hitPointWorld;
		HitNormalWorld = _hitNormalWorld;
		IncomingDirection = _incomingDirection;
		Source = _source;
		HitCollider = _hitCollider;
		Instigator = _instigator;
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
