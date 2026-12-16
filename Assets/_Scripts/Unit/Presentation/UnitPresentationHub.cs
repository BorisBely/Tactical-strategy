using UnityEngine;

/// <summary>
/// ARCH.2.11.2–2.11.6: per-unit presentation hub — dirty coalescing, local LOD, apply gates.
/// Nav locomotion facing/animator commit remains on frozen <see cref="NavDriverPresentationDirty"/>.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(4)]
public sealed class UnitPresentationHub : MonoBehaviour
{
	#region Private Fields
	private readonly UnitPresentationDirty m_Dirty = new UnitPresentationDirty();
	private UnitNavLocomotionDriver m_NavDriver;
	private UnitNavState m_NavState;
	private UnitLifeState m_LastLifeState = UnitLifeState.Alive;
	private PresentationLodBand m_LodBand = PresentationLodBand.Near;
	private PresentationLodBand m_OverrideLodBand = PresentationLodBand.Near;
	private bool m_HasLodOverride;
	private bool m_AllowIkThisFrame;
	private bool m_AllowAimThisFrame;
	private bool m_ForcePresentation;
	private bool m_Moving;
	private bool m_CombatRelevant;
	private bool m_IkActive = true;
	private float m_LastIkTime = -999f;
	private float m_LastAimTime = -999f;
	private float m_LastLodResolveTime;
	private UnitPerformanceLOD m_PerfLod;
	private int m_LastStanceFingerprint = int.MinValue;
	private PresentationDirtyKind m_ConsumedDirty;
	#endregion

	#region Public Properties
	public UnitPresentationDirty Dirty => m_Dirty;
	public PresentationLodBand LodBand => m_LodBand;
	public bool AllowIkThisFrame => m_AllowIkThisFrame;
	public bool AllowAimThisFrame => m_AllowAimThisFrame;
	public PresentationDirtyKind ConsumedDirty => m_ConsumedDirty;
	public bool IsRegistered { get; private set; }
	public bool ForcePresentation => m_ForcePresentation;
	public bool HasLodOverride => m_HasLodOverride;
	public PresentationLodBand OverrideLodBand => m_OverrideLodBand;
	public bool IkActive => m_IkActive;
	#endregion

	#region Public Methods
	public static UnitPresentationHub Ensure(GameObject _root)
	{
		if (_root == null)
			return null;
		if (!_root.TryGetComponent(out UnitPresentationHub hub))
			hub = _root.AddComponent<UnitPresentationHub>();
		return hub;
	}

	public void RegisterWithScheduler()
	{
		if (IsRegistered)
			return;
		UnitPresentationScheduler.Register(this);
		IsRegistered = true;
	}

	public void UnregisterFromScheduler()
	{
		if (!IsRegistered)
			return;
		UnitPresentationScheduler.Unregister(this);
		IsRegistered = false;
	}

	public void Mark(PresentationDirtyKind _kind)
	{
		m_Dirty.Mark(_kind);
		PresentationPerfRollup.RecordDirtyEvent();
	}

	public void MarkAll() => Mark((PresentationDirtyKind)~0);

	public void SetForcePresentation(bool _force) => m_ForcePresentation = _force;

	public void SetIkActive(bool _active) => m_IkActive = _active;

	public void SetCombatRelevant(bool _relevant) => m_CombatRelevant = _relevant;

	public void SetMoving(bool _moving) => m_Moving = _moving;

	public void SetLodOverride(PresentationLodBand _band, bool _enabled)
	{
		m_HasLodOverride = _enabled;
		m_OverrideLodBand = _band;
	}

	public void PrepareFrame()
	{
		ResolveLodIfNeeded();
		ObserveNavSignals();
		m_ConsumedDirty = m_Dirty.ConsumeAll();
		if (m_ConsumedDirty != PresentationDirtyKind.None)
			PresentationPerfRollup.RecordCoalescedApply();

		float now = Time.time;
		float ikInterval = PresentationLodPolicy.IkIntervalSeconds(m_LodBand);
		var ikInput = new PresentationApplyPolicy.IkInput
		{
			Force = m_ForcePresentation,
			Alive = m_LastLifeState == UnitLifeState.Alive,
			IkActive = m_IkActive,
			Moving = m_Moving,
			CombatRelevant = m_CombatRelevant,
			Lod = m_LodBand,
			Dirty = m_ConsumedDirty,
			SecondsSinceLastIk = now - m_LastIkTime,
			SecondsSinceLastAim = now - m_LastAimTime,
			IkIntervalSeconds = ikInterval,
			DistanceMeters = m_PerfLod != null ? m_PerfLod.DistanceMeters : 0f
		};

		m_AllowIkThisFrame = PresentationApplyPolicy.ShouldEvaluateIk(ikInput);
		m_AllowAimThisFrame = PresentationApplyPolicy.ShouldEvaluateAim(ikInput);
	}

	public bool TryBeginIk()
	{
		PresentationPerfRollup.RecordIkEvaluation();
		PresentationPerfRollup.RecordIkByLod(m_LodBand);
		if (!m_AllowIkThisFrame)
		{
			PresentationPerfRollup.RecordIkSkipped();
			return false;
		}

		m_LastIkTime = Time.time;
		return true;
	}

	public bool TryBeginAim()
	{
		PresentationPerfRollup.RecordAnimEvaluation();
		if (!m_AllowAimThisFrame)
		{
			PresentationPerfRollup.RecordAnimEarlyOut();
			return false;
		}

		m_LastAimTime = Time.time;
		return true;
	}

