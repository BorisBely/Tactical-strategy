using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Адаптер/исполнитель выбора оружия AI. Не MonoBehaviour, живёт внутри UnitAIController.
/// Собирает структурный снимок, вызывает чистую политику и запускает существующие действия.
/// </summary>
public sealed class UnitAICombatWeaponExecutor
{
	#region Constants
	private const int c_OverlapCapacity = 32;
	private const int c_OverlapRootCapacity = 16;
	private const int c_BackblastHitCapacity = 16;
	private const int c_ArgSegmentCount = 14;
	private const float c_DefaultExplosionRadius = 7f;
	private const float c_ActiveTimeoutSeconds = 20f;
	#endregion

	#region Fields
	private UnitAIController m_Owner;
	private AICombatWeaponProfile m_Profile;
	private CharacterInventory m_Inventory;
	private UnitEquipment m_Equipment;
	private TargetSelector m_Selector;
	private UnitVision m_Vision;
	private UnitWeaponRuntime m_WeaponRuntime;
	private UnitWeaponFireController m_Fire;
	private UnitWeaponReloadController m_Reload;
	private UnitGrenadeThrowController m_Grenade;
	private UnitRocketLauncherOrderController m_Rocket;
	private UnitBusyState m_Busy;
	private UnitHealth m_Health;
	private UnitConsciousness m_Consciousness;
	private UnitVehicleMountState m_Mount;
	private UnitTeam m_Team;

	private readonly Collider[] m_Overlap = new Collider[c_OverlapCapacity];
	private readonly Transform[] m_OverlapRoots = new Transform[c_OverlapRootCapacity];
	private readonly RaycastHit[] m_RayHits = new RaycastHit[c_BackblastHitCapacity];

	private AICombatWeaponPlan m_Plan;
	private bool m_HasPlan;
	private bool m_Active;
	private AICombatWeaponKind m_ActiveKind;
	private AICombatWeaponDenyReason m_LastDenyReason;
	private RocketLauncherOrderResult m_LastRocketResult;
	private UnitGrenadeThrowController.GrenadeThrowResult m_LastGrenadeResult;
	private AICombatWeaponDenyReason m_LastRocketDeny;
	private float m_ActiveDeadline;

	private float m_NextSingleGrenadeTime;
	private float m_NextClusterFallbackTime;
	private float m_NextFailedAttemptTime;
	private float m_NextOpportunityCheckTime;
	private int m_GrenadesUsedOnTarget;
	private EntityId m_GrenadeTargetId;
	private bool m_PlanDirty = true;
	private bool m_FragCacheValid;
	private bool m_RocketCacheValid;
	private int m_CachedFragCount;
	private bool m_CachedRocketAvailable;
	#endregion

	#region Public Properties
	public bool HasActiveAlternative => m_Active;
	public AICombatWeaponDenyReason LastDenyReason => m_LastDenyReason;
	public RocketLauncherOrderResult LastRocketResult => m_LastRocketResult;
	public UnitGrenadeThrowController.GrenadeThrowResult LastGrenadeResult => m_LastGrenadeResult;
	public AICombatWeaponDenyReason LastRocketDeny => m_LastRocketDeny;
	public AICombatWeaponKind ActiveKind => m_ActiveKind;
	#endregion

	#region Initialization
	public void Initialize(UnitAIController _owner, AICombatWeaponProfile _profile)
	{
		m_Owner = _owner;
		m_Profile = AICombatWeaponProfile.Resolve(_profile);
		if (_owner == null)
			return;

		_owner.TryGetComponent(out m_Inventory);
		_owner.TryGetComponent(out m_Equipment);
		_owner.TryGetComponent(out m_Selector);
		_owner.TryGetComponent(out m_Vision);
		_owner.TryGetComponent(out m_WeaponRuntime);
		_owner.TryGetComponent(out m_Fire);
		_owner.TryGetComponent(out m_Reload);
		_owner.TryGetComponent(out m_Grenade);
		_owner.TryGetComponent(out m_Rocket);
		_owner.TryGetComponent(out m_Busy);
		_owner.TryGetComponent(out m_Health);
		_owner.TryGetComponent(out m_Consciousness);
		_owner.TryGetComponent(out m_Mount);
		_owner.TryGetComponent(out m_Team);
		m_PlanDirty = true;
		InvalidateResourceCache();
	}

