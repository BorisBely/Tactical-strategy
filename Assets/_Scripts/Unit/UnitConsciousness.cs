using System;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(UnitStabilizedUnconsciousPoseController))]
public sealed class UnitConsciousness : MonoBehaviour
{
	#region Events
	public event Action<bool> ConsciousnessChanged;
	public event Action<bool> CombatIncapacitationChanged;
	#endregion

	#region Serialized Fields
	[SerializeField] private UnitRagdollController m_RagdollController;
	[SerializeField] private bool m_IsConscious = true;
	[SerializeField] private bool m_IsCombatIncapacitated;
	private UnitHealth m_Health;
	#endregion

	#region Public Properties
	public bool IsConscious => m_IsConscious;
	public bool IsCombatIncapacitated => m_IsCombatIncapacitated;
	public bool CanAct => m_IsConscious && !m_IsCombatIncapacitated;
	public bool IsTargetable
	{
		get
		{
			ResolveReferences();
			return CanAct && (m_Health == null || !m_Health.IsDead);
		}
	}
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		ResolveReferences();
		bool shouldRagdoll = !m_IsConscious || m_IsCombatIncapacitated;
		if (m_RagdollController != null && m_RagdollController.IsRagdollActive != shouldRagdoll)
			m_RagdollController.SetRagdollActive(shouldRagdoll);
	}
	#endregion

	#region Public Methods
	public void EnterUnconscious()
	{
		EnterUnconscious(Vector3.zero);
	}

	public void EnterUnconscious(Vector3 _impulse)
	{
		SetConscious(false, _impulse);
	}

	public void EnterUnconscious(DamageHitInfo _hitInfo, UnitRagdollController.RagdollFallProfile _fallProfile)
	{
		SetConscious(false, _hitInfo, _fallProfile);
	}

	public void WakeUp()
	{
		ResolveReferences();
		if (m_Health != null && m_Health.IsDead)
			return;
		SetConscious(true, Vector3.zero);
	}

	public void RestoreProfileState(bool _isConscious, bool _isCombatIncapacitated)
	{
		m_IsConscious = _isConscious;
		m_IsCombatIncapacitated = _isCombatIncapacitated;
	}

	public void EnterCombatIncapacitated()
	{
		EnterCombatIncapacitated(Vector3.zero);
	}

	public void EnterCombatIncapacitated(Vector3 _impulse)
	{
		SetCombatIncapacitated(true, _impulse);
	}

	public void EnterCombatIncapacitated(
		DamageHitInfo _hitInfo,
		UnitRagdollController.RagdollFallProfile _fallProfile)
	{
		ResolveReferences();
		if ((m_Health != null && m_Health.IsDead) || m_IsCombatIncapacitated)
			return;

		m_IsCombatIncapacitated = true;
		if (m_RagdollController != null)
			m_RagdollController.SetRagdollActive(true, _hitInfo, _fallProfile);
		CombatIncapacitationChanged?.Invoke(true);
	}

	public void ClearCombatIncapacitation()
	{
		SetCombatIncapacitated(false, Vector3.zero);
	}

	public static bool IsTargetableTarget(Transform _target)
	{
		if (_target == null)
			return false;

		// GetComponent<T>() allocates in this runtime; TryGetComponent is the
		// allocation-free path used by the facing/TargetEngageability hot path.
		_target.TryGetComponent(out UnitConsciousness consciousness);
		return consciousness == null || consciousness.IsTargetable;
	}
	#endregion

	#region Private Methods
	private void SetConscious(bool _isConscious, Vector3 _impulse)
	{
		if (m_IsConscious == _isConscious)
			return;

		ResolveReferences();
		m_IsConscious = _isConscious;

		if (m_RagdollController != null)
			m_RagdollController.SetRagdollActive(!_isConscious || m_IsCombatIncapacitated, _impulse);

		ConsciousnessChanged?.Invoke(m_IsConscious);
	}

	private void SetConscious(bool _isConscious, DamageHitInfo _hitInfo, UnitRagdollController.RagdollFallProfile _fallProfile)
	{
		if (m_IsConscious == _isConscious)
			return;

		ResolveReferences();
		m_IsConscious = _isConscious;

		if (m_RagdollController != null)
		{
			bool shouldRagdoll = !_isConscious || m_IsCombatIncapacitated;
			m_RagdollController.SetRagdollActive(shouldRagdoll, _hitInfo, _fallProfile);
		}

		ConsciousnessChanged?.Invoke(m_IsConscious);
	}

	private void SetCombatIncapacitated(bool _isIncapacitated, Vector3 _impulse)
	{
		if (m_IsCombatIncapacitated == _isIncapacitated)
			return;

		ResolveReferences();
		if (_isIncapacitated && m_Health != null && m_Health.IsDead)
			return;

		m_IsCombatIncapacitated = _isIncapacitated;
		if (m_RagdollController != null)
			m_RagdollController.SetRagdollActive(!m_IsConscious || _isIncapacitated, _impulse);
		CombatIncapacitationChanged?.Invoke(m_IsCombatIncapacitated);
	}

	private void ResolveReferences()
	{
		if (m_RagdollController == null)
			m_RagdollController = GetComponent<UnitRagdollController>();
		if (m_Health == null)
			m_Health = GetComponent<UnitHealth>() ?? GetComponentInParent<UnitHealth>();
	}
	#endregion

#if UNITY_EDITOR
	#region Editor Debug
	[ContextMenu("Debug: Enter Unconscious")]
	private void DebugEnterUnconscious()
	{
		EnterUnconscious();
	}

	[ContextMenu("Debug: Wake Up")]
	private void DebugWakeUp()
	{
		WakeUp();
	}

	[ContextMenu("Debug: Enter Combat Incapacitated")]
	private void DebugEnterCombatIncapacitated()
	{
		EnterCombatIncapacitated();
	}

	[ContextMenu("Debug: Clear Combat Incapacitation")]
	private void DebugClearCombatIncapacitation()
	{
		ClearCombatIncapacitation();
	}
	#endregion
#endif
}
