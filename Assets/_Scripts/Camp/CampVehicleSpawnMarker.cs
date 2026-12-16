using UnityEngine;

[DisallowMultipleComponent]
public sealed class CampVehicleSpawnMarker : MonoBehaviour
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
		Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.95f);
		Gizmos.DrawWireSphere(position, 1.25f);
		Gizmos.DrawLine(position, position + transform.forward * 2.4f);
		Gizmos.DrawWireCube(position + Vector3.up * 0.05f, new Vector3(2.4f, 0.05f, 4.2f));
	}
#endif
}
