using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Глобальный пул боевых SFX с жёсткими квотами голосов:
/// ~70% выстрелы, ~10% попадания, ~20% перезарядка / whiz / прочее.
/// Один слот = один клип (без PlayOneShot).
///
/// Горячий путь: не более одного прохода по 48 слотам на запрос.
/// Время окончания, позиция и дистанция хранятся в managed-состоянии;
/// native isPlaying/time в повторных проверках не используются.
/// </summary>
public static class CombatAudioManager
{
	#region Constants
	private const int c_VoicePoolSize = 48;
	private const int c_GunshotVoiceBudget = 34;
	private const int c_ImpactVoiceBudget = 5;
	private const int c_OtherVoiceBudget = 9;

	private const float c_ImpactMaxDistanceMeters = 40f;
	private const float c_GunshotMinIntervalSeconds = 0.05f;
	private const float c_MinAudibleVolume = 0.015f;
	private const float c_SelectedUnitPriorityBonus = 400f;
	private const int c_PriorityStealMargin = 25;
	private const float c_DefaultSpatialMinDistance = 1f;
	private const float c_DefaultReloadMaxDistance = 45f;
	private const float c_NonFireVolumeMultiplier = 0.65f;
	private const float c_NonFireSpatialMinDistance = 2.5f;
	private const float c_RolloffMinAudibleVolume = 0.08f;
	private const float c_RolloffAttenuationPower = 1.35f;
	private const int c_RolloffCurveKeyCount = 9;

	private const int c_MaxConcurrentSameClipGunshots = 6;
	private const int c_MaxOwnerThrottleEntries = 512;
	private const float c_CullIntervalSeconds = 0.2f;
	private const float c_ListenerSearchRetryIntervalSeconds = 0.5f;
	private const float c_PoolRecoveryWarningIntervalSeconds = 5f;

	private const int c_TierGunshot = 400;
	private const int c_TierRocketLauncher = 500;
	private const int c_TierImpact = 300;
	private const int c_TierCombatSecondary = 200;
	private const int c_TierNonFire = 100;
	private const int c_TierScoreMultiplier = 1000;
	private const int c_RocketLauncherPriorityBonus = 8000;

	private const int c_UnityPriorityGunshot = 0;
	private const int c_UnityPriorityImpact = 64;
	private const int c_UnityPriorityOther = 128;
	#endregion

	#region Nested Types
	public enum Category
	{
		Gunshot = 0,
		Impact = 1,
		CombatSecondary = 2,
		NonFire = 3,
		RocketLauncher = 4,
	}

	private enum VoiceGroup
	{
		Gunshot = 0,
		Impact = 1,
		Other = 2,
	}

	private enum AcquireResult : byte
	{
		Success = 0,
		DeniedClipCap = 1,
		DeniedNoVoice = 2,
		PoolDamaged = 3,
	}

	private struct AcquireOutcome
	{
		public AcquireResult Result;
		public int SlotIndex;

		public AcquireOutcome(AcquireResult _result, int _slotIndex)
		{
			Result = _result;
			SlotIndex = _slotIndex;
		}
	}

	private struct VoiceSlot
	{
		public AudioSource Source;
		public VoiceGroup Group;
		public int Priority;
		public float EndUnscaledTime;
		public AudioClip Clip;
		public Vector3 Position;
		public float MaxDistanceSqr;
		public bool IsNonSpatial;
	}

	private struct ListenerSnapshot
	{
		public Vector3 Position;
		public bool HasListener;
	}
	#endregion

	#region Static Fields
	private static VoiceSlot[] s_VoiceSlots;
	private static Transform s_PoolRoot;
	private static AnimationCurve s_RolloffCurve;
	private static readonly Dictionary<EntityId, float> s_LastGunshotTimeByOwner = new Dictionary<EntityId, float>(64);

	private static AudioListener s_FallbackListener;
	private static float s_NextListenerSearchTime;
	private static float s_NextCullTime;
	private static bool s_PoolDamaged;
	private static bool s_PoolRecoveryWarningLogged;
	private static float s_LastPoolRecoveryWarningTime = -999f;

	private static long s_Requested;
	private static long s_Played;
	private static long s_DeniedInvalid;
	private static long s_DeniedInaudible;
	private static long s_DeniedThrottle;
	private static long s_DeniedClipCap;
	private static long s_DeniedNoVoice;
	private static long s_DeniedPool;
	private static long s_Stolen;
	private static long s_Culled;
	private static long s_PoolBuilds;
	private static long s_PoolRebuilds;
	#endregion

	#region Unity Hooks
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		s_VoiceSlots = null;
		s_PoolRoot = null;
		s_RolloffCurve = null;
		s_LastGunshotTimeByOwner.Clear();

		s_FallbackListener = null;
		s_NextListenerSearchTime = 0f;
		s_NextCullTime = 0f;
		s_PoolDamaged = false;
		s_PoolRecoveryWarningLogged = false;
		s_LastPoolRecoveryWarningTime = -999f;

