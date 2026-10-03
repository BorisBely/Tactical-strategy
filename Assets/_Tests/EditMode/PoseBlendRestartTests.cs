using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Stuck-blend regression (Etap 4a): repeated requests for the pose already
/// held must be a no-op, not a restart from blend 0 with elapsed reset.
/// </summary>
public sealed class PoseBlendRestartTests
{
	private GameObject m_Root;
	private UnitEquippedWeaponPose m_Pose;

	[SetUp]
	public void SetUp()
	{
		m_Root = new GameObject("PoseRestartRoot");
		m_Pose = m_Root.AddComponent<UnitEquippedWeaponPose>();
	}

	[TearDown]
	public void TearDown()
	{
		if (m_Root != null)
			Object.DestroyImmediate(m_Root);
	}

	[Test]
	public void RepeatedSamePoseRequest_DoesNotRestartBlend()
	{
		Assert.That(m_Pose.TargetPose, Is.EqualTo(m_Pose.CurrentPose));
		Assert.That(m_Pose.PoseBlend01, Is.EqualTo(1f));
		Assert.That(m_Pose.IsPoseBlendAnimating, Is.False);

		for (int i = 0; i < 5; i++)
			m_Pose.OnWeaponReadyStateChanged();

		Assert.That(m_Pose.IsPoseBlendAnimating, Is.False,
			"redundant same-pose requests restarted the blend");
		Assert.That(m_Pose.PoseBlend01, Is.EqualTo(1f));
		Assert.That(m_Pose.TargetPose, Is.EqualTo(m_Pose.CurrentPose));
	}
}
