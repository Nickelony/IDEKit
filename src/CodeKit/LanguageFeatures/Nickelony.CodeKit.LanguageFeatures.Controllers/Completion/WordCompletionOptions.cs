using System.Text.RegularExpressions;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

/// <summary>
/// Configures <see cref="WordCompletionProvider"/>: what a word is, which words are offered, and where else it looks
/// for them.
/// </summary>
public sealed record WordCompletionOptions
{
	private int _minWordCharacters = 3;
	private int _maxItems = 2000;

	/// <summary>
	/// The options that offer the identifier-like words of the document, from three characters, at most two thousand
	/// of them.
	/// </summary>
	public static WordCompletionOptions Default { get; } = new();

	/// <summary>
	/// The pattern of a word, or <see langword="null"/> for a run of letters, digits and underscores.
	/// </summary>
	/// <remarks>
	/// A pattern that runs past its match timeout ends the scan, and the words found by then are offered.
	/// </remarks>
	public Regex? WordPattern { get; init; }

	/// <summary>
	/// The length from which a word is offered, so the short words of a text stay out of the list;
	/// defaults to <c>3</c>.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is less than <c>1</c>.</exception>
	public int MinWordCharacters
	{
		get => _minWordCharacters;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			_minWordCharacters = value;
		}
	}

	/// <summary>
	/// The number of words after which the list stops, nearest to the caret first; defaults to <c>2000</c>.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is less than <c>1</c>.</exception>
	public int MaxItems
	{
		get => _maxItems;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			_maxItems = value;
		}
	}

	/// <summary>
	/// Returns the texts of the other open documents, whose words are offered after the words
	/// of the requested document, or <see langword="null"/> to offer the words of the requested document alone.
	/// </summary>
	/// <remarks>
	/// The provider calls it on the thread that calls the provider and copies
	/// the list there, before the scan, which runs on the thread pool; the texts are strings, so the scan reads
	/// them on any thread. It leaves the requested document out of the list or keeps it, because a word that is offered
	/// once is offered once.
	/// </remarks>
	public Func<IReadOnlyList<string>>? GetOtherDocumentTexts { get; init; }
}
