using System.Globalization;

using System.Text;

using TMPro;

using UnityEngine;

using UnityEngine.UI;



/// <summary>

/// World-space HUD над юнитом: полоска прицеливания до выстрела, патроны и краткий боевой статус.

/// ARCH.2.12: event-driven refresh via <see cref="UnitHudPresentationHub"/> — no per-unit LateUpdate polling.

/// </summary>

[DisallowMultipleComponent]

public sealed class UnitWorldCombatHud : MonoBehaviour

{

	#region Constants

	private const int c_SortingOrder = 31508;

	private const float c_FillInset = 0.012f;

	#endregion



	#region Serialized Fields

	[SerializeField] private bool m_ShowHud = true;

	[SerializeField, Min(0.5f)] private float m_HeightMeters = 2.62f;

	[SerializeField, Min(0.5f)] private float m_HeightWhenActionBarVisible = 2.88f;

	[SerializeField, Min(8f)] private float m_ReferenceCameraDistance = 22f;

	[SerializeField, Range(1f, 4f)] private float m_MaxDistanceScale = 2.15f;

	[SerializeField] private Color m_PanelColor = new Color(0.04f, 0.04f, 0.05f, 0.62f);

	[SerializeField] private Color m_BarBackgroundColor = new Color(0.1f, 0.1f, 0.11f, 0.92f);

	[SerializeField] private Color m_AimFillColor = new Color(0.95f, 0.7f, 0.14f, 1f);

	[SerializeField] private Color m_AimReadyColor = new Color(0.28f, 0.86f, 0.34f, 1f);

	[SerializeField] private Color m_AimIdleColor = new Color(0.38f, 0.38f, 0.4f, 0.9f);

	[SerializeField] private Color m_AmmoFillColor = new Color(0.32f, 0.72f, 0.95f, 1f);

	[SerializeField] private Color m_AmmoLowColor = new Color(0.92f, 0.28f, 0.22f, 1f);

	[SerializeField] private Color m_PlayerNameColor = new Color(0.5f, 0.82f, 1f, 1f);

	[SerializeField] private Color m_EnemyNameColor = new Color(1f, 0.45f, 0.38f, 1f);

	[SerializeField] private Color m_NeutralNameColor = new Color(0.95f, 0.88f, 0.42f, 1f);

	#endregion



	#region Private Fields

	private UnitWeaponRuntime m_WeaponRuntime;

	private UnitWeaponFireController m_FireController;

	private UnitWeaponReloadController m_ReloadController;

	private UnitMagazineLoadingController m_MagazineLoadingController;

	private UnitEquipment m_Equipment;

	private TargetSelector m_TargetSelector;

	private UnitAIController m_Ai;

	private UnitHealth m_Health;

	private UnitConsciousness m_Consciousness;

	private UnitTeam m_Team;

	private UnitRosterDisplayState m_RosterDisplay;

	private UnitWorldActionProgressBar m_ActionBar;



	private GameObject m_Root;

	private Image m_AimFillImage;

	private Image m_AmmoFillImage;

	private RectTransform m_AimFillRect;

	private RectTransform m_AmmoFillRect;

	private TextMeshProUGUI m_HeaderText;

	private TextMeshProUGUI m_FooterText;

	private Transform m_CachedCameraTransform;

	private readonly StringBuilder m_Scratch = new StringBuilder(96);

	private bool m_UiBuilt;

	private HudUiFingerprint m_Fingerprint;

	#endregion



	#region Unity Lifecycle

	private void Awake()

	{

		CacheComponents();

		UnitHudPresentationHub.Ensure(gameObject);

	}



	private void OnEnable()

	{

		UnitHudPresentationHub hub = UnitHudPresentationHub.Ensure(gameObject);

		hub.RegisterWithScheduler();

	}



	private void OnDisable()

	{

		SetHudSuppressed(true);

	}



	private void OnDestroy()

	{

		if (m_Root != null)

			Destroy(m_Root);

	}

	#endregion



	#region Public Methods

	internal void SetHudSuppressed(bool _suppressed)

	{

		SetRootActive(!_suppressed && m_ShowHud && isActiveAndEnabled);

	}



	internal bool ApplyScheduled(bool _content, bool _marker)

