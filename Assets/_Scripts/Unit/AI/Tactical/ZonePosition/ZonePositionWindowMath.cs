using UnityEngine;

/// <summary>
/// #13.2D.7 Window semantics. Window = Opening + TacticalTransparent pane/frame.
/// Not new gap geometry. Capabilities are flags, not Fire / G6 / AimPoint.
/// </summary>
public static class ZonePositionWindowMath
{
	#region Public Methods
	public static bool HasOpeningMetadata(ProtectionZone _zone)
	{
		return ZonePositionOpeningMath.HasDedicatedOpeningFields(_zone);
	}

	public static bool HasTransparentPane(ProtectionZone _zone)
	{
		return _zone != null && _zone.HasTransparentPane;
	}

	public static bool HasBlockingFrame(ProtectionZone _zone)
	{
		return _zone != null && _zone.HasFrame;
	}

	public static bool CanObserveThrough(ProtectionZone _zone)
	{
		return _zone != null &&
		       (_zone.Capabilities & ProtectionCapabilities.CanObserveThrough) != 0;
	}

	public static bool CanFireThrough(ProtectionZone _zone)
	{
		return _zone != null &&
		       (_zone.Capabilities & ProtectionCapabilities.CanFireThrough) != 0;
	}

	/// <summary>
	/// Runtime kind from Opening metadata + pane. Glass on a Wall stays Wall.
	/// Does not mutate bake.
	/// </summary>
	public static ProtectionZoneType Classify(ProtectionZone _zone)
	{
		if (_zone == null)
			return ProtectionZoneType.Wall;
		if (!HasOpeningMetadata(_zone))
			return _zone.GeometryType;
		return HasTransparentPane(_zone) ? ProtectionZoneType.Window : ProtectionZoneType.Opening;
	}

	public static bool IsWindow(ProtectionZone _zone)
	{
		return Classify(_zone) == ProtectionZoneType.Window;
	}

	public static bool HasBakeGeometry(ProtectionZone _zone)
	{
		return _zone != null &&
		       _zone.GeometryType == ProtectionZoneType.Window &&
		       HasOpeningMetadata(_zone);
	}

	public static bool PreservesOpeningCenter(ProtectionZone _window, ProtectionZone _opening)
	{
		if (_window == null || _opening == null)
			return false;
		return _window.OpeningCenter == _opening.OpeningCenter;
	}

	public static bool PreservesOpeningAxis(ProtectionZone _window, ProtectionZone _opening)
	{
		if (_window == null || _opening == null)
			return false;
		return _window.OpeningAxis == _opening.OpeningAxis;
	}

	public static bool PreservesOpeningWidth(ProtectionZone _window, ProtectionZone _opening)
	{
		if (_window == null || _opening == null)
			return false;
		return Mathf.Abs(_window.OpeningWidth - _opening.OpeningWidth) < 0.0001f;
	}

	public static bool PreservesJambOffsets(ProtectionZone _window, ProtectionZone _opening)
	{
		if (_window == null || _opening == null)
			return false;
		return Mathf.Abs(_window.LeftOffset - _opening.LeftOffset) < 0.0001f &&
		       Mathf.Abs(_window.RightOffset - _opening.RightOffset) < 0.0001f;
	}
	#endregion
}