		s_Requested = 0;
		s_Played = 0;
		s_DeniedInvalid = 0;
		s_DeniedInaudible = 0;
		s_DeniedThrottle = 0;
		s_DeniedClipCap = 0;
		s_DeniedNoVoice = 0;
		s_DeniedPool = 0;
		s_Stolen = 0;
		s_Culled = 0;
		s_PoolBuilds = 0;
		s_PoolRebuilds = 0;
	}
	#endregion

	#region Public Methods
	public static bool TryPlayGunshot(
		AudioClip _clip,
		Vector3 _position,
		float _volume,
		float _pitch,
		float _maxDistance,
		Transform _ownerOrNull,
		float _minDistance = c_DefaultSpatialMinDistance,
		EntityId _weaponSignatureId = default)
	{
		s_Requested++;
		PerfDiagCpu.Begin(PerfDiagBucket.AudioEmit);
		try
		{
			float now = Time.unscaledTime;
			if (!IsBasicPlayRequestValid(_clip, _volume, _maxDistance))
			{
				s_DeniedInvalid++;
				return false;
			}

			ListenerSnapshot listener = GetListenerSnapshot(now);
			if (!TryResolveSpatialAudibility(
					_position,
					_volume,
					_maxDistance,
					listener,
					c_MinAudibleVolume,
					out float listenerDistance,
					out float estimatedVolumeAtListener))
			{
				s_DeniedInaudible++;
				return false;
			}

			EntityId ownerId = _ownerOrNull != null ? _ownerOrNull.GetEntityId() : default;
			bool isSelected = IsOwnerSelected(_ownerOrNull);
			if (!TryPassGunshotThrottle(ownerId, isSelected, now))
			{
				s_DeniedThrottle++;
				return false;
			}

			int priority = ComputePriority(
				listenerDistance,
				estimatedVolumeAtListener,
				Category.Gunshot,
				isSelected);

			if (!EnsureVoicePool())
			{
				s_DeniedPool++;
				return false;
			}

			AcquireOutcome outcome = AcquireAndPlay(
				_clip,
				_position,
				_volume,
				_pitch,
				_maxDistance,
				_minDistance,
				Category.Gunshot,
				VoiceGroup.Gunshot,
				priority,
				isSelected,
				false,
				false,
				now,
				listener);

			if (outcome.Result == AcquireResult.PoolDamaged)
			{
				if (!TryRecoverPool())
				{
					s_DeniedPool++;
					return false;
				}

				outcome = AcquireAndPlay(
					_clip,
					_position,
					_volume,
					_pitch,
					_maxDistance,
					_minDistance,
					Category.Gunshot,
					VoiceGroup.Gunshot,
					priority,
					isSelected,
					false,
					false,
					now,
					listener);
			}

			switch (outcome.Result)
			{
				case AcquireResult.Success:
					s_Played++;
					if (ownerId.IsValid())
						s_LastGunshotTimeByOwner[ownerId] = now;
					return true;
				case AcquireResult.DeniedClipCap:
					s_DeniedClipCap++;
					return false;
				case AcquireResult.DeniedNoVoice:
					s_DeniedNoVoice++;
					return false;
				default:
					s_DeniedPool++;
					return false;
			}
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	public static bool TryPlayImpact(
		AudioClip _clip,
		Vector3 _position,
		float _volume,
		float _maxDistance = c_ImpactMaxDistanceMeters)
	{
		s_Requested++;
		PerfDiagCpu.Begin(PerfDiagBucket.AudioEmit);
		try
		{
			float now = Time.unscaledTime;
			float clampedMaxDistance = Mathf.Min(_maxDistance, c_ImpactMaxDistanceMeters);
			if (!IsBasicPlayRequestValid(_clip, _volume, clampedMaxDistance))
			{
				s_DeniedInvalid++;
				return false;
			}

			ListenerSnapshot listener = GetListenerSnapshot(now);
			if (!TryResolveSpatialAudibility(
					_position,
					_volume,
					clampedMaxDistance,
					listener,
					c_MinAudibleVolume,
					out float listenerDistance,
					out float estimatedVolumeAtListener))
			{
				s_DeniedInaudible++;
				return false;
			}

			int priority = ComputePriority(
				listenerDistance,
				estimatedVolumeAtListener,
				Category.Impact,
				false);

			if (!EnsureVoicePool())
			{
				s_DeniedPool++;
				return false;
			}

			AcquireOutcome outcome = AcquireAndPlay(
				_clip,
				_position,
				_volume * c_NonFireVolumeMultiplier,
				1f,
				clampedMaxDistance,
				c_NonFireSpatialMinDistance,
				Category.Impact,
				VoiceGroup.Impact,
				priority,
				false,
				false,
				false,
				now,
				listener);

			if (outcome.Result == AcquireResult.PoolDamaged)
			{
				if (!TryRecoverPool())
				{
					s_DeniedPool++;
					return false;
				}

				outcome = AcquireAndPlay(
					_clip,
					_position,
					_volume * c_NonFireVolumeMultiplier,
					1f,
					clampedMaxDistance,
					c_NonFireSpatialMinDistance,
					Category.Impact,
					VoiceGroup.Impact,
					priority,
					false,
					false,
					false,
					now,
					listener);
			}

			return ResolveStandardPlayResult(outcome.Result);
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	public static bool TryPlayReload(
		AudioClip _clip,
		Vector3 _position,
		float _volume,
		Transform _ownerOrNull = null,
		float _maxDistance = c_DefaultReloadMaxDistance)
	{
		s_Requested++;
		PerfDiagCpu.Begin(PerfDiagBucket.AudioEmit);
		try
		{
			float now = Time.unscaledTime;
			if (_clip == null || _volume <= 0f)
			{
				s_DeniedInvalid++;
				return false;
			}

			float scaledVolume = c_NonFireVolumeMultiplier * _volume;
			if (scaledVolume <= 0f)
			{
				s_DeniedInvalid++;
				return false;
			}

			float maxDistance = Mathf.Max(c_NonFireSpatialMinDistance + 0.01f, _maxDistance);
			ListenerSnapshot listener = GetListenerSnapshot(now);
			if (!TryResolveSpatialAudibility(
					_position,
					scaledVolume,
					maxDistance,
					listener,
					c_MinAudibleVolume,
					out float listenerDistance,
					out float estimatedVolumeAtListener))
			{
				s_DeniedInaudible++;
				return false;
			}

			bool isSelected = IsOwnerSelected(_ownerOrNull);
			int priority = ComputePriority(
				listenerDistance,
				estimatedVolumeAtListener,
				Category.CombatSecondary,
				isSelected);

			if (!EnsureVoicePool())
			{
				s_DeniedPool++;
				return false;
			}

			AcquireOutcome outcome = AcquireAndPlay(
				_clip,
				_position,
				scaledVolume,
				1f,
				maxDistance,
				c_NonFireSpatialMinDistance,
				Category.CombatSecondary,
				VoiceGroup.Other,
				priority,
				isSelected,
				false,
				false,
				now,
				listener);

			if (outcome.Result == AcquireResult.PoolDamaged)
			{
				if (!TryRecoverPool())
				{
					s_DeniedPool++;
					return false;
				}

				outcome = AcquireAndPlay(
					_clip,
					_position,
					scaledVolume,
					1f,
					maxDistance,
					c_NonFireSpatialMinDistance,
					Category.CombatSecondary,
					VoiceGroup.Other,
					priority,
					isSelected,
					false,
					false,
					now,
					listener);
			}

			return ResolveStandardPlayResult(outcome.Result);
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	public static bool TryPlayBulletWhiz(AudioClip _clip, float _volume, float _pitch = 1f)
	{
		s_Requested++;
		PerfDiagCpu.Begin(PerfDiagBucket.AudioEmit);
		try
		{
			if (_clip == null || _volume <= c_MinAudibleVolume)
			{
				s_DeniedInvalid++;
				return false;
			}

			float now = Time.unscaledTime;
			ListenerSnapshot listener = GetListenerSnapshot(now);
			int priority = ComputePriority(
				0f,
				_volume,
				Category.CombatSecondary,
				false);

			if (!EnsureVoicePool())
			{
				s_DeniedPool++;
				return false;
			}

			AcquireOutcome outcome = AcquireAndPlay(
				_clip,
				listener.Position,
				_volume,
				_pitch,
				1f,
				0.01f,
				Category.CombatSecondary,
				VoiceGroup.Other,
				priority,
				false,
				true,
				false,
				now,
				listener);

			if (outcome.Result == AcquireResult.PoolDamaged)
			{
				if (!TryRecoverPool())
				{
					s_DeniedPool++;
					return false;
				}

				outcome = AcquireAndPlay(
					_clip,
					listener.Position,
					_volume,
					_pitch,
					1f,
					0.01f,
					Category.CombatSecondary,
					VoiceGroup.Other,
					priority,
					false,
					true,
					false,
					now,
					listener);
			}

			return ResolveStandardPlayResult(outcome.Result);
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	public static bool TryPlayNonFire(
		AudioClip _clip,
		Vector3 _position,
		float _volume,
		float _maxDistance = 40f,
		Transform _ownerOrNull = null)
	{
		s_Requested++;
		PerfDiagCpu.Begin(PerfDiagBucket.AudioEmit);
		try
		{
			float now = Time.unscaledTime;
			if (!IsBasicPlayRequestValid(_clip, _volume, _maxDistance))
			{
				s_DeniedInvalid++;
				return false;
			}

			ListenerSnapshot listener = GetListenerSnapshot(now);
			if (!TryResolveSpatialAudibility(
					_position,
					_volume,
					_maxDistance,
					listener,
					c_MinAudibleVolume,
					out float listenerDistance,
					out float estimatedVolumeAtListener))
			{
				s_DeniedInaudible++;
				return false;
			}

			bool isSelected = IsOwnerSelected(_ownerOrNull);
			int priority = ComputePriority(
				listenerDistance,
				estimatedVolumeAtListener,
				Category.NonFire,
				isSelected);

			if (!EnsureVoicePool())
			{
				s_DeniedPool++;
				return false;
			}

			AcquireOutcome outcome = AcquireAndPlay(
				_clip,
				_position,
				_volume * c_NonFireVolumeMultiplier,
				1f,
				_maxDistance,
				c_NonFireSpatialMinDistance,
				Category.NonFire,
				VoiceGroup.Other,
				priority,
				isSelected,
				false,
				false,
				now,
				listener);

			if (outcome.Result == AcquireResult.PoolDamaged)
			{
				if (!TryRecoverPool())
				{
					s_DeniedPool++;
					return false;
				}

				outcome = AcquireAndPlay(
					_clip,
					_position,
					_volume * c_NonFireVolumeMultiplier,
					1f,
					_maxDistance,
					c_NonFireSpatialMinDistance,
					Category.NonFire,
					VoiceGroup.Other,
					priority,
					isSelected,
					false,
					false,
					now,
					listener);
			}

			return ResolveStandardPlayResult(outcome.Result);
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	/// <summary>
	/// Взрывы гранат: высокий приоритет, без NonFire-attenuation; конкурирует с другими
	/// голосами по приоритету и не игнорирует приоритет жертвы.
	/// </summary>
	public static bool TryPlayExplosion(
		AudioClip _clip,
		Vector3 _position,
		float _volume,
		float _maxDistance = 90f,
		Transform _ownerOrNull = null)
	{
		s_Requested++;
		PerfDiagCpu.Begin(PerfDiagBucket.AudioEmit);
		try
		{
			float now = Time.unscaledTime;
			if (_clip == null || _volume <= 0f)
			{
				s_DeniedInvalid++;
				return false;
			}

			float maxDistance = Mathf.Max(5f, _maxDistance);
			ListenerSnapshot listener = GetListenerSnapshot(now);
			if (!TryResolveSpatialAudibility(
					_position,
					_volume,
					maxDistance,
					listener,
					c_MinAudibleVolume * 0.35f,
					out float listenerDistance,
					out float estimatedVolumeAtListener))
			{
				s_DeniedInaudible++;
				return false;
			}

			EntityId ownerId = _ownerOrNull != null ? _ownerOrNull.GetEntityId() : default;
			bool isSelected = IsOwnerSelected(_ownerOrNull);
			int priority = ComputeRocketLauncherPriority(
				listenerDistance,
				estimatedVolumeAtListener,
				isSelected,
				ownerId);

			if (!EnsureVoicePool())
			{
				s_DeniedPool++;
				return false;
			}

			AcquireOutcome outcome = AcquireAndPlay(
				_clip,
				_position,
				_volume,
				1f,
				maxDistance,
				c_DefaultSpatialMinDistance,
				Category.RocketLauncher,
				VoiceGroup.Gunshot,
				priority,
				isSelected,
				false,
				true,
				now,
				listener);

			if (outcome.Result == AcquireResult.PoolDamaged)
			{
				if (!TryRecoverPool())
				{
					s_DeniedPool++;
					return false;
				}

				outcome = AcquireAndPlay(
					_clip,
					_position,
					_volume,
					1f,
					maxDistance,
					c_DefaultSpatialMinDistance,
					Category.RocketLauncher,
					VoiceGroup.Gunshot,
					priority,
					isSelected,
					false,
					true,
					now,
					listener);
			}

			return ResolveStandardPlayResult(outcome.Result);
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	/// <summary>
	/// Гранатомёт: fire / flyby / explosion. Высокий приоритет, без NonFire-attenuation,
	/// но с соблюдением приоритетов при вытеснении.
	/// </summary>
	public static bool TryPlayRocketLauncher(
		AudioClip _clip,
		Vector3 _position,
		float _volume,
		float _maxDistance = 120f,
		Transform _ownerOrNull = null,
		float _pitch = 1f,
		bool _nonSpatial = false)
	{
		s_Requested++;
		PerfDiagCpu.Begin(PerfDiagBucket.AudioEmit);
		try
		{
			float now = Time.unscaledTime;
			if (_clip == null || _volume <= 0f)
			{
				s_DeniedInvalid++;
				return false;
			}

			float maxDistance = _nonSpatial ? 1f : Mathf.Max(5f, _maxDistance);
			float minDistance = _nonSpatial ? 0.01f : c_DefaultSpatialMinDistance;
			ListenerSnapshot listener = GetListenerSnapshot(now);

			float listenerDistance = 0f;
			float estimatedVolumeAtListener = _volume;
			if (!_nonSpatial)
			{
				if (!TryResolveSpatialAudibility(
						_position,
						_volume,
						maxDistance,
						listener,
						0f,
						out listenerDistance,
						out estimatedVolumeAtListener))
				{
					s_DeniedInaudible++;
					return false;
				}
			}

			EntityId ownerId = _ownerOrNull != null ? _ownerOrNull.GetEntityId() : default;
			bool isSelected = IsOwnerSelected(_ownerOrNull);
			int priority = ComputeRocketLauncherPriority(
				listenerDistance,
				estimatedVolumeAtListener,
				isSelected,
				ownerId);

			if (!EnsureVoicePool())
			{
				s_DeniedPool++;
				return false;
			}

			AcquireOutcome outcome = AcquireAndPlay(
				_clip,
				_position,
				_volume,
				_pitch,
				maxDistance,
				minDistance,
				Category.RocketLauncher,
				VoiceGroup.Gunshot,
				priority,
				isSelected,
				_nonSpatial,
				true,
				now,
				listener);

			if (outcome.Result == AcquireResult.PoolDamaged)
			{
				if (!TryRecoverPool())
				{
					s_DeniedPool++;
					return false;
				}

				outcome = AcquireAndPlay(
					_clip,
					_position,
					_volume,
					_pitch,
					maxDistance,
					minDistance,
					Category.RocketLauncher,
					VoiceGroup.Gunshot,
					priority,
					isSelected,
					_nonSpatial,
					true,
					now,
					listener);
			}

			return ResolveStandardPlayResult(outcome.Result);
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	public static string GetDiagnosticsSummary()
	{
		return "CombatAudio requested=" + s_Requested +
		       " played=" + s_Played +
		       " deniedInvalid=" + s_DeniedInvalid +
		       " deniedInaudible=" + s_DeniedInaudible +
		       " deniedThrottle=" + s_DeniedThrottle +
		       " deniedClipCap=" + s_DeniedClipCap +
		       " deniedNoVoice=" + s_DeniedNoVoice +
		       " deniedPool=" + s_DeniedPool +
		       " stolen=" + s_Stolen +
		       " culled=" + s_Culled +
		       " poolBuilds=" + s_PoolBuilds +
		       " poolRebuilds=" + s_PoolRebuilds;
	}
	#endregion

	#region Private Methods
	private static bool ResolveStandardPlayResult(AcquireResult _result)
	{
		switch (_result)
		{
			case AcquireResult.Success:
				s_Played++;
				return true;
			case AcquireResult.DeniedClipCap:
				s_DeniedClipCap++;
				return false;
			case AcquireResult.DeniedNoVoice:
				s_DeniedNoVoice++;
				return false;
			default:
				s_DeniedPool++;
				return false;
		}
	}

	private static AcquireOutcome AcquireAndPlay(
		AudioClip _clip,
		Vector3 _position,
		float _volume,
		float _pitch,
		float _maxDistance,
		float _minDistance,
		Category _category,
		VoiceGroup _group,
		int _priority,
		bool _isSelected,
		bool _nonSpatial,
		bool _forceCrossGroup,
		float _now,
		ListenerSnapshot _listener)
	{
		if (s_VoiceSlots == null)
		{
			s_PoolDamaged = true;
			return new AcquireOutcome(AcquireResult.PoolDamaged, -1);
		}

		bool cullNow = _now >= s_NextCullTime;
		if (cullNow)
			s_NextCullTime = _now + c_CullIntervalSeconds;

		bool trackClipCap = _category == Category.Gunshot && !_isSelected;
		bool canCull = cullNow && _listener.HasListener;

		int gunshotCount = 0;
		int impactCount = 0;
		int otherCount = 0;
		int freeIndex = -1;

		int weakestGunshotIndex = -1;
		int weakestGunshotPriority = int.MaxValue;
		float weakestGunshotEnd = float.MaxValue;

		int weakestImpactIndex = -1;
		int weakestImpactPriority = int.MaxValue;
		float weakestImpactEnd = float.MaxValue;

		int weakestOtherIndex = -1;
		int weakestOtherPriority = int.MaxValue;
		float weakestOtherEnd = float.MaxValue;

		int weakestAnyIndex = -1;
		int weakestAnyPriority = int.MaxValue;
		float weakestAnyEnd = float.MaxValue;

		int sameClipCount = 0;
		int weakestSameClipIndex = -1;
		int weakestSameClipPriority = int.MaxValue;
		float weakestSameClipEnd = float.MaxValue;

		Vector3 listenerPosition = _listener.Position;

		for (int i = 0; i < s_VoiceSlots.Length; i++)
		{
			ref VoiceSlot slot = ref s_VoiceSlots[i];
			AudioSource source = slot.Source;
			if (source == null)
			{
				s_PoolDamaged = true;
				return new AcquireOutcome(AcquireResult.PoolDamaged, -1);
			}

			bool active = slot.Clip != null && _now < slot.EndUnscaledTime;
			if (slot.Clip != null && !active)
				ClearSlotManaged(ref slot);

			if (active && canCull && !slot.IsNonSpatial)
			{
				float dx = slot.Position.x - listenerPosition.x;
				float dy = slot.Position.y - listenerPosition.y;
				float dz = slot.Position.z - listenerPosition.z;
				if (dx * dx + dy * dy + dz * dz >= slot.MaxDistanceSqr)
				{
					StopSlot(ref slot);
					s_Culled++;
					active = false;
				}
			}

			if (!active)
			{
				if (freeIndex < 0)
					freeIndex = i;
				continue;
			}

			switch (slot.Group)
			{
				case VoiceGroup.Gunshot:
					gunshotCount++;
					if (slot.Priority < weakestGunshotPriority ||
					    (slot.Priority == weakestGunshotPriority && slot.EndUnscaledTime < weakestGunshotEnd))
					{
						weakestGunshotIndex = i;
						weakestGunshotPriority = slot.Priority;
						weakestGunshotEnd = slot.EndUnscaledTime;
					}

					break;
				case VoiceGroup.Impact:
					impactCount++;
					if (slot.Priority < weakestImpactPriority ||
					    (slot.Priority == weakestImpactPriority && slot.EndUnscaledTime < weakestImpactEnd))
					{
						weakestImpactIndex = i;
						weakestImpactPriority = slot.Priority;
						weakestImpactEnd = slot.EndUnscaledTime;
					}

					break;
				default:
					otherCount++;
					if (slot.Priority < weakestOtherPriority ||
					    (slot.Priority == weakestOtherPriority && slot.EndUnscaledTime < weakestOtherEnd))
					{
						weakestOtherIndex = i;
						weakestOtherPriority = slot.Priority;
						weakestOtherEnd = slot.EndUnscaledTime;
					}

					break;
			}

			if (slot.Priority < weakestAnyPriority ||
			    (slot.Priority == weakestAnyPriority && slot.EndUnscaledTime < weakestAnyEnd))
			{
				weakestAnyIndex = i;
				weakestAnyPriority = slot.Priority;
				weakestAnyEnd = slot.EndUnscaledTime;
			}

			if (trackClipCap && slot.Clip == _clip)
			{
				sameClipCount++;
				if (slot.Priority < weakestSameClipPriority ||
				    (slot.Priority == weakestSameClipPriority && slot.EndUnscaledTime < weakestSameClipEnd))
				{
					weakestSameClipIndex = i;
					weakestSameClipPriority = slot.Priority;
					weakestSameClipEnd = slot.EndUnscaledTime;
				}
			}
		}

		int slotIndex = -1;
		bool stopVictim = false;

		if (trackClipCap && sameClipCount >= c_MaxConcurrentSameClipGunshots)
		{
			if (weakestSameClipIndex < 0 ||
			    _priority <= weakestSameClipPriority + c_PriorityStealMargin)
			{
				return new AcquireOutcome(AcquireResult.DeniedClipCap, -1);
			}

			slotIndex = weakestSameClipIndex;
			stopVictim = true;
		}
		else if (_forceCrossGroup)
		{
			if (freeIndex >= 0)
			{
				slotIndex = freeIndex;
			}
			else if (weakestAnyIndex >= 0 &&
			         _priority > weakestAnyPriority + c_PriorityStealMargin)
			{
				slotIndex = weakestAnyIndex;
				stopVictim = true;
			}
			else
			{
				return new AcquireOutcome(AcquireResult.DeniedNoVoice, -1);
			}
		}
		else
		{
			int groupCount = _group == VoiceGroup.Gunshot
				? gunshotCount
				: (_group == VoiceGroup.Impact ? impactCount : otherCount);
			int groupBudget = GetVoiceGroupBudget(_group);

			if (groupCount < groupBudget)
			{
				if (freeIndex >= 0)
				{
					slotIndex = freeIndex;
				}
				else
				{
					int victimIndex = ResolveOverBudgetVictim(
						_group,
						gunshotCount,
						impactCount,
						otherCount,
						weakestGunshotIndex,
						weakestGunshotPriority,
						weakestImpactIndex,
						weakestImpactPriority,
						weakestOtherIndex,
						weakestOtherPriority,
						out int victimPriority);

					if (victimIndex < 0 ||
					    _priority <= victimPriority + c_PriorityStealMargin)
					{
						return new AcquireOutcome(AcquireResult.DeniedNoVoice, -1);
					}

					slotIndex = victimIndex;
					stopVictim = true;
				}
			}
			else
			{
				int victimIndex = _group == VoiceGroup.Gunshot
					? weakestGunshotIndex
					: (_group == VoiceGroup.Impact ? weakestImpactIndex : weakestOtherIndex);
				int victimPriority = _group == VoiceGroup.Gunshot
					? weakestGunshotPriority
					: (_group == VoiceGroup.Impact ? weakestImpactPriority : weakestOtherPriority);

				if (victimIndex < 0 ||
				    _priority <= victimPriority + c_PriorityStealMargin)
				{
					return new AcquireOutcome(AcquireResult.DeniedNoVoice, -1);
				}

				slotIndex = victimIndex;
				stopVictim = true;
			}
		}

		if (slotIndex < 0)
			return new AcquireOutcome(AcquireResult.DeniedNoVoice, -1);

		if (stopVictim)
		{
			ref VoiceSlot victim = ref s_VoiceSlots[slotIndex];
			StopSlot(ref victim);
			s_Stolen++;
		}

		AcquireResult playResult = PlayInSlot(
			slotIndex,
			_clip,
			_position,
			_volume,
			_pitch,
			_maxDistance,
			_minDistance,
			_category,
			_group,
			_priority,
			_nonSpatial,
			_now);

		return new AcquireOutcome(playResult, slotIndex);
	}

	private static int ResolveOverBudgetVictim(
		VoiceGroup _requestGroup,
		int _gunshotCount,
		int _impactCount,
		int _otherCount,
		int _weakestGunshotIndex,
		int _weakestGunshotPriority,
		int _weakestImpactIndex,
		int _weakestImpactPriority,
		int _weakestOtherIndex,
		int _weakestOtherPriority,
		out int _victimPriority)
	{
		_victimPriority = int.MaxValue;
		int victimIndex = -1;

		if (_requestGroup != VoiceGroup.Gunshot &&
		    _gunshotCount > c_GunshotVoiceBudget &&
		    _weakestGunshotIndex >= 0 &&
		    _weakestGunshotPriority < _victimPriority)
		{
			victimIndex = _weakestGunshotIndex;
			_victimPriority = _weakestGunshotPriority;
		}

		if (_requestGroup != VoiceGroup.Impact &&
		    _impactCount > c_ImpactVoiceBudget &&
		    _weakestImpactIndex >= 0 &&
		    _weakestImpactPriority < _victimPriority)
		{
			victimIndex = _weakestImpactIndex;
			_victimPriority = _weakestImpactPriority;
		}

		if (_requestGroup != VoiceGroup.Other &&
		    _otherCount > c_OtherVoiceBudget &&
		    _weakestOtherIndex >= 0 &&
		    _weakestOtherPriority < _victimPriority)
		{
			victimIndex = _weakestOtherIndex;
			_victimPriority = _weakestOtherPriority;
		}

		return victimIndex;
	}

	private static AcquireResult PlayInSlot(
		int _slotIndex,
		AudioClip _clip,
		Vector3 _position,
		float _volume,
		float _pitch,
		float _maxDistance,
		float _minDistance,
		Category _category,
		VoiceGroup _group,
		int _priority,
		bool _nonSpatial,
		float _now)
	{
		ref VoiceSlot slot = ref s_VoiceSlots[_slotIndex];
		AudioSource source = slot.Source;
		if (source == null)
		{
			s_PoolDamaged = true;
			return AcquireResult.PoolDamaged;
		}

		float spatialMaxDistance = _maxDistance;
		if (_nonSpatial)
		{
			ConfigureNonSpatial(source);
		}
		else
		{
			spatialMaxDistance = Mathf.Max(_minDistance + 0.01f, _maxDistance);
			ConfigureSpatial(source, _minDistance, spatialMaxDistance);
		}

		source.priority = ResolveUnityPriority(_category);
		source.transform.position = _position;
		float clampedPitch = Mathf.Clamp(_pitch, 0.1f, 3f);
		source.pitch = clampedPitch;
		source.volume = Mathf.Clamp01(_volume);
		source.clip = _clip;
		source.Play();

		float duration = _clip.length / Mathf.Max(0.1f, Mathf.Abs(clampedPitch));
		slot.Group = _group;
		slot.Priority = _priority;
		slot.EndUnscaledTime = _now + duration;
		slot.Clip = _clip;
		slot.Position = _position;
		slot.MaxDistanceSqr = spatialMaxDistance * spatialMaxDistance;
		slot.IsNonSpatial = _nonSpatial;
		return AcquireResult.Success;
	}

	private static void ClearSlotManaged(ref VoiceSlot _slot)
	{
		_slot.Clip = null;
		_slot.Priority = 0;
		_slot.EndUnscaledTime = 0f;
		_slot.MaxDistanceSqr = 0f;
		_slot.IsNonSpatial = false;
	}

	private static void StopSlot(ref VoiceSlot _slot)
	{
		AudioSource source = _slot.Source;
		if (source != null)
			source.Stop();

		ClearSlotManaged(ref _slot);
	}

	private static bool TryPassGunshotThrottle(EntityId _ownerId, bool _isSelected, float _now)
	{
		if (!_ownerId.IsValid())
			return true;

		if (s_LastGunshotTimeByOwner.TryGetValue(_ownerId, out float lastTime))
		{
			if (_now < lastTime)
			{
				s_LastGunshotTimeByOwner.Clear();
				return true;
			}

			if (_now - lastTime < c_GunshotMinIntervalSeconds)
				return _isSelected;

			return true;
		}

		if (s_LastGunshotTimeByOwner.Count >= c_MaxOwnerThrottleEntries)
			s_LastGunshotTimeByOwner.Clear();

		return true;
	}

	private static int ComputePriority(
		float _listenerDistance,
		float _estimatedVolume,
		Category _category,
		bool _isSelected)
	{
		int priority = ResolveCategoryTier(_category) * c_TierScoreMultiplier;
		priority += Mathf.RoundToInt(1000f - _listenerDistance + _estimatedVolume * 100f);

		if (_isSelected)
			priority += Mathf.RoundToInt(c_SelectedUnitPriorityBonus);

		return priority;
	}

	private static int ComputeRocketLauncherPriority(
		float _listenerDistance,
		float _estimatedVolume,
		bool _isSelected,
		EntityId _ownerId)
	{
		int priority = c_TierRocketLauncher * c_TierScoreMultiplier + c_RocketLauncherPriorityBonus;
		priority += Mathf.RoundToInt(1200f - _listenerDistance + _estimatedVolume * 200f);

		if (_isSelected)
			priority += Mathf.RoundToInt(c_SelectedUnitPriorityBonus);

		if (_ownerId.IsValid())
			priority += 120;

		return priority;
	}

	private static int ResolveCategoryTier(Category _category)
	{
		switch (_category)
		{
			case Category.RocketLauncher:
				return c_TierRocketLauncher;
			case Category.Gunshot:
				return c_TierGunshot;
			case Category.Impact:
				return c_TierImpact;
			case Category.CombatSecondary:
				return c_TierCombatSecondary;
			default:
				return c_TierNonFire;
		}
	}

	private static VoiceGroup ResolveVoiceGroup(Category _category)
	{
		switch (_category)
		{
			case Category.Gunshot:
			case Category.RocketLauncher:
				return VoiceGroup.Gunshot;
			case Category.Impact:
				return VoiceGroup.Impact;
			default:
				return VoiceGroup.Other;
		}
	}

	private static int GetVoiceGroupBudget(VoiceGroup _group)
	{
		switch (_group)
		{
			case VoiceGroup.Gunshot:
				return c_GunshotVoiceBudget;
			case VoiceGroup.Impact:
				return c_ImpactVoiceBudget;
			default:
				return c_OtherVoiceBudget;
		}
	}

	private static int ResolveUnityPriority(Category _category)
	{
		if (_category == Category.RocketLauncher)
			return c_UnityPriorityGunshot;

		switch (ResolveVoiceGroup(_category))
		{
			case VoiceGroup.Gunshot:
				return c_UnityPriorityGunshot;
			case VoiceGroup.Impact:
				return c_UnityPriorityImpact;
			default:
				return c_UnityPriorityOther;
		}
	}

	private static bool IsBasicPlayRequestValid(AudioClip _clip, float _volume, float _maxDistance)
	{
		return _clip != null && _volume > 0f && _maxDistance > 0f;
	}

	private static bool TryResolveSpatialAudibility(
		Vector3 _position,
		float _volume,
		float _maxDistance,
		ListenerSnapshot _listener,
		float _minimumVolume,
		out float _listenerDistance,
		out float _estimatedVolumeAtListener)
	{
		_listenerDistance = 0f;
		_estimatedVolumeAtListener = 0f;

		float dx = _position.x - _listener.Position.x;
		float dy = _position.y - _listener.Position.y;
		float dz = _position.z - _listener.Position.z;
		float distanceSqr = dx * dx + dy * dy + dz * dz;
		float maxDistanceSqr = _maxDistance * _maxDistance;
		if (distanceSqr >= maxDistanceSqr)
			return false;

		float distance = Mathf.Sqrt(distanceSqr);
		float normalizedDistance = Mathf.Clamp01(distance / _maxDistance);
		float attenuation = Mathf.Lerp(
			1f,
			c_RolloffMinAudibleVolume,
			Mathf.Pow(normalizedDistance, c_RolloffAttenuationPower));
		float estimatedVolume = _volume * attenuation;
		if (estimatedVolume < _minimumVolume)
			return false;

		_listenerDistance = distance;
		_estimatedVolumeAtListener = estimatedVolume;
		return true;
	}

	private static ListenerSnapshot GetListenerSnapshot(float _now)
	{
		Camera mainCamera = Camera.main;
		if (mainCamera != null)
		{
			return new ListenerSnapshot
			{
				Position = mainCamera.transform.position,
				HasListener = true,
			};
		}

		AudioListener listener = s_FallbackListener;
		if (listener != null)
		{
			return new ListenerSnapshot
			{
				Position = listener.transform.position,
				HasListener = true,
			};
		}

		if (_now < s_NextListenerSearchTime)
			return default;

		listener = Object.FindAnyObjectByType<AudioListener>();
		s_FallbackListener = listener;
		if (listener == null)
		{
			s_NextListenerSearchTime = _now + c_ListenerSearchRetryIntervalSeconds;
			return default;
		}

		return new ListenerSnapshot
		{
			Position = listener.transform.position,
			HasListener = true,
		};
	}

	private static bool IsOwnerSelected(Transform _ownerOrNull)
	{
		if (_ownerOrNull == null)
			return false;

		if (_ownerOrNull.TryGetComponent(out RtsUnitMember member))
			return member.IsSelected;

		RtsUnitMember parentMember = _ownerOrNull.GetComponentInParent<RtsUnitMember>();
		return parentMember != null && parentMember.IsSelected;
	}
	#endregion

	#region Pool
	private static bool EnsureVoicePool()
	{
		if (!s_PoolDamaged &&
		    s_VoiceSlots != null &&
		    s_VoiceSlots.Length == c_VoicePoolSize &&
		    s_PoolRoot != null &&
		    s_VoiceSlots[0].Source != null)
		{
			return true;
		}

		return RebuildVoicePool() && !s_PoolDamaged && s_VoiceSlots != null;
	}

	private static bool TryRecoverPool()
	{
		if (!s_PoolDamaged && s_VoiceSlots != null && s_PoolRoot != null)
			return true;

		return RebuildVoicePool() && !s_PoolDamaged && s_VoiceSlots != null;
	}

	private static bool RebuildVoicePool()
	{
		try
		{
			bool recovered = s_PoolDamaged || s_VoiceSlots != null || s_PoolRoot != null;

			if (s_PoolRoot != null)
			{
				Object.Destroy(s_PoolRoot.gameObject);
			}
			else
			{
				GameObject existingRoot = GameObject.Find(nameof(CombatAudioManager));
				if (existingRoot != null)
				{
					Object.Destroy(existingRoot);
					recovered = true;
				}
			}

			GameObject rootGo = new GameObject(nameof(CombatAudioManager));
			Object.DontDestroyOnLoad(rootGo);
			s_PoolRoot = rootGo.transform;

			s_VoiceSlots = new VoiceSlot[c_VoicePoolSize];
			for (int i = 0; i < c_VoicePoolSize; i++)
			{
				GameObject voiceGo = new GameObject($"Voice_{i}");
				voiceGo.transform.SetParent(s_PoolRoot, false);
				AudioSource source = voiceGo.AddComponent<AudioSource>();
				source.playOnAwake = false;
				source.loop = false;
				source.spatialBlend = 1f;
				source.dopplerLevel = 0f;
				source.priority = c_UnityPriorityOther;
				source.rolloffMode = AudioRolloffMode.Custom;
				source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, GetRolloffCurve());
				s_VoiceSlots[i] = new VoiceSlot { Source = source, Group = VoiceGroup.Other };
			}

			s_PoolDamaged = false;

			if (recovered)
			{
				s_PoolRebuilds++;
				LogPoolRecoveryWarning(
					"[CombatAudioManager] Voice pool was damaged or stale and has been rebuilt. " +
					"The old pool is destroyed at the end of the frame.");
			}
			else
			{
				s_PoolBuilds++;
			}

			return true;
		}
		catch (System.Exception exception)
		{
			s_PoolDamaged = true;
			LogPoolRecoveryWarning(
				"[CombatAudioManager] Failed to rebuild the voice pool: " + exception.Message);
			return false;
		}
	}

	private static void LogPoolRecoveryWarning(string _message)
	{
		if (s_PoolRecoveryWarningLogged &&
		    Time.unscaledTime - s_LastPoolRecoveryWarningTime < c_PoolRecoveryWarningIntervalSeconds)
		{
			return;
		}

		s_PoolRecoveryWarningLogged = true;
		s_LastPoolRecoveryWarningTime = Time.unscaledTime;
		Debug.LogWarning(_message);
	}
	#endregion

	#region Audio Source Settings
	private static void ConfigureNonSpatial(AudioSource _source)
	{
		if (_source == null)
			return;

		_source.spatialBlend = 0f;
	}

	private static void ConfigureSpatial(AudioSource _source, float _minDistance, float _maxDistance)
	{
		if (_source == null)
			return;

		_source.spatialBlend = 1f;
		_source.minDistance = Mathf.Max(0.01f, _minDistance);
		_source.maxDistance = Mathf.Max(_source.minDistance + 0.01f, _maxDistance);
	}

	private static AnimationCurve GetRolloffCurve()
	{
		if (s_RolloffCurve != null)
			return s_RolloffCurve;

		Keyframe[] keys = new Keyframe[c_RolloffCurveKeyCount];
		for (int i = 0; i < c_RolloffCurveKeyCount; i++)
		{
			float normalizedDistance = i / (float)(c_RolloffCurveKeyCount - 1);
			float volume = Mathf.Lerp(
				c_RolloffMinAudibleVolume,
				1f,
				Mathf.Pow(1f - normalizedDistance, c_RolloffAttenuationPower));
			keys[i] = new Keyframe(normalizedDistance, volume);
		}

		s_RolloffCurve = new AnimationCurve(keys);
		return s_RolloffCurve;
	}
	#endregion
}
