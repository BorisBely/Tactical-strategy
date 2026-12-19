using UnityEngine;

[DisallowMultipleComponent]
public sealed class CampHomeMarker : MonoBehaviour
{
	[SerializeField, Min(0)] private int m_Index;
	[SerializeField, Min(0)] private int m_GroupIndex;

	public int Index => m_Index;
	public int GroupIndex => m_GroupIndex;

	public void Configure(int _index, int _groupIndex)
	{
		m_Index = Mathf.Max(0, _index);
		m_GroupIndex = Mathf.Max(0, _groupIndex);
	}

#if UNITY_EDITOR
	private void OnDrawGizmos()
	{
		Vector3 position = transform.position + Vector3.up * 0.15f;
		Gizmos.color = new Color(0.25f, 0.8f, 0.45f, 0.9f);
		Gizmos.DrawWireSphere(position, 0.45f);
		Gizmos.DrawLine(position, position + transform.forward * 0.8f);
	}
#endif
}
