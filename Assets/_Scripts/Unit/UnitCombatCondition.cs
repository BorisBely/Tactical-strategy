using UnityEngine;

/// <summary>
/// Runtime-состояние юнита: флаги травм из snapshot, множители прицеливания/отдачи и подавление.
/// </summary>
[DisallowMultipleComponent]
public sealed class UnitCombatCondition : MonoBehaviour
{
	#region Serialized Fields
	[Header("Runtime State")]
	[SerializeField] private bool m_ArmsWounded;
	[SerializeField] private bool m_LegsWounded;
	[SerializeField] private bool m_HeavyPain;
	[SerializeField] private bool m_Suppressed;

	[Header("Legacy Penalties (fallback when no injury snapshot)")]
	[SerializeField, Min(0.01f)] private float m_ArmsWoundedDispersionMultiplier = 1.35f;
	[SerializeField, Min(0.01f)] private float m_ArmsWoundedAimTimeMultiplier = 1.25f;
	[SerializeField, Min(0.01f)] private float m_LegsWoundedMovingAimTimeMultiplier = 1.2f;
	[SerializeField, Min(0.01f)] private float m_HeavyPainDispersionMultiplier = 1.2f;
	[SerializeField, Min(0.01f)] private float m_HeavyPainAimTimeMultiplier = 1.15f;
	[SerializeField, Min(0.01f)] private float m_SuppressedDispersionMultiplier = 1.15f;
	[SerializeField, Min(0.01f)] private float m_SuppressedAimTimeMultiplier = 1.2f;

	[Header("Recoil Penalties")]
	[SerializeField, Min(0.01f)] private float m_ArmsWoundedRecoilAddedMultiplier = 1.25f;
	[SerializeField, Min(0.01f)] private float m_ArmsWoundedRecoilRecoveryMultiplier = 0.85f;
	[SerializeField, Min(0.01f)] private float m_HeavyPainRecoilAddedMultiplier = 1.1f;
	[SerializeField, Min(0.01f)] private float m_HeavyPainRecoilRecoveryMultiplier = 0.9f;

	[Header("Ready Stamina Exhaustion")]
	[SerializeField, Min(0.01f)] private float m_ReadyStaminaDispersionMultiplier = 1.2f;
	[SerializeField, Min(0.01f)] private float m_ReadyStaminaRecoilMultiplier = 1.5f;
	#endregion

	#region Private Fields
	private bool m_IsReadyStaminaExhausted;
	private float m_SuppressedUntil;

	private float m_InjuryDispersionMultiplier = 1f;
	private float m_InjuryAimTimeMultiplier = 1f;
	private float m_InjuryRecoilAddedMultiplier = 1f;
	private float m_InjuryRecoilRecoveryMultiplier = 1f;
	private bool m_HasInjurySnapshot;
	#endregion

	#region Public Properties
	public bool ArmsWounded => m_ArmsWounded;
	public bool LegsWounded => m_LegsWounded;
	public bool HeavyPain => m_HeavyPain;
	public bool Suppressed => m_Suppressed;
	public float InjuryDispersionMultiplier => m_InjuryDispersionMultiplier;
	public float InjuryAimTimeMultiplier => m_InjuryAimTimeMultiplier;
	public float InjuryRecoilAddedMultiplier => m_InjuryRecoilAddedMultiplier;
	public float InjuryRecoilRecoveryMultiplier => m_InjuryRecoilRecoveryMultiplier;
	public bool HasInjurySnapshot => m_HasInjurySnapshot;
	#endregion

	#region Unity Lifecycle
	private void Update()
	{
		if (!m_Suppressed || m_SuppressedUntil <= 0f)
			return;
		if (Time.time < m_SuppressedUntil)
			return;

		m_Suppressed = false;
		m_SuppressedUntil = 0f;
	}
	#endregion

	#region Public Methods
	public void ApplyInjuryEffects(in UnitInjuryEffects _effects)
	{
		m_HasInjurySnapshot = true;
		m_ArmsWounded = _effects.ArmsWounded;
		m_LegsWounded = _effects.LegsWounded;
		m_HeavyPain = _effects.HeavyPain;
		m_InjuryDispersionMultiplier = Mathf.Max(0.01f, _effects.DispersionMultiplier);
		m_InjuryAimTimeMultiplier = Mathf.Max(0.01f, _effects.AimTimeMultiplier);
		m_InjuryRecoilAddedMultiplier = Mathf.Max(0.01f, _effects.RecoilAddedMultiplier);
		m_InjuryRecoilRecoveryMultiplier = Mathf.Max(0.01f, _effects.RecoilRecoveryMultiplier);
	}

	public void SetInjuryFlags(bool _armsWounded, bool _legsWounded, bool _heavyPain)
	{
		m_HasInjurySnapshot = true;
		m_ArmsWounded = _armsWounded;
		m_LegsWounded = _legsWounded;
		m_HeavyPain = _heavyPain;
	}

