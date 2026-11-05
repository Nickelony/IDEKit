using System.Text.RegularExpressions;
using Nickelony.CodeKit.Text;

namespace Nickelony.Samples;

/// <summary>Finds the identifiers of a text with a regular expression, which is all the sample language needs.</summary>
internal static partial class IdentifierScanner
{
	internal static IEnumerable<string> FindIdentifiers(string text) =>
		IdentifierPattern().Matches(text).Select(match => match.Value).Distinct(StringComparer.Ordinal);

	/// <summary>Finds the dotted name that contains the offset, or <see langword="null"/> when the offset is not inside a name.</summary>
	internal static TextRange? FindName(string text, int offset)
	{
		foreach (Match match in IdentifierPattern().Matches(text))
		{
			if (offset >= match.Index && offset <= match.Index + match.Length)
				return new TextRange(match.Index, match.Length);
		}

		return null;
	}

	/// <summary>Finds every occurrence of a dotted name, matching whole names only.</summary>
	internal static IEnumerable<TextRange> FindOccurrences(string text, string name)
	{
		foreach (Match match in IdentifierPattern().Matches(text))
		{
			if (string.Equals(match.Value, name, StringComparison.Ordinal))
				yield return new TextRange(match.Index, match.Length);
		}
	}

	/// <summary>Finds the symbol the offset names: the dotted name that contains it, cut after the segment that holds the offset.</summary>
	/// <returns>
	/// The segments from the first through that one, joined by dots, or <see langword="null"/> when the offset is not inside a name.
	/// </returns>
	/// <remarks>
	/// An offset inside <c>shout</c> of <c>util.shout(text)</c> names <c>util.shout</c>, and an offset inside <c>util</c> names <c>util</c>,
	/// so a caller can tell the member from its qualifier.
	/// </remarks>
	internal static string? FindSymbolPath(string text, int offset)
	{
		foreach (Match match in IdentifierPattern().Matches(text))
		{
			if (offset < match.Index || offset > match.Index + match.Length)
				continue;

			// The dot that follows the offset ends the segment, and an offset at the dot or at the end of the name belongs to the segment before it.
			int segmentEnd = match.Value.IndexOf('.', offset - match.Index);

			return segmentEnd < 0 ? match.Value : match.Value[..segmentEnd];
		}

		return null;
	}

	/// <summary>Finds the last segment of every dotted name that starts with a symbol path, matching whole segments only.</summary>
	/// <remarks>
	/// The path <c>util.shout</c> matches <c>util.shout</c> and <c>util.shout.length</c> but not <c>util.shouts</c>, and each range
	/// covers <c>shout</c> alone, so a rename keeps the qualifier.
	/// </remarks>
	internal static IEnumerable<TextRange> FindSegments(string text, string path)
	{
		int segmentOffset = path.LastIndexOf('.') + 1;

		foreach (Match match in IdentifierPattern().Matches(text))
		{
			bool startsWithPath =
				match.Value.StartsWith(path, StringComparison.Ordinal) && (match.Length == path.Length || match.Value[path.Length] == '.');

			if (startsWithPath)
				yield return new TextRange(match.Index + segmentOffset, path.Length - segmentOffset);
		}
	}

	[GeneratedRegex(@"[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*", RegexOptions.CultureInvariant)]
	private static partial Regex IdentifierPattern();
}
