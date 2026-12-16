using System.Collections.Generic;
using UnityEngine;

public static class ProfilePlaceholderUtility
{
	#region Private Fields
	private static readonly Dictionary<string, ItemDefinition> s_Placeholders = new Dictionary<string, ItemDefinition>();
	#endregion

	#region Public Methods
	public static ItemDefinition GetOrCreate(string _definitionId)
	{
		string key = _definitionId ?? string.Empty;
		if (s_Placeholders.TryGetValue(key, out ItemDefinition existing) && existing != null)
			return existing;

		ItemDefinition placeholder = ScriptableObject.CreateInstance<ItemDefinition>();
		placeholder.hideFlags = HideFlags.DontSave;
		placeholder.MarkAsUnresolvedPlaceholder(key);
		s_Placeholders[key] = placeholder;
		return placeholder;
	}

	public static void Clear()
	{
		foreach (ItemDefinition placeholder in s_Placeholders.Values)
		{
			if (placeholder == null)
				continue;
			if (Application.isPlaying)
				Object.Destroy(placeholder);
			else
				Object.DestroyImmediate(placeholder);
		}

		s_Placeholders.Clear();
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		s_Placeholders.Clear();
	}
	#endregion
}
