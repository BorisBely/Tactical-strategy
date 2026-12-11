using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class AIUnitGroupBehaviourTests
{
	[SetUp]
	public void SetUp()
	{
		TacticalGroupBoard.Clear();
		TacticalGroupFormationDistribution.Reset();
		TacticalGroupCohesion.Clear();
	}

	[TearDown]
	public void TearDown()
	{
		TacticalGroupBoard.Clear();
		TacticalGroupFormationDistribution.Reset();
		TacticalGroupCohesion.Clear();
	}

	[Test]
	public void Spacing_MatchesPrototype()
	{
		Assert.That(TacticalGroupFormationLayout.SpacingMeters(TacticalGroupSpacing.Compact),
			Is.EqualTo(1.75f).Within(0.0001f));
		Assert.That(TacticalGroupFormationLayout.SpacingMeters(TacticalGroupSpacing.Normal),
			Is.EqualTo(2.5f).Within(0.0001f));
		Assert.That(TacticalGroupFormationLayout.SpacingMeters(TacticalGroupSpacing.Wide),
			Is.EqualTo(3.75f).Within(0.0001f));
	}

	[Test]
	public void ColumnAndCompressedOffsets_AreBehindTheLeader()
	{
		Assert.That(TacticalGroupFormationLayout.GetLocalOffset(
				TacticalGroupFormationKind.Column, TacticalGroupSpacing.Normal, 1, 3),
			Is.EqualTo(new Vector3(0f, 0f, -2.5f)));
		Assert.That(TacticalGroupFormationLayout.GetLocalOffset(
				TacticalGroupFormationKind.Column, TacticalGroupSpacing.Normal, 2, 3),
			Is.EqualTo(new Vector3(0f, 0f, -5f)));
		Assert.That(TacticalGroupFormationLayout.GetLocalOffset(
				TacticalGroupFormationKind.CompressedColumn, TacticalGroupSpacing.Normal, 1, 3),
			Is.EqualTo(new Vector3(0f, 0f, -1.375f)));
		Assert.That(TacticalGroupFormationLayout.GetLocalOffset(
				TacticalGroupFormationKind.Column, TacticalGroupSpacing.Normal, 0, 3),
			Is.EqualTo(Vector3.zero));
		Assert.That(TacticalGroupFormationLayout.GetLocalOffset(
				TacticalGroupFormationKind.Column, TacticalGroupSpacing.Normal, 3, 3),
			Is.EqualTo(Vector3.zero));
	}

	[Test]
	public void LineAndWedgeOffsets_AlternateSides()
	{
		Assert.That(TacticalGroupFormationLayout.GetLocalOffset(
				TacticalGroupFormationKind.Line, TacticalGroupSpacing.Normal, 1, 4),
			Is.EqualTo(new Vector3(2.5f, 0f, 0f)));
		Assert.That(TacticalGroupFormationLayout.GetLocalOffset(
				TacticalGroupFormationKind.Line, TacticalGroupSpacing.Normal, 2, 4),
			Is.EqualTo(new Vector3(-2.5f, 0f, 0f)));
		Assert.That(TacticalGroupFormationLayout.GetLocalOffset(
				TacticalGroupFormationKind.Line, TacticalGroupSpacing.Normal, 3, 4),
			Is.EqualTo(new Vector3(5f, 0f, 0f)));
		Assert.That(TacticalGroupFormationLayout.GetLocalOffset(
				TacticalGroupFormationKind.Wedge, TacticalGroupSpacing.Normal, 1, 3),
			Is.EqualTo(new Vector3(-1.75f, 0f, -2.5f)));
		Assert.That(TacticalGroupFormationLayout.GetLocalOffset(
				TacticalGroupFormationKind.Wedge, TacticalGroupSpacing.Normal, 2, 3),
			Is.EqualTo(new Vector3(1.75f, 0f, -2.5f)));
	}

	[Test]
	public void RotationAndWorldPosition_UseFormationDirection()
	{
		Assert.That(TacticalGroupFormationLayout.RotateOffset(
				new Vector3(0f, 0f, -2.5f), Vector3.right),
			Is.EqualTo(new Vector3(-2.5f, 0f, 0f)));
		Assert.That(TacticalGroupFormationLayout.PreferredWorldPosition(
				new Vector3(10f, 0f, 10f),
				TacticalGroupFormationKind.Column,
				TacticalGroupSpacing.Normal,
				Vector3.forward,
				1,
				3),
			Is.EqualTo(new Vector3(10f, 0f, 7.5f)));
	}

	[Test]
	public void SectorDefaults_AndPlanarForwardFallback()
	{
		TacticalGroupSector sector = TacticalGroupSector.Default;
		Assert.That(sector.HalfAngleDegrees, Is.EqualTo(45f));
		Assert.That(sector.Direction, Is.EqualTo(Vector3.forward));
		Assert.That(TacticalGroupSector.PlanarForward(Vector3.zero), Is.EqualTo(Vector3.forward));
	}

	[Test]
	public void GroupMembership_LeaderFirstAndRoleMapping()
	{
		var group = new TacticalGroup(5, 5);
		Assert.That(group.MemberCount, Is.EqualTo(1));
		Assert.That(group.TryAdd(3), Is.True);
		Assert.That(group.TryAdd(1), Is.True);
		Assert.That(group.TryAdd(1), Is.False);
		Assert.That(group.MemberAt(0), Is.EqualTo(5));
		Assert.That(group.RoleOf(5), Is.EqualTo(TacticalGroupRole.Leader));
		Assert.That(group.RoleOf(1), Is.EqualTo(TacticalGroupRole.Member));
	}

	[Test]
	public void GroupLeaderFallback_PicksLowestMember()
	{
		var group = new TacticalGroup(5, 5);
		group.TryAdd(3);
		group.TryAdd(1);
		Assert.That(group.Remove(5), Is.True);
		Assert.That(group.LeaderUnitId, Is.EqualTo(1));
		Assert.That(group.Integrity, Is.EqualTo(TacticalGroupFormationIntegrity.Degraded));
		Assert.That(group.MemberCount, Is.EqualTo(2));
	}

	[Test]
	public void GroupBoard_TracksUniqueMembership()
	{
		TacticalGroup group = TacticalGroupBoard.Create(5);
		Assert.That(group, Is.Not.Null);
		Assert.That(TacticalGroupBoard.TryJoin(group, 1), Is.True);
		Assert.That(TacticalGroupBoard.TryJoin(group, 1), Is.False);
		Assert.That(TacticalGroupBoard.MembershipValid(), Is.True);
		Assert.That(TacticalGroupBoard.TryGetGroupOf(1, out TacticalGroup memberGroup), Is.True);
		Assert.That(ReferenceEquals(memberGroup, group), Is.True);

		Assert.That(TacticalGroupBoard.TryLeave(1), Is.True);
		Assert.That(TacticalGroupBoard.TryGetGroupOf(1, out _), Is.False);
		Assert.That(TacticalGroupBoard.MembershipValid(), Is.True);
	}

	[Test]
	public void FormationDistribution_PlacesMembersOnPreferredPositions()
	{
		var group = new TacticalGroup(3, 1);
		group.TryAdd(2);
		group.TryAdd(3);
		group.SetFormation(TacticalGroupFormationKind.Column);
		group.SetSpacing(TacticalGroupSpacing.Normal);
		group.SetDirection(Vector3.forward);

		FormationDistributionSnapshot snapshot =
			TacticalGroupFormationDistribution.Build(group, Vector3.zero);
		Assert.That(snapshot.GroupId, Is.EqualTo(3));
		Assert.That(snapshot.LeaderUnitId, Is.EqualTo(1));
		Assert.That(snapshot.Generated, Is.EqualTo(3));
		Assert.That(snapshot.Valid, Is.EqualTo(3));
		Assert.That(TacticalGroupFormationDistribution.TryGetMember(
				in snapshot, 2, out FormationDistributionMember member),
			Is.True);
		Assert.That(member.MemberIndex, Is.EqualTo(1));
		Assert.That(member.PreferredWorldPosition, Is.EqualTo(new Vector3(0f, 0f, -2.5f)));
	}

	[Test]
	public void Cohesion_AlignedWhenMembersHoldFormation()
	{
		var group = new TacticalGroup(3, 1);
		group.TryAdd(2);
		group.TryAdd(3);
		group.SetFormation(TacticalGroupFormationKind.Column);
		group.SetSpacing(TacticalGroupSpacing.Normal);

		FormationDistributionSnapshot snapshot =
			TacticalGroupFormationDistribution.Build(group, Vector3.zero);
		var samples = new List<TacticalGroupMemberSample>();
		for (int i = 0; i < snapshot.Members.Length; i++)
		{
			samples.Add(new TacticalGroupMemberSample(
				snapshot.Members[i].UnitId,
				snapshot.Members[i].PreferredWorldPosition,
				true));
		}

		TacticalGroupCohesionSnapshot cohesion =
			TacticalGroupCohesion.Evaluate(group, Vector3.zero, samples);
		Assert.That(cohesion.State, Is.EqualTo(TacticalGroupCohesionState.Aligned));
		Assert.That(cohesion.InvalidMembers, Is.EqualTo(0));
		Assert.That(cohesion.DeviantMembers, Is.EqualTo(0));
	}

	[Test]
	public void Cohesion_InvalidMemberBreaksFormation()
	{
		var group = new TacticalGroup(3, 1);
		group.TryAdd(2);
		group.TryAdd(3);
		FormationDistributionSnapshot snapshot =
			TacticalGroupFormationDistribution.Build(group, Vector3.zero);
		var samples = new List<TacticalGroupMemberSample>
		{
			new TacticalGroupMemberSample(
				snapshot.Members[0].UnitId,
				snapshot.Members[0].PreferredWorldPosition,
				true),
			new TacticalGroupMemberSample(
				snapshot.Members[1].UnitId,
				snapshot.Members[1].PreferredWorldPosition,
				false),
			new TacticalGroupMemberSample(
				snapshot.Members[2].UnitId,
				snapshot.Members[2].PreferredWorldPosition,
				true)
		};
		TacticalGroupCohesionSnapshot cohesion =
			TacticalGroupCohesion.Evaluate(group, Vector3.zero, samples);
		Assert.That(cohesion.InvalidMembers, Is.EqualTo(1));
		Assert.That(cohesion.State, Is.EqualTo(TacticalGroupCohesionState.Broken));
	}

	[Test]
	public void Cohesion_StrainsWhenOneMemberLags()
	{
		var group = new TacticalGroup(3, 1);
		group.TryAdd(2);
		group.TryAdd(3);
		FormationDistributionSnapshot snapshot =
			TacticalGroupFormationDistribution.Build(group, Vector3.zero);
		var samples = new List<TacticalGroupMemberSample>
		{
			new TacticalGroupMemberSample(
				snapshot.Members[0].UnitId,
				snapshot.Members[0].PreferredWorldPosition,
				true),
			new TacticalGroupMemberSample(
				snapshot.Members[1].UnitId,
				snapshot.Members[1].PreferredWorldPosition + Vector3.right * 4f,
				true),
			new TacticalGroupMemberSample(
				snapshot.Members[2].UnitId,
				snapshot.Members[2].PreferredWorldPosition,
				true)
		};
		TacticalGroupCohesionSnapshot cohesion =
			TacticalGroupCohesion.Evaluate(group, Vector3.zero, samples);
		Assert.That(cohesion.InvalidMembers, Is.EqualTo(0));
		Assert.That(cohesion.State, Is.EqualTo(TacticalGroupCohesionState.Strained));
	}

	[Test]
	public void CqbRoles_FollowSequenceRank()
	{
		Assert.That(TacticalCqbPositionDistribution.RoleAt(-1),
			Is.EqualTo(CqbPositionRole.Lead));
		Assert.That(TacticalCqbPositionDistribution.RoleAt(0),
			Is.EqualTo(CqbPositionRole.Lead));
		Assert.That(TacticalCqbPositionDistribution.RoleAt(1),
			Is.EqualTo(CqbPositionRole.Left));
		Assert.That(TacticalCqbPositionDistribution.RoleAt(2),
			Is.EqualTo(CqbPositionRole.Right));
		Assert.That(TacticalCqbPositionDistribution.RoleAt(3),
			Is.EqualTo(CqbPositionRole.Follow));
		Assert.That(TacticalCqbPositionDistribution.RoleAt(10),
			Is.EqualTo(CqbPositionRole.Follow));
	}

	[Test]
	public void CqbEntryContract_NoneContainsNoMember()
	{
		CqbEntryContract none = CqbEntryContract.None;
		Assert.That(none.ContainsMember(1), Is.False);
		Assert.That(none.Valid, Is.False);
	}
}
