using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #13.2F.6 eligibility and commit. Zone request never mixes with legacy C0.
/// Attack/Defense may bind. Search / Retreat / Flee / RTS stay legacy.
/// </summary>
public static class ZoneTacticalIntegration
{
	#region Constants
	public const ZoneTacticalFallbackPolicy c_ZoneFallbackPolicy = ZoneTacticalFallbackPolicy.None;
	public const float c_MaxZoneDistanceMeters = 48f;
	public const int c_MaxZoneCandidates = 8;
	#endregion

	#region Public Methods
	public static bool IsEligibleState(UnitAIState _state)
	{
		return _state == UnitAIState.Attack || _state == UnitAIState.Defense;
	}

	public static bool IsZoneRequest(UnitAIState _state, bool _integrationEnabled, bool _useCover)
	{
		return _integrationEnabled && _useCover && IsEligibleState(_state);
	}

	public static ZonePositionCommandKind CommandKind(UnitAIState _state)
	{
		if (_state == UnitAIState.Defense)
			return ZonePositionCommandKind.Defense;
		if (_state == UnitAIState.Attack)
			return ZonePositionCommandKind.Attack;
		if (_state == UnitAIState.Search)
			return ZonePositionCommandKind.Search;
		return ZonePositionCommandKind.None;
	}

	public static bool TrySelectZone(
		IReadOnlyList<BakedProtectionZoneRecord> _zones,
		Vector3 _unitPosition,
		ProtectionZone _current,
		out ProtectionZone _zone)
	{
		_zone = null;
		if (_current != null &&
		    _current.GeometryType == ProtectionZoneType.Wall &&
		    _current.NavMeshValid)
		{
			float keep = PlanarDistanceSq(_current.Center, _unitPosition);
			if (keep <= c_MaxZoneDistanceMeters * c_MaxZoneDistanceMeters)
			{
				_zone = _current;
				return true;
			}
		}

		if (_zones == null || _zones.Count == 0)
			return false;

		int bestIndex = -1;
		float bestDist = c_MaxZoneDistanceMeters * c_MaxZoneDistanceMeters;
		int considered = 0;
		for (int i = 0; i < _zones.Count; i++)
		{
			BakedProtectionZoneRecord record = _zones[i];
			if (record.GeometryType != ProtectionZoneType.Wall || !record.NavMeshValid)
				continue;
			float dist = PlanarDistanceSq(record.Center, _unitPosition);
			if (dist > bestDist)
				continue;
			bestDist = dist;
			bestIndex = i;
			considered++;
			if (considered >= c_MaxZoneCandidates && bestIndex >= 0)
			{
				// keep scanning for a closer wall; cap is a hint, not a hard stop
			}
		}

		if (bestIndex < 0)
			return false;
		_zone = _zones[bestIndex].ToZone();
		return _zone != null;
	}

