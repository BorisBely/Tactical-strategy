using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class SquadDragHintController : MonoBehaviour
{
	private const int c_SortingOrder = 32700;
	private const float c_Width = 230f;
	private const float c_Height = 22f;

	private static SquadDragHintController s_Instance;

	private Canvas m_Canvas;
	private RectTransform m_Root;
	private TMP_Text m_Text;
	private bool m_Visible;

	public static bool IsVisible => s_Instance != null && s_Instance.m_Visible;
	public static string Text => s_Instance != null && s_Instance.m_Text != null
		? s_Instance.m_Text.text
		: string.Empty;

	public static void ShowAtMouse(string _text)
	{
		if (string.IsNullOrEmpty(_text))
		{
			Hide();
			return;
		}

		SquadDragHintController instance = EnsureInstance();
		if (instance == null)
			return;

		Vector2 position = Mouse.current != null
			? Mouse.current.position.ReadValue()
			: new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
		instance.ShowInternal(position, _text);
	}

	public static void Show(Vector2 _screenPosition, string _text)
	{
		if (string.IsNullOrEmpty(_text))
		{
			Hide();
			return;
		}

		SquadDragHintController instance = EnsureInstance();
		instance?.ShowInternal(_screenPosition, _text);
	}

	public static void Hide()
	{
		s_Instance?.HideInternal();
	}

	public static string DescribeRequest(
		SquadRepository _repository,
		SquadRulesConfig _rules,
		SquadOperationRequest _request,
		SquadOperationPreview _preview)
	{
		if (_request == null)
			return string.Empty;

		if (_preview != null && _preview.Status == SquadOperationStatus.NoOp)
			return "Без изменений";

		if (_preview != null && !_preview.CanApply && _preview.Status != SquadOperationStatus.NoOp)
			return SquadValidationText.First(_preview.Validation);

		int units = _request.Units != null ? _request.Units.Count : 0;
		switch (_request.Kind)
		{
			case SquadOperationKind.MoveUnits:
				if (!_request.SubgroupId.IsEmpty && _repository != null)
				{
					SquadDefinition squad = _repository.GetSquad(_request.SquadId);
					SubgroupDefinition subgroup = squad != null
						? squad.FindSubgroup(_request.SubgroupId)
						: null;
					int limit = _rules != null ? _rules.MaxUnitsPerSubgroup : 4;
					int count = (subgroup != null ? subgroup.UnitCount : 0) + units;
					return $"В подгруппе {count} из {limit}";
				}

				if (_repository != null)
				{
					SquadDefinition squad = _repository.GetSquad(_request.SquadId);
					int limit = _rules != null ? _rules.MaxUnitsPerSquad : 9;
					int count = (squad != null ? squad.UnitCount : 0) + units;
					return $"В отряде {count} из {limit}";
				}

				return $"Бойцов: {units}";

			case SquadOperationKind.SwapUnits:
				return "Поменять местами";

			case SquadOperationKind.MoveUnitsToNewSubgroup:
				return $"Новая подгруппа: {units}";

			case SquadOperationKind.MoveSubgroup:
				return "Перенос подгруппы";

			case SquadOperationKind.AddSubgroup:
				return "Новая подгруппа";

			case SquadOperationKind.RemoveUnits:
				return $"В резерв: {units}";

			case SquadOperationKind.RemoveUnitsFromMission:
				return $"В резерв: {units}";

			case SquadOperationKind.AddUnitsToMission:
				return $"На миссию: {units}";

			case SquadOperationKind.DisbandSquad:
				return "Расформировать отряд";

			case SquadOperationKind.AssignVehicle:
				return "Назначить машину";

			case SquadOperationKind.UnassignVehicle:
				return "Открепить машину";

			case SquadOperationKind.AttachTransport:
				return "В транспорт";

			case SquadOperationKind.DetachTransport:
				return "Из транспорта";

			case SquadOperationKind.AssignSeat:
				return "На место";

			case SquadOperationKind.ClearSeat:
				return "Освободить место";

			default:
				if (_preview != null && _preview.Status == SquadOperationStatus.NoOp)
					return "Без изменений";
				return "Можно применить";
		}
	}

	private static SquadDragHintController EnsureInstance()
	{
		if (s_Instance != null)
			return s_Instance;

		GameObject gameObject = new GameObject(nameof(SquadDragHintController));
		s_Instance = gameObject.AddComponent<SquadDragHintController>();
		return s_Instance;
	}

	private void Awake()
	{
		if (s_Instance != null && s_Instance != this)
		{
			Destroy(gameObject);
			return;
		}

		s_Instance = this;
		BuildCanvas();
		HideInternal();
	}

	private void OnDestroy()
	{
		if (s_Instance == this)
			s_Instance = null;
	}

	private void Update()
	{
		if (!m_Visible || m_Root == null || Mouse.current == null)
			return;

		Vector2 mousePosition = Mouse.current.position.ReadValue();
		m_Root.position = new Vector3(mousePosition.x + 14f, mousePosition.y - 18f, 0f);
		ClampToScreen();
	}

	private void BuildCanvas()
	{
		GameObject canvasObject = new GameObject("SquadDragHintCanvas", typeof(RectTransform));
		canvasObject.transform.SetParent(transform, false);
		m_Canvas = canvasObject.AddComponent<Canvas>();
		m_Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		m_Canvas.sortingOrder = c_SortingOrder;

		GameObject rootObject = new GameObject("Hint", typeof(RectTransform));
		rootObject.transform.SetParent(canvasObject.transform, false);
		m_Root = rootObject.transform as RectTransform;
		m_Root.anchorMin = Vector2.zero;
		m_Root.anchorMax = Vector2.zero;
		m_Root.pivot = new Vector2(0f, 1f);
		m_Root.sizeDelta = new Vector2(c_Width, c_Height);

		Image background = rootObject.AddComponent<Image>();
		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(background);
		background.color = new Color(0.05f, 0.05f, 0.05f, 0.92f);
		background.raycastTarget = false;

		GameObject textObject = new GameObject("Text", typeof(RectTransform));
		textObject.transform.SetParent(rootObject.transform, false);
		m_Text = textObject.AddComponent<TextMeshProUGUI>();
		m_Text.fontSize = 10f;
		m_Text.alignment = TextAlignmentOptions.MidlineLeft;
		m_Text.color = InventoryUiTheme.PrimaryText;
		m_Text.raycastTarget = false;
		m_Text.enableWordWrapping = false;
		m_Text.overflowMode = TextOverflowModes.Ellipsis;

		RectTransform textRect = textObject.transform as RectTransform;
		textRect.anchorMin = Vector2.zero;
		textRect.anchorMax = Vector2.one;
		textRect.offsetMin = new Vector2(7f, 0f);
		textRect.offsetMax = new Vector2(-7f, 0f);
	}

	private void ShowInternal(Vector2 _screenPosition, string _text)
	{
		m_Text.text = _text;
		m_Root.gameObject.SetActive(true);

		Vector3 position = new Vector3(_screenPosition.x + 14f, _screenPosition.y - 18f, 0f);
		m_Root.position = position;
		m_Visible = true;

		Canvas.ForceUpdateCanvases();
		ClampToScreen();
	}

	private void ClampToScreen()
	{
		if (m_Root == null)
			return;

		Vector3[] corners = new Vector3[4];
		m_Root.GetWorldCorners(corners);
		float dx = 0f;
		float dy = 0f;

		if (corners[2].x > Screen.width - 4f)
			dx = Screen.width - 4f - corners[2].x;
		if (corners[0].x + dx < 4f)
			dx += 4f - (corners[0].x + dx);
		if (corners[0].y < 4f)
			dy = 4f - corners[0].y;
		if (corners[2].y + dy > Screen.height - 4f)
			dy += Screen.height - 4f - (corners[2].y + dy);

		m_Root.position += new Vector3(dx, dy, 0f);
	}

	private void HideInternal()
	{
		m_Visible = false;
		if (m_Root != null)
			m_Root.gameObject.SetActive(false);
	}
}
