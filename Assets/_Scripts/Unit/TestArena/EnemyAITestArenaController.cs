using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Тестовая сцена для AI противника: спавн, лодаут, прямой редактор инвентаря, машины, неуязвимая цель.
/// Работает только в тестовой сцене; в игровых сценах компонента нет.
/// </summary>
[DisallowMultipleComponent]
public sealed class EnemyAITestArenaController : MonoBehaviour
{
	[Header("Prefabs")]
	[SerializeField] private GameObject m_UnitPrefab;
	[SerializeField] private GameObject m_VehiclePrefab;

	[Header("Spawn Points")]
	[SerializeField] private Transform m_PlayerSpawnPoint;
	[SerializeField] private Transform m_EnemySpawnPoint;
	[SerializeField] private Transform m_PlayerVehicleSpawn;
	[SerializeField] private Transform m_EnemyVehicleSpawn;

	[Header("Enemy Loadout")]
	[SerializeField] private CombatTestArenaWeaponKit[] m_EnemyKits = new CombatTestArenaWeaponKit[0];
	[SerializeField] private ItemDefinition m_Ifak;
	[SerializeField] private ItemDefinition m_Backpack;
	[SerializeField] private ItemDefinition m_FragGrenade;
	[SerializeField] private ItemDefinition m_SmokeGrenade;
	[SerializeField] private ItemDefinition m_FlashGrenade;
	[SerializeField] private ItemDefinition m_RpgLauncher;
	[SerializeField] private ItemDefinition m_RpgRocket;
	[SerializeField] private ItemDefinition m_DisposableLauncher;

	[Header("Palette")]
	[SerializeField] private ItemDefinition[] m_InventoryPalette = new ItemDefinition[0];

	private readonly List<GameObject> m_PlayerUnits = new List<GameObject>(8);
	private readonly List<GameObject> m_Enemies = new List<GameObject>(16);
	private readonly List<GameObject> m_Vehicles = new List<GameObject>(8);

	private int m_SelectedKitIndex;
	private int m_SelectedEnemyIndex = -1;
	private int m_FragCount;
	private int m_SmokeCount;
	private int m_FlashCount;
	private bool m_UseRpg;
	private bool m_RpgLoaded = true;
	private int m_RpgRocketCount;
	private bool m_TargetInvulnerable = true;
	private bool m_TargetArmed;
	private bool m_SpawnOnClick;
	private Vector2 m_Scroll;
	private Vector2 m_InventoryScroll;
	private bool m_ShowDiagnostics;
	private string m_LastMessage = string.Empty;

	private static bool s_PanelVisible;
	private static Rect s_PanelGuiRect;

	public static bool IsPointerOverPanelArea()
	{
		if (!s_PanelVisible || Mouse.current == null)
			return false;
		Vector2 mouse = Mouse.current.position.ReadValue();
		return s_PanelGuiRect.Contains(new Vector2(mouse.x, Screen.height - mouse.y));
	}

	private void Start()
	{
		SpawnPlayerTarget();
		SpawnEnemy();
	}

	private void Update()
	{
		if (!m_SpawnOnClick || Mouse.current == null)
			return;
		Camera camera = Camera.main;
		if (camera == null)
			return;
		if (!Mouse.current.leftButton.wasReleasedThisFrame || IsPointerOverPanelArea())
			return;
		if (Physics.Raycast(camera.ScreenPointToRay(Mouse.current.position.ReadValue()),
			    out RaycastHit hit, 2000f))
		{
			SpawnEnemyAt(hit.point);
			m_SpawnOnClick = false;
		}
	}

