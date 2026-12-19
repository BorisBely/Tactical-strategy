using System;
using System.Collections.Generic;
using System.Globalization;

public sealed class PauseMenuOperationResult
{
	public bool Success;
	public string Message;

	public static PauseMenuOperationResult Ok(string _message = null)
	{
		return new PauseMenuOperationResult { Success = true, Message = _message };
	}

	public static PauseMenuOperationResult Fail(string _message)
	{
		return new PauseMenuOperationResult { Success = false, Message = _message };
	}
}

public sealed class PauseMenuSessionActions
{
	#region Public Methods
	public bool CanUseProfileActions(
		GameProfileService _profileService,
		CampProfileCaptureService _captureService,
		out string _reason)
	{
		if (_captureService == null)
		{
			_reason = LocalizationManager.Get("pause.status.camp_only", "Сохранение и загрузка доступны в лагере");
			return false;
		}

		if (_profileService == null || !_profileService.HasActiveProfile)
		{
			_reason = LocalizationManager.Get("pause.status.no_active_profile", "Профиль не загружен");
			return false;
		}

		_reason = null;
		return true;
	}

	public List<ProfileSlotInfo> ListSlots(GameProfileService _profileService)
	{
		if (_profileService == null)
			return new List<ProfileSlotInfo>();

		List<ProfileSlotInfo> slots = _profileService.Storage.ListSlots();
		return slots ?? new List<ProfileSlotInfo>();
	}

	public string BuildNewSlotName(GameProfileService _profileService)
	{
		var existingNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<ProfileSlotInfo> slots = ListSlots(_profileService);
		for (int i = 0; i < slots.Count; i++)
		{
			if (!string.IsNullOrWhiteSpace(slots[i].DisplayName))
				existingNames.Add(slots[i].DisplayName.Trim());
		}

		string format = LocalizationManager.Get("pause.slot.new_name_format", "Кампания {0}");
		if (string.IsNullOrWhiteSpace(format) || !format.Contains("{0}"))
			format = "Кампания {0}";
		for (long index = 1; ; index++)
		{
			string candidate = string.Format(CultureInfo.InvariantCulture, format, index);
			if (!existingNames.Contains(candidate))
				return candidate;
		}
	}

	public PauseMenuOperationResult TrySave(
		GameProfileService _profileService,
		CampProfileCaptureService _captureService)
	{
		if (!CanUseProfileActions(_profileService, _captureService, out string reason))
			return PauseMenuOperationResult.Fail(reason);

		if (ProfileRecoveryState.IsSaveBlocked)
		{
			string blockReason = ProfileRecoveryState.BlockReason;
			return PauseMenuOperationResult.Fail(string.IsNullOrWhiteSpace(blockReason)
				? LocalizationManager.Get("pause.status.save_failed", "Не удалось сохранить")
				: blockReason);
		}

		if (!_captureService.SaveNow())
			return PauseMenuOperationResult.Fail(LocalizationManager.Get("pause.status.save_failed", "Не удалось сохранить"));

		return PauseMenuOperationResult.Ok(LocalizationManager.Get("pause.status.saved", "Сохранено"));
	}

	public PauseMenuOperationResult TrySaveToSlot(
		GameProfileService _profileService,
		CampProfileCaptureService _captureService,
		ProfileSlotInfo _slot)
	{
		if (!CanUseProfileActions(_profileService, _captureService, out string reason))
			return PauseMenuOperationResult.Fail(reason);

		if (ProfileRecoveryState.IsSaveBlocked)
		{
			string blockReason = ProfileRecoveryState.BlockReason;
			return PauseMenuOperationResult.Fail(string.IsNullOrWhiteSpace(blockReason)
				? LocalizationManager.Get("pause.status.save_failed", "Не удалось сохранить")
				: blockReason);
		}

		string activeId = _profileService.ActiveProfile != null ? _profileService.ActiveProfile.profileId : null;
		if (_slot != null && !string.IsNullOrWhiteSpace(_slot.ProfileId) &&
		    string.Equals(_slot.ProfileId, activeId, StringComparison.Ordinal))
		{
			return TrySave(_profileService, _captureService);
		}

		bool createNewSlot = _slot == null || string.IsNullOrWhiteSpace(_slot.ProfileId);
		string targetId = createNewSlot ? null : _slot.ProfileId;
		string displayName = createNewSlot ? BuildNewSlotName(_profileService) : _slot.DisplayName;
		if (!_captureService.SaveNowToSlot(targetId, displayName, out string error))
		{
			string detail = string.IsNullOrWhiteSpace(error) ? "unknown error" : error;
			return PauseMenuOperationResult.Fail(string.Format(
				CultureInfo.InvariantCulture,
				LocalizationManager.Get("pause.status.save_failed_format", "Не удалось сохранить: {0}"),
				detail));
		}

		string savedName = _profileService.ActiveProfile != null && _profileService.ActiveProfile.meta != null
			? _profileService.ActiveProfile.meta.displayName
			: displayName;
		return PauseMenuOperationResult.Ok(string.Format(
			CultureInfo.InvariantCulture,
			LocalizationManager.Get("pause.status.saved_to_format", "Сохранено: «{0}»"),
			savedName));
	}

