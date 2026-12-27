using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

/// <summary>
/// Presentation-only clone of a unit used as a cover/move ghost:
/// no MonoBehaviours (Animator kept), no colliders, no Rigidbody, no NavMeshAgent, no gameplay layers.
/// The pose is applied once on Show and the Animator is disabled afterwards; no per-frame cost.
/// </summary>
public sealed class UnitCoverGhostVisual
{
	#region Constants
	private const int c_GhostLayer = 2; // Ignore Raycast: excluded from selection/physics rays.
	private const float c_GhostAlpha = 0.72f;
	private const float c_PoseStepSeconds = 0.05f;
	private const int c_PoseSteps = 2;
	private const float c_SpineLeanDegrees = 22f;
	private const float c_Spine01Weight = 0.40f;

	private static readonly int s_NavSpeed = Animator.StringToHash("NavSpeed");
	private static readonly int s_NavStrafe = Animator.StringToHash("NavStrafe");
	private static readonly int s_NavForward = Animator.StringToHash("NavForward");
	private static readonly int s_LocomotionTier = Animator.StringToHash("LocomotionTier");
	private static readonly int s_LocomotionTierBlend = Animator.StringToHash("LocomotionTierBlend");
	private static readonly int s_Stance = Animator.StringToHash("Stance");
	private static readonly int s_StanceBlend = Animator.StringToHash("StanceBlend");
	private static readonly int s_WeaponMode = Animator.StringToHash("WeaponMode");
	private static readonly int s_WeaponReady = Animator.StringToHash("WeaponReady");
	private static readonly int s_WeaponStandIdle = Animator.StringToHash("WeaponStandIdle");
	private static readonly int s_AimPitch = Animator.StringToHash("AimPitch");
	private static readonly int s_AimTorsoPitch = Animator.StringToHash("AimTorsoPitch");

	private const string c_StandBasePath = "Base Layer.Rifle_Standing.Stand_Aim_Idle";
	private const string c_CrouchBasePath = "Base Layer.Rifle_Crouch.RifleCrouch_Idle_Ready";
	private const string c_HoldAimingState = "Aiming";
	private const string c_HoldCrouchAimingState = "Crouch_Aiming";
	private const string c_HoldOverheadState = "Overhead";
	private const string c_HideArmsStandingState = "HighReady";
	private const string c_HideArmsCrouchState = "Crouch_HighReady";
	#endregion

	#region Static Fields
	private static readonly Dictionary<Material, Material> s_GhostBySource = new Dictionary<Material, Material>(64);
	private static readonly Dictionary<System.Type, System.Type[]> s_RequiredTypes = new Dictionary<System.Type, System.Type[]>(64);
	#endregion

	#region Private Fields
	private GameObject m_Root;
	private Animator m_Animator;
	private Transform m_Spine01;
	private Transform m_Spine02;
	private int m_HideLayerIndex = -1;
	private int m_HideArmsLayerIndex = -1;
	private int m_HoldLayerIndex = -1;
	private int m_SignatureHash;
	private bool m_Active;
	private bool m_HideApplied;
	private bool m_LastHideLayer;
	private CoverPeekKind m_LastPeekKind;
	private CoverStance m_LastStance;
	private string m_LastHidePoseId;
	private Vector3 m_LastPosition;
	private Quaternion m_LastRotation;
	private bool m_HasPose;
	#endregion

	#region Public Properties
	public GameObject Root => m_Root;
	public Animator Animator => m_Animator;
	public int SignatureHash => m_SignatureHash;
	public bool IsActive => m_Active;
	public bool HideApplied => m_HideApplied;
	public CoverPeekKind LastPeekKind => m_LastPeekKind;
	public CoverStance LastStance => m_LastStance;
	public string LastHidePoseId => m_LastHidePoseId;
	public Vector3 LastPosition => m_LastPosition;
	public Quaternion LastRotation => m_LastRotation;
	#endregion