	public static ZoneTacticalExecutionResult CommitSolve(
		ZonePositionLifecycle _life,
		in ZonePositionResult _result,
		ProtectionZone _zone,
		TacticalDestinationToken _token,
		int _unitId,
		ZoneReservationBoard _board,
		float _now,
		TacticalNavigationExecutor _executor,
		UnitAIController _controller,
		bool _tickExecutor)
	{
		UnitDiagnosticCounters.AddZone("ZoneIntegratedRequest");
		UnitDiagnosticCounters.AddZone("ZoneLifecycleSolve");
		if (_life == null)
		{
			return Fail(
				_controller,
				ZoneTacticalFailureReason.NoDesiredPosition,
				0,
				Vector3.zero,
				0);
		}

		_life.BindDesired(in _result, _zone, _token, _unitId);
		if (!_life.Destination.IsReady)
		{
			ZoneTacticalFailureReason reason = _zone == null
				? ZoneTacticalFailureReason.NoZone
				: ZoneTacticalFailureReason.NoDesiredPosition;
			if (_controller != null)
				_controller.ClearZoneTacticalDestination();
			return Fail(_controller, reason, _life.Destination.ZoneId, Vector3.zero, 0);
		}

		if (_board == null)
		{
			if (_controller != null)
				_controller.ClearZoneTacticalDestination();
			return Fail(
				_controller,
				ZoneTacticalFailureReason.ReservationDenied,
				_life.Destination.ZoneId,
				_life.Destination.DesiredPosition,
				0);
		}

		ZoneReservationResult reserved = _life.TryReserve(_board, _now, _controller);
		if (!reserved.Granted)
		{
			if (_controller != null)
				_controller.ClearZoneTacticalDestination();
			return Fail(
				_controller,
				ZoneTacticalFailureReason.ReservationDenied,
				_life.Destination.ZoneId,
				_life.Destination.DesiredPosition,
				0);
		}

		if (_tickExecutor)
		{
			ZoneTacticalIssueResult issued = _life.TryIssue(
				_board, _executor, _controller, _now, UnitNavigationReason.Attack);
			if (!issued.IsIssued)
			{
				if (_controller != null)
					_controller.ClearZoneTacticalDestination();
				return Fail(
					_controller,
					ZoneTacticalFailureReason.PathInvalid,
					_life.Destination.ZoneId,
					_life.Destination.DesiredPosition,
					reserved.ReservationId);
			}
		}
		else
			_life.NotifyIssued(_controller);

		UnitDiagnosticCounters.AddPosition("DesiredPosition");
		UnitDiagnosticCounters.NoteArenaZoneTacticalActual();
		UnitDiagnosticCounters.NoteArenaZoneReservationActual();
		if (_controller != null)
			LegacyBoundaryGuard.BeginZone(_controller, _controller.CurrentState);
		return ZoneTacticalFailure.Success(
			_life.Destination.ZoneId,
			_life.Destination.DesiredPosition,
			_life.Destination.Destination,
			reserved.ReservationId,
			_life.Reached,
			_life.Acquired,
			_life.Occupied);
	}

