using UnityEngine;

/// <summary>
/// PERF-DIAG A/B switches. Defaults keep production. Cached so per-frame reads do not hit PlayerPrefs.
/// </summary>
public static class PerformanceIsolation
{
	#region Constants
	private const string c_DisableActionLogKey = "PerfIsolation.DisableActionLog";
	private const string c_DisableDebugDrawKey = "PerfIsolation.DisableDebugDraw";
	private const string c_BypassSuppressionKey = "PerfIsolation.BypassSuppression";
	private const string c_DisableAiKey = "PerfIsolation.DisableAi";
	private const string c_DisablePerceptionKey = "PerfIsolation.DisablePerception";
	private const string c_DisableTargetSelectorKey = "PerfIsolation.DisableTargetSelector";
	private const string c_DisableNavigationKey = "PerfIsolation.DisableNavigation";
	private const string c_DisableAnimationIkKey = "PerfIsolation.DisableAnimationIk";
	private const string c_DisableWorldActionBarKey = "PerfIsolation.DisableWorldActionBar";
	private const string c_DisablePhysicsSimKey = "PerfIsolation.DisablePhysicsSim";
	private const string c_DisableCombatStackKey = "PerfIsolation.DisableCombatStack";
	private const string c_DisableRuntimeImguiKey = "PerfIsolation.DisableRuntimeImgui";
	private const string c_PerceptionThrottleKey = "PerfIsolation.PerceptionThrottleMul";
	private const string c_DisableVisionKey = "PerfIsolation.DisableVision";
	private const string c_SkipVisionScansKey = "PerfIsolation.SkipVisionScans";
	private const string c_DisableDetectionKey = "PerfIsolation.DisableDetection";
	private const string c_SkipTickContactsKey = "PerfIsolation.SkipTickContacts";
	private const string c_SkipAllyReportsKey = "PerfIsolation.SkipAllyReports";
	private const string c_SkipRaiseContactsKey = "PerfIsolation.SkipRaiseContacts";
	private const string c_AllocSamplerKey = "PerfIsolation.AllocSampler";
	private const string c_CpuSamplerKey = "PerfIsolation.CpuSampler";
	private const string c_SkipApplyVisionFrameKey = "PerfIsolation.SkipApplyVisionFrame";
	private const string c_DiagGateRefreshProfileKey = "PerfIsolation.DiagGateRefreshProfile";
	private const string c_DiagGateSmoothForwardKey = "PerfIsolation.DiagGateSmoothForward";
	private const string c_BypassSmoothForwardThrottleKey = "PerfIsolation.BypassSmoothForwardThrottle";
	private const string c_BypassProfileRefreshCacheKey = "PerfIsolation.BypassProfileRefreshCache";
	private const string c_BypassApplyVisionFrameCacheKey = "PerfIsolation.BypassApplyVisionFrameCache";
	private const string c_BypassNavigationDualTickKey = "PerfIsolation.BypassNavigationDualTick";
	private const string c_DisableNavDriverKey = "PerfIsolation.DisableNavDriver";
	private const string c_DisableRtsUnitMemberKey = "PerfIsolation.DisableRtsUnitMember";
	private const string c_SkipNavPathQueryKey = "PerfIsolation.SkipNavPathQuery";
	private const string c_DisableNavFacingKey = "PerfIsolation.DisableNavFacing";
	private const string c_DisableNavAnimatorPushKey = "PerfIsolation.DisableNavAnimatorPush";
	private const string c_BypassNavFacingGateKey = "PerfIsolation.BypassNavFacingGate";
	private const string c_BypassNavAnimatorPushGateKey = "PerfIsolation.BypassNavAnimatorPushGate";
	#endregion

