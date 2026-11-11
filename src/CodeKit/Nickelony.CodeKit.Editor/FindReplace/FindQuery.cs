namespace Nickelony.CodeKit.Editor.FindReplace;

/// <summary>What a person types into a find box: the text and the three switches that decide how it matches.</summary>
/// <param name="Text">
/// The text to find, or a regular expression when <paramref name="UseRegex"/> is set. A <see langword="default"/> instance
/// carries <see langword="null"/> here despite the annotation; <see cref="FindController.Query"/> rejects such a query
/// with <see cref="ArgumentNullException"/>.
/// </param>
/// <param name="MatchCase">Whether upper and lower case differ.</param>
/// <param name="MatchWholeWord">Whether a match must start and end on a word boundary.</param>
/// <param name="UseRegex">Whether <paramref name="Text"/> is a regular expression and not literal text.</param>
public readonly record struct FindQuery(string Text, bool MatchCase = false, bool MatchWholeWord = false, bool UseRegex = false)
{
	/// <summary>The query that finds nothing.</summary>
	public static FindQuery Empty { get; } = new(string.Empty);
}
