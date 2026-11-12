using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;
#if AVALONIAEDIT
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Avalonia.Input;
using ImageSource = Avalonia.Media.IImage;
#else
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ImageSource = System.Windows.Media.ImageSource;
using TextInputEventArgs = System.Windows.Input.TextCompositionEventArgs;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif

/// <summary>Adapts a shared <see cref="CompletionItem"/> to the editor's <see cref="ICompletionData"/> contract.</summary>
/// <remarks>
/// <para>
/// This is the default completion data that the <see cref="CompletionPresenter"/> maps decision items to when the host supplies no item factory.
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#completion">guide</see> owns the commit text,
/// the snippet commit and the additional edits.
/// </para>
/// <para>
/// The editor filters and ranks the visible items against <see cref="ICompletionData.Text"/>, which the adapter
/// sets to the item's <see cref="CompletionItem.FilterText"/>, the same key the shared completion-session kernel matches. The filter text
/// falls back to the label when the item declares none. An item whose label carries decoration the filter text does not, such as a callable label
/// <c>foo(a, b)</c> with the filter text <c>foo</c>, therefore matches a query for <c>foo</c>. The decorated label stays the displayed content.
/// </para>
/// </remarks>
#if AVALONIAEDIT
public sealed class CompletionItemAdapter : ICompletionData, ICompletionCommitCharacters, ICompletionPreselection
#else
public sealed class CompletionItemAdapter : ICompletionData, ICompletionCommitCharacters, ICompletionPreselection, INotifyPropertyChanged
#endif
{
	// The detail and the description are muted against the foreground of the list, whatever the theme.
	private const double DetailOpacity = 0.75;
	private const double DescriptionOpacity = 0.6;

	// The least width between the label with its detail and the description.
	private const double DescriptionGap = 16;

	private readonly bool _isDeprecated;
	private readonly CompletionItemAdapterHooks? _hooks;

	private object? _content;

	/// <param name="item">The completion item to present.</param>
	/// <param name="hooks">The host hooks of the icon, the commit gate and the insertion, or <see langword="null"/> when the host needs none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
	public CompletionItemAdapter(CompletionItem item, CompletionItemAdapterHooks? hooks = null)
	{
		ArgumentNullException.ThrowIfNull(item);

		Item = item;

		_hooks = hooks;
		_isDeprecated = ContainsDeprecatedTag(item.Tags);
	}

	/// <summary>The shared completion item this adapter presents.</summary>
	public CompletionItem Item { get; }

	/// <inheritdoc/>
	/// <remarks>
	/// The image is what <see cref="CompletionItemAdapterHooks.ImageFor"/> returns for the item, or <see langword="null"/> without the hook.
	/// </remarks>
	public ImageSource? Image => _hooks?.ImageFor?.Invoke(Item);

	/// <inheritdoc/>
	public string Text => Item.FilterText;

	/// <inheritdoc/>
	/// <remarks>
	/// A deprecated item (<see cref="CompletionItemTag.Deprecated"/> in the item's <see cref="CompletionItem.Tags"/>)
	/// renders its label struck through: the content is a <see cref="TextBlock"/> with strikethrough text decorations, so the item
	/// stays as selectable and committable as any other entry. An item with <see cref="CompletionItem.LabelDetails"/> renders a row: the label,
	/// the muted detail right after it, and the muted description at the right edge, as VS Code does. Every other item keeps the plain label string.
	/// The element is created on the first content read, on the owner thread that renders the completion list, rather than in the constructor.
	/// An adapter built off the UI thread, for example by a host item factory after an asynchronous request, therefore never creates an object
	/// with UI-thread affinity on a thread-pool thread.
	/// </remarks>
	public object Content
	{
		get
		{
			if (!_isDeprecated && Item.LabelDetails is null)
				return Item.Label;

			// The element is created once and stored, so every content read returns the same instance,
			// like the label string a plain item returns.
			return _content ??= CreateContent();
		}
	}

	private object CreateContent()
	{
		var label = new TextBlock { Text = Item.Label };

		if (_isDeprecated)
			label.TextDecorations = TextDecorations.Strikethrough;

		if (Item.LabelDetails is not { } details)
			return label;

		// The detail follows the label, and the description sits at the right edge of the row, because the completion list spans its rows across
		// its width. The spacer column keeps the two apart when the texts fill the row.
		var detail = new TextBlock { Text = details.Detail, Opacity = DetailOpacity };
		var description = new TextBlock { Text = details.Description, Opacity = DescriptionOpacity };
		var labelAndDetail = new StackPanel { Orientation = Orientation.Horizontal };

		labelAndDetail.Children.Add(label);
		labelAndDetail.Children.Add(detail);

		var row = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };

		row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = DescriptionGap });
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

		Grid.SetColumn(description, 2);

		row.Children.Add(labelAndDetail);
		row.Children.Add(description);

		return row;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The text of the item's documentation, whatever its markup kind. A binding with a completion tooltip reads the kind from <see cref="Item"/>
	/// to render Markdown, so this value never carries it.
	/// </remarks>
	public object? Description => Item.Documentation?.Value;

	/// <inheritdoc/>
	public double Priority => Item.Priority;

	/// <inheritdoc/>
	public IReadOnlyList<string> CommitCharacters => Item.CommitCharacters;

	/// <inheritdoc/>
	public bool IsPreselected => Item.IsPreselected;

