using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Gizmo drawing of ProtectionZones and CoverSlots for the stage 2 demo/inspector.
/// Editor/debug only; callers gate on toggles, caps and PerformanceIsolation.DisableDebugDraw.
/// </summary>
public static class CoverSlotDebugDraw
{
	#region Public Methods
	public static Color PeekColor(CoverPeekKind _kind)
	{
		switch (_kind)
		{
			case CoverPeekKind.CrouchOver:
				return new Color(1f, 0.85f, 0.2f, 1f);
			case CoverPeekKind.OverTop:
				return new Color(0.2f, 0.85f, 1f, 1f);
			case CoverPeekKind.SideLeft:
				return new Color(0.25f, 0.95f, 0.65f, 1f);
			case CoverPeekKind.SideRight:
				return new Color(1f, 0.55f, 0.15f, 1f);
			case CoverPeekKind.Window:
				return new Color(0.45f, 0.95f, 1f, 1f);
			default:
				return new Color(0.85f, 0.85f, 0.85f, 1f);
		}
	}

	public static string FormatSlotLabel(in CoverSlot _slot, CoverSlotState _state)
	{
		return "Z" + _slot.ZoneId +
		       ( _slot.IsFallback ? " fallback" : " s" + _slot.SlotOrdinal) +
		       " " + _slot.ZoneType +
		       " " + _slot.Peek.Kind +
		       " " + _slot.Peek.Stance +
		       " " + _slot.Peek.PoseId +
		       " " + _state;
	}

	public static void DrawSlot(in CoverSlot _slot, bool _peek, bool _hide, bool _label, int _labelBudget)
	{
		Vector3 peekPosition = _slot.Peek.Position + Vector3.up * 0.05f;
		if (_peek)
		{
			Gizmos.color = PeekColor(_slot.Peek.Kind);
			Gizmos.DrawWireSphere(peekPosition, 0.16f);
			Gizmos.DrawLine(peekPosition, _slot.Peek.ObservationPoint);
			Gizmos.color = new Color(1f, 0.3f, 0.25f, 1f);
			Gizmos.DrawLine(peekPosition, _slot.Peek.MuzzlePoint);
			Vector3 direction = _slot.Peek.Direction;
			direction.y = 0f;
			if (direction.sqrMagnitude > 0.0001f)
			{
				Gizmos.color = new Color(1f, 1f, 1f, 0.9f);
				Gizmos.DrawLine(peekPosition + Vector3.up * 0.1f, peekPosition + Vector3.up * 0.1f + direction.normalized * 0.6f);
			}
		}

		if (_hide)
		{
			Vector3 hidePosition = _slot.Hide.Position + Vector3.up * 0.05f;
			Gizmos.color = new Color(0.9f, 0.25f, 0.9f, 1f);
			Gizmos.DrawWireCube(hidePosition, new Vector3(0.22f, 0.12f, 0.22f));
			Gizmos.DrawLine(hidePosition, hidePosition + Vector3.up * 1.1f);
		}

#if UNITY_EDITOR
		if (_label && _labelBudget > 0)
		{
			Handles.color = Color.white;
			Handles.Label(peekPosition + Vector3.up * 1.95f, FormatSlotLabel(_slot, CoverSlotState.Free));
		}
#endif
	}

#if UNITY_EDITOR
	public static void DrawZoneLabel(ProtectionZone _zone)
	{
		if (_zone == null)
			return;
		Handles.color = Color.white;
		Handles.Label(_zone.Center + Vector3.up * 2.1f, ProtectionZoneVisual.FormatLabel(_zone.ZoneId, _zone.GeometryType));
	}
#endif
	#endregion
}
