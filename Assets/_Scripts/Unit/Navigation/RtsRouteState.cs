using System;
using UnityEngine;

/// <summary>
/// PERF-ARCH.2.8: route/waypoint/wait state and change events. No nav-mesh agent access.
/// </summary>
[DisallowMultipleComponent]
public sealed class RtsRouteState : MonoBehaviour
{
	#region Private Fields
	private bool m_LastRouteActive;
	private bool m_LastWaiting;
	private Vector3 m_LastDestination;
	private int m_LastWaypointCount;
	private int m_LastQueuedCount;
	#endregion

	#region Public Properties
	public bool IsRouteActive { get; private set; }
	public bool IsWaiting { get; private set; }
	public Vector3 Destination { get; private set; }
	public int CurrentWaypointCount { get; private set; }
	public int QueuedCommandCount { get; private set; }
	#endregion

	#region Events
	public event Action RouteChanged;
	public event Action WaypointChanged;
	public event Action RouteCompleted;
	public event Action RouteWaitStarted;
	public event Action RouteWaitEnded;
	#endregion

	#region Public Methods
	public void Publish(
		bool _routeActive,
		bool _waiting,
		Vector3 _destination,
		int _waypointCount,
		int _queuedCount)
	{
		bool routeActiveChanged = _routeActive != m_LastRouteActive || _queuedCount != m_LastQueuedCount;
		bool waypointChanged = !Approximately(_destination, m_LastDestination) ||
		                       _waypointCount != m_LastWaypointCount;
		bool waitingChanged = _waiting != m_LastWaiting;

		IsRouteActive = _routeActive;
		IsWaiting = _waiting;
		Destination = _destination;
		CurrentWaypointCount = _waypointCount;
		QueuedCommandCount = _queuedCount;

		if (routeActiveChanged)
			RouteChanged?.Invoke();

		if (waypointChanged)
			WaypointChanged?.Invoke();

		if (waitingChanged)
		{
			if (_waiting)
				RouteWaitStarted?.Invoke();
			else
				RouteWaitEnded?.Invoke();
		}

		if (m_LastRouteActive && !_routeActive && !_waiting)
			RouteCompleted?.Invoke();

		m_LastRouteActive = _routeActive;
		m_LastWaiting = _waiting;
		m_LastDestination = _destination;
		m_LastWaypointCount = _waypointCount;
		m_LastQueuedCount = _queuedCount;
	}

	public void ResetForTests()
	{
		m_LastRouteActive = false;
		m_LastWaiting = false;
		m_LastDestination = default;
		m_LastWaypointCount = 0;
		m_LastQueuedCount = 0;
		IsRouteActive = false;
		IsWaiting = false;
		Destination = default;
		CurrentWaypointCount = 0;
		QueuedCommandCount = 0;
	}
	#endregion

	#region Private Methods
	private static bool Approximately(Vector3 _a, Vector3 _b)
	{
		const float epsilon = 0.05f;
		return (_a - _b).sqrMagnitude <= epsilon * epsilon;
	}
	#endregion
}
