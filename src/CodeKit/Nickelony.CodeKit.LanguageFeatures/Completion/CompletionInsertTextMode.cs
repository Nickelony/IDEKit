namespace Nickelony.CodeKit.LanguageFeatures.Completion;

/// <summary>Describes how a host treats the whitespace of a multi-line commit text.</summary>
/// <remarks>
/// The values mirror the LSP <c>InsertTextMode</c> numbers, so a provider maps a protocol mode one-to-one and treats an unknown
/// value as <see cref="AdjustIndentation"/>, the default of an item that names none.
/// </remarks>
public enum CompletionInsertTextMode
{
	/// <summary>The commit text is inserted as supplied, so its continuation lines keep the indentation they carry.</summary>
	AsIs = 1,

	/// <summary>The continuation lines of the commit text take the indentation of the line the item is committed on.</summary>
	AdjustIndentation = 2,
}
