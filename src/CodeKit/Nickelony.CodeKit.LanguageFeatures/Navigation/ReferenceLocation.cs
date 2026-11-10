using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Navigation;

/// <summary>Identifies a symbol reference in a source file.</summary>
/// <remarks>
/// <see cref="Range"/> uses the line and character model of <see cref="TextPosition"/>; range values are stored as supplied and are not validated
/// against a document.
/// </remarks>
public sealed record ReferenceLocation
{
	/// <param name="documentUri">The URI of the document containing the reference.</param>
	/// <param name="range">The zero-based range of the reference.</param>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	public ReferenceLocation(DocumentUri documentUri, TextPositionRange range)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		DocumentUri = documentUri;
		Range = range;
	}

	/// <summary>The URI of the document containing the reference.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The zero-based range of the reference.</summary>
	public TextPositionRange Range { get; }
}
