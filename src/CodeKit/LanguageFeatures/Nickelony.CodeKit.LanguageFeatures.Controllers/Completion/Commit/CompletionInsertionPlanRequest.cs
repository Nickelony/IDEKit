using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;

/// <summary>
/// The complete input of one completion insertion plan: the resolved insertion, where it lands, and how its whitespace
/// is treated.
/// </summary>
/// <remarks>
/// A later member arrives as an optional init-only property beside the positional ones, so positional construction
/// and deconstruction keep compiling.
/// </remarks>
/// <param name="Snapshot">The snapshot of the document that receives the commit.</param>
/// <param name="ReplacementOffset">
/// The start offset of the range the insertion replaces; the line it lies on gives the indentation.
/// </param>
/// <param name="Insertion">The insertion that <see cref="CompletionInsertionResolver"/> resolved for the item.</param>
/// <param name="Mode">How the whitespace of a multi-line insertion text is treated.</param>
/// <param name="IndentationUnit">
/// The text that stands for one level of indentation in the document, which replaces each tab in the indentation
/// of a continuation line; or <see langword="null"/> to keep the tabs of the text.
/// </param>
public readonly record struct CompletionInsertionPlanRequest(
	ITextSnapshot Snapshot,
	int ReplacementOffset,
	CompletionInsertion Insertion,
	CompletionInsertTextMode Mode,
	string? IndentationUnit = null
);
