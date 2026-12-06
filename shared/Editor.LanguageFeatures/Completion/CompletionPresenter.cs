using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Threading;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Text;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Editing;
using Nickelony.CodeKit.Editor.Wpf.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif // AVALONIA

/// <summary>
/// Shows completion through the popups of one text area: it creates, sizes and closes them, shows the tooltip
/// of the selected item, and applies the commit-character input policy.
/// </summary>
/// <remarks>
/// <para>
/// The presenter is the popup half of completion. The engine-free <see cref="CompletionController"/> owns the requests,
/// and <see cref="CompletionControllerFactory.Create"/> joins the two over one text area. The controller hands
/// each directive to <see cref="ApplyDirective"/>, and the presenter cancels the scheduled request when its popup
/// closes. The presenter delegates the popup lifecycle to a <see cref="CompletionPopupPresenter"/>, which shows
/// at most one popup and replaces it when a new one is opened, and the tooltip pipeline to an internal presenter.
/// <include file="../../docs/ThreadAffinity.xml" path="doc/members/member[@name='ThreadAffinity.Remarks']/*"/>
/// </para>
/// <para>
/// The presenter installs the commit-character input policy on the text area while it is alive (see
/// <see cref="CompletionPresentationOptions.AcceptOnCommitCharacters"/>), so a typed character that the selected item
/// declares through <see cref="ICompletionCommitCharacters"/> both accepts the item and is inserted.
/// </para>
/// <para>
/// The caller owns the presenter: it creates it, passes it to the factory, keeps it, and disposes
/// it after the controller. Disposal closes the popup and the tooltip, removes the commit-character policy
/// and the subscriptions that the factory handed over, and makes every member return without effect.
/// </para>
/// </remarks>
public sealed class CompletionPresenter : ICompletionPresenter, IDisposable
{
	private readonly TextArea _textArea;

	[SuppressMessage(
		"Performance",
		"CA1859:Use concrete types when possible for improved performance",
		Justification = "Shared presenter code holds the neutral dispatcher interface, never the engine adapter."
	)]
	private readonly IUiDispatcher _dispatcher;

	private readonly CompletionPopupOptions _popupOptions;
	private readonly bool _filterList;
	private readonly CompletionPresentationOptions _presentation;

	private readonly bool _acceptOnSingleClick;

	private readonly Action<CompletionPopup>? _configurePopup;
	private readonly Func<CompletionItem, ICompletionData>? _completionDataFactory;
	private readonly CompletionItemAdapterHooks? _itemAdapterHooks;
	private readonly ILogger _logger;

	// Canceled when the presenter is disposed, so a command that a committed item started stops with it.
	private readonly CancellationTokenSource _disposal = new();

	private readonly CompletionPopupSizeApplier _sizeApplier;
	private readonly CompletionCommitCharacterObserver _commitObserver;
	private readonly CompletionTooltipPresenter _tooltipPresenter;

	private IDisposable? _itemClickSubscription;

	// The controller and the engine subscriptions that the factory wired to this presenter, which the latest wiring replaces.
	private CompletionController? _controller;
	private IDisposable? _subscriptions;

	// What the controller publishes as the presentation state.
	private bool _isListVisible;
	private bool _isTooltipVisible;

	private CompletionTooltipContent? _tooltipContent;

	// Whether the presenter itself is closing the popup, as opposed to the user or the popup closing it.
	private bool _isDismissing;

	private bool _isDisposed;