	{

		if (PerformanceIsolation.DisableCombatHud || !m_ShowHud || !isActiveAndEnabled)

		{

			SetHudSuppressed(true);

			return false;

		}



		if (m_Health != null && m_Health.IsDead)

		{

			SetHudSuppressed(true);

			return false;

		}



		bool wrote = false;

		if (_content)

		{

			EnsureUi();

			if (TrySetRootActive(true))

				wrote = true;

			wrote |= ApplyBarsAndText();

		}



		if (_marker && m_Root != null && m_Root.activeSelf)

		{

			UpdateBillboard();

			HudPerfRollup.RecordWorldMarkerUpdate();

		}



		return wrote;

	}

	#endregion



	#region Private Methods

	private void CacheComponents()

	{

		if (m_WeaponRuntime == null)

			m_WeaponRuntime = GetComponent<UnitWeaponRuntime>();

		if (m_FireController == null)

			m_FireController = GetComponent<UnitWeaponFireController>();

		if (m_ReloadController == null)

			m_ReloadController = GetComponent<UnitWeaponReloadController>();

		if (m_MagazineLoadingController == null)

			m_MagazineLoadingController = GetComponent<UnitMagazineLoadingController>();

		if (m_Equipment == null)

			m_Equipment = GetComponent<UnitEquipment>();

		if (m_TargetSelector == null)

			m_TargetSelector = GetComponent<TargetSelector>();

		if (m_Ai == null)

			m_Ai = GetComponent<UnitAIController>();

		if (m_Health == null)

			m_Health = GetComponent<UnitHealth>();

		if (m_Consciousness == null)

			m_Consciousness = GetComponent<UnitConsciousness>();

		if (m_Team == null)

			m_Team = GetComponent<UnitTeam>();

		if (m_RosterDisplay == null)

			m_RosterDisplay = GetComponent<UnitRosterDisplayState>();

		if (m_ActionBar == null)

			m_ActionBar = GetComponent<UnitWorldActionProgressBar>();

	}



	private void EnsureUi()

	{

		if (m_UiBuilt && m_Root != null)

			return;



		m_Root = new GameObject("CombatHud", typeof(RectTransform));

		RectTransform rootRt = m_Root.GetComponent<RectTransform>();

		rootRt.SetParent(transform, false);

		rootRt.pivot = new Vector2(0.5f, 0f);

		rootRt.sizeDelta = new Vector2(1.92f, 0.54f);



		Canvas canvas = m_Root.AddComponent<Canvas>();

		canvas.renderMode = RenderMode.WorldSpace;

		canvas.sortingOrder = c_SortingOrder;

		if (m_Root.TryGetComponent(out GraphicRaycaster raycaster))

			Destroy(raycaster);



		GameObject panelGo = CreateChild("Panel", m_Root.transform, Vector2.zero, Vector2.one);

		Image panelImage = panelGo.AddComponent<Image>();

		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(panelImage);

		panelImage.color = m_PanelColor;

		panelImage.raycastTarget = false;



		m_HeaderText = CreateLabel("Header", panelGo.transform, new Vector2(0.03f, 0.68f), new Vector2(0.97f, 0.97f), 0.145f);

		CreateBar(

			panelGo.transform,

			"AimBar",

			new Vector2(0.04f, 0.42f),

			new Vector2(0.96f, 0.64f),

			out m_AimFillRect,

			out m_AimFillImage);

		CreateBar(

			panelGo.transform,

			"AmmoBar",

			new Vector2(0.04f, 0.24f),

			new Vector2(0.96f, 0.38f),

			out m_AmmoFillRect,

			out m_AmmoFillImage);

		m_FooterText = CreateLabel("Footer", panelGo.transform, new Vector2(0.03f, 0.02f), new Vector2(0.97f, 0.23f), 0.12f);



		m_UiBuilt = true;

	}



	private static GameObject CreateChild(string _name, Transform _parent, Vector2 _anchorMin, Vector2 _anchorMax)

	{

		GameObject go = new GameObject(_name, typeof(RectTransform));

		RectTransform rt = go.GetComponent<RectTransform>();

		rt.SetParent(_parent, false);

		rt.anchorMin = _anchorMin;

		rt.anchorMax = _anchorMax;

		rt.offsetMin = Vector2.zero;

		rt.offsetMax = Vector2.zero;

		return go;

	}



	private TextMeshProUGUI CreateLabel(string _name, Transform _parent, Vector2 _anchorMin, Vector2 _anchorMax, float _fontSize)

