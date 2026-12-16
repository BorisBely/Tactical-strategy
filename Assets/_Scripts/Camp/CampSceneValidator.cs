using UnityEngine;

[DefaultExecutionOrder(-350)]
[DisallowMultipleComponent]
public sealed class CampSceneValidator : MonoBehaviour
{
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
		RequirePresent<CampLegacyUiAdapter>("CampLegacyUiAdapter is required in BaseCamp.");
		RequirePresent<CampMissionPrepProfileBridge>("CampMissionPrepProfileBridge is required in BaseCamp.");
		RequirePresent<CampProfileCaptureService>("CampProfileCaptureService is required in BaseCamp.");
		RequirePresent<CampUnitLoadoutService>("CampUnitLoadoutService is required in BaseCamp.");
		RequirePresent<CampRosterService>("CampRosterService is required in BaseCamp.");
		RequirePresent<GameProfileService>("GameProfileService is required in BaseCamp.");
		RequirePresent<CampSaveIndicatorController>("CampSaveIndicatorController is required in BaseCamp.");
		RequirePresent<CampRecoveryPanelController>("CampRecoveryPanelController is required in BaseCamp.");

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

		CampUnitSpawnMarker[] unitMarkers = FindObjectsByType<CampUnitSpawnMarker>(FindObjectsInactive.Include);
		if (unitMarkers.Length != 24)
			Debug.LogError($"{nameof(CampSceneValidator)}: expected 24 unit spawn markers, found {unitMarkers.Length}.", this);
		CampVehicleSpawnMarker[] vehicleMarkers = FindObjectsByType<CampVehicleSpawnMarker>(FindObjectsInactive.Include);
		if (vehicleMarkers.Length != 3)
			Debug.LogError($"{nameof(CampSceneValidator)}: expected 3 vehicle spawn markers, found {vehicleMarkers.Length}.", this);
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
		T[] found = FindObjectsByType<T>(FindObjectsInactive.Include);
		if (found.Length != 1)
			Debug.LogError($"{nameof(CampSceneValidator)}: expected exactly one {_label}, found {found.Length}.", this);
	}
	#endregion
}
