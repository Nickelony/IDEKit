namespace Nickelony.Toolkit.TreeList.Avalonia;

/// <summary>
/// Writes and reads the text under which GNOME file managers keep the files of the clipboard:
/// the word <c>copy</c> or <c>cut</c>, then one file URI on each line.
/// </summary>
internal static class CopiedFilesText
{
	/// <summary>Builds the clipboard text for files, with the word copy or cut on the first line.</summary>
	/// <param name="paths">The full paths of the files and folders.</param>
	/// <param name="isCut">Whether the files were cut.</param>
	internal static string Format(IReadOnlyList<string> paths, bool isCut) =>
		string.Join('\n', [isCut ? "cut" : "copy", .. paths.Select(path => new Uri(path).AbsoluteUri)]);

	/// <summary>Tells whether the text marks its files as cut.</summary>
	/// <param name="text">The text a file manager put on the clipboard.</param>
	/// <returns>
	/// <see langword="true"/> when the first line is <c>cut</c>; otherwise, <see langword="false"/>, so an unknown text
	/// is a copy.
	/// </returns>
	internal static bool IsCut(string text)
	{
		int end = text.IndexOfAny(['\r', '\n']);
		ReadOnlySpan<char> first = (end < 0 ? text : text[..end]).AsSpan().Trim();

		return first.Equals("cut", StringComparison.Ordinal);
	}
}
