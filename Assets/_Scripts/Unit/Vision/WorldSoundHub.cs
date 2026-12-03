using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Stage 16: one Publish, distance² fan-out to registered <see cref="DetectionProcessor"/>.
/// No FindObjects, no per-frame scan, no raycast. Only gunshots and explosions are AI-audible.
/// </summary>
public static class WorldSoundHub
{
	#region Constants
	private const int c_SpatialIndexMinListeners = 32;
	#endregion

	#region Private Fields
	private static readonly List<DetectionProcessor> s_Listeners = new List<DetectionProcessor>(64);
	private static readonly List<DetectionProcessor> s_QueryScratch = new List<DetectionProcessor>(64);
	private static readonly Dictionary<DetectionProcessor, UnitTeam> s_Teams =
		new Dictionary<DetectionProcessor, UnitTeam>(64);
	private static readonly SoundListenerSpatialIndex s_SpatialIndex = new SoundListenerSpatialIndex();
	#endregion

	#region Public Properties
	public static int ListenerCount => s_Listeners.Count;
	public static int LastPublishDeliveryCount { get; private set; }
	#endregion

	#region Public Methods
	public static void Register(DetectionProcessor _processor)
	{
		if (_processor == null || s_Listeners.Contains(_processor))
			return;
		s_Listeners.Add(_processor);
		_processor.TryGetComponent(out UnitTeam team);
		s_Teams[_processor] = team;
		s_SpatialIndex.MarkDirty();
	}

	public static void Unregister(DetectionProcessor _processor)
	{
		if (_processor == null)
			return;
		s_Listeners.Remove(_processor);
		s_Teams.Remove(_processor);
		s_SpatialIndex.MarkDirty();
	}

	public static void ResetForTests()
	{
		s_Listeners.Clear();
		s_Teams.Clear();
		s_QueryScratch.Clear();
		s_SpatialIndex.Clear();
		LastPublishDeliveryCount = 0;
	}

	public static void PublishGunshot(Transform _source, Vector3 _position, float _audibleRangeMeters)
	{
		WorldSoundEvent evt = SoundEvidenceMath.Create(_source, _position, SoundEventType.Gunshot);
		evt.AudibleRangeMeters = Mathf.Max(0f, _audibleRangeMeters);
		Publish(in evt);
	}

	public static void PublishGunshot(Transform _source, Vector3 _position)
	{
		PublishGunshot(_source, _position, SoundEvidenceMath.GunshotRangeMeters);
	}

	public static void PublishExplosion(Transform _source, Vector3 _position)
	{
		Publish(SoundEvidenceMath.Create(_source, _position, SoundEventType.Explosion));
	}

	public static void Publish(in WorldSoundEvent _evt)
	{
		LastPublishDeliveryCount = 0;
		if (_evt.Source == null)
			return;
		if (_evt.Type != SoundEventType.Gunshot && _evt.Type != SoundEventType.Explosion)
			return;

		float range = _evt.AudibleRangeMeters;
		if (range <= 0f)
			return;

		float rangeSq = range * range;
		Vector3 pos = _evt.Position;
		if (s_Listeners.Count >= c_SpatialIndexMinListeners)
		{
			s_SpatialIndex.RebuildIfNeeded(s_Listeners, _evt.Time);
			s_SpatialIndex.Query(pos, range, s_QueryScratch);
			for (int i = 0; i < s_QueryScratch.Count; i++)
				TryDeliver(s_QueryScratch[i], in _evt, pos, rangeSq);
			return;
		}

		for (int i = s_Listeners.Count - 1; i >= 0; i--)
		{
			DetectionProcessor listener = s_Listeners[i];
			if (listener == null)
			{
				s_Listeners.RemoveAt(i);
				s_SpatialIndex.MarkDirty();
				continue;
			}

			TryDeliver(listener, in _evt, pos, rangeSq);
		}
	}

	/// <summary>
	/// Same-team sounds never create contacts for allies.
	/// </summary>
	private static bool IsSameTeamContactSound(in WorldSoundEvent _evt, DetectionProcessor _listener)
	{
		if (_evt.SourceTeam == UnitTeamId.Neutral)
			return false;
		if (!s_Teams.TryGetValue(_listener, out UnitTeam team) || team == null)
		{
			_listener.TryGetComponent(out team);
			s_Teams[_listener] = team;
			if (team == null)
				return false;
		}

		return team.Team == _evt.SourceTeam;
	}

	private static void TryDeliver(
		DetectionProcessor _listener,
		in WorldSoundEvent _evt,
		Vector3 _position,
		float _rangeSq)
	{
		if (_listener == null)
			return;
		if (IsSameTeamContactSound(in _evt, _listener))
			return;

		Vector3 origin = _listener.transform.position;
		float dx = origin.x - _position.x;
		float dy = origin.y - _position.y;
		float dz = origin.z - _position.z;
		float distanceSq = dx * dx + dy * dy + dz * dz;
		if (!SoundEvidenceMath.IsAudible(distanceSq, _rangeSq))
			return;

		float confidence = SoundEvidenceMath.EvaluateConfidence(
			Mathf.Sqrt(distanceSq),
			_evt.Strength,
			_evt.AudibleRangeMeters);
		if (confidence <= 0f)
			return;

		LastPublishDeliveryCount++;
		_listener.ReceiveWorldSound(in _evt, confidence);
	}
	#endregion
}
