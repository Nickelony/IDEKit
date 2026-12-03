namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>
/// Finds the file of an icon in the icon themes of the machine, by the lookup algorithm of the freedesktop icon
/// theme specification.
/// </summary>
/// <remarks>
/// <para>
/// The lookup searches the named theme, then the themes it inherits, then <c>hicolor</c>. In each theme
/// the size folders that serve the size win in the order of the theme; otherwise the folder nearest to the size wins.
/// The files of one theme may lie in several icon folders, so the search tries each icon folder in order.
/// </para>
/// <para>
/// The caller names the file extensions in order of preference, and each size folder tries them in that order
/// before the search moves on, so a theme that holds only SVG files wins over a parent theme that holds a PNG file.
/// </para>
/// </remarks>
internal sealed class IconThemeResolver(IReadOnlyList<string> iconFolders)
{
	private const string FallbackTheme = "hicolor";

	private readonly Dictionary<string, IconThemeDefinition?> _definitions = new(StringComparer.Ordinal);

	/// <summary>Finds the file of an icon.</summary>
	/// <param name="iconName">The name of the icon, without a folder and an extension.</param>
	/// <param name="size">The edge in pixels that the icon will be shown at.</param>
	/// <param name="theme">The name of the theme the desktop is set to.</param>
	/// <param name="extensions">
	/// The extensions of the files to find, such as <c>png</c> and <c>svg</c>, the preferred one first.
	/// </param>
	/// <returns>
	/// The full path of the file, or <see langword="null"/> when no theme holds the icon with one of the extensions.
	/// </returns>
	internal string? Find(string iconName, int size, string theme, IReadOnlyList<string> extensions)
	{
		HashSet<string> visited = new(StringComparer.Ordinal);
		return FindInTheme(iconName, size, theme, extensions, visited) ?? FindInTheme(iconName, size, theme: FallbackTheme, extensions, visited);
	}

	private string? FindInTheme(string iconName, int size, string theme, IReadOnlyList<string> extensions, HashSet<string> visited)
	{
		if (!visited.Add(theme))
			return null;

		IconThemeDefinition? definition = Definition(theme);

		if (definition is not null && FindInDefinition(definition, iconName, size, extensions) is { } found)
			return found;

		foreach (string parent in definition?.Inherits ?? [])
		{
			if (FindInTheme(iconName, size, theme: parent, extensions, visited) is { } inherited)
				return inherited;
		}

		return null;
	}

	private string? FindInDefinition(IconThemeDefinition definition, string iconName, int size, IReadOnlyList<string> extensions)
	{
		string? nearest = null;
		int nearestDistance = int.MaxValue;

		foreach (IconThemeDirectory directory in definition.Directories)
		{
			if (LocateFile(theme: definition.Name, directory: directory.Path, iconName, extensions) is not { } file)
				continue;

			if (directory.Matches(size))
				return file;

			int distance = directory.Distance(size);

			if (distance < nearestDistance)
			{
				nearest = file;
				nearestDistance = distance;
			}
		}

		return nearest;
	}

	private string? LocateFile(string theme, string directory, string iconName, IReadOnlyList<string> extensions)
	{
		foreach (string folder in iconFolders)
		{
			foreach (string extension in extensions)
			{
				string path = Path.Combine(path1: folder, path2: theme, path3: directory, path4: $"{iconName}.{extension}");

				if (File.Exists(path))
					return path;
			}
		}

		return null;
	}

	private IconThemeDefinition? Definition(string theme)
	{
		if (!_definitions.TryGetValue(theme, out IconThemeDefinition? definition))
			_definitions[theme] = definition = IconThemeDefinition.Load(theme, iconFolders);

		return definition;
	}
}