	/// <param name="textArea">The text area the presenter serves.</param>
	/// <param name="presentation">
	/// The completion popup options and the commit-character and tooltip settings,
	/// or <see langword="null"/> for <see cref="CompletionPresentationOptions.Default"/>.
	/// </param>
	/// <param name="hooks">The optional host hooks, or <see langword="null"/> when the host needs none.</param>
	/// <param name="logger">An optional logger for tooltip failures.</param>
	/// <exception cref="ArgumentNullException"><paramref name="textArea"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The popup options of <paramref name="presentation"/> hold a maximum popup width that is smaller than the minimum
	/// popup width.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="textArea"/>.
	/// </exception>
	public CompletionPresenter(
		TextArea textArea,
		CompletionPresentationOptions? presentation = null,
		CompletionPresenterHooks? hooks = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(textArea);

		presentation ??= CompletionPresentationOptions.Default;

		// The presenter touches the text area's document and its popups directly and its tooltip timer runs on the text area's dispatcher,
		// so creating it off the text area's thread is a caller error.
		textArea.Dispatcher.VerifyAccess();

		_textArea = textArea;
		_dispatcher = UiDispatcher.From(textArea.Dispatcher);
		_popupOptions = presentation.PopupOptions;
		_filterList = presentation.FilterList;
		_presentation = presentation;
		_acceptOnSingleClick = presentation.AcceptOnSingleClick;

		presentation.PopupOptions.Validate(nameof(presentation));
		PopupPresenter = new CompletionPopupPresenter(textArea);

		_configurePopup = hooks?.ConfigurePopup;
		_completionDataFactory = hooks?.CompletionDataFactory;
		_itemAdapterHooks = hooks?.ItemAdapterHooks;
		_logger = logger ?? NullLogger.Instance;

		_sizeApplier = new CompletionPopupSizeApplier(textArea, getDisplayInfo: hooks?.GetDisplayInfo, options: _popupOptions);

		// The presenter creates its resolve debouncer on construction and arms it on the first selection,
		// so debounced description updates work even when the host schedules no requests.
		_tooltipPresenter = new CompletionTooltipPresenter(
			context: new CompletionTooltipPresenterContext(
				Dispatcher: _dispatcher,
				GetActivePopup: () => PopupPresenter.ActivePopup,
				SetTooltipState
			),

			placement: presentation.TooltipPlacement,
			horizontalOffset: presentation.TooltipHorizontalOffset,
			hooks,
			resolveDebounceDelay: presentation.TooltipResolveDebounceDelay,
			logger: _logger
		);

		// The popup presenter belongs to this presenter and raises the event for every shown popup it closes,
		// so this presenter observes popup closures regardless of whether the host, the user, or a
		// replacement closed the popup.
		PopupPresenter.PopupClosed += HandleTrackedPopupClosed;

		_commitObserver = new CompletionCommitCharacterObserver(textArea, () => PopupPresenter.ActivePopup, presentation.AcceptOnCommitCharacters);
	}

	/// <summary>
	/// The popup presenter that this presenter created for the text area, so a host can observe its closures and close
	/// the popup outside the request pipeline.
	/// </summary>
	/// <remarks>
	/// This presenter owns the popup lifecycle: popups are created, configured, sized, and shown only by this presenter
	/// through <see cref="OpenOrRefresh"/> (or its directive-applying callers), so the popup presenter's reported popup
	/// and the presentation state of the controller always describe the same popup. Use <see cref="Dismiss"/> to close
	/// the popup and the tooltip, or <c>PopupPresenter.Close()</c> to close the shown popup; closing a shown
	/// popup by either route raises <see cref="CompletionPopupPresenter.PopupClosed"/>, and this presenter then cancels
	/// the pending tooltip update and the scheduled request. A close that does not go through <see cref="Dismiss"/>
	/// also invalidates the controller's requests, as <see cref="ICompletionPresenter"/> says.
	/// </remarks>
	public CompletionPopupPresenter PopupPresenter { get; }

	/// <summary>Whether the completion popup is shown.</summary>
	/// <remarks>
	/// It is <see langword="true"/> from the show of a popup until the popup closes, however it closes, and
	/// <see langword="false"/> after disposal. A popup that was created and never shown does not count.
	/// </remarks>
	public bool IsOpen => PopupPresenter.IsPopupOpen;

	/// <summary>Whether a debounced tooltip update is waiting for its delay.</summary>
	internal bool IsTooltipUpdatePending => _tooltipPresenter.IsUpdatePending;

	/// <summary>Cancels any pending completion tooltip update.</summary>
	/// <exception cref="InvalidOperationException">The caller is not on the presenter's dispatcher thread.</exception>
	public void CancelTooltipUpdate()
	{
		if (_isDisposed)
			return;

		_dispatcher.VerifyAccess();

		_tooltipPresenter.CancelUpdate();
	}