	#region Public Methods
	public static UnitCoverGhostVisual Create(Transform _sourceUnit, int _signatureHash, Transform _parent)
	{
		if (_sourceUnit == null)
			return null;
		GameObject source = _sourceUnit.gameObject;
		if (source == null)
			return null;

		GameObject holder = new GameObject("CoverGhostBuild");
		holder.SetActive(false);
		holder.transform.SetParent(_parent, false);
		GameObject clone = Object.Instantiate(source, holder.transform, false);
		clone.SetActive(false);
		StripGameplay(clone);
		ApplyGhostLook(clone);

		Animator animator = ResolveAnimator(clone);
		if (animator != null)
		{
			animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
			animator.applyRootMotion = false;
			animator.enabled = false;
		}

		clone.name = "CoverGhost_" + _signatureHash.ToString("X8");
		clone.transform.SetParent(_parent, false);
		clone.SetActive(false);
		Object.Destroy(holder);
		return new UnitCoverGhostVisual
		{
			m_Root = clone,
			m_Animator = animator,
			m_SignatureHash = _signatureHash
		};
	}

	public void Show(
		Vector3 _position,
		Quaternion _rotation,
		in CoverPeekState _peek,
		in CoverHideState _hide,
		bool _hideLayer)
	{
		if (m_Root == null)
			return;
		bool activated = !m_Root.activeSelf;
		if (activated)
			m_Root.SetActive(true);
		m_Root.transform.SetPositionAndRotation(_position, _rotation);
		m_Active = true;

		bool poseChanged = activated || !m_HasPose ||
		                   m_LastHideLayer != _hideLayer ||
		                   m_LastPeekKind != _peek.Kind ||
		                   m_LastStance != _peek.Stance ||
		                   (_hideLayer && m_LastHidePoseId != _hide.HidePoseId);
		if (!poseChanged)
		{
			m_LastPosition = _position;
			m_LastRotation = _rotation;
			return;
		}

		ApplyPose(in _peek, in _hide, _hideLayer);
		m_LastHideLayer = _hideLayer;
		m_LastPeekKind = _peek.Kind;
		m_LastStance = _peek.Stance;
		m_LastHidePoseId = _hide.HidePoseId;
		m_LastPosition = _position;
		m_LastRotation = _rotation;
		m_HasPose = true;
	}

	public void Hide()
	{
		m_Active = false;
		if (m_Root != null && m_Root.activeSelf)
			m_Root.SetActive(false);
	}

	public void Destroy()
	{
		m_Active = false;
		if (m_Root != null)
			Object.Destroy(m_Root);
		m_Root = null;
		m_Animator = null;
	}
	#endregion

	#region Pose
	private void ApplyPose(in CoverPeekState _peek, in CoverHideState _hide, bool _hideLayer)
	{
		if (m_Animator == null)
			return;
		if (m_HideLayerIndex < 0)
			m_HideLayerIndex = m_Animator.GetLayerIndex(CoverHidePose.LayerName);
		if (m_HideArmsLayerIndex < 0)
			m_HideArmsLayerIndex = m_Animator.GetLayerIndex(CoverHidePose.ArmsLayerName);
		if (m_HoldLayerIndex < 0)
			m_HoldLayerIndex = m_Animator.GetLayerIndex(UnitEquippedWeaponPose.WeaponHoldLayerName);

		m_Animator.enabled = true;
		if (_hideLayer)
			ApplyHidePose(in _hide);
		else
			ApplyPeekPose(in _peek);

		for (int i = 0; i < c_PoseSteps; i++)
			m_Animator.Update(c_PoseStepSeconds);
		if (!_hideLayer)
			ApplySideLean(in _peek);
		m_Animator.enabled = false;
	}

	private void ApplySideLean(in CoverPeekState _peek)
	{
		float sideSign;
		if (_peek.Kind == CoverPeekKind.SideRight)
			sideSign = 1f;
		else if (_peek.Kind == CoverPeekKind.SideLeft)
			sideSign = -1f;
		else
			return;
		if (m_Root == null)
			return;
		if (m_Spine01 == null)
			m_Spine01 = FindDeep(m_Root.transform, "Spine_01");
		if (m_Spine02 == null)
			m_Spine02 = FindDeep(m_Root.transform, "Spine_02");
		Vector3 forward = m_Root.transform.forward;
		forward.y = 0f;
		if (forward.sqrMagnitude < 0.0001f)
			return;
		forward.Normalize();
		float lean = c_SpineLeanDegrees * sideSign;
		float roll1 = -lean * c_Spine01Weight;
		float roll2 = -lean * (1f - c_Spine01Weight);
		if (m_Spine01 != null)
			m_Spine01.rotation = Quaternion.AngleAxis(roll1, forward) * m_Spine01.rotation;
		if (m_Spine02 != null)
			m_Spine02.rotation = Quaternion.AngleAxis(roll2, forward) * m_Spine02.rotation;
	}

