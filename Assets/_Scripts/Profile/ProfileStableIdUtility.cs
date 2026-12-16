using System;
using System.Collections.Generic;
using System.Text;

public static class ProfileStableIdUtility
{
	#region Public Methods
	public static string Slug(string _value)
	{
		if (string.IsNullOrWhiteSpace(_value))
			return "unnamed";

		var builder = new StringBuilder(_value.Length);
		bool previousWasSeparator = false;
		for (int i = 0; i < _value.Length; i++)
		{
			char character = _value[i];
			if (char.IsLetterOrDigit(character))
			{
				builder.Append(char.ToLowerInvariant(character));
				previousWasSeparator = false;
				continue;
			}

			if (previousWasSeparator)
				continue;

			builder.Append('_');
			previousWasSeparator = true;
		}

		string result = builder.ToString().Trim('_');
		return string.IsNullOrEmpty(result) ? "unnamed" : result;
	}

	public static string SlugWithoutPrefix(string _value, params string[] _prefixes)
	{
		string value = _value ?? string.Empty;
		if (_prefixes != null)
		{
			for (int i = 0; i < _prefixes.Length; i++)
			{
				string prefix = _prefixes[i];
				if (string.IsNullOrEmpty(prefix) ||
				    !value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
					continue;

				value = value.Substring(prefix.Length);
				break;
			}
		}

		return Slug(value);
	}

	public static string MakeUnique(
		string _candidate,
		string _fallback,
		HashSet<string> _usedIds)
	{
		string baseId = string.IsNullOrWhiteSpace(_candidate)
			? Slug(_fallback)
			: _candidate.Trim();

		if (string.IsNullOrWhiteSpace(baseId))
			baseId = "unnamed";

		if (_usedIds == null)
			return baseId;

		string id = baseId;
		int suffix = 2;
		while (!_usedIds.Add(id))
		{
			id = baseId + "_" + suffix;
			suffix++;
		}

		return id;
	}
	#endregion
}
