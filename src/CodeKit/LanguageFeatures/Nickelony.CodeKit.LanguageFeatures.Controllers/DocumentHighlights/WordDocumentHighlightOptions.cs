using System.Text.RegularExpressions;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentHighlights;

/// <summary>Configures <see cref="WordDocumentHighlightProvider"/>: what a word is and whether case tells two words apart.</summary>
public sealed record WordDocumentHighlightOptions
{
	/// <summary>The options that mark the words made of letters, digits and underscores, and tell words apart by case.</summary>
	public static WordDocumentHighlightOptions Default { get; } = new();

	/// <summary>
	/// The pattern of a word, or <see langword="null"/> for a run of letters, digits and underscores.
	/// </summary>
	/// <remarks>
	/// A pattern that runs past its match timeout ends the scan, and the occurrences found by then are marked.
	/// </remarks>
	public Regex? WordPattern { get; init; }

	/// <summary>
	/// Whether words that differ only in case are one word; defaults to <see langword="false"/>.
	/// </summary>
	public bool IgnoreCase { get; init; }
}
