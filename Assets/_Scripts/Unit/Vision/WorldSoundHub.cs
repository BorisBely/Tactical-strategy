using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Stage 16: one Publish, distance² fan-out to registered <see cref="DetectionProcessor"/>.
/// No FindObjects, no per-frame scan, no raycast.
/// </summary>
public static class WorldSoundHub
{
	#region Private Fields
	private static readonly List<DetectionProcessor> s_Listeners = new List<DetectionProcessor>(64);
	private static readonly Dictionary<DetectionProcessor, UnitTeam> s_Teams =
		new Dictionary<DetectionProcessor, UnitTeam>(64);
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
	}

	public static void Unregister(DetectionProcessor _processor)
	{
		if (_processor == null)
			return;
		s_Listeners.Remove(_processor);
		s_Teams.Remove(_processor);
	}

	public static void ResetForTests()
	{
		s_Listeners.Clear();
		s_Teams.Clear();
		LastPublishDeliveryCount = 0;
	}

	public static void PublishGunshot(Transform _source, Vector3 _position)
	{
		Publish(SoundEvidenceMath.Create(_source, _position, SoundEventType.Gunshot));
	}

	public static void PublishExplosion(Transform _source, Vector3 _position)
	{
		Publish(SoundEvidenceMath.Create(_source, _position, SoundEventType.Explosion));
	}

	public static void PublishFootstep(Transform _source, Vector3 _position)
	{
		Publish(SoundEvidenceMath.Create(_source, _position, SoundEventType.Footstep));
	}

	public static void PublishImpact(Transform _source, Vector3 _position)
	{
		Publish(SoundEvidenceMath.Create(_source, _position, SoundEventType.Impact));
	}

	public static void Publish(in WorldSoundEvent _evt)
	{
		LastPublishDeliveryCount = 0;
		if (_evt.Source == null)
			return;

		float range = _evt.AudibleRangeMeters;
		if (range <= 0f)
			return;

		float rangeSq = range * range;
		Vector3 pos = _evt.Position;
		for (int i = s_Listeners.Count - 1; i >= 0; i--)
		{
			DetectionProcessor listener = s_Listeners[i];
			if (listener == null)
			{
				s_Listeners.RemoveAt(i);
				continue;
			}

			if (IsSameTeamContactSound(in _evt, listener))
				continue;

			Vector3 origin = listener.transform.position;
			float dx = origin.x - pos.x;
			float dy = origin.y - pos.y;
			float dz = origin.z - pos.z;
			float distanceSq = dx * dx + dy * dy + dz * dz;
			if (!SoundEvidenceMath.IsAudible(distanceSq, rangeSq))
				continue;

			float confidence = SoundEvidenceMath.EvaluateConfidence(
				Mathf.Sqrt(distanceSq),
				_evt.Strength,
				range);
			if (confidence <= 0f)
				continue;

			LastPublishDeliveryCount++;
			listener.ReceiveWorldSound(in _evt, confidence);
		}
	}

	/// <summary>
	/// Same-team sounds never create contacts for allies. Enemy sounds keep their
	/// semantics until the separate sound-reaction rework.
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
	#endregion
}