	public void Unsubscribe()
	{
		if (m_Rocket != null)
			m_Rocket.OrderFinished -= HandleRocketFinished;
		if (m_Grenade != null)
		{
			m_Grenade.ThrowFinished -= HandleGrenadeFinished;
			m_Grenade.ReleaseValidator = null;
		}
	}

	public void CancelForControlChange()
	{
		CancelActive();
		m_HasPlan = false;
		m_LastDenyReason = AICombatWeaponDenyReason.NotEnemy;
		m_PlanDirty = true;
	}
	#endregion

	#region Events
	public void HandleTargetChanged()
	{
		if (m_Active)
			CancelActive();

		m_GrenadesUsedOnTarget = 0;
		m_GrenadeTargetId = default;
		m_LastDenyReason = AICombatWeaponDenyReason.NoTarget;
		m_PlanDirty = true;
		m_NextOpportunityCheckTime = 0f;
	}

	public void HandleInventoryChanged()
	{
		InvalidateResourceCache();
		m_PlanDirty = true;
		if (m_Active)
			return;

		m_LastDenyReason = AICombatWeaponDenyReason.None;
	}

	public void HandleRocketFinished(RocketLauncherOrderResult _result)
	{
		m_LastRocketResult = _result;
		if (m_Rocket != null)
			m_Rocket.FireValidator = null;
		if (!m_Active || m_ActiveKind != AICombatWeaponKind.RocketLauncher)
			return;
		m_Active = false;
		m_ActiveKind = AICombatWeaponKind.None;
		m_PlanDirty = true;
		if (_result != RocketLauncherOrderResult.Completed)
			m_NextFailedAttemptTime = Time.time + m_Profile.FailedAttemptCooldownSeconds;
	}

	public void HandleGrenadeFinished(UnitGrenadeThrowController.GrenadeThrowResult _result)
	{
		m_LastGrenadeResult = _result;
		if (!m_Active || m_ActiveKind != AICombatWeaponKind.FragGrenade)
			return;
		m_Active = false;
		m_ActiveKind = AICombatWeaponKind.None;
		m_PlanDirty = true;
		if (_result != UnitGrenadeThrowController.GrenadeThrowResult.Completed)
			m_NextFailedAttemptTime = Time.time + m_Profile.FailedAttemptCooldownSeconds;
	}
	#endregion

	#region Evaluation
	public void EvaluateAndExecute()
	{
		if (m_Owner == null || !m_Owner.IsAutonomousEnemy)
			return;

		if (m_Active)
		{
			TickActive();
			return;
		}

		if (Time.time < m_NextFailedAttemptTime)
		{
			m_LastDenyReason = AICombatWeaponDenyReason.GrenadeCooldown;
			return;
		}

		if (!m_PlanDirty && Time.time < m_NextOpportunityCheckTime)
			return;

		if (m_Owner.CurrentAction != UnitAIAction.Engage ||
		    m_Owner.CurrentState == UnitAIState.Retreat ||
		    m_Owner.CurrentState == UnitAIState.Flee)
		{
			m_LastDenyReason = AICombatWeaponDenyReason.ActionNotEngage;
			m_PlanDirty = false;
			return;
		}

		BuildContext(out AICombatWeaponContext context);
		AICombatWeaponDecision decision = AICombatWeaponPolicy.Evaluate(in context);
		m_LastDenyReason = decision.Reason;

		if (decision.Kind == AICombatWeaponKind.Primary || decision.Kind == AICombatWeaponKind.None)
		{
			m_PlanDirty = false;
			ScheduleNextOpportunity(context.FragGrenadeCount > 0);
			return;
		}

		if (decision.Kind == AICombatWeaponKind.FragGrenade)
		{
			if (TryStartGrenade(in context))
			{
				m_PlanDirty = false;
				return;
			}
		}
		else if (decision.Kind == AICombatWeaponKind.RocketLauncher)
		{
			if (TryStartRocket(in context))
			{
				m_PlanDirty = false;
				return;
			}
		}

		// Candidate rejected by real physics/authorization: do not retry immediately.
		m_NextFailedAttemptTime = Time.time + m_Profile.FailedAttemptCooldownSeconds;
		m_PlanDirty = true;
	}

