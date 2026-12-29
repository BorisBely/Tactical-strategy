using UnityEngine;

/// <summary>
/// Reusable per-unit cover runtime over <see cref="CoverSlot"/> (stage G1). Owns slot pose
/// selection (Aiming / Hide / Overhead / BlindLeft / BlindRight / AimLeft), root facing/position,
/// animator layers, hand-IK/weapon flags and lazy protection/edge evaluation.
/// No Update and no per-frame allocation: the owner calls <see cref="Tick"/> only while the unit
/// is actively bound to a slot; idle units do no work.
/// </summary>
public sealed class UnitCoverRuntime
{
	#region Nested Types
	public struct Bindings
	{
		public Transform Root;
		public Animator Animator;
		public UnitEquipment Equipment;
		public UnitEquippedWeaponPose EquippedPose;
		public AnimatorHandIk HandIk;
		public UnitSpineLean SpineLean;
		public UnitAnimatorStance Stance;
		public UnitWeaponReadyHandsLayer ReadyHands;
		public UnitWeaponFireController Fire;
		public UnitWeaponReloadController Reload;
		public UnitBusyState Busy;
		public TargetSelector Selector;

		public static Bindings Resolve(Transform _root, Animator _animator = null)
		{
			if (_root == null)
				return default;
			Animator animator = _animator != null ? _animator : _root.GetComponentInChildren<Animator>(true);
			return new Bindings
			{
				Root = _root,
				Animator = animator,
				Equipment = _root.GetComponentInChildren<UnitEquipment>(true),
				EquippedPose = _root.GetComponentInChildren<UnitEquippedWeaponPose>(true),
				HandIk = _root.GetComponentInChildren<AnimatorHandIk>(true),
				SpineLean = _root.GetComponentInChildren<UnitSpineLean>(true),
				Stance = _root.GetComponentInChildren<UnitAnimatorStance>(true),
				ReadyHands = _root.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true),
				Fire = _root.GetComponentInChildren<UnitWeaponFireController>(true),
				Reload = _root.GetComponentInChildren<UnitWeaponReloadController>(true),
				Busy = _root.GetComponentInChildren<UnitBusyState>(true),
				Selector = _root.GetComponentInChildren<TargetSelector>(true),
			};
		}
	}

	public struct Geometry
	{
		public CoverSlot Slot;
		public Vector3 PeekRootPosition;
		public Vector3 HideRootPosition;
		public Vector3 BaseFacing;
		public int LeanLevel;
		public bool HasProtectionFrame;
		public CoverProtectionFrame ProtectionFrame;
		public bool HasEdgeFrame;
		public CoverEdgePeekFrame EdgeFrame;

		public static bool TryCreate(CoverSlot _slot, ProtectionZone _zone, out Geometry _geometry)
		{
			_geometry = default;
			_geometry.Slot = _slot;
			// Side slots root near the cover edge (anchor + fixed-peek offset toward the edge)
			// and expose by leaning; Peek.Position is the already-shifted exposure point.
			int leanSide = SlotLeanSide(_slot.Peek.Kind);
			_geometry.PeekRootPosition = leanSide != 0 ? ResolveSideRoot(_slot) : _slot.Peek.Position;
			_geometry.HideRootPosition = _slot.Hide.Position;
			_geometry.LeanLevel = 3;
			Vector3 baseFacing = _slot.Facing;
			baseFacing.y = 0f;
			if (baseFacing.sqrMagnitude < 0.001f)
			{
				baseFacing = _slot.Peek.Direction;
				baseFacing.y = 0f;
			}
			if (baseFacing.sqrMagnitude < 0.001f)
				baseFacing = Vector3.forward;
			baseFacing.Normalize();
			_geometry.BaseFacing = baseFacing;
			if (_zone == null)
				return true;
			if (CoverProtectionMath.TryBuildFrame(in _slot, _geometry.HideRootPosition, _zone.Center,
				    _zone.Width * 0.5f, out CoverProtectionFrame protection))
			{
				_geometry.HasProtectionFrame = protection.IsValid;
				_geometry.ProtectionFrame = protection;
			}

			if (leanSide != 0 && _geometry.HasProtectionFrame &&
			    CoverEdgePeekMath.TryBuildFrame(in _geometry.ProtectionFrame, _geometry.PeekRootPosition,
				    CoverSlotSpec.StandingEyeHeight, leanSide, out CoverEdgePeekFrame edge))
			{
				_geometry.HasEdgeFrame = edge.IsValid;
				_geometry.EdgeFrame = edge;
			}

			return true;
		}

		public static int SlotLeanSide(CoverPeekKind _kind)
		{
			if (_kind == CoverPeekKind.SideRight)
				return 1;
			if (_kind == CoverPeekKind.SideLeft)
				return -1;
			return 0;
		}

		private static Vector3 ResolveSideRoot(in CoverSlot _slot)
		{
			Vector3 delta = _slot.Peek.Position - _slot.Anchor;
			delta.y = 0f;
			float length = delta.magnitude;
			if (length < 0.001f)
				return _slot.Anchor;
			float offset = Mathf.Min(CoverSlotSpec.SideRootOffsetMeters, length);
			return _slot.Anchor + delta / length * offset;
		}
	}

	private enum AppliedPose : byte
	{
		None = 0,
		Hide = 1,
		BlindOverhead = 2,
		BlindRight = 3,
		BlindLeft = 4,
		LeftAim = 5,
		AimNormal = 6,
		AimCrouch = 7,
	}
	#endregion

	#region Constants
	private const int c_AssemblyMask = (1 << 0) | (1 << 9) | (1 << 11);
	#endregion

	#region Private Fields
	private Bindings m_Bindings;
	private Geometry m_Geometry;
	private bool m_Bound;
	private bool m_HasTarget;
	private Transform m_TargetRoot;
	private Vector3 m_AimPoint;
	private CoverProtectionTracker m_ProtectionTracker;
	private CoverEdgePeekTracker m_EdgeTracker;
	private int m_HideLayer = -1;
	private int m_ArmsLayer = -1;
	private int m_HoldLayer = -1;
	private AppliedPose m_AppliedPose;
	private int m_AppliedLeanLevel;
	private int m_AppliedLeanSide;
	private bool m_AppliedReadyHandsSet;
	private WeaponPoseMode m_AppliedReadyHandsMode;
	private bool m_AppliedSuppressed;
	private bool m_SelectorHidden;
	#endregion

	#region Public Properties
	public bool IsBound => m_Bound;
	public bool IsPeek { get; private set; } = true;
	public bool BlindRequested { get; private set; }
	public bool BlindSwapFailed { get; private set; }
	public CoverBlindPoseKind BlindPoseKind { get; private set; }
	public bool SupportsBlindPeek => BlindPoseKind != CoverBlindPoseKind.None;
	public CoverPeekMode EffectivePeekMode =>
		IsPeek && BlindRequested && SupportsBlindPeek && CoverProtected ? CoverPeekMode.Blind : CoverPeekMode.Aiming;
	public bool IsBlindPeek => IsPeek && EffectivePeekMode == CoverPeekMode.Blind;
	public bool IsCrouchFallback =>
		IsPeek && BlindRequested && SupportsBlindPeek && BlindPoseKind == CoverBlindPoseKind.Overhead && !CoverProtected;
	public bool IsCoverLeftAim { get; private set; }
	public bool IsBlindLeft => IsBlindPeek && BlindPoseKind == CoverBlindPoseKind.SideLeft;
	public bool IsCoverHidden => !IsPeek;
	public bool IsCoverOverhead => IsBlindPeek;
	public bool CoverProtected { get; private set; } = true;
	public CoverProtectionVerdict CoverProtectionVerdict { get; private set; } = CoverProtectionVerdict.Protected;
	public bool CoverLeanNeeded { get; private set; }
	public CoverEdgePeekVerdict CoverEdgePeekVerdict { get; private set; } = CoverEdgePeekVerdict.InvalidFrame;
	public bool HasTarget => m_HasTarget;
	public Vector3 AimPoint => m_AimPoint;
	public CoverSlot Slot => m_Geometry.Slot;
	public Vector3 CurrentFacing { get; private set; }
	public Vector3 CurrentRootPosition { get; private set; }
	public int AppliedLeanLevel => m_AppliedLeanLevel;
	public int AppliedLeanSide => m_AppliedLeanSide;
	#endregion

	#region Public Methods
	public bool Bind(in Bindings _bindings, in Geometry _geometry, bool _forceBind = false)
	{
		if (!_forceBind && m_Bound)
			Unbind();
		m_Bindings = _bindings;
		m_Geometry = _geometry;
		m_Bound = _bindings.Root != null;
		m_TargetRoot = null;
		m_HasTarget = false;
		m_AimPoint = _geometry.PeekRootPosition;
		IsPeek = true;
		BlindRequested = false;
		BlindSwapFailed = false;
		IsCoverLeftAim = false;
		CoverProtected = true;
		CoverProtectionVerdict = CoverProtectionVerdict.Protected;
		CoverLeanNeeded = Geometry.SlotLeanSide(_geometry.Slot.Peek.Kind) != 0;
		CoverEdgePeekVerdict = CoverEdgePeekVerdict.InvalidFrame;
		m_ProtectionTracker.Reset();
		m_EdgeTracker.Reset();
		m_AppliedPose = AppliedPose.None;
		m_AppliedLeanLevel = -1;
		m_AppliedLeanSide = -2;
		m_AppliedReadyHandsSet = false;
		m_AppliedSuppressed = false;
		m_SelectorHidden = false;
		ResolveLayers();
		BlindPoseKind = ResolveBlindPoseKind(_geometry.Slot);
		if (!m_Bound)
			return false;
		ApplyPose(true);
		Tick(0f, 0f, true);
		return true;
	}

	public void Unbind()
	{
		if (!m_Bound)
			return;
		Release();
	}

	public void Release()
	{
		if (m_Bindings.Equipment != null && m_Bindings.Equipment.IsWeaponHeldInLeftHandForBlindLeft)
			m_Bindings.Equipment.EndBlindLeftHandSwap();
		RestoreSelectorForPeek();
		if (m_Bindings.EquippedPose != null)
		{
			m_Bindings.EquippedPose.SetCoverBlindLeft(false);
			m_Bindings.EquippedPose.SetCoverLeftAim(false);
			m_Bindings.EquippedPose.SetCoverOverhead(false);
			m_Bindings.EquippedPose.SetCoverHidden(false);
			m_Bindings.EquippedPose.SetWeaponHoldSuppressed(
				UnitEquippedWeaponPose.WeaponHoldSuppressReason.ExternalCarry, false, true);
		}
		if (m_Bindings.Animator != null)
		{
			if (m_HideLayer >= 0)
				m_Bindings.Animator.SetLayerWeight(m_HideLayer, 0f);
			if (m_ArmsLayer >= 0)
				m_Bindings.Animator.SetLayerWeight(m_ArmsLayer, 0f);
			if (m_HoldLayer >= 0)
				m_Bindings.Animator.SetLayerWeight(m_HoldLayer, 1f);
		}
		m_Bindings.SpineLean?.SetLeanLevel(0, 0);
		m_Bound = false;
		m_AppliedPose = AppliedPose.None;
		m_AppliedLeanLevel = -1;
		m_AppliedLeanSide = -2;
		BlindRequested = false;
		IsCoverLeftAim = false;
		BlindSwapFailed = false;
	}

	public void SetTarget(Transform _targetRoot, Vector3 _aimPoint)
	{
		m_TargetRoot = _targetRoot;
		m_AimPoint = _aimPoint;
		m_HasTarget = _targetRoot != null || _aimPoint.sqrMagnitude > 0.0001f;
	}

	public void ClearTarget()
	{
		m_TargetRoot = null;
		m_HasTarget = false;
	}

	public void RequestPeek(bool _peek)
	{
		if (!m_Bound)
			return;
		if (IsPeek == _peek)
			return;
		IsPeek = _peek;
		if (!_peek)
			BlindRequested = false;
		ApplyPose(false);
	}

	public void RequestBlind(bool _blind)
	{
		if (!m_Bound)
			return;
		if (BlindRequested == _blind)
			return;
		BlindRequested = _blind;
		ApplyPose(false);
	}

	public void Tick(float _nowSeconds, float _deltaTime, bool _forceEvaluation = false)
	{
		if (!m_Bound)
			return;

		UpdateProtection(_nowSeconds, _forceEvaluation);
		UpdateEdgeLean(_nowSeconds, _forceEvaluation);
		ApplyPose(false);
		UpdateRootPose();
	}

	private void UpdateProtection(float _nowSeconds, bool _forceEvaluation)
	{
		if (!m_Geometry.HasProtectionFrame)
		{
			CoverProtected = true;
			CoverProtectionVerdict = CoverProtectionVerdict.Protected;
			return;
		}

		CoverProtectionMath.UpdateIfNeeded(
			m_Geometry.ProtectionFrame,
			m_AimPoint,
			m_HasTarget,
			_nowSeconds,
			0.25f,
			CoverProtectionSettings.Default,
			ref m_ProtectionTracker,
			out CoverProtectionVerdict verdict,
			_forceEvaluation);
		CoverProtected = m_ProtectionTracker.IsProtected;
		CoverProtectionVerdict = verdict;
	}

	private void UpdateEdgeLean(float _nowSeconds, bool _forceEvaluation)
	{
		int leanSide = Geometry.SlotLeanSide(m_Geometry.Slot.Peek.Kind);
		if (leanSide == 0)
		{
			CoverLeanNeeded = false;
			CoverEdgePeekVerdict = CoverEdgePeekVerdict.Open;
			return;
		}

		if (!m_Geometry.HasEdgeFrame)
		{
			CoverLeanNeeded = true;
			CoverEdgePeekVerdict = CoverEdgePeekVerdict.LeanNeeded;
			return;
		}

		CoverEdgePeekMath.UpdateIfNeeded(
			m_Geometry.EdgeFrame,
			m_AimPoint,
			m_HasTarget,
			_nowSeconds,
			0.25f,
			CoverEdgePeekSettings.Default,
			ref m_EdgeTracker,
			out CoverEdgePeekVerdict verdict,
			_forceEvaluation);
		CoverLeanNeeded = m_EdgeTracker.NeedsLean;
		CoverEdgePeekVerdict = verdict;
	}

	private void ApplyPose(bool _force)
	{
		if (!m_Bound)
			return;

		CoverBlindPoseKind blindPoseKind = BlindPoseKind;
		bool blind = IsPeek && BlindRequested && blindPoseKind != CoverBlindPoseKind.None && CoverProtected;
		bool crouchFallback = IsPeek && BlindRequested &&
		                      blindPoseKind == CoverBlindPoseKind.Overhead && !CoverProtected;
		bool blindLeft = blind && blindPoseKind == CoverBlindPoseKind.SideLeft;
		if (blindLeft)
		{
			if (m_Bindings.Equipment == null || !m_Bindings.Equipment.TryBeginBlindLeftHandSwap())
			{
				BlindSwapFailed = true;
				blind = false;
				blindLeft = false;
				BlindPoseKind = CoverBlindPoseKind.None;
			}
		}
		if (!blindLeft && m_Bindings.Equipment != null &&
		    m_Bindings.Equipment.IsWeaponHeldInLeftHandForBlindLeft)
			m_Bindings.Equipment.EndBlindLeftHandSwap();

		bool leftAim = IsPeek && !blind && !crouchFallback &&
		               m_Geometry.Slot.Peek.Kind == CoverPeekKind.SideLeft && CoverLeanNeeded;
		IsCoverLeftAim = leftAim;

		if (!IsPeek)
			SuppressSelectorForHide();
		else
			RestoreSelectorForPeek();

		WeaponPoseMode wantedHands = IsPeek ? WeaponPoseMode.Aiming : WeaponPoseMode.HighReady;
		if (m_Bindings.ReadyHands != null &&
		    (!m_AppliedReadyHandsSet || m_AppliedReadyHandsMode != wantedHands || _force))
		{
			m_Bindings.ReadyHands.SetPoseModeWanted(wantedHands, false);
			m_AppliedReadyHandsSet = true;
			m_AppliedReadyHandsMode = wantedHands;
		}

		UnitEquippedWeaponPose pose = m_Bindings.EquippedPose;
		if (pose != null)
		{
			if (!IsPeek)
			{
				pose.SetCoverBlindLeft(false);
				pose.SetCoverLeftAim(false);
				pose.SetCoverOverhead(false);
				pose.SetCoverHidden(true);
				pose.SetWeaponHoldSuppressed(
					UnitEquippedWeaponPose.WeaponHoldSuppressReason.ExternalCarry, true, true);
				m_AppliedSuppressed = true;
			}
			else if (blind)
			{
				pose.SetCoverHidden(false);
				pose.SetCoverLeftAim(false);
				pose.SetCoverOverhead(true);
				pose.SetCoverBlindLeft(blindLeft);
				pose.SetWeaponHoldSuppressed(
					UnitEquippedWeaponPose.WeaponHoldSuppressReason.ExternalCarry, true, true);
				m_AppliedSuppressed = true;
			}
			else
			{
				pose.SetCoverBlindLeft(false);
				pose.SetCoverLeftAim(leftAim);
				pose.SetCoverHidden(false);
				pose.SetCoverOverhead(false);
				pose.SetWeaponHoldSuppressed(
					UnitEquippedWeaponPose.WeaponHoldSuppressReason.ExternalCarry, false, true);
				m_AppliedSuppressed = false;
			}
		}

		LocomotionStance targetStance = ResolveTargetStance(blind, crouchFallback);
		if (m_Bindings.Stance != null && m_Bindings.Stance.CurrentStance != targetStance)
			m_Bindings.Stance.RequestStance(targetStance);

		int leanLevel = 0;
		int leanSide = 0;
		if (IsPeek && !blind && !crouchFallback)
		{
			int side = Geometry.SlotLeanSide(m_Geometry.Slot.Peek.Kind);
			if (side != 0 && CoverLeanNeeded)
			{
				leanLevel = Mathf.Clamp(m_Geometry.LeanLevel, 0, UnitSpineLean.c_MaxLeanLevel);
				leanSide = side;
			}
		}
		if (m_Bindings.SpineLean != null &&
		    (m_AppliedLeanLevel != leanLevel || m_AppliedLeanSide != leanSide || _force))
		{
			m_Bindings.SpineLean.SetLeanLevel(leanLevel, leanSide);
			m_AppliedLeanLevel = leanLevel;
			m_AppliedLeanSide = leanSide;
		}

		AppliedPose appliedPose = ResolveAppliedPose(blind, crouchFallback, leftAim, targetStance);
		if (!_force && appliedPose == m_AppliedPose)
			return;
		ApplyAnimatorPose(appliedPose, blind, blindLeft, leftAim);
		m_AppliedPose = appliedPose;
	}

	private LocomotionStance ResolveTargetStance(bool _blind, bool _crouchFallback)
	{
		CoverSlot slot = m_Geometry.Slot;
		if (!IsPeek)
			return slot.Hide.Stance == CoverStance.Standing ? LocomotionStance.Standing : LocomotionStance.Crouch;
		if (_crouchFallback)
			return LocomotionStance.Crouch;
		if (_blind && BlindPoseKind == CoverBlindPoseKind.Overhead)
			return LocomotionStance.Crouch;
		return slot.Peek.Stance == CoverStance.Standing ? LocomotionStance.Standing : LocomotionStance.Crouch;
	}

	private AppliedPose ResolveAppliedPose(bool _blind, bool _crouchFallback, bool _leftAim, LocomotionStance _stance)
	{
		if (!IsPeek)
			return AppliedPose.Hide;
		if (_blind)
		{
			if (BlindPoseKind == CoverBlindPoseKind.Overhead)
				return AppliedPose.BlindOverhead;
			if (BlindPoseKind == CoverBlindPoseKind.SideRight)
				return AppliedPose.BlindRight;
			if (BlindPoseKind == CoverBlindPoseKind.SideLeft)
				return AppliedPose.BlindLeft;
		}
		if (_leftAim)
			return AppliedPose.LeftAim;
		return _stance == LocomotionStance.Crouch ? AppliedPose.AimCrouch : AppliedPose.AimNormal;
	}

	private void ApplyAnimatorPose(AppliedPose _pose, bool _blind, bool _blindLeft, bool _leftAim)
	{
		Animator animator = m_Bindings.Animator;
		if (animator == null)
			return;

		bool hide = _pose == AppliedPose.Hide;
		bool hideLayerActive = _pose == AppliedPose.BlindOverhead ||
		                       _pose == AppliedPose.BlindRight || _pose == AppliedPose.BlindLeft ||
		                       _leftAim;
		if (m_HideLayer >= 0)
		{
			animator.SetLayerWeight(m_HideLayer, hideLayerActive ? 1f : 0f);
			if (_pose == AppliedPose.BlindOverhead)
				animator.CrossFadeInFixedTime(CoverHidePose.OverheadStateName, 0f, m_HideLayer, 0f);
			else if (_pose == AppliedPose.BlindRight)
				animator.CrossFadeInFixedTime(CoverHidePose.BlindRightStateName, 0f, m_HideLayer, 0f);
			else if (_pose == AppliedPose.BlindLeft)
				animator.CrossFadeInFixedTime(CoverHidePose.BlindLeftStateName, 0f, m_HideLayer, 0f);
			else if (_leftAim)
				animator.CrossFadeInFixedTime(CoverHidePose.LeftAimStateName, 0f, m_HideLayer, 0f);
		}

		if (m_ArmsLayer >= 0)
		{
			animator.SetLayerWeight(m_ArmsLayer, hide ? 1f : 0f);
			if (hide)
				animator.CrossFadeInFixedTime(ResolveHideArmsState(), 0f, m_ArmsLayer, 0f);
		}

		bool holdActive = !hide && !_blind && !_leftAim;
		if (m_HoldLayer >= 0)
		{
			animator.SetLayerWeight(m_HoldLayer, holdActive ? 1f : 0f);
			if (holdActive)
			{
				bool crouch = _pose == AppliedPose.AimCrouch;
				string stateName = crouch
					? UnitEquippedWeaponPose.CrouchAimingStateName
					: UnitEquippedWeaponPose.AimingStateName;
				animator.CrossFadeInFixedTime(stateName, 0f, m_HoldLayer, 0f);
			}
		}
	}

	private string ResolveHideArmsState()
	{
		bool standing = m_Geometry.Slot.Hide.Stance == CoverStance.Standing ||
		                m_Geometry.Slot.Peek.Stance == CoverStance.Standing;
		return standing ? CoverHidePose.ArmsHighReadyStateName : CoverHidePose.ArmsCrouchHighReadyStateName;
	}

	private void UpdateRootPose()
	{
		Transform root = m_Bindings.Root;
		if (root == null)
			return;
		Vector3 facing = ResolveFacing(root);
		CurrentFacing = facing;
		Vector3 right = Vector3.Cross(Vector3.up, facing);
		bool blind = IsBlindPeek;
		bool crouchFallback = IsCrouchFallback;
		Vector3 position;
		if (!IsPeek || crouchFallback)
		{
			position = m_Geometry.HideRootPosition;
		}
		else if (blind && BlindPoseKind == CoverBlindPoseKind.SideRight)
		{
			position = m_Geometry.PeekRootPosition
			           - right * ArenaCoverSpec.BlindRightRootInsetMeters
			           - facing * ArenaCoverSpec.BlindRightRootBackOffsetMeters;
		}
		else if (blind && BlindPoseKind == CoverBlindPoseKind.SideLeft)
		{
			position = m_Geometry.PeekRootPosition
			           + right * ArenaCoverSpec.BlindLeftRootInsetMeters
			           - facing * ArenaCoverSpec.BlindLeftRootBackOffsetMeters;
		}
		else if (blind)
		{
			position = m_Geometry.HideRootPosition;
		}
		else
		{
			position = m_Geometry.PeekRootPosition;
		}

		position.y = 0f;
		CurrentRootPosition = position;
		root.SetPositionAndRotation(position, Quaternion.LookRotation(facing, Vector3.up));
	}

	private Vector3 ResolveFacing(Transform _root)
	{
		Vector3 toward = Vector3.zero;
		if (m_TargetRoot != null)
			toward = m_TargetRoot.position - _root.position;
		else if (m_HasTarget)
			toward = m_AimPoint - _root.position;
		toward.y = 0f;
		if (toward.sqrMagnitude < 0.0001f)
			return m_Geometry.BaseFacing;
		return toward.normalized;
	}

	public bool IsCoverPoseSettled()
	{
		if (!m_Bound)
			return false;
		Animator animator = m_Bindings.Animator;
		if (animator == null)
			return false;
		if (m_Bindings.Busy != null && m_Bindings.Busy.HasReason(UnitBusyState.BusyReason.StanceTransition))
			return false;
		if (m_Bindings.Reload != null && m_Bindings.Reload.IsReloadBusy)
			return false;
		if (m_Bindings.SpineLean != null && !m_Bindings.SpineLean.IsLeanSettled)
			return false;
		if (m_AppliedPose == AppliedPose.None)
			return false;
		if (m_HideLayer >= 0 && m_HoldLayer >= 0 &&
		    animator.IsInTransition(m_HideLayer))
			return false;
		if (m_ArmsLayer >= 0 && animator.IsInTransition(m_ArmsLayer))
			return false;
		if (m_HoldLayer >= 0 && m_AppliedPose != AppliedPose.None &&
		    animator.IsInTransition(m_HoldLayer))
			return false;
		return true;
	}
	#endregion

	#region Private Methods
	private void SuppressSelectorForHide()
	{
		if (m_SelectorHidden || m_Bindings.Selector == null)
			return;
		m_Bindings.Selector.SetSelectionSuppressedForDiagnostics(true);
		m_Bindings.Selector.SetSelectedTargetForDiagnostics(null, Vector3.zero);
		m_SelectorHidden = true;
	}

	private void RestoreSelectorForPeek()
	{
		if (!m_SelectorHidden || m_Bindings.Selector == null)
			return;
		m_Bindings.Selector.SetSelectionSuppressedForDiagnostics(false);
		if (m_TargetRoot != null)
			m_Bindings.Selector.SetSelectedTargetForDiagnostics(m_TargetRoot, m_AimPoint);
		else
			m_Bindings.Selector.SetSelectedTargetForDiagnostics(null, Vector3.zero);
		m_SelectorHidden = false;
	}

	private void ResolveLayers()
	{
		Animator animator = m_Bindings.Animator;
		m_HideLayer = animator != null ? animator.GetLayerIndex(CoverHidePose.LayerName) : -1;
		m_ArmsLayer = animator != null ? animator.GetLayerIndex(CoverHidePose.ArmsLayerName) : -1;
		m_HoldLayer = animator != null ? animator.GetLayerIndex(UnitEquippedWeaponPose.WeaponHoldLayerName) : -1;
	}

	private static CoverBlindPoseKind ResolveBlindPoseKind(in CoverSlot _slot)
	{
		float height = _slot.ProtectionHeight;
		if (ArenaCoverSpec.SupportsStandingHideOverheadFire(height))
			return CoverBlindPoseKind.Overhead;
		if (_slot.Peek.Kind == CoverPeekKind.SideLeft &&
		    ArenaCoverSpec.SupportsStandingBlindSideFire(height, _slot.Peek.Kind))
			return CoverBlindPoseKind.SideLeft;
		if (_slot.Peek.Kind == CoverPeekKind.SideRight &&
		    ArenaCoverSpec.SupportsStandingBlindSideFire(height, _slot.Peek.Kind))
			return CoverBlindPoseKind.SideRight;
		return CoverBlindPoseKind.None;
	}
	#endregion
}
