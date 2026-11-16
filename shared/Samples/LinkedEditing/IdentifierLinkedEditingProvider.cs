using System.Text.RegularExpressions;
using Nickelony.CodeKit.LanguageFeatures.LinkedEditing;
using Nickelony.CodeKit.Text;

namespace Nickelony.Samples;

/// <summary>
/// Links every whole-name occurrence of the identifier at the caret, so a typed edit renames all of them at once.
/// </summary>
/// <remarks>
/// <para>
/// The provider reads the names of the document with a pattern, after the comments and strings are blanked,
/// so a name inside either never links. A name after a dot is a member and links only with the members of that name,
/// and a keyword links nothing. The word pattern is an identifier, so an edit that leaves a space or a symbol
/// in the name ends the linking.
/// </para>
/// <para>
/// LuaLS answers no linked editing, so the sample works through this provider only.
/// </para>
/// </remarks>
internal sealed partial class IdentifierLinkedEditingProvider : ILinkedEditingRangeProvider
{
	internal const string WordPattern = "[A-Za-z_][A-Za-z0-9_]*";

	public Task<LinkedEditingRanges?> GetLinkedEditingRangesAsync(LinkedEditingRangeRequest request, CancellationToken cancellationToken = default)
	{
		string code = DeclarationScanner.StripCommentsAndStrings(request.DocumentText);
		MatchCollection names = NamePattern().Matches(code);

		Match? atCaret = names.FirstOrDefault(name => name.Index <= request.CaretOffset && request.CaretOffset <= name.Index + name.Length);

		if (atCaret is null || SampleKeywords.Keywords.Contains(atCaret.Value, StringComparer.Ordinal))
			return Task.FromResult<LinkedEditingRanges?>(null);

		bool isMember = IsMember(code, atCaret.Index);

		List<TextRange> ranges =
		[
			.. names
				.Where(name => string.Equals(name.Value, atCaret.Value, StringComparison.Ordinal) && IsMember(code, name.Index) == isMember)
				.Select(name => new TextRange(name.Index, name.Length)),
		];

		return Task.FromResult<LinkedEditingRanges?>(ranges.Count < 2 ? null : new LinkedEditingRanges(ranges, WordPattern));
	}

	[GeneratedRegex("[A-Za-z_][A-Za-z0-9_]*", RegexOptions.CultureInvariant)]
	private static partial Regex NamePattern();

	private static bool IsMember(string code, int nameIndex)
	{
		int before = nameIndex - 1;

		while (before >= 0 && char.IsWhiteSpace(code[before]))
			before--;

		return before >= 0 && code[before] is '.' or ':';
	}
}
