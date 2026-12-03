using System.Globalization;

namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>The <c>index.theme</c> of one icon theme: the themes it inherits and the size folders it lists.</summary>
/// <param name="Name">The name of the theme folder.</param>
/// <param name="Inherits">The themes that the theme falls back to, in order.</param>
/// <param name="Directories">The size folders of the theme, in the order the file lists them.</param>
internal sealed record IconThemeDefinition(string Name, IReadOnlyList<string> Inherits, IReadOnlyList<IconThemeDirectory> Directories)
{
	/// <summary>
	/// Reads the definition from the first icon folder that holds an <c>index.theme</c> for the theme.
	/// </summary>
	/// <returns>The definition, or <see langword="null"/> when no folder describes a theme of that name.</returns>
	internal static IconThemeDefinition? Load(string name, IReadOnlyList<string> iconFolders)
	{
		foreach (string folder in iconFolders)
		{
			string path = Path.Combine(folder, name, "index.theme");

			if (!File.Exists(path))
				continue;

			Dictionary<string, Dictionary<string, string>> sections = IniReader.Read(path);

			if (!sections.TryGetValue("Icon Theme", out Dictionary<string, string>? header))
				continue;

			List<IconThemeDirectory> directories = [];

			foreach (string key in new[] { "Directories", "ScaledDirectories" })
			{
				foreach (string directory in Split(header.GetValueOrDefault(key)))
				{
					if (sections.TryGetValue(directory, out Dictionary<string, string>? section) && ReadDirectory(directory, section) is { } parsed)
						directories.Add(parsed);
				}
			}

			return new IconThemeDefinition(name, Split(header.GetValueOrDefault("Inherits")), directories);
		}

		return null;
	}

	private static IconThemeDirectory? ReadDirectory(string path, Dictionary<string, string> section)
	{
		if (!TryNumber(section, "Size", out int size))
			return null;

		int scale = TryNumber(section, "Scale", out int scaled) ? scaled : 1;
		int minSize = TryNumber(section, "MinSize", out int min) ? min : size;
		int maxSize = TryNumber(section, "MaxSize", out int max) ? max : size;
		int threshold = TryNumber(section, "Threshold", out int near) ? near : 2;

		return new IconThemeDirectory(
			path,
			size,
			Scale: Math.Max(1, scale),
			Type: section.GetValueOrDefault("Type") ?? "Threshold",
			minSize,
			maxSize,
			threshold
		);
	}

	private static bool TryNumber(Dictionary<string, string> section, string key, out int value)
	{
		value = 0;

		return section.TryGetValue(key, out string? text)
			&& int.TryParse(s: text, style: NumberStyles.Integer, provider: CultureInfo.InvariantCulture, result: out value);
	}

	private static string[] Split(string? list) =>
		list is null ? [] : [.. list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
}
