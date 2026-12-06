namespace Nickelony.Lsp.Protocol;

/// <summary>Identifies the file-system change type reported to the language server.</summary>
/// <remarks>
/// The numeric values match the protocol's <c>FileChangeType</c> values and are serialized as numbers.
/// A value outside the defined range stays representable as an unnamed enum value.
/// The enum can grow as a later protocol version adds a type, which a read keeps as its number, so a host that switches
/// over it keeps a default branch.
/// </remarks>
public enum FileChangeType
{
	/// <summary>The file was created; the wire value is <c>1</c>.</summary>
	Created = 1,

	/// <summary>The file was changed; the wire value is <c>2</c>.</summary>
	Changed = 2,

	/// <summary>The file was deleted; the wire value is <c>3</c>.</summary>
	Deleted = 3,
}
