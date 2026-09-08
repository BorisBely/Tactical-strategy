using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ARCH.2.9.4–2.14: global AI scheduler. Dirty flags mark work; scheduler decides when to run
/// decision evaluation and handler lifecycle work. No per-unit timers or Update loops.
/// </summary>
public sealed class AIScheduler
{
	#region Nested
	private struct Entry
	{
		public UnitAIController Controller;
		public int UnitId;
		public AISchedulerTier Tier;
		public float NextDecisionDueTime;
		public float NextHandlerDueTime;
		public bool EmergencyQueued;
		public bool Registered;
	}
	#endregion

	#region Private Fields
	private static readonly AIScheduler s_Shared = new AIScheduler();
	private readonly RuntimeIndexedRegistry<UnitAIController, Entry> m_Registry =
		new RuntimeIndexedRegistry<UnitAIController, Entry>(_entry => _entry.Controller);
	private float m_SimulatedTime = -1f;
	#endregion

	#region Public Properties
	public static AIScheduler Shared => s_Shared;

	public int RegisteredCount
	{
		get
		{
			int count = 0;
			List<Entry> entries = m_Registry.Entries;
			for (int i = 0; i < entries.Count; i++)
			{
				if (entries[i].Registered)
					count++;
			}

			return count;
		}
	}
	#endregion

	#region Public Methods
	public static void ResetForTests()
	{
		s_Shared.Reset();
	}

	public void Reset()
	{
		m_Registry.Clear();
		m_SimulatedTime = -1f;
	}

	public void SetSimulatedTimeForTests(float _time)
	{
		m_SimulatedTime = _time;
	}

	public void Register(UnitAIController _controller)
	{
		if (_controller == null)
			return;

		int unitId = _controller.GetEntityId().GetHashCode();
		AISchedulerTier tier = AISchedulerPolicy.TierForState(_controller.CurrentState);
		var entry = new Entry
		{
			Controller = _controller,
			UnitId = unitId,
			Tier = tier,
			NextDecisionDueTime = -1f,
			NextHandlerDueTime = -1f,
			EmergencyQueued = false,
			Registered = true
		};
		m_Registry.TryRegister(
			_controller,
			entry,
			() => PerfDiagWork.AiSchedulerRegistered++,
			() => PerfDiagWork.AiSchedulerDuplicateRegistrationsSuppressed++);
	}

	public void Unregister(UnitAIController _controller)
	{
		m_Registry.TryUnregister(_controller, () => PerfDiagWork.AiSchedulerUnregistered++);
	}

	public void MarkEmergency(UnitAIController _controller)
	{
		if (_controller == null)
			return;
		if (!m_Registry.TryGetIndex(_controller, out int index))
		{
			Register(_controller);
			index = m_Registry.Entries.Count - 1;
		}

		Entry entry = m_Registry.Entries[index];
		entry.EmergencyQueued = true;
		m_Registry.Entries[index] = entry;
	}

	public void NotifyStateChanged(UnitAIController _controller)
	{
		if (_controller == null || !m_Registry.TryGetIndex(_controller, out int index))
			return;

		Entry entry = m_Registry.Entries[index];
		entry.Tier = AISchedulerPolicy.TierForState(_controller.CurrentState);
		entry.NextDecisionDueTime = -1f;
		entry.NextHandlerDueTime = -1f;
		m_Registry.Entries[index] = entry;
	}

	public void NotifyDirty(UnitAIController _controller, AIDirtyFlag _flag)
	{
		PerfDiagWork.AiDirtyEvents++;
		if (_flag == AIDirtyFlag.ImmediateThreat)
			MarkEmergency(_controller);
	}