	{

		GameObject go = CreateChild(_name, _parent, _anchorMin, _anchorMax);

		TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();

		text.raycastTarget = false;

		text.fontSize = _fontSize;

		text.alignment = TextAlignmentOptions.MidlineLeft;

		text.color = Color.white;

		text.outlineWidth = 0.28f;

		text.outlineColor = Color.black;

		text.fontStyle = FontStyles.Bold;

		text.textWrappingMode = TextWrappingModes.NoWrap;

		text.overflowMode = TextOverflowModes.Ellipsis;

		return text;

	}



	private void CreateBar(

		Transform _parent,

		string _name,

		Vector2 _anchorMin,

		Vector2 _anchorMax,

		out RectTransform _fillRect,

		out Image _fillImage)

	{

		GameObject bgGo = CreateChild(_name, _parent, _anchorMin, _anchorMax);

		Image bgImage = bgGo.AddComponent<Image>();

		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(bgImage);

		bgImage.color = m_BarBackgroundColor;

		bgImage.raycastTarget = false;



		GameObject fillGo = new GameObject("Fill", typeof(RectTransform));

		_fillRect = fillGo.GetComponent<RectTransform>();

		_fillRect.SetParent(bgGo.transform, false);

		_fillRect.anchorMin = Vector2.zero;

		_fillRect.anchorMax = Vector2.one;

		_fillRect.offsetMin = new Vector2(c_FillInset, c_FillInset);

		_fillRect.offsetMax = new Vector2(-c_FillInset, -c_FillInset);

		_fillRect.pivot = new Vector2(0f, 0.5f);



		_fillImage = fillGo.AddComponent<Image>();

		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(_fillImage);

		_fillImage.color = m_AimFillColor;

		_fillImage.raycastTarget = false;

	}



	private bool ApplyBarsAndText()

	{

		float aimProgress = m_FireController != null ? m_FireController.CurrentAimProgress01 : 0f;

		float aimGate = m_FireController != null

			? Mathf.Max(0.01f, m_FireController.FireGateAimProgress01)

			: 1f;

		float aimFill = Mathf.Clamp01(aimProgress / aimGate);

		bool aimReady = aimFill >= 0.999f;

		bool reloading = IsReloadBusy();

		bool aiming = aimFill > 0.02f && !reloading;



		Color aimColor;

		if (reloading || !aiming)

			aimColor = m_AimIdleColor;

		else if (aimReady)

			aimColor = m_AimReadyColor;

		else

			aimColor = Color.Lerp(m_AimFillColor, m_AimReadyColor, aimFill);



		GetAmmo(out int ammo, out int capacity, out bool chambered);

		float ammoFill = capacity > 0 ? Mathf.Clamp01((ammo + (chambered ? 1f : 0f)) / capacity) : 0f;

		Color ammoColor = capacity > 0 && ammoFill <= 0.25f ? m_AmmoLowColor : m_AmmoFillColor;



		string header = BuildHeader();

		string footer = BuildFooter(ammo, capacity, chambered, reloading);

		Color teamColor = ResolveTeamColor();

		int aimColorHash = aimColor.GetHashCode();

		int ammoColorHash = ammoColor.GetHashCode();

		int teamColorHash = teamColor.GetHashCode();



		if (m_Fingerprint.MatchesContent(aimFill, ammoFill, aimColorHash, ammoColorHash, header, footer, teamColorHash))

		{

			HudPerfRollup.RecordSkippedUnchanged();

			return false;

		}



		bool wrote = false;

		if (!Mathf.Approximately(m_Fingerprint.AimFill, aimFill))

		{

			SetBarFill(m_AimFillRect, aimFill);

			wrote = true;

			HudPerfRollup.RecordUiWrite();

		}



		if (m_Fingerprint.AimColorHash != aimColorHash && m_AimFillImage != null)

		{

			m_AimFillImage.color = aimColor;

			wrote = true;

			HudPerfRollup.RecordIconWrite();

		}



		if (!Mathf.Approximately(m_Fingerprint.AmmoFill, ammoFill))

		{

			SetBarFill(m_AmmoFillRect, ammoFill);

			wrote = true;

			HudPerfRollup.RecordUiWrite();

		}



		if (m_Fingerprint.AmmoColorHash != ammoColorHash && m_AmmoFillImage != null)

		{

			m_AmmoFillImage.color = ammoColor;

			wrote = true;

			HudPerfRollup.RecordIconWrite();

		}



		if (!string.Equals(m_Fingerprint.Header, header) && m_HeaderText != null)

		{

			m_HeaderText.text = header;

			m_HeaderText.color = teamColor;

			wrote = true;

			HudPerfRollup.RecordTextWrite();

		}



		if (!string.Equals(m_Fingerprint.Footer, footer) && m_FooterText != null)

		{

			m_FooterText.text = footer;

			wrote = true;

			HudPerfRollup.RecordTextWrite();

		}



		m_Fingerprint.Record(aimFill, ammoFill, aimColorHash, ammoColorHash, header, footer, teamColorHash);

		return wrote;

	}



