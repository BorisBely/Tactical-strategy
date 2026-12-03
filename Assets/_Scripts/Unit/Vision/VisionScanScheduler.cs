using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Global vision scan budget (ARCH.2.10.8 evolution of G8 detail scheduler).
/// Immediate/Critical bypasses the cap. Non-immediate Detail is two-phase:
/// Request in Update, Flush in LateUpdate by frequency band + score.
/// Overflow defers work — it must not apply an empty vision frame.
/// </summary>
public static class VisionScanScheduler
{
	#region Nested
	private struct PendingRequest
	{
		public int ObserverId;
		public float Score;
		public VisionFrequencyBand Band;
	}
	#endregion

	#region Constants
	public const int DefaultCombatDetailSlots = 6;
	public const int DefaultNormalDetailSlots = 2;
	public const int DefaultFarDetailSlots = 0;
	#endregion

	#region Private Fields
	private static int s_Frame = -1;
	private static int s_Used;
	private static int s_SlotLimit = VisionLodMath.DefaultDetailSlotsPerFrame;
	private static int s_CombatSlotLimit = DefaultCombatDetailSlots;
	private static int s_NormalSlotLimit = DefaultNormalDetailSlots;
	private static int s_FarSlotLimit = DefaultFarDetailSlots;
	private static readonly List<PendingRequest> s_Requests = new List<PendingRequest>(64);
	private static readonly HashSet<int> s_Granted = new HashSet<int>();
	private static readonly Dictionary<int, VisionFrequencyBand> s_GrantedBands =
		new Dictionary<int, VisionFrequencyBand>(64);
	private static bool s_Flushed;
	private static bool s_UseTestFrame;
	private static int s_TestFrame;
	#endregion

	#region Public Properties
	public static int DetailSlotsPerFrame
	{
		get => s_SlotLimit;
		set => s_SlotLimit = Mathf.Max(1, value);
	}

	public static int CombatDetailSlotsPerFrame
	{
		get => s_CombatSlotLimit;
		set => s_CombatSlotLimit = Mathf.Max(0, value);
	}

	public static int NormalDetailSlotsPerFrame
	{
		get => s_NormalSlotLimit;
		set => s_NormalSlotLimit = Mathf.Max(0, value);
	}

	public static int FarDetailSlotsPerFrame
	{
		get => s_FarSlotLimit;
		set => s_FarSlotLimit = Mathf.Max(0, value);
	}

	public static int UsedThisFrame => s_Used;
	#endregion

	#region Public Methods
	public static bool TryAcquireDetailSlot(bool _forceImmediate)
	{
		if (_forceImmediate)
		{
			PerfDiagWork.VisionSchedulerEmergency++;
			return true;
		}

		EnsureFrame();
		if (s_Used >= s_SlotLimit)
			return false;

		s_Used++;
		PerfDiagWork.VisionSchedulerExecuted++;
		return true;
	}

	public static void RequestDetailSlot(int _observerId, float _score)
	{
		RequestDetailSlot(_observerId, _score, VisionFrequencyBand.Combat);
	}

	public static void RequestDetailSlot(int _observerId, float _score, VisionFrequencyBand _band)
	{
		EnsureFrame();
		if (s_Flushed)
			return;

		var request = new PendingRequest
		{
			ObserverId = _observerId,
			Score = _score,
			Band = _band
		};
		bool merged = RuntimeKeyedMerger.TryMergeOrAdd(
			s_Requests,
			_existing => _existing.ObserverId,
			request,
			MergePendingRequest);
		if (!merged)
			PerfDiagWork.VisionSchedulerRegistered++;
	}

