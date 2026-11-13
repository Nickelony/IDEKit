using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;
using Nickelony.CodeKit.Text;
#if AVALONIAEDIT
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif

/// <summary>
/// The inputs of one completion commit: the primary insertion, the segment it replaces, and the item's optional primary text edit
/// and secondary edits.
/// </summary>
/// <param name="TextArea">The text area whose document receives the commit.</param>
/// <param name="CompletionSegment">The live segment the completion window supplies as the fallback replacement range.</param>
/// <param name="Insertion">
/// The insertion that replaces the primary range, as <see cref="CompletionInsertionResolver"/> resolved it: its caret offset
/// is where the caret lands, or <see langword="null"/> to leave the caret where the document changes place it, and its placeholders are the tabstops
/// of a snippet.
/// </param>
/// <param name="AdditionalTextEdits">The secondary edits to apply with the insertion.</param>
/// <param name="PrimaryEdit">
/// The item's primary text edit; its range is the primary replacement range while the range still fits the current document,
/// or <see langword="null"/> to use <paramref name="CompletionSegment"/>.
/// </param>
/// <param name="InsertTextMode">How the whitespace of a multi-line insertion text is treated.</param>
/// <param name="AdjustInsertion">
/// The host hook that rewrites the planned insertion for the start offset of the primary range, or <see langword="null"/> to apply it as planned.
/// </param>
/// <param name="SelectsFirstTabstop">
/// Whether a snippet commit selects its first tabstop; <see langword="false"/> leaves the caret at the final tabstop, where the character of a typed
/// commit character lands next.
/// </param>
internal readonly record struct CompletionCommitRequest(
	TextArea TextArea,
	ISegment CompletionSegment,
	CompletionInsertion Insertion,
	IReadOnlyList<CompletionTextEdit> AdditionalTextEdits,
	CompletionTextEdit? PrimaryEdit,
	CompletionInsertTextMode InsertTextMode = CompletionInsertTextMode.AdjustIndentation,
	Func<ITextSnapshot, int, CompletionInsertion, CompletionInsertion>? AdjustInsertion = null,
	bool SelectsFirstTabstop = true
);
