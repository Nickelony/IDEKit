using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Nickelony.CodeKit.Text;

/// <summary>
/// Cuts text that comes from outside the host, such as a language server's, to the length that one log line carries.
/// </summary>
public static class TextTruncator
{
	/// <summary>The most characters of server text that one log line of the CodeKit packages carries.</summary>
	public static int MaxLoggedCharacters { get; } = 2048;

	/// <summary>
	/// Returns the text unchanged when it fits <paramref name="maxCharacters"/>, and its first characters followed
	/// by a note of the cut otherwise.
	/// </summary>
	/// <param name="text">The text to cut, or <see langword="null"/>.</param>
	/// <param name="maxCharacters">The most characters to keep, or <see langword="null"/> to keep all of them.</param>
	/// <returns>The text to log; <see langword="null"/> when <paramref name="text"/> is.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxCharacters"/> is zero or negative.</exception>
	/// <remarks>
	/// The cut never splits a surrogate pair, so the kept text is at most one character shorter than the bound.
	/// The note reads <c>[cut: N characters]</c>, where N is the length of the whole text.
	/// </remarks>
	[return: NotNullIfNotNull(nameof(text))]
	public static string? Truncate(string? text, int? maxCharacters)
	{
		if (maxCharacters is <= 0)
			throw new ArgumentOutOfRangeException(nameof(maxCharacters), maxCharacters, "The bound must be positive.");

		if (text is null || maxCharacters is not { } limit || text.Length <= limit)
			return text;

		int kept = char.IsHighSurrogate(text[limit - 1]) ? limit - 1 : limit;

		return string.Create(CultureInfo.InvariantCulture, $"{text.AsSpan(0, kept)} [cut: {text.Length} characters]");
	}
}
