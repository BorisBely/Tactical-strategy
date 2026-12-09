using System.Collections.Generic;
using UnityEngine;

public sealed class GroupMovePreview
{
	public bool IsBuilt;
	public bool UseLegacyLayout;
	public int Revision;
	public int UnitCount;
	public int Frontage;
	public int EffectiveFrontage;
	public GroupFormationPreset Preset;
	public GroupFormationPreset EffectivePreset;
	public float OrganicStrength = 1f;
	public float Spacing;
	public Vector3 Anchor;
	public Vector3 Forward;
	public bool HasUnresolvedSlots;

	public readonly List<Vector3> LocalOffsets = new List<Vector3>(16);
	public readonly List<Vector3> SlotWorldDestinations = new List<Vector3>(16);
	public readonly List<Vector3> PreviousSlotWorldPositions = new List<Vector3>(16);
	public readonly List<GroupSlotResolveStatus> SlotStatuses = new List<GroupSlotResolveStatus>(16);
	public readonly List<float> FacingAngles = new List<float>(16);
	public readonly List<int> UnitToSlot = new List<int>(16);
	public readonly List<int> MemberIds = new List<int>(16);

	public void Reset()
	{
		IsBuilt = false;
		UseLegacyLayout = false;
		UnitCount = 0;
		Frontage = 0;
		EffectiveFrontage = 0;
		Preset = GroupFormationPreset.Auto;
		EffectivePreset = GroupFormationPreset.Auto;
		OrganicStrength = 1f;
		HasUnresolvedSlots = false;
		LocalOffsets.Clear();
		SlotWorldDestinations.Clear();
		PreviousSlotWorldPositions.Clear();
		SlotStatuses.Clear();
		FacingAngles.Clear();
		UnitToSlot.Clear();
		MemberIds.Clear();
	}

	public bool Matches(
		int _unitCount,
		int _frontage,
		float _spacing,
		Vector3 _anchor,
		Vector3 _forward,
		bool _useLegacyLayout,
		float _anchorThreshold,
		float _forwardAngleThresholdDegrees,
		GroupFormationPreset _preset = GroupFormationPreset.Auto,
		float _organicStrength = 1f)
	{
		if (!IsBuilt)
			return false;
		if (UnitCount != _unitCount || Frontage != _frontage || UseLegacyLayout != _useLegacyLayout)
			return false;
		if (Preset != _preset || !Mathf.Approximately(OrganicStrength, _organicStrength))
			return false;
		if (!Mathf.Approximately(Spacing, _spacing))
			return false;

		Vector3 anchorDelta = _anchor - Anchor;
		anchorDelta.y = 0f;
		float threshold = Mathf.Max(0.001f, _anchorThreshold);
		if (anchorDelta.sqrMagnitude > threshold * threshold)
			return false;

		Vector3 currentForward = _forward;
		currentForward.y = 0f;
		Vector3 cachedForward = Forward;
		cachedForward.y = 0f;
		if (currentForward.sqrMagnitude > 0.0001f &&
		    cachedForward.sqrMagnitude > 0.0001f &&
		    Vector3.Angle(currentForward, cachedForward) > Mathf.Max(0.01f, _forwardAngleThresholdDegrees))
			return false;

		return true;
	}

	public bool TryGetWorldDestination(int _index, out Vector3 _destination)
	{
		if (_index >= 0 && _index < SlotWorldDestinations.Count)
		{
			_destination = SlotWorldDestinations[_index];
			return true;
		}

		_destination = default;
		return false;
	}

	public bool TryGetSlotStatus(int _index, out GroupSlotResolveStatus _status)
	{
		if (_index >= 0 && _index < SlotStatuses.Count)
		{
			_status = SlotStatuses[_index];
			return true;
		}

		_status = GroupSlotResolveStatus.Failed;
		return false;
	}

	public bool AreAllSlotsResolved()
	{
		return IsBuilt && !HasUnresolvedSlots;
	}
}