	private static Transform FindDeep(Transform _root, string _name)
	{
		if (_root == null)
			return null;
		if (_root.name == _name)
			return _root;
		for (int i = 0; i < _root.childCount; i++)
		{
			Transform found = FindDeep(_root.GetChild(i), _name);
			if (found != null)
				return found;
		}

		return null;
	}

	private void ApplyPeekPose(in CoverPeekState _peek)
	{
		bool crouch = _peek.Stance == CoverStance.Crouch || _peek.Kind == CoverPeekKind.CrouchOver;
		int stance = crouch ? 1 : 0;
		SetBaseParameters(stance, crouch ? c_CrouchBasePath : c_StandBasePath);
		m_Animator.SetLayerWeight(0, 1f);
		if (m_HideLayerIndex >= 0)
			m_Animator.SetLayerWeight(m_HideLayerIndex, 0f);
		if (m_HideArmsLayerIndex >= 0)
			m_Animator.SetLayerWeight(m_HideArmsLayerIndex, 0f);
		if (m_HoldLayerIndex >= 0)
		{
			m_Animator.SetLayerWeight(m_HoldLayerIndex, 1f);
			string holdState;
			switch (_peek.Kind)
			{
				case CoverPeekKind.OverTop:
					holdState = c_HoldOverheadState;
					break;
				case CoverPeekKind.CrouchOver:
					holdState = c_HoldCrouchAimingState;
					break;
				default:
					holdState = crouch ? c_HoldCrouchAimingState : c_HoldAimingState;
					break;
			}

			m_Animator.CrossFadeInFixedTime(holdState, 0f, m_HoldLayerIndex, 0f);
		}

		m_HideApplied = false;
	}

	private void ApplyHidePose(in CoverHideState _hide)
	{
		SetBaseParameters(1, c_CrouchBasePath);
		m_Animator.SetLayerWeight(0, 1f);
		if (m_HoldLayerIndex >= 0)
			m_Animator.SetLayerWeight(m_HoldLayerIndex, 0f);

		bool lowHide = _hide.HidePoseId == CoverPoseIds.HideCrouchLow;
		if (lowHide && m_HideLayerIndex >= 0)
		{
			m_Animator.SetLayerWeight(m_HideLayerIndex, 1f);
			m_Animator.CrossFadeInFixedTime(CoverHidePose.StateName, 0f, m_HideLayerIndex, 0f);
		}
		else if (m_HideLayerIndex >= 0)
			m_Animator.SetLayerWeight(m_HideLayerIndex, 0f);

		if (m_HideArmsLayerIndex >= 0)
		{
			string armsState = _hide.Stance == CoverStance.Standing
				? c_HideArmsStandingState
				: c_HideArmsCrouchState;
			m_Animator.SetLayerWeight(m_HideArmsLayerIndex, 1f);
			m_Animator.CrossFadeInFixedTime(armsState, 0f, m_HideArmsLayerIndex, 0f);
			m_HideApplied = true;
		}
		else
			m_HideApplied = lowHide;
	}

	private void SetBaseParameters(int _stance, string _basePath)
	{
		m_Animator.SetFloat(s_NavSpeed, 0f);
		m_Animator.SetFloat(s_NavStrafe, 0f);
		m_Animator.SetFloat(s_NavForward, 1f);
		m_Animator.SetInteger(s_LocomotionTier, 0);
		m_Animator.SetFloat(s_LocomotionTierBlend, 0f);
		m_Animator.SetInteger(s_Stance, _stance);
		m_Animator.SetFloat(s_StanceBlend, _stance);
		m_Animator.SetInteger(s_WeaponMode, 0);
		m_Animator.SetBool(s_WeaponReady, true);
		m_Animator.SetInteger(s_WeaponStandIdle, 0);
		m_Animator.SetFloat(s_AimPitch, 0f);
		m_Animator.SetFloat(s_AimTorsoPitch, 0f);
		m_Animator.CrossFadeInFixedTime(_basePath, 0f, 0, 0f);
	}
	#endregion

