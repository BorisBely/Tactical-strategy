using System.Collections.Generic;
using UnityEngine;

namespace VehicleNavigation
{
	public sealed class DrivingPlanner
	{
		public const float c_DefaultTurnRadius = 6.5f;

		private const float c_FrontSectorAngle = 90f;
		private const float c_RearSectorAngle = 135f;

		private readonly DecisionEvaluator m_DecisionEvaluator;
		private ManeuverFeasibilityChecker m_Feasibility;
		private ArrivalPlanner m_ArrivalPlanner;
		public static bool DebugLog = false;

		public DrivingPlanner(DecisionEvaluator _decisionEvaluator)
		{
			m_DecisionEvaluator = _decisionEvaluator;
		}

		public void SetFeasibility(ManeuverFeasibilityChecker _feasibility)
		{
			m_Feasibility = _feasibility;
		}

		public void SetArrivalPlanner(ArrivalPlanner _planner)
		{
			m_ArrivalPlanner = _planner;
		}

		public DrivingPlan BuildPlan(
			NavigationRequest _request,
			PathResult _path,
			FeedbackState _feedback,
			float _reverseMaxSegment,
			float _reverseAngleDegrees,
			float _turnRadius = c_DefaultTurnRadius,
			DriverContext _ctx = null,
			VehicleDriverMemory _memory = null)
		{
			Vector3 forward = FlatDir(_feedback.Forward);

			Vector3 firstTarget = _request.Destination;
			if (_path.Corners != null && _path.Corners.Length > 1)
				firstTarget = _path.Corners[1];

			Vector3 toFirst = firstTarget - _feedback.Position;
			toFirst.y = 0f;
			float firstSegLen = toFirst.magnitude;
			float firstAngle = firstSegLen > 0.01f
				? Mathf.Abs(Vector3.SignedAngle(forward, toFirst / firstSegLen, Vector3.up))
				: 0f;

			float flatToDest = FlatDistance(_feedback.Position, _request.Destination);
			float reverseRange = Mathf.Max(_reverseMaxSegment * 1.25f, 3f);
			float turnRadius = _ctx != null && _ctx.TurnRadius > 0f ? _ctx.TurnRadius : _turnRadius;

			VehicleDrivingMode proposedMode = DecideBaseMode(
				firstAngle, firstSegLen, flatToDest,
				_reverseMaxSegment, reverseRange, _reverseAngleDegrees);

			VehicleDrivingMode safeMode = m_DecisionEvaluator != null
				? m_DecisionEvaluator.ChooseSafeMode(
					proposedMode, flatToDest, turnRadius,
					_feedback.Geometry, _memory)
				: proposedMode;

			var candidates = new List<DrivingCandidate>(3);
			candidates.Add(BuildForwardCandidate(_request, _path, _feedback, _ctx));

			bool reverseGeometricallyRelevant =
				firstAngle >= 120f &&
				flatToDest <= reverseRange;
			bool reverseNeededForBlockedFront = safeMode == VehicleDrivingMode.Reverse;
			bool revOk = _request.AllowReverse &&
			             (reverseGeometricallyRelevant || reverseNeededForBlockedFront) &&
			             !(_memory != null && _memory.ShouldAvoidReverse());
			bool turnOk = _request.AllowTurnAround && VehicleLocalGeometry.CanFitTurnRadius(turnRadius, _feedback.Geometry);

			if (DebugLog)
			{
				string revWhy = !_request.AllowReverse ? "disabled" :
					(_memory != null && _memory.ShouldAvoidReverse()) ? "oscillation" : "available";
				string turnWhy = !_request.AllowTurnAround ? "disabled" :
					!VehicleLocalGeometry.CanFitTurnRadius(turnRadius, _feedback.Geometry) ? "no space" : "ok";
				Debug.Log($"[DrivingPlanner] candidates: Forward (always), Reverse={revOk} ({revWhy}), TurnAround={turnOk} ({turnWhy}), angle={firstAngle:F0}° dist={flatToDest:F1}m proposed={proposedMode} safe={safeMode}");
			}

			if (revOk)
				candidates.Add(BuildReverseCandidate(_request, _path, _feedback, turnRadius, _ctx));
			if (turnOk)
				candidates.Add(BuildTurnAroundCandidate(_request, _path, _feedback, turnRadius, _ctx));

			for (int i = 0; i < candidates.Count; i++)
			{
				var c = candidates[i];
				c.Feasibility = m_Feasibility != null
					? m_Feasibility.CheckPlan(c.Plan, _feedback.Geometry, turnRadius)
					: FeasibilityResult.Valid;
				c.Cost = ScoreCandidate(c, flatToDest, firstAngle, turnRadius, _ctx);

				if (c.Feasibility != null && c.Feasibility.Severity == FeasibilitySeverity.Impossible)
					c.Cost = float.MaxValue;

				if (safeMode != VehicleDrivingMode.Forward && c.Mode != safeMode)
					c.Cost += 25f;

				if (DebugLog)
					Debug.Log($"[DrivingPlanner]   {c.Mode}: cost={c.Cost:F1} severity={c.Feasibility?.Severity} {(c.Feasibility != null && c.Feasibility.Severity != FeasibilitySeverity.Valid ? c.Feasibility.FailureReason : "")}");
			}

			DrivingCandidate best = null;
			float bestCost = float.MaxValue;
			for (int i = 0; i < candidates.Count; i++)
			{
				var c = candidates[i];
				if (c.Cost >= float.MaxValue * 0.5f)
					continue;
				if (c.Cost < bestCost)
				{
					bestCost = c.Cost;
					best = c;
				}
			}

			if (best == null)
			{
				if (DebugLog)
					Debug.LogWarning("[DrivingPlanner] ALL candidates Impossible — aborting, returning StopManeuver");
				var abort = new DrivingPlan(new Maneuver[] { new StopManeuver() },
					"all impossible — abort", VehicleDrivingMode.Forward, bestCost, FeasibilityResult.Impossible("all candidates impossible"));
				abort.FallbackDecision = ArrivalFallbackDecision.RequestReplan;
				abort.BuildSegments();
				return abort;
			}

			FeasibilityResult bestFeasibility = best.Feasibility ?? FeasibilityResult.Valid;

			if (DebugLog)
				Debug.Log($"[DrivingPlanner] => CHOSE {best.Mode} cost={best.Cost:F1} (of {candidates.Count} candidates), firstAngle={firstAngle:F0}° dist={flatToDest:F1}m safe={safeMode}");

			_memory?.RecordDecision(best.Mode, $"chosen over {candidates.Count} candidates, safe={safeMode}");

			string reason = $"mode={best.Mode} cost={best.Cost:F1} candidates={candidates.Count} safe={safeMode}";
			var plan = new DrivingPlan(best.Maneuvers, reason, best.Mode, best.Cost, bestFeasibility);
			plan.BuildSegments();
			return plan;
		}

