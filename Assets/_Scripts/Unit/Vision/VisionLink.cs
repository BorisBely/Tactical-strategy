using System.Collections.Generic;
using UnityEngine;

public enum VisionLinkDirtyReason
{
	None = 0,
	New = 1,
	EyeMoved = 2,
	TargetMoved = 3,
	Ttl = 4,
	ObserverVersion = 5,
	TargetBodyVersion = 6,
	Corridor = 7,
	Pending = 8,
	Explicit = 9
}

/// <summary>
/// Cached geometry for one observer-target pair. Valid by geometry/versions/TTL,
/// never by observer forward: turning the gaze reuses the resolved aim point.
/// </summary>
public sealed class VisionLink
{
	public Transform Target;
	public bool HasGeometry;
	public bool HasLos;
	public Vector3 AimPoint;
	public float Exposure01;
	public VisionVisiblePart VisiblePart;
	public VisionCoverState CoverState;
	public Vector3 EyeOrigin;
	public Vector3 TargetPosition;
	public int ObserverVersion;
	public int TargetBodyVersion;
	public long CorridorStamp;
	public float CheckedTime;
	public bool Waiting;
	public int LastProbeSerial;
	public float WaitingSince;
	public bool HasSentVisible;
	public VisionObservation LastSentObservation;

	public VisionLink(Transform _target)
	{
		Target = _target;
	}

	public VisionLinkDirtyReason GetInvalidReason(
		float _now,
		Vector3 _eye,
		Vector3 _targetPos,
		int _observerVersion,
		int _targetBodyVersion,
		long _corridorStamp,
		float _ttlSeconds,
		float _moveEpsilonMeters)
	{
		if (Waiting)
			return VisionLinkDirtyReason.Pending;
		if (!HasGeometry)
			return VisionLinkDirtyReason.New;

		float ttl = Mathf.Max(0.02f, _ttlSeconds);
		if (_now - CheckedTime > ttl)
			return VisionLinkDirtyReason.Ttl;

		float eps = Mathf.Max(0.001f, _moveEpsilonMeters);
		float epsSq = eps * eps;
		if ((EyeOrigin - _eye).sqrMagnitude > epsSq)
			return VisionLinkDirtyReason.EyeMoved;
		if ((TargetPosition - _targetPos).sqrMagnitude > epsSq)
			return VisionLinkDirtyReason.TargetMoved;
		if (ObserverVersion != _observerVersion)
			return VisionLinkDirtyReason.ObserverVersion;
		if (TargetBodyVersion != _targetBodyVersion)
			return VisionLinkDirtyReason.TargetBodyVersion;
		if (CorridorStamp != _corridorStamp)
			return VisionLinkDirtyReason.Corridor;
		return VisionLinkDirtyReason.None;
	}

	public void Invalidate()
	{
		HasGeometry = false;
		HasLos = false;
		AimPoint = Vector3.zero;
		Exposure01 = 0f;
		VisiblePart = VisionVisiblePart.None;
		CoverState = VisionCoverState.Hidden;
		Waiting = false;
		LastProbeSerial = 0;
		WaitingSince = 0f;
	}

	/// <summary>Successful reuse extends the TTL like the legacy LOS cache did.</summary>
	public void TouchValid(
		float _now,
		Vector3 _eye,
		Vector3 _targetPos,
		int _observerVersion,
		int _targetBodyVersion,
		long _corridorStamp)
	{
		CheckedTime = _now;
		EyeOrigin = _eye;
		TargetPosition = _targetPos;
		ObserverVersion = _observerVersion;
		TargetBodyVersion = _targetBodyVersion;
		CorridorStamp = _corridorStamp;
	}

	public void StoreVisible(
		float _now,
		Vector3 _eye,
		Vector3 _targetPos,
		Vector3 _aimPoint,
		float _exposure01,
		VisionVisiblePart _visiblePart,
		VisionCoverState _coverState,
		int _observerVersion,
		int _targetBodyVersion,
		long _corridorStamp)
	{
		HasGeometry = true;
		HasLos = true;
		AimPoint = _aimPoint;
		Exposure01 = _exposure01;
		VisiblePart = _visiblePart;
		CoverState = _coverState;
		Waiting = false;
		LastProbeSerial = 0;
		WaitingSince = 0f;
		TouchValid(_now, _eye, _targetPos, _observerVersion, _targetBodyVersion, _corridorStamp);
	}

	public void StoreBlocked(
		float _now,
		Vector3 _eye,
		Vector3 _targetPos,
		int _observerVersion,
		int _targetBodyVersion,
		long _corridorStamp)
	{
		HasGeometry = true;
		HasLos = false;
		AimPoint = Vector3.zero;
		Exposure01 = 0f;
		VisiblePart = VisionVisiblePart.None;
		CoverState = VisionCoverState.Hidden;
		Waiting = false;
		LastProbeSerial = 0;
		WaitingSince = 0f;
		TouchValid(_now, _eye, _targetPos, _observerVersion, _targetBodyVersion, _corridorStamp);
	}

