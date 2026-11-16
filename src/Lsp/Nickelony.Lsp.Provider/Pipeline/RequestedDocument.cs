using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Lsp.Provider;

/// <summary>The document a request is for, which the request pipeline hands to the delegates of a request.</summary>
/// <remarks>
/// The line map is built on first use and shared by every delegate of the request, so a request that converts no offset
/// or range builds none. The delegates of one request run in sequence, so the type takes no lock.
/// </remarks>
public sealed class RequestedDocument
{
	private readonly string _documentText;
	private readonly LineTerminatorMode _lineTerminators;

	private TextLineMap? _lineMap;

	/// <param name="documentUri">The URI of the document, as the request named it.</param>
	/// <param name="documentText">The document text the request's offsets index.</param>
	/// <param name="lineTerminators">The characters that end a line for the server the request goes to.</param>
	internal RequestedDocument(DocumentUri documentUri, string documentText, LineTerminatorMode lineTerminators = LineTerminatorMode.Standard)
	{
		_documentText = documentText;
		_lineTerminators = lineTerminators;

		DocumentUri = documentUri;

		Positions =
			lineTerminators == LineTerminatorMode.Standard ? ServerPositionMapper.None : new ServerPositionMapper(lineTerminators, _ => documentText);
	}

	/// <summary>The URI of the document under which the server holds it.</summary>
	/// <remarks>
	/// It is the URI that the request addresses the server with, which can differ from the one the host passed
	/// in its spelling.
	/// </remarks>
	public DocumentUri DocumentUri { get; }

	/// <summary>
	/// Converts the positions of a response whose locations can lie in any document to the host's line numbering.
	/// </summary>
	/// <param name="trackedPositions">
	/// Converts the positions of every other document, over the text the provider tracks for it.
	/// </param>
	/// <param name="comparer">Tells whether a location names this document.</param>
	/// <returns>The cache that converts the ranges of one response, which is not safe for concurrent use.</returns>
	internal ServerLineMapCache BeginLocationPositions(ServerPositionMapper trackedPositions, DocumentUriComparer comparer) =>
		trackedPositions.Begin(DocumentUri, _documentText, comparer);

	/// <summary>The line map of the document text, counted the way the server counts lines.</summary>
	public TextLineMap LineMap => _lineMap ??= TextLineMap.Build(_documentText, _lineTerminators);

	/// <summary>
	/// Converts the positions of a response that edits only this document to the host's line numbering.
	/// </summary>
	internal ServerPositionMapper Positions { get; }
}