	#region Private Fields
	private static bool s_Cached;
	private static bool s_DisableActionLog;
	private static bool s_DisableDebugDraw;
	private static bool s_BypassSuppression;
	private static bool s_DisableAi;
	private static bool s_DisablePerception;
	private static bool s_DisableTargetSelector;
	private static bool s_DisableNavigation;
	private static bool s_DisableAnimationIk;
	private static bool s_DisableWorldActionBar;
	private static bool s_DisablePhysicsSim;
	private static bool s_DisableCombatStack;
	private static bool s_DisableRuntimeImgui;
	private static int s_PerceptionThrottleMul = 1;
	private static bool s_DisableVision;
	private static bool s_SkipVisionScans;
	private static bool s_DisableDetection;
	private static bool s_SkipTickContacts;
	private static bool s_SkipAllyReports;
	private static bool s_SkipRaiseContacts;
	private static bool s_AllocSampler;
	private static bool s_CpuSampler;
	private static bool s_SkipApplyVisionFrame;
	private static bool s_DiagGateRefreshProfile;
	private static bool s_DiagGateSmoothForward;
	private static bool s_BypassSmoothForwardThrottle;
	private static bool s_BypassProfileRefreshCache;
	private static bool s_BypassApplyVisionFrameCache;
	private static bool s_BypassNavigationDualTick;
	private static bool s_DisableNavDriver;
	private static bool s_DisableRtsUnitMember;
	private static bool s_SkipNavPathQuery;
	private static bool s_DisableNavFacing;
	private static bool s_DisableNavAnimatorPush;
	private static bool s_BypassNavFacingGate;
	private static bool s_BypassNavAnimatorPushGate;
	#endregion

	#region Public Properties
	public static bool DisableActionLog
	{
		get { EnsureCache(); return s_DisableActionLog; }
		set { SetFlag(c_DisableActionLogKey, value, ref s_DisableActionLog); }
	}

	public static bool DisableDebugDraw
	{
		get { EnsureCache(); return s_DisableDebugDraw; }
		set { SetFlag(c_DisableDebugDrawKey, value, ref s_DisableDebugDraw); }
	}

	public static bool BypassSuppression
	{
		get { EnsureCache(); return s_BypassSuppression; }
		set { SetFlag(c_BypassSuppressionKey, value, ref s_BypassSuppression); }
	}

	public static bool DisableAi
	{
		get { EnsureCache(); return s_DisableAi; }
		set { SetFlag(c_DisableAiKey, value, ref s_DisableAi); }
	}

	public static bool DisablePerception
	{
		get { EnsureCache(); return s_DisablePerception; }
		set { SetFlag(c_DisablePerceptionKey, value, ref s_DisablePerception); }
	}

	public static bool DisableTargetSelector
	{
		get { EnsureCache(); return s_DisableTargetSelector; }
		set { SetFlag(c_DisableTargetSelectorKey, value, ref s_DisableTargetSelector); }
	}

	public static bool DisableNavigation
	{
		get { EnsureCache(); return s_DisableNavigation; }
		set { SetFlag(c_DisableNavigationKey, value, ref s_DisableNavigation); }
	}

	public static bool DisableAnimationIk
	{
		get { EnsureCache(); return s_DisableAnimationIk; }
		set { SetFlag(c_DisableAnimationIkKey, value, ref s_DisableAnimationIk); }
	}

	public static bool DisableWorldActionBar
	{
		get { EnsureCache(); return s_DisableWorldActionBar; }
		set { SetFlag(c_DisableWorldActionBarKey, value, ref s_DisableWorldActionBar); }
	}

	public static bool DisablePhysicsSim
	{
		get { EnsureCache(); return s_DisablePhysicsSim; }
		set
		{
			SetFlag(c_DisablePhysicsSimKey, value, ref s_DisablePhysicsSim);
			ApplyPhysicsMode();
		}
	}

	public static bool DisableCombatStack
	{
		get { EnsureCache(); return s_DisableCombatStack; }
		set { SetFlag(c_DisableCombatStackKey, value, ref s_DisableCombatStack); }
	}

