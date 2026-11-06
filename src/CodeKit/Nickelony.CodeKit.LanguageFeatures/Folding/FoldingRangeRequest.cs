namespace Nickelony.CodeKit.LanguageFeatures.Folding;

/// <summary>Describes a folding-range request against an immutable document snapshot.</summary>
/// <remarks>
/// The request carries only the document snapshot and its identifier, as <see cref="Diagnostics.DiagnosticsRequest"/> does. Record equality compares
/// the identifier and the text.
/// </remarks>
public sealed record FoldingRangeRequest
{
	/// <param name="documentId">
	/// The identifier of the document the text belongs to. A language-server provider maps it to the document's file URI, and a local provider
	/// may ignore it.
	/// </param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentId"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="documentId"/> is blank.</exception>
	public FoldingRangeRequest(string documentId, string documentText)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
		ArgumentNullException.ThrowIfNull(documentText);

		DocumentId = documentId;
		DocumentText = documentText;
	}

	/// <summary>The identifier of the document the text belongs to.</summary>
	public string DocumentId { get; }

	/// <summary>The current document snapshot text.</summary>
	public string DocumentText { get; }
}
