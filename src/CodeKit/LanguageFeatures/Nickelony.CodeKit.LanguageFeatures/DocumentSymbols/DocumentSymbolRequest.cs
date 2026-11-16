using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

/// <summary>Describes a document-symbol request against an immutable document snapshot.</summary>
/// <remarks>
/// The filter text narrows the symbols by the rule <see cref="DocumentSymbolFilter.FilterByName"/> applies:
/// a blank filter keeps every symbol, a symbol matches when its name contains the filter without regard to case,
/// and a symbol whose descendant matches stays visible. A provider that serves the request applies that helper,
/// or documents its own rule.
/// </remarks>
public sealed record DocumentSymbolRequest
{
	/// <param name="documentUri">The URI of the document the text belongs to. A local provider may ignore it.</param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <param name="filterText">The filter text that narrows symbols; a blank value keeps every symbol.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/>, <paramref name="documentText"/> or <paramref name="filterText"/>
	/// is <see langword="null"/>.
	/// </exception>
	public DocumentSymbolRequest(DocumentUri documentUri, string documentText, string filterText)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		ArgumentNullException.ThrowIfNull(documentText);
		ArgumentNullException.ThrowIfNull(filterText);

		DocumentUri = documentUri;
		DocumentText = documentText;
		FilterText = filterText;
	}

	/// <summary>The URI of the document the text belongs to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The current document snapshot text.</summary>
	public string DocumentText { get; }

	/// <summary>The filter text that narrows the symbols.</summary>
	public string FilterText { get; }
}