	/// <summary>Dismisses the active completion popup and hides any completion tooltip.</summary>
	/// <exception cref="InvalidOperationException">The caller is not on the presenter's dispatcher thread.</exception>
	/// <remarks>
	/// Dismissing cancels the request that typing scheduled but does not invalidate in-flight requests:
	/// a completion result that was already requested can still reopen a popup when the controller applies
	/// its directive afterwards, whereas a popup that closes by itself invalidates them. The closes that the presenter
	/// performs while it applies a directive, such as the replacement of a popup, cancel nothing. A host that treats
	/// the dismissal as the end of the completion session calls <see cref="CompletionController.InvalidateRequests"/>
	/// (or <see cref="CompletionController.CancelInFlightRequest"/> when the provider should stop early)
	/// together with this method.
	/// </remarks>
	public void Dismiss()
	{
		if (_isDisposed)
			return;

		_dispatcher.VerifyAccess();

		// The host ends the completion the user was typing, so a request that typing scheduled has nothing left to refine.
		_controller?.CancelScheduledRequest();

		DismissCore();
	}

	private void DismissCore()
	{
		// A tracked popup's tooltip is closed while the popup is still tracked; the popup presenter then raises
		// PopupClosed once and the handler runs the shared cleanup, so the cleanup is not duplicated here.
		if (PopupPresenter.ActivePopup is CompletionPopup completionPopup)
		{
			completionPopup.IsTooltipOpen = false;

			// This close belongs to the presenter's own pipeline, such as the replacement of a popup by an answer, which the controller applies
			// as the newest directive, so it must not end the session the way a close by the user does.
			_isDismissing = true;

			try
			{
				PopupPresenter.Close();
			}
			finally
			{
				_isDismissing = false;
			}

			return;
		}

		// Nothing is tracked, so the popup presenter raises no PopupClosed and cannot run the cleanup; run it
		// here, then close the created-but-unshown popup the popup presenter may still hold.
		CompleteDismissCleanup();
		PopupPresenter.Close();
	}

	// A tracked popup closes through a commit, Escape, focus loss, or DismissCore, and this handler cleans up once per close. The popup presenter
	// holds no popup, so stale popup and tooltip state must be cleared, and list-box handlers must be detached. A close by the user or the popup ends the
	// session, so no answer in flight or scheduled request reopens it.
	private void HandleTrackedPopupClosed(object? sender, EventArgs e)
	{
		CompleteDismissCleanup();

		if (_isDismissing)
			return;

		_controller?.CancelScheduledRequest();
		_controller?.InvalidateRequests();
	}

	private void CompleteDismissCleanup()
	{
		_tooltipPresenter.CancelUpdate();
		DetachPopupHandlers();
		SetPopupState(false);
		SetTooltipState(null, false);
	}

	/// <summary>
	/// Opens a completion popup with the given items, or refreshes the tracked popup in place when its replacement
	/// start is unchanged.
	/// </summary>
	/// <param name="items">The completion items to show.</param>
	/// <param name="replacementRange">The zero-based range the chosen item replaces; the end is exclusive.</param>
	/// <returns>
	/// <see langword="true"/> when the popup was opened or refreshed, even when it closes at once because its filtered
	/// list became empty; otherwise, <see langword="false"/>. A text area without a document
	/// also returns <see langword="false"/>, because the range cannot be anchored.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="items"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The caller is not on the presenter's dispatcher thread.</exception>
	/// <remarks>
	/// <para>
	/// The replacement range uses zero-based document offsets with an exclusive end offset.
	/// An offset beyond the document end is clamped to the document length. The popup sizes to its content
	/// up to the configured maximum height.
	/// </para>
	/// <para>
	/// A refresh keeps the open popup when its replacement start still matches the supplied start:
	/// its items and end offset are replaced and the popup hook and the sizing run again, so per-keystroke completions
	/// do not recreate the popup. A different start closes the old popup and opens a new one, which also covers
	/// a popup whose anchors moved with an edit. The supplied items are the candidate set for the typed word,
	/// and the completion list re-ranks and filters them against the text between the two offsets.
	/// </para>
	/// <para>
	/// A popup whose list becomes
	/// empty after filtering closes unless <see cref="CompletionPopupOptions.DismissWhenEmpty"/> is disabled. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesCompletionPopupGuide.md#refreshing-an-open-popup">completion popup page</see>
	/// owns the handling of <see langword="null"/> entries, empty collections and the initial selection.
	/// </para>
	/// </remarks>
	public bool OpenOrRefresh(IReadOnlyList<ICompletionData> items, TextRange replacementRange)
	{
		ArgumentNullException.ThrowIfNull(items);

		if (_isDisposed)
			return false;

		_dispatcher.VerifyAccess();

		// The collection belongs to the host, which may keep or change it, so the presenter works on an array of its own.
		var ownedItems = new ICompletionData[items.Count];

		for (int index = 0; index < ownedItems.Length; index++)
			ownedItems[index] = items[index];

		return OpenOrRefreshOwned(ownedItems, replacementRange);
	}