	public PauseMenuOperationResult TryLoad(GameProfileService _profileService, string _slotId)
	{
		if (_profileService == null || !_profileService.HasActiveProfile)
			return PauseMenuOperationResult.Fail(LocalizationManager.Get("pause.status.no_active_profile", "Профиль не загружен"));

		if (string.IsNullOrWhiteSpace(_slotId))
			return PauseMenuOperationResult.Fail(LocalizationManager.Get("pause.status.load_failed", "Не удалось загрузить сохранение"));

		ProfileLoadResult loadResult = _profileService.LoadProfile(_slotId);
		if (!loadResult.Success)
		{
			string error = string.IsNullOrWhiteSpace(loadResult.Error) ? "unknown error" : loadResult.Error;
			return PauseMenuOperationResult.Fail(string.Format(
				CultureInfo.InvariantCulture,
				LocalizationManager.Get("pause.status.load_failed_format", "Не удалось загрузить: {0}"),
				error));
		}

		return PauseMenuOperationResult.Ok();
	}

	public PauseMenuOperationResult TryCreateNewGame(
		GameProfileService _profileService,
		CampProfileCaptureService _captureService,
		ProfileSlotInfo _slotToOverwrite)
	{
		if (!CanUseProfileActions(_profileService, _captureService, out string reason))
			return PauseMenuOperationResult.Fail(reason);

		NewGameProfileResult newGame;
		if (_slotToOverwrite != null && !string.IsNullOrWhiteSpace(_slotToOverwrite.ProfileId))
		{
			newGame = _profileService.CreateNewGame(_slotToOverwrite.ProfileId, _slotToOverwrite.DisplayName);
		}
		else
		{
			newGame = _profileService.CreateNewGame(null, BuildNewSlotName(_profileService));
		}

		if (!newGame.Success)
		{
			string error = string.IsNullOrWhiteSpace(newGame.Error) ? "unknown error" : newGame.Error;
			return PauseMenuOperationResult.Fail(string.Format(
				CultureInfo.InvariantCulture,
				LocalizationManager.Get("pause.status.new_failed_format", "Не удалось начать новую игру: {0}"),
				error));
		}

		return PauseMenuOperationResult.Ok();
	}

	public PauseMenuOperationResult TryDeleteSlot(
		GameProfileService _profileService,
		string _slotId,
		string _activeProfileId)
	{
		if (_profileService == null || !_profileService.HasActiveProfile)
			return PauseMenuOperationResult.Fail(LocalizationManager.Get("pause.status.no_active_profile", "Профиль не загружен"));

		if (string.IsNullOrWhiteSpace(_slotId))
			return PauseMenuOperationResult.Fail(LocalizationManager.Get("pause.status.delete_failed", "Не удалось удалить слот"));

		if (string.Equals(_slotId, _activeProfileId, StringComparison.Ordinal))
			return PauseMenuOperationResult.Fail(LocalizationManager.Get("pause.status.delete_current", "Нельзя удалить текущий слот"));

		if (!_profileService.Storage.DeleteProfile(_slotId))
			return PauseMenuOperationResult.Fail(LocalizationManager.Get("pause.status.delete_failed", "Не удалось удалить слот"));

		return PauseMenuOperationResult.Ok(LocalizationManager.Get("pause.status.slot_deleted", "Слот удалён"));
	}

	public string FormatSavedAt(ProfileSlotInfo _slot)
	{
		if (_slot == null || _slot.LastPlayedUtcValue == DateTime.MinValue)
			return "—";

		return _slot.LastPlayedUtcValue.ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
	}
	#endregion
}
