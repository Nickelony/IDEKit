namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// Matches the labels of a tree against a filter text, the one rule that the rows of a controller and the index
/// of a source share.
/// </summary>
/// <remarks>
/// <para>
/// In <see cref="TreeListFilterMode.Substring"/>
/// a label matches when it holds the text, ignoring case, and a match at the start of the label
/// scores above one inside it. In <see cref="TreeListFilterMode.Fuzzy"/> a <see cref="FuzzyMatcher"/> in text
/// mode scores the label, so the characters of the text appear in the label in order and whitespace splits the text
/// into pieces that must all match.
/// </para>
/// <para>
/// A matcher is immutable and safe to call from several threads, and an empty text matches no label.
/// </para>
/// </remarks>
public sealed class TreeListFilterMatcher
{
	private const int PrefixScore = 2;
	private const int InnerScore = 1;

	private readonly string _text;
	private readonly FuzzyMatcher? _fuzzy;

	/// <summary>Creates a matcher that checks labels against the text of a query.</summary>
	/// <param name="query">The text and the mode.</param>
	/// <exception cref="ArgumentNullException"><paramref name="query"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The mode of <paramref name="query"/> is not a defined value.
	/// </exception>
	public TreeListFilterMatcher(TreeListFilterQuery query)
	{
		ArgumentNullException.ThrowIfNull(query);

		if (!Enum.IsDefined(query.Mode))
			throw new ArgumentOutOfRangeException(nameof(query), query.Mode, "The mode must be a defined value.");

		ArgumentNullException.ThrowIfNull(query.Text);

		_text = query.Text;
		_fuzzy = query.Mode == TreeListFilterMode.Fuzzy ? new FuzzyMatcher(_text) : null;
	}

	/// <summary>
	/// Tells whether a text that starts with the text of a query matches only labels that the query matches, so a list built for the
	/// query holds every row that the longer text can keep.
	/// </summary>
	/// <param name="query">The text that was matched and its mode.</param>
	/// <remarks>
	/// A substring that extends another one lies inside the same labels. A fuzzy text has pieces split at whitespace, and the matcher drops
	/// <c>*</c>, the ellipsis and the whitespace, so a text of those has no piece and matches no label at all, and a text that holds a quote
	/// asks for a run that an unquoted continuation loosens.
	/// </remarks>
	internal static bool IsExtensionNarrower(TreeListFilterQuery query)
	{
		if (query.Text.Length == 0)
			return false;

		if (query.Mode != TreeListFilterMode.Fuzzy)
			return true;

		return !query.Text.Contains('"') && query.Text.Any(static character => character is not ('*' or '\u2026') && !char.IsWhiteSpace(character));
	}

	/// <summary>Scores a label.</summary>
	/// <param name="label">The label of a row or the name of an entry.</param>
	/// <returns>
	/// A positive score when the label matches, a higher one for a better match, and <c>0</c> when it does not.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The call builds no ranges, so a source that ranks every name of a large folder uses it, and a row that shows
	/// its matched characters uses <see cref="TryMatch"/>.
	/// </remarks>
	public int Score(string label)
	{
		ArgumentNullException.ThrowIfNull(label);

		if (_text.Length == 0)
			return 0;

		if (_fuzzy is { } fuzzy)
			return fuzzy.Score(label);

		int at = label.IndexOf(_text, StringComparison.OrdinalIgnoreCase);

		return at < 0 ? 0 : (at == 0 ? PrefixScore : InnerScore);
	}

	/// <summary>Matches a label and reports the characters to highlight.</summary>
	/// <param name="label">The label of a row.</param>
	/// <param name="match">
	/// The match when the method returns <see langword="true"/>; otherwise, <see langword="default"/>.
	/// </param>
	/// <returns><see langword="true"/> when the label matches; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
	public bool TryMatch(string label, out FuzzyMatch match)
	{
		ArgumentNullException.ThrowIfNull(label);

		match = default;

		if (_text.Length == 0)
			return false;

		if (_fuzzy is { } fuzzy)
			return fuzzy.TryMatch(label, description: null, out match);

		int at = label.IndexOf(_text, StringComparison.OrdinalIgnoreCase);

		if (at < 0)
			return false;

		match = new FuzzyMatch(
			score: at == 0 ? PrefixScore : InnerScore,
			kind: at == 0 ? FuzzyMatchKind.LabelPrefix : FuzzyMatchKind.Label,
			labelRanges: [new MatchRange(at, _text.Length)],
			descriptionRanges: []
		);

		return true;
	}
}