	private static void SetBarFill(RectTransform _fillRect, float _normalized)

	{

		if (_fillRect == null)

			return;



		float progress = Mathf.Clamp01(_normalized);

		_fillRect.anchorMin = Vector2.zero;

		_fillRect.anchorMax = new Vector2(progress, 1f);

		_fillRect.offsetMin = new Vector2(c_FillInset, c_FillInset);

		_fillRect.offsetMax = new Vector2(-c_FillInset, -c_FillInset);

	}



	private string BuildHeader()

	{

		m_Scratch.Length = 0;

		m_Scratch.Append(ResolveDisplayName());

		m_Scratch.Append("  ");

		m_Scratch.Append(FormatAiState());

		m_Scratch.Append("  ");

		m_Scratch.Append(FormatReadiness());



		if (m_Consciousness != null && !m_Consciousness.IsConscious)

			m_Scratch.Append("  без созн.");

		else if (m_Health != null && m_Health.HasInjuries)

		{

			m_Scratch.Append("  ");

			m_Scratch.Append(m_Health.OverallStatusDisplayName);

		}



		return m_Scratch.ToString();

	}



	private string BuildFooter(int _ammo, int _capacity, bool _chambered, bool _reloading)

	{

		m_Scratch.Length = 0;

		string weaponName = ResolveWeaponName();

		m_Scratch.Append(weaponName);



		string fireMode = FormatFireMode();

		if (!string.IsNullOrEmpty(fireMode))

		{

			m_Scratch.Append("  ");

			m_Scratch.Append(fireMode);

		}



		if (_reloading)

		{

			m_Scratch.Append("  ");

			m_Scratch.Append("перезарядка");

		}

		else if (weaponName != "без оружия")

		{

			m_Scratch.Append("  ");

			if (_capacity <= 0)

				m_Scratch.Append("нет маг.");

			else

			{

				m_Scratch.Append(_ammo.ToString(CultureInfo.InvariantCulture));

				if (_chambered)

					m_Scratch.Append("+1");

				m_Scratch.Append('/');

				m_Scratch.Append(_capacity.ToString(CultureInfo.InvariantCulture));

			}

		}



		float distance = EstimateTargetDistanceMeters();

		if (distance > 0.05f)

		{

			m_Scratch.Append("  ");

			m_Scratch.Append(distance.ToString("0", CultureInfo.InvariantCulture));

			m_Scratch.Append('м');

		}



		if (m_WeaponRuntime != null &&

		    m_WeaponRuntime.TransientState != null &&

		    m_WeaponRuntime.TransientState.HasActiveMalfunction)

			m_Scratch.Append("  клин");



		return m_Scratch.ToString();

	}



	private string ResolveDisplayName()

	{

		if (m_RosterDisplay != null &&

		    !string.IsNullOrWhiteSpace(m_RosterDisplay.Callsign) &&

		    m_RosterDisplay.Callsign != gameObject.name)

			return m_RosterDisplay.Callsign;



		return UnitActionLogIdentity.Slot(this);

	}



	private Color ResolveTeamColor()

	{

		UnitTeamId team = m_Team != null ? m_Team.Team : UnitTeamId.Neutral;

		switch (team)

		{

			case UnitTeamId.Player:

				return m_PlayerNameColor;

			case UnitTeamId.Enemy:

				return m_EnemyNameColor;

			default:

				return m_NeutralNameColor;

		}

	}



	private string FormatAiState()

	{

		if (m_Ai == null || !m_Ai.enabled)

			return "—";



		switch (m_Ai.CurrentState)

		{

			case UnitAIState.Idle:

				return "ожид";

			case UnitAIState.Defense:

				return "обор";

			case UnitAIState.Attack:

				return m_Ai.CurrentAction == UnitAIAction.Engage ? "огонь" : "атака";

			case UnitAIState.Search:

				return "поиск";

			case UnitAIState.Retreat:

				return "отход";

			case UnitAIState.Flee:

				return "бегство";

			default:

				return m_Ai.CurrentState.ToString();

		}

	}