	public void SetInjuryMultipliers(float _dispersion, float _aimTime, float _recoilAdded, float _recoilRecovery)
	{
		m_HasInjurySnapshot = true;
		m_InjuryDispersionMultiplier = Mathf.Max(0.01f, _dispersion);
		m_InjuryAimTimeMultiplier = Mathf.Max(0.01f, _aimTime);
		m_InjuryRecoilAddedMultiplier = Mathf.Max(0.01f, _recoilAdded);
		m_InjuryRecoilRecoveryMultiplier = Mathf.Max(0.01f, _recoilRecovery);
	}

	public void ResetInjuryFlags()
	{
		m_HasInjurySnapshot = true;
		m_ArmsWounded = false;
		m_LegsWounded = false;
		m_HeavyPain = false;
		m_InjuryDispersionMultiplier = 1f;
		m_InjuryAimTimeMultiplier = 1f;
		m_InjuryRecoilAddedMultiplier = 1f;
		m_InjuryRecoilRecoveryMultiplier = 1f;
	}

	public void SetReadyStaminaExhausted(bool _exhausted)
	{
		m_IsReadyStaminaExhausted = _exhausted;
	}

	/// <summary>Legacy setter kept for external callers; injury controller owns injury flags.</summary>
	public void SetArmsWounded(bool _value)
	{
		m_ArmsWounded = _value;
	}

	public void SetLegsWounded(bool _value)
	{
		m_LegsWounded = _value;
	}

	public void SetHeavyPain(bool _value)
	{
		m_HeavyPain = _value;
	}

	public void SetSuppressed(bool _value)
	{
		m_Suppressed = _value;
		m_SuppressedUntil = 0f;
	}

	/// <summary>Подавление на время (взрыв, контузия). Повторный вызов продлевает.</summary>
	public void Suppress(float _seconds)
	{
		if (_seconds <= 0f)
			return;

		m_Suppressed = true;
		m_SuppressedUntil = Mathf.Max(m_SuppressedUntil, Time.time + _seconds);
	}

	public float GetDispersionMultiplier()
	{
		float multiplier = ResolveInjuryDispersion();
		if (m_Suppressed)
			multiplier *= m_SuppressedDispersionMultiplier;
		if (m_IsReadyStaminaExhausted)
			multiplier *= m_ReadyStaminaDispersionMultiplier;
		return Mathf.Max(0.01f, multiplier);
	}

	public float GetAimTimeMultiplier(bool _isMoving)
	{
		float multiplier = ResolveInjuryAimTime();
		if (m_Suppressed)
			multiplier *= m_SuppressedAimTimeMultiplier;
		return Mathf.Max(0.01f, multiplier);
	}

	public float GetRecoilAddedMultiplier()
	{
		float multiplier = ResolveInjuryRecoilAdded();
		if (m_IsReadyStaminaExhausted)
			multiplier *= m_ReadyStaminaRecoilMultiplier;
		return Mathf.Max(0.01f, multiplier);
	}

	public float GetRecoilRecoveryMultiplier()
	{
		float multiplier = ResolveInjuryRecoilRecovery();
		return Mathf.Max(0.01f, multiplier);
	}

	private float ResolveInjuryDispersion()
	{
		if (m_HasInjurySnapshot)
			return m_InjuryDispersionMultiplier;

		float multiplier = 1f;
		if (m_ArmsWounded)
			multiplier *= m_ArmsWoundedDispersionMultiplier;
		if (m_HeavyPain)
			multiplier *= m_HeavyPainDispersionMultiplier;
		return multiplier;
	}

	private float ResolveInjuryAimTime()
	{
		if (m_HasInjurySnapshot)
			return m_InjuryAimTimeMultiplier;

		float multiplier = 1f;
		if (m_ArmsWounded)
			multiplier *= m_ArmsWoundedAimTimeMultiplier;
		if (m_HeavyPain)
			multiplier *= m_HeavyPainAimTimeMultiplier;
		return multiplier;
	}

	private float ResolveInjuryRecoilAdded()
	{
		if (m_HasInjurySnapshot)
			return m_InjuryRecoilAddedMultiplier;

		float multiplier = 1f;
		if (m_ArmsWounded)
			multiplier *= m_ArmsWoundedRecoilAddedMultiplier;
		if (m_HeavyPain)
			multiplier *= m_HeavyPainRecoilAddedMultiplier;
		return multiplier;
	}

	private float ResolveInjuryRecoilRecovery()
	{
		if (m_HasInjurySnapshot)
			return m_InjuryRecoilRecoveryMultiplier;

		float multiplier = 1f;
		if (m_ArmsWounded)
			multiplier *= m_ArmsWoundedRecoilRecoveryMultiplier;
		if (m_HeavyPain)
			multiplier *= m_HeavyPainRecoilRecoveryMultiplier;
		return multiplier;
	}
	#endregion
}
