using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Пресеты и броня: опции из <see cref="MissionPrepEquipmentPresetCatalog"/>, выбор на <see cref="MissionPrepUnitPresetState"/>.
/// Смена брони сразу переключает визуал на <see cref="MissionPrepUnitArmorVisualController"/>.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-100)]
public sealed class MissionPrepEquipmentPanelView : MonoBehaviour
{
	#region Events
	public event Action<MissionPrepUnitPresetState, int> PresetSelected;
	public event Action<MissionPrepUnitPresetState, int> ArmorVisualSelected;
	public event Action<MissionPrepUnitPresetState, int> CamouflageVisualSelected;
	public event Action CreateNewPresetRequested;
	public event Action PresetListChanged;
	#endregion

	#region Serialized Fields
	[SerializeField] private MissionPrepEquipmentPresetCatalog m_PresetCatalog;
	[SerializeField] private MissionPrepLoadoutCoordinator m_LoadoutCoordinator;
	[SerializeField] private TMP_Dropdown m_PresetDropdown;
	[SerializeField] private TMP_Dropdown m_ArmorDropdown;
	[SerializeField] private TMP_Dropdown m_CamouflageDropdown;
	[SerializeField] private bool m_AppendCreateNewPresetEntry = true;

	[Tooltip("Если Armor Dropdown пуст — ищем TMP_Dropdown в UnitPreset (1).")]
	[SerializeField] private bool m_AutoResolveArmorDropdownInUi = true;

	[Tooltip("Если каталог не задан — число строк-заглушек.")]
	[SerializeField, Min(0)] private int m_FallbackStubPresetRows = 1;
	#endregion

	#region Private Fields
	private MissionPrepUnitPresetState m_BoundPresetState;
	private int m_LastCreateNewPresetIndex = -1;
	private int m_PresetSlotCount;
	private int m_ArmorOptionCount;
	private int m_CamouflageOptionCount;
	private bool m_SuppressPresetDropdownEvent;
	private bool m_SuppressArmorDropdownEvent;
	private bool m_SuppressCamouflageDropdownEvent;
	private bool m_EditingPresetUiBuilt;
	private GameLanguage m_LastBuiltLanguage;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		EnsurePresetDropdownType();
		TryResolveArmorDropdownReference();
		TryResolveCamouflageDropdownReference();
		PrepareDropdownCaption(m_PresetDropdown);
		PrepareDropdownCaption(m_ArmorDropdown);
		PrepareDropdownCaption(m_CamouflageDropdown);
		EnsurePresetCaptionUi();
		EnsureArmorDropdownDescriptionHover();
		EnsureCamouflageDropdownDescriptionHover();
		SyncPresetDropdownReferences();
		LayoutEquipmentChrome();
	}

#if UNITY_EDITOR
	private void OnValidate()
	{
		if (!Application.isPlaying)
		{
			ApplyDropdownTextOnlyMode(m_PresetDropdown);
			ApplyDropdownTextOnlyMode(m_ArmorDropdown);
			ApplyDropdownTextOnlyMode(m_CamouflageDropdown);
		}
	}
