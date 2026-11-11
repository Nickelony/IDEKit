using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Provider;

/// <summary>The document a request is for, which the request pipeline hands to the delegates of a request descriptor.</summary>
/// <param name="documentUri">The URI of the document, as the request named it.</param>
/// <param name="documentText">The document text the request's offsets index.</param>
/// <param name="lineTerminators">The characters that end a line for the server the request goes to.</param>
/// <remarks>
/// The line map is built on first use and shared by every delegate of the request, so a request that converts no offset
/// or range builds none. The delegates of one request run in sequence, so the type takes no lock.
/// </remarks>
internal sealed class RequestedDocument(
	DocumentUri documentUri,
	string documentText,
	LineTerminatorMode lineTerminators = LineTerminatorMode.Standard
)
{
	private TextLineMap? _lineMap;

	/// <summary>The URI of the document.</summary>
	internal DocumentUri DocumentUri { get; } = documentUri;

	/// <summary>The line map of the document text, counted the way the server counts lines.</summary>
	internal TextLineMap LineMap => _lineMap ??= TextLineMap.Build(documentText, lineTerminators);

	/// <summary>Converts the positions of a response that edits only this document to the host's line numbering.</summary>
	internal ServerPositionMapper Positions { get; } =
		lineTerminators == LineTerminatorMode.Standard ? ServerPositionMapper.None : new ServerPositionMapper(lineTerminators, _ => documentText);
}
