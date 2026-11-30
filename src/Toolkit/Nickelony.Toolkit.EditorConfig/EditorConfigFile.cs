namespace Nickelony.Toolkit.EditorConfig;

/// <summary>
/// The parsed text of one <c>.editorconfig</c> file: whether it ends the search upward, and its sections in file order.
/// </summary>
internal sealed class EditorConfigFile
{
	private EditorConfigFile(bool isRoot, List<EditorConfigSection> sections)
	{
		IsRoot = isRoot;
		Sections = sections;
	}

	/// <summary>Whether the preamble of the file sets <c>root = true</c>, so the files above it do not apply.</summary>
	internal bool IsRoot { get; }

	internal IReadOnlyList<EditorConfigSection> Sections { get; }

	/// <summary>Parses the lines of a file.</summary>
	/// <remarks>
	/// A line that starts with <c>#</c> or <c>;</c> is a comment, a line in brackets opens a section,
	/// and any other line with an <c>=</c> is a property that splits at the first <c>=</c>, with a trimmed key and value.
	/// A key is case-insensitive, so it is lower-cased. A line that is none of these is ignored, a <c>:</c> never separates
	/// a key from its value, and a comment marker after the first character of a line is part of the text. The globs ignore
	/// the case of letters when <paramref name="ignoreCase"/> is <see langword="true"/>.
	/// </remarks>
	internal static EditorConfigFile Parse(IEnumerable<string> lines, bool ignoreCase = false)
	{
		bool isRoot = false;
		List<EditorConfigSection> sections = [];
		EditorConfigSection? current = null;

		foreach (string rawLine in lines)
		{
			string line = rawLine.Trim();

			if (line.Length == 0 || line[0] is '#' or ';')
				continue;

			if (line[0] == '[' && line.EndsWith(']'))
			{
				current = new EditorConfigSection(EditorConfigGlob.Parse(line[1..^1], ignoreCase));
				sections.Add(current);

				continue;
			}

			int separator = line.IndexOf('=');

			if (separator <= 0)
				continue;

			string key = line[..separator].Trim().ToLowerInvariant();
			string value = line[(separator + 1)..].Trim();

			if (current is not null)
				current.Properties.Add((key, value));
			else if (key == "root")
				isRoot = value.Equals("true", StringComparison.OrdinalIgnoreCase);
		}

		return new EditorConfigFile(isRoot, sections);
	}
}