	public void TickActive()
	{
		if (!m_Active)
			return;

		if (Time.time > m_ActiveDeadline)
		{
			CancelActive();
			m_LastDenyReason = AICombatWeaponDenyReason.Timeout;
			m_NextFailedAttemptTime = Time.time + m_Profile.FailedAttemptCooldownSeconds;
			return;
		}

		bool controllerBusy = m_ActiveKind == AICombatWeaponKind.FragGrenade
			? m_Grenade != null && m_Grenade.CurrentPhase != GrenadeThrowPhase.None
			: m_Rocket != null && m_Rocket.IsBusy;

		if (!controllerBusy)
		{
			m_Active = false;
			m_ActiveKind = AICombatWeaponKind.None;
			m_PlanDirty = true;
		}
	}
	#endregion

	#region Context build
	private void BuildContext(out AICombatWeaponContext context)
	{
		context = default;
		context.IsAutonomousEnemy = m_Owner != null && m_Owner.IsAutonomousEnemy;
		context.ActionAllowsEngage = m_Owner != null && m_Owner.CurrentAction == UnitAIAction.Engage;
		context.IsBusy = IsBusy();
		context.InVehicleOrTurret = IsMounted();
		context.PlanAlreadyActive = m_Active;

		Transform target = m_Selector != null ? m_Selector.GetEngageableSelectedTarget() : null;
		context.TargetAlive = target != null;
		context.TargetVisible = target != null &&
		                        m_Selector != null &&
		                        m_Selector.HasSelectedAimPoint;
		if (target == null || !context.TargetVisible)
		{
			context.TargetDistanceSqr = float.MaxValue;
			context.PrimaryEffectiveRangeSqr = 0f;
			context.TargetIsVehicle = false;
			return;
		}

		Vector3 aimPoint = m_Selector.GetEngageableAimPointWorld();
		context.TargetDistanceSqr = (aimPoint - m_Owner.transform.position).sqrMagnitude;
		context.TargetIsVehicle = target.GetComponentInParent<VehicleHealth>() != null;

		WeaponDefinition weapon = m_WeaponRuntime != null ? m_WeaponRuntime.CurrentWeaponDefinition : null;
		float effectiveRange = weapon != null ? weapon.EffectiveRangeMeters : 100f;
		float slack = m_Profile.PrimaryRangeSlack;
		float effectiveWithSlack = effectiveRange * slack;
		context.PrimaryEffectiveRangeSqr = effectiveWithSlack * effectiveWithSlack;

		context.PrimaryCanFire = m_WeaponRuntime != null &&
		                         (m_WeaponRuntime.HasRoundInChamber || m_WeaponRuntime.HasAmmoInMagazine);
		context.PrimaryCanReload = m_Reload != null && m_Reload.HasAmmoSourceForEquippedWeapon();

		context.FragGrenadeCount = CountFragGrenades();
		context.GrenadeThrowRangeValid = context.FragGrenadeCount > 0 && IsGrenadeRangeValid(aimPoint);
		context.GrenadeSelfSafe = context.FragGrenadeCount > 0 && IsGrenadeSelfSafe(aimPoint);
		context.GrenadeCooldownReady = Time.time >= m_NextSingleGrenadeTime;
		context.GrenadeArcSafe = true;
		context.GrenadeBlastSafe = true;

		EntityId targetId = target.GetEntityId();
		if (m_GrenadeTargetId != targetId)
		{
			m_GrenadeTargetId = targetId;
			m_GrenadesUsedOnTarget = 0;
		}

		context.GrenadesUsedOnTarget = m_GrenadesUsedOnTarget;
		context.GrenadeTargetLimit = m_Profile.GrenadePerTargetLimit;
		context.VisibleHostilesNearTarget = context.FragGrenadeCount > 0
			? CountVisibleHostilesNear(aimPoint)
			: 1;
		context.SingleGrenadeChancePassed = false;
		if (context.FragGrenadeCount > 0 && Time.time >= m_NextSingleGrenadeTime)
		{
			m_NextSingleGrenadeTime = Time.time + Random.Range(
				m_Profile.SingleGrenadeCooldownMinSeconds,
				m_Profile.SingleGrenadeCooldownMaxSeconds);
			context.SingleGrenadeChancePassed = Random.value <= m_Profile.SingleGrenadeChance;
		}

		context.RocketAvailable = HasUsableRocket();
		context.RocketRangeValid = context.RocketAvailable && IsRocketRangeValid(aimPoint);
		context.RocketBallisticsReachable = context.RocketAvailable;
		context.RocketBackblastSafe = context.RocketAvailable;
		context.RocketBlastSafe = context.RocketAvailable;
		context.RocketCooldownReady = context.RocketAvailable && Time.time >= m_NextFailedAttemptTime;
	}

