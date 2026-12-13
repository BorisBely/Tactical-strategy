using UnityEngine;

/// <summary>
/// Настройки выбора оружия AI. Общий профиль, не создаёт новый компонент на юните.
/// </summary>
[CreateAssetMenu(fileName = "AICombatWeaponProfile", menuName = "Polygone/AI/Combat Weapon Profile", order = 20)]
public sealed class AICombatWeaponProfile : ScriptableObject
{
	private static AICombatWeaponProfile s_Default;

	[Header("Primary")]
	[Tooltip("Запас эффективной дальности основного оружия (1.15 = +15%).")]
	[SerializeField, Min(1f)] private float m_PrimaryRangeSlack = 1.15f;

	[Header("Grenades")]
	[SerializeField, Min(1f)] private float m_ClusterRadiusMeters = 7f;
	[SerializeField, Min(1f)] private float m_GrenadeMinSelfDistanceMeters = 9f;
	[SerializeField, Min(0f)] private float m_SingleGrenadeCooldownMinSeconds = 8f;
	[SerializeField, Min(0f)] private float m_SingleGrenadeCooldownMaxSeconds = 12f;
	[SerializeField, Range(0f, 1f)] private float m_SingleGrenadeChance = 0.35f;
	[SerializeField, Min(1)] private int m_GrenadePerTargetLimit = 1;
	[SerializeField, Min(1)] private int m_ClusterGrenadePerTargetLimit = 2;
	[SerializeField, Min(0f)] private float m_FailedAttemptCooldownSeconds = 2.5f;
	[SerializeField, Min(1)] private int m_ClusterOverlapCapacity = 32;

	[Header("Rocket Launcher")]
	[SerializeField, Min(1f)] private float m_RocketMinRangeMeters = 12f;
	[SerializeField, Min(0f)] private float m_RocketBackblastMeters = 3f;
	[SerializeField, Min(0.1f)] private float m_RocketTrajectoryCheckRadius = 0.12f;

	private static AICombatWeaponProfile Default
	{
		get
		{
			if (s_Default == null)
			{
				s_Default = CreateInstance<AICombatWeaponProfile>();
				s_Default.hideFlags = HideFlags.HideAndDontSave;
			}

			return s_Default;
		}
	}

	public static AICombatWeaponProfile Resolve(AICombatWeaponProfile _profile)
	{
		return _profile != null ? _profile : Default;
	}

	public float PrimaryRangeSlack => Mathf.Max(1f, m_PrimaryRangeSlack);
	public float ClusterRadiusMeters => Mathf.Max(1f, m_ClusterRadiusMeters);
	public float GrenadeMinSelfDistanceMeters => Mathf.Max(1f, m_GrenadeMinSelfDistanceMeters);
	public float SingleGrenadeCooldownMinSeconds => Mathf.Max(0f, m_SingleGrenadeCooldownMinSeconds);
	public float SingleGrenadeCooldownMaxSeconds =>
		Mathf.Max(SingleGrenadeCooldownMinSeconds, m_SingleGrenadeCooldownMaxSeconds);
	public float SingleGrenadeChance => Mathf.Clamp01(m_SingleGrenadeChance);
	public int GrenadePerTargetLimit => Mathf.Max(1, m_GrenadePerTargetLimit);
	public int ClusterGrenadePerTargetLimit => Mathf.Max(1, m_ClusterGrenadePerTargetLimit);
	public float FailedAttemptCooldownSeconds => Mathf.Max(0f, m_FailedAttemptCooldownSeconds);
	public int ClusterOverlapCapacity => Mathf.Max(1, m_ClusterOverlapCapacity);
	public float RocketMinRangeMeters => Mathf.Max(1f, m_RocketMinRangeMeters);
	public float RocketBackblastMeters => Mathf.Max(0f, m_RocketBackblastMeters);
	public float RocketTrajectoryCheckRadius => Mathf.Max(0.01f, m_RocketTrajectoryCheckRadius);
}
