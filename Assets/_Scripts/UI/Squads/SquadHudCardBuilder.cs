using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal sealed class SquadHudCardBuildRequest
{
	public Transform Parent;
	public SquadCardProjection Projection;
	public int MaxUnitsPerSubgroup = 4;
	public int UnitGridColumns = 2;
	public int DisplayNumber;
	public string Title;
	public bool Collapsed;
	public bool HasVehicle;
	public string VehicleLabel;
	public Func<UnitId, string> ResolveCallsign;
	public Func<UnitId, string, string> ResolveHoverDescription;
}

internal sealed class SquadHudRowParts
{
	public int RowIndex;
	public RectTransform Rect;
	public Button LabelButton;
	public Image LabelImage;
	public Color LabelBaseColor;
	public Outline LabelOutline;
}

internal sealed class SquadHudSubgroupParts
{
	public SubgroupId Id;
	public int DisplayNumber;
	public RectTransform Rect;
	public Image RootImage;
	public Button PlateButton;
	public Image PlateImage;
	public Color PlateBaseColor;
	public Outline PlateOutline;
	public RectTransform GridRect;
	public readonly List<SquadHudUnitParts> Units = new List<SquadHudUnitParts>(4);
}

internal sealed class SquadHudUnitParts
{
	public UnitId Id;
	public Button Button;
	public Image Image;
	public Color BaseColor;
	public Outline Outline;
}

internal sealed class SquadHudCardParts
{
	public RectTransform Root;
	public Image RootImage;
	public GameObject Body;
	public GameObject SelectionFrame;
	public Image[] SelectionFrameImages;
	public Button CollapseButton;
	public TMP_Text CollapseLabel;
	public Button VehicleButton;
	public TMP_Text VehicleLabel;
	public Button SquadButton;
	public Image SquadImage;
	public Color SquadBaseColor;
	public Outline SquadOutline;
	public GameObject NewSubgroupDrop;
	public CanvasGroup NewSubgroupGroup;
	public Image NewSubgroupImage;
	public TMP_Text NewSubgroupLabel;
	public readonly List<SquadHudRowParts> Rows = new List<SquadHudRowParts>(2);
	public readonly List<SquadHudSubgroupParts> Subgroups = new List<SquadHudSubgroupParts>(6);
	public readonly List<SquadHudUnitParts> Units = new List<SquadHudUnitParts>(24);
	public float Width;
	public float Height;
}

internal static class SquadHudCardBuilder
{
	internal const float c_UnitSize = 36f;
	internal const float c_UnitSpacing = 2f;
	internal const float c_SubgroupPadding = 2f;
	internal const float c_SubgroupPlateHeight = 14f;
	internal const float c_SubgroupSpacing = 2f;
	internal const float c_SquadIconSize = 36f;
	internal const float c_SquadIconTopOffset = 18f;
	internal const float c_SquadHeaderHeight = 18f;
	internal const float c_CardPadding = 2f;
	internal const float c_CardSpacing = 2f;
	internal const float c_BodySpacing = 3f;
	internal const float c_RowsSpacing = 2f;
	internal const float c_RowSpacing = 3f;
	internal const float c_CardGap = 4f;
	internal const float c_NewSubgroupDropHeight = 12f;
	internal const float c_RowLabelWidth = 18f;
	internal const float c_SelectionFrameThickness = 2f;
	internal const float c_UnitCallsignFontSize = 8f;
	internal const float c_HeaderTitleFontSize = 10f;

	internal static float ComputeSubgroupWidth(int _columns)
	{
		int columns = Mathf.Max(1, _columns);
		return columns * c_UnitSize
		       + Mathf.Max(0, columns - 1) * c_UnitSpacing
		       + c_SubgroupPadding * 2f;
	}

	internal static float ComputeGridHeight(int _rows)
	{
		int rows = Mathf.Max(1, _rows);
		return rows * c_UnitSize + Mathf.Max(0, rows - 1) * c_UnitSpacing;
	}