	private void ScheduleNextOpportunity(bool _hasGrenades)
	{
		m_NextOpportunityCheckTime = _hasGrenades
			? Time.time + Random.Range(
				m_Profile.SingleGrenadeCooldownMinSeconds,
				m_Profile.SingleGrenadeCooldownMaxSeconds)
			: float.MaxValue;
	}

	private void InvalidateResourceCache()
	{
		m_FragCacheValid = false;
		m_RocketCacheValid = false;
	}
	#endregion

	#region Grenade
	private bool TryStartGrenade(in AICombatWeaponContext _context)
	{
		if (m_Grenade == null || m_Inventory == null || m_Grenade.Data == null)
			return false;

		ItemDefinition definition = FindFragGrenade();
		if (definition == null)
			return false;

		Transform target = m_Selector != null ? m_Selector.GetEngageableSelectedTarget() : null;
		if (target == null)
			return false;

		Vector3 aimPoint = m_Selector.GetEngageableAimPointWorld();
		Vector3 targetPoint = ProjectToGround(aimPoint);
		float explosionRadius = ResolveGrenadeRadius(definition);

		if (!IsGrenadeSelfSafe(targetPoint, explosionRadius) ||
		    !IsGrenadeArcSafe(targetPoint) ||
		    IsBlastUnsafe(targetPoint, explosionRadius))
		{
			m_LastDenyReason = AICombatWeaponDenyReason.GrenadeBlastUnsafe;
			return false;
		}

		if (!m_Grenade.CanStartThrow())
			return false;

		m_Grenade.BeginAiming();
		if (!m_Grenade.TrySetTargetPositionExact(targetPoint, out bool clamped) || clamped)
		{
			m_Grenade.CancelAiming();
			m_LastDenyReason = AICombatWeaponDenyReason.GrenadeOutOfRange;
			return false;
		}

		m_Grenade.SetSelectedType(GrenadeType.Fragmentation);
		if (m_Grenade.SelectedType != GrenadeType.Fragmentation)
		{
			m_Grenade.CancelAiming();
			return false;
		}

		m_Grenade.ReleaseValidator = ValidateGrenadeReleaseForAi;
		if (!m_Grenade.ConfirmThrow(false))
		{
			m_Grenade.CancelThrow();
			return false;
		}

		m_GrenadesUsedOnTarget++;
		m_Active = true;
		m_ActiveKind = AICombatWeaponKind.FragGrenade;
		m_ActiveDeadline = Time.time + c_ActiveTimeoutSeconds;

		AICombatWeaponPlan plan = default;
		plan.Kind = AICombatWeaponKind.FragGrenade;
		plan.Target = target;
		plan.TargetId = target.GetEntityId();
		plan.AimPoint = targetPoint;
		plan.HasAimPoint = true;
		plan.GrenadeDefinition = definition;
		plan.CreatedAt = Time.time;
		plan.Deadline = m_ActiveDeadline;
		plan.Attempts = m_GrenadesUsedOnTarget;
		m_Plan = plan;
		m_HasPlan = true;
		return true;
	}

	private bool ValidateGrenadeReleaseForAi(Vector3 _targetPoint)
	{
		float radius = ResolveGrenadeRadius(null);
		return !IsBlastUnsafe(_targetPoint, radius) &&
		       IsGrenadeSelfSafe(_targetPoint, radius);
	}

