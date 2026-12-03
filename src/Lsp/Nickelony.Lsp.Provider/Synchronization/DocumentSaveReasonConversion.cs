using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Maps the save reason of a host onto the protocol's save reason.</summary>
internal static class DocumentSaveReasonConversion
{
	/// <summary>Maps a save reason onto the protocol's reason.</summary>
	/// <param name="reason">The save reason of the host.</param>
	/// <returns>
	/// The protocol reason, which is <see cref="TextDocumentSaveReason.Manual"/> for a reason this mapping does not
	/// know.
	/// </returns>
	internal static TextDocumentSaveReason ToProtocol(DocumentSaveReason reason)
	{
		return reason switch
		{
			DocumentSaveReason.AfterDelay => TextDocumentSaveReason.AfterDelay,
			DocumentSaveReason.FocusOut => TextDocumentSaveReason.FocusOut,
			_ => TextDocumentSaveReason.Manual,
		};
	}
}
