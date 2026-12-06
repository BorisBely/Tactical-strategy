using UnityEngine;

[DisallowMultipleComponent]
[DefaultExecutionOrder(-200)]
public sealed class SquadSystem : MonoBehaviour
{
	private static SquadSystem s_Instance;

	[SerializeField] private SquadRulesConfig m_Rules;

	public static SquadSystem Instance => s_Instance;

	public SquadRulesConfig Rules { get; private set; }
	public SquadRepository Repository { get; private set; }
	public SquadValidationService Validation { get; private set; }
	public SquadCommandService Commands { get; private set; }
	public SquadSelectionService Selection { get; private set; }

	private void Awake()
	{
		if (s_Instance != null && s_Instance != this)
		{
			Destroy(this);
			return;
		}

		s_Instance = this;
		Rules = m_Rules != null ? m_Rules : SquadRulesConfig.Default;
		Repository = new SquadRepository();
		Validation = new SquadValidationService(Rules);
		Commands = new SquadCommandService(Repository, Rules, Validation, new EditabilityProvider());
		Selection = new SquadSelectionService(
			Repository,
			Rules,
			new RtsSquadSelectionAdapter(RtsUnitSelectionManager.Instance),
			new AvailabilityProvider());

		SquadCombatOverlayController.EnsureExists();
	}

	private void OnDestroy()
	{
		if (s_Instance != this)
			return;

		Selection?.Dispose();
		Selection = null;
		s_Instance = null;
	}

	public static SquadSystem EnsureExists()
	{
		if (s_Instance != null)
			return s_Instance;

		SquadSystem existing = FindAnyObjectByType<SquadSystem>(FindObjectsInactive.Include);
		if (existing != null)
			return existing;

		GameObject gameObject = new GameObject(nameof(SquadSystem));
		return gameObject.AddComponent<SquadSystem>();
	}

	public UnitId EnsureUnitId(RtsUnitMember _unit)
	{
		return _unit != null
			? UnitPersistentId.EnsureFor(_unit.gameObject)
			: UnitId.Empty;
	}

	private sealed class AvailabilityProvider : ISquadUnitAvailabilityProvider
	{
		public bool IsAvailable(UnitId _unitId)
		{
			if (!UnitPersistentId.TryResolve(_unitId, out GameObject gameObject) || gameObject == null)
				return false;

			RtsUnitMember unit = gameObject.GetComponentInChildren<RtsUnitMember>(true);
			return unit != null && UnitFallenStateUtility.IsRtsControllable(unit);
		}
	}

	private sealed class EditabilityProvider : ISquadUnitEditabilityProvider
	{
		public SquadUnitEditability GetEditability(UnitId _unitId)
		{
			if (!UnitPersistentId.TryResolve(_unitId, out GameObject gameObject) || gameObject == null)
				return SquadUnitEditability.Editable;

			RtsUnitMember unit = gameObject.GetComponentInChildren<RtsUnitMember>(true);
			if (unit == null)
				return SquadUnitEditability.Editable;

			return UnitVehicleMountState.IsUnitMounted(unit)
				? SquadUnitEditability.InVehicle
				: SquadUnitEditability.Editable;
		}
	}
}
