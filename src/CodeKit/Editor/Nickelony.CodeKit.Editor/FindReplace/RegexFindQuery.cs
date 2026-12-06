using System.Text.RegularExpressions;
using Nickelony.Toolkit.FindPattern;

namespace Nickelony.CodeKit.Editor.FindReplace;

/// <summary>Describes a regular-expression text search.</summary>
/// <param name="Pattern">
/// A <see langword="default"/> instance carries <see langword="null"/> here despite the annotation; the find helpers
/// reject such a query with <see cref="ArgumentNullException"/>.
/// </param>
/// <param name="Options">
/// The find and replace helpers define their own search direction, so they reject
/// <see cref="RegexOptions.RightToLeft"/> with an <see cref="ArgumentException"/>.
/// </param>
/// <param name="MatchTimeout">
/// The maximum time for a single match attempt, or <see cref="TimeSpan.Zero"/> (the default)
/// to use <see cref="Regex.InfiniteMatchTimeout"/>; passing <see cref="Regex.InfiniteMatchTimeout"/> itself means
/// the same.
/// </param>
/// <remarks>
/// For patterns from an untrusted source, add <see cref="RegexOptions.NonBacktracking"/> so the engine
/// rejects a pattern it cannot run without backtracking instead of relying on the match timeout; the record checks
/// nothing, so a <see cref="FindReplaceOperations"/> helper throws <see cref="NotSupportedException"/> for such a
/// pattern.
/// </remarks>
public readonly record struct RegexFindQuery(string Pattern, RegexOptions Options, TimeSpan MatchTimeout = default)
{
	/// <summary>Creates the regular-expression form of what the user typed into a find box.</summary>
	/// <param name="query">The find text and its switches.</param>
	/// <param name="matchTimeout">
	/// The maximum time for a single match attempt; defaults to <see cref="TimeSpan.Zero"/>,
	/// which means <see cref="Regex.InfiniteMatchTimeout"/>.
	/// </param>
	/// <returns>
	/// The query whose pattern and options come from <see cref="FindPatternBuilder"/>, so it finds the text
	/// that a search of the files below a folder finds for the same switches.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="query"/> holds a <see langword="null"/> text.
	/// </exception>
	/// <remarks>
	/// The query keeps no literal-replacement switch, so <see cref="FindReplaceOperations.ReplaceAll"/> reads the
	/// replacement as a substitution pattern even for a literal find, where <c>$1</c> or <c>$$</c> is not literal text.
	/// A caller that replaces as a find box does escapes <c>$</c> as <c>$$</c> in the replacement for a literal query;
	/// <see cref="FindController"/> inserts the replacement of a literal query as plain text.
	/// </remarks>
	public static RegexFindQuery From(FindQuery query, TimeSpan matchTimeout = default)
	{
		ArgumentNullException.ThrowIfNull(query.Text);

		return new(
			FindPatternBuilder.Build(query.Text, query.UseRegex, query.MatchWholeWord),
			FindPatternBuilder.BuildOptions(query.MatchCase),
			matchTimeout
		);
	}
}
