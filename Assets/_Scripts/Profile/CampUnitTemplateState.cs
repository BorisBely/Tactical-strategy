using UnityEngine;

[DisallowMultipleComponent]
public sealed class CampUnitTemplateState : MonoBehaviour
{
	[SerializeField] private string m_TemplateId;
	[SerializeField] private int m_LastSyncedTemplateRevision;
	[SerializeField] private bool m_HasManualOverrides;

	public string TemplateId => m_TemplateId;
	public int LastSyncedTemplateRevision => m_LastSyncedTemplateRevision;
	public bool HasManualOverrides => m_HasManualOverrides;

	public void SetTemplateId(string _templateId)
	{
		m_TemplateId = string.IsNullOrWhiteSpace(_templateId) ? null : _templateId;
	}

	public void SetLastSyncedTemplateRevision(int _revision)
	{
		m_LastSyncedTemplateRevision = _revision;
	}

	public void SetHasManualOverrides(bool _hasManualOverrides)
	{
		m_HasManualOverrides = _hasManualOverrides;
	}

	public static CampUnitTemplateState GetOrCreate(GameObject _unitRoot)
	{
		if (_unitRoot == null)
			return null;

		if (!_unitRoot.TryGetComponent(out CampUnitTemplateState state))
			state = _unitRoot.AddComponent<CampUnitTemplateState>();

		return state;
	}
}
