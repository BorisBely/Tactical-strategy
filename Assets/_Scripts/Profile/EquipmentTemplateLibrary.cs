using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "EquipmentTemplateLibrary", menuName = "Polygone/Profile/Equipment Template Library", order = 31)]
public sealed class EquipmentTemplateLibrary : ScriptableObject
{
	#region Serialized Fields
	[SerializeField] private List<EquipmentTemplateDefinition> m_Templates = new List<EquipmentTemplateDefinition>();
	#endregion

	#region Public Properties
	public IReadOnlyList<EquipmentTemplateDefinition> Templates => m_Templates;
	public int Count => m_Templates.Count;
	#endregion

	#region Public Methods
	public bool TryGetTemplate(string _templateId, out EquipmentTemplateDefinition _template)
	{
		if (string.IsNullOrWhiteSpace(_templateId))
		{
			_template = null;
			return false;
		}

		for (int i = 0; i < m_Templates.Count; i++)
		{
			EquipmentTemplateDefinition template = m_Templates[i];
			if (template == null ||
			    !string.Equals(template.TemplateId, _templateId, StringComparison.Ordinal))
				continue;

			_template = template;
			return true;
		}

		_template = null;
		return false;
	}

	public void SetTemplates(List<EquipmentTemplateDefinition> _templates)
	{
		m_Templates = _templates ?? new List<EquipmentTemplateDefinition>();
	}
	#endregion
}
