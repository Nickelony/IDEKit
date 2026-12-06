namespace Nickelony.CodeKit.Editor.AutoClosing;

/// <summary>
/// Classifies the text around a caret for auto-closing: code, a string literal, a comment, or a set of the last two.
/// </summary>
/// <remarks>
/// A host that tokenizes its text reports one value for a position;
/// <see cref="AutoClosingPair.NotIn"/> combines the values a pair stays out of.
/// The flags can grow as the editor learns to tell another kind of text apart around a caret, and an existing flag
/// keeps its value.
/// </remarks>
[Flags]
public enum AutoClosingScopeKinds : byte
{
	/// <summary>Plain code, which no scope excludes.</summary>
	None = 0,

	/// <summary>The inside of a string literal.</summary>
	StringLiteral = 1,

	/// <summary>The inside of a comment.</summary>
	Comment = 2,
}
