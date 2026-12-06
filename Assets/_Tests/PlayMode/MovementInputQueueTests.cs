using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// End-to-end input path: real InputSystem keyboard/mouse events through
/// RtsUnitSelectionManager preview + commit for Shift and Shift+Alt queues.
/// </summary>
public sealed class MovementInputQueueTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";

	private readonly List<GameObject> m_Spawned = new List<GameObject>(2);
	private InputTestFixture m_Input;
	private GameObject m_UnitPrefab;
	private RtsUnitSelectionManager m_Manager;
	private Camera m_Camera;
	private Keyboard m_Keyboard;
	private Mouse m_Mouse;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_Input = new InputTestFixture();
		m_Input.Setup();

		m_Spawned.Clear();
		SceneManager.LoadScene(k_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		m_Manager = RtsUnitSelectionManager.Instance;
		Assert.That(m_Manager, Is.Not.Null, "TestArena needs RtsUnitSelectionManager");
		m_UnitPrefab = FindInActiveScene("UnitTemplate");
		Assert.That(m_UnitPrefab, Is.Not.Null, "TestArena needs inactive UnitTemplate");

		m_Camera = Camera.main;
		if (m_Camera == null)
		{
			GameObject cameraGo = new GameObject("MovementInputTestCamera");
			m_Camera = cameraGo.AddComponent<Camera>();
		}

		m_Camera.transform.position = new Vector3(0f, 20f, -10f);
		m_Camera.transform.LookAt(Vector3.zero);
		SetPrivateField(m_Manager, "m_SelectionCamera", m_Camera);
		SetPrivateField(m_Manager, "m_BlockPointerOverUi", false);
		SetPrivateField(m_Manager, "m_SelectionRaycastMask", (LayerMask)(-1));
		SetPrivateField(m_Manager, "m_CommandGroundMask", (LayerMask)(-1));

		m_Keyboard = InputSystem.AddDevice<Keyboard>();
		m_Mouse = InputSystem.AddDevice<Mouse>();
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
			if (m_Spawned[i] != null)
				Object.Destroy(m_Spawned[i]);
		m_Spawned.Clear();
		m_Input?.TearDown();
		m_Input = null;
	}

	[UnityTest]
	public IEnumerator ShiftRightClick_CommitsQueueAfterDoubleClickDelay()
	{
		RtsUnitMember unit = SpawnUnit(new Vector3(0f, 0f, -10f));
		yield return null;
		yield return null;
		m_Manager.SetSelection(new List<RtsUnitMember> { unit });

		Vector2 screen = ScreenPoint(new Vector3(0f, 0f, -4f));
		m_Input.Set(m_Mouse.position, screen);
		m_Input.Press(m_Keyboard.leftShiftKey);
		yield return null;

		m_Input.Press(m_Mouse.rightButton);
		yield return null;
		m_Input.Release(m_Mouse.rightButton);
		yield return null;

		yield return new WaitForSeconds(0.5f);

		Assert.That(
			unit.HasActiveDestination || unit.HasQueuedCommands,
			Is.True,
			"Shift+RMB did not enqueue a route order through the real input path");
	}

	[UnityTest]
	public IEnumerator ShiftAltRightClick_StartsPlanWaitImmediately()
	{
		RtsUnitMember unit = SpawnUnit(new Vector3(0f, 0f, -10f));
		yield return null;
		yield return null;
		m_Manager.SetSelection(new List<RtsUnitMember> { unit });

		Vector2 screen = ScreenPoint(new Vector3(0f, 0f, -4f));
		m_Input.Set(m_Mouse.position, screen);
		m_Input.Press(m_Keyboard.leftAltKey);
		yield return null;
		m_Input.Press(m_Keyboard.leftShiftKey);
		yield return null;
		Assert.That(m_Keyboard.leftAltKey.isPressed, Is.True, "Alt is not held for the plan test");
		Assert.That(m_Keyboard.leftShiftKey.isPressed, Is.True, "Shift is not held for the plan test");

		m_Input.Press(m_Mouse.rightButton);
		yield return null;
		m_Input.Release(m_Mouse.rightButton);
		yield return null;

		yield return new WaitForSeconds(0.4f);

		Assert.That(
			unit.ActiveWaitGroup,
			Is.EqualTo(1),
			"Shift+Alt+RMB did not start the plan wait group through the real input path");
		Assert.That(unit.IsWaitingAtRouteGate, Is.True, "Shift+Alt route gate did not open");
	}

	private RtsUnitMember SpawnUnit(Vector3 _position)
	{
		GameObject go = Object.Instantiate(m_UnitPrefab, _position, Quaternion.identity);
		go.SetActive(true);
		go.name = m_UnitPrefab.name + "_InputTestClone";
		m_Spawned.Add(go);
		RtsUnitMember member = go.GetComponentInChildren<RtsUnitMember>();
		Assert.That(member, Is.Not.Null, "Unit.prefab has no RtsUnitMember");
		return member;
	}

	private Vector2 ScreenPoint(Vector3 _worldPoint)
	{
		return m_Camera.WorldToScreenPoint(_worldPoint);
	}

	private static GameObject FindInActiveScene(string _name)
	{
		GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			Transform[] children = roots[i].GetComponentsInChildren<Transform>(true);
			for (int j = 0; j < children.Length; j++)
				if (children[j].name == _name)
					return children[j].gameObject;
		}

		return null;
	}

	private static void SetPrivateField(object _target, string _name, object _value)
	{
		FieldInfo field = _target.GetType().GetField(_name, BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.That(field, Is.Not.Null, "field not found: " + _name);
		field.SetValue(_target, _value);
	}


}
