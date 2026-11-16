using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Folding;

/// <summary>Describes a folding-range request against an immutable document snapshot.</summary>
/// <remarks>
/// The request carries only the document snapshot and its identifier,
/// as <see cref="Diagnostics.DiagnosticsRequest"/> does. Record equality compares the identifier and the text.
/// </remarks>
public sealed record FoldingRangeRequest
{
	/// <param name="documentUri">The URI of the document the text belongs to. A local provider may ignore it.</param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	public FoldingRangeRequest(DocumentUri documentUri, string documentText)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		DocumentUri = documentUri;
		DocumentText = documentText;
	}

	/// <summary>The URI of the document the text belongs to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The current document snapshot text.</summary>
	public string DocumentText { get; }
}
