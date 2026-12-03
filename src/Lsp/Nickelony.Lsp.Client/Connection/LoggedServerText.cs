using System.Globalization;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Cuts server text to the length that <see cref="LanguageServerOutputOptions.MaxLoggedTextCharacters"/> allows
/// in one log line.
/// </summary>
/// <remarks>
/// This package references no <c>CodeKit</c> package, so it keeps
/// its own copy of <c>Nickelony.CodeKit.Text.TextTruncator</c>, and the two write the same note.
/// </remarks>
internal static class LoggedServerText
{
	/// <summary>
	/// Returns the text unchanged when it fits the bound, and its first characters followed by a note
	/// of the cut otherwise.
	/// </summary>
	/// <param name="text">The text a server supplied, or <see langword="null"/>.</param>
	/// <param name="maxCharacters">The most characters to keep, or <see langword="null"/> to keep all of them.</param>
	/// <returns>The text to log; <see langword="null"/> when <paramref name="text"/> is.</returns>
	/// <remarks>
	/// The cut never splits a surrogate pair, so the kept text is at most one character shorter than the bound.
	/// </remarks>
	internal static string? Cut(string? text, int? maxCharacters)
	{
		if (text is null || maxCharacters is not { } limit || text.Length <= limit)
			return text;

		int kept = char.IsHighSurrogate(text[limit - 1]) ? limit - 1 : limit;

		return string.Create(CultureInfo.InvariantCulture, $"{text.AsSpan(0, kept)} [cut: {text.Length} characters]");
	}
}
