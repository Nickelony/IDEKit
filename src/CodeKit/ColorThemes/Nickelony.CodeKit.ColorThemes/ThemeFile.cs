namespace Nickelony.CodeKit.ColorThemes;

/// <summary>
/// The UTF-8 text of one theme file and where it came from, which turns the offset of a value into the place
/// of an issue.
/// </summary>
/// <param name="Utf8">The text without a byte order mark.</param>
/// <param name="FilePath">The file that holds the text, or <see langword="null"/> when it came from a string.</param>
internal sealed record ThemeFile(byte[] Utf8, string? FilePath)
{
	/// <summary>Names the file in a log entry.</summary>
	internal string Description => FilePath ?? "(text)";

	/// <summary>Creates the exception that carries an issue at the value that starts at the offset.</summary>
	/// <param name="offset">The byte offset of the value.</param>
	/// <param name="message">What is wrong.</param>
	/// <param name="cause">The exception that the reader caught, which the issue keeps, or <see langword="null"/>.</param>
	internal ColorThemeFormatException Fail(long offset, string message, Exception? cause = null) =>
		new(ThemeJsonParser.CreateIssue(Utf8, FilePath, offset, message) with { Exception = cause });
}
