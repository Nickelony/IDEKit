using System.Diagnostics.CodeAnalysis;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Toolkit.EditorConfig;

/// <summary>
/// Reads the indentation, line ending, charset and final-newline settings that the <c>.editorconfig</c> files of a path
/// give a file.
/// </summary>
/// <remarks>
/// <para>
/// The reader looks for <c>.editorconfig</c> in the folder of the file and in each folder above it, up to the first
/// file that sets <c>root = true</c> or the root of the file system. It applies the files from the farthest
/// to the nearest, and the sections of a file from top to bottom, so a nearer file and a later section win.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// A property that a section sets to <c>unset</c> removes the value that an earlier section or file gave it, and it
/// counts as set, so the default that a missing <c>indent_size</c> or <c>tab_width</c> takes does not apply.
/// </description>
/// </item>
/// <item>
/// <description>
/// A key and a value are case-insensitive. The glob of a section is case-sensitive, except in a folder whose file system
/// ignores case, as on Windows, where it ignores case too, because a path there names the same file in any spelling.
/// On Windows the folder reports whether its names are case-sensitive; elsewhere the reader tells from the entries named
/// <c>.editorconfig</c> in any case.
/// </description>
/// </item>
/// <item>
/// <description>
/// A section glob follows the specification: <c>*</c>, <c>**</c>, <c>?</c>, <c>[set]</c>, <c>[!set]</c>, <c>{a,b}</c>,
/// <c>{1..9}</c> and a backslash escape. A glob without a <c>/</c> matches the name of a file at any depth, and a glob
/// with one is relative to the folder of its <c>.editorconfig</c> file.
/// </description>
/// </item>
/// <item>
/// <description>
/// The reader opens a file when it is called and caches nothing, so a host that reads many files of one tree keeps
/// the result per folder itself.
/// </description>
/// </item>
/// <item><description>A file that cannot be read is skipped as if it were absent.</description></item>
/// <item>
/// <description>
/// A section whose glob holds a set that the specification leaves undefined, such as <c>[z-a]</c>, applies to no file.
/// </description>
/// </item>
/// <item><description>A value that the specification does not define leaves its setting unset.</description></item>
/// </list>
/// </remarks>
public static class EditorConfigReader
{
	/// <summary>The name of the configuration file that the reader looks for in each folder.</summary>
	public static string FileName => ".editorconfig";

	/// <summary>Reads the settings that the <c>.editorconfig</c> files of a path give a file.</summary>
	/// <param name="filePath">The path of the file whose settings are read; the file itself need not exist.</param>
	/// <returns>The settings, with each setting that no file gives left <see langword="null"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="filePath"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="filePath"/> is empty or not a valid path.</exception>
	public static EditorConfigSettings Read(string filePath)
	{
		ArgumentNullException.ThrowIfNull(filePath);

		string fullPath = Path.GetFullPath(filePath);
		List<(string Folder, EditorConfigFile File)> files = FindFiles(fullPath);

		Dictionary<string, string> properties = [];

		for (int i = files.Count - 1; i >= 0; i--)
		{
			string relativePath = ToGlobPath(Path.GetRelativePath(files[i].Folder, fullPath));

			// An unset value stays in the table, so the defaults that follow from a property that is not set know the property was
			// set to unset, and CreateSettings reads it as no value.
			foreach (EditorConfigSection section in files[i].File.Sections.Where(section => section.Glob.IsMatch(relativePath)))
			{
				foreach ((string key, string value) in section.Properties)
					properties[key] = value;
			}
		}

		return CreateSettings(properties);
	}

	// Only "/" separates the folders of a glob, so a backslash of a path on a system that writes folders with "/" is a character of a name.
	private static string ToGlobPath(string relativePath)
	{
		return Path.DirectorySeparatorChar == '/' ? relativePath : relativePath.Replace(Path.DirectorySeparatorChar, '/');
	}

	private static List<(string Folder, EditorConfigFile File)> FindFiles(string fullPath)
	{
		List<(string Folder, EditorConfigFile File)> files = [];

		for (string? folderPath = Path.GetDirectoryName(fullPath); folderPath is not null; folderPath = Path.GetDirectoryName(folderPath))
		{
			if (!TryParse(folderPath, out EditorConfigFile? file))
				continue;

			files.Add((folderPath, file));

			if (file.IsRoot)
				break;
		}

		return files;
	}

	private static bool TryParse(string folderPath, [NotNullWhen(true)] out EditorConfigFile? file)
	{
		file = null;

		try
		{
			string path = Path.Combine(folderPath, FileName);

			if (!File.Exists(path))
				return false;

			bool ignoreCase = FolderCaseProbe.IgnoresCase(folderPath, FileName);

			file = EditorConfigFile.Parse(File.ReadLines(path), ignoreCase);
			return true;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A configuration file that cannot be read does not stop a host from opening the file it describes, so it counts as absent.
			return false;
		}
	}

	private static EditorConfigSettings CreateSettings(Dictionary<string, string> properties)
	{
		IndentStyle? style = properties.GetValueOrDefault("indent_style")?.ToLowerInvariant() switch
		{
			"tab" => IndentStyle.Tabs,
			"space" => IndentStyle.Spaces,
			_ => null,
		};

		int? tabWidth = ParseSize(properties.GetValueOrDefault("tab_width"));
		string? sizeText = properties.GetValueOrDefault("indent_size")?.ToLowerInvariant();
		int? indentSize = ParseSize(sizeText);

		// An indent size of "tab", or no size with tabs, follows the tab width, and a tab width that no file sets follows a numeric indent size.
		// A property that a file set to unset has no default, so an unset tab width stays unset beside a numeric indent size.
		if (sizeText == "tab" || (sizeText is null && style == IndentStyle.Tabs))
			indentSize = tabWidth;
		else if (!string.Equals(properties.GetValueOrDefault("tab_width"), "unset", StringComparison.OrdinalIgnoreCase))
			tabWidth ??= indentSize;

		return new EditorConfigSettings
		{
			IndentStyle = style,
			IndentSize = indentSize,
			TabWidth = tabWidth,

			EndOfLine = properties.GetValueOrDefault("end_of_line")?.ToLowerInvariant() switch
			{
				"lf" => LineTerminatorStyle.Lf,
				"crlf" => LineTerminatorStyle.CrLf,
				"cr" => LineTerminatorStyle.Cr,
				_ => null,
			},

			Charset = properties.GetValueOrDefault("charset")?.ToLowerInvariant() switch
			{
				"latin1" => CharsetKind.Latin1,
				"utf-8" => CharsetKind.Utf8,
				"utf-8-bom" => CharsetKind.Utf8Bom,
				"utf-16be" => CharsetKind.Utf16BigEndian,
				"utf-16le" => CharsetKind.Utf16LittleEndian,
				_ => null,
			},

			InsertFinalNewline = properties.GetValueOrDefault("insert_final_newline")?.ToLowerInvariant() switch
			{
				"true" => true,
				"false" => false,
				_ => null,
			},

			TrimTrailingWhitespace = properties.GetValueOrDefault("trim_trailing_whitespace")?.ToLowerInvariant() switch
			{
				"true" => true,
				"false" => false,
				_ => null,
			},
		};
	}

	private static int? ParseSize(string? text) => int.TryParse(text, out int size) && size > 0 ? size : null;
}
