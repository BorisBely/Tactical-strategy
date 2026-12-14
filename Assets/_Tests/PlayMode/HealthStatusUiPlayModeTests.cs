using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// Регрессия UI: несколько травм должны показываться отдельными видимыми строками.
/// </summary>
public sealed class HealthStatusUiPlayModeTests
{
	private const string k_ScenePath = "Assets/Scenes/SampleScene.unity";

	[UnityTest]
	public IEnumerator ThreeInjuries_RenderThreeFullWidthRows()
	{
		SceneManager.LoadScene(k_ScenePath);
		yield return null;
		yield return null;
		yield return new WaitForSeconds(0.5f);

		HealthStatusPanelView sourcePanel = FindInactivePanel();
		Assert.That(sourcePanel, Is.Not.Null, "RuntimeUnitHealthPanel not found");

		var canvasGo = new GameObject(
			"HealthPanelTestCanvas",
			typeof(RectTransform),
			typeof(Canvas));
		var canvas = canvasGo.GetComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvasGo.GetComponent<RectTransform>().sizeDelta = new Vector2(1920f, 1080f);

		HealthStatusPanelView panel = null;
		try
		{
			var panelInstance = Object.Instantiate(sourcePanel.gameObject, canvasGo.transform, false);
			panelInstance.name = "HealthPanelUnderTest";
			panelInstance.SetActive(true);
			panel = panelInstance.GetComponent<HealthStatusPanelView>();
			Assert.That(panel, Is.Not.Null);

			panel.TryAdd(CreateEntry("health.injury.left_leg_bleeding", BodyPartType.LeftLeg, 35));
			panel.TryAdd(CreateEntry("health.injury.arm_bleeding", BodyPartType.RightArm, 40));
			panel.TryAdd(CreateEntry("health.injury.lung_damage", BodyPartType.Chest, 20));

			Canvas.ForceUpdateCanvases();
			yield return null;
			yield return null;

			var slotsField = typeof(HealthStatusPanelView).GetField(
				"m_SlotsContainer",
				System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
			var content = slotsField.GetValue(panel) as RectTransform;
			var layout = typeof(HealthStatusPanelView).GetMethod(
				"NormalizeSlotsLayout",
				System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
			layout.Invoke(panel, null);
			UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(content);
			Canvas.ForceUpdateCanvases();
			yield return null;

			Assert.That(content, Is.Not.Null);
			Assert.That(content.childCount, Is.EqualTo(3), "panel did not spawn three injury rows");
			Assert.That(content.rect.height, Is.GreaterThanOrEqualTo(3f * 64f), "content height collapsed");

			float previousY = float.PositiveInfinity;
			for (int i = 0; i < content.childCount; i++)
			{
				var row = content.GetChild(i) as RectTransform;
				var slot = row.GetComponent<HealthStatusSlotView>();
				Assert.That(row.gameObject.activeInHierarchy, Is.True, "row " + i + " is inactive");
				Assert.That(slot, Is.Not.Null);
				Assert.That(slot.HasEntry, Is.True, "row " + i + " has no entry");
				Assert.That(row.rect.width, Is.GreaterThanOrEqualTo(200f),
					"row " + i + " width collapsed: " + row.rect.width);
				Assert.That(row.rect.height, Is.GreaterThanOrEqualTo(60f),
					"row " + i + " height collapsed: " + row.rect.height);
				Assert.That(row.anchoredPosition.y, Is.LessThan(previousY),
					"row " + i + " overlaps the previous row");
				previousY = row.anchoredPosition.y;
			}
		}
		finally
		{
			if (panel != null)
				Object.Destroy(panel.gameObject);
			Object.Destroy(canvasGo);
		}
	}

	[UnityTest]
	public IEnumerator GrenadeAtFeet_RealUnitTemplate_AddsBothLegsAndInternalInjury()
	{
		SceneManager.LoadScene("Assets/Scenes/Tests/TestArena.unity");
		yield return null;
		yield return null;

		Transform template = FindTransformInScene("UnitTemplate");
		Assert.That(template, Is.Not.Null, "UnitTemplate not found in TestArena");

		GameObject unit = Object.Instantiate(template.gameObject);
		unit.SetActive(true);
		unit.transform.position = new Vector3(0f, 50f, 0f);
		yield return null;

		DamageableTarget target = unit.GetComponentInChildren<DamageableTarget>(true);
		UnitHealth health = unit.GetComponentInChildren<UnitHealth>(true);
		Assert.That(target, Is.Not.Null);
		Assert.That(health, Is.Not.Null);
		health.ClearInjuries();
		target.NotifyHealthAttached();
		Physics.SyncTransforms();
		yield return new WaitForFixedUpdate();

		ExplosionProfile profile = CreateGrenadeProfile();
		try
		{
			int applied = ExplosionDamageService.Apply(
				unit.transform.position + new Vector3(0f, 0.05f, 0f),
				profile,
				null);

			Assert.That(applied, Is.GreaterThanOrEqualTo(1), "explosion hit nothing");
			Assert.That(health.InjuryCount, Is.GreaterThanOrEqualTo(3),
				"expected both legs plus internal blast injury, got " + health.InjuryCount);

			bool hasLeftLeg = false;
			bool hasRightLeg = false;
			bool hasInternal = false;
			for (int i = 0; i < health.InjuryCount; i++)
			{
				health.TryGetInjury(i, out InjuryUiEntry injury);
				hasLeftLeg |= injury.BodyPart == BodyPartType.LeftLeg &&
				              injury.DefinitionId == "health.injury.blast_limb_trauma";
				hasRightLeg |= injury.BodyPart == BodyPartType.RightLeg &&
				               injury.DefinitionId == "health.injury.blast_limb_trauma";
				hasInternal |= injury.DefinitionId == "health.injury.blast_lung" ||
				               injury.DefinitionId == "health.injury.blast_polytrauma";
			}

			Assert.That(hasLeftLeg, Is.True, "missing left leg blast trauma");
			Assert.That(hasRightLeg, Is.True, "missing right leg blast trauma");
			Assert.That(hasInternal, Is.True, "missing internal blast trauma");
		}
		finally
		{
			Object.Destroy(profile);
			Object.Destroy(unit);
		}
	}

	private static ExplosionProfile CreateGrenadeProfile()
	{
		ExplosionProfile profile = ScriptableObject.CreateInstance<ExplosionProfile>();
		SetPrivate(profile, "m_RadiusMeters", 7.5f);
		SetPrivate(profile, "m_DamageAtCenter", 130f);
		SetPrivate(profile, "m_DamageSource", DamageSourceType.Fragment);
		SetPrivate(profile, "m_VehicleDamageMultiplier", 0.5f);
		SetPrivate(profile, "m_BlastRadiusMeters", 3f);
		SetPrivate(profile, "m_BlastDamageAtCenter", 200f);
		SetPrivate(profile, "m_BlastNormalThreshold01", 0.2f);
		SetPrivate(profile, "m_BlastSevereThreshold01", 0.75f);
		SetPrivate(profile, "m_VehicleBlastMultiplier", 0.5f);
		SetPrivate(profile, "m_TargetLayers", (LayerMask)((1 << 0) | (1 << 6) | (1 << 7) | (1 << 8) | (1 << 9) | (1 << 10) | (1 << 11) | (1 << 12)));
		SetPrivate(profile, "m_WorldOccluderLayers", (LayerMask)((1 << 0) | (1 << 6) | (1 << 9)));
		return profile;
	}

	private static void SetPrivate(object _target, string _fieldName, object _value)
	{
		System.Reflection.FieldInfo field = _target.GetType().GetField(
			_fieldName,
			System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
		Assert.That(field, Is.Not.Null, "field not found: " + _fieldName);
		field.SetValue(_target, _value);
	}

	private static Transform FindTransformInScene(string _name)
	{
		GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			Transform[] transforms = roots[i].GetComponentsInChildren<Transform>(true);
			for (int j = 0; j < transforms.Length; j++)
			{
				if (transforms[j].name == _name)
					return transforms[j];
			}
		}

		return null;
	}

	private static HealthStatusEntryData CreateEntry(
		string _statusKey,
		BodyPartType _bodyPart,
		int _priority)
	{
		return new HealthStatusEntryData
		{
			StatusLocalizationKey = _statusKey,
			StatusDisplayName = _statusKey,
			ConditionLocalizationKey = "health.condition.moderate_bleeding",
			ConditionDisplayName = "condition",
			BodyPart = _bodyPart,
			Severity = WoundSeverity.Normal,
			SortPriority = _priority
		};
	}

	private static HealthStatusPanelView FindInactivePanel()
	{
		GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			HealthStatusPanelView[] panels = roots[i].GetComponentsInChildren<HealthStatusPanelView>(true);
			for (int j = 0; j < panels.Length; j++)
			{
				if (panels[j].name == "RuntimeUnitHealthPanel")
					return panels[j];
			}
		}

		return null;
	}
}