	private bool ValidateRocketReleaseForAi(Vector3 _targetPoint)
	{
		return !IsBlastUnsafe(_targetPoint, GetRocketExplosionRadius()) &&
		       IsBackblastSafe(_targetPoint);
	}

	private int CountFragGrenades()
	{
		if (m_FragCacheValid)
			return m_CachedFragCount;

		if (m_Inventory == null)
		{
			m_CachedFragCount = 0;
			m_FragCacheValid = true;
			return 0;
		}

		int count = 0;
		for (int i = 0; i < m_Inventory.BagCount; i++)
		{
			ItemDefinition definition = m_Inventory.BagItems[i].Definition;
			if (definition != null && definition.IsGrenade &&
			    definition.GrenadeType == GrenadeType.Fragmentation)
				count++;
		}

		m_CachedFragCount = count;
		m_FragCacheValid = true;
		return count;
	}

	private ItemDefinition FindFragGrenade()
	{
		if (m_Inventory == null)
			return null;

		for (int i = 0; i < m_Inventory.BagCount; i++)
		{
			ItemDefinition definition = m_Inventory.BagItems[i].Definition;
			if (definition != null && definition.IsGrenade &&
			    definition.GrenadeType == GrenadeType.Fragmentation)
				return definition;
		}

		return null;
	}

	private bool IsGrenadeRangeValid(Vector3 _point)
	{
		if (m_Grenade == null || m_Grenade.Data == null)
			return false;

		Vector3 origin = m_Owner.transform.position + Vector3.up * m_Grenade.Data.ReleaseHeight;
		float distance = Vector3.Distance(origin, _point);
		return distance >= m_Grenade.Data.MinRange &&
		       distance <= m_Grenade.Data.MaxRange &&
		       distance >= m_Profile.GrenadeMinSelfDistanceMeters;
	}

	private bool IsGrenadeSelfSafe(Vector3 _point)
	{
		return IsGrenadeSelfSafe(_point, ResolveGrenadeRadius(FindFragGrenade()));
	}

	private bool IsGrenadeSelfSafe(Vector3 _point, float _explosionRadius)
	{
		float safeDistance = Mathf.Max(
			m_Profile.GrenadeMinSelfDistanceMeters,
			_explosionRadius + 2f);
		return (_point - m_Owner.transform.position).sqrMagnitude >= safeDistance * safeDistance;
	}

	private float ResolveGrenadeRadius(ItemDefinition _definition)
	{
		if (m_Grenade == null || m_Grenade.Data == null)
			return c_DefaultExplosionRadius;

		ItemDefinition definition = _definition ?? FindFragGrenade();
		ExplosionProfile profile = m_Grenade.Data.ResolveExplosionProfile(definition);
		return profile != null ? profile.RadiusMeters : c_DefaultExplosionRadius;
	}

	private bool IsGrenadeArcSafe(Vector3 _targetPoint)
	{
		if (m_Grenade == null || m_Grenade.Data == null)
			return true;

		Vector3 origin = m_Owner.transform.position + Vector3.up * m_Grenade.Data.ReleaseHeight;
		Vector3 velocity = GrenadeProjectile.CalculateLaunchVelocity(origin, _targetPoint, m_Grenade.Data.ArcHeight);
		float gravity = Mathf.Abs(Physics.gravity.y);
		if (gravity < 0.01f)
			gravity = 9.81f;

		float heightDelta = _targetPoint.y - origin.y;
		float discriminant = velocity.y * velocity.y + 2f * gravity * heightDelta;
		if (discriminant < 0f)
			return false;
		float totalTime = (velocity.y + Mathf.Sqrt(discriminant)) / gravity;
		totalTime = Mathf.Clamp(totalTime, 0.25f, 4f);

		Vector3 previous = origin;
		int checkSegments = Mathf.Max(4, c_ArgSegmentCount / 2);
		for (int i = 1; i <= checkSegments; i++)
		{
			float t = totalTime * i / c_ArgSegmentCount;
			Vector3 next = origin + velocity * t + Vector3.down * (0.5f * gravity * t * t);
			if (IsWorldSegmentBlocked(previous, next))
				return false;
			previous = next;
		}

		return true;
	}
	#endregion

