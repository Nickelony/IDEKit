using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Diagnostics;

/// <summary>
/// Points from a diagnostic to another place that explains it, such as the first declaration of a duplicate name.
/// </summary>
/// <remarks>
/// <see cref="Range"/> uses the line and character model of <see cref="TextPosition"/> instead of offsets,
/// because the place can lie in a document that the provider has not materialized; the range is stored as supplied
/// and is not validated against a document.
/// </remarks>
public sealed record DiagnosticRelatedInformation
{
	/// <param name="documentUri">The URI of the document that holds the related place.</param>
	/// <param name="range">The zero-based range of the related place.</param>
	/// <param name="message">What the related place says about the diagnostic.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="message"/> is <see langword="null"/>.
	/// </exception>
	public DiagnosticRelatedInformation(DocumentUri documentUri, TextPositionRange range, string message)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(message);

		DocumentUri = documentUri;
		Range = range;
		Message = message;
	}

	/// <summary>
	/// The URI of the document that holds the related place, which can be the document of the diagnostic.
	/// </summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The zero-based range of the related place.</summary>
	public TextPositionRange Range { get; }

	/// <summary>What the related place says about the diagnostic; empty when the producer gave no message.</summary>
	public string Message { get; }
}