	#region Strip And Look
	private static void StripGameplay(GameObject _root)
	{
		RemoveBehavioursDependencySafe(_root);

		NavMeshAgent[] agents = _root.GetComponentsInChildren<NavMeshAgent>(true);
		for (int i = 0; i < agents.Length; i++)
		{
			if (agents[i] != null)
				Object.DestroyImmediate(agents[i]);
		}

		Collider[] colliders = _root.GetComponentsInChildren<Collider>(true);
		for (int i = 0; i < colliders.Length; i++)
		{
			if (colliders[i] != null)
				Object.DestroyImmediate(colliders[i]);
		}

		Joint[] joints = _root.GetComponentsInChildren<Joint>(true);
		for (int i = 0; i < joints.Length; i++)
		{
			if (joints[i] != null)
				Object.DestroyImmediate(joints[i]);
		}

		Rigidbody[] bodies = _root.GetComponentsInChildren<Rigidbody>(true);
		for (int i = 0; i < bodies.Length; i++)
		{
			if (bodies[i] != null)
				Object.DestroyImmediate(bodies[i]);
		}

		CharacterController[] controllers = _root.GetComponentsInChildren<CharacterController>(true);
		for (int i = 0; i < controllers.Length; i++)
		{
			if (controllers[i] != null)
				Object.DestroyImmediate(controllers[i]);
		}

		AudioSource[] audioSources = _root.GetComponentsInChildren<AudioSource>(true);
		for (int i = 0; i < audioSources.Length; i++)
		{
			if (audioSources[i] != null)
				Object.DestroyImmediate(audioSources[i]);
		}

		Light[] lights = _root.GetComponentsInChildren<Light>(true);
		for (int i = 0; i < lights.Length; i++)
		{
			if (lights[i] != null)
				Object.DestroyImmediate(lights[i]);
		}

		ParticleSystem[] particles = _root.GetComponentsInChildren<ParticleSystem>(true);
		for (int i = 0; i < particles.Length; i++)
		{
			if (particles[i] != null)
				Object.DestroyImmediate(particles[i]);
		}

		LODGroup[] lodGroups = _root.GetComponentsInChildren<LODGroup>(true);
		for (int i = 0; i < lodGroups.Length; i++)
		{
			if (lodGroups[i] != null)
				Object.DestroyImmediate(lodGroups[i]);
		}
	}

	private static void RemoveBehavioursDependencySafe(GameObject _root)
	{
		MonoBehaviour[] behaviours = _root.GetComponentsInChildren<MonoBehaviour>(true);
		if (behaviours.Length == 0)
			return;
		bool[] removed = new bool[behaviours.Length];
		int remaining = behaviours.Length;
		int guard = 0;
		while (remaining > 0 && guard <= behaviours.Length)
		{
			guard++;
			for (int i = 0; i < behaviours.Length; i++)
			{
				if (removed[i])
					continue;
				if (behaviours[i] == null)
				{
					removed[i] = true;
					remaining--;
					continue;
				}

				if (IsRequiredByRemaining(behaviours, removed, i))
					continue;
				Object.DestroyImmediate(behaviours[i]);
				removed[i] = true;
				remaining--;
			}
		}
	}

	private static bool IsRequiredByRemaining(MonoBehaviour[] _behaviours, bool[] _removed, int _index)
	{
		System.Type requiredType = _behaviours[_index].GetType();
		for (int j = 0; j < _behaviours.Length; j++)
		{
			if (j == _index || _removed[j] || _behaviours[j] == null)
				continue;
			System.Type[] requirements = GetRequiredTypes(_behaviours[j].GetType());
			for (int r = 0; r < requirements.Length; r++)
			{
				if (requirements[r].IsAssignableFrom(requiredType))
					return true;
			}
		}

		return false;
	}

	private static System.Type[] GetRequiredTypes(System.Type _type)
	{
		if (s_RequiredTypes.TryGetValue(_type, out System.Type[] cached))
			return cached;
		object[] attributes = _type.GetCustomAttributes(typeof(RequireComponent), true);
		List<System.Type> required = null;
		for (int i = 0; i < attributes.Length; i++)
		{
			var require = (RequireComponent)attributes[i];
			AddRequiredType(require.m_Type0, ref required);
			AddRequiredType(require.m_Type1, ref required);
			AddRequiredType(require.m_Type2, ref required);
		}

		System.Type[] result = required != null ? required.ToArray() : System.Array.Empty<System.Type>();
		s_RequiredTypes[_type] = result;
		return result;
	}

	private static void AddRequiredType(System.Type _required, ref List<System.Type> _list)
	{
		if (_required == null)
			return;
		if (_list == null)
			_list = new List<System.Type>(2);
		_list.Add(_required);
	}

