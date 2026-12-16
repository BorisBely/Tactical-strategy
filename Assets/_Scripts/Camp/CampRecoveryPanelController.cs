using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class CampRecoveryPanelController : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private GameProfileService m_ProfileService;
	[SerializeField] private bool m_ReloadSceneAfterBackup = true;
	[SerializeField] private bool m_BuildRuntimeUi = true;
	#endregion

	#region Private Fields
	private GameObject m_CanvasObject;
	private TextMeshProUGUI m_MessageText;
	private TextMeshProUGUI m_ActionText;
	private Button m_BackupButton;
	private TextMeshProUGUI m_BackupButtonLabel;
	private Button m_DismissButton;
	private bool m_Dismissed;
	private string m_ActionStatus;
	private bool m_Subscribed;
	#endregion

	#region Public Properties
	public bool IsPanelVisible => m_CanvasObject != null && m_CanvasObject.activeSelf;
	public string MessageText => m_MessageText != null ? m_MessageText.text : string.Empty;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		ResolveReferences();
		if (m_BuildRuntimeUi)
			BuildRuntimeUi();
		RefreshUI();
	}

	private void OnEnable()
	{
		ResolveReferences();
		Subscribe();
		RefreshUI();
	}

	private void Start()
	{
		RefreshUI();
	}

	private void OnDisable()
	{
		Unsubscribe();
	}

	private void OnDestroy()
	{
		Unsubscribe();
	}
	#endregion

	#region Public Methods
	public void Configure(
		GameProfileService _profileService,
		bool _reloadSceneAfterBackup = true,
		bool _buildRuntimeUi = true)
	{
		Unsubscribe();
		m_ProfileService = _profileService;
		m_ReloadSceneAfterBackup = _reloadSceneAfterBackup;
		m_BuildRuntimeUi = _buildRuntimeUi;
		if (m_BuildRuntimeUi && m_CanvasObject == null)
			BuildRuntimeUi();
		Subscribe();
		RefreshUI();
	}

	public void RefreshUI()
	{
		ResolveReferences();
		bool blocked = ProfileRecoveryState.IsSaveBlocked;
		if (!blocked)
		{
			m_Dismissed = false;
			if (m_CanvasObject != null)
				m_CanvasObject.SetActive(false);
			return;
		}

		if (m_BuildRuntimeUi && m_CanvasObject == null)
			BuildRuntimeUi();
		if (m_CanvasObject != null)
			m_CanvasObject.SetActive(!m_Dismissed);

		if (m_MessageText != null)
			m_MessageText.text = ProfileRecoveryState.BuildSummary(8);
		if (m_ActionText != null)
			m_ActionText.text = m_ActionStatus ?? string.Empty;

		if (m_BackupButton != null)
		{
			string profileId = m_ProfileService != null && m_ProfileService.ActiveProfile != null
				? m_ProfileService.ActiveProfile.profileId
				: null;
			bool hasBackup = m_ProfileService != null && m_ProfileService.Storage.HasBackup(profileId);
			bool usedBackup = ProfileRecoveryState.UsedBackup;
			m_BackupButton.interactable = hasBackup && !usedBackup;
			if (m_BackupButtonLabel != null)
			{
				m_BackupButtonLabel.text = usedBackup
					? "Backup уже загружен"
					: (hasBackup ? "Загрузить backup" : "Backup не найден");
			}
		}
	}

	public bool TryLoadBackup()
	{
		ResolveReferences();
		if (m_ProfileService == null || m_ProfileService.ActiveProfile == null)
		{
			m_ActionStatus = "Профиль не загружен.";
			RefreshUI();
			return false;
		}

		string profileId = m_ProfileService.ActiveProfile.profileId;
		ProfileLoadResult result = m_ProfileService.LoadBackup(profileId);
		if (!result.Success)
		{
			m_ActionStatus = "Не удалось загрузить backup: " + result.Error;
			RefreshUI();
			return false;
		}

		m_ActionStatus = "Backup загружен.";
		m_Dismissed = false;
		if (m_ReloadSceneAfterBackup)
			ReloadActiveScene();
		else
			RefreshUI();
		return true;
	}

	public void Dismiss()
	{
		m_Dismissed = true;
		if (m_CanvasObject != null)
			m_CanvasObject.SetActive(false);
	}

	public void BuildRuntimeUi()
	{
		if (m_CanvasObject != null)
			return;

		m_CanvasObject = new GameObject("CampRecoveryCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
		m_CanvasObject.transform.SetParent(transform, false);
		Canvas canvas = m_CanvasObject.GetComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = 160;
		CanvasScaler scaler = m_CanvasObject.GetComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1920f, 1080f);
		scaler.matchWidthOrHeight = 0.5f;

		RectTransform panel = CreateUiObject("Panel", m_CanvasObject.transform);
		panel.anchorMin = new Vector2(0.25f, 0.24f);
		panel.anchorMax = new Vector2(0.75f, 0.78f);
		panel.offsetMin = Vector2.zero;
		panel.offsetMax = Vector2.zero;
		Image panelImage = panel.gameObject.AddComponent<Image>();
		panelImage.color = new Color(0.09f, 0.07f, 0.07f, 0.97f);

		TextMeshProUGUI title = CreateText(panel, "Title", "Восстановление профиля", 28f, TextAlignmentOptions.Left, new Color(1f, 0.82f, 0.76f, 1f));
		RectTransform titleRect = title.rectTransform;
		titleRect.anchorMin = new Vector2(0f, 1f);
		titleRect.anchorMax = new Vector2(1f, 1f);
		titleRect.pivot = new Vector2(0.5f, 1f);
		titleRect.anchoredPosition = new Vector2(0f, -16f);
		titleRect.sizeDelta = new Vector2(-40f, 40f);

		m_MessageText = CreateText(panel, "Message", string.Empty, 18f, TextAlignmentOptions.TopLeft, new Color(0.93f, 0.92f, 0.88f, 1f));
		RectTransform messageRect = m_MessageText.rectTransform;
		messageRect.anchorMin = new Vector2(0f, 0f);
		messageRect.anchorMax = new Vector2(1f, 1f);
		messageRect.offsetMin = new Vector2(24f, 108f);
		messageRect.offsetMax = new Vector2(-24f, -70f);
		m_MessageText.enableWordWrapping = true;

		m_ActionText = CreateText(panel, "ActionStatus", string.Empty, 16f, TextAlignmentOptions.BottomLeft, new Color(0.92f, 0.74f, 0.55f, 1f));
		RectTransform actionRect = m_ActionText.rectTransform;
		actionRect.anchorMin = new Vector2(0f, 0f);
		actionRect.anchorMax = new Vector2(1f, 0f);
		actionRect.pivot = new Vector2(0.5f, 0f);
		actionRect.offsetMin = new Vector2(24f, 66f);
		actionRect.offsetMax = new Vector2(-24f, 96f);

		m_BackupButton = CreateButton(panel, "BackupButton", "Загрузить backup", out m_BackupButtonLabel);
		RectTransform backupRect = m_BackupButton.GetComponent<RectTransform>();
		backupRect.anchorMin = new Vector2(1f, 0f);
		backupRect.anchorMax = new Vector2(1f, 0f);
		backupRect.pivot = new Vector2(1f, 0f);
		backupRect.anchoredPosition = new Vector2(-160f, 18f);
		backupRect.sizeDelta = new Vector2(260f, 40f);
		m_BackupButton.onClick.AddListener(HandleBackupClicked);

		m_DismissButton = CreateButton(panel, "DismissButton", "Скрыть", out _);
		RectTransform dismissRect = m_DismissButton.GetComponent<RectTransform>();
		dismissRect.anchorMin = new Vector2(1f, 0f);
		dismissRect.anchorMax = new Vector2(1f, 0f);
		dismissRect.pivot = new Vector2(1f, 0f);
		dismissRect.anchoredPosition = new Vector2(-24f, 18f);
		dismissRect.sizeDelta = new Vector2(120f, 40f);
		m_DismissButton.onClick.AddListener(HandleDismissClicked);

		m_CanvasObject.SetActive(false);
	}
	#endregion

	#region Private Methods
	private void Subscribe()
	{
		if (m_Subscribed)
			return;
		ProfileRecoveryState.Changed += HandleRecoveryChanged;
		m_Subscribed = true;
	}

	private void Unsubscribe()
	{
		if (!m_Subscribed)
			return;
		ProfileRecoveryState.Changed -= HandleRecoveryChanged;
		m_Subscribed = false;
	}

	private void HandleRecoveryChanged()
	{
		m_ActionStatus = null;
		m_Dismissed = false;
		RefreshUI();
	}

	private void HandleBackupClicked()
	{
		TryLoadBackup();
	}

	private void HandleDismissClicked()
	{
		Dismiss();
	}

	private void ReloadActiveScene()
	{
		Scene active = SceneManager.GetActiveScene();
		if (!active.IsValid() || !active.isLoaded)
			return;
		if (active.buildIndex >= 0)
			SceneManager.LoadScene(active.buildIndex);
		else if (!string.IsNullOrWhiteSpace(active.name))
			SceneManager.LoadScene(active.name);
	}

	private void ResolveReferences()
	{
		if (m_ProfileService == null)
			m_ProfileService = GameProfileService.Instance;
		if (m_ProfileService == null)
			m_ProfileService = FindAnyObjectByType<GameProfileService>(FindObjectsInactive.Include);
	}

	private static RectTransform CreateUiObject(string _name, Transform _parent)
	{
		var gameObject = new GameObject(_name, typeof(RectTransform));
		gameObject.transform.SetParent(_parent, false);
		return gameObject.GetComponent<RectTransform>();
	}

	private static TextMeshProUGUI CreateText(
		Transform _parent,
		string _name,
		string _text,
		float _fontSize,
		TextAlignmentOptions _alignment,
		Color _color)
	{
		RectTransform rect = CreateUiObject(_name, _parent);
		TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
		if (TMP_Settings.defaultFontAsset != null)
			text.font = TMP_Settings.defaultFontAsset;
		text.text = _text;
		text.fontSize = _fontSize;
		text.alignment = _alignment;
		text.color = _color;
		text.raycastTarget = false;
		return text;
	}

	private static Button CreateButton(Transform _parent, string _name, string _label, out TextMeshProUGUI _labelText)
	{
		RectTransform row = CreateUiObject(_name, _parent);
		Image image = row.gameObject.AddComponent<Image>();
		image.color = new Color(0.22f, 0.26f, 0.22f, 1f);
		Button button = row.gameObject.AddComponent<Button>();
		button.targetGraphic = image;
		_labelText = CreateText(row, "Label", _label, 16f, TextAlignmentOptions.Center, new Color(0.95f, 0.96f, 0.92f, 1f));
		RectTransform labelRect = _labelText.rectTransform;
		labelRect.anchorMin = Vector2.zero;
		labelRect.anchorMax = Vector2.one;
		labelRect.offsetMin = new Vector2(8f, 0f);
		labelRect.offsetMax = new Vector2(-8f, 0f);
		_labelText.enableWordWrapping = false;
		return button;
	}
	#endregion
}
