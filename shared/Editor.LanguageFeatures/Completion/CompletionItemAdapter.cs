using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Avalonia.Input;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
using ImageSource = Avalonia.Media.IImage;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using ImageSource = System.Windows.Media.ImageSource;
using TextInputEventArgs = System.Windows.Input.TextCompositionEventArgs;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif // AVALONIA

/// <summary>
/// Adapts a shared <see cref="CompletionItem"/> to the editor's <see cref="ICompletionData"/> contract.
/// </summary>
/// <remarks>
/// <para>
/// This is the default completion
/// data that the <see cref="CompletionPresenter"/> maps directive items to when the host supplies no item factory. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesCompletionGuide.md#completion">completion page</see>
/// owns the commit text, the snippet commit and the additional edits.
/// </para>
/// <para>
/// The editor filters and ranks the visible items against <see cref="ICompletionData.Text"/>, which the adapter sets
/// to the item's <see cref="CompletionItem.FilterText"/>, the same key the shared completion-session kernel matches.
/// The filter text falls back to the label when the item declares none. An item whose label carries
/// decoration the filter text does not, such as a callable label <c>foo(a, b)</c> with the filter text <c>foo</c>,
/// therefore matches a query for <c>foo</c>. The decorated label stays the displayed content.
/// </para>
/// </remarks>
#if AVALONIA
public sealed partial class CompletionItemAdapter : ICompletionData, ICompletionCommitCharacters, ICompletionPreselection
#else
public sealed partial class CompletionItemAdapter : ICompletionData, ICompletionCommitCharacters, ICompletionPreselection, INotifyPropertyChanged
#endif
{
	[LoggerMessage(
		EventId = 1004,
		EventName = "CompletionCommandNotRun",
		Level = LogLevel.Warning,
		Message = "The host did not run the command '{Command}' of the completion item '{Label}'."
	)]
	private static partial void LogCommandNotRun(ILogger logger, string command, string label);

	[LoggerMessage(
		EventId = 1005,
		EventName = "CompletionCommandFailed",
		Level = LogLevel.Warning,
		Message = "Running the command '{Command}' of the completion item '{Label}' failed."
	)]
	private static partial void LogCommandFailed(ILogger logger, Exception exception, string command, string label);

	// The detail and the description are muted against the foreground of the list, whatever the theme.
	private const double DetailOpacity = 0.75;
	private const double DescriptionOpacity = 0.6;

	// The least width between the label with its detail and the description.
	private const double DescriptionGap = 16;

	// The space that keeps the description clear of the scroll bar, which the list draws over its rows when the editor surface overlays it.
	private const double ScrollBarClearance = 12;

	private readonly bool _isDeprecated;
	private readonly bool _showKind;
	private readonly Func<CompletionItemKind, string>? _describeKind;

	private readonly CompletionItemAdapterHooks? _hooks;
	private readonly ILogger? _logger;
	private readonly TimeSpan _commitResolveTimeout;
	private readonly TimeProvider _timeProvider;

	// Whether the presenter that created the adapter is disposed, which ends a commit that waited for the resolve.
	private readonly Func<bool>? _isPresenterDisposed;

	// The token that the presenter cancels when it is disposed, which the command of a committed item receives.
	private readonly CancellationToken _commandCancellation;

	private object? _content;

	// The one resolve of the item that the tooltip and the commit share, and the item it produced once it succeeded.
	private Task<CompletionItem>? _resolution;
	private CompletionItem? _resolved;

	/// <param name="item">The completion item to present.</param>
	/// <param name="presentation">
	/// The presentation that the adapter reads <see cref="CompletionPresentationOptions.CommitResolveTimeout"/>,
	/// <see cref="CompletionPresentationOptions.ShowKind"/> and <see cref="CompletionPresentationOptions.DescribeKind"/>
	/// from, or <see langword="null"/> for <see cref="CompletionPresentationOptions.Default"/>. A host that builds the adapters of its items itself passes the
	/// presentation it gives the <see cref="CompletionPresenter"/>, so both agree.
	/// </param>
	/// <param name="hooks">
	/// The host hooks of the icon, the commit gate and the insertion, or <see langword="null"/> when the host
	/// needs none.
	/// </param>
	/// <param name="logger">
	/// An optional logger for a command that the host did not run or failed to run, which the adapter observes.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// An adapter that a host builds does not know when the presenter is disposed, so a commit that waits for the resolve
	/// of its item is not ended by the disposal of the presenter, as it is for the adapters that the presenter creates;
	/// the commit ends when the resolve completes or the timeout passes. For the same reason the hook that runs the command
	/// of the item receives <see cref="CancellationToken.None"/>.
	/// </remarks>
	public CompletionItemAdapter(
		CompletionItem item,
		CompletionPresentationOptions? presentation = null,
		CompletionItemAdapterHooks? hooks = null,
		ILogger? logger = null
	)
		: this(item, presentation, hooks, timeProvider: TimeProvider.System, logger: logger) { }

	internal CompletionItemAdapter(
		CompletionItem item,
		CompletionPresentationOptions? presentation,
		CompletionItemAdapterHooks? hooks,
		TimeProvider timeProvider,
		Func<bool>? isPresenterDisposed = null,
		ILogger? logger = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(item);

		presentation ??= CompletionPresentationOptions.Default;

		Item = item;
		_showKind = presentation.ShowKind;
		_describeKind = presentation.DescribeKind;
		_commitResolveTimeout = presentation.CommitResolveTimeout;

		_hooks = hooks;
		_logger = logger;
		_timeProvider = timeProvider;
		_isPresenterDisposed = isPresenterDisposed;
		_commandCancellation = cancellationToken;

		_isDeprecated = ContainsDeprecatedTag(item.Tags);
	}

	/// <summary>The shared completion item this adapter presents.</summary>
	public CompletionItem Item { get; }

	/// <summary>
	/// The name that assistive technology announces for the row: the text of the item, and its kind in words
	/// unless the kind is <see cref="CompletionItemKind.Generic"/>.
	/// </summary>
	internal string AccessibleName => Item.Kind == CompletionItemKind.Generic ? Text : $"{Text}, {DescribeKind(Item.Kind)}";

	/// <summary>
	/// The kind in words that the row shows at its right edge when the item has no description
	/// of its own, or <see langword="null"/> when the row shows none.
	/// </summary>
	private string? KindLabel =>
		_showKind && Item.Kind != CompletionItemKind.Generic && string.IsNullOrEmpty(Item.LabelDetails?.Description)
			? DescribeKind(Item.Kind)
			: null;

	/// <summary>The icon of the row, or <see langword="null"/> when the row shows none.</summary>
	/// <remarks>
	/// The image is what <see cref="CompletionItemAdapterHooks.GetImage"/> returns for the item,
	/// or <see langword="null"/> without the hook.
	/// </remarks>
	public ImageSource? Image => _hooks?.GetImage?.Invoke(Item);

	/// <summary>
	/// The text that the list filters by, which is the filter text of the item and falls back to its label.
	/// </summary>
	public string Text => Item.FilterText;

	/// <summary>
	/// The content of the row in the list: the label as text, or an element that shows the label with its details.
	/// </summary>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A deprecated item (<see cref="CompletionItemTag.Deprecated"/> in the item's <see cref="CompletionItem.Tags"/>)
	/// renders its label struck through: the content is a <see cref="TextBlock"/> with strikethrough text decorations,
	/// so the item stays as selectable and committable as any other entry.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// An item with <see cref="CompletionItem.LabelDetails"/>
	/// renders a row: the label, the muted detail right after it, and the muted description at the right edge,
	/// as VS Code does. With <see cref="CompletionPresentationOptions.ShowKind"/>, an item with no description shows
	/// its kind there.
	/// </description>
	/// </item>
	/// <item><description>Every other item keeps the plain label string.</description></item>
	/// <item>
	/// <description>
	/// The element is created on the first content read, on the owner thread that renders
	/// the completion list, rather than in the constructor. An adapter built off the UI thread, for example by a host
	/// item factory after an asynchronous request, therefore never creates an object with UI-thread affinity
	/// on a thread-pool thread.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public object Content
	{
		get
		{
			if (!_isDeprecated && Item.LabelDetails is null && KindLabel is null)
				return Item.Label;

			// The element is created once and stored, so every content read returns the same instance,
			// like the label string a plain item returns.
			return _content ??= CreateContent();
		}
	}

	// The text draws with the foreground of the list item that holds it, selected or not, and an implicit TextBlock style of the host never recolors it.
	// The element is cached, so the list moves it between item containers while it scrolls.
	internal static TextBlock FollowRow(TextBlock block)
	{
#if AVALONIA
		// A binding to the nearest list item follows the element from container to container.
		block.Bind(
			TextBlock.ForegroundProperty,

			new Binding(nameof(ListBoxItem.Foreground))
			{
				RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(ListBoxItem) },
			}
		);
#else
		// The foreground is inherited from the list item. A FindAncestor binding does not follow a cached element that moves between containers: it
		// stays on the container that held the element first, which the list has discarded by then, and the text draws the default black. A null style
		// keeps the implicit TextBlock style of the host from applying, which is why the foreground was bound at all.
		block.Style = null;
#endif // AVALONIA

		return block;
	}

	private object CreateContent()
	{
		var label = FollowRow(new TextBlock { Text = Item.Label });

		if (_isDeprecated)
			label.TextDecorations = TextDecorations.Strikethrough;

		if (Item.LabelDetails is null && KindLabel is null)
			return label;

		// The detail follows the label, and the description sits at the right edge of the row, because the completion list spans its rows across
		// its width. The spacer column keeps the two apart when the texts fill the row.
		var detail = FollowRow(new TextBlock { Text = Item.LabelDetails?.Detail, Opacity = DetailOpacity });
		var description = FollowRow(new TextBlock { Text = KindLabel ?? Item.LabelDetails?.Description, Opacity = DescriptionOpacity });
		var labelAndDetail = new StackPanel { Orientation = Orientation.Horizontal };

		labelAndDetail.Children.Add(label);
		labelAndDetail.Children.Add(detail);

		var row = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };

		row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = DescriptionGap });
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

		description.Margin = new Thickness(left: 0, top: 0, right: ScrollBarClearance, bottom: 0);

		Grid.SetColumn(description, 2);

		row.Children.Add(labelAndDetail);
		row.Children.Add(description);

		return row;
	}

	/// <summary>The documentation of the item as text, whatever its markup kind, or <see langword="null"/> without any.</summary>
	/// <remarks>
	/// A binding with a completion tooltip reads the kind from <see cref="Item"/> to render Markdown, so this value
	/// never carries it.
	/// </remarks>
	public object? Description => Item.Documentation?.Value;

	/// <summary>
	/// The priority of the item, which is its <see cref="CompletionItem.Priority"/>: the list prefers a higher value
	/// when it selects among items that match the typed text equally well.
	/// </summary>
	public double Priority => Item.Priority;

	/// <inheritdoc/>
	public IReadOnlyList<string> CommitCharacters => Item.CommitCharacters;

	/// <inheritdoc/>
	public bool Preselect => Item.Preselect;

