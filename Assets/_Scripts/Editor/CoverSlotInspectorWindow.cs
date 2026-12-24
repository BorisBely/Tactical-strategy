#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor-only cover slot inspector: compares reference ArenaCoverPiece entries with baked
/// ProtectionZones and geometry-resolved CoverSlots (Peek/Hide). Read-only, on-demand window.
/// </summary>
public sealed class CoverSlotInspectorWindow : EditorWindow
{
	#region Nested Types
	private sealed class PieceRow
	{
		public string Name;
		public ArenaCoverPiece.Kind Kind;
		public float Height;
		public string Room;
		public string Route;
		public Vector3 Position;
		public int ZoneCount;
		public int SlotCount;
		public int FallbackCount;
	}
	#endregion

	#region Constants
	private const int c_MaxRows = 200;
	#endregion

	#region Private Fields
	private TacticalWorld m_World;
	private string m_RoomFilter = string.Empty;
	private string m_RouteFilter = string.Empty;
	private string[] m_KindOptions;
	private int m_KindFilterIndex;
	private int m_MaxRows = 120;
	private readonly List<PieceRow> m_Rows = new List<PieceRow>(64);
	private string m_Summary = "No world";
	private int m_TotalZones;
	private int m_TotalSlots;
	private int m_PiecesWithoutZones;
	private int m_ZonesWithoutSlots;
	private Vector2 m_Scroll;
	#endregion

	#region Menu
	[MenuItem("Tools/Cover/Cover Slot Inspector")]
	public static void Open()
	{
		GetWindow<CoverSlotInspectorWindow>("Cover Slots");
	}
	#endregion

	#region Unity Lifecycle
	private void OnGUI()
	{
		EditorGUILayout.Space();
		if (GUILayout.Button("Refresh"))
			Refresh();
		GUILayout.Label(m_Summary);

		using (new EditorGUILayout.HorizontalScope())
		{
			GUILayout.Label("Room", GUILayout.Width(45));
			m_RoomFilter = EditorGUILayout.TextField(m_RoomFilter);
			GUILayout.Label("Route", GUILayout.Width(45));
			m_RouteFilter = EditorGUILayout.TextField(m_RouteFilter);
		}

		if (m_KindOptions == null)
		{
			string[] names = System.Enum.GetNames(typeof(ArenaCoverPiece.Kind));
			m_KindOptions = new string[names.Length + 1];
			m_KindOptions[0] = "All";
			for (int i = 0; i < names.Length; i++)
				m_KindOptions[i + 1] = names[i];
		}

		m_KindFilterIndex = EditorGUILayout.Popup("Kind", m_KindFilterIndex, m_KindOptions);
		m_MaxRows = EditorGUILayout.IntSlider("Max rows", m_MaxRows, 20, c_MaxRows);
		m_Scroll = EditorGUILayout.BeginScrollView(m_Scroll);
		int shown = 0;
		for (int i = 0; i < m_Rows.Count && shown < m_MaxRows; i++)
		{
			PieceRow row = m_Rows[i];
			if (!MatchesFilters(row))
				continue;
			shown++;
			bool problem = row.ZoneCount == 0 || row.SlotCount == 0;
			Color previous = GUI.contentColor;
			if (problem)
				GUI.contentColor = new Color(1f, 0.65f, 0.35f, 1f);
			GUILayout.Label(
				row.Name + "  " + row.Kind + " h=" + row.Height.ToString("F2") +
				"  " + row.Room + "/" + row.Route +
				"  zones=" + row.ZoneCount + " slots=" + row.SlotCount + " fallback=" + row.FallbackCount +
				(problem ? "  <PROBLEM>" : string.Empty));
			GUI.contentColor = previous;
		}

		if (shown == 0)
			GUILayout.Label("No rows match filters.");
		EditorGUILayout.EndScrollView();
	}
	#endregion

