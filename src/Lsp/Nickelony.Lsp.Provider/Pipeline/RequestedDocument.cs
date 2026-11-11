using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Provider;

/// <summary>The document a request is for, which the request pipeline hands to the delegates of a request descriptor.</summary>
/// <param name="documentUri">The URI of the document, as the request named it.</param>
/// <param name="documentText">The document text the request's offsets index.</param>
/// <remarks>
/// The line map is built on first use and shared by every delegate of the request, so a request that converts no offset
/// or range builds none. The delegates of one request run in sequence, so the type takes no lock.
/// </remarks>
internal sealed class RequestedDocument(DocumentUri documentUri, string documentText)
{
	private TextLineMap? _lineMap;

	/// <summary>The URI of the document.</summary>
	internal DocumentUri DocumentUri { get; } = documentUri;

	/// <summary>The line map of the document text.</summary>
	internal TextLineMap LineMap => _lineMap ??= TextLineMap.Build(documentText);
}