	private void OnGUI()
	{
		s_PanelVisible = true;
		s_PanelGuiRect = new Rect(10f, 10f, 540f, Screen.height - 20f);
		GUI.Box(s_PanelGuiRect, "Enemy AI Test Arena");
		GUILayout.BeginArea(new Rect(s_PanelGuiRect.x + 8f, s_PanelGuiRect.y + 22f,
			s_PanelGuiRect.width - 16f, s_PanelGuiRect.height - 30f));
		m_Scroll = GUILayout.BeginScrollView(m_Scroll);

		GUILayout.Label("Цель игрока");
		if (GUILayout.Button("Спавн неуязвимой цели"))
			SpawnPlayerTarget();
		if (GUILayout.Button("Удалить цели игрока"))
			ClearPlayerUnits();
		m_TargetInvulnerable = GUILayout.Toggle(m_TargetInvulnerable, "Неуязвимость цели");
		m_TargetArmed = GUILayout.Toggle(m_TargetArmed, "Цель с оружием");

		GUILayout.Space(6f);
		GUILayout.Label("Противник");
		GUILayout.BeginHorizontal();
		if (GUILayout.Button("Спавн врага"))
			SpawnEnemy();
		if (GUILayout.Button("Удалить последнего"))
			RemoveLastEnemy();
		if (GUILayout.Button("Удалить всех"))
			ClearEnemies();
		GUILayout.EndHorizontal();
		m_SpawnOnClick = GUILayout.Toggle(m_SpawnOnClick, "Спавн кликом по земле");

		GUILayout.Space(6f);
		GUILayout.Label("Лодаут врага");
		if (m_EnemyKits != null && m_EnemyKits.Length > 0)
		{
			string[] names = new string[m_EnemyKits.Length];
			for (int i = 0; i < m_EnemyKits.Length; i++)
				names[i] = m_EnemyKits[i] != null && !string.IsNullOrEmpty(m_EnemyKits[i].DisplayName)
					? m_EnemyKits[i].DisplayName
					: "Kit " + i;
			m_SelectedKitIndex = GUILayout.Toolbar(m_SelectedKitIndex, names);
		}

		m_FragCount = Mathf.Max(0, ParseIntField("Осколочных", m_FragCount));
		m_SmokeCount = Mathf.Max(0, ParseIntField("Дымовых", m_SmokeCount));
		m_FlashCount = Mathf.Max(0, ParseIntField("Светошумовых", m_FlashCount));
		m_UseRpg = GUILayout.Toggle(m_UseRpg, "РПГ-7");
		if (m_UseRpg)
		{
			m_RpgLoaded = GUILayout.Toggle(m_RpgLoaded, "Заряжен");
			m_RpgRocketCount = Mathf.Max(0, ParseIntField("Ракет в сумке", m_RpgRocketCount));
		}

		GUILayout.Space(6f);
		GUILayout.Label("Враги");
		for (int i = 0; i < m_Enemies.Count; i++)
		{
			GameObject enemy = m_Enemies[i];
			if (enemy == null)
				continue;
			if (GUILayout.Button((i == m_SelectedEnemyIndex ? "> " : "") + enemy.name))
				m_SelectedEnemyIndex = i;
		}

		if (m_SelectedEnemyIndex >= 0 && m_SelectedEnemyIndex < m_Enemies.Count)
			DrawInventoryEditor(m_Enemies[m_SelectedEnemyIndex]);

		GUILayout.Space(6f);
		GUILayout.Label("Машины");
		GUILayout.BeginHorizontal();
		if (GUILayout.Button("Машина игрока"))
			SpawnVehicle(UnitTeamId.Player, m_PlayerVehicleSpawn);
		if (GUILayout.Button("Машина противника"))
			SpawnVehicle(UnitTeamId.Enemy, m_EnemyVehicleSpawn);
		if (GUILayout.Button("Удалить машины"))
			ClearVehicles();
		GUILayout.EndHorizontal();

		GUILayout.Space(6f);
		m_ShowDiagnostics = GUILayout.Toggle(m_ShowDiagnostics, "Диагностика AI");
		if (m_ShowDiagnostics && m_SelectedEnemyIndex >= 0 &&
		    m_SelectedEnemyIndex < m_Enemies.Count &&
		    m_Enemies[m_SelectedEnemyIndex] != null)
			DrawDiagnostics(m_Enemies[m_SelectedEnemyIndex]);

		if (!string.IsNullOrEmpty(m_LastMessage))
			GUILayout.Label(m_LastMessage);

		GUILayout.EndScrollView();
		GUILayout.EndArea();
	}

	private void OnDisable()
	{
		s_PanelVisible = false;
	}

	private int ParseIntField(string _label, int _value)
	{
		GUILayout.BeginHorizontal();
		GUILayout.Label(_label, GUILayout.Width(130f));
		string text = GUILayout.TextField(_value.ToString(), GUILayout.Width(60f));
		GUILayout.EndHorizontal();
		return int.TryParse(text, out int parsed) ? parsed : _value;
	}

