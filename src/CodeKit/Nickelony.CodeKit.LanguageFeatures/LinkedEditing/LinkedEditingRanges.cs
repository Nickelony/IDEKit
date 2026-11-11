using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.LinkedEditing;

/// <summary>Lists the ranges of a document whose content changes together, such as the two names of a pair of tags.</summary>
/// <remarks>
/// The ranges address the text of the request. An edit inside one range is written into every other range, as long as the content of the edited
/// range matches <see cref="WordPattern"/>. Instances use reference equality.
/// </remarks>
public sealed class LinkedEditingRanges
{
	private readonly IReadOnlyList<TextRange> _ranges;

	/// <param name="ranges">The ranges that change together, in any order.</param>
	/// <param name="wordPattern">
	/// A regular expression that the whole content of a range has to match, or <see langword="null"/> to leave the choice to the host.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="ranges"/> is <see langword="null"/>.</exception>
	public LinkedEditingRanges(IReadOnlyList<TextRange> ranges, string? wordPattern = null)
	{
		ArgumentNullException.ThrowIfNull(ranges);

		_ranges = CollectionSnapshots.Capture(ranges, "linked editing ranges", nameof(ranges));
		WordPattern = string.IsNullOrWhiteSpace(wordPattern) ? null : wordPattern;
	}

	/// <summary>The ranges that change together, in the order the provider listed them.</summary>
	public IReadOnlyList<TextRange> Ranges => _ranges;

	/// <summary>
	/// A regular expression that the whole content of a range has to match, or <see langword="null"/> when the provider names none.
	/// </summary>
	public string? WordPattern { get; }
}