	private string FormatReadiness()

	{

		if (m_Ai == null || !m_Ai.enabled)

			return string.Empty;



		switch (m_Ai.Readiness.CurrentState)

		{

			case ReadinessState.NotReady:

				return "NR";

			case ReadinessState.Patrol:

				return "Patrol";

			case ReadinessState.LowReady:

				return "Low";

			case ReadinessState.HighReady:

				return "High";

			case ReadinessState.PreAim:

				return "Pre";

			case ReadinessState.Aim:

				return "Aim";

			default:

				return string.Empty;

		}

	}



	private string ResolveWeaponName()

	{

		ItemDefinition definition = m_Equipment != null ? m_Equipment.EquippedDefinition : null;

		if (definition == null)

			return "без оружия";



		string name = definition.GetLocalizedDisplayName();

		if (string.IsNullOrWhiteSpace(name) || name == "Item")

			name = definition.name;



		if (name.Length > 14)

			return name.Substring(0, 14);

		return name;

	}



	private string FormatFireMode()

	{

		WeaponRuntimeState runtimeState = m_WeaponRuntime != null ? m_WeaponRuntime.RuntimeState : null;

		if (runtimeState == null)

			return string.Empty;



		switch (runtimeState.SelectedFireMode)

		{

			case WeaponFireMode.FullAuto:

			case WeaponFireMode.Auto:

				return "АВТ";

			case WeaponFireMode.Burst:

				return "ОЧР";

			default:

				return "ОД";

		}

	}



	private void GetAmmo(out int _ammo, out int _capacity, out bool _chambered)

	{

		_ammo = 0;

		_capacity = 0;

		_chambered = false;



		WeaponRuntimeState runtimeState = m_WeaponRuntime != null ? m_WeaponRuntime.RuntimeState : null;

		if (runtimeState == null)

			return;



		_ammo = runtimeState.CurrentAmmoCount;

		_chambered = runtimeState.HasRoundInChamber;



		MagazineRuntimeState magazine = runtimeState.CurrentMagazine;

		if (magazine == null || magazine.Definition == null)

			magazine = runtimeState.CurrentSecondaryMagazine;

		if (magazine != null && magazine.Definition != null)

			_capacity = magazine.Definition.Capacity;

	}



	private float EstimateTargetDistanceMeters()

	{

		if (m_TargetSelector == null)

			return 0f;



		Transform target = m_TargetSelector.GetEngageableSelectedTarget();

		if (target == null)

			return 0f;



		Vector3 aimPoint = m_TargetSelector.GetEngageableAimPointWorld();

		if (aimPoint == Vector3.zero)

			aimPoint = target.position;



		return Vector3.Distance(transform.position, aimPoint);

	}



	private bool IsReloadBusy()

	{

		if (m_ReloadController != null && m_ReloadController.IsReloadBusy)

			return true;

		return m_MagazineLoadingController != null && m_MagazineLoadingController.IsLoadingMagazine;

	}



	private void UpdateBillboard()

	{

		if (m_Root == null || !m_Root.activeSelf)

			return;



		if (m_CachedCameraTransform == null)

		{

			Camera cam = Camera.main;

			if (cam == null)

				return;

			m_CachedCameraTransform = cam.transform;

		}



		float height = m_ActionBar != null && m_ActionBar.IsVisible

			? m_HeightWhenActionBarVisible

			: m_HeightMeters;

		float cameraDistance = Vector3.Distance(m_CachedCameraTransform.position, transform.position);

		float scale = Mathf.Clamp(cameraDistance / m_ReferenceCameraDistance, 1f, m_MaxDistanceScale);

		Transform hudTransform = m_Root.transform;

		hudTransform.position = transform.position + Vector3.up * height;

		hudTransform.rotation = m_CachedCameraTransform.rotation;

		hudTransform.localScale = Vector3.one * scale;

	}



	private bool TrySetRootActive(bool _active)

	{

		if (m_Root == null || m_Root.activeSelf == _active)

			return false;

		m_Root.SetActive(_active);

		HudPerfRollup.RecordUiWrite();

		HudPerfRollup.RecordActiveElement(_active);

		return true;

	}



	private void SetRootActive(bool _active) => TrySetRootActive(_active);

	#endregion

}


