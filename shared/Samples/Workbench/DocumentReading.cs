namespace Nickelony.Samples;

/// <summary>
/// What the query command that reads a document answers: the document and its text as the user sees it.
/// </summary>
/// <param name="Path">The full path of the document.</param>
/// <param name="Title">The title of its tab.</param>
/// <param name="Language">The language of the document, which selects its highlighting and its features.</param>
/// <param name="Version">
/// The version the document store holds after the read, or <see langword="null"/> when the store does not track
/// the document.
/// </param>
/// <param name="IsDirty">Whether the document has changes that are not saved to its file.</param>
/// <param name="LineCount">The number of lines of the full text.</param>
/// <param name="TextLength">The length of the full text in UTF-16 code units.</param>
/// <param name="Text">The text, cut to the requested length.</param>
/// <param name="TextTruncated">Whether <paramref name="Text"/> is shorter than the document.</param>
internal sealed record DocumentReading(
	string Path,
	string Title,
	SampleDocumentKind Language,
	long? Version,
	bool IsDirty,
	int LineCount,
	int TextLength,
	string Text,
	bool TextTruncated
);
