using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class EquipmentTemplateMigrationTests
{
	private const string c_TemplateLibraryPath = "Assets/GameData/Profile/EquipmentTemplateLibrary.asset";
	private const string c_AvailableLibraryPath = "Assets/GameData/Profile/AvailableEquipmentLibrary.asset";

	private EquipmentTemplateLibrary m_TemplateLibrary;
	private AvailableEquipmentLibrary m_AvailableLibrary;

	[SetUp]
	public void SetUp()
	{
		m_TemplateLibrary = AssetDatabase.LoadAssetAtPath<EquipmentTemplateLibrary>(c_TemplateLibraryPath);
		m_AvailableLibrary = AssetDatabase.LoadAssetAtPath<AvailableEquipmentLibrary>(c_AvailableLibraryPath);

		Assert.That(m_TemplateLibrary, Is.Not.Null, $"Missing asset at {c_TemplateLibraryPath}.");
		Assert.That(m_AvailableLibrary, Is.Not.Null, $"Missing asset at {c_AvailableLibraryPath}.");
	}

	[Test]
	public void TemplateLibrary_ContainsAllCurrentTemplates()
	{
		Assert.That(m_TemplateLibrary.Count, Is.EqualTo(24));
	}

	[Test]
	public void TemplateLibrary_IdsAreUnique()
	{
		var templateIds = new HashSet<string>(StringComparer.Ordinal);
		var entryIds = new HashSet<string>(StringComparer.Ordinal);

		for (int i = 0; i < m_TemplateLibrary.Templates.Count; i++)
		{
			EquipmentTemplateDefinition template = m_TemplateLibrary.Templates[i];
			Assert.That(template, Is.Not.Null, $"Template {i} is null.");
			Assert.That(string.IsNullOrWhiteSpace(template.TemplateId), Is.False, $"Template {i} has no id.");
			Assert.That(templateIds.Add(template.TemplateId), Is.True, $"Duplicate template id '{template.TemplateId}'.");
			Assert.That(string.IsNullOrWhiteSpace(template.DisplayName), Is.False, $"Template '{template.TemplateId}' has no display name.");
			Assert.That(template.MainHand, Is.Not.Null, $"Template '{template.TemplateId}' has no main hand.");
			Assert.That(template.MainHand.IsEmpty, Is.False, $"Template '{template.TemplateId}' has an empty main hand.");

			AssertEntryId(template.MainHand, template.TemplateId, entryIds);
			AssertEntryId(template.Head, template.TemplateId, entryIds);
			AssertEntryId(template.Back, template.TemplateId, entryIds);

			for (int bagIndex = 0; bagIndex < template.BagCount; bagIndex++)
				AssertEntryId(template.BagItems[bagIndex], template.TemplateId, entryIds);
		}
	}

	[Test]
	public void TemplateLibrary_ContainsKnownAk47Template()
	{
		Assert.That(m_TemplateLibrary.TryGetTemplate("builtin.ak47", out EquipmentTemplateDefinition template), Is.True);
		Assert.That(template.DisplayName, Is.EqualTo("AK47"));
		Assert.That(template.MainHand, Is.Not.Null);
		Assert.That(template.MainHand.Item, Is.Not.Null);
		Assert.That(template.MainHand.Item.name, Is.EqualTo("Item_Weapon_AK47"));
	}

	[Test]
	public void TemplateLibrary_EveryTemplateCanCreateSnapshot()
	{
		for (int i = 0; i < m_TemplateLibrary.Templates.Count; i++)
		{
			EquipmentTemplateDefinition template = m_TemplateLibrary.Templates[i];
			MissionPrepPresetSnapshot snapshot = template.CreateSnapshot();

			Assert.That(snapshot, Is.Not.Null);
			Assert.That(snapshot.ArmorVisualIndex, Is.EqualTo(template.ArmorVisualIndex));
			Assert.That(snapshot.CamouflageIndex, Is.EqualTo(template.CamouflageIndex));
			Assert.That(snapshot.MainHandEquipment.Definition, Is.SameAs(template.MainHand.Item));
			Assert.That(snapshot.HeadEquipment.Definition, Is.SameAs(template.Head?.Item));
			Assert.That(snapshot.BackEquipment.Definition, Is.SameAs(template.Back?.Item));
			Assert.That(snapshot.BagCount, Is.EqualTo(template.BagCount));

			for (int bagIndex = 0; bagIndex < template.BagCount; bagIndex++)
			{
				EquipmentTemplateItemEntry entry = template.BagItems[bagIndex];
				Assert.That(entry, Is.Not.Null, $"Template '{template.TemplateId}' bag entry {bagIndex} is null.");
				Assert.That(entry.IsEmpty, Is.False, $"Template '{template.TemplateId}' bag entry {bagIndex} is empty.");
				Assert.That(snapshot.BagItems[bagIndex].Definition, Is.SameAs(entry.Item));
			}
		}
	}

	[Test]
	public void TemplateLibrary_InvalidLookupReturnsFalse()
	{
		Assert.That(m_TemplateLibrary.TryGetTemplate(null, out EquipmentTemplateDefinition _), Is.False);
		Assert.That(m_TemplateLibrary.TryGetTemplate(string.Empty, out EquipmentTemplateDefinition _), Is.False);
		Assert.That(m_TemplateLibrary.TryGetTemplate("missing.template", out EquipmentTemplateDefinition _), Is.False);
	}

	[Test]
	public void AvailableEquipmentLibrary_HasItemsAndBuildsCopies()
	{
		Assert.That(m_AvailableLibrary.Count, Is.GreaterThan(0));
		for (int i = 0; i < m_AvailableLibrary.Items.Count; i++)
		{
			AvailableEquipmentLibrary.Entry entry = m_AvailableLibrary.Items[i];
			Assert.That(entry, Is.Not.Null, $"Available item {i} is null.");
			Assert.That(entry.IsEmpty, Is.False, $"Available item {i} is empty.");
			Assert.That(entry.Definition, Is.Not.Null, $"Available item {i} has no definition.");
			Assert.That(entry.CreateSlot().Definition, Is.SameAs(entry.Definition));
		}

		var copies = new List<InventorySlotRuntimeData>();
		m_AvailableLibrary.BuildSlotList(copies);
		Assert.That(copies.Count, Is.EqualTo(m_AvailableLibrary.Count));

		copies.Clear();
		Assert.That(m_AvailableLibrary.Count, Is.GreaterThan(0));
	}

	private static void AssertEntryId(
		EquipmentTemplateItemEntry _entry,
		string _templateId,
		HashSet<string> _entryIds)
	{
		if (_entry == null || _entry.IsEmpty)
			return;

		Assert.That(string.IsNullOrWhiteSpace(_entry.TemplateEntryId), Is.False, $"Template '{_templateId}' has an entry without id.");
		Assert.That(_entryIds.Add(_entry.TemplateEntryId), Is.True, $"Duplicate template entry id '{_entry.TemplateEntryId}'.");
	}
}
