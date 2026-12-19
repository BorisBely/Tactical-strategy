#if UNITY_EDITOR
using System.Collections;
using System.IO;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class PauseMenuPlayModeTests
{
	private const string c_CatalogPath = "Assets/GameData/Catalogs/GameDataCatalog.asset";
	private const string c_DefaultsPath = "Assets/GameData/Profile/NewGameDefaults.asset";

	private GameDataCatalog m_Catalog;
	private NewGameDefaults m_Defaults;
	private string m_TempRoot;
	private GameObject m_ServiceObject;
	private GameProfileService m_Service;
	private GameObject m_CaptureObject;
	private CampProfileCaptureService m_Capture;
	private PauseMenuController m_Menu;
	private int m_ReloadCount;
	private int m_QuitCount;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		ProfileRecoveryState.Reset();
		GamePauseState.ResetAll();

		if (GameProfileService.Instance != null)
		{
			Object.Destroy(GameProfileService.Instance.gameObject);
			yield return null;
		}

		m_Catalog = AssetDatabase.LoadAssetAtPath<GameDataCatalog>(c_CatalogPath);
		m_Defaults = AssetDatabase.LoadAssetAtPath<NewGameDefaults>(c_DefaultsPath);
		Assert.That(m_Catalog, Is.Not.Null);
		Assert.That(m_Defaults, Is.Not.Null);

		m_TempRoot = Path.Combine(
			Path.GetTempPath(),
			"MyProject001_PauseMenuPlayModeTests",
			System.Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(m_TempRoot);

		m_ServiceObject = new GameObject("PauseMenuTestProfileService");
		m_Service = m_ServiceObject.AddComponent<GameProfileService>();
		m_Service.Configure(m_Catalog, m_Defaults, m_TempRoot);
		NewGameProfileResult created = m_Service.CreateNewGame("slot_a", "Alpha");
		Assert.That(created.Success, Is.True, created.Error);
		Assert.That(m_Service.SaveNow(), Is.True);

		m_CaptureObject = new GameObject("PauseMenuTestCapture");
		m_Capture = m_CaptureObject.AddComponent<CampProfileCaptureService>();
		m_Capture.Configure(m_Service, null, m_Catalog, 0.75f);

		m_ReloadCount = 0;
		m_QuitCount = 0;
		m_Menu = PauseMenuController.Instance;
		Assert.That(m_Menu, Is.Not.Null);
		if (PauseMenuController.IsPaused)
			m_Menu.ToggleMenuPause();
		m_Menu.SetTestPlatformActions(() => m_ReloadCount++, () => m_QuitCount++);
		yield return null;
	}

	[UnityTearDown]
	public IEnumerator TearDown()
	{
		if (m_Menu != null)
		{
			m_Menu.SetTestPlatformActions(null, null);
			if (PauseMenuController.IsPaused)
				m_Menu.ToggleMenuPause();
		}

		GamePauseState.ResetAll();
		ProfileRecoveryState.Reset();

		if (m_CaptureObject != null)
			Object.Destroy(m_CaptureObject);
		if (m_ServiceObject != null)
			Object.Destroy(m_ServiceObject);
		yield return null;

		m_Capture = null;
		m_CaptureObject = null;
		m_Service = null;
		m_ServiceObject = null;

		try
		{
			if (!string.IsNullOrWhiteSpace(m_TempRoot) && Directory.Exists(m_TempRoot))
				Directory.Delete(m_TempRoot, true);
		}
		catch
		{
		}
	}

	[UnityTest]
	public IEnumerator PauseMenu_MainButtons_HaveRequiredOrder_AndContinueUnpauses()
	{
		m_Menu.ToggleMenuPause();
		yield return null;

		Assert.That(PauseMenuController.IsPaused, Is.True);
		Assert.That(Time.timeScale, Is.EqualTo(0f));
		Assert.That(GetLabel(m_Menu.ContinueButton), Is.EqualTo(LocalizationManager.Get("pause.menu.continue", "Продолжить")));
		Assert.That(GetLabel(m_Menu.SaveButton), Is.EqualTo(LocalizationManager.Get("pause.menu.save", "Сохранить")));
		Assert.That(GetLabel(m_Menu.LoadButton), Is.EqualTo(LocalizationManager.Get("pause.menu.load", "Загрузить")));
		Assert.That(GetLabel(m_Menu.NewGameButton), Is.EqualTo(LocalizationManager.Get("pause.menu.new_game", "Новая игра")));
		Assert.That(GetLabel(m_Menu.SettingsButton), Is.EqualTo(LocalizationManager.Get("pause.menu.settings", "Настройки")));
		Assert.That(GetLabel(m_Menu.ExitButton), Is.EqualTo(LocalizationManager.Get("pause.menu.exit", "Выйти из игры")));

		Assert.That(m_Menu.ContinueButton.transform.GetSiblingIndex(), Is.LessThan(m_Menu.SaveButton.transform.GetSiblingIndex()));
		Assert.That(m_Menu.SaveButton.transform.GetSiblingIndex(), Is.LessThan(m_Menu.LoadButton.transform.GetSiblingIndex()));
		Assert.That(m_Menu.LoadButton.transform.GetSiblingIndex(), Is.LessThan(m_Menu.NewGameButton.transform.GetSiblingIndex()));
		Assert.That(m_Menu.NewGameButton.transform.GetSiblingIndex(), Is.LessThan(m_Menu.SettingsButton.transform.GetSiblingIndex()));
		Assert.That(m_Menu.SettingsButton.transform.GetSiblingIndex(), Is.LessThan(m_Menu.ExitButton.transform.GetSiblingIndex()));

		Assert.That(m_Menu.SaveButton.interactable, Is.True);
		Assert.That(m_Menu.LoadButton.interactable, Is.True);
		Assert.That(m_Menu.NewGameButton.interactable, Is.True);

		m_Menu.ContinueButton.onClick.Invoke();
		yield return null;
		Assert.That(PauseMenuController.IsPaused, Is.False);
		Assert.That(Time.timeScale, Is.EqualTo(1f));
	}

	[UnityTest]
	public IEnumerator PauseMenu_SettingsStub_BackAndEscapeReturnToMainBeforeClosing()
	{
		m_Menu.ToggleMenuPause();
		yield return null;

		m_Menu.SettingsButton.onClick.Invoke();
		Assert.That(m_Menu.TitleText.text, Is.EqualTo(LocalizationManager.Get("pause.settings.title", "Настройки")));
		Assert.That(m_Menu.SettingsBackButton.gameObject.activeInHierarchy, Is.True);
		Assert.That(m_Menu.SettingsBackButton.interactable, Is.True);

		m_Menu.HandleEscape();
		Assert.That(PauseMenuController.IsPaused, Is.True);
		Assert.That(m_Menu.TitleText.text, Is.EqualTo(LocalizationManager.Get("pause.title", "Пауза")));

		m_Menu.SettingsButton.onClick.Invoke();
		Assert.That(m_Menu.SettingsBackButton.gameObject.activeInHierarchy, Is.True);
		m_Menu.SettingsBackButton.onClick.Invoke();
		Assert.That(PauseMenuController.IsPaused, Is.True);
		Assert.That(m_Menu.TitleText.text, Is.EqualTo(LocalizationManager.Get("pause.title", "Пауза")));

		m_Menu.HandleEscape();
		Assert.That(PauseMenuController.IsPaused, Is.False);
	}

	[UnityTest]
	public IEnumerator PauseMenu_Save_WritesCurrentSlot_AndBlockedSaveDisablesButton()
	{
		m_Service.ActiveProfile.meta.displayName = "Alpha Edited";
		m_Menu.ToggleMenuPause();
		yield return null;

		m_Menu.SaveButton.onClick.Invoke();
		Assert.That(m_Menu.TitleText.text, Is.EqualTo(LocalizationManager.Get("pause.save.title", "Сохранить игру")));
		Assert.That(m_Menu.SlotRowCount, Is.EqualTo(2));
		int alphaRow = FindSlotRow(m_Menu, "Alpha");
		Assert.That(alphaRow, Is.GreaterThanOrEqualTo(0));
		m_Menu.GetSlotSelectButton(alphaRow).onClick.Invoke();
		yield return null;
		Assert.That(m_Menu.StatusText.text, Is.EqualTo(LocalizationManager.Get("pause.status.saved", "Сохранено")));
		Assert.That(m_Menu.TitleText.text, Is.EqualTo(LocalizationManager.Get("pause.title", "Пауза")));
		Assert.That(PauseMenuController.IsPaused, Is.True);
		Assert.That(m_Service.ActiveProfile.profileId, Is.EqualTo("slot_a"));
		ProfileLoadResult saved = m_Service.Storage.Load("slot_a");
		Assert.That(saved.Success, Is.True, saved.Error);
		Assert.That(saved.Profile.meta.displayName, Is.EqualTo("Alpha Edited"));

		m_Menu.ToggleMenuPause();
		ProfileRecoveryState.SetLoadInfo(true, "blocked-for-test");
		m_Menu.ToggleMenuPause();
		yield return null;

		Assert.That(m_Menu.SaveButton.interactable, Is.False);
		Assert.That(m_Menu.StatusText.text, Is.EqualTo(ProfileRecoveryState.BlockReason));
		Assert.That(m_Menu.LoadButton.interactable, Is.True);
		Assert.That(m_Menu.NewGameButton.interactable, Is.True);
	}

	[UnityTest]
	public IEnumerator PauseMenu_SavePicker_NewSlotAndOverwriteOther_SwitchCurrentSlotAndKeepSource()
	{
		const string copiedCallsign = "SavedCopy_9137";
		string sourceUnitId = m_Service.ActiveProfile.units[0].unitId;
		m_Service.ActiveProfile.units[0].callsign = copiedCallsign;
		m_Menu.ToggleMenuPause();
		yield return null;

		m_Menu.SaveButton.onClick.Invoke();
		Assert.That(m_Menu.TitleText.text, Is.EqualTo(LocalizationManager.Get("pause.save.title", "Сохранить игру")));
		Assert.That(m_Menu.SlotRowCount, Is.EqualTo(2));
		string newSlotName = new PauseMenuSessionActions().BuildNewSlotName(m_Service);
		int newRow = FindSlotRow(m_Menu, newSlotName);
		Assert.That(newRow, Is.GreaterThanOrEqualTo(0));
		m_Menu.GetSlotSelectButton(newRow).onClick.Invoke();

		Assert.That(m_Menu.IsConfirmOpen, Is.False);
		Assert.That(m_Menu.TitleText.text, Is.EqualTo(LocalizationManager.Get("pause.title", "Пауза")));
		Assert.That(m_Menu.StatusText.text, Does.Contain(LocalizationManager.Get("pause.status.saved", "Сохранено")));
		Assert.That(PauseMenuController.IsPaused, Is.True);
		Assert.That(m_ReloadCount, Is.EqualTo(0));
		string newSlotId = m_Service.ActiveProfile.profileId;
		Assert.That(newSlotId, Is.Not.EqualTo("slot_a"));
		Assert.That(m_Service.Storage.LoadActiveProfileId(), Is.EqualTo(newSlotId));
		Assert.That(m_Service.ActiveProfile.meta.displayName, Is.EqualTo(newSlotName));
		ProfileLoadResult newSlotReload = m_Service.Storage.Load(newSlotId);
		Assert.That(newSlotReload.Success, Is.True, newSlotReload.Error);
		Assert.That(newSlotReload.Profile.meta.displayName, Is.EqualTo(newSlotName));
		Assert.That(newSlotReload.Profile.units[0].callsign, Is.EqualTo(copiedCallsign));
		ProfileLoadResult sourceAfterNewSlot = m_Service.Storage.Load("slot_a");
		Assert.That(sourceAfterNewSlot.Success, Is.True, sourceAfterNewSlot.Error);
		Assert.That(sourceAfterNewSlot.Profile.units[0].callsign, Is.Not.EqualTo(copiedCallsign));

		const string resavedCallsign = "SavedCopy_Resave_9137";
		m_Service.ActiveProfile.units[0].callsign = resavedCallsign;
		m_Menu.SaveButton.onClick.Invoke();
		Assert.That(m_Menu.SlotRowCount, Is.EqualTo(3));
		int resaveRow = FindSlotRow(m_Menu, newSlotName);
		Assert.That(resaveRow, Is.GreaterThanOrEqualTo(0));
		m_Menu.GetSlotSelectButton(resaveRow).onClick.Invoke();
		Assert.That(m_Menu.IsConfirmOpen, Is.False);
		Assert.That(m_Menu.StatusText.text, Is.EqualTo(LocalizationManager.Get("pause.status.saved", "Сохранено")));
		Assert.That(PauseMenuController.IsPaused, Is.True);
		Assert.That(m_ReloadCount, Is.EqualTo(0));
		Assert.That(m_Service.ActiveProfile.profileId, Is.EqualTo(newSlotId));
		Assert.That(m_Service.Storage.LoadActiveProfileId(), Is.EqualTo(newSlotId));
		Assert.That(m_Service.Storage.HasBackup(newSlotId), Is.True);
		ProfileLoadResult newSlotResaved = m_Service.Storage.Load(newSlotId);
		Assert.That(newSlotResaved.Success, Is.True, newSlotResaved.Error);
		Assert.That(newSlotResaved.Profile.units[0].callsign, Is.EqualTo(resavedCallsign));

		m_Menu.SaveButton.onClick.Invoke();
		Assert.That(m_Menu.SlotRowCount, Is.EqualTo(3));
		int alphaRow = FindSlotRow(m_Menu, "Alpha");
		Assert.That(alphaRow, Is.GreaterThanOrEqualTo(0));
		m_Menu.GetSlotSelectButton(alphaRow).onClick.Invoke();
		Assert.That(m_Menu.IsConfirmOpen, Is.True);
		m_Menu.ConfirmAcceptButton.onClick.Invoke();

		Assert.That(PauseMenuController.IsPaused, Is.True);
		Assert.That(m_ReloadCount, Is.EqualTo(0));
		Assert.That(m_Service.ActiveProfile.profileId, Is.EqualTo("slot_a"));
		Assert.That(m_Service.ActiveProfile.meta.displayName, Is.EqualTo("Alpha"));
		Assert.That(m_Service.Storage.LoadActiveProfileId(), Is.EqualTo("slot_a"));
		Assert.That(m_Service.Storage.HasBackup("slot_a"), Is.True);
		ProfileLoadResult overwritten = m_Service.Storage.Load("slot_a");
		Assert.That(overwritten.Success, Is.True, overwritten.Error);
		Assert.That(overwritten.Profile.units[0].callsign, Is.EqualTo(resavedCallsign));
		ProfileLoadResult newSlotAfterOverwrite = m_Service.Storage.Load(newSlotId);
		Assert.That(newSlotAfterOverwrite.Success, Is.True, newSlotAfterOverwrite.Error);
		Assert.That(newSlotAfterOverwrite.Profile.units[0].callsign, Is.EqualTo(resavedCallsign));
		Assert.That(newSlotAfterOverwrite.Profile.units[0].unitId, Is.EqualTo(sourceUnitId));
	}

	[UnityTest]
	public IEnumerator PauseMenu_LoadList_ConfirmLoadsSlot_AndResetsPauseBeforeReload()
	{
		m_Capture.SaveNow();
		Assert.That(m_Service.CreateNewGame("slot_b", "Beta").Success, Is.True);
		Assert.That(m_Capture.SaveNow(), Is.True);
		ProfileLoadResult backToFirst = m_Service.LoadProfile("slot_a");
		Assert.That(backToFirst.Success, Is.True, backToFirst.Error);
		Assert.That(m_Service.ActiveProfile.profileId, Is.EqualTo("slot_a"));

		GamePauseState.SetTacticalPaused(true);
		m_Menu.ToggleMenuPause();
		yield return null;
		m_Menu.LoadButton.onClick.Invoke();
		Assert.That(m_Menu.TitleText.text, Is.EqualTo(LocalizationManager.Get("pause.load.title", "Загрузить сохранение")));
		Assert.That(m_Menu.SlotRowCount, Is.EqualTo(2));

		int betaRow = FindSlotRow(m_Menu, "Beta");
		Assert.That(betaRow, Is.GreaterThanOrEqualTo(0));
		m_Menu.GetSlotSelectButton(betaRow).onClick.Invoke();
		Assert.That(m_Menu.IsConfirmOpen, Is.True);

		m_Menu.ConfirmCancelButton.onClick.Invoke();
		Assert.That(m_Menu.IsConfirmOpen, Is.False);
		Assert.That(PauseMenuController.IsPaused, Is.True);
		Assert.That(m_ReloadCount, Is.EqualTo(0));
		Assert.That(m_Service.ActiveProfile.profileId, Is.EqualTo("slot_a"));
		Assert.That(m_Menu.TitleText.text, Is.EqualTo(LocalizationManager.Get("pause.load.title", "Загрузить сохранение")));

		m_Menu.GetSlotSelectButton(betaRow).onClick.Invoke();
		Assert.That(m_Menu.IsConfirmOpen, Is.True);
		m_Menu.ConfirmAcceptButton.onClick.Invoke();

		Assert.That(m_ReloadCount, Is.EqualTo(1));
		Assert.That(PauseMenuController.IsPaused, Is.False);
		Assert.That(Time.timeScale, Is.EqualTo(1f));
		Assert.That(GamePauseState.IsTacticalPaused, Is.False);
		Assert.That(m_Service.ActiveProfile.profileId, Is.EqualTo("slot_b"));
		Assert.That(m_Service.Storage.LoadActiveProfileId(), Is.EqualTo("slot_b"));
	}

	[UnityTest]
	public IEnumerator PauseMenu_LoadList_DeletesOnlyNonCurrentSlot()
	{
		Assert.That(m_Service.CreateNewGame("slot_b", "Beta").Success, Is.True);
		Assert.That(m_Service.SaveNow(), Is.True);
		Assert.That(m_Service.LoadProfile("slot_a").Success, Is.True);

		m_Menu.ToggleMenuPause();
		yield return null;
		m_Menu.LoadButton.onClick.Invoke();
		Assert.That(m_Menu.SlotRowCount, Is.EqualTo(2));

		int alphaRow = FindSlotRow(m_Menu, "Alpha");
		int betaRow = FindSlotRow(m_Menu, "Beta");
		Assert.That(alphaRow, Is.GreaterThanOrEqualTo(0));
		Assert.That(betaRow, Is.GreaterThanOrEqualTo(0));
		Button alphaDelete = m_Menu.GetSlotDeleteButton(alphaRow);
		Button betaDelete = m_Menu.GetSlotDeleteButton(betaRow);
		Assert.That(alphaDelete, Is.Not.Null);
		Assert.That(alphaDelete.interactable, Is.False);
		Assert.That(alphaDelete.transform.GetSiblingIndex(),
			Is.GreaterThan(m_Menu.GetSlotSelectButton(alphaRow).transform.GetSiblingIndex()));
		Assert.That(betaDelete, Is.Not.Null);
		Assert.That(betaDelete.interactable, Is.True);
		Assert.That(betaDelete.transform.GetSiblingIndex(),
			Is.GreaterThan(m_Menu.GetSlotSelectButton(betaRow).transform.GetSiblingIndex()));

		m_Menu.GetSlotDeleteButton(betaRow).onClick.Invoke();
		Assert.That(m_Menu.IsConfirmOpen, Is.True);
		m_Menu.ConfirmAcceptButton.onClick.Invoke();

		Assert.That(m_Service.Storage.HasProfile("slot_b"), Is.False);
		Assert.That(m_Service.ActiveProfile.profileId, Is.EqualTo("slot_a"));
		Assert.That(m_Menu.SlotRowCount, Is.EqualTo(1));
		Assert.That(m_Menu.GetSlotDeleteButton(FindSlotRow(m_Menu, "Alpha")), Is.Not.Null);
		Assert.That(PauseMenuController.IsPaused, Is.True);
		Assert.That(m_ReloadCount, Is.EqualTo(0));
		Assert.That(m_Menu.SlotsStatusText.text, Is.EqualTo(LocalizationManager.Get("pause.status.slot_deleted", "Слот удалён")));
	}

	[UnityTest]
	public IEnumerator PauseMenu_NewGame_CreatesNewSlotsDirectlyWithoutSlotPicker()
	{
		m_Menu.ToggleMenuPause();
		yield return null;
		m_Menu.NewGameButton.onClick.Invoke();
		Assert.That(m_Menu.IsConfirmOpen, Is.True);
		Assert.That(m_Menu.TitleText.text, Is.EqualTo(LocalizationManager.Get("pause.title", "Пауза")));
		m_Menu.ConfirmAcceptButton.onClick.Invoke();

		Assert.That(m_ReloadCount, Is.EqualTo(1));
		Assert.That(PauseMenuController.IsPaused, Is.False);
		Assert.That(Time.timeScale, Is.EqualTo(1f));
		string firstCreatedId = m_Service.ActiveProfile.profileId;
		string expectedFirstName = string.Format(
			System.Globalization.CultureInfo.InvariantCulture,
			LocalizationManager.Get("pause.slot.new_name_format", "Кампания {0}"),
			1);
		Assert.That(firstCreatedId, Is.Not.EqualTo("slot_a"));
		Assert.That(firstCreatedId, Is.Not.Empty);
		Assert.That(m_Service.ActiveProfile.meta.displayName, Is.EqualTo(expectedFirstName));
		Assert.That(m_Service.ActiveProfile.units.Count, Is.EqualTo(24));
		Assert.That(m_Service.Storage.HasProfile(firstCreatedId), Is.True);
		Assert.That(m_Service.Storage.HasProfile("slot_a"), Is.True);

		m_Menu.ToggleMenuPause();
		yield return null;
		m_Menu.NewGameButton.onClick.Invoke();
		Assert.That(m_Menu.IsConfirmOpen, Is.True);
		Assert.That(m_Menu.TitleText.text, Is.EqualTo(LocalizationManager.Get("pause.title", "Пауза")));
		m_Menu.ConfirmAcceptButton.onClick.Invoke();

		Assert.That(m_ReloadCount, Is.EqualTo(2));
		Assert.That(PauseMenuController.IsPaused, Is.False);
		string secondCreatedId = m_Service.ActiveProfile.profileId;
		string expectedSecondName = string.Format(
			System.Globalization.CultureInfo.InvariantCulture,
			LocalizationManager.Get("pause.slot.new_name_format", "Кампания {0}"),
			2);
		Assert.That(secondCreatedId, Is.Not.EqualTo(firstCreatedId));
		Assert.That(secondCreatedId, Is.Not.EqualTo("slot_a"));
		Assert.That(m_Service.ActiveProfile.meta.displayName, Is.EqualTo(expectedSecondName));
		Assert.That(m_Service.Storage.HasProfile(firstCreatedId), Is.True);
		Assert.That(m_Service.Storage.HasProfile(secondCreatedId), Is.True);
	}

	[UnityTest]
	public IEnumerator PauseMenu_OutsideCamp_DisablesProfileActions_AndExitRequiresConfirmation()
	{
		Object.Destroy(m_CaptureObject);
		m_CaptureObject = null;
		m_Capture = null;
		yield return null;

		m_Menu.ToggleMenuPause();
		yield return null;

		Assert.That(m_Menu.SaveButton.interactable, Is.False);
		Assert.That(m_Menu.LoadButton.interactable, Is.False);
		Assert.That(m_Menu.NewGameButton.interactable, Is.False);
		Assert.That(m_Menu.ContinueButton.interactable, Is.True);
		Assert.That(m_Menu.SettingsButton.interactable, Is.True);
		Assert.That(m_Menu.ExitButton.interactable, Is.True);
		Assert.That(m_Menu.StatusText.text, Is.EqualTo(LocalizationManager.Get("pause.status.camp_only", "Сохранение и загрузка доступны в лагере")));

		m_Menu.ExitButton.onClick.Invoke();
		Assert.That(m_Menu.IsConfirmOpen, Is.True);
		Assert.That(m_QuitCount, Is.EqualTo(0));
		m_Menu.ConfirmCancelButton.onClick.Invoke();
		Assert.That(m_Menu.IsConfirmOpen, Is.False);
		Assert.That(m_QuitCount, Is.EqualTo(0));
		Assert.That(PauseMenuController.IsPaused, Is.True);

		m_Menu.ExitButton.onClick.Invoke();
		m_Menu.ConfirmAcceptButton.onClick.Invoke();
		Assert.That(m_QuitCount, Is.EqualTo(1));
	}

	private static string GetLabel(Button _button)
	{
		TextMeshProUGUI label = FindChildByName<TextMeshProUGUI>(_button.transform, "Label");
		return label != null ? label.text : null;
	}

	private static int FindSlotRow(PauseMenuController _menu, string _title)
	{
		for (int i = 0; i < _menu.SlotRowCount; i++)
		{
			Button button = _menu.GetSlotSelectButton(i);
			if (button == null)
				continue;
			TextMeshProUGUI name = FindChildByName<TextMeshProUGUI>(button.transform, "SlotName");
			if (name != null && name.text == _title)
				return i;
		}

		return -1;
	}

	private static T FindChildByName<T>(Transform _root, string _name) where T : Component
	{
		T[] components = _root.GetComponentsInChildren<T>(true);
		for (int i = 0; i < components.Length; i++)
		{
			if (components[i] != null && components[i].gameObject.name == _name)
				return components[i];
		}

		return null;
	}
}
#endif
