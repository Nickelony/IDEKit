using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Maps the save reason of a host onto the protocol's save reason.</summary>
internal static class DocumentSaveReasonConversion
{
	/// <summary>Maps a save kind onto the protocol's reason.</summary>
	/// <param name="kind">The save kind of the host.</param>
	/// <returns>
	/// The protocol reason, which is <see cref="TextDocumentSaveReason.Manual"/> for a kind this mapping does not know.
	/// </returns>
	internal static TextDocumentSaveReason ToProtocol(DocumentSaveKind kind)
	{
		return kind switch
		{
			DocumentSaveKind.AfterDelay => TextDocumentSaveReason.AfterDelay,
			DocumentSaveKind.FocusOut => TextDocumentSaveReason.FocusOut,
			_ => TextDocumentSaveReason.Manual,
		};
	}
}