	#region Rocket
	private bool TryStartRocket(in AICombatWeaponContext _context)
	{
		if (m_Rocket == null || m_Inventory == null || m_Rocket.Data == null)
			return false;

		Transform target = m_Selector != null ? m_Selector.GetEngageableSelectedTarget() : null;
		if (target == null)
			return false;

		Vector3 aimPoint = m_Selector.GetEngageableAimPointWorld();
		if (!m_Rocket.TryGetBestLauncherBagIndex(out int bagIndex))
			return false;

		if (!IsRocketRangeValid(aimPoint) ||
		    !IsRocketBallisticsReachable(aimPoint) ||
		    !IsBackblastSafe(aimPoint) ||
		    IsBlastUnsafe(aimPoint, GetRocketExplosionRadius()))
		{
			m_LastDenyReason = AICombatWeaponDenyReason.RocketBallistics;
			return false;
		}

		if (!m_Rocket.TryStartOrderAtPoint(
			    bagIndex,
			    aimPoint,
			    target,
			    m_Selector != null ? m_Selector.SelectedTargetVelocity : Vector3.zero,
			    out RocketLauncherOrderDeny deny))
		{
			m_LastRocketDeny = MapRocketDeny(deny);
			m_LastDenyReason = m_LastRocketDeny;
			return false;
		}

		m_Rocket.FireValidator = ValidateRocketReleaseForAi;

		m_Active = true;
		m_ActiveKind = AICombatWeaponKind.RocketLauncher;
		m_ActiveDeadline = Time.time + c_ActiveTimeoutSeconds;

		AICombatWeaponPlan plan = default;
		plan.Kind = AICombatWeaponKind.RocketLauncher;
		plan.Target = target;
		plan.TargetId = target.GetEntityId();
		plan.AimPoint = aimPoint;
		plan.HasAimPoint = true;
		plan.LauncherBagIndex = bagIndex;
		plan.CreatedAt = Time.time;
		plan.Deadline = m_ActiveDeadline;
		plan.Attempts = 1;
		m_Plan = plan;
		m_HasPlan = true;
		return true;
	}

	private bool HasUsableRocket()
	{
		if (m_RocketCacheValid)
			return m_CachedRocketAvailable;

		m_CachedRocketAvailable = EvaluateHasUsableRocket();
		m_RocketCacheValid = true;
		return m_CachedRocketAvailable;
	}

	private bool EvaluateHasUsableRocket()
	{
		if (m_Rocket == null || m_Inventory == null)
			return false;

		if (!m_Rocket.TryGetBestLauncherBagIndex(out int bagIndex))
			return false;
		if (bagIndex < 0 || bagIndex >= m_Inventory.BagCount)
			return false;

		InventorySlotRuntimeData slot = m_Inventory.BagItems[bagIndex];
		if (slot.Definition == null || !slot.Definition.IsRocketLauncher)
			return false;

		if (slot.Definition.RocketLauncherType == RocketLauncherType.Disposable)
			return true;

		RocketLauncherRuntimeState state = slot.InstanceState != null
			? slot.InstanceState.RocketLauncherState
			: null;
		if (state != null && state.IsLoaded)
			return true;

		// Unloaded RPG is usable only if a compatible rocket exists in the bag.
		return HasRpgRocket(slot.Definition);
	}

	private bool HasRpgRocket(ItemDefinition _launcher)
	{
		if (m_Inventory == null || _launcher == null)
			return false;

		ItemDefinition rocket = _launcher.RpgRocketItemDefinition;
		for (int i = 0; i < m_Inventory.BagCount; i++)
		{
			ItemDefinition item = m_Inventory.BagItems[i].Definition;
			if (item == null)
				continue;
			if (rocket != null && item == rocket)
				return true;
			if (item.IsRpgRocketAmmo)
				return true;
		}

		return false;
	}

