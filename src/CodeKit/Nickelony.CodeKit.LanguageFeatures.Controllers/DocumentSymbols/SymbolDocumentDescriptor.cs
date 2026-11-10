using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.QuickPick;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;

/// <summary>
/// Describes the document whose symbols the quick pick lists: where its outline comes from, what it says, and the editor that shows it.
/// </summary>
/// <remarks>
/// The quick pick keeps an outline for the same provider, document URI and text, whichever editor shows the document, so a host may create
/// a new descriptor, and a new target, each time it is asked.
/// </remarks>
public sealed class SymbolDocumentDescriptor
{
	/// <param name="provider">Answers the outline of the document.</param>
	/// <param name="documentUri">The URI of the document, which the outline request carries.</param>
	/// <param name="documentText">The current text of the document, which the ranges of the outline index into.</param>
	/// <param name="target">The editor that shows the document, in which the quick pick selects the symbols it previews.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="provider"/>, <paramref name="documentUri"/>, <paramref name="documentText"/> or <paramref name="target"/>
	/// is <see langword="null"/>.
	/// </exception>
	public SymbolDocumentDescriptor(IDocumentSymbolProvider provider, DocumentUri documentUri, string documentText, IEditorNavigationTarget target)
	{
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(documentUri);

		ArgumentNullException.ThrowIfNull(documentText);
		ArgumentNullException.ThrowIfNull(target);

		Provider = provider;
		DocumentUri = documentUri;
		DocumentText = documentText;
		Target = target;
	}

	/// <summary>Answers the outline of the document.</summary>
	public IDocumentSymbolProvider Provider { get; }

	/// <summary>The URI of the document, which the outline request carries.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The current text of the document, which the ranges of the outline index into.</summary>
	public string DocumentText { get; }

	/// <summary>The editor that shows the document.</summary>
	public IEditorNavigationTarget Target { get; }
}
