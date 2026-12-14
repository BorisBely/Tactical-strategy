using UnityEngine;

/// <summary>
/// Данные взрыва: осколки (большой радиус, броня) и blast (малый радиус, без брони),
/// дозовые пороги blast-травм и подавление.
/// </summary>
[CreateAssetMenu(fileName = "ExplosionProfile", menuName = "Polygone/Combat/Explosion Profile", order = 2)]
public sealed class ExplosionProfile : ScriptableObject
{
	#region Serialized Fields
	[Header("Fragment Damage")]
	[Tooltip("Радиус поражающего действия осколков (метры).")]
	[SerializeField, Min(0f)] private float m_RadiusMeters = 7f;
	[Tooltip("Урон осколков в эпицентре до затухания.")]
	[SerializeField, Min(0f)] private float m_DamageAtCenter = 120f;
	[Tooltip("Нижний порог урона осколков внутри радиуса. 0 — без порога.")]
	[SerializeField, Min(0f)] private float m_MinDamage = 0f;
	[Tooltip("Затухание осколков по нормализованной дистанции 0..1 (1 = эпицентр).")]
	[SerializeField] private AnimationCurve m_DamageFalloff =
		new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
	[Tooltip("Тип повреждения осколков для таблицы травм и защиты бронёй.")]
	[SerializeField] private DamageSourceType m_DamageSource = DamageSourceType.Fragment;
	[Tooltip("Множитель урона осколков по машинам. 1 — без изменений.")]
	[SerializeField, Min(0f)] private float m_VehicleDamageMultiplier = 1f;
	[Tooltip("Предохранитель от лавины целей на один взрыв.")]
	[SerializeField, Min(1)] private int m_MaxTargets = 64;

	[Header("Blast Damage")]
	[Tooltip("Радиус взрывной волны. 0 — blast отключён.")]
	[SerializeField, Min(0f)] private float m_BlastRadiusMeters;
	[Tooltip("Урон blast в эпицентре. 0 — blast отключён.")]
	[SerializeField, Min(0f)] private float m_BlastDamageAtCenter;
	[SerializeField, Min(0f)] private float m_BlastMinDamage;
	[SerializeField] private AnimationCurve m_BlastDamageFalloff =
		new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
	[Tooltip("Минимальная доля дозы для normal blast-травмы (0..1).")]
	[SerializeField, Range(0f, 1f)] private float m_BlastNormalThreshold01 = 0.20f;
	[Tooltip("Доля дозы для severe blast-травмы (0..1).")]
	[SerializeField, Range(0f, 1f)] private float m_BlastSevereThreshold01 = 0.75f;
	[Tooltip("Множитель blast-урона по машинам. 1 — без изменений.")]
	[SerializeField, Min(0f)] private float m_VehicleBlastMultiplier = 1f;

	[Header("Fragment Armor")]
	[SerializeField, Min(0f)] private float m_FragmentArmorDamageOnBlock = UnitArmorCombatDesign.FragmentArmorDamageOnBlock;
	[SerializeField, Min(0f)] private float m_FragmentArmorDamageOnPenetration = UnitArmorCombatDesign.FragmentArmorDamageOnPenetration;

	[Header("Layers")]
	[Tooltip("Слои целей для overlap. Обычно Unit/Target/Vehicle/Default.")]
	[SerializeField] private LayerMask m_TargetLayers = (1 << 0) | (1 << 6) | (1 << 7) | (1 << 8) | (1 << 9) | (1 << 10) | (1 << 11) | (1 << 12);
	[Tooltip("Слои мировой геометрии для LOS. Юниты и машины сюда не входят.")]
	[SerializeField] private LayerMask m_WorldOccluderLayers = (1 << 0) | (1 << 6) | (1 << 9);

	[Header("Blast Suppression")]
	[Tooltip("Радиус подавления (контузия). 0 — подавление выключено.")]
	[SerializeField, Min(0f)] private float m_SuppressionRadiusMeters = 10f;
	[Tooltip("Длительность подавления после взрыва (секунды).")]
	[SerializeField, Min(0f)] private float m_SuppressionSeconds = 2.5f;
	#endregion

