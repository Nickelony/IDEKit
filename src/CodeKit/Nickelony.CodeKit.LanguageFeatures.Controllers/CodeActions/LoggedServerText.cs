using System.Globalization;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;

/// <summary>Cuts text that a server supplied to the length that one log line carries.</summary>
internal static class LoggedServerText
{
	/// <summary>The most characters of server text that one log line carries.</summary>
	internal const int MaxLoggedTextCharacters = 2048;

	/// <summary>
	/// Returns the text unchanged when it fits <see cref="MaxLoggedTextCharacters"/>, and its first characters followed by a note
	/// of the cut otherwise.
	/// </summary>
	/// <param name="text">The text a server supplied.</param>
	/// <returns>The text to log.</returns>
	/// <remarks>
	/// The cut never splits a surrogate pair, so the kept text is at most one character shorter than the bound.
	/// </remarks>
	internal static string Cut(string text)
	{
		if (text.Length <= MaxLoggedTextCharacters)
			return text;

		int kept = char.IsHighSurrogate(text[MaxLoggedTextCharacters - 1]) ? MaxLoggedTextCharacters - 1 : MaxLoggedTextCharacters;

		return string.Create(CultureInfo.InvariantCulture, $"{text.AsSpan(0, kept)} [cut: {text.Length} characters]");
	}
}
