using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DefaultExecutionOrder(-900)]
[DisallowMultipleComponent]
public sealed partial class PauseMenuController : MonoBehaviour
{
	#region Constants
	private static readonly CommandHint[] s_CommandHints =
	{
		new CommandHint("pause.help.lmb"),
		new CommandHint("pause.help.ctrl_lmb"),
		new CommandHint("pause.help.rmb"),
		new CommandHint("pause.help.shift_rmb"),
		new CommandHint("pause.help.sprint"),
		new CommandHint("pause.help.double_rmb"),
		new CommandHint("pause.help.e"),
		new CommandHint("pause.help.z"),
		new CommandHint("pause.help.c"),
		new CommandHint("pause.help.f"),
		new CommandHint("pause.help.r"),
		new CommandHint("pause.help.t"),
		new CommandHint("pause.help.v"),
		new CommandHint("pause.help.i"),
		new CommandHint("pause.help.u"),
		new CommandHint("pause.help.h"),
		new CommandHint("pause.help.camera"),
		new CommandHint("pause.help.ctrl_click_inventory"),
		new CommandHint("pause.help.l"),
		new CommandHint("pause.help.esc"),
	};
	#endregion

	#region Private Fields
	private static PauseMenuController s_Instance;

	private readonly PauseMenuSessionActions m_SessionActions = new PauseMenuSessionActions();
	private readonly List<ProfileSlotInfo> m_VisibleSlots = new List<ProfileSlotInfo>();
	private GameProfileService m_ProfileService;
	private CampProfileCaptureService m_CaptureService;
	private PauseMenuView m_ActiveView = PauseMenuView.Main;
	private PauseMenuSlotPickerMode m_SlotPickerMode = PauseMenuSlotPickerMode.Load;
	private Action m_ConfirmAction;
	private bool m_ConfirmOpen;
	private Action m_TestSceneReload;
	private Action m_TestQuit;
	#endregion

	#region Public Properties
	public static bool IsPaused { get; private set; }
	#endregion

	#region Internal Properties
	internal static PauseMenuController Instance => s_Instance;
	internal Button ContinueButton => m_ContinueButton;
	internal Button SaveButton => m_SaveButton;
	internal Button LoadButton => m_LoadButton;
	internal Button NewGameButton => m_NewGameButton;
	internal Button SettingsButton => m_SettingsButton;
	internal Button ExitButton => m_ExitButton;
	internal Button BackButton => m_BackButton;
	internal Button SettingsBackButton => m_SettingsBackButton;
	internal Button ConfirmAcceptButton => m_ConfirmAcceptButton;
	internal Button ConfirmCancelButton => m_ConfirmCancelButton;
	internal TextMeshProUGUI StatusText => m_StatusText;
	internal TextMeshProUGUI SlotsStatusText => m_SlotsStatusText;
	internal TextMeshProUGUI TitleText => m_TitleText;
	internal bool IsConfirmOpen => m_ConfirmOpen;
	internal int SlotRowCount => m_SlotRowButtons.Count;
	#endregion

	#region Bootstrap
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	private static void Bootstrap()
	{
		if (s_Instance != null)
			return;

		if (!PlayModeSingleton.CanSpawn)
			return;

		GameObject root = new GameObject(nameof(PauseMenuController));
		s_Instance = root.AddComponent<PauseMenuController>();
	}
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (s_Instance != null && s_Instance != this)
		{
			Destroy(gameObject);
			return;
		}

		s_Instance = this;
		DontDestroyOnLoad(gameObject);

