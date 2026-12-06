using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;

/// <summary>
/// The complete input of one completion commit plan: the document snapshot, the replacement range, the insertion text,
/// and the item's edits.
/// </summary>
/// <remarks>
/// A later member arrives as an optional init-only property beside the positional ones, so positional construction
/// and deconstruction keep compiling.
/// </remarks>
/// <param name="Snapshot">The snapshot of the document that receives the commit.</param>
/// <param name="ReplacementRange">
/// The live range the completion popup supplies as the fallback replacement range.
/// </param>
/// <param name="InsertText">The text that replaces the primary range.</param>
/// <param name="CaretOffsetInInsertText">
/// The caret offset within <paramref name="InsertText"/> after the commit, or <see langword="null"/> to leave the caret
/// where the document changes place it.
/// </param>
/// <param name="AdditionalTextEdits">The secondary edits to apply with the insertion.</param>
/// <param name="PrimaryEdit">
/// The item's primary text edit; its range is the primary replacement range while the range still fits the snapshot,
/// or <see langword="null"/> to use <paramref name="ReplacementRange"/>.
/// </param>
/// <param name="IsOverstrikeMode">
/// Whether the editor is in overstrike mode, which selects the edit's replacement range over its insert range.
/// </param>
/// <param name="CaretOffset">
/// The caret offset in the document, or <see langword="null"/> when it is unknown. It caps how far an item
/// range that ends before it extends toward the end of <paramref name="ReplacementRange"/>, and without it no item
/// range extends, so a caller states it and an omitted value cannot stop the extension unnoticed.
/// </param>
public readonly record struct CompletionCommitPlanRequest(
	ITextSnapshot Snapshot,
	TextRange ReplacementRange,
	string InsertText,
	int? CaretOffsetInInsertText,
	IReadOnlyList<CompletionTextEdit> AdditionalTextEdits,
	CompletionTextEdit? PrimaryEdit,
	bool IsOverstrikeMode,
	int? CaretOffset
);
