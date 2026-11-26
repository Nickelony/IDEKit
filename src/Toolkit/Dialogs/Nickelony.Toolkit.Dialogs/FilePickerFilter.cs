namespace Nickelony.Toolkit.Dialogs;

/// <summary>One entry of the file type list of a file picker: the name the user reads and the patterns it selects.</summary>
/// <param name="Name">
/// The text that the list shows. WPF shows it as it is, so a name that wants its patterns in view includes them, such as
/// <c>Images (*.png)</c>, and Avalonia shows the name alone.
/// </param>
/// <param name="Patterns">The patterns of the file names that the entry selects, such as <c>*.png</c> and <c>*.jpg</c>.</param>
public sealed record FilePickerFilter(string Name, IReadOnlyList<string> Patterns)
{
	/// <summary>
	/// Reads the filter string of the Windows file dialog, which alternates a name and a list of patterns that a semicolon
	/// separates, such as <c>Images|*.png;*.jpg|All files|*.*</c>.
	/// </summary>
	/// <param name="nativeFilter">The filter string, or <see langword="null"/> for none.</param>
	/// <returns>One filter for each pair; an empty list for a missing, blank or malformed string.</returns>
	/// <remarks>A string with an odd number of segments is malformed, so the call returns no filter instead of a guess.</remarks>
	public static IReadOnlyList<FilePickerFilter> Parse(string? nativeFilter)
	{
		if (string.IsNullOrWhiteSpace(nativeFilter))
			return [];

		string[] segments = nativeFilter.Split('|');

		if (segments.Length % 2 != 0)
			return [];

		List<FilePickerFilter> filters = [];

		for (int index = 0; index < segments.Length; index += 2)
		{
			string[] patterns = segments[index + 1].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

			filters.Add(new FilePickerFilter(segments[index].Trim(), patterns));
		}

		return filters;
	}

	/// <summary>Writes the filter in the form of the Windows file dialog, which a <see cref="Parse"/> call reads back.</summary>
	/// <returns>The name, a vertical bar and the patterns that a semicolon separates.</returns>
	public string ToNativeFilter() => $"{Name}|{string.Join(';', Patterns)}";
}
