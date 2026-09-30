using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

public sealed class UiHoverSoundWiringTests
{
	private GameObject m_Root;

	[SetUp]
	public void SetUp()
	{
		m_Root = new GameObject("UiHoverSoundWiringRoot");
	}

	[TearDown]
	public void TearDown()
	{
		if (m_Root != null)
			Object.DestroyImmediate(m_Root);
	}

	[Test]
	public void WireAll_AddsHoverSound_ToSelectable_WithoutDuplicates()
	{
		GameObject buttonObject = new GameObject("TestButton");
		buttonObject.transform.SetParent(m_Root.transform);
		buttonObject.AddComponent<Button>();

		UiInteractionAudioUtility.WireAllHoverSoundsInLoadedScenes();

		Assert.That(buttonObject.GetComponent<UiHoverClickSound>(), Is.Not.Null);

		UiInteractionAudioUtility.WireAllHoverSoundsInLoadedScenes();

		Assert.That(buttonObject.GetComponents<UiHoverClickSound>().Length, Is.EqualTo(1));
	}

	[Test]
	public void EnsureHoverSoundOn_IgnoresNonSelectable()
	{
		GameObject plain = new GameObject("Plain");
		plain.transform.SetParent(m_Root.transform);

		UiInteractionAudioUtility.EnsureHoverSoundOn(plain);

		Assert.That(plain.GetComponent<UiHoverClickSound>(), Is.Null);
	}
}
