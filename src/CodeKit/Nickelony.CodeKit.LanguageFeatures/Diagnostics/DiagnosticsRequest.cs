using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Diagnostics;

/// <summary>Describes a diagnostics request against an immutable document snapshot.</summary>
/// <remarks>
/// Rule-set or profile selection is provider configuration captured at construction, so the request carries only the document snapshot
/// and its identifier. Record equality compares the identifier and the text.
/// </remarks>
public sealed record DiagnosticsRequest
{
	/// <param name="documentUri">
	/// The URI of the document the text belongs to. A local provider that resolves rules by text alone may ignore it.
	/// </param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	public DiagnosticsRequest(DocumentUri documentUri, string documentText)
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