	public static bool DisableRuntimeImgui
	{
		get { EnsureCache(); return s_DisableRuntimeImgui; }
		set { SetFlag(c_DisableRuntimeImguiKey, value, ref s_DisableRuntimeImgui); }
	}

	public static bool DisableVision
	{
		get { EnsureCache(); return s_DisableVision; }
		set { SetFlag(c_DisableVisionKey, value, ref s_DisableVision); }
	}

	public static bool SkipVisionScans
	{
		get { EnsureCache(); return s_SkipVisionScans; }
		set { SetFlag(c_SkipVisionScansKey, value, ref s_SkipVisionScans); }
	}

	public static bool DisableDetection
	{
		get { EnsureCache(); return s_DisableDetection; }
		set { SetFlag(c_DisableDetectionKey, value, ref s_DisableDetection); }
	}

	public static bool SkipTickContacts
	{
		get { EnsureCache(); return s_SkipTickContacts; }
		set { SetFlag(c_SkipTickContactsKey, value, ref s_SkipTickContacts); }
	}

	public static bool SkipAllyReports
	{
		get { EnsureCache(); return s_SkipAllyReports; }
		set { SetFlag(c_SkipAllyReportsKey, value, ref s_SkipAllyReports); }
	}

	public static bool SkipRaiseContacts
	{
		get { EnsureCache(); return s_SkipRaiseContacts; }
		set { SetFlag(c_SkipRaiseContactsKey, value, ref s_SkipRaiseContacts); }
	}

	public static bool RagdollProfiling { get; set; }

	public static bool AllocSampler
	{
		get { EnsureCache(); return s_AllocSampler; }
		set { SetFlag(c_AllocSamplerKey, value, ref s_AllocSampler); }
	}

	public static bool CpuSampler
	{
		get { EnsureCache(); return s_CpuSampler; }
		set { SetFlag(c_CpuSamplerKey, value, ref s_CpuSampler); }
	}

	public static bool SkipApplyVisionFrame
	{
		get { EnsureCache(); return s_SkipApplyVisionFrame; }
		set { SetFlag(c_SkipApplyVisionFrameKey, value, ref s_SkipApplyVisionFrame); }
	}

	public static bool DiagGateRefreshProfile
	{
		get { EnsureCache(); return s_DiagGateRefreshProfile; }
		set { SetFlag(c_DiagGateRefreshProfileKey, value, ref s_DiagGateRefreshProfile); }
	}

	public static bool DiagGateSmoothForward
	{
		get { EnsureCache(); return s_DiagGateSmoothForward; }
		set { SetFlag(c_DiagGateSmoothForwardKey, value, ref s_DiagGateSmoothForward); }
	}

	public static bool BypassSmoothForwardThrottle
	{
		get { EnsureCache(); return s_BypassSmoothForwardThrottle; }
		set { SetFlag(c_BypassSmoothForwardThrottleKey, value, ref s_BypassSmoothForwardThrottle); }
	}

	public static bool BypassProfileRefreshCache
	{
		get { EnsureCache(); return s_BypassProfileRefreshCache; }
		set { SetFlag(c_BypassProfileRefreshCacheKey, value, ref s_BypassProfileRefreshCache); }
	}

	public static bool BypassApplyVisionFrameCache
	{
		get { EnsureCache(); return s_BypassApplyVisionFrameCache; }
		set { SetFlag(c_BypassApplyVisionFrameCacheKey, value, ref s_BypassApplyVisionFrameCache); }
	}

	public static bool BypassNavigationDualTick
	{
		get { EnsureCache(); return s_BypassNavigationDualTick; }
		set { SetFlag(c_BypassNavigationDualTickKey, value, ref s_BypassNavigationDualTick); }
	}

	public static bool DisableNavDriver
	{
		get { EnsureCache(); return s_DisableNavDriver; }
		set { SetFlag(c_DisableNavDriverKey, value, ref s_DisableNavDriver); }
	}

