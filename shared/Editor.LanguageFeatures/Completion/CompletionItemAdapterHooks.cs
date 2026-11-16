using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;
using Nickelony.CodeKit.Text;
#if AVALONIA
using ImageSource = Avalonia.Media.IImage;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else
using ImageSource = System.Windows.Media.ImageSource;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif // AVALONIA

/// <summary>Groups the optional host hooks of a <see cref="CompletionItemAdapter"/>.</summary>
/// <remarks>
/// A hook runs on the text area's thread. <see cref="CanCommit"/> and <see cref="AdjustInsertion"/>
/// run inside the editor's commit before the document changes, so an exception that either one throws propagates
/// to the editor and leaves the document unchanged.
/// </remarks>
public sealed class CompletionItemAdapterHooks
{
	/// <summary>The hook that returns an item's icon, or <see langword="null"/> for an item without one.</summary>
	/// <remarks>
	/// The adapter calls it on each read of <see cref="CompletionItemAdapter.Image"/>, so a hook that builds its image
	/// caches it.
	/// </remarks>
	public Func<CompletionItem, ImageSource?>? ImageFor { get; init; }

	/// <summary>
	/// The hook that answers whether an item may still commit, such as whether the request that produced it is current.
	/// </summary>
	/// <remarks>
	/// An answer of <see langword="false"/> declines the commit:
	/// the adapter inserts nothing, applies none of the item's additional text edits, and the editor closes the window
	/// as it does after any commit.
	/// </remarks>
	public Func<CompletionItem, bool>? CanCommit { get; init; }

	/// <summary>
	/// The hook that rewrites the text an item inserts and the caret inside it, such as to dedent a closing keyword.
	/// </summary>
	/// <remarks>
	/// The adapter passes the snapshot
	/// of the document before the commit, the start offset of the range the insertion replaces, and the insertion
	/// that <see cref="CompletionInsertionResolver.Resolve(CompletionItem, ISnippetExpander)"/> returned,
	/// with a snippet already expanded and with the continuation
	/// lines indented as the item's <see cref="CompletionItem.InsertTextMode"/> asks. The returned insertion
	/// is what the commit applies, together with the item's additional text edits in one undo unit. A snippet stays
	/// navigable when the returned insertion carries <see cref="CompletionInsertion.Placeholders"/> remapped
	/// to its text, or when the returned text equals the received text.
	/// </remarks>
	public Func<ITextSnapshot, int, CompletionInsertion, CompletionInsertion>? AdjustInsertion { get; init; }

	/// <summary>
	/// The hook that expands the snippet text of an item whose format is a snippet,
	/// or <see langword="null"/> for the LSP dialect.
	/// </summary>
	/// <remarks>
	/// A host whose items use another placeholder syntax supplies its own function, and the commit then inserts
	/// the text and the placeholders that it returns. A function that implements <see cref="ISnippetExpander"/> passes
	/// its <see cref="ISnippetExpander.Expand"/> method.
	/// </remarks>
	public Func<string, SnippetExpansion>? ExpandSnippet { get; init; }

	/// <summary>
	/// The hook that runs the command of a committed item, such as through the <see cref="ICodeActionCommandRunner"/>
	/// of its provider.
	/// </summary>
	/// <remarks>
	/// The adapter calls the hook once the commit has applied the item's edits, and never awaits the task it returns,
	/// so the commit does not wait for the command. The host owns the failure of the command: the adapter only keeps
	/// a fault from surfacing as an unobserved exception. Without the hook, the command is not run.
	/// </remarks>
	public Func<CodeActionCommand, Task>? RunCommandAsync { get; init; }
}
