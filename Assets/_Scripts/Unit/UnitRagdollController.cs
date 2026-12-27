using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
[DefaultExecutionOrder(-20)]
public sealed class UnitRagdollController : MonoBehaviour
{
	#region Types
	public enum RagdollFallProfile
	{
		HeavyDrop,
		ForwardCollapse,
		BackwardKnockback,
		SideSpin,
		LegBuckle
	}

	[Serializable]
	private sealed class BonePose
	{
		public Transform Transform;
		public Vector3 LocalPosition;
		public Quaternion LocalRotation;
	}

	private struct JointDragState
	{
		public Joint Joint;
		public Rigidbody ConnectedBody;
	}

	private struct CollisionDetectionRestore
	{
		public Rigidbody Body;
		public CollisionDetectionMode Mode;
	}

	private struct RigidbodyInterpolationRestore
	{
		public Rigidbody Body;
		public RigidbodyInterpolation Interpolation;
	}

	private struct ToneJointState
	{
		public int BodyIndex;
		public int ConnectedIndex;
		public Rigidbody Body;
		public Rigidbody ConnectedBody;
		public Quaternion RestRelativeRotation;
		public Quaternion NeutralRelativeRotation;
		public Vector3 TwistAxisLocal;
		public float LowTwistLimitDegrees;
		public float HighTwistLimitDegrees;
		public float LowTwistSoftDegrees;
		public float HighTwistSoftDegrees;
		public float Spring;
		public float Damper;
		public float MaxTorque;
		public float DeadbandRadians;
		public float LimitSpring;
		public float LimitDamper;
		public float LimitMaxTorque;
	}
	#endregion

	#region Serialized Fields
	[SerializeField] private Animator m_Animator;
	[SerializeField] private NavMeshAgent m_NavMeshAgent;
	[SerializeField] private Transform m_RootBone;
	[SerializeField] private bool m_StartInRagdoll;
	[SerializeField] private bool m_KeepCombatCollidersEnabled = true;

	[Header("Fall Impulse")]
	[SerializeField, Min(0f)] private float m_DefaultImpulse = 1.6f;
	[SerializeField, Min(0f)] private float m_DefaultUpImpulse = 0f;
	[SerializeField, Min(0f)] private float m_HitBoneImpulseMultiplier = 0.8f;
	[SerializeField, Min(0f)] private float m_RootFollowThroughMultiplier = 0.25f;
	[SerializeField, Range(0f, 1f)] private float m_RandomImpulseVariance = 0.2f;
	[SerializeField, Min(0f)] private float m_RandomSideImpulse = 0.15f;

	[Header("Ragdoll Stability")]
	[SerializeField] private bool m_IgnoreSelfCollision = true;
	[SerializeField, Min(0f)] private float m_RagdollLinearDamping = 0.35f;
	[SerializeField, Min(0f)] private float m_RagdollAngularDamping = 4.5f;
	[SerializeField, Min(0.1f)] private float m_MaxRagdollAngularSpeed = 2.5f;
	[SerializeField, Min(1f)] private float m_DragLinearDampingMultiplier = 2f;
	[SerializeField, Min(1f)] private float m_DragAngularDampingMultiplier = 1.6f;
	[SerializeField, Min(0f)] private float m_AngularDecayPerSecond = 10f;
	[SerializeField, Min(0f)] private float m_SettleDelay = 0.7f;
	[SerializeField, Min(0f)] private float m_SettleRequiredSeconds = 0.35f;
	[SerializeField, Min(0f)] private float m_SleepLinearSpeed = 0.18f;
	[SerializeField, Min(0f)] private float m_SleepAngularSpeed = 0.65f;
	[SerializeField] private bool m_MakeKinematicWhenSettled = true;

	[Header("Weapon During Ragdoll")]
	[SerializeField] private UnitEquipment m_UnitEquipment;
	[SerializeField, Min(0f)] private float m_WeaponDropSideOffset = 0.18f;
	[SerializeField, Min(0f)] private float m_WeaponDropDownOffset = 0.05f;
	[SerializeField, Min(0f)] private float m_WeaponDropImpulse = 0.45f;

	[Header("Transition Blend")]
	[SerializeField, Min(0f)] private float m_TransitionBlendDuration = 0.4f;
	[SerializeField, Min(0f)] private float m_TransitionLinearDamping = 3f;
	[SerializeField, Min(0f)] private float m_TransitionAngularDamping = 25f;
	[SerializeField, Min(0f)] private float m_MaxAnimationVelocity = 10f;

	[Header("Fall Torque")]
	[SerializeField, Min(0f)] private float m_FallTorqueMultiplier = 0.3f;
	[SerializeField, Min(0f)] private float m_HitBodyTorqueMultiplier = 0.5f;

	[Header("Soft Settle")]
	[SerializeField, Min(0f)] private float m_SoftSettleDuration = 0.6f;
	[SerializeField, Min(0f)] private float m_SoftSettleLinearDamping = 50f;
	[SerializeField, Min(0f)] private float m_SoftSettleAngularDamping = 200f;
	[SerializeField, Min(1f)] private float m_MaxAutoSettleSeconds = 5f;
	[SerializeField, Min(0f)] private float m_ForceSettleMaxLinearSpeed = 0.8f;
	[SerializeField, Min(0f)] private float m_ForceSettleMaxAngularSpeed = 2f;

	[Header("Muscle Tone")]
	[SerializeField, Min(0f)] private float m_DeadToneFadeSeconds = 2f;
	[SerializeField, Min(0.01f)] private float m_AliveToneRestoreSeconds = 0.25f;
	[SerializeField] private UnitRagdollJointToneProfile[] m_ToneProfiles;

	[Header("Rotational Impacts")]
	[SerializeField, Min(0f)] private float m_LimbImpactAngularSpeed = 1.2f;
	[SerializeField, Range(0f, 1f)] private float m_LimbImpactRandomVariance = 0.35f;

	[Header("Debug")]
	[SerializeField] private bool m_LogImpulse;
	#endregion

	#region Private Fields
	private readonly List<Rigidbody> m_Rigidbodies = new List<Rigidbody>(24);
	private readonly List<Collider> m_CombatColliders = new List<Collider>(24);
	private readonly List<Collider> m_RagdollColliders = new List<Collider>(24);
	private readonly List<BonePose> m_InitialPoses = new List<BonePose>(64);
	private readonly List<JointDragState> m_DisabledJointsForDrag = new List<JointDragState>(24);
	private readonly List<CollisionDetectionRestore> m_CollisionDetectionRestore = new List<CollisionDetectionRestore>(24);
	private readonly List<RigidbodyInterpolationRestore> m_InterpolationRestore = new List<RigidbodyInterpolationRestore>(24);
	private bool m_IsRagdollActive;
	private bool m_HasCached;
	private bool m_IsRagdollSettled;
	private bool m_SuppressAutoSettle;
	private float m_RagdollActivatedAt;
	private float m_SettleCandidateStartedAt = -1f;
	private float m_TransitionBlendStartedAt = -1f;
	private float m_SoftSettleStartedAt = -1f;
	private UnitWeaponAiming m_WeaponAiming;
	private UnitWeaponRecoil m_WeaponRecoil;
	private AnimatorHandIk m_HandIk;
	private bool m_WeaponAimingWasEnabled;
	private bool m_WeaponRecoilWasEnabled;
	private bool m_HandIkWasEnabled;
	private bool m_WeaponDetachedOnKnockout;
	private Vector3 m_RootPositionPrevious;
	private bool m_HasRootPositionPrevious;
	private const float c_MinAnimationVelocity = 0.05f;
	private Transform[] m_RootBoneTransforms;
	private Vector3[] m_RootBoneWorldPositions;
	private Quaternion[] m_RootBoneWorldRotations;
	private ToneJointState[] m_ToneJoints;
	private int m_ToneJointCount;
	private Vector3[] m_ToneTorqueAccum;
	private float m_Tone01;
	private UnitHealth m_Health;
	private Rigidbody m_ShoulderL;
	private Rigidbody m_ShoulderR;
	private Rigidbody m_UpperLegL;
	private Rigidbody m_UpperLegR;
	private bool m_KeepWeaponDetachedForAnimatedPose;
	private float m_NextRootSyncTime;
	private const float c_ActiveRagdollRootSyncInterval = 0.35f;
	#endregion