	public static bool DisableRtsUnitMember
	{
		get { EnsureCache(); return s_DisableRtsUnitMember; }
		set { SetFlag(c_DisableRtsUnitMemberKey, value, ref s_DisableRtsUnitMember); }
	}

	public static bool SkipNavPathQuery
	{
		get { EnsureCache(); return s_SkipNavPathQuery; }
		set { SetFlag(c_SkipNavPathQueryKey, value, ref s_SkipNavPathQuery); }
	}

	public static bool DisableNavFacing
	{
		get { EnsureCache(); return s_DisableNavFacing; }
		set { SetFlag(c_DisableNavFacingKey, value, ref s_DisableNavFacing); }
	}

	public static bool DisableNavAnimatorPush
	{
		get { EnsureCache(); return s_DisableNavAnimatorPush; }
		set { SetFlag(c_DisableNavAnimatorPushKey, value, ref s_DisableNavAnimatorPush); }
	}

	public static bool BypassNavFacingGate
	{
		get { EnsureCache(); return s_BypassNavFacingGate; }
		set { SetFlag(c_BypassNavFacingGateKey, value, ref s_BypassNavFacingGate); }
	}

	public static bool BypassNavAnimatorPushGate
	{
		get { EnsureCache(); return s_BypassNavAnimatorPushGate; }
		set { SetFlag(c_BypassNavAnimatorPushGateKey, value, ref s_BypassNavAnimatorPushGate); }
	}

	public static int PerceptionThrottleMul
	{
		get
		{
			EnsureCache();
			return s_PerceptionThrottleMul < 1 ? 1 : s_PerceptionThrottleMul;
		}
		set
		{
			EnsureCache();
			int mul = value < 1 ? 1 : value;
			s_PerceptionThrottleMul = mul;
			PlayerPrefs.SetInt(c_PerceptionThrottleKey, mul);
			PlayerPrefs.Save();
		}
	}
	#endregion

	#region Unity Hooks
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		s_Cached = false;
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void AfterSceneLoad()
	{
		if (Application.isPlaying)
			ApplyPhysicsMode();
	}
	#endregion

	#region Public Methods
	public static void Clear()
	{
		DisableActionLog = false;
		DisableDebugDraw = false;
		BypassSuppression = false;
		DisableAi = false;
		DisablePerception = false;
		DisableTargetSelector = false;
		DisableNavigation = false;
		DisableAnimationIk = false;
		DisableWorldActionBar = false;
		DisableCombatStack = false;
		DisableRuntimeImgui = false;
		PerceptionThrottleMul = 1;
		DisableVision = false;
		SkipVisionScans = false;
		DisableDetection = false;
		SkipTickContacts = false;
		SkipAllyReports = false;
		SkipRaiseContacts = false;
		AllocSampler = false;
		CpuSampler = false;
		SkipApplyVisionFrame = false;
		DiagGateRefreshProfile = false;
		DiagGateSmoothForward = false;
		BypassSmoothForwardThrottle = false;
		BypassProfileRefreshCache = false;
		BypassApplyVisionFrameCache = false;
		BypassNavigationDualTick = false;
		DisableNavDriver = false;
		DisableRtsUnitMember = false;
		SkipNavPathQuery = false;
		DisableNavFacing = false;
		DisableNavAnimatorPush = false;
		BypassNavFacingGate = false;
		BypassNavAnimatorPushGate = false;
		DisablePhysicsSim = false;
	}

	public static void ApplyEditorClean()
	{
		Clear();
		DisableActionLog = true;
		DisableDebugDraw = true;
	}

