namespace Nickelony.Lsp.Protocol;

/// <summary>Describes the text-document synchronization mode negotiated with the language server.</summary>
/// <remarks>
/// The numeric values match the protocol values and are serialized as numbers. The Client's capability
/// reader reads a number outside the defined range as <see cref="None"/>; plain deserialization keeps the number
/// as an unnamed value.
/// The enum can grow as a later protocol version adds a mode, so a host that switches over it keeps a default branch.
/// </remarks>
public enum TextDocumentSyncKind
{
	/// <summary>No document synchronization is supported.</summary>
	None = 0,

	/// <summary>Each change sends the full document content.</summary>
	Full = 1,

	/// <summary>Each change sends an incremental range edit.</summary>
	Incremental = 2,
}
