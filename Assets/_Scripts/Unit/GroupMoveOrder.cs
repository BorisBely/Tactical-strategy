using UnityEngine;

public readonly struct GroupMoveOrder
{
	public GroupMoveOrder(
		int _orderId,
		Vector3 _destination,
		Vector3 _forward,
		int _unitCount,
		int _frontage,
		float _spacing,
		UnitClickToMove.MoveTier _moveTier,
		int[] _memberIds,
		GroupFormationPreset _preset = GroupFormationPreset.Auto)
	{
		OrderId = _orderId;
		Destination = _destination;
		Forward = _forward;
		UnitCount = _unitCount;
		Frontage = _frontage;
		Spacing = _spacing;
		MoveTier = _moveTier;
		MemberIds = _memberIds ?? System.Array.Empty<int>();
		Preset = _preset;
	}

	public int OrderId { get; }
	public Vector3 Destination { get; }
	public Vector3 Forward { get; }
	public int UnitCount { get; }
	public int Frontage { get; }
	public float Spacing { get; }
	public UnitClickToMove.MoveTier MoveTier { get; }
	public int[] MemberIds { get; }
	public GroupFormationPreset Preset { get; }
}

public readonly struct GroupMoveQueuedContext
{
	public GroupMoveQueuedContext(
		GroupMoveOrder _order,
		int _slot,
		Vector3 _localOffset,
		Vector3 _resolvedDestination)
	{
		HasValue = true;
		Order = _order;
		Slot = _slot;
		LocalOffset = _localOffset;
		ResolvedDestination = _resolvedDestination;
	}

	public bool HasValue { get; }
	public GroupMoveOrder Order { get; }
	public int Slot { get; }
	public Vector3 LocalOffset { get; }
	public Vector3 ResolvedDestination { get; }
}
