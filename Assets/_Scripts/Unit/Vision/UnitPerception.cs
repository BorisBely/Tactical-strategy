using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Current perception state for a unit. Accepts observation frames from any producer
/// (Vision, Sound, Shared) via typed Apply* APIs. Does not depend on UnitVision.
/// Vision, sound, and shared lists stay separate — Sound does not pretend to be Vision.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-200)]
public sealed class UnitPerception : MonoBehaviour
{
	#region Private Fields
	private readonly List<VisionObservation> m_Observations = new List<VisionObservation>(32);
	private readonly List<VisionObservation> m_MergedScratch = new List<VisionObservation>(32);
	private readonly List<VisionObservation> m_DeltaVisibleState = new List<VisionObservation>(32);
	private readonly List<Transform> m_DeltaLostState = new List<Transform>(8);
	private readonly List<SoundObservation> m_SoundEvents = new List<SoundObservation>(8);
	private readonly List<SharedObservation> m_SharedEvents = new List<SharedObservation>(8);
	private VisionFrameApplyPolicy.State m_VisionFrameApplyState;
	private bool m_ForceApplyVisionFrame;
	private DetectionProcessor m_Detection;
	#endregion

	#region Public Properties
	public IReadOnlyList<VisionObservation> Observations => m_Observations;
	public IReadOnlyList<VisionObservation> LastDeltaVisible => m_DeltaVisibleState;
	public IReadOnlyList<Transform> LastDeltaLost => m_DeltaLostState;

	public IReadOnlyList<SoundObservation> SoundEvents => m_SoundEvents;

	public IReadOnlyList<SharedObservation> SharedEvents => m_SharedEvents;

	public int ObservationCount => m_Observations.Count;

	public bool HasAnyObservation => m_Observations.Count > 0;
	#endregion

	#region Public Events
	/// <summary>Fired when observation content differs from the previous frame.</summary>
	public event Action PerceptionChanged;

	/// <summary>Fired on every <see cref="ApplyVisionFrame"/> call (even if content unchanged).</summary>
	public event Action PerceptionFrameApplied;

	/// <summary>Fired when a delta of visible observations and explicit losses was applied.</summary>
	public event Action VisionDeltaApplied;

	public event Action SoundEventsApplied;

