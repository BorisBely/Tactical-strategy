using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CampUnitIdentity : MonoBehaviour
{
	[SerializeField] private string m_UnitId;

	public string UnitId => m_UnitId;

	public string EnsureUnitId()
	{
		if (string.IsNullOrWhiteSpace(m_UnitId))
			m_UnitId = Guid.NewGuid().ToString("N");

		return m_UnitId;
	}

	public void SetUnitId(string _unitId)
	{
		m_UnitId = string.IsNullOrWhiteSpace(_unitId) ? null : _unitId;
	}

	public static CampUnitIdentity GetOrCreate(GameObject _unitRoot)
	{
		if (_unitRoot == null)
			return null;

		if (!_unitRoot.TryGetComponent(out CampUnitIdentity identity))
			identity = _unitRoot.AddComponent<CampUnitIdentity>();

		return identity;
	}
}
