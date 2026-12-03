using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Identifiers;

namespace Nickelony.CodeKit.LanguageFeatures.Rename;

/// <summary>
/// Describes a symbol that can be renamed: the range to select and the name to show in the rename prompt.
/// </summary>
public sealed record RenamePreparation
{
	/// <param name="range">The range of the symbol in the document.</param>
	/// <param name="placeholder">The name to show in the prompt before the user types a new one.</param>
	/// <exception cref="ArgumentNullException"><paramref name="placeholder"/> is <see langword="null"/>.</exception>
	public RenamePreparation(TextPositionRange range, string placeholder)
	{
		ArgumentNullException.ThrowIfNull(placeholder);

		Range = range;
		Placeholder = placeholder;
	}

	/// <summary>The range of the symbol in the document.</summary>
	public TextPositionRange Range { get; }

	/// <summary>The name to show in the prompt before the user types a new one.</summary>
	public string Placeholder { get; }

	/// <summary>Describes the identifier that contains the offset, for a provider that renames every word.</summary>
	/// <param name="documentText">The document text.</param>
	/// <param name="offset">The zero-based UTF-16 offset to probe; a value outside the text clamps to it.</param>
	/// <returns>
	/// The identifier at the offset as the range and the placeholder, or <see langword="null"/> when the offset
	/// is not on an identifier.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentText"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// An identifier is a run of letters, digits and underscores,
	/// which <see cref="IdentifierCharacterPolicy.Default"/> defines. A language server that answers
	/// <c>defaultBehavior</c> to <c>textDocument/prepareRename</c> leaves this choice to the client.
	/// </remarks>
	public static RenamePreparation? FromWordAt(string documentText, int offset)
	{
		ArgumentNullException.ThrowIfNull(documentText);

		TextRange? span = IdentifierOperations.FindTokenRange(new StringTextSnapshot(documentText), offset, IdentifierCharacterPolicy.Default);

		if (span is not { } word)
			return null;

		return new RenamePreparation(TextLineMap.Build(documentText).GetPositionRange(word), documentText.Substring(word.Offset, word.Length));
	}
}