#if !AVALONIAEDIT
	// Never raised, because no property changes; WPF's binding otherwise keeps a deprecated item and its closed popup alive in a static table.
	event PropertyChangedEventHandler? INotifyPropertyChanged.PropertyChanged
	{
		add { }
		remove { }
	}
#endif // !AVALONIAEDIT

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/> or <paramref name="completionSegment"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The text area has no document, or <see cref="CompletionItemAdapterHooks.AdjustInsertion"/> returned an insertion without text.
	/// </exception>
	/// <remarks>
	/// A <see cref="CompletionItemAdapterHooks.CanCommit"/> answer of <see langword="false"/> leaves the document unchanged.
	/// The <see cref="CompletionItemAdapterHooks.AdjustInsertion"/> hook runs after the insertion is resolved and indented, and before the commit
	/// is planned.
	/// </remarks>
	public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentNullException.ThrowIfNull(completionSegment);

		if (_hooks?.CanCommit?.Invoke(Item) == false)
			return;

		CompletionCommitEditApplier.Apply(
			new CompletionCommitRequest(
				textArea,
				completionSegment,
				Insertion: CompletionInsertionResolver.Resolve(Item, _hooks?.ExpandSnippet is { } expand ? new HookSnippetExpander(expand) : null),
				AdditionalTextEdits: Item.AdditionalTextEdits,
				PrimaryEdit: Item.TextEdit,
				InsertTextMode: Item.InsertTextMode ?? CompletionInsertTextMode.AdjustIndentation,
				AdjustInsertion: _hooks?.AdjustInsertion,
				// A typed commit character reaches the document after the commit, so a snippet commit by text input leaves the caret at the final
				// tabstop, as a plain insertion does, where selecting the first tabstop would let the character overwrite it.
				AllowTabstopNavigation: insertionRequestEventArgs is not TextInputEventArgs
			)
		);
	}

	private static bool ContainsDeprecatedTag(IReadOnlyList<CompletionItemTag> tags)
	{
		for (int index = 0; index < tags.Count; index++)
		{
			if (tags[index] == CompletionItemTag.Deprecated)
				return true;
		}

		return false;
	}

	/// <summary>Maps shared completion items to engine completion data through a host factory or this adapter.</summary>
	/// <param name="items">The items to map.</param>
	/// <param name="itemFactory">The host factory, or <see langword="null"/> to wrap each item in a <see cref="CompletionItemAdapter"/>.</param>
	/// <param name="hooks">The hooks of each adapter this method creates; a host factory receives none.</param>
	/// <returns>The completion data in the order of <paramref name="items"/>.</returns>
	/// <exception cref="InvalidOperationException"><paramref name="itemFactory"/> returned <see langword="null"/> for an item.</exception>
	internal static ICompletionData[] CreateAll(
		IReadOnlyList<CompletionItem> items,
		Func<CompletionItem, ICompletionData>? itemFactory,
		CompletionItemAdapterHooks? hooks
	)
	{
		var data = new ICompletionData[items.Count];

		for (int i = 0; i < items.Count; i++)
		{
			// A null return violates the factory contract in a way no caller can act on as a parameter
			// error, so it is reported as an invalid operation naming the offending item.
			data[i] = itemFactory is null
				? new CompletionItemAdapter(items[i], hooks)
				: itemFactory(items[i])
					?? throw new InvalidOperationException($"The completion item factory returned null for the item '{items[i].Label}'.");
		}

		return data;
	}

	// The commit path resolves a snippet through the interface, so the hook function is wrapped once per commit.
	private sealed class HookSnippetExpander(Func<string, SnippetExpansion> expand) : ISnippetExpander
	{
		public SnippetExpansion Expand(string snippet) => expand(snippet);
	}
}