	private void SpawnPlayerTarget()
	{
		if (m_UnitPrefab == null)
			return;
		CharacterInventory existing = null;
		for (int i = 0; i < m_PlayerUnits.Count; i++)
		{
			if (m_PlayerUnits[i] != null)
				existing = m_PlayerUnits[i].GetComponent<CharacterInventory>();
			if (existing != null)
				break;
		}

		Vector3 position = m_PlayerSpawnPoint != null ? m_PlayerSpawnPoint.position : transform.position;
		GameObject unit = Instantiate(m_UnitPrefab, position, Quaternion.identity);
		unit.name = "PlayerTarget_Invulnerable";
		UnitFactionConfigurator configurator = unit.GetComponent<UnitFactionConfigurator>();
		if (configurator == null)
			configurator = unit.AddComponent<UnitFactionConfigurator>();
		var loadout = new UnitSpawnLoadout(
			m_TargetArmed && m_EnemyKits != null && m_EnemyKits.Length > 0
				? m_EnemyKits[Mathf.Clamp(m_SelectedKitIndex, 0, m_EnemyKits.Length - 1)].Weapon
				: null,
			null,
			m_Backpack,
			System.Array.Empty<ItemDefinition>(),
			System.Array.Empty<ItemDefinition>(),
			null);
		configurator.Configure(UnitFactionConfigurator.CreatePlayerConfig(loadout, false, "PlayerTarget"));
		configurator.ApplyConfiguration();
		configurator.ActivateSpawnedControl();

		DamageableTarget damageable = unit.GetComponent<DamageableTarget>();
		if (damageable != null)
			damageable.SetInvulnerable(m_TargetInvulnerable);
		m_PlayerUnits.Add(unit);
		m_LastMessage = "Цель игрока заспавнена";
	}

	private void SpawnEnemy()
	{
		Vector3 position = m_EnemySpawnPoint != null ? m_EnemySpawnPoint.position : transform.position;
		SpawnEnemyAt(position);
	}

	private void SpawnEnemyAt(Vector3 _position)
	{
		if (m_UnitPrefab == null)
			return;

		GameObject unit = Instantiate(m_UnitPrefab, _position, Quaternion.identity);
		unit.name = "EnemyAI_" + (m_Enemies.Count + 1).ToString("00");
		UnitFactionConfigurator configurator = unit.GetComponent<UnitFactionConfigurator>();
		if (configurator == null)
			configurator = unit.AddComponent<UnitFactionConfigurator>();
		configurator.Configure(UnitFactionConfigurator.CreateEnemyConfig(BuildEnemyLoadout(), false, unit.name));
		configurator.ApplyConfiguration();
		configurator.ActivateSpawnedControl();
		ApplyRpgLoadedState(unit);
		m_Enemies.Add(unit);
		m_SelectedEnemyIndex = m_Enemies.Count - 1;
		m_LastMessage = "Враг заспавнен: " + unit.name;
	}

	private UnitSpawnLoadout BuildEnemyLoadout()
	{
		CombatTestArenaWeaponKit kit = null;
		if (m_EnemyKits != null && m_EnemyKits.Length > 0)
			kit = m_EnemyKits[Mathf.Clamp(m_SelectedKitIndex, 0, m_EnemyKits.Length - 1)];

		var bag = new List<ItemDefinition>();
		if (kit != null)
			bag.AddRange(kit.BuildBagItems(m_Ifak, 2));
		if (m_UseRpg && m_RpgLauncher != null)
		{
			bag.Add(m_RpgLauncher);
			for (int i = 0; i < m_RpgRocketCount; i++)
				if (m_RpgRocket != null)
					bag.Add(m_RpgRocket);
		}
		else if (m_UseRpg && m_DisposableLauncher != null)
		{
			bag.Add(m_DisposableLauncher);
		}

		var grenades = new List<ItemDefinition>();
		for (int i = 0; i < m_FragCount; i++)
			if (m_FragGrenade != null) grenades.Add(m_FragGrenade);
		for (int i = 0; i < m_SmokeCount; i++)
			if (m_SmokeGrenade != null) grenades.Add(m_SmokeGrenade);
		for (int i = 0; i < m_FlashCount; i++)
			if (m_FlashGrenade != null) grenades.Add(m_FlashGrenade);

		return new UnitSpawnLoadout(
			kit != null ? kit.Weapon : null,
			null,
			m_Backpack,
			bag.ToArray(),
			grenades.ToArray(),
			kit != null ? kit.Ammo : null);
	}

