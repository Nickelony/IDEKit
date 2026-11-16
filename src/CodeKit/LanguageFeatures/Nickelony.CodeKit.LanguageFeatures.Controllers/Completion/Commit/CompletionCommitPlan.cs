using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;

/// <summary>
/// The document changes and the caret of one completion commit, ready for a binding to apply to its document.
/// </summary>
/// <param name="Operations">
/// The replacements, from the highest to the lowest source offset and each against its original coordinates,
/// so none shifts the offsets of a pending one. A binding applies several as one document update, so one undo restores
/// the document.
/// </param>
/// <param name="CaretOffset">
/// The caret offset to set after the operations were applied, already clamped to the length of the document
/// after the commit, or <see langword="null"/> to leave the caret where the document changes place it.
/// </param>
public sealed record CompletionCommitPlan(IReadOnlyList<TextEditOperation> Operations, int? CaretOffset);