	public static void FlushPendingDetailIfNeeded()
	{
		EnsureFrame();
		if (s_Flushed)
			return;

		s_Flushed = true;
		s_Requests.Sort(CompareRequests);
		int combatUsed = 0;
		int normalUsed = 0;
		int farUsed = 0;

		for (int pass = 3; pass >= 0; pass--)
		{
			VisionFrequencyBand band = (VisionFrequencyBand)pass;
			for (int i = 0; i < s_Requests.Count; i++)
			{
				PendingRequest request = s_Requests[i];
				if (request.Band != band || s_Granted.Contains(request.ObserverId))
					continue;
				if (s_Used >= s_SlotLimit)
				{
					NoteSkipped(request.Band);
					continue;
				}

				int bandCap = BandCap(request.Band);
				int bandUsed = BandUsed(request.Band, combatUsed, normalUsed, farUsed);
				if (bandUsed >= bandCap)
				{
					NoteSkipped(request.Band);
					continue;
				}

				s_Granted.Add(request.ObserverId);
				s_GrantedBands[request.ObserverId] = request.Band;
				s_Used++;
				PerfDiagWork.VisionSchedulerExecuted++;
				switch (request.Band)
				{
					case VisionFrequencyBand.Far:
						farUsed++;
						break;
					case VisionFrequencyBand.Normal:
						normalUsed++;
						break;
					default:
						combatUsed++;
						break;
				}
			}
		}

		s_Requests.Clear();
	}

	public static bool WasGranted(int _observerId)
	{
		return s_Granted.Contains(_observerId);
	}

	public static bool TryGetGrantedBand(int _observerId, out VisionFrequencyBand _band)
	{
		return s_GrantedBands.TryGetValue(_observerId, out _band);
	}

	public static void BeginFrameForTests(int _frame)
	{
		s_UseTestFrame = true;
		s_TestFrame = _frame;
		s_Frame = _frame;
		s_Used = 0;
		s_Requests.Clear();
		s_Granted.Clear();
		s_GrantedBands.Clear();
		s_Flushed = false;
	}

	public static void ResetForTests()
	{
		s_Frame = -1;
		s_Used = 0;
		s_SlotLimit = VisionLodMath.DefaultDetailSlotsPerFrame;
		s_CombatSlotLimit = DefaultCombatDetailSlots;
		s_NormalSlotLimit = DefaultNormalDetailSlots;
		s_FarSlotLimit = DefaultFarDetailSlots;
		s_Requests.Clear();
		s_Granted.Clear();
		s_GrantedBands.Clear();
		s_Flushed = false;
		s_UseTestFrame = false;
		s_TestFrame = -1;
	}
	#endregion

	#region Private Methods
	private static PendingRequest MergePendingRequest(PendingRequest _existing, PendingRequest _incoming)
	{
		if (_incoming.Score > _existing.Score)
			_existing.Score = _incoming.Score;
		if (_incoming.Band > _existing.Band)
			_existing.Band = _incoming.Band;
		return _existing;
	}

	private static int CurrentFrame => s_UseTestFrame ? s_TestFrame : Time.frameCount;

	private static void EnsureFrame()
	{
		int frame = CurrentFrame;
		if (s_Frame == frame)
			return;

		s_Frame = frame;
		s_Used = 0;
		s_Requests.Clear();
		s_Granted.Clear();
		s_GrantedBands.Clear();
		s_Flushed = false;
	}

	private static void NoteSkipped(VisionFrequencyBand _band)
	{
		PerfDiagWork.VisionSchedulerSkipped++;
		if (_band == VisionFrequencyBand.Normal)
			PerfDiagWork.VisionSchedulerSkippedNormal++;
		else if (_band == VisionFrequencyBand.Combat || _band == VisionFrequencyBand.Critical)
			PerfDiagWork.VisionSchedulerSkippedCombat++;
	}

	private static int BandCap(VisionFrequencyBand _band)
	{
		switch (_band)
		{
			case VisionFrequencyBand.Far:
				return s_FarSlotLimit;
			case VisionFrequencyBand.Normal:
				return s_NormalSlotLimit;
			default:
				return s_CombatSlotLimit;
		}
	}

	private static int BandUsed(
		VisionFrequencyBand _band,
		int _combatUsed,
		int _normalUsed,
		int _farUsed)
	{
		switch (_band)
		{
			case VisionFrequencyBand.Far:
				return _farUsed;
			case VisionFrequencyBand.Normal:
				return _normalUsed;
			default:
				return _combatUsed;
		}
	}

	private static int CompareRequests(PendingRequest _a, PendingRequest _b)
	{
		int bandCmp = _b.Band.CompareTo(_a.Band);
		if (bandCmp != 0)
			return bandCmp;
		int cmp = _b.Score.CompareTo(_a.Score);
		if (cmp != 0)
			return cmp;
		return _a.ObserverId.CompareTo(_b.ObserverId);
	}
	#endregion
}
