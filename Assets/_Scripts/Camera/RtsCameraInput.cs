using UnityEngine;

public enum RtsCameraMode
{
	Pan,
	Fly,
}

public struct RtsCameraInput
{
	public Vector2 Move;
	public Vector2 LookDegrees;
	public float Scroll;
	public Vector3 ZoomAnchor;
	public bool ZoomToCursor;
	public float RotateAxis;
	public RtsCameraMode Mode;
	public bool RotateHeld;
	public bool FastForward;
}
