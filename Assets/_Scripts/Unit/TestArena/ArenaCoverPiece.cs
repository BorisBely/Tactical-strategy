using UnityEngine;

/// <summary>
/// Identifies a primitive cover piece built by CoverTestArenaBuilder and pinned by ArenaCoverSpecTests.
/// </summary>
[DisallowMultipleComponent]
public sealed class ArenaCoverPiece : MonoBehaviour
{
	public enum Kind
	{
		StandingAimFence = 0,
		StandingFence = 1,
		TallWall = 2,
		WallDoor = 3,
		WallWindow = 4,
		Corner = 5,
		Perimeter = 6,
		Obstacle = 7,
		Vehicle = 8,
		Partial = 9,
		Column = 10
	}

	[SerializeField] private Kind m_Kind;
	[SerializeField] private float m_Height;
	[SerializeField] private float m_Width;
	[SerializeField] private float m_Thickness;

	public Kind PieceKind => m_Kind;
	public float Height => m_Height;
	public float Width => m_Width;
	public float Thickness => m_Thickness;

	public void Configure(Kind _kind, float _height, float _width, float _thickness)
	{
		m_Kind = _kind;
		m_Height = _height;
		m_Width = _width;
		m_Thickness = _thickness;
	}
}
