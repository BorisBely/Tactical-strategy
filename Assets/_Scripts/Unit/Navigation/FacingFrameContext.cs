using UnityEngine;

/// <summary>
/// One per-frame facing snapshot. All Unity reads for arbitration, yaw error
/// estimation, the apply gate and rotation apply come from this struct so the
/// hot path never queries the same target or NavMeshAgent state twice.
/// </summary>
public struct FacingFrameContext
{
	// Navigation snapshot
	public bool HasMoveIntent;
	public bool HasIncompletePath;
	public bool AgentIsStopped;
	public bool IsPlanarMoving;
	public float PlanarSpeed;
	public bool HasMovementDirection;
	public Vector3 MovementDirection;
	public bool RunActive;
	public bool SprintActive;

	// Pose and weapon state
	public WeaponPoseState Pose;
	public bool WantsCombatFacing;
	public bool CanShootFromPose;
	public bool IsWalkLocomotion;
	public bool HighReadyPose;
	public bool ReloadBusy;

	// Target snapshot
	public Transform SelectedTarget;
	public bool HasTarget;
	public Vector3 TargetAimPoint;
	public Vector3 TargetDirection;
	public bool Engaging;
	public float MoveToTargetAngleDegrees;

	// Spine
	public bool SpineActive;
	public bool SpineWantsRootRecenter;

	// External ownership and modes
	public bool ExternalBlocked;
	public bool BeingDraggedOrCarried;
	public bool CarrierOrDragger;
	public bool Prone;
	public bool SelfHealing;
	public bool StabilizingOther;
	public bool HasVictimFacingOverride;
	public bool HasManualOverride;
	public bool ManualFacingAllowed;
	public bool ArrowHoldActive;
	public bool HasAlert;
	public bool ArrivalSettleActive;
	public bool CombatGraceActive;

	// Derived facing target (filled once by the error estimate)
	public bool HasEngageFacing;
	public Vector3 EngageFacingForwardXZ;
	public bool HasYawError;
	public float YawError;
	public bool HasDesiredBodyYaw;
	public float DesiredBodyYaw;
	public bool HasBodyToTargetYaw;
	public float BodyToTargetYaw;
}
