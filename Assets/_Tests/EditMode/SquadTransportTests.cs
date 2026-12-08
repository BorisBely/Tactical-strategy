using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class SquadTransportTests
{
	private SquadRulesConfig m_Rules;
	private SquadRepository m_Repository;
	private SquadValidationService m_Validation;
	private SquadCommandService m_Commands;
	private FakeSeatProvider m_Seats;

	[SetUp]
	public void SetUp()
	{
		m_Rules = ScriptableObject.CreateInstance<SquadRulesConfig>();
		m_Repository = new SquadRepository();
		m_Seats = new FakeSeatProvider();
		m_Validation = new SquadValidationService(m_Rules, m_Seats);
		m_Commands = new SquadCommandService(m_Repository, m_Rules, m_Validation);
		m_Commands.Context = SquadEditingContext.Editor;
	}

	[TearDown]
	public void TearDown()
	{
		m_Repository.Clear();
		UnityEngine.Object.DestroyImmediate(m_Rules);
	}

	[Test]
	public void AssignVehicle_AutoSeatsSquad_DriverFirst()
	{
		SquadFixture squad = CreateSquad(3);
		VehicleId vehicleId = VehicleId.New();
		m_Seats.Set(vehicleId, FakeSeatProvider.SixSeats);

		SquadOperationResult result = m_Commands.Execute(
			SquadOperationRequest.AssignVehicle(squad.Squad.Id, vehicleId));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(squad.Squad.AssignedVehicle, Is.EqualTo(vehicleId));
		Assert.That(squad.Squad.Deployment, Is.EqualTo(DeploymentMode.Embarked));
		Assert.That(m_Repository.VehicleSeats.CountVehicle(vehicleId), Is.EqualTo(3));

		Assert.That(
			m_Repository.VehicleSeats.TryGetSeatUnit(vehicleId, VehicleSeatId.Driver, out UnitId driver),
			Is.True);
		Assert.That(driver, Is.EqualTo(squad.Units[0]));
		Assert.That(
			m_Repository.VehicleSeats.TryGetSeatUnit(vehicleId, VehicleSeatId.Commander, out UnitId commander),
			Is.True);
		Assert.That(commander, Is.EqualTo(squad.Units[1]));
	}

	[Test]
	public void AssignVehicle_MoreUnitsThanSeats_Rejected()
	{
		SquadFixture squad = CreateSquad(7);
		VehicleId vehicleId = VehicleId.New();
		m_Seats.Set(vehicleId, FakeSeatProvider.SixSeats);

		SquadOperationResult result = m_Commands.Execute(
			SquadOperationRequest.AssignVehicle(squad.Squad.Id, vehicleId));

		Assert.That(result.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(result.Validation.HasCode(SquadValidationCode.NotEnoughVehicleSeats), Is.True);
		Assert.That(squad.Squad.AssignedVehicle.HasValue, Is.False);
		Assert.That(m_Repository.VehicleSeats.CountVehicle(vehicleId), Is.EqualTo(0));
	}

	[Test]
	public void AssignVehicle_UnassignClearsSeats()
	{
		SquadFixture squad = CreateSquad(3);
		VehicleId vehicleId = VehicleId.New();
		m_Seats.Set(vehicleId, FakeSeatProvider.SixSeats);

		Assert.That(m_Commands.Execute(
			SquadOperationRequest.AssignVehicle(squad.Squad.Id, vehicleId)).IsSuccess, Is.True);
		Assert.That(m_Commands.Execute(
			SquadOperationRequest.UnassignVehicle(squad.Squad.Id)).IsSuccess, Is.True);

		Assert.That(squad.Squad.AssignedVehicle.HasValue, Is.False);
		Assert.That(m_Repository.VehicleSeats.CountVehicle(vehicleId), Is.EqualTo(0));
	}

	[Test]
	public void AttachTransport_RequiresAllGuestUnitsToFit()
	{
		SquadFixture host = CreateSquad(2);
		VehicleId vehicleId = VehicleId.New();
		m_Seats.Set(vehicleId, FakeSeatProvider.SixSeats);
		Assert.That(m_Commands.Execute(
			SquadOperationRequest.AssignVehicle(host.Squad.Id, vehicleId)).IsSuccess, Is.True);

		SquadFixture fittingGuest = CreateSquad(4);
		Assert.That(m_Commands.Execute(
			SquadOperationRequest.AttachTransport(host.Squad.Id, fittingGuest.Squad.Id)).IsSuccess, Is.True);
		Assert.That(m_Repository.VehicleSeats.CountVehicle(vehicleId), Is.EqualTo(6));
		Assert.That(fittingGuest.Squad.TransportHostSquadId, Is.EqualTo(host.Squad.Id));

		Assert.That(m_Commands.Execute(
			SquadOperationRequest.DetachTransport(fittingGuest.Squad.Id)).IsSuccess, Is.True);

		SquadFixture oversizedGuest = CreateSquad(5);
		SquadOperationResult rejected = m_Commands.Execute(
			SquadOperationRequest.AttachTransport(host.Squad.Id, oversizedGuest.Squad.Id));
		Assert.That(rejected.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(rejected.Validation.HasCode(SquadValidationCode.TransportCapacityExceeded), Is.True);
	}

	[Test]
	public void AttachTransport_GuestOwnVehicleIsUnassigned()
	{
		SquadFixture host = CreateSquad(2);
		VehicleId hostVehicle = VehicleId.New();
		m_Seats.Set(hostVehicle, FakeSeatProvider.SixSeats);
		Assert.That(m_Commands.Execute(
			SquadOperationRequest.AssignVehicle(host.Squad.Id, hostVehicle)).IsSuccess, Is.True);

		SquadFixture guest = CreateSquad(3);
		VehicleId guestVehicle = VehicleId.New();
		m_Seats.Set(guestVehicle, FakeSeatProvider.SixSeats);
		Assert.That(m_Commands.Execute(
			SquadOperationRequest.AssignVehicle(guest.Squad.Id, guestVehicle)).IsSuccess, Is.True);

		SquadOperationResult result = m_Commands.Execute(
			SquadOperationRequest.AttachTransport(host.Squad.Id, guest.Squad.Id));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(guest.Squad.AssignedVehicle.HasValue, Is.False);
		Assert.That(m_Repository.VehicleSeats.CountVehicle(guestVehicle), Is.EqualTo(0));
		Assert.That(m_Repository.VehicleSeats.CountVehicle(hostVehicle), Is.EqualTo(5));
	}

	[Test]
	public void AssignSeat_DoesNotChangeSquadMembership()
	{
		SquadFixture host = CreateSquad(2);
		VehicleId vehicleId = VehicleId.New();
		m_Seats.Set(vehicleId, FakeSeatProvider.SixSeats);
		Assert.That(m_Commands.Execute(
			SquadOperationRequest.AssignVehicle(host.Squad.Id, vehicleId)).IsSuccess, Is.True);

		SquadFixture guest = CreateSquad(3);
		Assert.That(m_Commands.Execute(
			SquadOperationRequest.AttachTransport(host.Squad.Id, guest.Squad.Id)).IsSuccess, Is.True);

		UnitId guestUnit = guest.Units[0];
		Assert.That(m_Commands.Execute(
			SquadOperationRequest.AssignSeat(vehicleId, VehicleSeatId.RearLeft, guestUnit)).IsSuccess, Is.True);

		Assert.That(m_Repository.TryGetMembership(guestUnit, out SquadMembership membership), Is.True);
		Assert.That(membership.SquadId, Is.EqualTo(guest.Squad.Id));
		Assert.That(guest.Squad.UnitCount, Is.EqualTo(3));
		Assert.That(host.Squad.UnitCount, Is.EqualTo(2));
	}

	[Test]
	public void UnassignVehicle_AutoDetachesGuestAndClearsSeats()
	{
		SquadFixture host = CreateSquad(2);
		VehicleId vehicleId = VehicleId.New();
		m_Seats.Set(vehicleId, FakeSeatProvider.SixSeats);
		Assert.That(m_Commands.Execute(
			SquadOperationRequest.AssignVehicle(host.Squad.Id, vehicleId)).IsSuccess, Is.True);

		SquadFixture guest = CreateSquad(3);
		Assert.That(m_Commands.Execute(
			SquadOperationRequest.AttachTransport(host.Squad.Id, guest.Squad.Id)).IsSuccess, Is.True);

		Assert.That(m_Commands.Execute(
			SquadOperationRequest.UnassignVehicle(host.Squad.Id)).IsSuccess, Is.True);

		Assert.That(host.Squad.AssignedVehicle.HasValue, Is.False);
		Assert.That(guest.Squad.TransportHostSquadId.HasValue, Is.False);
		Assert.That(m_Repository.VehicleSeats.CountVehicle(vehicleId), Is.EqualTo(0));
	}

	private SquadFixture CreateSquad(int _unitCount)
	{
		SquadDefinition squad = m_Repository.AddSquad();
		List<UnitId> units = new List<UnitId>(_unitCount);
		int remaining = _unitCount;
		while (remaining > 0)
		{
			SubgroupDefinition subgroup = m_Repository.AddSubgroup(squad.Id);
			int count = Mathf.Min(4, remaining);
			for (int i = 0; i < count; i++)
			{
				UnitId unitId = UnitId.New();
				m_Repository.TryAddUnit(squad.Id, subgroup.Id, unitId);
				units.Add(unitId);
			}

			remaining -= count;
		}

		return new SquadFixture(squad, units);
	}

	private sealed class SquadFixture
	{
		public SquadFixture(SquadDefinition _squad, List<UnitId> _units)
		{
			Squad = _squad;
			Units = _units;
		}

		public SquadDefinition Squad { get; }
		public List<UnitId> Units { get; }
	}

	private sealed class FakeSeatProvider : IVehicleCapacityProvider, IVehicleBoardingSeatProvider
	{
		public static readonly VehicleSeatId[] SixSeats =
		{
			VehicleSeatId.Driver,
			VehicleSeatId.Commander,
			VehicleSeatId.Gunner,
			VehicleSeatId.RearLeft,
			VehicleSeatId.RearCenter,
			VehicleSeatId.RearRight
		};

		private readonly Dictionary<VehicleId, List<VehicleSeatId>> m_Seats =
			new Dictionary<VehicleId, List<VehicleSeatId>>();

		public void Set(VehicleId _vehicleId, VehicleSeatId[] _seats)
		{
			m_Seats[_vehicleId] = new List<VehicleSeatId>(_seats);
		}

		public bool TryGetCapacity(VehicleId _vehicleId, out int _capacity)
		{
			_capacity = 0;
			if (!m_Seats.TryGetValue(_vehicleId, out List<VehicleSeatId> seats))
				return false;
			_capacity = seats.Count;
			return true;
		}

		public bool TryGetBoardingSeats(VehicleId _vehicleId, List<VehicleSeatId> _seats)
		{
			if (_seats == null || !m_Seats.TryGetValue(_vehicleId, out List<VehicleSeatId> seats))
				return false;
			_seats.Clear();
			_seats.AddRange(seats);
			return true;
		}
	}
}
