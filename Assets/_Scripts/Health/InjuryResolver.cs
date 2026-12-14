using UnityEngine;

/// <summary>
/// Связывает попадания по <see cref="DamageableTarget"/> с локальными травмами в <see cref="UnitHealth"/>.
/// Ссылки кэшируются в Awake; логи строятся только при включённом флаге.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(DamageableTarget))]
public sealed class InjuryResolver : MonoBehaviour
{
	#region Private Fields
	[SerializeField] private UnitHealth m_UnitHealth;
	[SerializeField] private DamageableTarget m_DamageableTarget;
	[SerializeField] private UnitConsciousnessRules m_ConsciousnessRules;
	[SerializeField] private DamageSourceType m_DefaultDamageSource = DamageSourceType.Bullet;

	[Header("Debug")]
	[SerializeField] private bool m_LogInjuries = false;
	#endregion

	#region Public Properties
	public UnitHealth UnitHealth => m_UnitHealth;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		ResolveReferences();
	}
	#endregion

	#region Public Methods
	/// <summary>Применяет энергию раны, уже прошедшую затухание, броню и конечности.</summary>
	public bool TryApplyRangedInjury(
		in DamageHitInfo _info,
		UnitBodyHitZone _hitZone,
		float _woundEnergy,
		out InjuryUiEntry _injury)
	{
		_injury = default;
		if (m_UnitHealth == null)
			ResolveReferences();
		if (m_UnitHealth == null)
			return false;

		BodyPartType bodyPart = ResolveBodyPart(_info, _hitZone);
		DamageSourceType source = ResolveInjurySource(_info);
		if (_woundEnergy < InjurySeverityTable.NoWoundThreshold)
			return false;

		TacticalWoundContract.NoteIncomingHit(this, _info.Damage, source.ToString());
		bool applied = m_UnitHealth.ApplyRangedDamage(_info, bodyPart, source, _woundEnergy);
		if (applied && m_UnitHealth.HasLastAppliedInjury)
			_injury = m_UnitHealth.LastAppliedInjury;

		if (m_LogInjuries)
		{
			LogInjury(
				$"energy={_woundEnergy:F1} | зона={bodyPart} | source={source} | " +
				$"всего={m_UnitHealth.InjuryCount}");
		}

		return applied;
	}

	/// <summary>Совместимость: энергия зоны вычисляется из Damage и множителя части тела.</summary>
	public bool TryApplyInjury(DamageHitInfo _info, out InjuryUiEntry _injury)
	{
		_injury = default;
		if (m_UnitHealth == null)
			ResolveReferences();
		if (m_UnitHealth == null)
			return false;

		UnitBodyHitZone hitZone = ResolveHitZone(_info.HitCollider);
		BodyPartType bodyPart = ResolveBodyPart(_info, hitZone);
		float woundEnergy = InjurySeverityTable.ComputeWoundEnergy(_info.Damage, bodyPart);
		return TryApplyRangedInjury(_info, hitZone, woundEnergy, out _injury);
	}

	/// <summary>Apply a blunt / vehicle injury without ammo (caller builds <see cref="DamageHitInfo"/>).</summary>
	public bool TryApplyBluntInjury(DamageHitInfo _info, bool _severe, out InjuryUiEntry _injury)
	{
		_injury = default;

		if (m_UnitHealth == null)
			ResolveReferences();
		if (m_UnitHealth == null)
		{
			LogInjury("blunt: нет UnitHealth");
			return false;
		}

		BodyPartType bodyPart = _info.BodyPart;
		if (bodyPart == BodyPartType.Unknown)
		{
			UnitBodyHitZone hitZone = ResolveHitZone(_info.HitCollider);
			bodyPart = hitZone != null ? hitZone.BodyPart : BodyPartType.Chest;
		}

		_injury = InjuryRollTable.RollBlunt(bodyPart, _severe);
		TacticalWoundContract.NoteIncomingHit(this, _info.Damage, "Blunt");
		m_UnitHealth.RecordDamageContext(_info);
		m_UnitHealth.AddInjury(_injury);

		if (m_LogInjuries)
		{
			LogInjury(
				$"blunt={_injury.StatusLocalizationKey} severe={_severe} | priority={_injury.SortPriority} | " +
				$"всего={m_UnitHealth.InjuryCount} | зона={bodyPart}");
		}

		return true;
	}

	/// <summary>Blast-травмы по дозе и высоте эпицентра; броня и хитбоксы не участвуют.</summary>
	public void ApplyBlastTrauma(in ExplosionHit _hit, in DamageHitInfo _info)
	{
		if (m_UnitHealth == null)
			ResolveReferences();
		if (m_UnitHealth == null || m_UnitHealth.IsDead)
			return;

		if (_hit.BlastDamage <= 0f || !_hit.BlastLineOfSight)
			return;

		float dose = _hit.BlastDose01;
		if (dose < _hit.BlastNormalThreshold01)
			return;

		bool severe = dose >= _hit.BlastSevereThreshold01;
		WoundSeverity severity = severe ? WoundSeverity.Severe : WoundSeverity.Normal;
		m_UnitHealth.RecordDamageContext(_info);

		switch (_hit.BlastHeight)
		{
			case BlastHeightZone.BelowBelt:
				AddDefinitionInjury("health.injury.blast_limb_trauma", BodyPartType.LeftLeg, severity);
				AddDefinitionInjury("health.injury.blast_limb_trauma", BodyPartType.RightLeg, severity);
				AddDefinitionInjury(
					severe ? "health.injury.blast_polytrauma" : "health.injury.blast_lung",
					BodyPartType.Chest,
					severity);
				break;
			case BlastHeightZone.Above:
				AddDefinitionInjury(
					severe ? "health.injury.blast_polytrauma" : "health.injury.blast_concussion",
					BodyPartType.Head,
					severity);
				break;
			default:
				AddDefinitionInjury(
					severe ? "health.injury.blast_polytrauma" : "health.injury.blast_lung",
					BodyPartType.Chest,
					severity);
				break;
		}
	}
	#endregion

	#region Private Methods
	private void ResolveReferences()
	{
		if (m_DamageableTarget == null)
			m_DamageableTarget = GetComponent<DamageableTarget>();
		if (m_UnitHealth == null)
			m_UnitHealth = GetComponentInParent<UnitHealth>();
		if (m_ConsciousnessRules == null && m_UnitHealth != null)
			m_ConsciousnessRules = m_UnitHealth.GetComponent<UnitConsciousnessRules>();
	}

	private void AddDefinitionInjury(string _definitionId, BodyPartType _bodyPart, WoundSeverity _severity)
	{
		InjuryDefinition definition = InjuryCatalogProvider.Catalog.GetDefinition(_definitionId);
		if (definition == null)
		{
			Debug.LogError($"[Травма] В каталоге отсутствует blast-травма {_definitionId}.", this);
			return;
		}

		InjuryUiEntry entry = InjuryUiEntry.CreateFromDefinition(
			definition, _bodyPart, _severity, 0f, 0, DamageSourceType.Blast);
		m_UnitHealth.AddInjury(entry);
	}

	private static BodyPartType ResolveBodyPart(in DamageHitInfo _info, UnitBodyHitZone _hitZone)
	{
		if (_hitZone != null && _hitZone.BodyPart != BodyPartType.Unknown)
			return _hitZone.BodyPart;
		return _info.BodyPart;
	}

	private static UnitBodyHitZone ResolveHitZone(Collider _hitCollider)
	{
		if (_hitCollider == null)
			return null;

		return _hitCollider.TryGetComponent(out UnitBodyHitZone zone)
			? zone
			: _hitCollider.GetComponentInParent<UnitBodyHitZone>();
	}

	private DamageSourceType ResolveInjurySource(in DamageHitInfo _info)
	{
		if (_info.Ammo != null)
			return ResolveDamageSource(_info.Ammo);
		if (_info.Source != DamageSourceType.Bullet)
			return _info.Source == DamageSourceType.Explosive ? DamageSourceType.Fragment : _info.Source;
		return m_DefaultDamageSource;
	}

	private DamageSourceType ResolveDamageSource(AmmoDefinition _ammo)
	{
		return _ammo != null ? _ammo.DamageSource : m_DefaultDamageSource;
	}

	private void LogInjury(string _message)
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		if (!m_LogInjuries)
			return;

		Debug.Log($"[Травма] {name} | {_message}", this);
#endif
	}
	#endregion
}
