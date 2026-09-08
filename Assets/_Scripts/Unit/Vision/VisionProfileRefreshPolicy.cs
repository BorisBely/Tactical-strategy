using UnityEngine;

/// <summary>
/// PERF-FIX.0.2: decides when <see cref="UnitVision"/> should run profile resolve in Update.
/// Pure logic for EditMode tests; cheap fingerprint includes pose (unlike diag T22-B gate).
/// </summary>
public static class VisionProfileRefreshPolicy
{
	#region Nested Types
	public struct Inputs
	{
		public VisionSourceKind Source;
		public float VisionRange;
		public float FieldOfViewDegrees;
		public WeaponPoseState Pose;
		public bool HasPoseOverride;
		public WeaponPoseState PoseOverride;
		public int OpticOverrideEntityId;
		public int WeaponDefinitionEntityId;
		public bool PassengerFireCapable;
		public bool PassengerVehicleReady;
		public bool IsOperatingVehicleTurret;
		public int[] AttachmentEntityIds;
		public int AttachmentCount;
	}

	public struct State
	{
		public int LastFingerprint;
		public bool Initialized;
	}
	#endregion

	#region Public Methods
	public static int ComputeFingerprint(in Inputs _inputs)
	{
		unchecked
		{
			int h = 17;
			h = h * 31 + (int)_inputs.Source;
			h = h * 31 + Mathf.RoundToInt(_inputs.VisionRange * 10f);
			h = h * 31 + Mathf.RoundToInt(_inputs.FieldOfViewDegrees * 10f);
			h = h * 31 + (int)_inputs.Pose;
			h = h * 31 + (_inputs.HasPoseOverride ? 1 : 0);
			if (_inputs.HasPoseOverride)
				h = h * 31 + (int)_inputs.PoseOverride;
			h = h * 31 + _inputs.OpticOverrideEntityId;
			h = h * 31 + _inputs.WeaponDefinitionEntityId;
			h = h * 31 + (_inputs.PassengerFireCapable ? 1 : 0);
			h = h * 31 + (_inputs.PassengerVehicleReady ? 2 : 0);
			h = h * 31 + (_inputs.IsOperatingVehicleTurret ? 4 : 0);
			int count = _inputs.AttachmentCount;
			if (_inputs.AttachmentEntityIds != null)
			{
				if (count > _inputs.AttachmentEntityIds.Length)
					count = _inputs.AttachmentEntityIds.Length;
				for (int i = 0; i < count; i++)
					h = h * 31 + _inputs.AttachmentEntityIds[i];
			}

			return h;
		}
	}

	public static bool ShouldRefresh(in State _state, in Inputs _inputs, bool _forceRefresh)
	{
		if (_forceRefresh)
			return true;

		if (!_state.Initialized)
			return true;

		return ComputeFingerprint(_inputs) != _state.LastFingerprint;
	}

	public static State RecordRefresh(in Inputs _inputs)
	{
		return new State
		{
			Initialized = true,
			LastFingerprint = ComputeFingerprint(_inputs)
		};
	}
	#endregion
}