	public event Action SharedEventsApplied;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (GetComponent<TargetSelector>() == null)
			gameObject.AddComponent<TargetSelector>();
	}
	#endregion

	#region Public Methods
	/// <summary>Replace the current perception frame with the latest detections.</summary>
	public void ApplyVisionFrame(IReadOnlyList<VisionObservation> _frame)
	{
		if (PerformanceIsolation.SkipApplyVisionFrame)
			return;

		int fingerprint = VisionObservationFrameSemantic.ComputeFingerprint(_frame);
		bool forceApply = m_ForceApplyVisionFrame;
		if (m_Detection == null)
			TryGetComponent(out m_Detection);
		bool needsAcquireEvidence = m_Detection != null &&
		                            m_Detection.HasAcquiringObservedContact;
		if (!VisionFrameApplyPolicy.ShouldApply(
			    m_VisionFrameApplyState,
			    fingerprint,
			    forceApply || needsAcquireEvidence,
			    PerformanceIsolation.BypassApplyVisionFrameCache))
		{
			PerfDiagWork.VisionFrameApplySkipped++;
			return;
		}

		using (InfantryProfilerMarkers.VisionApplyFrame.Auto())
		{
			PerfDiagCpu.Begin(PerfDiagBucket.VisionApplyFrame);
			PerfDiagAlloc.Begin(PerfDiagBucket.VisionApplyFrame);
			try
			{
				if (forceApply)
					PerfDiagWork.VisionFrameApplyForced++;

				PerfDiagWork.VisionFrameApplyCalls++;
				PerfDiagWork.VisionFramesApplied++;
				bool changed = !VisionObservationFrameSemantic.FramesEqual(m_Observations, _frame);

				m_Observations.Clear();
				if (_frame != null)
				{
					for (int i = 0; i < _frame.Count; i++)
						m_Observations.Add(_frame[i]);
				}

				if (changed)
				{
					PerfDiagWork.PerceptionChanged++;
					PerceptionChanged?.Invoke();
				}

				PerceptionFrameApplied?.Invoke();
				m_VisionFrameApplyState = VisionFrameApplyPolicy.RecordApply(fingerprint);
				m_ForceApplyVisionFrame = false;
			}
			finally
			{
				PerfDiagAlloc.End();
				PerfDiagCpu.End();
			}
		}
	}

	/// <summary>Next vision frame apply bypasses semantic dedupe (event-driven refresh).</summary>
	public void ForceNextVisionFrameApply()
	{
		m_ForceApplyVisionFrame = true;
	}

	/// <summary>
	/// Delta update for the service path: visible entries update/add, lost targets are removed
	/// and reported; observations not mentioned stay in force (e.g. budget-deferred pairs).
	/// </summary>
	public void ApplyVisionDelta(IReadOnlyList<VisionObservation> _visible, IReadOnlyList<Transform> _lost)
	{
		if (PerformanceIsolation.SkipApplyVisionFrame)
			return;

		bool hasVisible = _visible != null && _visible.Count > 0;
		bool hasLost = _lost != null && _lost.Count > 0;
		if (!hasVisible && !hasLost)
			return;

		m_MergedScratch.Clear();
		for (int i = 0; i < m_Observations.Count; i++)
		{
			VisionObservation existing = m_Observations[i];
			if (existing.Target == null)
				continue;
			if (ContainsLostTarget(_lost, existing.Target))
				continue;
			if (ContainsVisibleTarget(_visible, existing.Target))
				continue;
			m_MergedScratch.Add(existing);
		}

		if (hasVisible)
		{
			for (int i = 0; i < _visible.Count; i++)
				m_MergedScratch.Add(_visible[i]);
		}

		int fingerprint = VisionObservationFrameSemantic.ComputeFingerprint(m_MergedScratch);
		bool forceApply = m_ForceApplyVisionFrame;
		if (m_Detection == null)
			TryGetComponent(out m_Detection);
		bool needsAcquireEvidence = m_Detection != null &&
		                            m_Detection.HasAcquiringObservedContact;
		if (!VisionFrameApplyPolicy.ShouldApply(
			    m_VisionFrameApplyState,
			    fingerprint,
			    forceApply || needsAcquireEvidence,
			    PerformanceIsolation.BypassApplyVisionFrameCache))
		{
			PerfDiagWork.VisionFrameApplySkipped++;
			return;
		}

		using (InfantryProfilerMarkers.VisionApplyFrame.Auto())
		{
			PerfDiagCpu.Begin(PerfDiagBucket.VisionApplyFrame);
			PerfDiagAlloc.Begin(PerfDiagBucket.VisionApplyFrame);
			try
			{
				if (forceApply)
					PerfDiagWork.VisionFrameApplyForced++;

				PerfDiagWork.VisionFrameApplyCalls++;
				PerfDiagWork.VisionFramesApplied++;
				bool changed = !VisionObservationFrameSemantic.FramesEqual(m_Observations, m_MergedScratch);

				m_DeltaVisibleState.Clear();
				if (_visible != null)
				{
					for (int i = 0; i < _visible.Count; i++)
						m_DeltaVisibleState.Add(_visible[i]);
				}

				m_DeltaLostState.Clear();
				if (_lost != null)
				{
					for (int i = 0; i < _lost.Count; i++)
					{
						Transform lost = _lost[i];
						if (lost == null || ContainsVisibleTarget(_visible, lost))
							continue;
						m_DeltaLostState.Add(lost);
					}
				}

				m_Observations.Clear();
				for (int i = 0; i < m_MergedScratch.Count; i++)
					m_Observations.Add(m_MergedScratch[i]);

				if (changed)
				{
					PerfDiagWork.PerceptionChanged++;
					PerceptionChanged?.Invoke();
				}

				VisionDeltaApplied?.Invoke();
				m_VisionFrameApplyState = VisionFrameApplyPolicy.RecordApply(fingerprint);
				m_ForceApplyVisionFrame = false;
			}
			finally
			{
				PerfDiagAlloc.End();
				PerfDiagCpu.End();
			}
		}
	}

	private static bool ContainsLostTarget(IReadOnlyList<Transform> _lost, Transform _target)
	{
		if (_lost == null || _target == null)
			return false;
		for (int i = 0; i < _lost.Count; i++)
		{
			if (_lost[i] == _target)
				return true;
		}

		return false;
	}

	private static bool ContainsVisibleTarget(IReadOnlyList<VisionObservation> _visible, Transform _target)
	{
		if (_visible == null || _target == null)
			return false;
		for (int i = 0; i < _visible.Count; i++)
		{
			if (_visible[i].Target == _target)
				return true;
		}

		return false;
	}

	public void ApplySoundEvents(IReadOnlyList<SoundObservation> _events)
	{
		m_SoundEvents.Clear();
		if (_events != null)
		{
			for (int i = 0; i < _events.Count; i++)
				m_SoundEvents.Add(_events[i]);
		}

		SoundEventsApplied?.Invoke();
	}

	public void ApplySharedEvents(IReadOnlyList<SharedObservation> _events)
	{
		m_SharedEvents.Clear();
		if (_events != null)
		{
			for (int i = 0; i < _events.Count; i++)
				m_SharedEvents.Add(_events[i]);
		}

		SharedEventsApplied?.Invoke();
	}

	public bool TryGetObservation(Transform _target, out VisionObservation _observation)
	{
		_observation = default;
		if (_target == null)
			return false;

		for (int i = 0; i < m_Observations.Count; i++)
		{
			if (m_Observations[i].Target == _target)
			{
				_observation = m_Observations[i];
				return true;
			}
		}

		return false;
	}
	#endregion
}
