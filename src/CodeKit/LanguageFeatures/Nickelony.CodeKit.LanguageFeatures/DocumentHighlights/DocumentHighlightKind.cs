namespace Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;

/// <summary>Classifies how an occurrence of a symbol uses it.</summary>
/// <remarks>
/// The set is closed because an occurrence of a symbol is read, is written, or is only text, so a
/// <see langword="switch"/> over it needs no default branch.
/// </remarks>
public enum DocumentHighlightKind
{
	/// <summary>The occurrence is plain text, such as a mention in a comment, or its use is not known.</summary>
	Text = 0,

	/// <summary>The occurrence reads the symbol.</summary>
	Read = 1,

	/// <summary>The occurrence writes the symbol.</summary>
	Write = 2,
}