	public void MarkWaiting()
	{
		MarkWaiting(0);
	}

	public void MarkWaiting(int _probeSerial)
	{
		if (!Waiting)
			WaitingSince = Time.time;
		Waiting = true;
		LastProbeSerial = _probeSerial;
	}

	public void ClearWaiting()
	{
		Waiting = false;
		LastProbeSerial = 0;
		WaitingSince = 0f;
	}

	public void RecordSent(in VisionObservation _observation)
	{
		LastSentObservation = _observation;
		HasSentVisible = _observation.IsVisible && _observation.Target != null;
	}

	public void ClearSentVisible()
	{
		LastSentObservation = default;
		HasSentVisible = false;
	}
}

public sealed class VisionLinkTable
{
	private readonly Dictionary<Transform, VisionLink> m_Links = new Dictionary<Transform, VisionLink>(32);
	private readonly List<Transform> m_NullScratch = new List<Transform>(8);

	public int Count => m_Links.Count;
	public IReadOnlyDictionary<Transform, VisionLink> Entries => m_Links;

	public VisionLink GetOrCreate(Transform _target)
	{
		if (_target == null)
			return null;
		if (m_Links.TryGetValue(_target, out VisionLink link))
			return link;
		link = new VisionLink(_target);
		m_Links[_target] = link;
		return link;
	}

	public bool TryGet(Transform _target, out VisionLink _link)
	{
		_link = null;
		if (_target == null)
			return false;
		return m_Links.TryGetValue(_target, out _link) && _link != null;
	}

	/// <summary>Read-only exposure peek for sort keys; never validates or mutates links.</summary>
	public bool TryPeekExposure(Transform _target, out float _exposure01)
	{
		_exposure01 = 0.5f;
		if (_target == null || !m_Links.TryGetValue(_target, out VisionLink link) || link == null)
			return false;
		if (!link.HasGeometry || !link.HasLos || link.Waiting)
			return false;
		_exposure01 = link.Exposure01;
		return true;
	}

	public bool TryGetValid(
		Transform _target,
		float _now,
		Vector3 _eye,
		Vector3 _targetPos,
		int _observerVersion,
		int _targetBodyVersion,
		long _corridorStamp,
		float _ttlSeconds,
		float _moveEpsilonMeters,
		out VisionLink _link,
		out VisionLinkDirtyReason _reason)
	{
		_link = null;
		_reason = VisionLinkDirtyReason.None;
		if (_target == null)
			return false;
		if (!m_Links.TryGetValue(_target, out VisionLink stored) || stored == null)
		{
			_reason = VisionLinkDirtyReason.New;
			return false;
		}

		VisionLinkDirtyReason reason = stored.GetInvalidReason(
			_now,
			_eye,
			_targetPos,
			_observerVersion,
			_targetBodyVersion,
			_corridorStamp,
			_ttlSeconds,
			_moveEpsilonMeters);
		if (reason != VisionLinkDirtyReason.None)
		{
			// Pending retries preserve WaitingSince so maxPendingWait/starved stay meaningful.
			if (reason != VisionLinkDirtyReason.Pending)
				stored.Invalidate();
			_reason = reason;
			return false;
		}

		_link = stored;
		return true;
	}

	public bool Remove(Transform _target)
	{
		if (_target == null)
			return false;
		return m_Links.Remove(_target);
	}

	public int InvalidateAll()
	{
		int invalidated = 0;
		foreach (KeyValuePair<Transform, VisionLink> pair in m_Links)
		{
			VisionLink link = pair.Value;
			if (link == null || (!link.HasGeometry && !link.Waiting))
				continue;
			link.Invalidate();
			invalidated++;
		}

		return invalidated;
	}

	public int InvalidateTarget(Transform _target)
	{
		if (_target == null || !m_Links.TryGetValue(_target, out VisionLink link) || link == null)
			return 0;
		if (!link.HasGeometry && !link.Waiting)
			return 0;
		link.Invalidate();
		return 1;
	}

	public void Clear()
	{
		m_Links.Clear();
	}

	public int PruneNull()
	{
		m_NullScratch.Clear();
		foreach (KeyValuePair<Transform, VisionLink> pair in m_Links)
		{
			if (pair.Key == null)
				m_NullScratch.Add(pair.Key);
		}

		int removed = 0;
		for (int i = 0; i < m_NullScratch.Count; i++)
		{
			if (m_Links.Remove(m_NullScratch[i]))
				removed++;
		}

		m_NullScratch.Clear();
		return removed;
	}
}
