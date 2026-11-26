namespace Nickelony.Toolkit.Dialogs;

/// <summary>One entry of the file type list of a file picker: the name the user reads and the patterns it selects.</summary>
/// <remarks>
/// The entry is valid when it is created, so <see cref="ToNativeFilter"/> and the pickers never meet a name or a pattern that
/// the filter string of the Windows file dialog could not carry: neither holds a vertical bar, and a pattern holds no
/// semicolon.
/// </remarks>
public sealed record FilePickerFilter
{
	/// <summary>Creates a file type entry.</summary>
	/// <param name="name">
	/// The text that the list shows. WPF shows it as it is, so a name that wants its patterns in view includes them, such as
	/// <c>Images (*.png)</c>, and Avalonia shows the name alone.
	/// </param>
	/// <param name="patterns">The patterns of the file names that the entry selects, such as <c>*.png</c> and <c>*.jpg</c>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="patterns"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="name"/> is blank or holds a vertical bar, <paramref name="patterns"/> is empty, or a pattern is blank or holds
	/// a vertical bar or a semicolon.
	/// </exception>
	public FilePickerFilter(string name, IReadOnlyList<string> patterns)
	{
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(patterns);

		if (string.IsNullOrWhiteSpace(name) || name.Contains('|', StringComparison.Ordinal))
			throw new ArgumentException("A name is not blank and holds no vertical bar.", nameof(name));

		if (patterns.Count == 0)
			throw new ArgumentException("An entry selects at least one pattern.", nameof(patterns));

		foreach (string pattern in patterns)
		{
			if (string.IsNullOrWhiteSpace(pattern) || pattern.AsSpan().IndexOfAny('|', ';') >= 0)
				throw new ArgumentException("A pattern is not blank and holds no vertical bar and no semicolon.", nameof(patterns));
		}

		Name = name;
		Patterns = [.. patterns];
	}

	/// <summary>The text that the list shows; WPF shows it as it is and Avalonia shows the name alone.</summary>
	public string Name { get; }

	/// <summary>The patterns of the file names that the entry selects, such as <c>*.png</c> and <c>*.jpg</c>; never empty.</summary>
	public IReadOnlyList<string> Patterns { get; }

	/// <summary>
	/// Reads the filter string of the Windows file dialog, which alternates a name and a list of patterns that a semicolon
	/// separates, such as <c>Images|*.png;*.jpg|All files|*.*</c>.
	/// </summary>
	/// <param name="nativeFilter">The filter string, or <see langword="null"/> for none.</param>
	/// <returns>One filter for each pair; an empty list for a missing or blank string.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="nativeFilter"/> is malformed: its segments do not pair up, as with a trailing separator, or a pair has a
	/// blank name or no pattern.
	/// </exception>
	/// <remarks>The call refuses a malformed string instead of dropping a filter or guessing the pairs.</remarks>
	public static IReadOnlyList<FilePickerFilter> Parse(string? nativeFilter)
	{
		if (string.IsNullOrWhiteSpace(nativeFilter))
			return [];

		string[] segments = nativeFilter.Split('|');

		if (segments.Length % 2 != 0)
		{
			throw new ArgumentException(
				"The filter string must alternate a name and its patterns, so it holds an even number of segments; a trailing separator or a name with no patterns is malformed.",
				nameof(nativeFilter)
			);
		}

		List<FilePickerFilter> filters = [];

		for (int index = 0; index < segments.Length; index += 2)
		{
			string[] patterns = segments[index + 1].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

			try
			{
				filters.Add(new FilePickerFilter(segments[index].Trim(), patterns));
			}
			catch (ArgumentException exception) when (exception.ParamName is "name" or "patterns")
			{
				throw new ArgumentException(
					$"The filter string holds an entry that is malformed: {exception.Message}",
					nameof(nativeFilter),
					exception
				);
			}
		}

		return filters;
	}

	/// <summary>Writes the filter in the form of the Windows file dialog, which a <see cref="Parse"/> call reads back.</summary>
	/// <returns>The name, a vertical bar and the patterns that a semicolon separates.</returns>
	public string ToNativeFilter() => $"{Name}|{string.Join(';', Patterns)}";
}
