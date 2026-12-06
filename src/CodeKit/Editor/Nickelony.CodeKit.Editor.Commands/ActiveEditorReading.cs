using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>The active document as the command that reads the editor context reports it.</summary>
/// <param name="Path">The local path of the document, or its URI when it is not a file.</param>
/// <param name="Version">
/// The version of the text of the document, or <see langword="null"/> when the host numbers none.
/// </param>
/// <param name="LanguageId">The language of the document, or <see langword="null"/> when the host names none.</param>
/// <param name="IsDirty">Whether the document has unsaved changes.</param>
/// <param name="LineCount">The number of lines of the document.</param>
/// <param name="CaretOffset">The zero-based offset of the caret, counted in UTF-16 code units.</param>
/// <param name="Caret">The zero-based position of the caret.</param>
/// <param name="SelectionOffset">
/// The zero-based offset of the first selected character, which is the caret offset when nothing is selected.
/// </param>
/// <param name="SelectionLength">The number of selected UTF-16 code units; 0 when nothing is selected.</param>
/// <param name="Selection">The selected range by line and character, whose end is exclusive.</param>
/// <param name="SelectedText">The selected text, cut to a bound.</param>
/// <param name="SelectedTextTruncated">
/// Whether <paramref name="SelectedText"/>
/// was cut to <see cref="Context.EditorContextOptions.MaxSelectedTextCharacters"/>;
/// <see langword="false"/> when the options expose no selected text.
/// </param>
/// <param name="FirstVisibleLineIndex">
/// The zero-based first line the editor shows, or <see langword="null"/> when it has not been laid out.
/// </param>
/// <param name="LastVisibleLineIndex">
/// The zero-based last line the editor shows, or <see langword="null"/> when it has not been laid out.
/// </param>
internal sealed record ActiveEditorReading(
	string Path,
	long? Version,
	string? LanguageId,
	bool IsDirty,
	int LineCount,
	int CaretOffset,
	TextPosition Caret,
	int SelectionOffset,
	int SelectionLength,
	TextPositionRange Selection,
	string SelectedText,
	bool SelectedTextTruncated,
	int? FirstVisibleLineIndex,
	int? LastVisibleLineIndex
);
