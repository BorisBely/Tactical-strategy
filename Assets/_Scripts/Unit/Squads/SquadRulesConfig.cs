using UnityEngine;

public enum VehicleCapacityPolicy
{
	Warn,
	Strict,
	Ignore
}

public enum UnitMarkerVisibility
{
	Never,
	OnHoverOrSelection,
	Always
}

[CreateAssetMenu(fileName = "SquadRulesConfig", menuName = "Polygone/Squads/Squad Rules Config")]
public sealed class SquadRulesConfig : ScriptableObject
{
	[SerializeField, Min(1)] private int m_MaxUnitsPerSubgroup = 4;
	[SerializeField, Min(1)] private int m_MaxSubgroupsPerSquad = 3;
	[SerializeField, Min(1)] private int m_MaxUnitsPerSquad = 9;
	[SerializeField, Min(1)] private int m_SubgroupsPerVisualRow = 3;
	[SerializeField, Min(1)] private int m_UnitGridColumns = 2;
	[SerializeField, Min(0)] private int m_MaxSquads;
	[SerializeField] private VehicleCapacityPolicy m_VehicleCapacityPolicy = VehicleCapacityPolicy.Warn;
	[SerializeField] private DeploymentMode m_DefaultDeploymentMode = DeploymentMode.MissionDefault;
	[SerializeField] private bool m_AllowBattleSquadCreation = true;
	[SerializeField] private bool m_AllowBattleReorganization = true;
	[SerializeField] private UnitMarkerVisibility m_ShowUnitMapMarkers = UnitMarkerVisibility.OnHoverOrSelection;
	[SerializeField] private bool m_KeepDestroyedSquadCards = true;

	private static SquadRulesConfig s_Default;

	public int MaxUnitsPerSubgroup
	{
		get => Mathf.Max(1, m_MaxUnitsPerSubgroup);
		internal set => m_MaxUnitsPerSubgroup = Mathf.Max(1, value);
	}

	public int MaxSubgroupsPerSquad
	{
		get => Mathf.Max(1, m_MaxSubgroupsPerSquad);
		internal set => m_MaxSubgroupsPerSquad = Mathf.Max(1, value);
	}

	public int SubgroupsPerVisualRow
	{
		get => Mathf.Max(1, m_SubgroupsPerVisualRow);
		internal set => m_SubgroupsPerVisualRow = Mathf.Max(1, value);
	}

	public int UnitGridColumns
	{
		get => Mathf.Max(1, m_UnitGridColumns);
		internal set => m_UnitGridColumns = Mathf.Max(1, value);
	}

	public int MaxSquads
	{
		get => Mathf.Max(0, m_MaxSquads);
		internal set => m_MaxSquads = Mathf.Max(0, value);
	}

	public int MaxUnitsPerSquad
	{
		get => Mathf.Max(1, m_MaxUnitsPerSquad);
		internal set => m_MaxUnitsPerSquad = Mathf.Max(1, value);
	}

	public VehicleCapacityPolicy VehicleCapacityPolicy
	{
		get => m_VehicleCapacityPolicy;
		internal set => m_VehicleCapacityPolicy = value;
	}

	public DeploymentMode DefaultDeploymentMode
	{
		get => m_DefaultDeploymentMode;
		internal set => m_DefaultDeploymentMode = value;
	}

	public bool AllowBattleSquadCreation
	{
		get => m_AllowBattleSquadCreation;
		internal set => m_AllowBattleSquadCreation = value;
	}

	public bool AllowBattleReorganization
	{
		get => m_AllowBattleReorganization;
		internal set => m_AllowBattleReorganization = value;
	}

	public UnitMarkerVisibility ShowUnitMapMarkers
	{
		get => m_ShowUnitMapMarkers;
		internal set => m_ShowUnitMapMarkers = value;
	}

	public bool KeepDestroyedSquadCards
	{
		get => m_KeepDestroyedSquadCards;
		internal set => m_KeepDestroyedSquadCards = value;
	}

	public const int CampMaxSquads = 9;

	public static SquadRulesConfig Default
	{
		get
		{
			if (s_Default == null)
			{
				s_Default = CreateInstance<SquadRulesConfig>();
				s_Default.name = "SquadRulesConfig (Default)";
				s_Default.hideFlags = HideFlags.DontSave;
			}

			return s_Default;
		}
	}

	public static SquadRulesConfig CreateCampRules(SquadRulesConfig _source = null)
	{
		SquadRulesConfig source = _source != null ? _source : Default;
		SquadRulesConfig rules = CreateInstance<SquadRulesConfig>();
		rules.name = "SquadRulesConfig (Camp)";
		rules.hideFlags = HideFlags.DontSave;
		rules.m_MaxUnitsPerSubgroup = Mathf.Max(1, source.MaxUnitsPerSubgroup);
		rules.m_MaxSubgroupsPerSquad = Mathf.Max(1, source.MaxSubgroupsPerSquad);
		rules.m_MaxUnitsPerSquad = Mathf.Max(1, source.MaxUnitsPerSquad);
		rules.m_SubgroupsPerVisualRow = Mathf.Max(1, source.SubgroupsPerVisualRow);
		rules.m_UnitGridColumns = Mathf.Max(1, source.UnitGridColumns);
		rules.m_MaxSquads = CampMaxSquads;
		rules.m_VehicleCapacityPolicy = source.VehicleCapacityPolicy;
		rules.m_DefaultDeploymentMode = source.DefaultDeploymentMode;
		rules.m_AllowBattleSquadCreation = source.AllowBattleSquadCreation;
		rules.m_AllowBattleReorganization = source.AllowBattleReorganization;
		rules.m_ShowUnitMapMarkers = source.ShowUnitMapMarkers;
		rules.m_KeepDestroyedSquadCards = source.KeepDestroyedSquadCards;
		return rules;
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		s_Default = null;
	}
}
