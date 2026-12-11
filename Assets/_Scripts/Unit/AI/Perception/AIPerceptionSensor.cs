using UnityEngine;

/// <summary>
/// Caches observer-local <see cref="AIPerceptionFrame"/> after DetectionProcessor.
/// Not baked onto Unit.prefab in AI-0. Does not own TargetSelector or combat.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(15)]
[RequireComponent(typeof(DetectionProcessor))]
public sealed class AIPerceptionSensor : MonoBehaviour
{
	#region Private Fields
	[SerializeField] private DetectionProcessor m_Registry;
	private readonly AIPerceptionFrameScratch m_Scratch = new AIPerceptionFrameScratch();
	private AIPerceptionFrame m_CurrentFrame;
	private int m_LastBuiltRevision = int.MinValue;
	private DetectionProcessor m_LastBuiltRegistry;
	#endregion

	#region Public Properties
	public AIPerceptionFrame CurrentFrame => m_CurrentFrame;
	public int LastBuiltRevision => m_LastBuiltRevision;
	public static int RebuildInvocationCount { get; private set; }
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (m_Registry == null)
			m_Registry = GetComponent<DetectionProcessor>();
		m_CurrentFrame = AIPerceptionFrame.Empty;
		m_LastBuiltRevision = int.MinValue;
	}

	private void LateUpdate()
	{
		RebuildIfNeeded();
	}
	#endregion

	#region Public Methods
	public bool RebuildIfNeeded()
	{
		if (m_Registry == null)
			TryGetComponent(out m_Registry);
		int revision = m_Registry != null ? m_Registry.PerceptionRevision : 0;
		if (m_LastBuiltRevision == revision &&
		    ReferenceEquals(m_LastBuiltRegistry, m_Registry))
			return false;

		Rebuild();
		return true;
	}

	public void Rebuild()
	{
		AICommandOwnershipGuard.NotePerceptionRebuildFromCallStack();
		if (m_Registry == null)
			TryGetComponent(out m_Registry);
		RebuildInvocationCount++;
		m_CurrentFrame = AIPerceptionFrameBuilder.Build(m_Registry, m_Scratch);
		m_LastBuiltRevision = m_Registry != null ? m_Registry.PerceptionRevision : 0;
		m_LastBuiltRegistry = m_Registry;
	}

	public static void ResetRebuildInvocationCountForTests()
	{
		RebuildInvocationCount = 0;
	}
	#endregion
}
