using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class SquadCommandServiceTests
{
	private SquadRulesConfig m_Rules;
	private SquadRepository m_Repository;
	private SquadValidationService m_Validation;
	private SquadCommandService m_Service;
	private FakeEditabilityProvider m_Editability;

	[SetUp]
	public void SetUp()
	{
		m_Rules = ScriptableObject.CreateInstance<SquadRulesConfig>();
		m_Repository = new SquadRepository();
		m_Editability = new FakeEditabilityProvider();
		m_Validation = new SquadValidationService(m_Rules, new FakeVehicleCapacityProvider(6));
		m_Service = new SquadCommandService(
			m_Repository,
			m_Rules,
			m_Validation,
			m_Editability);
	}

	[TearDown]
	public void TearDown()
	{
		m_Repository.Clear();
		Object.DestroyImmediate(m_Rules);
	}

	[Test]
	public void CreateSquad_NineFreeUnits_SplitsIntoFourFourOne()
	{
		List<UnitId> units = CreateFreeUnits(9);
		SquadOperationResult result = m_Service.Execute(SquadOperationRequest.CreateSquad(units));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(m_Repository.Count, Is.EqualTo(1));

		SquadDefinition squad = m_Repository.GetSquadAt(0);
		Assert.That(squad.SubgroupCount, Is.EqualTo(3));
		Assert.That(squad.Subgroups[0].UnitCount, Is.EqualTo(4));
		Assert.That(squad.Subgroups[1].UnitCount, Is.EqualTo(4));
		Assert.That(squad.Subgroups[2].UnitCount, Is.EqualTo(1));
		Assert.That(Flatten(squad), Is.EqualTo(units));
	}

	[Test]
	public void CreateSquad_EmptySelection_CreatesDraft()
	{
		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.CreateSquad(new List<UnitId>()));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(m_Repository.Count, Is.EqualTo(1));

		SquadDefinition squad = m_Repository.GetSquadAt(0);
		Assert.That(squad.Lifecycle, Is.EqualTo(SquadLifecycleState.Draft));
		Assert.That(squad.UnitCount, Is.EqualTo(0));
		Assert.That(result.Validation.HasCode(SquadValidationCode.EmptyDraft), Is.True);
	}

	[Test]
	public void CreateSquad_PreservesWholeSubgroupBlock()
	{
		SquadFixture source = CreateSquad(3, 1);
		List<UnitId> freeUnits = CreateFreeUnits(2);
		List<UnitId> selection = new List<UnitId>();
		selection.AddRange(source.UnitsBySubgroup[0]);
		selection.AddRange(freeUnits);

		SquadOperationResult result = m_Service.Execute(SquadOperationRequest.CreateSquad(selection));

		Assert.That(result.IsSuccess, Is.True);
		SquadDefinition created = FindOtherSquad(source.Squad.Id);

		Assert.That(created.Subgroups[0].Id, Is.EqualTo(source.Subgroups[0].Id));
		Assert.That(created.Subgroups[0].UnitIds, Is.EqualTo(source.UnitsBySubgroup[0]));
		Assert.That(created.Subgroups[1].UnitIds, Is.EqualTo(freeUnits));
		Assert.That(source.Squad.SubgroupCount, Is.EqualTo(1));
		Assert.That(source.Squad.UnitCount, Is.EqualTo(1));
	}

	[Test]
	public void CreateSquad_PartialSubgroup_UsesNewSubgroupId()
	{
		SquadFixture source = CreateSquad(3);
		List<UnitId> selection = new List<UnitId>
		{
			source.UnitsBySubgroup[0][0],
			source.UnitsBySubgroup[0][1]
		};

		SquadOperationResult result = m_Service.Execute(SquadOperationRequest.CreateSquad(selection));

		Assert.That(result.IsSuccess, Is.True);
		SquadDefinition created = FindOtherSquad(source.Squad.Id);

		Assert.That(created.Subgroups[0].Id, Is.Not.EqualTo(source.Subgroups[0].Id));
		Assert.That(created.Subgroups[0].UnitIds, Is.EqualTo(selection));
		Assert.That(source.Squad.Subgroups[0].UnitIds, Is.EqualTo(new[] { source.UnitsBySubgroup[0][2] }));
	}

	[Test]
	public void MoveUnits_ToExistingSubgroup_AppendsInOrder()
	{
		SquadFixture target = CreateSquad(2);
		SquadFixture source = CreateSquad(2);

		SquadOperationResult result = m_Service.Execute(SquadOperationRequest.MoveUnits(
			source.Units,
			target.Squad.Id,
			target.Subgroups[0].Id));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(target.Subgroups[0].UnitIds, Is.EqualTo(new[]
		{
			target.UnitsBySubgroup[0][0],
			target.UnitsBySubgroup[0][1],
			source.UnitsBySubgroup[0][0],
			source.UnitsBySubgroup[0][1]
		}));
		Assert.That(source.Squad.UnitCount, Is.EqualTo(0));
		Assert.That(source.Squad.SubgroupCount, Is.EqualTo(0));
		Assert.That(m_Repository.TryGetSquad(source.Squad.Id, out _), Is.True);
	}

	[Test]
	public void MoveUnits_ToExistingSubgroup_OverflowRejectedAtomically()
	{
		SquadFixture target = CreateSquad(3);
		SquadFixture source = CreateSquad(2);

		SquadOperationResult result = m_Service.Execute(SquadOperationRequest.MoveUnits(
			source.Units,
			target.Squad.Id,
			target.Subgroups[0].Id));

		Assert.That(result.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(result.Validation.HasCode(SquadValidationCode.SubgroupUnitCapacityExceeded), Is.True);
		Assert.That(target.Subgroups[0].UnitCount, Is.EqualTo(3));
		Assert.That(source.Squad.UnitCount, Is.EqualTo(2));
		Assert.That(m_Repository.TryValidateIntegrity(out string error), Is.True, error);
	}

	[Test]
	public void MoveUnits_ToSquadHeader_PreservesBlocksAndPacksTheRest()
	{
		SquadFixture target = CreateSquad(1);
		SquadFixture source = CreateSquad(3, 1);
		List<UnitId> freeUnits = CreateFreeUnits(4);
		List<UnitId> selection = new List<UnitId>();
		selection.AddRange(source.UnitsBySubgroup[0]);
		selection.AddRange(freeUnits);

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.MoveUnits(selection, target.Squad.Id));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(target.Squad.SubgroupCount, Is.EqualTo(3));
		Assert.That(target.Squad.UnitCount, Is.EqualTo(8));
		Assert.That(target.Squad.Subgroups[1].Id, Is.EqualTo(source.Subgroups[0].Id));
		Assert.That(target.Squad.Subgroups[1].UnitIds, Is.EqualTo(source.UnitsBySubgroup[0]));
		Assert.That(target.Squad.Subgroups[2].UnitCount, Is.EqualTo(4));
		Assert.That(source.Squad.UnitCount, Is.EqualTo(1));
	}

	[Test]
	public void MoveUnits_AllAlreadyInTarget_NoOp()
	{
		SquadFixture target = CreateSquad(2);

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.MoveUnits(target.Units, target.Squad.Id));

		Assert.That(result.Status, Is.EqualTo(SquadOperationStatus.NoOp));
		Assert.That(m_Service.CanUndo, Is.False);
		Assert.That(target.Squad.UnitCount, Is.EqualTo(2));
		Assert.That(target.Squad.SubgroupCount, Is.EqualTo(1));
	}

	[Test]
	public void MoveUnits_MixedSelection_KeepsExistingAndAddsNew()
	{
		SquadFixture target = CreateSquad(1);
		SquadFixture source = CreateSquad(2);
		List<UnitId> selection = new List<UnitId> { target.Units[0] };
		selection.AddRange(source.Units);

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.MoveUnits(selection, target.Squad.Id));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(target.Squad.SubgroupCount, Is.EqualTo(2));
		Assert.That(target.Squad.UnitCount, Is.EqualTo(3));
		Assert.That(target.Squad.Subgroups[0].UnitIds, Is.EqualTo(target.UnitsBySubgroup[0]));
		Assert.That(target.Squad.Subgroups[1].UnitIds, Is.EqualTo(source.Units));
	}

	[Test]
	public void MoveUnits_ReorderInsideSubgroup_ChangesOnlyOrder()
	{
		SquadFixture target = CreateSquad(3);
		UnitId third = target.UnitsBySubgroup[0][2];

		SquadOperationResult result = m_Service.Execute(SquadOperationRequest.MoveUnits(
			new[] { third },
			target.Squad.Id,
			target.Subgroups[0].Id,
			0));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(target.Subgroups[0].UnitIds, Is.EqualTo(new[]
		{
			third,
			target.UnitsBySubgroup[0][0],
			target.UnitsBySubgroup[0][1]
		}));
	}

	[Test]
	public void SwapUnits_SameSubgroup_SwapsExactSlots_WithSingleUndoAndPreview()
	{
		SquadFixture squad = CreateSquad(4);
		UnitId first = squad.UnitsBySubgroup[0][0];
		UnitId last = squad.UnitsBySubgroup[0][3];
		List<SquadChangedEvent> events = new List<SquadChangedEvent>();
		m_Service.SquadChanged += events.Add;

		SquadOperationPreview preview = m_Service.Preview(
			SquadOperationRequest.SwapUnits(first, last));
		Assert.That(preview.CanApply, Is.True);
		Assert.That(squad.Subgroups[0].UnitIds, Is.EqualTo(new[]
		{
			first,
			squad.UnitsBySubgroup[0][1],
			squad.UnitsBySubgroup[0][2],
			last
		}));
		Assert.That(events.Count, Is.EqualTo(0));

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.SwapUnits(first, last));
		Assert.That(result.IsSuccess, Is.True);
		Assert.That(squad.Subgroups[0].UnitIds, Is.EqualTo(new[]
		{
			last,
			squad.UnitsBySubgroup[0][1],
			squad.UnitsBySubgroup[0][2],
			first
		}));
		Assert.That(squad.Squad.UnitCount, Is.EqualTo(4));
		Assert.That(events.Count, Is.EqualTo(1));
		Assert.That(events[0].Kind, Is.EqualTo(SquadChangeKind.UnitsMoved));
		Assert.That(events[0].AffectedSquads, Is.EqualTo(new[] { squad.Squad.Id }));

		Assert.That(m_Service.Undo().IsSuccess, Is.True);
		SquadDefinition restored = m_Repository.GetSquad(squad.Squad.Id);
		Assert.That(restored.Subgroups[0].UnitIds, Is.EqualTo(new[]
		{
			first,
			squad.UnitsBySubgroup[0][1],
			squad.UnitsBySubgroup[0][2],
			last
		}));

		Assert.That(m_Service.Redo().IsSuccess, Is.True);
		SquadDefinition reapplied = m_Repository.GetSquad(squad.Squad.Id);
		Assert.That(reapplied.Subgroups[0].UnitIds[0], Is.EqualTo(last));
		Assert.That(reapplied.Subgroups[0].UnitIds[3], Is.EqualTo(first));
		Assert.That(m_Repository.TryValidateIntegrity(out string error), Is.True, error);

		SquadOperationResult reverse = m_Service.Execute(
			SquadOperationRequest.SwapUnits(first, last));
		Assert.That(reverse.IsSuccess, Is.True);
		SquadDefinition reversed = m_Repository.GetSquad(squad.Squad.Id);
		Assert.That(reversed.Subgroups[0].UnitIds, Is.EqualTo(new[]
		{
			first,
			squad.UnitsBySubgroup[0][1],
			squad.UnitsBySubgroup[0][2],
			last
		}));
	}

	[Test]
	public void SwapUnits_DifferentSubgroups_SwapsSlots_WhenGroupsFull()
	{
		SquadFixture squad = CreateSquad(4, 4);
		UnitId first = squad.UnitsBySubgroup[0][1];
		UnitId second = squad.UnitsBySubgroup[1][2];

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.SwapUnits(first, second));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(squad.Subgroups[0].UnitIds[1], Is.EqualTo(second));
		Assert.That(squad.Subgroups[1].UnitIds[2], Is.EqualTo(first));
		Assert.That(squad.Subgroups[0].UnitCount, Is.EqualTo(4));
		Assert.That(squad.Subgroups[1].UnitCount, Is.EqualTo(4));
		Assert.That(m_Repository.TryValidateIntegrity(out string error), Is.True, error);

		Assert.That(m_Service.Undo().IsSuccess, Is.True);
		SquadDefinition restored = m_Repository.GetSquad(squad.Squad.Id);
		Assert.That(restored.Subgroups[0].UnitIds[1], Is.EqualTo(first));
		Assert.That(restored.Subgroups[1].UnitIds[2], Is.EqualTo(second));
	}

	[Test]
	public void SwapUnits_DifferentSquads_WithVehicle_ReseatsIncomingUnit()
	{
		SquadFixture firstSquad = CreateSquad(2);
		SquadFixture secondSquad = CreateSquad(2);
		UnitId first = firstSquad.UnitsBySubgroup[0][0];
		UnitId second = secondSquad.UnitsBySubgroup[0][1];
		VehicleId vehicleId = VehicleId.New();
		Assert.That(m_Service.Execute(
			SquadOperationRequest.AssignVehicle(firstSquad.Squad.Id, vehicleId)).IsSuccess, Is.True);
		Assert.That(m_Repository.VehicleSeats.TryGetUnitSeat(first, out _), Is.True);
		List<SquadChangedEvent> events = new List<SquadChangedEvent>();
		m_Service.SquadChanged += events.Add;

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.SwapUnits(first, second));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(firstSquad.Subgroups[0].UnitIds[0], Is.EqualTo(second));
		Assert.That(secondSquad.Subgroups[0].UnitIds[1], Is.EqualTo(first));
		Assert.That(firstSquad.Squad.UnitCount, Is.EqualTo(2));
		Assert.That(secondSquad.Squad.UnitCount, Is.EqualTo(2));
		Assert.That(m_Repository.TryGetMembership(first, out SquadMembership firstMembership), Is.True);
		Assert.That(firstMembership.SquadId, Is.EqualTo(secondSquad.Squad.Id));
		Assert.That(firstMembership.SubgroupId, Is.EqualTo(secondSquad.Subgroups[0].Id));
		Assert.That(m_Repository.TryGetMembership(second, out SquadMembership secondMembership), Is.True);
		Assert.That(secondMembership.SquadId, Is.EqualTo(firstSquad.Squad.Id));
		Assert.That(secondMembership.SubgroupId, Is.EqualTo(firstSquad.Subgroups[0].Id));
		Assert.That(m_Repository.VehicleSeats.IsSeated(first), Is.False);
		Assert.That(m_Repository.VehicleSeats.TryGetUnitSeat(second, out VehicleSeatPlacement seat), Is.True);
		Assert.That(seat.VehicleId, Is.EqualTo(vehicleId));
		Assert.That(m_Repository.VehicleSeats.CountVehicle(vehicleId), Is.EqualTo(2));
		Assert.That(events.Count, Is.EqualTo(1));
		Assert.That(events[0].AffectedSquads, Does.Contain(firstSquad.Squad.Id));
		Assert.That(events[0].AffectedSquads, Does.Contain(secondSquad.Squad.Id));
		Assert.That(m_Repository.TryValidateIntegrity(out string error), Is.True, error);
		Assert.That(m_Validation.Validate(m_Repository).HasErrors, Is.False);

		Assert.That(m_Service.Undo().IsSuccess, Is.True);
		Assert.That(m_Repository.TryGetMembership(first, out SquadMembership restoredMembership), Is.True);
		Assert.That(restoredMembership.SquadId, Is.EqualTo(firstSquad.Squad.Id));
		SquadDefinition restoredFirst = m_Repository.GetSquad(firstSquad.Squad.Id);
		SquadDefinition restoredSecond = m_Repository.GetSquad(secondSquad.Squad.Id);
		Assert.That(restoredFirst.Subgroups[0].UnitIds[0], Is.EqualTo(first));
		Assert.That(restoredSecond.Subgroups[0].UnitIds[1], Is.EqualTo(second));
		Assert.That(m_Repository.VehicleSeats.TryGetUnitSeat(first, out _), Is.True);
		Assert.That(m_Repository.VehicleSeats.IsSeated(second), Is.False);
	}

	[Test]
	public void SwapUnits_DifferentSquads_SingleUnitWithVehicle_SeatsIncomingUnit()
	{
		SquadFixture firstSquad = CreateSquad(1);
		SquadFixture secondSquad = CreateSquad(1);
		UnitId first = firstSquad.Units[0];
		UnitId second = secondSquad.Units[0];
		VehicleId vehicleId = VehicleId.New();
		Assert.That(m_Service.Execute(
			SquadOperationRequest.AssignVehicle(firstSquad.Squad.Id, vehicleId)).IsSuccess, Is.True);

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.SwapUnits(first, second));

		Assert.That(result.IsSuccess, Is.True);
		SquadDefinition updatedFirst = m_Repository.GetSquad(firstSquad.Squad.Id);
		Assert.That(updatedFirst.Subgroups[0].UnitIds, Is.EqualTo(new[] { second }));
		Assert.That(m_Repository.VehicleSeats.CountVehicle(vehicleId), Is.EqualTo(1));
		Assert.That(m_Repository.VehicleSeats.TryGetUnitSeat(second, out VehicleSeatPlacement seat), Is.True);
		Assert.That(seat.VehicleId, Is.EqualTo(vehicleId));
		Assert.That(m_Repository.VehicleSeats.IsSeated(first), Is.False);
		Assert.That(m_Validation.Validate(m_Repository).HasErrors, Is.False);
	}

	[Test]
	public void SwapUnits_HostAndPassenger_ReseatsBothUnits()
	{
		SquadFixture host = CreateSquad(1);
		SquadFixture guest = CreateSquad(1);
		VehicleId vehicleId = VehicleId.New();
		Assert.That(m_Service.Execute(
			SquadOperationRequest.AssignVehicle(host.Squad.Id, vehicleId)).IsSuccess, Is.True);
		Assert.That(m_Service.Execute(
			SquadOperationRequest.AttachTransport(host.Squad.Id, guest.Squad.Id)).IsSuccess, Is.True);
		Assert.That(m_Repository.VehicleSeats.CountVehicle(vehicleId), Is.EqualTo(2));
		UnitId hostUnit = host.Units[0];
		UnitId guestUnit = guest.Units[0];

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.SwapUnits(hostUnit, guestUnit));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(m_Repository.GetSquad(host.Squad.Id).Subgroups[0].UnitIds, Is.EqualTo(new[] { guestUnit }));
		Assert.That(m_Repository.GetSquad(guest.Squad.Id).Subgroups[0].UnitIds, Is.EqualTo(new[] { hostUnit }));
		Assert.That(m_Repository.VehicleSeats.CountVehicle(vehicleId), Is.EqualTo(2));
		Assert.That(m_Repository.VehicleSeats.TryGetUnitSeat(guestUnit, out _), Is.True);
		Assert.That(m_Repository.VehicleSeats.TryGetUnitSeat(hostUnit, out _), Is.True);
		Assert.That(m_Validation.Validate(m_Repository).HasErrors, Is.False);
	}

	[Test]
	public void SwapUnits_SameUnit_NoOp_AndNotInSquadRejected()
	{
		SquadFixture squad = CreateSquad(2);
		UnitId first = squad.UnitsBySubgroup[0][0];

		SquadOperationResult same = m_Service.Execute(
			SquadOperationRequest.SwapUnits(first, first));
		Assert.That(same.Status, Is.EqualTo(SquadOperationStatus.NoOp));
		Assert.That(m_Service.CanUndo, Is.False);

		SquadOperationResult empty = m_Service.Execute(
			SquadOperationRequest.SwapUnits(UnitId.Empty, first));
		Assert.That(empty.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(empty.Validation.HasCode(SquadValidationCode.InvalidRequest), Is.True);

		UnitId freeUnit = UnitId.New();
		SquadOperationResult missing = m_Service.Execute(
			SquadOperationRequest.SwapUnits(first, freeUnit));
		Assert.That(missing.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(missing.Validation.HasCode(SquadValidationCode.UnitNotInSquad), Is.True);
		Assert.That(m_Service.CanUndo, Is.False);
		Assert.That(squad.Subgroups[0].UnitIds, Is.EqualTo(squad.UnitsBySubgroup[0]));
	}

	[Test]
	public void SwapUnits_UnitInVehicle_RejectedAtomically()
	{
		SquadFixture squad = CreateSquad(2);
		UnitId first = squad.UnitsBySubgroup[0][0];
		UnitId second = squad.UnitsBySubgroup[0][1];
		m_Editability.Set(first, SquadUnitEditability.InVehicle);

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.SwapUnits(first, second));

		Assert.That(result.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(result.Validation.HasCode(SquadValidationCode.UnitIsInVehicle), Is.True);
		Assert.That(squad.Subgroups[0].UnitIds, Is.EqualTo(squad.UnitsBySubgroup[0]));
		Assert.That(m_Service.CanUndo, Is.False);
		Assert.That(m_Repository.TryValidateIntegrity(out string error), Is.True, error);
	}

	[Test]
	public void MoveUnits_SourceEmptied_Battle_DisbandsSource()
	{
		m_Service.Context = SquadEditingContext.Battle;
		SquadFixture target = CreateSquad(1);
		SquadFixture source = CreateSquad(2);

		SquadOperationResult result = m_Service.Execute(SquadOperationRequest.MoveUnits(
			source.Units,
			target.Squad.Id,
			target.Subgroups[0].Id));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(m_Repository.TryGetSquad(source.Squad.Id, out _), Is.False);
		Assert.That(m_Repository.Count, Is.EqualTo(1));
	}

	[Test]
	public void MoveUnits_SourceEmptied_Editor_KeepsEmptyDraft()
	{
		m_Service.Context = SquadEditingContext.Editor;
		SquadFixture target = CreateSquad(1);
		SquadFixture source = CreateSquad(2);

		SquadOperationResult result = m_Service.Execute(SquadOperationRequest.MoveUnits(
			source.Units,
			target.Squad.Id,
			target.Subgroups[0].Id));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(m_Repository.TryGetSquad(source.Squad.Id, out SquadDefinition sourceAfter), Is.True);
		Assert.That(sourceAfter.Lifecycle, Is.EqualTo(SquadLifecycleState.Draft));
		Assert.That(sourceAfter.UnitCount, Is.EqualTo(0));
		Assert.That(sourceAfter.SubgroupCount, Is.EqualTo(0));
	}

	[Test]
	public void MoveSubgroup_PreservesSubgroupIdAndUnitOrder()
	{
		SquadFixture source = CreateSquad(3);
		SquadFixture target = CreateSquad(1);
		SubgroupId movedGroupId = source.Subgroups[0].Id;

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.MoveSubgroup(movedGroupId, target.Squad.Id));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(target.Squad.SubgroupCount, Is.EqualTo(2));
		Assert.That(target.Squad.Subgroups[1].Id, Is.EqualTo(movedGroupId));
		Assert.That(target.Squad.Subgroups[1].UnitIds, Is.EqualTo(source.UnitsBySubgroup[0]));
		Assert.That(source.Squad.UnitCount, Is.EqualTo(0));
	}

	[Test]
	public void MoveSubgroup_IntoSubgroupLimit_Rejected()
	{
		m_Rules.MaxSubgroupsPerSquad = 1;
		SquadFixture source = CreateSquad(1);
		SquadFixture target = CreateSquad(1);

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.MoveSubgroup(source.Subgroups[0].Id, target.Squad.Id));

		Assert.That(result.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(result.Validation.HasCode(SquadValidationCode.SubgroupLimitExceeded), Is.True);
		Assert.That(target.Squad.SubgroupCount, Is.EqualTo(1));
		Assert.That(source.Squad.UnitCount, Is.EqualTo(1));
	}

	[Test]
	public void MergeSquads_AppendsSubgroupsAndDisbandsSource()
	{
		SquadFixture source = CreateSquad(2, 1);
		SquadFixture target = CreateSquad(1);

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.MergeSquads(source.Squad.Id, target.Squad.Id, true));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(m_Repository.TryGetSquad(source.Squad.Id, out _), Is.False);
		Assert.That(target.Squad.SubgroupCount, Is.EqualTo(3));
		Assert.That(target.Squad.UnitCount, Is.EqualTo(4));
		Assert.That(target.Squad.Subgroups[1].Id, Is.EqualTo(source.Subgroups[0].Id));
		Assert.That(target.Squad.Subgroups[2].Id, Is.EqualTo(source.Subgroups[1].Id));
	}

	[Test]
	public void MergeSquads_SourceWithVehicle_RequiresExplicitRelease()
	{
		SquadFixture source = CreateSquad(1);
		SquadFixture target = CreateSquad(1);
		VehicleId vehicleId = VehicleId.New();
		m_Repository.TryAssignVehicle(source.Squad.Id, vehicleId);

		SquadOperationResult rejected = m_Service.Execute(
			SquadOperationRequest.MergeSquads(source.Squad.Id, target.Squad.Id, false));

		Assert.That(rejected.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(rejected.Validation.HasCode(SquadValidationCode.VehicleReassignmentBlocked), Is.True);
		Assert.That(m_Repository.TryGetSquad(source.Squad.Id, out _), Is.True);
		Assert.That(m_Repository.TryGetSquadForVehicle(vehicleId, out _), Is.True);

		SquadOperationResult accepted = m_Service.Execute(
			SquadOperationRequest.MergeSquads(source.Squad.Id, target.Squad.Id, true));

		Assert.That(accepted.IsSuccess, Is.True);
		Assert.That(m_Repository.TryGetSquadForVehicle(vehicleId, out _), Is.False);
	}

	[Test]
	public void DisbandSquad_FreesUnitsAndVehicle()
	{
		SquadFixture squad = CreateSquad(2);
		VehicleId vehicleId = VehicleId.New();
		m_Repository.TryAssignVehicle(squad.Squad.Id, vehicleId);

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.DisbandSquad(squad.Squad.Id));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(m_Repository.Count, Is.EqualTo(0));
		Assert.That(m_Repository.ContainsUnit(squad.Units[0]), Is.False);
		Assert.That(m_Repository.TryGetSquadForVehicle(vehicleId, out _), Is.False);
		Assert.That(m_Repository.TryValidateIntegrity(out string error), Is.True, error);
	}

	[Test]
	public void DisbandSquad_UnitInVehicle_Rejected()
	{
		SquadFixture squad = CreateSquad(2);
		m_Editability.Set(squad.Units[0], SquadUnitEditability.InVehicle);

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.DisbandSquad(squad.Squad.Id));

		Assert.That(result.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(result.Validation.HasCode(SquadValidationCode.UnitIsInVehicle), Is.True);
		Assert.That(m_Repository.Count, Is.EqualTo(1));
		Assert.That(squad.Squad.UnitCount, Is.EqualTo(2));
	}

	[Test]
	public void RemoveUnits_Battle_CleansSquad()
	{
		m_Service.Context = SquadEditingContext.Battle;
		SquadFixture squad = CreateSquad(1);

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.RemoveUnits(new[] { squad.Units[0] }));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(m_Repository.Count, Is.EqualTo(0));
	}

	[Test]
	public void RemoveUnits_Editor_KeepsEmptyDraft()
	{
		m_Service.Context = SquadEditingContext.Editor;
		SquadFixture squad = CreateSquad(1);

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.RemoveUnits(new[] { squad.Units[0] }));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(m_Repository.TryGetSquad(squad.Squad.Id, out SquadDefinition after), Is.True);
		Assert.That(after.Lifecycle, Is.EqualTo(SquadLifecycleState.Draft));
		Assert.That(after.UnitCount, Is.EqualTo(0));
	}

	[Test]
	public void BattleCreationDisabled_Rejected()
	{
		m_Rules.AllowBattleSquadCreation = false;
		m_Service.Context = SquadEditingContext.Battle;
		List<UnitId> units = CreateFreeUnits(1);

		SquadOperationResult result = m_Service.Execute(SquadOperationRequest.CreateSquad(units));

		Assert.That(result.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(result.Validation.HasCode(SquadValidationCode.BattleSquadCreationDisabled), Is.True);
		Assert.That(m_Repository.Count, Is.EqualTo(0));
	}

	[Test]
	public void BattleReorganizationDisabled_Rejected()
	{
		m_Rules.AllowBattleReorganization = false;
		m_Service.Context = SquadEditingContext.Battle;
		SquadFixture target = CreateSquad(1);
		SquadFixture source = CreateSquad(1);

		SquadOperationResult result = m_Service.Execute(SquadOperationRequest.MoveUnits(
			source.Units,
			target.Squad.Id,
			target.Subgroups[0].Id));

		Assert.That(result.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(result.Validation.HasCode(SquadValidationCode.BattleReorganizationDisabled), Is.True);
	}

	[Test]
	public void CreateSquad_ExceedSubgroupLimit_RejectedAtomically()
	{
		m_Rules.MaxSubgroupsPerSquad = 2;
		List<UnitId> units = CreateFreeUnits(9);

		SquadOperationResult result = m_Service.Execute(SquadOperationRequest.CreateSquad(units));

		Assert.That(result.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(result.Validation.HasCode(SquadValidationCode.SubgroupLimitExceeded), Is.True);
		Assert.That(m_Repository.Count, Is.EqualTo(0));
	}

	[Test]
	public void CreateSquad_UnitInVehicle_Rejected()
	{
		List<UnitId> units = CreateFreeUnits(1);
		m_Editability.Set(units[0], SquadUnitEditability.InVehicle);

		SquadOperationResult result = m_Service.Execute(SquadOperationRequest.CreateSquad(units));

		Assert.That(result.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(result.Validation.HasCode(SquadValidationCode.UnitIsInVehicle), Is.True);
		Assert.That(m_Repository.Count, Is.EqualTo(0));
	}

	[Test]
	public void Undo_RestoresCompositionAndIds()
	{
		SquadFixture source = CreateSquad(2);
		SquadFixture target = CreateSquad();
		SubgroupId originalGroupId = source.Subgroups[0].Id;
		List<UnitId> originalUnits = new List<UnitId>(source.Units);

		SquadOperationResult moved = m_Service.Execute(
			SquadOperationRequest.MoveSubgroup(originalGroupId, target.Squad.Id));
		Assert.That(moved.IsSuccess, Is.True);
		Assert.That(target.Squad.SubgroupCount, Is.EqualTo(1));

		SquadOperationResult undo = m_Service.Undo();

		Assert.That(undo.IsSuccess, Is.True);
		Assert.That(m_Repository.TryGetSquad(source.Squad.Id, out SquadDefinition sourceAfter), Is.True);
		Assert.That(sourceAfter.SubgroupCount, Is.EqualTo(1));
		Assert.That(sourceAfter.Subgroups[0].Id, Is.EqualTo(originalGroupId));
		Assert.That(sourceAfter.Subgroups[0].UnitIds, Is.EqualTo(originalUnits));
		Assert.That(m_Repository.TryGetSquad(target.Squad.Id, out SquadDefinition targetAfter), Is.True);
		Assert.That(targetAfter.SubgroupCount, Is.EqualTo(0));
	}

	[Test]
	public void Redo_ReappliesLastCommand()
	{
		SquadFixture source = CreateSquad(2);
		SquadFixture target = CreateSquad();
		SubgroupId groupId = source.Subgroups[0].Id;

		Assert.That(m_Service.Execute(
			SquadOperationRequest.MoveSubgroup(groupId, target.Squad.Id)).IsSuccess, Is.True);
		Assert.That(m_Service.Undo().IsSuccess, Is.True);

		SquadOperationResult redo = m_Service.Redo();

		Assert.That(redo.IsSuccess, Is.True);
		Assert.That(m_Repository.TryGetSquad(source.Squad.Id, out SquadDefinition sourceAfter), Is.True);
		Assert.That(m_Repository.TryGetSquad(target.Squad.Id, out SquadDefinition targetAfter), Is.True);
		Assert.That(sourceAfter.UnitCount, Is.EqualTo(0));
		Assert.That(targetAfter.Subgroups[0].Id, Is.EqualTo(groupId));
	}

	[Test]
	public void Redo_ClearedByNewCommand()
	{
		List<UnitId> units = CreateFreeUnits(1);
		Assert.That(m_Service.Execute(SquadOperationRequest.CreateSquad(units)).IsSuccess, Is.True);
		Assert.That(m_Service.Undo().IsSuccess, Is.True);
		Assert.That(m_Service.CanRedo, Is.True);

		Assert.That(m_Service.Execute(
			SquadOperationRequest.CreateSquad(CreateFreeUnits(1))).IsSuccess, Is.True);

		Assert.That(m_Service.CanRedo, Is.False);
	}

	[Test]
	public void Undo_BlockedWhenUnitNowInVehicle()
	{
		SquadFixture source = CreateSquad(2);
		SquadFixture target = CreateSquad();
		SubgroupId groupId = source.Subgroups[0].Id;

		Assert.That(m_Service.Execute(
			SquadOperationRequest.MoveSubgroup(groupId, target.Squad.Id)).IsSuccess, Is.True);

		m_Editability.Set(source.Units[0], SquadUnitEditability.InVehicle);
		SquadOperationResult undo = m_Service.Undo();

		Assert.That(undo.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(undo.Validation.HasCode(SquadValidationCode.UnitIsInVehicle), Is.True);
		Assert.That(m_Repository.TryGetSquad(target.Squad.Id, out SquadDefinition targetAfter), Is.True);
		Assert.That(targetAfter.SubgroupCount, Is.EqualTo(1));
	}

	[Test]
	public void Undo_RestoresVehicleAssignmentAfterMerge()
	{
		SquadFixture source = CreateSquad(1);
		SquadFixture target = CreateSquad(1);
		VehicleId vehicleId = VehicleId.New();
		m_Repository.TryAssignVehicle(source.Squad.Id, vehicleId);

		Assert.That(m_Service.Execute(
			SquadOperationRequest.MergeSquads(source.Squad.Id, target.Squad.Id, true)).IsSuccess, Is.True);
		Assert.That(m_Repository.TryGetSquadForVehicle(vehicleId, out _), Is.False);

		SquadOperationResult undo = m_Service.Undo();

		Assert.That(undo.IsSuccess, Is.True);
		Assert.That(m_Repository.TryGetSquadForVehicle(vehicleId, out SquadId owner), Is.True);
		Assert.That(owner, Is.EqualTo(source.Squad.Id));
	}

	[Test]
	public void Preview_DoesNotMutateRepository()
	{
		List<UnitId> units = CreateFreeUnits(3);

		SquadOperationPreview preview = m_Service.Preview(SquadOperationRequest.CreateSquad(units));

		Assert.That(preview.CanApply, Is.True);
		Assert.That(preview.Cards.Count, Is.EqualTo(1));
		Assert.That(m_Repository.Count, Is.EqualTo(0));
		Assert.That(m_Service.CanUndo, Is.False);
	}

	[Test]
	public void Preview_ReportsOverflowWithoutMutation()
	{
		SquadFixture target = CreateSquad(3);
		SquadFixture source = CreateSquad(2);

		SquadOperationPreview preview = m_Service.Preview(SquadOperationRequest.MoveUnits(
			source.Units,
			target.Squad.Id,
			target.Subgroups[0].Id));

		Assert.That(preview.CanApply, Is.False);
		Assert.That(preview.Validation.HasCode(SquadValidationCode.SubgroupUnitCapacityExceeded), Is.True);
		Assert.That(target.Subgroups[0].UnitCount, Is.EqualTo(3));
		Assert.That(source.Squad.UnitCount, Is.EqualTo(2));
	}

	[Test]
	public void SquadChanged_FiresOncePerTransaction()
	{
		SquadFixture target = CreateSquad(1);
		SquadFixture source = CreateSquad(1);
		List<SquadChangedEvent> events = new List<SquadChangedEvent>();
		m_Service.SquadChanged += events.Add;

		SquadOperationResult result = m_Service.Execute(SquadOperationRequest.MoveUnits(
			source.Units,
			target.Squad.Id,
			target.Subgroups[0].Id));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(events.Count, Is.EqualTo(1));
		Assert.That(events[0].Kind, Is.EqualTo(SquadChangeKind.UnitsMoved));
		Assert.That(events[0].AffectedSquads, Does.Contain(target.Squad.Id));
		Assert.That(events[0].AffectedSquads, Does.Contain(source.Squad.Id));
	}

	[Test]
	public void ReorderSubgroup_ChangesOrderAndUndoRestoresIt()
	{
		SquadFixture squad = CreateSquad(1, 1, 1);
		SubgroupId[] originalOrder =
		{
			squad.Subgroups[0].Id,
			squad.Subgroups[1].Id,
			squad.Subgroups[2].Id
		};

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.ReorderSubgroup(squad.Squad.Id, originalOrder[2], 0));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(squad.Squad.Subgroups[0].Id, Is.EqualTo(originalOrder[2]));
		Assert.That(squad.Squad.Subgroups[1].Id, Is.EqualTo(originalOrder[0]));
		Assert.That(squad.Squad.Subgroups[2].Id, Is.EqualTo(originalOrder[1]));

		Assert.That(m_Service.Undo().IsSuccess, Is.True);
		Assert.That(m_Repository.TryGetSquad(squad.Squad.Id, out SquadDefinition after), Is.True);
		Assert.That(after.Subgroups[0].Id, Is.EqualTo(originalOrder[0]));
		Assert.That(after.Subgroups[1].Id, Is.EqualTo(originalOrder[1]));
		Assert.That(after.Subgroups[2].Id, Is.EqualTo(originalOrder[2]));
	}

	[Test]
	public void AssignAndUnassignVehicle_WorkAndUndo()
	{
		SquadFixture squad = CreateSquad(1);
		VehicleId vehicleId = VehicleId.New();

		SquadOperationResult assigned = m_Service.Execute(
			SquadOperationRequest.AssignVehicle(squad.Squad.Id, vehicleId));
		Assert.That(assigned.IsSuccess, Is.True);
		Assert.That(m_Repository.TryGetSquadForVehicle(vehicleId, out SquadId owner), Is.True);
		Assert.That(owner, Is.EqualTo(squad.Squad.Id));

		SquadOperationResult unassigned = m_Service.Execute(
			SquadOperationRequest.UnassignVehicle(squad.Squad.Id));
		Assert.That(unassigned.IsSuccess, Is.True);
		Assert.That(m_Repository.TryGetSquadForVehicle(vehicleId, out _), Is.False);

		Assert.That(m_Service.Undo().IsSuccess, Is.True);
		Assert.That(m_Repository.TryGetSquadForVehicle(vehicleId, out _), Is.True);

		Assert.That(m_Service.Undo().IsSuccess, Is.True);
		Assert.That(m_Repository.TryGetSquadForVehicle(vehicleId, out _), Is.False);
	}

	[Test]
	public void AssignVehicle_RejectsVehicleOwnedByAnotherSquad()
	{
		SquadFixture first = CreateSquad(1);
		SquadFixture second = CreateSquad(1);
		VehicleId vehicleId = VehicleId.New();

		Assert.That(m_Service.Execute(
			SquadOperationRequest.AssignVehicle(first.Squad.Id, vehicleId)).IsSuccess, Is.True);

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.AssignVehicle(second.Squad.Id, vehicleId));

		Assert.That(result.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(result.Validation.HasCode(SquadValidationCode.VehicleReassignmentBlocked), Is.True);
		Assert.That(m_Repository.TryGetSquadForVehicle(vehicleId, out SquadId owner), Is.True);
		Assert.That(owner, Is.EqualTo(first.Squad.Id));
	}

	[Test]
	public void AssignVehicle_BlockedWhenUnitInVehicle()
	{
		SquadFixture squad = CreateSquad(1);
		VehicleId vehicleId = VehicleId.New();
		m_Editability.Set(squad.Units[0], SquadUnitEditability.InVehicle);

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.AssignVehicle(squad.Squad.Id, vehicleId));

		Assert.That(result.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(result.Validation.HasCode(SquadValidationCode.UnitIsInVehicle), Is.True);
		Assert.That(m_Repository.TryGetSquadForVehicle(vehicleId, out _), Is.False);
	}

	[Test]
	public void SetDeployment_WithVehicle_ChangesModeAndUndoRestores()
	{
		SquadFixture squad = CreateSquad(1);
		VehicleId vehicleId = VehicleId.New();
		Assert.That(m_Service.Execute(
			SquadOperationRequest.AssignVehicle(squad.Squad.Id, vehicleId)).IsSuccess, Is.True);

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.SetDeployment(squad.Squad.Id, DeploymentMode.NearVehicle));

		Assert.That(result.IsSuccess, Is.True);
		Assert.That(squad.Squad.Deployment, Is.EqualTo(DeploymentMode.NearVehicle));

		Assert.That(m_Service.Undo().IsSuccess, Is.True);
		Assert.That(m_Repository.TryGetSquad(squad.Squad.Id, out SquadDefinition after), Is.True);
		Assert.That(after.Deployment, Is.EqualTo(DeploymentMode.Embarked));
	}

	[Test]
	public void SetDeployment_EmbarkedWithoutVehicle_Rejected()
	{
		SquadFixture squad = CreateSquad(1);

		SquadOperationResult result = m_Service.Execute(
			SquadOperationRequest.SetDeployment(squad.Squad.Id, DeploymentMode.Embarked));

		Assert.That(result.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(result.Validation.HasCode(SquadValidationCode.DeploymentRequiresVehicle), Is.True);
		Assert.That(squad.Squad.Deployment, Is.EqualTo(DeploymentMode.MissionDefault));
	}
	[Test]
	public void Undo_VehicleAssignment_BlockedWhenUnitBoarded()
	{
		SquadFixture squad = CreateSquad(1);
		VehicleId vehicleId = VehicleId.New();

		Assert.That(m_Service.Execute(
			SquadOperationRequest.AssignVehicle(squad.Squad.Id, vehicleId)).IsSuccess, Is.True);

		m_Editability.Set(squad.Units[0], SquadUnitEditability.InVehicle);
		SquadOperationResult undo = m_Service.Undo();

		Assert.That(undo.Status, Is.EqualTo(SquadOperationStatus.Rejected));
		Assert.That(undo.Validation.HasCode(SquadValidationCode.UnitIsInVehicle), Is.True);
		Assert.That(m_Repository.TryGetSquadForVehicle(vehicleId, out _), Is.True);
	}
	private SquadFixture CreateSquad(params int[] _subgroupSizes)
	{
		SquadFixture fixture = new SquadFixture
		{
			Squad = m_Repository.AddSquad(),
			UnitsBySubgroup = new List<UnitId>[_subgroupSizes.Length]
		};

		for (int i = 0; i < _subgroupSizes.Length; i++)
		{
			SubgroupDefinition subgroup = m_Repository.AddSubgroup(fixture.Squad.Id);
			fixture.Subgroups.Add(subgroup);
			List<UnitId> units = new List<UnitId>(_subgroupSizes[i]);
			fixture.UnitsBySubgroup[i] = units;

			for (int j = 0; j < _subgroupSizes[i]; j++)
			{
				UnitId unitId = UnitId.New();
				Assert.That(m_Repository.TryAddUnit(fixture.Squad.Id, subgroup.Id, unitId), Is.True);
				units.Add(unitId);
				fixture.Units.Add(unitId);
			}
		}

		if (fixture.Units.Count > 0)
			fixture.Squad.Lifecycle = SquadLifecycleState.Active;

		return fixture;
	}

	private SquadDefinition FindOtherSquad(SquadId _excludedSquadId)
	{
		for (int i = 0; i < m_Repository.Count; i++)
		{
			SquadDefinition squad = m_Repository.GetSquadAt(i);
			if (squad != null && squad.Id != _excludedSquadId)
				return squad;
		}

		return null;
	}

	private static List<UnitId> CreateFreeUnits(int _count)
	{
		List<UnitId> units = new List<UnitId>(_count);
		for (int i = 0; i < _count; i++)
			units.Add(UnitId.New());

		return units;
	}

	private static List<UnitId> Flatten(SquadDefinition _squad)
	{
		List<UnitId> units = new List<UnitId>(_squad.UnitCount);
		for (int i = 0; i < _squad.Subgroups.Count; i++)
			units.AddRange(_squad.Subgroups[i].UnitIds);

		return units;
	}

	private sealed class SquadFixture
	{
		public SquadDefinition Squad;
		public readonly List<SubgroupDefinition> Subgroups = new List<SubgroupDefinition>();
		public readonly List<UnitId> Units = new List<UnitId>();
		public List<UnitId>[] UnitsBySubgroup;
	}

	private sealed class FakeVehicleCapacityProvider : IVehicleCapacityProvider
	{
		private readonly int m_Capacity;

		public FakeVehicleCapacityProvider(int _capacity)
		{
			m_Capacity = _capacity;
		}

		public bool TryGetCapacity(VehicleId _vehicleId, out int _capacity)
		{
			_capacity = _vehicleId.IsEmpty ? 0 : m_Capacity;
			return !_vehicleId.IsEmpty;
		}
	}

	private sealed class FakeEditabilityProvider : ISquadUnitEditabilityProvider
	{
		private readonly Dictionary<UnitId, SquadUnitEditability> m_States =
			new Dictionary<UnitId, SquadUnitEditability>();

		public void Set(UnitId _unitId, SquadUnitEditability _state)
		{
			m_States[_unitId] = _state;
		}

		public SquadUnitEditability GetEditability(UnitId _unitId)
		{
			return m_States.TryGetValue(_unitId, out SquadUnitEditability state)
				? state
				: SquadUnitEditability.Editable;
		}
	}
}
