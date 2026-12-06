using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.CodeLenses;

/// <summary>Describes a code-lens request against an immutable document snapshot.</summary>
/// <remarks>
/// Record equality compares the document URI and the text.
/// </remarks>
public sealed record CodeLensRequest
{
	/// <param name="documentUri">The URI of the document the text belongs to.</param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	public CodeLensRequest(DocumentUri documentUri, string documentText)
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
