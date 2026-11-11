namespace Nickelony.Lsp.Protocol;

/// <summary>Identifies why a document is about to be saved.</summary>
/// <remarks>
/// The numeric values match the protocol's <c>TextDocumentSaveReason</c> and are serialized as numbers.
/// </remarks>
public enum TextDocumentSaveReason
{
	/// <summary>The user or a command asked for the save.</summary>
	Manual = 1,

	/// <summary>The editor saved after a delay.</summary>
	AfterDelay = 2,

	/// <summary>The editor saved because it lost the focus.</summary>
	FocusOut = 3,
}
