using UnityEngine;

[DisallowMultipleComponent]
public sealed class CampUnitSpawnMarker : MonoBehaviour
{
	[SerializeField, Min(0)] private int m_Index;

	public int Index => m_Index;

	public void SetIndex(int _index)
	{
		m_Index = Mathf.Max(0, _index);
	}

#if UNITY_EDITOR
	private void OnDrawGizmos()
	{
		Vector3 position = transform.position + Vector3.up * 0.15f;
		Gizmos.color = new Color(0.1f, 0.85f, 1f, 0.9f);
		Gizmos.DrawWireSphere(position, 0.55f);
		Gizmos.DrawLine(position, position + transform.forward * 0.9f);
		Gizmos.DrawWireCube(position + Vector3.up * 0.05f, new Vector3(1.2f, 0.05f, 1.2f));
	}
#endif
}