	private void ApplyRpgLoadedState(GameObject _unit)
	{
		if (_unit == null || !m_UseRpg)
			return;
		CharacterInventory inventory = _unit.GetComponent<CharacterInventory>();
		if (inventory == null)
			return;

		for (int i = 0; i < inventory.BagCount; i++)
		{
			InventorySlotRuntimeData slot = inventory.BagItems[i];
			if (slot.Definition == null || !slot.Definition.IsRocketLauncher)
				continue;
			ItemInstanceState state = slot.InstanceState ?? ItemInstanceState.CreateForDefinition(slot.Definition);
			slot.InstanceState = state;
			state.EnsureRocketLauncherState(slot.Definition);
			if (m_RpgLoaded)
				state.RocketLauncherState.SetLoaded(true);
			else
				state.RocketLauncherState.ClearLoadedRocket();
			inventory.TrySetBagItemAt(i, slot);
			break;
		}
	}

	private void DrawInventoryEditor(GameObject _enemy)
	{
		CharacterInventory inventory = _enemy != null ? _enemy.GetComponent<CharacterInventory>() : null;
		if (inventory == null)
			return;

		GUILayout.Space(6f);
		GUILayout.Label("Инвентарь: " + _enemy.name);
		m_InventoryScroll = GUILayout.BeginScrollView(m_InventoryScroll, GUILayout.Height(220f));
		DrawEquipmentSlot(inventory, "Main", inventory.MainHandEquipment, true, -1);
		DrawEquipmentSlot(inventory, "Head", inventory.HeadEquipment, false, -1);
		DrawEquipmentSlot(inventory, "Back", inventory.BackEquipment, false, -1);
		for (int i = 0; i < inventory.BagCount; i++)
			DrawEquipmentSlot(inventory, "Bag " + i, inventory.BagItems[i], false, i);
		GUILayout.EndScrollView();

		GUILayout.BeginHorizontal();
		if (GUILayout.Button("Сделать оружие сухим"))
			MakeWeaponDry(inventory);
		if (GUILayout.Button("Заполнить магазин"))
			FillWeaponMagazine(inventory);
		if (GUILayout.Button("РПГ зарядить"))
			SetRpgLoaded(inventory, true);
		if (GUILayout.Button("РПГ разрядить"))
			SetRpgLoaded(inventory, false);
		GUILayout.EndHorizontal();

		GUILayout.Label("Добавить предмет");
		if (m_InventoryPalette != null)
		{
			for (int i = 0; i < m_InventoryPalette.Length; i++)
			{
				ItemDefinition item = m_InventoryPalette[i];
				if (item == null)
					continue;
				if (GUILayout.Button("+ " + item.GetLocalizedDisplayName()))
					AddItem(inventory, item);
			}
		}
	}

	private void DrawEquipmentSlot(
		CharacterInventory _inventory,
		string _label,
		InventorySlotRuntimeData _slot,
		bool _mainHand,
		int _bagIndex)
	{
		GUILayout.BeginHorizontal();
		string value = _slot.IsEmpty || _slot.Definition == null
			? "—"
			: _slot.Definition.GetLocalizedDisplayName() + BuildSlotStateSuffix(_slot);
		GUILayout.Label(_label + ": " + value);
		if (!_slot.IsEmpty && _bagIndex >= 0 && GUILayout.Button("X", GUILayout.Width(28f)))
			_inventory.TryRemoveBagAt(_bagIndex, out _);
		GUILayout.EndHorizontal();
	}

	private string BuildSlotStateSuffix(InventorySlotRuntimeData _slot)
	{
		if (_slot.InstanceState == null)
			return string.Empty;
		MagazineRuntimeState magazine = _slot.InstanceState.MagazineState;
		if (magazine != null)
			return " [" + magazine.CurrentAmmoCount + "]";
		RocketLauncherRuntimeState rocket = _slot.InstanceState.RocketLauncherState;
		if (rocket != null)
			return rocket.IsLoaded ? " [заряжен]" : " [пуст]";
		return string.Empty;
	}

	private void AddItem(CharacterInventory _inventory, ItemDefinition _item)
	{
		InventorySlotRuntimeData slot = InventorySlotRuntimeData.FromDefinition(_item);
		if (slot.InstanceState != null && slot.InstanceState.MagazineState != null)
		{
			CombatTestArenaWeaponKit kit = m_EnemyKits != null && m_EnemyKits.Length > 0
				? m_EnemyKits[Mathf.Clamp(m_SelectedKitIndex, 0, m_EnemyKits.Length - 1)]
				: null;
			AmmoDefinition ammo = kit != null ? kit.Ammo : null;
			if (ammo != null && slot.InstanceState.MagazineState.Definition != null &&
			    slot.InstanceState.MagazineState.Definition.SupportedCaliber == ammo.Caliber)
				slot.InstanceState.MagazineState.Configure(
					slot.InstanceState.MagazineState.Definition,
					ammo,
					slot.InstanceState.MagazineState.Definition.Capacity);
		}

		if (!_inventory.TryAdd(slot, true))
			m_LastMessage = "Не удалось добавить предмет";
	}

