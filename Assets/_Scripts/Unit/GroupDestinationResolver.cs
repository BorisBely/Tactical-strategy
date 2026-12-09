using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum GroupSlotResolveStatus : byte
{
	Valid = 0,
	Adjusted = 1,
	Duplicate = 2,
	Failed = 3,
}

public readonly struct GroupLayoutResolution
{
	public GroupLayoutResolution(
		int _effectiveFrontage,
		int _validCount,
		int _totalCount,
		GroupFormationPreset _effectivePreset = GroupFormationPreset.Auto)
	{
		EffectiveFrontage = _effectiveFrontage;
		ValidCount = _validCount;
		TotalCount = _totalCount;
		EffectivePreset = _effectivePreset;
	}

	public int EffectiveFrontage { get; }
	public int ValidCount { get; }
	public int TotalCount { get; }
	public GroupFormationPreset EffectivePreset { get; }
	public bool HasFailures => ValidCount < TotalCount;
}

public delegate bool GroupNavMeshSampler(Vector3 _requested, float _radius, int _areaMask, out Vector3 _resolved);

public static class GroupDestinationResolver
{
	public const float DefaultSampleRadius = 0.5f;
	public const float MinimumSampleRadius = 0.25f;
	public const float MaximumSampleRadius = 0.75f;

	public static bool TryResolveSlot(
		Vector3 _requested,
		int _areaMask,
		out Vector3 _resolved,
		out GroupSlotResolveStatus _status)
	{
		Vector3 resolved = _requested;
		bool ok = TryResolveSlotInternal(
			_requested,
			_areaMask,
			DefaultSampleRadius,
			0f,
			null,
			Vector3.right,
			Vector3.forward,
			SampledNavMeshPoint,
			ref resolved,
			out _status);
		_resolved = resolved;
		return ok;
	}

	public static bool TryResolveSlot(
		Vector3 _requested,
		int _areaMask,
		float _sampleRadius,
		float _minimumSeparation,
		IReadOnlyList<Vector3> _accepted,
		Vector3 _right,
		Vector3 _forward,
		out Vector3 _resolved,
		out GroupSlotResolveStatus _status)
	{
		Vector3 resolved = _requested;
		bool ok = TryResolveSlotInternal(
			_requested,
			_areaMask,
			_sampleRadius,
			_minimumSeparation,
			_accepted,
			_right,
			_forward,
			SampledNavMeshPoint,
			ref resolved,
			out _status);
		_resolved = resolved;
		return ok;
	}

	public static bool TryResolveSlot(
		Vector3 _requested,
		int _areaMask,
		float _sampleRadius,
		float _minimumSeparation,
		IReadOnlyList<Vector3> _accepted,
		Vector3 _right,
		Vector3 _forward,
		GroupNavMeshSampler _sampler,
		out Vector3 _resolved,
		out GroupSlotResolveStatus _status)
	{
		Vector3 resolved = _requested;
		bool ok = TryResolveSlotInternal(
			_requested,
			_areaMask,
			_sampleRadius,
			_minimumSeparation,
			_accepted,
			_right,
			_forward,
			_sampler ?? SampledNavMeshPoint,
			ref resolved,
			out _status);
		_resolved = resolved;
		return ok;
	}

	public static GroupLayoutResolution ResolveLayout(
		int _unitCount,
		int _frontage,
		float _spacing,
		Vector3 _anchor,
		Vector3 _forward,
		int _areaMask,
		float _sampleRadius,
		int _maxFrontageReduction,
		List<Vector3> _localSlots,
		List<Vector3> _worldDestinations,
		List<GroupSlotResolveStatus> _statuses,
		GroupFormationPreset _preset = GroupFormationPreset.Auto,
		float _organicStrength = 1f)
	{
		return ResolveLayout(
			_unitCount,
			_frontage,
			_spacing,
			_anchor,
			_forward,
			_areaMask,
			_sampleRadius,
			_maxFrontageReduction,
			_localSlots,
			_worldDestinations,
			_statuses,
			SampledNavMeshPoint,
			_preset,
			_organicStrength);
	}