#endif

	private void OnEnable()
	{
		TryResolveArmorDropdownReference();
		TryResolveCamouflageDropdownReference();
		PrepareDropdownCaption(m_PresetDropdown);
		PrepareDropdownCaption(m_ArmorDropdown);
		PrepareDropdownCaption(m_CamouflageDropdown);
		EnsureArmorDropdownDescriptionHover();
		EnsureCamouflageDropdownDescriptionHover();

		LocalizationManager.LanguageChanged += HandleLanguageChanged;
		if (m_PresetDropdown != null)
			m_PresetDropdown.onValueChanged.AddListener(HandlePresetDropdownValueChanged);
		if (m_ArmorDropdown != null)
			m_ArmorDropdown.onValueChanged.AddListener(HandleArmorDropdownValueChanged);
		if (m_CamouflageDropdown != null)
			m_CamouflageDropdown.onValueChanged.AddListener(HandleCamouflageDropdownValueChanged);

		ResolveLoadoutCoordinatorReference();
		bool needsFullRefresh = !m_EditingPresetUiBuilt
		                        || m_LastBuiltLanguage != LocalizationManager.CurrentLanguage;
		m_EditingPresetUiBuilt = true;
		m_LastBuiltLanguage = LocalizationManager.CurrentLanguage;

		if (m_LoadoutCoordinator != null)
			m_LoadoutCoordinator.BeginEditingPresets(_repaint: needsFullRefresh);

		LayoutEquipmentChrome();
		if (needsFullRefresh)
			RefreshPresetEditingUi();
		else
			RefreshPresetEditingValues();
	}

	private void OnDisable()
	{
		LocalizationManager.LanguageChanged -= HandleLanguageChanged;
		if (m_PresetDropdown != null)
			m_PresetDropdown.onValueChanged.RemoveListener(HandlePresetDropdownValueChanged);
		if (m_ArmorDropdown != null)
			m_ArmorDropdown.onValueChanged.RemoveListener(HandleArmorDropdownValueChanged);
		if (m_CamouflageDropdown != null)
			m_CamouflageDropdown.onValueChanged.RemoveListener(HandleCamouflageDropdownValueChanged);
	}
	#endregion

	#region Public Properties
	public MissionPrepUnitPresetState BoundPresetState => m_BoundPresetState;
	public int CreateNewPresetRowIndex => m_LastCreateNewPresetIndex;
	#endregion

	#region Public Methods
	public bool TryGetLoadoutCoordinator(out MissionPrepLoadoutCoordinator _coordinator)
	{
		ResolveLoadoutCoordinatorReference();
		_coordinator = m_LoadoutCoordinator;
		return _coordinator != null;
	}

	public void SetPresetDropdown(TMP_Dropdown _dropdown)
	{
		m_PresetDropdown = _dropdown;
		PrepareDropdownCaption(m_PresetDropdown);
	}
	public void SetVisible(bool _visible)
	{
		gameObject.SetActive(_visible);
	}

	public void SetLoadoutCoordinator(MissionPrepLoadoutCoordinator _coordinator)
	{
		m_LoadoutCoordinator = _coordinator;
	}

	public void BindToUnit(GameObject _unitRoot)
	{
		ResolveLoadoutCoordinatorReference();
		SetUnitEditingChromeVisible(true);

		m_BoundPresetState = _unitRoot != null
			? MissionPrepUnitPresetState.GetOrCreate(_unitRoot, 0)
			: null;

		if (m_LoadoutCoordinator != null)
			m_LoadoutCoordinator.BindUnit(_unitRoot);
		else if (_unitRoot == null)
			ClearUnitBinding();
		else
			ApplyActivePresetForBoundUnitWithoutCoordinator();

		RefreshPresetEditingValues();
	}

	public void BindToVehicle(VehicleController _vehicle)
	{
		ResolveLoadoutCoordinatorReference();
		m_BoundPresetState = null;
		SetUnitEditingChromeVisible(false);

		if (m_LoadoutCoordinator != null)
			m_LoadoutCoordinator.BindVehicle(_vehicle);
	}

	private void SetUnitEditingChromeVisible(bool _visible)
	{
		if (m_PresetDropdown != null)
			m_PresetDropdown.gameObject.SetActive(_visible);
		if (m_ArmorDropdown != null)
			m_ArmorDropdown.gameObject.SetActive(_visible);
		if (m_CamouflageDropdown != null)
			m_CamouflageDropdown.gameObject.SetActive(_visible);

		// Wrapper roots used by renamed Prep* dropdowns.
		SetSiblingActiveIfPresent("PrepPresetDropdown", _visible);
		SetSiblingActiveIfPresent("PrepArmorDropdown", _visible);
		SetSiblingActiveIfPresent("PrepCamouflageDropdown", _visible);
		SetSiblingActiveIfPresent("UnitPreset", _visible);
		SetSiblingActiveIfPresent("UnitPreset (1)", _visible);
		SetSiblingActiveIfPresent("UnitCamouflage", _visible);
		LayoutEquipmentChrome();
	}

	private void SetSiblingActiveIfPresent(string _name, bool _visible)
	{
		Transform content = ResolveEquipmentContent();
		Transform target = content.Find(_name) ?? FindDeepChild(content, _name);
		if (target != null)
			target.gameObject.SetActive(_visible);
	}

	private Transform ResolveEquipmentContent()
	{
		Transform current = transform;
		while (current != null)
		{
			if (current.name == "ColumnContent")
				return current;

			Transform nested = current.Find("ColumnContent");
			if (nested != null)
				return nested;

			current = current.parent;
		}

		return transform;
	}

	public void ClearUnitBinding()
	{
		if (m_LoadoutCoordinator != null)
			m_LoadoutCoordinator.ClearUnitBinding();

		m_BoundPresetState = null;
	}

	public string GetBoundPresetLabel()
	{
		if (m_LoadoutCoordinator != null && m_BoundPresetState != null &&
		    m_LoadoutCoordinator.TryGetPresetLabelForUnit(m_BoundPresetState, out string label))
			return label;

		if (m_PresetCatalog == null || m_BoundPresetState == null)
			return string.Empty;

		return m_PresetCatalog.GetPresetLabel(m_PresetCatalog.ClampPresetIndex(m_BoundPresetState.PresetCatalogIndex));
	}

	public void RefreshPresetEditingUi()
	{
		RebuildPresetDropdownOptions();
		RebuildArmorDropdownOptions();
		RebuildCamouflageDropdownOptions();
		RefreshPresetEditingValues();
	}

	public void RefreshPresetEditingValues()
	{
		int presetIndex = m_LoadoutCoordinator != null
			? m_LoadoutCoordinator.EditingPresetCatalogIndex
			: m_BoundPresetState != null
				? m_BoundPresetState.PresetCatalogIndex
				: 0;

		ResolveLoadoutCoordinatorReference();
		if (m_LoadoutCoordinator != null)
			presetIndex = m_LoadoutCoordinator.ClampPresetCatalogIndex(presetIndex);
		else if (m_PresetCatalog != null)
			presetIndex = m_PresetCatalog.ClampPresetIndex(presetIndex);
		else
			presetIndex = Mathf.Clamp(presetIndex, 0, Mathf.Max(0, m_PresetSlotCount - 1));

		if (m_PresetDropdown != null)
		{
			m_SuppressPresetDropdownEvent = true;
			m_PresetDropdown.SetValueWithoutNotify(presetIndex);
			m_PresetDropdown.RefreshShownValue();
			m_SuppressPresetDropdownEvent = false;
		}

		if (m_ArmorDropdown != null)
		{
			int armorIndex = m_LoadoutCoordinator != null
				? m_LoadoutCoordinator.GetActivePresetArmorIndex()
				: m_BoundPresetState != null
					? m_BoundPresetState.GetArmorForPreset(presetIndex)
					: 0;

			if (m_PresetCatalog != null)
				armorIndex = m_PresetCatalog.ClampArmorIndex(armorIndex);
			else
				armorIndex = Mathf.Clamp(armorIndex, 0, Mathf.Max(0, m_ArmorOptionCount - 1));

			m_SuppressArmorDropdownEvent = true;
			m_ArmorDropdown.SetValueWithoutNotify(armorIndex);
			m_ArmorDropdown.RefreshShownValue();
			m_SuppressArmorDropdownEvent = false;
		}

		if (m_CamouflageDropdown != null)
		{
			int camouflageIndex = m_LoadoutCoordinator != null
				? m_LoadoutCoordinator.GetActivePresetCamouflageIndex()
				: m_BoundPresetState != null
					? m_BoundPresetState.GetCamouflageForPreset(presetIndex)
					: 0;

			if (m_PresetCatalog != null)
				camouflageIndex = m_PresetCatalog.ClampCamouflageIndex(camouflageIndex);
			else
				camouflageIndex = Mathf.Clamp(camouflageIndex, 0, Mathf.Max(0, m_CamouflageOptionCount - 1));

			m_SuppressCamouflageDropdownEvent = true;
			m_CamouflageDropdown.SetValueWithoutNotify(camouflageIndex);
			m_CamouflageDropdown.RefreshShownValue();
			m_SuppressCamouflageDropdownEvent = false;
		}

		if (m_LoadoutCoordinator == null)
		{
			ApplyArmorVisualForBoundUnit();
			ApplyCamouflageVisualForBoundUnit();
		}
	}

	public void NotifyPresetListChanged()
	{
		RefreshPresetEditingUi();
		PresetListChanged?.Invoke();
	}

	public void RefreshForBoundUnit() => RefreshPresetEditingValues();

	public void NotifyPresetCreated()
	{
		NotifyPresetListChanged();

		MissionPrepPresetCaptionUi captionUi = GetComponent<MissionPrepPresetCaptionUi>();
		captionUi?.BeginRenameCaption();
	}
	#endregion

	#region Private Methods
	private void TryResolveArmorDropdownReference()
	{
		if (m_ArmorDropdown != null || !m_AutoResolveArmorDropdownInUi || m_PresetDropdown == null)
			return;

		m_ArmorDropdown = FindSiblingDropdownByRootNames("PrepArmorDropdown", "UnitPreset (1)");
		if (m_ArmorDropdown != null)
			PrepareDropdownCaption(m_ArmorDropdown);
	}

	private void TryResolveCamouflageDropdownReference()
	{
		if (m_CamouflageDropdown != null)
			return;

		m_CamouflageDropdown = FindSiblingDropdownByRootNames("PrepCamouflageDropdown", "UnitCamouflage");
		if (m_CamouflageDropdown != null)
			PrepareDropdownCaption(m_CamouflageDropdown);
	}

	private TMP_Dropdown FindSiblingDropdownByRootNames(params string[] _rootNames)
	{
		if (_rootNames == null || _rootNames.Length == 0)
			return null;

		// Hierarchy: Dropdown(this) → Prep*Dropdown wrapper → PrepPresetEquipmentPanel
		Transform panel = transform.parent != null ? transform.parent.parent : null;
		if (panel == null)
			panel = transform.parent;
		if (panel == null)
			return null;

		for (int i = 0; i < panel.childCount; i++)
		{
			Transform section = panel.GetChild(i);
			if (section == null)
				continue;

			bool nameMatch = false;
			for (int n = 0; n < _rootNames.Length; n++)
			{
				if (section.name == _rootNames[n])
				{
					nameMatch = true;
					break;
				}
			}

			if (!nameMatch)
				continue;

			TMP_Dropdown dropdown = section.GetComponentInChildren<TMP_Dropdown>(true);
			if (dropdown != null && dropdown != m_PresetDropdown)
				return dropdown;
		}

		return null;
	}

	private void RebuildPresetDropdownOptions()
	{
		if (m_PresetDropdown == null)
			return;

		ResolveLoadoutCoordinatorReference();

		m_SuppressPresetDropdownEvent = true;
		m_PresetDropdown.ClearOptions();

		List<TMP_Dropdown.OptionData> options = new List<TMP_Dropdown.OptionData>();
		int presetCount = ResolvePresetSlotCount();

		for (int i = 0; i < presetCount; i++)
		{
			string label = ResolvePresetLabel(i);
			options.Add(new TMP_Dropdown.OptionData(label));
		}

		m_PresetSlotCount = presetCount;

		if (m_AppendCreateNewPresetEntry)
		{
			string createLabel = LocalizationManager.Get("mission_prep.equipment.create_new_preset");
			options.Add(new TMP_Dropdown.OptionData(createLabel));
			m_LastCreateNewPresetIndex = options.Count - 1;
		}
		else
			m_LastCreateNewPresetIndex = -1;

		if (options.Count > 0)
			m_PresetDropdown.AddOptions(options);

		m_SuppressPresetDropdownEvent = false;
	}

	private int ResolvePresetSlotCount()
	{
		if (m_LoadoutCoordinator != null)
			return m_LoadoutCoordinator.GetPresetSlotCount();

		if (m_PresetCatalog != null && m_PresetCatalog.PresetCount > 0)
			return m_PresetCatalog.PresetCount;

		return m_FallbackStubPresetRows;
	}

	private string ResolvePresetLabel(int _presetIndex)
	{
		if (m_LoadoutCoordinator != null && m_LoadoutCoordinator.TryGetPresetLabel(_presetIndex, out string label))
			return label;

		if (m_PresetCatalog != null && m_PresetCatalog.PresetCount > 0)
			return m_PresetCatalog.GetPresetLabel(_presetIndex);

		return $"Preset stub {_presetIndex + 1}";
	}

	private void RebuildArmorDropdownOptions()
	{
		if (m_ArmorDropdown == null)
			return;

		m_SuppressArmorDropdownEvent = true;
		m_ArmorDropdown.ClearOptions();

		List<TMP_Dropdown.OptionData> options = new List<TMP_Dropdown.OptionData>();

		if (m_PresetCatalog != null && m_PresetCatalog.ArmorOptionCount > 0)
		{
			m_ArmorOptionCount = m_PresetCatalog.ArmorOptionCount;
			for (int i = 0; i < m_PresetCatalog.ArmorOptionCount; i++)
				options.Add(new TMP_Dropdown.OptionData(m_PresetCatalog.GetArmorLabel(i)));
		}
		else
		{
			m_ArmorOptionCount = MissionPrepUnitArmorVisualController.ArmorVariantCount;
			options.Add(new TMP_Dropdown.OptionData(
				LocalizationManager.Get("mission_prep.equipment.armor.light", "Light armor")));
			options.Add(new TMP_Dropdown.OptionData(
				LocalizationManager.Get("mission_prep.equipment.armor.heavy", "Heavy armor")));
		}

		if (options.Count > 0)
			m_ArmorDropdown.AddOptions(options);

		m_SuppressArmorDropdownEvent = false;
	}

	private void RebuildCamouflageDropdownOptions()
	{
		if (m_CamouflageDropdown == null)
			return;

		m_SuppressCamouflageDropdownEvent = true;
		m_CamouflageDropdown.ClearOptions();

		List<TMP_Dropdown.OptionData> options = new List<TMP_Dropdown.OptionData>();

		if (m_PresetCatalog != null && m_PresetCatalog.CamouflageOptionCount > 0)
		{
			m_CamouflageOptionCount = m_PresetCatalog.CamouflageOptionCount;
			for (int i = 0; i < m_PresetCatalog.CamouflageOptionCount; i++)
				options.Add(new TMP_Dropdown.OptionData(m_PresetCatalog.GetCamouflageLabel(i)));
		}
		else
		{
			m_CamouflageOptionCount = UnitCamouflagePatternUtility.PatternCount;
			for (int i = 0; i < m_CamouflageOptionCount; i++)
			{
				UnitCamouflagePattern pattern = UnitCamouflagePatternUtility.FromIndex(i);
				options.Add(new TMP_Dropdown.OptionData(UnitCamouflagePatternUtility.GetLocalizedLabel(pattern)));
			}
		}

		if (options.Count > 0)
			m_CamouflageDropdown.AddOptions(options);

		m_SuppressCamouflageDropdownEvent = false;
	}

	private void HandleLanguageChanged()
	{
		NotifyPresetListChanged();
	}

	private void HandlePresetDropdownValueChanged(int _index)
	{
		if (m_SuppressPresetDropdownEvent)
			return;

		if (m_LastCreateNewPresetIndex >= 0 && _index == m_LastCreateNewPresetIndex)
		{
			RestorePresetDropdownSelection();
			CreateNewPresetRequested?.Invoke();
			return;
		}

		if (_index < 0 || _index >= m_PresetSlotCount)
			return;

		ResolveLoadoutCoordinatorReference();

		if (m_LoadoutCoordinator != null)
			m_LoadoutCoordinator.SwitchToPreset(_index);
		else
			ApplyPresetForBoundUnitWithoutCoordinator(_index);

		RefreshPresetEditingValues();
		PresetSelected?.Invoke(m_BoundPresetState, _index);
	}

	private void HandleArmorDropdownValueChanged(int _index)
	{
		if (m_SuppressArmorDropdownEvent)
			return;

		if (_index < 0 || _index >= m_ArmorOptionCount)
			return;

		ResolveLoadoutCoordinatorReference();

		if (m_LoadoutCoordinator != null)
			m_LoadoutCoordinator.SetActivePresetArmor(_index);
		else if (m_BoundPresetState != null)
		{
			m_BoundPresetState.SetArmorForActivePreset(_index);
			MissionPrepLoadoutCoordinator.Instance?.PropagatePresetToAllUnitsWithCatalogIndex(
				m_BoundPresetState.PresetCatalogIndex);
			ApplyArmorVisualForBoundUnit();
		}

		RefreshPresetEditingValues();
		ArmorVisualSelected?.Invoke(m_BoundPresetState, _index);
	}

	private void HandleCamouflageDropdownValueChanged(int _index)
	{
		if (m_SuppressCamouflageDropdownEvent)
			return;

		if (_index < 0 || _index >= m_CamouflageOptionCount)
			return;

		ResolveLoadoutCoordinatorReference();

		if (m_LoadoutCoordinator != null)
			m_LoadoutCoordinator.SetActivePresetCamouflage(_index);
		else if (m_BoundPresetState != null)
		{
			m_BoundPresetState.SetCamouflageForActivePreset(_index);
			MissionPrepLoadoutCoordinator.Instance?.PropagatePresetToAllUnitsWithCatalogIndex(
				m_BoundPresetState.PresetCatalogIndex);
			ApplyCamouflageVisualForBoundUnit();
		}

		RefreshPresetEditingValues();
		CamouflageVisualSelected?.Invoke(m_BoundPresetState, _index);
	}

	private void ResolveLoadoutCoordinatorReference()
	{
		if (m_LoadoutCoordinator != null)
			return;

		m_LoadoutCoordinator = GetComponentInParent<MissionPrepLoadoutCoordinator>();
		if (m_LoadoutCoordinator == null)
			m_LoadoutCoordinator = MissionPrepLoadoutCoordinator.Instance;
	}

	private void ApplyPresetForBoundUnitWithoutCoordinator(int _presetIndex)
	{
		if (m_BoundPresetState == null)
			return;

		CharacterInventory inventory = m_BoundPresetState.GetComponentInChildren<CharacterInventory>(true);
		int presetCount = m_PresetCatalog != null && m_PresetCatalog.PresetCount > 0
			? m_PresetCatalog.PresetCount
			: 2;

		if (inventory != null)
		{
			m_BoundPresetState.ChangeActivePresetIndex(_presetIndex, inventory, presetCount);
			m_BoundPresetState.EnsureSnapshotDefaultsFromCatalog(_presetIndex, m_PresetCatalog);
			m_BoundPresetState.ApplyActivePresetToRuntime(inventory);

			if (m_LoadoutCoordinator != null)
				m_LoadoutCoordinator.RepaintInventoryPanel();
		}
		else
			m_BoundPresetState.SetActivePresetIndex(_presetIndex, presetCount);

		ApplyArmorVisualForBoundUnit();
		ApplyCamouflageVisualForBoundUnit();
	}

	private void ApplyActivePresetForBoundUnitWithoutCoordinator()
	{
		if (m_BoundPresetState == null)
			return;

		CharacterInventory inventory = m_BoundPresetState.GetComponentInChildren<CharacterInventory>(true);
		if (inventory == null)
			return;

		m_BoundPresetState.ApplyActivePresetToRuntime(inventory);
		ApplyArmorVisualForBoundUnit();
		ApplyCamouflageVisualForBoundUnit();
	}

	private void ApplyArmorVisualForBoundUnit()
	{
		if (m_BoundPresetState == null)
			return;

		GameObject unitRoot = m_BoundPresetState.gameObject;
		int armorIndex = m_PresetCatalog != null
			? m_PresetCatalog.ClampArmorIndex(m_BoundPresetState.GetArmorForPreset(m_BoundPresetState.PresetCatalogIndex))
			: Mathf.Clamp(
				m_BoundPresetState.GetArmorForPreset(m_BoundPresetState.PresetCatalogIndex),
				0,
				MissionPrepUnitArmorVisualController.ArmorVariantCount - 1);

		MissionPrepUnitArmorVisualController visual = MissionPrepUnitArmorVisualController.GetOrCreate(unitRoot, armorIndex);
		visual.ApplyArmorVisual(armorIndex);

		UnitArmor armor = unitRoot.GetComponent<UnitArmor>() ?? unitRoot.AddComponent<UnitArmor>();
		armor.SetArmorFromPresetIndex(armorIndex);
	}

	private void ApplyCamouflageVisualForBoundUnit()
	{
		if (m_BoundPresetState == null)
			return;

		GameObject unitRoot = m_BoundPresetState.gameObject;
		int presetIndex = m_BoundPresetState.PresetCatalogIndex;
		int camouflageIndex = m_PresetCatalog != null
			? m_PresetCatalog.ClampCamouflageIndex(m_BoundPresetState.GetCamouflageForPreset(presetIndex))
			: UnitCamouflagePatternUtility.ClampIndex(m_BoundPresetState.GetCamouflageForPreset(presetIndex));

		UnitCharacterMaterialAppearance materialAppearance = UnitCharacterMaterialAppearance.GetOrCreate(unitRoot);
		if (materialAppearance != null)
			materialAppearance.SetCamouflageIndex(camouflageIndex);
	}

	private static void PrepareDropdownCaption(TMP_Dropdown _dropdown)
	{
		if (_dropdown == null)
			return;

		ReleaseCaptionFromStaticLocalization(_dropdown.captionText);
		ApplyDropdownTextOnlyMode(_dropdown);
	}

	private static void ReleaseCaptionFromStaticLocalization(TMP_Text _captionText)
	{
		if (_captionText == null)
			return;

		LocalizedTextMeshProUGUI localized = _captionText.GetComponent<LocalizedTextMeshProUGUI>();
		if (localized == null)
			return;

		if (Application.isPlaying)
			Destroy(localized);
		else
			DestroyImmediate(localized);
	}

	private static void ApplyDropdownTextOnlyMode(TMP_Dropdown _dropdown)
	{
		if (_dropdown == null)
			return;

		HideDropdownImageSlot(_dropdown.captionImage);
		HideDropdownImageSlot(_dropdown.itemImage);
	}

	private static void HideDropdownImageSlot(Image _image)
	{
		if (_image == null)
			return;

		_image.sprite = null;
		_image.enabled = false;
	}

	private void RestorePresetDropdownSelection()
	{
		if (m_PresetDropdown == null)
			return;

		int presetIndex = m_LoadoutCoordinator != null
			? m_LoadoutCoordinator.EditingPresetCatalogIndex
			: m_BoundPresetState != null
				? m_BoundPresetState.PresetCatalogIndex
				: 0;

		if (m_LoadoutCoordinator != null)
			presetIndex = m_LoadoutCoordinator.ClampPresetCatalogIndex(presetIndex);
		else if (m_PresetCatalog != null)
			presetIndex = m_PresetCatalog.ClampPresetIndex(presetIndex);
		else
			presetIndex = Mathf.Clamp(presetIndex, 0, Mathf.Max(0, m_PresetSlotCount - 1));

		m_SuppressPresetDropdownEvent = true;
		m_PresetDropdown.SetValueWithoutNotify(presetIndex);
		m_PresetDropdown.RefreshShownValue();
		m_SuppressPresetDropdownEvent = false;
	}

	private void EnsurePresetCaptionUi()
	{
		if (m_PresetDropdown == null)
			return;

		if (GetComponent<MissionPrepPresetCaptionUi>() == null)
			gameObject.AddComponent<MissionPrepPresetCaptionUi>();
	}

	private void EnsureArmorDropdownDescriptionHover()
	{
		if (m_ArmorDropdown == null)
			return;

		MissionPrepArmorDropdownDescriptionHover hover =
			m_ArmorDropdown.GetComponent<MissionPrepArmorDropdownDescriptionHover>();
		if (hover == null)
			hover = m_ArmorDropdown.gameObject.AddComponent<MissionPrepArmorDropdownDescriptionHover>();

		hover.Bind(m_ArmorDropdown, m_PresetCatalog);
	}

	private void EnsureCamouflageDropdownDescriptionHover()
	{
		if (m_CamouflageDropdown == null)
			return;

		MissionPrepCamouflageDropdownDescriptionHover hover =
			m_CamouflageDropdown.GetComponent<MissionPrepCamouflageDropdownDescriptionHover>();
		if (hover == null)
			hover = m_CamouflageDropdown.gameObject.AddComponent<MissionPrepCamouflageDropdownDescriptionHover>();

		hover.Bind(m_CamouflageDropdown, m_PresetCatalog);
	}

	private void EnsurePresetDropdownType()
	{
		MissionPrepPresetDropdownUtility.EnsureOn(gameObject, ref m_PresetDropdown);
	}

	/// <summary>
	/// Единая раскладка редакторских контролов и списка. Скрытые контролы машины
	/// не оставляют пустую полосу над инвентарём.
	/// </summary>
	private void LayoutEquipmentChrome()
	{
		const float controlBlockHeight = 52f;
		const float gap = 6f;
		const float horizontalInset = 8f;
		float top = gap;

		RectTransform presetWrap = ResolveDropdownWrapper(m_PresetDropdown, "PrepPresetDropdown");
		ConfigureDropdownField(
			presetWrap,
			m_PresetDropdown,
			"mission_prep.equipment.preset_label",
			"Пресет",
			top,
			controlBlockHeight,
			horizontalInset);
		if (presetWrap != null && presetWrap.gameObject.activeSelf)
			top += controlBlockHeight + gap;

		RectTransform armorWrap = ResolveDropdownWrapper(m_ArmorDropdown, "PrepArmorDropdown");
		ConfigureDropdownField(
			armorWrap,
			m_ArmorDropdown,
			"mission_prep.equipment.armor_label",
			"Броня",
			top,
			controlBlockHeight,
			horizontalInset);
		if (armorWrap != null && armorWrap.gameObject.activeSelf)
			top += controlBlockHeight + gap;

		RectTransform camoWrap = ResolveDropdownWrapper(m_CamouflageDropdown, "PrepCamouflageDropdown");
		ConfigureDropdownField(
			camoWrap,
			m_CamouflageDropdown,
			"mission_prep.equipment.camouflage_label",
			"Камуфляж",
			top,
			controlBlockHeight,
			horizontalInset);
		if (camoWrap != null && camoWrap.gameObject.activeSelf)
			top += controlBlockHeight + gap;

		Transform content = ResolveEquipmentContent();
		if (content == null)
			content = transform;

		// Duplicate of CollapseToggle title — hide floating Text (TMP) inside content.
		for (int i = 0; i < content.childCount; i++)
		{
			Transform child = content.GetChild(i);
			if (child != null && child.name == "Text (TMP)")
				child.gameObject.SetActive(false);
		}

		RectTransform scroll = content.Find("PrepPresetEquipmentPanelScroll") as RectTransform;
		if (scroll == null)
		{
			Transform deep = FindDeepChild(content, "PrepPresetEquipmentPanelScroll");
			scroll = deep as RectTransform;
		}

		if (scroll != null)
		{
			scroll.anchorMin = Vector2.zero;
			scroll.anchorMax = Vector2.one;
			scroll.pivot = new Vector2(0.5f, 0.5f);
			scroll.offsetMin = new Vector2(horizontalInset, 0f);
			scroll.offsetMax = new Vector2(-horizontalInset, -top);
			if (scroll.TryGetComponent(out Image background))
				InventoryUiTheme.ApplyImageColor(background, InventoryUiTheme.ScrollInset);
		}
	}

	private RectTransform ResolveDropdownWrapper(TMP_Dropdown _dropdown, string _wrapperName)
	{
		Transform content = ResolveEquipmentContent() ?? transform;
		Transform named = content.Find(_wrapperName) ?? FindDeepChild(content, _wrapperName);
		if (named != null)
			return named as RectTransform;

		if (_dropdown == null)
			return null;

		Transform wrap = _dropdown.transform.parent;
		if (wrap != null && wrap.name == _wrapperName)
			return wrap as RectTransform;

		return _dropdown.transform as RectTransform;
	}

	public static void ConfigureDropdownField(
		RectTransform _wrapper,
		TMP_Dropdown _dropdown,
		string _labelKey,
		string _fallback,
		float _topInset,
		float _height,
		float _horizontalInset)
	{
		if (_wrapper == null)
			return;

		const float labelHeight = 16f;
		const float dropdownHeight = 32f;

		_wrapper.anchorMin = new Vector2(0f, 1f);
		_wrapper.anchorMax = new Vector2(1f, 1f);
		_wrapper.pivot = new Vector2(0.5f, 1f);
		_wrapper.offsetMin = new Vector2(_horizontalInset, -_topInset - _height);
		_wrapper.offsetMax = new Vector2(-_horizontalInset, -_topInset);
		_wrapper.localScale = Vector3.one;

		Transform labelTransform = _wrapper.Find("FieldLabel");
		GameObject labelGo = labelTransform != null
			? labelTransform.gameObject
			: new GameObject("FieldLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
		if (labelTransform == null)
			labelGo.transform.SetParent(_wrapper, false);

		RectTransform labelRect = labelGo.transform as RectTransform;
		labelRect.anchorMin = new Vector2(0f, 1f);
		labelRect.anchorMax = new Vector2(1f, 1f);
		labelRect.pivot = new Vector2(0.5f, 1f);
		labelRect.offsetMin = new Vector2(2f, -labelHeight);
		labelRect.offsetMax = new Vector2(-2f, 0f);

		TMP_Text label = labelGo.GetComponent<TMP_Text>();
		label.fontSize = 11f;
		label.fontStyle = FontStyles.Normal;
		label.color = InventoryUiTheme.SectionHeaderText;
		label.alignment = TextAlignmentOptions.MidlineLeft;
		label.textWrappingMode = TextWrappingModes.NoWrap;
		label.overflowMode = TextOverflowModes.Ellipsis;
		label.raycastTarget = false;
		label.text = LocalizationManager.Get(_labelKey, _fallback);

		LocalizedTextMeshProUGUI localized = labelGo.GetComponent<LocalizedTextMeshProUGUI>();
		if (localized == null)
			localized = labelGo.AddComponent<LocalizedTextMeshProUGUI>();
		localized.SetLocalizationKey(_labelKey);

		if (_dropdown == null)
			return;

		RectTransform dropdownRect = _dropdown.transform as RectTransform;
		dropdownRect.anchorMin = new Vector2(0f, 0f);
		dropdownRect.anchorMax = new Vector2(1f, 0f);
		dropdownRect.pivot = new Vector2(0.5f, 0f);
		dropdownRect.offsetMin = Vector2.zero;
		dropdownRect.offsetMax = new Vector2(0f, dropdownHeight);
		dropdownRect.localScale = Vector3.one;
		ApplyDropdownTheme(_dropdown);
	}

	private static void ApplyDropdownTheme(TMP_Dropdown _dropdown)
	{
		Image background = _dropdown.targetGraphic as Image;
		if (background == null)
			background = _dropdown.GetComponent<Image>();
		if (background != null)
		{
			InventorySlotUiUtility.EnsureImageCanRenderSolidColor(background);
			background.sprite = InventorySlotUiUtility.GetSolidUISprite();
			background.type = Image.Type.Simple;
			background.color = Color.white;
			background.raycastTarget = true;
			_dropdown.targetGraphic = background;
		}

		_dropdown.transition = Selectable.Transition.ColorTint;
		ColorBlock colors = _dropdown.colors;
		colors.normalColor = InventoryUiTheme.CellBackground;
		colors.highlightedColor = InventoryUiTheme.CellHover;
		colors.pressedColor = InventoryUiTheme.UnitCellSelected;
		colors.selectedColor = InventoryUiTheme.CellBackground;
		colors.disabledColor = new Color(0.11f, 0.11f, 0.11f, 0.7f);
		colors.colorMultiplier = 1f;
		colors.fadeDuration = 0.08f;
		_dropdown.colors = colors;

		ConfigureDropdownText(_dropdown.captionText, true);
		ConfigureDropdownText(_dropdown.itemText, false);

		Transform arrow = _dropdown.transform.Find("Arrow");
		if (arrow != null && arrow.TryGetComponent(out Image arrowImage))
		{
			arrowImage.color = InventoryUiTheme.SectionHeaderText;
			arrowImage.raycastTarget = false;
		}

		if (_dropdown.template != null && _dropdown.template.TryGetComponent(out Image templateImage))
			InventoryUiTheme.ApplyImageColor(templateImage, InventoryUiTheme.PanelBackground);
	}

	private static void ConfigureDropdownText(TMP_Text _text, bool _caption)
	{
		if (_text == null)
			return;

		_text.fontSize = 13f;
		_text.color = InventoryUiTheme.PrimaryText;
		_text.alignment = TextAlignmentOptions.MidlineLeft;
		_text.textWrappingMode = TextWrappingModes.NoWrap;
		_text.overflowMode = TextOverflowModes.Ellipsis;
		_text.raycastTarget = false;

		if (_caption)
		{
			_text.rectTransform.offsetMin = new Vector2(10f, 2f);
			_text.rectTransform.offsetMax = new Vector2(-28f, -2f);
		}
	}

	private static Transform FindDeepChild(Transform _parent, string _name)
	{
		if (_parent == null || string.IsNullOrEmpty(_name))
			return null;

		for (int i = 0; i < _parent.childCount; i++)
		{
			Transform child = _parent.GetChild(i);
			if (child.name == _name)
				return child;
			Transform nested = FindDeepChild(child, _name);
			if (nested != null)
				return nested;
		}

		return null;
	}

	private void SyncPresetDropdownReferences()
	{
		MissionPrepPresetCaptionUi captionUi = GetComponent<MissionPrepPresetCaptionUi>();
		if (captionUi != null && m_PresetDropdown != null)
			captionUi.SetPresetDropdown(m_PresetDropdown);
	}
	#endregion
}