	#region Public Properties
	public float RadiusMeters => Mathf.Max(0f, m_RadiusMeters);
	public float DamageAtCenter => Mathf.Max(0f, m_DamageAtCenter);
	public float MinDamage => Mathf.Max(0f, m_MinDamage);
	public DamageSourceType DamageSource => m_DamageSource;
	public DamageSourceType FragmentSource => m_DamageSource == DamageSourceType.Blunt
		? DamageSourceType.Blunt
		: DamageSourceType.Fragment;
	public float VehicleDamageMultiplier => Mathf.Max(0f, m_VehicleDamageMultiplier);
	public int MaxTargets => Mathf.Max(1, m_MaxTargets);
	public float SuppressionRadiusMeters => Mathf.Max(0f, m_SuppressionRadiusMeters);
	public float SuppressionSeconds => Mathf.Max(0f, m_SuppressionSeconds);

	public float BlastRadiusMeters => Mathf.Max(0f, m_BlastRadiusMeters);
	public float BlastDamageAtCenter => Mathf.Max(0f, m_BlastDamageAtCenter);
	public float BlastMinDamage => Mathf.Max(0f, m_BlastMinDamage);
	public float VehicleBlastMultiplier => Mathf.Max(0f, m_VehicleBlastMultiplier);
	public float BlastNormalThreshold01 => Mathf.Clamp01(m_BlastNormalThreshold01);
	public float BlastSevereThreshold01 => Mathf.Clamp(m_BlastSevereThreshold01, BlastNormalThreshold01, 1f);
	public float FragmentArmorDamageOnBlock => Mathf.Max(0f, m_FragmentArmorDamageOnBlock);
	public float FragmentArmorDamageOnPenetration => Mathf.Max(0f, m_FragmentArmorDamageOnPenetration);
	public LayerMask TargetLayers => m_TargetLayers;
	public LayerMask WorldOccluderLayers => m_WorldOccluderLayers;
	public bool BlastEnabled => BlastRadiusMeters > 0f && BlastDamageAtCenter > 0f;
	public float MaxRadiusMeters => Mathf.Max(RadiusMeters, BlastRadiusMeters);
	#endregion

	#region Public Methods
	public float EvaluateDamage(float _distanceMeters, float _radiusMeters, float _damageAtCenter, float _minDamage, AnimationCurve _curve)
	{
		if (_damageAtCenter <= 0f)
			return 0f;

		float radius = Mathf.Max(0f, _radiusMeters);
		if (radius <= 0f || _distanceMeters >= radius)
			return 0f;

		float normalized = Mathf.Clamp01(Mathf.Max(0f, _distanceMeters) / radius);
		float multiplier = 1f - normalized;
		if (_curve != null && _curve.length > 0)
			multiplier = _curve.Evaluate(normalized);

		float damage = _damageAtCenter * Mathf.Max(0f, multiplier);
		if (damage <= 0f)
			return 0f;

		return Mathf.Max(damage, _minDamage);
	}

	public float EvaluateDamage(float _distanceMeters)
	{
		return EvaluateDamage(_distanceMeters, RadiusMeters, DamageAtCenter, MinDamage, m_DamageFalloff);
	}

	public float EvaluateBlastDamage(float _distanceMeters)
	{
		return EvaluateDamage(
			_distanceMeters,
			BlastRadiusMeters,
			BlastDamageAtCenter,
			BlastMinDamage,
			m_BlastDamageFalloff);
	}

	public bool TryGetSuppressionSeconds(float _distanceMeters, out float _seconds)
	{
		_seconds = 0f;
		if (SuppressionSeconds <= 0f || SuppressionRadiusMeters <= 0f)
			return false;
		if (_distanceMeters > SuppressionRadiusMeters)
			return false;

		_seconds = SuppressionSeconds;
		return true;
	}
	#endregion
}

