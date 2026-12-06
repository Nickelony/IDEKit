namespace Nickelony.CodeKit.ColorThemes;

/// <summary>
/// The problem that stopped the reading of a color theme file, with the place where the reader found it.
/// </summary>
/// <param name="Message">What is wrong, for the user to read.</param>
/// <param name="FilePath">
/// The file that holds the problem, which is an included file
/// when the problem lies there, or <see langword="null"/> when the text came from a string.
/// </param>
/// <param name="LineNumber">The one-based line of the problem.</param>
/// <param name="ColumnNumber">
/// The one-based column of the problem, which counts UTF-16 code units from the start of its line.
/// </param>
/// <remarks>
/// Equality compares <see cref="Exception"/> by reference, so two issues of the same place and message are equal
/// only when they carry the same exception, or none.
/// </remarks>
public sealed record ColorThemeIssue(string Message, string? FilePath, int LineNumber, int ColumnNumber)
{
	/// <summary>
	/// The exception that the reader caught and turned into this issue, such as the <see cref="IOException"/> of a file
	/// that cannot be read, or <see langword="null"/> when the problem is a fault of the text itself.
	/// </summary>
	/// <remarks>
	/// <see cref="Message"/> keeps the message of the exception. The property is not a positional parameter, so the
	/// constructor and <c>Deconstruct</c> keep their shape.
	/// </remarks>
	public Exception? Exception { get; init; }
}