		private DrivingCandidate BuildForwardCandidate(
			NavigationRequest _request,
			PathResult _path,
			FeedbackState _feedback,
			DriverContext _ctx)
		{
			var maneuvers = new List<Maneuver> { new ForwardManeuver() };
			AppendArrivalManeuver(_request, _path, _feedback, maneuvers);
			return new DrivingCandidate(VehicleDrivingMode.Forward, maneuvers);
		}

		private DrivingCandidate BuildReverseCandidate(
			NavigationRequest _request,
			PathResult _path,
			FeedbackState _feedback,
			float _turnRadius,
			DriverContext _ctx)
		{
			var maneuvers = new List<Maneuver>();

			// Always build a proper reverse path — never create empty ReverseManeuver
			if (_ctx != null && _ctx.Path.Corners != null && _ctx.Path.Corners.Length > 0)
			{
				var reversePath = ReversePathBuilder.Build(_ctx.Path, _ctx);
				maneuvers.Add(new ReverseIntentManeuver(reversePath));
			}
			else if (_path.Corners != null && _path.Corners.Length > 0)
			{
				// Build minimal context for reverse path
				var tmpCtx = new DriverContext();
				tmpCtx.Position = _feedback.Position;
				tmpCtx.Forward = _feedback.Forward;
				tmpCtx.Right = _feedback.Right;
				tmpCtx.Yaw = _feedback.Yaw;
				tmpCtx.Path = _path;
				var reversePath = ReversePathBuilder.Build(_path, tmpCtx);
				maneuvers.Add(new ReverseIntentManeuver(reversePath));
			}
			else
			{
				// Last resort: build reverse path from scratch using positions only
				var directPath = new Vector3[] { _feedback.Position, _request.Destination };
				var tmpCtx = new DriverContext();
				tmpCtx.Position = _feedback.Position;
				tmpCtx.Forward = _feedback.Forward;
				tmpCtx.Right = _feedback.Right;
				tmpCtx.Yaw = _feedback.Yaw;
				tmpCtx.Path = new PathResult(directPath, Vector3.Distance(_feedback.Position, _request.Destination), true, false);
				var reversePath = ReversePathBuilder.Build(tmpCtx.Path, tmpCtx);
				maneuvers.Add(new ReverseIntentManeuver(reversePath));
			}

			AppendArrivalManeuver(_request, _path, _feedback, maneuvers);
			if (maneuvers.Count == 0)
				maneuvers.Add(new ForwardManeuver());
			return new DrivingCandidate(VehicleDrivingMode.Reverse, maneuvers);
		}

