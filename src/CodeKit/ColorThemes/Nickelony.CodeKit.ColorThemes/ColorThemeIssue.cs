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
public sealed record ColorThemeIssue(string Message, string? FilePath, int LineNumber, int ColumnNumber);
