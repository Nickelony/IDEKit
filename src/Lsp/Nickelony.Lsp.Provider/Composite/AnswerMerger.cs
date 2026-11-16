using System.Text;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.Markup;

namespace Nickelony.Lsp.Provider;

/// <summary>Merges the answers of several members of a composite provider that do not merge as a plain list.</summary>
internal static class AnswerMerger
{
	/// <summary>
	/// Joins the contents of the hovers, in member order, and keeps the symbol and the range of the first.
	/// </summary>
	/// <remarks>
	/// The result is Markdown when a hover is Markdown, and then the text of a plain-text hover is escaped,
	/// so its punctuation and line breaks show as written. A single hover comes back unchanged, and no hover
	/// gives <see langword="null"/>.
	/// </remarks>
	internal static HoverInformation? MergeHovers(IReadOnlyList<HoverInformation> hovers)
	{
		if (hovers.Count < 2)
			return hovers.Count == 1 ? hovers[0] : null;

		bool isMarkdown = hovers.Any(static hover => hover.Content.Kind == MarkupKind.Markdown);
		string separator = isMarkdown ? "\n\n---\n\n" : "\n\n";

		var content = new MarkupContent(
			string.Join(
				separator,

				hovers.Select(hover =>
					isMarkdown && hover.Content.Kind == MarkupKind.PlainText ? EscapeMarkdown(hover.Content.Value) : hover.Content.Value
				)
			),

			isMarkdown ? MarkupKind.Markdown : MarkupKind.PlainText
		);

		return new HoverInformation(content)
		{
			SymbolName = hovers[0].SymbolName,
			Range = hovers[0].Range,
			DefinitionDiscriminator = hovers[0].DefinitionDiscriminator,
		};
	}

	// The characters that CommonMark reads as markup, which a backslash makes literal.
	private const string MarkdownSpecialCharacters = "\\`*_[]<>#|~&";

	// Escapes plain text for a Markdown hover: a special character is escaped, a line break becomes a hard break, a list marker at the start of a line (a dash, a plus, or a number with a period or a parenthesis) is escaped too, and so is a line of dashes or equal signs alone, which Markdown reads as a heading underline or a rule.

	// The indentation of four columns or more, which Markdown reads as a code block, becomes non-breaking spaces that keep the indentation visible.

	// The indentation of four columns or more, which Markdown reads as a code block, becomes non-breaking spaces that keep
	// the indentation visible.
	private static string EscapeMarkdown(string text)
	{
		var escaped = new StringBuilder(text.Length + 8);
		string[] lines = text.ReplaceLineEndings("\n").Split('\n');

		for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
		{
			if (lineIndex > 0)
				escaped.Append("  \n");

			string line = lines[lineIndex];

			int markerIndex = ListMarkerIndex(line);
			int ruleIndex = RuleCharacterIndex(line);
			int codeIndentLength = CodeIndentLength(line);

			for (int index = 0; index < line.Length; index++)
			{
				if (index < codeIndentLength)
				{
					escaped.Append(
						line[index] == '\t' ? NonBreakingSpace + NonBreakingSpace + NonBreakingSpace + NonBreakingSpace : NonBreakingSpace
					);

					continue;
				}

				if (index == markerIndex || index == ruleIndex || MarkdownSpecialCharacters.Contains(line[index], StringComparison.Ordinal))
					escaped.Append('\\');

				escaped.Append(line[index]);
			}
		}

		return escaped.ToString();
	}

	private const string NonBreakingSpace = "\u00A0";

	// The length of the leading white space of a line that Markdown reads as the indent of a code block (a tab or four spaces) and that
	// holds text after it, or 0 when the line has no such indent. A line of white space alone stays a blank line.
	private static int CodeIndentLength(string line)
	{
		int length = 0;
		bool hasTab = false;

		while (length < line.Length && line[length] is ' ' or '\t')
		{
			hasTab |= line[length] == '\t';
			length++;
		}

		return length < line.Length && (hasTab || length >= 4) ? length : 0;
	}

	// The index of the first character of a line that holds only dashes or only equal signs, or -1 for any other line. Markdown reads such
	// a line under a text line as the underline of a heading, and a line of three dashes as a rule.
	private static int RuleCharacterIndex(string line)
	{
		string trimmed = line.Trim(' ', '\t');

		if (trimmed.Length == 0 || (trimmed[0] != '-' && trimmed[0] != '=') || trimmed.Any(character => character != trimmed[0]))
			return -1;

		return line.AsSpan().IndexOfAnyExcept(' ', '\t');
	}

	// The index of the character that makes the line a list item, or -1 when the line is not one.
	private static int ListMarkerIndex(string line)
	{
		int start = 0;

		while (start < line.Length && line[start] == ' ')
			start++;

		int end = start;

		while (end < line.Length && char.IsAsciiDigit(line[end]))
			end++;

		bool isNumbered = end > start && end < line.Length && line[end] is '.' or ')';
		bool isBullet = end == start && start < line.Length && line[start] is '-' or '+';

		int markerIndex = isNumbered ? end : start;

		return (isNumbered || isBullet) && markerIndex + 1 < line.Length && line[markerIndex + 1] == ' ' ? markerIndex : -1;
	}

	/// <summary>Lists the steps of the edits in member order as one edit.</summary>
	/// <remarks>
	/// The members computed their edits against the same text, and the host that applies the result
	/// checks the edits of one document together, so edits that overlap fail there and never apply half. A single edit
	/// comes back unchanged, and no edit gives <see langword="null"/>.
	/// </remarks>
	internal static WorkspaceEdit? MergeEdits(IEnumerable<WorkspaceEdit?> edits)
	{
		WorkspaceEdit[] present = [.. edits.OfType<WorkspaceEdit>()];

		return present.Length switch
		{
			0 => null,
			1 => present[0],
			_ => new WorkspaceEdit([.. present.SelectMany(static edit => edit.Changes)]),
		};
	}
}