	/// <summary>
	/// Opens or refreshes the completion popup for items that the presenter owns, after the disposal and thread checks.
	/// </summary>
	/// <param name="ownedItems">
	/// The items to show, in an array that no host holds, so the presenter reuses
	/// it when it has no <see langword="null"/> entry.
	/// </param>
	/// <param name="replacementRange">The zero-based range the chosen item replaces; the end is exclusive.</param>
	/// <returns>Whether the operation was applied, as <see cref="OpenOrRefresh"/> reports it.</returns>
	private bool OpenOrRefreshOwned(ICompletionData[] ownedItems, TextRange replacementRange)
	{
		// A null item would throw inside the completion list's filtering and rendering, so null entries are dropped,
		// as the code-action path does.
		ICompletionData[] completionItems = NonNullItems(ownedItems);

		if (completionItems.Length == 0)
			return false;

		// A detached document (a text area can outlive its document) cannot anchor the replacement range,
		// so the operation reports no-op instead of failing.
		TextDocument? document = _textArea.Document;

		if (document is null)
			return false;

		int clampedStartOffset = document.ClampOffset(replacementRange.Offset);
		int clampedEndOffset = document.ClampOffset(replacementRange.EndOffset);

		// A refresh keeps the open popup while the replacement start is unchanged; the popup re-anchors its
		// start on edits, so a shifted anchor falls back to a complete reopen.
		if (PopupPresenter.ActivePopup is CompletionPopup activePopup && activePopup.StartOffset == clampedStartOffset)
			return RefreshPopup(activePopup, completionItems, clampedEndOffset);

		return OpenPopup(completionItems, clampedStartOffset, clampedEndOffset);
	}

	/// <summary>Returns the items without their <see langword="null"/> entries.</summary>
	/// <param name="items">The items to filter.</param>
	/// <returns>
	/// <paramref name="items"/> itself when it has no <see langword="null"/> entry; otherwise, a copy that omits them.
	/// </returns>
	internal static ICompletionData[] NonNullItems(ICompletionData[] items)
	{
		int nullCount = 0;

		foreach (ICompletionData item in items)
		{
			if (item is null)
				nullCount++;
		}

		if (nullCount == 0)
			return items;

		var kept = new ICompletionData[items.Length - nullCount];
		int next = 0;

		foreach (ICompletionData item in items)
		{
			if (item is not null)
				kept[next++] = item;
		}

		return kept;
	}

	private bool OpenPopup(ICompletionData[] completionItems, int startOffset, int endOffset)
	{
		DismissCore();
		CompletionPopup completionPopup = PopupPresenter.Create(maxHeight: _popupOptions.MaxHeight);

		try
		{
			_tooltipPresenter.Attach(completionPopup);
			ConfigureItemClick(completionPopup);

			completionPopup.StartOffset = startOffset;
			completionPopup.EndOffset = endOffset;
			completionPopup.CompletionList.IsFiltering = _filterList;

			CompletionListSelection.ReplaceItems(completionPopup, completionItems);

			// The hook runs after the presenter applied its offsets and items, and the sizing follows it, immediately
			// before the popup is shown.
			ApplyPopupConfiguration(completionPopup, completionItems);

			PopupPresenter.Show();
		}
		catch
		{
			// A throwing host hook or a failed show must not strand a created popup or leave stale state behind.
			DismissCore();
			throw;
		}

		SetPopupState(PopupPresenter.IsPopupOpen);
		ScheduleInitialSelection();

		return true;
	}

	private bool RefreshPopup(CompletionPopup completionPopup, ICompletionData[] completionItems, int endOffset)
	{
		try
		{
			// The visible tooltip describes the earlier selection, so it is invalidated together with
			// the item set; the selection change below re-arms the tooltip update for the new selection.
			_tooltipPresenter.CancelUpdate();
			completionPopup.IsTooltipOpen = false;

			completionPopup.EndOffset = endOffset;
			completionPopup.CompletionList.IsFiltering = _filterList;

			CompletionListSelection.ReplaceItems(completionPopup, completionItems);
			ApplyPopupConfiguration(completionPopup, completionItems);

			// The refresh must display the replaced item set even when the query did not change.
			CompletionListSelection.RefreshFilter(completionPopup, _textArea, isListUnfiltered: !_filterList);

			DismissWhenEmpty();
		}
		catch
		{
			// A throwing host hook during a refresh must not leave a half-updated popup behind.
			DismissCore();
			throw;
		}

		SetPopupState(PopupPresenter.IsPopupOpen);
		return true;
	}

