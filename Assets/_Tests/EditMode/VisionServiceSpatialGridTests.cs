using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class VisionServiceSpatialGridTests
{
	private readonly List<GameObject> m_Spawned = new List<GameObject>(16);
	private readonly List<UnitVision> m_Units = new List<UnitVision>(16);
	private readonly List<UnitVision> m_Results = new List<UnitVision>(16);
	private UnitVisionRegistry m_RegistryA;
	private UnitVisionRegistry m_RegistryB;
	private VisionSpatialGrid m_Grid;

	[SetUp]
	public void SetUp()
	{
		m_RegistryA = MakeRegistry("RegistryA");
		m_RegistryB = MakeRegistry("RegistryB");
		m_Grid = new VisionSpatialGrid(10f);
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			if (m_Spawned[i] != null)
				Object.DestroyImmediate(m_Spawned[i]);
		}

		m_Spawned.Clear();
		m_Units.Clear();
		m_Results.Clear();
	}

	[Test]
	public void QueryWithin_FiltersTeamRegistryAndRadius()
	{
		UnitVision player = MakeUnit("Player", new Vector3(0f, 0f, 0f));
		UnitVision enemyNear = MakeUnit("EnemyNear", new Vector3(5f, 0f, 0f));
		UnitVision enemyEdge = MakeUnit("EnemyEdge", new Vector3(14f, 0f, 0f));
		UnitVision enemyFar = MakeUnit("EnemyFar", new Vector3(25f, 0f, 0f));
		UnitVision ally = MakeUnit("Ally", new Vector3(2f, 0f, 0f));
		UnitVision neutral = MakeUnit("Neutral", new Vector3(3f, 0f, 0f));
		UnitVision otherRegistry = MakeUnit("EnemyOtherRegistry", new Vector3(4f, 0f, 0f));

		m_Grid.Register(player, UnitTeamId.Player, m_RegistryA);
		m_Grid.Register(enemyNear, UnitTeamId.Enemy, m_RegistryA);
		m_Grid.Register(enemyEdge, UnitTeamId.Enemy, m_RegistryA);
		m_Grid.Register(enemyFar, UnitTeamId.Enemy, m_RegistryA);
		m_Grid.Register(ally, UnitTeamId.Player, m_RegistryA);
		m_Grid.Register(neutral, UnitTeamId.Neutral, m_RegistryA);
		m_Grid.Register(otherRegistry, UnitTeamId.Enemy, m_RegistryB);

		m_Grid.QueryOpponentsWithin(m_RegistryA, UnitTeamId.Player, Vector3.zero, 15f, m_Results);
		Assert.That(m_Results, Is.EquivalentTo(new[] { enemyNear, enemyEdge }));

		m_Grid.QueryOpponentsWithin(m_RegistryA, UnitTeamId.Enemy, Vector3.zero, 15f, m_Results);
		Assert.That(m_Results, Is.EqualTo(new[] { player, ally }));

		m_Grid.QueryOpponentsWithin(m_RegistryA, UnitTeamId.Neutral, Vector3.zero, 100f, m_Results);
		Assert.That(m_Results.Count, Is.EqualTo(0), "neutrals query nothing");
	}

	[Test]
	public void QueryAllOpponents_ReturnsRegistrationOrder()
	{
		UnitVision first = MakeUnit("Enemy1", new Vector3(90f, 0f, 0f));
		UnitVision second = MakeUnit("Enemy2", new Vector3(-90f, 0f, 40f));
		UnitVision third = MakeUnit("Enemy3", new Vector3(0f, 0f, -120f));
		m_Grid.Register(first, UnitTeamId.Enemy, m_RegistryA);
		m_Grid.Register(second, UnitTeamId.Enemy, m_RegistryA);
		m_Grid.Register(third, UnitTeamId.Enemy, m_RegistryA);

		m_Grid.QueryAllOpponents(m_RegistryA, UnitTeamId.Player, m_Results);
		Assert.That(m_Results, Is.EqualTo(new[] { first, second, third }));
	}

	[Test]
	public void UpdateCell_MovesUnitBetweenCells_QueryReflectsNewPosition()
	{
		UnitVision enemy = MakeUnit("Enemy", new Vector3(200f, 0f, 0f));
		m_Grid.Register(enemy, UnitTeamId.Enemy, m_RegistryA);

		m_Grid.QueryOpponentsWithin(m_RegistryA, UnitTeamId.Player, Vector3.zero, 20f, m_Results);
		Assert.That(m_Results.Count, Is.EqualTo(0));

		enemy.transform.position = new Vector3(5f, 0f, 5f);
		Assert.That(m_Grid.UpdateCell(enemy), Is.True);

		m_Grid.QueryOpponentsWithin(m_RegistryA, UnitTeamId.Player, Vector3.zero, 20f, m_Results);
		Assert.That(m_Results, Is.EqualTo(new[] { enemy }));
		Assert.That(m_Grid.UpdateCell(enemy), Is.False, "same cell does not rebuild");
	}

	[Test]
	public void Unregister_AndClear_RemoveUnits()
	{
		UnitVision first = MakeUnit("Enemy1", new Vector3(1f, 0f, 0f));
		UnitVision second = MakeUnit("Enemy2", new Vector3(2f, 0f, 0f));
		m_Grid.Register(first, UnitTeamId.Enemy, m_RegistryA);
		m_Grid.Register(second, UnitTeamId.Enemy, m_RegistryA);
		Assert.That(m_Grid.Count, Is.EqualTo(2));

		Assert.That(m_Grid.Unregister(first), Is.True);
		Assert.That(m_Grid.Unregister(first), Is.False);
		m_Grid.QueryAllOpponents(m_RegistryA, UnitTeamId.Player, m_Results);
		Assert.That(m_Results, Is.EqualTo(new[] { second }));

		m_Grid.Clear();
		Assert.That(m_Grid.Count, Is.EqualTo(0));
		m_Grid.QueryAllOpponents(m_RegistryA, UnitTeamId.Player, m_Results);
		Assert.That(m_Results.Count, Is.EqualTo(0));
	}

	[Test]
	public void DuplicateRegister_UpdatesTeamAndCell_WithoutDuplicate()
	{
		UnitVision unit = MakeUnit("Unit", new Vector3(1f, 0f, 1f));
		Assert.That(m_Grid.Register(unit, UnitTeamId.Enemy, m_RegistryA), Is.True);
		unit.transform.position = new Vector3(180f, 0f, 0f);
		Assert.That(m_Grid.Register(unit, UnitTeamId.Player, m_RegistryA), Is.False);
		Assert.That(m_Grid.Count, Is.EqualTo(1));

		m_Grid.QueryOpponentsWithin(m_RegistryA, UnitTeamId.Enemy, Vector3.zero, 20f, m_Results);
		Assert.That(m_Results.Count, Is.EqualTo(0), "unit switched to Player");
		m_Grid.QueryOpponentsWithin(m_RegistryA, UnitTeamId.Enemy, new Vector3(180f, 0f, 0f), 20f, m_Results);
		Assert.That(m_Results, Is.EqualTo(new[] { unit }), "cell updated on re-register");
	}

	[Test]
	public void QueryWithin_LargeRadius_ReturnsStableRegistrationOrderAcrossCells()
	{
		UnitVision a = MakeUnit("A", new Vector3(-40f, 0f, 0f));
		UnitVision b = MakeUnit("B", new Vector3(40f, 0f, 0f));
		UnitVision c = MakeUnit("C", new Vector3(0f, 0f, 0f));
		m_Grid.Register(a, UnitTeamId.Enemy, m_RegistryA);
		m_Grid.Register(b, UnitTeamId.Enemy, m_RegistryA);
		m_Grid.Register(c, UnitTeamId.Enemy, m_RegistryA);

		m_Grid.QueryOpponentsWithin(m_RegistryA, UnitTeamId.Player, Vector3.zero, 100f, m_Results);
		Assert.That(m_Results, Is.EqualTo(new[] { a, b, c }));
	}

	[Test]
	public void NullUnit_Rejected_AndInvalidRadiusHandled()
	{
		Assert.That(m_Grid.Register(null, UnitTeamId.Enemy, m_RegistryA), Is.False);
		UnitVision unit = MakeUnit("Enemy", new Vector3(1f, 0f, 1f));
		m_Grid.Register(unit, UnitTeamId.Enemy, m_RegistryA);

		m_Grid.QueryOpponentsWithin(m_RegistryA, UnitTeamId.Player, Vector3.zero, -5f, m_Results);
		Assert.That(m_Results.Count, Is.EqualTo(0), "negative radius clamps to zero");

		m_Grid.QueryOpponentsWithin(m_RegistryA, UnitTeamId.Player, Vector3.zero, 0f, m_Results);
		Assert.That(m_Results.Count, Is.EqualTo(0));
	}

	private UnitVisionRegistry MakeRegistry(string _name)
	{
		GameObject go = new GameObject(_name);
		m_Spawned.Add(go);
		return go.AddComponent<UnitVisionRegistry>();
	}

	private UnitVision MakeUnit(string _name, Vector3 _position)
	{
		GameObject go = new GameObject(_name);
		go.transform.position = _position;
		m_Spawned.Add(go);
		UnitVision unit = go.AddComponent<UnitVision>();
		m_Units.Add(unit);
		return unit;
	}
}
