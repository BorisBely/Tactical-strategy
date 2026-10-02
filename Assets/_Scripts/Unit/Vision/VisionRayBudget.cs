using UnityEngine;

/// <summary>
/// Global per-frame budget for vision LOS raycasts (UE AISense_Sight
/// MaxTracesPerTick analog). Candidates inside one observer are already
/// distance-sorted, so near (important) pairs consume first; the rest defer
/// to the next scans (self-healing via retest — callers must NOT write a
/// negative LOS cache entry on <see cref="VisionRayTake.Exhausted"/>, it
/// would poison visibility for the cache TTL with a false negative).
/// Formulas untouched — only the volume of raycasts per frame is capped.
/// </summary>
public static class VisionRayBudget
{
	#region Constants
	public const int DefaultRaysPerFrame = 160;
	#endregion

	#region Private Fields
	private static int s_Frame = -1;
	private static int s_Used;
	private static int s_RayLimit = DefaultRaysPerFrame;
	private static int s_DeniedTotal;
	private static bool s_UseTestFrame;
	private static int s_TestFrame;
	#endregion

	#region Public Properties
	public static int RaysPerFrame
	{
		get => s_RayLimit;
		set => s_RayLimit = Mathf.Max(0, value);
	}

	public static int UsedThisFrame => s_Used;
	public static int DeniedTotal => s_DeniedTotal;
	#endregion

	#region Public Methods
	/// <summary>
	/// Tri-state take: <see cref="VisionRayTake.Taken"/> means a ray may be
	/// cast; <see cref="VisionRayTake.Exhausted"/> means the frame budget is
	/// spent and the caller must defer (retry next scan) without caching a
	/// negative LOS verdict.
	/// </summary>
	public static VisionRayTake TryTake()
	{
		EnsureFrame();
		if (s_Used >= s_RayLimit)
		{
			s_DeniedTotal++;
			return VisionRayTake.Exhausted;
		}

		s_Used++;
		return VisionRayTake.Taken;
	}

	public static bool TryTakeRay()
	{
		return TryTake() == VisionRayTake.Taken;
	}

	/// <summary>True if at least one take was denied since the current frame began.</summary>
	public static bool BudgetExhaustedThisFrame
	{
		get
		{
			EnsureFrame();
			return s_Used >= s_RayLimit;
		}
	}

	public static void ResetForTests()
	{
		s_Frame = -1;
		s_Used = 0;
		s_RayLimit = DefaultRaysPerFrame;
		s_DeniedTotal = 0;
		s_UseTestFrame = false;
		s_TestFrame = -1;
	}

	public static void BeginFrameForTests(int _frame)
	{
		s_UseTestFrame = true;
		s_TestFrame = _frame;
		s_Frame = _frame;
		s_Used = 0;
	}
	#endregion

	#region Private Methods
	private static void EnsureFrame()
	{
		int frame = s_UseTestFrame ? s_TestFrame : Time.frameCount;
		if (s_Frame == frame)
			return;

		s_Frame = frame;
		s_Used = 0;
	}
	#endregion
}