	private void MakeWeaponDry(CharacterInventory _inventory)
	{
		WeaponRuntimeState state = _inventory.MainHandEquipment.InstanceState != null
			? _inventory.MainHandEquipment.InstanceState.WeaponState
			: null;
		if (state == null)
			return;
		state.ClearChamber();
		state.CurrentMagazine?.SetAmmoCount(0);
		m_LastMessage = "Оружие сделано сухим";
	}

	private void FillWeaponMagazine(CharacterInventory _inventory)
	{
		WeaponRuntimeState state = _inventory.MainHandEquipment.InstanceState != null
			? _inventory.MainHandEquipment.InstanceState.WeaponState
			: null;
		if (state == null || state.CurrentMagazine?.Definition == null)
			return;
		state.CurrentMagazine.SetAmmoCount(state.CurrentMagazine.Definition.Capacity);
		state.TryChamberRoundFromMagazine();
		m_LastMessage = "Магазин заполнен";
	}

	private void SetRpgLoaded(CharacterInventory _inventory, bool _loaded)
	{
		for (int i = 0; i < _inventory.BagCount; i++)
		{
			InventorySlotRuntimeData slot = _inventory.BagItems[i];
			if (slot.Definition == null || !slot.Definition.IsRocketLauncher)
				continue;
			ItemInstanceState instance = slot.InstanceState ?? ItemInstanceState.CreateForDefinition(slot.Definition);
			slot.InstanceState = instance;
			instance.EnsureRocketLauncherState(slot.Definition);
			if (_loaded)
				instance.RocketLauncherState.SetLoaded(true);
			else
				instance.RocketLauncherState.ClearLoadedRocket();
			_inventory.TrySetBagItemAt(i, slot);
			m_LastMessage = _loaded ? "РПГ заряжен" : "РПГ разряжен";
			return;
		}
	}

	private void DrawDiagnostics(GameObject _enemy)
	{
		UnitAIController ai = _enemy.GetComponent<UnitAIController>();
		if (ai == null)
			return;
		GUILayout.Label("State: " + ai.CurrentState + " Action: " + ai.CurrentAction);
		GUILayout.Label("Target: " + (ai.CurrentEngageTarget != null ? ai.CurrentEngageTarget.name : "—"));
	}

	private void RemoveLastEnemy()
	{
		if (m_Enemies.Count == 0)
			return;
		GameObject enemy = m_Enemies[m_Enemies.Count - 1];
		m_Enemies.RemoveAt(m_Enemies.Count - 1);
		if (enemy != null)
			Destroy(enemy);
		m_SelectedEnemyIndex = m_Enemies.Count - 1;
	}

	private void ClearEnemies()
	{
		for (int i = 0; i < m_Enemies.Count; i++)
			if (m_Enemies[i] != null) Destroy(m_Enemies[i]);
		m_Enemies.Clear();
		m_SelectedEnemyIndex = -1;
	}

	private void ClearPlayerUnits()
	{
		for (int i = 0; i < m_PlayerUnits.Count; i++)
			if (m_PlayerUnits[i] != null) Destroy(m_PlayerUnits[i]);
		m_PlayerUnits.Clear();
	}

	private void SpawnVehicle(UnitTeamId _team, Transform _point)
	{
		if (m_VehiclePrefab == null)
			return;
		Vector3 position = _point != null ? _point.position : transform.position + Vector3.right * 8f;
		GameObject vehicle = Instantiate(m_VehiclePrefab, position, Quaternion.identity);
		vehicle.name = "Vehicle_" + _team;
		UnitTeam team = vehicle.GetComponent<UnitTeam>();
		if (team != null)
			team.SetTeam(_team);
		m_Vehicles.Add(vehicle);
	}

	private void ClearVehicles()
	{
		for (int i = 0; i < m_Vehicles.Count; i++)
			if (m_Vehicles[i] != null) Destroy(m_Vehicles[i]);
		m_Vehicles.Clear();
	}
}