	// The click handler selects the clicked item, because the list never takes the keyboard focus and so cannot select by itself. The selection change
	// also schedules the tooltip update. The handler is harmless when the native input path already selected the item. A double click inserts through
	// the engine's own list, so only the single-click option inserts here.
	private void ConfigureItemClick(CompletionPopup completionPopup)
	{
		ListBox listBox = completionPopup.CompletionList.ListBox;
		_itemClickSubscription?.Dispose();

		_itemClickSubscription = CompletionSeam.SubscribeItemClick(
			listBox,

			(box, e) =>
			{
				if (CompletionListSelection.SelectClickedItem(box, e) && _acceptOnSingleClick)
					completionPopup.CompletionList.RequestInsertion(e);
			}
		);
	}

	// Both list-box handlers of a popup must not outlive it: a closed or replaced popup's list box can
	// still raise a queued selection or click event, and the tooltip update such an event would schedule
	// belongs to the stale popup. The presenter owns its selection handler and detaches it here.
	private void DetachPopupHandlers()
	{
		_itemClickSubscription?.Dispose();
		_itemClickSubscription = null;
		_tooltipPresenter.Detach();
	}

	/// <summary>
	/// Applies a completion session directive: a requested close runs first, and a directive that requests items opens
	/// or refreshes a popup for its replacement range.
	/// </summary>
	/// <param name="directive">The directive to apply.</param>
	/// <returns>
	/// <see langword="true"/> when a completion popup was opened or refreshed; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the presenter's dispatcher thread, or the item factory returned <see langword="null"/>
	/// for one of the directive's items.
	/// </exception>
	/// <remarks>
	/// <para>
	/// Items are mapped through the <see cref="CompletionPresenterHooks.CompletionDataFactory"/>
	/// hook when it is set, and through the package's default <see cref="CompletionItemAdapter"/>
	/// with the <see cref="CompletionPresenterHooks.ItemAdapterHooks"/> hooks otherwise, so the standard scenario
	/// works without a host mapper. A host that already holds shared <see cref="CompletionItem"/> instances opens
	/// them directly with <c>ApplyDirective(CompletionSessionDirective.Open(items, replacementRange))</c> and gets
	/// the same mapping.
	/// </para>
	/// <para>
	/// An empty
	/// item list and a <see cref="CompletionSessionDirective.NoMatches"/> directive return <see langword="false"/>
	/// and leave the popup as it is, except that <see cref="CompletionSessionDirective.NoMatches"/> closes
	/// a popup whose list the presenter does not filter (<see cref="CompletionPresentationOptions.FilterList"/>).
	/// The method applies the directive as the newest session state without re-checking request freshness,
	/// so a host that calls it directly instead of through <see cref="CompletionController.RequestAsync"/>
	/// must discard a superseded or canceled directive itself. The rest of the directive rules are in the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesCompletionPopupGuide.md#completion-requests-and-directives">completion popup page</see>.
	/// </para>
	/// </remarks>
	public bool ApplyDirective(CompletionSessionDirective directive)
	{
		if (_isDisposed)
			return false;

		_dispatcher.VerifyAccess();

		// A list that the presenter does not filter lists items that the typed word no longer matches, and its engine never empties it, so the
		// answer that the word filtered out completely closes it.
		if (directive.ShouldClose || (directive.AllItemsFilteredOut && !_filterList))
			DismissCore();

		// A directive without items requests no session, and an empty list would not open a popup.
		if (directive.Items is not { Count: > 0 } decisionItems)
			return false;

		// The shared directive type ties the replacement range to the items, so the range is present
		// whenever items are.
		if (directive.ReplacementRange is not TextRange replacementRange)
			return false;

		// The array is built here and no host receives it, so the open or refresh reuses it instead of copying it.
		ICompletionData[] items = CompletionItemAdapter.CreateAll(
			items: decisionItems,
			itemFactory: _completionDataFactory,
			hooks: _itemAdapterHooks,
			presentation: _presentation,
			isPresenterDisposed: () => _isDisposed,
			logger: _logger,
			cancellationToken: _disposal.Token
		);

		return OpenOrRefreshOwned(items, replacementRange);
	}

