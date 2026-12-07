#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class SquadCardPrefabBuilder
{
	private const string c_Folder = "Assets/Resources/Squads";

	[MenuItem("Polygone/Squads/Build Card Prefabs")]
	public static void BuildAll()
	{
		EnsureFolder();

		BuildOverlayCard();
		BuildOverlaySubgroup();
		BuildOverlayUnit();
		BuildMissionPrepCard();
		BuildMissionPrepSubgroup();
		BuildMissionPrepUnit();

		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
		Debug.Log("Squad card prefabs rebuilt in " + c_Folder);
	}

	private static void BuildOverlayCard()
	{
		GameObject root = CreateImageRoot(
			"SquadOverlayCard",
			new Color(0.13f, 0.13f, 0.13f, 0.96f),
			new Vector2(236f, 100f));

		VerticalLayoutGroup layout = root.AddComponent<VerticalLayoutGroup>();
		layout.spacing = 3f;
		layout.padding = new RectOffset(3, 3, 3, 3);
		layout.childControlWidth = true;
		layout.childControlHeight = false;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;

		ContentSizeFitter fitter = root.AddComponent<ContentSizeFitter>();
		fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
		fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		Save(root, "SquadOverlayCard");
	}

	private static void BuildOverlaySubgroup()
	{
		GameObject root = CreateImageRoot(
			"SquadOverlaySubgroup",
			InventoryUiTheme.UnitCellNormal,
			new Vector2(54f, 60f));

		VerticalLayoutGroup layout = root.AddComponent<VerticalLayoutGroup>();
		layout.spacing = 2f;
		layout.padding = new RectOffset(2, 2, 2, 2);
		layout.childControlWidth = true;
		layout.childControlHeight = false;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;

		ContentSizeFitter fitter = root.AddComponent<ContentSizeFitter>();
		fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
		fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		LayoutElement element = root.AddComponent<LayoutElement>();
		element.preferredWidth = 54f;
		element.minWidth = 54f;
		element.flexibleWidth = 0f;

		CreateGrid(root.transform, 2, new Vector2(24f, 24f), new Vector2(2f, 2f));
		Save(root, "SquadOverlaySubgroup");
	}

	private static void BuildOverlayUnit()
	{
		GameObject root = CreateImageRoot(
			"SquadOverlayUnit",
			InventoryUiTheme.CellBackground,
			new Vector2(24f, 24f));

		Button button = root.AddComponent<Button>();
		button.targetGraphic = root.GetComponent<Image>();
		ColorBlock colors = button.colors;
		colors.highlightedColor = InventoryUiTheme.CellHover;
		colors.pressedColor = InventoryUiTheme.UnitCellSelected;
		button.colors = colors;

		Outline outline = root.AddComponent<Outline>();
		outline.effectDistance = new Vector2(1f, -1f);
		outline.effectColor = new Color(0f, 0f, 0f, 0f);
		outline.useGraphicAlpha = true;

		CreateLabel(root.transform, "0", 10f);
		Save(root, "SquadOverlayUnit");
	}

	private static void BuildMissionPrepCard()
	{
		GameObject root = CreateImageRoot(
			"MissionPrepSquadCard",
			InventoryUiTheme.PanelBackground,
			new Vector2(360f, 120f));

		VerticalLayoutGroup layout = root.AddComponent<VerticalLayoutGroup>();
		layout.spacing = 3f;
		layout.padding = new RectOffset(4, 4, 4, 4);
		layout.childControlWidth = true;
		layout.childControlHeight = false;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;

		ContentSizeFitter fitter = root.AddComponent<ContentSizeFitter>();
		fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
		fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		LayoutElement element = root.AddComponent<LayoutElement>();
		element.flexibleWidth = 1f;

		Save(root, "MissionPrepSquadCard");
	}

	private static void BuildMissionPrepSubgroup()
	{
		GameObject root = CreateImageRoot(
			"MissionPrepSubgroup",
			InventoryUiTheme.UnitCellNormal,
			new Vector2(122f, 70f));

		VerticalLayoutGroup layout = root.AddComponent<VerticalLayoutGroup>();
		layout.spacing = 2f;
		layout.padding = new RectOffset(3, 3, 2, 2);
		layout.childControlWidth = true;
		layout.childControlHeight = false;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;

		ContentSizeFitter fitter = root.AddComponent<ContentSizeFitter>();
		fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
		fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		LayoutElement element = root.AddComponent<LayoutElement>();
		element.preferredWidth = 122f;
		element.minWidth = 122f;
		element.flexibleWidth = 0f;

		CreateGrid(root.transform, 2, new Vector2(56f, 22f), new Vector2(2f, 2f));
		Save(root, "MissionPrepSubgroup");
	}

	private static void BuildMissionPrepUnit()
	{
		GameObject root = CreateImageRoot(
			"MissionPrepUnit",
			InventoryUiTheme.CellBackground,
			new Vector2(56f, 22f));

		Button button = root.AddComponent<Button>();
		button.targetGraphic = root.GetComponent<Image>();
		ColorBlock colors = button.colors;
		colors.highlightedColor = InventoryUiTheme.CellHover;
		colors.pressedColor = InventoryUiTheme.UnitCellSelected;
		button.colors = colors;

		Outline outline = root.AddComponent<Outline>();
		outline.effectDistance = new Vector2(1f, -1f);
		outline.effectColor = new Color(0f, 0f, 0f, 0f);
		outline.useGraphicAlpha = true;

		CreateLabel(root.transform, string.Empty, 10f);
		Save(root, "MissionPrepUnit");
	}

	private static GameObject CreateImageRoot(string _name, Color _color, Vector2 _size)
	{
		GameObject root = new GameObject(_name, typeof(RectTransform), typeof(Image));
		RectTransform rect = root.transform as RectTransform;
		rect.sizeDelta = _size;

		Image image = root.GetComponent<Image>();
		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(image);
		image.color = _color;
		image.raycastTarget = true;
		return root;
	}

	private static void CreateGrid(
		Transform _parent,
		int _columns,
		Vector2 _cellSize,
		Vector2 _spacing)
	{
		GameObject gridObject = new GameObject("Grid", typeof(RectTransform));
		gridObject.transform.SetParent(_parent, false);

		GridLayoutGroup grid = gridObject.AddComponent<GridLayoutGroup>();
		grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
		grid.constraintCount = Mathf.Max(1, _columns);
		grid.cellSize = _cellSize;
		grid.spacing = _spacing;
		grid.padding = new RectOffset(0, 0, 0, 0);
		grid.childAlignment = TextAnchor.UpperCenter;

		LayoutElement element = gridObject.AddComponent<LayoutElement>();
		element.flexibleWidth = 1f;
		element.preferredHeight = _cellSize.y;
	}

	private static void CreateLabel(Transform _parent, string _text, float _fontSize)
	{
		GameObject labelObject = new GameObject("Text", typeof(RectTransform));
		labelObject.transform.SetParent(_parent, false);

		TextMeshProUGUI text = labelObject.AddComponent<TextMeshProUGUI>();
		text.text = _text;
		text.fontSize = _fontSize;
		text.alignment = TextAlignmentOptions.Midline;
		text.color = InventoryUiTheme.PrimaryText;
		text.raycastTarget = false;
		text.enableWordWrapping = false;
		text.overflowMode = TextOverflowModes.Ellipsis;

		RectTransform rect = labelObject.transform as RectTransform;
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = new Vector2(1f, 0f);
		rect.offsetMax = new Vector2(-1f, 0f);
	}

	private static void Save(GameObject _root, string _name)
	{
		string path = c_Folder + "/" + _name + ".prefab";
		PrefabUtility.SaveAsPrefabAsset(_root, path);
		Object.DestroyImmediate(_root);
	}

	private static void EnsureFolder()
	{
		if (AssetDatabase.IsValidFolder(c_Folder))
			return;

		AssetDatabase.CreateFolder("Assets/Resources", "Squads");
	}
}
#endif
