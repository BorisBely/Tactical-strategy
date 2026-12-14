using System;
using UnityEngine;

/// <summary>
/// Цель для hitscan: HP-цель или юнит с UnitHealth (травмы вместо HP).
/// Ссылки на компоненты кэшируются; мёртвая цель отсекается до брони, RNG и событий.
/// </summary>
[DisallowMultipleComponent]
public sealed class DamageableTarget : MonoBehaviour, IExplosionDamageReceiver
{
	#region Serialized Fields
	[SerializeField, Min(0.01f)] private float m_MaxHealth = 100f;
	[SerializeField, Tooltip("Текущее здоровье HP-цели. Для юнита с UnitHealth не является запасом здоровья.")]
	private float m_CurrentHealth = 100f;
	[SerializeField] private bool m_DestroyOnDeath;
	[SerializeField] private GameObject m_RootToDestroy;
	private bool m_Invulnerable;
	#endregion

	#region Private Fields
	private UnitHealth m_UnitHealth;
	private InjuryResolver m_InjuryResolver;
	private UnitArmor m_UnitArmor;
	private UnitHeadEquipment m_HeadEquipment;
	private UnitCombatCondition m_CombatCondition;
	private UnitTeam m_UnitTeam;
	private Collider m_ChestCollider;
	private Collider m_BeltCollider;
	private Collider m_HeadCollider;
	private bool m_ReferencesResolved;
	#endregion

	#region Public Properties
	public float MaxHealth => m_MaxHealth;
	public float CurrentHealth => m_CurrentHealth;
	public bool IsInvulnerable => m_Invulnerable;
	public bool IsAlive
	{
		get
		{
			EnsureReferencesForQuery();
			return m_UnitHealth != null ? !m_UnitHealth.IsDead : m_CurrentHealth > 0f;
		}
	}

	public bool IsExplosionTargetAlive
	{
		get
		{
			EnsureReferencesForQuery();
			return m_UnitHealth != null ? !m_UnitHealth.IsDead : IsAlive;
		}
	}
	public Transform ExplosionTargetTransform => transform;
	public UnitHealth UnitHealth => m_UnitHealth;
	public UnitTeam Team => m_UnitTeam;
	public bool HasUnitHealth => m_UnitHealth != null;
	#endregion

	#region Explosion Anchor
	public bool TryGetBlastAnchors(out Vector3 _chest, out Vector3 _belt, out Vector3 _head)
	{
		_chest = ResolveZoneCenter(m_ChestCollider, transform.position + Vector3.up * 1.1f);
		_belt = ResolveZoneCenter(m_BeltCollider, transform.position + Vector3.up * 0.7f);
		_head = ResolveZoneCenter(m_HeadCollider, transform.position + Vector3.up * 1.6f);
		return true;
	}

	public Vector3 GetExplosionAnchorWorld()
	{
		TryGetBlastAnchors(out Vector3 chest, out _, out _);
		return chest;
	}

	public BlastHeightZone ClassifyBlastHeight(Vector3 _explosionCenter)
	{
		TryGetBlastAnchors(out _, out Vector3 belt, out Vector3 head);
		if (_explosionCenter.y < belt.y)
			return BlastHeightZone.BelowBelt;
		if (_explosionCenter.y > head.y)
			return BlastHeightZone.Above;
		return BlastHeightZone.Chest;
	}

	private static Vector3 ResolveZoneCenter(Collider _collider, Vector3 _fallback)
	{
		return _collider != null ? _collider.bounds.center : _fallback;
	}
	#endregion

	#region Events
	public event Action<DamageHitInfo> Damaged;
	public event Action<DamageHitInfo> Died;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		m_CurrentHealth = m_MaxHealth;
		ResolveReferences(true);
	}

#if UNITY_EDITOR
	private void OnValidate()
	{
		m_MaxHealth = Mathf.Max(0.01f, m_MaxHealth);
		m_CurrentHealth = Mathf.Clamp(m_CurrentHealth, 0f, m_MaxHealth);
	}