	/// <summary>Schedules the completion popup to close if it is empty.</summary>
	/// <remarks>
	/// Empty completion popups are closed instead of showing the completion list's empty template,
	/// unless <see cref="CompletionPopupOptions.DismissWhenEmpty"/> is disabled. The close check is posted
	/// to the text area's dispatcher and runs asynchronously, so the popup may still be open when this method returns.
	/// The post makes the method safe to call from any thread.
	/// </remarks>
	public void ScheduleDismissWhenEmpty()
	{
		if (_isDisposed)
			return;

		_dispatcher.Post(DismissWhenEmpty, UiDispatcherPriority.Background);
	}

	/// <summary>Closes any open completion popup or tooltip, and stops the presenter.</summary>
	/// <remarks>
	/// Disposal is synchronous and does not verify the thread, because it runs
	/// during the teardown of the host. The caller disposes the presenter after the controller. After disposal,
	/// <see cref="OpenOrRefresh"/> and <see cref="ApplyDirective"/> return <see langword="false"/>
	/// and the other members return without effect.
	/// </remarks>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		// The close path uses the tooltip presenter, so the tracked popup is closed before the tooltip is disposed; closing first also keeps
		// the PopupClosed handler attached for the close it performs.
		DismissCore();

		_isDisposed = true;

		// Canceled and not disposed: a registration of the host that throws on cancellation must not skip the teardown below, and a
		// command still running holds the token, which stays readable. The source owns no timer or wait handle. The fault of such a
		// registration is dropped: it belongs to the host's own callback, and the disposal has no one to report it to and no way to act on it.
		CallbackContainment.TryCancel(_disposal, static _ => { });

		PopupPresenter.PopupClosed -= HandleTrackedPopupClosed;

		_commitObserver.Dispose();
		_subscriptions?.Dispose();

		_subscriptions = null;
		_controller = null;

		_tooltipPresenter.Dispose();
	}

	/// <summary>
	/// Wires the controller the factory created, replacing an earlier wiring, so the closures of the popup reach it.
	/// </summary>
	/// <param name="controller">The controller, whose scheduled request a closure of the popup cancels.</param>
	/// <param name="subscriptions">
	/// The engine subscriptions that forward the typed characters and the document replacement to the controller,
	/// which the presenter disposes when a later wiring replaces them or the presenter is disposed.
	/// </param>
	internal void Attach(CompletionController controller, IDisposable subscriptions)
	{
		_subscriptions?.Dispose();

		_controller = controller;
		_subscriptions = subscriptions;
	}

	private void SetPopupState(bool hasOpenPopup) => _isListVisible = hasOpenPopup;

	private void SetTooltipState(object? tooltipContent, bool isTooltipVisible)
	{
		_tooltipContent = tooltipContent is null ? null : new CompletionTooltipContent(tooltipContent);
		_isTooltipVisible = isTooltipVisible;
	}

	// The controller reads these when it publishes the presentation state; a host reads the same facts from the controller.
	bool ICompletionPresenter.IsListVisible => _isListVisible;

	bool ICompletionPresenter.IsTooltipVisible => _isTooltipVisible;

	CompletionTooltipContent? ICompletionPresenter.TooltipContent => _tooltipContent;

	// Applies the host popup hook and the content sizing in the order both popup paths rely on: the hook runs first, so the
	// sizing measures the item template, the font and the chrome that the hook set, and the presenter sizes the popup last.
	private void ApplyPopupConfiguration(CompletionPopup completionPopup, ICompletionData[] completionItems)
	{
		_configurePopup?.Invoke(completionPopup);
		_sizeApplier.Apply(completionPopup, completionItems);
	}

	private void ScheduleInitialSelection() => _dispatcher.Post(SelectInitialItem, UiDispatcherPriority.ContextIdle);

	private void SelectInitialItem()
	{
		if (PopupPresenter.ActivePopup is not CompletionPopup completionPopup)
			return;

		CompletionListSelection.SelectInitialItem(completionPopup, _textArea, isListUnfiltered: !_filterList);
		DismissWhenEmpty();
	}

	private void DismissWhenEmpty()
	{
		if (!_popupOptions.DismissWhenEmpty)
			return;

		if (PopupPresenter.ActivePopup is not CompletionPopup completionPopup)
			return;

		if (completionPopup.CompletionList.ListBox.Items.Count > 0)
			return;

		DismissCore();
	}
}