	#region Refresh
	private void Refresh()
	{
		m_Rows.Clear();
		m_World = FindWorld();
		if (m_World == null)
		{
			m_Summary = "No TacticalWorld in open scene.";
			return;
		}

		IReadOnlyList<BakedProtectionZoneRecord> records = m_World.Zones;
		ProtectionZone[] zones = new ProtectionZone[records.Count];
		for (int i = 0; i < records.Count; i++)
			zones[i] = records[i].ToZone();

		CoverSlotService service = new CoverSlotService(
			records,
			m_World.GeometryVersion,
			NullCoverSlotValidator.Instance,
			m_World.ResolveWorldBakeBounds());
		var slots = new List<CoverSlot>(512);
		service.CopyAllSlots(slots);
		m_TotalZones = zones.Length;
		m_TotalSlots = slots.Count;
		m_PiecesWithoutZones = 0;
		m_ZonesWithoutSlots = 0;

		for (int z = 0; z < zones.Length; z++)
		{
			if (service.CountSlotsForZone(zones[z].ZoneId) == 0)
				m_ZonesWithoutSlots++;
		}

		ArenaCoverPiece[] pieces = Object.FindObjectsByType<ArenaCoverPiece>(FindObjectsInactive.Include);
		for (int p = 0; p < pieces.Length; p++)
		{
			ArenaCoverPiece piece = pieces[p];
			if (piece == null)
				continue;
			Vector3 position = piece.transform.position;
			string room = ResolveGroupName(piece.transform, "Room_", "Plaza_");
			string route = ResolveGroupName(piece.transform, "Corr_");
			var row = new PieceRow
			{
				Name = piece.name,
				Kind = piece.PieceKind,
				Height = piece.Height,
				Room = room,
				Route = route,
				Position = position
			};
			float reach = Mathf.Max(piece.Width, piece.Thickness, piece.Height) + 2.5f;
			float reachSqr = reach * reach;
			var fallbackBuffer = new List<CoverSlot>(8);
			for (int z = 0; z < zones.Length; z++)
			{
				ProtectionZone zone = zones[z];
				float dx = zone.Center.x - position.x;
				float dz = zone.Center.z - position.z;
				if (dx * dx + dz * dz > reachSqr)
					continue;
				row.ZoneCount++;
				row.SlotCount += service.CountSlotsForZone(zone.ZoneId);
				row.FallbackCount += service.GetFallbackSlots(zone.ZoneId, CoverSlotSpec.FallbackBatch, fallbackBuffer);
			}

			m_Rows.Add(row);
			if (row.ZoneCount == 0)
				m_PiecesWithoutZones++;
		}

		m_Summary = "World zones=" + m_TotalZones + "  slots=" + m_TotalSlots +
		            "  pieces=" + m_Rows.Count +
		            "  pieces without zones=" + m_PiecesWithoutZones +
		            "  zones without slots=" + m_ZonesWithoutSlots;
	}
	#endregion

	#region Helpers
	private bool MatchesFilters(PieceRow _row)
	{
		if (m_KindFilterIndex > 0 && (int)_row.Kind != m_KindFilterIndex - 1)
			return false;
		if (!string.IsNullOrEmpty(m_RoomFilter) && _row.Room.IndexOf(m_RoomFilter, System.StringComparison.OrdinalIgnoreCase) < 0)
			return false;
		if (!string.IsNullOrEmpty(m_RouteFilter) && _row.Route.IndexOf(m_RouteFilter, System.StringComparison.OrdinalIgnoreCase) < 0)
			return false;
		return true;
	}

	private static TacticalWorld FindWorld()
	{
		TacticalWorld[] worlds = Object.FindObjectsByType<TacticalWorld>(FindObjectsInactive.Include);
		return worlds.Length > 0 ? worlds[0] : null;
	}

	private static string ResolveGroupName(Transform _transform, params string[] _prefixes)
	{
		Transform current = _transform;
		while (current != null)
		{
			string name = current.name;
			for (int i = 0; i < _prefixes.Length; i++)
			{
				if (name.StartsWith(_prefixes[i], System.StringComparison.Ordinal))
					return name;
			}

			current = current.parent;
		}

		return "-";
	}
	#endregion
}
#endif
