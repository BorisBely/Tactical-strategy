using System;

public readonly struct SquadId : IEquatable<SquadId>
{
	private readonly Guid m_Value;

	private SquadId(Guid _value)
	{
		m_Value = _value;
	}

	public static SquadId Empty => default;
	public bool IsEmpty => m_Value == Guid.Empty;

	public static SquadId New() => new SquadId(Guid.NewGuid());
	public static SquadId FromGuid(Guid _value) => new SquadId(_value);
	public Guid ToGuid() => m_Value;

	public bool Equals(SquadId _other) => m_Value.Equals(_other.m_Value);
	public override bool Equals(object _obj) => _obj is SquadId _other && Equals(_other);
	public override int GetHashCode() => m_Value.GetHashCode();
	public override string ToString() => m_Value.ToString("N");

	public static bool operator ==(SquadId _left, SquadId _right) => _left.Equals(_right);
	public static bool operator !=(SquadId _left, SquadId _right) => !_left.Equals(_right);
}

public readonly struct SubgroupId : IEquatable<SubgroupId>
{
	private readonly Guid m_Value;

	private SubgroupId(Guid _value)
	{
		m_Value = _value;
	}

	public static SubgroupId Empty => default;
	public bool IsEmpty => m_Value == Guid.Empty;

	public static SubgroupId New() => new SubgroupId(Guid.NewGuid());
	public static SubgroupId FromGuid(Guid _value) => new SubgroupId(_value);
	public Guid ToGuid() => m_Value;

	public bool Equals(SubgroupId _other) => m_Value.Equals(_other.m_Value);
	public override bool Equals(object _obj) => _obj is SubgroupId _other && Equals(_other);
	public override int GetHashCode() => m_Value.GetHashCode();
	public override string ToString() => m_Value.ToString("N");

	public static bool operator ==(SubgroupId _left, SubgroupId _right) => _left.Equals(_right);
	public static bool operator !=(SubgroupId _left, SubgroupId _right) => !_left.Equals(_right);
}

public readonly struct UnitId : IEquatable<UnitId>
{
	private readonly Guid m_Value;

	private UnitId(Guid _value)
	{
		m_Value = _value;
	}

	public static UnitId Empty => default;
	public bool IsEmpty => m_Value == Guid.Empty;

	public static UnitId New() => new UnitId(Guid.NewGuid());
	public static UnitId FromGuid(Guid _value) => new UnitId(_value);
	public Guid ToGuid() => m_Value;

	public bool Equals(UnitId _other) => m_Value.Equals(_other.m_Value);
	public override bool Equals(object _obj) => _obj is UnitId _other && Equals(_other);
	public override int GetHashCode() => m_Value.GetHashCode();
	public override string ToString() => m_Value.ToString("N");

	public static bool operator ==(UnitId _left, UnitId _right) => _left.Equals(_right);
	public static bool operator !=(UnitId _left, UnitId _right) => !_left.Equals(_right);
}

public readonly struct VehicleId : IEquatable<VehicleId>
{
	private readonly Guid m_Value;

	private VehicleId(Guid _value)
	{
		m_Value = _value;
	}

	public static VehicleId Empty => default;
	public bool IsEmpty => m_Value == Guid.Empty;

	public static VehicleId New() => new VehicleId(Guid.NewGuid());
	public static VehicleId FromGuid(Guid _value) => new VehicleId(_value);
	public Guid ToGuid() => m_Value;

	public bool Equals(VehicleId _other) => m_Value.Equals(_other.m_Value);
	public override bool Equals(object _obj) => _obj is VehicleId _other && Equals(_other);
	public override int GetHashCode() => m_Value.GetHashCode();
	public override string ToString() => m_Value.ToString("N");

	public static bool operator ==(VehicleId _left, VehicleId _right) => _left.Equals(_right);
	public static bool operator !=(VehicleId _left, VehicleId _right) => !_left.Equals(_right);
}

public readonly struct DeploymentPointId : IEquatable<DeploymentPointId>
{
	private readonly Guid m_Value;

	private DeploymentPointId(Guid _value)
	{
		m_Value = _value;
	}

	public static DeploymentPointId Empty => default;
	public bool IsEmpty => m_Value == Guid.Empty;

	public static DeploymentPointId New() => new DeploymentPointId(Guid.NewGuid());
	public static DeploymentPointId FromGuid(Guid _value) => new DeploymentPointId(_value);
	public Guid ToGuid() => m_Value;

	public bool Equals(DeploymentPointId _other) => m_Value.Equals(_other.m_Value);
	public override bool Equals(object _obj) => _obj is DeploymentPointId _other && Equals(_other);
	public override int GetHashCode() => m_Value.GetHashCode();
	public override string ToString() => m_Value.ToString("N");

	public static bool operator ==(DeploymentPointId _left, DeploymentPointId _right) => _left.Equals(_right);
	public static bool operator !=(DeploymentPointId _left, DeploymentPointId _right) => !_left.Equals(_right);
}
