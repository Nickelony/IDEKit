namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Describes how a client treats the whitespace of a multi-line insertion, using the LSP <c>InsertTextMode</c> mapping.
/// </summary>
/// <remarks>
/// The numeric values match the protocol values and are serialized as numbers. A value outside the defined
/// range stays representable as an unnamed enum value; a host that does not recognize a mode adjusts the indentation,
/// as it does when the server sends none.
/// The enum can grow as a later protocol version adds a mode, so a host that switches over it keeps a default branch.
/// </remarks>
public enum InsertTextMode
{
	/// <summary>The client inserts the text as the server sent it.</summary>
	AsIs = 1,

	/// <summary>
	/// The client indents the continuation lines to the indentation of the line the item is accepted on.
	/// </summary>
	AdjustIndentation = 2,
}