	internal static float ComputeBlockHeight(int _columns, int _maxUnitsPerSubgroup, int _gridRows)
	{
		int columns = Mathf.Max(1, _columns);
		int maxRows = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(1, _maxUnitsPerSubgroup) / (float)columns));
		int rows = Mathf.Max(maxRows, Mathf.Max(0, _gridRows));
		return c_SubgroupPadding * 2f
		       + c_SubgroupPlateHeight
		       + c_SubgroupSpacing
		       + ComputeGridHeight(rows);
	}

	internal static float ComputeCardWidth(
		SquadCardProjection _projection,
		int _maxUnitsPerSubgroup,
		int _fallbackColumns)
	{
		float rowsWidth = ComputeRowsWidth(_projection, _maxUnitsPerSubgroup, _fallbackColumns);
		return c_CardPadding * 2f + c_SquadIconSize + c_BodySpacing + rowsWidth;
	}

	internal static float ComputeCardHeight(
		SquadCardProjection _projection,
		int _maxUnitsPerSubgroup,
		bool _collapsed)
	{
		if (_collapsed)
			return c_CardPadding * 2f + c_SquadHeaderHeight;

		float rowsHeight = ComputeRowsHeight(_projection, _maxUnitsPerSubgroup);
		float bodyHeight = Mathf.Max(c_SquadIconTopOffset + c_SquadIconSize, rowsHeight);
		return c_CardPadding * 2f + c_SquadHeaderHeight + c_CardSpacing + bodyHeight;
	}

	internal static SquadHudCardParts Build(SquadHudCardBuildRequest _request)
	{
		if (_request == null || _request.Parent == null || _request.Projection == null)
			return null;

		SquadCardProjection projection = _request.Projection;
		int maxUnits = Mathf.Max(1, _request.MaxUnitsPerSubgroup);
		int fallbackColumns = Mathf.Max(1, _request.UnitGridColumns);

		SquadHudCardParts parts = new SquadHudCardParts();
		parts.Width = ComputeCardWidth(projection, maxUnits, fallbackColumns);
		parts.Height = ComputeCardHeight(projection, maxUnits, _request.Collapsed);

		GameObject card = new GameObject("SquadCard", typeof(RectTransform));
		card.transform.SetParent(_request.Parent, false);
		parts.Root = card.transform as RectTransform;

		Image rootImage = card.AddComponent<Image>();
		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(rootImage);
		rootImage.color = new Color(0f, 0f, 0f, 0f);
		rootImage.raycastTarget = false;
		parts.RootImage = rootImage;

		VerticalLayoutGroup cardLayout = card.AddComponent<VerticalLayoutGroup>();
		cardLayout.spacing = c_CardSpacing;
		cardLayout.padding = new RectOffset(
			Mathf.RoundToInt(c_CardPadding),
			Mathf.RoundToInt(c_CardPadding),
			Mathf.RoundToInt(c_CardPadding),
			Mathf.RoundToInt(c_CardPadding));
		cardLayout.childControlWidth = true;
		cardLayout.childControlHeight = true;
		cardLayout.childForceExpandWidth = true;
		cardLayout.childForceExpandHeight = false;
		cardLayout.childAlignment = TextAnchor.UpperLeft;

		LayoutElement cardLayoutElement = card.AddComponent<LayoutElement>();
		cardLayoutElement.preferredWidth = parts.Width;
		cardLayoutElement.minWidth = parts.Width;
		cardLayoutElement.preferredHeight = parts.Height;
		cardLayoutElement.minHeight = parts.Height;
		cardLayoutElement.flexibleWidth = 0f;
		cardLayoutElement.flexibleHeight = 0f;

		BuildHeader(card.transform, _request, parts);
		BuildBody(card.transform, _request, maxUnits, fallbackColumns, parts);
		BuildSelectionFrame(card.transform, parts);

		return parts;
	}

	private static void BuildHeader(Transform _parent, SquadHudCardBuildRequest _request, SquadHudCardParts _parts)
	{
		GameObject header = new GameObject("SquadCardHeader", typeof(RectTransform));
		header.transform.SetParent(_parent, false);
		SetLayout(header, -1f, c_SquadHeaderHeight, true, false);

		HorizontalLayoutGroup layout = header.AddComponent<HorizontalLayoutGroup>();
		layout.spacing = 4f;
		layout.padding = new RectOffset(0, 0, 0, 0);
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = false;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.MiddleLeft;

		TMP_Text title = CreateText(
			header.transform,
			_request.Title ?? string.Empty,
			c_HeaderTitleFontSize,
			TextAlignmentOptions.MidlineLeft,
			InventoryUiTheme.PrimaryText,
			true);
		AddTextShadow(title);

		if (_request.HasVehicle)
		{
			Button vehicleButton = CreateButton(
				header.transform,
				_request.VehicleLabel ?? "M",
				42f,
				16f,
				InventoryUiTheme.UnitCellAssigned,
				"VehicleButton");
			ApplyFlatButtonTint(vehicleButton);
			TMP_Text label = vehicleButton.GetComponentInChildren<TMP_Text>(true);
			if (label != null)
				label.fontSize = 8f;
			_parts.VehicleButton = vehicleButton;
			_parts.VehicleLabel = label;
		}

		Button collapseButton = CreateButton(
			header.transform,
			_request.Collapsed ? "▸" : "▾",
			18f,
			18f,
			InventoryUiTheme.TitleBar,
			"CollapseButton");
		ApplyFlatButtonTint(collapseButton);
		TMP_Text collapseLabel = collapseButton.GetComponentInChildren<TMP_Text>(true);
		if (collapseLabel != null)
			collapseLabel.fontSize = 10f;
		_parts.CollapseButton = collapseButton;
		_parts.CollapseLabel = collapseLabel;
	}

	private static void BuildBody(
		Transform _parent,
		SquadHudCardBuildRequest _request,
		int _maxUnits,
		int _fallbackColumns,
		SquadHudCardParts _parts)
	{
		GameObject body = new GameObject("SquadCardBody", typeof(RectTransform));
		body.transform.SetParent(_parent, false);
		_parts.Body = body;
		LayoutElement bodyLayoutElement = body.AddComponent<LayoutElement>();
		bodyLayoutElement.flexibleWidth = 1f;
		bodyLayoutElement.flexibleHeight = 0f;

		HorizontalLayoutGroup bodyLayout = body.AddComponent<HorizontalLayoutGroup>();
		bodyLayout.spacing = c_BodySpacing;
		bodyLayout.padding = new RectOffset(0, 0, 0, 0);
		bodyLayout.childControlWidth = true;
		bodyLayout.childControlHeight = true;
		bodyLayout.childForceExpandWidth = false;
		bodyLayout.childForceExpandHeight = false;
		bodyLayout.childAlignment = TextAnchor.UpperLeft;

		BuildSquadIcon(body.transform, _request, _parts);
		BuildRows(body.transform, _request, _maxUnits, _fallbackColumns, _parts);

		body.SetActive(!_request.Collapsed);
	}

	private static void BuildSquadIcon(
		Transform _parent,
		SquadHudCardBuildRequest _request,
		SquadHudCardParts _parts)
	{
		GameObject iconColumn = new GameObject("SquadIconColumn", typeof(RectTransform));
		iconColumn.transform.SetParent(_parent, false);
		VerticalLayoutGroup iconColumnLayout = iconColumn.AddComponent<VerticalLayoutGroup>();
		iconColumnLayout.spacing = 0f;
		iconColumnLayout.padding = new RectOffset(0, 0, Mathf.RoundToInt(c_SquadIconTopOffset), 0);
		iconColumnLayout.childControlWidth = true;
		iconColumnLayout.childControlHeight = true;
		iconColumnLayout.childForceExpandWidth = true;
		iconColumnLayout.childForceExpandHeight = false;
		iconColumnLayout.childAlignment = TextAnchor.UpperCenter;
		SetLayout(iconColumn, c_SquadIconSize, -1f, false, false);

		GameObject iconGo = new GameObject("SquadIcon", typeof(RectTransform));
		iconGo.transform.SetParent(iconColumn.transform, false);
		SetLayout(iconGo, c_SquadIconSize, c_SquadIconSize, false, false);

		Image image = iconGo.AddComponent<Image>();
		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(image);
		image.color = MissionPrepSquadBoardController.SquadCellIdleColor;
		image.raycastTarget = true;

		Button button = iconGo.AddComponent<Button>();
		button.targetGraphic = image;
		ApplyFlatButtonTint(button);

		CreateTextStretch(
			iconGo.transform,
			_request.DisplayNumber.ToString(),
			12f,
			TextAlignmentOptions.Midline,
			InventoryUiTheme.PrimaryText);

		Outline outline = EnsureOutline(image);

		_parts.SquadButton = button;
		_parts.SquadImage = image;
		_parts.SquadBaseColor = image.color;
		_parts.SquadOutline = outline;
	}

	private static void BuildRows(
		Transform _parent,
		SquadHudCardBuildRequest _request,
		int _maxUnits,
		int _fallbackColumns,
		SquadHudCardParts _parts)
	{
		SquadCardProjection projection = _request.Projection;

		GameObject rowsGo = new GameObject("SquadRows", typeof(RectTransform));
		rowsGo.transform.SetParent(_parent, false);
		float rowsWidth = ComputeRowsWidth(projection, _maxUnits, _fallbackColumns);
		LayoutElement rowsElement = rowsGo.AddComponent<LayoutElement>();
		rowsElement.preferredWidth = rowsWidth;
		rowsElement.minWidth = rowsWidth;
		rowsElement.flexibleWidth = 0f;
		rowsElement.flexibleHeight = 0f;

		VerticalLayoutGroup rowsLayout = rowsGo.AddComponent<VerticalLayoutGroup>();
		rowsLayout.spacing = c_RowsSpacing;
		rowsLayout.padding = new RectOffset(0, 0, 0, 0);
		rowsLayout.childControlWidth = true;
		rowsLayout.childControlHeight = true;
		rowsLayout.childForceExpandWidth = true;
		rowsLayout.childForceExpandHeight = false;
		rowsLayout.childAlignment = TextAnchor.UpperLeft;

		GameObject content = new GameObject("CardContent", typeof(RectTransform));
		content.transform.SetParent(rowsGo.transform, false);
		VerticalLayoutGroup contentLayout = content.AddComponent<VerticalLayoutGroup>();
		contentLayout.spacing = c_RowsSpacing;
		contentLayout.padding = new RectOffset(0, 0, 0, 0);
		contentLayout.childControlWidth = true;
		contentLayout.childControlHeight = true;
		contentLayout.childForceExpandWidth = true;
		contentLayout.childForceExpandHeight = false;
		contentLayout.childAlignment = TextAnchor.UpperLeft;

		for (int i = 0; i < projection.Rows.Count; i++)
		{
			SquadRowProjection row = projection.Rows[i];
			BuildRow(content.transform, _request, row, _maxUnits, _parts);
		}

		BuildNewSubgroupDrop(rowsGo.transform, _parts);
	}

	private static void BuildRow(
		Transform _parent,
		SquadHudCardBuildRequest _request,
		SquadRowProjection _row,
		int _maxUnits,
		SquadHudCardParts _parts)
	{
		float rowHeight = ComputeRowHeight(_row, _maxUnits);

		GameObject rowGo = new GameObject("Row_" + _row.RowIndex, typeof(RectTransform));
		rowGo.transform.SetParent(_parent, false);
		SetLayout(rowGo, -1f, rowHeight, true, false);

		HorizontalLayoutGroup rowLayout = rowGo.AddComponent<HorizontalLayoutGroup>();
		rowLayout.spacing = c_RowSpacing;
		rowLayout.padding = new RectOffset(0, 0, 0, 0);
		rowLayout.childControlWidth = true;
		rowLayout.childControlHeight = true;
		rowLayout.childForceExpandWidth = false;
		rowLayout.childForceExpandHeight = false;
		rowLayout.childAlignment = TextAnchor.UpperLeft;

		SquadHudRowParts rowParts = new SquadHudRowParts();
		rowParts.RowIndex = _row.RowIndex;
		rowParts.Rect = rowGo.transform as RectTransform;

		if (_row.HasLabel)
		{
			Button labelButton = CreateButton(
				rowGo.transform,
				_row.Label,
				c_RowLabelWidth,
				rowHeight,
				InventoryUiTheme.CellBackground,
				"RowLabel");
			ApplyFlatButtonTint(labelButton);
			TMP_Text labelText = labelButton.GetComponentInChildren<TMP_Text>(true);
			if (labelText != null)
				labelText.fontSize = 8f;

			rowParts.LabelButton = labelButton;
			rowParts.LabelImage = labelButton.GetComponent<Image>();
			rowParts.LabelBaseColor = rowParts.LabelImage.color;
			rowParts.LabelOutline = EnsureOutline(rowParts.LabelImage);
		}

		_parts.Rows.Add(rowParts);

		for (int i = 0; i < _row.Subgroups.Count; i++)
			BuildSubgroup(rowGo.transform, _request, _row.Subgroups[i], _maxUnits, _parts);
	}

	private static void BuildSubgroup(
		Transform _parent,
		SquadHudCardBuildRequest _request,
		SquadSubgroupProjection _subgroup,
		int _maxUnits,
		SquadHudCardParts _parts)
	{
		int columns = Mathf.Max(1, _subgroup.GridColumns);
		float blockWidth = ComputeSubgroupWidth(columns);
		float blockHeight = ComputeBlockHeight(columns, _maxUnits, _subgroup.GridRows);

		GameObject block = new GameObject("Subgroup_" + _subgroup.DisplayNumber, typeof(RectTransform));
		block.transform.SetParent(_parent, false);
		SetLayout(block, blockWidth, blockHeight, false, false);

		Image blockImage = block.AddComponent<Image>();
		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(blockImage);
		blockImage.color = new Color(0f, 0f, 0f, 0f);
		blockImage.raycastTarget = false;

		VerticalLayoutGroup layout = block.AddComponent<VerticalLayoutGroup>();
		layout.spacing = c_SubgroupSpacing;
		layout.padding = new RectOffset(
			Mathf.RoundToInt(c_SubgroupPadding),
			Mathf.RoundToInt(c_SubgroupPadding),
			Mathf.RoundToInt(c_SubgroupPadding),
			Mathf.RoundToInt(c_SubgroupPadding));
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		layout.childAlignment = TextAnchor.UpperCenter;

		Button plate = CreateButton(
			block.transform,
			_subgroup.DisplayNumber.ToString(),
			-1f,
			c_SubgroupPlateHeight,
			MissionPrepSquadBoardController.SquadCellIdleColor,
			"SubgroupPlate");
		ApplyFlatButtonTint(plate);
		TMP_Text plateText = plate.GetComponentInChildren<TMP_Text>(true);
		if (plateText != null)
			plateText.fontSize = 9f;

		LayoutElement plateLayout = plate.GetComponent<LayoutElement>();
		plateLayout.preferredWidth = 0f;
		plateLayout.minWidth = 0f;
		plateLayout.flexibleWidth = 1f;
		plateLayout.preferredHeight = c_SubgroupPlateHeight;
		plateLayout.minHeight = c_SubgroupPlateHeight;
		plateLayout.flexibleHeight = 0f;

		SquadHudSubgroupParts subgroupParts = new SquadHudSubgroupParts();
		subgroupParts.Id = _subgroup.Id;
		subgroupParts.DisplayNumber = _subgroup.DisplayNumber;
		subgroupParts.Rect = block.transform as RectTransform;
		subgroupParts.RootImage = blockImage;
		subgroupParts.PlateButton = plate;
		subgroupParts.PlateImage = plate.GetComponent<Image>();
		subgroupParts.PlateBaseColor = subgroupParts.PlateImage.color;
		subgroupParts.PlateOutline = EnsureOutline(subgroupParts.PlateImage);
		_parts.Subgroups.Add(subgroupParts);

		float gridWidth = columns * c_UnitSize + Mathf.Max(0, columns - 1) * c_UnitSpacing;
		float gridHeight = ComputeGridHeight(Mathf.Max(
			Mathf.CeilToInt(_maxUnits / (float)columns),
			_subgroup.GridRows));

		GameObject gridGo = new GameObject("Grid", typeof(RectTransform));
		gridGo.transform.SetParent(block.transform, false);
		LayoutElement gridLayoutElement = gridGo.AddComponent<LayoutElement>();
		gridLayoutElement.preferredWidth = gridWidth;
		gridLayoutElement.minWidth = gridWidth;
		gridLayoutElement.preferredHeight = gridHeight;
		gridLayoutElement.minHeight = gridHeight;
		gridLayoutElement.flexibleWidth = 1f;
		gridLayoutElement.flexibleHeight = 0f;

		GridLayoutGroup grid = gridGo.AddComponent<GridLayoutGroup>();
		grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
		grid.constraintCount = columns;
		grid.cellSize = new Vector2(c_UnitSize, c_UnitSize);
		grid.spacing = new Vector2(c_UnitSpacing, c_UnitSpacing);
		grid.padding = new RectOffset(0, 0, 0, 0);
		grid.childAlignment = TextAnchor.UpperLeft;
		subgroupParts.GridRect = gridGo.transform as RectTransform;

		for (int i = 0; i < _subgroup.UnitIds.Count; i++)
		{
			UnitId unitId = _subgroup.UnitIds[i];
			SquadHudUnitParts unitParts = BuildUnit(gridGo.transform, _request, unitId);
			subgroupParts.Units.Add(unitParts);
			_parts.Units.Add(unitParts);
		}
	}

	private static SquadHudUnitParts BuildUnit(
		Transform _parent,
		SquadHudCardBuildRequest _request,
		UnitId _unitId)
	{
		GameObject buttonGo = new GameObject("UnitButton", typeof(RectTransform));
		buttonGo.transform.SetParent(_parent, false);

		Image image = buttonGo.AddComponent<Image>();
		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(image);
		image.color = MissionPrepSquadBoardController.SquadCellIdleColor;
		image.raycastTarget = true;

		Button button = buttonGo.AddComponent<Button>();
		button.targetGraphic = image;
		ApplyFlatButtonTint(button);

		string displayName = _request.ResolveCallsign != null
			? _request.ResolveCallsign(_unitId)
			: "Боец";
		if (string.IsNullOrWhiteSpace(displayName))
			displayName = "Боец";

		string hoverDescription = _request.ResolveHoverDescription != null
			? _request.ResolveHoverDescription(_unitId, displayName)
			: string.Empty;

		GameObject textGo = new GameObject("UnitName", typeof(RectTransform));
		textGo.transform.SetParent(buttonGo.transform, false);
		TextMeshProUGUI text = textGo.AddComponent<TextMeshProUGUI>();
		text.fontSize = c_UnitCallsignFontSize;
		text.enableAutoSizing = false;
		text.alignment = TextAlignmentOptions.Bottom;
		text.color = InventoryUiTheme.PrimaryText;
		text.raycastTarget = false;
		text.enableWordWrapping = false;
		text.overflowMode = TextOverflowModes.Truncate;
		text.text = MissionPrepSquadBoardController.FitUnitCallsign(
			displayName,
			text,
			c_UnitSize - 5f);

		RectTransform textRect = textGo.transform as RectTransform;
		textRect.anchorMin = new Vector2(0f, 0f);
		textRect.anchorMax = new Vector2(1f, 0f);
		textRect.pivot = new Vector2(0.5f, 0f);
		textRect.anchoredPosition = Vector2.zero;
		textRect.sizeDelta = new Vector2(-2f, 12f);

		UiDescriptionHover hover = buttonGo.AddComponent<UiDescriptionHover>();
		hover.Configure(displayName, hoverDescription, buttonGo.transform as RectTransform);

		Outline outline = EnsureOutline(image);

		SquadHudUnitParts parts = new SquadHudUnitParts();
		parts.Id = _unitId;
		parts.Button = button;
		parts.Image = image;
		parts.BaseColor = image.color;
		parts.Outline = outline;
		return parts;
	}

	private static void BuildNewSubgroupDrop(Transform _parent, SquadHudCardParts _parts)
	{
		GameObject drop = new GameObject("NewSubgroupDrop", typeof(RectTransform));
		drop.transform.SetParent(_parent, false);
		SetLayout(drop, -1f, c_NewSubgroupDropHeight, true, false);

		Image image = drop.AddComponent<Image>();
		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(image);
		image.color = new Color(0f, 0f, 0f, 0f);
		image.raycastTarget = false;

		CanvasGroup group = drop.AddComponent<CanvasGroup>();
		group.alpha = 0f;
		group.interactable = false;
		group.blocksRaycasts = true;

		TMP_Text label = CreateTextStretch(
			drop.transform,
			"+ подгр.",
			8f,
			TextAlignmentOptions.Midline,
			InventoryUiTheme.SectionHeaderText);
		AddTextShadow(label);

		_parts.NewSubgroupDrop = drop;
		_parts.NewSubgroupGroup = group;
		_parts.NewSubgroupImage = image;
		_parts.NewSubgroupLabel = label;
	}

	private static void BuildSelectionFrame(Transform _parent, SquadHudCardParts _parts)
	{
		GameObject frame = new GameObject("CardSelectionFrame", typeof(RectTransform));
		frame.transform.SetParent(_parent, false);
		LayoutElement layout = frame.AddComponent<LayoutElement>();
		layout.ignoreLayout = true;

		RectTransform rect = frame.transform as RectTransform;
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = Vector2.zero;
		rect.offsetMax = Vector2.zero;

		Image[] bars = new Image[4];
		bars[0] = CreateFrameBar(frame.transform, "Top",
			new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
			new Vector2(0f, c_SelectionFrameThickness));
		bars[1] = CreateFrameBar(frame.transform, "Bottom",
			new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
			new Vector2(0f, c_SelectionFrameThickness));
		bars[2] = CreateFrameBar(frame.transform, "Left",
			new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
			new Vector2(c_SelectionFrameThickness, 0f));
		bars[3] = CreateFrameBar(frame.transform, "Right",
			new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f),
			new Vector2(c_SelectionFrameThickness, 0f));

		frame.transform.SetAsLastSibling();
		frame.SetActive(false);

		_parts.SelectionFrame = frame;
		_parts.SelectionFrameImages = bars;
	}

	private static Image CreateFrameBar(
		Transform _parent,
		string _name,
		Vector2 _anchorMin,
		Vector2 _anchorMax,
		Vector2 _pivot,
		Vector2 _sizeDelta)
	{
		GameObject bar = new GameObject(_name, typeof(RectTransform));
		bar.transform.SetParent(_parent, false);
		RectTransform rect = bar.transform as RectTransform;
		rect.anchorMin = _anchorMin;
		rect.anchorMax = _anchorMax;
		rect.pivot = _pivot;
		rect.anchoredPosition = Vector2.zero;
		rect.sizeDelta = _sizeDelta;

		Image image = bar.AddComponent<Image>();
		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(image);
		image.color = new Color(0f, 0f, 0f, 0f);
		image.raycastTarget = false;
		return image;
	}

	private static float ComputeRowsWidth(
		SquadCardProjection _projection,
		int _maxUnits,
		int _fallbackColumns)
	{
		float max = 0f;
		if (_projection != null)
		{
			for (int i = 0; i < _projection.Rows.Count; i++)
				max = Mathf.Max(max, ComputeRowWidth(_projection.Rows[i]));
		}

		if (max <= 0f)
			max = ComputeSubgroupWidth(_fallbackColumns);

		return max;
	}

	private static float ComputeRowWidth(SquadRowProjection _row)
	{
		float width = _row.HasLabel ? c_RowLabelWidth + c_RowSpacing : 0f;
		for (int i = 0; i < _row.Subgroups.Count; i++)
		{
			if (i > 0)
				width += c_RowSpacing;
			width += ComputeSubgroupWidth(_row.Subgroups[i].GridColumns);
		}

		return width;
	}

	private static float ComputeRowHeight(SquadRowProjection _row, int _maxUnits)
	{
		float height = 0f;
		for (int i = 0; i < _row.Subgroups.Count; i++)
		{
			SquadSubgroupProjection subgroup = _row.Subgroups[i];
			height = Mathf.Max(
				height,
				ComputeBlockHeight(subgroup.GridColumns, _maxUnits, subgroup.GridRows));
		}

		return height;
	}

	private static float ComputeRowsHeight(SquadCardProjection _projection, int _maxUnits)
	{
		float contentHeight = 0f;
		if (_projection != null)
		{
			for (int i = 0; i < _projection.Rows.Count; i++)
			{
				if (i > 0)
					contentHeight += c_RowsSpacing;
				contentHeight += ComputeRowHeight(_projection.Rows[i], _maxUnits);
			}
		}

		return contentHeight + c_RowsSpacing + c_NewSubgroupDropHeight;
	}

	private static TMP_Text CreateText(
		Transform _parent,
		string _text,
		float _size,
		TextAlignmentOptions _alignment,
		Color _color,
		bool _flexibleWidth)
	{
		GameObject gameObject = new GameObject("Text", typeof(RectTransform));
		gameObject.transform.SetParent(_parent, false);
		TextMeshProUGUI text = gameObject.AddComponent<TextMeshProUGUI>();
		text.text = _text;
		text.fontSize = _size;
		text.alignment = _alignment;
		text.color = _color;
		text.raycastTarget = false;
		text.enableWordWrapping = false;
		text.overflowMode = TextOverflowModes.Ellipsis;

		LayoutElement layout = gameObject.AddComponent<LayoutElement>();
		layout.flexibleWidth = _flexibleWidth ? 1f : 0f;
		layout.preferredHeight = _size + 4f;
		return text;
	}

	private static TMP_Text CreateTextStretch(
		Transform _parent,
		string _text,
		float _size,
		TextAlignmentOptions _alignment,
		Color _color)
	{
		GameObject gameObject = new GameObject("Text", typeof(RectTransform));
		gameObject.transform.SetParent(_parent, false);
		TextMeshProUGUI text = gameObject.AddComponent<TextMeshProUGUI>();
		text.text = _text;
		text.fontSize = _size;
		text.alignment = _alignment;
		text.color = _color;
		text.raycastTarget = false;
		text.enableWordWrapping = false;
		text.overflowMode = TextOverflowModes.Ellipsis;

		RectTransform rect = gameObject.transform as RectTransform;
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = new Vector2(1f, 0f);
		rect.offsetMax = new Vector2(-1f, 0f);
		return text;
	}

	private static void AddTextShadow(TMP_Text _text)
	{
		if (_text == null)
			return;

		Outline outline = _text.gameObject.GetComponent<Outline>();
		if (outline == null)
			outline = _text.gameObject.AddComponent<Outline>();
		outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
		outline.effectDistance = new Vector2(1f, -1f);
		outline.useGraphicAlpha = true;
	}

	private static Button CreateButton(
		Transform _parent,
		string _label,
		float _width,
		float _height,
		Color _color,
		string _name)
	{
		GameObject gameObject = new GameObject(_name, typeof(RectTransform));
		gameObject.transform.SetParent(_parent, false);
		Image image = gameObject.AddComponent<Image>();
		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(image);
		image.color = _color;
		image.raycastTarget = true;

		SetLayout(gameObject, _width, _height, false, false);

		Button button = gameObject.AddComponent<Button>();
		button.targetGraphic = image;
		ColorBlock colors = button.colors;
		colors.highlightedColor = InventoryUiTheme.CellHover;
		colors.pressedColor = InventoryUiTheme.UnitCellSelected;
		button.colors = colors;

		CreateTextStretch(gameObject.transform, _label, 10f, TextAlignmentOptions.Midline, InventoryUiTheme.PrimaryText);
		return button;
	}

	private static Outline EnsureOutline(Image _image)
	{
		if (_image == null)
			return null;

		Outline outline = _image.GetComponent<Outline>();
		if (outline == null)
			outline = _image.gameObject.AddComponent<Outline>();
		outline.effectDistance = new Vector2(1f, -1f);
		outline.effectColor = new Color(0f, 0f, 0f, 0f);
		outline.useGraphicAlpha = true;
		return outline;
	}

	private static void ApplyFlatButtonTint(Button _button)
	{
		if (_button == null)
			return;

		ColorBlock colors = _button.colors;
		colors.normalColor = Color.white;
		colors.highlightedColor = Color.white;
		colors.selectedColor = Color.white;
		colors.pressedColor = new Color(0.88f, 0.88f, 0.88f, 1f);
		colors.disabledColor = new Color(1f, 1f, 1f, 0.5f);
		_button.colors = colors;
	}

	private static void SetLayout(
		GameObject _gameObject,
		float _width,
		float _height,
		bool _flexibleWidth,
		bool _flexibleHeight)
	{
		LayoutElement layout = _gameObject.GetComponent<LayoutElement>();
		if (layout == null)
			layout = _gameObject.AddComponent<LayoutElement>();

		if (_width > 0f)
		{
			layout.preferredWidth = _width;
			layout.minWidth = _width;
		}

		if (_height > 0f)
		{
			layout.preferredHeight = _height;
			layout.minHeight = _height;
		}

		layout.flexibleWidth = _flexibleWidth ? 1f : 0f;
		layout.flexibleHeight = _flexibleHeight ? 1f : 0f;
	}
}
