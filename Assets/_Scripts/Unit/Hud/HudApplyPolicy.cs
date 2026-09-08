using UnityEngine;

/// <summary>ARCH.2.12.2–2.12.4: pure gates for HUD refresh and world-marker updates.</summary>
public static class HudApplyPolicy
{
	public struct RefreshInput
	{
		public bool Alive;
		public bool Force;
		public HudLodBand Lod;
		public HudDirtyKind Dirty;
		public float SecondsSinceLastRefresh;
		public float RefreshIntervalSeconds;
	}

	public struct MarkerInput
	{
		public bool Alive;
		public HudLodBand Lod;
		public float SecondsSinceLastMarker;
		public float MarkerIntervalSeconds;
		public bool TransformDirty;
	}

	public static bool ShouldRefreshContent(in RefreshInput _input)
	{
		if (!_input.Alive)
			return false;
		if (!HudLodPolicy.AllowsHud(_input.Lod))
			return false;
		if (_input.Force || _input.Dirty != HudDirtyKind.None)
			return true;
		if (_input.RefreshIntervalSeconds <= 0f)
			return _input.Lod == HudLodBand.Full;
		return _input.SecondsSinceLastRefresh >= _input.RefreshIntervalSeconds;
	}

	public static bool ShouldUpdateWorldMarker(in MarkerInput _input)
	{
		if (!_input.Alive || !HudLodPolicy.AllowsHud(_input.Lod))
			return false;
		if (_input.TransformDirty)
			return true;
		if (_input.MarkerIntervalSeconds <= 0f)
			return true;
		return _input.SecondsSinceLastMarker >= _input.MarkerIntervalSeconds;
	}
}