	/// <summary>
	/// #15A.3 rank then reserve. Preference is not the tactical decision.
	/// </summary>
	public static ZoneTacticalExecutionResult CommitRankedSolve(
		ZonePositionLifecycle _life,
		IReadOnlyList<ZonePositionResult> _options,
		in WeaponTacticalProfile _profile,
		string _weaponName,
		in ThreatDirectionKnowledge _threat,
		Vector3 _unitPosition,
		WeaponDefinition _weapon,
		ProtectionZone _zone,
		TacticalDestinationToken _token,
		int _unitId,
		ZoneReservationBoard _board,
		float _now,
		TacticalNavigationExecutor _executor,
		UnitAIController _controller,
		bool _tickExecutor,
		List<WeaponPositionCandidate> _candidateScratch,
		List<int> _rankScratch)
	{
		if (_options == null || _options.Count == 0)
		{
			return CommitSolve(
				_life,
				ZonePositionResult.NoPosition(ZonePositionFailureReason.NoCandidatePosition),
				_zone,
				_token,
				_unitId,
				_board,
				_now,
				_executor,
				_controller,
				_tickExecutor);
		}

		List<WeaponPositionCandidate> candidates = _candidateScratch ?? new List<WeaponPositionCandidate>(4);
		List<int> rank = _rankScratch ?? new List<int>(4);
		WeaponTacticalZoneOptions.ToCandidates(
			_options, in _threat, _unitPosition, _weapon, candidates);
		TacticalGroupFormationDistribution.NoteGenerated(_controller);
		if (candidates.Count == 0)
		{
			return CommitSolve(
				_life,
				ZonePositionResult.NoPosition(ZonePositionFailureReason.NoCandidatePosition),
				_zone,
				_token,
				_unitId,
				_board,
				_now,
				_executor,
				_controller,
				_tickExecutor);
		}

		ZonePositionLifecycle life = _life;
		ZoneReservationBoard board = _board;
		ProtectionZone zone = _zone;
		TacticalDestinationToken token = _token;
		int unitId = _unitId;
		float now = _now;
		UnitAIController controller = _controller;
		RankBehaviourProfile rankProfile = _controller != null
			? _controller.GetRankBehaviourProfile()
			: RankBehaviourProfiles.Neutral();
		UnitRankFallbackState fallbackState = null;
		if (_controller != null && !_controller.TryGetComponent(out fallbackState))
			fallbackState = _controller.gameObject.AddComponent<UnitRankFallbackState>();
		RankDecisionContext rankContext = fallbackState != null
			? new RankDecisionContext(fallbackState.CurrentCandidateId)
			: RankDecisionContext.None;
		int fromCandidate = rankContext.CurrentCandidateId;
		FormationBiasContext formationBias = TacticalGroupFormationBias.Resolve(_controller);
		TacticalGroupFormationBias.LogIfChanged(_controller, in formationBias);
		TacticalGroupCohesion.Observe(_controller);
		TacticalCqbEntryContract.Observe(_controller);
		TacticalCqbPositionDistribution.Observe(_controller);
		WeaponTacticalPositionSelection selection = WeaponTacticalPositionSelector.Select(
			in _profile,
			in rankProfile,
			in rankContext,
			candidates,
			rank,
			index =>
			{
				if (index < 0 || index >= _options.Count)
					return false;
				life.BindDesired(_options[index], zone, token, unitId);
				if (!life.Destination.IsReady)
					return false;
				if (board == null)
					return false;
				return life.TryReserve(board, now, controller).Granted;
			},
			in formationBias);
		WeaponTacticalPositionSelector.Log(
			_controller,
			string.IsNullOrEmpty(_weaponName) ? "none" : _weaponName,
			in _profile,
			in selection);
		if (selection.Selected && selection.CandidateIndex >= 0 && selection.CandidateIndex < candidates.Count)
		{
			float maxWeapon = 0f;
			float weaponScore = 0f;
			for (int i = 0; i < candidates.Count; i++)
			{
				float score = WeaponTacticalPositionPreference.Evaluate(in _profile, candidates[i]).Score;
				if (score > maxWeapon)
					maxWeapon = score;
				if (i == selection.CandidateIndex)
					weaponScore = score;
			}
			RankDecisionScore decision = RankDecisionEvaluator.Evaluate(
				in rankProfile,
				in rankContext,
				weaponScore,
				maxWeapon,
				selection.CandidateIndex,
				candidates.Count,
				selection.CandidateId);
			string rankName = rankProfile.Kind.ToString();
			if (_controller != null && _controller.TryGetComponent(out UnitRankBehaviourProfile carrier))
				rankName = carrier.RankName;
			RankDecisionEvaluator.Log(
				_controller,
				rankName,
				string.IsNullOrEmpty(_weaponName) ? "none" : _weaponName,
				in _profile,
				in rankProfile,
				selection.CandidateId,
				in decision);
			bool fromAvailable = RankFallbackEvaluator.IsAvailable(candidates, fromCandidate);
			RankFallbackFailureReason failure = RankFallbackEvaluator.Classify(
				fromCandidate,
				fromAvailable,
				selection.DeniedBeforeSelect,
				selection.Selected,
				selection.CandidateId);
			bool kept = selection.Selected && fromCandidate != 0 && selection.CandidateId == fromCandidate;
			bool reevaluation = fromCandidate != 0 && fromAvailable;
			bool oscillation = false;
			if (fallbackState != null && selection.Selected)
				oscillation = fallbackState.NoteSelected(selection.CandidateId);
			var fallback = new RankFallbackDecision(
				fromCandidate,
				selection.Selected ? selection.CandidateId : 0,
				selection.PreferenceRank,
				failure,
				reevaluation,
				kept,
				kept && fromAvailable,
				oscillation);
			RankFallbackEvaluator.Log(
				_controller,
				rankName,
				string.IsNullOrEmpty(_weaponName) ? "none" : _weaponName,
				in rankProfile,
				in fallback);
			var chain = new WeaponRankPositionDecision(
				candidates.Count,
				selection.CandidateId,
				decision.WeaponPreferenceScore,
				decision.RankInfluence,
				reevaluation,
				selection.ReservationResult);
			WeaponRankPositionDecisionLog.Log(
				_controller,
				string.IsNullOrEmpty(_weaponName) ? "none" : _weaponName,
				in _profile,
				rankName,
				in rankProfile,
				in chain);
		}
		else if (fromCandidate != 0)
		{
			string rankName = rankProfile.Kind.ToString();
			if (_controller != null && _controller.TryGetComponent(out UnitRankBehaviourProfile carrier))
				rankName = carrier.RankName;
			bool fromAvailable = RankFallbackEvaluator.IsAvailable(candidates, fromCandidate);
			var fallback = new RankFallbackDecision(
				fromCandidate,
				0,
				0,
				RankFallbackFailureReason.PositionUnavailable,
				false,
				false,
				false,
				false);
			if (!fromAvailable)
				fallback = new RankFallbackDecision(
					fromCandidate, 0, 0, RankFallbackFailureReason.PreferredInvalid, false, false, false, false);
			RankFallbackEvaluator.Log(
				_controller,
				rankName,
				string.IsNullOrEmpty(_weaponName) ? "none" : _weaponName,
				in rankProfile,
				in fallback);
		}
		if (!selection.Selected || !_life.Reserved)
		{
			if (_controller != null)
				_controller.ClearZoneTacticalDestination();
			return Fail(
				_controller,
				ZoneTacticalFailureReason.ReservationDenied,
				_zone != null ? _zone.ZoneId : 0,
				_options[0].HasDesiredPosition ? _options[0].DesiredPosition : Vector3.zero,
				0);
		}

		if (_tickExecutor)
		{
			ZoneTacticalIssueResult issued = _life.TryIssue(
				_board, _executor, _controller, _now, UnitNavigationReason.Attack);
			if (!issued.IsIssued)
			{
				if (_controller != null)
					_controller.ClearZoneTacticalDestination();
				return Fail(
					_controller,
					ZoneTacticalFailureReason.PathInvalid,
					_life.Destination.ZoneId,
					_life.Destination.DesiredPosition,
					_life.Reservation.ReservationId);
			}
		}
		else
			_life.NotifyIssued(_controller);

		UnitDiagnosticCounters.AddPosition("DesiredPosition");
		UnitDiagnosticCounters.NoteArenaZoneTacticalActual();
		UnitDiagnosticCounters.NoteArenaZoneReservationActual();
		if (_controller != null)
			LegacyBoundaryGuard.BeginZone(_controller, _controller.CurrentState);
		return ZoneTacticalFailure.Success(
			_life.Destination.ZoneId,
			_life.Destination.DesiredPosition,
			_life.Destination.Destination,
			_life.Reservation.ReservationId,
			_life.Reached,
			_life.Acquired,
			_life.Occupied);
	}