	public static GroupLayoutResolution ResolveLayout(
		int _unitCount,
		int _frontage,
		float _spacing,
		Vector3 _anchor,
		Vector3 _forward,
		int _areaMask,
		float _sampleRadius,
		int _maxFrontageReduction,
		List<Vector3> _localSlots,
		List<Vector3> _worldDestinations,
		List<GroupSlotResolveStatus> _statuses,
		GroupNavMeshSampler _sampler,
		GroupFormationPreset _preset = GroupFormationPreset.Auto,
		float _organicStrength = 1f)
	{
		_localSlots?.Clear();
		_worldDestinations?.Clear();
		_statuses?.Clear();
		if (_unitCount <= 0 || _localSlots == null || _worldDestinations == null || _statuses == null)
			return new GroupLayoutResolution(0, 0, 0);

		_sampler ??= SampledNavMeshPoint;

		Vector3 forward = _forward;
		forward.y = 0f;
		if (forward.sqrMagnitude < 0.0001f)
			forward = Vector3.forward;
		forward.Normalize();
		Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;

		int frontage = Mathf.Clamp(_frontage, 1, _unitCount);
		float spacing = Mathf.Max(0.0001f, _spacing);
		float organicStrength = Mathf.Clamp01(_organicStrength);
		float radius = Mathf.Clamp(_sampleRadius, MinimumSampleRadius, MaximumSampleRadius);
		float minimumSeparation = Mathf.Max(0.05f, spacing * 0.9f);
		int maxReduction = Mathf.Max(0, _maxFrontageReduction);

		var localScratch = new List<Vector3>(_unitCount);
		var worldScratch = new List<Vector3>(_unitCount);
		var statusScratch = new List<GroupSlotResolveStatus>(_unitCount);
		var accepted = new List<Vector3>(_unitCount);
		var bestLocal = new List<Vector3>(_unitCount);
		var bestWorld = new List<Vector3>(_unitCount);
		var bestStatus = new List<GroupSlotResolveStatus>(_unitCount);
		int bestValid = -1;
		int bestFrontage = frontage;
		GroupFormationPreset bestPreset = _preset;

		Vector3 anchor = _anchor;
		if (_sampler(anchor, radius * 2f, _areaMask, out Vector3 sampledAnchor))
			anchor = sampledAnchor;

		bool solved = false;
		if (_preset != GroupFormationPreset.Auto)
		{
			int valid = BuildAndProjectAttempt(
				_unitCount,
				frontage,
				spacing,
				_preset,
				organicStrength,
				anchor,
				right,
				forward,
				_areaMask,
				radius,
				minimumSeparation,
				_sampler,
				localScratch,
				worldScratch,
				statusScratch,
				accepted);

			if (valid > bestValid)
			{
				bestValid = valid;
				bestFrontage = frontage;
				bestPreset = _preset;
				bestLocal.Clear();
				bestLocal.AddRange(localScratch);
				bestWorld.Clear();
				bestWorld.AddRange(worldScratch);
				bestStatus.Clear();
				bestStatus.AddRange(statusScratch);
			}

			solved = valid == _unitCount;
		}

		if (!solved)
		{
			for (int reduction = 0; reduction <= maxReduction; reduction++)
			{
				int attemptFrontage = Mathf.Max(1, frontage - reduction);
				if (reduction > 0 && attemptFrontage == frontage)
					break;

				int valid = BuildAndProjectAttempt(
					_unitCount,
					attemptFrontage,
					spacing,
					GroupFormationPreset.Auto,
					organicStrength,
					anchor,
					right,
					forward,
					_areaMask,
					radius,
					minimumSeparation,
					_sampler,
					localScratch,
					worldScratch,
					statusScratch,
					accepted);

				if (valid > bestValid)
				{
					bestValid = valid;
					bestFrontage = attemptFrontage;
					bestPreset = GroupFormationPreset.Auto;
					bestLocal.Clear();
					bestLocal.AddRange(localScratch);
					bestWorld.Clear();
					bestWorld.AddRange(worldScratch);
					bestStatus.Clear();
					bestStatus.AddRange(statusScratch);
				}

				if (valid == _unitCount)
					break;
			}
		}

		_localSlots.AddRange(bestLocal);
		_worldDestinations.AddRange(bestWorld);
		_statuses.AddRange(bestStatus);
		return new GroupLayoutResolution(bestFrontage, bestValid, _unitCount, bestPreset);
	}

	private static int BuildAndProjectAttempt(
		int _unitCount,
		int _frontage,
		float _spacing,
		GroupFormationPreset _preset,
		float _organicStrength,
		Vector3 _anchor,
		Vector3 _right,
		Vector3 _forward,
		int _areaMask,
		float _radius,
		float _minimumSeparation,
		GroupNavMeshSampler _sampler,
		List<Vector3> _localScratch,
		List<Vector3> _worldScratch,
		List<GroupSlotResolveStatus> _statusScratch,
		List<Vector3> _accepted)
	{
		GroupFormationLayout.BuildSlots(
			_unitCount,
			_frontage,
			_spacing,
			_localScratch,
			_preset,
			_organicStrength);
		_worldScratch.Clear();
		_statusScratch.Clear();
		_accepted.Clear();

		int valid = 0;
		for (int i = 0; i < _localScratch.Count; i++)
		{
			Vector3 local = _localScratch[i];
			Vector3 requested = _anchor + _right * local.x + _forward * local.z;
			bool ok = TryResolveSlotInternal(
				requested,
				_areaMask,
				_radius,
				_minimumSeparation,
				_accepted,
				_right,
				_forward,
				_sampler,
				ref requested,
				out GroupSlotResolveStatus status);

			_worldScratch.Add(requested);
			_statusScratch.Add(status);
			if (ok)
			{
				_accepted.Add(requested);
				valid++;
			}
		}

		return valid;
	}