#if !AVALONIA
	// Never raised, because no property changes; WPF's binding otherwise keeps a deprecated item and its closed popup alive in a static table.
	event PropertyChangedEventHandler? INotifyPropertyChanged.PropertyChanged
	{
		add { }
		remove { }
	}
#endif // !AVALONIA

	/// <summary>
	/// Commits the item: replaces the completion segment with the insertion of the item and applies its additional text
	/// edits in the same undo unit.
	/// </summary>
	/// <param name="textArea">The text area that shows the list.</param>
	/// <param name="completionSegment">The segment of the document that the item replaces.</param>
	/// <param name="insertionRequestEventArgs">The input that asked for the commit, such as a typed character or a key.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/> or <paramref name="completionSegment"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The text area has no document, or <see cref="CompletionItemAdapterHooks.AdjustInsertion"/> returned an insertion
	/// without text.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// The item is a snippet with a tabstop to visit, and <paramref name="textArea"/> belongs to no editor control.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A <see cref="CompletionItemAdapterHooks.CanCommit"/> answer of <see langword="false"/>
	/// leaves the document unchanged. The <see cref="CompletionItemAdapterHooks.AdjustInsertion"/> hook runs
	/// after the insertion is resolved and indented, and before the commit is planned.
	/// </para>
	/// <para>
	/// An item with <see cref="CompletionItem.ResolveBeforeCommit"/> commits as its resolved item,
	/// which the tooltip may have resolved already. A commit that has to wait for the resolve returns
	/// at once and lands when the resolve ends, unless the caret left the word or the presenter that listed the item
	/// was disposed meanwhile. It commits the item as listed when the resolve fails or outlasts the commit timeout,
	/// and the late resolve then changes nothing. A commit by a typed character never waits, because the character
	/// reaches the document right after the commit.
	/// </para>
	/// <para>
	/// The <see cref="CompletionItemAdapterHooks.TryRunCommandAsync"/> hook receives the command of the committed item
	/// once its edits are applied.
	/// </para>
	/// </remarks>
	public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentNullException.ThrowIfNull(completionSegment);

		if (_hooks?.CanCommit?.Invoke(Item) == false)
			return;

		bool isTyped = insertionRequestEventArgs is TextInputEventArgs;

		if (_resolved is null && !isTyped && _commitResolveTimeout > TimeSpan.Zero && Item is { ResolveBeforeCommit: true, CanResolve: true })
		{
			Task<CompletionItem> resolution = StartResolutionAsync();

			if (!resolution.IsCompletedSuccessfully)
			{
				_ = TaskFaultObserver.ObserveAsync(CommitAfterResolveAsync(textArea, completionSegment, resolution), static _ => { });
				return;
			}
		}

		Commit(textArea, completionSegment, item: _resolved ?? Item, isTyped);
	}

	/// <summary>Resolves the item, once for the tooltip and the commit together.</summary>
	/// <param name="cancellationToken">
	/// A token that ends the wait of this caller; the resolve itself runs to its end.
	/// </param>
	/// <returns>The item that the resolve callback of <see cref="Item"/> supplied.</returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
	/// <remarks>
	/// A failed resolve is not kept, so the next call asks again.
	/// </remarks>
	internal async Task<CompletionItem> ResolveAsync(CancellationToken cancellationToken)
	{
		if (_resolved is { } resolved)
			return resolved;

		return await StartResolutionAsync().WaitAsync(cancellationToken).ConfigureAwait(true);
	}

	private Task<CompletionItem> StartResolutionAsync()
	{
		if (_resolution is { IsFaulted: false, IsCanceled: false } running)
			return running;

		_resolution = ResolveItemAsync();

		return _resolution;
	}

	private async Task<CompletionItem> ResolveItemAsync()
	{
		CompletionItem resolved = await Item.ResolveAsync(CancellationToken.None).ConfigureAwait(true);

		_resolved = resolved;

		return resolved;
	}

	private async Task CommitAfterResolveAsync(TextArea textArea, ISegment completionSegment, Task<CompletionItem> resolution)
	{
		TextDocument? document = textArea.Document;
		CompletionItem item = Item;

		// A resolve that outlasts the timeout is awaited by nobody, so its late fault is observed here.
		_ = TaskFaultObserver.ObserveAsync(resolution, static _ => { });

		try
		{
			item = await resolution.WaitAsync(_commitResolveTimeout, _timeProvider).ConfigureAwait(true);
		}
		catch
		{
			// The item commits as listed, without what resolving would have added, when the resolve fails or outlasts the timeout; the resolve
			// reports its own failure and keeps running for the tooltip, and the commit below happens once, so a late answer commits nothing.
		}

		// The commit runs on the thread of the text area whatever thread ended the resolve, and it lands on the word that was open, in the document
		// it was open in, and only while the caret still stands in that word and the presenter that listed the item lives. A late commit that fails
		// leaves the document unchanged.
		await UiDispatcher
			.From(textArea.Dispatcher)
			.InvokeAsync(() =>
			{
				int caret = textArea.Caret.Offset;

				if (
					_isPresenterDisposed?.Invoke() != true
					&& ReferenceEquals(textArea.Document, document)
					&& caret >= completionSegment.Offset
					&& caret <= completionSegment.EndOffset
					&& _hooks?.CanCommit?.Invoke(Item) != false
				)
				{
					Commit(textArea, completionSegment, item, isTyped: false);
				}
			})
			.ConfigureAwait(true);
	}

	private void Commit(TextArea textArea, ISegment completionSegment, CompletionItem item, bool isTyped)
	{
		CompletionCommitEditApplier.Apply(
			new CompletionCommitRequest(
				textArea,
				completionSegment,
				Insertion: CompletionInsertionResolver.Resolve(item, _hooks?.ExpandSnippet is { } expand ? new HookSnippetExpander(expand) : null),
				AdditionalTextEdits: item.AdditionalTextEdits,
				PrimaryEdit: item.TextEdit,
				InsertTextMode: item.InsertTextMode ?? CompletionInsertTextMode.AdjustIndentation,
				AdjustInsertion: _hooks?.AdjustInsertion,
				// A typed commit character reaches the document after the commit, so a snippet commit by text input leaves the caret at the final tabstop,
				// where the character lands, and starts its session with no tabstop selected, where selecting the first one would let the character overwrite it.
				SelectFirstTabstop: !isTyped
			)
		);

		if (item.Command is { } command && _hooks?.TryRunCommandAsync is { } tryRunCommandAsync)
			_ = RunCommandAsync(tryRunCommandAsync, command, item.Label);
	}

	// The commit does not wait for the command, so this method observes it: an answer of false and a fault are logged, and the cancellation that the presenter's
	// disposal causes ends the observation. It contains every failure, so the discarded task never faults.
	private async Task RunCommandAsync(Func<CodeActionCommand, CancellationToken, Task<bool>> tryRunCommandAsync, CodeActionCommand command, string label)
	{
		try
		{
			if (await tryRunCommandAsync(command, _commandCancellation).ConfigureAwait(true))
				return;

			if (_logger is not null)
				LogCommandNotRun(_logger, CutForLog(command.Name), CutForLog(label));
		}
		catch (OperationCanceledException) when (_commandCancellation.IsCancellationRequested) { }
		catch (Exception exception)
		{
			if (_logger is not null)
				LogCommandFailed(_logger, exception, CutForLog(command.Name), CutForLog(label));
		}
	}

	private static string CutForLog(string text) => TextTruncator.Truncate(text, TextTruncator.MaxLoggedCharacters);

	// The words of the host's function for a kind, or the English words when the host has none or its answer is blank.
	private string DescribeKind(CompletionItemKind kind)
	{
		string? words = _describeKind?.Invoke(kind);

		return string.IsNullOrWhiteSpace(words) ? DescribeKindInEnglish(kind) : words;
	}

	// A kind identifier is Pascal case, so the words of "EnumMember" are "enum member".
	private static string DescribeKindInEnglish(CompletionItemKind kind)
	{
		var words = new System.Text.StringBuilder(kind.Identifier.Length + 2);

		foreach (char letter in kind.Identifier)
		{
			if (char.IsUpper(letter) && words.Length > 0)
				words.Append(' ');

			words.Append(char.ToLowerInvariant(letter));
		}

		return words.ToString();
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

	/// <summary>
	/// Maps shared completion items to engine completion data through a host factory or this adapter.
	/// </summary>
	/// <param name="items">The items to map.</param>
	/// <param name="itemFactory">
	/// The host factory, or <see langword="null"/> to wrap each item in a <see cref="CompletionItemAdapter"/>.
	/// </param>
	/// <param name="presentation">
	/// The presentation that each adapter this method creates reads its commit timeout and its kind label from.
	/// </param>
	/// <param name="hooks">The hooks of each adapter this method creates; a host factory receives none.</param>
	/// <param name="isPresenterDisposed">
	/// Reports whether the presenter that asks for the data is disposed, or <see langword="null"/> when the data
	/// has no owner to end with; each adapter this method creates skips a commit that waited for its resolve
	/// once the presenter is disposed.
	/// </param>
	/// <param name="logger">The logger of each adapter this method creates, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">
	/// The token that the presenter cancels when it is disposed, which each adapter this method creates hands to the
	/// hook that runs the command of an item.
	/// </param>
	/// <returns>The completion data in the order of <paramref name="items"/>.</returns>
	/// <exception cref="InvalidOperationException">
	/// <paramref name="itemFactory"/> returned <see langword="null"/> for an item.
	/// </exception>
	internal static ICompletionData[] CreateAll(
		IReadOnlyList<CompletionItem> items,
		Func<CompletionItem, ICompletionData>? itemFactory,
		CompletionPresentationOptions presentation,
		CompletionItemAdapterHooks? hooks,
		Func<bool>? isPresenterDisposed = null,
		ILogger? logger = null,
		CancellationToken cancellationToken = default
	)
	{
		var data = new ICompletionData[items.Count];

		for (int i = 0; i < items.Count; i++)
		{
			// A null return violates the factory contract in a way no caller can act on as a parameter
			// error, so it is reported as an invalid operation naming the offending item.
			data[i] = itemFactory is null
				? new CompletionItemAdapter(
					item: items[i],
					presentation,
					hooks,
					timeProvider: TimeProvider.System,
					isPresenterDisposed,
					logger,
					cancellationToken
				)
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
