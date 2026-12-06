using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Context;

/// <summary>What the user sees and has selected in the active document.</summary>
/// <param name="DocumentUri">The URI the host opened the document with.</param>
/// <param name="LanguageId">The language of the document, or <see langword="null"/> when the host names none.</param>
/// <param name="IsDirty">
/// Whether the document has unsaved changes; <see langword="false"/> also for a document whose host does not track it.
/// </param>
/// <param name="LineCount">The number of lines of the document, which is at least one.</param>
/// <param name="CaretOffset">
/// The zero-based offset of the caret, which is the start or the end of the selection.
/// </param>
/// <param name="Caret">The position of <paramref name="CaretOffset"/>.</param>
/// <param name="Selection">The selected range by offset; an empty range is a caret without a selection.</param>
/// <param name="SelectionPositionRange">The selected range by line and character, whose end is exclusive.</param>
/// <param name="SelectedText">
/// The selected text, cut to <see cref="EditorContextOptions.MaxSelectedTextCharacters"/>; empty when nothing is
/// selected or the options expose none.
/// </param>
/// <param name="SelectedTextTruncated">
/// Whether <paramref name="SelectedText"/> was cut to <see cref="EditorContextOptions.MaxSelectedTextCharacters"/>;
/// <see langword="false"/> when the options expose no selected text.
/// </param>
/// <param name="FirstVisibleLineIndex">
/// The zero-based first line the editor shows, or <see langword="null"/> when it has not been laid out.
/// </param>
/// <param name="LastVisibleLineIndex">
/// The zero-based last line the editor shows, or <see langword="null"/> when it has not been laid out.
/// </param>
public sealed record ActiveEditorContext(
	DocumentUri DocumentUri,
	string? LanguageId,
	bool IsDirty,
	int LineCount,
	int CaretOffset,
	TextPosition Caret,
	TextRange Selection,
	TextPositionRange SelectionPositionRange,
	string SelectedText,
	bool SelectedTextTruncated,
	int? FirstVisibleLineIndex,
	int? LastVisibleLineIndex
);
