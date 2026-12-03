using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Markup;
using Nickelony.Toolkit.AsyncCoordination.Requests;
using Nickelony.Toolkit.AsyncCoordination.Threading;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using TooltipContent = Avalonia.Controls.Control;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.Editor.Wpf.Themes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using TooltipContent = System.Windows.UIElement;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif // AVALONIA

/// <summary>
/// Owns the completion tooltip pipeline: tooltip placement, the debounced description resolution, and the tooltip
/// reporting that feeds the completion presentation state.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The presenter is created and used on the editor thread. Its resolve timer runs on the editor dispatcher,
/// and the tooltip it styles belongs to the completion popup.
/// </description>
/// </item>
/// <item>
/// <description>
/// The presenter is the only writer of the tooltip of a popup. A selection change shows the description of the selected
/// item at once, and the debounced pass that follows resolves the description and replaces the content.
/// </description>
/// </item>
/// <item>
/// <description>
/// A Markdown documentation is shown as the element the host's Markdown builder returns. The element is built
/// once per documentation, and the debounced pass that follows reuses it.
/// </description>
/// </item>
/// <item>
/// <description>
/// Without a host resolver, the debounced pass resolves the selected item of the default adapter
/// through its own resolve callback, so the documentation a language server sends with the resolve reaches the tooltip
/// with its kind. An item that carries no callback, and an item of a host's own data, resolves nothing.
/// </description>
/// </item>
/// <item>
/// <description>
/// The presenter does not own the completion presentation state. It reports tooltip
/// visibility and content through the state callback supplied by the completion presenter, and it reads the tracked
/// popup through the completion presenter's active-popup accessor. Neither callback ties the tooltip presenter
/// to the completion presenter instance.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed partial class CompletionTooltipPresenter : IDisposable
{
	[LoggerMessage(
		EventId = 1001,
		EventName = "TooltipResolutionFailed",
		Level = LogLevel.Warning,
		Message = "Failed to resolve completion tooltip content."
	)]
	private static partial void LogTooltipResolutionFailed(ILogger logger, Exception? exception);

	// The keys that the Markdown renderer reads, which this package cannot name because it references no renderer, each with the key of the
	// tooltip that takes its place inside the tooltip.
	private static readonly Dictionary<string, string> s_markdownKeys = new(StringComparer.Ordinal)
	{
		["MarkdownRendererForeground"] = nameof(LanguageFeaturesResourceKeys.CompletionPresenterTooltipForeground),
		["MarkdownRendererLinkForeground"] = nameof(LanguageFeaturesResourceKeys.CompletionPresenterTooltipLinkForeground),
		["MarkdownRendererBorderBrush"] = nameof(LanguageFeaturesResourceKeys.CompletionPresenterTooltipMarkdownBorderBrush),
		["MarkdownRendererCodeBackground"] = nameof(LanguageFeaturesResourceKeys.CompletionPresenterTooltipCodeBackground),
		["MarkdownRendererMutedForeground"] = nameof(LanguageFeaturesResourceKeys.CompletionPresenterTooltipMutedForeground),
	};

	private readonly PlacementMode _placement;
	private readonly double _horizontalOffset;
	private readonly ILogger _logger;
	private readonly IUiDispatcher _dispatcher;
	private readonly Func<CompletionPopup?> _getActivePopup;
	private readonly Action<object?, bool> _setTooltipState;
	private readonly Func<ICompletionData, CancellationToken, Task<object?>>? _resolveDescriptionAsync;
	private readonly Action<ToolTip>? _configureTooltip;
	private readonly Func<string, TooltipContent?>? _buildMarkdownContent;
	private readonly DispatcherDebouncer _updateDebouncer;
	private readonly LatestRequestGate _updates = new();

	private PopupSubscription? _subscription;

	// The element the builder returned last and the Markdown it was built from: the selection change builds it and the debounced pass reuses it.
	private (string Markdown, TooltipContent Element)? _builtMarkdown;

	// The item and the description that the selection change showed, so the debounced pass that follows does not write the same description again.
	private (ICompletionData Item, object Description)? _shown;

	private bool _isDisposed;

	/// <param name="context">The dispatcher and callbacks the presenter runs against.</param>
	/// <param name="placement">The side of the item list that each popup's tooltip is placed on.</param>
	/// <param name="horizontalOffset">The horizontal offset between the item list and the tooltip.</param>
	/// <param name="hooks">
	/// The host hooks the presenter reads its description resolution,
	/// tooltip configuration
	/// and Markdown building from, or <see langword="null"/> when the host supplied none. Without a resolve hook,
	/// the resolve is left to the item of the default adapter.
	/// </param>
	/// <param name="resolveDebounceDelay">The delay before a selection change updates the tooltip.</param>
	/// <param name="logger">The logger for tooltip failures.</param>
	internal CompletionTooltipPresenter(
		CompletionTooltipPresenterContext context,
		PlacementMode placement,
		double horizontalOffset,
		CompletionPresenterHooks? hooks,
		TimeSpan resolveDebounceDelay,
		ILogger logger
	)
	{
		_placement = placement;
		_horizontalOffset = horizontalOffset;

		_logger = logger;
		_dispatcher = context.Dispatcher;
		_getActivePopup = context.GetActivePopup;
		_setTooltipState = context.SetTooltipState;
		_resolveDescriptionAsync = hooks?.ResolveDescriptionAsync;
		_configureTooltip = hooks?.ConfigureTooltip;
		_buildMarkdownContent = hooks?.BuildMarkdownContent;

		// The resolve debouncer and its timer are created on construction, and each selection change arms the
		// timer, so debounced description updates work even when the host schedules no requests. The debouncer
		// is bound to the editor dispatcher explicitly, even when the presenter was created on a thread whose
		// dispatcher is not the editor's.
		_updateDebouncer = new DispatcherDebouncer(resolveDebounceDelay, context.Dispatcher);
	}

	/// <summary>Whether a debounced tooltip update is waiting for its delay.</summary>
	internal bool IsUpdatePending => _updateDebouncer.IsPending;

	/// <summary>
	/// Places the tooltip of a newly created completion popup and wires the list selection changes that schedule
	/// debounced tooltip updates.
	/// </summary>
	/// <param name="completionPopup">The completion popup whose tooltip is placed.</param>
	/// <remarks>
	/// The popup styles its tooltip by key when it is created. The configuration hook supplied to the constructor
	/// runs after the placement, so a host can override any value the presenter applied; a throwing hook
	/// propagates to the completion presenter's popup rollback scope together with the popup hook. Each call subscribes
	/// the popup's list once: a subscription left over from an earlier popup is detached first, and the completion
	/// presenter detaches this popup's subscription through <see cref="Detach"/> when the popup closes.
	/// </remarks>
	internal void Attach(CompletionPopup completionPopup)
	{
		ToolTip tooltip = completionPopup.Tooltip;

		completionPopup.PlaceTooltip(_placement, _horizontalOffset);

		// The hook runs after the placement so a host can override the placement, the offsets, the padding and the colors.
		_configureTooltip?.Invoke(tooltip);

		// A previous subscription can only still exist when its popup was never detached; the presenter
		// shows at most one popup at a time, so this reset is defensive and keeps the subscription single.
		Detach();

		// A selection change shows the description of the selected item at once and schedules a debounced pass. That pass can await
		// ResolveDescriptionAsync and report the content through the completion presentation state. The handler is a named member, so
		// it can be detached when the popup closes.
		_subscription = new PopupSubscription(completionPopup, completionPopup.CompletionList);
		completionPopup.CompletionList.SelectionChanged += HandleCompletionListSelectionChanged;
	}

	/// <summary>
	/// Detaches the list-selection handler installed by <see cref="Attach"/> and cancels pending tooltip work.
	/// </summary>
	/// <remarks>
	/// The completion presenter calls this when a popup closes, so a closed popup's list box stops scheduling tooltip
	/// updates and a queued selection change cannot write into that popup's tooltip. The method is idempotent.
	/// </remarks>
	internal void Detach()
	{
		if (_subscription is PopupSubscription subscription)
			subscription.List.SelectionChanged -= HandleCompletionListSelectionChanged;

		_subscription = null;
		_builtMarkdown = null;

		CancelUpdate();
	}

	/// <summary>Cancels a pending or in-flight tooltip update.</summary>
	/// <remarks>
	/// A running resolver observes the cancellation through the token passed to it; a result it produces
	/// after the cancellation is discarded because the cancellation invalidated its update.
	/// </remarks>
	internal void CancelUpdate()
	{
		_shown = null;

		_updates.Invalidate();
		_updates.CancelInFlightRequest();
		_updateDebouncer.Cancel();
	}

	/// <summary>Stops the tooltip update timer and cancels pending tooltip work.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		Detach();
		_updateDebouncer.Dispose();
	}

	// A selection change on the subscribed list shows the description of the selected item at once and schedules one debounced update for that
	// popup's tooltip.
	private void HandleCompletionListSelectionChanged(object? sender, SelectionChangedEventArgs e)
	{
		if (_subscription is not PopupSubscription subscription)
			return;

		ShowDescription(subscription);
		ScheduleUpdate(subscription.Popup);
	}

	// The description of the selected item shows before the debounced pass resolves it, so moving through the list does not wait for the delay.
	private void ShowDescription(PopupSubscription subscription)
	{
		ListBox listBox = subscription.List.ListBox;

		// The popup opens its list before it is tracked, and the tooltip of an untracked popup is not this presenter's to write.
		if (!ReferenceEquals(_getActivePopup(), subscription.Popup) || listBox.SelectedItem is not ICompletionData item)
			return;

		if (DescriptionOf(item) is { } description)
		{
			ApplyContent(subscription.Popup, description);
			_shown = (item, description);
		}
		else
		{
			subscription.Popup.IsTooltipOpen = false;
			_shown = null;
		}
	}

	// The description the tooltip shows for an item. A Markdown documentation of the default adapter keeps its kind, so the host's builder renders
	// it; every other description is what the item reports.
	private object? DescriptionOf(ICompletionData item) => item is CompletionItemAdapter adapter ? DocumentationOf(adapter.Item) : item.Description;

	// The adapter's description of an item, whose Markdown documentation stays a MarkupContent while a builder can render it. The cast keeps the
	// conditional from converting the text through MarkupContent's implicit operator.
	private object? DocumentationOf(CompletionItem item)
	{
		return _buildMarkdownContent is not null && item.Documentation is { Kind: MarkupKind.Markdown } markdown
			? (object)markdown
			: item.Documentation?.Value;
	}

	// A host's resolver wins. Without one, an item of the default adapter that carries a resolve callback resolves itself; an item without a
	// callback would only return itself, so it skips the resolve and the second write of the same content.
	private Func<ICompletionData, CancellationToken, Task<object?>>? ResolverFor(ICompletionData item)
	{
		return _resolveDescriptionAsync
			?? (
				item is CompletionItemAdapter { Item.CanResolve: true } adapter
					? (_, cancellationToken) => ResolveDocumentationAsync(adapter, cancellationToken)
					: null
			);
	}

	// A resolved item is kept with its adapter, which the commit shares, so each item asks the server once however often it is selected. A failed
	// resolve keeps the shown description and is logged like the other tooltip failures, and it is not kept, so the next selection asks again.
	// A cancellation is silent, because a newer selection superseded it.
	private async Task<object?> ResolveDocumentationAsync(CompletionItemAdapter adapter, CancellationToken cancellationToken)
	{
		try
		{
			CompletionItem resolved = await adapter.ResolveAsync(cancellationToken).ConfigureAwait(true);
			return DocumentationOf(resolved) ?? DescriptionOf(adapter);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			LogTooltipResolutionFailed(_logger, exception);
			return DescriptionOf(adapter);
		}
	}

	// A selection change schedules one debounced update; starting a new update supersedes the previous one and cancels a
	// resolver that is still running. The debouncer callback is synchronous, so it discards the returned task deliberately:
	// UpdateAsync contains every failure, and the discarded task never faults.
	private void ScheduleUpdate(CompletionPopup completionPopup)
	{
		RequestHandle update = _updates.Begin();
		_updateDebouncer.Arm(() => _ = UpdateAsync(completionPopup, update));
	}

	private async Task UpdateAsync(CompletionPopup completionPopup, RequestHandle update)
	{
		try
		{
			CancellationToken cancellationToken = update.CancellationToken;

			// An update writes only into the tooltip of the popup that scheduled it, and only while that popup is still tracked. Teardown cancels
			// outstanding updates, but a closed popup's list box can still raise a queued selection change. Comparing the tracked popup by identity,
			// not only for null, keeps such an update out of a stale tooltip.
			if (_isDisposed || cancellationToken.IsCancellationRequested || !ReferenceEquals(_getActivePopup(), completionPopup))
				return;

			ListBox listBox = completionPopup.CompletionList.ListBox;

			if (listBox.SelectedItem is not ICompletionData item)
			{
				completionPopup.IsTooltipOpen = false;
				_setTooltipState(null, false);

				return;
			}

			object? description = DescriptionOf(item);

			if (description is not null)
			{
				if (_shown is not { } shown || !ReferenceEquals(shown.Item, item) || !ReferenceEquals(shown.Description, description))
					ApplyContent(completionPopup, description);
			}
			else
			{
				completionPopup.IsTooltipOpen = false;
				_setTooltipState(null, false);
			}

			if (ResolverFor(item) is { } resolveAsync)
			{
				if (!_updates.IsCurrent(update))
					return;

				object? resolvedDescription = await resolveAsync(item, cancellationToken).ConfigureAwait(true);

				// The resolver's continuation resumes on the captured context when the creating thread has one.
				// Without a context (a manually pumped dispatcher, tooling, tests) it resumes on a thread-pool
				// thread, so the tooltip-affine remainder is marshaled to the editor thread explicitly.
				await _dispatcher
					.InvokeAsync(() => ApplyResolvedDescription(completionPopup, update, item, resolvedDescription))
					.ConfigureAwait(true);
			}
		}
		catch (OperationCanceledException)
		{
			// A superseded or canceled resolve does not report a failure.
		}
		catch (Exception exception)
		{
			if (_isDisposed)
				return;

			LogTooltipResolutionFailed(_logger, exception);

			// Only the update that still owns the update id, and whose popup is still tracked, may close the tooltip. A resolver that faults after a newer
			// update took over must not clear the newer state. The cleanup is marshaled to the editor thread, and a dispatcher that is shutting down rejects
			// the hop, which ends the update anyway.
			try
			{
				await _dispatcher
					.InvokeAsync(() =>
					{
						if (!_updates.IsCurrent(update) || !ReferenceEquals(_getActivePopup(), completionPopup))
							return;

						completionPopup.IsTooltipOpen = false;
						_setTooltipState(null, false);
					})
					.ConfigureAwait(true);
			}
			catch (OperationCanceledException)
			{
				// The dispatcher shut down before the cleanup could run.
			}
			catch (InvalidOperationException)
			{
				// The dispatcher rejects further work while it shuts down.
			}
			catch (Exception cleanupException)
			{
				// A host presentation callback threw while the tooltip was being closed; report it instead of
				// letting it escape this asynchronous update.
				LogTooltipResolutionFailed(_logger, cleanupException);
			}
		}
	}

	// Applies or drops a resolved description after the update was checked against the latest one.
	// Runs on the editor thread so the tooltip access and the presentation-state callback stay thread-affine.
	private void ApplyResolvedDescription(CompletionPopup completionPopup, RequestHandle update, ICompletionData item, object? resolvedDescription)
	{
		if (_isDisposed || !_updates.CanPublish(update))
			return;

		// The popup must still be the tracked one and must still have the resolved item selected; a
		// replaced popup's tooltip must not receive a late description.
		if (!ReferenceEquals(_getActivePopup(), completionPopup) || !ReferenceEquals(completionPopup.CompletionList.ListBox.SelectedItem, item))
			return;

		if (resolvedDescription is not null)
		{
			ApplyContent(completionPopup, resolvedDescription);
		}
		else
		{
			completionPopup.IsTooltipOpen = false;
			_setTooltipState(null, false);
		}
	}

	private void ApplyContent(CompletionPopup completionPopup, object content)
	{
		ToolTip tooltip = completionPopup.Tooltip;

		// The editor's stock selection-changed handler (which renders strings in a wrapping TextBlock) and this
		// debounced path, which additionally awaits the description resolver and updates the presentation state,
		// write this tooltip; reproduce the stock wrapping so the rendering matches.
		TooltipContent? renderedMarkdown = null;

		tooltip.Content = content switch
		{
			MarkupContent { Kind: MarkupKind.Markdown } markdown when BuildMarkdown(markdown.Value) is { } rendered => renderedMarkdown = rendered,
			MarkupContent markup => CreateText(markup.Value),
			string text => CreateText(text),
			_ => content,
		};

		_setTooltipState(content, true);

		if (!completionPopup.IsTooltipOpen)
		{
			completionPopup.IsTooltipOpen = true;
		}
		else
		{
			tooltip.InvalidateMeasure();
			tooltip.InvalidateVisual();
		}

		// The tooltip draws its own background, so its Markdown reads the colors of the tooltip and not the ones that the hover gives the
		// renderer. The values come from where the open tooltip is drawn.
		if (renderedMarkdown is not null)
			EditorThemeColorApplier.AliasKeys(tooltip, s_markdownKeys);
	}

	private static TextBlock CreateText(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

	// The host's builder is host code that runs on the selection path, so its failure is logged and leaves the Markdown as plain text.
	private TooltipContent? BuildMarkdown(string markdown)
	{
		if (_buildMarkdownContent is null)
			return null;

		if (_builtMarkdown is { } built && string.Equals(built.Markdown, markdown, StringComparison.Ordinal))
			return built.Element;

		try
		{
			TooltipContent? element = _buildMarkdownContent(markdown);
			_builtMarkdown = element is null ? null : (markdown, element);

			return element;
		}
		catch (Exception exception)
		{
			LogTooltipResolutionFailed(_logger, exception);
			return null;
		}
	}

	// The popup, completion list, and tooltip that Attach subscribed to; the list raises the selection
	// changes that update and schedule updates for that tooltip.
	private sealed record PopupSubscription(CompletionPopup Popup, CompletionList List);
}
