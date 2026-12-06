namespace Nickelony.CodeKit.LanguageFeatures.Completion;

/// <summary>Describes how a host treats the whitespace of a multi-line commit text.</summary>
/// <remarks>
/// The values mirror the LSP <c>InsertTextMode</c> numbers, so a provider maps a protocol mode one-to-one and reads
/// a number this enum does not name as no mode. An item that names no mode takes <see cref="AdjustIndentation"/>,
/// the default that the client advertises to the server.
/// The set is closed because a multi-line commit text keeps its whitespace or takes the indentation of the caret line,
/// so a <see langword="switch"/> over it needs no default branch.
/// </remarks>
public enum CompletionInsertTextMode
{
	/// <summary>
	/// The commit text is inserted as supplied, so its continuation lines keep the indentation they carry.
	/// </summary>
	AsIs = 1,

	/// <summary>
	/// The continuation lines of the commit text take the indentation of the line the item is committed on.
	/// </summary>
	AdjustIndentation = 2,
}
