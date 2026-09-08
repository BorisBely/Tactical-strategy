using UnityEngine;

/// <summary>
/// #15B.2 last committed tactical candidate. Used only for fallback / stability, not Fire.
/// </summary>
[DisallowMultipleComponent]
public sealed class UnitRankFallbackState : MonoBehaviour
{
	#region Private Fields
	private int m_CurrentCandidateId;
	private int m_PreviousCandidateId;
	#endregion

	#region Public Properties
	public int CurrentCandidateId => m_CurrentCandidateId;

	public int PreviousCandidateId => m_PreviousCandidateId;
	#endregion

	#region Public Methods
	public bool NoteSelected(int _candidateId)
	{
		if (_candidateId == 0)
			return false;

		bool oscillation = m_PreviousCandidateId == _candidateId &&
		                   m_CurrentCandidateId != 0 &&
		                   m_CurrentCandidateId != _candidateId;
		if (_candidateId != m_CurrentCandidateId)
		{
			m_PreviousCandidateId = m_CurrentCandidateId;
			m_CurrentCandidateId = _candidateId;
		}

		return oscillation;
	}
	#endregion
}