	public static string Describe()
	{
		EnsureCache();
		return "log=" + (s_DisableActionLog ? "1" : "0") +
		       " draw=" + (s_DisableDebugDraw ? "1" : "0") +
		       " bypassSupp=" + (s_BypassSuppression ? "1" : "0") +
		       " ai=" + (s_DisableAi ? "1" : "0") +
		       " perception=" + (s_DisablePerception ? "1" : "0") +
		       " target=" + (s_DisableTargetSelector ? "1" : "0") +
		       " nav=" + (s_DisableNavigation ? "1" : "0") +
		       " animIk=" + (s_DisableAnimationIk ? "1" : "0") +
		       " hud=" + (s_DisableWorldActionBar ? "1" : "0") +
		       " phys=" + (s_DisablePhysicsSim ? "1" : "0") +
		       " combat=" + (s_DisableCombatStack ? "1" : "0") +
		       " imgui=" + (s_DisableRuntimeImgui ? "1" : "0") +
		       " percMul=" + PerceptionThrottleMul +
		       " visOff=" + (s_DisableVision ? "1" : "0") +
		       " skipScan=" + (s_SkipVisionScans ? "1" : "0") +
		       " detOff=" + (s_DisableDetection ? "1" : "0") +
		       " skipTickC=" + (s_SkipTickContacts ? "1" : "0") +
		       " skipAlly=" + (s_SkipAllyReports ? "1" : "0") +
		       " skipRaise=" + (s_SkipRaiseContacts ? "1" : "0") +
		       " allocSamp=" + (s_AllocSampler ? "1" : "0") +
		       " cpuSamp=" + (s_CpuSampler ? "1" : "0") +
		       " skipApplyFrame=" + (s_SkipApplyVisionFrame ? "1" : "0") +
		       " gateProfile=" + (s_DiagGateRefreshProfile ? "1" : "0") +
		       " gateSmooth=" + (s_DiagGateSmoothForward ? "1" : "0") +
		       " bypassSmooth=" + (s_BypassSmoothForwardThrottle ? "1" : "0") +
		       " bypassProfile=" + (s_BypassProfileRefreshCache ? "1" : "0") +
		       " bypassApplyFrame=" + (s_BypassApplyVisionFrameCache ? "1" : "0") +
		       " bypassNavDualTick=" + (s_BypassNavigationDualTick ? "1" : "0") +
		       " navDriverOff=" + (s_DisableNavDriver ? "1" : "0") +
		       " rtsMemberOff=" + (s_DisableRtsUnitMember ? "1" : "0") +
		       " skipPathQ=" + (s_SkipNavPathQuery ? "1" : "0") +
		       " navFacingOff=" + (s_DisableNavFacing ? "1" : "0") +
		       " navAnimOff=" + (s_DisableNavAnimatorPush ? "1" : "0") +
		       " bypassNavFacing=" + (s_BypassNavFacingGate ? "1" : "0") +
		       " bypassNavAnim=" + (s_BypassNavAnimatorPushGate ? "1" : "0");
	}

	public static void ApplyPhysicsMode()
	{
		EnsureCache();
		if (!Application.isPlaying)
			return;
		Physics.simulationMode = s_DisablePhysicsSim ? SimulationMode.Script : SimulationMode.FixedUpdate;
	}
	#endregion