	public static ThreatDirectionKnowledge ThreatFromDirection(Vector3 _direction)
	{
		Vector3 planar = _direction;
		planar.y = 0f;
		if (planar.sqrMagnitude < 0.0001f)
			planar = Vector3.forward;
		planar.Normalize();
		float angle = Mathf.Atan2(planar.x, planar.z) * Mathf.Rad2Deg;
		if (angle < 0f)
			angle += 360f;
		int octant = Mathf.RoundToInt(angle / 45f) % 8;
		return new ThreatDirectionKnowledge(
			planar,
			(ThreatDirectionCompass)octant,
			0.55f,
			25f,
			0f,
			ThreatDirectionSource.InitialEstimate,
			ThreatDirectionState.Known);
	}
	#endregion

	#region Private Methods
	private static ZoneTacticalExecutionResult Fail(
		UnitAIController _controller,
		ZoneTacticalFailureReason _reason,
		int _zoneId,
		Vector3 _desired,
		int _reservationId)
	{
		ZoneTacticalExecutionResult result = ZoneTacticalFailure.Resolve(
			ZoneTacticalRequestKind.Zone,
			_reason,
			c_ZoneFallbackPolicy,
			_zoneId,
			_desired,
			Vector3.zero,
			_reservationId,
			Vector3.zero);
		ZoneTacticalFailureLog.Emit(_controller, in result);
		UnitDiagnosticCounters.AddZone("ZoneLifecycleFailure");
		return result;
	}

	private static float PlanarDistanceSq(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return dx * dx + dz * dz;
	}
	#endregion
}
