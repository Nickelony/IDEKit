namespace Nickelony.Toolkit.QuickPick.Files;

/// <summary>The input of one open of a file from the files mode: the document, and the line and column the user typed after its name.</summary>
/// <remarks>
/// The line and the column are what the user typed and are not checked against the file, because the provider has not read the file. A negative line
/// counts from the end of the file. A host resolves the line with <see cref="LineColumnQuery.ResolveLine"/> and clamps the column to the document
/// it opens.
/// </remarks>
public sealed record FileOpenRequest
{
	/// <param name="documentId">The local path of the file, or the id of an open document that has no file.</param>
	/// <param name="line">The line typed after the file name, or <see langword="null"/> when the user typed none.</param>
	/// <param name="column">The column typed after the line, or <see langword="null"/> when the user typed none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="documentId"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="column"/> is set without <paramref name="line"/>.</exception>
	public FileOpenRequest(string documentId, int? line = null, int? column = null)
	{
		ArgumentNullException.ThrowIfNull(documentId);

		if (column is not null && line is null)
			throw new ArgumentException("A column needs a line.", nameof(column));

		DocumentId = documentId;
		Line = line;
		Column = column;
	}

	/// <summary>The local path of the file, or the id of an open document that has no file.</summary>
	public string DocumentId { get; }

	/// <summary>The line the user typed after the file name, or <see langword="null"/> when they typed none.</summary>
	public int? Line { get; }

	/// <summary>The column the user typed after the line, or <see langword="null"/> when they typed none.</summary>
	public int? Column { get; }
}
