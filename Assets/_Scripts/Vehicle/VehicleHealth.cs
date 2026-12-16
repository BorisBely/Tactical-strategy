using System;
using UnityEngine;

/// <summary>
/// Минимальное здоровье машины для взрывного урона. При уничтожении машина глушится и теряет управление.
/// Полная модель повреждений (узлы, экипаж, пожар) — следующий этап.
/// </summary>
[DisallowMultipleComponent]
public sealed class VehicleHealth : MonoBehaviour, IExplosionDamageReceiver
{
	#region Serialized Fields
	[Header("Health")]
	[SerializeField, Min(1f)] private float m_MaxHealth = 500f;
	[Tooltip("Входящий множитель урона по корпусу. 1 — без изменений, меньше — крепче.")]
	[SerializeField, Min(0f)] private float m_IncomingDamageMultiplier = 1f;
	[SerializeField] private bool m_DestroyOnDeath = true;

	[Header("Destroyed")]
	[SerializeField] private GameObject m_DestroyedSmokePrefab;
	[SerializeField, Min(0f)] private float m_DestroyedSmokeLifetimeSeconds = 18f;

	[Header("Debug")]
	[SerializeField] private bool m_LogDamage;
	#endregion

	#region Public Properties
	public float MaxHealth => m_MaxHealth;
	public float CurrentHealth => m_CurrentHealth;
	public bool IsInvulnerable => m_Invulnerable;
	public bool IsDestroyed => m_IsDestroyed;
	public bool IsExplosionTargetAlive => !m_IsDestroyed && m_CurrentHealth > 0f;
	public Transform ExplosionTargetTransform => transform;
	#endregion

	#region Events
	public event Action<float> Damaged;
	public event Action Destroyed;
	#endregion

	#region Private Fields
	private float m_CurrentHealth;
	private bool m_IsDestroyed;
	private bool m_Invulnerable;
	private VehicleController m_Controller;
	private GameObject m_SpawnedSmoke;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		m_CurrentHealth = m_MaxHealth;
		if (m_Controller == null)
			m_Controller = GetComponent<VehicleController>();
	}
	#endregion

	#region Public Methods
	public void ApplyExplosionHit(ExplosionHit _hit)
	{
		float total = Mathf.Max(0f, _hit.FragmentDamage) + Mathf.Max(0f, _hit.BlastDamage);
		if (total <= 0f)
			return;

		ApplyDamage(total);
	}

	public void SetInvulnerable(bool _invulnerable)
	{
		m_Invulnerable = _invulnerable;
	}

	public void ApplyDamage(float _damage)
	{
		if (m_Invulnerable || m_IsDestroyed || _damage <= 0f)
			return;

		float applied = Mathf.Max(0f, _damage) * Mathf.Max(0f, m_IncomingDamageMultiplier);
		if (applied <= 0f)
			return;

		m_CurrentHealth = Mathf.Max(0f, m_CurrentHealth - applied);
		Damaged?.Invoke(applied);
		LogDamage($"damage={applied:F1} hp={m_CurrentHealth:F0}/{m_MaxHealth:F0}");

		if (m_CurrentHealth <= 0f)
			EnterDestroyed();
	}

	public void ResetHealth()
	{
		m_CurrentHealth = m_MaxHealth;
		m_IsDestroyed = false;
		enabled = true;
		if (m_SpawnedSmoke != null)
		{
			Destroy(m_SpawnedSmoke);
			m_SpawnedSmoke = null;
		}
	}

	public void RestoreState(float _currentHealth, float _maxHealth, bool _isDestroyed)
	{
		m_MaxHealth = Mathf.Max(1f, _maxHealth);
		m_CurrentHealth = Mathf.Clamp(_currentHealth, 0f, m_MaxHealth);
		m_IsDestroyed = _isDestroyed || m_CurrentHealth <= 0f;
	}
	#endregion

	#region Private Methods
	private void EnterDestroyed()
	{
		if (m_IsDestroyed)
			return;

		m_IsDestroyed = true;
		if (m_Controller == null)
			m_Controller = GetComponent<VehicleController>();

		if (m_Controller != null)
		{
			m_Controller.HardStop();
			m_Controller.ClearOrders();
			m_Controller.ClearMovePreview();
			if (m_Controller.Brain != null)
			{
				m_Controller.Brain.StopEngine();
				m_Controller.Brain.SetControlActive(false);
			}
		}

		SpawnDestroyedSmoke();
		LogDamage("destroyed");
		Destroyed?.Invoke();

		if (m_DestroyOnDeath)
			enabled = false;
	}

	private void SpawnDestroyedSmoke()
	{
		if (m_DestroyedSmokePrefab == null || m_SpawnedSmoke != null)
			return;

		m_SpawnedSmoke = Instantiate(
			m_DestroyedSmokePrefab,
			transform.position,
			Quaternion.identity,
			transform);
		Destroy(m_SpawnedSmoke, Mathf.Max(0.1f, m_DestroyedSmokeLifetimeSeconds));
	}

	private void LogDamage(string _message)
	{
		if (!m_LogDamage)
			return;
		Debug.Log($"[Машина] {name} {_message}", this);
	}
	#endregion
}
