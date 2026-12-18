using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

public sealed class EscapeInputRouterPlayModeTests
{
	private InputTestFixture m_Input;
	private Keyboard m_Keyboard;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_Input = new InputTestFixture();
		m_Input.Setup();
		m_Keyboard = InputSystem.AddDevice<Keyboard>();

		EscapeInputRouter.ClearLayersForTests();
		if (PauseMenuController.IsPaused)
			PauseMenuController.Instance?.ToggleMenuPause();

		yield return null;
	}

	[TearDown]
	public void TearDown()
	{
		EscapeInputRouter.ClearLayersForTests();
		if (PauseMenuController.IsPaused)
			PauseMenuController.Instance?.ToggleMenuPause();

		m_Input?.TearDown();
		m_Input = null;
	}

	[UnityTest]
	public IEnumerator Escape_WithEmptyStack_TogglesPauseMenu()
	{
		Assert.That(PauseMenuController.Instance, Is.Not.Null);

		yield return PressEscape();
		Assert.That(PauseMenuController.IsPaused, Is.True);

		yield return PressEscape();
		Assert.That(PauseMenuController.IsPaused, Is.False);
	}

	[UnityTest]
	public IEnumerator Escape_WithTopLayer_DoesNotOpenPauseMenu()
	{
		bool layerCalled = false;
		object owner = new object();
		EscapeInputRouter.Push(owner, () =>
		{
			layerCalled = true;
			return true;
		});

		yield return PressEscape();

		Assert.That(layerCalled, Is.True);
		Assert.That(PauseMenuController.IsPaused, Is.False);
	}

	[UnityTest]
	public IEnumerator Escape_HandlesOnlyLastPushedLayer()
	{
		int firstCalls = 0;
		int secondCalls = 0;
		object first = new object();
		object second = new object();

		EscapeInputRouter.Push(first, () =>
		{
			firstCalls++;
			return true;
		});
		EscapeInputRouter.Push(second, () =>
		{
			secondCalls++;
			return true;
		});

		yield return PressEscape();

		Assert.That(secondCalls, Is.EqualTo(1));
		Assert.That(firstCalls, Is.EqualTo(0));
		Assert.That(PauseMenuController.IsPaused, Is.False);
	}

	[UnityTest]
	public IEnumerator Escape_InPauseSubView_ReturnsToMainBeforeClosingMenu()
	{
		PauseMenuController menu = PauseMenuController.Instance;
		Assert.That(menu, Is.Not.Null);

		yield return PressEscape();
		Assert.That(PauseMenuController.IsPaused, Is.True);

		menu.SettingsButton.onClick.Invoke();
		Assert.That(menu.SettingsBackButton.gameObject.activeInHierarchy, Is.True);

		yield return PressEscape();
		Assert.That(PauseMenuController.IsPaused, Is.True);
		Assert.That(menu.TitleText.text, Is.EqualTo(LocalizationManager.Get("pause.title", "Пауза")));

		yield return PressEscape();
		Assert.That(PauseMenuController.IsPaused, Is.False);
	}

	private IEnumerator PressEscape()
	{
		m_Input.Press(m_Keyboard.escapeKey);
		yield return null;
		m_Input.Release(m_Keyboard.escapeKey);
		yield return null;
	}
}
