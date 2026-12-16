using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class CampSaveIndicatorController : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private CampProfileCaptureService m_CaptureService;
	[SerializeField] private GameProfileService m_ProfileService;
	[SerializeField] private bool m_BuildRuntimeUi = true;
	#endregion

	#region Private Fields
	private GameObject m_CanvasObject;
	private TextMeshProUGUI m_StatusText;
	private Image m_Background;
	private Button m_SaveButton;
	private TextMeshProUGUI m_SaveButtonLabel;
	private float m_LastSavedUntil;
	private float m_LastErrorUntil;
	private string m_LastError;
	private bool m_Subscribed;
	#endregion

	#region Public Properties
	public string StatusText => m_StatusText != null ? m_StatusText.text : string.Empty;
	public Button SaveButton => m_SaveButton;
	public TextMeshProUGUI SaveButtonLabel => m_SaveButtonLabel;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		ResolveReferences();
		if (m_BuildRuntimeUi)
			BuildRuntimeUi();
	}

	private void OnEnable()
	{
		ResolveReferences();
		Subscribe();
		RefreshNow();
	}

	private void OnDisable()
	{
		Unsubscribe();
	}

	private void OnDestroy()
	{
		Unsubscribe();
		if (m_SaveButton != null)
			m_SaveButton.onClick.RemoveListener(HandleSaveButtonClicked);
	}

	private void Update()
	{
		RefreshStatus();
	}
	#endregion

	#region Public Methods
	public void Configure(
		CampProfileCaptureService _captureService,
		GameProfileService _profileService,
		bool _buildRuntimeUi = true)
	{
		Unsubscribe();
		m_CaptureService = _captureService;
		m_ProfileService = _profileService;
		m_BuildRuntimeUi = _buildRuntimeUi;
		if (m_BuildRuntimeUi && m_CanvasObject == null)
			BuildRuntimeUi();
		Subscribe();
		RefreshNow();
	}

	public void RefreshNow()
	{
		if (!m_BuildRuntimeUi)
			return;
		if (m_CanvasObject == null)
			BuildRuntimeUi();
		RefreshStatus();
	}

	public bool SaveNow()
	{
		ResolveReferences();
		if (m_CaptureService == null)
			return false;
		bool saved = m_CaptureService.SaveNow();
		RefreshStatus();
		return saved;
	}

	public void BuildRuntimeUi()
	{
		if (m_CanvasObject != null)
			return;

		m_CanvasObject = new GameObject("CampSaveIndicatorCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
		m_CanvasObject.transform.SetParent(transform, false);
		Canvas canvas = m_CanvasObject.GetComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = 150;
		CanvasScaler scaler = m_CanvasObject.GetComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1920f, 1080f);
		scaler.matchWidthOrHeight = 0.5f;

		RectTransform container = CreateUiObject("Indicator", m_CanvasObject.transform);
		container.anchorMin = new Vector2(0.70f, 0.94f);
		container.anchorMax = new Vector2(0.895f, 0.985f);
		container.offsetMin = Vector2.zero;
		container.offsetMax = Vector2.zero;
		m_Background = container.gameObject.AddComponent<Image>();
		m_Background.color = new Color(0.08f, 0.1f, 0.08f, 0.82f);
		m_Background.raycastTarget = false;

		m_StatusText = CreateText(container, "StatusText", string.Empty, 16f, TextAlignmentOptions.Center, new Color(0.9f, 0.95f, 0.88f, 1f));
		RectTransform textRect = m_StatusText.rectTransform;
		textRect.anchorMin = Vector2.zero;
		textRect.anchorMax = Vector2.one;
		textRect.offsetMin = new Vector2(12f, 0f);
		textRect.offsetMax = new Vector2(-12f, 0f);
		m_StatusText.enableWordWrapping = false;

		RectTransform buttonRoot = CreateUiObject("SaveButton", m_CanvasObject.transform);
		buttonRoot.anchorMin = new Vector2(0.90f, 0.94f);
		buttonRoot.anchorMax = new Vector2(0.985f, 0.985f);
		buttonRoot.offsetMin = Vector2.zero;
		buttonRoot.offsetMax = Vector2.zero;
		Image buttonImage = buttonRoot.gameObject.AddComponent<Image>();
		buttonImage.color = new Color(0.16f, 0.3f, 0.18f, 0.95f);
		buttonImage.raycastTarget = true;

		m_SaveButton = buttonRoot.gameObject.AddComponent<Button>();
		m_SaveButton.targetGraphic = buttonImage;
		ColorBlock colors = m_SaveButton.colors;
		colors.normalColor = Color.white;
		colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
		colors.pressedColor = new Color(0.8f, 0.85f, 0.8f, 1f);
		m_SaveButton.colors = colors;

		m_SaveButtonLabel = CreateText(
			buttonRoot,
			"Label",
			LocalizationManager.Get("camp.save.button", "Сохранить"),
			16f,
			TextAlignmentOptions.Center,
			new Color(0.95f, 1f, 0.95f, 1f));
		RectTransform labelRect = m_SaveButtonLabel.rectTransform;
		labelRect.anchorMin = Vector2.zero;
		labelRect.anchorMax = Vector2.one;
		labelRect.offsetMin = new Vector2(8f, 0f);
		labelRect.offsetMax = new Vector2(-8f, 0f);
		m_SaveButton.onClick.AddListener(HandleSaveButtonClicked);
		RefreshStatus();
	}
	#endregion

	#region Private Methods
	private void HandleSaveButtonClicked()
	{
		SaveNow();
	}

	private void Subscribe()
	{
		if (m_Subscribed)
			return;
		if (m_CaptureService != null)
			m_CaptureService.SaveCompleted += HandleSaveCompleted;
		if (m_ProfileService != null)
		{
			m_ProfileService.ProfileSaved += HandleProfileSaved;
			m_ProfileService.ProfileSaveFailed += HandleProfileSaveFailed;
		}
		ProfileRecoveryState.Changed += HandleRecoveryChanged;
		m_Subscribed = true;
	}

	private void Unsubscribe()
	{
		if (!m_Subscribed)
			return;
		if (m_CaptureService != null)
			m_CaptureService.SaveCompleted -= HandleSaveCompleted;
		if (m_ProfileService != null)
		{
			m_ProfileService.ProfileSaved -= HandleProfileSaved;
			m_ProfileService.ProfileSaveFailed -= HandleProfileSaveFailed;
		}
		ProfileRecoveryState.Changed -= HandleRecoveryChanged;
		m_Subscribed = false;
	}

	private void HandleSaveCompleted(bool _saved)
	{
		if (_saved)
		{
			m_LastError = null;
			m_LastSavedUntil = Time.unscaledTime + 3f;
		}
		else
		{
			m_LastError = "Ошибка сохранения";
			m_LastErrorUntil = Time.unscaledTime + 4f;
		}
		RefreshStatus();
	}

	private void HandleProfileSaved(ProfileSaveData _)
	{
		m_LastError = null;
		m_LastSavedUntil = Time.unscaledTime + 3f;
		RefreshStatus();
	}

	private void HandleProfileSaveFailed(string _)
	{
		if (ProfileRecoveryState.IsSaveBlocked)
			return;
		m_LastError = "Ошибка сохранения";
		m_LastErrorUntil = Time.unscaledTime + 4f;
		RefreshStatus();
	}

	private void HandleRecoveryChanged()
	{
		RefreshStatus();
	}

	private void RefreshStatus()
	{
		if (m_StatusText == null)
			return;

		string text;
		Color background;
		if (ProfileRecoveryState.IsSaveBlocked)
		{
			text = ProfileRecoveryState.HasUnresolved
				? $"Сохранение заблокировано: не найдено ссылок — {ProfileRecoveryState.UnresolvedCount}"
				: "Загружен backup · сохранение заблокировано";
			background = new Color(0.34f, 0.12f, 0.1f, 0.92f);
		}
		else if (m_CaptureService != null && m_CaptureService.IsDirty)
		{
			text = "Есть несохранённые изменения";
			background = new Color(0.1f, 0.12f, 0.1f, 0.82f);
		}
		else if (!string.IsNullOrEmpty(m_LastError) && Time.unscaledTime < m_LastErrorUntil)
		{
			text = m_LastError;
			background = new Color(0.34f, 0.12f, 0.1f, 0.92f);
		}
		else if (Time.unscaledTime < m_LastSavedUntil)
		{
			text = "Сохранено";
			background = new Color(0.09f, 0.22f, 0.12f, 0.88f);
		}
		else
		{
			text = string.Empty;
			background = new Color(0f, 0f, 0f, 0f);
		}

		m_StatusText.text = text;
		if (m_Background != null)
			m_Background.color = background;
	}

	private void ResolveReferences()
	{
		if (m_CaptureService == null)
			m_CaptureService = FindAnyObjectByType<CampProfileCaptureService>(FindObjectsInactive.Include);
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
	#endregion
}
