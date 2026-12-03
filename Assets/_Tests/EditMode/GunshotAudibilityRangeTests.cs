using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class GunshotAudibilityRangeTests
{
	private WeaponDefinition m_Weapon;
	private WeaponAttachmentDefinition m_Attachment;

	[SetUp]
	public void SetUp()
	{
		m_Weapon = ScriptableObject.CreateInstance<WeaponDefinition>();
		m_Attachment = ScriptableObject.CreateInstance<WeaponAttachmentDefinition>();
	}

	[TearDown]
	public void TearDown()
	{
		if (m_Weapon != null)
			Object.DestroyImmediate(m_Weapon);
		if (m_Attachment != null)
			Object.DestroyImmediate(m_Attachment);
	}

	[Test]
	public void ClassRanges_MatchPlanTable()
	{
		Assert.That(SoundEvidenceMath.DefaultGunshotRangeMeters(WeaponClassType.Pistol), Is.EqualTo(140f));
		Assert.That(SoundEvidenceMath.DefaultGunshotRangeMeters(WeaponClassType.SubmachineGun), Is.EqualTo(180f));
		Assert.That(SoundEvidenceMath.DefaultGunshotRangeMeters(WeaponClassType.Shotgun), Is.EqualTo(260f));
		Assert.That(SoundEvidenceMath.DefaultGunshotRangeMeters(WeaponClassType.Rifle), Is.EqualTo(300f));
		Assert.That(SoundEvidenceMath.DefaultGunshotRangeMeters(WeaponClassType.LightMachineGun), Is.EqualTo(340f));
		Assert.That(SoundEvidenceMath.DefaultGunshotRangeMeters(WeaponClassType.SniperRifle), Is.EqualTo(420f));
		Assert.That(SoundEvidenceMath.DefaultGunshotRangeMeters(WeaponClassType.HeavyMachineGun), Is.EqualTo(500f));
		Assert.That(SoundEvidenceMath.DefaultGunshotRangeMeters(WeaponClassType.AutomaticGrenadeLauncher), Is.EqualTo(450f));
		Assert.That(SoundEvidenceMath.DefaultGunshotRangeMeters(WeaponClassType.Unknown), Is.EqualTo(300f));
	}

	[Test]
	public void RifleAndSniper_EdgesMatchPlan()
	{
		Assert.That(SoundEvidenceMath.IsAudible(300f * 300f, 300f * 300f), Is.True);
		Assert.That(SoundEvidenceMath.IsAudible(301f * 301f, 300f * 300f), Is.False);
		Assert.That(SoundEvidenceMath.IsAudible(420f * 420f, 420f * 420f), Is.True);
		Assert.That(SoundEvidenceMath.IsAudible(421f * 421f, 420f * 420f), Is.False);
	}

	[Test]
	public void Suppressor_ReducesOnlySuppressorAttachment()
	{
		SetWeaponClass(WeaponClassType.Rifle);
		SetAttachment(WeaponAttachmentType.Suppressor, 0.65f);

		float suppressed = SoundEvidenceMath.ResolveGunshotRangeMeters(m_Weapon, m_Attachment);
		Assert.That(suppressed, Is.EqualTo(105f).Within(0.01f));
		Assert.That(SoundEvidenceMath.IsAudible(105f * 105f, suppressed * suppressed), Is.True);
		Assert.That(SoundEvidenceMath.IsAudible(106f * 106f, suppressed * suppressed), Is.False);

		SetAttachment(WeaponAttachmentType.Compensator, 0.65f);
		Assert.That(
			SoundEvidenceMath.ResolveGunshotRangeMeters(m_Weapon, m_Attachment),
			Is.EqualTo(300f));
	}

	[Test]
	public void SniperSuppressor_EdgesMatchPlan()
	{
		SetWeaponClass(WeaponClassType.SniperRifle);
		SetAttachment(WeaponAttachmentType.Suppressor, 0.65f);
		float suppressed = SoundEvidenceMath.ResolveGunshotRangeMeters(m_Weapon, m_Attachment);
		Assert.That(suppressed, Is.EqualTo(147f).Within(0.01f));
		Assert.That(SoundEvidenceMath.IsAudible(147f * 147f, suppressed * suppressed), Is.True);
		Assert.That(SoundEvidenceMath.IsAudible(148f * 148f, suppressed * suppressed), Is.False);
	}

	[Test]
	public void WeaponOverride_BeatsClassRange()
	{
		SetWeaponClass(WeaponClassType.Pistol);
		SetOverrideRange(333f);
		Assert.That(SoundEvidenceMath.ResolveGunshotRangeMeters(m_Weapon, null), Is.EqualTo(333f));

		SetAttachment(WeaponAttachmentType.Suppressor, 0.65f);
		Assert.That(
			SoundEvidenceMath.ResolveGunshotRangeMeters(m_Weapon, m_Attachment),
			Is.EqualTo(333f * 0.35f).Within(0.01f));
	}

	[Test]
	public void NullWeapon_UsesUnknownRange()
	{
		Assert.That(SoundEvidenceMath.ResolveGunshotRangeMeters(null, null), Is.EqualTo(300f));
	}

	private void SetWeaponClass(WeaponClassType _class)
	{
		var so = new SerializedObject(m_Weapon);
		so.FindProperty("m_WeaponClass").enumValueIndex = (int)_class;
		so.ApplyModifiedPropertiesWithoutUndo();
	}

	private void SetOverrideRange(float _meters)
	{
		var so = new SerializedObject(m_Weapon);
		so.FindProperty("m_AiGunshotAudibleRangeMeters").floatValue = _meters;
		so.ApplyModifiedPropertiesWithoutUndo();
	}

	private void SetAttachment(WeaponAttachmentType _type, float _reduction)
	{
		var so = new SerializedObject(m_Attachment);
		so.FindProperty("m_AttachmentType").enumValueIndex = (int)_type;
		so.FindProperty("m_AiGunshotRangeReduction").floatValue = _reduction;
		so.ApplyModifiedPropertiesWithoutUndo();
	}
}
