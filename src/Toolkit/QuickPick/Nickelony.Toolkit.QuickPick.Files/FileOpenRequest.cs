namespace Nickelony.Toolkit.QuickPick.Files;

/// <summary>
/// The input of one open of a file from the files mode: the file, and the position the user typed after its name.
/// </summary>
/// <remarks>
/// The position is what the user typed and is not checked against the file, because the provider has not read
/// the file. A host reads the line with <see cref="LineColumnQuery.ResolveLine(int)"/> of <see cref="Position"/>,
/// which counts a negative line from the end of the file, and clamps the column to the document it opens.
/// </remarks>
public sealed record FileOpenRequest
{
	/// <param name="filePath">The local path of the file.</param>
	/// <param name="position">
	/// The line and column typed after the file name, or <see langword="null"/> when the user typed none.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="filePath"/> is <see langword="null"/>.</exception>
	public FileOpenRequest(string filePath, LineColumnQuery? position = null)
	{
		ArgumentNullException.ThrowIfNull(filePath);

		FilePath = filePath;
		Position = position;
	}

	/// <summary>The local path of the file.</summary>
	public string FilePath { get; }

	/// <summary>
	/// The line and column the user typed after the file name, as typed, or <see langword="null"/> when they typed none.
	/// </summary>
	/// <remarks>
	/// Its <see cref="LineColumnQuery.LineNumber"/> is not a one-based line: a negative line counts from the end of the
	/// file and zero is the first line, so a host resolves it with <see cref="LineColumnQuery.ResolveLine(int)"/>.
	/// </remarks>
	public LineColumnQuery? Position { get; }

	/// <summary>
	/// Whether the user asked to open the file beside the current view, which a host maps to its second group
	/// or window.
	/// </summary>
	public bool OpenToSide { get; init; }
}
