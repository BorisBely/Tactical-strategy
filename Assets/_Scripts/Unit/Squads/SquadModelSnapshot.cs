using System.Collections.Generic;
using UnityEngine;

public sealed class SquadModelSnapshot
{
	public List<SquadSnapshot> Squads { get; } = new List<SquadSnapshot>();
	public List<VehicleSeatSnapshot> VehicleSeats { get; } = new List<VehicleSeatSnapshot>();

	public int UnitCount
	{
		get
		{
			int count = 0;
			for (int i = 0; i < Squads.Count; i++)
			{
				SquadSnapshot squad = Squads[i];
				for (int j = 0; j < squad.Subgroups.Count; j++)
					count += squad.Subgroups[j].UnitIds.Count;
			}

			return count;
		}
	}
}

public sealed class SquadSnapshot
{
	public SquadId Id { get; set; }
	public int DisplayNumber { get; set; }
	public string DisplayName { get; set; }
	public string Hotkey { get; set; }
	public VehicleId? AssignedVehicle { get; set; }
	public SquadId? PassengerSquadId { get; set; }
	public SquadId? TransportHostSquadId { get; set; }
	public DeploymentMode Deployment { get; set; }
	public DeploymentPointId? DeploymentPoint { get; set; }
	public SquadLifecycleState Lifecycle { get; set; }
	public Color32 Color { get; set; }
	public int IconId { get; set; }
	public List<SubgroupSnapshot> Subgroups { get; } = new List<SubgroupSnapshot>();
}

public sealed class SubgroupSnapshot
{
	public SubgroupId Id { get; set; }
	public string DisplayName { get; set; }
	public List<UnitId> UnitIds { get; } = new List<UnitId>();
}
