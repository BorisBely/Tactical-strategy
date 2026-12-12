using UnityEngine;

/// <summary>
/// Данные взрыва: радиус, затухание урона, источник повреждения и подавление.
/// Общий профиль для гранат, РПГ и автоматического гранатомёта.
/// </summary>
[CreateAssetMenu(fileName = "ExplosionProfile", menuName = "Polygone/Combat/Explosion Profile", order = 2)]
public sealed class ExplosionProfile : ScriptableObject
{
	#region Serialized Fields
	[Header("Damage")]
	[Tooltip("Радиус поражающего действия осколков (метры).")]
	[SerializeField, Min(0.1f)] private float m_RadiusMeters = 7f;
	[Tooltip("Урон в эпицентре до затухания.")]
	[SerializeField, Min(0f)] private float m_DamageAtCenter = 120f;
	[Tooltip("Нижний порог урона внутри радиуса. 0 — без порога.")]
	[SerializeField, Min(0f)] private float m_MinDamage = 0f;
	[Tooltip("Затухание по нормализованной дистанции 0..1 (1 = эпицентр).")]
	[SerializeField] private AnimationCurve m_DamageFalloff =
		new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
	[Tooltip("Тип повреждения для таблицы травм и защиты бронёй.")]
	[SerializeField] private DamageSourceType m_DamageSource = DamageSourceType.Fragment;
	[Tooltip("Множитель урона по машинам. 1 — без изменений.")]
	[SerializeField, Min(0f)] private float m_VehicleDamageMultiplier = 1f;
	[Tooltip("Предохранитель от лавины целей на один взрыв.")]
	[SerializeField, Min(1)] private int m_MaxTargets = 64;

	[Header("Blast Suppression")]
	[Tooltip("Радиус подавления (контузия). 0 — подавление выключено.")]
	[SerializeField, Min(0f)] private float m_SuppressionRadiusMeters = 10f;
	[Tooltip("Длительность подавления после взрыва (секунды).")]
	[SerializeField, Min(0f)] private float m_SuppressionSeconds = 2.5f;
	#endregion

	#region Public Properties
	public float RadiusMeters => Mathf.Max(0.1f, m_RadiusMeters);
	public float DamageAtCenter => Mathf.Max(0f, m_DamageAtCenter);
	public float MinDamage => Mathf.Max(0f, m_MinDamage);
	public DamageSourceType DamageSource => m_DamageSource;
	public float VehicleDamageMultiplier => Mathf.Max(0f, m_VehicleDamageMultiplier);
	public int MaxTargets => Mathf.Max(1, m_MaxTargets);
	public float SuppressionRadiusMeters => Mathf.Max(0f, m_SuppressionRadiusMeters);
	public float SuppressionSeconds => Mathf.Max(0f, m_SuppressionSeconds);
	#endregion

	#region Public Methods
	public float EvaluateDamage(float _distanceMeters)
	{
		float radius = RadiusMeters;
		if (_distanceMeters >= radius)
			return 0f;

		float normalized = Mathf.Clamp01(Mathf.Max(0f, _distanceMeters) / radius);
		float multiplier = 1f - normalized;
		if (m_DamageFalloff != null && m_DamageFalloff.length > 0)
			multiplier = m_DamageFalloff.Evaluate(normalized);

		float damage = DamageAtCenter * Mathf.Max(0f, multiplier);
		if (damage <= 0f)
			return 0f;

		return Mathf.Max(damage, MinDamage);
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