		BuildUiIfNeeded();
		SetPaused(false, false);
	}

	private void OnEnable()
	{
		LocalizationManager.LanguageChanged += HandleLanguageChanged;
	}

	private void OnDisable()
	{
		LocalizationManager.LanguageChanged -= HandleLanguageChanged;
	}

	private void OnDestroy()
	{
		LocalizationManager.LanguageChanged -= HandleLanguageChanged;
		if (s_Instance == this)
			s_Instance = null;

		if (IsPaused)
			GamePauseState.SetMenuPaused(false);

		IsPaused = false;
	}
	#endregion

	#region Internal Methods
	internal void ToggleMenuPause()
	{
		SetPaused(!IsPaused, true);
	}

	internal void HandleEscape()
	{
		if (!IsPaused)
		{
			SetPaused(true, true);
			return;
		}

		if (m_ConfirmOpen)
		{
			HideConfirm();
			return;
		}

		if (m_ActiveView != PauseMenuView.Main)
		{
			ShowMainView();
			return;
		}

		SetPaused(false, false);
	}

	internal void SetTestPlatformActions(Action _reloadScene, Action _quitApplication)
	{
		m_TestSceneReload = _reloadScene;
		m_TestQuit = _quitApplication;
	}

	internal Button GetSlotSelectButton(int _index)
	{
		return _index >= 0 && _index < m_SlotRowButtons.Count ? m_SlotRowButtons[_index] : null;
	}

	internal Button GetSlotDeleteButton(int _index)
	{
		return _index >= 0 && _index < m_SlotDeleteButtons.Count ? m_SlotDeleteButtons[_index] : null;
	}
	#endregion

	#region Private Methods
	private void SetPaused(bool _paused, bool _refreshTexts)
	{
		if (_paused)
		{
			ResolveSessionServices();
			HideConfirm();
			m_ActiveView = PauseMenuView.Main;
			m_StatusOverride = null;
			m_StatusOverrideIsError = false;
		}

		IsPaused = _paused;
		GamePauseState.SetMenuPaused(_paused);
		TacticalPauseController.NotifyMenuPauseChanged(_paused);

		if (_paused)
			RtsUnitSelectionManager.Instance?.AbortActivePointerGestures();

		if (m_RootPanel != null)
			m_RootPanel.SetActive(_paused);

		if (!_paused)
			return;

		EnsureEventSystem();
		ApplyViewVisibility(PauseMenuView.Main);
		if (_refreshTexts)
			RefreshTexts();
		RefreshMainState(null, false);
	}

	private void ResolveSessionServices()
	{
		m_ProfileService = GameProfileService.Instance;
		if (m_ProfileService == null)
			m_ProfileService = FindAnyObjectByType<GameProfileService>(FindObjectsInactive.Include);

		m_CaptureService = FindAnyObjectByType<CampProfileCaptureService>(FindObjectsInactive.Exclude);
	}

	private void HandleContinueClicked()
	{
		SetPaused(false, false);
	}

	private void HandleSaveClicked()
	{
		ResolveSessionServices();
		if (!m_SessionActions.CanUseProfileActions(m_ProfileService, m_CaptureService, out string reason))
		{
			RefreshMainState(reason, true);
			return;
		}

		if (ProfileRecoveryState.IsSaveBlocked)
		{
			string blockReason = ProfileRecoveryState.BlockReason;
			RefreshMainState(string.IsNullOrWhiteSpace(blockReason)
				? LocalizationManager.Get("pause.status.save_failed", "Не удалось сохранить")
				: blockReason, true);
			return;
		}

		OpenSlotPicker(PauseMenuSlotPickerMode.Save);
	}

	private void HandleLoadClicked()
	{
		ResolveSessionServices();
		if (!m_SessionActions.CanUseProfileActions(m_ProfileService, m_CaptureService, out string reason))
		{
			RefreshMainState(reason, true);
			return;
		}

		OpenSlotPicker(PauseMenuSlotPickerMode.Load);
	}

	private void HandleNewGameClicked()
	{
		ResolveSessionServices();
		if (!m_SessionActions.CanUseProfileActions(m_ProfileService, m_CaptureService, out string reason))
		{
			RefreshMainState(reason, true);
			return;
		}

		RequestNewGameSlot();
	}

	private void HandleSettingsClicked()
	{
		ShowSettingsStub();
	}

	private void HandleExitClicked()
	{
		m_StatusOverride = null;
		ShowConfirm(
			"pause.confirm.exit.title",
			"Выйти из игры?",
			LocalizationManager.Get("pause.confirm.exit.body", "Несохранённые изменения будут потеряны."),
			"pause.confirm.exit.accept",
			"Выйти без сохранения",
			HandleExitConfirmed);
	}

	private void HandleBackClicked()
	{
		ShowMainView();
	}

	private void RequestLoadSlot(ProfileSlotInfo _slot)
	{
		if (_slot == null)
			return;

		string body = string.Format(
			System.Globalization.CultureInfo.InvariantCulture,
			LocalizationManager.Get(
				"pause.confirm.load.body_format",
				"Слот «{0}» ({1}) будет загружен. Несохранённые изменения текущей игры будут потеряны."),
			_slot.DisplayName,
			m_SessionActions.FormatSavedAt(_slot));
		string slotId = _slot.ProfileId;
		ShowConfirm(
			"pause.confirm.load.title",
			"Загрузить сохранение?",
			body,
			"pause.confirm.load.accept",
			"Загрузить",
			() => ExecuteLoadSlot(slotId));
	}

	private void ExecuteLoadSlot(string _slotId)
	{
		PauseMenuOperationResult result = m_SessionActions.TryLoad(m_ProfileService, _slotId);
		if (!result.Success)
		{
			RefreshSlotPicker(result.Message, true);
			return;
		}

		CompleteProfileTransition();
	}

	private void RequestNewGameSlot()
	{
		string slotName = m_SessionActions.BuildNewSlotName(m_ProfileService);
		string body = string.Format(
			System.Globalization.CultureInfo.InvariantCulture,
			LocalizationManager.Get(
				"pause.confirm.new.body_format",
				"Будет создан слот «{0}». Несохранённые изменения текущей игры будут потеряны."),
			slotName);
		ShowConfirm(
			"pause.confirm.new.title",
			"Начать новую игру?",
			body,
			"pause.confirm.new.accept",
			"Начать",
			() => ExecuteNewGameSlot(null));
	}

	private void RequestSaveNewSlot()
	{
		ExecuteSaveSlot(null);
	}

	private void RequestSaveSlot(ProfileSlotInfo _slot)
	{
		if (_slot == null)
			return;

		string activeId = GetActiveProfileId();
		if (!string.IsNullOrEmpty(activeId) &&
		    string.Equals(_slot.ProfileId, activeId, StringComparison.Ordinal))
		{
			ExecuteSaveSlot(_slot);
			return;
		}

		string body = string.Format(
			System.Globalization.CultureInfo.InvariantCulture,
			LocalizationManager.Get(
				"pause.confirm.save_overwrite.body_format",
				"Слот «{0}» будет заменён текущим сохранением. Прежние данные слота останутся в резервной копии."),
			_slot.DisplayName);
		ProfileSlotInfo target = _slot;
		ShowConfirm(
			"pause.confirm.overwrite.title",
			"Перезаписать слот?",
			body,
			"pause.confirm.overwrite.accept",
			"Перезаписать",
			() => ExecuteSaveSlot(target));
	}

	private void ExecuteSaveSlot(ProfileSlotInfo _slot)
	{
		PauseMenuOperationResult result = m_SessionActions.TrySaveToSlot(
			m_ProfileService,
			m_CaptureService,
			_slot);
		if (!result.Success)
		{
			RefreshSlotPicker(result.Message, true);
			return;
		}

		HideConfirm();
		ShowMainView();
		RefreshMainState(result.Message, false);
	}

	private void ExecuteNewGameSlot(ProfileSlotInfo _slotToOverwrite)
	{
		PauseMenuOperationResult result = m_SessionActions.TryCreateNewGame(m_ProfileService, m_CaptureService, _slotToOverwrite);
		if (!result.Success)
		{
			RefreshMainState(result.Message, true);
			return;
		}

		CompleteProfileTransition();
	}

	private void RequestDeleteSlot(ProfileSlotInfo _slot)
	{
		if (_slot == null)
			return;

		string body = string.Format(
			System.Globalization.CultureInfo.InvariantCulture,
			LocalizationManager.Get(
				"pause.confirm.delete.body_format",
				"Слот «{0}» будет удалён с диска. Это действие нельзя отменить."),
			_slot.DisplayName);
		string slotId = _slot.ProfileId;
		ShowConfirm(
			"pause.confirm.delete.title",
			"Удалить сохранение?",
			body,
			"pause.confirm.delete.accept",
			"Удалить",
			() => ExecuteDeleteSlot(slotId));
	}

	private void ExecuteDeleteSlot(string _slotId)
	{
		PauseMenuOperationResult result = m_SessionActions.TryDeleteSlot(
			m_ProfileService,
			_slotId,
			GetActiveProfileId());
		RefreshSlotPicker(result.Message, !result.Success);
	}

	private void HandleExitConfirmed()
	{
		if (m_TestQuit != null)
		{
			m_TestQuit();
			return;
		}

		QuitApplication();
	}

	private void HandleConfirmAccept()
	{
		Action action = m_ConfirmAction;
		HideConfirm();
		action?.Invoke();
	}

	private void HandleConfirmCancel()
	{
		HideConfirm();
	}

	private void CompleteProfileTransition()
	{
		HideConfirm();
		SetPaused(false, false);
		GamePauseState.ResetAll();
		TacticalPauseController.NotifyMenuPauseChanged(false);
		m_ActiveView = PauseMenuView.Main;

		if (m_TestSceneReload != null)
		{
			m_TestSceneReload();
			return;
		}

		ReloadActiveScene();
	}

	private static void ReloadActiveScene()
	{
		Scene active = SceneManager.GetActiveScene();
		if (!active.IsValid() || !active.isLoaded)
			return;

		if (active.buildIndex >= 0)
			SceneManager.LoadScene(active.buildIndex);
		else if (!string.IsNullOrWhiteSpace(active.path))
			SceneManager.LoadScene(active.path);
		else if (!string.IsNullOrWhiteSpace(active.name))
			SceneManager.LoadScene(active.name);
	}

	private static void QuitApplication()
	{
#if UNITY_EDITOR
		UnityEditor.EditorApplication.isPlaying = false;
#else
		Application.Quit();
#endif
	}

	private string GetActiveProfileId()
	{
		return m_ProfileService != null && m_ProfileService.ActiveProfile != null
			? m_ProfileService.ActiveProfile.profileId
			: null;
	}
	#endregion

	#region Nested Types
	private readonly struct CommandHint
	{
		public readonly string LocalizationKey;

		public CommandHint(string _localizationKey)
		{
			LocalizationKey = _localizationKey;
		}
	}

	private enum PauseMenuView
	{
		Main,
		LoadSlots,
		SaveSlots,
		Settings
	}

	private enum PauseMenuSlotPickerMode
	{
		Load,
		Save
	}
	#endregion
}