	#region Public Properties
	public bool IsRagdollActive => m_IsRagdollActive;
	public bool IsRagdollSettled => m_IsRagdollSettled;
	public bool ShouldBlockWeaponPoseScripts => m_IsRagdollActive || m_KeepWeaponDetachedForAnimatedPose;
	public float CurrentTone01 => m_Tone01;
	public Transform RootBone => m_RootBone != null ? m_RootBone : transform;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		CacheReferences();
		CacheInitialPoses();
		CacheToneJoints();
		SetRagdollActive(m_StartInRagdoll);
	}

	private void FixedUpdate()
	{
		if (!m_IsRagdollActive)
			return;
		if (!PerformanceIsolation.CpuSampler || !PerformanceIsolation.RagdollProfiling)
		{
			FixedUpdateRagdoll();
			return;
		}

		PerfDiagCpu.Begin(PerfDiagBucket.Ragdoll);
		FixedUpdateRagdoll();
		PerfDiagCpu.End();
	}

	private void FixedUpdateRagdoll()
	{
		if (!m_IsRagdollActive)
			return;

		// Keep unit root / SelectionBounds near the body while the ragdoll flies or is dragged.
		if (!m_IsRagdollSettled && Time.time >= m_NextRootSyncTime)
		{
			m_NextRootSyncTime = Time.time + c_ActiveRagdollRootSyncInterval;
			SyncRootTransformToRootBone();
		}

		if (m_IsRagdollSettled || m_SuppressAutoSettle)
			return;

		UpdateTransitionBlend();
		UpdateSoftSettle();

		if (m_TransitionBlendStartedAt >= 0f || m_SoftSettleStartedAt >= 0f)
			return;

		DecayRagdollAngularVelocity();
		UpdateRagdollSettling();
		if (!m_IsRagdollSettled && m_SoftSettleStartedAt < 0f)
			UpdateSoftJointSprings();
	}

	private void LateUpdate()
	{
		if (m_IsRagdollActive || !m_HasCached)
			return;
		if (!PerformanceIsolation.CpuSampler || !PerformanceIsolation.RagdollProfiling)
		{
			LateUpdateRagdoll();
			return;
		}

		PerfDiagCpu.Begin(PerfDiagBucket.RagdollCapture);
		LateUpdateRagdoll();
		PerfDiagCpu.End();
	}

	private void LateUpdateRagdoll()
	{
		if (!m_IsRagdollActive && m_HasCached)
			CaptureBonePositions();
	}
	#endregion

	#region Public Methods
	public void SetRagdollActive(bool _active)
	{
		SetRagdollActive(_active, Vector3.zero);
	}

	public void SetRagdollActive(bool _active, Vector3 _impulse)
	{
		SetRagdollActive(_active, _impulse, _applyImpulseOnActivate: _active, _preserveCurrentPose: false, _restoreWeaponControl: true);
	}

	public void SetRagdollActive(bool _active, bool _preserveCurrentPose)
	{
		SetRagdollActive(_active, Vector3.zero, _applyImpulseOnActivate: false, _preserveCurrentPose, _restoreWeaponControl: true);
	}

	/// <summary>
	/// Выключает ragdoll, сохраняя позу. Если _restoreWeaponControl == false —
	/// оружие остаётся сброшенным и Hand IK выключен (для Laying Sleeping / animated pose).
	/// </summary>
	public void SetRagdollActive(bool _active, bool _preserveCurrentPose, bool _restoreWeaponControl)
	{
		SetRagdollActive(_active, Vector3.zero, _applyImpulseOnActivate: false, _preserveCurrentPose, _restoreWeaponControl);
	}

	public void SetRagdollActive(bool _active, DamageHitInfo _hitInfo, RagdollFallProfile _fallProfile)
	{
		CacheReferences();

		bool wasActive = m_IsRagdollActive;
		SetRagdollActive(_active, Vector3.zero, _applyImpulseOnActivate: false, _preserveCurrentPose: false, _restoreWeaponControl: true);

		if (_active && !wasActive)
			ApplyHitImpulse(_hitInfo, _fallProfile);
	}

	/// <summary>
	/// Держит оружие сброшенным и блокирует weapon-pose/IK при animated-позе без ragdoll
	/// (например Laying Sleeping после стабилизации).
	/// </summary>
	public void SetWeaponControlFrozenForAnimatedPose(bool _frozen)
	{
		CacheReferences();

		if (_frozen)
		{
			m_KeepWeaponDetachedForAnimatedPose = true;
			FreezeWeaponControl();
			return;
		}

		if (!m_KeepWeaponDetachedForAnimatedPose)
			return;

		m_KeepWeaponDetachedForAnimatedPose = false;
		if (!m_IsRagdollActive)
		{
			RestoreWeaponToHand();
			m_WeaponDetachedOnKnockout = false;
		}
	}

	/// <summary>
	/// Включает ragdoll без рывка и даёт конечностям лёгкий импульс/крутящий момент,
	/// чтобы поза смерти отличалась от «руки на животе».
	/// </summary>
	public void ReactivateRagdollWithSoftLimbSettle(float _limbImpulse, float _limbTorque)
	{
		CacheReferences();

		bool wasActive = m_IsRagdollActive;
		if (!wasActive)
			SetRagdollActive(true, Vector3.zero, _applyImpulseOnActivate: false, _preserveCurrentPose: true, _restoreWeaponControl: true);

		ApplySoftLimbSettleImpulse(_limbImpulse, _limbTorque);
	}

	private void SetRagdollActive(
		bool _active,
		Vector3 _impulse,
		bool _applyImpulseOnActivate,
		bool _preserveCurrentPose,
		bool _restoreWeaponControl = true)
	{
		CacheReferences();

		if (m_IsRagdollActive == _active)
		{
			if (_active && _applyImpulseOnActivate)
				ApplyImpulse(_impulse);
			return;
		}

		if (_active)
			SyncKinematicBodiesToTransformsAndReanchorJoints();

		m_IsRagdollActive = _active;
		m_IsRagdollSettled = false;
		m_SettleCandidateStartedAt = -1f;
		m_TransitionBlendStartedAt = -1f;
		m_SoftSettleStartedAt = -1f;
		if (_active)
		{
			m_RagdollActivatedAt = Time.time;
			m_TransitionBlendStartedAt = Time.time;
			m_NextRootSyncTime = 0f;
			m_Tone01 = 1f;
			if (m_LogImpulse)
				Debug.Log($"[Ragdoll] {name} | АКТИВАЦИЯ | time={Time.time:F2}", this);
		}

		float animDt = Time.deltaTime;
		Vector3 navVelocity = m_NavMeshAgent != null && m_NavMeshAgent.enabled && m_NavMeshAgent.isOnNavMesh
			? m_NavMeshAgent.velocity
			: Vector3.zero;
		Vector3 commonVelocity = Vector3.zero;
		if (_active)
		{
			float animDtSafe = animDt > 0.0001f ? animDt : 0f;
			if (m_HasRootPositionPrevious && animDtSafe > 0f)
			{
				commonVelocity = (transform.position - m_RootPositionPrevious) / animDtSafe;
			}
			else if (navVelocity.sqrMagnitude > 0.0001f)
			{
				commonVelocity = navVelocity;
			}

			if (commonVelocity.sqrMagnitude > m_MaxAnimationVelocity * m_MaxAnimationVelocity)
				commonVelocity = commonVelocity.normalized * m_MaxAnimationVelocity;
			if (commonVelocity.sqrMagnitude < c_MinAnimationVelocity * c_MinAnimationVelocity)
				commonVelocity = Vector3.zero;
		}

		if (m_Animator != null)
			m_Animator.enabled = !_active;

		if (m_NavMeshAgent != null)
		{
			if (_active)
			{
				if (m_NavMeshAgent.enabled && m_NavMeshAgent.isOnNavMesh)
				{
					m_NavMeshAgent.isStopped = true;
					m_NavMeshAgent.ResetPath();
				}
				m_NavMeshAgent.enabled = false;
			}
			else
			{
				m_NavMeshAgent.enabled = true;
			}
		}

		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null)
				continue;

			if (_active)
			{
				body.isKinematic = false;
				body.useGravity = true;
				body.interpolation = RigidbodyInterpolation.Interpolate;
				body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
				body.maxDepenetrationVelocity = 0.8f;
				body.linearDamping = m_TransitionBlendDuration > 0f ? m_TransitionLinearDamping : m_RagdollLinearDamping;
				body.angularDamping = m_TransitionBlendDuration > 0f ? m_TransitionAngularDamping : m_RagdollAngularDamping;
				body.maxAngularVelocity = m_MaxRagdollAngularSpeed;
				body.sleepThreshold = 0.08f;

				body.linearVelocity = commonVelocity;
				body.angularVelocity = Vector3.zero;
				body.WakeUp();
			}
			else
			{
				if (!body.isKinematic)
				{
					body.linearVelocity = Vector3.zero;
					body.angularVelocity = Vector3.zero;
				}

				body.isKinematic = true;
				body.useGravity = false;
				body.interpolation = RigidbodyInterpolation.None;
				body.collisionDetectionMode = CollisionDetectionMode.Discrete;
				body.Sleep();
			}
		}

		SetCombatCollidersEnabled(m_KeepCombatCollidersEnabled);

		if (_active)
		{
			m_KeepWeaponDetachedForAnimatedPose = false;
			FreezeWeaponControl();
			if (_applyImpulseOnActivate)
				ApplyImpulse(_impulse);
		}
		else
		{
			if (_restoreWeaponControl)
			{
				m_KeepWeaponDetachedForAnimatedPose = false;
				RestoreWeaponToHand();
				m_WeaponDetachedOnKnockout = false;
			}
			else
			{
				m_KeepWeaponDetachedForAnimatedPose = true;
				FreezeWeaponControl();
			}

			if (_preserveCurrentPose)
			{
				AlignRootToRagdollPosePreservingCurrentPose();
			}
			else
			{
				AlignRootToRagdollPose();
				RestoreInitialPose();
			}

			SyncKinematicBodiesToTransformsAndReanchorJoints();
			m_RootPositionPrevious = transform.position;
			m_HasRootPositionPrevious = true;
		}

		RefreshVisionHitZones();
	}

	private void ApplySoftLimbSettleImpulse(float _limbImpulse, float _limbTorque)
	{
		if (!m_IsRagdollActive || m_Animator == null || !m_Animator.isHuman)
			return;

		HumanBodyBones[] limbBones =
		{
			HumanBodyBones.LeftLowerArm,
			HumanBodyBones.RightLowerArm,
			HumanBodyBones.LeftHand,
			HumanBodyBones.RightHand,
			HumanBodyBones.LeftLowerLeg,
			HumanBodyBones.RightLowerLeg,
			HumanBodyBones.LeftFoot,
			HumanBodyBones.RightFoot
		};

		float impulse = Mathf.Max(0f, _limbImpulse);
		float torque = Mathf.Max(0f, _limbTorque);
		if (impulse <= 0f && torque <= 0f)
			return;

		m_IsRagdollSettled = false;
		m_SettleCandidateStartedAt = -1f;
		m_SoftSettleStartedAt = -1f;
		m_RagdollActivatedAt = Time.time;

		for (int i = 0; i < limbBones.Length; i++)
		{
			Transform bone = m_Animator.GetBoneTransform(limbBones[i]);
			if (bone == null)
				continue;

			Rigidbody body = bone.GetComponent<Rigidbody>();
			if (body == null || body.isKinematic)
				continue;

			Vector3 randomDir = UnityEngine.Random.onUnitSphere;
			randomDir.y = Mathf.Clamp(randomDir.y, -0.15f, 0.35f);
			if (randomDir.sqrMagnitude < 0.0001f)
				randomDir = transform.right;
			randomDir.Normalize();

			body.linearDamping = Mathf.Max(body.linearDamping, m_RagdollLinearDamping * 2.5f);
			body.angularDamping = Mathf.Max(body.angularDamping, m_RagdollAngularDamping * 3f);
			body.WakeUp();

			if (impulse > 0f)
				body.AddForce(randomDir * impulse, ForceMode.Impulse);

			if (torque > 0f)
			{
				Vector3 torqueAxis = Vector3.Cross(randomDir, Vector3.up);
				if (torqueAxis.sqrMagnitude < 0.0001f)
					torqueAxis = transform.forward;
				body.AddTorque(torqueAxis.normalized * torque, ForceMode.Impulse);
			}
		}
	}

	public void SetCombatCollidersEnabled(bool _enabled)
	{
		for (int i = 0; i < m_CombatColliders.Count; i++)
		{
			Collider col = m_CombatColliders[i];
			if (col != null)
				col.enabled = _enabled;
		}
	}

	public void Recache()
	{
		m_HasCached = false;
		CacheReferences();
		CacheInitialPoses();
		CacheToneJoints();
	}

	/// <summary>Подтянуть корень юнита к текущей позе ragdoll (hips). Полезно при перетаскивании.</summary>
	public void SyncRootTransformToRootBone()
	{
		AlignRootToRagdollPosePreservingCurrentPose();
	}

	/// <summary>Разбудить ragdoll-физику (например перед волочением). Не выключает ragdoll.</summary>
	public void WakeRagdollPhysics()
	{
		WakeRagdollPhysicsExcept(null);
	}

	/// <summary>
	/// Разбудить ragdoll, кроме точки хвата: grip остаётся kinematic (ведётся за рукой), остальное dynamic.
	/// </summary>
	public void WakeRagdollPhysicsExcept(Rigidbody _gripBody)
	{
		CacheReferences();
		SyncKinematicBodiesToTransformsAndReanchorJoints();
		m_IsRagdollSettled = false;
		m_SettleCandidateStartedAt = -1f;
		m_TransitionBlendStartedAt = -1f;
		m_SoftSettleStartedAt = -1f;

		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null)
				continue;

			if (body == _gripBody)
			{
				if (!body.isKinematic)
				{
					body.linearVelocity = Vector3.zero;
					body.angularVelocity = Vector3.zero;
				}

				body.isKinematic = true;
				body.useGravity = false;
				body.interpolation = RigidbodyInterpolation.None;
				body.collisionDetectionMode = CollisionDetectionMode.Discrete;
				continue;
			}

			body.isKinematic = false;
			body.useGravity = true;
			body.interpolation = RigidbodyInterpolation.Interpolate;
			body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
			body.linearDamping = m_RagdollLinearDamping;
			body.angularDamping = m_RagdollAngularDamping;
			body.maxAngularVelocity = m_MaxRagdollAngularSpeed;
			body.WakeUp();
		}
	}

	/// <summary>Заморозить все тела ragdoll (kinematic) перед parent-креплением к руке.</summary>
	public void FreezeAllRagdollBodiesForDrag()
	{
		CacheReferences();
		SetDragControlled(true);
		m_IsRagdollSettled = false;
		m_SettleCandidateStartedAt = -1f;
		m_TransitionBlendStartedAt = -1f;
		m_SoftSettleStartedAt = -1f;

		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null)
				continue;

			if (!body.isKinematic)
			{
				body.linearVelocity = Vector3.zero;
				body.angularVelocity = Vector3.zero;
			}

			body.isKinematic = true;
			body.useGravity = false;
			body.interpolation = RigidbodyInterpolation.None;
			body.collisionDetectionMode = CollisionDetectionMode.Discrete;
		}
	}

	/// <summary>Kinematic freeze + отключение joints + sync RB к трансформам (без растягивания при drag).</summary>
	public void PrepareRagdollRigidPoseForDrag()
	{
		CacheReferences();
		SyncTransformsFromRigidbodies();
		FreezeAllRagdollBodiesForDrag();
		DisableJointsForDrag();
		SyncKinematicRigidbodiesFromTransforms();
	}

	/// <summary>Синхронизировать transform костей из RB (важно после settled ragdoll).</summary>
	public void SyncTransformsFromRigidbodies()
	{
		CacheReferences();

		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null)
				continue;

			body.transform.SetPositionAndRotation(body.position, body.rotation);
		}

		Physics.SyncTransforms();
	}

	/// <summary>Синхронизировать kinematic RB с текущими world-позами костей.</summary>
	public void SyncKinematicRigidbodiesFromTransforms()
	{
		CacheReferences();

		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null || !body.isKinematic)
				continue;

			body.position = body.transform.position;
			body.rotation = body.transform.rotation;
		}

		Physics.SyncTransforms();
	}

	private void SyncKinematicBodiesToTransformsAndReanchorJoints()
	{
		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null || !body.isKinematic)
				continue;

			body.position = body.transform.position;
			body.rotation = body.transform.rotation;
		}

		ReanchorRagdollJointsFromCurrentBodies();
	}

	private void ReanchorRagdollJointsFromCurrentBodies()
	{
		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null || !body.TryGetComponent(out CharacterJoint joint) || joint.connectedBody == null)
				continue;

			Rigidbody connected = joint.connectedBody;
			joint.autoConfigureConnectedAnchor = false;
			Vector3 anchorWorld = body.rotation * joint.anchor + body.position;
			joint.connectedAnchor = Quaternion.Inverse(connected.rotation) * (anchorWorld - connected.position);
		}
	}

	/// <summary>Вернуть dynamic ragdoll после отпускания (ragdoll остаётся активным).</summary>
	public void RestoreDynamicRagdollAfterDrag()
	{
		if (!m_IsRagdollActive)
		{
			SetDragControlled(false);
			return;
		}

		CacheReferences();
		SyncKinematicBodiesToTransformsAndReanchorJoints();
		SetDragControlled(false);
		m_IsRagdollSettled = false;
		m_SettleCandidateStartedAt = -1f;
		m_TransitionBlendStartedAt = -1f;
		m_SoftSettleStartedAt = -1f;
		m_RagdollActivatedAt = Time.time;

		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null)
				continue;

			body.isKinematic = false;
			body.useGravity = true;
			body.interpolation = RigidbodyInterpolation.Interpolate;
			body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
			body.linearDamping = m_RagdollLinearDamping;
			body.angularDamping = m_RagdollAngularDamping;
			body.maxAngularVelocity = m_MaxRagdollAngularSpeed;
			body.WakeUp();
		}
	}

	/// <summary>Восстановить joints и dynamic ragdoll после drag.</summary>
	public void RestoreRagdollAfterDrag()
	{
		RestoreRagdollJointsAfterDrag();
		RestoreDynamicRagdollAfterDrag();
		RestoreCollisionDetectionAfterDrag();
		Physics.SyncTransforms();
	}

	/// <summary>Hybrid drag: grip + stable upper kinematic, указанные limbs/lower torso dynamic, остальное kinematic.</summary>
	public void PrepareRagdollPartitionedDrag(
		Rigidbody _gripBody,
		ICollection<Rigidbody> _kinematicStableBodies,
		ICollection<Rigidbody> _dynamicBodies)
	{
		RestoreRagdollJointsAfterDrag();
		SyncTransformsFromRigidbodies();
		ReanchorRagdollJointsFromCurrentBodies();
		SetDragControlled(true);
		CacheReferences();
		m_IsRagdollSettled = false;
		m_SettleCandidateStartedAt = -1f;
		m_TransitionBlendStartedAt = -1f;
		m_SoftSettleStartedAt = -1f;

		var kinematicSet = new HashSet<Rigidbody>(_kinematicStableBodies);
		var dynamicSet = new HashSet<Rigidbody>(_dynamicBodies);
		if (_gripBody != null)
			kinematicSet.Add(_gripBody);

		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null)
				continue;

			if (dynamicSet.Contains(body))
			{
				body.linearVelocity = Vector3.zero;
				body.angularVelocity = Vector3.zero;
				body.isKinematic = false;
				body.useGravity = true;
				body.interpolation = RigidbodyInterpolation.Interpolate;
				body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
				body.linearDamping = m_RagdollLinearDamping * m_DragLinearDampingMultiplier;
				body.angularDamping = m_RagdollAngularDamping * m_DragAngularDampingMultiplier;
				body.maxAngularVelocity = m_MaxRagdollAngularSpeed;
				body.WakeUp();
				continue;
			}

			if (!body.isKinematic)
			{
				body.linearVelocity = Vector3.zero;
				body.angularVelocity = Vector3.zero;
			}

			body.isKinematic = true;
			body.useGravity = false;
			body.interpolation = RigidbodyInterpolation.None;
			body.collisionDetectionMode = CollisionDetectionMode.Discrete;
		}

		ApplyContinuousCollisionForDynamicBodies(_gripBody);
		ApplyDragStabilization(_gripBody);
		DisableJointsBetweenKinematicDragBodies(kinematicSet);
	}

	/// <summary>Hybrid drag: grip kinematic, остальное dynamic, joints включены.</summary>
	public void PrepareRagdollHybridDrag(Rigidbody _gripBody)
	{
		RestoreRagdollJointsAfterDrag();
		SyncTransformsFromRigidbodies();
		SetDragControlled(true);
		WakeRagdollPhysicsExcept(_gripBody);
		ApplyContinuousCollisionForDynamicBodies(_gripBody);
		ApplyDragStabilization(_gripBody);
	}

	/// <summary>Завершить hybrid drag — все тела снова dynamic.</summary>
	public void RestoreAfterHybridDrag()
	{
		RestoreRagdollJointsAfterDrag();
		RestoreDragStabilization();
		RestoreCollisionDetectionAfterDrag();
		RestoreDynamicRagdollAfterDrag();
		Physics.SyncTransforms();
	}

	/// <summary>Блокирует перевод ragdoll в sleep/kinematic settle, пока юнита тащат.</summary>
	public void SetDragControlled(bool _active)
	{
		m_SuppressAutoSettle = _active;
		if (_active)
		{
			m_IsRagdollSettled = false;
			m_SettleCandidateStartedAt = -1f;
			m_TransitionBlendStartedAt = -1f;
			m_SoftSettleStartedAt = -1f;
		}
	}
	#endregion

	#region Private Methods
	private void CacheReferences()
	{
		if (m_HasCached)
			return;

		if (m_Animator == null)
			m_Animator = GetComponentInChildren<Animator>();
		if (m_NavMeshAgent == null)
			m_NavMeshAgent = GetComponent<NavMeshAgent>();
		if (m_RootBone == null)
			m_RootBone = FindChildTransformByName(transform, "Hips") ?? transform;
		ResolveWeaponControlComponents();

		m_Rigidbodies.Clear();
		m_CombatColliders.Clear();
		m_RagdollColliders.Clear();

		Rigidbody[] rigidbodies = GetComponentsInChildren<Rigidbody>(true);
		for (int i = 0; i < rigidbodies.Length; i++)
		{
			Rigidbody body = rigidbodies[i];
			if (body == null || body.transform == transform)
				continue;
			if (!body.TryGetComponent(out UnitBodyHitZone _))
				continue;
			m_Rigidbodies.Add(body);
			Collider bodyCollider = body.GetComponent<Collider>();
			if (bodyCollider != null && !bodyCollider.isTrigger)
				AddRagdollCollider(bodyCollider);
		}

		UnitBodyHitZone[] zones = GetComponentsInChildren<UnitBodyHitZone>(true);
		for (int i = 0; i < zones.Length; i++)
		{
			if (zones[i] != null && zones[i].TryGetComponent(out Collider col))
			{
				m_CombatColliders.Add(col);
				if (!col.isTrigger)
					AddRagdollCollider(col);
			}
		}

		m_HasCached = true;
		if (m_IgnoreSelfCollision)
			IgnoreRagdollSelfCollision();

		if (m_Health == null)
			m_Health = GetComponent<UnitHealth>() ?? GetComponentInParent<UnitHealth>();
		m_ShoulderL = FindRigidbodyByName("Shoulder_L");
		m_ShoulderR = FindRigidbodyByName("Shoulder_R");
		m_UpperLegL = FindRigidbodyByName("UpperLeg_L");
		m_UpperLegR = FindRigidbodyByName("UpperLeg_R");
	}

	private void AddRagdollCollider(Collider _collider)
	{
		if (_collider == null || _collider.isTrigger || m_RagdollColliders.Contains(_collider))
			return;

		m_RagdollColliders.Add(_collider);
	}

	private void CacheToneJoints()
	{
		int capacity = m_Rigidbodies.Count;
		if (m_ToneProfiles == null || m_ToneProfiles.Length == 0)
			m_ToneProfiles = UnitRagdollToneDefaults.CreateJointProfiles();
		if (m_ToneJoints == null || m_ToneJoints.Length != capacity)
			m_ToneJoints = new ToneJointState[capacity];
		if (m_ToneTorqueAccum == null || m_ToneTorqueAccum.Length != capacity)
			m_ToneTorqueAccum = new Vector3[capacity];

		m_ToneJointCount = 0;
		Transform poseRoot = m_RootBone != null ? m_RootBone : transform;
		for (int p = 0; p < m_ToneProfiles.Length; p++)
		{
			UnitRagdollJointToneProfile profile = m_ToneProfiles[p];
			if (string.IsNullOrEmpty(profile.BoneName))
				continue;

			int bodyIndex = FindRigidbodyIndexByName(profile.BoneName);
			if (bodyIndex < 0)
				continue;

			Rigidbody body = m_Rigidbodies[bodyIndex];
			if (body == null || !body.TryGetComponent(out CharacterJoint joint) || joint.connectedBody == null)
				continue;

			Rigidbody connected = joint.connectedBody;
			int connectedIndex = -1;
			for (int i = 0; i < m_Rigidbodies.Count; i++)
			{
				if (m_Rigidbodies[i] == connected)
				{
					connectedIndex = i;
					break;
				}
			}

			Quaternion bodyRest = GetInitialWorldRotationRelativeTo(poseRoot, body.transform);
			Quaternion connectedRest = GetInitialWorldRotationRelativeTo(poseRoot, connected.transform);
			Quaternion restRelative = Quaternion.Inverse(connectedRest) * bodyRest;
			Quaternion neutral = restRelative * Quaternion.Euler(profile.NeutralEulerDegrees);
			Vector3 twistAxis = joint.axis.sqrMagnitude > 0.0001f ? joint.axis.normalized : Vector3.right;

			m_ToneJoints[m_ToneJointCount++] = new ToneJointState
			{
				BodyIndex = bodyIndex,
				ConnectedIndex = connectedIndex,
				Body = body,
				ConnectedBody = connected,
				RestRelativeRotation = restRelative,
				NeutralRelativeRotation = neutral,
				TwistAxisLocal = twistAxis,
				LowTwistLimitDegrees = joint.lowTwistLimit.limit,
				HighTwistLimitDegrees = joint.highTwistLimit.limit,
				LowTwistSoftDegrees = Mathf.Max(0f, profile.LowTwistSoftDegrees),
				HighTwistSoftDegrees = Mathf.Max(0f, profile.HighTwistSoftDegrees),
				Spring = Mathf.Max(0f, profile.Spring),
				Damper = Mathf.Max(0f, profile.Damper),
				MaxTorque = Mathf.Max(0f, profile.MaxTorque),
				DeadbandRadians = Mathf.Max(0f, profile.DeadbandDegrees) * Mathf.Deg2Rad,
				LimitSpring = Mathf.Max(0f, profile.LimitSpring),
				LimitDamper = Mathf.Max(0f, profile.LimitDamper),
				LimitMaxTorque = Mathf.Max(0f, profile.LimitMaxTorque)
			};
		}
	}

	private Rigidbody FindRigidbodyByName(string _name)
	{
		int index = FindRigidbodyIndexByName(_name);
		return index >= 0 ? m_Rigidbodies[index] : null;
	}

	private int FindRigidbodyIndexByName(string _name)
	{
		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body != null && body.name == _name)
				return i;
		}

		return -1;
	}

	private Quaternion GetInitialWorldRotationRelativeTo(Transform _poseRoot, Transform _transform)
	{
		Quaternion result = Quaternion.identity;
		Transform current = _transform;
		int guard = 0;
		while (current != null && current != _poseRoot && guard++ < 128)
		{
			result = GetInitialLocalRotation(current) * result;
			current = current.parent;
		}

		return result;
	}

	private Quaternion GetInitialLocalRotation(Transform _transform)
	{
		for (int i = 0; i < m_InitialPoses.Count; i++)
		{
			BonePose pose = m_InitialPoses[i];
			if (pose != null && pose.Transform == _transform)
				return pose.LocalRotation;
		}

		return _transform != null ? _transform.localRotation : Quaternion.identity;
	}

	private void UpdateSoftJointSprings()
	{
		if (m_ToneJointCount <= 0 || m_IsRagdollSettled || m_SuppressAutoSettle || m_SettleCandidateStartedAt >= 0f)
			return;
		if (AreRagdollBodiesNearlySlow())
			return;

		bool dead = m_Health != null && m_Health.IsDead;
		float toneTarget = dead ? 0f : 1f;
		float fadeSeconds = toneTarget < m_Tone01 ? m_DeadToneFadeSeconds : m_AliveToneRestoreSeconds;
		if (fadeSeconds <= 0f)
			m_Tone01 = toneTarget;
		else
			m_Tone01 = Mathf.MoveTowards(m_Tone01, toneTarget, Time.fixedDeltaTime / fadeSeconds);

		for (int i = 0; i < m_ToneTorqueAccum.Length; i++)
			m_ToneTorqueAccum[i] = Vector3.zero;

		for (int j = 0; j < m_ToneJointCount; j++)
		{
			ToneJointState state = m_ToneJoints[j];
			Rigidbody body = state.Body;
			Rigidbody connected = state.ConnectedBody;
			if (body == null || connected == null || body.isKinematic || body.IsSleeping())
				continue;
			if (state.ConnectedIndex < 0)
				continue;

			Vector3 relativeAngularVelocity = body.angularVelocity - connected.angularVelocity;
			Vector3 torque = Vector3.zero;

			if (m_Tone01 > 0.0001f)
			{
				Quaternion targetWorld = connected.rotation * state.NeutralRelativeRotation;
				Quaternion errorWorld = targetWorld * Quaternion.Inverse(body.rotation);
				if (errorWorld.w < 0f)
					errorWorld = new Quaternion(-errorWorld.x, -errorWorld.y, -errorWorld.z, -errorWorld.w);
				errorWorld.ToAngleAxis(out float angleDegrees, out Vector3 axis);
				if (float.IsFinite(angleDegrees) && IsFiniteVector3(axis))
				{
					float angleRadians = angleDegrees * Mathf.Deg2Rad;
					if (angleRadians > state.DeadbandRadians && axis.sqrMagnitude > 0.0001f)
						torque += axis * (state.Spring * (angleRadians - state.DeadbandRadians) * m_Tone01);
					torque -= relativeAngularVelocity * (state.Damper * m_Tone01);
					torque = Vector3.ClampMagnitude(torque, state.MaxTorque * m_Tone01);
				}
			}

			if (state.LimitMaxTorque > 0f && state.LimitSpring > 0f)
			{
				Quaternion currentRelative = Quaternion.Inverse(connected.rotation) * body.rotation;
				Quaternion deltaLocal = Quaternion.Inverse(state.RestRelativeRotation) * currentRelative;
				float physicalTwistDegrees = UnitRagdollLimitMath.ExtractTwistDegrees(deltaLocal, state.TwistAxisLocal);
				float jointTwistDegrees = -physicalTwistDegrees;
				Vector3 twistAxisWorld = body.rotation * state.TwistAxisLocal;
				float twistOmega = Vector3.Dot(relativeAngularVelocity, twistAxisWorld);
				float limitTorque = UnitRagdollLimitMath.ComputeSoftLimitTorque(
					jointTwistDegrees,
					state.LowTwistLimitDegrees,
					state.HighTwistLimitDegrees,
					state.LowTwistSoftDegrees,
					state.HighTwistSoftDegrees,
					state.LimitSpring,
					state.LimitDamper,
					twistOmega,
					state.LimitMaxTorque);
				if (float.IsFinite(limitTorque) && twistAxisWorld.sqrMagnitude > 0.0001f)
					torque += twistAxisWorld * limitTorque;
			}

			if (!IsFiniteVector3(torque) || torque.sqrMagnitude <= 0.00000001f)
				continue;

			m_ToneTorqueAccum[state.BodyIndex] += torque;
			if (!connected.isKinematic && !connected.IsSleeping())
				m_ToneTorqueAccum[state.ConnectedIndex] -= torque;
		}

		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null || body.isKinematic || body.IsSleeping())
				continue;

			Vector3 torque = m_ToneTorqueAccum[i];
			if (torque.sqrMagnitude > 0.00000001f)
				body.AddTorque(torque, ForceMode.Force);
		}
	}

	private bool AreRagdollBodiesNearlySlow()
	{
		const float c_NearRestAngularSpeed = 0.6f;
		const float c_NearRestLinearSpeed = 0.35f;
		float maxLinearSqr = c_NearRestLinearSpeed * c_NearRestLinearSpeed;
		float maxAngularSqr = c_NearRestAngularSpeed * c_NearRestAngularSpeed;
		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null || body.isKinematic)
				continue;

			if (body.linearVelocity.sqrMagnitude > maxLinearSqr ||
			    body.angularVelocity.sqrMagnitude > maxAngularSqr)
				return false;
		}

		return true;
	}

	private void CacheInitialPoses()
	{
		m_InitialPoses.Clear();
		Transform poseRoot = m_RootBone != null ? m_RootBone : transform;
		m_RootBoneTransforms = poseRoot.GetComponentsInChildren<Transform>(true);
		m_RootBoneWorldPositions = new Vector3[m_RootBoneTransforms.Length];
		m_RootBoneWorldRotations = new Quaternion[m_RootBoneTransforms.Length];
		for (int i = 0; i < m_RootBoneTransforms.Length; i++)
		{
			Transform t = m_RootBoneTransforms[i];
			if (t == null || t == transform)
				continue;

			m_InitialPoses.Add(new BonePose
			{
				Transform = t,
				LocalPosition = t.localPosition,
				LocalRotation = t.localRotation
			});
		}
	}

	private void RestoreInitialPose()
	{
		for (int i = 0; i < m_InitialPoses.Count; i++)
		{
			BonePose pose = m_InitialPoses[i];
			if (pose?.Transform == null)
				continue;

			pose.Transform.localPosition = pose.LocalPosition;
			pose.Transform.localRotation = pose.LocalRotation;
		}
	}

	private void AlignRootToRagdollPose()
	{
		if (m_RootBone == null)
			return;

		Vector3 rootBoneWorld = m_RootBone.position;
		Vector3 rootBoneLocal = GetInitialLocalPosition(m_RootBone);
		Vector3 targetRootPosition = rootBoneWorld - transform.rotation * rootBoneLocal;
		transform.position = targetRootPosition;

		if (m_NavMeshAgent != null && m_NavMeshAgent.enabled && m_NavMeshAgent.isOnNavMesh)
			m_NavMeshAgent.Warp(targetRootPosition);
	}

	private void AlignRootToRagdollPosePreservingCurrentPose()
	{
		if (m_RootBone == null)
			return;

		if (m_RootBoneTransforms == null ||
		    m_RootBoneWorldPositions == null ||
		    m_RootBoneWorldRotations == null ||
		    m_RootBoneTransforms.Length != m_RootBoneWorldPositions.Length ||
		    m_RootBoneTransforms.Length != m_RootBoneWorldRotations.Length)
		{
			if (m_IsRagdollActive)
				return;
			CacheInitialPoses();
		}

		for (int i = 0; i < m_RootBoneTransforms.Length; i++)
		{
			Transform bone = m_RootBoneTransforms[i];
			if (bone == null || bone == transform)
				continue;

			m_RootBoneWorldPositions[i] = bone.position;
			m_RootBoneWorldRotations[i] = bone.rotation;
		}

		AlignRootToRagdollPose();

		for (int i = 0; i < m_RootBoneTransforms.Length; i++)
		{
			Transform bone = m_RootBoneTransforms[i];
			if (bone == null || bone == transform)
				continue;

			bone.SetPositionAndRotation(m_RootBoneWorldPositions[i], m_RootBoneWorldRotations[i]);
		}
	}

	private Vector3 GetInitialLocalPosition(Transform _bone)
	{
		for (int i = 0; i < m_InitialPoses.Count; i++)
		{
			BonePose pose = m_InitialPoses[i];
			if (pose != null && pose.Transform == _bone)
				return pose.LocalPosition;
		}

		return _bone.localPosition;
	}

	private void ApplyImpulse(Vector3 _impulse)
	{
		Vector3 impulse = _impulse;
		if (impulse.sqrMagnitude < 0.0001f)
			impulse = (transform.forward * 0.35f + Vector3.down * 0.65f).normalized * m_DefaultImpulse +
			          Vector3.up * m_DefaultUpImpulse;

		Rigidbody rootBody = m_RootBone != null ? m_RootBone.GetComponent<Rigidbody>() : null;
		if (rootBody == null && m_Rigidbodies.Count > 0)
			rootBody = m_Rigidbodies[0];

		Vector3 horizontalImpulse = impulse;
		horizontalImpulse.y = 0f;
		Vector3 torqueAxis = horizontalImpulse.sqrMagnitude > 0.0001f
			? Vector3.Cross(horizontalImpulse.normalized, Vector3.up).normalized
			: transform.right;

		if (rootBody != null && !rootBody.isKinematic)
		{
			rootBody.AddForce(impulse, ForceMode.Impulse);
			Vector3 torque = torqueAxis * impulse.magnitude * m_FallTorqueMultiplier;
			rootBody.AddTorque(torque, ForceMode.Impulse);

			if (m_LogImpulse)
			{
				Debug.Log(
					$"[Ragdoll] {name} | ApplyImpulse (без хит-инфо)\n" +
					$"  impulse={impulse:F3} torque={torque:F3}",
					this);
			}
		}

		ApplyLimbImpactTorques(impulse, torqueAxis, RagdollFallProfile.HeavyDrop);
	}

	private void ApplyHitImpulse(DamageHitInfo _hitInfo, RagdollFallProfile _fallProfile)
	{
		Vector3 incomingDirection = _hitInfo.IncomingDirection.sqrMagnitude > 0.0001f
			? _hitInfo.IncomingDirection.normalized
			: transform.forward;

		Vector3 impulse = BuildProfileImpulse(incomingDirection, _hitInfo.BodyPart, _fallProfile);
		Rigidbody hitBody = ResolveHitRigidbody(_hitInfo.HitCollider);
		Rigidbody rootBody = m_RootBone != null ? m_RootBone.GetComponent<Rigidbody>() : null;

		Vector3 horizontalImpulse = impulse;
		horizontalImpulse.y = 0f;
		Vector3 torqueAxis = horizontalImpulse.sqrMagnitude > 0.0001f
			? Vector3.Cross(horizontalImpulse.normalized, Vector3.up).normalized
			: transform.right;

		Vector3 hitForce = impulse * m_HitBoneImpulseMultiplier;
		Vector3 hitTorque = torqueAxis * impulse.magnitude * m_HitBodyTorqueMultiplier;
		Vector3 rootForce = impulse * m_RootFollowThroughMultiplier;
		Vector3 rootTorque = torqueAxis * impulse.magnitude * m_FallTorqueMultiplier;

		if (m_LogImpulse)
		{
			Debug.Log(
				$"[Ragdoll] {name} | профиль={_fallProfile} | часть тела={_hitInfo.BodyPart}\n" +
				$"  входящее направление={incomingDirection:F3} (magnitude={_hitInfo.IncomingDirection.magnitude:F2})\n" +
				$"  импульс={impulse:F3} (|impulse|={impulse.magnitude:F2})\n" +
				$"  горизонтальная доля={horizontalImpulse.magnitude / impulse.magnitude:P0}\n" +
				$"  hitBody={hitBody?.name ?? "null"} hitForce={hitForce:F3} hitTorque={hitTorque:F3}\n" +
				$"  rootBody={rootBody?.name ?? "null"} rootForce={rootForce:F3} rootTorque={rootTorque:F3}",
				this);
		}

		if (hitBody != null && !hitBody.isKinematic)
		{
			hitBody.AddForce(hitForce, ForceMode.Impulse);
			hitBody.AddTorque(hitTorque, ForceMode.Impulse);
		}

		if (rootBody != null && !rootBody.isKinematic && rootBody != hitBody)
		{
			rootBody.AddForce(rootForce, ForceMode.Impulse);
			rootBody.AddTorque(rootTorque, ForceMode.Impulse);
		}

		ApplyLimbImpactTorques(impulse, torqueAxis, _fallProfile);
	}

	private void ApplyLimbImpactTorques(Vector3 _impulse, Vector3 _torqueAxis, RagdollFallProfile _fallProfile)
	{
		if (m_LimbImpactAngularSpeed <= 0f ||
		    _impulse.sqrMagnitude < 0.0001f ||
		    _torqueAxis.sqrMagnitude < 0.0001f)
			return;

		float shoulderProfile = 1f;
		float legProfile = 1f;
		switch (_fallProfile)
		{
			case RagdollFallProfile.SideSpin:
				shoulderProfile = 1.25f;
				legProfile = 1.1f;
				break;
			case RagdollFallProfile.LegBuckle:
				shoulderProfile = 0.7f;
				legProfile = 1.4f;
				break;
			case RagdollFallProfile.ForwardCollapse:
				shoulderProfile = 0.9f;
				legProfile = 1.2f;
				break;
			case RagdollFallProfile.BackwardKnockback:
				shoulderProfile = 1.2f;
				legProfile = 1f;
				break;
		}

		Vector3 axis = _torqueAxis.normalized;
		ApplyLimbImpactTorque(m_ShoulderL, -axis, m_LimbImpactAngularSpeed * shoulderProfile);
		ApplyLimbImpactTorque(m_ShoulderR, -axis, m_LimbImpactAngularSpeed * shoulderProfile);
		ApplyLimbImpactTorque(m_UpperLegL, axis, m_LimbImpactAngularSpeed * legProfile);
		ApplyLimbImpactTorque(m_UpperLegR, axis, m_LimbImpactAngularSpeed * legProfile);
	}

	private void ApplyLimbImpactTorque(Rigidbody _body, Vector3 _axis, float _deltaAngularSpeed)
	{
		if (_body == null || _body.isKinematic || _deltaAngularSpeed <= 0f)
			return;

		float variance = Mathf.Clamp01(m_LimbImpactRandomVariance);
		float scale = UnityEngine.Random.Range(1f - variance, 1f + variance);
		Vector3 angularImpulse = UnitRagdollLimitMath.ComputeAngularImpulse(
			_body, _axis, _deltaAngularSpeed * scale);
		if (angularImpulse.sqrMagnitude > 0.00000001f)
			_body.AddTorque(angularImpulse, ForceMode.Impulse);
	}

	private Vector3 BuildProfileImpulse(Vector3 _incomingDirection, BodyPartType _bodyPart, RagdollFallProfile _fallProfile)
	{
		float randomScale = UnityEngine.Random.Range(1f - m_RandomImpulseVariance, 1f + m_RandomImpulseVariance);
		Vector3 side = Vector3.Cross(Vector3.up, _incomingDirection);
		if (side.sqrMagnitude < 0.0001f)
			side = transform.right;
		side.Normalize();
		side *= UnityEngine.Random.Range(-1f, 1f);

		float incomingWeight, downWeight, sideWeight;
		switch (_fallProfile)
		{
			case RagdollFallProfile.ForwardCollapse:
				incomingWeight = 0.85f; downWeight = 0.3f; sideWeight = 0.1f;
				break;
			case RagdollFallProfile.BackwardKnockback:
				incomingWeight = 0.9f; downWeight = 0.2f; sideWeight = 0.05f;
				break;
			case RagdollFallProfile.SideSpin:
				incomingWeight = 0.6f; downWeight = 0.4f; sideWeight = 0.7f;
				break;
			case RagdollFallProfile.LegBuckle:
				incomingWeight = 0.5f; downWeight = 0.7f; sideWeight = 0.1f;
				break;
			default:
				incomingWeight = 0.75f; downWeight = 0.45f; sideWeight = 0.1f;
				break;
		}

		Vector3 impulse = _incomingDirection * incomingWeight + Vector3.down * downWeight + side * m_RandomSideImpulse * sideWeight;

		float bodyPartScale = _bodyPart == BodyPartType.Head || _bodyPart == BodyPartType.Neck
			? 1.1f
			: (_bodyPart == BodyPartType.LeftLeg || _bodyPart == BodyPartType.RightLeg ? 0.8f : 1f);

		return impulse.normalized * m_DefaultImpulse * randomScale * bodyPartScale;
	}

	private void DecayRagdollAngularVelocity()
	{
		float decay = Mathf.Exp(-m_AngularDecayPerSecond * Time.fixedDeltaTime);
		float maxSpeedSqr = m_MaxRagdollAngularSpeed * m_MaxRagdollAngularSpeed;
		float averageLinearSpeed = 0f;
		int activeBodyCount = 0;

		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null || body.isKinematic)
				continue;

			averageLinearSpeed += body.linearVelocity.magnitude;
			activeBodyCount++;
		}

		if (activeBodyCount > 0)
		{
			averageLinearSpeed /= activeBodyCount;
			if (averageLinearSpeed < 0.4f)
				decay *= Mathf.Exp(-6f * Time.fixedDeltaTime);
		}

		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null || body.isKinematic)
				continue;

			if (!IsFiniteVector3(body.angularVelocity))
			{
				body.angularVelocity = Vector3.zero;
				continue;
			}

			Vector3 angularVelocity = body.angularVelocity * decay;
			if (!IsFiniteVector3(angularVelocity))
			{
				body.angularVelocity = Vector3.zero;
				continue;
			}

			if (angularVelocity.sqrMagnitude > maxSpeedSqr)
				angularVelocity = Vector3.ClampMagnitude(angularVelocity, m_MaxRagdollAngularSpeed);

			body.angularVelocity = angularVelocity;
		}
	}

	private static bool IsFiniteVector3(Vector3 _value)
	{
		return float.IsFinite(_value.x) && float.IsFinite(_value.y) && float.IsFinite(_value.z);
	}

	private void UpdateRagdollSettling()
	{
		float activeSeconds = Time.time - m_RagdollActivatedAt;
		if (m_IsRagdollSettled || m_SoftSettleStartedAt >= 0f || activeSeconds < m_SettleDelay)
			return;

		if (activeSeconds >= m_MaxAutoSettleSeconds && IsRagdollSafeToForceSettle())
		{
			StartSoftSettle();
			return;
		}

		if (!IsRagdollSlowEnoughToSleep())
		{
			m_SettleCandidateStartedAt = -1f;
			return;
		}

		if (m_SettleCandidateStartedAt < 0f)
		{
			m_SettleCandidateStartedAt = Time.time;
			return;
		}

		if (Time.time - m_SettleCandidateStartedAt >= m_SettleRequiredSeconds)
			StartSoftSettle();
	}

	private bool IsRagdollSlowEnoughToSleep()
	{
		float maxLinearSpeedSqr = m_SleepLinearSpeed * m_SleepLinearSpeed;
		float maxAngularSpeedSqr = m_SleepAngularSpeed * m_SleepAngularSpeed;

		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null || body.isKinematic)
				continue;

			if (body.linearVelocity.sqrMagnitude > maxLinearSpeedSqr ||
			    body.angularVelocity.sqrMagnitude > maxAngularSpeedSqr)
				return false;
		}

		return true;
	}

	private bool IsRagdollSafeToForceSettle()
	{
		float maxLinearSpeedSqr = m_ForceSettleMaxLinearSpeed * m_ForceSettleMaxLinearSpeed;
		float maxAngularSpeedSqr = m_ForceSettleMaxAngularSpeed * m_ForceSettleMaxAngularSpeed;
		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null || body.isKinematic)
				continue;

			if (body.linearVelocity.sqrMagnitude > maxLinearSpeedSqr ||
			    body.angularVelocity.sqrMagnitude > maxAngularSpeedSqr)
				return false;
		}

		return true;
	}

	private void StartSoftSettle()
	{
		m_SoftSettleStartedAt = Time.time;
	}

	private void UpdateSoftSettle()
	{
		if (m_SoftSettleStartedAt < 0f)
			return;

		float elapsed = Time.time - m_SoftSettleStartedAt;
		if (elapsed >= m_SoftSettleDuration)
		{
			m_SoftSettleStartedAt = -1f;
			FinishSoftSettle();
			return;
		}

		float t = elapsed / m_SoftSettleDuration;
		float linear = Mathf.Lerp(m_RagdollLinearDamping, m_SoftSettleLinearDamping, t);
		float angular = Mathf.Lerp(m_RagdollAngularDamping, m_SoftSettleAngularDamping, t);

		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null || body.isKinematic)
				continue;
			body.linearDamping = linear;
			body.angularDamping = angular;
		}
	}

	private void FinishSoftSettle()
	{
		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null || body.isKinematic)
				continue;

			body.linearVelocity = Vector3.zero;
			body.angularVelocity = Vector3.zero;
			body.linearDamping = m_RagdollLinearDamping;
			body.angularDamping = m_RagdollAngularDamping;
			if (m_MakeKinematicWhenSettled)
			{
				body.useGravity = false;
				body.isKinematic = true;
				body.interpolation = RigidbodyInterpolation.None;
				body.collisionDetectionMode = CollisionDetectionMode.Discrete;
			}

			body.Sleep();
		}

		m_IsRagdollSettled = true;
		SyncRootTransformToRootBone();
		m_NextRootSyncTime = Time.time + c_ActiveRagdollRootSyncInterval;
	}

	private void UpdateTransitionBlend()
	{
		if (m_TransitionBlendStartedAt < 0f)
			return;

		float elapsed = Time.time - m_TransitionBlendStartedAt;
		if (elapsed >= m_TransitionBlendDuration)
		{
			m_TransitionBlendStartedAt = -1f;
			for (int i = 0; i < m_Rigidbodies.Count; i++)
			{
				Rigidbody body = m_Rigidbodies[i];
				if (body == null || body.isKinematic)
					continue;
				body.linearDamping = m_RagdollLinearDamping;
				body.angularDamping = m_RagdollAngularDamping;
			}

			return;
		}

		float t = elapsed / m_TransitionBlendDuration;
		float linear = Mathf.Lerp(m_TransitionLinearDamping, m_RagdollLinearDamping, t);
		float angular = Mathf.Lerp(m_TransitionAngularDamping, m_RagdollAngularDamping, t);

		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null || body.isKinematic)
				continue;
			body.linearDamping = linear;
			body.angularDamping = angular;
		}
	}

	private void CaptureBonePositions()
	{
		m_RootPositionPrevious = transform.position;
		m_HasRootPositionPrevious = true;
	}

	private void FreezeWeaponControl()
	{
		ResolveWeaponControlComponents();
		DropWeaponOnKnockout();

		if (m_WeaponAiming != null)
		{
			m_WeaponAimingWasEnabled = m_WeaponAiming.enabled;
			m_WeaponAiming.enabled = false;
		}

		if (m_WeaponRecoil != null)
		{
			m_WeaponRecoilWasEnabled = m_WeaponRecoil.enabled;
			m_WeaponRecoil.enabled = false;
		}

		if (m_HandIk != null)
		{
			m_HandIkWasEnabled = m_HandIk.enabled;
			m_HandIk.enabled = false;
		}
	}

	private void DropWeaponOnKnockout()
	{
		if (m_WeaponDetachedOnKnockout)
			return;

		if (m_UnitEquipment == null)
			m_UnitEquipment = GetComponent<UnitEquipment>();
		if (m_UnitEquipment == null || m_UnitEquipment.MainWeaponRoot == null)
			return;

		Vector3 position;
		Quaternion rotation;
		Transform weaponRoot = m_UnitEquipment.MainWeaponRoot;
		position = weaponRoot.position;
		rotation = weaponRoot.rotation;

		Vector3 side = transform.right;
		side.y = 0f;
		if (side.sqrMagnitude < 0.0001f)
			side = transform.right;
		side.Normalize();

		position += side * m_WeaponDropSideOffset;
		position += Vector3.down * m_WeaponDropDownOffset;

		Vector3 dropImpulse = side * m_WeaponDropImpulse + Vector3.down * (m_WeaponDropImpulse * 0.35f);
		if (m_UnitEquipment.TryDetachMainWeaponToWorld(position, rotation, dropImpulse))
			m_WeaponDetachedOnKnockout = true;
	}

	private void RestoreWeaponToHand()
	{
		ResolveWeaponControlComponents();

		if (m_WeaponDetachedOnKnockout && m_UnitEquipment != null)
			m_UnitEquipment.RestoreDetachedMainWeaponToHand();

		RestoreWeaponControlComponents();
	}

	private void ResolveWeaponControlComponents()
	{
		if (m_UnitEquipment == null)
			m_UnitEquipment = GetComponent<UnitEquipment>();
		if (m_WeaponAiming == null)
			m_WeaponAiming = GetComponent<UnitWeaponAiming>();
		if (m_WeaponRecoil == null)
			m_WeaponRecoil = GetComponent<UnitWeaponRecoil>();
		if (m_HandIk == null)
			m_HandIk = GetComponentInChildren<AnimatorHandIk>(true);
	}

	private void RestoreWeaponControlComponents()
	{
		if (m_WeaponAiming != null)
			m_WeaponAiming.enabled = m_WeaponAimingWasEnabled;

		if (m_WeaponRecoil != null)
			m_WeaponRecoil.enabled = m_WeaponRecoilWasEnabled;

		if (m_HandIk != null)
			m_HandIk.enabled = m_HandIkWasEnabled;
	}

	private void IgnoreRagdollSelfCollision()
	{
		for (int i = 0; i < m_RagdollColliders.Count; i++)
		{
			Collider first = m_RagdollColliders[i];
			if (first == null)
				continue;

			for (int j = i + 1; j < m_RagdollColliders.Count; j++)
			{
				Collider second = m_RagdollColliders[j];
				if (second == null)
					continue;

				Physics.IgnoreCollision(first, second, true);
			}
		}
	}

	private Rigidbody ResolveHitRigidbody(Collider _hitCollider)
	{
		if (_hitCollider != null)
		{
			Rigidbody attached = _hitCollider.attachedRigidbody;
			if (attached != null)
				return attached;
		}

		return m_RootBone != null ? m_RootBone.GetComponent<Rigidbody>() : null;
	}

	private void RefreshVisionHitZones()
	{
		UnitVision vision = GetComponent<UnitVision>();
		if (vision != null)
			vision.RefreshBodyHitZones();
	}

	private void DisableJointsForDrag()
	{
		m_DisabledJointsForDrag.Clear();
		Joint[] joints = GetComponentsInChildren<Joint>(true);
		for (int i = 0; i < joints.Length; i++)
		{
			Joint joint = joints[i];
			if (joint == null)
				continue;

			m_DisabledJointsForDrag.Add(new JointDragState
			{
				Joint = joint,
				ConnectedBody = joint.connectedBody
			});
			joint.connectedBody = null;
		}
	}

	private void DisableJointsBetweenKinematicDragBodies(HashSet<Rigidbody> _kinematicBodies)
	{
		Joint[] joints = GetComponentsInChildren<Joint>(true);
		for (int i = 0; i < joints.Length; i++)
		{
			Joint joint = joints[i];
			if (joint == null || joint.connectedBody == null)
				continue;

			if (!joint.TryGetComponent(out Rigidbody ownBody))
				continue;

			if (!_kinematicBodies.Contains(ownBody) || !_kinematicBodies.Contains(joint.connectedBody))
				continue;

			m_DisabledJointsForDrag.Add(new JointDragState
			{
				Joint = joint,
				ConnectedBody = joint.connectedBody
			});
			joint.connectedBody = null;
		}
	}

	private void RestoreRagdollJointsAfterDrag()
	{
		for (int i = 0; i < m_DisabledJointsForDrag.Count; i++)
		{
			JointDragState state = m_DisabledJointsForDrag[i];
			if (state.Joint != null)
				state.Joint.connectedBody = state.ConnectedBody;
		}

		m_DisabledJointsForDrag.Clear();
	}

	private void ApplyContinuousCollisionForDynamicBodies(Rigidbody _gripBody)
	{
		m_CollisionDetectionRestore.Clear();

		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null || body.isKinematic || body == _gripBody)
				continue;

			m_CollisionDetectionRestore.Add(new CollisionDetectionRestore
			{
				Body = body,
				Mode = body.collisionDetectionMode
			});
			body.collisionDetectionMode = CollisionDetectionMode.Continuous;
		}
	}

	private void RestoreCollisionDetectionAfterDrag()
	{
		for (int i = 0; i < m_CollisionDetectionRestore.Count; i++)
		{
			CollisionDetectionRestore entry = m_CollisionDetectionRestore[i];
			if (entry.Body != null)
				entry.Body.collisionDetectionMode = entry.Mode;
		}

		m_CollisionDetectionRestore.Clear();
	}

	private void ApplyDragStabilization(Rigidbody _gripBody)
	{
		m_InterpolationRestore.Clear();

		for (int i = 0; i < m_Rigidbodies.Count; i++)
		{
			Rigidbody body = m_Rigidbodies[i];
			if (body == null || body.isKinematic || body == _gripBody)
				continue;

			m_InterpolationRestore.Add(new RigidbodyInterpolationRestore
			{
				Body = body,
				Interpolation = body.interpolation
			});

			body.interpolation = RigidbodyInterpolation.Interpolate;
			body.linearDamping = m_RagdollLinearDamping * m_DragLinearDampingMultiplier;
			body.angularDamping = m_RagdollAngularDamping * m_DragAngularDampingMultiplier;
		}
	}

	private void RestoreDragStabilization()
	{
		for (int i = 0; i < m_InterpolationRestore.Count; i++)
		{
			RigidbodyInterpolationRestore entry = m_InterpolationRestore[i];
			if (entry.Body != null)
				entry.Body.interpolation = entry.Interpolation;
		}

		m_InterpolationRestore.Clear();
	}

	private static Transform FindChildTransformByName(Transform _root, string _name)
	{
		if (_root == null)
			return null;

		Transform[] children = _root.GetComponentsInChildren<Transform>(true);
		for (int i = 0; i < children.Length; i++)
		{
			if (children[i] != null && children[i].name == _name)
				return children[i];
		}

		return null;
	}
	#endregion
}
