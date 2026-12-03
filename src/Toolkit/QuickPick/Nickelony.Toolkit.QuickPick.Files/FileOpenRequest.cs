namespace Nickelony.Toolkit.QuickPick.Files;

/// <summary>
/// The input of one open of a file from the files mode: the file, and the line and column the user typed
/// after its name.
/// </summary>
/// <remarks>
/// The line and the column are what the user typed and are not checked against the file, because the provider
/// has not read the file. A negative line counts from the end of the file. A host resolves the line
/// with <see cref="LineColumnQuery.ResolveLine"/> and clamps the column to the document it opens.
/// </remarks>
public sealed record FileOpenRequest
{
	/// <param name="filePath">The local path of the file.</param>
	/// <param name="lineNumber">
	/// The line typed after the file name, or <see langword="null"/> when the user typed none.
	/// </param>
	/// <param name="columnNumber">
	/// The column typed after the line, or <see langword="null"/> when the user typed none.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="filePath"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="columnNumber"/> is set without <paramref name="lineNumber"/>.
	/// </exception>
	public FileOpenRequest(string filePath, int? lineNumber = null, int? columnNumber = null)
	{
		ArgumentNullException.ThrowIfNull(filePath);

		if (columnNumber is not null && lineNumber is null)
			throw new ArgumentException("A column needs a line.", nameof(columnNumber));

		FilePath = filePath;
		LineNumber = lineNumber;
		ColumnNumber = columnNumber;
	}

	/// <summary>The local path of the file.</summary>
	public string FilePath { get; }

	/// <summary>The line the user typed after the file name, or <see langword="null"/> when they typed none.</summary>
	public int? LineNumber { get; }

	/// <summary>The column the user typed after the line, or <see langword="null"/> when they typed none.</summary>
	public int? ColumnNumber { get; }

	/// <summary>
	/// Whether the user asked to open the file beside the current view, which a host maps to its second group
	/// or window.
	/// </summary>
	public bool OpenToSide { get; init; }
}
