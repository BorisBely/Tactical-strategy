using System;
using System.Collections.Generic;

[Serializable]
public sealed class SquadSaveData
{
	public int schemaVersion = 3;
	public List<SquadSaveSquadData> squads = new List<SquadSaveSquadData>();
	public List<string> missionUnitIds = new List<string>();
	public List<string> missionVehicleIds = new List<string>();
	public List<SquadSaveVehicleSeatData> vehicleSeats = new List<SquadSaveVehicleSeatData>();
}

[Serializable]
public sealed class SquadSaveSquadData
{
	public string id;
	public int displayNumber;
	public string displayName;
	public string hotkey;
	public string vehicleId;
	public int deployment;
	public string deploymentPointId;
	public int lifecycle;
	public int colorR;
	public int colorG;
	public int colorB;
	public int colorA;
	public int iconId;
	public List<SquadSaveSubgroupData> subgroups = new List<SquadSaveSubgroupData>();
	public string passengerSquadId;
	public string transportHostSquadId;
}

[Serializable]
public sealed class SquadSaveVehicleSeatData
{
	public string vehicleId;
	public int seatId;
	public string unitId;
}

[Serializable]
public sealed class SquadSaveSubgroupData
{
	public string id;
	public string displayName;
	public List<string> unitIds = new List<string>();
}
