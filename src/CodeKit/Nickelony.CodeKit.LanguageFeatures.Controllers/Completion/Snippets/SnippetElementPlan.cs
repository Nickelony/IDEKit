namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

/// <summary>One element of a snippet plan, which an emitter turns into the engine's snippet element of that kind.</summary>
/// <remarks>
/// Only this package derives from the type, so an emitter handles every element kind there is.
/// </remarks>
public abstract record SnippetElementPlan
{
	private protected SnippetElementPlan() { }
}

/// <summary>Text that the snippet inserts as it stands.</summary>
/// <param name="Text">The text to insert; never empty.</param>
public sealed record SnippetTextPlan(string Text) : SnippetElementPlan;

/// <summary>A tabstop that the user types over, which holds its default text and which every repeat of the tabstop mirrors.</summary>
/// <param name="TabstopIndex">The index of the tabstop.</param>
/// <param name="Text">The default text of the tabstop; empty for a tabstop without text.</param>
public sealed record SnippetReplaceablePlan(int TabstopIndex, string Text) : SnippetElementPlan;

/// <summary>A repeat of a tabstop, which inserts the text of that tabstop's replaceable element and may come before it.</summary>
/// <param name="TabstopIndex">The index of the tabstop whose replaceable element the repeat mirrors.</param>
public sealed record SnippetMirrorPlan(int TabstopIndex) : SnippetElementPlan;

/// <summary>The place where the caret lands when the snippet ends with Enter.</summary>
/// <param name="MovesAfterInsertion">Whether text inserted at the caret position goes before the caret.</param>
public sealed record SnippetCaretPlan(bool MovesAfterInsertion) : SnippetElementPlan;