	public void NotifyTick(UnitAIController _controller, float _now, float _handlerDt)
	{
		if (_controller == null)
			return;

		float now = Now(_now);
		PerfDiagWork.AiSchedulerTicks++;

		if (!m_Registry.TryGetIndex(_controller, out int index))
		{
			Register(_controller);
			index = m_Registry.Entries.Count - 1;
		}

		List<Entry> entries = m_Registry.Entries;
		Entry entry = entries[index];
		if (!entry.Registered || entry.Controller == null)
			return;

		if (!IsActive(entry.Controller))
		{
			PerfDiagWork.AiSchedulerSkippedInactive++;
			entries[index] = entry;
			return;
		}

		UnitAIState state = entry.Controller.CurrentState;
		entry.Tier = AISchedulerPolicy.TierForState(state);
		if (entry.NextDecisionDueTime < 0f)
			entry.NextDecisionDueTime = now + AISchedulerPolicy.InitialStaggerSeconds(entry.UnitId, entry.Tier);

		AIDirtyFlag dirtySnapshot = entry.Controller.DirtyFlags.Flags;
		bool decisionEmergency = entry.EmergencyQueued ||
		                         entry.Controller.DirtyFlags.IsDirty(AIDirtyFlag.ImmediateThreat);
		bool decisionDue = now >= entry.NextDecisionDueTime;
		UnitPerformanceLOD perfLod = UnitPerformanceLOD.Ensure(entry.Controller.gameObject);
		UnitPerformanceImportance importance = perfLod != null
			? perfLod.EffectiveImportance
			: UnitPerformanceImportance.Normal;
		bool deferDecision = decisionDue && !decisionEmergency && dirtySnapshot == AIDirtyFlag.None &&
		                     PerformanceLodAiAdapter.ShouldDeferScheduledDecision(importance, decisionEmergency);
		if (deferDecision)
		{
			entry.NextDecisionDueTime = now +
			                            AISchedulerPolicy.IntervalFor(entry.Tier) *
			                            PerformanceLodAiAdapter.IntervalMultiplier(importance);
			PerfDiagWork.AiSchedulerLodDeferred++;
		}
		else if (decisionEmergency || decisionDue)
		{
			if (entry.Controller.ShouldSuppressScheduledDecisionEval(dirtySnapshot, decisionEmergency, now))
			{
				if (!decisionEmergency)
					entry.NextDecisionDueTime = now + AISchedulerPolicy.IntervalFor(entry.Tier);
				entries[index] = entry;
			}
			else
			{
				if (decisionEmergency)
				{
					PerfDiagWork.AiSchedulerEmergency++;
					entry.EmergencyQueued = false;
				}
				else
				{
					PerfDiagWork.AiSchedulerDue++;
				}

				PerfDiagWork.AiScheduledEvaluations++;
				int dirtyCount = CountDirtyFlags(dirtySnapshot);
				if (dirtyCount > 1)
				{
					PerfDiagWork.AiCoalescedEvaluations++;
					PerfDiagWork.AiCoalescedDirtyEvents += dirtyCount - 1;
				}

				entry.Controller.RunScheduledDecisionEvaluation(dirtySnapshot);
				entry.NextDecisionDueTime = now + AISchedulerPolicy.IntervalFor(entry.Tier);
			}
		}

		if (!AISchedulerHandlerPolicy.NeedsHandlerWork(state))
		{
			PerfDiagWork.AiHandlerSkippedIdle++;
			entries[index] = entry;
			return;
		}

		if (entry.NextHandlerDueTime < 0f)
		{
			entry.NextHandlerDueTime = now +
			                           AISchedulerHandlerPolicy.InitialStaggerSeconds(entry.UnitId, state);
		}

		bool handlerEmergency = AISchedulerHandlerPolicy.HandlerEmergencyWake(state, dirtySnapshot);
		bool handlerDue = now >= entry.NextHandlerDueTime;
		bool handlerEvent = AISchedulerHandlerPolicy.HandlerDirtyWake(dirtySnapshot);
		if (!handlerEmergency && !handlerDue)
		{
			entries[index] = entry;
			return;
		}

		if (handlerEmergency || handlerEvent)
			PerfDiagWork.AiHandlerEventDriven++;
		else
			PerfDiagWork.AiHandlerScheduled++;

		entry.Controller.RunScheduledHandlerWork(_handlerDt);
		entry.NextHandlerDueTime = now + AISchedulerHandlerPolicy.IntervalForState(state);
		entries[index] = entry;
	}
	#endregion

	#region Private Methods
	private static int CountDirtyFlags(AIDirtyFlag _flags)
	{
		int count = 0;
		int bits = (int)_flags;
		while (bits != 0)
		{
			count += bits & 1;
			bits >>= 1;
		}

		return count;
	}

	private float Now(float _runtimeNow)
	{
		return m_SimulatedTime >= 0f ? m_SimulatedTime : _runtimeNow;
	}

	private static bool IsActive(UnitAIController _controller)
	{
		if (_controller == null || !_controller.isActiveAndEnabled)
			return false;
		return UnitLifeStateMath.AllowsTactical(UnitLifeStateMath.Resolve(_controller));
	}
	#endregion
}