	public bool TryPushStanceAnimator(Animator _animator, int _stance, float _stanceBlend)
	{
		PresentationPerfRollup.RecordAnimEvaluation();
		int fp = PresentationApplyPolicy.BuildStanceFingerprint(_stance, _stanceBlend);
		var input = new PresentationApplyPolicy.AnimatorInput
		{
			Force = m_ForcePresentation,
			Fingerprint = fp,
			LastCommittedFingerprint = m_LastStanceFingerprint
		};
		if (!PresentationApplyPolicy.ShouldWriteAnimator(input))
		{
			PresentationPerfRollup.RecordAnimEarlyOut();
			return false;
		}

		if (_animator != null)
		{
			_animator.SetInteger(UnitAnimatorStance.ParamStance, _stance);
			_animator.SetFloat(UnitAnimatorStance.ParamStanceBlend, _stanceBlend);
		}

		m_LastStanceFingerprint = fp;
		PresentationPerfRollup.RecordAnimStateChange();
		PresentationPerfRollup.RecordAnimApply();
		return true;
	}

	public static void ResetForTests()
	{
		UnitPresentationScheduler.ResetForTests();
	}
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		TryGetComponent(out m_NavDriver);
		TryGetComponent(out m_NavState);
		HookNavEvents();
	}

	private void OnEnable()
	{
		RegisterWithScheduler();
		HookNavEvents();
	}

	private void OnDisable()
	{
		UnhookNavEvents();
		UnregisterFromScheduler();
	}
	#endregion

	#region Private Methods
	private void HookNavEvents()
	{
		if (m_NavState == null)
			TryGetComponent(out m_NavState);
		if (m_NavState == null)
			return;

		m_NavState.DestinationChanged -= OnNavDestinationChanged;
		m_NavState.MoveTierChanged -= OnNavMoveTierChanged;
		m_NavState.StanceChanged -= OnNavStanceChanged;
		m_NavState.FacingChanged -= OnNavFacingChanged;
		m_NavState.MovementStateChanged -= OnNavMovementStateChanged;
		m_NavState.ArrivalChanged -= OnNavArrivalChanged;

		m_NavState.DestinationChanged += OnNavDestinationChanged;
		m_NavState.MoveTierChanged += OnNavMoveTierChanged;
		m_NavState.StanceChanged += OnNavStanceChanged;
		m_NavState.FacingChanged += OnNavFacingChanged;
		m_NavState.MovementStateChanged += OnNavMovementStateChanged;
		m_NavState.ArrivalChanged += OnNavArrivalChanged;
	}

	private void UnhookNavEvents()
	{
		if (m_NavState == null)
			return;

		m_NavState.DestinationChanged -= OnNavDestinationChanged;
		m_NavState.MoveTierChanged -= OnNavMoveTierChanged;
		m_NavState.StanceChanged -= OnNavStanceChanged;
		m_NavState.FacingChanged -= OnNavFacingChanged;
		m_NavState.MovementStateChanged -= OnNavMovementStateChanged;
		m_NavState.ArrivalChanged -= OnNavArrivalChanged;
	}

	private void ObserveNavSignals()
	{
		m_LastLifeState = UnitLifeStateMath.Resolve(this);
		if (m_LastLifeState != UnitLifeState.Alive)
		{
			m_Moving = false;
			m_IkActive = false;
			return;
		}

		m_IkActive = true;
		if (m_NavDriver != null)
			m_Moving = m_NavDriver.IsMovingForPresentation;
	}

	private void ResolveLodIfNeeded()
	{
		if (m_HasLodOverride)
		{
			m_LodBand = m_OverrideLodBand;
			return;
		}

		UnitPerformanceLOD perfLod = UnitPerformanceLOD.Ensure(gameObject);
		if (perfLod != null)
		{
			m_PerfLod = perfLod;
			perfLod.SetCombatRelevant(m_CombatRelevant);
			m_LodBand = PerformanceLodPresentationAdapter.ResolveBand(perfLod);
			return;
		}

		float now = Time.unscaledTime;
		if (now - m_LastLodResolveTime < 0.2f)
			return;
		m_LastLodResolveTime = now;

		// Phase 5: shared camera cache (correct order) instead of raw Camera.main.
		Camera cam = VisualLod.ResolveActiveCamera();
		if (cam == null)
		{
			m_LodBand = PresentationLodBand.Near;
			return;
		}

		float dist = Vector3.Distance(cam.transform.position, transform.position);
		m_LodBand = PresentationLodPolicy.ResolveBand(dist);
	}

	private void OnNavDestinationChanged() => Mark(PresentationDirtyKind.Movement | PresentationDirtyKind.Facing | PresentationDirtyKind.LocomotionAnimator);
	private void OnNavMoveTierChanged() => Mark(PresentationDirtyKind.Movement | PresentationDirtyKind.LocomotionAnimator);
	private void OnNavStanceChanged() => Mark(PresentationDirtyKind.Stance | PresentationDirtyKind.Ik | PresentationDirtyKind.LocomotionAnimator);
	private void OnNavFacingChanged() => Mark(PresentationDirtyKind.Facing | PresentationDirtyKind.Aim);
	private void OnNavMovementStateChanged() => Mark(PresentationDirtyKind.Movement | PresentationDirtyKind.Facing | PresentationDirtyKind.LocomotionAnimator);
	private void OnNavArrivalChanged() => Mark(PresentationDirtyKind.Movement | PresentationDirtyKind.LocomotionAnimator);
	#endregion
}