	private static bool TryResolveSlotInternal(
		Vector3 _requested,
		int _areaMask,
		float _sampleRadius,
		float _minimumSeparation,
		IReadOnlyList<Vector3> _accepted,
		Vector3 _right,
		Vector3 _forward,
		GroupNavMeshSampler _sampler,
		ref Vector3 _resolved,
		out GroupSlotResolveStatus _status)
	{
		float radius = Mathf.Clamp(_sampleRadius, MinimumSampleRadius, MaximumSampleRadius);
		float separation = Mathf.Max(0f, _minimumSeparation);
		Vector3 right = _right.sqrMagnitude > 0.0001f ? _right.normalized : Vector3.right;
		Vector3 forward = _forward.sqrMagnitude > 0.0001f ? _forward.normalized : Vector3.forward;

		bool sawDuplicate = false;
		if (TryCandidate(_requested, _requested, radius, _areaMask, separation, _accepted, _sampler,
			    out _resolved, out _status))
			return true;
		if (_status == GroupSlotResolveStatus.Duplicate)
			sawDuplicate = true;

		float lateral = Mathf.Max(0.25f, separation * 0.5f);
		float depth = Mathf.Max(0.2f, separation * 0.35f);
		Vector3[] directions =
		{
			right, -right, -forward, forward,
		};
		float[] offsets = { lateral, lateral, depth, depth };

		for (int pass = 0; pass < 2; pass++)
		{
			float scale = pass == 0 ? 1f : 1.8f;
			for (int i = 0; i < directions.Length; i++)
			{
				Vector3 candidate = _requested + directions[i] * (offsets[i] * scale);
				if (TryCandidate(candidate, _requested, radius, _areaMask, separation, _accepted, _sampler,
					    out _resolved, out _status))
					return true;
				if (_status == GroupSlotResolveStatus.Duplicate)
					sawDuplicate = true;
			}

			for (int i = 0; i < directions.Length; i++)
			{
				int next = (i + 1) % directions.Length;
				Vector3 candidate = _requested +
				                    (directions[i] + directions[next]) * (offsets[i] * scale * 0.7f);
				if (TryCandidate(candidate, _requested, radius, _areaMask, separation, _accepted, _sampler,
					    out _resolved, out _status))
					return true;
				if (_status == GroupSlotResolveStatus.Duplicate)
					sawDuplicate = true;
			}
		}

		_resolved = _requested;
		_status = sawDuplicate
			? GroupSlotResolveStatus.Duplicate
			: GroupSlotResolveStatus.Failed;
		return false;
	}

	private static bool TryCandidate(
		Vector3 _candidate,
		Vector3 _requested,
		float _radius,
		int _areaMask,
		float _minimumSeparation,
		IReadOnlyList<Vector3> _accepted,
		GroupNavMeshSampler _sampler,
		out Vector3 _resolved,
		out GroupSlotResolveStatus _status)
	{
		if (!_sampler(_candidate, _radius, _areaMask, out Vector3 sampled))
		{
			_resolved = _requested;
			_status = GroupSlotResolveStatus.Failed;
			return false;
		}

		if (IsCollapsed(sampled, _minimumSeparation, _accepted))
		{
			_resolved = sampled;
			_status = GroupSlotResolveStatus.Duplicate;
			return false;
		}

		_resolved = sampled;
		float offset = (_candidate - _requested).sqrMagnitude;
		_status = offset > 0.0001f
			? GroupSlotResolveStatus.Adjusted
			: GroupSlotResolveStatus.Valid;
		return true;
	}

	private static bool IsCollapsed(
		Vector3 _position,
		float _minimumSeparation,
		IReadOnlyList<Vector3> _accepted)
	{
		if (_minimumSeparation <= 0f || _accepted == null)
			return false;

		float separationSqr = _minimumSeparation * _minimumSeparation;
		for (int i = 0; i < _accepted.Count; i++)
		{
			Vector3 delta = _accepted[i] - _position;
			delta.y = 0f;
			if (delta.sqrMagnitude < separationSqr)
				return true;
		}

		return false;
	}

	private static bool SampledNavMeshPoint(Vector3 _requested, float _radius, int _areaMask, out Vector3 _resolved)
	{
		if (NavMesh.SamplePosition(_requested, out NavMeshHit hit, _radius, _areaMask))
		{
			_resolved = hit.position;
			return true;
		}

		_resolved = _requested;
		return false;
	}
}
