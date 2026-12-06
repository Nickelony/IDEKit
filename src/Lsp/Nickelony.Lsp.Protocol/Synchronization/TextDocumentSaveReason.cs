namespace Nickelony.Lsp.Protocol;

/// <summary>Identifies why a document is about to be saved.</summary>
/// <remarks>
/// The numeric values match the protocol's <c>TextDocumentSaveReason</c> and are serialized as numbers.
/// The enum can grow as a later protocol version adds a reason, which a read keeps as its number, so a host that
/// switches over it keeps a default branch.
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
