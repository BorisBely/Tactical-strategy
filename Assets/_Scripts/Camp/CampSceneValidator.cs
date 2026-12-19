using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[DefaultExecutionOrder(-350)]
[DisallowMultipleComponent]
public sealed class CampSceneValidator : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private bool m_ValidateNavMesh = true;
	#endregion

	#region Unity Lifecycle
	private void Start()
	{
		Validate();
	}
	#endregion

	#region Public Methods
	public void Validate()
	{
		RequirePresent<MissionPrepSquadSpawner>("MissionPrepSquadSpawner is required in BaseCamp.");
		RequirePresent<MissionPrepScreenBindings>("MissionPrepScreenBindings is required in BaseCamp.");
		RequirePresent<MissionPrepScreenController>("MissionPrepScreenController is required in BaseCamp.");
		RequirePresent<MissionPrepLoadoutCoordinator>("MissionPrepLoadoutCoordinator is required in BaseCamp.");
		RequirePresent<MissionPrepEquipmentPanelView>("MissionPrepEquipmentPanelView is required in BaseCamp.");
		RequirePresent<InventoryScreenBindings>("InventoryScreenBindings is required in BaseCamp.");
		RequirePresent<RtsUnitSelectionManager>("RtsUnitSelectionManager is required in BaseCamp.");
		RequirePresent<RtsSceneFlyCameraController>("RtsSceneFlyCameraController is required in BaseCamp.");
		RequirePresent<CampCinematicCameraController>("CampCinematicCameraController is required in BaseCamp.");
		RequirePresent<CampCameraDirector>("CampCameraDirector is required in BaseCamp.");
		RequirePresent<CampLegacyUiAdapter>("CampLegacyUiAdapter is required in BaseCamp.");
		RequirePresent<CampMissionPrepProfileBridge>("CampMissionPrepProfileBridge is required in BaseCamp.");
		RequirePresent<CampProfileCaptureService>("CampProfileCaptureService is required in BaseCamp.");
		RequirePresent<CampUnitLoadoutService>("CampUnitLoadoutService is required in BaseCamp.");
		RequirePresent<CampRosterService>("CampRosterService is required in BaseCamp.");
		RequirePresent<GameProfileService>("GameProfileService is required in BaseCamp.");
		RequirePresent<CampSaveIndicatorController>("CampSaveIndicatorController is required in BaseCamp.");
		RequirePresent<CampRecoveryPanelController>("CampRecoveryPanelController is required in BaseCamp.");
		RequirePresent<CampSquadStagingService>("CampSquadStagingService is required in BaseCamp.");
		RequirePresent<CampSquadPreviewBridge>("CampSquadPreviewBridge is required in BaseCamp.");

		RequireAbsent<CampRosterSpawner>("CampRosterSpawner must not exist in BaseCamp.");
		RequireAbsent<CampPresetScreenController>("CampPresetScreenController must not exist in BaseCamp.");
		RequireAbsent<CampInventoryPanelController>("CampInventoryPanelController must not exist in BaseCamp.");
		RequireAbsent<CampInventoryEditService>("CampInventoryEditService must not exist in BaseCamp.");
		RequireAbsent<CampTemplateEditService>("CampTemplateEditService must not exist in BaseCamp.");
		RequireAbsent<CampWindowCoordinator>("CampWindowCoordinator must not exist in BaseCamp.");
		RequireAbsent<UnitSceneSpawner>("UnitSceneSpawner must not exist in BaseCamp.");
		RequireAbsent<ShootingRangeManager>("ShootingRangeManager must not exist in BaseCamp.");
		RequireAbsent<ShootingRangeUiController>("ShootingRangeUiController must not exist in BaseCamp.");
		RequireAbsent<ShootingRangeTargetRegistry>("ShootingRangeTargetRegistry must not exist in BaseCamp.");
		RequireAbsent<EnemyUnitSetup>("EnemyUnitSetup must not exist in BaseCamp.");

		RequireSingle<RtsUnitSelectionManager>("RtsUnitSelectionManager");
		RequireSingle<MissionPrepSquadSpawner>("MissionPrepSquadSpawner");
		RequireSingle<MissionPrepScreenBindings>("MissionPrepScreenBindings");
		RequireSingle<CampMissionPrepProfileBridge>("CampMissionPrepProfileBridge");
		RequireSingle<CampLegacyUiAdapter>("CampLegacyUiAdapter");
		RequireSingle<CampCameraDirector>("CampCameraDirector");
		RequireSingle<CampSquadStagingService>("CampSquadStagingService");
		RequireSingle<CampSquadPreviewBridge>("CampSquadPreviewBridge");

		ValidateCounts();
		ValidateGeometry();
		if (m_ValidateNavMesh)
			ValidateNavMesh();
	}
	#endregion

	#region Validation
	private void ValidateCounts()
	{
		CampUnitSpawnMarker[] unitMarkers = FindObjectsByType<CampUnitSpawnMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		if (unitMarkers.Length != 24)
			Debug.LogError($"{nameof(CampSceneValidator)}: expected 24 unit spawn markers, found {unitMarkers.Length}.", this);

		CampVehicleSpawnMarker[] vehicleMarkers = FindObjectsByType<CampVehicleSpawnMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		if (vehicleMarkers.Length != CampSquadLayoutSolver.MaxParkingSlots)
			Debug.LogError($"{nameof(CampSceneValidator)}: expected {CampSquadLayoutSolver.MaxParkingSlots} vehicle parking markers, found {vehicleMarkers.Length}.", this);

		CampHomeMarker[] homeMarkers = FindObjectsByType<CampHomeMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		if (homeMarkers.Length != CampHomeDistributor.MarkerCount)
			Debug.LogError($"{nameof(CampSceneValidator)}: expected {CampHomeDistributor.MarkerCount} home markers, found {homeMarkers.Length}.", this);

		var groupCounts = new int[CampHomeDistributor.GroupCount];
		var usedHomeIndices = new HashSet<int>();
		for (int i = 0; i < homeMarkers.Length; i++)
		{
			CampHomeMarker marker = homeMarkers[i];
			if (marker == null)
				continue;

			if (marker.GroupIndex >= 0 && marker.GroupIndex < groupCounts.Length)
				groupCounts[marker.GroupIndex]++;
			else
				Debug.LogError($"{nameof(CampSceneValidator)}: home marker '{marker.name}' has invalid group {marker.GroupIndex}.", marker);

			if (!usedHomeIndices.Add(marker.Index))
				Debug.LogError($"{nameof(CampSceneValidator)}: duplicate home marker index {marker.Index}.", marker);
		}

		for (int group = 0; group < groupCounts.Length; group++)
		{
			int expected = CampHomeDistributor.GroupCapacity(group);
			if (groupCounts[group] != expected)
				Debug.LogError($"{nameof(CampSceneValidator)}: home group {group} has {groupCounts[group]} markers, expected {expected}.", this);
		}

		CampSquadPadMarker[] pads = FindObjectsByType<CampSquadPadMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		if (pads.Length != CampSquadLayoutSolver.PadCount)
			Debug.LogError($"{nameof(CampSceneValidator)}: expected {CampSquadLayoutSolver.PadCount} squad pads, found {pads.Length}.", this);
	}

	private void ValidateGeometry()
	{
		CampSquadPadMarker[] pads = FindObjectsByType<CampSquadPadMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		var seenPads = new HashSet<int>();
		for (int i = 0; i < pads.Length; i++)
		{
			CampSquadPadMarker pad = pads[i];
			if (pad == null)
				continue;

			int padIndex = pad.PadIndex;
			if (padIndex < 0 || padIndex >= CampSquadLayoutSolver.PadCount)
			{
				Debug.LogError($"{nameof(CampSceneValidator)}: squad pad '{pad.name}' has invalid index {padIndex}.", pad);
				continue;
			}

			if (!seenPads.Add(padIndex))
				Debug.LogError($"{nameof(CampSceneValidator)}: duplicate squad pad index {padIndex}.", pad);

			Vector3 expectedCenter = CampSquadLayoutSolver.ResolvePadCenter(padIndex);
			if (Vector3.Distance(pad.transform.position, expectedCenter) > 0.05f)
			{
				Debug.LogError(
					$"{nameof(CampSceneValidator)}: pad {padIndex} center {pad.transform.position} does not match layout {expectedCenter}.",
					pad);
			}

			Vector3 front = pad.ResolveFrontDirection();
			if (Vector3.Dot(front, CampSquadLayoutSolver.PadFront) < 0.999f)
				Debug.LogError($"{nameof(CampSceneValidator)}: pad {padIndex} has inconsistent front direction {front}.", pad);

			if (pad.UnitSlotCount != CampSquadLayoutSolver.UnitSlotsPerPad)
				Debug.LogError($"{nameof(CampSceneValidator)}: pad {padIndex} has {pad.UnitSlotCount} unit slots, expected {CampSquadLayoutSolver.UnitSlotsPerPad}.", pad);

			for (int slot = 0; slot < pad.UnitSlotCount; slot++)
			{
				if (!pad.TryGetUnitSlot(slot, out Transform slotTransform) || slotTransform == null)
				{
					Debug.LogError($"{nameof(CampSceneValidator)}: pad {padIndex} unit slot {slot} is missing.", pad);
					continue;
				}

				Vector3 expectedSlot = CampSquadLayoutSolver.ResolveUnitSlotPosition(
					padIndex,
					slot,
					CampSquadLayoutSolver.UnitSlotsPerPad);
				if (Vector3.Distance(slotTransform.position, expectedSlot) > 0.05f)
				{
					Debug.LogError(
						$"{nameof(CampSceneValidator)}: pad {padIndex} slot {slot} is at {slotTransform.position}, expected {expectedSlot}.",
						slotTransform);
				}
			}

			if (pad.VehicleSlot == null)
			{
				Debug.LogError($"{nameof(CampSceneValidator)}: pad {padIndex} has no vehicle slot.", pad);
			}
			else
			{
				Vector3 expectedVehicle = CampSquadLayoutSolver.ResolveVehicleSlotPosition(padIndex);
				if (Vector3.Distance(pad.VehicleSlot.position, expectedVehicle) > 0.05f)
				{
					Debug.LogError(
						$"{nameof(CampSceneValidator)}: pad {padIndex} vehicle slot is at {pad.VehicleSlot.position}, expected {expectedVehicle}.",
						pad.VehicleSlot);
				}

				float expectedYaw = CampSquadLayoutSolver.ResolveVehicleSlotRotation(padIndex).eulerAngles.y;
				if (Mathf.Abs(Mathf.DeltaAngle(pad.VehicleSlot.eulerAngles.y, expectedYaw)) > 0.5f)
				{
					Debug.LogError(
						$"{nameof(CampSceneValidator)}: pad {padIndex} vehicle slot yaw {pad.VehicleSlot.eulerAngles.y} differs from {expectedYaw}.",
						pad.VehicleSlot);
				}
			}
		}

		for (int padIndex = 0; padIndex < CampSquadLayoutSolver.PadCount; padIndex++)
		{
			if (!seenPads.Contains(padIndex))
				Debug.LogError($"{nameof(CampSceneValidator)}: squad pad {padIndex} is missing.", this);
		}
	}

	private void ValidateNavMesh()
	{
		if (!HasNavMesh())
			return;

		CampUnitSpawnMarker[] unitSpawnMarkers = FindObjectsByType<CampUnitSpawnMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		Vector3 start = Vector3.zero;
		if (unitSpawnMarkers.Length > 0 && unitSpawnMarkers[0] != null
		    && NavMesh.SamplePosition(unitSpawnMarkers[0].transform.position, out NavMeshHit startHit, 2f, NavMesh.AllAreas))
		{
			start = startHit.position;
		}

		var path = new NavMeshPath();
		for (int i = 0; i < unitSpawnMarkers.Length; i++)
			RequireOnNavMesh(start, unitSpawnMarkers[i] != null ? unitSpawnMarkers[i].transform.position : Vector3.zero, "unit spawn marker", path);

		CampVehicleSpawnMarker[] vehicleMarkers = FindObjectsByType<CampVehicleSpawnMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		for (int i = 0; i < vehicleMarkers.Length; i++)
			RequireOnNavMesh(start, vehicleMarkers[i] != null ? vehicleMarkers[i].transform.position : Vector3.zero, "parking marker", path);

		CampHomeMarker[] homeMarkers = FindObjectsByType<CampHomeMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		for (int i = 0; i < homeMarkers.Length; i++)
			RequireOnNavMesh(start, homeMarkers[i] != null ? homeMarkers[i].transform.position : Vector3.zero, "home marker", path);

		CampSquadPadMarker[] pads = FindObjectsByType<CampSquadPadMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		for (int i = 0; i < pads.Length; i++)
		{
			CampSquadPadMarker pad = pads[i];
			if (pad == null)
				continue;

			for (int slot = 0; slot < pad.UnitSlotCount; slot++)
			{
				if (pad.TryGetUnitSlot(slot, out Transform slotTransform) && slotTransform != null)
					RequireOnNavMesh(start, slotTransform.position, $"pad {pad.PadIndex} unit slot {slot}", path);
			}

			if (pad.VehicleSlot != null)
				RequireOnNavMesh(start, pad.VehicleSlot.position, $"pad {pad.PadIndex} vehicle slot", path);
		}
	}

	private static bool HasNavMesh()
	{
		NavMeshTriangulation triangulation = NavMesh.CalculateTriangulation();
		return triangulation.vertices != null && triangulation.vertices.Length > 0;
	}

	private void RequireOnNavMesh(Vector3 _start, Vector3 _position, string _label, NavMeshPath _path)
	{
		if (!NavMesh.SamplePosition(_position, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)
		    || Vector3.Distance(hit.position, _position) > 0.75f)
		{
			Debug.LogError($"{nameof(CampSceneValidator)}: {_label} at {_position} is not on NavMesh.", this);
			return;
		}

		if (_path == null
		    || !NavMesh.CalculatePath(_start, hit.position, NavMesh.AllAreas, _path)
		    || _path.status != NavMeshPathStatus.PathComplete)
		{
			Debug.LogError($"{nameof(CampSceneValidator)}: {_label} at {_position} is not reachable from {_start} on NavMesh.", this);
		}
	}
	#endregion

	#region Private Methods
	private void RequirePresent<T>(string _message) where T : Component
	{
		T existing = FindAnyObjectByType<T>(FindObjectsInactive.Include);
		if (existing == null)
			Debug.LogError($"{nameof(CampSceneValidator)}: {_message}", this);
	}

	private void RequireAbsent<T>(string _message) where T : Component
	{
		T existing = FindAnyObjectByType<T>(FindObjectsInactive.Include);
		if (existing != null)
			Debug.LogError($"{nameof(CampSceneValidator)}: {_message}", existing);
	}

	private void RequireSingle<T>(string _label) where T : Component
	{
		T[] found = FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		if (found.Length != 1)
			Debug.LogError($"{nameof(CampSceneValidator)}: expected exactly one {_label}, found {found.Length}.", this);
	}
	#endregion
}
