namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>
/// Reads the sections and keys of the INI-style files of the desktop: <c>index.theme</c>,
/// <c>settings.ini</c> and <c>kdeglobals</c>.
/// </summary>
/// <remarks>
/// A line that starts with <c>#</c> or <c>;</c> is a comment, a line in brackets starts a section, and any other line
/// with an equals sign is a key and its value. Both sides are trimmed, the first equals sign splits them, and a later
/// duplicate of a key replaces the earlier value.
/// </remarks>
internal static class IniReader
{
	/// <summary>Reads a file into sections of keys; a missing or unreadable file reads as no section.</summary>
	/// <returns>
	/// The sections by name; the keys that precede the first section are in the section with the empty name.
	/// </returns>
	internal static Dictionary<string, Dictionary<string, string>> Read(string path)
	{
		Dictionary<string, Dictionary<string, string>> sections = new(StringComparer.Ordinal);

		try
		{
			string current = string.Empty;

			foreach (string raw in File.ReadLines(path))
			{
				string line = raw.Trim();

				if (line.Length == 0 || line[0] is '#' or ';')
					continue;

				if (line[0] == '[' && line[^1] == ']')
				{
					current = line[1..^1];
					continue;
				}

				int equals = line.IndexOf('=', StringComparison.Ordinal);

				if (equals <= 0)
					continue;

				if (!sections.TryGetValue(current, out Dictionary<string, string>? keys))
					sections[current] = keys = new Dictionary<string, string>(StringComparer.Ordinal);

				keys[line[..equals].TrimEnd()] = line[(equals + 1)..].TrimStart();
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A file that cannot be read is a setting that is not there, and the lookup goes on to the next source.
		}

		return sections;
	}

	/// <summary>Reads one value, or <see langword="null"/> when the file, the section or the key is missing.</summary>
	internal static string? ReadValue(string path, string section, string key)
	{
		return Read(path).TryGetValue(section, out Dictionary<string, string>? keys) && keys.TryGetValue(key, out string? value) && value.Length > 0
			? value
			: null;
	}
}