		private DrivingCandidate BuildTurnAroundCandidate(
			NavigationRequest _request,
			PathResult _path,
			FeedbackState _feedback,
			float _turnRadius,
			DriverContext _ctx)
		{
			float sign = ChooseTurnSign(_feedback.Geometry);
			float flatToDest = FlatDistance(_feedback.Position, _request.Destination);
			var maneuvers = new List<Maneuver>
			{
				new TurnAroundManeuver(sign)
			};

			// If already close to target — short post-turn alignment, no long forward drive
			if (flatToDest < 6f)
				maneuvers.Add(new PostTurnAlignmentManeuver());
			else
				maneuvers.Add(new ForwardManeuver());

			// Don't call AppendArrivalManeuver for TurnAround — it would add Reverse based on pre-turn angle
			// After TurnAround+Forward/PostTurnAlignment, the vehicle faces the target.
			if (_request.FacingMode == ArrivalFacingMode.FaceHeading && _request.HasHeading)
				maneuvers.Add(new ApproachWithHeadingManeuver(_request.Destination, _request.HeadingYaw.Value));
			else
				maneuvers.Add(new ParkingManeuver(_feedback.Yaw));
			return new DrivingCandidate(VehicleDrivingMode.TurnAround, maneuvers);
		}

		private static float ScoreCandidate(DrivingCandidate _candidate, float _flatToDest, float _firstAngle, float _turnRadius, DriverContext _ctx)
		{
			int turns = _candidate.Mode == VehicleDrivingMode.TurnAround ? 1 : 0;
			DriverIntent intent = _candidate.Mode switch
			{
				VehicleDrivingMode.Reverse => DriverIntent.Reverse,
				VehicleDrivingMode.TurnAround => DriverIntent.TurnAround,
				_ => DriverIntent.DriveForward
			};
			return ScoringSystem.ScoreCandidate(intent, _flatToDest, turns, _candidate.Feasibility, _firstAngle, _turnRadius);
		}

		private sealed class DrivingCandidate
		{
			public readonly VehicleDrivingMode Mode;
			public readonly IReadOnlyList<Maneuver> Maneuvers;
			public FeasibilityResult Feasibility;
			public float Cost;

			public DrivingPlan Plan => new DrivingPlan(Maneuvers, "candidate", Mode, Cost);

			public DrivingCandidate(VehicleDrivingMode _mode, List<Maneuver> _maneuvers)
			{
				Mode = _mode;
				Maneuvers = _maneuvers ?? new List<Maneuver>();
			}
		}

		private static VehicleDrivingMode DecideBaseMode(
			float _firstAngle,
			float _firstSegLen,
			float _flatToDest,
			float _reverseMaxSegment,
			float _reverseRange,
			float _reverseAngleDegrees)
		{
			if (_firstAngle <= c_FrontSectorAngle)
				return VehicleDrivingMode.Forward;

			if (_firstAngle >= Mathf.Min(c_RearSectorAngle, _reverseAngleDegrees * 0.85f) &&
				_firstSegLen <= _reverseMaxSegment &&
				_flatToDest <= _reverseRange)
			{
				return VehicleDrivingMode.Reverse;
			}

			if (_firstAngle > c_FrontSectorAngle && _flatToDest > _reverseMaxSegment * 0.5f)
				return VehicleDrivingMode.TurnAround;

			return VehicleDrivingMode.Forward;
		}

		private static void BuildManeuverSequence(
			VehicleDrivingMode _mode,
			FeedbackState _feedback,
			List<Maneuver> _maneuvers,
			float _turnRadius,
			DriverContext _ctx = null,
			NavigationRequest _request = default)
		{
			switch (_mode)
			{
				case VehicleDrivingMode.Reverse:
					if (_ctx != null)
					{
						var reversePath = ReversePathBuilder.Build(_ctx.Path, _ctx);
						_maneuvers.Add(new ReverseIntentManeuver(reversePath));
					}
					else
					{
						_maneuvers.Add(new ReverseManeuver());
					}
					break;

				case VehicleDrivingMode.TurnAround:
					float sign = ChooseTurnSign(_feedback.Geometry);
					_maneuvers.Add(new TurnAroundManeuver(sign));
					_maneuvers.Add(new ForwardManeuver());
					break;

				default:
					_maneuvers.Add(new ForwardManeuver());
					break;
			}
		}