	#region Private Methods
	private static void EnsureCache()
	{
		if (s_Cached)
			return;
		// Perf: action logging (80+ KB/s of string formatting + file IO in battle,
		// measured ~35ms/frame) defaults OFF; enable via Tools/Diagnostics menu
		// when debugging. Release builds exclude it entirely.
		s_DisableActionLog = PlayerPrefs.GetInt(c_DisableActionLogKey, 1) == 1;
		s_DisableDebugDraw = PlayerPrefs.GetInt(c_DisableDebugDrawKey, 0) == 1;
		s_BypassSuppression = PlayerPrefs.GetInt(c_BypassSuppressionKey, 0) == 1;
		s_DisableAi = PlayerPrefs.GetInt(c_DisableAiKey, 0) == 1;
		s_DisablePerception = PlayerPrefs.GetInt(c_DisablePerceptionKey, 0) == 1;
		s_DisableTargetSelector = PlayerPrefs.GetInt(c_DisableTargetSelectorKey, 0) == 1;
		s_DisableNavigation = PlayerPrefs.GetInt(c_DisableNavigationKey, 0) == 1;
		s_DisableAnimationIk = PlayerPrefs.GetInt(c_DisableAnimationIkKey, 0) == 1;
		s_DisableWorldActionBar = PlayerPrefs.GetInt(c_DisableWorldActionBarKey, 0) == 1;
		s_DisablePhysicsSim = PlayerPrefs.GetInt(c_DisablePhysicsSimKey, 0) == 1;
		s_DisableCombatStack = PlayerPrefs.GetInt(c_DisableCombatStackKey, 0) == 1;
		s_DisableRuntimeImgui = PlayerPrefs.GetInt(c_DisableRuntimeImguiKey, 0) == 1;
		s_DisableVision = PlayerPrefs.GetInt(c_DisableVisionKey, 0) == 1;
		s_SkipVisionScans = PlayerPrefs.GetInt(c_SkipVisionScansKey, 0) == 1;
		s_DisableDetection = PlayerPrefs.GetInt(c_DisableDetectionKey, 0) == 1;
		s_SkipTickContacts = PlayerPrefs.GetInt(c_SkipTickContactsKey, 0) == 1;
		s_SkipAllyReports = PlayerPrefs.GetInt(c_SkipAllyReportsKey, 0) == 1;
		s_SkipRaiseContacts = PlayerPrefs.GetInt(c_SkipRaiseContactsKey, 0) == 1;
		s_AllocSampler = PlayerPrefs.GetInt(c_AllocSamplerKey, 0) == 1;
		s_CpuSampler = PlayerPrefs.GetInt(c_CpuSamplerKey, 0) == 1;
		s_SkipApplyVisionFrame = PlayerPrefs.GetInt(c_SkipApplyVisionFrameKey, 0) == 1;
		s_DiagGateRefreshProfile = PlayerPrefs.GetInt(c_DiagGateRefreshProfileKey, 0) == 1;
		s_DiagGateSmoothForward = PlayerPrefs.GetInt(c_DiagGateSmoothForwardKey, 0) == 1;
		s_BypassSmoothForwardThrottle = PlayerPrefs.GetInt(c_BypassSmoothForwardThrottleKey, 0) == 1;
		s_BypassProfileRefreshCache = PlayerPrefs.GetInt(c_BypassProfileRefreshCacheKey, 0) == 1;
		s_BypassApplyVisionFrameCache = PlayerPrefs.GetInt(c_BypassApplyVisionFrameCacheKey, 0) == 1;
		s_BypassNavigationDualTick = PlayerPrefs.GetInt(c_BypassNavigationDualTickKey, 0) == 1;
		s_DisableNavDriver = PlayerPrefs.GetInt(c_DisableNavDriverKey, 0) == 1;
		s_DisableRtsUnitMember = PlayerPrefs.GetInt(c_DisableRtsUnitMemberKey, 0) == 1;
		s_SkipNavPathQuery = PlayerPrefs.GetInt(c_SkipNavPathQueryKey, 0) == 1;
		s_DisableNavFacing = PlayerPrefs.GetInt(c_DisableNavFacingKey, 0) == 1;
		s_DisableNavAnimatorPush = PlayerPrefs.GetInt(c_DisableNavAnimatorPushKey, 0) == 1;
		s_BypassNavFacingGate = PlayerPrefs.GetInt(c_BypassNavFacingGateKey, 0) == 1;
		s_BypassNavAnimatorPushGate = PlayerPrefs.GetInt(c_BypassNavAnimatorPushGateKey, 0) == 1;
		int mul = PlayerPrefs.GetInt(c_PerceptionThrottleKey, 1);
		s_PerceptionThrottleMul = mul < 1 ? 1 : mul;
		s_Cached = true;
	}

	private static void SetFlag(string _key, bool _value, ref bool _cache)
	{
		EnsureCache();
		_cache = _value;
		PlayerPrefs.SetInt(_key, _value ? 1 : 0);
		PlayerPrefs.Save();
	}
	#endregion
}
