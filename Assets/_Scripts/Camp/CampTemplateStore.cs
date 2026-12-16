using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CampTemplateStore : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private GameProfileService m_ProfileService;
	[SerializeField] private EquipmentTemplateLibrary m_FallbackLibrary;
	[SerializeField] private GameDataCatalog m_Catalog;
	[SerializeField] private CampProfileCaptureService m_CaptureService;
	#endregion

	#region Private Fields
	private readonly List<EquipmentTemplateDefinition> m_Templates = new List<EquipmentTemplateDefinition>();
	private bool m_Initialized;
	#endregion

	#region Public Properties
	public IReadOnlyList<EquipmentTemplateDefinition> Templates
	{
		get
		{
			EnsureInitialized();
			return m_Templates;
		}
	}

	public bool IsInitialized => m_Initialized;
	#endregion

	#region Unity Lifecycle
	private void Start()
	{
		EnsureInitialized();
	}
	#endregion

	#region Public Methods
	public void Configure(
		GameProfileService _profileService,
		EquipmentTemplateLibrary _fallbackLibrary,
		GameDataCatalog _catalog,
		CampProfileCaptureService _captureService = null)
	{
		m_ProfileService = _profileService;
		m_FallbackLibrary = _fallbackLibrary;
		m_Catalog = _catalog;
		m_CaptureService = _captureService;
		m_Initialized = false;
	}

	public void EnsureInitialized()
	{
		if (m_Initialized)
			return;

		ResolveReferences();
		if (m_ProfileService == null)
			return;

		ProfileSaveData profile = m_ProfileService.ActiveProfile;
		if (profile == null)
			return;

		m_Templates.Clear();
		var mapper = new ProfileTemplateMapper(m_Catalog);
		if (profile.templates != null)
		{
			for (int i = 0; i < profile.templates.Count; i++)
			{
				if (mapper.TryRestoreTemplate(profile.templates[i], out EquipmentTemplateDefinition template))
					m_Templates.Add(template);
			}
		}

		bool loadedFromFallback = false;
		if (m_Templates.Count == 0 && m_FallbackLibrary != null)
		{
			IReadOnlyList<EquipmentTemplateDefinition> fallback = m_FallbackLibrary.Templates;
			for (int i = 0; i < fallback.Count; i++)
			{
				if (fallback[i] != null)
					m_Templates.Add(fallback[i]);
			}

			loadedFromFallback = m_Templates.Count > 0;
		}

		m_Initialized = true;
		if (loadedFromFallback)
			SaveToProfile();
	}

	public bool TryGetTemplate(string _templateId, out EquipmentTemplateDefinition _template)
	{
		EnsureInitialized();
		if (string.IsNullOrWhiteSpace(_templateId))
		{
			_template = null;
			return false;
		}

		for (int i = 0; i < m_Templates.Count; i++)
		{
			EquipmentTemplateDefinition template = m_Templates[i];
			if (template != null && string.Equals(template.TemplateId, _templateId, StringComparison.Ordinal))
			{
				_template = template;
				return true;
			}
		}

		_template = null;
		return false;
	}

	public void ReplaceTemplate(EquipmentTemplateDefinition _template)
	{
		if (_template == null || string.IsNullOrWhiteSpace(_template.TemplateId))
			return;

		EnsureInitialized();
		for (int i = 0; i < m_Templates.Count; i++)
		{
			if (m_Templates[i] != null &&
			    string.Equals(m_Templates[i].TemplateId, _template.TemplateId, StringComparison.Ordinal))
			{
				m_Templates[i] = _template;
				SaveToProfile();
				return;
			}
		}

		m_Templates.Add(_template);
		SaveToProfile();
	}

	public void SaveToProfile()
	{
		ResolveReferences();
		if (m_ProfileService == null)
			return;

		ProfileSaveData profile = m_ProfileService.ActiveProfile;
		if (profile == null)
			return;

		var mapper = new ProfileTemplateMapper(m_Catalog);
		profile.templates = mapper.CaptureTemplates(m_Templates);
		if (m_CaptureService != null)
			m_CaptureService.MarkDirty();
	}
	#endregion

	#region Private Methods
	private void ResolveReferences()
	{
		if (m_ProfileService == null)
			m_ProfileService = GameProfileService.Instance;
		if (m_ProfileService == null)
			m_ProfileService = FindAnyObjectByType<GameProfileService>(FindObjectsInactive.Include);
		if (m_Catalog == null && m_ProfileService != null)
			m_Catalog = m_ProfileService.Catalog;
		if (m_CaptureService == null)
			m_CaptureService = FindAnyObjectByType<CampProfileCaptureService>(FindObjectsInactive.Include);
	}
	#endregion
}