		private static float ChooseTurnSign(VehicleLocalGeometry.Sample _geometry)
		{
			float sign = _geometry.PreferredTurnSign;
			if (Mathf.Abs(sign) < 0.1f)
				sign = _geometry.LeftClearance >= _geometry.RightClearance ? -1f : 1f;

			bool leftOk = _geometry.LeftClearance >= 3f;
			bool rightOk = _geometry.RightClearance >= 3f;
			if (sign < 0f && !leftOk && rightOk)
				return 1f;
			if (sign > 0f && !rightOk && leftOk)
				return -1f;

			return sign;
		}

		private void AppendArrivalManeuver(
			NavigationRequest _request,
			PathResult _path,
			FeedbackState _feedback,
			List<Maneuver> _maneuvers)
		{
			Vector3 forward = FlatDir(_feedback.Forward);
			float currentYaw = Quaternion.LookRotation(forward, Vector3.up).eulerAngles.y;

			// Try precision arrival planner first
			if (m_ArrivalPlanner != null)
			{
				float? heading = _request.HasHeading ? _request.HeadingYaw : (float?)null;
			var arrivalManeuvers = m_ArrivalPlanner.PlanArrival(
				_feedback.Position, currentYaw, _request.Destination, heading, _feedback.Geometry);
				if (arrivalManeuvers != null && arrivalManeuvers.Count > 0)
				{
					// Don't append redundant reverse if candidate is already reverse
					bool firstIsReverse = arrivalManeuvers[0] != null &&
						(arrivalManeuvers[0] is ReverseManeuver || arrivalManeuvers[0] is ReverseIntentManeuver);
					bool candidateHasReverse = _maneuvers.Count > 0 &&
						(_maneuvers[_maneuvers.Count - 1] is ReverseIntentManeuver ||
						 _maneuvers[_maneuvers.Count - 1] is ReverseManeuver);
					if (firstIsReverse && candidateHasReverse)
						arrivalManeuvers.RemoveAt(0);
					if (arrivalManeuvers.Count > 0)
					{
						_maneuvers.AddRange(arrivalManeuvers);
						return;
					}
				}
				// ArrivalPlanner returned null — fall through to old logic only for simple cases
			}

			// Old fallback — only for simple frontal arrivals. Side/rear handled by ArrivalPlanner above.
			float distToTarget = FlatDistance(_feedback.Position, _request.Destination);
			float angleToTarget = Vector3.Angle(forward, (_request.Destination - _feedback.Position).normalized);
			if (angleToTarget > 90f && distToTarget < 10f)
				return; // complex arrival — don't add Parking blindly, ArrivalPlanner should handle it

			switch (_request.FacingMode)
			{
				case ArrivalFacingMode.FaceHeading when _request.HasHeading:
					_maneuvers.Add(new ApproachWithHeadingManeuver(
						_request.Destination,
						_request.HeadingYaw.Value));
					return;

				case ArrivalFacingMode.UsePathFacing:
					Vector3 pathDir = GetPathFinalDirection(_path, _feedback.Position);
					_maneuvers.Add(new ParkingManeuver(
						Quaternion.LookRotation(pathDir, Vector3.up).eulerAngles.y));
					return;

				case ArrivalFacingMode.KeepCurrent:
					return;

				case ArrivalFacingMode.None:
				default:
					if (_request.HasHeading)
					{
						float delta = Mathf.Abs(Mathf.DeltaAngle(currentYaw, _request.HeadingYaw.Value));
						if (delta > 18f)
							_maneuvers.Add(new ParkingManeuver(_request.HeadingYaw.Value));
					}
					return;
			}
		}

		private static Vector3 GetPathFinalDirection(PathResult _path, Vector3 _position)
		{
			if (_path.Corners == null || _path.Corners.Length < 2)
				return Vector3.forward;
			Vector3 last = _path.Corners[_path.Corners.Length - 1];
			Vector3 prev = _path.Corners[_path.Corners.Length - 2];
			Vector3 dir = last - prev;
			dir.y = 0f;
			return dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;
		}

		private static Vector3 FlatDir(Vector3 _v)
		{
			_v.y = 0f;
			if (_v.sqrMagnitude < 0.0001f)
				return Vector3.forward;
			return _v.normalized;
		}

		private static float FlatDistance(Vector3 _a, Vector3 _b)
		{
			_a.y = 0f;
			_b.y = 0f;
			return Vector3.Distance(_a, _b);
		}
	}
}
