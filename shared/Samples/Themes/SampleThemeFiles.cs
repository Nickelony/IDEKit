using System.IO;

namespace Nickelony.Samples;

/// <summary>
/// The color theme files that the sample writes, in the format of Visual Studio Code, for the import command to read.
/// </summary>
/// <remarks>
/// The night theme is one file with comments and a trailing comma. The day theme includes a base file and overrides
/// three of its colors, so the import shows the include, and it names no <c>type</c>, as the light themes of Visual
/// Studio Code do, so the import takes its kind from the editor background. Both leave out most keys, which then take
/// the colors of their kind, and the night theme sets keys that no editor surface reads.
/// </remarks>
internal static class SampleThemeFiles
{
	/// <summary>The name of the folder, below the sample folder, that holds the theme files.</summary>
	internal const string FolderName = "themes";

	/// <summary>The file name of the night theme.</summary>
	internal const string NightFileName = "nickelony-night.json";

	/// <summary>The file name of the day theme.</summary>
	internal const string DayFileName = "nickelony-day.json";

	/// <summary>The file name of the base that the day theme includes.</summary>
	internal const string DayBaseFileName = "nickelony-day-base.json";

	private const string Night = """
		{
			// A dark theme in the format of Visual Studio Code: the colors of the editor surfaces, the token rules and the semantic tokens.
			"name": "Nickelony Night",
			"type": "dark",
			"colors": {
				"editor.background": "#16202A",
				"editor.foreground": "#D2DCE6",
				"editor.selectionBackground": "#2F6F9F80",
				"editor.lineHighlightBackground": "#FFFFFF10",
				"editor.findMatchBackground": "#F2B93B88",
				"editor.findMatchHighlightBackground": "#F2B93B40",
				"editorLineNumber.foreground": "#5C6E80",
				"editorLineNumber.activeForeground": "#9FB4C8",
				"editorError.foreground": "#FF6B6B",
				"editorWarning.foreground": "#F2B93B",
				"editorInfo.foreground": "#5BC0EB",
				"editorHint.foreground": "#8AA0B5",
				"editorIndentGuide.background1": "#FFFFFF1A",
				"editorIndentGuide.activeBackground1": "#FFFFFF40",
				"editorBracketHighlight.foreground1": "#F2B93B",
				"editorBracketHighlight.foreground2": "#7BDFF2",
				"editorBracketHighlight.foreground3": "#E39EF5",
				"editorBracketMatch.background": "#5BC0EB40",
				"editorGutter.foldingControlForeground": "#8AA0B5",
				// The keys of the workbench are not read by the editor surfaces, so the reader logs them once.
				"sideBar.background": "#101820",
				"tab.activeBackground": "#16202A",
			},
			"tokenColors": [
				{ "scope": ["comment", "punctuation.definition.comment"], "settings": { "foreground": "#5F7388", "fontStyle": "italic" } },
				{ "scope": ["string", "constant.character.escape"], "settings": { "foreground": "#8CD98C" } },
				{ "scope": "constant.numeric", "settings": { "foreground": "#F5A97F" } },
				{ "scope": ["constant.language", "keyword.control.local"], "settings": { "foreground": "#E39EF5", "fontStyle": "bold" } },
				{ "scope": ["keyword", "storage"], "settings": { "foreground": "#5BC0EB", "fontStyle": "bold" } },
				{ "scope": ["entity.name.function", "support.function"], "settings": { "foreground": "#F2B93B" } },
				{ "scope": ["entity.name.type", "entity.name.class", "support.class", "support.type"], "settings": { "foreground": "#7BDFF2", "fontStyle": "bold" } },
				{ "scope": "variable.parameter", "settings": { "foreground": "#F7C6E0" } },
				{ "scope": "markup.heading", "settings": { "foreground": "#5BC0EB", "fontStyle": "bold" } },
			],
			"semanticTokenColors": {
				"function": "#F2B93B",
				"function.declaration": { "foreground": "#F2B93B", "bold": true },
				"parameter": { "foreground": "#F7C6E0", "italic": true },
				"*.deprecated": { "fontStyle": "strikethrough" },
			},
		}
		""";

	private const string DayBase = """
		{
			"name": "Nickelony Day Base",
			"colors": {
				"editor.background": "#FBF8F1",
				"editor.foreground": "#2B3440",
				"editor.selectionBackground": "#4F8FCB55",
				"editor.lineHighlightBackground": "#00000010",
				"editorLineNumber.foreground": "#9AA4AF",
				"editorLineNumber.activeForeground": "#3E5C7A",
				"editorError.foreground": "#C0392B",
				"editorWarning.foreground": "#B9770E",
				"editorInfo.foreground": "#1F6FB2",
				"editorBracketHighlight.foreground1": "#B9770E",
				"editorBracketHighlight.foreground2": "#1F6FB2",
				"editorBracketHighlight.foreground3": "#8E44AD",
			},
			"tokenColors": [
				{ "scope": ["comment", "punctuation.definition.comment"], "settings": { "foreground": "#7B8794", "fontStyle": "italic" } },
				{ "scope": ["string", "constant.character.escape"], "settings": { "foreground": "#2E7D32" } },
				{ "scope": "constant.numeric", "settings": { "foreground": "#C2570C" } },
				{ "scope": ["constant.language", "keyword.control.local"], "settings": { "foreground": "#8E44AD", "fontStyle": "bold" } },
				{ "scope": ["keyword", "storage"], "settings": { "foreground": "#1F6FB2", "fontStyle": "bold" } },
				{ "scope": ["entity.name.function", "support.function"], "settings": { "foreground": "#9A6200" } },
				{ "scope": ["entity.name.type", "entity.name.class", "support.class", "support.type"], "settings": { "foreground": "#0E7C86", "fontStyle": "bold" } },
				{ "scope": "markup.heading", "settings": { "foreground": "#1F6FB2", "fontStyle": "bold" } },
			],
			"semanticTokenColors": {
				"function": "#9A6200",
			},
		}
		""";

	private const string Day = """
		{
			// The day theme includes a base and overrides some of its colors and one of its semantic styles.
			"include": "./nickelony-day-base.json",
			"name": "Nickelony Day",
			"colors": {
				"editor.background": "#FFFDF7",
				"editor.findMatchBackground": "#E0A02999",
				"editor.findMatchHighlightBackground": "#E0A02940",
			},
			"semanticTokenColors": {
				"function.declaration": { "foreground": "#9A6200", "bold": true },
			},
		}
		""";

	/// <summary>
	/// Writes the theme files into a folder, replacing the files of an earlier run, and returns the paths of the two
	/// themes to import.
	/// </summary>
	/// <param name="folderPath">The folder to write into, which the method creates when it is missing.</param>
	/// <returns>The path of the night theme and the path of the day theme, in that order.</returns>
	internal static IReadOnlyList<string> Write(string folderPath)
	{
		Directory.CreateDirectory(folderPath);

		string night = Path.Combine(folderPath, NightFileName);
		string day = Path.Combine(folderPath, DayFileName);

		File.WriteAllText(night, Night);
		File.WriteAllText(Path.Combine(folderPath, DayBaseFileName), DayBase);
		File.WriteAllText(day, Day);

		return [night, day];
	}
}