	private bool IsRocketRangeValid(Vector3 _point)
	{
		float distance = Vector3.Distance(m_Owner.transform.position, _point);
		float vision = m_Vision != null ? m_Vision.ResolvedMaxRange : 100f;
		return distance >= m_Profile.RocketMinRangeMeters && distance <= vision;
	}

	private bool IsRocketBallisticsReachable(Vector3 _point)
	{
		if (m_Rocket == null || m_Rocket.Data == null)
			return false;

		RocketLauncherType type = m_Inventory != null &&
		                          m_Rocket.TryGetBestLauncherBagIndex(out int bagIndex) &&
		                          bagIndex >= 0 &&
		                          bagIndex < m_Inventory.BagCount &&
		                          m_Inventory.BagItems[bagIndex].Definition != null
			? m_Inventory.BagItems[bagIndex].Definition.RocketLauncherType
			: RocketLauncherType.Rpg7;

		float speed = m_Rocket.Data.GetMuzzleSpeed(type);
		float gravity = m_Rocket.Data.ProjectileGravity;
		Vector3 origin = m_Owner.transform.position + Vector3.up * 1.4f + m_Owner.transform.forward * 0.5f;
		return RocketBallistics.TrySolveAimDirection(
			origin,
			_point,
			speed,
			gravity,
			out _,
			out _);
	}

	private float GetRocketExplosionRadius()
	{
		return m_Rocket != null && m_Rocket.Data != null && m_Rocket.Data.ExplosionProfile != null
			? m_Rocket.Data.ExplosionProfile.RadiusMeters
			: c_DefaultExplosionRadius;
	}

	private bool IsBackblastSafe(Vector3 _aimPoint)
	{
		if (m_Profile.RocketBackblastMeters <= 0f)
			return true;

		Vector3 backward = -m_Owner.transform.forward;
		int hitCount = Physics.RaycastNonAlloc(
			m_Owner.transform.position + Vector3.up * 1.2f,
			backward,
			m_RayHits,
			m_Profile.RocketBackblastMeters,
			~0,
			QueryTriggerInteraction.Ignore);

		for (int i = 0; i < hitCount; i++)
		{
			Collider collider = m_RayHits[i].collider;
			if (collider == null || collider.isTrigger)
				continue;
			if (collider.transform == m_Owner.transform || collider.transform.IsChildOf(m_Owner.transform))
				continue;
			return false;
		}

		return true;
	}
	#endregion

	#region Safety helpers
	private bool IsBlastUnsafe(Vector3 _point, float _radius)
	{
		bool incomplete;
		bool hitFriendly = ExplosionDamageService.WouldHitFriendlyNonAlloc(
			_point,
			_radius,
			m_Owner.gameObject,
			m_Overlap,
			out incomplete);
		return hitFriendly || incomplete;
	}

	private bool IsBusy()
	{
		if (m_Busy != null && m_Busy.IsBusy)
			return true;
		if (m_Grenade != null && m_Grenade.CurrentPhase != GrenadeThrowPhase.None)
			return true;
		if (m_Rocket != null && m_Rocket.IsBusy)
			return true;
		return false;
	}

	private bool IsMounted()
	{
		if (m_Mount != null && m_Mount.IsMounted)
			return true;
		return m_Equipment != null && m_Equipment.IsOperatingVehicleTurret;
	}

	private int CountVisibleHostilesNear(Vector3 _point)
	{
		AIPerceptionFrame frame = m_Owner.CurrentPerception;
		var contacts = frame.AllContacts;
		if (contacts == null)
			return 0;

		float radiusSqr = m_Profile.ClusterRadiusMeters * m_Profile.ClusterRadiusMeters;
		int count = 0;
		for (int i = 0; i < contacts.Count; i++)
		{
			AIContactKnowledge contact = contacts[i];
			if (contact.Target == null || !contact.Hostile || !contact.VisibleNow)
				continue;
			if (contact.Target.GetComponentInParent<VehicleHealth>() != null)
				continue;
			if ((contact.Target.position - _point).sqrMagnitude > radiusSqr)
				continue;
			count++;
			if (count >= 8)
				break;
		}

		if (count >= 2)
			return count;

		return Mathf.Max(count, CountOverlapHostiles(_point, radiusSqr));
	}

