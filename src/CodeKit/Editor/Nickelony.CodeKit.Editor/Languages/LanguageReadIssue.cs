namespace Nickelony.CodeKit.Editor.Languages;

/// <summary>
/// The problem that stopped the reading of a language file, with the member of the file that holds it.
/// </summary>
/// <param name="Message">What is wrong, for the user to read; it names the member.</param>
/// <param name="Member">
/// The path of the member that is wrong, such as <c>comments.blockComment[0]</c> or <c>languages[1].id</c>,
/// or <c>(document)</c> when the whole text is wrong, such as text that is not JSON.
/// </param>
/// <remarks>
/// Equality compares <see cref="Exception"/> by reference, so two issues of the same member and message are equal only
/// when they carry the same exception, or none.
/// </remarks>
public sealed record LanguageReadIssue(string Message, string Member)
{
	/// <summary>
	/// The exception that the reader caught and turned into this issue, such as the <see cref="System.Text.Json.JsonException"/>
	/// of text that is not JSON or the <see cref="ArgumentException"/> of a pattern that .NET rejects, or
	/// <see langword="null"/> when the member simply has the wrong shape.
	/// </summary>
	/// <remarks>
	/// The property is not a positional parameter, so the constructor and <c>Deconstruct</c> keep their shape.
	/// </remarks>
	public Exception? Exception { get; init; }
}
