#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif

/// <summary>The elements, in text order, of the editor snippet that an expanded completion snippet becomes.</summary>
/// <param name="Elements">The elements the snippet inserts, first to last.</param>
internal sealed record CompletionSnippetPlan(IReadOnlyList<CompletionSnippetElementPlan> Elements);

/// <summary>One element of a snippet plan, which an emitter turns into the engine's snippet element of that kind.</summary>
internal abstract record CompletionSnippetElementPlan;

/// <summary>Text that the snippet inserts as it stands.</summary>
/// <param name="Text">The text to insert; never empty.</param>
internal sealed record CompletionSnippetTextPlan(string Text) : CompletionSnippetElementPlan;

/// <summary>A tabstop that the user types over, which holds its default text and which every repeat of the tabstop mirrors.</summary>
/// <param name="TabstopIndex">The index of the tabstop.</param>
/// <param name="Text">The default text of the tabstop; empty for a tabstop without text.</param>
internal sealed record CompletionSnippetReplaceablePlan(int TabstopIndex, string Text) : CompletionSnippetElementPlan;

/// <summary>A repeat of a tabstop, which inserts the text of that tabstop's replaceable element and may come before it.</summary>
/// <param name="TabstopIndex">The index of the tabstop whose replaceable element the repeat mirrors.</param>
internal sealed record CompletionSnippetMirrorPlan(int TabstopIndex) : CompletionSnippetElementPlan;

/// <summary>The place where the caret lands when the snippet ends with Enter.</summary>
/// <param name="MovesAfterInsertion">Whether text inserted at the caret position goes before the caret.</param>
internal sealed record CompletionSnippetCaretPlan(bool MovesAfterInsertion) : CompletionSnippetElementPlan;