	private int CountOverlapHostiles(Vector3 _point, float _radiusSqr)
	{
		if (Time.time < m_NextClusterFallbackTime)
			return 0;

		m_NextClusterFallbackTime = Time.time + m_Profile.SingleGrenadeCooldownMaxSeconds;
		int hitCount = Physics.OverlapSphereNonAlloc(
			_point,
			m_Profile.ClusterRadiusMeters,
			m_Overlap,
			~0,
			QueryTriggerInteraction.Ignore);
		if (hitCount >= m_Overlap.Length)
			return 0;

		UnitTeam ownTeam = m_Team;
		int roots = 0;
		int count = 0;
		for (int i = 0; i < hitCount; i++)
		{
			Collider collider = m_Overlap[i];
			if (collider == null || collider.isTrigger)
				continue;

			Transform root = null;
			IExplosionDamageReceiver receiver = collider.GetComponentInParent<IExplosionDamageReceiver>();
			if (receiver == null || receiver is VehicleHealth)
				continue;
			root = receiver.ExplosionTargetTransform;
			if ((root.position - _point).sqrMagnitude > _radiusSqr)
				continue;

			bool duplicate = false;
			for (int j = 0; j < roots; j++)
			{
				if (m_OverlapRoots[j] == root)
				{
					duplicate = true;
					break;
				}
			}

			if (duplicate)
				continue;
			if (roots >= m_OverlapRoots.Length)
				return 0;
			m_OverlapRoots[roots++] = root;

			UnitTeam targetTeam = UnitTeam.Resolve(root);
			if (ownTeam != null && targetTeam != null &&
			    UnitTeam.AreHostile(ownTeam.Team, targetTeam.Team))
				count++;
		}

		return count;
	}

	private bool IsWorldSegmentBlocked(Vector3 _from, Vector3 _to)
	{
		Vector3 delta = _to - _from;
		float distance = delta.magnitude;
		if (distance < 0.01f)
			return false;

		int hitCount = Physics.RaycastNonAlloc(
			_from,
			delta / distance,
			m_RayHits,
			distance,
			~0,
			QueryTriggerInteraction.Ignore);

		for (int i = 0; i < hitCount; i++)
		{
			Collider collider = m_RayHits[i].collider;
			if (collider == null || collider.isTrigger)
				continue;
			if (collider.transform == m_Owner.transform || collider.transform.IsChildOf(m_Owner.transform))
				continue;
			if (PhysicsCoverGeometrySource.IsCharacterOrVehicle(collider))
				continue;
			return true;
		}

		return false;
	}

	private Vector3 ProjectToGround(Vector3 _point)
	{
		if (Physics.Raycast(_point + Vector3.up * 0.2f, Vector3.down, out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore))
			return hit.point;
		return _point;
	}

	private static AICombatWeaponDenyReason MapRocketDeny(RocketLauncherOrderDeny _deny)
	{
		return _deny switch
		{
			RocketLauncherOrderDeny.Busy => AICombatWeaponDenyReason.Busy,
			RocketLauncherOrderDeny.NoLauncher => AICombatWeaponDenyReason.NoRocket,
			RocketLauncherOrderDeny.NoRocket => AICombatWeaponDenyReason.NoRocket,
			RocketLauncherOrderDeny.OutOfRange => AICombatWeaponDenyReason.RocketOutOfRange,
			RocketLauncherOrderDeny.BallisticsUnreachable => AICombatWeaponDenyReason.RocketBallistics,
			RocketLauncherOrderDeny.UnsafeBackblast => AICombatWeaponDenyReason.RocketBackblastUnsafe,
			_ => AICombatWeaponDenyReason.RocketBallistics
		};
	}

	private void CancelActive()
	{
		if (!m_Active)
			return;

		if (m_ActiveKind == AICombatWeaponKind.FragGrenade)
			m_Grenade?.CancelThrow();
		else if (m_ActiveKind == AICombatWeaponKind.RocketLauncher)
			m_Rocket?.CancelOrder(true);

		m_Active = false;
		m_ActiveKind = AICombatWeaponKind.None;
	}
	#endregion
}