	private static Animator ResolveAnimator(GameObject _root)
	{
		Animator[] animators = _root.GetComponentsInChildren<Animator>(true);
		Animator chosen = null;
		for (int i = 0; i < animators.Length; i++)
		{
			Animator animator = animators[i];
			if (animator == null)
				continue;
			if (chosen == null)
			{
				chosen = animator;
				continue;
			}

			if (animator.layerCount > chosen.layerCount)
			{
				Object.DestroyImmediate(chosen);
				chosen = animator;
			}
			else
			{
				Object.DestroyImmediate(animator);
			}
		}

		return chosen;
	}

	private static void ApplyGhostLook(GameObject _root)
	{
		Transform[] transforms = _root.GetComponentsInChildren<Transform>(true);
		for (int i = 0; i < transforms.Length; i++)
		{
			if (transforms[i] != null)
				transforms[i].gameObject.layer = c_GhostLayer;
		}

		Renderer[] renderers = _root.GetComponentsInChildren<Renderer>(true);
		for (int i = 0; i < renderers.Length; i++)
		{
			Renderer renderer = renderers[i];
			if (renderer == null)
				continue;
			if (renderer is MeshRenderer || renderer is SkinnedMeshRenderer)
			{
				Material[] ghosts = BuildGhostMaterials(renderer.sharedMaterials);
				if (ghosts != null)
					renderer.sharedMaterials = ghosts;
				renderer.shadowCastingMode = ShadowCastingMode.Off;
				renderer.receiveShadows = false;
				renderer.lightProbeUsage = LightProbeUsage.Off;
				renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
				if (renderer is SkinnedMeshRenderer skinned)
					skinned.updateWhenOffscreen = true;
				continue;
			}

			renderer.enabled = false;
		}
	}

	private static Material[] BuildGhostMaterials(Material[] _shared)
	{
		if (_shared == null || _shared.Length == 0)
			return null;
		Material[] ghosts = new Material[_shared.Length];
		bool any = false;
		for (int i = 0; i < _shared.Length; i++)
		{
			ghosts[i] = GetOrCreateGhostMaterial(_shared[i]);
			if (ghosts[i] != null)
				any = true;
		}

		return any ? ghosts : null;
	}

	private static Material GetOrCreateGhostMaterial(Material _source)
	{
		if (_source == null)
			return null;
		if (s_GhostBySource.TryGetValue(_source, out Material cached) && cached != null)
			return cached;

		Material ghost = new Material(_source)
		{
			name = _source.name + " (CoverGhost)",
			hideFlags = HideFlags.HideAndDontSave
		};
		ApplyGhostTransparency(ghost);
		s_GhostBySource[_source] = ghost;
		return ghost;
	}

	private static void ApplyGhostTransparency(Material _material)
	{
		if (_material.HasProperty("_BaseColor"))
		{
			Color color = _material.GetColor("_BaseColor");
			color.a = Mathf.Clamp01(color.a * c_GhostAlpha);
			_material.SetColor("_BaseColor", color);
		}

		if (_material.HasProperty("_Color"))
		{
			Color color = _material.GetColor("_Color");
			color.a = Mathf.Clamp01(color.a * c_GhostAlpha);
			_material.SetColor("_Color", color);
		}

		if (_material.HasProperty("_Surface"))
			_material.SetFloat("_Surface", 1f);
		if (_material.HasProperty("_Blend"))
			_material.SetFloat("_Blend", 0f);
		if (_material.HasProperty("_AlphaClip"))
			_material.SetFloat("_AlphaClip", 0f);
		if (_material.HasProperty("_SrcBlend"))
			_material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
		if (_material.HasProperty("_DstBlend"))
			_material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
		if (_material.HasProperty("_SrcBlendAlpha"))
			_material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
		if (_material.HasProperty("_DstBlendAlpha"))
			_material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
		if (_material.HasProperty("_ZWrite"))
			_material.SetFloat("_ZWrite", 0f);

		_material.DisableKeyword("_ALPHATEST_ON");
		_material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
		_material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
		_material.SetOverrideTag("RenderType", "Transparent");
		_material.SetShaderPassEnabled("DepthOnly", false);
		_material.SetShaderPassEnabled("SHADOWCASTER", false);
		_material.renderQueue = (int)RenderQueue.Transparent;
	}
	#endregion
}