#endif
	#endregion

	#region Public Methods
	public void SetInvulnerable(bool _invulnerable)
	{
		m_Invulnerable = _invulnerable;
	}

	public void ResetHealth()
	{
		m_CurrentHealth = m_MaxHealth;
	}

	public void SetMaxHealth(float _maxHealth, bool _resetCurrent = true)
	{
		m_MaxHealth = Mathf.Max(0.01f, _maxHealth);
		if (_resetCurrent)
			m_CurrentHealth = m_MaxHealth;
	}

	public void NotifyHealthAttached()
	{
		m_UnitHealth = GetComponent<UnitHealth>();
		ResolveReferences(true);
	}

	public void BeginDamageBatch(long _batchId)
	{
		ResolveReferences(false);
		m_UnitHealth?.BeginDamageBatch(_batchId);
		m_UnitArmor?.BeginBatch();
	}

	public void EndDamageBatch(long _batchId)
	{
		m_UnitHealth?.EndDamageBatch(_batchId);
		m_UnitArmor?.EndBatch();
	}

	/// <summary>Нанести урон от выстрела. Точка и направление — в мировых координатах (для VFX).</summary>
	public void ApplyDamage(float _damage, Vector3 _hitPointWorld, Vector3 _hitNormalWorld, Vector3 _incomingDirection, AmmoDefinition _ammo)
	{
		ApplyDamage(_damage, _hitPointWorld, _hitNormalWorld, _incomingDirection, _ammo, null);
	}

	/// <summary>Нанести урон от выстрела с учётом опциональной зоны тела на коллайдере.</summary>
	public void ApplyDamage(
		float _damage,
		Vector3 _hitPointWorld,
		Vector3 _hitNormalWorld,
		Vector3 _incomingDirection,
		AmmoDefinition _ammo,
		Collider _hitCollider)
	{
		ApplyDamage(_damage, _hitPointWorld, _hitNormalWorld, _incomingDirection, _ammo, _hitCollider, out _, out _);
	}

	/// <summary>Нанести урон и вернуть назначенную травму (если на цели есть <see cref="UnitHealth"/>).</summary>
	public bool ApplyDamage(
		float _damage,
		Vector3 _hitPointWorld,
		Vector3 _hitNormalWorld,
		Vector3 _incomingDirection,
		AmmoDefinition _ammo,
		Collider _hitCollider,
		out InjuryUiEntry _resolvedInjury,
		out bool _armorFullyBlocked)
	{
		return ApplyDamage(
			_damage,
			_hitPointWorld,
			_hitNormalWorld,
			_incomingDirection,
			_ammo,
			_hitCollider,
			0L,
			0,
			out _resolvedInjury,
			out _armorFullyBlocked);
	}

	/// <summary>Вариант для пакетного дробового выстрела с DamageBatchId и PelletIndex.</summary>
	public bool ApplyDamage(
		float _damage,
		Vector3 _hitPointWorld,
		Vector3 _hitNormalWorld,
		Vector3 _incomingDirection,
		AmmoDefinition _ammo,
		Collider _hitCollider,
		long _damageBatchId,
		int _pelletIndex,
		out InjuryUiEntry _resolvedInjury,
		out bool _armorFullyBlocked)
	{
		DamageSourceType source = _ammo != null ? _ammo.DamageSource : DamageSourceType.Bullet;
		return ApplyDamageInternal(
			_damage,
			_hitPointWorld,
			_hitNormalWorld,
			_incomingDirection,
			_ammo,
			source,
			null,
			_hitCollider,
			_damageBatchId,
			_pelletIndex,
			out _resolvedInjury,
			out _armorFullyBlocked);
	}

	/// <summary>Наносит оба канала взрыва одной пакетной операцией.</summary>
	public void ApplyExplosionHit(ExplosionHit _hit)
	{
		ResolveReferences(false);

		if (m_Invulnerable)
			return;
		if (m_UnitHealth != null && m_UnitHealth.IsDead)
			return;
		if (m_UnitHealth == null && m_CurrentHealth <= 0f)
			return;

		if (m_UnitHealth != null)
		{
			ApplyUnitExplosionHit(_hit);
			return;
		}

		ApplyHpExplosionHit(_hit);
	}
	#endregion

	#region Private Methods
	private void ApplyUnitExplosionHit(in ExplosionHit _hit)
	{
		long batchId = _hit.DamageBatchId;
		BeginDamageBatch(batchId);
		try
		{
			int zoneCount = _hit.FragmentZones != null
				? Mathf.Min(_hit.FragmentZoneCount, _hit.FragmentZones.Length)
				: 0;
			for (int i = 0; i < zoneCount; i++)
			{
				ExplosionZoneHit zone = _hit.FragmentZones[i];
				if (zone.DamageAfterDistanceAndLimb <= 0f)
					continue;

				if (m_UnitArmor != null)
				{
					ArmorMitigationResult armorResult = m_UnitArmor.TryMitigateFragment(
						zone.BodyPart,
						_hit.FragmentArmorDamageOnBlock,
						_hit.FragmentArmorDamageOnPenetration,
						_hit.FragmentSource);
					if (armorResult.FullyBlocked)
						break;
				}

				float woundEnergy = InjurySeverityTable.ComputeWoundEnergy(
					zone.DamageAfterDistanceAndLimb,
					zone.BodyPart);
				if (woundEnergy < InjurySeverityTable.NoWoundThreshold)
					continue;

				var info = BuildExplosionHitInfo(
					_hit,
					zone.DamageAfterDistanceAndLimb,
					zone.BodyPart,
					zone.Collider,
					_hit.FragmentSource,
					batchId);
				if (m_InjuryResolver != null)
				{
					m_InjuryResolver.TryApplyRangedInjury(info, null, woundEnergy, out _);
				}
				else
				{
					m_UnitHealth.ApplyRangedDamage(info, zone.BodyPart, _hit.FragmentSource, woundEnergy);
				}
			}

			if (_hit.BlastDamage > 0f && _hit.BlastLineOfSight)
			{
				var blastInfo = BuildExplosionHitInfo(
					_hit,
					_hit.BlastDamage,
					ResolveBlastBodyPart(_hit.BlastHeight),
					null,
					_hit.BlastSource,
					batchId);
				if (m_InjuryResolver != null)
					m_InjuryResolver.ApplyBlastTrauma(_hit, blastInfo);
				else
					m_UnitHealth.RecordDamageContext(blastInfo);
			}
		}
		finally
		{
			EndDamageBatch(batchId);
		}
	}

	private void ApplyHpExplosionHit(in ExplosionHit _hit)
	{
		float fragmentDamage = _hit.FragmentDamage;
		UnitBodyHitZone hitZone = ResolveHitZone(_hit.HitCollider);
		if (fragmentDamage > 0f && hitZone != null && m_UnitArmor != null)
		{
			ArmorMitigationResult armorResult = m_UnitArmor.TryMitigateFragment(
				hitZone.BodyPart,
				_hit.FragmentArmorDamageOnBlock,
				_hit.FragmentArmorDamageOnPenetration,
				_hit.FragmentSource);
			if (armorResult.FullyBlocked)
				fragmentDamage = 0f;
		}

		float totalDamage = fragmentDamage + _hit.BlastDamage;
		if (hitZone != null)
			totalDamage *= hitZone.DamageMultiplier;
		if (totalDamage <= 0f)
			return;

		float applied = Mathf.Min(totalDamage, m_CurrentHealth);
		m_CurrentHealth -= applied;
		var info = new DamageHitInfo
		{
			Damage = applied,
			HitPointWorld = _hit.HitPointWorld,
			HitNormalWorld = _hit.HitNormalWorld,
			IncomingDirection = _hit.IncomingDirection,
			Source = _hit.FragmentSource,
			Instigator = _hit.Instigator,
			HitCollider = _hit.HitCollider,
			BodyPart = hitZone != null ? hitZone.BodyPart : BodyPartType.Unknown,
			BodyZone = hitZone != null ? hitZone.Zone : CombatBodyZone.Unknown,
			RemainingHealth = Mathf.Max(0f, m_CurrentHealth),
			DamageBatchId = _hit.DamageBatchId
		};

		Damaged?.Invoke(info);
		if (m_CurrentHealth <= 0f)
		{
			CombatEventHub.Publish(CombatEvent.Death(
				this,
				_hit.Instigator != null ? _hit.Instigator.transform : null,
				this,
				transform.position));
			Died?.Invoke(info);
			if (m_DestroyOnDeath)
			{
				GameObject root = m_RootToDestroy != null ? m_RootToDestroy : gameObject;
				Destroy(root);
			}
		}
	}

	private static BodyPartType ResolveBlastBodyPart(BlastHeightZone _zone)
	{
		switch (_zone)
		{
			case BlastHeightZone.Above:
				return BodyPartType.Head;
			case BlastHeightZone.BelowBelt:
				return BodyPartType.LeftLeg;
			default:
				return BodyPartType.Chest;
		}
	}

	private static DamageHitInfo BuildExplosionHitInfo(
		in ExplosionHit _hit,
		float _damage,
		BodyPartType _bodyPart,
		Collider _collider,
		DamageSourceType _source,
		long _batchId)
	{
		return new DamageHitInfo
		{
			Damage = _damage,
			HitPointWorld = _hit.HitPointWorld,
			HitNormalWorld = _hit.HitNormalWorld,
			IncomingDirection = _hit.IncomingDirection,
			Source = _source,
			Instigator = _hit.Instigator,
			HitCollider = _collider,
			BodyPart = _bodyPart,
			BodyZone = BodyPartTypeUtility.ToCombatBodyZone(_bodyPart),
			DamageBatchId = _batchId
		};
	}

	private bool ApplyDamageInternal(
		float _damage,
		Vector3 _hitPointWorld,
		Vector3 _hitNormalWorld,
		Vector3 _incomingDirection,
		AmmoDefinition _ammo,
		DamageSourceType _source,
		GameObject _instigator,
		Collider _hitCollider,
		long _damageBatchId,
		int _pelletIndex,
		out InjuryUiEntry _resolvedInjury,
		out bool _armorFullyBlocked)
	{
		_resolvedInjury = default;
		_armorFullyBlocked = false;

		ResolveReferences(false);
		if (m_Invulnerable || _damage <= 0f)
			return false;
		if (!IsAlive)
			return false;

		UnitBodyHitZone hitZone = ResolveHitZone(_hitCollider);
		if (hitZone != null)
		{
			if (_source == DamageSourceType.Fragment || _source == DamageSourceType.Explosive)
			{
				if (m_UnitArmor != null)
				{
					ArmorMitigationResult fragmentResult = m_UnitArmor.TryMitigateFragment(
						hitZone.BodyPart,
						0f,
						0f,
						_source);
					if (fragmentResult.FullyBlocked)
					{
						_armorFullyBlocked = true;
						return false;
					}
				}
			}
			else if (_source == DamageSourceType.Bullet && _ammo != null)
			{
				if (hitZone.BodyPart == BodyPartType.Head)
				{
					if (m_HeadEquipment != null &&
					    m_HeadEquipment.TryMitigateHeadBullet(_ammo).FullyBlocked)
					{
						_armorFullyBlocked = true;
						return false;
					}
				}
				else if (m_UnitArmor != null &&
				         m_UnitArmor.TryMitigateBullet(hitZone.BodyPart, _ammo).FullyBlocked)
				{
					_armorFullyBlocked = true;
					return false;
				}
			}
		}

		UnitHealth unitHealth = m_UnitHealth;
		bool injuryOnly = unitHealth != null;
		float finalDamage;
		float applied;
		if (injuryOnly)
		{
			// Множитель зоны участвует ровно один раз — в WoundEnergy, не в HP-множителе.
			finalDamage = _damage;
			applied = finalDamage;
		}
		else
		{
			float damageMultiplier = hitZone != null ? hitZone.DamageMultiplier : 1f;
			finalDamage = Mathf.Max(0f, _damage * damageMultiplier);
			if (finalDamage <= 0f)
				return false;

			applied = Mathf.Min(finalDamage, m_CurrentHealth);
			m_CurrentHealth -= applied;
		}

		var info = new DamageHitInfo
		{
			Damage = applied,
			HitPointWorld = _hitPointWorld,
			HitNormalWorld = _hitNormalWorld,
			IncomingDirection = _incomingDirection,
			Ammo = _ammo,
			Source = _source,
			Instigator = _instigator,
			HitCollider = _hitCollider,
			BodyPart = hitZone != null ? hitZone.BodyPart : BodyPartType.Unknown,
			BodyZone = hitZone != null ? hitZone.Zone : CombatBodyZone.Unknown,
			RemainingHealth = injuryOnly ? 0f : Mathf.Max(0f, m_CurrentHealth),
			DamageBatchId = _damageBatchId,
			PelletIndex = _pelletIndex
		};

		if (injuryOnly)
		{
			float woundEnergy = InjurySeverityTable.ComputeWoundEnergy(finalDamage, info.BodyPart);
			if (m_InjuryResolver != null)
			{
				m_InjuryResolver.TryApplyRangedInjury(info, hitZone, woundEnergy, out _resolvedInjury);
			}
			else
			{
				unitHealth.ApplyRangedDamage(info, info.BodyPart, _source, woundEnergy);
			}
		}

		Damaged?.Invoke(info);

		if (!injuryOnly && m_CurrentHealth <= 0f)
		{
			CombatEventHub.Publish(CombatEvent.Death(
				this,
				_instigator != null ? _instigator.transform : null,
				this,
				transform.position));
			Died?.Invoke(info);
			if (m_DestroyOnDeath)
			{
				GameObject root = m_RootToDestroy != null ? m_RootToDestroy : gameObject;
				Destroy(root);
			}
		}

		return true;
	}

	private void EnsureReferencesForQuery()
	{
		if (!m_ReferencesResolved)
			ResolveReferences(true);
	}

	private void ResolveReferences(bool _force)
	{
		if (m_ReferencesResolved && !_force)
			return;

		m_ReferencesResolved = true;
		TryGetComponent(out m_UnitHealth);
		TryGetComponent(out m_InjuryResolver);
		TryGetComponent(out m_UnitArmor);
		TryGetComponent(out m_HeadEquipment);
		TryGetComponent(out m_CombatCondition);
		TryGetComponent(out m_UnitTeam);

		UnitBodyHitZone[] zones = GetComponentsInChildren<UnitBodyHitZone>(true);
		m_ChestCollider = null;
		m_BeltCollider = null;
		m_HeadCollider = null;
		for (int i = 0; i < zones.Length; i++)
		{
			zones[i].NotifyTargetCached(this);
			if (!zones[i].TryGetComponent(out Collider zoneCollider))
				continue;

			switch (zones[i].BodyPart)
			{
				case BodyPartType.Chest:
					m_ChestCollider = m_ChestCollider != null ? m_ChestCollider : zoneCollider;
					break;
				case BodyPartType.Abdomen:
					m_BeltCollider = m_BeltCollider != null ? m_BeltCollider : zoneCollider;
					break;
				case BodyPartType.Head:
					m_HeadCollider = m_HeadCollider != null ? m_HeadCollider : zoneCollider;
					break;
			}
		}
	}

	private static UnitBodyHitZone ResolveHitZone(Collider _hitCollider)
	{
		if (_hitCollider == null)
			return null;

		return _hitCollider.TryGetComponent(out UnitBodyHitZone zone)
			? zone
			: _hitCollider.GetComponentInParent<UnitBodyHitZone>();
	}
	#endregion
}

/// <summary>Данные одного попадания по <see cref="DamageableTarget"/>.</summary>
public struct DamageHitInfo
{
	public float Damage;
	public Vector3 HitPointWorld;
	public Vector3 HitNormalWorld;
	public Vector3 IncomingDirection;
	public AmmoDefinition Ammo;
	public DamageSourceType Source;
	public GameObject Instigator;
	public Collider HitCollider;
	public BodyPartType BodyPart;
	public CombatBodyZone BodyZone;
	public float RemainingHealth;
	public long DamageBatchId;
	public int PelletIndex;
}


